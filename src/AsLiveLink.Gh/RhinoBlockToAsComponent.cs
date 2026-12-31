using System.Drawing;
using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;
using Rhino;
using Rhino.DocObjects;
using Rhino.DocObjects.Tables;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>2026-12-03 (user: Block.ToAS should take the block by picking its name, use the block's own origin as the
/// origin, and keep insertion point + normal inputs). Replaces the curves + name + origin form (BlockToAsComponent, now
/// hidden, kept for old files). The Rhino block definition named in 'block' is sent as-is: its curves in definition
/// coordinates (nested blocks flattened), definition origin (0,0,0) = AutoCAD block base point, AS block name = Rhino
/// block name. Same server call (cad.blocks.sync) and the same link behaviour as Block.ToAS. Editing the Rhino block
/// (BlockEdit) re-solves the component.</summary>
public class RhinoBlockToAsComponent : SyncComponent
{
    public RhinoBlockToAsComponent() : base("Block.ToAS", "BlkToAS",
        "Send a Rhino block definition (picked by name) to the Advance Steel drawing as an AutoCAD block of the same name and insert it at every insertion point. " +
        "The block's own origin is the base point; the block's Z axis follows the matching normal. Only curves inside the block are sent (nested blocks are flattened). " +
        "Linked: changes update the block and its insertions, editing the Rhino block updates it, deleting the component erases them, Bake keeps them.", "Selection") { }
    public override Guid ComponentGuid => new("d3b8e5a2-6c41-4f0e-8a97-2e4c1b7f9d63");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddGenericParameter("block", "B", "Rhino block: its name (text, e.g. from Rhino.BlockList), a block instance or a block definition; the AS block gets the same name. " +
            "Or a block made in the Advance Steel drawing: 'AS:<name>' from AS.BlockList; it is inserted as it is (its base point on each point) and never changed.", GH_ParamAccess.item);
        p.AddPointParameter("insertionPoint", "P", "Insertion points: one block reference per point. The block origin lands on the point.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "Nml", "Block Z axis at each insertion point (aligns the block's XY plane). One value for all, or one per point. Default 0,0,1.", GH_ParamAccess.list);
        p.AddNumberParameter("rotation", "R", "Rotation about the normal in degrees, measured from world X projected onto the insertion plane (normal ±X: from the AutoCAD arbitrary axis). One value for all, or one per point. Default 0.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "L", "AutoCAD layer of the insertions (created when missing). Default 0.", GH_ParamAccess.item);
        p[2].Optional = true; p[3].Optional = true; p[4].Optional = true;
        foreach (int i in new[] { 1, 2, 3 }) p[i].DataMapping = GH_DataMapping.Flatten;   // one block, one set of insertions
    }

    protected override string ItemLabel(int index) => $"insertion {index + 1}";

    string watched;   // Rhino block name of the last solve (re-solve when that definition changes)

    /// <summary>Rhino block definition from a name, an instance reference or a definition object (Rhino 8 GH block goo via its Name / Id).</summary>
    internal static InstanceDefinition Resolve(object v, RhinoDoc doc, out string err)
    {
        err = null;
        if (v is Grasshopper.Kernel.Types.IGH_Goo goo) v = goo.ScriptVariable();
        InstanceDefinition d = null; string label = null;
        switch (v)
        {
            case null: err = "block is empty"; return null;
            case InstanceDefinition id: d = id.IsDeleted ? null : id; label = id.Name; break;
            case string s: label = s.Trim(); d = string.IsNullOrEmpty(label) ? null : doc.InstanceDefinitions.Find(label); break;
            case InstanceReferenceGeometry ir: d = doc.InstanceDefinitions.FindId(ir.ParentIdefId); label = ir.ParentIdefId.ToString(); break;
            case InstanceObject io: d = io.InstanceDefinition; break;
            default:
                var t = v.GetType();
                if (t.GetProperty("Id")?.GetValue(v) is Guid g && g != Guid.Empty) d = doc.InstanceDefinitions.FindId(g);
                if (d == null && t.GetProperty("Name")?.GetValue(v) is object nm) { label = nm.ToString(); d = doc.InstanceDefinitions.Find(label); }
                label ??= v.ToString();
                break;
        }
        if (d == null || d.IsDeleted) { err = string.IsNullOrEmpty(label) ? "block name is empty" : $"Rhino block '{label}' not found in the Rhino document"; return null; }
        return d;
    }

    /// <summary>Curves of a definition in its own coordinates (nested definitions transformed and flattened); skipped counts non-curve objects.</summary>
    internal static List<Curve> Curves(InstanceDefinition d, out int skipped)
    {
        var res = new List<Curve>(); int sk = 0;
        void Walk(InstanceDefinition def, Transform x, int depth)
        {
            if (depth > 32) return;
            foreach (var o in def.GetObjects())
            {
                if (o is InstanceObject io) { Walk(io.InstanceDefinition, x * io.InstanceXform, depth + 1); continue; }
                if (o.Geometry is Curve c) { var cc = c.DuplicateCurve(); if (!x.IsIdentity) cc.Transform(x); res.Add(cc); }
                else sk++;
            }
        }
        Walk(d, Transform.Identity, 0);
        skipped = sk; return res;
    }

    internal const string AsPrefix = "AS:";
    /// <summary>Name of an Advance Steel drawing block when v is 'AS:&lt;name&gt;' text, else null.</summary>
    internal static string AsBlockName(object v)
    {
        if (v is Grasshopper.Kernel.Types.IGH_Goo goo) v = goo.ScriptVariable();
        return v is string s && s.Trim().StartsWith(AsPrefix, StringComparison.OrdinalIgnoreCase) ? s.Trim().Substring(AsPrefix.Length).Trim() : null;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        object bv = null; if (!da.GetData(0, ref bv) || bv == null) return;
        var asName = AsBlockName(bv);
        InstanceDefinition def = null;
        if (asName == null)
        {
            var doc = RhinoDoc.ActiveDoc;
            if (doc == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "no active Rhino document"); return; }
            def = Resolve(bv, doc, out var rerr);
            if (def == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, rerr + " (for a block of the Advance Steel drawing use AS.BlockList / 'AS:<name>'). Nothing was sent to Advance Steel."); return; }
            watched = def.Name;
        }
        else
        {
            watched = null;
            if (asName.Length == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "AS block name is empty. Nothing was sent to Advance Steel."); return; }
        }
        var pts = new List<Point3d>(); if (!da.GetDataList(1, pts) || pts.Count == 0) return;
        var ns = new List<Vector3d>(); da.GetDataList(2, ns);
        var rs = new List<double>(); da.GetDataList(3, rs);
        string layer = null; da.GetData(4, ref layer);
        if (ns.Count > 1 && ns.Count != pts.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"normal must have 1 value or one per insertion point ({pts.Count}); got {ns.Count}."); return; }
        if (rs.Count > 1 && rs.Count != pts.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rotation must have 1 value or one per insertion point ({pts.Count}); got {rs.Count}."); return; }
        for (int i = 0; i < ns.Count; i++)
            if (!ns[i].IsValid || ns[i].Length < 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"normal {i + 1} is zero or not valid."); return; }
        double k = Units.ToMm;
        double[] M(Point3d p) => new[] { p.X * k, p.Y * k, p.Z * k };
        var items = pts.Select((p, i) =>
        {
            var n = ns.Count == 0 ? Vector3d.ZAxis : ns[ns.Count == 1 ? 0 : i]; n.Unitize();
            return new { index = i, point = M(p), normal = new[] { n.X, n.Y, n.Z }, rotation = rs.Count == 0 ? 0 : rs[rs.Count == 1 ? 0 : i] };
        }).ToList();
        var lay = string.IsNullOrWhiteSpace(layer) ? null : layer.Trim();
        if (asName != null)
        {   // block made in the AS drawing: insert it as it is
            Send(da, "cad.blocks.sync", new { componentId = ComponentId, name = asName, layer = lay, existing = true, items });
            return;
        }
        var objs = Curves(def, out int skipped);
        if (objs.Count == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"Rhino block '{def.Name}' has no curves (only curves are sent; {skipped} other object(s)). For a block made in the Advance Steel drawing use AS.BlockList. Nothing was sent to Advance Steel."); return; }
        if (skipped > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"Rhino block '{def.Name}': {skipped} non-curve object(s) skipped (only curves are sent).");
        var geo = new List<Dictionary<string, object>>();
        for (int i = 0; i < objs.Count; i++)
        {
            if (!objs[i].IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"block curve {i + 1} is not valid. Nothing was sent to Advance Steel."); return; }
            try { geo.Add(CurveToAsComponent.ToItem(objs[i], k, out _)); }
            catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"block curve {i + 1}: {ex.Message}. Nothing was sent to Advance Steel."); return; }
        }
        Send(da, "cad.blocks.sync", new { componentId = ComponentId, name = def.Name.Trim(), layer = lay, origin = new double[] { 0, 0, 0 }, geometry = geo, items });
    }

    // ---- re-solve when the Rhino block is edited / renamed / deleted ----
    bool hooked;
    public override void AddedToDocument(GH_Document document)
    {
        base.AddedToDocument(document);
        if (!hooked) { RhinoDoc.InstanceDefinitionTableEvent += OnIdefEvent; hooked = true; }
    }
    public override void RemovedFromDocument(GH_Document document)
    {
        if (hooked) { RhinoDoc.InstanceDefinitionTableEvent -= OnIdefEvent; hooked = false; }
        base.RemovedFromDocument(document);
    }
    void OnIdefEvent(object sender, InstanceDefinitionTableEventArgs e)
    {
        if (Locked || watched == null) return;
        var names = new[] { e.NewState?.Name, e.OldState?.Name };
        if (!names.Any(n => string.Equals(n, watched, StringComparison.OrdinalIgnoreCase))) return;
        OnPingDocument()?.ScheduleSolution(50, _ => ExpireSolution(false));
    }
}

/// <summary>Rhino.BlockList: drop-down of the block definitions in the active Rhino document, for Block.ToAS 'block'.
/// Fills itself on drop / file open / right-click Reload and follows block add / delete / rename in Rhino.</summary>
public class RhinoBlockListParam : GH_ValueList
{
    public RhinoBlockListParam()
    {
        Name = "Rhino.BlockList"; NickName = "Block";
        Description = "Drop-down of the Rhino block definitions in the active document. Connect to Block.ToAS 'block'. Follows blocks added, renamed or deleted in Rhino; right-click > Reload Rhino blocks to refresh by hand.";
        Category = "AS Live Link"; SubCategory = "Selection";
        ListMode = GH_ValueListMode.DropDown;
        Fill(null);
    }

    public override Guid ComponentGuid => new("d3b8e5a2-6c41-4f0e-8a97-2e4c1b7f9d64");
    public override GH_Exposure Exposure => GH_Exposure.primary;
    protected override Bitmap Icon => IconPainter.For(nameof(RhinoBlockListParam));

    static string Unquote(string e) => string.IsNullOrEmpty(e) ? "" : e.Trim().Trim('"');
    /// <summary>Selected block name ("" when none).</summary>
    public string SelectedBlock => Unquote(FirstSelectedItem?.Expression);

    static List<string> Names()
    {
        var doc = RhinoDoc.ActiveDoc;
        if (doc == null) return new List<string>();
        return doc.InstanceDefinitions.Where(d => d != null && !d.IsDeleted && !string.IsNullOrEmpty(d.Name))
            .Select(d => d.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Rebuild the items; keep the given (or current) block selected when still present. True when the list or selection changed. Public for tests.</summary>
    public bool Fill(string keep)
    {
        keep ??= ListItems.Count > 0 ? SelectedBlock : null;
        var names = Names();
        var before = string.Join("\n", ListItems.Select(x => x.Expression)) + "|" + SelectedBlock;
        ListItems.Clear();
        foreach (var n in names) ListItems.Add(new GH_ValueListItem(n, "\"" + n.Replace("\"", "") + "\""));
        if (ListItems.Count == 0) { ListItems.Add(new GH_ValueListItem("(no block in the Rhino document)", "\"\"")); SelectItem(0); }
        else
        {
            int i = string.IsNullOrEmpty(keep) ? -1 : ListItems.FindIndex(x => Unquote(x.Expression) == keep);
            if (i < 0 && !string.IsNullOrEmpty(keep)) { ListItems.Insert(0, new GH_ValueListItem($"{keep} (missing)", "\"" + keep + "\"")); i = 0; }   // keep a saved choice visible
            SelectItem(i < 0 ? 0 : i);
        }
        return before != string.Join("\n", ListItems.Select(x => x.Expression)) + "|" + SelectedBlock;
    }

    /// <summary>Select a block by name; false when it is not listed. Public for tests.</summary>
    public bool SelectBlock(string name)
    {
        Fill(null);
        int i = ListItems.FindIndex(x => Unquote(x.Expression) == name);
        if (i < 0) return false;
        SelectItem(i); ExpireSolution(true); return true;
    }

    bool hooked;
    public override void AddedToDocument(GH_Document document)
    {
        base.AddedToDocument(document);
        Fill(null);
        if (!hooked) { RhinoDoc.InstanceDefinitionTableEvent += OnIdefEvent; RhinoDoc.EndOpenDocument += OnDocOpen; hooked = true; }
    }
    public override void RemovedFromDocument(GH_Document document)
    {
        if (hooked) { RhinoDoc.InstanceDefinitionTableEvent -= OnIdefEvent; RhinoDoc.EndOpenDocument -= OnDocOpen; hooked = false; }
        base.RemovedFromDocument(document);
    }
    void Refresh() => OnPingDocument()?.ScheduleSolution(50, _ => { if (Fill(null)) ExpireSolution(false); });
    void OnIdefEvent(object sender, InstanceDefinitionTableEventArgs e) => Refresh();
    void OnDocOpen(object sender, DocumentOpenEventArgs e) => Refresh();

    public override void AppendAdditionalMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalMenuItems(menu);
        Menu_AppendSeparator(menu);
        Menu_AppendItem(menu, "Reload Rhino blocks", (s, e) => { Fill(null); ExpireSolution(true); });
    }

    public override bool Read(GH_IReader reader)
    {
        var ok = base.Read(reader);
        ListMode = GH_ValueListMode.DropDown;
        var saved = ListItems.Count > 0 ? SelectedBlock : null;
        Fill(saved);
        return ok;
    }
}

/// <summary>AS.BlockList: drop-down of the ordinary blocks in the Advance Steel drawing (2026-12-03, user: "I make the
/// block in AS myself, Grasshopper only places it"). Values are 'AS:&lt;name&gt;' for Block.ToAS 'block'. Blocks sent from Rhino by another
/// Block.ToAS are left out. Fills on drop when AS is connected and again every time the drop-down is opened; right-click > Reload from Advance Steel.</summary>
public class AsBlockListParam : GH_ValueList
{
    public AsBlockListParam()
    {
        Name = "AS.BlockList"; NickName = "ASBlock";
        Description = "Drop-down of the blocks made in the Advance Steel drawing (AutoCAD blocks; note AS 2027 leaves AS plates / beams out of BLOCK). Outputs 'AS:<name>'; connect to Block.ToAS 'block', which inserts that block as it is. The list is re-read from Advance Steel every time it is opened (or right-click > Reload from Advance Steel).";
        Category = "AS Live Link"; SubCategory = "Selection";
        ListMode = GH_ValueListMode.DropDown;
        ListItems.Clear();
        ListItems.Add(new GH_ValueListItem("(right-click > Reload from Advance Steel)", "\"\""));
        SelectItem(0);
    }
    public override Guid ComponentGuid => new("d3b8e5a2-6c41-4f0e-8a97-2e4c1b7f9d65");
    public override GH_Exposure Exposure => GH_Exposure.primary;
    protected override Bitmap Icon => IconPainter.For(nameof(AsBlockListParam));

    static string Unquote(string e) => string.IsNullOrEmpty(e) ? "" : e.Trim().Trim('"');
    /// <summary>Selected value ('AS:name', "" when none).</summary>
    public string Selected => Unquote(FirstSelectedItem?.Expression);

    /// <summary>Opening the drop-down re-reads the AS blocks first (2026-12-07, user: refresh the list every time it is opened).</summary>
    public override void CreateAttributes() => m_attributes = new AsBlockListAttributes(this);

    /// <summary>Signature of the items + selection, to expire only when a reload changed something.</summary>
    string Sig() => string.Join("\n", ListItems.Select(x => x.Name + "=" + x.Expression)) + "|" + Selected;

    /// <summary>Fills from AS, keeping the current (or given 'AS:name') choice. Expires the solution when the list or the
    /// choice changed (always when force). Public for tests.</summary>
    public bool Reload(string keep = null, bool force = true, int timeoutMs = 40000)
    {
        var nr = AsLiveLink.Gh.AsClient.Instance.CheckReady();
        if (nr != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, nr); return false; }
        List<(string name, int n, int asObj)> items;
        try
        {
            using var d = System.Text.Json.JsonDocument.Parse(AsLiveLink.Gh.AsClient.Instance.CallJson("cad.blocks.list", "{}", timeoutMs));
            items = d.RootElement.GetProperty("items").EnumerateArray()
                .Where(x => x.GetProperty("managedBy").ValueKind == System.Text.Json.JsonValueKind.Null)
                .Select(x => (x.GetProperty("name").GetString(), x.GetProperty("entities").GetInt32(), x.GetProperty("asObjects").GetInt32()))
                .OrderBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); return false; }
        keep ??= Selected;
        var before = Sig();
        ListItems.Clear();
        foreach (var (n, c, a) in items)
            ListItems.Add(new GH_ValueListItem(a > 0 ? $"{n}   ({a} AS object{(a == 1 ? "" : "s")})" : $"{n}   ({c} object{(c == 1 ? "" : "s")})", "\"" + RhinoBlockToAsComponent.AsPrefix + n.Replace("\"", "") + "\""));
        if (ListItems.Count == 0) { ListItems.Add(new GH_ValueListItem("(no block in the Advance Steel drawing)", "\"\"")); SelectItem(0); }
        else
        {
            int i = string.IsNullOrEmpty(keep) ? -1 : ListItems.FindIndex(x => Unquote(x.Expression) == keep);
            if (i < 0 && !string.IsNullOrEmpty(keep)) { ListItems.Insert(0, new GH_ValueListItem($"{keep.Substring(Math.Min(keep.Length, RhinoBlockToAsComponent.AsPrefix.Length))} (missing)", "\"" + keep + "\"")); i = 0; }
            SelectItem(i < 0 ? 0 : i);
        }
        if (force || Sig() != before) ExpireSolution(true);
        return true;
    }

    /// <summary>Select by block name; false when not listed. Public for tests.</summary>
    public bool SelectBlock(string name)
    {
        int i = ListItems.FindIndex(x => Unquote(x.Expression) == RhinoBlockToAsComponent.AsPrefix + name);
        if (i < 0) return false;
        SelectItem(i); ExpireSolution(true); return true;
    }

    public override void AddedToDocument(GH_Document document)
    {
        base.AddedToDocument(document);
        if (ListItems.Count <= 1 && AsLiveLink.Gh.AsClient.Instance.CheckReady() == null) Reload();
    }

    public override void AppendAdditionalMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalMenuItems(menu);
        Menu_AppendSeparator(menu);
        Menu_AppendItem(menu, "Reload from Advance Steel", (s, e) => Reload());
    }

    public override bool Read(GH_IReader reader)
    {
        var ok = base.Read(reader);
        ListMode = GH_ValueListMode.DropDown;
        return ok;
    }
}

/// <summary>AS.BlockList attributes: a left click that opens the drop-down first re-reads the blocks from AS (short
/// timeout; when AS is not connected the old list stays and a warning shows).</summary>
public class AsBlockListAttributes : GH_ValueListAttributes
{
    public AsBlockListAttributes(AsBlockListParam owner) : base(owner) { }
    public override Grasshopper.GUI.Canvas.GH_ObjectResponse RespondToMouseDown(Grasshopper.GUI.Canvas.GH_Canvas sender, Grasshopper.GUI.GH_CanvasMouseEvent e)
    {
        if (e.Button == System.Windows.Forms.MouseButtons.Left && SearchableListAttributes.OnArrow(Owner, e.CanvasLocation) && !Owner.Locked)
        {
            try { ((AsBlockListParam)Owner).Reload(null, false, 5000); } catch { }
        }
        return base.RespondToMouseDown(sender, e);
    }
}

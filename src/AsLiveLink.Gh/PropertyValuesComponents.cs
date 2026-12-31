using System.Drawing;
using System.Text.Json;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace AsLiveLink.Gh;

/// <summary>2026-11-22 (property component for beam/plate properties; no Dynamo equivalent, own name). Builds the
/// Name=Value list for any "properties" input from named inputs that follow the AS Naming / Material tabs.
/// API names (Autodesk "Naming tab" help): Name = Denotation, Lot/Phase = Assembly, Commodity number = ItemNumber,
/// Free remark = Note; assembly prefix / number make the part a main part (AS "Define as main part").</summary>
public class PropertyByValuesComponent : GH_Component
{
    public PropertyByValuesComponent() : base("Property.ByValues", "Props",
        "Advance Steel properties as named inputs (Naming / Material tabs). Connect the output to the 'properties' input of a beam or plate component " +
        "(or Property.SetObjectProperty). Empty inputs are left as Advance Steel sets them.", "AS Live Link", "Properties") { }
    public override Guid ComponentGuid => new("2d7e5b1c-9a4f-4e63-8c0b-6f1a3e9d2b57");
    protected override Bitmap Icon => IconPainter.For(GetType().Name);
    public override void CreateAttributes() => m_attributes = new LiveLinkAttributes(this);

    /// <summary>(input, nick, AS property, help)</summary>
    public static readonly (string name, string nick, string prop, string help)[] Fields =
    {
        ("name", "N", "Denotation", "Name (Naming tab; Advance Steel 'Denotation')."),
        ("singlePartPrefix", "SP", "SinglePartPrefix", "Single part prefix (used by numbering)."),
        ("singlePartNumber", "SN", "SinglePartNumber", "Single part number. Numbering in Advance Steel may replace it."),
        ("assemblyPrefix", "AP", "MainPartPrefix", "Assembly prefix. Giving it makes the part a main part (AS 'Define as main part')."),
        ("assemblyNumber", "AN", "MainPartNumber", "Assembly number. Makes the part a main part; numbering may replace it."),
        ("material", "M", "Material", "Material (connect Material.List). Advance Steel does not check the name."),
        ("coating", "C", "Coating", "Coating (connect Coating.List)."),
        ("modelRole", "R", "Role", "Model role (connect ModelRole.List). Unknown roles are refused (AS would store '-')."),
        ("lotPhase", "L", "Assembly", "Lot/Phase (Advance Steel 'Assembly')."),
        ("commodity", "Co", "ItemNumber", "Commodity number (Advance Steel 'ItemNumber')."),
        ("freeRemark", "FR", "Note", "Free remark (Advance Steel 'Note')."),
    };

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        foreach (var f in Fields) { int i = p.AddTextParameter(f.name, f.nick, f.help, GH_ParamAccess.item); p[i].Optional = true; }
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p) =>
        p.AddTextParameter("properties", "P", "Name=Value entries for a 'properties' input", GH_ParamAccess.list);

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var res = new List<string>();
        for (int i = 0; i < Fields.Length; i++)
        {
            string v = null;
            if (!da.GetData(i, ref v) || v == null) continue;
            v = v.Trim();
            if (v.Length == 0) continue;
            if (v.Any(char.IsControl)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{Fields[i].name} must be one line of text."); return; }
            res.Add(Fields[i].prop + "=" + v);
        }
        da.SetDataList(0, res);
        Message = res.Count == 0 ? "none" : $"{res.Count} set";
    }
}

/// <summary>Drop-down of an Advance Steel catalog table (AstorBase of the active region): Material, Coating, ModelRole.
/// Same idea as Section.List; right-click > Reload from Advance Steel.</summary>
public abstract class CatalogListParam : GH_ValueList
{
    readonly string kind;
    protected CatalogListParam(string name, string nick, string kind, string what)
    {
        this.kind = kind;
        Name = name; NickName = nick; Category = "AS Live Link"; SubCategory = "Properties";
        Description = $"Drop-down of the Advance Steel {what} (database of the active region). Outputs the value Advance Steel stores; connect it to Property.ByValues. Right-click > Reload from Advance Steel.";
        ListMode = GH_ValueListMode.DropDown;
        ListItems.Clear();
        ListItems.Add(new GH_ValueListItem("(right-click > Reload from Advance Steel)", "\"\""));
        SelectItem(0);
    }
    protected override Bitmap Icon => IconPainter.For(GetType().Name);
    public override GH_Exposure Exposure => GH_Exposure.secondary;
    /// <summary>2026-12-07 (user: Material.List needs search): clicking the list opens a drop-down with a search box.</summary>
    public override void CreateAttributes() => m_attributes = new SearchableListAttributes(this);

    public string Selected => (FirstSelectedItem?.Expression ?? "").Trim().Trim('"');

    /// <summary>Fills the list from AS, keeping the current (or given) value selected. Public for tests.</summary>
    public bool Reload(string keep = null)
    {
        var nr = AsClient.Instance.CheckReady();
        if (nr != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, nr); return false; }
        List<(string key, string disp)> items;
        try
        {
            using var d = JsonDocument.Parse(AsClient.Instance.CallJson("props.catalog", JsonSerializer.Serialize(new { kind })));
            items = d.RootElement.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("key").GetString(), x.GetProperty("display").GetString())).ToList();
        }
        catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); return false; }
        keep ??= Selected;
        ListItems.Clear();
        foreach (var (k, ds) in items) ListItems.Add(new GH_ValueListItem(ds == k || string.IsNullOrEmpty(ds) ? k : $"{k}   ({ds})", "\"" + k.Replace("\"", "") + "\""));
        int i = string.IsNullOrEmpty(keep) ? -1 : ListItems.FindIndex(x => x.Expression.Trim('"') == keep);
        SelectItem(i < 0 ? DefaultIndex(items.Select(x => x.key).ToList()) : i);
        ExpireSolution(true);
        return true;
    }
    protected virtual int DefaultIndex(List<string> keys) => 0;

    /// <summary>Select by stored value; false when not in the list. Public for tests.</summary>
    public bool SelectValue(string key)
    {
        int i = ListItems.FindIndex(x => x.Expression.Trim('"') == key);
        if (i < 0) return false;
        SelectItem(i); ExpireSolution(true); return true;
    }

    public override void AddedToDocument(GH_Document document)
    {
        base.AddedToDocument(document);
        if (ListItems.Count <= 1 && AsClient.Instance.CheckReady() == null) Reload();
    }

    public override void AppendAdditionalMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalMenuItems(menu);
        Menu_AppendSeparator(menu);
        Menu_AppendItem(menu, "Reload from Advance Steel", (s, e) => Reload());
    }

    public override bool Read(GH_IO.Serialization.GH_IReader reader)
    {
        var ok = base.Read(reader);
        ListMode = GH_ValueListMode.DropDown;
        return ok;
    }
}

public class MaterialListParam : CatalogListParam
{
    public MaterialListParam() : base("Material.List", "Material", "material", "materials (Material table)") { }
    public override Guid ComponentGuid => new("4a9c1e7b-3d52-4f86-b0e1-7c2d9f5a6b31");
    protected override int DefaultIndex(List<string> keys) { int i = keys.IndexOf("S355JR"); return i < 0 ? 0 : i; }
}

public class CoatingListParam : CatalogListParam
{
    public CoatingListParam() : base("Coating.List", "Coating", "coating", "coatings (Coating table)") { }
    public override Guid ComponentGuid => new("7e3b5d29-1c84-4a6f-9d0b-2f8e6a1c4d75");
}

public class ModelRoleListParam : CatalogListParam
{
    public ModelRoleListParam() : base("ModelRole.List", "Role", "role", "model roles (ModelRole table)") { }
    public override Guid ComponentGuid => new("9b1f6c3e-5a27-4d98-8e4c-0d3a7b2e9f16");
    // AS stores the role shown as "Beam" under the key Horizontal_Beam (GBR AstorBase)
    protected override int DefaultIndex(List<string> keys) { int i = keys.IndexOf("Horizontal_Beam"); if (i < 0) i = keys.IndexOf("Beam"); return i < 0 ? 0 : i; }
}

/// <summary>Drop-down with a search box for long value lists (Material.List has ~500 entries). Typing filters the
/// entries by every space-separated word (case-insensitive, anywhere in the name); Enter or a click picks one,
/// arrow keys move, Esc closes. The rest of GH_ValueList (right-click menu, saving) is unchanged.</summary>
public class SearchableListAttributes : GH_ValueListAttributes
{
    public SearchableListAttributes(GH_ValueList owner) : base(owner) { }

    /// <summary>Indexes of the list items whose name contains every word of text (all when text is empty). Public for tests.</summary>
    public static List<int> Filter(IList<GH_ValueListItem> items, string text)
    {
        var words = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var res = new List<int>();
        for (int i = 0; i < items.Count; i++)
        {
            var n = items[i].Name ?? "";
            if (words.All(w => n.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) res.Add(i);
        }
        return res;
    }

    /// <summary>True when a click at pt (canvas coordinates) is on the drop-down arrow box, the only spot where GH's own
    /// value list opens its menu. Anywhere else the click goes to GH, so the object can be dragged/selected
    /// (2026-12-07 fix: clicks on the whole body were taken, so Material.List could not be moved).</summary>
    public static bool OnArrow(GH_ValueList owner, PointF pt)
    {
        var it = owner.FirstSelectedItem;
        return owner.ListMode == GH_ValueListMode.DropDown && it != null && it.BoxRight.Contains(pt);
    }

    public override Grasshopper.GUI.Canvas.GH_ObjectResponse RespondToMouseDown(Grasshopper.GUI.Canvas.GH_Canvas sender, Grasshopper.GUI.GH_CanvasMouseEvent e)
    {
        if (e.Button == System.Windows.Forms.MouseButtons.Left && OnArrow(Owner, e.CanvasLocation) && !Owner.Locked)
        {
            var pt = sender.Viewport.ProjectPoint(new PointF(Bounds.Left, Bounds.Bottom));
            Show(sender, sender.PointToScreen(new Point((int)pt.X, (int)pt.Y)), Math.Max(260, (int)(Bounds.Width * sender.Viewport.Zoom)));
            return Grasshopper.GUI.Canvas.GH_ObjectResponse.Handled;
        }
        return base.RespondToMouseDown(sender, e);
    }

    void Show(System.Windows.Forms.Control owner, Point screen, int width)
    {
        var items = Owner.ListItems;
        var box = new System.Windows.Forms.TextBox { Dock = System.Windows.Forms.DockStyle.Top };
        var list = new System.Windows.Forms.ListBox { Dock = System.Windows.Forms.DockStyle.Fill, IntegralHeight = false };
        var panel = new System.Windows.Forms.Panel { Size = new Size(width, 360) };
        panel.Controls.Add(list); panel.Controls.Add(box);
        var host = new System.Windows.Forms.ToolStripControlHost(panel) { Margin = System.Windows.Forms.Padding.Empty, Padding = System.Windows.Forms.Padding.Empty, AutoSize = false, Size = panel.Size };
        var dd = new System.Windows.Forms.ToolStripDropDown { Padding = System.Windows.Forms.Padding.Empty, AutoClose = true };
        dd.Items.Add(host);
        var shown = new List<int>();
        int current = items.FindIndex(x => x.Selected);
        void Refill()
        {
            shown = Filter(items, box.Text);
            list.BeginUpdate(); list.Items.Clear();
            foreach (var i in shown) list.Items.Add(items[i].Name);
            list.EndUpdate();
            int at = shown.IndexOf(current);
            if (list.Items.Count > 0) list.SelectedIndex = at >= 0 ? at : 0;
        }
        void Pick()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= shown.Count) return;
            int i = shown[list.SelectedIndex];
            dd.Close();
            if (i == current) return;
            Owner.RecordUndoEvent("Select " + Owner.NickName);
            Owner.SelectItem(i);
            Owner.ExpireSolution(true);
        }
        box.TextChanged += (s, e) => Refill();
        box.KeyDown += (s, e) =>
        {
            if (e.KeyCode == System.Windows.Forms.Keys.Down && list.SelectedIndex < list.Items.Count - 1) { list.SelectedIndex++; e.Handled = true; }
            else if (e.KeyCode == System.Windows.Forms.Keys.Up && list.SelectedIndex > 0) { list.SelectedIndex--; e.Handled = true; }
            else if (e.KeyCode == System.Windows.Forms.Keys.Enter) { Pick(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == System.Windows.Forms.Keys.Escape) { dd.Close(); e.Handled = true; }
        };
        list.MouseClick += (s, e) => Pick();
        list.KeyDown += (s, e) => { if (e.KeyCode == System.Windows.Forms.Keys.Enter) { Pick(); e.Handled = true; } };
        Refill();
        dd.Show(screen);
        box.Focus();
    }
}

using System.Text.Json;
using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;

namespace AsLiveLink.Gh;

/// <summary>J1 native Advance Steel joints, after Tekla Live Link's Component / Component Catalog / Deconstruct Component /
/// Set Component Attributes. Dynamo for Advance Steel has no joint nodes, so the names are our own (NAMING-AUDIT).</summary>
static class JointText
{
    /// <summary>Tekla-style attribute text: "Name value" or "Name=value", one per line or separated by ';'.
    /// A list input is joined first. Returns null and sets err on a malformed entry or a repeated name.</summary>
    public static Dictionary<string, string> Parse(IEnumerable<string> lines, out string err)
    {
        err = null;
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in lines.Where(l => l != null).SelectMany(l => l.Split(new[] { '\n', ';' })))
        {
            var s = raw.Trim().TrimEnd('\r');
            if (s.Length == 0) continue;
            int eq = s.IndexOf('='), sp = s.IndexOfAny(new[] { ' ', '\t' });
            int cut = eq > 0 && (sp < 0 || eq < sp) ? eq : sp;
            if (cut <= 0) { err = $"parameter entry '{s}' needs a name and a value (e.g. PlateThickness 12)"; return null; }
            var name = s[..cut].Trim(); var val = s[(cut + 1)..].Trim().Trim('"');
            if (val.Length == 0) { err = $"parameter {name} has no value"; return null; }
            if (d.ContainsKey(name)) { err = $"parameter {name} is given twice"; return null; }
            d[name] = val;
        }
        return d;
    }
}

public class JointCatalogComponent : QueryComponentBase
{
    public JointCatalogComponent() : base("Joint.Catalog", "JCat",
        "Advance Steel joints from the Connection Vault palette (ConnectionVaultData.xml). Feed a name into Joint.ByInputs; 'selection' is the input order Advance Steel asks for. Read only.", "Joints") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c082");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("filter", "F", "Optional text; only joints whose name, description or category contains it", GH_ParamAccess.item);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("name", "N", "Joint names (Joint.ByInputs 'joint' input)", GH_ParamAccess.list);
        p.AddTextParameter("description", "De", "Palette descriptions", GH_ParamAccess.list);
        p.AddTextParameter("selection", "Sel", "Input objects in the order Advance Steel asks for them", GH_ParamAccess.list);
        p.AddTextParameter("category", "C", "Palette category", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        string f = null; da.GetData(0, ref f);
        if (!Ready()) return;
        try
        {
            var l = Call("joints.catalog", new { }).GetProperty("joints").EnumerateArray()
                .Where(s => string.IsNullOrWhiteSpace(f) || (s.GetProperty("rule").GetString() + " " + s.GetProperty("description").GetString() + " " + s.GetProperty("category").GetString()).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (l.Count == 0 && string.IsNullOrWhiteSpace(f)) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Connection Vault palette file not found.");
            da.SetDataList(0, l.Select(s => s.GetProperty("rule").GetString()));
            da.SetDataList(1, l.Select(s => s.GetProperty("description").GetString()));
            da.SetDataList(2, l.Select(s => s.GetProperty("selection").GetString()));
            da.SetDataList(3, l.Select(s => s.GetProperty("category").GetString()));
            Message = $"{l.Count} joint(s)";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Tekla "Component". One joint per branch of 'steelObjects' (handles in the palette's selection order).</summary>
public class JointByInputsComponent : SyncComponent
{
    public JointByInputsComponent() : base("Joint.ByInputs", "Joint",
        "Create an Advance Steel joint (connection box) between existing straight beams. One joint per branch of steelObjects, handles in the order Joint.Catalog 'selection' gives. Optional parameters as 'Name value' lines (names from Joint.Deconstruct). Members whose system lines are more than 600 mm apart are refused (Advance Steel itself would still build a joint).", "Joints") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c083");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("joint", "J", "Joint name from Joint.Catalog, e.g. ShearPlateNew. One value, or one per branch.", GH_ParamAccess.list);
        p.AddTextParameter("steelObjects", "H", "AS handles of the input straight beams (and plates, where the selection says 'plate', e.g. a base plate for BracingToPlate), one branch per joint, in the selection order.", GH_ParamAccess.tree);
        p.AddTextParameter("parameters", "P", "Optional 'Name value' lines (or Name=value; ';' also separates). Applied to every joint. Names are case-sensitive.", GH_ParamAccess.list);
        p[2].Optional = true;
        p.AddPointParameter("point", "Pt", "Joints that ask for a point (e.g. Stiffener: '1. Beam, 2. Point'): the point on the beam where the joint goes (required). Single-input end joints (e.g. CapPlate): the member end nearest this point gets the joint; empty = the start (lower end of a column). Column-base joints (BasePlate etc.) refuse a point. Joints asking for two or more points are not supported yet. One value, or one per branch.", GH_ParamAccess.list);
        p[3].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var names = new List<string>(); var pl = new List<string>();
        var pts = new List<Rhino.Geometry.Point3d>();
        if (!da.GetDataList(0, names)) return;
        if (!da.GetDataTree(1, out GH_Structure<GH_String> tree)) return;
        da.GetDataList(2, pl);
        var prms = JointText.Parse(pl, out var err);
        if (prms == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err); return; }
        var branches = tree.Branches.Where(b => b.Count > 0).ToList();
        if (names.Count != 1 && names.Count != branches.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"joint must have 1 value or one per branch of steelObjects ({branches.Count})."); return; }
        da.GetDataList(3, pts);
        if (pts.Count > 1 && pts.Count != branches.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"point must have 0, 1 or one value per branch of steelObjects ({branches.Count})."); return; }
        var k = Units.ToMm;
        var items = branches.Select((b, i) => new JointItem
        {
            Index = i, Rule = (names.Count == 1 ? names[0] : names[i])?.Trim(),
            Inputs = b.Select(x => x?.Value?.Trim()).ToArray(), Parameters = prms,
            Point = pts.Count == 0 ? null : Units.Mm(pts.Count == 1 ? pts[0] : pts[i], k)
        }).ToArray();
        Send(da, "joints.sync", new JointSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

/// <summary>Tekla "Deconstruct Component".</summary>
public class JointDeconstructComponent : QueryComponentBase
{
    public JointDeconstructComponent() : base("Joint.Deconstruct", "JDec",
        "Read Advance Steel joints: name, input objects, created objects and every parameter (name, value, type). Empty input = every joint in the model. Created-object handles change whenever Advance Steel rebuilds the joint. Read only.", "Joints") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c084");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("joint", "J", "Joint handles (optional; empty = all joints)", GH_ParamAccess.list);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("joint", "J", "Joint handles", GH_ParamAccess.list);
        p.AddTextParameter("name", "N", "Joint names (as in Joint.Catalog)", GH_ParamAccess.list);
        p.AddTextParameter("inputs", "In", "Input object handles, one branch per joint", GH_ParamAccess.tree);
        p.AddTextParameter("created", "Out", "Objects the joint created, one branch per joint", GH_ParamAccess.tree);
        p.AddTextParameter("parameters", "P", "'Name value' per parameter, one branch per joint (edit and feed into Joint.SetParameters / Joint.ByInputs)", GH_ParamAccess.tree);
        p.AddTextParameter("types", "T", "Parameter value types (Double / Int32 / String), matching 'parameters'", GH_ParamAccess.tree);
        p.AddTextParameter("owner", "Own", "Live Link component that created / changes the joint, empty if none", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>(); da.GetDataList(0, hs);
        if (!Ready()) return;
        try
        {
            var arr = Call("joints.read", new { handles = hs.Where(h => !string.IsNullOrWhiteSpace(h)).ToArray() }).EnumerateArray().ToList();
            var bad = arr.Where(o => o.GetProperty("status").GetString() != "ok").Select(o => $"{o.GetProperty("handle").GetString()}: {o.GetProperty("status").GetString()}").ToList();
            if (bad.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, string.Join("; ", bad));
            var ok = arr.Where(o => o.TryGetProperty("rule", out _)).ToList();
            var tin = new GH_Structure<GH_String>(); var tout = new GH_Structure<GH_String>(); var tp = new GH_Structure<GH_String>(); var tt = new GH_Structure<GH_String>();
            for (int i = 0; i < ok.Count; i++)
            {
                var path = new GH_Path(i);
                tin.AppendRange(ok[i].GetProperty("inputs").EnumerateArray().Select(x => new GH_String(x.GetString())), path);
                tout.AppendRange(ok[i].GetProperty("created").EnumerateArray().Select(x => new GH_String(x.GetString())), path);
                foreach (var pr in ok[i].GetProperty("parameters").EnumerateArray())
                {
                    tp.Append(new GH_String(pr.GetProperty("name").GetString() + " " + pr.GetProperty("value").GetString()), path);
                    tt.Append(new GH_String(pr.GetProperty("type").GetString()), path);
                }
            }
            da.SetDataList(0, ok.Select(o => o.GetProperty("handle").GetString()));
            da.SetDataList(1, ok.Select(o => o.GetProperty("rule").GetString()));
            da.SetDataTree(2, tin); da.SetDataTree(3, tout); da.SetDataTree(4, tp); da.SetDataTree(5, tt);
            da.SetDataList(6, ok.Select(o =>
            {
                string a = o.GetProperty("owner").ValueKind == JsonValueKind.String ? o.GetProperty("owner").GetString() : null;
                string b = o.GetProperty("heldBy").ValueKind == JsonValueKind.String ? o.GetProperty("heldBy").GetString() : null;
                return a ?? b ?? "";
            }));
            Message = $"{ok.Count} joint(s)";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Tekla "Set (Component) Attributes" on existing joints. Deleting the component restores the original values;
/// Bake keeps them.</summary>
public class JointSetParametersComponent : SyncComponent
{
    public JointSetParametersComponent() : base("Joint.SetParameters", "JSet",
        "Change parameters of existing Advance Steel joints (e.g. placed by hand). Advance Steel rebuilds the joint, so its created objects get new handles. Deleting this component restores the original values; Bake keeps them. Joints made by Joint.ByInputs are refused: use its parameters input.", "Joints") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c085");
    protected override bool LockAfterBake => true;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("joint", "J", "Joint handles (Joint.Deconstruct 'joint')", GH_ParamAccess.list);
        p.AddTextParameter("parameters", "P", "'Name value' lines (or Name=value; ';' also separates), applied to every joint. Names are case-sensitive.", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>(); var pl = new List<string>();
        if (!da.GetDataList(0, hs) || !da.GetDataList(1, pl)) return;
        var prms = JointText.Parse(pl, out var err);
        if (prms == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err); return; }
        if (prms.Count == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "parameters is empty."); return; }
        Send(da, "joints.set", new JointSetRequest { ComponentId = ComponentId, Handles = hs.Select(h => h?.Trim()).ToArray(), Parameters = prms });
    }
}

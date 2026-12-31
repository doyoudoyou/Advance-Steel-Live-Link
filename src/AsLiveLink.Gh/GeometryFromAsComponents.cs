using System.Text.Json;
using GH_IO.Serialization;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>2026-11-22 (user: curve / point / arc / circle from AS; no Dynamo equivalent, own names). Read plain AutoCAD
/// geometry drawn in the Advance Steel drawing into Grasshopper: pick it in AS and right-click > Get selection from AS
/// (handles are saved with the definition), or give layer names. Read on every solve, so after editing the geometry in AS
/// press Recompute (F5) or right-click > Refresh. Read only.</summary>
public abstract class GeometryFromAsBase : QueryComponentBase
{
    readonly string[] kinds; readonly string what;
    protected GeometryFromAsBase(string name, string nick, string what, string[] kinds)
        : base(name, nick, $"{what} drawn in the Advance Steel drawing (AutoCAD entities in model space). Select them in AS and right-click > Get selection from AS, or give layer names. Read on every solve (Recompute after editing in AS). Read only.", "Selection")
    { this.kinds = kinds; this.what = what; }

    readonly List<string> stored = new();
    public IReadOnlyList<string> Stored => stored;
    string takeWarning;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("layers", "L", "Optional: read every matching entity on these layers instead of the stored selection.", GH_ParamAccess.list);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        AddGeometryOutput(p);
        p.AddTextParameter("handle", "H", "AutoCAD entity handles, same order", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", "Layer of each entity, same order", GH_ParamAccess.list);
    }
    protected abstract void AddGeometryOutput(GH_OutputParamManager p);
    /// <summary>Arc / circle outputs take Rhino Arc / Circle structs; the curve output keeps the curve.</summary>
    protected virtual object AsArcOrCircle(ArcCurve c) => null;

    /// <summary>Menu action: store the handles of the matching entities in AS's current selection. Returns the count.</summary>
    public int TakeSelection()
    {
        if (!Ready()) return -1;
        var r = Call("cad.geometry", new { selection = true });
        var hs = r.GetProperty("items").EnumerateArray().Where(x => kinds.Contains(x.GetProperty("kind").GetString())).Select(x => x.GetProperty("handle").GetString()).ToList();
        int skipped = r.GetProperty("items").GetArrayLength() - hs.Count + r.GetProperty("other").GetInt32();
        RecordUndoEvent("Get selection from AS");
        stored.Clear(); stored.AddRange(hs);
        // shown by the solve that follows (ExpireSolution clears messages added here)
        takeWarning = hs.Count == 0 ? $"No {what.ToLowerInvariant()} in the Advance Steel selection (select them there first)." : null;
        ExpireSolution(true);
        return hs.Count;
    }

    protected override void AppendAdditionalComponentMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalComponentMenuItems(menu);
        Menu_AppendItem(menu, "Get selection from AS", (s, e) => { try { TakeSelection(); } catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); } });
        Menu_AppendItem(menu, "Refresh", (s, e) => ExpireSolution(true));
    }

    static Point3d Pt(JsonElement a, double k) => new(a[0].GetDouble() * k, a[1].GetDouble() * k, a[2].GetDouble() * k);

    /// <summary>One AutoCAD entity as Rhino geometry (k = mm -> document units).</summary>
    public static GeometryBase ToRhino(JsonElement it, double k, out Point3d? point)
    {
        point = null;
        switch (it.GetProperty("kind").GetString())
        {
            case "point": point = Pt(it.GetProperty("point"), k); return null;
            case "line": return new LineCurve(Pt(it.GetProperty("start"), k), Pt(it.GetProperty("end"), k));
            case "arc": return new ArcCurve(new Arc(Pt(it.GetProperty("start"), k), Pt(it.GetProperty("mid"), k), Pt(it.GetProperty("end"), k)));
            case "circle":
            {
                var n = it.GetProperty("normal");
                return new ArcCurve(new Circle(new Plane(Pt(it.GetProperty("center"), k), new Vector3d(n[0].GetDouble(), n[1].GetDouble(), n[2].GetDouble())), it.GetProperty("radius").GetDouble() * k));
            }
            case "polyline":
            {
                var pc = new PolyCurve();
                foreach (var s in it.GetProperty("segments").EnumerateArray())
                    if (s.GetProperty("kind").GetString() == "arc") pc.Append(new Arc(Pt(s.GetProperty("start"), k), Pt(s.GetProperty("mid"), k), Pt(s.GetProperty("end"), k)));
                    else pc.Append(new Line(Pt(s.GetProperty("start"), k), Pt(s.GetProperty("end"), k)));
                return pc.SegmentCount == 1 ? pc.SegmentCurve(0).DuplicateCurve() : pc;
            }
            case "nurbs":
            {
                var pts = it.GetProperty("points").EnumerateArray().Select(a => Pt(a, k)).ToList();
                int deg = it.GetProperty("degree").GetInt32();
                var knots = it.GetProperty("knots").EnumerateArray().Select(x => x.GetDouble()).ToList();
                bool rat = it.GetProperty("rational").GetBoolean();
                var nc = new NurbsCurve(3, rat, deg + 1, pts.Count);
                for (int i = 0; i < pts.Count; i++)
                    if (rat) { double w = it.GetProperty("weights")[i].GetDouble(); nc.Points.SetPoint(i, pts[i], w); } else nc.Points.SetPoint(i, pts[i]);
                // AutoCAD stores degree+1 end knots; Rhino uses one fewer at each end
                for (int i = 0; i < nc.Knots.Count; i++) nc.Knots[i] = knots[i + 1];
                return nc.IsValid ? nc : null;
            }
        }
        return null;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        if (takeWarning != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, takeWarning); takeWarning = null; }
        var layers = new List<string>(); da.GetDataList(0, layers);
        layers = layers.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
        if (layers.Count == 0 && stored.Count == 0) { Message = "empty"; AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Select the geometry in Advance Steel, then right-click > Get selection from AS (or give layers)."); return; }
        if (!Ready()) return;
        try
        {
            var r = layers.Count > 0 ? Call("cad.geometry", new { layers }) : Call("cad.geometry", new { handles = stored });
            var miss = r.GetProperty("missing").EnumerateArray().Select(x => x.GetString()).ToList();
            if (miss.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{miss.Count} stored entit(ies) no longer exist in the drawing: {string.Join(", ", miss)}");
            double k = 1.0 / Units.ToMm;
            var geo = new List<object>(); var hs = new List<string>(); var ls = new List<string>(); int bad = 0;
            foreach (var it in r.GetProperty("items").EnumerateArray())
            {
                if (!kinds.Contains(it.GetProperty("kind").GetString())) continue;
                var g = ToRhino(it, k, out var pt);
                object o = pt.HasValue ? pt.Value : g;
                if (o is ArcCurve ac && AsArcOrCircle(ac) is object ao) o = ao;
                if (o == null) { bad++; continue; }
                geo.Add(o); hs.Add(it.GetProperty("handle").GetString()); ls.Add(it.GetProperty("layer").GetString());
            }
            if (bad > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{bad} entit(ies) could not be converted.");
            da.SetDataList(0, geo); da.SetDataList(1, hs); da.SetDataList(2, ls);
            Message = $"{geo.Count} {(layers.Count > 0 ? "on layers" : "stored")}";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }

    public override bool Write(GH_IWriter writer) { writer.SetString("asll_cad_handles", string.Join(",", stored)); return base.Write(writer); }
    public override bool Read(GH_IReader reader)
    {
        stored.Clear();
        if (reader.ItemExists("asll_cad_handles")) stored.AddRange(reader.GetString("asll_cad_handles").Split(',', StringSplitOptions.RemoveEmptyEntries));
        return base.Read(reader);
    }
}

public class PointFromAsComponent : GeometryFromAsBase
{
    public PointFromAsComponent() : base("Point.FromAS", "PtAS", "Points", new[] { "point" }) { }
    public override Guid ComponentGuid => new("1f4a7c2e-8b35-4d6a-9e10-3c5b8d2f7a41");
    protected override void AddGeometryOutput(GH_OutputParamManager p) => p.AddPointParameter("point", "P", "Points (document units)", GH_ParamAccess.list);
}

public class CurveFromAsComponent : GeometryFromAsBase
{
    public CurveFromAsComponent() : base("Curve.FromAS", "CrvAS", "Curves (lines, arcs, circles, ellipses, polylines, splines)", new[] { "line", "arc", "circle", "polyline", "nurbs" }) { }
    public override Guid ComponentGuid => new("2e5b8d3f-9c46-4e7b-8f21-4d6c9e3a8b52");
    protected override void AddGeometryOutput(GH_OutputParamManager p) => p.AddCurveParameter("curve", "C", "Curves (document units)", GH_ParamAccess.list);
}

public class ArcFromAsComponent : GeometryFromAsBase
{
    public ArcFromAsComponent() : base("Arc.FromAS", "ArcAS", "Arcs", new[] { "arc" }) { }
    public override Guid ComponentGuid => new("3f6c9e4a-ad57-4f8c-9032-5e7dafb4c963");
    protected override void AddGeometryOutput(GH_OutputParamManager p) => p.AddArcParameter("arc", "A", "Arcs (document units)", GH_ParamAccess.list);
    protected override object AsArcOrCircle(ArcCurve c) => c.Arc;
}

public class CircleFromAsComponent : GeometryFromAsBase
{
    public CircleFromAsComponent() : base("Circle.FromAS", "CirAS", "Circles", new[] { "circle" }) { }
    public override Guid ComponentGuid => new("4a7dafb5-be68-4a9d-a143-6f8eb0c5da74");
    protected override void AddGeometryOutput(GH_OutputParamManager p) => p.AddCircleParameter("circle", "C", "Circles (document units)", GH_ParamAccess.list);
    protected override object AsArcOrCircle(ArcCurve c) => c.TryGetCircle(out var ci) ? ci : null;
}

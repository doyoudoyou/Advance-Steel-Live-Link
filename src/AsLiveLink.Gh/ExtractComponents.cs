using System.Text.Json;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Phase 3.3 Extract: read geometry and data of existing AS beams / plates (read only, never changes the model).
/// Lengths come back in Rhino units. One output item per input handle; unsupported / missing handles give null items
/// and a warning, so list alignment with the input is kept.</summary>
public abstract class ExtractComponent : QueryComponentBase
{
    protected ExtractComponent(string name, string nick, string desc) : base(name, nick, desc, "Extract") { }

    protected static double K => 1.0 / Units.ToMm; // mm -> Rhino units
    protected static Point3d Pt(JsonElement a) => new(a[0].GetDouble() * K, a[1].GetDouble() * K, a[2].GetDouble() * K);
    protected static Vector3d Vc(JsonElement a) => new(a[0].GetDouble(), a[1].GetDouble(), a[2].GetDouble());

    protected List<JsonElement> Fetch(IGH_DataAccess da, string method, out List<string> handles)
    {
        handles = new List<string>();
        if (!da.GetDataList(0, handles)) return null;
        if (!Ready()) return null;
        try
        {
            var arr = Call(method, new { handles }).EnumerateArray().ToList();
            var bad = arr.Where(o => o.GetProperty("status").GetString() != "ok").Select(o => $"{o.GetProperty("handle").GetString()}: {o.GetProperty("status").GetString()}").ToList();
            if (bad.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, string.Join("; ", bad));
            Message = $"{arr.Count - bad.Count} / {arr.Count}";
            return arr;
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); return null; }
    }

    protected static bool Ok(JsonElement o) => o.GetProperty("status").GetString() == "ok";
}

/// <summary>Dynamo: Beam.GetBeamLine / GetLength / GetWeightPerMeter, PolyBeam.GetPolyCurve (one component for all beam kinds).</summary>
public class BeamGetBeamDataComponent : ExtractComponent
{
    public BeamGetBeamDataComponent() : base("Beam.GetBeamLine", "BeamLine",
        "System line and data of existing straight, bent and poly beams (poly beams: straight segments only).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c050");

    protected override void RegisterInputParams(GH_InputParamManager p) =>
        p.AddTextParameter("steelObject", "H", "AS beam handles", GH_ParamAccess.list);

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddCurveParameter("line", "C", "System line: line (straight), arc (bent) or polyline (poly beam)", GH_ParamAccess.list);
        p.AddPointParameter("startPoint", "S", "System line start", GH_ParamAccess.list);
        p.AddPointParameter("endPoint", "E", "System line end", GH_ParamAccess.list);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size (plugs into the beam components)", GH_ParamAccess.list);
        p.AddNumberParameter("length", "L", "Beam length (Rhino units, Advance Steel GetLength: includes cuts / shortenings; on a bent beam it is the arc length at the outermost edge of the section, not the system line - use systemLength for that)", GH_ParamAccess.list);
        p.AddNumberParameter("systemLength", "SL", "System line length (Rhino units)", GH_ParamAccess.list);
        p.AddNumberParameter("weight", "W", "Standard weight (kg, Advance Steel GetStandardWeight)", GH_ParamAccess.list);
        p.AddTextParameter("type", "T", "StraightBeam / BentBeam / PolyBeam", GH_ParamAccess.list);
        p.AddVectorParameter("vector", "V", "Vector from startPoint to endPoint (Rhino units; its length is the start-end distance, for bent / poly beams the chord)", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var arr = Fetch(da, "extract.beams", out _);
        if (arr == null) return;
        var crv = new List<Curve>(); var s = new List<Point3d?>(); var e = new List<Point3d?>(); var sec = new List<string>();
        var len = new List<double?>(); var sl = new List<double?>(); var w = new List<double?>(); var t = new List<string>(); var v = new List<Vector3d?>();
        foreach (var o in arr)
        {
            if (!Ok(o)) { crv.Add(null); s.Add(null); e.Add(null); sec.Add(null); len.Add(null); sl.Add(null); w.Add(null); t.Add(null); v.Add(null); continue; }
            var kind = o.GetProperty("kind").GetString();
            Curve c;
            if (o.GetProperty("arc").ValueKind == JsonValueKind.Object)
            {
                var a = o.GetProperty("arc");
                c = new ArcCurve(new Arc(Pt(a.GetProperty("start")), Pt(a.GetProperty("mid")), Pt(a.GetProperty("end"))));
            }
            else if (o.GetProperty("poly").ValueKind == JsonValueKind.Array)
                c = new PolylineCurve(o.GetProperty("poly").EnumerateArray().Select(Pt));
            else c = new LineCurve(Pt(o.GetProperty("start")), Pt(o.GetProperty("end")));
            crv.Add(c); s.Add(Pt(o.GetProperty("start"))); e.Add(Pt(o.GetProperty("end")));
            sec.Add(o.GetProperty("section").GetString());
            len.Add(o.GetProperty("length").GetDouble() * K); sl.Add(o.GetProperty("sysLength").GetDouble() * K);
            w.Add(o.GetProperty("weight").GetDouble()); t.Add(kind);
            v.Add(e[^1].Value - s[^1].Value);
        }
        da.SetDataList(0, crv); da.SetDataList(1, s); da.SetDataList(2, e); da.SetDataList(3, sec);
        da.SetDataList(4, len); da.SetDataList(5, sl); da.SetDataList(6, w); da.SetDataList(7, t); da.SetDataList(8, v);
    }
}

/// <summary>Dynamo: Plate.GetPhysicalLengthAndWidth / GetCircumference, plus the contour and thickness.</summary>
public class PlateGetDataComponent : ExtractComponent
{
    public PlateGetDataComponent() : base("Plate.GetPhysicalLengthAndWidth", "PlateData",
        "Contour, thickness and sizes of existing plates.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c051");

    protected override void RegisterInputParams(GH_InputParamManager p) =>
        p.AddTextParameter("steelObject", "H", "AS plate handles", GH_ParamAccess.list);

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddCurveParameter("contour", "C", "Closed contour polyline on the plate's definition plane (feeds Plate.ByPolygon; cuts and corner cuts are not included)", GH_ParamAccess.list);
        p.AddNumberParameter("thickness", "T", "Plate thickness (Rhino units)", GH_ParamAccess.list);
        p.AddPlaneParameter("plane", "Pl", "Plate definition plane: origin = first contour vertex (the reference for PlatePolycut xOffset / yOffset), Z = plate normal", GH_ParamAccess.list);
        p.AddNumberParameter("length", "L", "Physical length (Rhino units)", GH_ParamAccess.list);
        p.AddNumberParameter("width", "W", "Physical width (Rhino units)", GH_ParamAccess.list);
        p.AddNumberParameter("circumference", "Cf", "Contour perimeter (Rhino units)", GH_ParamAccess.list);
        p.AddNumberParameter("weight", "Wt", "Standard weight (kg)", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var arr = Fetch(da, "extract.plates", out _);
        if (arr == null) return;
        var c = new List<Curve>(); var t = new List<double?>(); var pl = new List<Plane?>(); var l = new List<double?>(); var w = new List<double?>(); var cf = new List<double?>(); var wt = new List<double?>();
        foreach (var o in arr)
        {
            if (!Ok(o)) { c.Add(null); t.Add(null); pl.Add(null); l.Add(null); w.Add(null); cf.Add(null); wt.Add(null); continue; }
            var pts = o.GetProperty("contour").EnumerateArray().Select(Pt).ToList(); pts.Add(pts[0]);
            c.Add(new PolylineCurve(pts));
            t.Add(o.GetProperty("thickness").GetDouble() * K);
            pl.Add(new Plane(Pt(o.GetProperty("origin")), Vc(o.GetProperty("xAxis")), Vc(o.GetProperty("yAxis"))));
            l.Add(o.GetProperty("length").GetDouble() * K); w.Add(o.GetProperty("width").GetDouble() * K);
            cf.Add(o.GetProperty("circumference").GetDouble() * K); wt.Add(o.GetProperty("weight").GetDouble());
        }
        da.SetDataList(0, c); da.SetDataList(1, t); da.SetDataList(2, pl); da.SetDataList(3, l); da.SetDataList(4, w); da.SetDataList(5, cf); da.SetDataList(6, wt);
    }
}

/// <summary>Dynamo: Beam.GetPointFromStart / GetPointFromEnd.</summary>
public class BeamGetPointFromStartComponent : ExtractComponent
{
    public BeamGetPointFromStartComponent() : base("Beam.GetPointFromStart", "BeamPt",
        "Point on the system line at a distance from the start of an existing beam (negative distance = from the end, as Beam.GetPointFromEnd).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c052");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", "AS beam handles", GH_ParamAccess.list);
        p.AddNumberParameter("distance", "D", "Distance along the system line (Rhino units). One value, one per beam, or a list for a single beam (one point per distance). Negative = measured back from the end.", GH_ParamAccess.list);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p) =>
        p.AddPointParameter("point", "P", "Point on the system line", GH_ParamAccess.list);

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var dist = new List<double>();
        if (!da.GetDataList(1, dist)) return;
        var arr = Fetch(da, "extract.beams", out var hs);
        if (arr == null) return;
        // one beam + N distances -> N points on that beam; otherwise distance has 1 value or one per beam
        if (hs.Count != 1 && dist.Count != 1 && dist.Count != hs.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "distance must have 1 value, one per beam, or any number when one beam is given."); return; }
        int n = Math.Max(hs.Count, dist.Count);
        var res = new List<Point3d?>();
        for (int i = 0; i < n; i++)
        {
            var o = arr[hs.Count == 1 ? 0 : i];
            if (!Ok(o)) { res.Add(null); continue; }
            var d = dist.Count == 1 ? dist[0] : dist[i];
            Curve c = o.GetProperty("arc").ValueKind == JsonValueKind.Object
                ? new ArcCurve(new Arc(Pt(o.GetProperty("arc").GetProperty("start")), Pt(o.GetProperty("arc").GetProperty("mid")), Pt(o.GetProperty("arc").GetProperty("end"))))
                : o.GetProperty("poly").ValueKind == JsonValueKind.Array ? new PolylineCurve(o.GetProperty("poly").EnumerateArray().Select(Pt))
                : new LineCurve(Pt(o.GetProperty("start")), Pt(o.GetProperty("end")));
            double L = c.GetLength();
            double at = d >= 0 ? d : L + d;
            if (at < -1e-9 || at > L + 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{o.GetProperty("handle").GetString()}: distance {d} is outside the system line (length {L:F3})."); res.Add(null); continue; }
            c.LengthParameter(at, out double t);
            res.Add(c.PointAt(t));
        }
        da.SetDataList(0, res);
    }
}

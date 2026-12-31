using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>2026-11-22 (user: bake Rhino / Grasshopper curves to AS, option 1, live link; no Dynamo equivalent, own name).
/// Rhino curves become plain AutoCAD entities in the Advance Steel drawing: line -> Line, arc -> Arc, circle -> Circle,
/// planar polyline / polycurve of lines and arcs -> Polyline (arcs kept), non-planar polyline -> 3D Polyline, anything
/// else -> Spline (exact NURBS). Linked: input changes redraw, deleting the component erases, Bake / BakeToAS releases.</summary>
public class CurveToAsComponent : SyncComponent
{
    public CurveToAsComponent() : base("Curve.ToAS", "CrvToAS",
        "Draw Rhino / Grasshopper curves in the Advance Steel drawing as AutoCAD entities (Line, Arc, Circle, Polyline, 3D Polyline, Spline) on a layer. " +
        "Linked like other Live Link components: changes redraw them, deleting the component erases them, Bake (or BakeToAS) keeps them as plain entities.", "Selection") { }
    public override Guid ComponentGuid => new("5b8e0c6a-cf79-4bae-b254-7a9fc1d6eb85");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("curve", "C", "Curves to draw in Advance Steel", GH_ParamAccess.list);
        p.AddTextParameter("layer", "L", "AutoCAD layer (created when missing). One value, or one per curve. Default 0.", GH_ParamAccess.list);
        p[1].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        base.RegisterOutputParams(p);
        p.AddTextParameter("kind", "K", "AutoCAD entity made for each curve: Line, Arc, Circle, Polyline, Polyline3d, Spline", GH_ParamAccess.list);
    }

    static double[] P(Point3d p, double k) => new[] { p.X * k, p.Y * k, p.Z * k };
    const double Tol = 1e-6;

    /// <summary>One curve as a server item (k = document units -> mm). Public for tests.</summary>
    public static Dictionary<string, object> ToItem(Curve c, double k, out string kind)
    {
        var d = new Dictionary<string, object>();
        double tol = Math.Max(Tol, (Rhino.RhinoDoc.ActiveDoc?.ModelAbsoluteTolerance ?? 0.001) * 0.1);
        if (c.IsLinear(tol) && !c.IsClosed)
        { kind = "Line"; d["kind"] = "line"; d["points"] = new[] { P(c.PointAtStart, k), P(c.PointAtEnd, k) }; return d; }
        if (c.TryGetCircle(out var ci, tol) && c.IsClosed)
        { kind = "Circle"; d["kind"] = "circle"; d["center"] = P(ci.Center, 1 * k); d["radius"] = ci.Radius * k; d["normal"] = new[] { ci.Normal.X, ci.Normal.Y, ci.Normal.Z }; return d; }
        if (c.TryGetArc(out var ar, tol) && !c.IsClosed)
        { kind = "Arc"; d["kind"] = "arc"; d["points"] = new[] { P(ar.StartPoint, k), P(ar.MidPoint, k), P(ar.EndPoint, k) }; return d; }
        // polylines / polycurves made only of lines and arcs
        var segs = new List<Curve>();
        if (c is PolyCurve pc) { pc.RemoveNesting(); segs.AddRange(pc.Explode()); }
        else if (c is PolylineCurve plc) segs.AddRange(plc.DuplicateSegments());
        else if (c.TryGetPolyline(out var pln)) segs.AddRange(pln.GetSegments().Select(s => (Curve)new LineCurve(s)));
        if (segs.Count > 1)
        {
            var parts = new List<(Point3d s, Point3d? mid)>(); bool ok = true;
            foreach (var s in segs)
            {
                if (s.IsLinear(tol)) parts.Add((s.PointAtStart, null));
                else if (s.TryGetArc(out var a, tol)) parts.Add((s.PointAtStart, a.MidPoint));
                else { ok = false; break; }
            }
            if (ok)
            {
                bool closed = c.IsClosed;
                var pts = parts.Select(x => x.s).ToList();
                if (!closed) pts.Add(c.PointAtEnd);
                bool planar = c.TryGetPlane(out var plane, tol);
                if (planar)
                {
                    kind = "Polyline"; d["kind"] = "lwpoly"; d["closed"] = closed;
                    d["points"] = pts.Select(x => P(x, k)).ToArray();
                    d["mids"] = parts.Select(x => x.mid.HasValue ? P(x.mid.Value, k) : null).ToArray();
                    d["normal"] = new[] { plane.Normal.X, plane.Normal.Y, plane.Normal.Z };
                    return d;
                }
                if (parts.All(x => x.mid == null))
                { kind = "Polyline3d"; d["kind"] = "poly3d"; d["closed"] = closed; d["points"] = pts.Select(x => P(x, k)).ToArray(); return d; }
            }
        }
        var nc = c.ToNurbsCurve();
        if (nc == null) throw new Exception("the curve has no NURBS form");
        // Rhino knots lack the first and last knot of the full vector AutoCAD uses: repeat the end knots once
        var kn = new List<double> { nc.Knots[0] }; for (int i = 0; i < nc.Knots.Count; i++) kn.Add(nc.Knots[i]); kn.Add(nc.Knots[nc.Knots.Count - 1]);
        kind = "Spline"; d["kind"] = "nurbs"; d["degree"] = nc.Degree; d["knots"] = kn.ToArray(); d["closed"] = nc.IsClosed;
        d["points"] = Enumerable.Range(0, nc.Points.Count).Select(i => P(nc.Points[i].Location, k)).ToArray();
        if (nc.IsRational) d["weights"] = Enumerable.Range(0, nc.Points.Count).Select(i => nc.Points[i].Weight).ToArray();
        return d;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var cs = new List<Curve>(); if (!da.GetDataList(0, cs)) return;
        var ls = new List<string>(); da.GetDataList(1, ls);
        if (ls.Count > 1 && ls.Count != cs.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"layer must have 1 value or one per curve ({cs.Count})."); return; }
        double k = Units.ToMm;
        var items = new List<Dictionary<string, object>>(); var kinds = new List<string>();
        for (int i = 0; i < cs.Count; i++)
        {
            if (cs[i] == null || !cs[i].IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"curve {i + 1} is not valid. Nothing was sent to Advance Steel."); return; }
            Dictionary<string, object> it;
            try { it = ToItem(cs[i], k, out var kd); kinds.Add(kd); }
            catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"curve {i + 1}: {ex.Message}. Nothing was sent to Advance Steel."); return; }
            it["index"] = i;
            var lay = ls.Count == 0 ? null : (ls.Count == 1 ? ls[0] : ls[i]);
            if (!string.IsNullOrWhiteSpace(lay)) it["layer"] = lay.Trim();
            items.Add(it);
        }
        Send(da, "cad.curves.sync", new { componentId = ComponentId, items });
        da.SetDataList(2, kinds);
    }
}

using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>UnFoldedBeam.* : a folded-plate beam whose cross section is a curve drawn at the start point.
/// Section frame (measured, PHASE-2.19): local x = beam direction x orientation, local y = orientation.
/// The section curve must lie in the plane through startPoint square to the beam (0.1 mm). Thickness is added on the
/// right-hand side of the curve direction (looking along the beam from the start); reverse the curve to flip it.
/// Arcs must be tangent to their neighbours: Advance Steel stores them as rounded corners.</summary>
public abstract class UnfoldedBeamBase : SyncComponent
{
    protected UnfoldedBeamBase(string name, string nick, string desc) : base(name, nick, desc, "Beams") { }
    protected int First; // index of the orientation input
    protected void AddCommon(GH_InputParamManager p)
    {
        First = p.AddVectorParameter("orientation", "Z", "Section y direction (made square to the beam; default 0,0,1). One value, or one per beam.", GH_ParamAccess.list, new Vector3d(0, 0, 1));
        p.AddPointParameter("startPoint", "S", "Beam start points (the section curve is drawn here).", GH_ParamAccess.list);
        p.AddPointParameter("endPoint", "E", "Beam end points.", GH_ParamAccess.list);
        p.AddNumberParameter("thickness", "T", "Plate thickness in Rhino units. One value, or one per beam.", GH_ParamAccess.list);
        p[p.AddTextParameter("layer", "Lay", LayerHelp, GH_ParamAccess.list)].Optional = true;
    }
    protected abstract List<Curve> Sections(IGH_DataAccess da);

    const double AngTol = 1e-4;

    /// <summary>Curve (world) -> local 2D points + corner radii. Null after an error.</summary>
    bool ToLocal(Curve crv, Point3d s, Vector3d d, Vector3d xl, Vector3d yl, double k, int i, out double[][] pts, out double[] radii)
    {
        pts = null; radii = null;
        if (crv == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: section curve is null."); return false; }
        if (crv.IsClosed) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: closed sections are not supported yet."); return false; }
        var segs = new List<Curve>();
        if (crv is PolyCurve pc) segs.AddRange(pc.Explode());
        else if (crv.TryGetPolyline(out var pl0)) for (int j = 0; j + 1 < pl0.Count; j++) segs.Add(new LineCurve(pl0[j], pl0[j + 1]));
        else segs.Add(crv);
        // expand polylines inside the polycurve
        var flat = new List<Curve>();
        foreach (var c in segs)
        {
            if (c.TryGetPolyline(out var pl) && pl.Count > 2) for (int j = 0; j + 1 < pl.Count; j++) flat.Add(new LineCurve(pl[j], pl[j + 1]));
            else flat.Add(c);
        }
        double tol = 1e-3 / k;
        var wp = new List<Point3d> { flat[0].PointAtStart }; var wr = new List<double> { 0 };
        for (int j = 0; j < flat.Count; j++)
        {
            var c = flat[j];
            bool isLine = c.IsLinear(tol);
            if (!isLine && !c.TryGetArc(out _, tol)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: section segment {j} is neither a line nor an arc."); return false; }
            if (j > 0)
            {
                var t0 = flat[j - 1].TangentAtEnd; var t1 = c.TangentAtStart;
                bool arcInvolved = !isLine || !flat[j - 1].IsLinear(tol);
                if (arcInvolved && Vector3d.VectorAngle(t0, t1) > AngTol)
                { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: arc at section segment {(isLine ? j - 1 : j)} is not tangent to its neighbour ({Vector3d.VectorAngle(t0, t1) * 180 / Math.PI:F3} deg); Advance Steel stores arcs as rounded corners."); return false; }
            }
            bool last = j == flat.Count - 1;
            if (isLine)
            {
                bool nextIsArc = !last && !flat[j + 1].IsLinear(tol);
                if (!nextIsArc) { wp.Add(c.PointAtEnd); wr.Add(0); }
            }
            else
            {
                c.TryGetArc(out var arc, tol);
                int n = (int)Math.Ceiling(arc.Angle / (Math.PI / 2) - 1e-9);
                double step = arc.Angle / n;
                for (int m = 0; m < n; m++)
                {
                    double a0 = arc.AngleDomain.T0 + m * step;
                    var mid = arc.Plane.PointAt(Math.Cos(a0 + step / 2), Math.Sin(a0 + step / 2)) - arc.Plane.Origin;
                    mid.Unitize();
                    wp.Add(arc.Center + mid * (arc.Radius / Math.Cos(step / 2))); wr.Add(arc.Radius * k);
                }
                if (last) { wp.Add(c.PointAtEnd); wr.Add(0); }
            }
        }
        var lp = new List<double[]>();
        foreach (var w in wp)
        {
            var v = w - s;
            if (Math.Abs(v * d) * k > 0.1) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: the section curve is {Math.Abs(v * d) * k:F3} mm off the plane through startPoint square to the beam; draw it at the start point."); return false; }
            lp.Add(new[] { v * xl * k, v * yl * k });
        }
        pts = lp.ToArray(); radii = wr.ToArray();
        return true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var z = new List<Vector3d>(); var s = new List<Point3d>(); var e = new List<Point3d>(); var t = new List<double>();
        if (!da.GetDataList(First, z) || !da.GetDataList(First + 1, s) || !da.GetDataList(First + 2, e) || !da.GetDataList(First + 3, t)) return;
        var secs = Sections(da);
        if (secs == null) return;
        if (s.Count != e.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"startPoint ({s.Count}) and endPoint ({e.Count}) counts differ."); return; }
        if (!GA.Counts(this, s.Count, ("section", secs.Count, false), ("orientation", z.Count, false), ("thickness", t.Count, false))) return;
        if (!LayerInput(da, s.Count, out var lay)) return;
        var k = Units.ToMm; var items = new List<UnfoldItem>();
        for (int i = 0; i < s.Count; i++)
        {
            var d = e[i] - s[i];
            if (!d.Unitize()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: startPoint and endPoint are the same."); return; }
            var zv = GA.Pick(z, i); var yl = zv - d * (zv * d);
            if (!yl.Unitize()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: orientation is zero or parallel to the beam."); return; }
            var xl = Vector3d.CrossProduct(d, yl);
            if (!ToLocal(GA.Pick(secs, i), s[i], d, xl, yl, k, i, out var pts, out var radii)) return;
            items.Add(new UnfoldItem { Index = i, Start = Units.Mm(s[i], k), End = Units.Mm(e[i], k), ZAxis = GA.V(yl), Points = pts, Radii = radii, Thickness = GA.Pick(t, i) * k, Properties = PropsFor(null, lay, i) });
        }
        Send(da, "unfoldbeams.sync", new UnfoldSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
    }
}

public class UnFoldedBeamByPolyCurveComponent : UnfoldedBeamBase
{
    public UnFoldedBeamByPolyCurveComponent() : base("UnFoldedBeam.ByPolyCurve", "UBeamPC",
        "Folded-plate beam from an open section curve (lines and tangent arcs) drawn at the start point, square to the beam. Thickness goes on the right of the curve direction.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c02c");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("polyCurve", "C", "Open section curves (lines and tangent arcs). One value, or one per beam.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<Curve> Sections(IGH_DataAccess da) { var c = new List<Curve>(); return da.GetDataList(0, c) ? c : null; }
}

public class UnFoldedBeamByArcComponent : UnfoldedBeamBase
{
    public UnFoldedBeamByArcComponent() : base("UnFoldedBeam.ByArc", "UBeamA",
        "Curved-plate beam whose section is an arc (up to 360 deg open) drawn at the start point, square to the beam.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c02d");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddArcParameter("arc", "A", "Section arcs. One value, or one per beam.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<Curve> Sections(IGH_DataAccess da)
    { var a = new List<Arc>(); return da.GetDataList(0, a) ? a.Select(x => (Curve)new ArcCurve(x)).ToList() : null; }
}

public class UnFoldedBeamByThreePointArcComponent : UnfoldedBeamBase
{
    public UnFoldedBeamByThreePointArcComponent() : base("UnFoldedBeam.ByThreePointArc", "UBeam3P",
        "Curved-plate beam whose section is the arc through three points (drawn at the start point, square to the beam).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c02e");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("startPointCurve", "A", "Arc start points.", GH_ParamAccess.list);
        p.AddPointParameter("pointOnCurve", "M", "Points on the arcs.", GH_ParamAccess.list);
        p.AddPointParameter("endPointCurve", "B", "Arc end points.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<Curve> Sections(IGH_DataAccess da)
    {
        var a = new List<Point3d>(); var m = new List<Point3d>(); var b = new List<Point3d>();
        if (!da.GetDataList(0, a) || !da.GetDataList(1, m) || !da.GetDataList(2, b)) return null;
        if (a.Count != m.Count || a.Count != b.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "startPointCurve, pointOnCurve and endPointCurve counts differ."); return null; }
        var r = new List<Curve>();
        for (int i = 0; i < a.Count; i++)
        {
            var arc = new Arc(a[i], m[i], b[i]);
            if (!arc.IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: the three points do not define an arc (collinear or coincident)."); return null; }
            r.Add(new ArcCurve(arc));
        }
        return r;
    }
}

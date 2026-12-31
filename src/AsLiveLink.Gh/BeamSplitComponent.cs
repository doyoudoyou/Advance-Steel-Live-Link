using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Phase 4.11 Beam.Split (own name; Tekla Live Link 2026 "Split Beam", Advance Steel "Split Beams" = _AstM4CommSeparateBeams).
/// Done on the Grasshopper side (user choice, 2026-11-20): each curve is split at the points and every piece becomes its own
/// beam (line -> straight, arc -> bent, polyline -> poly) through curvebeams.sync, so moving a split point rebuilds the pieces.
/// gap leaves a space at every split, half on each side (as measured on the native command: split at 2000, gap 20 -> 1990 / 2010).</summary>
public class BeamSplitComponent : SyncComponent
{
    public BeamSplitComponent() : base("Beam.Split", "BSplit",
        "Create Advance Steel beams from curves split at points (like 'Split Beams' in Advance Steel, done in Grasshopper): every piece becomes its own beam. Lines, arcs and polylines only. gap leaves a space at every split point, half on each side.",
        "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c08c");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("curve", "C", "Beam axes: open lines, arcs or polylines.", GH_ParamAccess.list);
        p.AddPointParameter("splitPoints", "P", "Split points. Each point splits every curve it lies on (within the model tolerance); a point on no curve, or at a curve end, is an error.", GH_ParamAccess.list);
        p.AddNumberParameter("gap", "Gap", "Space left at every split point, half on each side (Rhino units). Default 0.", GH_ParamAccess.item, 0);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size. One value, or one per curve.", GH_ParamAccess.list);
        p.AddVectorParameter("orientation", "Z", "Optional section orientation (default 0,0,1) for straight and poly pieces; bent pieces ignore it. One value, or one per curve.", GH_ParamAccess.list);
        p.AddTextParameter("refAxis", "Ref", "Optional reference axis (default sysSys). One value, or one per curve.", GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees. Default 0. One value, or one per curve.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p[1].Optional = true; p[2].Optional = true; p[4].Optional = true; p[5].Optional = true; p[6].Optional = true; p[7].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        base.RegisterOutputParams(p);
        p.AddCurveParameter("pieces", "Pc", "Axis of every beam piece (after the gap)", GH_ParamAccess.list);
        p.AddIntegerParameter("curveIndex", "I", "Index of the input curve each piece comes from", GH_ParamAccess.list);
    }

    /// <summary>Split every curve at the points that lie on it and pull the pieces back by gap/2 at each split. Public for tests.</summary>
    public static List<(Curve Piece, int Curve)> SplitCurves(IList<Curve> curves, IList<Point3d> pts, double gap, double tol, out string error)
    {
        error = null;
        var res = new List<(Curve, int)>();
        var used = new bool[pts.Count];
        if (gap < 0 || double.IsNaN(gap) || double.IsInfinity(gap)) { error = "gap must be 0 or more."; return null; }
        for (int i = 0; i < curves.Count; i++)
        {
            var c = curves[i];
            if (c == null || !c.IsValid) { error = $"curve #{i} is not valid."; return null; }
            if (c.IsClosed) { error = $"curve #{i} is closed; beams need an open curve."; return null; }
            double total = c.GetLength();
            var cuts = new List<(double t, double s)>();
            for (int j = 0; j < pts.Count; j++)
            {
                if (!c.ClosestPoint(pts[j], out var t) || pts[j].DistanceTo(c.PointAt(t)) > tol) continue;
                used[j] = true;
                double s = c.GetLength(new Interval(c.Domain.Min, t));
                if (s <= tol || total - s <= tol) { error = $"split point #{j} is at an end of curve #{i}."; return null; }
                cuts.Add((t, s));
            }
            cuts = cuts.OrderBy(x => x.s).ToList();
            var ts = new List<double>();
            double last = double.NegativeInfinity;
            foreach (var x in cuts) { if (x.s - last > tol) ts.Add(x.t); last = x.s; }
            var parts = ts.Count == 0 ? new[] { c.DuplicateCurve() } : c.Split(ts);
            if (parts == null || parts.Length != ts.Count + 1) { error = $"curve #{i} could not be split at {ts.Count} point(s)."; return null; }
            for (int k = 0; k < parts.Length; k++)
            {
                var part = parts[k];
                double len = part.GetLength(), a = k > 0 ? gap / 2 : 0, b = k < parts.Length - 1 ? gap / 2 : 0;
                if (len - a - b <= tol) { error = $"curve #{i}: piece {k} ({len:0.###} long) is too short for the gap."; return null; }
                if (a > 0 || b > 0)
                {
                    if (!part.LengthParameter(a, out var t0) || !part.LengthParameter(len - b, out var t1)) { error = $"curve #{i}: piece {k} could not be trimmed for the gap."; return null; }
                    part = part.Trim(t0, t1);
                    if (part == null) { error = $"curve #{i}: piece {k} could not be trimmed for the gap."; return null; }
                }
                res.Add((part, i));
            }
        }
        for (int j = 0; j < pts.Count; j++)
            if (!used[j]) { error = $"split point #{j} is not on any curve (tolerance {tol:0.####})."; return null; }
        return res;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var curves = new List<Curve>(); var pts = new List<Point3d>(); var sec = new List<string>(); var z = new List<Vector3d>();
        var rf = new List<string>(); var an = new List<double>(); var pr = new List<string>(); double gap = 0;
        if (!da.GetDataList(0, curves) || !da.GetDataList(3, sec)) return;
        da.GetDataList(1, pts); da.GetData(2, ref gap); da.GetDataList(4, z); da.GetDataList(5, rf); da.GetDataList(6, an); da.GetDataList(7, pr);
        if (!GA.Counts(this, curves.Count, ("section", sec.Count, false), ("orientation", z.Count, true), ("refAxis", rf.Count, true), ("angle", an.Count, true))) return;
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        var k = Units.ToMm;
        double modelTol = RhinoDoc.ActiveDoc?.ModelAbsoluteTolerance ?? 0.01 / k;
        var split = SplitCurves(curves, pts, gap, modelTol, out var err);
        if (split == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err + " Nothing was sent to Advance Steel."); return; }

        var pieces = new List<BeamByCurveComponent.Piece>();
        foreach (var (piece, ci) in split)
        {
            var ps = BeamByCurveComponent.Classify(piece, ci, 1.0 / k, "polyline", modelTol, out _, out var cerr);
            if (ps == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, cerr + " Nothing was sent to Advance Steel."); return; }
            if (ps.Count != 1 || ps[0].Approx) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"curve #{ci} is not a line, an arc or a polyline (use Beam.ByCurve for other curves). Nothing was sent to Advance Steel."); return; }
            pieces.Add(ps[0]);
        }
        if (z.Count > 0 && pieces.Any(x => x.Kind == "bent")) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "orientation is not applied to bent pieces.");

        var items = pieces.Select((x, i) => new CurveBeamItem
        {
            Index = i, Kind = x.Kind, Points = x.Points.Select(p => Units.Mm(p, k)).ToArray(),
            Section = GA.Pick(sec, x.Curve), RefAxis = rf.Count == 0 ? null : GA.Pick(rf, x.Curve)?.Trim(), Properties = props,
            ZAxis = z.Count == 0 || x.Kind == "bent" ? null : GA.V(GA.Pick(z, x.Curve)),
            Angle = an.Count == 0 ? 0 : GA.Pick(an, x.Curve)
        }).ToArray();
        Send(da, "curvebeams.sync", new CurveBeamSyncRequest { ComponentId = ComponentId, Items = items });
        da.SetDataList(2, split.Select(x => x.Piece));
        da.SetDataList(3, split.Select(x => x.Curve));
    }
}

using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Phase 4.2 Beam.ByCurve (own name, no Dynamo node): any Grasshopper curve -> Advance Steel beam(s).
/// Line -> straight beam; single arc -> bent beam; open polyline -> poly beam. Other curves (splines, polycurves with
/// arcs, ...) are approximated: approximation = "polyline" (default) makes one poly beam within the tolerance,
/// "arcs" splits the curve into arcs and lines and makes one straight / bent beam per segment.
/// Closed curves are refused (AS poly beams are open). One server call (curvebeams.sync), all-or-nothing.</summary>
public class BeamByCurveComponent : SyncComponent
{
    public BeamByCurveComponent() : base("Beam.ByCurve", "BeamC",
        "Create Advance Steel beams from any curve: lines become straight beams, arcs bent beams, polylines poly beams; other curves are approximated within the tolerance.",
        "Beams") { }
    public override Guid ComponentGuid => new("8a7e4c2d-1b3f-4e6a-9d5c-2f7b8e1a3c42");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("curve", "C", "Open curves, any type.", GH_ParamAccess.list);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size. One value, or one per curve.", GH_ParamAccess.list);
        p.AddNumberParameter("tolerance", "Tol", "Maximum distance between the curve and the beam axis when a curve has to be approximated (Rhino units). Default = 1 mm.", GH_ParamAccess.item);
        p.AddTextParameter("approximation", "Ap", "How to approximate curves that are not a line, an arc or a polyline: polyline (one poly beam, default) or arcs (one straight / bent beam per segment).", GH_ParamAccess.item, "polyline");
        p.AddVectorParameter("orientation", "Z", "Optional section orientation (default 0,0,1) for straight and poly beams; bent beams ignore it. One value, or one per curve.", GH_ParamAccess.list);
        p.AddTextParameter("refAxis", "Ref", "Optional reference axis (default sysSys). One value, or one per curve.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees (Advance Steel beam dialog 'Angle'; Beam.RefAxis angle output). Default 0. One value, or one per curve.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", "Optional AutoCAD layer (created when missing). One value, or one per curve (all beams of a curve). Not connected = the Advance Steel default layer.", GH_ParamAccess.list);
        p[2].Optional = true; p[3].Optional = true; p[4].Optional = true; p[5].Optional = true; p[6].Optional = true; p[7].Optional = true; p[8].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        base.RegisterOutputParams(p);
        p.AddTextParameter("kind", "K", "straight / bent / poly per beam; '(approx)' when the curve was approximated", GH_ParamAccess.list);
        p.AddIntegerParameter("curveIndex", "I", "Index of the input curve each beam comes from", GH_ParamAccess.list);
        p.AddNumberParameter("deviation", "Dev", "Maximum distance between the input curve and its beam axes (Rhino units); 0 when nothing was approximated", GH_ParamAccess.list);
    }

    /// <summary>One beam to create: kind, points (Rhino units) and the curve it came from. Public for tests.</summary>
    public record Piece(string Kind, Point3d[] Points, int Curve, bool Approx);

    /// <summary>Classify / approximate one curve. Returns null and an error when the curve cannot become a beam.</summary>
    public static List<Piece> Classify(Curve c, int idx, double tol, string mode, double modelTol, out double deviation, out string error)
    {
        deviation = 0; error = null;
        if (c == null || !c.IsValid) { error = $"curve #{idx} is not valid."; return null; }
        if (c.IsClosed) { error = $"curve #{idx} is closed; beams need an open curve (split it first)."; return null; }
        if (c.GetLength() < modelTol * 10) { error = $"curve #{idx} is too short."; return null; }
        if (c.IsLinear(modelTol)) return new() { new("straight", new[] { c.PointAtStart, c.PointAtEnd }, idx, false) };
        if (c.TryGetArc(out var arc, modelTol)) return new() { new("bent", new[] { arc.StartPoint, arc.MidPoint, arc.EndPoint }, idx, false) };
        if (c.TryGetPolyline(out var pl) && pl.Count >= 2) return new() { new("poly", pl.ToArray(), idx, false) };

        if (mode == "arcs")
        {
            var pc = c.ToArcsAndLines(tol, RhinoMath.ToRadians(1), 0, 0);
            if (pc == null) { error = $"curve #{idx} could not be split into arcs and lines."; return null; }
            var list = new List<Piece>();
            foreach (var seg in pc.Explode())
            {
                if (seg.IsLinear(modelTol)) list.Add(new("straight", new[] { seg.PointAtStart, seg.PointAtEnd }, idx, true));
                else if (seg.TryGetArc(out var a, modelTol)) list.Add(new("bent", new[] { a.StartPoint, a.MidPoint, a.EndPoint }, idx, true));
                else { error = $"curve #{idx}: a segment is neither a line nor an arc."; return null; }
            }
            deviation = Deviation(c, pc, tol);
            return list;
        }
        var plc = c.ToPolyline(tol, 0, 0, 0);
        if (plc == null || !plc.TryGetPolyline(out var apl) || apl.Count < 2) { error = $"curve #{idx} could not be approximated by a polyline."; return null; }
        deviation = Deviation(c, plc, tol);
        return new() { new(apl.Count == 2 ? "straight" : "poly", apl.ToArray(), idx, true) };
    }

    static double Deviation(Curve a, Curve b, double tol) =>
        Curve.GetDistancesBetweenCurves(a, b, Math.Max(tol / 100, 1e-6), out var max, out _, out _, out _, out _, out _) ? max : double.NaN;

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var curves = new List<Curve>(); var sec = new List<string>(); var z = new List<Vector3d>(); var rf = new List<string>(); var pr = new List<string>();
        if (!da.GetDataList(0, curves) || !da.GetDataList(1, sec)) return;
        var k = Units.ToMm;
        double tol = 1.0 / k; da.GetData(2, ref tol);
        string mode = "polyline"; da.GetData(3, ref mode); mode = (mode ?? "polyline").Trim().ToLowerInvariant();
        da.GetDataList(4, z); da.GetDataList(5, rf); da.GetDataList(6, pr);
        if (!(tol > 0)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "tolerance must be > 0."); return; }
        if (mode != "polyline" && mode != "arcs") { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "approximation must be polyline or arcs."); return; }
        if (!GA.Counts(this, curves.Count, ("section", sec.Count, false), ("orientation", z.Count, true), ("refAxis", rf.Count, true))) return;
        var an = new List<double>(); if (Params.Input.Count > 7) da.GetDataList(7, an);
        if (!GA.Counts(this, curves.Count, ("angle", an.Count, true))) return;
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, curves.Count, out var lay)) return;
        double modelTol = RhinoDoc.ActiveDoc?.ModelAbsoluteTolerance ?? 0.01 / k;

        var pieces = new List<Piece>(); var devs = new List<double>();
        for (int i = 0; i < curves.Count; i++)
        {
            var ps = Classify(curves[i], i, tol, mode, modelTol, out var dev, out var err);
            if (ps == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err + " Nothing was sent to Advance Steel."); return; }   // all-or-nothing
            pieces.AddRange(ps); devs.AddRange(ps.Select(_ => dev));
        }
        if (z.Count > 0 && pieces.Any(x => x.Kind == "bent")) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "orientation is not applied to bent beams.");
        int approx = pieces.Select(x => x.Approx ? x.Curve : -1).Where(x => x >= 0).Distinct().Count();
        if (approx > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{approx} curve(s) approximated (max deviation {devs.Max():0.###}).");

        var items = pieces.Select((x, i) => new CurveBeamItem
        {
            Index = i, Kind = x.Kind, Points = x.Points.Select(p => Units.Mm(p, k)).ToArray(),
            Section = GA.Pick(sec, x.Curve), RefAxis = rf.Count == 0 ? null : GA.Pick(rf, x.Curve)?.Trim(), Properties = PropsFor(props, lay, x.Curve),
            ZAxis = z.Count == 0 || x.Kind == "bent" ? null : GA.V(GA.Pick(z, x.Curve)),
            Angle = an.Count == 0 ? 0 : GA.Pick(an, x.Curve)
        }).ToArray();
        Send(da, "curvebeams.sync", new CurveBeamSyncRequest { ComponentId = ComponentId, Items = items });
        da.SetDataList(2, pieces.Select(x => x.Approx ? x.Kind + " (approx)" : x.Kind));
        da.SetDataList(3, pieces.Select(x => x.Curve));
        da.SetDataList(4, devs);
    }
}

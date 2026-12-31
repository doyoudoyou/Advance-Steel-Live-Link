using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Phase 4.3 Plate.ByFace (own name, no Dynamo node): Surface / Brep faces -> Advance Steel plates.
/// Each planar face becomes one plate from its outer boundary; the vertex order follows the face normal (so the
/// plate's normal matches the face's). Curved boundary edges are approximated by a polyline within the tolerance.
/// Non-planar faces are refused (whole batch). Inner loops (openings) are not cut: they are reported as a warning
/// (use PlatePolycut for openings). Uses the existing plates.sync (same server validation and read-back).</summary>
public class PlateByFaceComponent : LiveLinkComponent
{
    public PlateByFaceComponent() : base("Plate.ByFace", "PlateF",
        "Create Advance Steel plates from planar Surface / Brep faces (one plate per face, outer boundary; curved edges approximated).",
        "Plates") { }
    public override Guid ComponentGuid => new("c4d2e8a1-6f3b-4a9c-8e1d-7b5f2a9c3e64");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddBrepParameter("brep", "B", "Surfaces or Breps; every face must be planar. One plate per face.", GH_ParamAccess.list);
        p.AddNumberParameter("thickness", "T", "Plate thickness (Rhino units). One value, or one per brep.", GH_ParamAccess.list);
        p.AddNumberParameter("tolerance", "Tol", "Maximum distance between a curved boundary edge and its polyline (Rhino units). Default = 1 mm.", GH_ParamAccess.item);
        p.AddTextParameter("side", "Sd", "Which side of the face the thickness goes: normal (along the face normal, default), reverse (against it) or center (half each side). One value, or one per brep.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", "Optional AutoCAD layer (created when missing). One value, or one per brep (all plates of a brep). Not connected = the Advance Steel default layer.", GH_ParamAccess.list);
        p[2].Optional = true; p[3].Optional = true; p[4].Optional = true; p[5].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("handle", "H", "AS object handles", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per plate", GH_ParamAccess.list);
        p.AddTextParameter("face", "F", "Source of each plate as 'brep:face'", GH_ParamAccess.list);
        p.AddNumberParameter("deviation", "Dev", "Maximum distance between the face boundary and the plate outline (Rhino units); 0 when the boundary was already straight", GH_ParamAccess.list);
        p.AddIntegerParameter("openings", "O", "Inner loops (openings) of each face that were NOT cut", GH_ParamAccess.list);
    }

    /// <summary>Outer boundary of one face as an open vertex list (no closing duplicate) whose winding follows the face normal.
    /// Public for tests.</summary>
    public static Point3d[] Outline(BrepFace f, double tol, double modelTol, out double deviation, out int openings, out string error)
    {
        deviation = 0; openings = 0; error = null;
        if (!f.IsPlanar(modelTol) || !f.TryGetPlane(out var plane, modelTol)) { error = "face is not planar"; return null; }
        if (f.OrientationIsReversed) plane.Flip();
        openings = f.Loops.Count(l => l.LoopType == BrepLoopType.Inner);
        var loop = f.OuterLoop?.To3dCurve();
        if (loop == null || !loop.IsClosed) { error = "face has no closed outer boundary"; return null; }
        if (!loop.TryGetPolyline(out var pl))
        {
            var plc = loop.ToPolyline(tol, 0, 0, 0);
            if (plc == null || !plc.TryGetPolyline(out pl)) { error = "outer boundary could not be approximated by a polyline"; return null; }
            deviation = Curve.GetDistancesBetweenCurves(loop, plc, Math.Max(tol / 100, 1e-6), out var max, out _, out _, out _, out _, out _) ? max : double.NaN;
        }
        pl.CollapseShortSegments(modelTol); pl.MergeColinearSegments(RhinoMath.ToRadians(0.01), true);
        var pts = pl.ToList();
        if (pts.Count > 1 && pts[0].DistanceTo(pts[^1]) < modelTol) pts.RemoveAt(pts.Count - 1);
        if (pts.Count < 3) { error = "outer boundary has fewer than 3 vertices"; return null; }
        // winding: Newell normal must point along the face normal
        var n = Vector3d.Zero;
        for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; n += new Vector3d((a.Y - b.Y) * (a.Z + b.Z), (a.Z - b.Z) * (a.X + b.X), (a.X - b.X) * (a.Y + b.Y)); }
        if (n * plane.ZAxis < 0) pts.Reverse();
        return pts.ToArray();
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var breps = new List<Brep>(); var th = new List<double>(); var pr = new List<string>(); var sd = new List<string>();
        if (!da.GetDataList(0, breps) || !da.GetDataList(1, th)) return;
        double k = Units.ToMm;
        double tol = 1.0 / k; da.GetData(2, ref tol); da.GetDataList(3, sd); da.GetDataList(4, pr);
        if (!(tol > 0)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "tolerance must be > 0."); return; }
        if (!GA.Counts(this, breps.Count, ("thickness", th.Count, false), ("side", sd.Count, true))) return;
        sd = sd.Select(x => (x ?? "").Trim().ToLowerInvariant()).ToList();
        if (sd.Any(x => x != "normal" && x != "reverse" && x != "center")) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "side must be normal, reverse or center."); return; }
        if (th.Any(t => !(t > 0))) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "thickness must be > 0."); return; }
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, breps.Count, out var lay, "brep")) return;
        double modelTol = RhinoDoc.ActiveDoc?.ModelAbsoluteTolerance ?? 0.01 / k;

        var items = new List<PlateItem>(); var src = new List<string>(); var devs = new List<double>(); var opens = new List<int>();
        for (int b = 0; b < breps.Count; b++)
        {
            if (breps[b] == null || !breps[b].IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"brep #{b} is not valid. Nothing was sent to Advance Steel."); return; }
            for (int fi = 0; fi < breps[b].Faces.Count; fi++)
            {
                var pts = Outline(breps[b].Faces[fi], tol, modelTol, out var dev, out var op, out var err);
                if (pts == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"brep #{b} face {fi}: {err}. Nothing was sent to Advance Steel."); return; }
                // AS grows the plate along the outline's (Newell) normal = face normal; shift the outline back for reverse / center
                string side = sd.Count == 0 ? "normal" : GA.Pick(sd, b);
                double t = GA.Pick(th, b);
                if (side != "normal")
                {
                    var fn = Vector3d.Zero;
                    for (int i = 0; i < pts.Length; i++) { var a = pts[i]; var c = pts[(i + 1) % pts.Length]; fn += new Vector3d((a.Y - c.Y) * (a.Z + c.Z), (a.Z - c.Z) * (a.X + c.X), (a.X - c.X) * (a.Y + c.Y)); }
                    fn.Unitize();
                    var shift = fn * (side == "reverse" ? -t : -t / 2);
                    pts = pts.Select(x => x + shift).ToArray();
                }
                items.Add(new PlateItem { Index = items.Count, Points = pts.Select(p => Units.Mm(p, k)).ToArray(), Thickness = GA.Pick(th, b) * k, Properties = PropsFor(props, lay, b) });
                src.Add($"{b}:{fi}"); devs.Add(dev); opens.Add(op);
            }
        }
        if (opens.Sum() > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{opens.Sum()} opening(s) were not cut (outer boundary only). Use PlatePolycut for openings.");
        if (devs.Any(x => x > 0)) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{devs.Count(x => x > 0)} curved boundary(ies) approximated (max deviation {devs.Max():0.###}).");

        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return; }
        if (AsClient.Instance.VersionMismatch is string vm) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, vm);
        try
        {
            var res = AsClient.Instance.Call<SyncResult>("plates.sync", new PlateSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
            var failed = res.Items.Where(x => x.Status == "failed" || x.Status == "rolledback").ToList();
            if (failed.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Error, string.Join("; ", failed.Select(f => $"#{f.Index}: {f.Status} {f.Error}")));
            da.SetDataList(0, res.Items.Select(x => x.Handle));
            da.SetDataList(1, res.Items.Select(x => x.Status));
            Message = $"{res.Items.Count(x => x.Status == "created")}+ {res.Items.Count(x => x.Status == "updated")}~ {res.Deleted}-";
        }
        catch (AsException ex) { AddRuntimeMessage(LevelFor(ex), ex.Message); return; }
        da.SetDataList(2, src); da.SetDataList(3, devs); da.SetDataList(4, opens);
    }
}

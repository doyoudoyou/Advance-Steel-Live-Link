using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>FoldedPlate.Twisted: Advance Steel twisted folded plate between two curves (AS "Twisted folded plate",
/// native command; no .NET API). The plate starts at the start of both curves. Each change rebuilds the plate (new handle).</summary>
public class TwistedPlateComponent : SyncComponent
{
    public TwistedPlateComponent() : base("FoldedPlate.Twisted", "TwistPl",
        "Advance Steel twisted folded plate between two curves (AS command Twisted folded plate). Each change rebuilds the plate in AS (new handle), so it is slower than the other plate components.", "Plates") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c0a1");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("curveA", "A", "First edge curve (line, polyline or NURBS curve). One per plate.", GH_ParamAccess.list);
        p.AddCurveParameter("curveB", "B", "Second edge curve. One per plate. The plate starts at the start point of both curves; flip a curve to change the pairing.", GH_ParamAccess.list);
        p.AddIntegerParameter("divisions", "N", "Number of division points along the curves (AS dialog 'Number of division points'; AS default 20). A list: one value for all plates, or one per plate (trees are flattened).", GH_ParamAccess.list, 20);
        p.AddNumberParameter("thickness", "T", "Plate thickness in Rhino units (AS default 10 mm). One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("justification", "J", "Plate justification 0..1 (AS dialog: 0, 0.5, 1 are the three buttons; AS default 1). One value, or one per plate.", GH_ParamAccess.list, 1.0);
        p.AddNumberParameter("radiusFactor", "R", "AS dialog 'Radius factor' (AS default 1). One value, or one per plate.", GH_ParamAccess.list, 1.0);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddTextParameter("layer", "L", "AutoCAD layer of the plates (created when missing). One value, or one per plate. Not connected = the Advance Steel default layer for plates (Plates).", GH_ParamAccess.list);
        p.AddBooleanParameter("flip", "F", "Thickness side. The plate normal comes from the geometry only (start tangent of curveA x the line from the start of curveA to the start of curveB, right-hand rule); justification 0 puts the thickness on that side, 1 on the other. flip = True turns the normal round. The AS UCS no longer matters. One value, or one per plate.", GH_ParamAccess.list, false);
        p[3].Optional = true; p[6].Optional = true; p[7].Optional = true; p[8].Optional = true;
    }

    static TwistCurve ToTwist(Curve c, double k)
    {
        double[] P(Point3d q) => new[] { q.X * k, q.Y * k, q.Z * k };
        if (c.IsLinear(1e-6)) return new TwistCurve { Kind = "line", Points = new[] { P(c.PointAtStart), P(c.PointAtEnd) } };
        if (c.TryGetPolyline(out var pl)) return new TwistCurve { Kind = "poly", Points = pl.Select(P).ToArray() };
        var n = c.ToNurbsCurve();
        // Rhino knots omit the two outer ones; AutoCAD wants the full vector
        var kn = new List<double>(); int nk = n.Knots.Count;
        kn.Add(n.Knots[0]); for (int j = 0; j < nk; j++) kn.Add(n.Knots[j]); kn.Add(n.Knots[nk - 1]);
        return new TwistCurve
        {
            Kind = "nurbs", Degree = n.Degree,
            Points = n.Points.Select(cp => P(cp.Location)).ToArray(),
            Weights = n.IsRational ? n.Points.Select(cp => cp.Weight).ToArray() : null,
            Knots = kn.ToArray(),
        };
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var a = new List<Curve>(); var b = new List<Curve>(); var nd = new List<int>(); var th = new List<double>(); var ju = new List<double>(); var rf = new List<double>(); var pr = new List<string>();
        if (!da.GetDataList(0, a) || !da.GetDataList(1, b) || !da.GetDataList(2, nd)) return;
        da.GetDataList(3, th); da.GetDataList(4, ju); da.GetDataList(5, rf); da.GetDataList(6, pr);
        var ly = new List<string>(); if (Params.Input.Count > 7 && Params.Input[7].Name == "layer") da.GetDataList(7, ly);
        var fl = new List<bool>(); if (Params.Input.Count > 8 && Params.Input[8].Name == "flip") da.GetDataList(8, fl);
        if (a.Count != b.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"curveA ({a.Count}) and curveB ({b.Count}) counts differ."); return; }
        foreach (var (l, n) in new (System.Collections.ICollection, string)[] { (nd, "divisions"), (th, "thickness"), (ju, "justification"), (rf, "radiusFactor"), (ly, "layer"), (fl, "flip") })
            if (l.Count > 1 && l.Count != a.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{n} must have 1 value or one per plate ({a.Count}); got {l.Count}."); return; }
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        T Pick<T>(List<T> l, int i, T d) => l.Count == 0 ? d : l.Count == 1 ? l[0] : l[i];
        var k = Units.ToMm;
        var items = new TwistedPlateItem[a.Count];
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] == null || b[i] == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"plate {i}: curve is null."); return; }
            if (a[i].IsClosed || b[i].IsClosed) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"plate {i}: closed curves are not supported."); return; }
            items[i] = new TwistedPlateItem
            {
                Index = i, CurveA = ToTwist(a[i], k), CurveB = ToTwist(b[i], k),
                Divisions = Pick(nd, i, 20), Thickness = th.Count == 0 ? 10 : Pick(th, i, 0) * k,
                Justification = Pick(ju, i, 1.0), RadiusFactor = Pick(rf, i, 1.0), Properties = props,
                Layer = string.IsNullOrWhiteSpace(Pick(ly, i, (string)null)) ? null : Pick(ly, i, (string)null).Trim(),
                Flip = Pick(fl, i, false),
            };
        }
        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return; }
        if (AsClient.Instance.VersionMismatch is string vm) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, vm);
        try
        {
            // one native command per changed plate (~2 s each)
            var res = AsClient.Instance.Call<SyncResult>("twistedplates.sync", new TwistedPlateSyncRequest { ComponentId = ComponentId, Items = items }, 30000 + 15000 * items.Length);
            var failed = res.Items.Where(x => x.Status == "failed" || x.Status == "rolledback").ToList();
            if (failed.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Error, string.Join("; ", failed.Select(f => $"#{f.Index}: {f.Status} {f.Error}")));
            da.SetDataList(0, res.Items.Select(x => x.Handle));
            da.SetDataList(1, res.Items.Select(x => x.Status));
            Message = $"{res.Items.Count(x => x.Status == "created")}+ {res.Items.Count(x => x.Status == "updated")}~ {res.Deleted}-";
        }
        catch (AsException ex) { AddRuntimeMessage(LevelFor(ex), ex.Message); }
    }
}

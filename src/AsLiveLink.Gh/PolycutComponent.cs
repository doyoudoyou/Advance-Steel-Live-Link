using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

public class PlatePolycutFromPolyCurveComponent : SyncComponent
{
    public PlatePolycutFromPolyCurveComponent() : base("PlatePolycut.FromPolyCurve", "PCut",
        "Cut a closed polygon out of a plate (Advance Steel PlateContourNotch). The curve is projected onto the plate along its normal and may cross the plate edge (makes a notch).", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c00f");
    protected override bool LockAfterBake => true;

    // Polygon cuts have no display entity; select the plates instead.
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of plates (handle output of a plate component). One value, or one per curve.", GH_ParamAccess.list);
        p.AddCurveParameter("polyCurve", "C", "Closed polylines (straight segments only; arcs and circles are not supported yet). Must lie in a plane parallel to the plate.", GH_ParamAccess.list);
        p.AddVectorParameter("lengthVec", "V", "Optional length direction of the cut feature (as Dynamo). Default: first polygon edge. No effect on the cut shape was observed.", GH_ParamAccess.list);
        p[2].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var crv = new List<Curve>(); var lv = new List<Vector3d>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, crv)) return;
        da.GetDataList(2, lv);
        int n = Math.Max(el.Count, crv.Count);
        if (el.Count != 1 && el.Count != n) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"element must have 1 value or one per curve ({n})."); return; }
        if (crv.Count != 1 && crv.Count != n) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve must have 1 value or one per plate ({n})."); return; }
        if (lv.Count > 1 && lv.Count != n) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"lengthVec must have 0, 1 or {n} values."); return; }
        var k = Units.ToMm;
        var items = new List<PolycutItem>();
        for (int i = 0; i < n; i++)
        {
            var c = crv.Count == 1 ? crv[0] : crv[i];
            if (c == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve {i} is null."); return; }
            if (!c.TryGetPolyline(out Polyline pl)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve {i} is not a polyline (straight segments only; arcs and circles are not supported yet - use a Polygon instead)."); return; }
            if (!pl.IsClosed) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve {i} is not closed."); return; }
            var pts = pl.Take(pl.Count - 1).Select(p => new[] { p.X * k, p.Y * k, p.Z * k }).ToArray();
            var v = lv.Count == 0 ? (Vector3d?)null : lv.Count == 1 ? lv[0] : lv[i];
            items.Add(new PolycutItem { Index = i, Plate = (el.Count == 1 ? el[0] : el[i])?.Trim(), Points = pts, LengthVec = v == null ? null : new[] { v.Value.X, v.Value.Y, v.Value.Z } });
        }
        Send(da, "polycuts.sync", new PolycutSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
    }
}

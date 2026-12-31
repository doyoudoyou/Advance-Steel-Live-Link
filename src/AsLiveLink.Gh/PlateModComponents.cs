using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Phase 3.8: modify existing plates (no Dynamo equivalent; names follow Dynamo's Beam.Set... pattern).
/// Deleting the component restores the original value; Bake keeps it (component locks).</summary>
public abstract class PlateModBase : SyncComponent
{
    protected PlateModBase(string name, string nick, string desc) : base(name, nick, desc + " Works on existing plates (not on plates created by a Live Link component). Deleting this component restores the original; Bake keeps the change.", "Modify") { }
    protected override bool LockAfterBake => true;
    protected abstract string Field { get; }
    protected void SendItems(IGH_DataAccess da, List<string> hs, Func<int, PlateModItem, PlateModItem> fill) =>
        Send(da, "platemod.sync", new PlateModSyncRequest
        {
            ComponentId = ComponentId, Field = Field,
            Items = hs.Select((h, i) => fill(i, new PlateModItem { Index = i, Handle = h?.Trim() })).ToArray()
        });
}

public class PlateSetPolygonContourComponent : PlateModBase
{
    public PlateSetPolygonContourComponent() : base("Plate.SetPolygonContour", "SetContour", "Replace the outer contour of existing plates. The polygon must lie on the plate's plane and not cross itself; with vertex cuts it must keep the vertex count; connected bolts / anchors / studs / welds must stay on the plate.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c073");
    protected override string Field => "contour";
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", "AS handles of existing plates", GH_ParamAccess.list);
        p.AddCurveParameter("polygon", "P", "Closed polylines on each plate's plane. One value, or one per plate.", GH_ParamAccess.list);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>(); var cs = new List<Curve>();
        if (!da.GetDataList(0, hs) || !da.GetDataList(1, cs)) return;
        if (cs.Count != 1 && cs.Count != hs.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "polygon must have 1 value or one per plate."); return; }
        var k = Units.ToMm; var polys = new List<double[][]>();
        for (int i = 0; i < cs.Count; i++)
        {
            if (cs[i] == null || !cs[i].TryGetPolyline(out var pl)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polygon #{i} is not a polyline (straight segments only)."); return; }
            if (!pl.IsClosed) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polygon #{i} is not closed."); return; }
            var pts = pl.Select(q => Units.Mm(q, k)).ToList(); pts.RemoveAt(pts.Count - 1);
            polys.Add(pts.ToArray());
        }
        SendItems(da, hs, (i, it) => { it.Points = polys.Count == 1 ? polys[0] : polys[i]; return it; });
    }
}

public class PlateSetThicknessComponent : PlateModBase
{
    public PlateSetThicknessComponent() : base("Plate.SetThickness", "SetThick", "Change the thickness of existing plates (> 0).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c074");
    protected override string Field => "thickness";
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", "AS handles of existing plates", GH_ParamAccess.list);
        p.AddNumberParameter("thickness", "T", "New thickness (Rhino units, > 0). One value, or one per plate.", GH_ParamAccess.list);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>(); var t = new List<double>();
        if (!da.GetDataList(0, hs) || !da.GetDataList(1, t)) return;
        if (t.Count != 1 && t.Count != hs.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "thickness must have 1 value or one per plate."); return; }
        var k = Units.ToMm;
        SendItems(da, hs, (i, it) => { it.Thickness = (t.Count == 1 ? t[0] : t[i]) * k; return it; });
    }
}

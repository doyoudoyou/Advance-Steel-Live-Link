using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

public class BeamPlaneCutComponent : SyncComponent
{
    protected override bool LockAfterBake => true;
    public BeamPlaneCutComponent() : base("BeamPlaneCut.ByCS", "PCut", "Cut a straight beam with a plane (Advance Steel BeamShortening). The side the plane Z axis points to is removed.", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c00a");

    // Cut features have no display entity; select the beams instead.
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams (handle output of a beam component)", GH_ParamAccess.list);
        p.AddPlaneParameter("coordinateSystem", "CS", "Cut plane; the side its Z axis points to is removed. One value, or one per beam.", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var cs = new List<Plane>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, cs)) return;
        if (cs.Count != 1 && cs.Count != el.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"coordinateSystem must have 1 value or one per beam ({el.Count})."); return; }
        var k = Units.ToMm;
        var items = el.Select((h, i) =>
        {
            var pl = cs.Count == 1 ? cs[0] : cs[i];
            return new PlaneCutItem { Index = i, Beam = h?.Trim(), Point = Units.Mm(pl.Origin, k), Normal = new[] { pl.ZAxis.X, pl.ZAxis.Y, pl.ZAxis.Z } };
        }).ToArray();
        Send(da, "planecuts.sync", new PlaneCutSyncRequest { ComponentId = ComponentId, Items = items });
    }
}


/// <summary>Dynamo BeamPlaneCut.ByStartValue / ByEndValue: cut a length off one end, square to the beam axis.</summary>
public abstract class BeamPlaneCutByValueComponent : SyncComponent
{
    protected override bool LockAfterBake => true;
    readonly string _end;
    protected BeamPlaneCutByValueComponent(string name, string nick, string end)
        : base(name, nick, $"Cut a length off the {end} of a straight beam, square to the beam axis (Advance Steel BeamShortening).", "Features") { _end = end; }

    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams (handle output of a beam component)", GH_ParamAccess.list);
        p.AddNumberParameter("shorteningLength", "L", $"Length removed from the {_end} (Rhino units). One value, or one per beam.", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var len = new List<double>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, len)) return;
        if (len.Count != 1 && len.Count != el.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"shorteningLength must have 1 value or one per beam ({el.Count})."); return; }
        var k = Units.ToMm;
        var items = el.Select((h, i) => new PlaneCutItem { Index = i, Beam = h?.Trim(), End = _end, Length = (len.Count == 1 ? len[0] : len[i]) * k }).ToArray();
        Send(da, "planecuts.sync", new PlaneCutSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class BeamPlaneCutByStartValueComponent : BeamPlaneCutByValueComponent
{
    public BeamPlaneCutByStartValueComponent() : base("BeamPlaneCut.ByStartValue", "PCutS", "start") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c00b");
}

public class BeamPlaneCutByEndValueComponent : BeamPlaneCutByValueComponent
{
    public BeamPlaneCutByEndValueComponent() : base("BeamPlaneCut.ByEndValue", "PCutE", "end") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c00c");
}

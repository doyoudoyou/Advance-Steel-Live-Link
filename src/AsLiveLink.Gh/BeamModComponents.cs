using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Phase 3.6: modify existing beams (Dynamo Beam.SetSystemLineStartPoint / SetSystemLineEndPoint / SetSection).
/// Deleting the component restores the original value; Bake keeps it (component locks).</summary>
public abstract class BeamModBase : SyncComponent
{
    protected BeamModBase(string name, string nick, string desc) : base(name, nick, desc + " Works on existing beams (not on beams created by a Live Link component). Deleting this component restores the original; Bake keeps the change.", "Modify") { }
    protected override bool LockAfterBake => true;
    protected abstract string Field { get; }

    protected void SendItems(IGH_DataAccess da, List<string> hs, Func<int, BeamModItem, BeamModItem> fill) =>
        Send(da, "beammod.sync", new BeamModSyncRequest
        {
            ComponentId = ComponentId, Field = Field,
            Items = hs.Select((h, i) => fill(i, new BeamModItem { Index = i, Handle = h?.Trim() })).ToArray()
        });
}

public abstract class BeamModPointBase : BeamModBase
{
    protected BeamModPointBase(string name, string nick, string desc) : base(name, nick, desc) { }
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", "AS handles of existing straight beams. Bolts / anchors on this beam only and shear studs move with the beam (pivoting about the end that does not move); bolts through other parts, welds and Live Link connectors block the move, as do connectors that would end up past the beam end", GH_ParamAccess.list);
        p.AddPointParameter("point", "P", "New point. One value, or one per beam.", GH_ParamAccess.list);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>(); var pts = new List<Point3d>();
        if (!da.GetDataList(0, hs) || !da.GetDataList(1, pts)) return;
        if (pts.Count != 1 && pts.Count != hs.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "point must have 1 value or one per beam."); return; }
        var k = Units.ToMm;
        SendItems(da, hs, (i, it) => { it.Point = Units.Mm(pts.Count == 1 ? pts[0] : pts[i], k); return it; });
    }
}

public class BeamSetSystemLineStartPointComponent : BeamModPointBase
{
    public BeamSetSystemLineStartPointComponent() : base("Beam.SetSystemLineStartPoint", "SetStart", "Move the system line start point of existing straight beams.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c070");
    protected override string Field => "start";
}

public class BeamSetSystemLineEndPointComponent : BeamModPointBase
{
    public BeamSetSystemLineEndPointComponent() : base("Beam.SetSystemLineEndPoint", "SetEnd", "Move the system line end point of existing straight beams.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c071");
    protected override string Field => "end";
}

public class BeamSetSectionComponent : BeamModBase
{
    public BeamSetSectionComponent() : base("Beam.SetSection", "SetSec", "Change the section of existing straight, bent or poly beams. Unknown sections are refused (Advance Steel itself accepts any name and produces a broken beam).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c072");
    protected override string Field => "section";
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("beamElement", "H", "AS handles of existing beams", GH_ParamAccess.list);
        p.AddTextParameter("sectionName", "Sec", "Full section string Type#@§@#Size. One value, or one per beam.", GH_ParamAccess.list);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>(); var sec = new List<string>();
        if (!da.GetDataList(0, hs) || !da.GetDataList(1, sec)) return;
        if (sec.Count != 1 && sec.Count != hs.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "sectionName must have 1 value or one per beam."); return; }
        SendItems(da, hs, (i, it) => { it.Section = sec.Count == 1 ? sec[0] : sec[i]; return it; });
    }
}

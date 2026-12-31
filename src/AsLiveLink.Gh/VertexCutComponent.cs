using AsLiveLink.Contracts;
using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

/// <summary>Shared solve for the two PlateVertexCut components.</summary>
public abstract class PlateVertexCutComponent : SyncComponent
{
    protected PlateVertexCutComponent(string name, string nick, string desc) : base(name, nick, desc, "Features") { }
    protected override bool LockAfterBake => true;

    // Corner features have no display entity; select the plates instead.
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected const string CornerHelp = "Corner number, 0-based, in the order the plate polygon vertices were given (one value, or one per plate). Only the outer contour of a flat plate; folded plates are not supported.";

    protected void Run(IGH_DataAccess da, List<string> el, List<int> corner, Func<int, VertexCutItem> make)
    {
        if (corner.Count != 1 && corner.Count != el.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"cornerIndex must have 1 value or one per plate ({el.Count})."); return; }
        var items = el.Select((h, i) => { var it = make(i); it.Index = i; it.Plate = h?.Trim(); it.Corner = corner.Count == 1 ? corner[0] : corner[i]; return it; }).ToArray();
        Send(da, "vertexcuts.sync", new VertexCutSyncRequest { ComponentId = ComponentId, Items = items });
    }

    protected bool Same(string name, int n, int plates)
    {
        if (n == 1 || n == plates) return true;
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per plate ({plates})."); return false;
    }
}

public class PlateVertexCutByChamferComponent : PlateVertexCutComponent
{
    public PlateVertexCutByChamferComponent() : base("PlateVertexCut.ByChamfer", "VCutC", "Straight corner cut on a plate (Advance Steel PlateFeatVertFillet, straight). length1 and length2 are measured along the two edges at the corner.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c00d");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of plates (handle output of a plate component)", GH_ParamAccess.list);
        p.AddNumberParameter("length1", "L1", "Chamfer length 1 (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("length2", "L2", "Chamfer length 2 (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        p.AddIntegerParameter("cornerIndex", "C", CornerHelp, GH_ParamAccess.list, 0);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var l1 = new List<double>(); var l2 = new List<double>(); var ci = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, l1) || !da.GetDataList(2, l2) || !da.GetDataList(3, ci)) return;
        if (!Same("length1", l1.Count, el.Count) || !Same("length2", l2.Count, el.Count)) return;
        var k = Units.ToMm;
        Run(da, el, ci, i => new VertexCutItem { Type = "chamfer", Length1 = (l1.Count == 1 ? l1[0] : l1[i]) * k, Length2 = (l2.Count == 1 ? l2[0] : l2[i]) * k });
    }
}

public class PlateVertexCutByRadiusComponent : PlateVertexCutComponent
{
    public PlateVertexCutByRadiusComponent() : base("PlateVertexCut.ByRadius", "VCutR", "Rounded corner on a plate (Advance Steel PlateFeatVertFillet). filletType 0 = convex (rounded outward), 1 = concave (quarter-circle notch).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c00e");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of plates (handle output of a plate component)", GH_ParamAccess.list);
        p.AddNumberParameter("radius", "R", "Fillet radius (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        p.AddIntegerParameter("filletType", "T", "0 = convex, 1 = concave (as Dynamo). One value, or one per plate.", GH_ParamAccess.list, 0);
        p.AddIntegerParameter("cornerIndex", "C", CornerHelp, GH_ParamAccess.list, 0);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var rad = new List<double>(); var ft = new List<int>(); var ci = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, rad) || !da.GetDataList(2, ft) || !da.GetDataList(3, ci)) return;
        if (!Same("radius", rad.Count, el.Count) || !Same("filletType", ft.Count, el.Count)) return;
        foreach (var t in ft)
            if (t != 0 && t != 1) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"filletType must be 0 (convex) or 1 (concave), got {t}."); return; }
        var k = Units.ToMm;
        Run(da, el, ci, i => new VertexCutItem { Type = (ft.Count == 1 ? ft[0] : ft[i]) == 0 ? "convex" : "concave", Radius = (rad.Count == 1 ? rad[0] : rad[i]) * k });
    }
}

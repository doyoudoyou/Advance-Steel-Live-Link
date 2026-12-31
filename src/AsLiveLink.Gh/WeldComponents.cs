using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Shared inputs/solve for WeldPoint.ByPoint and WeldLine.ByPolyCurve (Dynamo names).
/// objectsToConnect is a flat list of AS handles shared by every weld of the component.</summary>
public abstract class WeldComponentBase : SyncComponent
{
    protected WeldComponentBase(string name, string nick, string desc) : base(name, nick, desc, "Welds") { }

    protected void AddCommonInputs(GH_InputParamManager p)
    {
        p.AddTextParameter("objectsToConnect", "Obj", "AS handles of the beams / plates to weld (at least 2; every weld connects all of them). Every weld point must lie at each part (within 1 mm of its bounding box).", GH_ParamAccess.list);
        p.AddIntegerParameter("connectionType", "Type", "0 = on site, 2 = in shop (as Dynamo; default 2).", GH_ParamAccess.item, 2);
    }

    protected bool ReadCommon(IGH_DataAccess da, int first, out string[] objs, out string loc)
    {
        objs = null; loc = null;
        var o = new List<string>();
        if (!da.GetDataList(first, o)) return false;
        int t = 2; da.GetData(first + 1, ref t);
        if (t != 0 && t != 2) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"connectionType must be 0 (on site) or 2 (in shop), got {t}."); return false; }
        objs = o.Select(x => x?.Trim()).ToArray(); loc = t == 0 ? "onSite" : "inShop";
        return true;
    }
}

public class WeldPointComponent : WeldComponentBase
{
    public WeldPointComponent() : base("WeldPoint.ByPoint", "WeldP", "Create Advance Steel weld points connecting beams / plates. Welds have no body; check them in AS by their connections.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c01b");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("point", "P", "Weld point locations (one weld per point).", GH_ParamAccess.list);
        AddCommonInputs(p);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var pts = new List<Point3d>();
        if (!da.GetDataList(0, pts) || !ReadCommon(da, 1, out var objs, out var loc)) return;
        var k = Units.ToMm;
        var items = pts.Select((p, i) => new WeldItem { Index = i, Kind = "point", Points = new[] { Units.Mm(p, k) }, ConnectTo = objs, Location = loc }).ToArray();
        Send(da, "welds.sync", new WeldSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class WeldLineComponent : WeldComponentBase
{
    public WeldLineComponent() : base("WeldLine.ByPolyCurve", "WeldL", "Create Advance Steel weld lines along polylines, connecting beams / plates. Closed curves make closed weld lines. Welds have no body.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c01c");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("polyCurve", "C", "Weld paths: lines or polylines (straight segments only). One weld line per curve.", GH_ParamAccess.list);
        AddCommonInputs(p);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var crv = new List<Curve>();
        if (!da.GetDataList(0, crv) || !ReadCommon(da, 1, out var objs, out var loc)) return;
        var k = Units.ToMm;
        var items = new List<WeldItem>();
        for (int i = 0; i < crv.Count; i++)
        {
            var c = crv[i];
            if (c == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve {i} is null."); return; }
            if (!c.TryGetPolyline(out Polyline pl)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve {i} is not a line or polyline (arcs are not supported yet)."); return; }
            bool closed = pl.IsClosed;
            var vs = (closed ? pl.Take(pl.Count - 1) : pl).Select(p => Units.Mm(p, k)).ToArray();
            items.Add(new WeldItem { Index = i, Kind = "line", Points = vs, Closed = closed, ConnectTo = objs, Location = loc });
        }
        Send(da, "welds.sync", new WeldSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
    }
}

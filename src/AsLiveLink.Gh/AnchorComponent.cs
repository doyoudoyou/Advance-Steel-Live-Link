using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

public class RectangularAnchorPatternComponent : SyncComponent
{
    public RectangularAnchorPatternComponent() : base("RectangularAnchorPattern.AtCentrePoint", "Anchor",
        "Rectangular anchor bolt pattern centred on a point, through base plates / beams. Optional anchor diameter / length / standard / grade; empty = Advance Steel defaults (M20 x 300 holding-down bolt in the GBR template).", "Bolts") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c01d");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("connectionPoint", "P", "Pattern centre (one pattern per point).", GH_ParamAccess.list);
        p.AddPlaneParameter("boltCS", "CS", "Pattern orientation: X and Y axes give the grid directions. One value, or one per point.", GH_ParamAccess.list, Plane.WorldXY);
        p.AddIntegerParameter("noOfBoltsX", "Nx", "Anchors along X. One value, or one per point.", GH_ParamAccess.list, 2);
        p.AddIntegerParameter("noOfBoltsY", "Ny", "Anchors along Y. One value, or one per point.", GH_ParamAccess.list, 2);
        p.AddNumberParameter("spacingX", "Dx", "Spacing along X (Rhino units). Not a Dynamo input (Dynamo sets it through additional parameters). One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("spacingY", "Dy", "Spacing along Y (Rhino units). Not a Dynamo input. One value, or one per point.", GH_ParamAccess.list);
        p.AddTextParameter("objectsToConnect", "Obj", "AS handles of the parts the anchors go through (at least 1). Every anchor must fall on every part.", GH_ParamAccess.list);
        p.AddIntegerParameter("boltConnectionType", "Type", "0 = on site, 1 = site drill, 2 = in shop (as Dynamo; default 2).", GH_ParamAccess.item, 2);
        sizeFirst = AddAnchorSize(p);
    }
    int sizeFirst;

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var pt = new List<Point3d>(); var cs = new List<Plane>(); var nx = new List<int>(); var ny = new List<int>();
        var dx = new List<double>(); var dy = new List<double>(); var obj = new List<string>(); int t = 2;
        if (!da.GetDataList(0, pt) || !da.GetDataList(1, cs) || !da.GetDataList(2, nx) || !da.GetDataList(3, ny)
            || !da.GetDataList(4, dx) || !da.GetDataList(5, dy) || !da.GetDataList(6, obj)) return;
        da.GetData(7, ref t);
        var sz = GetAnchorSize(da, sizeFirst);
        foreach (var (name, n) in new[] { ("boltCS", cs.Count), ("noOfBoltsX", nx.Count), ("noOfBoltsY", ny.Count), ("spacingX", dx.Count), ("spacingY", dy.Count) })
            if (n != 1 && n != pt.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per point ({pt.Count})."); return; }
        var k = Units.ToMm;
        T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
        var items = pt.Select((p, i) =>
        {
            var pl = Pick(cs, i);
            return new AnchorItem
            {
                Index = i, Origin = Units.Mm(p, k), XDir = new[] { pl.XAxis.X, pl.XAxis.Y, pl.XAxis.Z }, YDir = new[] { pl.YAxis.X, pl.YAxis.Y, pl.YAxis.Z },
                Nx = Pick(nx, i), Ny = Pick(ny, i), Dx = Pick(dx, i) * k, Dy = Pick(dy, i) * k, Location = t,
                ConnectTo = obj.Select(x => x?.Trim()).ToArray(), Diameter = sz.d, Length = sz.l, Standard = sz.std, Grade = sz.gr
            };
        }).ToArray();
        Send(da, "anchors.sync", new AnchorSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

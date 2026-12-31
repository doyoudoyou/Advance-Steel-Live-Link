using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

public class RectangularBoltPatternComponent : SyncComponent
{
    public RectangularBoltPatternComponent() : base("RectangularBoltPattern.AtCentrePoint", "RBolt", "Create rectangular bolt patterns centred on a plane origin. Standalone patterns (not attached to parts).", "Bolts") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c006");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPlaneParameter("plane", "Pl", "Pattern centre (origin) and orientation: spacing Dx runs along plane X, Dy along plane Y", GH_ParamAccess.list);
        p.AddIntegerParameter("nx", "Nx", "Bolts along X (>= 1). One value, or one per plane.", GH_ParamAccess.list);
        p.AddIntegerParameter("ny", "Ny", "Bolts along Y (>= 1). One value, or one per plane.", GH_ParamAccess.list);
        p.AddNumberParameter("dx", "Dx", "Spacing along X (Rhino units). One value, or one per plane.", GH_ParamAccess.list);
        p.AddNumberParameter("dy", "Dy", "Spacing along Y (Rhino units). One value, or one per plane.", GH_ParamAccess.list);
        p.AddNumberParameter("diameter", "D", "Bolt diameter (Rhino units). One value, or one per plane.", GH_ParamAccess.list);
        p.AddTextParameter("connectTo", "Co", "Optional AS handles (from beam/plate components) to connect to. Every bolt must fall on every part, otherwise the whole batch is rejected.", GH_ParamAccess.list);
        p.AddTextParameter("location", "Loc", "Optional: onSite, siteDrill or inShop (default inShop).", GH_ParamAccess.item);
        p[6].Optional = true; p[7].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var pl = new List<Plane>(); var nx = new List<int>(); var ny = new List<int>();
        var dx = new List<double>(); var dy = new List<double>(); var dia = new List<double>();
        if (!da.GetDataList(0, pl) || !da.GetDataList(1, nx) || !da.GetDataList(2, ny) || !da.GetDataList(3, dx) || !da.GetDataList(4, dy) || !da.GetDataList(5, dia)) return;
        var co = new List<string>(); da.GetDataList(6, co);
        string loc = null; da.GetData(7, ref loc);
        foreach (var (name, n) in new[] { ("nx", nx.Count), ("ny", ny.Count), ("dx", dx.Count), ("dy", dy.Count), ("diameter", dia.Count) })
            if (n != 1 && n != pl.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per plane ({pl.Count})."); return; }
        var k = Units.ToMm;
        T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
        double[] Vec(Vector3d v) => new[] { v.X, v.Y, v.Z };
        var items = pl.Select((p, i) => new BoltRectItem
        {
            Index = i, Origin = Units.Mm(p.Origin, k), XDir = Vec(p.XAxis), YDir = Vec(p.YAxis),
            Nx = Pick(nx, i), Ny = Pick(ny, i), Dx = Pick(dx, i) * k, Dy = Pick(dy, i) * k, Diameter = Pick(dia, i) * k,
            ConnectTo = co.Count > 0 ? co.ToArray() : null, Location = string.IsNullOrWhiteSpace(loc) ? null : loc
        }).ToArray();
        Send(da, "boltrects.sync", new BoltRectSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

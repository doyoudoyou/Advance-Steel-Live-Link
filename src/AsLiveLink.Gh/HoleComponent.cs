using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

public class PlateHolesRectComponent : SyncComponent
{
    protected override bool LockAfterBake => true;
    public PlateHolesRectComponent() : base("PlateHoles.RectHoleByCS", "Holes", "Rectangular pattern of round through-holes in a plate (Advance Steel ConnectionHolePlate). The plane must be parallel to the plate; its origin is projected onto the plate and its X axis gives the pattern direction.", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c008");

    // Hole features are selected through the plates they cut.
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of the plates (handle output of a plate component)", GH_ParamAccess.list);
        p.AddPlaneParameter("coordinateSystem", "CS", "Pattern plane, parallel to the plate. One value, or one per plate.", GH_ParamAccess.list);
        p.AddIntegerParameter("noOfHolesX", "Nx", "Number of holes along the plane X axis. One value, or one per plate.", GH_ParamAccess.list, 2);
        p.AddIntegerParameter("noOfHolesY", "Ny", "Number of holes along the plane Y axis. One value, or one per plate.", GH_ParamAccess.list, 2);
        p.AddNumberParameter("spacingBoltsX", "Dx", "Hole spacing along X (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("spacingBoltsY", "Dy", "Hole spacing along Y (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("diameterHole", "D", "Hole diameter (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var cs = new List<Plane>(); var nx = new List<int>(); var ny = new List<int>();
        var dx = new List<double>(); var dy = new List<double>(); var dia = new List<double>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, cs) || !da.GetDataList(2, nx) || !da.GetDataList(3, ny)
            || !da.GetDataList(4, dx) || !da.GetDataList(5, dy) || !da.GetDataList(6, dia)) return;
        foreach (var (name, n) in new[] { ("coordinateSystem", cs.Count), ("noOfHolesX", nx.Count), ("noOfHolesY", ny.Count), ("spacingBoltsX", dx.Count), ("spacingBoltsY", dy.Count), ("diameterHole", dia.Count) })
            if (n != 1 && n != el.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per plate ({el.Count})."); return; }
        var k = Units.ToMm;
        T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
        var items = el.Select((h, i) =>
        {
            var pl = Pick(cs, i);
            return new HoleRectItem
            {
                Index = i, Plate = h?.Trim(),
                Origin = Units.Mm(pl.Origin, k), XAxis = new[] { pl.XAxis.X, pl.XAxis.Y, pl.XAxis.Z }, Normal = new[] { pl.ZAxis.X, pl.ZAxis.Y, pl.ZAxis.Z },
                Nx = Pick(nx, i), Ny = Pick(ny, i), Dx = Pick(dx, i) * k, Dy = Pick(dy, i) * k, Diameter = Pick(dia, i) * k
            };
        }).ToArray();
        Send(da, "holes.sync", new HoleRectSyncRequest { ComponentId = ComponentId, Items = items });
    }
}


public class PlateHolesCircleComponent : SyncComponent
{
    protected override bool LockAfterBake => true;
    public PlateHolesCircleComponent() : base("PlateHoles.CircularHoleByCS", "CHoles", "Circular pattern of round through-holes in a plate (Advance Steel ConnectionHolePlate + CircleArranger). The plane must be parallel to the plate; its origin (projected onto the plate) is the circle centre.", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c009");

    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of the plates (handle output of a plate component)", GH_ParamAccess.list);
        p.AddPlaneParameter("coordinateSystem", "CS", "Pattern plane, parallel to the plate; origin = circle centre. One value, or one per plate.", GH_ParamAccess.list);
        p.AddIntegerParameter("noOfHolesX", "N", "Number of holes on the circle. One value, or one per plate.", GH_ParamAccess.list, 6);
        p.AddNumberParameter("radius", "R", "Circle radius (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("diameterHole", "D", "Hole diameter (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var cs = new List<Plane>(); var nx = new List<int>(); var rad = new List<double>(); var dia = new List<double>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, cs) || !da.GetDataList(2, nx) || !da.GetDataList(3, rad) || !da.GetDataList(4, dia)) return;
        foreach (var (name, n) in new[] { ("coordinateSystem", cs.Count), ("noOfHolesX", nx.Count), ("radius", rad.Count), ("diameterHole", dia.Count) })
            if (n != 1 && n != el.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per plate ({el.Count})."); return; }
        var k = Units.ToMm;
        T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
        var items = el.Select((h, i) =>
        {
            var pl = Pick(cs, i);
            return new HoleRectItem
            {
                Index = i, Plate = h?.Trim(), Pattern = "circle",
                Origin = Units.Mm(pl.Origin, k), XAxis = new[] { pl.XAxis.X, pl.XAxis.Y, pl.XAxis.Z }, Normal = new[] { pl.ZAxis.X, pl.ZAxis.Y, pl.ZAxis.Z },
                Nx = Pick(nx, i), Ny = 1, Radius = Pick(rad, i) * k, Diameter = Pick(dia, i) * k
            };
        }).ToArray();
        Send(da, "holes.sync", new HoleRectSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

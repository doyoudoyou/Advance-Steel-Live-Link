using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

public class RectangularShearStudsPatternComponent : SyncComponent
{
    public RectangularShearStudsPatternComponent() : base("RectangularShearStudsPattern.AtCentrePoint", "Studs",
        "Rectangular pattern of shear studs welded to a beam or plate face. The pattern is centred on the point; studs point along the plane normal (Z).", "Bolts") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c01e");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("connectionPoint", "P", "Pattern centre on the part face (one pattern per point).", GH_ParamAccess.list);
        p.AddPlaneParameter("shearStudCS", "CS", "Orientation: X / Y = grid directions, Z = stud direction (out of the face). One value, or one per point.", GH_ParamAccess.list, Plane.WorldXY);
        p.AddTextParameter("objectToConnect", "Obj", "AS handle of the beam / plate the studs stand on. One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("studLength", "L", "Stud length (Rhino units). One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("studDiameter", "D", "Stud diameter (Rhino units). One value, or one per point.", GH_ParamAccess.list);
        p.AddIntegerParameter("noOfShearStudsX", "Nx", "Studs along X. One value, or one per point.", GH_ParamAccess.list, 2);
        p.AddIntegerParameter("noOfShearStudsY", "Ny", "Studs along Y. One value, or one per point.", GH_ParamAccess.list, 2);
        p.AddNumberParameter("studSpacingX", "Dx", "Spacing along X (Rhino units). One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("studSpacingY", "Dy", "Spacing along Y (Rhino units). One value, or one per point.", GH_ParamAccess.list);
        p.AddIntegerParameter("shearStudConnectionType", "Type", "0 = on site, 2 = in shop (as Dynamo; default 2).", GH_ParamAccess.item, 2);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var pt = new List<Point3d>(); var cs = new List<Plane>(); var obj = new List<string>(); var len = new List<double>(); var dia = new List<double>();
        var nx = new List<int>(); var ny = new List<int>(); var dx = new List<double>(); var dy = new List<double>(); int t = 2;
        if (!da.GetDataList(0, pt) || !da.GetDataList(1, cs) || !da.GetDataList(2, obj) || !da.GetDataList(3, len) || !da.GetDataList(4, dia)
            || !da.GetDataList(5, nx) || !da.GetDataList(6, ny) || !da.GetDataList(7, dx) || !da.GetDataList(8, dy)) return;
        da.GetData(9, ref t);
        foreach (var (name, n) in new[] { ("shearStudCS", cs.Count), ("objectToConnect", obj.Count), ("studLength", len.Count), ("studDiameter", dia.Count),
                                          ("noOfShearStudsX", nx.Count), ("noOfShearStudsY", ny.Count), ("studSpacingX", dx.Count), ("studSpacingY", dy.Count) })
            if (n != 1 && n != pt.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per point ({pt.Count})."); return; }
        var k = Units.ToMm;
        T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
        var items = pt.Select((p, i) =>
        {
            var pl = Pick(cs, i);
            return new StudItem
            {
                Index = i, Origin = Units.Mm(p, k), XDir = new[] { pl.XAxis.X, pl.XAxis.Y, pl.XAxis.Z }, YDir = new[] { pl.YAxis.X, pl.YAxis.Y, pl.YAxis.Z },
                Part = Pick(obj, i)?.Trim(), Length = Pick(len, i) * k, Diameter = Pick(dia, i) * k,
                Nx = Pick(nx, i), Ny = Pick(ny, i), Dx = Pick(dx, i) * k, Dy = Pick(dy, i) * k, Location = t
            };
        }).ToArray();
        Send(da, "studs.sync", new StudSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

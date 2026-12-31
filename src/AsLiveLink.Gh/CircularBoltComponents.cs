using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Shared inputs/flow of the two circular bolt components (Dynamo CircularBoltPattern.*).</summary>
public abstract class CircularBoltPatternBase : SyncComponent
{
    protected CircularBoltPatternBase(string name, string nick, string desc) : base(name, nick, desc, "Bolts") { }
    protected int ObjIdx, TypeIdx, NIdx, DiaIdx;
    protected void AddCommon(GH_InputParamManager p)
    {
        ObjIdx = p.AddTextParameter("objectsToConnect", "Obj", "Optional AS handles to bolt. Every bolt must fall on every part, otherwise the whole batch is rejected.", GH_ParamAccess.list);
        TypeIdx = p.AddIntegerParameter("boltConnectionType", "Type", "0 = on site, 1 = site drill, 2 = in shop (default).", GH_ParamAccess.item, 2);
        NIdx = p.AddIntegerParameter("noOfBolts", "N", "Number of bolts on the circle (AS default 6; Dynamo sets it through additionalBoltParameters). One value, or one per pattern.", GH_ParamAccess.list, 6);
        DiaIdx = p.AddNumberParameter("diameter", "D", "Bolt diameter in Rhino units (AS default 20 mm). One value, or one per pattern.", GH_ParamAccess.list, 20);
        p[ObjIdx].Optional = true;
    }
    /// <summary>(centre, X, Y, radius) per pattern; null after an error.</summary>
    protected abstract List<(Point3d c, Vector3d x, Vector3d y, double r)> Circles(IGH_DataAccess da);
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var obj = new List<string>(); int t = 2; var n = new List<int>(); var dia = new List<double>();
        if (!da.GetDataList(NIdx, n) || !da.GetDataList(DiaIdx, dia)) return;
        da.GetDataList(ObjIdx, obj); da.GetData(TypeIdx, ref t);
        var cs = Circles(da);
        if (cs == null) return;
        if (!GA.Counts(this, cs.Count, ("noOfBolts", n.Count, false), ("diameter", dia.Count, false))) return;
        string loc = t switch { 0 => "onSite", 1 => "siteDrill", 2 => "inShop", _ => null };
        if (loc == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "boltConnectionType must be 0, 1 or 2."); return; }
        var k = Units.ToMm;
        var items = cs.Select((c, i) => new CircBoltItem
        {
            Index = i, Origin = Units.Mm(c.c, k), XDir = GA.V(c.x), YDir = GA.V(c.y), Count = GA.Pick(n, i), Radius = c.r * k, Diameter = GA.Pick(dia, i) * k,
            ConnectTo = obj.Count > 0 ? obj.Select(h => h?.Trim()).ToArray() : null, Location = loc
        }).ToArray();
        Send(da, "circbolts.sync", new CircBoltSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class CircularBoltPatternAtCentrePointComponent : CircularBoltPatternBase
{
    public CircularBoltPatternAtCentrePointComponent() : base("CircularBoltPattern.AtCentrePoint", "CBolt",
        "Bolts evenly spaced on a circle around a point, in the plane of boltCS. Advance Steel chooses the start angle (the pattern is symmetric about the CS Y axis).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c02a");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("point", "P", "Circle centres (one pattern per point).", GH_ParamAccess.list);
        p.AddPlaneParameter("boltCS", "CS", "Pattern orientation (X / Y = circle plane). One value, or one per point.", GH_ParamAccess.list, Plane.WorldXY);
        p.AddNumberParameter("radius", "R", "Circle radius in Rhino units (AS default 100 mm; Dynamo sets it through additionalBoltParameters). One value, or one per point.", GH_ParamAccess.list, 100);
        AddCommon(p);
    }
    protected override List<(Point3d c, Vector3d x, Vector3d y, double r)> Circles(IGH_DataAccess da)
    {
        var pt = new List<Point3d>(); var cs = new List<Plane>(); var r = new List<double>();
        if (!da.GetDataList(0, pt) || !da.GetDataList(1, cs) || !da.GetDataList(2, r)) return null;
        if (!GA.Counts(this, pt.Count, ("boltCS", cs.Count, false), ("radius", r.Count, false))) return null;
        return pt.Select((p, i) => (p, GA.Pick(cs, i).XAxis, GA.Pick(cs, i).YAxis, GA.Pick(r, i))).ToList();
    }
}

public class CircularBoltPatternByCircleComponent : CircularBoltPatternBase
{
    public CircularBoltPatternByCircleComponent() : base("CircularBoltPattern.ByCircle", "CBoltC",
        "Bolts evenly spaced on a circle. referenceVector gives the pattern X direction (projected onto the circle plane); Y = normal x X, as Dynamo.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c02b");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCircleParameter("circle", "C", "Bolt circles (centre, radius, plane).", GH_ParamAccess.list);
        p.AddVectorParameter("referenceVector", "V", "Pattern X direction (must not be parallel to the circle normal). One value, or one per circle.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<(Point3d c, Vector3d x, Vector3d y, double r)> Circles(IGH_DataAccess da)
    {
        var ci = new List<Circle>(); var rv = new List<Vector3d>();
        if (!da.GetDataList(0, ci) || !da.GetDataList(1, rv)) return null;
        if (!GA.Counts(this, ci.Count, ("referenceVector", rv.Count, false))) return null;
        var res = new List<(Point3d, Vector3d, Vector3d, double)>();
        for (int i = 0; i < ci.Count; i++)
        {
            var n = ci[i].Normal; n.Unitize();
            var v = GA.Pick(rv, i); var x = v - n * (v * n);
            if (v.Length < 1e-12 || x.Length < 1e-9 * v.Length) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: referenceVector is zero or parallel to the circle normal."); return null; }
            x.Unitize(); var y = Vector3d.CrossProduct(n, x);
            res.Add((ci[i].Center, x, y, ci[i].Radius));
        }
        return res;
    }
}

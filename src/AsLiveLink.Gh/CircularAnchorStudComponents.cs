using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Steel wrap-up batch 2 (PHASE-2.22): circular anchors and shear studs. The circle frame is given either by a CS
/// (AtCentrePoint) or by a circle + reference vector (ByCircle: X = referenceVector projected on the circle plane,
/// Y = normal x X, as Dynamo). Advance Steel chooses the start angle; positions are verified on the circle.</summary>
static class CircIn
{
    public static bool FromCircle(GH_Component c, Circle ci, Vector3d v, int i, out Point3d o, out Vector3d x, out Vector3d y)
    {
        o = ci.Center; var n = ci.Normal; n.Unitize();
        x = v - n * (v * n); y = Vector3d.Unset;
        if (v.Length < 1e-12 || !x.Unitize()) { c.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: referenceVector is zero or parallel to the circle normal."); return false; }
        y = Vector3d.CrossProduct(n, x); return true;
    }
}

public abstract class CircularAnchorBase : SyncComponent
{
    protected CircularAnchorBase(string name, string nick, string desc) : base(name, nick, desc, "Bolts") { }
    protected int First;
    protected void AddCommon(GH_InputParamManager p)
    {
        First = p.AddTextParameter("objectsToConnect", "Obj", "AS handles of the parts the anchors go through (at least 1).", GH_ParamAccess.list);
        p.AddIntegerParameter("anchorBoltConnectionType", "Type", "0 = on site, 1 = site drill, 2 = in shop (default).", GH_ParamAccess.item, 2);
        p.AddIntegerParameter("noOfAnchors", "N", "Anchors on the circle (AS default 6). One value, or one per pattern.", GH_ParamAccess.list, 6);
        SizeFirst = AddAnchorSize(p);
    }
    protected int SizeFirst;
    protected abstract List<(Point3d o, Vector3d x, Vector3d y, double r)> Frames(IGH_DataAccess da);
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var obj = new List<string>(); int t = 2; var n = new List<int>();
        if (!da.GetDataList(First, obj) || !da.GetDataList(First + 2, n)) return;
        da.GetData(First + 1, ref t);
        var sz = GetAnchorSize(da, SizeFirst);
        var f = Frames(da); if (f == null) return;
        if (!GA.Counts(this, f.Count, ("noOfAnchors", n.Count, false))) return;
        var k = Units.ToMm;
        var items = f.Select((x, i) => new AnchorItem
        {
            Index = i, Origin = Units.Mm(x.o, k), XDir = GA.V(x.x), YDir = GA.V(x.y), Radius = x.r * k, Count = GA.Pick(n, i),
            Location = t, ConnectTo = obj.Select(h => h?.Trim()).ToArray(), Diameter = sz.d, Length = sz.l, Standard = sz.std, Grade = sz.gr
        }).ToArray();
        Send(da, "anchors.sync", new AnchorSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class CircularAnchorPatternAtCentrePointComponent : CircularAnchorBase
{
    public CircularAnchorPatternAtCentrePointComponent() : base("CircularAnchorPattern.AtCentrePoint", "CAnchor",
        "Anchors evenly spaced on a circle around a point in the plane of anchorCS (AS default M20).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c034");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("point", "P", "Circle centres.", GH_ParamAccess.list);
        p.AddPlaneParameter("anchorCS", "CS", "Pattern orientation. One value, or one per point.", GH_ParamAccess.list, Plane.WorldXY);
        p.AddNumberParameter("radius", "R", "Circle radius (required: the AS default is 0; Dynamo sets it through additionalAnchorBoltParameters). One value, or one per point.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<(Point3d o, Vector3d x, Vector3d y, double r)> Frames(IGH_DataAccess da)
    {
        var pt = new List<Point3d>(); var cs = new List<Plane>(); var r = new List<double>();
        if (!da.GetDataList(0, pt) || !da.GetDataList(1, cs) || !da.GetDataList(2, r)) return null;
        if (!GA.Counts(this, pt.Count, ("anchorCS", cs.Count, false), ("radius", r.Count, false))) return null;
        return pt.Select((p, i) => (p, GA.Pick(cs, i).XAxis, GA.Pick(cs, i).YAxis, GA.Pick(r, i))).ToList();
    }
}

public class CircularAnchorPatternByCircleComponent : CircularAnchorBase
{
    public CircularAnchorPatternByCircleComponent() : base("CircularAnchorPattern.ByCircle", "CAnchorC",
        "Anchors evenly spaced on a circle; referenceVector gives the pattern X direction.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c035");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCircleParameter("circle", "C", "Anchor circles.", GH_ParamAccess.list);
        p.AddVectorParameter("referenceVector", "V", "Pattern X direction. One value, or one per circle.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<(Point3d o, Vector3d x, Vector3d y, double r)> Frames(IGH_DataAccess da)
    {
        var ci = new List<Circle>(); var rv = new List<Vector3d>();
        if (!da.GetDataList(0, ci) || !da.GetDataList(1, rv)) return null;
        if (!GA.Counts(this, ci.Count, ("referenceVector", rv.Count, false))) return null;
        var res = new List<(Point3d, Vector3d, Vector3d, double)>();
        for (int i = 0; i < ci.Count; i++)
        {
            if (!CircIn.FromCircle(this, ci[i], GA.Pick(rv, i), i, out var o, out var x, out var y)) return null;
            res.Add((o, x, y, ci[i].Radius));
        }
        return res;
    }
}

public abstract class CircularStudsBase : SyncComponent
{
    protected CircularStudsBase(string name, string nick, string desc) : base(name, nick, desc, "Bolts") { }
    protected int First;
    protected void AddCommon(GH_InputParamManager p)
    {
        First = p.AddTextParameter("objectToConnect", "Obj", "AS handle of the beam / plate. One value, or one per pattern.", GH_ParamAccess.list);
        p.AddNumberParameter("studLength", "L", "Stud length. One value, or one per pattern.", GH_ParamAccess.list);
        p.AddNumberParameter("studDiameter", "D", "Stud diameter. One value, or one per pattern.", GH_ParamAccess.list);
        p.AddIntegerParameter("noOfShearStudsInCircle", "N", "Studs on the circle (Dynamo default 9). One value, or one per pattern.", GH_ParamAccess.list, 9);
        p.AddIntegerParameter("shearStudConnectionType", "Type", "0 = on site, 2 = in shop (default).", GH_ParamAccess.item, 2);
    }
    protected abstract List<(Point3d o, Vector3d x, Vector3d y, double r)> Frames(IGH_DataAccess da);
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var obj = new List<string>(); var len = new List<double>(); var dia = new List<double>(); var n = new List<int>(); int t = 2;
        if (!da.GetDataList(First, obj) || !da.GetDataList(First + 1, len) || !da.GetDataList(First + 2, dia) || !da.GetDataList(First + 3, n)) return;
        da.GetData(First + 4, ref t);
        var f = Frames(da); if (f == null) return;
        if (!GA.Counts(this, f.Count, ("objectToConnect", obj.Count, false), ("studLength", len.Count, false), ("studDiameter", dia.Count, false), ("noOfShearStudsInCircle", n.Count, false))) return;
        var k = Units.ToMm;
        var items = f.Select((x, i) => new StudItem
        {
            Index = i, Origin = Units.Mm(x.o, k), XDir = GA.V(x.x), YDir = GA.V(x.y), Radius = x.r * k, Count = GA.Pick(n, i),
            Part = GA.Pick(obj, i)?.Trim(), Length = GA.Pick(len, i) * k, Diameter = GA.Pick(dia, i) * k, Location = t
        }).ToArray();
        Send(da, "studs.sync", new StudSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class CircularShearStudsPatternAtCentrePointComponent : CircularStudsBase
{
    public CircularShearStudsPatternAtCentrePointComponent() : base("CircularShearStudsPattern.AtCentrePoint", "CStuds",
        "Shear studs evenly spaced on a circle around a point on the part face; studs point along the CS Z axis.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c036");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("connectionPoint", "P", "Circle centres on the part face.", GH_ParamAccess.list);
        p.AddPlaneParameter("shearStudCS", "CS", "Orientation (Z = stud direction). One value, or one per point.", GH_ParamAccess.list, Plane.WorldXY);
        p.AddNumberParameter("patternRadius", "R", "Circle radius. One value, or one per point.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<(Point3d o, Vector3d x, Vector3d y, double r)> Frames(IGH_DataAccess da)
    {
        var pt = new List<Point3d>(); var cs = new List<Plane>(); var r = new List<double>();
        if (!da.GetDataList(0, pt) || !da.GetDataList(1, cs) || !da.GetDataList(2, r)) return null;
        if (!GA.Counts(this, pt.Count, ("shearStudCS", cs.Count, false), ("patternRadius", r.Count, false))) return null;
        return pt.Select((p, i) => (p, GA.Pick(cs, i).XAxis, GA.Pick(cs, i).YAxis, GA.Pick(r, i))).ToList();
    }
}

public class CircularShearStudsPatternByCircleComponent : CircularStudsBase
{
    public CircularShearStudsPatternByCircleComponent() : base("CircularShearStudsPattern.ByCircle", "CStudsC",
        "Shear studs evenly spaced on a circle drawn on the part face; studs point along the circle normal.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c037");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCircleParameter("circle", "C", "Stud circles on the part face.", GH_ParamAccess.list);
        p.AddVectorParameter("referenceVector", "V", "Pattern X direction. One value, or one per circle.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<(Point3d o, Vector3d x, Vector3d y, double r)> Frames(IGH_DataAccess da)
    {
        var ci = new List<Circle>(); var rv = new List<Vector3d>();
        if (!da.GetDataList(0, ci) || !da.GetDataList(1, rv)) return null;
        if (!GA.Counts(this, ci.Count, ("referenceVector", rv.Count, false))) return null;
        var res = new List<(Point3d, Vector3d, Vector3d, double)>();
        for (int i = 0; i < ci.Count; i++)
        {
            if (!CircIn.FromCircle(this, ci[i], GA.Pick(rv, i), i, out var o, out var x, out var y)) return null;
            res.Add((o, x, y, ci[i].Radius));
        }
        return res;
    }
}

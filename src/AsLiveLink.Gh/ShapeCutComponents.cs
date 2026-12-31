using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Steel wrap-up batch 3 (PHASE-2.23): native rectangle / circle cuts (shapecuts.sync).</summary>
public abstract class ShapeCutBase : SyncComponent
{
    protected ShapeCutBase(string name, string nick, string desc) : base(name, nick, desc, "Features") { }
    protected override bool LockAfterBake => true;
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));
    protected const string CornerHelp = "Dynamo corner: 0 = shape extends +length +width from the insert point, 1 = -L +W, 2 = -L -W, 3 = +L -W, other (default -1) = centred (Dynamo labels these TL, TR, BR, BL). For a circle the box is 2R x 2R.";
    protected void SendCuts(IGH_DataAccess da, List<ShapeCutItem> items) =>
        Send(da, "shapecuts.sync", new ShapeCutSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
}

public class BeamPolycutByRadiusComponent : ShapeCutBase
{
    public BeamPolycutByRadiusComponent() : base("BeamPolycut.ByRadius", "BPCutRad",
        "Circular cut through a straight beam along the normal, through all material (Advance Steel draws it as an inscribed polygon).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c038");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams. One value, or one per cut.", GH_ParamAccess.list);
        p.AddPointParameter("circularInsertPoint", "P", "Insert points.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "N", "Cut direction. One value, or one per point.", GH_ParamAccess.list);
        p.AddVectorParameter("lengthVec", "V", "Local x direction (orients the polygon and the corner offset; local y = normal x lengthVec). One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("radius", "R", "Radius. One value, or one per point.", GH_ParamAccess.list);
        p.AddIntegerParameter("corner", "C", CornerHelp, GH_ParamAccess.list, -1);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var pt = new List<Point3d>(); var n = new List<Vector3d>(); var lv = new List<Vector3d>(); var r = new List<double>(); var c = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, pt) || !da.GetDataList(2, n) || !da.GetDataList(3, lv) || !da.GetDataList(4, r) || !da.GetDataList(5, c)) return;
        if (!GA.Counts(this, pt.Count, ("element", el.Count, false), ("normal", n.Count, false), ("lengthVec", lv.Count, false), ("radius", r.Count, false), ("corner", c.Count, false))) return;
        var k = Units.ToMm;
        SendCuts(da, pt.Select((q, i) => new ShapeCutItem
        {
            Index = i, Host = GA.Pick(el, i)?.Trim(), Shape = "circle", Radius = GA.Pick(r, i) * k, Corner = GA.Pick(c, i),
            Point = Units.Mm(q, k), Normal = GA.V(GA.Pick(n, i)), LengthVec = GA.V(GA.Pick(lv, i))
        }).ToList());
    }
}

public class BeamPolycutByCircleComponent : ShapeCutBase
{
    public BeamPolycutByCircleComponent() : base("BeamPolycut.ByCircle", "BPCutC",
        "Circular cut through a straight beam along the circle normal (Advance Steel draws it as an inscribed polygon).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c039");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams. One value, or one per circle.", GH_ParamAccess.list);
        p.AddCircleParameter("circle", "C", "Cut circles.", GH_ParamAccess.list);
        p.AddVectorParameter("lengthVec", "V", "Local x direction (local y = circle normal x lengthVec). One value, or one per circle.", GH_ParamAccess.list);
        p.AddIntegerParameter("corner", "Cn", CornerHelp + " Default -1 = the circle is cut where it is drawn.", GH_ParamAccess.list, -1);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var ci = new List<Circle>(); var lv = new List<Vector3d>(); var c = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, ci) || !da.GetDataList(2, lv) || !da.GetDataList(3, c)) return;
        if (!GA.Counts(this, ci.Count, ("element", el.Count, false), ("lengthVec", lv.Count, false), ("corner", c.Count, false))) return;
        var k = Units.ToMm;
        SendCuts(da, ci.Select((q, i) => new ShapeCutItem
        {
            Index = i, Host = GA.Pick(el, i)?.Trim(), Shape = "circle", Radius = q.Radius * k, Corner = GA.Pick(c, i),
            Point = Units.Mm(q.Center, k), Normal = GA.V(q.Normal), LengthVec = GA.V(GA.Pick(lv, i))
        }).ToList());
    }
}

public abstract class PlateShapeCutBase : ShapeCutBase
{
    protected PlateShapeCutBase(string name, string nick, string desc) : base(name, nick, desc) { }
    protected const string OffsetHelp = "Measured in the plate's own coordinate system: origin = the plate's first contour vertex (the first point of the Plate.ByPolygon curve), X = Advance Steel's X axis for the plate normal (world X for horizontal plates). One value, or one per plate.";
}

public class PlatePolycutByLengthAndWidthComponent : PlateShapeCutBase
{
    public PlatePolycutByLengthAndWidthComponent() : base("PlatePolycut.ByLengthAndWidth", "PCutLW",
        "Rectangular cut inside a plate (Advance Steel PlateFeatContour). The cut must lie fully inside the plate (use PlatePolycut.FromPolyCurve for edge notches).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c03a");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS plate handles.", GH_ParamAccess.list);
        p.AddNumberParameter("length", "L", "Length along the plate X. One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("width", "W", "Width along the plate Y. One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("xOffset", "X", "Insert point x. " + OffsetHelp, GH_ParamAccess.list, 0);
        p.AddNumberParameter("yOffset", "Y", "Insert point y. " + OffsetHelp, GH_ParamAccess.list, 0);
        p.AddIntegerParameter("corner", "C", CornerHelp, GH_ParamAccess.list, -1);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var l = new List<double>(); var w = new List<double>(); var x = new List<double>(); var y = new List<double>(); var c = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, l) || !da.GetDataList(2, w) || !da.GetDataList(3, x) || !da.GetDataList(4, y) || !da.GetDataList(5, c)) return;
        if (!GA.Counts(this, el.Count, ("length", l.Count, false), ("width", w.Count, false), ("xOffset", x.Count, false), ("yOffset", y.Count, false), ("corner", c.Count, false))) return;
        var k = Units.ToMm;
        SendCuts(da, el.Select((h, i) => new ShapeCutItem
        {
            Index = i, Host = h?.Trim(), OnPlate = true, Shape = "rect", Length = GA.Pick(l, i) * k, Width = GA.Pick(w, i) * k,
            LocalX = GA.Pick(x, i) * k, LocalY = GA.Pick(y, i) * k, Corner = GA.Pick(c, i)
        }).ToList());
    }
}

public class PlatePolycutByRadiusComponent : PlateShapeCutBase
{
    public PlatePolycutByRadiusComponent() : base("PlatePolycut.ByRadius", "PCutRad",
        "Circular cut inside a plate (Advance Steel PlateFeatContour, drawn as an inscribed polygon: 16 sides at r40, 32 at r60). The cut must lie fully inside the plate.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c03b");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS plate handles.", GH_ParamAccess.list);
        p.AddNumberParameter("radius", "R", "Radius. One value, or one per plate.", GH_ParamAccess.list);
        p.AddNumberParameter("xOffset", "X", "Insert point x. " + OffsetHelp, GH_ParamAccess.list, 0);
        p.AddNumberParameter("yOffset", "Y", "Insert point y. " + OffsetHelp, GH_ParamAccess.list, 0);
        p.AddIntegerParameter("corner", "C", CornerHelp, GH_ParamAccess.list, -1);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var r = new List<double>(); var x = new List<double>(); var y = new List<double>(); var c = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, r) || !da.GetDataList(2, x) || !da.GetDataList(3, y) || !da.GetDataList(4, c)) return;
        if (!GA.Counts(this, el.Count, ("radius", r.Count, false), ("xOffset", x.Count, false), ("yOffset", y.Count, false), ("corner", c.Count, false))) return;
        var k = Units.ToMm;
        SendCuts(da, el.Select((h, i) => new ShapeCutItem
        {
            Index = i, Host = h?.Trim(), OnPlate = true, Shape = "circle", Radius = GA.Pick(r, i) * k,
            LocalX = GA.Pick(x, i) * k, LocalY = GA.Pick(y, i) * k, Corner = GA.Pick(c, i)
        }).ToList());
    }
}

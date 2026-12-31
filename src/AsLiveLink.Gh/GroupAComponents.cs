using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Phase 2 group A: Dynamo nodes that create an already-verified AS object from a different input form.
/// All geometry is converted on the GH side into the request of the existing component (same RPC, same server
/// validation and read-back). Placement rules come from probes (measured).</summary>
static class GA
{
    public static double[] V(Vector3d v) => new[] { v.X, v.Y, v.Z };
    public static T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
    public static bool Counts(GH_Component c, int n, params (string name, int count, bool optional)[] lists)
    {
        foreach (var (name, count, optional) in lists)
        {
            if (optional && count == 0) continue;
            if (count != 1 && count != n) { c.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per item ({n})."); return false; }
        }
        return true;
    }

    /// <summary>AutoCAD arbitrary-axis rule. Measured (debug.plateoffset): AS picks exactly this X axis for Plane(point, normal):
    /// n=Z -> X=(1,0,0); n=Y -> (-1,0,0); n=X -> (0,1,0); n=(1,0,1) -> (0,1,0); n=(1,1,1) -> (-0.707,0.707,0).</summary>
    public static Vector3d ArbitraryX(Vector3d n)
    {
        n.Unitize();
        var ax = Math.Abs(n.X) < 1.0 / 64 && Math.Abs(n.Y) < 1.0 / 64 ? Vector3d.CrossProduct(Vector3d.YAxis, n) : Vector3d.CrossProduct(Vector3d.ZAxis, n);
        ax.Unitize(); return ax;
    }

    /// <summary>Rectangle corners of Dynamo's Plate(plane, point, length, width) + Offset(corner). Measured (debug.plateoffset,
    /// 400 x 200, X along world X): corner 0 -> plate spans x 0..400, y 0..200 from the point; 1 -> x -400..0, y 0..200;
    /// 2 -> x -400..0, y -200..0; 3 -> x 0..400, y -200..0; other -> centred. (Dynamo's labels TL/TR/BR/BL describe the
    /// point mirrored in Y: corner 0 "top left" actually puts the point at the plate's lower-left.)
    /// Centre = point - ox*L/2*X + oy*W/2*Y with (ox, oy) = (-1,1), (1,1), (1,-1), (-1,-1).</summary>
    public static Point3d[] RectCorners(Point3d o, Vector3d x, Vector3d y, double len, double wid, int corner)
    {
        x.Unitize(); y.Unitize();
        (double ox, double oy) = corner switch { 0 => (-1.0, 1.0), 1 => (1.0, 1.0), 2 => (1.0, -1.0), 3 => (-1.0, -1.0), _ => (0.0, 0.0) };
        var c = o - x * (ox * len / 2) + y * (oy * wid / 2);
        return new[] { c - x * (len / 2) - y * (wid / 2), c + x * (len / 2) - y * (wid / 2), c + x * (len / 2) + y * (wid / 2), c - x * (len / 2) + y * (wid / 2) };
    }

    public static double[][] Mm(Point3d[] pts, double k) => pts.Select(p => Units.Mm(p, k)).ToArray();
}

// ---------------------------------------------------------------- beams

public class StraightBeamByLineComponent : SyncComponent
{
    public StraightBeamByLineComponent() : base("StraightBeam.ByLine", "SBeamL", "Create Advance Steel straight beams along lines.", "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c01f");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddLineParameter("line", "L", "Beam lines (start -> end).", GH_ParamAccess.list);
        p.AddVectorParameter("orientation", "Z", "Optional section orientation (beam Z axis, default 0,0,1). Must not be parallel to the beam. One value, or one per line.", GH_ParamAccess.list);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size (Dynamo sets it through additionalBeamParameters). One value, or one per line.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees (Advance Steel beam dialog 'Angle'; Beam.RefAxis angle output). Default 0. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", LayerHelp, GH_ParamAccess.list);
        p[1].Optional = true; p[3].Optional = true; p[4].Optional = true; p[5].Optional = true;
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var ln = new List<Line>(); var z = new List<Vector3d>(); var sec = new List<string>(); var pr = new List<string>();
        if (!da.GetDataList(0, ln) || !da.GetDataList(2, sec)) return;
        da.GetDataList(1, z); da.GetDataList(3, pr);
        if (!GA.Counts(this, ln.Count, ("orientation", z.Count, true), ("section", sec.Count, false))) return;
        var an = new List<double>(); if (Params.Input.Count > 4) da.GetDataList(4, an);
        if (!GA.Counts(this, ln.Count, ("angle", an.Count, true))) return;
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, ln.Count, out var lay)) return;
        var k = Units.ToMm;
        var items = ln.Select((l, i) => new BeamItem
        {
            Index = i, Start = Units.Mm(l.From, k), End = Units.Mm(l.To, k), Section = GA.Pick(sec, i), Properties = PropsFor(props, lay, i),
            ZAxis = z.Count == 0 ? null : GA.V(GA.Pick(z, i)), Angle = an.Count == 0 ? 0 : GA.Pick(an, i)
        }).ToArray();
        Send(da, "beams.sync", new BeamSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class StraightBeamByStartPointDirectionLengthComponent : SyncComponent
{
    public StraightBeamByStartPointDirectionLengthComponent() : base("StraightBeam.ByStartPointDirectionLength", "SBeamD",
        "Create Advance Steel straight beams from a start point, a direction and a length.", "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c020");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("start", "S", "Beam start points.", GH_ParamAccess.list);
        p.AddVectorParameter("direction", "Dir", "Beam direction (only its direction is used). One value, or one per point.", GH_ParamAccess.list);
        p.AddVectorParameter("orientation", "Z", "Optional section orientation (default 0,0,1). One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("length", "Len", "Beam length in Rhino units (Dynamo default 1000). One value, or one per point.", GH_ParamAccess.list, 1000);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size. One value, or one per point.", GH_ParamAccess.list);
        p.AddTextParameter("refAxis", "Ref", "Optional reference axis (upperLeft ... contourCenter, default sysSys). One value, or one per point.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees (Advance Steel beam dialog 'Angle'; Beam.RefAxis angle output). Default 0. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", LayerHelp, GH_ParamAccess.list);
        p[2].Optional = true; p[5].Optional = true; p[6].Optional = true; p[7].Optional = true; p[8].Optional = true;
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var s = new List<Point3d>(); var dir = new List<Vector3d>(); var z = new List<Vector3d>(); var len = new List<double>(); var sec = new List<string>(); var rf = new List<string>(); var pr = new List<string>();
        if (!da.GetDataList(0, s) || !da.GetDataList(1, dir) || !da.GetDataList(3, len) || !da.GetDataList(4, sec)) return;
        da.GetDataList(2, z); da.GetDataList(5, rf); da.GetDataList(6, pr);
        if (!GA.Counts(this, s.Count, ("direction", dir.Count, false), ("orientation", z.Count, true), ("length", len.Count, false), ("section", sec.Count, false), ("refAxis", rf.Count, true))) return;
        var an = new List<double>(); if (Params.Input.Count > 7) da.GetDataList(7, an);
        if (!GA.Counts(this, s.Count, ("angle", an.Count, true))) return;
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, s.Count, out var lay)) return;
        var k = Units.ToMm;
        var items = new BeamItem[s.Count];
        for (int i = 0; i < s.Count; i++)
        {
            var d = GA.Pick(dir, i); double l = GA.Pick(len, i);
            if (!d.Unitize()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: direction is zero."); return; }
            if (!(l > 0)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: length must be > 0."); return; }
            items[i] = new BeamItem
            {
                Index = i, Start = Units.Mm(s[i], k), End = Units.Mm(s[i] + d * l, k), Section = GA.Pick(sec, i), Properties = PropsFor(props, lay, i),
                ZAxis = z.Count == 0 ? null : GA.V(GA.Pick(z, i)), RefAxis = rf.Count == 0 ? null : GA.Pick(rf, i)?.Trim(),
                Angle = an.Count == 0 ? 0 : GA.Pick(an, i)
            };
        }
        Send(da, "beams.sync", new BeamSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class BentBeamByArcComponent : SyncComponent
{
    public BentBeamByArcComponent() : base("BentBeam.ByArc", "BBeamA", "Create Advance Steel bent beams along arcs. (Dynamo's orientation and crossSectionMirror are not supported for bent beams.)", "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c021");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddArcParameter("arc", "A", "Beam arcs.", GH_ParamAccess.list);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size. One value, or one per arc.", GH_ParamAccess.list);
        p.AddTextParameter("refAxis", "Ref", "Optional reference axis (default sysSys). One value, or one per arc.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees (Advance Steel beam dialog 'Angle'; Beam.RefAxis angle output). Default 0. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", LayerHelp, GH_ParamAccess.list);
        p[2].Optional = true; p[3].Optional = true; p[4].Optional = true; p[5].Optional = true;
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var arcs = new List<Arc>(); var sec = new List<string>(); var rf = new List<string>(); var pr = new List<string>();
        if (!da.GetDataList(0, arcs) || !da.GetDataList(1, sec)) return;
        da.GetDataList(2, rf); da.GetDataList(3, pr);
        if (!GA.Counts(this, arcs.Count, ("section", sec.Count, false), ("refAxis", rf.Count, true))) return;
        var an = new List<double>(); if (Params.Input.Count > 4) da.GetDataList(4, an);
        if (!GA.Counts(this, arcs.Count, ("angle", an.Count, true))) return;
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, arcs.Count, out var lay)) return;
        var k = Units.ToMm;
        var items = arcs.Select((a, i) => new BentBeamItem
        {
            Index = i, Start = Units.Mm(a.StartPoint, k), OnArc = Units.Mm(a.MidPoint, k), End = Units.Mm(a.EndPoint, k),
            Section = GA.Pick(sec, i), RefAxis = rf.Count == 0 ? null : GA.Pick(rf, i)?.Trim(), Properties = PropsFor(props, lay, i),
            Angle = an.Count == 0 ? 0 : GA.Pick(an, i)
        }).ToArray();
        Send(da, "bentbeams.sync", new BentBeamSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

// ---------------------------------------------------------------- beam feature

public class BeamPlaneCutByPointAndNormalComponent : SyncComponent
{
    protected override bool LockAfterBake => true;
    public BeamPlaneCutByPointAndNormalComponent() : base("BeamPlaneCut.ByPointAndNormal", "PCutPN",
        "Cut a straight beam with a plane given by a point and a normal; the side the normal points to is removed.", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c022");
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams.", GH_ParamAccess.list);
        p.AddPointParameter("origin", "O", "Point on the cut plane. One value, or one per beam.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "N", "Cut plane normal; the side it points to is removed. One value, or one per beam.", GH_ParamAccess.list);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var o = new List<Point3d>(); var n = new List<Vector3d>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, o) || !da.GetDataList(2, n)) return;
        if (!GA.Counts(this, el.Count, ("origin", o.Count, false), ("normal", n.Count, false))) return;
        var k = Units.ToMm;
        var items = el.Select((h, i) => new PlaneCutItem { Index = i, Beam = h?.Trim(), Point = Units.Mm(GA.Pick(o, i), k), Normal = GA.V(GA.Pick(n, i)) }).ToArray();
        Send(da, "planecuts.sync", new PlaneCutSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

// ---------------------------------------------------------------- plates

/// <summary>Plates built from 4 computed corners and sent as Plate.ByPolygon items.</summary>
public abstract class RectPlateComponentBase : SyncComponent
{
    protected RectPlateComponentBase(string name, string nick, string desc) : base(name, nick, desc, "Plates") { }
    protected int ThicknessIndex, PropsIndex, LayerIndex;
    protected void AddCommon(GH_InputParamManager p)
    {
        ThicknessIndex = p.AddNumberParameter("thickness", "T", "Plate thickness in Rhino units (Dynamo sets it through additionalPlateParameters). One value, or one per plate.", GH_ParamAccess.list);
        PropsIndex = p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p[PropsIndex].Optional = true;
        LayerIndex = p.AddTextParameter("layer", "Lay", PlateLayerHelp, GH_ParamAccess.list);   // 2026-12-07
        p[LayerIndex].Optional = true;
    }
    /// <summary>Build corner lists; return null (after adding an error) to stop.</summary>
    protected abstract List<Point3d[]> Corners(IGH_DataAccess da);
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var th = new List<double>(); var pr = new List<string>();
        if (!da.GetDataList(ThicknessIndex, th)) return;
        da.GetDataList(PropsIndex, pr);
        var corners = Corners(da);
        if (corners == null) return;
        if (!GA.Counts(this, corners.Count, ("thickness", th.Count, false))) return;
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, corners.Count, out var lay, "plate")) return;
        var k = Units.ToMm;
        var items = corners.Select((c, i) => new PlateItem { Index = i, Points = GA.Mm(c, k), Thickness = GA.Pick(th, i) * k, Properties = PropsFor(props, lay, i) }).ToArray();
        Send(da, "plates.sync", new PlateSyncRequest { ComponentId = ComponentId, Items = items });
    }
    protected bool Positive(double v, string name, int i)
    {
        if (v > 0 && !double.IsInfinity(v)) return true;
        AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: {name} must be > 0."); return false;
    }
}

public class PlateByRectangularByCSComponent : RectPlateComponentBase
{
    public PlateByRectangularByCSComponent() : base("Plate.ByRectanglarByCS", "PlateCS",
        "Rectangular plate on a plane: length along the plane X axis, width along Y. corner: 0..3 puts the plane origin at a plate corner (Dynamo convention, see description of the corner input), anything else centres the plate. Unlike Dynamo, the plane's X axis is used (Dynamo keeps only origin and Z and lets AS pick X).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c023");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPlaneParameter("coordinateSystem", "CS", "Plate plane.", GH_ParamAccess.list);
        p.AddNumberParameter("length", "L", "Length along plane X. One value, or one per plane.", GH_ParamAccess.list);
        p.AddNumberParameter("width", "W", "Width along plane Y. One value, or one per plane.", GH_ParamAccess.list);
        p.AddIntegerParameter("corner", "C", "Dynamo corner: 0 = plate extends +X +Y from the origin, 1 = -X +Y, 2 = -X -Y, 3 = +X -Y, other (default -1) = centred. (Dynamo labels these TL, TR, BR, BL.)", GH_ParamAccess.list, -1);
        AddCommon(p);
    }
    protected override List<Point3d[]> Corners(IGH_DataAccess da)
    {
        var cs = new List<Plane>(); var l = new List<double>(); var w = new List<double>(); var c = new List<int>();
        if (!da.GetDataList(0, cs) || !da.GetDataList(1, l) || !da.GetDataList(2, w) || !da.GetDataList(3, c)) return null;
        if (!GA.Counts(this, cs.Count, ("length", l.Count, false), ("width", w.Count, false), ("corner", c.Count, false))) return null;
        var r = new List<Point3d[]>();
        for (int i = 0; i < cs.Count; i++)
        {
            if (!Positive(GA.Pick(l, i), "length", i) || !Positive(GA.Pick(w, i), "width", i)) return null;
            r.Add(GA.RectCorners(cs[i].Origin, cs[i].XAxis, cs[i].YAxis, GA.Pick(l, i), GA.Pick(w, i), GA.Pick(c, i)));
        }
        return r;
    }
}

public class PlateByRectangularByPointAndNormalComponent : RectPlateComponentBase
{
    public PlateByRectangularByPointAndNormalComponent() : base("Plate.ByRectanglarByPointandNormal", "PlatePN",
        "Rectangular plate at a point with a normal. The length runs along the X axis Advance Steel picks for that normal (AutoCAD arbitrary-axis rule; horizontal plates: world X). corner as Plate.ByRectanglarByCS.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c024");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("origin", "O", "Plate origin points.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "N", "Plate normal. One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("length", "L", "Length. One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("width", "W", "Width. One value, or one per point.", GH_ParamAccess.list);
        p.AddIntegerParameter("corner", "C", "Dynamo corner 0..3, other (default -1) = centred. See Plate.ByRectanglarByCS.", GH_ParamAccess.list, -1);
        AddCommon(p);
    }
    protected override List<Point3d[]> Corners(IGH_DataAccess da)
    {
        var o = new List<Point3d>(); var n = new List<Vector3d>(); var l = new List<double>(); var w = new List<double>(); var c = new List<int>();
        if (!da.GetDataList(0, o) || !da.GetDataList(1, n) || !da.GetDataList(2, l) || !da.GetDataList(3, w) || !da.GetDataList(4, c)) return null;
        if (!GA.Counts(this, o.Count, ("normal", n.Count, false), ("length", l.Count, false), ("width", w.Count, false), ("corner", c.Count, false))) return null;
        var r = new List<Point3d[]>();
        for (int i = 0; i < o.Count; i++)
        {
            var nz = GA.Pick(n, i);
            if (!nz.Unitize()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: normal is zero."); return null; }
            if (!Positive(GA.Pick(l, i), "length", i) || !Positive(GA.Pick(w, i), "width", i)) return null;
            var x = GA.ArbitraryX(nz); var y = Vector3d.CrossProduct(nz, x);
            r.Add(GA.RectCorners(o[i], x, y, GA.Pick(l, i), GA.Pick(w, i), GA.Pick(c, i)));
        }
        return r;
    }
}

public class PlateByThreePointsComponent : RectPlateComponentBase
{
    public PlateByThreePointsComponent() : base("Plate.ByThreePoints", "Plate3P",
        "Rectangular plate from an origin, a point along X (sets the first edge) and a point in the approximate Y direction (only its distance square to the first edge is used).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c025");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("orginPoint", "O", "Plate origin (Dynamo spelling).", GH_ParamAccess.list);
        p.AddPointParameter("xDirectionPoint", "X", "Point along X: the first edge runs origin -> this point. One per origin.", GH_ParamAccess.list);
        p.AddPointParameter("yDirectionPoint", "Y", "Point in the approximate Y direction. One per origin.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<Point3d[]> Corners(IGH_DataAccess da)
    {
        var o = new List<Point3d>(); var xp = new List<Point3d>(); var yp = new List<Point3d>();
        if (!da.GetDataList(0, o) || !da.GetDataList(1, xp) || !da.GetDataList(2, yp)) return null;
        if (xp.Count != o.Count || yp.Count != o.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"orginPoint ({o.Count}), xDirectionPoint ({xp.Count}) and yDirectionPoint ({yp.Count}) counts differ."); return null; }
        var r = new List<Point3d[]>();
        for (int i = 0; i < o.Count; i++)
        {
            var x = xp[i] - o[i]; var yv = yp[i] - o[i];
            if (x.Length < 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: xDirectionPoint is on the origin."); return null; }
            var ux = x; ux.Unitize();
            var yperp = yv - ux * (yv * ux);   // part of (Y point - origin) square to the first edge
            if (yperp.Length < 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: yDirectionPoint is on the line through origin and xDirectionPoint."); return null; }
            r.Add(new[] { o[i], xp[i], xp[i] + yperp, o[i] + yperp });
        }
        return r;
    }
}

public class PlateByTwoDiagonalPointsByCSComponent : RectPlateComponentBase
{
    public PlateByTwoDiagonalPointsByCSComponent() : base("Plate.ByTwoDiagonalPointsByCS", "Plate2P",
        "Rectangular plate with edges along the plane X / Y axes and two opposite corners at the given points. Both points must lie in a plane parallel to the CS (within 0.1 mm).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c026");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPlaneParameter("cs", "CS", "Edge directions (X, Y) and plate normal (Z). One value, or one per point pair.", GH_ParamAccess.list);
        p.AddPointParameter("cornerPoint1", "P1", "First corner.", GH_ParamAccess.list);
        p.AddPointParameter("cornerPoint2", "P2", "Opposite corner. One per first corner.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<Point3d[]> Corners(IGH_DataAccess da)
    {
        var cs = new List<Plane>(); var a = new List<Point3d>(); var b = new List<Point3d>();
        if (!da.GetDataList(0, cs) || !da.GetDataList(1, a) || !da.GetDataList(2, b)) return null;
        if (b.Count != a.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"cornerPoint1 ({a.Count}) and cornerPoint2 ({b.Count}) counts differ."); return null; }
        if (!GA.Counts(this, a.Count, ("cs", cs.Count, false))) return null;
        var k = Units.ToMm; var r = new List<Point3d[]>();
        for (int i = 0; i < a.Count; i++)
        {
            var pl = GA.Pick(cs, i); var d = b[i] - a[i];
            double dx = d * pl.XAxis, dy = d * pl.YAxis, dz = d * pl.ZAxis;
            if (Math.Abs(dz) * k > 0.1) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: the two corners are {Math.Abs(dz) * k:F3} mm apart along the CS Z axis; they must lie in a plane parallel to the CS."); return null; }
            if (Math.Abs(dx) * k < 1e-3 || Math.Abs(dy) * k < 1e-3) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: the corners do not span a rectangle along CS X and Y (dx {dx * k:F3}, dy {dy * k:F3} mm)."); return null; }
            // PlateSync takes the plate normal (thickness side) from the vertex order; keep it on CS +Z like Dynamo
            var q = new[] { a[i], a[i] + pl.XAxis * dx, a[i] + pl.XAxis * dx + pl.YAxis * dy, a[i] + pl.YAxis * dy };
            r.Add(dx * dy > 0 ? q : q.Reverse().ToArray());
        }
        return r;
    }
}

public class PlateByLengthEdgeComponent : RectPlateComponentBase
{
    public PlateByLengthEdgeComponent() : base("Plate.ByLengthEdge", "PlateLE",
        "Rectangular plate with one edge on a line and the given width, on the side line x normal (as Dynamo). The normal must be square to the line.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c027");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddLineParameter("line", "L", "Plate edge lines.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "N", "Plate normal (square to the line). One value, or one per line.", GH_ParamAccess.list);
        p.AddNumberParameter("width", "W", "Plate width. One value, or one per line.", GH_ParamAccess.list);
        AddCommon(p);
    }
    protected override List<Point3d[]> Corners(IGH_DataAccess da)
    {
        var ln = new List<Line>(); var n = new List<Vector3d>(); var w = new List<double>();
        if (!da.GetDataList(0, ln) || !da.GetDataList(1, n) || !da.GetDataList(2, w)) return null;
        if (!GA.Counts(this, ln.Count, ("normal", n.Count, false), ("width", w.Count, false))) return null;
        var r = new List<Point3d[]>();
        for (int i = 0; i < ln.Count; i++)
        {
            var l = ln[i]; var x = l.Direction; var nz = GA.Pick(n, i);
            if (x.Length < 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: line length is zero."); return null; }
            if (!nz.Unitize()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: normal is zero."); return null; }
            if (!Positive(GA.Pick(w, i), "width", i)) return null;
            var ux = x; ux.Unitize();
            if (Math.Abs(ux * nz) > 1e-6) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: normal is not square to the line (angle {Vector3d.VectorAngle(ux, nz) * 180 / Math.PI:F3} deg)."); return null; }
            var y = Vector3d.CrossProduct(x, nz); y.Unitize(); y *= GA.Pick(w, i);
            // order chosen so the polygon normal (thickness side in PlateSync) is +normal, as Dynamo passes it
            r.Add(new[] { l.From, l.From + y, l.To + y, l.To });
        }
        return r;
    }
}

// ---------------------------------------------------------------- bolts

public class RectangularBoltPatternByRectangleComponent : SyncComponent
{
    public RectangularBoltPatternByRectangleComponent() : base("RectangularBoltPattern.ByRectangle", "RBoltR",
        "Bolt grid on a rectangle: the corner bolts sit on the rectangle corners and the rest are evenly spaced (measured AS behaviour, debug.boltrectdef). A single bolt in a direction sits at the middle.", "Bolts") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c028");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("rectangle", "R", "Closed rectangles (4 square corners). X runs along the first edge.", GH_ParamAccess.list);
        p.AddIntegerParameter("noOfBoltsX", "Nx", "Bolts along the first edge. One value, or one per rectangle.", GH_ParamAccess.list, 2);
        p.AddIntegerParameter("noOfBoltsY", "Ny", "Bolts along the second edge. One value, or one per rectangle.", GH_ParamAccess.list, 2);
        p.AddTextParameter("objectsToConnect", "Obj", "Optional AS handles to bolt (every bolt must fall on every part).", GH_ParamAccess.list);
        p.AddIntegerParameter("boltConnectionType", "Type", "0 = on site, 1 = site drill, 2 = in shop (default).", GH_ParamAccess.item, 2);
        p.AddNumberParameter("diameter", "D", "Bolt diameter in Rhino units (Dynamo uses the AS default, 20 mm in the GBR template). One value, or one per rectangle.", GH_ParamAccess.list, 20);
        p[3].Optional = true;
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var rc = new List<Curve>(); var nx = new List<int>(); var ny = new List<int>(); var obj = new List<string>(); int t = 2; var dia = new List<double>();
        if (!da.GetDataList(0, rc) || !da.GetDataList(1, nx) || !da.GetDataList(2, ny) || !da.GetDataList(5, dia)) return;
        da.GetDataList(3, obj); da.GetData(4, ref t);
        if (!GA.Counts(this, rc.Count, ("noOfBoltsX", nx.Count, false), ("noOfBoltsY", ny.Count, false), ("diameter", dia.Count, false))) return;
        string loc = t switch { 0 => "onSite", 1 => "siteDrill", 2 => "inShop", _ => null };
        if (loc == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "boltConnectionType must be 0, 1 or 2."); return; }
        var k = Units.ToMm; var items = new List<BoltRectItem>();
        for (int i = 0; i < rc.Count; i++)
        {
            if (rc[i] == null || !rc[i].TryGetPolyline(out var pl) || !pl.IsClosed || pl.Count != 5)
            { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rectangle {i} is not a closed 4-corner polyline."); return; }
            var vx = pl[1] - pl[0]; var vy = pl[3] - pl[0];
            if (vx.Length < 1e-9 || vy.Length < 1e-9 || Math.Abs(vx * vy) / (vx.Length * vy.Length) > 1e-6 || (pl[2] - (pl[0] + vx + vy)).Length * k > 1e-3)
            { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rectangle {i} is not a rectangle (corners must be square)."); return; }
            int ix = GA.Pick(nx, i), iy = GA.Pick(ny, i);
            if (ix < 1 || iy < 1) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rectangle {i}: noOfBoltsX and noOfBoltsY must be >= 1."); return; }
            var c = pl[0] + (vx + vy) * 0.5;
            items.Add(new BoltRectItem
            {
                Index = i, Origin = Units.Mm(c, k), XDir = GA.V(vx), YDir = GA.V(vy), Nx = ix, Ny = iy,
                Dx = ix > 1 ? vx.Length * k / (ix - 1) : 0, Dy = iy > 1 ? vy.Length * k / (iy - 1) : 0, Diameter = GA.Pick(dia, i) * k,
                ConnectTo = obj.Count > 0 ? obj.Select(h => h?.Trim()).ToArray() : null, Location = loc
            });
        }
        Send(da, "boltrects.sync", new BoltRectSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
    }
}

// ---------------------------------------------------------------- plate feature

public class PlatePolycutFromListCurvesComponent : SyncComponent
{
    public PlatePolycutFromListCurvesComponent() : base("PlatePolycut.FromListCurves", "PCutLC",
        "Cut a closed polygon out of a plate; the polygon is joined from a list of line segments in sequence (one cut per branch).", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c029");
    protected override bool LockAfterBake => true;
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS plate handles: one value, or one per branch of curves.", GH_ParamAccess.list);
        p.AddCurveParameter("curves", "C", "Straight segments, one branch per cut; joined end to end they must close.", GH_ParamAccess.tree);
        p.AddVectorParameter("lengthVec", "V", "Optional length direction (as Dynamo; no effect on the shape was observed). One value, or one per branch.", GH_ParamAccess.list);
        p[2].Optional = true;
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var lv = new List<Vector3d>();
        if (!da.GetDataList(0, el) || !da.GetDataTree(1, out GH_Structure<GH_Curve> tree)) return;
        da.GetDataList(2, lv);
        var branches = tree.Branches.Where(b => b.Count > 0).ToList();
        int n = branches.Count;
        if (n == 0) return;
        if (!GA.Counts(this, n, ("element", el.Count, false), ("lengthVec", lv.Count, true))) return;
        var k = Units.ToMm; var items = new List<PolycutItem>();
        double tol = 1e-3 / k;
        for (int i = 0; i < n; i++)
        {
            var segs = branches[i].Select(g => g?.Value).ToList();
            if (segs.Any(s => s == null || !s.IsLinear(tol))) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"branch {i}: every curve must be a straight segment (arcs are not supported yet)."); return; }
            var joined = Curve.JoinCurves(segs, tol, false);   // preserveDirection=false: segments may be given reversed (first run: a reversed segment did not join)
            if (joined.Length != 1 || !joined[0].IsClosed || !joined[0].TryGetPolyline(out var pl))
            { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"branch {i}: the {segs.Count} segments do not join into one closed polygon."); return; }
            var v = lv.Count == 0 ? (Vector3d?)null : GA.Pick(lv, i);
            items.Add(new PolycutItem { Index = i, Plate = GA.Pick(el, i)?.Trim(), Points = pl.Take(pl.Count - 1).Select(q => Units.Mm(q, k)).ToArray(), LengthVec = v == null ? null : GA.V(v.Value) });
        }
        Send(da, "polycuts.sync", new PolycutSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
    }
}

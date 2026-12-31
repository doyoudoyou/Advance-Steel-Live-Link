using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Steel wrap-up batch 1 (PHASE-2.21): alternative inputs converted on the GH side into existing requests
/// (beampolycuts.sync, anchors.sync, studs.sync). Same server validation and read-back as the original components.</summary>
static class SW
{
    /// <summary>Closed 4-corner polyline with square corners -> (corner0, X edge, Y edge). Null + error text otherwise.</summary>
    public static bool Rect(Curve c, double k, out Point3d o, out Vector3d vx, out Vector3d vy, out string err)
    {
        o = Point3d.Unset; vx = vy = Vector3d.Unset; err = null;
        if (c == null || !c.TryGetPolyline(out var pl) || !pl.IsClosed || pl.Count != 5) { err = "is not a closed 4-corner polyline"; return false; }
        o = pl[0]; vx = pl[1] - pl[0]; vy = pl[3] - pl[0];
        if (vx.Length < 1e-9 || vy.Length < 1e-9 || Math.Abs(vx * vy) / (vx.Length * vy.Length) > 1e-6 || (pl[2] - (pl[0] + vx + vy)).Length * k > 1e-3)
        { err = "is not a rectangle (corners must be square)"; return false; }
        return true;
    }
}

// ---------------------------------------------------------------- beam polycuts (rectangular / list of segments)

public abstract class BeamPolycutRectBase : SyncComponent
{
    protected BeamPolycutRectBase(string name, string nick, string desc) : base(name, nick, desc, "Features") { }
    protected override bool LockAfterBake => true;
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));
    protected void SendCuts(IGH_DataAccess da, List<string> el, List<Point3d[]> polys, List<Vector3d> lv)
    {
        int n = polys.Count;
        if (!GA.Counts(this, n, ("element", el.Count, false), ("lengthVec", lv.Count, true))) return;
        var k = Units.ToMm;
        var items = polys.Select((p, i) => new BeamPolycutItem
        {
            Index = i, Beam = GA.Pick(el, i)?.Trim(), Points = GA.Mm(p, k), LengthVec = lv.Count == 0 ? null : GA.V(GA.Pick(lv, i))
        }).ToArray();
        Send(da, "beampolycuts.sync", new BeamPolycutSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class BeamPolycutByLengthWidthComponent : BeamPolycutRectBase
{
    public BeamPolycutByLengthWidthComponent() : base("BeamPolycut.ByLengthWidth", "BPCutLW",
        "Rectangular cut through a straight beam: insert point, normal (cut direction, through all material) and lengthVec (rectangle length direction). corner as Plate.ByRectanglarByCS: 0 = rectangle extends +length +width from the point, 1 = -L +W, 2 = -L -W, 3 = +L -W, other = centred.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c02f");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams. One value, or one per cut.", GH_ParamAccess.list);
        p.AddPointParameter("rectangleInsertPoint", "P", "Insert points.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "N", "Cut direction (the rectangle plane normal). One value, or one per point.", GH_ParamAccess.list);
        p.AddVectorParameter("lengthVec", "V", "Rectangle length direction (projected square to the normal). One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("length", "L", "Length along lengthVec. One value, or one per point.", GH_ParamAccess.list);
        p.AddNumberParameter("width", "W", "Width. One value, or one per point.", GH_ParamAccess.list);
        p.AddIntegerParameter("corner", "C", "0..3 = insert point at a corner (see description), other (default -1) = centred.", GH_ParamAccess.list, -1);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var pt = new List<Point3d>(); var n = new List<Vector3d>(); var lv = new List<Vector3d>(); var l = new List<double>(); var w = new List<double>(); var c = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, pt) || !da.GetDataList(2, n) || !da.GetDataList(3, lv) || !da.GetDataList(4, l) || !da.GetDataList(5, w) || !da.GetDataList(6, c)) return;
        if (!GA.Counts(this, pt.Count, ("normal", n.Count, false), ("lengthVec", lv.Count, false), ("length", l.Count, false), ("width", w.Count, false), ("corner", c.Count, false))) return;
        var polys = new List<Point3d[]>();
        for (int i = 0; i < pt.Count; i++)
        {
            var nz = GA.Pick(n, i); var v = GA.Pick(lv, i);
            if (!nz.Unitize()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: normal is zero."); return; }
            var x = v - nz * (v * nz);
            if (!x.Unitize()) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: lengthVec is zero or parallel to the normal."); return; }
            double L = GA.Pick(l, i), W = GA.Pick(w, i);
            if (!(L > 0) || !(W > 0)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"item {i}: length and width must be > 0."); return; }
            polys.Add(GA.RectCorners(pt[i], x, Vector3d.CrossProduct(nz, x), L, W, GA.Pick(c, i)));
        }
        SendCuts(da, el, polys, lv);
    }
}

public class BeamPolycutByRectangleComponent : BeamPolycutRectBase
{
    public BeamPolycutByRectangleComponent() : base("BeamPolycut.ByRectangle", "BPCutR",
        "Cut a rectangle through a straight beam along the rectangle normal. Unlike Dynamo there is no corner input: the rectangle is cut where it is drawn.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c030");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams. One value, or one per rectangle.", GH_ParamAccess.list);
        p.AddCurveParameter("rectangle", "R", "Closed rectangles (4 square corners).", GH_ParamAccess.list);
        p.AddVectorParameter("lengthVec", "V", "Optional length direction (as Dynamo). Default: first edge.", GH_ParamAccess.list);
        p[2].Optional = true;
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var rc = new List<Curve>(); var lv = new List<Vector3d>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, rc)) return;
        da.GetDataList(2, lv);
        var k = Units.ToMm; var polys = new List<Point3d[]>();
        for (int i = 0; i < rc.Count; i++)
        {
            if (!SW.Rect(rc[i], k, out var o, out var vx, out var vy, out var err)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rectangle {i} {err}."); return; }
            polys.Add(new[] { o, o + vx, o + vx + vy, o + vy });
        }
        SendCuts(da, el, polys, lv);
    }
}

public class BeamPolycutFromListCurvesComponent : BeamPolycutRectBase
{
    public BeamPolycutFromListCurvesComponent() : base("BeamPolycut.FromListCurves", "BPCutLC",
        "Cut a closed polygon through a straight beam; the polygon is joined from straight segments (one cut per branch).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c031");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight beams: one value, or one per branch.", GH_ParamAccess.list);
        p.AddCurveParameter("curves", "C", "Straight segments, one branch per cut; joined end to end they must close.", GH_ParamAccess.tree);
        p.AddVectorParameter("lengthVec", "V", "Optional length direction (as Dynamo). One value, or one per branch.", GH_ParamAccess.list);
        p[2].Optional = true;
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var lv = new List<Vector3d>();
        if (!da.GetDataList(0, el) || !da.GetDataTree(1, out GH_Structure<GH_Curve> tree)) return;
        da.GetDataList(2, lv);
        var k = Units.ToMm; double tol = 1e-3 / k; var polys = new List<Point3d[]>();
        var branches = tree.Branches.Where(b => b.Count > 0).ToList();
        for (int i = 0; i < branches.Count; i++)
        {
            var segs = branches[i].Select(g => g?.Value).ToList();
            if (segs.Any(s => s == null || !s.IsLinear(tol))) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"branch {i}: every curve must be a straight segment."); return; }
            var j = Curve.JoinCurves(segs, tol, false);
            if (j.Length != 1 || !j[0].IsClosed || !j[0].TryGetPolyline(out var pl)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"branch {i}: the {segs.Count} segments do not join into one closed polygon."); return; }
            polys.Add(pl.Take(pl.Count - 1).ToArray());
        }
        if (polys.Count == 0) return;
        SendCuts(da, el, polys, lv);
    }
}

// ---------------------------------------------------------------- anchors / studs on a rectangle

public class RectangularAnchorPatternByRectangleComponent : SyncComponent
{
    public RectangularAnchorPatternByRectangleComponent() : base("RectangularAnchorPattern.ByRectangle", "AnchorR",
        "Anchor grid on a rectangle: corner anchors on the rectangle corners, the rest evenly spaced (same rule as RectangularBoltPattern.ByRectangle, measured for bolts). A single anchor in a direction sits at the middle.", "Bolts") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c032");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("rectangle", "R", "Closed rectangles (4 square corners). X runs along the first edge.", GH_ParamAccess.list);
        p.AddIntegerParameter("noOfBoltsX", "Nx", "Anchors along the first edge. One value, or one per rectangle.", GH_ParamAccess.list, 2);
        p.AddIntegerParameter("noOfBoltsY", "Ny", "Anchors along the second edge. One value, or one per rectangle.", GH_ParamAccess.list, 2);
        p.AddTextParameter("objectsToConnect", "Obj", "AS handles of the parts the anchors go through (at least 1).", GH_ParamAccess.list);
        p.AddIntegerParameter("boltConnectionType", "Type", "0 = on site, 1 = site drill, 2 = in shop (default).", GH_ParamAccess.item, 2);
        sizeFirst = AddAnchorSize(p);
    }
    int sizeFirst;
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var rc = new List<Curve>(); var nx = new List<int>(); var ny = new List<int>(); var obj = new List<string>(); int t = 2;
        if (!da.GetDataList(0, rc) || !da.GetDataList(1, nx) || !da.GetDataList(2, ny) || !da.GetDataList(3, obj)) return;
        da.GetData(4, ref t);
        var sz = GetAnchorSize(da, sizeFirst);
        if (!GA.Counts(this, rc.Count, ("noOfBoltsX", nx.Count, false), ("noOfBoltsY", ny.Count, false))) return;
        var k = Units.ToMm; var items = new List<AnchorItem>();
        for (int i = 0; i < rc.Count; i++)
        {
            if (!SW.Rect(rc[i], k, out var o, out var vx, out var vy, out var err)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rectangle {i} {err}."); return; }
            int ix = GA.Pick(nx, i), iy = GA.Pick(ny, i);
            items.Add(new AnchorItem
            {
                Index = i, Origin = Units.Mm(o + (vx + vy) * 0.5, k), XDir = GA.V(vx), YDir = GA.V(vy), Nx = ix, Ny = iy,
                Dx = ix > 1 ? vx.Length * k / (ix - 1) : 0, Dy = iy > 1 ? vy.Length * k / (iy - 1) : 0, Location = t,
                ConnectTo = obj.Select(h => h?.Trim()).ToArray(), Diameter = sz.d, Length = sz.l, Standard = sz.std, Grade = sz.gr
            });
        }
        Send(da, "anchors.sync", new AnchorSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
    }
}

public class RectangularShearStudsPatternByRectangleComponent : SyncComponent
{
    public RectangularShearStudsPatternByRectangleComponent() : base("RectangularShearStudsPattern.ByRectangle", "StudsR",
        "Shear stud grid on a rectangle drawn on the part face: corner studs on the rectangle corners, the rest evenly spaced. Studs point along the rectangle normal (first edge x second edge).", "Bolts") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c033");
    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("rectangle", "R", "Closed rectangles (4 square corners) on the part face.", GH_ParamAccess.list);
        p.AddTextParameter("objectToConnect", "Obj", "AS handle of the beam / plate. One value, or one per rectangle.", GH_ParamAccess.list);
        p.AddNumberParameter("studLength", "L", "Stud length. One value, or one per rectangle.", GH_ParamAccess.list);
        p.AddNumberParameter("studDiameter", "D", "Stud diameter. One value, or one per rectangle.", GH_ParamAccess.list);
        p.AddIntegerParameter("noOfShearStudsX", "Nx", "Studs along the first edge. One value, or one per rectangle.", GH_ParamAccess.list, 2);
        p.AddIntegerParameter("noOfShearStudsY", "Ny", "Studs along the second edge. One value, or one per rectangle.", GH_ParamAccess.list, 2);
        p.AddIntegerParameter("shearStudConnectionType", "Type", "0 = on site, 2 = in shop (default).", GH_ParamAccess.item, 2);
    }
    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var rc = new List<Curve>(); var obj = new List<string>(); var len = new List<double>(); var dia = new List<double>(); var nx = new List<int>(); var ny = new List<int>(); int t = 2;
        if (!da.GetDataList(0, rc) || !da.GetDataList(1, obj) || !da.GetDataList(2, len) || !da.GetDataList(3, dia) || !da.GetDataList(4, nx) || !da.GetDataList(5, ny)) return;
        da.GetData(6, ref t);
        if (!GA.Counts(this, rc.Count, ("objectToConnect", obj.Count, false), ("studLength", len.Count, false), ("studDiameter", dia.Count, false), ("noOfShearStudsX", nx.Count, false), ("noOfShearStudsY", ny.Count, false))) return;
        var k = Units.ToMm; var items = new List<StudItem>();
        for (int i = 0; i < rc.Count; i++)
        {
            if (!SW.Rect(rc[i], k, out var o, out var vx, out var vy, out var err)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rectangle {i} {err}."); return; }
            int ix = GA.Pick(nx, i), iy = GA.Pick(ny, i);
            items.Add(new StudItem
            {
                Index = i, Origin = Units.Mm(o + (vx + vy) * 0.5, k), XDir = GA.V(vx), YDir = GA.V(vy), Part = GA.Pick(obj, i)?.Trim(),
                Length = GA.Pick(len, i) * k, Diameter = GA.Pick(dia, i) * k, Nx = ix, Ny = iy,
                Dx = ix > 1 ? vx.Length * k / (ix - 1) : 0, Dy = iy > 1 ? vy.Length * k / (iy - 1) : 0, Location = t
            });
        }
        Send(da, "studs.sync", new StudSyncRequest { ComponentId = ComponentId, Items = items.ToArray() });
    }
}

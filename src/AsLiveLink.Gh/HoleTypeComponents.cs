using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Shared solve for the typed PlateHoles components (PHASE-2.14): slot, blind, thread, sunk, punch mark,
/// each with a rectangular or circular pattern. Input names follow Dynamo PlateHoles.*ByCS.
/// Note: GH_Component calls RegisterInputParams from its constructor, so the per-type spec is exposed through
/// overridden properties backed by static arrays, not instance fields.</summary>
public abstract class PlateHolesTypedComponent : SyncComponent
{
    /// <summary>Kind: L = length (Rhino units -> mm), A = angle (degrees -> radians), I = integer, B = boolean.</summary>
    protected record Extra(string Name, string Nick, string Desc, char Kind, double? Default, Action<HoleRectItem, double> Set);

    protected PlateHolesTypedComponent(string name, string nick, string desc) : base(name, nick, desc, "Features") { }
    protected override bool LockAfterBake => true;
    protected abstract bool Circle { get; }
    protected abstract string HoleKind { get; }
    protected abstract Extra[] Extras { get; }

    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected static readonly Extra Dia = new("diameterHole", "D", "Hole diameter (Rhino units).", 'L', null, (h, v) => h.Diameter = v);

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of the plates (handle output of a plate component)", GH_ParamAccess.list);
        p.AddPlaneParameter("coordinateSystem", "CS", "Pattern plane, parallel to the plate. Holes are made from the plate face on the plate-normal side. One value, or one per plate.", GH_ParamAccess.list);
        if (Circle)
        {
            p.AddIntegerParameter("noOfHolesX", "N", "Number of holes on the circle. One value, or one per plate.", GH_ParamAccess.list, 6);
            p.AddNumberParameter("radius", "R", "Circle radius (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        }
        else
        {
            p.AddIntegerParameter("noOfHolesX", "Nx", "Number of holes along the plane X axis. One value, or one per plate.", GH_ParamAccess.list, 2);
            p.AddIntegerParameter("noOfHolesY", "Ny", "Number of holes along the plane Y axis. One value, or one per plate.", GH_ParamAccess.list, 2);
            p.AddNumberParameter("spacingBoltsX", "Dx", "Spacing along X (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
            p.AddNumberParameter("spacingBoltsY", "Dy", "Spacing along Y (Rhino units). One value, or one per plate.", GH_ParamAccess.list);
        }
        foreach (var e in Extras)
        {
            var desc = e.Desc + " One value, or one per plate.";
            switch (e.Kind)
            {
                case 'I': if (e.Default is double di) p.AddIntegerParameter(e.Name, e.Nick, desc, GH_ParamAccess.list, (int)di); else p.AddIntegerParameter(e.Name, e.Nick, desc, GH_ParamAccess.list); break;
                case 'B': p.AddBooleanParameter(e.Name, e.Nick, desc, GH_ParamAccess.list, e.Default is double db && db != 0); break;
                default: if (e.Default is double dd) p.AddNumberParameter(e.Name, e.Nick, desc, GH_ParamAccess.list, dd); else p.AddNumberParameter(e.Name, e.Nick, desc, GH_ParamAccess.list); break;
            }
        }
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var cs = new List<Plane>(); var nx = new List<int>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, cs) || !da.GetDataList(2, nx)) return;
        var ny = new List<int>(); var dx = new List<double>(); var dy = new List<double>(); var rad = new List<double>();
        int i0;
        if (Circle) { if (!da.GetDataList(3, rad)) return; i0 = 4; }
        else { if (!da.GetDataList(3, ny) || !da.GetDataList(4, dx) || !da.GetDataList(5, dy)) return; i0 = 6; }
        var ex = new List<double>[Extras.Length];
        for (int j = 0; j < Extras.Length; j++)
        {
            switch (Extras[j].Kind)
            {
                case 'I': { var l = new List<int>(); if (!da.GetDataList(i0 + j, l)) return; ex[j] = l.Select(x => (double)x).ToList(); break; }
                case 'B': { var l = new List<bool>(); if (!da.GetDataList(i0 + j, l)) return; ex[j] = l.Select(x => x ? 1.0 : 0.0).ToList(); break; }
                default: { var l = new List<double>(); if (!da.GetDataList(i0 + j, l)) return; ex[j] = l; break; }
            }
        }
        var counts = new List<(string, int)> { ("coordinateSystem", cs.Count), ("noOfHolesX", nx.Count) };
        if (Circle) counts.Add(("radius", rad.Count));
        else { counts.Add(("noOfHolesY", ny.Count)); counts.Add(("spacingBoltsX", dx.Count)); counts.Add(("spacingBoltsY", dy.Count)); }
        for (int j = 0; j < Extras.Length; j++) counts.Add((Extras[j].Name, ex[j].Count));
        foreach (var (name, n) in counts)
            if (n != 1 && n != el.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per plate ({el.Count})."); return; }

        var k = Units.ToMm;
        T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
        var items = el.Select((h, i) =>
        {
            var pl = Pick(cs, i);
            var it = new HoleRectItem
            {
                Index = i, Plate = h?.Trim(), HoleType = HoleKind, Pattern = Circle ? "circle" : "rect",
                Origin = Units.Mm(pl.Origin, k), XAxis = new[] { pl.XAxis.X, pl.XAxis.Y, pl.XAxis.Z }, Normal = new[] { pl.ZAxis.X, pl.ZAxis.Y, pl.ZAxis.Z },
                Nx = Pick(nx, i)
            };
            if (Circle) { it.Ny = 1; it.Radius = Pick(rad, i) * k; }
            else { it.Ny = Pick(ny, i); it.Dx = Pick(dx, i) * k; it.Dy = Pick(dy, i) * k; }
            for (int j = 0; j < Extras.Length; j++)
            {
                double v = Pick(ex[j], i);
                Extras[j].Set(it, Extras[j].Kind switch { 'L' => v * k, 'A' => v * Math.PI / 180.0, _ => v });
            }
            return it;
        }).ToArray();
        Send(da, "holes.sync", new HoleRectSyncRequest { ComponentId = ComponentId, Items = items });
    }
}


// ---- slotted
public class PlateHolesRectSlottedComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X =
    {
        Dia,
        new("slotLength", "SL", "Overall slot length including both round ends (Rhino units). Must be larger than the diameter.", 'L', null, (h, v) => h.SlotLength = v),
        new("slotDirection", "Dir", "1 = along the plane X axis, 2 = along Y (0 = along arc cuts nothing in a rectangular pattern).", 'I', 1, (h, v) => h.SlotDirection = (int)v),
    };
    public PlateHolesRectSlottedComponent() : base("PlateHoles.RectSlottedHoleByCS", "SlotH", "Rectangular pattern of slotted through-holes in a plate.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c010");
    protected override bool Circle => false; protected override string HoleKind => "slot"; protected override Extra[] Extras => X;
}

public class PlateHolesCircularSlottedComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X =
    {
        Dia,
        new("slotLength", "SL", "Overall slot length including both round ends (Rhino units). Must be larger than the diameter.", 'L', null, (h, v) => h.SlotLength = v),
        new("slotDirection", "Dir", "0, 1 or 2 (as Dynamo). In a circular pattern the slots run along the circle whatever the value (measured).", 'I', 1, (h, v) => h.SlotDirection = (int)v),
    };
    public PlateHolesCircularSlottedComponent() : base("PlateHoles.CircularSlottedHoleByCS", "CSlotH", "Circular pattern of slotted through-holes in a plate; the slots run along the circle.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c011");
    protected override bool Circle => true; protected override string HoleKind => "slot"; protected override Extra[] Extras => X;
}

// ---- blind
public class PlateHolesRectBlindComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X = { Dia, new("blindHoleDepth", "Dp", "Depth of the blind hole from the plate face (Rhino units); must be smaller than the plate thickness.", 'L', null, (h, v) => h.Depth = v) };
    public PlateHolesRectBlindComponent() : base("PlateHoles.RectBlindHoleByCS", "BlindH", "Rectangular pattern of blind holes in a plate.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c012");
    protected override bool Circle => false; protected override string HoleKind => "blind"; protected override Extra[] Extras => X;
}

public class PlateHolesCircularBlindComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X = { Dia, new("blindHoleDepth", "Dp", "Depth of the blind hole from the plate face (Rhino units); must be smaller than the plate thickness.", 'L', null, (h, v) => h.Depth = v) };
    public PlateHolesCircularBlindComponent() : base("PlateHoles.CircularBlindHoleByCS", "CBlindH", "Circular pattern of blind holes in a plate.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c013");
    protected override bool Circle => true; protected override string HoleKind => "blind"; protected override Extra[] Extras => X;
}

// ---- threaded

public class PlateHolesRectThreadedComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X =
    {
        Dia,
        new("threadTappingRight", "TR", "Right-hand thread (Dynamo: 0 left, 1 right). Stored only; not visible in the body.", 'B', 0, (h, v) => h.TappingRight = v != 0),
        new("tappingHoleSize", "TS", "Tapping hole size (Rhino units). Stored only; not visible in the body.", 'L', null, (h, v) => h.TappingSize = v),
        new("threadHoleDepth", "Dp", "Thread depth from the plate face (Rhino units); must be smaller than the plate thickness. The body is a blind hole of this depth.", 'L', null, (h, v) => h.Depth = v),
        new("threadTaper", "Tp", "Thread taper (degrees). Stored only; no effect on the body was observed at 0.", 'A', 0, (h, v) => h.Taper = v),
    };
    public PlateHolesRectThreadedComponent() : base("PlateHoles.RectThreadedHoleByCS", "ThrH", "Rectangular pattern of threaded holes in a plate.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c014");
    protected override bool Circle => false; protected override string HoleKind => "thread"; protected override Extra[] Extras => X;
}

public class PlateHolesCircularThreadedComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X =
    {
        Dia,
        new("threadTappingRight", "TR", "Right-hand thread (Dynamo: 0 left, 1 right). Stored only; not visible in the body.", 'B', 0, (h, v) => h.TappingRight = v != 0),
        new("tappingHoleSize", "TS", "Tapping hole size (Rhino units). Stored only; not visible in the body.", 'L', null, (h, v) => h.TappingSize = v),
        new("threadHoleDepth", "Dp", "Thread depth from the plate face (Rhino units); must be smaller than the plate thickness. The body is a blind hole of this depth.", 'L', null, (h, v) => h.Depth = v),
        new("threadTaper", "Tp", "Thread taper (degrees). Stored only; no effect on the body was observed at 0.", 'A', 0, (h, v) => h.Taper = v),
    };
    public PlateHolesCircularThreadedComponent() : base("PlateHoles.CircularThreadedHoleByCS", "CThrH", "Circular pattern of threaded holes in a plate.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c015");
    protected override bool Circle => true; protected override string HoleKind => "thread"; protected override Extra[] Extras => X;
}

// ---- sunk (through hole + conical countersink; AS kSunkBolt)
public class PlateHolesRectSunkComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X =
    {
        Dia,
        new("sunkDiameter", "SD", "Countersink diameter at the plate face (Rhino units); must be larger than the hole diameter.", 'L', null, (h, v) => h.SunkDiameter = v),
        new("holeDepth", "Dp", "Countersink depth from the plate face (Rhino units); must be smaller than the plate thickness.", 'L', null, (h, v) => h.Depth = v),
        new("holeTaper", "Tp", "Countersink angle (degrees, 0-90). Measured: 45 gives a 45 degree cone.", 'A', null, (h, v) => h.Taper = v),
    };
    public PlateHolesRectSunkComponent() : base("PlateHoles.RectSunkHoleByCS", "SunkH", "Rectangular pattern of countersunk through-holes in a plate (Advance Steel sunk bolt hole).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c016");
    protected override bool Circle => false; protected override string HoleKind => "sunk"; protected override Extra[] Extras => X;
}

public class PlateHolesCircularSunkComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X =
    {
        Dia,
        new("sunkDiameter", "SD", "Countersink diameter at the plate face (Rhino units); must be larger than the hole diameter.", 'L', null, (h, v) => h.SunkDiameter = v),
        new("holeDepth", "Dp", "Countersink depth from the plate face (Rhino units); must be smaller than the plate thickness.", 'L', null, (h, v) => h.Depth = v),
        new("holeTaper", "Tp", "Countersink angle (degrees, 0-90). Measured: 45 gives a 45 degree cone.", 'A', null, (h, v) => h.Taper = v),
    };
    public PlateHolesCircularSunkComponent() : base("PlateHoles.CircularSunkHoleByCS", "CSunkH", "Circular pattern of countersunk through-holes in a plate (Advance Steel sunk bolt hole).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c017");
    protected override bool Circle => true; protected override string HoleKind => "sunk"; protected override Extra[] Extras => X;
}

// ---- punch mark (no body cut)
public class PlateHolesRectPunchMarkComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X = Array.Empty<Extra>();
    public PlateHolesRectPunchMarkComponent() : base("PlateHoles.RectPunchMarkByCS", "Punch", "Rectangular pattern of punch marks on a plate (manufacturing marks; they do not cut the body).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c018");
    protected override bool Circle => false; protected override string HoleKind => "punch"; protected override Extra[] Extras => X;
}

public class PlateHolesCircularPunchMarkComponent : PlateHolesTypedComponent
{
    static readonly Extra[] X = Array.Empty<Extra>();
    public PlateHolesCircularPunchMarkComponent() : base("PlateHoles.CircularPunchMarkByCS", "CPunch", "Circular pattern of punch marks on a plate (manufacturing marks; they do not cut the body).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c019");
    protected override bool Circle => true; protected override string HoleKind => "punch"; protected override Extra[] Extras => X;
}

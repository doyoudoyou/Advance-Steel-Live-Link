using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>PlateHoles.RectHoleByCS: a ConnectionHolePlate (RectangularArranger, kHole) on a plate.
/// Measured (PHASE-2.3 round 3): the hole is cut from the CS origin towards CS -Z, so the CS is placed on the plate face
/// on the PlateNormal side with Z = PlateNormal. Origin/X come from the user's plane, projected onto that face.
/// Read-back: hole count, diameter, arranger, and the kDetailed body must lose material through the full thickness.</summary>
public static class HoleSync
{
    record Feat(Plate Owner, ConnectionHolePlate F, string Comp, int Idx, string Hash);

    const int MaxHoles = 1000;
    const double ParallelTol = 1e-6;
    /// <summary>Tolerance (mm) for "the hole wall spans the full plate thickness".</summary>
    const double DepthTol = 1e-3;

    static readonly Type HoleTypeT = typeof(Autodesk.AdvanceSteel.Contours.Hole).GetNestedType("eHoleType")!;
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext Detailed =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kDetailed");

    static List<Feat> Find(string comp = null)
    {
        var res = new List<Feat>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not Plate p) continue;
            foreach (var fid in p.GetFeatures(false))
            {
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not ConnectionHolePlate f) continue;
                var raw = f.getXData(Protocol.XDataName);
                if (raw == null || raw.Length == 0) continue;
                using var j = JsonDocument.Parse(raw);
                var c = j.RootElement.GetProperty("c").GetString();
                if (comp != null && c != comp) continue;
                if (SyncEngine.IsCopy(f, j.RootElement, p)) continue;   // 2026-12-11: feature copied in AS with its part
                res.Add(new Feat(p, f, c, j.RootElement.GetProperty("i").GetInt32(), j.RootElement.TryGetProperty("h", out var h) ? h.GetString() : null));
            }
        }
        return res;
    }

    static Plate FindPlate(string handle)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
                return fo as Plate ?? throw new Exception($"handle {handle} is a {fo.GetType().Name}; holes need a plate");
        }
        throw new Exception($"no object with handle {handle} in the model");
    }

    static double BodyVolume(Plate p)
    {
        var m = p.GetModeler(Detailed);
        return Convert.ToDouble(m.GetType().GetProperty("Volume")!.GetValue(m));
    }

    /// <summary>Depth of every hole measured on the kDetailed body: span along the plate normal of the body vertices that lie
    /// on the hole wall (in-plane distance to the hole axis = radius). The removed volume is not used: AS draws the hole as an
    /// 8- or 16-sided polygon depending on the diameter (measured), so volume only gives a rough bound.</summary>
    static double[] HoleDepths(Plate p, ConnectionHolePlate f, double radius)
    {
        var n = p.PlateNormal.Normalize();
        f.GetElementOrigins(out Point3d[] axes);
        var v = p.GetModeler(Detailed).Vertices.ToArray();
        return axes.Select(a =>
        {
            var along = v.Where(q =>
            {
                double dx = q.x - a.x, dy = q.y - a.y, dz = q.z - a.z;
                double t = dx * n.x + dy * n.y + dz * n.z;
                double ix = dx - t * n.x, iy = dy - t * n.y, iz = dz - t * n.z;
                return Math.Abs(Math.Sqrt(ix * ix + iy * iy + iz * iz) - radius) < 0.05;
            }).Select(q => q.x * n.x + q.y * n.y + q.z * n.z).ToArray();
            return along.Length == 0 ? 0 : along.Max() - along.Min();
        }).ToArray();
    }

    /// <summary>Reject a hole set that overlaps any other hole feature on the plate, tagged or not. A baked (untagged) hole set
    /// in the same place otherwise passes the through-check (its walls already exist) and gets stacked (canvas 2.11: 10 -> 14 holes).</summary>
    static void CheckOverlap(Plate plate, ConnectionHolePlate f)
    {
        double diameter = EffDia(f.Hole);
        var n = plate.PlateNormal.Normalize();
        f.GetElementOrigins(out Point3d[] mine);
        foreach (var fid in plate.GetFeatures(false))
        {
            if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not ConnectionHolePlate other) continue;
            if (string.Equals(other.Handle, f.Handle, StringComparison.OrdinalIgnoreCase)) continue;
            double ro = EffDia(other.Hole) / 2;
            other.GetElementOrigins(out Point3d[] theirs);
            foreach (var a in mine)
                foreach (var b in theirs)
                {
                    double dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
                    double t = dx * n.x + dy * n.y + dz * n.z;
                    double ix = dx - t * n.x, iy = dy - t * n.y, iz = dz - t * n.z;
                    double dist = Math.Sqrt(ix * ix + iy * iy + iz * iz);
                    if (dist < diameter / 2 + ro - 1e-6)
                    {
                        var tagged = other.getXData(Protocol.XDataName) is { Length: > 0 } ? "a linked" : "an unlinked (baked or manual)";
                        throw new Exception($"a hole at ({a.x:F1},{a.y:F1},{a.z:F1}) overlaps {tagged} hole of feature {other.Handle} on plate {plate.Handle} (centre distance {dist:F2} mm)");
                    }
                }
        }
    }

    public static int DeleteAll(string comp)
    {
        int n = 0;
        foreach (var f in Find(comp)) { f.Owner.DelFeature(f.F); f.Owner.WriteToDb(); n++; }
        return n;
    }

    public static int BakeAll(string comp)
    {
        int n = 0;
        foreach (var f in Find(comp)) { f.F.removeXData(Protocol.XDataName); f.F.markChanged(false); f.F.WriteToDb(); n++; }
        return n;
    }

    static bool Finite(double[] v, int n) => v != null && v.Length == n && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));

    static readonly HashSet<string> HoleTypes = new() { "hole", "slot", "blind", "thread", "sunk", "punch" };
    static readonly Type SlotDirT = typeof(Autodesk.AdvanceSteel.Contours.SlottedHole).GetNestedType("eDirection")!;
    static int TypeCode(HoleRectItem h) => (h.HoleType ?? "hole") switch { "slot" => 2, "blind" => 4, "thread" => 5, "sunk" => 6, "punch" => 7, _ => 1 };
    static bool Pos(double v) => v > 0 && !double.IsInfinity(v);

    /// <summary>Footprint diameter on the face: slot -> overall length (circle around the slot, conservative), sunk -> countersink diameter.</summary>
    static double FootX(HoleRectItem h) => (h.HoleType ?? "hole") switch { "slot" when h.SlotDirection == 1 => h.SlotLength, "sunk" => h.SunkDiameter, "punch" => 0, _ => h.Diameter };
    static double FootY(HoleRectItem h) => (h.HoleType ?? "hole") switch { "slot" when h.SlotDirection == 2 => h.SlotLength, "sunk" => h.SunkDiameter, "punch" => 0, _ => h.Diameter };
    static double Foot(HoleRectItem h) => (h.HoleType ?? "hole") switch { "slot" => h.SlotLength, "sunk" => h.SunkDiameter, "punch" => 0, _ => h.Diameter };

    static void Validate(HoleRectSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var idx = new HashSet<int>();
        foreach (var h in req.Items)
        {
            if (!idx.Add(h.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {h.Index}");
            if (string.IsNullOrWhiteSpace(h.Plate)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: plate handle is empty");
            if (!Finite(h.Origin, 3) || !Finite(h.XAxis, 3) || !Finite(h.Normal, 3)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: coordinate system must be finite x,y,z triples");
            double Len(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            if (Len(h.XAxis) < 1e-9 || Len(h.Normal) < 1e-9) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: coordinate system axes must be non-zero");
            var pat = h.Pattern ?? "rect";
            if (pat != "rect" && pat != "circle") throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: Pattern must be rect or circle");
            var ty = h.HoleType ?? "hole";
            if (!HoleTypes.Contains(ty)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: HoleType must be one of {string.Join(", ", HoleTypes)}");
            // per-type values (PHASE-2.14: AS silently ignores or misbuilds all of these)
            if (ty != "punch" && !Pos(h.Diameter)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: diameter must be > 0");
            if (ty == "slot")
            {
                if (!Pos(h.SlotLength) || !(h.SlotLength > h.Diameter)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: slotLength (overall length) must be larger than the diameter (AS cuts nothing otherwise)");
                if (pat == "rect" && h.SlotDirection != 1 && h.SlotDirection != 2) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: slotDirection must be 1 (X) or 2 (Y) in a rectangular pattern (0 = along arc cuts nothing there)");
                if (pat == "circle" && (h.SlotDirection < 0 || h.SlotDirection > 2)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: slotDirection must be 0, 1 or 2");
            }
            if (ty is "blind" or "thread" or "sunk" && !Pos(h.Depth)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: depth must be > 0");
            if (ty == "thread")
            {
                if (!Pos(h.TappingSize)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: tappingHoleSize must be > 0");
                if (double.IsNaN(h.Taper) || double.IsInfinity(h.Taper)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: threadTaper must be finite");
            }
            if (ty == "sunk")
            {
                if (!Pos(h.SunkDiameter) || !(h.SunkDiameter > h.Diameter)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: sunkDiameter must be larger than the hole diameter (AS cuts nothing otherwise)");
                if (!(h.Taper > 0 && h.Taper < Math.PI / 2)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: holeTaper must be between 0 and 90 degrees");
            }
            if (pat == "circle")
            {
                if (h.Nx < 1) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: noOfHoles must be >= 1");
                if (h.Nx > MaxHoles) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: more than {MaxHoles} holes");
                if (!(h.Radius > 0) || double.IsInfinity(h.Radius)) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: radius must be > 0");
                // neighbouring holes on the circle are 2 R sin(pi/n) apart
                if (h.Nx > 1 && !(2 * h.Radius * Math.Sin(Math.PI / h.Nx) > Foot(h)))
                    throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: holes would overlap (distance between neighbours {2 * h.Radius * Math.Sin(Math.PI / h.Nx):F2} <= {Foot(h):F2})");
                continue;
            }
            if (h.Nx < 1 || h.Ny < 1) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: noOfHolesX and noOfHolesY must be >= 1");
            if ((long)h.Nx * h.Ny > MaxHoles) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: more than {MaxHoles} holes");
            if (double.IsNaN(h.Dx) || double.IsInfinity(h.Dx) || double.IsNaN(h.Dy) || double.IsInfinity(h.Dy) || h.Dx < 0 || h.Dy < 0) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: spacing must be finite and >= 0");
            if (h.Nx > 1 && !(h.Dx > FootX(h))) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: spacingBoltsX must be larger than {FootX(h):F2} when noOfHolesX > 1 (holes would overlap)");
            if (h.Ny > 1 && !(h.Dy > FootY(h))) throw new RpcException(ErrorCodes.Rejected, $"item {h.Index}: spacingBoltsY must be larger than {FootY(h):F2} when noOfHolesY > 1 (holes would overlap)");
        }
    }

    static string Extra(HoleRectItem h) => (h.HoleType ?? "hole") == "hole" ? ""
        : $"|{h.HoleType}|{h.SlotLength:R}|{h.SlotDirection}|{h.Depth:R}|{h.SunkDiameter:R}|{h.Taper:R}|{h.TappingRight}|{h.TappingSize:R}";

    static Autodesk.AdvanceSteel.Contours.Hole MakeHole(HoleRectItem h)
    {
        Autodesk.AdvanceSteel.Contours.ExtendedHole Ext(int code)
            => new Autodesk.AdvanceSteel.Contours.ExtendedHole((dynamic)Enum.ToObject(HoleTypeT, code));
        switch (h.HoleType ?? "hole")
        {
            case "slot": return new Autodesk.AdvanceSteel.Contours.SlottedHole(h.Diameter, h.SlotLength, (dynamic)Enum.ToObject(SlotDirT, h.SlotDirection));
            case "blind": { var e = Ext(4); e.Diameter = h.Diameter; e.SunkDepth = h.Depth; return e; }
            case "thread": { var e = Ext(5); e.Diameter = h.Diameter; e.SunkDepth = h.Depth; e.HeadDiameter = h.TappingSize; e.Alpha_e = h.Taper; e.IsTappingRight = h.TappingRight; return e; }
            case "sunk": { var e = Ext(6); e.Diameter = h.Diameter; e.HeadDiameter = h.SunkDiameter; e.SunkDepth = h.Depth; e.Alpha_e = h.Taper; return e; }
            case "punch": return Ext(7);
            default: return new Autodesk.AdvanceSteel.Contours.Hole(h.Diameter);
        }
    }

    /// <summary>Checks that need the plate thickness.</summary>
    static void CheckAgainstPlate(HoleRectItem h, Plate plate)
    {
        double t = plate.Thickness;
        switch (h.HoleType ?? "hole")
        {
            case "blind": case "thread":
                if (!(h.Depth < t)) throw new Exception($"depth {h.Depth} must be smaller than the plate thickness {t} (AS silently makes a through hole otherwise)"); break;
            case "sunk":
                if (!(h.Depth < t)) throw new Exception($"holeDepth (countersink depth) {h.Depth} must be smaller than the plate thickness {t}"); break;
        }
    }

    static (int count, double min, double max) Wall(Point3d[] v, Point3d a, Vector3d n, double radius)
    {
        var along = v.Where(q =>
        {
            double dx = q.x - a.x, dy = q.y - a.y, dz = q.z - a.z;
            double t = dx * n.x + dy * n.y + dz * n.z;
            double ix = dx - t * n.x, iy = dy - t * n.y, iz = dz - t * n.z;
            return Math.Abs(Math.Sqrt(ix * ix + iy * iy + iz * iz) - radius) < 0.05;
        }).Select(q => q.x * n.x + q.y * n.y + q.z * n.z).ToArray();
        return along.Length == 0 ? (0, double.NaN, double.NaN) : (along.Length, along.Min(), along.Max());
    }

    /// <summary>Type-specific body read-back (PHASE-2.14 profiles). Tolerance 0.01 mm.</summary>
    static void CheckBody(Plate plate, ConnectionHolePlate f, HoleRectItem h, int n)
    {
        var ty = h.HoleType ?? "hole";
        if (ty == "punch") return;   // punch marks do not cut the body (probe 2.14 F1/F2); count + type are checked by the caller
        const double tol = 0.01;
        var nn = plate.PlateNormal.Normalize();
        f.GetElementOrigins(out Point3d[] axes);
        if (axes.Length != n) throw new Exception($"hole axis read-back mismatch: {axes.Length} axes, expected {n}");
        var v = plate.GetModeler(Detailed).Vertices.ToArray();
        var proj = v.Select(q => q.x * nn.x + q.y * nn.y + q.z * nn.z).ToArray();
        double top = proj.Max(), bot = proj.Min(), t = top - bot;
        // in-plane slot axis for rectangular patterns
        Vector3d u = default, w = default;
        if (ty == "slot" && (h.Pattern ?? "rect") == "rect")
        {
            var x = new Vector3d(h.XAxis[0], h.XAxis[1], h.XAxis[2]);
            double xn = x.DotProduct(nn); x = new Vector3d(x.x - xn * nn.x, x.y - xn * nn.y, x.z - xn * nn.z).Normalize();
            var y = nn.CrossProduct(x).Normalize();
            (u, w) = h.SlotDirection == 1 ? (x, y) : (y, x);
        }
        for (int i = 0; i < axes.Length; i++)
        {
            var a = axes[i];
            switch (ty)
            {
                case "hole":
                {
                    var wl = Wall(v, a, nn, h.Diameter / 2);
                    if (wl.count == 0 || wl.max - wl.min < t - DepthTol) throw new Exception($"hole {i}: holes do not go through the plate (wall {(wl.count == 0 ? 0 : wl.max - wl.min):F2} of {t:F2} mm; it may be partly outside the plate)");
                    break;
                }
                case "slot":
                {
                    var wl = Wall(v, a, nn, h.SlotLength / 2);
                    if (wl.count == 0 || wl.max - wl.min < t - DepthTol) throw new Exception($"slot {i}: slots do not go through the plate at its ends (wall {(wl.count == 0 ? 0 : wl.max - wl.min):F2} of {t:F2} mm)");
                    if ((h.Pattern ?? "rect") == "rect")
                    {
                        double eu = 0, ew = 0;
                        foreach (var q in v)
                        {
                            double dx = q.x - a.x, dy = q.y - a.y, dz = q.z - a.z;
                            double du = Math.Abs(dx * u.x + dy * u.y + dz * u.z), dw = Math.Abs(dx * w.x + dy * w.y + dz * w.z);
                            if (du <= h.SlotLength / 2 + 0.05 && dw <= h.Diameter / 2 + 0.05) { eu = Math.Max(eu, du); ew = Math.Max(ew, dw); }
                        }
                        if (Math.Abs(eu - h.SlotLength / 2) > 0.05 || Math.Abs(ew - h.Diameter / 2) > 0.05)
                            throw new Exception($"slot {i} shape read-back mismatch: half-extents {eu:F2} along / {ew:F2} across the slot direction, expected {h.SlotLength / 2:F2} / {h.Diameter / 2:F2}");
                    }
                    break;
                }
                case "blind": case "thread":
                {
                    var wl = Wall(v, a, nn, h.Diameter / 2);
                    if (wl.count == 0 || Math.Abs(wl.max - wl.min - h.Depth) > tol || Math.Abs(wl.max - top) > tol)
                        throw new Exception($"{ty} hole {i} depth read-back mismatch: wall {(wl.count == 0 ? 0 : wl.max - wl.min):F3} mm from {(wl.count == 0 ? 0 : top - wl.max):F3} below the face, expected {h.Depth} from the face");
                    break;
                }
                case "sunk":
                {
                    var wl = Wall(v, a, nn, h.Diameter / 2);
                    var head = Wall(v, a, nn, h.SunkDiameter / 2);
                    if (wl.count == 0 || Math.Abs(wl.min - bot) > tol || Math.Abs(wl.max - (top - h.Depth)) > tol)
                        throw new Exception($"sunk hole {i}: bore read-back mismatch (bore {(wl.count == 0 ? 0 : wl.max - wl.min):F3} mm, expected {t - h.Depth:F3} from the far face)");
                    if (head.count == 0 || Math.Abs(head.max - top) > tol)
                        throw new Exception($"sunk hole {i}: no countersink of diameter {h.SunkDiameter} at the face");
                    break;
                }
            }
        }
    }

    static void CheckValues(ConnectionHolePlate f, HoleRectItem h)
    {
        var ty = h.HoleType ?? "hole";
        var hole = f.Hole;
        if (Convert.ToInt32(hole.Type) != TypeCode(h)) throw new Exception($"hole type read-back mismatch: {hole.Type}");
        bool Eq(double a, double b) => Math.Abs(a - b) <= 1e-6;
        if (ty != "punch" && !Eq(hole.Diameter, h.Diameter)) throw new Exception($"diameter read-back mismatch: {hole.Diameter}");
        if (hole is Autodesk.AdvanceSteel.Contours.SlottedHole s && (!Eq(s.SlotLength, h.SlotLength) || Convert.ToInt32(s.SlotDirection) != h.SlotDirection))
            throw new Exception($"slot read-back mismatch: length {s.SlotLength} direction {s.SlotDirection}");
        if (hole is Autodesk.AdvanceSteel.Contours.ExtendedHole e)
        {
            if (ty is "blind" or "thread" or "sunk" && !Eq(e.SunkDepth, h.Depth)) throw new Exception($"depth read-back mismatch: {e.SunkDepth}");
            if (ty == "thread" && (!Eq(e.HeadDiameter, h.TappingSize) || !Eq(e.Alpha_e, h.Taper) || e.IsTappingRight != h.TappingRight))
                throw new Exception($"thread read-back mismatch: tapping {e.HeadDiameter} taper {e.Alpha_e} right {e.IsTappingRight}");
            if (ty == "sunk" && (!Eq(e.HeadDiameter, h.SunkDiameter) || !Eq(e.Alpha_e, h.Taper)))
                throw new Exception($"sunk read-back mismatch: sunkDiameter {e.HeadDiameter} taper {e.Alpha_e}");
        }
    }

    /// <summary>Footprint diameter of an existing hole feature (for the overlap check).</summary>
    static double EffDia(Autodesk.AdvanceSteel.Contours.Hole hole) => hole switch
    {
        null => 0,
        Autodesk.AdvanceSteel.Contours.SlottedHole s => Math.Max(s.SlotLength, s.Diameter),
        Autodesk.AdvanceSteel.Contours.ExtendedHole e when Convert.ToInt32(e.Type) == 6 => Math.Max(e.HeadDiameter, e.Diameter),
        _ => hole.Diameter
    };

    static string Hash(HoleRectItem h) => (h.Pattern ?? "rect") == "circle"
        ? SyncCore.HashOf($"holecircle|{h.Plate.ToUpperInvariant()}|{SyncCore.F(h.Origin)}|{SyncCore.F(h.XAxis)}|{SyncCore.F(h.Normal)}|{h.Nx}|{h.Radius:R}|{h.Diameter:R}" + Extra(h))
        : SyncCore.HashOf($"holerect|{h.Plate.ToUpperInvariant()}|{SyncCore.F(h.Origin)}|{SyncCore.F(h.XAxis)}|{SyncCore.F(h.Normal)}|{h.Nx}|{h.Ny}|{h.Dx:R}|{h.Dy:R}|{h.Diameter:R}" + Extra(h));

    /// <summary>CS on the plate face that lies on the PlateNormal side, Z = PlateNormal, X = user X projected into the plate.</summary>
    static Matrix3d HoleCs(Plate plate, HoleRectItem h)
    {
        var n = plate.PlateNormal.Normalize();
        var un = new Vector3d(h.Normal[0], h.Normal[1], h.Normal[2]).Normalize();
        if (Math.Abs(Math.Abs(un.DotProduct(n)) - 1) > ParallelTol)
            throw new Exception("the coordinate system must be parallel to the plate (its Z axis along the plate normal)");
        plate.GetUpperAndLowerPlane(out Plane up, out Plane lo);
        var face = (up.Origin.x * n.x + up.Origin.y * n.y + up.Origin.z * n.z) >= (lo.Origin.x * n.x + lo.Origin.y * n.y + lo.Origin.z * n.z) ? up : lo;
        var o = new Point3d(h.Origin[0], h.Origin[1], h.Origin[2]);
        double d = (o.x - face.Origin.x) * n.x + (o.y - face.Origin.y) * n.y + (o.z - face.Origin.z) * n.z;
        var origin = new Point3d(o.x - d * n.x, o.y - d * n.y, o.z - d * n.z);
        var x = new Vector3d(h.XAxis[0], h.XAxis[1], h.XAxis[2]);
        double xn = x.DotProduct(n);
        x = new Vector3d(x.x - xn * n.x, x.y - xn * n.y, x.z - xn * n.z);
        if (x.GetLength() < 1e-9) throw new Exception("the coordinate system X axis is perpendicular to the plate");
        x = x.Normalize();
        var y = n.CrossProduct(x).Normalize();
        var cs = new Matrix3d();
        cs.SetCoordSystem(origin, x, y, n);
        return cs;
    }

    public static SyncResult Sync(HoleRectSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        Validate(req);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>();
        int deleted = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var existing = Find(req.ComponentId).ToDictionary(f => f.Idx);
            var wanted = req.Items.Select(i => i.Index).ToHashSet();
            foreach (var kv in existing.Where(k => !wanted.Contains(k.Key)).ToList())
            { kv.Value.Owner.DelFeature(kv.Value.F); kv.Value.Owner.WriteToDb(); deleted++; }

            foreach (var h in req.Items.OrderBy(x => x.Index))
            {
                var r = new ItemResult { Index = h.Index };
                try
                {
                    var hash = Hash(h);
                    if (existing.TryGetValue(h.Index, out var ex))
                    {
                        if (ex.Hash == hash) { r.Status = "unchanged"; r.Handle = ex.F.Handle; results.Add(r); continue; }
                        ex.Owner.DelFeature(ex.F); ex.Owner.WriteToDb();
                        r.Status = "updated";
                    }
                    else r.Status = "created";

                    var plate = FindPlate(h.Plate);
                    CheckAgainstPlate(h, plate);
                    var cs = HoleCs(plate, h);
                    int holes0 = plate.NumberOfHoles;
                    var f = new ConnectionHolePlate(plate, cs);
                    bool circle = (h.Pattern ?? "rect") == "circle";
                    f.Arranger = circle
                        ? new Autodesk.AdvanceSteel.Arrangement.CircleArranger(new Matrix2d(), h.Radius, h.Nx)
                        : new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(new Matrix2d(), h.Dx, h.Dy, h.Nx, h.Ny);
                    f.SetHoleType((dynamic)Enum.ToObject(HoleTypeT, TypeCode(h)));
                    f.Hole = MakeHole(h);
                    // measured: the default cut depth is 50 mm, so thicker plates were only cut 50.5 mm deep
                    if (f.Depth < plate.Thickness + 1) f.Depth = plate.Thickness + 1;
                    plate.AddFeature(f);
                    f.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = req.ComponentId, i = h.Index, h = hash })));
                    f.markChanged(false);
                    plate.WriteToDb();
                    f.WriteToDb();

                    CheckOverlap(plate, f);
                    // read-back
                    int n = circle ? h.Nx : h.Nx * h.Ny;
                    if (plate.NumberOfHoles - holes0 != n) throw new Exception($"hole count read-back mismatch: plate gained {plate.NumberOfHoles - holes0}, expected {n}");
                    CheckValues(f, h);
                    if (circle)
                    {
                        if (f.Arranger is not Autodesk.AdvanceSteel.Arrangement.CircleArranger || f.Arranger.NumberOfElements != h.Nx || Math.Abs(f.Arranger.Radius - h.Radius) > 1e-6)
                            throw new Exception($"arranger read-back mismatch: {f.Arranger.GetType().Name} n={f.Arranger.NumberOfElements} r={f.Arranger.Radius}");
                    }
                    else if (f.Arranger.Nx != h.Nx || f.Arranger.Ny != h.Ny) throw new Exception($"arranger read-back mismatch: {f.Arranger.Nx}x{f.Arranger.Ny}");
                    CheckBody(plate, f, h, n);
                    r.Handle = f.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"HOLE item {h.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE holes.sync {SpikeLog.Short(req.ComponentId)} ROLLBACK (DiscardAllChanges)");
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                deleted = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }

    public static object List(string comp)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        return Find(comp).OrderBy(f => f.Comp).ThenBy(f => f.Idx).Select(f =>
        {
            Point3d[] pts = Array.Empty<Point3d>();
            try { f.F.GetElementOrigins(out pts); } catch { }
            return new
            {
                comp = f.Comp, idx = f.Idx, plate = f.Owner.Handle, handle = f.F.Handle,
                plateHoles = f.Owner.NumberOfHoles, plateBodyVolume = BodyVolume(f.Owner), thickness = f.Owner.Thickness,
                depths = HoleDepths(f.Owner, f.F, f.F.Hole.Diameter / 2).Select(x => Math.Round(x, 3)).ToArray(), cutDepth = f.F.Depth,
                pattern = f.F.Arranger is Autodesk.AdvanceSteel.Arrangement.CircleArranger ? "circle" : "rect", radius = f.F.Arranger.Radius,
                count = f.F.Arranger.NumberOfElements,
                nx = f.F.Arranger.Nx, ny = f.F.Arranger.Ny, dx = f.F.Arranger.Dx, dy = f.F.Arranger.Dy, diameter = f.F.Hole.Diameter,
                holeType = f.F.Hole.Type.ToString(),
                slotLength = (f.F.Hole as Autodesk.AdvanceSteel.Contours.SlottedHole)?.SlotLength, slotDirection = (f.F.Hole as Autodesk.AdvanceSteel.Contours.SlottedHole)?.SlotDirection.ToString(),
                sunkDepth = (f.F.Hole as Autodesk.AdvanceSteel.Contours.ExtendedHole)?.SunkDepth, headDiameter = (f.F.Hole as Autodesk.AdvanceSteel.Contours.ExtendedHole)?.HeadDiameter,
                alpha = (f.F.Hole as Autodesk.AdvanceSteel.Contours.ExtendedHole)?.Alpha_e, tappingRight = (f.F.Hole as Autodesk.AdvanceSteel.Contours.ExtendedHole)?.IsTappingRight,
                origins = pts.Select(p => new[] { Math.Round(p.x, 3), Math.Round(p.y, 3), Math.Round(p.z, 3) }).ToArray()
            };
        }).ToList();
    }
}

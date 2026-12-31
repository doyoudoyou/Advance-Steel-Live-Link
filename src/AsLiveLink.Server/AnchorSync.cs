using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>RectangularAnchorPattern.AtCentrePoint (PHASE-2.16 probe C): AnchorPattern(centre, X, Y), Nx/Ny/Dx/Dy,
/// WriteToDb, Connect(parts, location). Anchors are centred on the insertion point and cut one hole per anchor in every
/// connected part. Diameter / length / standard / grade are optional (3.13); default = AS (GBR: M20 x 300, "HOLDING DOWN BOLTS", 4.6).
/// Read-back: count, spacing, in-plane anchor positions, one new hole per anchor in every part, connected objects.</summary>
public static class AnchorSync
{
    const int MaxAnchors = 1000;
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
    static readonly Dictionary<int, string> Locations = new() { [0] = "kOnSite", [1] = "kSiteDrill", [2] = "kInShop" };

    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));
    static double Len(double[] v) => Math.Sqrt(v.Sum(x => x * x));
    static double[] Unit(double[] v) { var l = Len(v); return v.Select(x => x / l).ToArray(); }
    static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

    static void Validate(AnchorSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var a in req.Items)
        {
            if (!seen.Add(a.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {a.Index}");
            if (!Finite(a.Origin) || !Finite(a.XDir) || !Finite(a.YDir)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: point / coordinate system must be finite");
            if (Len(a.XDir) < 1e-9 || Len(a.YDir) < 1e-9) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: coordinate system axes must be non-zero");
            if (Math.Abs(Dot(Unit(a.XDir), Unit(a.YDir))) > 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: coordinate system X and Y must be perpendicular");
            if (a.Radius != 0 || a.Count != 0)
            {
                if (double.IsNaN(a.Radius) || double.IsInfinity(a.Radius) || !(a.Radius > 0)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: radius must be > 0");
                if (a.Count < 2) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: number of anchors must be >= 2");
                if (a.Count > MaxAnchors) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: more than {MaxAnchors} anchors");
                // AS default anchor M20: neighbours closer than 20 mm overlap
                double dia = a.Diameter > 0 ? a.Diameter : 20;
                if (2 * a.Radius * Math.Sin(Math.PI / a.Count) <= dia) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: {a.Count} anchors of diameter {dia} overlap on radius {a.Radius}");
            }
            else
            {
            if (a.Nx < 1 || a.Ny < 1) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: noOfBoltsX and noOfBoltsY must be >= 1");
            if ((long)a.Nx * a.Ny > MaxAnchors) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: more than {MaxAnchors} anchors");
            foreach (var (n, d, nm) in new[] { (a.Nx, a.Dx, "X"), (a.Ny, a.Dy, "Y") })
            {
                if (double.IsNaN(d) || double.IsInfinity(d) || d < 0) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: spacing{nm} must be finite and >= 0");
                if (n > 1 && !(d > 0)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: spacing{nm} must be > 0 when there is more than one anchor in {nm}");
            }
            }
            foreach (var (v, nm) in new[] { (a.Diameter, "anchorDiameter"), (a.Length, "anchorLength") })
                if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: {nm} must be finite and >= 0 (0 = Advance Steel default)");
            if (!Locations.ContainsKey(a.Location)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: boltConnectionType must be 0 (on site), 1 (site drill) or 2 (in shop)");
            if (a.ConnectTo == null || a.ConnectTo.Length < 1) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: objectsToConnect needs at least 1 part");
            if (a.ConnectTo.Any(string.IsNullOrWhiteSpace)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: objectsToConnect contains an empty handle");
            if (a.ConnectTo.Distinct(StringComparer.OrdinalIgnoreCase).Count() != a.ConnectTo.Length) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: objectsToConnect contains duplicate handles");
        }
    }

    static AtomicElement FindPart(string handle)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
                return fo is Beam || fo is PlateBase ? (AtomicElement)fo : throw new Exception($"handle {handle} is a {fo.GetType().Name}; anchors connect to beams and plates only");
        }
        throw new Exception($"no object with handle {handle} in the model");
    }

    static HashSet<string> Connected(AnchorPattern p)
    {
        p.GetConnectedObjects(out IEnumerable<AsObjectId> ids, p.AssemblyLocation);
        return (ids ?? Enumerable.Empty<AsObjectId>()).Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)?.Handle)
            .Where(h => h != null).Select(h => h.ToUpperInvariant()).ToHashSet();
    }


    /// <summary>Every point on the circle, evenly spaced (start angle is AS's choice). Throws with a reason.</summary>
    static void CheckCircle(Point3d[] pts, double[] c, double[] ux, double[] uy, double r, int n, string what)
    {
        if (pts.Length != n) throw new Exception($"{what} count read-back mismatch: {pts.Length}, expected {n}");
        var ang = new List<double>();
        foreach (var m in pts)
        {
            var dv = new[] { m.x - c[0], m.y - c[1], m.z - c[2] };
            double ex = dv[0] * ux[0] + dv[1] * ux[1] + dv[2] * ux[2], ey = dv[0] * uy[0] + dv[1] * uy[1] + dv[2] * uy[2];
            double rr = Math.Sqrt(ex * ex + ey * ey);
            if (Math.Abs(rr - r) > 1e-3) throw new Exception($"{what} at ({m.x:F2},{m.y:F2},{m.z:F2}) is {rr:F4} from the centre, expected radius {r}");
            ang.Add(Math.Atan2(ey, ex));
        }
        ang.Sort();
        double step = 2 * Math.PI / n;
        for (int i = 0; i < ang.Count; i++)
        {
            double gap = (i + 1 < ang.Count ? ang[i + 1] : ang[0] + 2 * Math.PI) - ang[i];
            if (Math.Abs(gap - step) > 1e-6) throw new Exception($"{what}s are not evenly spaced: gap {gap * 180 / Math.PI:F4} deg, expected {step * 180 / Math.PI:F4}");
        }
    }

    /// <summary>3.13 (probe debug.conndef): size / standard / grade set before WriteToDb drive the anchor and its holes.
    /// Order matters: setting the diameter resets the length to the AS table value, so the length is set last.
    /// AS silently accepts a diameter / standard / grade that is not in its anchor table: the part name becomes empty and
    /// the length falls back to 40 mm - that is what VerifySize rejects.</summary>
    static void ApplySize(AnchorPattern p, AnchorItem a)
    {
        if (!string.IsNullOrWhiteSpace(a.Standard)) p.Standard = a.Standard.Trim();
        if (!string.IsNullOrWhiteSpace(a.Grade)) p.Grade = a.Grade.Trim();
        if (a.Diameter > 0) p.ScrewDiameter = a.Diameter;
        if (a.Length > 0) p.ScrewLength = a.Length;
    }

    static void VerifySize(AnchorPattern p, AnchorItem a)
    {
        string part; try { part = p.AnchorPartName; } catch { part = null; }
        if (string.IsNullOrWhiteSpace(part))
            throw new Exception($"anchor size not in the Advance Steel anchor table (standard '{p.Standard}', grade '{p.Grade}', diameter {p.ScrewDiameter}, length {p.ScrewLength}): AS would create an anchor without a part name");
        if (!string.IsNullOrWhiteSpace(a.Standard) && p.Standard != a.Standard.Trim()) throw new Exception($"anchor standard read-back mismatch: '{p.Standard}'");
        if (!string.IsNullOrWhiteSpace(a.Grade) && p.Grade != a.Grade.Trim()) throw new Exception($"anchor grade read-back mismatch: '{p.Grade}'");
        if (a.Diameter > 0 && Math.Abs(p.ScrewDiameter - a.Diameter) > 1e-6) throw new Exception($"anchor diameter read-back mismatch: {p.ScrewDiameter}");
        if (a.Length > 0 && Math.Abs(p.ScrewLength - a.Length) > 1e-6) throw new Exception($"anchor length read-back mismatch: {p.ScrewLength} (AS may not allow this length for the diameter)");
    }

    static string SizeKey(AnchorItem a) => $"{a.Diameter:R}|{a.Length:R}|{a.Standard?.Trim()}|{a.Grade?.Trim()}";

    /// <summary>Every point inside the part extent in the pattern plane (1 mm).</summary>
    static void CheckInPart(AtomicElement part, string handle, Point3d[] pts, double[] ux, double[] uy, string what)
    {
        if (PartFootprint.FirstOutside(part, pts, ux, uy) is Point3d m)
            throw new Exception($"{what}s do not fall on {handle}: {what} at ({m.x:F1},{m.y:F1},{m.z:F1}) is outside the part");
    }

    /// <summary>CircularAnchorPattern (probe debug.circac): AnchorPattern(centre, X, Y), ArrangerType kCircle, BoundedSide kAll,
    /// NumberOfScrews + Radius (default radius is 0, so radius is required), WriteToDb, read the AS positions, check them on
    /// every part, Connect. Read-back: count, radius, arranger type, location, connection, positions on the circle.</summary>
    static SyncCore.Entry CircEntry(AnchorItem a)
    {
        var ux = Unit(a.XDir); var uy = Unit(a.YDir);
        var targets = a.ConnectTo.Select(x => x.Trim().ToUpperInvariant()).ToArray();
        var h = SyncCore.HashOf($"anchorcirc|{SyncCore.F(a.Origin)}|{SyncCore.F(ux)}|{SyncCore.F(uy)}|{a.Count}|{a.Radius:R}|{a.Location}|{string.Join(",", targets)}|{SizeKey(a)}");
        return new SyncCore.Entry(a.Index, h,
            () =>
            {
                var parts = targets.Select(FindPart).ToArray();
                var p = new AnchorPattern(new Point3d(a.Origin[0], a.Origin[1], a.Origin[2]), new Vector3d(ux[0], ux[1], ux[2]), new Vector3d(uy[0], uy[1], uy[2]));
                p.ArrangerType = Autodesk.AdvanceSteel.Arrangement.Arranger.eArrangerType.kCircle;
                p.BoundedSide = AnchorPattern.eBoundedSide.kAll;
                p.RefPoint = new Point3d(a.Origin[0], a.Origin[1], a.Origin[2]);
                p.NumberOfScrews = a.Count; p.Radius = a.Radius;
                ApplySize(p, a);
                if (p.WriteToDb() is not { } oid || oid.IsNull()) throw new Exception("anchor WriteToDb returned null ObjectId");
                p.GetMidpoints(out Point3d[] mids);
                CheckCircle(mids, a.Origin, ux, uy, a.Radius, a.Count, "anchor");
                for (int k = 0; k < parts.Length; k++) CheckInPart(parts[k], targets[k], mids, ux, uy, "anchor");
                var before = parts.Select(x => x.NumberOfHoles).ToArray();
                p.Connect(parts.Cast<FilerObject>().ToArray(), (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), Locations[a.Location]));
                p.WriteToDb();
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i].WriteToDb();
                    int delta = parts[i].NumberOfHoles - before[i];
                    if (delta != a.Count) throw new Exception($"anchors do not fall on {targets[i]}: got {delta} new holes, expected {a.Count}");
                }
                return p;
            },
            fo =>
            {
                if (fo is not AnchorPattern p) throw new Exception("object is not an anchor pattern");
                VerifySize(p, a);
                if (p.ArrangerType != Autodesk.AdvanceSteel.Arrangement.Arranger.eArrangerType.kCircle) throw new Exception($"arranger read-back mismatch: {p.ArrangerType}");
                if (p.NumberOfScrews != a.Count) throw new Exception($"count read-back mismatch: {p.NumberOfScrews}");
                if (Math.Abs(p.Radius - a.Radius) > 1e-6) throw new Exception($"radius read-back mismatch: {p.Radius}");
                if (p.AssemblyLocation.ToString() != Locations[a.Location]) throw new Exception($"connection type read-back mismatch: {p.AssemblyLocation}");
                var conn = Connected(p);
                var missing = targets.Where(t => !conn.Contains(t)).ToArray();
                if (missing.Length > 0) throw new Exception($"anchors are not connected to {string.Join(", ", missing)}");
                p.GetMidpoints(out Point3d[] mids);
                CheckCircle(mids, a.Origin, ux, uy, a.Radius, a.Count, "anchor");
            });
    }

    public static SyncResult Sync(AnchorSyncRequest req)
    {
        Validate(req);
        var entries = req.Items.Select(a =>
        {
            if (a.Radius > 0) return CircEntry(a);
            var ux = Unit(a.XDir); var uy = Unit(a.YDir);
            var targets = a.ConnectTo.Select(x => x.Trim().ToUpperInvariant()).ToArray();
            int n = a.Nx * a.Ny;
            var h = SyncCore.HashOf($"anchorrect|{SyncCore.F(a.Origin)}|{SyncCore.F(ux)}|{SyncCore.F(uy)}|{a.Nx}|{a.Ny}|{a.Dx:R}|{a.Dy:R}|{a.Location}|{string.Join(",", targets)}|{SizeKey(a)}");
            // expected anchor centres (in-plane), grid centred on the origin
            var expect = new List<double[]>();
            for (int i = 0; i < a.Nx; i++)
                for (int j = 0; j < a.Ny; j++)
                {
                    double sx = (i - (a.Nx - 1) / 2.0) * a.Dx, sy = (j - (a.Ny - 1) / 2.0) * a.Dy;
                    expect.Add(new[] { a.Origin[0] + ux[0] * sx + uy[0] * sy, a.Origin[1] + ux[1] * sx + uy[1] * sy, a.Origin[2] + ux[2] * sx + uy[2] * sy });
                }
            return new SyncCore.Entry(a.Index, h,
                () =>
                {
                    var parts = targets.Select(FindPart).ToArray();
                    // Measured (anchor_test first run): an anchor grid half off the plate still added 4 holes to it, so the
                    // hole count alone does not prove the anchors are on the part. Require every anchor centre to lie within
                    // the part's extent in the pattern plane (1 mm tolerance; extent = projection of the body on X / Y).
                    // PHASE-2.24: plates are checked against their contour polygon, not their bounding box.
                    for (int k = 0; k < parts.Length; k++)
                        if (PartFootprint.FirstOutside(parts[k], expect, ux, uy) is Point3d e)
                            throw new Exception($"anchors do not fall on {targets[k]}: anchor at ({e.x:F1},{e.y:F1},{e.z:F1}) is outside the part");
                    var before = parts.Select(p => p.NumberOfHoles).ToArray();
                    var p = new AnchorPattern(new Point3d(a.Origin[0], a.Origin[1], a.Origin[2]), new Vector3d(ux[0], ux[1], ux[2]), new Vector3d(uy[0], uy[1], uy[2]));
                    p.Nx = a.Nx; p.Ny = a.Ny;
                    if (a.Nx > 1) p.Dx = a.Dx;
                    if (a.Ny > 1) p.Dy = a.Dy;
                    ApplySize(p, a);
                    if (p.WriteToDb() is not { } oid || oid.IsNull()) throw new Exception("anchor WriteToDb returned null ObjectId");
                    p.Connect(parts.Cast<FilerObject>().ToArray(), (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), Locations[a.Location]));
                    p.WriteToDb();
                    for (int i = 0; i < parts.Length; i++)
                    {
                        parts[i].WriteToDb();
                        int delta = parts[i].NumberOfHoles - before[i];
                        if (delta != n) throw new Exception($"anchors do not fall on {targets[i]}: got {delta} new holes, expected {n}");
                    }
                    return p;
                },
                fo =>
                {
                    if (fo is not AnchorPattern p) throw new Exception("object is not an anchor pattern");
                    VerifySize(p, a);
                    if (p.Nx != a.Nx || p.Ny != a.Ny || p.NumberOfScrews != n) throw new Exception($"count read-back mismatch: {p.Nx}x{p.Ny} ({p.NumberOfScrews})");
                    if ((a.Nx > 1 && Math.Abs(p.Dx - a.Dx) > 1e-6) || (a.Ny > 1 && Math.Abs(p.Dy - a.Dy) > 1e-6)) throw new Exception($"spacing read-back mismatch: {p.Dx},{p.Dy}");
                    if (p.AssemblyLocation.ToString() != Locations[a.Location]) throw new Exception($"connection type read-back mismatch: {p.AssemblyLocation}");
                    var conn = Connected(p);
                    var missing = targets.Where(t => !conn.Contains(t)).ToArray();
                    if (missing.Length > 0) throw new Exception($"anchors are not connected to {string.Join(", ", missing)}");
                    // positions: compared in the pattern plane only (bolts move along the normal after Connect, Phase 2.4)
                    p.GetMidpoints(out Point3d[] mids);
                    if (mids.Length != n) throw new Exception($"anchor position read-back: {mids.Length} midpoints, expected {n}");
                    foreach (var e in expect)
                    {
                        double best = mids.Min(m =>
                        {
                            var dv = new[] { m.x - e[0], m.y - e[1], m.z - e[2] };
                            double ex = Dot(dv, ux), ey = Dot(dv, uy);
                            return Math.Sqrt(ex * ex + ey * ey);
                        });
                        if (best > 1e-3) throw new Exception($"no anchor at ({e[0]:F1},{e[1]:F1},{e[2]:F1}) (nearest {best:F3} mm off in the pattern plane)");
                    }
                });
        }).ToList();
        return SyncCore.Run(req.ComponentId, entries);
    }

    public static object List(string comp)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        return SyncEngine.FindTagged(comp).OrderBy(t => t.Idx).Select(t =>
        {
            if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is not AnchorPattern p) return null;
            p.GetMidpoints(out Point3d[] mids);
            return new
            {
                idx = t.Idx, handle = p.Handle, nx = p.Nx, ny = p.Ny, dx = p.Dx, dy = p.Dy, count = p.NumberOfScrews,
                location = p.AssemblyLocation.ToString(), diameter = p.ScrewDiameter,
                // PHASE-2.24: AnchorPattern.Length is the arranger (grid) length, not the anchor; the anchor is ScrewLength.
                screwLength = p.ScrewLength, arrangerLength = p.Length,
                bodyZ = new[] { Math.Round(p.GetModeler(NormalBody).Vertices.Min(q => q.z), 3), Math.Round(p.GetModeler(NormalBody).Vertices.Max(q => q.z), 3) },
                standard = p.Standard, grade = p.Grade, partName = p.AnchorPartName,
                midpoints = mids.Select(m => new[] { Math.Round(m.x, 3), Math.Round(m.y, 3), Math.Round(m.z, 3) }).ToArray(),
                connected = Connected(p).Where(h => !string.Equals(h, p.Handle, StringComparison.OrdinalIgnoreCase)).OrderBy(h => h).ToArray()
            };
        }).Where(x => x != null).ToList();
    }
}

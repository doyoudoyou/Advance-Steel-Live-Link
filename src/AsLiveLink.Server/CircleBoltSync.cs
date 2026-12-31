using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>CircularBoltPattern.AtCentrePoint / ByCircle (PHASE-2.18 probe debug.circrot).
/// CircleScrewBoltPattern(centre, X, Y) + NumberOfScrews / Radius / ScrewDiameter -> WriteToDb -> (optional) Connect.
/// Measured: a circle completely off the plate connects silently with 0 holes, so every bolt is checked against the
/// part extent before Connect (bolt positions are read from AS after WriteToDb, not predicted). Read-back: count,
/// every bolt on the circle (in-plane radius), bolts evenly spaced, diameter, holes added per part.</summary>
public static class CircleBoltSync
{
    const int MaxBolts = 1000;
    static readonly Dictionary<string, string> Locations = new() { ["onSite"] = "kOnSite", ["siteDrill"] = "kSiteDrill", ["inShop"] = "kInShop" };
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");

    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));
    static double Len(double[] v) => Math.Sqrt(v.Sum(x => x * x));
    static double[] Unit(double[] v) { var l = Len(v); return v.Select(x => x / l).ToArray(); }
    static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    static double Dp(Point3d q, double[] u) => q.x * u[0] + q.y * u[1] + q.z * u[2];

    static void Validate(CircBoltSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var b in req.Items)
        {
            if (!seen.Add(b.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {b.Index}");
            if (!Finite(b.Origin) || !Finite(b.XDir) || !Finite(b.YDir)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: centre / X / Y must be finite x,y,z");
            if (Len(b.XDir) < 1e-9 || Len(b.YDir) < 1e-9) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: X and Y directions must be non-zero");
            if (Math.Abs(Dot(Unit(b.XDir), Unit(b.YDir))) > 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: X and Y directions must be perpendicular");
            if (b.Count < 2) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: noOfBolts must be >= 2");
            if (b.Count > MaxBolts) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: more than {MaxBolts} bolts");
            if (!(b.Radius > 0) || double.IsInfinity(b.Radius)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: radius must be > 0");
            if (!(b.Diameter > 0) || double.IsInfinity(b.Diameter)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: diameter must be > 0");
            // neighbouring bolts on the circle are 2 r sin(pi / N) apart; closer than one diameter they overlap
            if (2 * b.Radius * Math.Sin(Math.PI / b.Count) <= b.Diameter)
                throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: {b.Count} bolts of diameter {b.Diameter} overlap on radius {b.Radius} (spacing {2 * b.Radius * Math.Sin(Math.PI / b.Count):F2})");
            if (b.Location != null && !Locations.ContainsKey(b.Location)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: boltConnectionType must be 0, 1 or 2");
            if (b.ConnectTo != null)
            {
                if (b.ConnectTo.Any(string.IsNullOrWhiteSpace)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: objectsToConnect contains an empty handle");
                if (b.ConnectTo.Distinct(StringComparer.OrdinalIgnoreCase).Count() != b.ConnectTo.Length) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: objectsToConnect contains duplicate handles");
            }
        }
    }

    static AtomicElement FindPart(string handle)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
                return fo is Beam || fo is PlateBase ? (AtomicElement)fo : throw new Exception($"handle {handle} is a {fo.GetType().Name}; only beams and plates can be connected");
        }
        throw new Exception($"no object with handle {handle} in the model");
    }

    public static SyncResult Sync(CircBoltSyncRequest req)
    {
        Validate(req);
        var entries = req.Items.Select(b =>
        {
            var ux = Unit(b.XDir); var uy = Unit(b.YDir);
            var loc = b.Location ?? "inShop";
            var targets = (b.ConnectTo ?? Array.Empty<string>()).Select(x => x.Trim().ToUpperInvariant()).ToArray();
            var h = SyncCore.HashOf($"boltcirc|{SyncCore.F(b.Origin)}|{SyncCore.F(ux)}|{SyncCore.F(uy)}|{b.Count}|{b.Radius:R}|{b.Diameter:R}|{loc}|{string.Join(",", targets)}");
            void CheckOnCircle(Point3d[] mids, string when)
            {
                if (mids.Length != b.Count) throw new Exception($"bolt count read-back mismatch ({when}): {mids.Length}, expected {b.Count}");
                var ang = new List<double>();
                foreach (var m in mids)
                {
                    var dv = new[] { m.x - b.Origin[0], m.y - b.Origin[1], m.z - b.Origin[2] };
                    double ex = Dot(dv, ux), ey = Dot(dv, uy), r = Math.Sqrt(ex * ex + ey * ey);
                    if (Math.Abs(r - b.Radius) > 1e-3) throw new Exception($"bolt at ({m.x:F2},{m.y:F2},{m.z:F2}) is {r:F4} from the centre, expected radius {b.Radius} ({when})");
                    ang.Add(Math.Atan2(ey, ex));
                }
                ang.Sort();
                double step = 2 * Math.PI / b.Count;
                for (int i = 0; i < ang.Count; i++)
                {
                    double gap = (i + 1 < ang.Count ? ang[i + 1] : ang[0] + 2 * Math.PI) - ang[i];
                    if (Math.Abs(gap - step) > 1e-6) throw new Exception($"bolts are not evenly spaced: gap {gap * 180 / Math.PI:F4} deg, expected {step * 180 / Math.PI:F4} ({when})");
                }
            }
            return new SyncCore.Entry(b.Index, h,
                () =>
                {
                    var p = new CircleScrewBoltPattern(new Point3d(b.Origin[0], b.Origin[1], b.Origin[2]), new Vector3d(ux[0], ux[1], ux[2]), new Vector3d(uy[0], uy[1], uy[2]));
                    p.NumberOfScrews = b.Count; p.Radius = b.Radius; p.ScrewDiameter = b.Diameter;
                    if (p.WriteToDb() is not { } oid || oid.IsNull()) throw new Exception("bolt WriteToDb returned null ObjectId");
                    if (targets.Length == 0) return p;
                    p.GetMidpoints(out Point3d[] mids);
                    CheckOnCircle(mids, "before connect");
                    var parts = targets.Select(FindPart).ToArray();
                    for (int k = 0; k < parts.Length; k++)
                        if (PartFootprint.FirstOutside((AtomicElement)parts[k], mids, ux, uy) is Point3d m)
                            throw new Exception($"bolts do not fall on {targets[k]}: bolt at ({m.x:F1},{m.y:F1},{m.z:F1}) is outside the part");
                    var before = parts.Select(x => x.NumberOfHoles).ToArray();
                    p.Connect(parts.Cast<FilerObject>().ToArray(), (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), Locations[loc]));
                    p.WriteToDb();
                    for (int k = 0; k < parts.Length; k++)
                    {
                        parts[k].WriteToDb();
                        var delta = parts[k].NumberOfHoles - before[k];
                        if (delta != b.Count) throw new Exception($"bolts do not fall on {targets[k]}: got {delta} new holes, expected {b.Count}");
                    }
                    return p;
                },
                fo =>
                {
                    if (fo is not CircleScrewBoltPattern p) throw new Exception("object is not a circular bolt pattern");
                    if (p.NumberOfScrews != b.Count) throw new Exception($"count read-back mismatch: {p.NumberOfScrews}");
                    if (Math.Abs(p.Radius - b.Radius) > 1e-6) throw new Exception($"radius read-back mismatch: {p.Radius}");
                    if (Math.Abs(p.ScrewDiameter - b.Diameter) > 1e-6) throw new Exception($"diameter read-back mismatch: {p.ScrewDiameter}");
                    p.GetMidpoints(out Point3d[] mids);
                    CheckOnCircle(mids, "read-back");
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
            if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is not CircleScrewBoltPattern p) return null;
            p.GetMidpoints(out Point3d[] mids);
            return new
            {
                idx = t.Idx, handle = p.Handle, count = p.NumberOfScrews, radius = p.Radius, diameter = p.ScrewDiameter,
                midpoints = mids.Select(m => new[] { Math.Round(m.x, 3), Math.Round(m.y, 3), Math.Round(m.z, 3) }).ToArray()
            };
        }).Where(x => x != null).ToList();
    }
}

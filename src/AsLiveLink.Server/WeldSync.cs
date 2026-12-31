using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>WeldPoint.ByPoint / WeldLine.ByPolyCurve (PHASE-2.16 probe). Dynamo order: ctor(points, X, Y) -> WriteToDb -> Connect(parts, location).
/// Welds have no body, so read-back is: connected objects contain every requested part, assembly location, weld point centre,
/// weld line length = 2 x polyline length: AS creates a double fillet weld (kDoubleFilletWeld) with an upper and a lower seam, and Length is the sum of both seams (debug.oddities: SingleSeamLength 300, Length 600, seams 10 mm apart).
/// AS does not check where a weld is; this sync requires every weld point / weld line vertex and a point at least every 50 mm along each segment to lie
/// within 1 mm of the body of every connected part (see CheckNear).</summary>
public static class WeldSync
{
    const double BoxTol = 1.0;
    /// <summary>Max spacing (mm) of the weld line points checked against the part bodies.</summary>
    const double SampleStep = 50.0;
    const double CenterOffset = 5.0;
    static readonly Dictionary<string, string> Locations = new() { ["onSite"] = "kOnSite", ["inShop"] = "kInShop" };
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");

    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));
    static Point3d P(double[] v) => new Point3d(v[0], v[1], v[2]);
    static double Dist(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

    static void Validate(WeldSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var w in req.Items)
        {
            if (!seen.Add(w.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {w.Index}");
            if (w.Kind != "point" && w.Kind != "line") throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: Kind must be point or line");
            if (w.Points == null || w.Points.Any(p => !Finite(p))) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: points must be finite x,y,z");
            if (w.Kind == "point" && w.Points.Length != 1) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: a weld point needs exactly 1 point");
            if (w.Kind == "line")
            {
                if (w.Points.Length < 2) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: a weld line needs at least 2 points");
                for (int i = 1; i < w.Points.Length; i++)
                    if (Dist(w.Points[i - 1], w.Points[i]) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: zero-length segment at point {i}");
                if (w.Closed && w.Points.Length < 3) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: a closed weld line needs at least 3 points");
            }
            if (w.ConnectTo == null || w.ConnectTo.Length < 2) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: objectsToConnect needs at least 2 parts");
            if (w.ConnectTo.Any(string.IsNullOrWhiteSpace)) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: objectsToConnect contains an empty handle");
            if (w.ConnectTo.Distinct(StringComparer.OrdinalIgnoreCase).Count() != w.ConnectTo.Length) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: objectsToConnect contains duplicate handles");
            if (w.Location != null && !Locations.ContainsKey(w.Location)) throw new RpcException(ErrorCodes.Rejected, $"item {w.Index}: connection type must be onSite or inShop");
        }
    }

    static AtomicElement FindPart(string handle)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
                return fo is Beam || fo is PlateBase ? (AtomicElement)fo : throw new Exception($"handle {handle} is a {fo.GetType().Name}; only beams and plates can be welded");
        }
        throw new Exception($"no object with handle {handle} in the model");
    }

    /// <summary>2026-10-14 (probe debug.weldfp): every weld point / weld line vertex and segment midpoint must be on the part
    /// body: ModelerBody.Contains(point) at the point or 1 mm away along +-X / +-Y / +-Z (face points count as inside).
    /// Replaces the bounding-box check, which accepted points beside a beam flange, inside a diagonal beam's box and over a
    /// plate opening. ClosestPointTo is not used: on a plate it ignores openings (distance 0 over a hole).</summary>
    static void CheckNear(AtomicElement part, string handle, IEnumerable<double[]> pts)
    {
        var body = part.GetModeler(NormalBody);
        try
        {
            bool In(double x, double y, double z) { try { return body.Contains(new Point3d(x, y, z)); } catch { return false; } }
            foreach (var p in pts)
            {
                bool ok = In(p[0], p[1], p[2]);
                foreach (var (a, b, c) in new[] { (BoxTol, 0.0, 0.0), (-BoxTol, 0.0, 0.0), (0.0, BoxTol, 0.0), (0.0, -BoxTol, 0.0), (0.0, 0.0, BoxTol), (0.0, 0.0, -BoxTol) })
                    if (!ok && In(p[0] + a, p[1] + b, p[2] + c)) ok = true;
                if (!ok) throw new Exception($"weld point ({p[0]:F1},{p[1]:F1},{p[2]:F1}) is not at part {handle} (more than {BoxTol} mm from its body)");
            }
        }
        finally { try { body.Dispose(); } catch { } }
    }

    /// <summary>Parts connected to a weld. Measured (debug.weld2): GetConnectedObjects only returns the parts at the weld's own
    /// assembly location level (an on-site weld lists them under kOnSite, not kInShop).</summary>
    static HashSet<string> Connected(WeldPattern e)
    {
        e.GetConnectedObjects(out IEnumerable<AsObjectId> ids, e.AssemblyLocation);
        return (ids ?? Enumerable.Empty<AsObjectId>()).Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)?.Handle)
            .Where(h => h != null).Select(h => h.ToUpperInvariant()).ToHashSet();
    }

    public static SyncResult Sync(WeldSyncRequest req)
    {
        Validate(req);
        var entries = req.Items.Select(w =>
        {
            var loc = w.Location ?? "inShop";
            var targets = w.ConnectTo.Select(x => x.Trim().ToUpperInvariant()).ToArray();
            // Dynamo passes the closing point again for a closed polycurve (probe B2 did the same); do so here.
            var pts = w.Points.ToList();
            if (w.Kind == "line" && w.Closed && Dist(pts[0], pts[^1]) > 1e-6) pts.Add(pts[0]);
            double geomLen = 0;
            for (int i = 1; i < pts.Count; i++) geomLen += Dist(pts[i - 1], pts[i]);
            var h = SyncCore.HashOf($"weld|{w.Kind}|{string.Join(";", pts.Select(SyncCore.F))}|{w.Closed}|{loc}|{string.Join(",", targets)}");
            return new SyncCore.Entry(w.Index, h,
                () =>
                {
                    var parts = targets.Select(FindPart).ToArray();
                    var probe = pts.ToList();
                    // sample every segment at most SampleStep apart (3.10b; 3.10 only checked the midpoint)
                    for (int i = 1; i < pts.Count; i++)
                    {
                        int n = Math.Max(2, (int)Math.Ceiling(Dist(pts[i - 1], pts[i]) / SampleStep));
                        for (int k = 1; k < n; k++)
                        {
                            double t = (double)k / n;
                            probe.Add(new[] { pts[i - 1][0] + t * (pts[i][0] - pts[i - 1][0]), pts[i - 1][1] + t * (pts[i][1] - pts[i - 1][1]), pts[i - 1][2] + t * (pts[i][2] - pts[i - 1][2]) });
                        }
                    }
                    for (int i = 0; i < parts.Length; i++) CheckNear(parts[i], targets[i], probe);
                    WeldPattern weld = w.Kind == "point"
                        ? new WeldPoint(P(pts[0]), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0))
                        : new WeldLine(pts.Select(P).ToArray(), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)) { IsClosed = w.Closed };
                    if (weld.WriteToDb() is not { } oid || oid.IsNull()) throw new Exception("weld WriteToDb returned null ObjectId");
                    weld.Connect(parts.Cast<FilerObject>().ToArray(), (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), Locations[loc]));
                    return weld;
                },
                fo =>
                {
                    if (fo is not WeldPattern weld || (w.Kind == "point") != (fo is WeldPoint)) throw new Exception($"object is not a weld {w.Kind}");
                    if (weld.AssemblyLocation.ToString() != Locations[loc]) throw new Exception($"connection type read-back mismatch: {weld.AssemblyLocation}");
                    var conn = Connected(weld);
                    var missing = targets.Where(t => !conn.Contains(t)).ToArray();
                    if (missing.Length > 0) throw new Exception($"weld is not connected to {string.Join(", ", missing)} (connected: {string.Join(", ", conn)})");
                    if (w.Kind == "point")
                    {
                        // Measured (debug.weld2): GetCenterPoint = input point - 5 mm along the weld CS Z (X x Y = +Z here),
                        // independent of thickness (6 / 10) and of Connect. Reason not known.
                        var c = weld.GetCenterPoint();
                        if (Dist(new[] { c.x, c.y, c.z + CenterOffset }, pts[0]) > 1e-3) throw new Exception($"weld point position read-back mismatch: ({c.x:F3},{c.y:F3},{c.z:F3})");
                    }
                    else
                    {
                        if (weld.IsClosed != w.Closed) throw new Exception($"closed read-back mismatch: {weld.IsClosed}");
                        if (Math.Abs(weld.Length - 2 * geomLen) > 1e-3) throw new Exception($"weld line length read-back mismatch: {weld.Length:F3}, expected 2 x {geomLen:F3} (probe 2.16)");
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
            var fo = DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal);
            if (fo is not WeldPattern w) return null;
            var c = w.GetCenterPoint();
            return new
            {
                idx = t.Idx, handle = w.Handle, kind = w is WeldPoint ? "point" : "line", location = w.AssemblyLocation.ToString(),
                closed = w.IsClosed, length = Math.Round(w.Length, 3), thickness = w.Thickness,
                center = new[] { Math.Round(c.x, 3), Math.Round(c.y, 3), Math.Round(c.z, 3) }, point = w is WeldPoint ? new[] { Math.Round(c.x, 3), Math.Round(c.y, 3), Math.Round(c.z + CenterOffset, 3) } : null,
                connected = Connected(w).Where(h => !string.Equals(h, w.Handle, StringComparison.OrdinalIgnoreCase)).OrderBy(h => h).ToArray()
            };
        }).Where(x => x != null).ToList();
    }
}

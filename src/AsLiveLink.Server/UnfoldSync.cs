using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;

namespace AsLiveLink.Server;

/// <summary>UnFoldedBeam.* (PHASE-2.19 probes debug.groupc / debug.unfold2). UnfoldedStraightBeam(section, start, end, vZ, t).
/// Measured: the section polyline must be given in the beam's local 2D frame (z = 0), with local x = beam direction x vZ and
/// local y = vZ, origin at the start point; a section given in world coordinates collapses to a flat strip with no error.
/// Arcs are stored as rounded corners (vertex + radius). Read-back: thickness, length, every section vertex in world
/// coordinates (1e-3 mm), every radius, and a volume sanity band (catches a collapsed section).</summary>
public static class UnfoldSync
{
    static bool Finite(double[] v, int n = 3) => v != null && v.Length == n && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));
    static double Len(double[] v) => Math.Sqrt(v.Sum(x => x * x));
    static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
    static double[] Unit(double[] v) { var l = Len(v); return v.Select(x => x / l).ToArray(); }

    /// <summary>Local frame: X = d x Y, Y = orientation made square to d.</summary>
    public static (double[] d, double[] x, double[] y) Frame(UnfoldItem b)
    {
        var d = Unit(Sub(b.End, b.Start));
        var z = b.ZAxis ?? new double[] { 0, 0, 1 };
        var yv = Sub(z, d.Select(c => c * Dot(z, d)).ToArray());
        var y = Unit(yv);
        return (d, Unit(Cross(d, y)), y);
    }

    static void Validate(UnfoldSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var b in req.Items)
        {
            if (!seen.Add(b.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {b.Index}");
            if (!Finite(b.Start) || !Finite(b.End)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: start / end must be finite x,y,z");
            if (Len(Sub(b.End, b.Start)) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: start and end are the same point");
            if (b.ZAxis != null && (!Finite(b.ZAxis) || Len(b.ZAxis) < 1e-9)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: orientation must be a non-zero vector");
            var d = Unit(Sub(b.End, b.Start)); var z = Unit(b.ZAxis ?? new double[] { 0, 0, 1 });
            if (Len(Cross(d, z)) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: orientation is parallel to the beam");
            if (!(b.Thickness > 0) || double.IsInfinity(b.Thickness)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: thickness must be > 0");
            if (b.Points == null || b.Points.Length < 2 || b.Points.Any(p => !Finite(p, 2))) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: section needs at least 2 finite local x,y points");
            if (b.Radii == null || b.Radii.Length != b.Points.Length || b.Radii.Any(r => double.IsNaN(r) || double.IsInfinity(r) || r < 0))
                throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: one radius >= 0 per section point is required");
            if (b.Radii[0] != 0 || b.Radii[^1] != 0) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: the first and last section points cannot be rounded");
            for (int i = 0; i + 1 < b.Points.Length; i++)
                if (Math.Sqrt(Math.Pow(b.Points[i][0] - b.Points[i + 1][0], 2) + Math.Pow(b.Points[i][1] - b.Points[i + 1][1], 2)) < 1e-6)
                    throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: consecutive duplicate section points at {i}");
            SyncEngine.ValidateProps(b.Index, b.Properties);
        }
    }

    public static SyncResult Sync(UnfoldSyncRequest req)
    {
        Validate(req);
        var entries = req.Items.Select(b =>
        {
            var (d, xl, yl) = Frame(b);
            double beamLen = Len(Sub(b.End, b.Start));
            var world = b.Points.Select(p => new[] { b.Start[0] + xl[0] * p[0] + yl[0] * p[1], b.Start[1] + xl[1] * p[0] + yl[1] * p[1], b.Start[2] + xl[2] * p[0] + yl[2] * p[1] }).ToArray();
            double polyLen = 0; for (int i = 0; i + 1 < b.Points.Length; i++) polyLen += Math.Sqrt(Math.Pow(b.Points[i][0] - b.Points[i + 1][0], 2) + Math.Pow(b.Points[i][1] - b.Points[i + 1][1], 2));
            // a rounded corner (radius r, turn angle th) is shorter than the two corner legs by 2 r tan(th/2) - r th
            for (int i = 1; i + 1 < b.Points.Length; i++)
            {
                if (b.Radii[i] <= 0) continue;
                double ax = b.Points[i][0] - b.Points[i - 1][0], ay = b.Points[i][1] - b.Points[i - 1][1], bx = b.Points[i + 1][0] - b.Points[i][0], by = b.Points[i + 1][1] - b.Points[i][1];
                double th = Math.Acos(Math.Clamp((ax * bx + ay * by) / Math.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by)), -1, 1));
                polyLen -= 2 * b.Radii[i] * Math.Tan(th / 2) - b.Radii[i] * th;
            }
            var h = SyncCore.HashOf($"unfold|{SyncCore.F(b.Start)}|{SyncCore.F(b.End)}|{SyncCore.F(yl)}|{b.Thickness:R}|" +
                                    string.Join(";", b.Points.Select((p, i) => $"{p[0]:R},{p[1]:R},{b.Radii[i]:R}")) + SyncEngine.PropsHash(b.Properties));
            return new SyncCore.Entry(b.Index, h,
                () =>
                {
                    var pts = b.Points.Select(p => new Point3d(p[0], p[1], 0)).ToArray();
                    var line = new Polyline3d(pts, b.Radii.ToArray(), false, new Vector3d(0, 0, 1), false, 1e-6, false, false);
                    return new UnfoldedStraightBeam(line, new Point3d(b.Start[0], b.Start[1], b.Start[2]), new Point3d(b.End[0], b.End[1], b.End[2]), new Vector3d(yl[0], yl[1], yl[2]), b.Thickness);
                },
                fo =>
                {
                    if (fo is not UnfoldedStraightBeam u) throw new Exception("object is not an unfolded beam");
                    if (Math.Abs(u.Thickness - b.Thickness) > 1e-6) throw new Exception($"thickness read-back mismatch: {u.Thickness}");
                    if (Math.Abs(u.SysLength - beamLen) > 1e-3) throw new Exception($"length read-back mismatch: {u.SysLength}, expected {beamLen}");
                    int n = u.GetNumberOfVertices();
                    if (n != world.Length) throw new Exception($"section read-back: {n} vertices, expected {world.Length}");
                    for (int i = 0; i < n; i++)
                    {
                        var q = u.GetVertexAt(i);
                        double e = Math.Sqrt(Math.Pow(q.x - world[i][0], 2) + Math.Pow(q.y - world[i][1], 2) + Math.Pow(q.z - world[i][2], 2));
                        if (e > 1e-3) throw new Exception($"section vertex {i} read back at ({q.x:F3},{q.y:F3},{q.z:F3}), expected ({world[i][0]:F3},{world[i][1]:F3},{world[i][2]:F3})");
                        if (Math.Abs(u.GetRadiusAt(i) - b.Radii[i]) > 1e-6) throw new Exception($"section radius {i} read back {u.GetRadiusAt(i)}, expected {b.Radii[i]}");
                    }
                    // Sanity band: thickness x section length x beam length, +-20 % (corners, rounding, faceting). A collapsed
                    // section (probe U1/U3) is far outside it.
                    double approx = b.Thickness * polyLen * beamLen;
                    if (!(u.Volume > 0.8 * approx && u.Volume < 1.2 * approx)) throw new Exception($"volume {u.Volume:F1} is outside 80-120 % of thickness x section length x beam length ({approx:F1})");
                    SyncEngine.ApplyProps(u, b.Properties);
                });
        }).ToList();
        return SyncCore.Run(req.ComponentId, entries);
    }
}

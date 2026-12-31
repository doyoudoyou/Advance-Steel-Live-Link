using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>RectangularShearStudsPattern.AtCentrePoint (PHASE-2.16 stud probes).
/// Order: Connector() -> RectangularArranger -> WriteToDb -> Connect(part, cs) -> set Diameter / Length.
/// Measured: Diameter / Length set BEFORE Connect are stored but the body stays a fixed 75 mm / r 8 stud;
/// set after Connect the body follows them. Read-back is by the body: height along the normal = length,
/// radius around every stud axis = diameter / 2; plus count, in-plane positions and the connection to the part.</summary>
public static class StudSync
{
    const int MaxStuds = 1000;
    static readonly Dictionary<int, string> Locations = new() { [0] = "kOnSite", [2] = "kInShop" };
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");

    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));
    static double Len(double[] v) => Math.Sqrt(v.Sum(x => x * x));
    static double[] Unit(double[] v) { var l = Len(v); return v.Select(x => x / l).ToArray(); }
    static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    static double Dp(Point3d q, double[] u) => q.x * u[0] + q.y * u[1] + q.z * u[2];
    static bool Pos(double v) => v > 0 && !double.IsInfinity(v);

    static void Validate(StudSyncRequest req)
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
            if (string.IsNullOrWhiteSpace(a.Part)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: objectToConnect is empty");
            if (!Pos(a.Length)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: studLength must be > 0");
            if (!Pos(a.Diameter)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: studDiameter must be > 0");
            if (a.Radius != 0 || a.Count != 0)
            {
                if (double.IsNaN(a.Radius) || double.IsInfinity(a.Radius) || !(a.Radius > 0)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: patternRadius must be > 0");
                if (a.Count < 2) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: noOfShearStudsInCircle must be >= 2");
                if (a.Count > MaxStuds) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: more than {MaxStuds} studs");
                if (2 * a.Radius * Math.Sin(Math.PI / a.Count) <= a.Diameter) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: {a.Count} studs of diameter {a.Diameter} overlap on radius {a.Radius} (studs would overlap)");
            }
            else
            {
            if (a.Nx < 1 || a.Ny < 1) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: noOfShearStudsX and noOfShearStudsY must be >= 1");
            if ((long)a.Nx * a.Ny > MaxStuds) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: more than {MaxStuds} studs");
            foreach (var (n, d, nm) in new[] { (a.Nx, a.Dx, "X"), (a.Ny, a.Dy, "Y") })
            {
                if (double.IsNaN(d) || double.IsInfinity(d) || d < 0) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: studSpacing{nm} must be finite and >= 0");
                if (n > 1 && !(d > a.Diameter)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: studSpacing{nm} must be larger than the stud diameter when there is more than one stud in {nm} (studs would overlap)");
            }
            }
            if (!Locations.ContainsKey(a.Location)) throw new RpcException(ErrorCodes.Rejected, $"item {a.Index}: shearStudConnectionType must be 0 (on site) or 2 (in shop)");
        }
    }

    static AtomicElement FindPart(string handle)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
                return fo is Beam || fo is PlateBase ? (AtomicElement)fo : throw new Exception($"handle {handle} is a {fo.GetType().Name}; shear studs go on beams and plates only");
        }
        throw new Exception($"no object with handle {handle} in the model");
    }

    static HashSet<string> Connected(Connector c, string loc)
    {
        c.GetConnectedObjects(out IEnumerable<AsObjectId> ids, (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), loc));
        return (ids ?? Enumerable.Empty<AsObjectId>()).Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)?.Handle)
            .Where(h => h != null).Select(h => h.ToUpperInvariant()).ToHashSet();
    }

    /// <summary>Delete a filer object; for a shear stud pattern also delete the weld point AS created in Connect
    /// (measured: stud_test, deleting the Connector left its weld point behind - one orphan per delete / update).
    /// Only weld points whose connected objects are this connector and at most one other part are removed.</summary>
    public static void DeleteWithOwnWelds(FilerObject fo)
    {
        if (fo is Connector c)
        {
            var mine = c.Handle.ToUpperInvariant();
            var welds = new List<Autodesk.AdvanceSteel.Modelling.WeldPoint>();
            foreach (var lv in new[] { "kInShop", "kOnSite" })
            {
                c.GetConnectedObjects(out IEnumerable<AsObjectId> ids, (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), lv));
                foreach (var i in ids ?? Enumerable.Empty<AsObjectId>())
                    if (DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal) is Autodesk.AdvanceSteel.Modelling.WeldPoint w && welds.All(x => x.Handle != w.Handle)) welds.Add(w);
            }
            foreach (var w in welds)
            {
                var conn = new HashSet<string>();
                foreach (var lv in new[] { "kInShop", "kOnSite" })
                {
                    w.GetConnectedObjects(out IEnumerable<AsObjectId> wids, (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), lv));
                    foreach (var i in wids ?? Enumerable.Empty<AsObjectId>()) { var h = DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)?.Handle; if (h != null) conn.Add(h.ToUpperInvariant()); }
                }
                conn.Remove(w.Handle.ToUpperInvariant());
                if (conn.Contains(mine) && conn.Count <= 2) w.DelFromDb();
            }
        }
        fo.DelFromDb();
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

    /// <summary>Every point inside the part extent in the pattern plane (1 mm).</summary>
    static void CheckInPart(AtomicElement part, string handle, Point3d[] pts, double[] ux, double[] uy, string what)
    {
        if (PartFootprint.FirstOutside(part, pts, ux, uy) is Point3d m)
            throw new Exception($"{what}s do not fall on {handle}: {what} at ({m.x:F1},{m.y:F1},{m.z:F1}) is outside the part");
    }

    /// <summary>CircularShearStudsPattern (probe debug.circac): Connector + CircleArranger(radius, n), WriteToDb, Connect,
    /// then Diameter / Length (only values set after Connect drive the body, same as the rectangular pattern).
    /// Read-back: count, radius, positions on the circle (evenly spaced), body height = length, radius per stud = d / 2.</summary>
    static SyncCore.Entry CircEntry(StudItem a)
    {
        var ux = Unit(a.XDir); var uy = Unit(a.YDir);
        var n = new[] { ux[1] * uy[2] - ux[2] * uy[1], ux[2] * uy[0] - ux[0] * uy[2], ux[0] * uy[1] - ux[1] * uy[0] };
        var part = a.Part.Trim().ToUpperInvariant();
        var loc = Locations[a.Location];
        var h = SyncCore.HashOf($"studcirc|{SyncCore.F(a.Origin)}|{SyncCore.F(ux)}|{SyncCore.F(uy)}|{a.Count}|{a.Radius:R}|{a.Length:R}|{a.Diameter:R}|{loc}|{part}");
        return new SyncCore.Entry(a.Index, h,
            () =>
            {
                var p = FindPart(part);
                var v = p.GetModeler(NormalBody).Vertices.ToArray();
                double n0 = v.Min(q => Dp(q, n)), n1 = v.Max(q => Dp(q, n)), pn = Dot(a.Origin, n);
                if (Math.Abs(pn - n1) > 1 && Math.Abs(pn - n0) > 1)
                    throw new Exception($"shear studs do not stand on {part}: the circle centre is not on a face of the part along the stud direction (part spans {n0:F1}..{n1:F1}, centre at {pn:F1})");
                var c = new Connector();
                c.Arranger = new Autodesk.AdvanceSteel.Arrangement.CircleArranger(Matrix2d.kIdentity, a.Radius, a.Count);
                if (c.WriteToDb() is not { } oid || oid.IsNull()) throw new Exception("shear stud WriteToDb returned null ObjectId");
                var cs = new Matrix3d();
                cs.SetCoordSystem(new Point3d(a.Origin[0], a.Origin[1], a.Origin[2]), new Vector3d(ux[0], ux[1], ux[2]), new Vector3d(uy[0], uy[1], uy[2]), new Vector3d(n[0], n[1], n[2]));
                var weld = c.Connect(p, cs);
                if (weld != null) { weld.AssemblyLocation = (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), loc); weld.WriteToDb(); }
                c.Diameter = a.Diameter; c.Length = a.Length;
                // positions are only known after Connect; a stud off the part rolls the whole batch back
                CheckInPart(p, part, c.GetElementOrigins(), ux, uy, "shear stud");
                return c;
            },
            fo =>
            {
                if (fo is not Connector c) throw new Exception("object is not a shear stud pattern");
                if (Math.Abs(c.Diameter - a.Diameter) > 1e-6 || Math.Abs(c.Length - a.Length) > 1e-6) throw new Exception($"size read-back mismatch: d {c.Diameter} L {c.Length}");
                if (Math.Abs(c.Arranger.Radius - a.Radius) > 1e-6) throw new Exception($"radius read-back mismatch: {c.Arranger.Radius}");
                var org = c.GetElementOrigins();
                CheckCircle(org, a.Origin, ux, uy, a.Radius, a.Count, "shear stud");
                var v = c.GetModeler(NormalBody).Vertices.ToArray();
                double hgt = v.Max(q => Dp(q, n)) - v.Min(q => Dp(q, n));
                if (Math.Abs(hgt - a.Length) > 0.01) throw new Exception($"shear stud body height {hgt:F3}, expected the stud length {a.Length}");
                var rmax = new double[org.Length];
                foreach (var q in v)
                {
                    int bi = 0; double bd = double.MaxValue;
                    for (int k = 0; k < org.Length; k++)
                    {
                        var dv = new[] { q.x - org[k].x, q.y - org[k].y, q.z - org[k].z };
                        double ex = Dot(dv, ux), ey = Dot(dv, uy), dd = Math.Sqrt(ex * ex + ey * ey);
                        if (dd < bd) { bd = dd; bi = k; }
                    }
                    rmax[bi] = Math.Max(rmax[bi], bd);
                }
                for (int k = 0; k < rmax.Length; k++)
                    if (Math.Abs(rmax[k] - a.Diameter / 2) > 0.05) throw new Exception($"shear stud {k} body radius {rmax[k]:F3}, expected {a.Diameter / 2:F3}");
                var conn = Connected(c, loc);
                if (!conn.Contains(part)) throw new Exception($"shear studs are not connected to {part}");
            });
    }

    public static SyncResult Sync(StudSyncRequest req)
    {
        Validate(req);
        var entries = req.Items.Select(a =>
        {
            if (a.Radius > 0) return CircEntry(a);
            var ux = Unit(a.XDir); var uy = Unit(a.YDir);
            var n = new[] { ux[1] * uy[2] - ux[2] * uy[1], ux[2] * uy[0] - ux[0] * uy[2], ux[0] * uy[1] - ux[1] * uy[0] };
            var part = a.Part.Trim().ToUpperInvariant();
            int count = a.Nx * a.Ny;
            var loc = Locations[a.Location];
            var h = SyncCore.HashOf($"studrect|{SyncCore.F(a.Origin)}|{SyncCore.F(ux)}|{SyncCore.F(uy)}|{a.Nx}|{a.Ny}|{a.Dx:R}|{a.Dy:R}|{a.Length:R}|{a.Diameter:R}|{loc}|{part}");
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
                    var p = FindPart(part);
                    // every stud must stand on the part: in-plane inside its extent, and the CS origin on its surface level
                    // along the normal (within 1 mm of the part's extent along n). AS itself does not check this.
                    var v = p.GetModeler(NormalBody).Vertices.ToArray();
                    double u0 = v.Min(q => Dp(q, ux)), u1 = v.Max(q => Dp(q, ux)), w0 = v.Min(q => Dp(q, uy)), w1 = v.Max(q => Dp(q, uy));
                    double n0 = v.Min(q => Dp(q, n)), n1 = v.Max(q => Dp(q, n));
                    if (PartFootprint.FirstOutside(p, expect, ux, uy) is Point3d fo)
                        throw new Exception($"shear studs do not fall on {part}: stud at ({fo.x:F1},{fo.y:F1},{fo.z:F1}) is outside the part");
                    foreach (var e in expect)
                    {
                        double pn = Dot(e, n);
                        if (Math.Abs(pn - n1) > 1 && Math.Abs(pn - n0) > 1)
                            throw new Exception($"shear studs do not stand on {part}: the stud base ({e[0]:F1},{e[1]:F1},{e[2]:F1}) is not on a face of the part along the stud direction (part spans {n0:F1}..{n1:F1}, base at {pn:F1})");
                    }
                    var c = new Connector();
                    c.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(Matrix2d.kIdentity, a.Nx > 1 ? a.Dx : 0, a.Ny > 1 ? a.Dy : 0, a.Nx, a.Ny);
                    if (c.WriteToDb() is not { } oid || oid.IsNull()) throw new Exception("shear stud WriteToDb returned null ObjectId");
                    var cs = new Matrix3d();
                    cs.SetCoordSystem(new Point3d(a.Origin[0], a.Origin[1], a.Origin[2]), new Vector3d(ux[0], ux[1], ux[2]), new Vector3d(uy[0], uy[1], uy[2]), new Vector3d(n[0], n[1], n[2]));
                    var weld = c.Connect(p, cs);
                    if (weld != null) { weld.AssemblyLocation = (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), loc); weld.WriteToDb(); }
                    // measured: only values set after Connect drive the body
                    c.Diameter = a.Diameter; c.Length = a.Length;
                    return c;
                },
                fo =>
                {
                    if (fo is not Connector c) throw new Exception("object is not a shear stud pattern");
                    if (Math.Abs(c.Diameter - a.Diameter) > 1e-6 || Math.Abs(c.Length - a.Length) > 1e-6) throw new Exception($"size read-back mismatch: d {c.Diameter} L {c.Length}");
                    var org = c.GetElementOrigins();
                    if (org.Length != count) throw new Exception($"count read-back mismatch: {org.Length} studs, expected {count}");
                    foreach (var e in expect)
                    {
                        double best = org.Min(m => { var dv = new[] { m.x - e[0], m.y - e[1], m.z - e[2] }; double ex = Dot(dv, ux), ey = Dot(dv, uy); return Math.Sqrt(ex * ex + ey * ey); });
                        if (best > 1e-3) throw new Exception($"no shear stud at ({e[0]:F1},{e[1]:F1},{e[2]:F1}) (nearest {best:F3} mm off)");
                    }
                    var v = c.GetModeler(NormalBody).Vertices.ToArray();
                    double hgt = v.Max(q => Dp(q, n)) - v.Min(q => Dp(q, n));
                    if (Math.Abs(hgt - a.Length) > 0.01) throw new Exception($"shear stud body height {hgt:F3}, expected the stud length {a.Length} (AS ignores sizes set before Connect)");
                    // radius: every body vertex belongs to the nearest stud axis; the largest in-plane distance per stud = d/2
                    var rmax = new double[expect.Count];
                    foreach (var q in v)
                    {
                        int bi = 0; double bd = double.MaxValue;
                        for (int k = 0; k < expect.Count; k++)
                        {
                            var e = expect[k]; var dv = new[] { q.x - e[0], q.y - e[1], q.z - e[2] };
                            double ex = Dot(dv, ux), ey = Dot(dv, uy), dd = Math.Sqrt(ex * ex + ey * ey);
                            if (dd < bd) { bd = dd; bi = k; }
                        }
                        rmax[bi] = Math.Max(rmax[bi], bd);
                    }
                    for (int k = 0; k < rmax.Length; k++)
                        if (Math.Abs(rmax[k] - a.Diameter / 2) > 0.05) throw new Exception($"shear stud {k} body radius {rmax[k]:F3}, expected {a.Diameter / 2:F3}");
                    var conn = Connected(c, loc);
                    if (!conn.Contains(part)) throw new Exception($"shear studs are not connected to {part} (connected: {string.Join(", ", conn)})");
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
            if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is not Connector c) return null;
            var v = c.GetModeler(NormalBody).Vertices.ToArray();
            var conn = new HashSet<string>();
            foreach (var lv in new[] { "kInShop", "kOnSite" }) conn.UnionWith(Connected(c, lv));
            conn.Remove(c.Handle.ToUpperInvariant());
            return new
            {
                idx = t.Idx, handle = c.Handle, diameter = c.Diameter, length = c.Length, count = c.GetElementOrigins().Length,
                origins = c.GetElementOrigins().Select(m => new[] { Math.Round(m.x, 3), Math.Round(m.y, 3), Math.Round(m.z, 3) }).ToArray(),
                bodyVolume = Math.Round(c.Volume, 1), bodyZ = new[] { Math.Round(v.Min(q => q.z), 3), Math.Round(v.Max(q => q.z), 3) },
                connected = conn.OrderBy(x => x).ToArray()
            };
        }).Where(x => x != null).ToList();
    }

    /// <summary>All weld points in the model (to detect orphan welds left by deleted stud patterns).</summary>
    public static object WeldPoints()
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        return ids.Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)).OfType<Autodesk.AdvanceSteel.Modelling.WeldPoint>().Select(w => w.Handle).OrderBy(x => x).ToList();
    }
}

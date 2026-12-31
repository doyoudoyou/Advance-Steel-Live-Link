using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;

namespace AsLiveLink.Server;

/// <summary>Plate.ByPolygon sync: same create / update / delete contract as beams (XData-tagged, hash-diffed, all-or-nothing).</summary>
public static class PlateSync
{
    /// <summary>Max distance (mm) of any vertex from the best-fit plane. Documented limit, not an AS value.</summary>
    public const double PlanarityToleranceMm = 0.1;
    public const double MinAreaMm2 = 1.0;

    static byte[] TagBytes(string comp, int idx, string hash) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = idx, h = hash }));

    static double[][] Normalize(double[][] pts)
    {
        var l = pts.ToList();
        if (l.Count > 1 && Dist(l[0], l[^1]) < 1e-6) l.RemoveAt(l.Count - 1); // drop closing duplicate
        return l.ToArray();
    }

    static double Dist(double[] a, double[] b) => Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2) + Math.Pow(a[2] - b[2], 2));

    /// <summary>Newell normal (unnormalised, length = 2*area) of a polygon.</summary>
    public static double[] Newell(double[][] p)
    {
        double nx = 0, ny = 0, nz = 0;
        for (int i = 0; i < p.Length; i++)
        {
            var a = p[i]; var b = p[(i + 1) % p.Length];
            nx += (a[1] - b[1]) * (a[2] + b[2]);
            ny += (a[2] - b[2]) * (a[0] + b[0]);
            nz += (a[0] - b[0]) * (a[1] + b[1]);
        }
        return new[] { nx, ny, nz };
    }

    static string Hash(PlateItem p, double[][] pts)
    {
        var s = p.Thickness.ToString("R") + "|" + string.Join(";", pts.Select(v => string.Join(",", v.Select(x => x.ToString("R"))))) + SyncEngine.PropsHash(p.Properties);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16];
    }

    static void Validate(PlateSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var it in req.Items)
        {
            if (!seen.Add(it.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {it.Index}");
            if (it.Points == null || it.Points.Any(v => v == null || v.Length != 3 || v.Any(double.IsNaN) || v.Any(double.IsInfinity)))
                throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: Points must be finite x,y,z triples");
            var pts = Normalize(it.Points);
            if (pts.Length < 3) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: polygon needs at least 3 distinct vertices");
            for (int i = 0; i < pts.Length; i++)
                if (Dist(pts[i], pts[(i + 1) % pts.Length]) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: consecutive duplicate vertices at {i}");
            SyncEngine.ValidateProps(it.Index, it.Properties);
            if (!(it.Thickness > 0) || double.IsInfinity(it.Thickness)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: Thickness must be > 0");
            var n = Newell(pts);
            var len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
            if (len / 2 < MinAreaMm2) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: polygon area too small or degenerate");
            var u = new[] { n[0] / len, n[1] / len, n[2] / len };
            var c = new[] { pts.Average(v => v[0]), pts.Average(v => v[1]), pts.Average(v => v[2]) };
            var worst = pts.Max(v => Math.Abs((v[0] - c[0]) * u[0] + (v[1] - c[1]) * u[1] + (v[2] - c[2]) * u[2]));
            if (worst > PlanarityToleranceMm) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: polygon is not planar (max deviation {worst:F3} mm > {PlanarityToleranceMm} mm)");
        }
    }

    public static SyncResult Sync(PlateSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        Validate(req);

        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>();
        int deleted = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var existing = SyncEngine.TaggedByIndex(req.ComponentId);
            var wanted = req.Items.Select(i => i.Index).ToHashSet();

            foreach (var kv in existing.Where(k => !wanted.Contains(k.Key)).ToList())
            { DatabaseManager.Open(kv.Value.Id, FilerObject.eOpenMode.kNormal)?.DelFromDb(); deleted++; }

            foreach (var it in req.Items.OrderBy(i => i.Index))
            {
                var r = new ItemResult { Index = it.Index };
                try
                {
                    var pts = Normalize(it.Points);
                    var h = Hash(it, pts);
                    if (existing.TryGetValue(it.Index, out var ex))
                    {
                        if (ex.Hash == h) { r.Status = "unchanged"; r.Handle = ex.Id.Handle; results.Add(r); continue; }
                        DatabaseManager.Open(ex.Id, FilerObject.eOpenMode.kNormal)?.DelFromDb();
                        r.Status = "updated";
                    }
                    else r.Status = "created";

                    var n = Newell(pts);
                    var len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                    var plane = new Plane(new Point3d(pts[0][0], pts[0][1], pts[0][2]), new Vector3d(n[0] / len, n[1] / len, n[2] / len));
                    var verts = pts.Select(v => new Point3d(v[0], v[1], v[2])).ToArray();
                    var plate = new Plate(plane, verts, it.Thickness);
                    var oid = plate.WriteToDb();
                    if (oid == null || oid.IsNull()) throw new Exception("WriteToDb returned null ObjectId");
                    if (Math.Abs(plate.Thickness - it.Thickness) > 1e-6) throw new Exception($"thickness read-back mismatch: {plate.Thickness}");
                    SyncEngine.ApplyProps(plate, it.Properties);
                    plate.setXData(Protocol.XDataName, TagBytes(req.ComponentId, it.Index, h));
                    plate.markChanged(false);
                    plate.WriteToDb();
                    r.Handle = plate.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"PLATE item {it.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                deleted = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }
}

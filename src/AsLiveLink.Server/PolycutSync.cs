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

/// <summary>PlatePolycut.FromPolyCurve: a closed WCS polygon cut out of a plate (AS PlateContourNotch, PHASE-2.13 probe:
/// WCS input, may cross the plate edge, plate.Volume reflects the cut).
/// The polygon is projected onto the plate definition plane and made counter-clockwise about the plate normal.
/// Read-back is by removed volume: polygon fully inside -> area*t; crossing the edge of a convex plate -> clipped area*t;
/// crossing the edge of a non-convex plate -> only 0 &lt; removed &lt;= area*t (no exact check).</summary>
public static class PolycutSync
{
    record Feat(Plate Owner, PlateContourNotch F, string Comp, int Idx, string Hash);
    readonly record struct P2(double X, double Y);
    const double Tol = 1e-6;

    static List<Feat> Find(string comp = null)
    {
        var res = new List<Feat>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not Plate p) continue;
            foreach (var fid in p.GetFeatures(false))
            {
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not PlateContourNotch f) continue;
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
                return fo as Plate ?? throw new Exception($"handle {handle} is a {fo.GetType().Name}; polygon cuts need a plate");
        }
        throw new Exception($"no object with handle {handle} in the model");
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

    static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

    static void Validate(PolycutSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var idx = new HashSet<int>();
        foreach (var c in req.Items)
        {
            if (!idx.Add(c.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {c.Index}");
            if (string.IsNullOrWhiteSpace(c.Plate)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: plate handle is empty");
            if (c.Points == null || c.Points.Length < 3) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: the cut polygon needs at least 3 points");
            if (c.Points.Any(p => p == null || p.Length != 3 || !p.All(Finite))) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: every point needs 3 finite coordinates");
            if (c.LengthVec != null && (c.LengthVec.Length != 3 || !c.LengthVec.All(Finite))) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: lengthVec needs 3 finite components");
        }
    }

    static string Hash(PolycutItem c) =>
        SyncCore.HashOf("polycut|" + c.Plate.ToUpperInvariant() + "|" + string.Join(";", c.Points.Select(p => $"{p[0]:R},{p[1]:R},{p[2]:R}"))
                        + (c.LengthVec == null ? "" : $"|lv {c.LengthVec[0]:R},{c.LengthVec[1]:R},{c.LengthVec[2]:R}"));

    static Point3d[] Contour(Plate p)
    {
        p.GetBaseContourPolygon(0, out Point3d[] pts);
        var l = pts.ToList();
        if (l.Count > 1 && Math.Abs(l[0].x - l[^1].x) + Math.Abs(l[0].y - l[^1].y) + Math.Abs(l[0].z - l[^1].z) < 1e-3) l.RemoveAt(l.Count - 1);
        return l.ToArray();
    }

    // ---- 2D helpers (plate-local u,v; CCW = counter-clockwise about the plate normal)
    static double Area(IList<P2> p) { double a = 0; for (int i = 0; i < p.Count; i++) { var q = p[i]; var r = p[(i + 1) % p.Count]; a += q.X * r.Y - r.X * q.Y; } return a / 2; }
    static double Cross(P2 o, P2 a, P2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    static bool OnSeg(P2 p, P2 q, P2 r) => Math.Abs(Cross(p, q, r)) <= Tol
        && Math.Min(p.X, q.X) - Tol <= r.X && r.X <= Math.Max(p.X, q.X) + Tol && Math.Min(p.Y, q.Y) - Tol <= r.Y && r.Y <= Math.Max(p.Y, q.Y) + Tol;
    /// <summary>Segments ab and cd intersect or touch.</summary>
    static bool SegX(P2 a, P2 b, P2 c, P2 d)
    {
        double d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
        if (((d1 > Tol && d2 < -Tol) || (d1 < -Tol && d2 > Tol)) && ((d3 > Tol && d4 < -Tol) || (d3 < -Tol && d4 > Tol))) return true;
        return OnSeg(c, d, a) || OnSeg(c, d, b) || OnSeg(a, b, c) || OnSeg(a, b, d);
    }
    static bool Inside(IList<P2> poly, P2 p)
    {
        bool c = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) && p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) c = !c;
        return c;
    }
    static bool Convex(IList<P2> p)
    {
        for (int i = 0; i < p.Count; i++) if (Cross(p[i], p[(i + 1) % p.Count], p[(i + 2) % p.Count]) < -Tol) return false;
        return true;
    }
    /// <summary>Sutherland-Hodgman: subject (any simple polygon) clipped by a convex CCW polygon; the area of the result is exact.</summary>
    static List<P2> Clip(List<P2> subj, List<P2> clip)
    {
        var output = subj;
        for (int i = 0; i < clip.Count && output.Count > 0; i++)
        {
            var a = clip[i]; var b = clip[(i + 1) % clip.Count];
            var input = output; output = new List<P2>();
            for (int k = 0; k < input.Count; k++)
            {
                var cur = input[k]; var prev = input[(k + input.Count - 1) % input.Count];
                bool cin = Cross(a, b, cur) >= -Tol, pin = Cross(a, b, prev) >= -Tol;
                if (cin) { if (!pin) output.Add(Isect(prev, cur, a, b)); output.Add(cur); }
                else if (pin) output.Add(Isect(prev, cur, a, b));
            }
        }
        return output;
    }
    static P2 Isect(P2 p, P2 q, P2 a, P2 b) { double x1 = Cross(a, b, p), x2 = Cross(a, b, q); double t = x1 / (x1 - x2); return new P2(p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y)); }

    public static SyncResult Sync(PolycutSyncRequest req)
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

            foreach (var c in req.Items.OrderBy(x => x.Index))
            {
                var r = new ItemResult { Index = c.Index };
                try
                {
                    var hash = Hash(c);
                    if (existing.TryGetValue(c.Index, out var ex))
                    {
                        if (ex.Hash == hash) { r.Status = "unchanged"; r.Handle = ex.F.Handle; results.Add(r); continue; }
                        ex.Owner.DelFeature(ex.F); ex.Owner.WriteToDb();
                        r.Status = "updated";
                    }
                    else r.Status = "created";

                    var plate = FindPlate(c.Plate);
                    var n = plate.PlateNormal.Normalize();
                    var cont = Contour(plate);
                    var o = cont[0];
                    double ux = cont[1].x - o.x, uy = cont[1].y - o.y, uz = cont[1].z - o.z;
                    double ul = Math.Sqrt(ux * ux + uy * uy + uz * uz); ux /= ul; uy /= ul; uz /= ul;
                    double vx = n.y * uz - n.z * uy, vy = n.z * ux - n.x * uz, vz = n.x * uy - n.y * ux;
                    (double x, double y, double h) To(double px, double py, double pz)
                    { double dx = px - o.x, dy = py - o.y, dz = pz - o.z; return (dx * ux + dy * uy + dz * uz, dx * vx + dy * vy + dz * vz, dx * n.x + dy * n.y + dz * n.z); }

                    var proj = c.Points.Select(p => To(p[0], p[1], p[2])).ToList();
                    double spread = proj.Max(q => q.h) - proj.Min(q => q.h);
                    if (spread > 0.01) throw new Exception($"the cut curve must lie in a plane parallel to the plate (its points are {spread:F2} mm apart along the plate normal)");
                    var poly = proj.Select(q => new P2(q.x, q.y)).ToList();
                    for (int i = 0; i < poly.Count; i++)
                    {
                        var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                        if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 1e-6) throw new Exception($"the cut polygon has a zero-length edge at point {i}");
                    }
                    int m = poly.Count;
                    for (int i = 0; i < m; i++)
                        for (int j = i + 1; j < m; j++)
                        {
                            if (j == i + 1 || (i == 0 && j == m - 1)) continue;
                            if (SegX(poly[i], poly[(i + 1) % m], poly[j], poly[(j + 1) % m])) throw new Exception($"the cut polygon intersects itself (edges {i} and {j})");
                        }
                    double area = Area(poly);
                    if (Math.Abs(area) < 1e-3) throw new Exception("the cut polygon has no area (collinear points)");
                    if (area < 0) { poly.Reverse(); area = -area; }

                    var pl2 = cont.Select(p => To(p.x, p.y, p.z)).Select(q => new P2(q.x, q.y)).ToList();
                    if (Area(pl2) < 0) pl2.Reverse();
                    bool crossing = false;
                    for (int i = 0; i < m && !crossing; i++)
                        for (int j = 0; j < pl2.Count && !crossing; j++)
                            crossing = SegX(poly[i], poly[(i + 1) % m], pl2[j], pl2[(j + 1) % pl2.Count]);
                    if (!crossing && pl2.All(p => Inside(poly, p))) throw new Exception($"the cut polygon encloses the whole plate {c.Plate}");
                    if (!crossing && poly.All(p => !Inside(pl2, p))) throw new Exception($"the cut polygon does not touch plate {c.Plate}");
                    double t = plate.Thickness;
                    double? expect = !crossing ? area * t : Convex(pl2) ? Math.Abs(Area(Clip(poly, pl2))) * t : null;
                    if (expect is < 1e-3) throw new Exception($"the cut polygon only touches the edge of plate {c.Plate}; nothing to cut");

                    // length vector: given (projected into the plate plane) or the first polygon edge
                    double lx, ly, lz;
                    if (c.LengthVec != null)
                    {
                        double gx = c.LengthVec[0], gy = c.LengthVec[1], gz = c.LengthVec[2], gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
                        double al = gx * n.x + gy * n.y + gz * n.z;
                        lx = gx - al * n.x; ly = gy - al * n.y; lz = gz - al * n.z;
                        if (gl < 1e-9 || Math.Sqrt(lx * lx + ly * ly + lz * lz) < 1e-3 * gl) throw new Exception("lengthVec must not be zero or parallel to the plate normal");
                    }
                    else
                    {
                        double ex0 = poly[1].X - poly[0].X, ey0 = poly[1].Y - poly[0].Y;
                        lx = ex0 * ux + ey0 * vx; ly = ex0 * uy + ey0 * vy; lz = ex0 * uz + ey0 * vz;
                    }
                    var wpts = poly.Select(q => new Point3d(o.x + q.X * ux + q.Y * vx, o.y + q.X * uy + q.Y * vy, o.z + q.X * uz + q.Y * vz)).ToArray();
                    var line = new Polyline3d(wpts, new double[wpts.Length], true, n, false, 1e-6, false, false);

                    double v0 = plate.Volume;
                    var f = new PlateContourNotch(plate, 0, line, n, new Vector3d(lx, ly, lz));
                    plate.AddFeature(f);
                    f.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = req.ComponentId, i = c.Index, h = hash })));
                    f.markChanged(false);
                    plate.WriteToDb();
                    f.WriteToDb();

                    double removed = v0 - plate.Volume;
                    if (!(removed > 1e-3)) throw new Exception("the cut removed no material (that area is already cut, e.g. by a baked or manual cut)");
                    if (expect is double e)
                    {
                        if (Math.Abs(removed - e) > 1e-4 * e + 5)
                            throw new Exception($"the cut removed {removed:F1} mm3, expected {e:F1}: it overlaps an existing cut, hole or corner cut on plate {c.Plate}");
                    }
                    else
                    {
                        if (removed > area * t * (1 + 1e-4) + 5) throw new Exception($"the cut removed {removed:F1} mm3, more than the polygon itself ({area * t:F1})");
                        SpikeLog.Write($"POLYCUT item {c.Index}: crosses the edge of a non-convex plate, removed {removed:F1} mm3 (only bounds-checked)");
                    }
                    r.Handle = f.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"POLYCUT item {c.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE polycuts.sync {req.ComponentId[..Math.Min(8, req.ComponentId.Length)]} ROLLBACK (DiscardAllChanges)");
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
            Point3d[] pts = null; string err = null;
            try { f.F.getContourPolygon(out pts); } catch (Exception ex) { err = ex.GetType().Name; }
            return new
            {
                comp = f.Comp, idx = f.Idx, plate = f.Owner.Handle, handle = f.F.Handle,
                contourType = f.F.ContourType.ToString(),
                polygon = pts?.Select(p => new[] { Math.Round(p.x, 3), Math.Round(p.y, 3), Math.Round(p.z, 3) }).ToArray(), polygonError = err,
                plateVolume = Math.Round(f.Owner.Volume, 3), thickness = f.Owner.Thickness
            };
        }).ToList();
    }
}

using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>BeamPolycut.FromPolyCurve: a closed WCS polygon cut through a straight beam along the polygon normal
/// (AS BeamMultiContourNotch, PHASE-2.15 probe: through-prism along the normal, the eEnd argument has no effect,
/// beam.Volume reflects the cut).
/// Read-back (the exact removed volume of an arbitrary prism through an I-section is not computed):
/// removed volume &gt; 0, removed &lt;= polygon area x beam depth along the normal, and every new body vertex lies inside
/// the prism (in-plane, within 0.05 mm of the polygon).</summary>
public static class BeamPolycutSync
{
    record Feat(Beam Owner, BeamMultiContourNotch F, string Comp, int Idx, string Hash);
    readonly record struct P2(double X, double Y);
    const double Tol = 1e-6;
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
    static readonly Type EndT = typeof(Beam).GetNestedType("eEnd")!;

    static List<Feat> Find(string comp = null)
    {
        var res = new List<Feat>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not Beam b) continue;
            foreach (var fid in b.GetFeatures(false))
            {
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not BeamMultiContourNotch f) continue;
                var raw = f.getXData(Protocol.XDataName);
                if (raw == null || raw.Length == 0) continue;
                using var j = JsonDocument.Parse(raw);
                var c = j.RootElement.GetProperty("c").GetString();
                if (comp != null && c != comp) continue;
                if (SyncEngine.IsCopy(f, j.RootElement, b)) continue;   // 2026-12-11: feature copied in AS with its part
                res.Add(new Feat(b, f, c, j.RootElement.GetProperty("i").GetInt32(), j.RootElement.TryGetProperty("h", out var h) ? h.GetString() : null));
            }
        }
        return res;
    }

    static Beam FindBeam(string handle)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
            {
                if (fo is StraightBeam sb) return sb;
                throw new Exception($"handle {handle} is a {fo.GetType().Name}; beam polycuts are only supported on straight beams for now");
            }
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

    static void Validate(BeamPolycutSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var idx = new HashSet<int>();
        foreach (var c in req.Items)
        {
            if (!idx.Add(c.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {c.Index}");
            if (string.IsNullOrWhiteSpace(c.Beam)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: beam handle is empty");
            if (c.Points == null || c.Points.Length < 3) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: the cut polygon needs at least 3 points");
            if (c.Points.Any(p => p == null || p.Length != 3 || !p.All(Finite))) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: every point needs 3 finite coordinates");
            if (c.LengthVec != null && (c.LengthVec.Length != 3 || !c.LengthVec.All(Finite))) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: lengthVec needs 3 finite components");
        }
    }

    static string Hash(BeamPolycutItem c) =>
        SyncCore.HashOf("beampolycut|" + c.Beam.ToUpperInvariant() + "|" + string.Join(";", c.Points.Select(p => $"{p[0]:R},{p[1]:R},{p[2]:R}"))
                        + (c.LengthVec == null ? "" : $"|lv {c.LengthVec[0]:R},{c.LengthVec[1]:R},{c.LengthVec[2]:R}"));

    static double Area(IList<P2> p) { double a = 0; for (int i = 0; i < p.Count; i++) { var q = p[i]; var r = p[(i + 1) % p.Count]; a += q.X * r.Y - r.X * q.Y; } return a / 2; }
    static double Cross(P2 o, P2 a, P2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    static bool OnSeg(P2 p, P2 q, P2 r) => Math.Abs(Cross(p, q, r)) <= Tol
        && Math.Min(p.X, q.X) - Tol <= r.X && r.X <= Math.Max(p.X, q.X) + Tol && Math.Min(p.Y, q.Y) - Tol <= r.Y && r.Y <= Math.Max(p.Y, q.Y) + Tol;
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
    static double SegDist(P2 p, P2 a, P2 b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
        double t = l2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2));
        double ex = a.X + t * dx - p.X, ey = a.Y + t * dy - p.Y;
        return Math.Sqrt(ex * ex + ey * ey);
    }

    public static SyncResult Sync(BeamPolycutSyncRequest req)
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

                    var beam = FindBeam(c.Beam);
                    var pts = c.Points.Select(p => new Point3d(p[0], p[1], p[2])).ToArray();
                    // polygon normal (Newell) = cut direction
                    double nx = 0, ny = 0, nz = 0;
                    for (int i = 0; i < pts.Length; i++) { var p = pts[i]; var q = pts[(i + 1) % pts.Length]; nx += (p.y - q.y) * (p.z + q.z); ny += (p.z - q.z) * (p.x + q.x); nz += (p.x - q.x) * (p.y + q.y); }
                    double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    if (nl < 1e-6)
                    {
                        // zero net area (e.g. a symmetric bow tie): take the plane from two non-parallel edges so the
                        // self-intersection check below can report it; truly collinear points have no such pair
                        for (int i = 1; i < pts.Length && nl < 1e-6; i++)
                            for (int j = i + 1; j < pts.Length && nl < 1e-6; j++)
                            {
                                double ax = pts[i].x - pts[0].x, ay = pts[i].y - pts[0].y, az = pts[i].z - pts[0].z;
                                double bx = pts[j].x - pts[0].x, by = pts[j].y - pts[0].y, bz = pts[j].z - pts[0].z;
                                nx = ay * bz - az * by; ny = az * bx - ax * bz; nz = ax * by - ay * bx;
                                nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                                if (nl < 1e-6 * Math.Sqrt(ax * ax + ay * ay + az * az) * Math.Sqrt(bx * bx + by * by + bz * bz)) nl = 0;
                            }
                        if (nl < 1e-6) throw new Exception("the cut polygon has no area (collinear points)");
                    }
                    var n = new Vector3d(nx / nl, ny / nl, nz / nl);
                    // in-plane basis: u = first non-degenerate edge
                    var o = pts[0];
                    Vector3d u = default;
                    for (int i = 1; i < pts.Length; i++)
                    {
                        var e = new Vector3d(pts[i].x - o.x, pts[i].y - o.y, pts[i].z - o.z);
                        double en = e.DotProduct(n); e = new Vector3d(e.x - en * n.x, e.y - en * n.y, e.z - en * n.z);
                        if (e.GetLength() > 1e-6) { u = e.Normalize(); break; }
                    }
                    var v = n.CrossProduct(u).Normalize();
                    (double x, double y, double h) To(Point3d p) { double dx = p.x - o.x, dy = p.y - o.y, dz = p.z - o.z; return (dx * u.x + dy * u.y + dz * u.z, dx * v.x + dy * v.y + dz * v.z, dx * n.x + dy * n.y + dz * n.z); }
                    var proj = pts.Select(To).ToList();
                    double spread = proj.Max(q => q.h) - proj.Min(q => q.h);
                    if (spread > 0.01) throw new Exception($"the cut curve is not planar ({spread:F2} mm out of its plane)");
                    var poly = proj.Select(q => new P2(q.x, q.y)).ToList();
                    int m = poly.Count;
                    for (int i = 0; i < m; i++)
                    {
                        var a = poly[i]; var b = poly[(i + 1) % m];
                        if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 1e-6) throw new Exception($"the cut polygon has a zero-length edge at point {i}");
                    }
                    for (int i = 0; i < m; i++)
                        for (int j = i + 1; j < m; j++)
                        {
                            if (j == i + 1 || (i == 0 && j == m - 1)) continue;
                            if (SegX(poly[i], poly[(i + 1) % m], poly[j], poly[(j + 1) % m])) throw new Exception($"the cut polygon intersects itself (edges {i} and {j})");
                        }
                    double area = Math.Abs(Area(poly));
                    if (area < 1e-3) throw new Exception("the cut polygon has no area (collinear points)");

                    Vector3d lv;
                    if (c.LengthVec != null)
                    {
                        var g = new Vector3d(c.LengthVec[0], c.LengthVec[1], c.LengthVec[2]);
                        double gl = g.GetLength(), al = g.DotProduct(n);
                        lv = new Vector3d(g.x - al * n.x, g.y - al * n.y, g.z - al * n.z);
                        if (gl < 1e-9 || lv.GetLength() < 1e-3 * gl) throw new Exception("lengthVec must not be zero or parallel to the cut normal");
                    }
                    else lv = u;

                    var v0 = beam.GetModeler(NormalBody).Vertices.ToArray();
                    double depth = v0.Max(q => q.x * n.x + q.y * n.y + q.z * n.z) - v0.Min(q => q.x * n.x + q.y * n.y + q.z * n.z);
                    double vol0 = beam.Volume;
                    var line = new Polyline3d(pts, new double[pts.Length], true, n, false, 1e-6, false, false);
                    var f = new BeamMultiContourNotch(beam, (dynamic)Enum.ToObject(EndT, 1), line, n, lv);
                    beam.AddFeature(f);
                    f.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = req.ComponentId, i = c.Index, h = hash })));
                    f.markChanged(false);
                    beam.WriteToDb();
                    f.WriteToDb();

                    double removed = vol0 - beam.Volume;
                    if (!(removed > 1e-3)) throw new Exception("the cut removed no material (it misses the beam, or that area is already cut, e.g. by a baked or manual cut)");
                    if (removed > area * depth * (1 + 1e-4) + 5) throw new Exception($"the cut removed {removed:F1} mm3, more than the polygon prism through the beam ({area * depth:F1})");
                    var v1 = beam.GetModeler(NormalBody).Vertices.ToArray();
                    foreach (var q in v1)
                    {
                        if (v0.Any(r0 => Math.Abs(q.x - r0.x) < 1e-3 && Math.Abs(q.y - r0.y) < 1e-3 && Math.Abs(q.z - r0.z) < 1e-3)) continue;
                        var t = To(q); var p2 = new P2(t.x, t.y);
                        if (Inside(poly, p2)) continue;
                        double dmin = double.MaxValue;
                        for (int i = 0; i < m; i++) dmin = Math.Min(dmin, SegDist(p2, poly[i], poly[(i + 1) % m]));
                        if (dmin > 0.05) throw new Exception($"the cut changed the beam outside the polygon (vertex {dmin:F2} mm outside); it may overlap an existing feature");
                    }
                    r.Handle = f.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"BEAMPOLYCUT item {c.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE beampolycuts.sync {req.ComponentId[..Math.Min(8, req.ComponentId.Length)]} ROLLBACK (DiscardAllChanges)");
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
                comp = f.Comp, idx = f.Idx, beam = f.Owner.Handle, handle = f.F.Handle,
                contourType = f.F.ContourType.ToString(), normal = new[] { Math.Round(f.F.Normal.x, 6), Math.Round(f.F.Normal.y, 6), Math.Round(f.F.Normal.z, 6) },
                polygon = pts?.Select(p => new[] { Math.Round(p.x, 3), Math.Round(p.y, 3), Math.Round(p.z, 3) }).ToArray(), polygonError = err,
                beamVolume = Math.Round(f.Owner.Volume, 3)
            };
        }).ToList();
    }
}

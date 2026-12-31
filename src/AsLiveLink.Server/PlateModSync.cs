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

/// <summary>Phase 3.8: modify EXISTING plates in place (no Dynamo equivalent). Probe debug.platemod:
/// SetPolygonContour / Thickness keep the handle; restoring gives the exact original volume; vertex cuts and polycuts stay
/// attached. AS silently ignores: thickness 0 / negative, a contour off the plate plane (parallel or non-planar). AS
/// accepts a self-intersecting contour (volume 0). Connected bolts stay where they are (holes kept even off the plate).
/// So: the contour must lie on the plate's plane, be simple (no self-intersection), keep the vertex count when the plate
/// has vertex cuts (they are tied to a vertex index), and keep every connected bolt / anchor / stud / weld and every
/// PlateHoles hole (3.8b) on the plate.
/// Ownership as BeamModSync: XData "ASLL_PMOD" per field (contour / thickness); delete restores, Bake keeps.</summary>
public static class PlateModSync
{
    const string X = "ASLL_PMOD";
    const double PlaneTol = 0.1;
    record Held(string Comp, JsonElement Orig, JsonElement Applied);

    static Dictionary<string, Held> Read(FilerObject a)
    {
        var d = new Dictionary<string, Held>();
        byte[] raw = null;
        try { raw = a.getXData(X); } catch { }
        if (raw == null || raw.Length == 0) return d;
        try
        {
            using var j = JsonDocument.Parse(raw);
            foreach (var p in j.RootElement.EnumerateObject())
                d[p.Name] = new Held(p.Value.GetProperty("c").GetString(), p.Value.GetProperty("o").Clone(), p.Value.GetProperty("a").Clone());
        }
        catch { }
        return d;
    }

    static void Write(FilerObject a, Dictionary<string, Held> d)
    {
        if (d.Count == 0) { try { a.removeXData(X); } catch { } return; }
        var obj = d.ToDictionary(k => k.Key, k => (object)new { c = k.Value.Comp, o = k.Value.Orig, a = k.Value.Applied });
        a.setXData(X, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(obj)));
    }

    static JsonElement J(object v) => JsonDocument.Parse(JsonSerializer.Serialize(v)).RootElement.Clone();
    static Point3d[] Pts(JsonElement e) => e.EnumerateArray().Select(p => new Point3d(p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble())).ToArray();
    static Point3d[] Contour(Plate p) { p.GetBaseContourPolygon(0, out Point3d[] c); return c; }

    static JsonElement Current(Plate p, string field) =>
        field == "contour" ? J(Contour(p).Select(q => new[] { q.x, q.y, q.z }).ToArray()) : J(p.Thickness);

    static bool Same(JsonElement a, JsonElement b, string field)
    {
        if (field == "thickness") return Math.Abs(a.GetDouble() - b.GetDouble()) < 1e-6;
        var x = Pts(a); var y = Pts(b);
        return x.Length == y.Length && x.Zip(y, (p, q) => p.DistanceTo(q)).All(dd => dd < 1e-3);
    }

    static void Apply(Plate p, string field, JsonElement v)
    {
        if (field == "contour") p.SetPolygonContour(Pts(v)); else p.Thickness = v.GetDouble();
        p.WriteToDb();
    }

    static List<Plate> AllPlates()
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var res = new List<Plate>();
        foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is Plate b) res.Add(b);
        return res;
    }

    static bool Owned(FilerObject fo)
    {
        try { var raw = fo.getXData(Protocol.XDataName); return raw != null && raw.Length > 0; } catch { return false; }
    }

    static HashSet<string> Conn(AtomicElement e)
    {
        var hs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AtomicElement.eAssemblyLocation loc in Enum.GetValues(typeof(AtomicElement.eAssemblyLocation)))
        {
            IEnumerable<AsObjectId> con = null;
            try { e.GetConnectedObjects(out con, loc); } catch { }
            foreach (var c in con ?? Enumerable.Empty<AsObjectId>()) if (c.Handle != null) hs.Add(c.Handle);
        }
        return hs;
    }

    /// <summary>Points of every bolt / anchor / stud / weld connected to the plate.</summary>
    static List<(string h, Point3d[] pts)> ConnectorPoints(Plate p)
    {
        var res = new List<(string, Point3d[])>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo is not (BoltPattern or WeldPattern or Connector)) continue;
            if (!Conn((AtomicElement)fo).Contains(p.Handle)) continue;
            Point3d[] pts = fo switch
            {
                BoltPattern bp => Mids(bp),
                Connector c => c.GetElementOrigins(),
                WeldPattern w => new[] { w.GetCenterPoint() },
                _ => Array.Empty<Point3d>()
            };
            res.Add((fo.Handle, pts));
        }
        return res;
    }

    static Point3d[] Mids(BoltPattern bp) { bp.GetMidpoints(out Point3d[] m); return m ?? Array.Empty<Point3d>(); }

    static int VertexCuts(Plate p) =>
        p.GetFeatures(false).Count(f => DatabaseManager.Open(f, FilerObject.eOpenMode.kNormal) is PlateFeatVertFillet);

    static bool SegmentsCross((double x, double y) a, (double x, double y) b, (double x, double y) c, (double x, double y) d)
    {
        double O((double x, double y) p, (double x, double y) q, (double x, double y) r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
        double d1 = O(c, d, a), d2 = O(c, d, b), d3 = O(a, b, c), d4 = O(a, b, d);
        return ((d1 > 1e-9 && d2 < -1e-9) || (d1 < -1e-9 && d2 > 1e-9)) && ((d3 > 1e-9 && d4 < -1e-9) || (d3 < -1e-9 && d4 > 1e-9));
    }

    /// <summary>Throws with a reason if the contour is not a simple polygon on the plate's definition plane.</summary>
    static void CheckContour(Plate p, Point3d[] pts)
    {
        if (pts.Length < 3) throw new Exception("contour needs at least 3 vertices");
        p.GetDefinitionPlaneCS().GetCoordSystem(out Point3d o, out Vector3d x, out Vector3d y, out Vector3d z);
        var loc = new (double x, double y)[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            var dv = new Vector3d(pts[i].x - o.x, pts[i].y - o.y, pts[i].z - o.z);
            double off = dv.DotProduct(z);
            if (Math.Abs(off) > PlaneTol) throw new Exception($"contour vertex {i} is {off:F1} mm off the plate's plane (Advance Steel would ignore the whole contour)");
            loc[i] = (dv.DotProduct(x), dv.DotProduct(y));
        }
        for (int i = 0; i < pts.Length; i++)
            if (pts[i].DistanceTo(pts[(i + 1) % pts.Length]) < 1) throw new Exception($"contour vertices {i} and {(i + 1) % pts.Length} coincide");
        int n = loc.Length;
        for (int i = 0; i < n; i++)
            for (int j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                if (SegmentsCross(loc[i], loc[(i + 1) % n], loc[j], loc[(j + 1) % n])) throw new Exception($"contour edges {i} and {j} cross (self-intersecting; Advance Steel would make a plate without volume)");
            }
    }

    public static int RestoreAll(string comp)
    {
        int n = 0;
        foreach (var p in AllPlates())
        {
            var d = Read(p);
            var mine = d.Where(k => k.Value.Comp == comp).Select(k => k.Key).ToList();
            if (mine.Count == 0) continue;
            foreach (var f in mine) { Apply(p, f, d[f].Orig); d.Remove(f); }
            Write(p, d); p.WriteToDb(); n++;
        }
        return n;
    }

    public static int ReleaseAll(string comp)
    {
        int n = 0;
        foreach (var p in AllPlates())
        {
            var d = Read(p);
            if (d.Values.All(h => h.Comp != comp)) continue;
            foreach (var f in d.Where(k => k.Value.Comp == comp).Select(k => k.Key).ToList()) d.Remove(f);
            Write(p, d); p.WriteToDb(); n++;
        }
        return n;
    }

    public static SyncResult Sync(PlateModSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Field != "contour" && req.Field != "thickness") throw new RpcException(ErrorCodes.InvalidParams, "field must be contour or thickness");
        var items = req.Items ?? Array.Empty<PlateModItem>();
        if (items.Select(i => i.Handle?.Trim().ToUpperInvariant()).Distinct().Count() != items.Length) throw new RpcException(ErrorCodes.Rejected, "steelObject contains the same plate twice");
        foreach (var it in items)
        {
            if (string.IsNullOrWhiteSpace(it.Handle)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: empty handle");
            if (req.Field == "thickness")
            {
                if (!(it.Thickness > 0) || double.IsInfinity(it.Thickness)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: thickness must be > 0 (Advance Steel silently ignores 0 / negative)");
            }
            else if (it.Points == null || it.Points.Any(v => v == null || v.Length != 3 || v.Any(c => double.IsNaN(c) || double.IsInfinity(c))))
                throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: contour points must be finite x,y,z");
        }

        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>(); int released = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var plates = AllPlates();
            var byH = plates.ToDictionary(b => b.Handle, StringComparer.OrdinalIgnoreCase);
            var want = items.Select(i => i.Handle.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var p in plates)
            {
                if (want.Contains(p.Handle)) continue;
                var d = Read(p);
                if (d.TryGetValue(req.Field, out var h0) && h0.Comp == req.ComponentId) { Apply(p, req.Field, h0.Orig); d.Remove(req.Field); Write(p, d); p.WriteToDb(); released++; }
            }
            foreach (var it in items)
            {
                var r = new ItemResult { Index = it.Index, Handle = it.Handle.Trim() };
                try
                {
                    if (!byH.TryGetValue(r.Handle, out var p)) throw new Exception($"{r.Handle} is not a plate in the model");
                    r.Handle = p.Handle;
                    if (Owned(p)) throw new Exception($"{p.Handle} is owned by a Live Link component: change it on that component's inputs (a rebuild there would undo this change)");
                    var d = Read(p);
                    if (d.TryGetValue(req.Field, out var held) && held.Comp != req.ComponentId) throw new Exception($"{p.Handle}: its {req.Field} is already changed by another component");
                    JsonElement target;
                    if (req.Field == "thickness") target = J(it.Thickness);
                    else
                    {
                        var pts = it.Points.Select(v => new Point3d(v[0], v[1], v[2])).ToList();
                        if (pts.Count > 3 && pts[0].DistanceTo(pts[^1]) < 1e-6) pts.RemoveAt(pts.Count - 1);
                        target = J(pts.Select(q => new[] { q.x, q.y, q.z }).ToArray());
                    }
                    if (held != null && Same(held.Applied, target, req.Field) && Same(Current(p, req.Field), target, req.Field)) { r.Status = "unchanged"; results.Add(r); continue; }
                    if (req.Field == "contour")
                    {
                        var np = Pts(target);
                        CheckContour(p, np);
                        int vc = VertexCuts(p);
                        if (vc > 0 && np.Length != Contour(p).Length)
                            throw new Exception($"{p.Handle} has {vc} vertex cut(s) tied to corner numbers; the new contour must keep {Contour(p).Length} vertices");
                    }
                    var orig = held?.Orig ?? Current(p, req.Field);
                    r.Status = held == null ? "created" : "updated";
                    Apply(p, req.Field, target);
                    if (!Same(Current(p, req.Field), target, req.Field)) throw new Exception($"{p.Handle}: {req.Field} read-back {Current(p, req.Field)}, expected {target}");
                    if (!(p.Volume > 1e-3)) throw new Exception($"{p.Handle}: the plate has no volume after the change");
                    if (req.Field == "contour")
                        foreach (var (h, cps) in ConnectorPoints(p))
                            if (PartFootprint.FirstOutside(p, cps, new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, false) is Point3d q)
                                throw new Exception($"{p.Handle}: connected {h} at ({q.x:F1},{q.y:F1},{q.z:F1}) would be off the new contour (Advance Steel keeps it hanging)");
                    if (req.Field == "contour")
                        foreach (var fid in p.GetFeatures(false))
                            if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is ConnectionHolePlate hf)
                            {
                                hf.GetElementOrigins(out Point3d[] hp);
                                if (PartFootprint.FirstOutside(p, hp ?? Array.Empty<Point3d>(), new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, false) is Point3d q)
                                    throw new Exception($"{p.Handle}: hole {hf.Handle} at ({q.x:F1},{q.y:F1},{q.z:F1}) would be off the new contour (Advance Steel would cut a notch or nothing)");
                            }
                    d[req.Field] = new Held(req.ComponentId, orig, target);
                    Write(p, d); p.WriteToDb();
                }
                catch (Exception ex) { r.Status = "failed"; r.Error = ex.Message; SpikeLog.Write($"PLATEMOD item {it.Index} failed: {ex.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE platemod.sync {req.ComponentId[..Math.Min(8, req.ComponentId.Length)]} ROLLBACK (DiscardAllChanges)");
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                released = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = released };
    }

    public static object ReadPlates(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var byH = AllPlates().ToDictionary(b => b.Handle, StringComparer.OrdinalIgnoreCase);
        return (handles ?? Array.Empty<string>()).Select(h =>
        {
            if (!byH.TryGetValue(h?.Trim() ?? "", out var p)) return (object)new { handle = h, status = "not a plate" };
            var d = Read(p);
            return new
            {
                handle = p.Handle, status = "ok", thickness = p.Thickness, volume = Math.Round(p.Volume, 3), holes = p.NumberOfHoles,
                contour = Contour(p).Select(q => new[] { Math.Round(q.x, 3), Math.Round(q.y, 3), Math.Round(q.z, 3) }).ToArray(),
                features = p.GetFeatures(false).Count(), held = d.ToDictionary(k => k.Key, k => k.Value.Comp)
            };
        }).ToList();
    }
}

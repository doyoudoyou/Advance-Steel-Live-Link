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

/// <summary>PlateVertexCut.ByChamfer / ByRadius: a PlateFeatVertFillet on one corner of a plate's outer contour
/// (PHASE-2.12 probe: VertexIndex = creation order of the plate vertices; the radius-only ctor silently makes a chamfer,
/// so the fillet type is always passed explicitly; plate.Volume reflects the cut).
/// Read-back: feature values, the corner vertex is gone from the body, corners that existed before are still there,
/// and for a chamfer the removed volume equals the triangle 1/2 l1 l2 sin(angle) t.</summary>
public static class VertexCutSync
{
    record Feat(Plate Owner, PlateFeatVertFillet F, string Comp, int Idx, string Hash);

    static readonly Type FilletT = typeof(FilerObject).GetNestedType("eFilletTypes")!;
    static readonly Dictionary<string, string> TypeNames = new() { ["chamfer"] = "kFilletStraight", ["convex"] = "kFilletConvex", ["concave"] = "kFilletConcav" };
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
    const double PtTol = 1e-3;

    static List<Feat> Find(string comp = null)
    {
        var res = new List<Feat>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not Plate p) continue;
            foreach (var fid in p.GetFeatures(false))
            {
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not PlateFeatVertFillet f) continue;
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
                return fo as Plate ?? throw new Exception($"handle {handle} is a {fo.GetType().Name}; corner cuts need a plate");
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

    static bool Pos(double v) => v > 0 && !double.IsInfinity(v);

    static void Validate(VertexCutSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var idx = new HashSet<int>(); var spots = new HashSet<string>();
        foreach (var c in req.Items)
        {
            if (!idx.Add(c.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {c.Index}");
            if (string.IsNullOrWhiteSpace(c.Plate)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: plate handle is empty");
            if (c.Type == null || !TypeNames.ContainsKey(c.Type)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: Type must be chamfer, convex or concave");
            if (c.Corner < 0) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: cornerIndex must be >= 0");
            if (c.Type == "chamfer")
            {
                if (!Pos(c.Length1) || !Pos(c.Length2)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: length1 and length2 must be > 0");
            }
            else if (!Pos(c.Radius)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: radius must be > 0");
            if (!spots.Add($"{c.Plate.ToUpperInvariant()}|{c.Corner}")) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: another item already cuts corner {c.Corner} of plate {c.Plate}");
        }
    }

    static string Hash(VertexCutItem c) =>
        SyncCore.HashOf($"vertexcut|{c.Plate.ToUpperInvariant()}|{c.Corner}|{c.Type}|{c.Length1:R}|{c.Length2:R}|{c.Radius:R}");

    /// <summary>Base (un-cut) outer contour in creation order; the closing duplicate, if any, removed.</summary>
    static Point3d[] Contour(Plate p)
    {
        p.GetBaseContourPolygon(0, out Point3d[] pts);
        var l = pts.ToList();
        if (l.Count > 1 && Dist(l[0], l[^1]) < PtTol) l.RemoveAt(l.Count - 1);
        return l.ToArray();
    }

    static double Dist(Point3d a, Point3d b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));

    /// <summary>In-plane distance (perpendicular to the plate normal) from q to the corner c.</summary>
    static double InPlane(Point3d q, Point3d c, Vector3d n)
    {
        double dx = q.x - c.x, dy = q.y - c.y, dz = q.z - c.z;
        double t = dx * n.x + dy * n.y + dz * n.z;
        double ix = dx - t * n.x, iy = dy - t * n.y, iz = dz - t * n.z;
        return Math.Sqrt(ix * ix + iy * iy + iz * iz);
    }

    static bool[] CornersPresent(Plate p, Point3d[] corners)
    {
        var n = p.PlateNormal.Normalize();
        var v = p.GetModeler(NormalBody).Vertices.ToArray();
        return corners.Select(c => v.Any(q => InPlane(q, c, n) < PtTol)).ToArray();
    }

    /// <summary>For a straight cut: "next" if the body has the cut points cur+L1*u(next) and cur+L2*u(prev), "prev" if swapped, null if neither.</summary>
    static string ChamferDirection(Plate p, Point3d cur, Point3d prev, Point3d next, double l1, double l2)
    {
        var n = p.PlateNormal.Normalize();
        var v = p.GetModeler(NormalBody).Vertices.ToArray();
        Point3d At(Point3d to, double len)
        {
            double dx = to.x - cur.x, dy = to.y - cur.y, dz = to.z - cur.z, l = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            return new Point3d(cur.x + dx / l * len, cur.y + dy / l * len, cur.z + dz / l * len);
        }
        bool Has(Point3d q) => v.Any(x => InPlane(x, q, n) < 0.01);
        bool a = Has(At(next, l1)) && Has(At(prev, l2)), b = Has(At(prev, l1)) && Has(At(next, l2));
        return a && !b ? "next" : b && !a ? "prev" : a && b ? "both" : null;
    }

    public static SyncResult Sync(VertexCutSyncRequest req)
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
                    var pts = Contour(plate);
                    int nv = pts.Length;
                    if (c.Corner >= nv) throw new Exception($"cornerIndex {c.Corner} is out of range: plate {c.Plate} has {nv} corners (0..{nv - 1})");

                    // any other corner feature on this corner (linked or baked/manual) -> reject instead of stacking
                    foreach (var fid in plate.GetFeatures(false))
                        if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is PlateFeatVertFillet other && other.ContourIndex == 0 && other.VertexIndex == c.Corner)
                            throw new Exception($"corner {c.Corner} of plate {c.Plate} already has {(other.getXData(Protocol.XDataName) is { Length: > 0 } ? "a linked" : "an unlinked (baked or manual)")} corner feature {other.Handle}");

                    var cur = pts[c.Corner]; var prev = pts[(c.Corner - 1 + nv) % nv]; var next = pts[(c.Corner + 1) % nv];
                    var a = new Vector3d(prev.x - cur.x, prev.y - cur.y, prev.z - cur.z);
                    var b = new Vector3d(next.x - cur.x, next.y - cur.y, next.z - cur.z);
                    double la = a.GetLength(), lb = b.GetLength();
                    double cos = a.DotProduct(b) / (la * lb);
                    double theta = Math.Acos(Math.Max(-1, Math.Min(1, cos)));
                    // convexity from the contour's own orientation (Newell normal)
                    double nx = 0, ny = 0, nz = 0;
                    for (int i = 0; i < nv; i++) { var p = pts[i]; var q = pts[(i + 1) % nv]; nx += (p.y - q.y) * (p.z + q.z); ny += (p.z - q.z) * (p.x + q.x); nz += (p.x - q.x) * (p.y + q.y); }
                    var e1 = new Vector3d(cur.x - prev.x, cur.y - prev.y, cur.z - prev.z); var e2 = new Vector3d(next.x - cur.x, next.y - cur.y, next.z - cur.z);
                    var turn = e1.CrossProduct(e2);
                    if (turn.x * nx + turn.y * ny + turn.z * nz <= 0)
                        throw new Exception($"corner {c.Corner} of plate {c.Plate} is a reflex (inward) or straight corner; only convex corners are supported (reflex corners untested)");
                    double shortEdge = Math.Min(la, lb), longEdge = Math.Max(la, lb);
                    if (c.Type == "chamfer")
                    {
                        if (!(Math.Min(c.Length1, c.Length2) < shortEdge && Math.Max(c.Length1, c.Length2) < longEdge))
                            throw new Exception($"chamfer {c.Length1} x {c.Length2} does not fit corner {c.Corner} (adjacent edges {la:F1} and {lb:F1})");
                    }
                    else
                    {
                        double tangent = c.Type == "convex" ? c.Radius / Math.Tan(theta / 2) : c.Radius;
                        if (!(tangent < shortEdge)) throw new Exception($"radius {c.Radius} does not fit corner {c.Corner}: it needs {tangent:F1} mm along each edge, shorter edge is {shortEdge:F1}");
                    }

                    var before = CornersPresent(plate, pts);
                    double v0 = plate.Volume;
                    var f = c.Type == "chamfer"
                        ? new PlateFeatVertFillet(0, (short)c.Corner, c.Length1, c.Length2)
                        : new PlateFeatVertFillet(0, (short)c.Corner, c.Radius, (dynamic)Enum.Parse(FilletT, TypeNames[c.Type]));
                    plate.AddFeature(f);
                    f.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = req.ComponentId, i = c.Index, h = hash })));
                    f.markChanged(false);
                    plate.WriteToDb();
                    f.WriteToDb();

                    // read-back
                    if (Enum.GetName(FilletT, f.FilletType) != TypeNames[c.Type]) throw new Exception($"fillet type read-back mismatch: {f.FilletType}");
                    if (f.VertexIndex != c.Corner || f.ContourIndex != 0) throw new Exception($"corner read-back mismatch: contour {f.ContourIndex} vertex {f.VertexIndex}");
                    if (c.Type == "chamfer" && (Math.Abs(f.Length1 - c.Length1) > 1e-6 || Math.Abs(f.Length2 - c.Length2) > 1e-6)) throw new Exception($"chamfer read-back mismatch: {f.Length1} x {f.Length2}");
                    if (c.Type != "chamfer" && Math.Abs(f.Radius - c.Radius) > 1e-6) throw new Exception($"radius read-back mismatch: {f.Radius}");
                    var after = CornersPresent(plate, pts);
                    if (after[c.Corner]) throw new Exception($"corner {c.Corner} is still in the plate body after the cut");
                    for (int i = 0; i < nv; i++)
                        if (i != c.Corner && before[i] && !after[i]) throw new Exception($"the cut at corner {c.Corner} also removed corner {i}");
                    double removed = v0 - plate.Volume;
                    if (!(removed > 1e-3)) throw new Exception($"the corner cut removed no material (volume change {removed})");
                    if (c.Type == "chamfer")
                    {
                        double expect = 0.5 * c.Length1 * c.Length2 * Math.Sin(theta) * plate.Thickness;
                        if (Math.Abs(removed - expect) > 1e-6 * expect + 0.01) throw new Exception($"chamfer volume read-back mismatch: removed {removed:F3}, expected {expect:F3}");
                        var dir = ChamferDirection(plate, cur, prev, next, c.Length1, c.Length2);
                        if (dir == null) throw new Exception($"chamfer cut points not found in the plate body (length1 {c.Length1} / length2 {c.Length2} along neither edge pairing)");
                        SpikeLog.Write($"VERTEXCUT item {c.Index}: chamfer length1 runs along the edge to the {dir} corner");
                    }
                    r.Handle = f.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"VERTEXCUT item {c.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE vertexcuts.sync {req.ComponentId[..Math.Min(8, req.ComponentId.Length)]} ROLLBACK (DiscardAllChanges)");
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
            var pts = Contour(f.Owner);
            var present = CornersPresent(f.Owner, pts);
            return new
            {
                comp = f.Comp, idx = f.Idx, plate = f.Owner.Handle, handle = f.F.Handle,
                type = Enum.GetName(FilletT, f.F.FilletType), corner = f.F.VertexIndex, contour = f.F.ContourIndex,
                length1 = f.F.Length1, length2 = f.F.Length2, radius = f.F.Radius,
                plateVolume = Math.Round(f.Owner.Volume, 3), thickness = f.Owner.Thickness,
                contourPts = pts.Select(p => new[] { Math.Round(p.x, 3), Math.Round(p.y, 3), Math.Round(p.z, 3) }).ToArray(),
                cornersPresent = present
            };
        }).ToList();
    }
}

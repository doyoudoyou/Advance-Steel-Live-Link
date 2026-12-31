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

/// <summary>Native rectangle / circle cuts (PHASE-2.23, probe debug.shapecut):
/// beams  - BeamMultiContourNotch(beam, kEnd, point, normal, lengthVec, L, W | R), through all material along the normal;
/// plates - PlateFeatContour(Matrix2d(xOffset, yOffset), L, W | R) in the plate definition CS (origin = first contour vertex,
///          X = AS's axis for the plate normal); a cut fully off the plate silently removes nothing.
/// Offset (corner 0..3 -> (-1,1), (1,1), (1,-1), (-1,-1)) moves the shape so the insert point is a corner of its box
/// (measured for rectangles and circles). Local y = normal x lengthVec on beams (web cut with normal +Y, lengthVec +X -> y = -Z).
/// Partial overlap with an existing beam cut is accepted and removes only the new part (same as BeamPolycut.FromListCurves).
/// Read-back: contour type and sizes; the feature's own contour box (GetContourPolygon) equals the expected box in-plane
/// (1e-3 mm); plates: removed volume = area x t (rect exact; circle = inscribed n-gon, n read from the new body vertices,
/// which must all lie on the circle; AS uses 16 for r40, 32 for r60), tolerance 1e-4 + 5 mm3 as PlatePolycut;
/// beams: 0 &lt; removed &lt;= area x depth along the normal, new body vertices inside the box.</summary>
public static class ShapeCutSync
{
    record Feat(AtomicElement Owner, FeatureObject F, string Comp, int Idx, string Hash);
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
    const string Tag = "shape";

    static List<Feat> Find(string comp = null, bool platesOnly = false)
    {
        var res = new List<Feat>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo is not (Plate or Beam)) continue;
            if (platesOnly && fo is not Plate) continue;
            var host = (AtomicElement)fo;
            foreach (var fid in host.GetFeatures(false))
            {
                var f = DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) as FeatureObject;
                if (f is not (PlateFeatContour or BeamMultiContourNotch)) continue;
                var raw = f.getXData(Protocol.XDataName);
                if (raw == null || raw.Length == 0) continue;
                using var j = JsonDocument.Parse(raw);
                if (!j.RootElement.TryGetProperty("k", out var k) || k.GetString() != Tag) continue;
                var c = j.RootElement.GetProperty("c").GetString();
                if (comp != null && c != comp) continue;
                if (SyncEngine.IsCopy(f, j.RootElement, host)) continue;   // 2026-12-11: feature copied in AS with its part
                res.Add(new Feat(host, f, c, j.RootElement.GetProperty("i").GetInt32(), j.RootElement.TryGetProperty("h", out var h) ? h.GetString() : null));
            }
        }
        return res;
    }

    /// <summary>Plate shape cuts only: beam shape cuts are BeamMultiContourNotch and are already removed / baked by
    /// BeamPolycutSync.DeleteAll / BakeAll (it handles every tagged BeamMultiContourNotch of the component).</summary>
    public static int DeleteAll(string comp)
    {
        int n = 0;
        foreach (var f in Find(comp, platesOnly: true)) { f.Owner.DelFeature(f.F); f.Owner.WriteToDb(); n++; }
        return n;
    }

    public static int BakeAll(string comp)
    {
        int n = 0;
        foreach (var f in Find(comp, platesOnly: true)) { f.F.removeXData(Protocol.XDataName); f.F.markChanged(false); f.F.WriteToDb(); n++; }
        return n;
    }

    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));
    static bool Pos(double v) => v > 0 && !double.IsInfinity(v);

    static void Validate(ShapeCutSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var c in req.Items)
        {
            if (!seen.Add(c.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {c.Index}");
            if (string.IsNullOrWhiteSpace(c.Host)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: element handle is empty");
            if (c.Shape != "rect" && c.Shape != "circle") throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: shape must be rect or circle");
            if (c.Shape == "rect" && (!Pos(c.Length) || !Pos(c.Width))) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: length and width must be > 0");
            if (c.Shape == "circle" && !Pos(c.Radius)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: radius must be > 0");
            if (c.OnPlate)
            {
                if (double.IsNaN(c.LocalX) || double.IsInfinity(c.LocalX) || double.IsNaN(c.LocalY) || double.IsInfinity(c.LocalY)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: xOffset / yOffset must be finite");
            }
            else
            {
                if (!Finite(c.Point) || !Finite(c.Normal) || !Finite(c.LengthVec)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: insert point, normal and lengthVec must be finite x,y,z");
                var n = new Vector3d(c.Normal[0], c.Normal[1], c.Normal[2]); var l = new Vector3d(c.LengthVec[0], c.LengthVec[1], c.LengthVec[2]);
                if (n.GetLength() < 1e-9) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: normal is zero");
                if (l.GetLength() < 1e-9 || n.Normalize().CrossProduct(l.Normalize()).GetLength() < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: lengthVec is zero or parallel to the normal");
            }
        }
    }

    static (double ox, double oy) Off(int corner) => corner switch { 0 => (-1.0, 1.0), 1 => (1.0, 1.0), 2 => (1.0, -1.0), 3 => (-1.0, -1.0), _ => (0.0, 0.0) };

    /// <summary>Expected box of the shape in the frame (origin p, axes x, y): centre and half sizes.</summary>
    static (double cx, double cy, double hx, double hy) Box(ShapeCutItem c, double px, double py)
    {
        double hx = c.Shape == "rect" ? c.Length / 2 : c.Radius, hy = c.Shape == "rect" ? c.Width / 2 : c.Radius;
        var (ox, oy) = Off(c.Corner);
        return (px - ox * hx, py + oy * hy, hx, hy);
    }

    static double ShapeArea(ShapeCutItem c) => c.Shape == "rect" ? c.Length * c.Width : 8 * c.Radius * c.Radius * Math.Sin(Math.PI / 8);

    static string Hash(ShapeCutItem c) => SyncCore.HashOf(
        $"shapecut|{c.Host.ToUpperInvariant()}|{c.OnPlate}|{c.Shape}|{c.Length:R}|{c.Width:R}|{c.Radius:R}|{c.Corner}|" +
        (c.OnPlate ? $"{c.LocalX:R},{c.LocalY:R}" : $"{SyncCore.F(c.Point)}|{SyncCore.F(c.Normal)}|{SyncCore.F(c.LengthVec)}"));

    static AtomicElement FindHost(string handle, bool plate)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo == null || !string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase)) continue;
            if (plate) return fo as Plate ?? throw new Exception($"handle {handle} is a {fo.GetType().Name}; PlatePolycut needs a plate");
            return fo as StraightBeam ?? throw new Exception($"handle {handle} is a {fo.GetType().Name}; BeamPolycut is only supported on straight beams for now");
        }
        throw new Exception($"no object with handle {handle} in the model");
    }

    static bool Inside(IList<(double x, double y)> poly, double px, double py)
    {
        bool c = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if ((poly[i].y > py) != (poly[j].y > py) && px < (poly[j].x - poly[i].x) * (py - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
        return c;
    }

    /// <summary>Feature contour box (in-plane, frame o/x/y) must equal the expected box.</summary>
    static void CheckBox(Point3d[] fp, Point3d o, Vector3d x, Vector3d y, (double cx, double cy, double hx, double hy) b)
    {
        if (fp == null || fp.Length < 4) throw new Exception($"the cut contour could not be read back ({fp?.Length ?? 0} points)");
        var loc = fp.Select(q => { var d = new Vector3d(q.x - o.x, q.y - o.y, q.z - o.z); return (d.DotProduct(x), d.DotProduct(y)); }).ToArray();
        double x0 = loc.Min(t => t.Item1), x1 = loc.Max(t => t.Item1), y0 = loc.Min(t => t.Item2), y1 = loc.Max(t => t.Item2);
        double e = Math.Max(Math.Max(Math.Abs(x0 - (b.cx - b.hx)), Math.Abs(x1 - (b.cx + b.hx))), Math.Max(Math.Abs(y0 - (b.cy - b.hy)), Math.Abs(y1 - (b.cy + b.hy))));
        if (e > 1e-3) throw new Exception($"the cut landed at x {x0:F3}..{x1:F3}, y {y0:F3}..{y1:F3} (local), expected {b.cx - b.hx:F3}..{b.cx + b.hx:F3}, {b.cy - b.hy:F3}..{b.cy + b.hy:F3}");
    }

    public static SyncResult Sync(ShapeCutSyncRequest req)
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

                    var host = FindHost(c.Host, c.OnPlate);
                    var tag = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = req.ComponentId, i = c.Index, h = hash, k = Tag }));
                    double area = ShapeArea(c);
                    if (c.OnPlate)
                    {
                        var plate = (Plate)host;
                        plate.GetDefinitionPlaneCS().GetCoordSystem(out Point3d o, out Vector3d x, out Vector3d y, out _);
                        var b = Box(c, c.LocalX, c.LocalY);
                        plate.GetBaseContourPolygon(0, out Point3d[] cont);
                        var poly = cont.Select(q => { var d = new Vector3d(q.x - o.x, q.y - o.y, q.z - o.z); return (d.DotProduct(x), d.DotProduct(y)); }).ToList();
                        foreach (var (qx, qy) in new[] { (b.cx - b.hx, b.cy - b.hy), (b.cx + b.hx, b.cy - b.hy), (b.cx + b.hx, b.cy + b.hy), (b.cx - b.hx, b.cy + b.hy) })
                            if (!Inside(poly, qx, qy))
                                throw new Exception($"the cut does not lie fully inside plate {c.Host} (box corner at local ({qx:F1},{qy:F1}); offsets are measured from the plate's first contour vertex). Use PlatePolycut.FromPolyCurve for edge notches");
                        var m = new Matrix2d(); m.SetCoordSystem(new Point2d(c.LocalX, c.LocalY), new Vector2d(1, 0), new Vector2d(0, 1));
                        var f = c.Shape == "rect" ? new PlateFeatContour(m, c.Length, c.Width) : new PlateFeatContour(m, c.Radius);
                        var (ox, oy) = Off(c.Corner);
                        f.Offset = new Vector2d(ox, oy);
                        double v0 = plate.Volume;
                        var pv0 = plate.GetModeler(NormalBody).Vertices.ToArray();
                        plate.AddFeature(f);
                        f.setXData(Protocol.XDataName, tag); f.markChanged(false);
                        plate.WriteToDb(); f.WriteToDb();
                        if (f.ContourType.ToString() != (c.Shape == "rect" ? "RECTANGLE" : "CIRCLE")) throw new Exception($"contour type read-back mismatch: {f.ContourType}");
                        if (c.Shape == "rect" && (Math.Abs(f.Length - c.Length) > 1e-6 || Math.Abs(f.Width - c.Width) > 1e-6)) throw new Exception($"size read-back mismatch: {f.Length} x {f.Width}");
                        if (c.Shape == "circle" && Math.Abs(f.Radius - c.Radius) > 1e-6) throw new Exception($"radius read-back mismatch: {f.Radius}");
                        CheckBox(f.GetContourPolygon(0), o, x, y, b);
                        if (c.Shape == "circle")
                        {
                            // AS draws an inscribed n-gon, n chosen by radius. n = distinct new vertex angles; every new vertex must lie on the circle.
                            var nw = plate.GetModeler(NormalBody).Vertices.Where(q => !pv0.Any(r0 => Math.Abs(q.x - r0.x) < 1e-3 && Math.Abs(q.y - r0.y) < 1e-3 && Math.Abs(q.z - r0.z) < 1e-3))
                                .Select(q => { var d = new Vector3d(q.x - o.x, q.y - o.y, q.z - o.z); return (d.DotProduct(x) - b.cx, d.DotProduct(y) - b.cy); }).ToArray();
                            if (nw.Length == 0) throw new Exception("the cut removed no material (that area is already cut)");
                            var off = nw.Select(t => Math.Abs(Math.Sqrt(t.Item1 * t.Item1 + t.Item2 * t.Item2) - c.Radius)).Max();
                            if (off > 1e-2) throw new Exception($"the cut changed the plate off its circle (a vertex {off:F2} mm off r{c.Radius}); it overlaps an existing cut, hole or corner cut on plate {c.Host}");
                            int ng = nw.Select(t => Math.Round(Math.Atan2(t.Item2, t.Item1) * 1e4)).Distinct().Count();
                            if (ng < 8) throw new Exception($"unexpected circle read-back ({ng} segments)");
                            area = ng / 2.0 * Math.Sin(2 * Math.PI / ng) * c.Radius * c.Radius;
                        }
                        double removed = v0 - plate.Volume, e = area * plate.Thickness;
                        if (Math.Abs(removed - e) > 1e-4 * e + 5) throw new Exception($"the cut removed {removed:F1} mm3, expected {e:F1}: it overlaps an existing cut, hole or corner cut on plate {c.Host}");
                        r.Handle = f.Handle;
                    }
                    else
                    {
                        var beam = (Beam)host;
                        var n = new Vector3d(c.Normal[0], c.Normal[1], c.Normal[2]).Normalize();
                        var lg = new Vector3d(c.LengthVec[0], c.LengthVec[1], c.LengthVec[2]);
                        var x = (lg - n * lg.DotProduct(n)).Normalize();
                        var y = n.CrossProduct(x).Normalize();
                        var p = new Point3d(c.Point[0], c.Point[1], c.Point[2]);
                        var b = Box(c, 0, 0);
                        var f = c.Shape == "rect" ? new BeamMultiContourNotch(beam, Beam.eEnd.kEnd, p, n, x, c.Length, c.Width) : new BeamMultiContourNotch(beam, Beam.eEnd.kEnd, p, n, x, c.Radius);
                        var (ox, oy) = Off(c.Corner);
                        f.Offset = new Vector2d(ox, oy);
                        var vb = beam.GetModeler(NormalBody).Vertices.ToArray();
                        double depth = vb.Max(q => q.x * n.x + q.y * n.y + q.z * n.z) - vb.Min(q => q.x * n.x + q.y * n.y + q.z * n.z);
                        double v0 = beam.Volume;
                        beam.AddFeature(f);
                        f.setXData(Protocol.XDataName, tag); f.markChanged(false);
                        beam.WriteToDb(); f.WriteToDb();
                        if (f.ContourType.ToString() != (c.Shape == "rect" ? "RECTANGLE" : "CIRCLE")) throw new Exception($"contour type read-back mismatch: {f.ContourType}");
                        if (c.Shape == "rect" && (Math.Abs(f.Length - c.Length) > 1e-6 || Math.Abs(f.Width - c.Width) > 1e-6)) throw new Exception($"size read-back mismatch: {f.Length} x {f.Width}");
                        if (c.Shape == "circle" && Math.Abs(f.Radius - c.Radius) > 1e-6) throw new Exception($"radius read-back mismatch: {f.Radius}");
                        f.getContourPolygon(out Point3d[] fp);
                        CheckBox(fp, p, x, y, b);
                        double removed = v0 - beam.Volume;
                        if (!(removed > 1e-3)) throw new Exception("the cut removed no material (it misses the beam, or that area is already cut)");
                        if (removed > area * depth * (1 + 1e-4) + 5) throw new Exception($"the cut removed {removed:F1} mm3, more than the shape prism through the beam ({area * depth:F1})");
                        foreach (var q in beam.GetModeler(NormalBody).Vertices)
                        {
                            if (vb.Any(r0 => Math.Abs(q.x - r0.x) < 1e-3 && Math.Abs(q.y - r0.y) < 1e-3 && Math.Abs(q.z - r0.z) < 1e-3)) continue;
                            var d = new Vector3d(q.x - p.x, q.y - p.y, q.z - p.z);
                            double lx = d.DotProduct(x), ly = d.DotProduct(y);
                            if (Math.Abs(lx - b.cx) > b.hx + 0.05 || Math.Abs(ly - b.cy) > b.hy + 0.05)
                                throw new Exception($"the cut changed the beam outside its shape (vertex at local ({lx:F2},{ly:F2})); it may overlap an existing feature");
                        }
                        r.Handle = f.Handle;
                    }
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"SHAPECUT item {c.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE shapecuts.sync {req.ComponentId[..Math.Min(8, req.ComponentId.Length)]} ROLLBACK (DiscardAllChanges)");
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
        return Find(comp).OrderBy(f => f.Idx).Select(f =>
        {
            Point3d[] pts = null;
            try { if (f.F is PlateFeatContour pc) pts = pc.GetContourPolygon(0); else ((BeamMultiContourNotch)f.F).getContourPolygon(out pts); } catch { }
            return new
            {
                idx = f.Idx, host = f.Owner.Handle, handle = f.F.Handle, onPlate = f.Owner is Plate,
                type = f.F is PlateFeatContour p1 ? p1.ContourType.ToString() : ((BeamMultiContourNotch)f.F).ContourType.ToString(),
                box = pts == null ? null : new[] { Math.Round(pts.Min(q => q.x), 3), Math.Round(pts.Min(q => q.y), 3), Math.Round(pts.Min(q => q.z), 3), Math.Round(pts.Max(q => q.x), 3), Math.Round(pts.Max(q => q.y), 3), Math.Round(pts.Max(q => q.z), 3) },
                hostVolume = Math.Round(f.Owner.Volume, 3)
            };
        }).ToList();
    }
}

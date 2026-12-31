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

/// <summary>BeamPlaneCut.ByCS: a BeamShortening feature on a straight beam, created in Dynamo's order
/// (new BeamShortening() -> beam.AddFeature -> Set(point, normal) with 2 args). The 3-arg Set before AddFeature and setting
/// AngleOnZ directly crashed AS (PHASE-2.5 findings). The side the normal points to is removed (measured).
/// Read-back: the body must lose material, must not vanish, and no body vertex may remain on the normal side of the plane.</summary>
public static class CutSync
{
    record Feat(Beam Owner, BeamShortening F, string Comp, int Idx, string Hash);

    const double SideTol = 0.01;      // mm: body vertices allowed this far past the plane
    const double MinCos = 0.01;       // |normal . beam axis| below this = plane (almost) parallel to the beam: rejected
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");

    static List<Feat> Find(string comp = null)
    {
        var res = new List<Feat>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not Beam b) continue;
            foreach (var fid in b.GetFeatures(false))
            {
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not BeamShortening f) continue;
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

    static Beam FindBeam(string handle, bool allowBent = false)
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
            {
                if (fo is StraightBeam sb) return sb;
                if (allowBent && fo is BentBeamBase bb) return bb;   // Shorten at UCS (Phase 4.8b)
                if (fo is BentBeamBase) throw new Exception($"handle {handle} is a bent beam; use BeamShorten.AtUCS (plane cuts take straight beams)");
                throw new Exception($"handle {handle} is a {fo.GetType().Name}; plane cuts are only supported on straight beams for now");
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

    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));

    static void Validate(PlaneCutSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var idx = new HashSet<int>();
        foreach (var c in req.Items)
        {
            if (!idx.Add(c.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {c.Index}");
            if (string.IsNullOrWhiteSpace(c.Beam)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: beam handle is empty");
            if (c.End != null)
            {
                if (c.End != "start" && c.End != "end") throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: End must be start or end");
                if (!(c.Length > 0) || double.IsInfinity(c.Length)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: shorteningLength must be > 0");
                continue;
            }
            if (!Finite(c.Point) || !Finite(c.Normal)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: point and normal must be finite x,y,z triples");
            if (Math.Sqrt(c.Normal.Sum(x => x * x)) < 1e-9) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: normal must be non-zero");
            if (c.RemoveEnd != null && c.RemoveEnd != "start" && c.RemoveEnd != "end" && c.RemoveEnd != "auto")
                throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: end must be start, end or empty (the end nearer the UCS plane)");
        }
    }

    static double Side(Point3d q, Point3d p, Vector3d n) => (q.x - p.x) * n.x + (q.y - p.y) * n.y + (q.z - p.z) * n.z;

    public static SyncResult Sync(PlaneCutSyncRequest req)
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
                    var hash = c.End != null
                        ? SyncCore.HashOf($"planecutlen|{c.Beam.ToUpperInvariant()}|{c.End}|{c.Length:R}")
                        : SyncCore.HashOf($"planecut|{c.Beam.ToUpperInvariant()}|{SyncCore.F(c.Point)}|{SyncCore.F(c.Normal)}" + (c.RemoveEnd != null ? "|ucs:" + c.RemoveEnd : ""));
                    if (existing.TryGetValue(c.Index, out var ex))
                    {
                        if (ex.Hash == hash) { r.Status = "unchanged"; r.Handle = ex.F.Handle; results.Add(r); continue; }
                        ex.Owner.DelFeature(ex.F); ex.Owner.WriteToDb();
                        r.Status = "updated";
                    }
                    else r.Status = "created";

                    var beam = FindBeam(c.Beam, c.RemoveEnd != null);
                    bool bent = beam is BentBeamBase;
                    var s = beam.GetPointAtStart(0); var e = beam.GetPointAtEnd(0);
                    var axisLen = Math.Sqrt((e.x - s.x) * (e.x - s.x) + (e.y - s.y) * (e.y - s.y) + (e.z - s.z) * (e.z - s.z));
                    var axis = new Vector3d(e.x - s.x, e.y - s.y, e.z - s.z).Normalize();
                    Point3d p; Vector3d n;
                    if (c.End != null)
                    {
                        // measured: the side the normal points to is removed -> start cut points back along -axis
                        if (c.Length >= axisLen) throw new Exception($"shorteningLength {c.Length} must be shorter than the beam system line ({axisLen:F1})");
                        double t = c.End == "start" ? c.Length : axisLen - c.Length;
                        p = new Point3d(s.x + axis.x * t, s.y + axis.y * t, s.z + axis.z * t);
                        n = c.End == "start" ? axis.Negate() : axis;
                    }
                    else
                    {
                        p = new Point3d(c.Point[0], c.Point[1], c.Point[2]);
                        n = new Vector3d(c.Normal[0], c.Normal[1], c.Normal[2]).Normalize();
                        if (c.RemoveEnd != null)
                        {
                            // Shorten at UCS: the plane must cross the system line; the side holding the chosen end goes
                            double ds = Side(s, p, n), de = Side(e, p, n);
                            if (ds * de >= 0) throw new Exception($"the UCS plane does not cross the system line of beam {c.Beam} (both ends on one side)");
                            var which = c.RemoveEnd == "auto" ? (Math.Abs(ds) <= Math.Abs(de) ? "start" : "end") : c.RemoveEnd;
                            if ((which == "start" ? ds : de) < 0) n = n.Negate();
                        }
                    }
                    // bent beam: the chord is not the axis; the plane must cross the system line (checked above), the body checks below decide
                    if (!bent && Math.Abs(axis.DotProduct(n)) < MinCos) throw new Exception("the cut plane is (almost) parallel to the beam axis; a plane cut must cross the beam");

                    double v0 = beam.Volume;
                    var f = new BeamShortening();
                    beam.AddFeature(f);
                    f.Set(p, n);
                    f.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = req.ComponentId, i = c.Index, h = hash })));
                    f.markChanged(false);
                    beam.WriteToDb();
                    f.WriteToDb();

                    double v1 = beam.Volume;
                    if (!(v0 - v1 > 1e-3)) throw new Exception($"the plane removes no material from beam {c.Beam} (it does not cross the remaining beam)");
                    if (!(v1 > 1e-3)) throw new Exception($"the plane removes the whole beam {c.Beam}");
                    var verts = beam.GetModeler(NormalBody).Vertices.ToArray();
                    double worst = verts.Length == 0 ? double.NaN : verts.Max(q => Side(q, p, n));
                    if (verts.Length == 0 || worst > SideTol) throw new Exception($"cut read-back mismatch: material remains {worst:F3} mm on the normal side of the plane");
                    r.Handle = f.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"PLANECUT item {c.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE planecuts.sync {SpikeLog.Short(req.ComponentId)} ROLLBACK (DiscardAllChanges)");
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
            var v = f.Owner.GetModeler(NormalBody).Vertices.ToArray();
            return new
            {
                comp = f.Comp, idx = f.Idx, beam = f.Owner.Handle, handle = f.F.Handle,
                beamVolume = Math.Round(f.Owner.Volume, 3), end = f.F.End.ToString(),
                angleY = Math.Round(f.F.AngleOnY, 6), angleZ = Math.Round(f.F.AngleOnZ, 6),
                bodyMin = new[] { Math.Round(v.Min(q => q.x), 3), Math.Round(v.Min(q => q.y), 3), Math.Round(v.Min(q => q.z), 3) },
                bodyMax = new[] { Math.Round(v.Max(q => q.x), 3), Math.Round(v.Max(q => q.y), 3), Math.Round(v.Max(q => q.z), 3) },
            };
        }).ToList();
    }
}

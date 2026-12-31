using System.Text;
using System.Text.Json;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsLiveLink.Contracts;
using Acad = Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>2026-11-23 (user: copy AS objects to insertion points, oriented by matching normals; option A = real AS
/// objects, not an AutoCAD block). AsObjects.CopyToPoints. Measured (debug.copyprobe): AutoCAD DeepCloneObjects on the
/// AS display entities (GetReprId) makes real AS objects (beam keeps its plane cut, plate its holes, the bolt pattern
/// connects the copied plate), and TransformBy on the cloned display entities moves / turns them (read back exactly).
/// Each copy set (one insertion) is tagged with the Live Link tag {c, i = insertion index, h} on every copied main object;
/// a changed source / base / point / normal / rotation erases that copy set and clones it again.</summary>
public static class CopySync
{
    public sealed class Item
    {
        public int Index { get; set; }
        public double[] Point { get; set; }
        public double[] Normal { get; set; }
        public double Rotation { get; set; }
        /// <summary>2026-12-11 (AS.Move): sources of this set only (null = Request.Handles).</summary>
        public string[] Handles { get; set; }
        /// <summary>2026-12-11 (AS.Move): pure translation x,y,z in mm; when set, Point / Normal / Rotation are ignored.</summary>
        public double[] Motion { get; set; }
        /// <summary>2026-12-11 (AS.Rotate): full 4x4 transform, row-major, mm; wins over Motion / Point.</summary>
        public double[] Matrix { get; set; }
    }
    public sealed class Request
    {
        public string ComponentId { get; set; } = "";
        public string[] Handles { get; set; } = Array.Empty<string>();
        public double[] Origin { get; set; }
        public double[] BaseNormal { get; set; }
        public Item[] Items { get; set; } = Array.Empty<Item>();
    }

    static string H(object o) => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o))))[..16];

    static byte[] Tag(string comp, int idx, string hash) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = idx, h = hash }));

    /// <summary>Source state fingerprint: copies follow edits of the source objects (type, handle, geometry extents,
    /// number of features / holes) as well as input changes.</summary>
    static string SourceState(List<FilerObject> src, Acad.Transaction tr, Acad.Database db)
    {
        var sb = new StringBuilder();
        foreach (var fo in src.OrderBy(f => f.Handle, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append(fo.Handle).Append(':').Append(fo.GetType().Name);
            if (fo is Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement ae) sb.Append('|').Append(ae.Volume.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            var e = Repr(fo, db, tr);
            if (e != null) try { var x = e.GeometricExtents; sb.Append('|').Append(x.MinPoint.ToString()).Append(x.MaxPoint.ToString()); } catch { }
            sb.Append(';');
        }
        return sb.ToString();
    }

    static Acad.Entity Repr(FilerObject fo, Acad.Database db, Acad.Transaction tr)
    {
        var rid = DatabaseManager.GetReprId(fo);
        if (rid == null || rid.IsNull() || !long.TryParse(rid.Handle, System.Globalization.NumberStyles.HexNumber, null, out var v)) return null;
        if (!db.TryGetObjectId(new Acad.Handle(v), out var oid) || oid.IsNull || oid.IsErased) return null;
        return tr.GetObject(oid, Acad.OpenMode.ForRead) as Acad.Entity;
    }

    /// <summary>Base plane -> insertion plane (same rule as Block.ToAS: Z = normal, X = world X projected onto the plane,
    /// turned by rotation about Z).</summary>
    static Matrix3d Move(double[] origin, double[] baseNormal, Item it)
    {
        var from = BlockSync.Placement(origin, baseNormal, 0);
        var to = BlockSync.Placement(it.Point, it.Normal, it.Rotation);
        return to * from.Inverse();
    }

    static List<FilerObject> Copies(string comp)
    {
        var res = new List<FilerObject>();
        foreach (var t in SyncEngine.FindTagged(comp))
            if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is { } fo) res.Add(fo);
        return res;
    }

    public static SyncResult Sync(Request req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        var want = (req.Handles ?? Array.Empty<string>()).Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (want.Count == 0 && (req.Items.Length == 0 || req.Items.Any(i => i.Handles == null || i.Handles.Length == 0))) throw new RpcException(ErrorCodes.Rejected, "objects is empty");
        var org = req.Origin ?? new double[] { 0, 0, 0 };
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var results = new List<ItemResult>(); int deleted = 0;
        using (doc.LockDocument())
        {
            // a. sources + state, per distinct source set (CopyToPoints: one set for all items; AS.Move: one per motion)
            var srcSets = new Dictionary<string, (List<FilerObject> src, Acad.ObjectIdCollection reprs, string state, Dictionary<string, string> reprToSrc)>();
            string Key(IEnumerable<string> hs) => string.Join(",", hs);
            List<string> Want(Item it) => (it.Handles ?? req.Handles ?? Array.Empty<string>()).Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            using (var access = new DocumentAccess(null, true))
            using (var tr = db.TransactionManager.StartTransaction())
            {
                DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
                var byH = new Dictionary<string, FilerObject>(StringComparer.OrdinalIgnoreCase);
                foreach (var i in ids) if (DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal) is { } fo) byH[fo.Handle] = fo;
                foreach (var w in req.Items.Select(Want).Append(want))
                {
                    if (w.Count == 0 || srcSets.ContainsKey(Key(w))) continue;
                    var missing = w.Where(h => !byH.ContainsKey(h)).ToList();
                    if (missing.Count > 0) throw new RpcException(ErrorCodes.Rejected, $"not Advance Steel model objects (or deleted): {string.Join(", ", missing)}");
                    var src = w.Select(h => byH[h]).ToList();
                    var mine = src.Where(f => { var raw = f.getXData(Protocol.XDataName); if (raw == null || raw.Length == 0) return false; using var j = JsonDocument.Parse(raw); return j.RootElement.GetProperty("c").GetString() == req.ComponentId; }).Select(f => f.Handle).ToList();
                    if (mine.Count > 0) throw new RpcException(ErrorCodes.Rejected, $"objects include copies made by this component ({string.Join(", ", mine)}); connect the original objects");
                    var reprs = new Acad.ObjectIdCollection(); var r2s = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var fo in src)
                    {
                        var e = Repr(fo, db, tr);
                        if (e == null) throw new RpcException(ErrorCodes.Rejected, $"{fo.Handle} ({fo.GetType().Name}) has no display entity and cannot be copied");
                        reprs.Add(e.ObjectId); r2s[e.Handle.ToString()] = fo.Handle;
                    }
                    srcSets[Key(w)] = (src, reprs, SourceState(src, tr, db), r2s);
                }
                tr.Commit();
            }
            // b. existing copy sets
            var existing = new Dictionary<int, List<(FilerObject fo, string h)>>();
            using (var access = new DocumentAccess(null, true))
            {
                foreach (var t in SyncEngine.FindTagged(req.ComponentId))
                    if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is { } fo)
                        (existing.TryGetValue(t.Idx, out var l) ? l : existing[t.Idx] = new()).Add((fo, t.Hash?.Split(':')[0]));   // h = hash[:source handle]
            }
            var wanted = req.Items.Select(i => i.Index).ToHashSet();
            var plan = new List<(Item it, string hash, bool keep)>();
            foreach (var it in req.Items.OrderBy(i => i.Index))
            {
                var state = srcSets[Key(Want(it))].state;
                string hash;
                if (it.Matrix != null)
                {
                    if (it.Matrix.Length != 16 || it.Matrix.Any(v => double.IsNaN(v) || double.IsInfinity(v))) throw new RpcException(ErrorCodes.Rejected, $"transform {it.Index + 1}: matrix must be 16 numbers");
                    hash = H(new { state, it.Matrix, set = Key(Want(it)) });
                }
                else if (it.Motion != null)
                {
                    if (it.Motion.Length != 3) throw new RpcException(ErrorCodes.Rejected, $"motion {it.Index + 1}: must be x,y,z");
                    hash = H(new { state, it.Motion, set = Key(Want(it)) });
                }
                else
                {
                    if (it.Point?.Length != 3) throw new RpcException(ErrorCodes.Rejected, $"insertion {it.Index + 1}: point must be x,y,z");
                    if (it.Normal != null && (it.Normal.Length != 3 || Math.Sqrt(it.Normal.Sum(v => v * v)) < 1e-9)) throw new RpcException(ErrorCodes.Rejected, $"insertion {it.Index + 1}: normal must be a non-zero vector");
                    hash = BlockSync.AxisChanged(req.BaseNormal) || BlockSync.AxisChanged(it.Normal)
                        ? H(new { state, org, req.BaseNormal, it.Point, it.Normal, it.Rotation, ax = 2 })
                        : H(new { state, org, req.BaseNormal, it.Point, it.Normal, it.Rotation });
                }
                bool keep = existing.TryGetValue(it.Index, out var ex) && ex.Count > 0 && ex.All(x => x.h == hash);
                plan.Add((it, hash, keep));
            }
            // c. erase stale sets (removed indexes + changed ones)
            // objects must be opened again inside this write access (the ones read above belong to a read-only access;
            // DelFromDb on them crashed AS with "INTERNAL ERROR !dbobji.cpp: eNotOpenForWrite", 2026-11-23)
            var drop = existing.Keys.Where(k => !wanted.Contains(k) || !plan.First(x => x.it.Index == k).keep).ToHashSet();
            if (drop.Count > 0)
                using (var access = new DocumentAccess())
                {
                    foreach (var t in SyncEngine.FindTagged(req.ComponentId))
                    {
                        if (!drop.Contains(t.Idx)) continue;
                        if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is { } fo) { StudSync.DeleteWithOwnWelds(fo); if (!wanted.Contains(t.Idx)) deleted++; }
                    }
                    access.Commit();
                }
            // d. clone the changed / new sets
            foreach (var (it, hash, keep) in plan)
            {
                var r = new ItemResult { Index = it.Index };
                if (keep)
                {
                    r.Status = "unchanged"; r.Handle = existing[it.Index].Select(x => x.fo.Handle).First();
                    results.Add(r); continue;
                }
                r.Status = existing.ContainsKey(it.Index) ? "updated" : "created";
                try
                {
                    var set = srcSets[Key(Want(it))]; var src = set.src;
                    var map = new Acad.IdMapping();
                    db.DeepCloneObjects(set.reprs, Acad.SymbolUtilityServices.GetBlockModelSpaceId(db), map, false);
                    var m = it.Matrix != null ? new Matrix3d(it.Matrix) : it.Motion != null ? Matrix3d.Displacement(new Vector3d(it.Motion[0], it.Motion[1], it.Motion[2])) : Move(org, req.BaseNormal, it);
                    var cloned = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // clone display handle -> source AS handle ("" = not a main object)
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        foreach (Acad.IdPair pr in map)
                        {
                            if (!pr.IsCloned) continue;
                            cloned[pr.Value.Handle.ToString()] = set.reprToSrc.TryGetValue(pr.Key.Handle.ToString(), out var sh) ? sh : "";
                            if (!pr.IsPrimary) continue;
                            // features (plane cut, holes...) refuse TransformBy (eNotApplicable, measured in the probe):
                            // they belong to a cloned part and move with it
                            if (tr.GetObject(pr.Value, Acad.OpenMode.ForWrite) is Acad.Entity e)
                                try { e.TransformBy(m); }
                                catch (Autodesk.AutoCAD.Runtime.Exception ae) when (ae.ErrorStatus == Autodesk.AutoCAD.Runtime.ErrorStatus.NotApplicable) { }
                        }
                        tr.Commit();
                    }
                    // tag the new AS objects (their display entity is one of the clones), source order first
                    var made = new List<string>();
                    using (var access = new DocumentAccess())
                    {
                        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
                        foreach (var i in ids)
                        {
                            var fo = DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal);
                            if (fo == null) continue;
                            var rid = DatabaseManager.GetReprId(fo);
                            if (rid == null || rid.IsNull() || !cloned.TryGetValue(rid.Handle, out var from)) continue;
                            fo.setXData(Protocol.XDataName, Tag(req.ComponentId, it.Index, string.IsNullOrEmpty(from) ? hash : hash + ":" + from));
                            fo.WriteToDb();
                            // features cloned from a Live Link source keep the source component's tag (cut, hole...):
                            // that component would then see two features for one item. The copies are ours only.
                            if (fo is Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement ae)
                                foreach (var fid in ae.GetFeatures(false) ?? Enumerable.Empty<AsObjectId>())
                                    if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is { } ff && ff.getXData(Protocol.XDataName) is { Length: > 0 })
                                    { ff.removeXData(Protocol.XDataName); ff.markChanged(false); ff.WriteToDb(); }
                            made.Add(fo.Handle);
                        }
                        access.Commit();
                    }
                    if (made.Count < src.Count) throw new Exception($"expected {src.Count} copied objects, found {made.Count}");
                    r.Handle = made[0];
                    SpikeLog.Write($"COPY item {it.Index}: {string.Join(",", made)}");
                }
                catch (Exception ex)
                {
                    r.Status = "failed"; r.Error = ex is Autodesk.AutoCAD.Runtime.Exception ae ? $"AutoCAD refused the copy ({ae.ErrorStatus})" : ex.Message;
                    SpikeLog.Write($"COPY item {it.Index} failed: {ex.Message}");
                }
                results.Add(r);
            }
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }

    /// <summary>copies.list: handles of every copied object per insertion index.</summary>
    public static object List(string comp)
    {
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
            return SyncEngine.FindTagged(comp).Select(t => new { idx = t.Idx, handle = t.Id.Handle, source = t.Hash != null && t.Hash.Contains(':') ? t.Hash[(t.Hash.IndexOf(':') + 1)..] : null, type = DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal)?.GetType().Name })
                .OrderBy(x => x.idx).ThenBy(x => x.handle).ToList();
    }
}

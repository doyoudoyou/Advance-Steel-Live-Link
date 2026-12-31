using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.CADLink.Database;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using Autodesk.AdvanceSteel.Profiles;

namespace AsLiveLink.Server;

public class RpcException : Exception
{
    public int Code { get; }
    public RpcException(int code, string msg) : base(msg) { Code = code; }
}

/// <summary>Create / update / delete native AS objects owned by a GH component. Must run on the AutoCAD main thread.</summary>
public static class SyncEngine
{
    public static bool DocumentRegistered()
    {
        try { return DocumentManager.GetCurrentDocument() != null; } catch { return false; }
    }

    static byte[] TagBytes(string comp, int idx, string hash) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = idx, h = hash }));

    static string Hash(BeamItem b)
    {
        var s = string.Join("|", b.Section, string.Join(",", b.Start), string.Join(",", b.End), string.Join(",", b.ZAxis ?? new[] { 0.0, 0, 1 }));
        if (!string.IsNullOrEmpty(b.RefAxis) && b.RefAxis != "sysSys") s += "|ref=" + b.RefAxis;
        if (b.Mirror) s += "|mirror";
        if (b.Angle != 0) s += "|angle=" + b.Angle.ToString("R", System.Globalization.CultureInfo.InvariantCulture);   // default 0 stays out of the hash
        if (b.Properties != null && b.Properties.Count > 0) s += "|props=" + string.Join(";", b.Properties.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key.ToLowerInvariant() + "=" + k.Value));   // default stays out of the hash so old objects are not rebuilt
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16];
    }

    public record Tagged(ObjectId Id, string Comp, int Idx, string Hash);

    /// <summary>Phase 4.11: tagged objects of one component keyed by item index. When one index is on several objects
    /// (the user split a Live Link beam with AS 'Split Beams', which copies the tag to every piece), all of them are
    /// released (tag removed, objects kept as plain AS objects) and left out, so the next sync builds a fresh linked
    /// object instead of crashing on the duplicate key. Must run inside an open DocumentAccess.</summary>
    public static Dictionary<int, Tagged> TaggedByIndex(string comp)
    {
        var all = FindTagged(comp);
        foreach (var g in all.GroupBy(t => t.Idx).Where(g => g.Count() > 1))
            foreach (var t in g)
            {
                var fo = DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal);
                if (fo == null) continue;
                SpikeLog.Write($"TRACE duplicate tag {comp[..Math.Min(8, comp.Length)]} idx {t.Idx}: release {fo.Handle} ({fo.GetType().Name})");
                fo.removeXData(Protocol.XDataName); fo.markChanged(false); fo.WriteToDb();
            }
        return all.GroupBy(t => t.Idx).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>2026-12-11: the handle the tag was written for ("o"); null on tags older than this (or not stamped yet).</summary>
    /// <summary>True when the tag names another handle: the object is a copy made in AS, not ours.</summary>
    /// Features (cuts, holes...) get new handles when AS rebuilds their part, so their tag records the PART's handle
    /// ("@" + handle): a feature is a copy when it sits on another part than the one named.
    public static bool IsCopy(FilerObject fo, JsonElement root, FilerObject part = null)
    {
        if (OwnerHandle(root) is not string o) return false;
        if (o.StartsWith('@')) return part != null && !string.Equals(o[1..], part.Handle, StringComparison.OrdinalIgnoreCase);
        return !string.Equals(o, fo.Handle, StringComparison.OrdinalIgnoreCase);
    }

    static string OwnerHandle(JsonElement root) => root.TryGetProperty("o", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;

    /// <summary>AutoCAD / AS COPY, MIRROR,
    /// ARRAY, copy-paste and WBLOCK copy our XData, so a copy made in AS looked like the component's own object and was
    /// deleted with it (disable, delete, re-sync). After each sync every tagged object of the component gets its own handle
    /// in the tag ("o"); a tagged object whose handle differs from "o" is a copy made in AS: FindTagged leaves it out, so it
    /// is never updated or deleted by Live Link (ReleaseCopies removes its stale tag). Tags without "o" (made before this
    /// version) are stamped only when unambiguous: one object for (index, type, hash); duplicates are left to
    /// TaggedByIndex / DeleteComponent, which release them instead of deleting.</summary>
    /// <summary>Component id -> session token of the GH component instance that last called (2026-12-11).</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Sessions = new();

    /// <summary>changed = item indexes this sync created / updated: their fresh tags get the caller's session ("s"). A
    /// tag without "o" that is NOT among them was written by an earlier version: it gets s = "-" (an earlier session).</summary>
    public static int StampOwners(string comp, HashSet<int> changed = null)
    {
        Sessions.TryGetValue(comp, out var session);
        if (!DocumentRegistered()) return 0;
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        int n = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var cand = new List<(FilerObject fo, System.Text.Json.Nodes.JsonObject tag, string key)>();
            DatabaseManager.GetModelObjectIds(out ObjectId[] ids);
            void Look(FilerObject fo, string stamp)
            {
                var raw = fo?.getXData(Protocol.XDataName);
                if (raw == null || raw.Length == 0) return;
                if (System.Text.Json.Nodes.JsonNode.Parse(raw) is not System.Text.Json.Nodes.JsonObject t) return;
                if ((string)t["c"] != comp || t.ContainsKey("o")) return;
                cand.Add((fo, t, $"{(int)t["i"]}|{fo.GetType().Name}|{(string)t["h"]}|{(string)t["k"]}|{stamp}"));
            }
            // a part's own (stamped) tag says whether it is an original Live Link object or a copy made in AS
            bool OriginalPart(FilerObject part)
            {
                var raw = part.getXData(Protocol.XDataName);
                if (raw == null || raw.Length == 0) return false;
                using var j = JsonDocument.Parse(raw);
                return OwnerHandle(j.RootElement) is string o && string.Equals(o, part.Handle, StringComparison.OrdinalIgnoreCase);
            }
            var parts = new Dictionary<string, FilerObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids)
            {
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                if (fo == null) continue;
                Look(fo, fo.Handle);
                // features (cuts, holes, copes...) are copied with their part too; they record the part
                if (fo is AtomicElement ae)
                    foreach (var fid in ae.GetFeatures(false) ?? Enumerable.Empty<ObjectId>())
                    { Look(DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal), "@" + fo.Handle); parts[fo.Handle] = fo; }
            }
            // group without the part: a feature copied in AS (on a copied part) has the same tag as the original
            foreach (var g in cand.GroupBy(x => x.key[..x.key.LastIndexOf('|')]))
            {
                string stampAll = null;
                if (g.Count() > 1)
                {
                    // several identical tags: only features can be resolved - the one on an original Live Link part
                    if (!g.All(x => x.key.Contains("|@"))) continue;
                    var orig = g.Select(x => x.key[(x.key.LastIndexOf('|') + 2)..]).Where(h => parts.TryGetValue(h, out var pp) && OriginalPart(pp)).Distinct().ToList();
                    if (orig.Count != 1) continue;
                    stampAll = "@" + orig[0];
                }
                foreach (var (fo, t, key) in g)
                {
                    t["o"] = stampAll ?? key[(key.LastIndexOf('|') + 1)..];
                    var idx = (int)t["i"];
                    if (changed != null && changed.Contains(idx)) { if (session != null) t["s"] = session; }
                    else t["s"] = "-";
                    fo.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(t.ToJsonString())); fo.markChanged(false); fo.WriteToDb(); n++;
                }
            }
            access.Commit();
        }
        return n;
    }

    /// <summary>Copies made in AS of this component's objects (tag "o" is another handle), plus, for unstamped tags, every
    /// object of a group with several identical tags (index, type, hash): the original cannot be told from the copies,
    /// so all of them are kept and released rather than deleted. Must run inside an open DocumentAccess.</summary>
    public static List<FilerObject> FindCopies(string comp)
    {
        var res = new List<FilerObject>(); var legacy = new List<(FilerObject fo, string key)>();
        DatabaseManager.GetModelObjectIds(out ObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            var raw = fo?.getXData(Protocol.XDataName);
            if (raw == null || raw.Length == 0) continue;
            using var j = JsonDocument.Parse(raw);
            if (j.RootElement.GetProperty("c").GetString() != comp) continue;
            var o = OwnerHandle(j.RootElement);
            if (o != null) { if (!string.Equals(o, fo.Handle, StringComparison.OrdinalIgnoreCase)) res.Add(fo); continue; }
            legacy.Add((fo, $"{j.RootElement.GetProperty("i").GetInt32()}|{fo.GetType().Name}|{(j.RootElement.TryGetProperty("h", out var h) ? h.GetString() : "")}"));
        }
        res.AddRange(legacy.GroupBy(x => x.key).Where(g => g.Count() > 1).SelectMany(g => g.Select(x => x.fo)));
        return res;
    }

    /// <summary>Removes the stale tag of AS-made copies (FindCopies). Must run inside an open writable DocumentAccess.</summary>
    public static int ReleaseCopies(string comp)
    {
        int n = 0;
        foreach (var fo in FindCopies(comp))
        {
            SpikeLog.Write($"TRACE copy made in AS {comp[..Math.Min(8, comp.Length)]}: release {fo.Handle} ({fo.GetType().Name}), not deleted");
            fo.removeXData(Protocol.XDataName); fo.markChanged(false); fo.WriteToDb(); n++;
        }
        return n;
    }

    public static List<Tagged> FindTagged(string comp = null)
    {
        var res = new List<Tagged>();
        ObjectId[] ids;
        DatabaseManager.GetModelObjectIds(out ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo == null) continue;
            var raw = fo.getXData(Protocol.XDataName);
            if (raw == null || raw.Length == 0) continue;
            using var j = JsonDocument.Parse(raw);
            var c = j.RootElement.GetProperty("c").GetString();
            if (comp != null && c != comp) continue;
            // 2026-12-11: a copy made in AS (its tag names another handle) is not ours
            if (OwnerHandle(j.RootElement) is string o && !string.Equals(o, fo.Handle, StringComparison.OrdinalIgnoreCase)) continue;
            res.Add(new Tagged(id, c, j.RootElement.GetProperty("i").GetInt32(),
                j.RootElement.TryGetProperty("h", out var h) ? h.GetString() : null));
        }
        return res;
    }

    /// <summary>Rodrigues rotation of v about axis k by deg degrees.</summary>
    public static double[] RotateAbout(double[] v, double[] k, double deg)
    {
        double kl = Math.Sqrt(k.Sum(x => x * x)); var u = k.Select(x => x / kl).ToArray();
        double t = deg * Math.PI / 180, c = Math.Cos(t), sn = Math.Sin(t), d = u[0] * v[0] + u[1] * v[1] + u[2] * v[2];
        var cr = new[] { u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0] };
        return Enumerable.Range(0, 3).Select(i => v[i] * c + cr[i] * sn + u[i] * d * (1 - c)).ToArray();
    }

    public static readonly Dictionary<string, string> RefAxisNames = new()
    {
        ["upperLeft"] = "kUpperLeft", ["upperSys"] = "kUpperSys", ["upperRight"] = "kUpperRight", ["midLeft"] = "kMidLeft", ["sysSys"] = "kSysSys",
        ["midRight"] = "kMidRight", ["lowerLeft"] = "kLowerLeft", ["lowerSys"] = "kLowerSys", ["lowerRight"] = "kLowerRight", ["contourCenter"] = "kContourCenter"
    };

    public static readonly string[] WritableProps = { "Material", "Note", "Coating", "Denotation", "Assembly", "ItemNumber", "Role", "SinglePartPrefix", "MainPartPrefix", "SinglePartNumber", "MainPartNumber" }; // Role = AS Model Role (Dynamo property "Role"), D2

    internal static string PropsHash(Dictionary<string, string> props) =>
        props == null || props.Count == 0 ? "" : "|props=" + string.Join(";", props.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key.ToLowerInvariant() + "=" + k.Value));

    internal static void ValidateProps(int idx, Dictionary<string, string> props)
    {
        if (props == null) return;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in props)
        {
            if (kv.Key.Equals(LayerKey, StringComparison.OrdinalIgnoreCase))
            {
                if (!seen.Add(kv.Key)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: property '{kv.Key}' given twice");
                try { Autodesk.AutoCAD.DatabaseServices.SymbolUtilityServices.ValidateSymbolName((kv.Value ?? "").Trim(), false); }
                catch { throw new RpcException(ErrorCodes.Rejected, $"item {idx}: '{kv.Value}' is not a valid layer name"); }
                continue;
            }
            if (!WritableProps.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: property '{kv.Key}' is not supported (allowed: {string.Join(", ", WritableProps)})");
            if (!seen.Add(kv.Key)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: property '{kv.Key}' given twice");
            if (kv.Value == null || kv.Value.Any(char.IsControl)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: value of '{kv.Key}' must be text without control characters");
            var bad = SectionCatalog.CheckValue(kv.Key, kv.Value);
            if (bad != null) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: {bad}");
        }
    }

    /// <summary>2026-12-07 (user: the create-beam components lack a layer): 'Layer' in an item's properties puts the object on
    /// that AutoCAD layer (created when missing). The GH 'layer' input fills it; it is part of the props hash, so a new layer
    /// updates the object.</summary>
    public const string LayerKey = "Layer";

    internal static void ApplyProps(AtomicElement beam, Dictionary<string, string> props)
    {
        if (props == null || props.Count == 0) return;
        var lk = props.Keys.FirstOrDefault(k => k.Equals(LayerKey, StringComparison.OrdinalIgnoreCase));
        if (lk != null)
        {
            var ln = props[lk].Trim();
            TwistedPlateSync.EnsureLayer(Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database, ln);
            beam.Layer = ln; beam.WriteToDb();
            if (!string.Equals(beam.Layer, ln, StringComparison.OrdinalIgnoreCase)) throw new Exception($"layer read-back mismatch: '{beam.Layer}' vs '{ln}'");
            props = props.Where(kv => kv.Key != lk).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            if (props.Count == 0) return;
        }
        var t = typeof(AtomicElement);
        // 2026-11-22: assembly prefix / number are ignored (read back empty) unless the part is a main part
        // (AS dialog "Define as main part"); measured with debug.mainprefix
        if (props.Keys.Any(k => k.Equals("MainPartPrefix", StringComparison.OrdinalIgnoreCase) || k.Equals("MainPartNumber", StringComparison.OrdinalIgnoreCase)) && !beam.IsMainPart)
        { beam.IsMainPart = true; beam.WriteToDb(); }
        foreach (var kv in props)
        {
            var pr = t.GetProperty(WritableProps.First(n => string.Equals(n, kv.Key, StringComparison.OrdinalIgnoreCase)))!;
            pr.SetValue(beam, SectionCatalog.Canonical(pr.Name, kv.Value));
        }
        beam.WriteToDb();
        foreach (var kv in props)
        {
            var pr = t.GetProperty(WritableProps.First(n => string.Equals(n, kv.Key, StringComparison.OrdinalIgnoreCase)))!;
            var got = Convert.ToString(pr.GetValue(beam));
            if (got != SectionCatalog.Canonical(pr.Name, kv.Value)) throw new Exception($"property {pr.Name} read-back mismatch: '{got}' vs '{kv.Value}'");
        }
    }

    static void Validate(BeamSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var b in req.Items)
        {
            if (!seen.Add(b.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {b.Index}");
            if (b.Start?.Length != 3 || b.End?.Length != 3) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Start/End must be x,y,z");
            if (b.Start.Zip(b.End, (a, c) => Math.Abs(a - c)).Max() < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Start == End");
            if (b.ZAxis != null)
            {
                if (b.ZAxis.Length != 3 || b.ZAxis.Any(v => double.IsNaN(v) || double.IsInfinity(v))) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: ZAxis must be finite x,y,z");
                var zl = Math.Sqrt(b.ZAxis.Sum(v => v * v));
                if (zl < 1e-9) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: ZAxis must be non-zero");
                // Only for an explicit ZAxis (the default 0,0,1 keeps its old behaviour, e.g. vertical columns): reject a ZAxis parallel to the beam.
                var d = new[] { b.End[0] - b.Start[0], b.End[1] - b.Start[1], b.End[2] - b.Start[2] };
                var dl = Math.Sqrt(d.Sum(v => v * v));
                var cr = new[] { d[1] * b.ZAxis[2] - d[2] * b.ZAxis[1], d[2] * b.ZAxis[0] - d[0] * b.ZAxis[2], d[0] * b.ZAxis[1] - d[1] * b.ZAxis[0] };
                if (Math.Sqrt(cr.Sum(v => v * v)) < 1e-6 * dl * zl) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: ZAxis is parallel to the beam direction");
            }
            ValidateProps(b.Index, b.Properties);
            if (b.RefAxis != null && !RefAxisNames.ContainsKey(b.RefAxis)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: RefAxis must be one of {string.Join(", ", RefAxisNames.Keys)}");
            if (double.IsNaN(b.Angle) || double.IsInfinity(b.Angle)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Angle must be a finite number of degrees");
            if (string.IsNullOrWhiteSpace(b.Section) || !b.Section.Contains("#@§@#")) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Section must be 'Type#@§@#Size'");
            var pt = ProfilesManager.GetProfileType(new ProfileName(b.Section));
            if (pt == null || pt.Type.ToString() == "Dummy") throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: unknown section '{b.Section}'");
        }
    }

    public static SyncResult SyncBeams(BeamSyncRequest req)
    {
        if (!DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        Validate(req); // fail closed: nothing is written if any item is invalid

        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>();
        int deleted = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var existing = TaggedByIndex(req.ComponentId);
            var wanted = req.Items.Select(i => i.Index).ToHashSet();

            foreach (var kv in existing.Where(k => !wanted.Contains(k.Key)).ToList())
            { SpikeLog.Write($"TRACE beams.sync {SpikeLog.Short(req.ComponentId)} drop idx {kv.Key} delete {kv.Value.Id.Handle}"); { if (DatabaseManager.Open(kv.Value.Id, FilerObject.eOpenMode.kNormal) is { } __d) StudSync.DeleteWithOwnWelds(__d); }; deleted++; }

            foreach (var b in req.Items.OrderBy(i => i.Index))
            {
                var r = new ItemResult { Index = b.Index };
                try
                {
                    var h = Hash(b);
                    if (existing.TryGetValue(b.Index, out var ex))
                    {
                        if (ex.Hash == h) { r.Status = "unchanged"; r.Handle = ex.Id.Handle; results.Add(r); continue; }
                        SpikeLog.Write($"TRACE beams.sync {SpikeLog.Short(req.ComponentId)} idx {b.Index} replace: delete {ex.Id.Handle}");
                        { if (DatabaseManager.Open(ex.Id, FilerObject.eOpenMode.kNormal) is { } __d) StudSync.DeleteWithOwnWelds(__d); }; // update = replace (handle changes)
                        r.Status = "updated";
                    }
                    else r.Status = "created";

                    var z = b.ZAxis ?? new[] { 0.0, 0, 1 };
                    // Phase 4.10 'Angle': Beam.SetXRotation returned 1 but changed nothing (Angle and body stayed 0),
                    // so the section orientation vector is turned about the beam axis instead (right-hand rule, start -> end).
                    if (b.Angle != 0) z = RotateAbout(z, new[] { b.End[0] - b.Start[0], b.End[1] - b.Start[1], b.End[2] - b.Start[2] }, b.Angle);
                    var beam = new StraightBeam(b.Section, new Point3d(b.Start[0], b.Start[1], b.Start[2]), new Point3d(b.End[0], b.End[1], b.End[2]), new Vector3d(z[0], z[1], z[2]));
                    var oid = beam.WriteToDb();
                    if (oid == null || oid.IsNull()) throw new Exception("WriteToDb returned null ObjectId");
                    if (beam.ProfName != b.Section) throw new Exception($"section read-back mismatch: '{beam.ProfName}'");
                    if (b.Mirror)
                    {
                        // order matters: RefAxis first, then mirror (probe: mirror flips the section about the reference axis)
                        if (!string.IsNullOrEmpty(b.RefAxis) && b.RefAxis != "sysSys") { beam.RefAxis = (dynamic)Enum.Parse(typeof(Beam).GetProperty("RefAxis")!.PropertyType, RefAxisNames[b.RefAxis]); beam.WriteToDb(); }
                        beam.SetCrossSectionMirrored(true, null); beam.WriteToDb();
                        if (!beam.IsCrossSectionMirrored) throw new Exception("mirror read-back mismatch: IsCrossSectionMirrored is false");
                    }
                    else if (!string.IsNullOrEmpty(b.RefAxis) && b.RefAxis != "sysSys")
                    {
                        beam.RefAxis = (dynamic)Enum.Parse(typeof(Beam).GetProperty("RefAxis")!.PropertyType, RefAxisNames[b.RefAxis]);
                        beam.WriteToDb();
                        if (beam.RefAxis.ToString() != RefAxisNames[b.RefAxis]) throw new Exception($"RefAxis read-back mismatch: {beam.RefAxis}");
                    }
                    ApplyProps(beam, b.Properties);
                    beam.setXData(Protocol.XDataName, TagBytes(req.ComponentId, b.Index, h));
                    beam.markChanged(false);
                    beam.WriteToDb();
                    r.Handle = beam.Handle;
                    SpikeLog.Write($"TRACE beams.sync {SpikeLog.Short(req.ComponentId)} idx {b.Index} created {beam.Handle}");
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"SYNC item {b.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE beams.sync {SpikeLog.Short(req.ComponentId)} ROLLBACK (DiscardAllChanges)");
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                deleted = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }

    /// <summary>Unlinks (removes the tag of) the component's objects and features stamped with another session.
    /// Must run inside an open writable DocumentAccess.</summary>
    public static int ReleaseEarlierSessions(string comp, string session)
    {
        int n = 0;
        void Check(FilerObject fo)
        {
            var raw = fo?.getXData(Protocol.XDataName);
            if (raw == null || raw.Length == 0) return;
            using var j = JsonDocument.Parse(raw);
            if (j.RootElement.GetProperty("c").GetString() != comp) return;
            if (!j.RootElement.TryGetProperty("s", out var s) || s.GetString() == session) return;
            SpikeLog.Write($"TRACE earlier session {comp[..Math.Min(8, comp.Length)]}: unlink {fo.Handle} ({fo.GetType().Name}), not deleted");
            fo.removeXData(Protocol.XDataName); fo.markChanged(false); fo.WriteToDb(); n++;
        }
        DatabaseManager.GetModelObjectIds(out ObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo == null) continue;
            Check(fo);
            if (fo is AtomicElement ae)
                foreach (var fid in ae.GetFeatures(false) ?? Enumerable.Empty<ObjectId>())
                    Check(DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal));
        }
        return n;
    }

    public static SyncResult DeleteComponent(string comp, string session = null)
    {
        if (!DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        int n = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // 2026-12-11: copies made in AS (and ambiguous old duplicates) are released, never deleted
            ReleaseCopies(comp);
            // 2026-12-11 (user's choice): objects made in an earlier session of the component are unlinked, not deleted
            if (session != null) ReleaseEarlierSessions(comp, session);
            n += JointSync.DeleteAll(comp);
            foreach (var t in FindTagged(comp)) { { if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is { } __d) StudSync.DeleteWithOwnWelds(__d); }; n++; }
            n += CopeSync.DeleteAll(comp);
            n += HoleSync.DeleteAll(comp);
            n += CutSync.DeleteAll(comp);
            n += VertexCutSync.DeleteAll(comp);
            n += PolycutSync.DeleteAll(comp);
            n += BeamPolycutSync.DeleteAll(comp);
            n += ShapeCutSync.DeleteAll(comp);
            n += PropsSync.RestoreAll(comp);
            n += BeamModSync.RestoreAll(comp);
            n += PlateModSync.RestoreAll(comp);
            n += ConnModSync.RestoreAll(comp);
            n += JointSync.RestoreAll(comp);
            access.Commit();
        }
        n += CadCurveSync.ForComponent(comp, true);   // Curve.ToAS: plain AutoCAD entities (own transaction)
        n += BlockSync.Definitions(comp, true);       // Block.ToAS: definition goes when no insertion is left
        return new SyncResult { ComponentId = comp, Items = Array.Empty<ItemResult>(), Deleted = n };
    }

    /// <summary>Bake = cut the link: remove our XData tag, keep the native objects untouched.</summary>
    public static SyncResult BakeComponent(string comp, int[] rgb = null)
    {
        if (!DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (rgb != null && (rgb.Length != 3 || rgb.Any(v => v < 0 || v > 255))) throw new RpcException(ErrorCodes.InvalidParams, "rgb must be [r, g, b] with values 0..255");
        try { LinkDisplay.Restore(comp, rgb); } catch (Exception ex) { SpikeLog.Write("LINKCOLOR restore " + ex.Message); }
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        int n = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            foreach (var t in FindTagged(comp))
            {
                var fo = DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal);
                if (fo == null) continue;
                SpikeLog.Write($"TRACE bake {comp[..Math.Min(8, comp.Length)]} untag {fo.Handle} ({fo.GetType().Name})");
                fo.removeXData(Protocol.XDataName);
                fo.markChanged(false);
                fo.WriteToDb();
                n++;
            }
            n += CopeSync.BakeAll(comp);
            n += HoleSync.BakeAll(comp);
            n += CutSync.BakeAll(comp);
            n += VertexCutSync.BakeAll(comp);
            n += PolycutSync.BakeAll(comp);
            n += BeamPolycutSync.BakeAll(comp);
            n += ShapeCutSync.BakeAll(comp);
            n += PropsSync.ReleaseAll(comp);
            n += BeamModSync.ReleaseAll(comp);
            n += PlateModSync.ReleaseAll(comp);
            n += ConnModSync.ReleaseAll(comp);
            n += JointSync.ReleaseAll(comp);
            n += JointSync.UntagCuts(comp);
            access.Commit();
        }
        n += CadCurveSync.ForComponent(comp, false);
        n += BlockSync.Definitions(comp, false);
        return new SyncResult { ComponentId = comp, Items = Array.Empty<ItemResult>(), Deleted = n }; // Deleted field reused as "baked count"
    }

#if ASLL_PROBES
    /// <summary>TEST ONLY (enabled by env ASLL_DEBUG=1): erase one tagged object by handle, simulating a user deleting it in AS.</summary>
    public static object DebugErase(string handle)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        int n = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            foreach (var t in FindTagged().Where(t => t.Id.Handle == handle)) { { if (DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal) is { } __d) StudSync.DeleteWithOwnWelds(__d); }; n++; }
            access.Commit();
        }
        return new { erased = n };
    }
#endif

    /// <summary>Counts every readable beam in the model (tagged or not) and how many carry our tag.</summary>
    public static object Stats()
    {
        if (!DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        ObjectId[] ids;
        DatabaseManager.GetModelObjectIds(out ids);
        int beams = 0, tagged = 0, plates = 0, platesTagged = 0;
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            var isTagged = false;
            if (fo != null) { var raw = fo.getXData(Protocol.XDataName); isTagged = raw != null && raw.Length > 0; }
            if (fo is Beam) { beams++; if (isTagged) tagged++; }
            else if (fo is PlateBase) { plates++; if (isTagged) platesTagged++; }
        }
        int allTagged = 0;
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            var raw = fo?.getXData(Protocol.XDataName);
            if (raw != null && raw.Length > 0) allTagged++;
        }
        return new { beams, tagged, plates, platesTagged, allTagged, objects = ids.Length };
    }

    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext BodyNormal =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
    /// <summary>Body bounding box corner of a beam / plate (for placement tests); null for other objects.</summary>
    static double[] Box(FilerObject fo, bool max)
    {
        if (fo is not (Beam or PlateBase)) return null;
        try
        {
            var v = ((AtomicElement)fo).GetModeler(BodyNormal).Vertices.ToArray();
            Func<IEnumerable<double>, double> f = max ? Enumerable.Max : Enumerable.Min;
            return new[] { Math.Round(f(v.Select(q => q.x)), 3), Math.Round(f(v.Select(q => q.y)), 3), Math.Round(f(v.Select(q => q.z)), 3) };
        }
        catch { return null; }
    }
    static double[][] Mids(FinitRectScrewBoltPattern br)
    {
        if (br == null) return null;
        br.GetMidpoints(out Point3d[] m);
        return m.Select(q => new[] { Math.Round(q.x, 3), Math.Round(q.y, 3), Math.Round(q.z, 3) }).ToArray();
    }

    public static object List(string comp)
    {
        if (!DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        return FindTagged(comp).Select(t =>
        {
            var fo = DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal);
            var b = fo as Beam;
            var p = fo as PlateBase;
            var br = fo as FinitRectScrewBoltPattern;
            return new { comp = t.Comp, idx = t.Idx, handle = t.Id.Handle,
                         holes = (fo is Beam || fo is PlateBase) ? (int?)((AtomicElement)fo).NumberOfHoles : null, nx = br?.Nx, ny = br?.Ny, dx = br?.Dx, dy = br?.Dy, diameter = br?.ScrewDiameter,
                         kind = br != null ? "boltrect" : fo is BentBeam ? "bent" : fo is PolyBeam ? "poly" : fo is BeamTapered ? "tapered" : fo is StraightBeam ? "beam" : p != null ? "plate" : fo != null ? fo.GetType().Name : "null",
                         section = b?.ProfName, refAxis = b?.RefAxis.ToString(), mirrored = b?.IsCrossSectionMirrored, angle = b?.Angle, material = (fo as AtomicElement)?.Material, note = (fo as AtomicElement)?.Note, coating = (fo as AtomicElement)?.Coating, denotation = (fo as AtomicElement)?.Denotation, assembly = (fo as AtomicElement)?.Assembly, itemNumber = (fo as AtomicElement)?.ItemNumber, length = b?.SysLength, volume = b?.Volume ?? p?.Volume, thickness = p?.Thickness, area = p?.GetArea(), bmin = Box(fo, false), bmax = Box(fo, true), mids = Mids(br) };
        }).OrderBy(x => x.comp).ThenBy(x => x.idx).ToList();
    }
}

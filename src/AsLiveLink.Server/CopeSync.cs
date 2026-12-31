using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>BeamCope: a BeamNotch2Ortho feature on a beam. The feature carries our XData tag; features are not in
/// GetModelObjectIds, so they are found through each beam's GetFeatures (Phase 2.5 probes).</summary>
public static class CopeSync
{
    record Feat(Beam Owner, FeatureObject F, string Comp, int Idx, string Hash);

    static readonly Type EndT = typeof(BeamNotch).GetProperty("End")!.PropertyType;
    static readonly Type SideT = typeof(BeamNotch).GetProperty("Side")!.PropertyType;
    static readonly Type CornerT = typeof(BeamNotch).GetProperty("CornerType")!.PropertyType;
    static readonly Dictionary<string, string> CornerNames = new() { ["straight"] = "kStraight", ["round"] = "kRound", ["boringHole"] = "kBoringOut" };

    static List<Feat> Find(string comp = null)
    {
        var res = new List<Feat>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
        {
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not Beam b) continue;
            foreach (var fid in b.GetFeatures(false))
            {
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not BeamNotch f) continue;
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
                return fo as Beam ?? throw new Exception($"handle {handle} is a {fo.GetType().Name}; a cope needs a beam");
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

    static void Validate(CopeSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var idx = new HashSet<int>(); var spots = new HashSet<string>();
        foreach (var c in req.Items)
        {
            if (!idx.Add(c.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {c.Index}");
            if (string.IsNullOrWhiteSpace(c.Beam)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: beam handle is empty");
            if (c.End != "start" && c.End != "end") throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: End must be start or end");
            if (c.Side != "upper" && c.Side != "lower") throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: Side must be upper or lower");
            if (!(c.Length > 0) || double.IsInfinity(c.Length)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: Length must be > 0");
            if (!(c.Depth > 0) || double.IsInfinity(c.Depth)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: Depth must be > 0");
            var ct = c.CornerType ?? "straight";
            if (!CornerNames.ContainsKey(ct)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: CornerType must be straight, round or boringHole");
            if (double.IsNaN(c.CornerRadius) || double.IsInfinity(c.CornerRadius) || c.CornerRadius < 0) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: CornerRadius must be finite and >= 0");
            // measured (Phase 2.5): AS silently falls back to a straight corner when round/boringHole has radius 0, and reads radius 0 back for straight
            if (ct != "straight" && !(c.CornerRadius > 0)) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: CornerType {ct} needs CornerRadius > 0 (AS would silently use a straight corner)");
            if (ct == "straight" && c.CornerRadius != 0) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: CornerRadius must be 0 for a straight corner (AS ignores it)");
            if (!spots.Add($"{c.Beam.ToUpperInvariant()}|{c.End}|{c.Side}")) throw new RpcException(ErrorCodes.Rejected, $"item {c.Index}: another item already copes the {c.End} {c.Side} side of beam {c.Beam}");
        }
    }

    public static SyncResult Sync(CopeSyncRequest req)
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
                    var hash = SyncCore.HashOf($"cope|{c.Beam.ToUpperInvariant()}|{c.End}|{c.Side}|{c.Length:R}|{c.Depth:R}|{c.CornerType ?? "straight"}|{c.CornerRadius:R}");
                    if (existing.TryGetValue(c.Index, out var ex))
                    {
                        if (ex.Hash == hash) { r.Status = "unchanged"; r.Handle = ex.F.Handle; results.Add(r); continue; }
                        ex.Owner.DelFeature(ex.F); ex.Owner.WriteToDb();
                        r.Status = "updated";
                    }
                    else r.Status = "created";

                    var beam = FindBeam(c.Beam);
                    if (c.Length >= beam.SysLength) throw new Exception($"Length {c.Length} must be shorter than the beam ({beam.SysLength})");
                    double v0 = beam.Volume;
                    var nt = new BeamNotch2Ortho((dynamic)Enum.Parse(EndT, c.End == "start" ? "kStart" : "kEnd"),
                                                 (dynamic)Enum.Parse(SideT, c.Side == "upper" ? "kUpper" : "kLower"), c.Length, c.Depth);
                    var cornerKey = c.CornerType ?? "straight";
                    if (cornerKey != "straight") nt.SetCorner((dynamic)Enum.Parse(CornerT, CornerNames[cornerKey]), c.CornerRadius);
                    beam.AddFeature(nt);
                    nt.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = req.ComponentId, i = c.Index, h = hash })));
                    nt.markChanged(false);
                    beam.WriteToDb();
                    nt.WriteToDb();

                    // read-back: the feature must carry what we asked for, and material must actually have been removed
                    var rb = Enum.GetName(EndT, nt.End)!;
                    if (rb != (c.End == "start" ? "kStart" : "kEnd")) throw new Exception($"end read-back mismatch: {rb}");
                    if (Enum.GetName(SideT, nt.Side) != (c.Side == "upper" ? "kUpper" : "kLower")) throw new Exception($"side read-back mismatch: {nt.Side}");
                    if (Math.Abs(nt.ReferenceLength - c.Length) > 1e-6) throw new Exception($"length read-back mismatch: {nt.ReferenceLength}");
                    if (Enum.GetName(CornerT, nt.CornerType) != CornerNames[cornerKey]) throw new Exception($"corner type read-back mismatch: {nt.CornerType}");
                    if (Math.Abs(nt.CornerRadius - c.CornerRadius) > 1e-6) throw new Exception($"corner radius read-back mismatch: {nt.CornerRadius}");
                    double removed = v0 - beam.Volume;
                    if (!(removed > 1e-3)) throw new Exception($"cope removed no material (volume change {removed}); depth {c.Depth} may not reach the section");
                    r.Handle = nt.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"COPE item {c.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE copes.sync {SpikeLog.Short(req.ComponentId)} ROLLBACK (DiscardAllChanges)");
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
            var n = (BeamNotch)f.F;
            return new { comp = f.Comp, idx = f.Idx, beam = f.Owner.Handle, handle = f.F.Handle, beamVolume = f.Owner.Volume,
                         end = Enum.GetName(EndT, n.End), side = Enum.GetName(SideT, n.Side), length = n.ReferenceLength, refDepth = n.ReferenceDepth, cornerType = Enum.GetName(CornerT, n.CornerType), cornerRadius = n.CornerRadius };
        }).ToList();
    }
}

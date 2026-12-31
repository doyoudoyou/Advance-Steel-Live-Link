using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Phase 3.4: read / write string properties of EXISTING AS objects (Dynamo: Property.GetObjectProperties,
/// Property.SetObjectProperty, SteelObject.Get/SetUserAttribute). Names: Material, Note, Coating, Denotation, Assembly,
/// ItemNumber, UserAttribute1..10.
/// Ownership: the object itself is never tagged with the Live Link tag (so deleting the component never deletes it).
/// A separate XData entry "ASLL_PROPS" records {component, original values, applied values}:
///  - component deleted -> original values restored, entry removed;
///  - object dropped from the input, or a name dropped -> that original value restored;
///  - Bake -> entry removed, values stay.
/// Objects owned by a Live Link create component are refused (their own `properties` input owns them, and a rebuild would
/// lose the change); an object held by another property component is refused (conflict).</summary>
public static class PropsSync
{
    const string X = "ASLL_PROPS";
    static readonly string[] Uda = Enumerable.Range(1, 10).Select(i => "UserAttribute" + i).ToArray();
    public static string[] Names => SyncEngine.WritableProps.Concat(Uda).ToArray();

    static string Canon(string n) => Names.FirstOrDefault(x => string.Equals(x, n?.Trim(), StringComparison.OrdinalIgnoreCase));
    static int UdaIdx(string canon) => canon.StartsWith("UserAttribute") ? int.Parse(canon[13..]) - 1 : -1;

    static string Get(AtomicElement a, string canon)
    {
        int u = UdaIdx(canon);
        if (u >= 0) return a.GetUserAttribute(u) ?? "";
        return Convert.ToString(typeof(AtomicElement).GetProperty(canon)!.GetValue(a)) ?? "";
    }

    static void Set(AtomicElement a, string canon, string v)
    {
        int u = UdaIdx(canon);
        if (u >= 0) { a.SetUserAttribute(u, v); return; }
        if ((canon == "MainPartPrefix" || canon == "MainPartNumber") && !a.IsMainPart && !string.IsNullOrEmpty(v)) { a.IsMainPart = true; a.WriteToDb(); }
        typeof(AtomicElement).GetProperty(canon)!.SetValue(a, v);
    }

    record Held(string Comp, Dictionary<string, string> Orig, Dictionary<string, string> Applied);

    static Held ReadHeld(FilerObject a)
    {
        byte[] raw = null;
        try { raw = a.getXData(X); } catch { }
        if (raw == null || raw.Length == 0) return null;
        try
        {
            using var j = JsonDocument.Parse(raw);
            var r = j.RootElement;
            Dictionary<string, string> D(string k) => r.GetProperty(k).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
            return new Held(r.GetProperty("c").GetString(), D("o"), D("a"));
        }
        catch { return null; }
    }

    static void WriteHeld(FilerObject a, string comp, Dictionary<string, string> orig, Dictionary<string, string> applied) =>
        a.setXData(X, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, o = orig, a = applied })));

    static bool OwnedByLiveLink(FilerObject fo, out string comp)
    {
        comp = null;
        try
        {
            var raw = fo.getXData(Protocol.XDataName);
            if (raw == null || raw.Length == 0) return false;
            using var j = JsonDocument.Parse(raw);
            comp = j.RootElement.TryGetProperty("c", out var c) ? c.GetString() : "?";
            return true;
        }
        catch { return false; }
    }

    static List<AtomicElement> AllAtomic()
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var res = new List<AtomicElement>();
        foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is AtomicElement a) res.Add(a);
        return res;
    }

    static void Restore(AtomicElement a, Held h)
    {
        foreach (var kv in h.Orig) Set(a, kv.Key, kv.Value);
        a.removeXData(X);
        a.WriteToDb();
    }

    /// <summary>Component deleted: restore original values on every object it holds.</summary>
    public static int RestoreAll(string comp)
    {
        int n = 0;
        foreach (var a in AllAtomic())
            if (ReadHeld(a) is { } h && h.Comp == comp) { Restore(a, h); n++; }
        return n;
    }

    /// <summary>Bake: keep the values, forget the originals.</summary>
    public static int ReleaseAll(string comp)
    {
        int n = 0;
        foreach (var a in AllAtomic())
            if (ReadHeld(a) is { } h && h.Comp == comp) { a.removeXData(X); a.WriteToDb(); n++; }
        return n;
    }

    public static SyncResult Sync(PropsSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        var handles = (req.Handles ?? Array.Empty<string>()).Select(h => h?.Trim() ?? "").ToArray();
        if (handles.Any(string.IsNullOrEmpty)) throw new RpcException(ErrorCodes.Rejected, "steelObject contains an empty handle");
        if (handles.Distinct(StringComparer.OrdinalIgnoreCase).Count() != handles.Length) throw new RpcException(ErrorCodes.Rejected, "steelObject contains the same object twice");
        var props = new Dictionary<string, string>();
        foreach (var kv in req.Properties ?? new Dictionary<string, string>())
        {
            var c = Canon(kv.Key) ?? throw new RpcException(ErrorCodes.Rejected, $"property '{kv.Key}' is not supported (allowed: {string.Join(", ", SyncEngine.WritableProps)}, UserAttribute1..UserAttribute10)");
            if (props.ContainsKey(c)) throw new RpcException(ErrorCodes.Rejected, $"property '{c}' given twice");
            if (kv.Value == null || kv.Value.Any(char.IsControl)) throw new RpcException(ErrorCodes.Rejected, $"value of '{c}' must be text without control characters");
            var bad = SectionCatalog.CheckValue(c, kv.Value);
            if (bad != null) throw new RpcException(ErrorCodes.Rejected, bad);
            props[c] = SectionCatalog.Canonical(c, kv.Value);
        }
        if (props.Count == 0) throw new RpcException(ErrorCodes.Rejected, "properties is empty");

        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>(); int released = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var all = AllAtomic();
            var byH = all.ToDictionary(a => a.Handle, StringComparer.OrdinalIgnoreCase);
            var want = handles.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var a in all)
                if (!want.Contains(a.Handle) && ReadHeld(a) is { } h0 && h0.Comp == req.ComponentId) { Restore(a, h0); released++; }

            for (int i = 0; i < handles.Length; i++)
            {
                var r = new ItemResult { Index = i, Handle = handles[i] };
                try
                {
                    if (!byH.TryGetValue(handles[i], out var a))
                    {
                        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
                        bool exists = ids.Any(x => string.Equals(x.Handle, handles[i], StringComparison.OrdinalIgnoreCase));
                        throw new Exception(exists ? $"{handles[i]} has no properties (not a beam / plate / bolt / weld element)" : $"{handles[i]} is not in the model");
                    }
                    r.Handle = a.Handle;
                    if (OwnedByLiveLink(a, out _)) throw new Exception($"{a.Handle} is owned by a Live Link component: set its properties on that component's `properties` input (a rebuild there would lose this change)");
                    var held = ReadHeld(a);
                    if (held != null && held.Comp != req.ComponentId) throw new Exception($"{a.Handle} is already changed by another Property.SetObjectProperty component");
                    if (held != null && held.Applied.Count == props.Count && held.Applied.All(kv => props.TryGetValue(kv.Key, out var v) && v == kv.Value)
                        && props.All(kv => Get(a, kv.Key) == kv.Value))
                    { r.Status = "unchanged"; results.Add(r); continue; }
                    if (held != null) { foreach (var kv in held.Orig) Set(a, kv.Key, kv.Value); r.Status = "updated"; }
                    else r.Status = "created";
                    var orig = props.Keys.ToDictionary(k => k, k => Get(a, k));
                    foreach (var kv in props) Set(a, kv.Key, kv.Value);
                    a.WriteToDb();
                    foreach (var kv in props)
                    {
                        var got = Get(a, kv.Key);
                        if (got != kv.Value) throw new Exception($"{a.Handle}: {kv.Key} read-back '{got}', expected '{kv.Value}'");
                    }
                    WriteHeld(a, req.ComponentId, orig, props);
                    a.WriteToDb();
                }
                catch (Exception ex) { r.Status = "failed"; r.Error = ex.Message; SpikeLog.Write($"PROPS item {i} failed: {ex.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE props.sync {req.ComponentId[..Math.Min(8, req.ComponentId.Length)]} ROLLBACK (DiscardAllChanges)");
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                released = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = released };
    }

    /// <summary>Current values of every supported name, plus which property component holds the object.</summary>
    public static object Read(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var byH = AllAtomic().ToDictionary(a => a.Handle, StringComparer.OrdinalIgnoreCase);
        return (handles ?? Array.Empty<string>()).Select(h0 =>
        {
            var h = h0?.Trim() ?? "";
            if (!byH.TryGetValue(h, out var a)) return (object)new { handle = h, status = "not in the model or has no properties" };
            var held = ReadHeld(a);
            OwnedByLiveLink(a, out var owner);
            return new
            {
                handle = a.Handle, status = "ok", type = a.GetType().Name,
                values = Names.ToDictionary(n => n, n => Get(a, n)),
                heldBy = held?.Comp, originals = held?.Orig, linkedTo = owner
            };
        }).ToList();
    }
}

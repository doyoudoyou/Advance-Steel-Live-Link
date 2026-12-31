using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Phase 4.4 probe / read: assembly membership of parts (read-only, never writes).
/// AS has no assembly object: an assembly = a main part + parts connected to it in the shop. For each requested part
/// this reports IsMainPart, main-part numbers and GetConnectedObjects for every eAssemblyLocation value.</summary>
public static class AssemblyQuery
{
    static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture); } catch (Exception ex) { return "ERR:" + ex.GetType().Name + ":" + ex.Message; } }

    static object Member(object o)
    {
        var fo = o as FilerObject ?? (o is AsObjectId oid ? DatabaseManager.Open(oid, FilerObject.eOpenMode.kNormal) : null);
        if (fo == null) return new { handle = (o as AsObjectId)?.Handle, type = o?.GetType().Name, isMainPart = (bool?)null };
        return new { handle = fo.Handle, type = fo.GetType().Name, isMainPart = (fo as AtomicElement)?.IsMainPart };
    }

    public static object Read(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (handles == null || handles.Length == 0) throw new RpcException(ErrorCodes.InvalidParams, "handles required");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var getConn = typeof(AtomicElement).GetMethods().First(m => m.Name == "GetConnectedObjects" && m.GetParameters().Length == 2);
        var locType = getConn.GetParameters()[1].ParameterType;
        var levels = Enum.GetValues(locType).Cast<object>().ToArray();
        var parts = new List<object>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
            var byHandle = all.ToDictionary(x => x.Handle, StringComparer.OrdinalIgnoreCase);
            foreach (var h in handles.Select(x => x?.Trim().ToUpperInvariant()).Where(x => !string.IsNullOrEmpty(x)).Distinct())
            {
                if (!byHandle.TryGetValue(h, out var id)) { parts.Add(new { handle = h, error = "not found" }); continue; }
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                if (fo is not AtomicElement ae) { parts.Add(new { handle = h, error = "not a part: " + fo?.GetType().Name }); continue; }
                var byLevel = new Dictionary<string, object>();
                foreach (var lv in levels)
                {
                    try
                    {
                        var args = new object[] { null, lv };
                        getConn.Invoke(ae, args);
                        var members = ((System.Collections.IEnumerable)args[0])?.Cast<object>().Select(Member).ToList();
                        byLevel[lv.ToString()] = members;
                    }
                    catch (Exception ex) { byLevel[lv.ToString()] = "ERR:" + (ex.InnerException ?? ex).Message; }
                }
                var elems = new Dictionary<string, object>();
                foreach (var n in new[] { 0, 1 })
                {
                    try
                    {
                        ae.GetConnectedElements(out var ce, n);
                        elems["add" + n] = ce?.Cast<object>().Select(Member).ToList();
                    }
                    catch (Exception ex) { elems["add" + n] = "ERR:" + ex.Message; }
                }
                parts.Add(new
                {
                    connectedElements = elems,
                    handle = h, type = fo.GetType().Name,
                    isMainPart = Try(() => ae.IsMainPart),
                    mainPartNumber = Try(() => ae.MainPartNumber), mainPartPrefix = Try(() => ae.MainPartPrefix),
                    mainPartPositionNumber = Try(() => ae.GetMainPartPositionNumber()),
                    assembly = Try(() => ae.Assembly),
                    connected = byLevel
                });
            }
        }
        return new { levels = levels.Select(x => $"{x}={Convert.ToInt32(x)}").ToArray(), parts };
    }

    /// <summary>Phase 4.5 Assembly.Deconstruct: group the given parts into assemblies. mode "shop" (default) = kInShop
    /// (shop connections only = the fabricated assembly); "connected" = kOnSite (shop + site connections). Members are
    /// parts only (beams, plates); welds, bolts and connectors are dropped. Read-only.</summary>
    public static object Deconstruct(string[] handles, string mode)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (handles == null || handles.Length == 0) throw new RpcException(ErrorCodes.InvalidParams, "handles required");
        mode = string.IsNullOrWhiteSpace(mode) ? "shop" : mode.Trim().ToLowerInvariant();
        if (mode != "shop" && mode != "connected") throw new RpcException(ErrorCodes.Rejected, "mode must be shop or connected");
        var level = mode == "shop" ? AtomicElement.eAssemblyLocation.kInShop : AtomicElement.eAssemblyLocation.kOnSite;
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var assemblies = new List<(List<string> members, string main, string number)>();
        var inputs = new List<object>();
        static bool IsPart(FilerObject f) => f is Autodesk.AdvanceSteel.Modelling.Beam || f is Autodesk.AdvanceSteel.Modelling.PlateBase;
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
            var byHandle = all.ToDictionary(x => x.Handle, StringComparer.OrdinalIgnoreCase);
            var want = handles.Select(x => (x ?? "").Trim().ToUpperInvariant()).ToArray();
            foreach (var h in want)
                if (h.Length == 0 || !byHandle.ContainsKey(h)) throw new RpcException(ErrorCodes.Rejected, $"handle '{h}' not found");
            foreach (var h in want)
            {
                var fo = DatabaseManager.Open(byHandle[h], FilerObject.eOpenMode.kNormal);
                if (!IsPart(fo)) throw new RpcException(ErrorCodes.Rejected, $"handle '{h}' is not a beam or plate ({fo?.GetType().Name})");
                var idx = assemblies.FindIndex(a => a.members.Contains(h));
                if (idx < 0)
                {
                    var ae = (AtomicElement)fo;
                    ae.GetConnectedObjects(out IEnumerable<AsObjectId> ids, level);
                    var parts = (ids ?? Enumerable.Empty<AsObjectId>()).Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal))
                        .Where(IsPart).Cast<AtomicElement>().ToList();
                    if (!parts.Any(m => m.Handle.Equals(h, StringComparison.OrdinalIgnoreCase))) parts.Insert(0, ae);
                    var main = parts.FirstOrDefault(m => m.IsMainPart);
                    string number = "";
                    if (main != null) { try { number = main.GetMainPartPositionNumber() ?? ""; } catch { } }
                    var members = parts.Select(m => m.Handle.ToUpperInvariant()).Distinct().ToList();
                    if (main != null) { var mh = main.Handle.ToUpperInvariant(); members.Remove(mh); members.Insert(0, mh); }
                    assemblies.Add((members, main?.Handle, number == "Not defined" ? "" : number));
                    idx = assemblies.Count - 1;
                }
                inputs.Add(new { handle = h, assembly = idx });
            }
        }
        return new { mode, assemblies = assemblies.Select(a => new { mainPart = a.main, assemblyNumber = a.number, members = a.members }).ToList(), inputs };
    }

    /// <summary>Phase 4.7 Assembly.SetMainPart: make each given part the main part of its shop assembly. Validates the whole
    /// batch first (handles exist, are beams / plates, no two in the same shop assembly). AS clears the old main part
    /// itself (4.6 probe). Read-back: the part is main and it is the only main in its assembly; otherwise everything is
    /// rolled back. Setting is one-way: IsMainPart = false has no effect in AS 2027, so nothing is ever "unset".</summary>
    public static object SetMain(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (handles == null || handles.Length == 0) throw new RpcException(ErrorCodes.InvalidParams, "handles required");
        static bool IsPart(FilerObject f) => f is Autodesk.AdvanceSteel.Modelling.Beam || f is Autodesk.AdvanceSteel.Modelling.PlateBase;
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var shop = AtomicElement.eAssemblyLocation.kInShop;
        List<AtomicElement> Members(AtomicElement ae)
        {
            ae.GetConnectedObjects(out IEnumerable<AsObjectId> ids, shop);
            var l = (ids ?? Enumerable.Empty<AsObjectId>()).Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)).Where(IsPart).Cast<AtomicElement>().ToList();
            if (!l.Any(m => m.Handle == ae.Handle)) l.Add(ae);
            return l;
        }
        var results = new List<object>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
            var byHandle = all.ToDictionary(x => x.Handle, StringComparer.OrdinalIgnoreCase);
            var want = handles.Select(x => (x ?? "").Trim().ToUpperInvariant()).ToArray();
            if (want.Distinct().Count() != want.Length) throw new RpcException(ErrorCodes.Rejected, "duplicate handles");
            var parts = new List<AtomicElement>();
            foreach (var h in want)
            {
                if (h.Length == 0 || !byHandle.TryGetValue(h, out var id)) throw new RpcException(ErrorCodes.Rejected, $"handle '{h}' not found");
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                if (!IsPart(fo)) throw new RpcException(ErrorCodes.Rejected, $"handle '{h}' is not a beam or plate ({fo?.GetType().Name})");
                parts.Add((AtomicElement)fo);
            }
            var groups = parts.Select(p => Members(p).Select(m => m.Handle.ToUpperInvariant()).ToHashSet()).ToList();
            for (int i = 0; i < parts.Count; i++)
                for (int j = i + 1; j < parts.Count; j++)
                    if (groups[i].Contains(parts[j].Handle.ToUpperInvariant()))
                        throw new RpcException(ErrorCodes.Rejected, $"'{want[i]}' and '{want[j]}' are in the same assembly; an assembly has one main part");
            string error = null;
            foreach (var ae in parts)
            {
                var before = Members(ae).FirstOrDefault(m => m.IsMainPart)?.Handle;
                if (ae.IsMainPart) { results.Add(new { handle = ae.Handle, status = "unchanged", previousMain = before }); continue; }
                ae.IsMainPart = true;
                var oid = ae.WriteToDb();
                if (oid == null || oid.IsNull()) { error = $"{ae.Handle}: WriteToDb returned null ObjectId"; break; }
                var mains = Members(ae).Where(m => m.IsMainPart).Select(m => m.Handle).ToList();
                if (!ae.IsMainPart || mains.Count != 1 || mains[0] != ae.Handle) { error = $"{ae.Handle}: read-back mismatch (mains in assembly: {string.Join(",", mains)})"; break; }
                results.Add(new { handle = ae.Handle, status = "set", previousMain = before });
            }
            if (error != null) { access.DiscardAllChanges(); throw new RpcException(ErrorCodes.Rejected, error + "; nothing was changed"); }
            access.Commit();
        }
        return new { items = results };
    }
}

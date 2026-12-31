#if ASLL_PROBES // Debug configuration only
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>TEST ONLY (ASLL_DEBUG=1). Phase 4.6 probe: write IsMainPart on one part, read back every part's
/// IsMainPart and the shop assembly (kInShop) of the given parts.</summary>
public static class AssemblyProbe
{
    public static object SetMain(string handle, bool value, string[] watch)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var log = new List<string>();
        using (doc.LockDocument())
        {
            using (var access = new DocumentAccess())
            {
                DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
                var byHandle = all.ToDictionary(x => x.Handle, StringComparer.OrdinalIgnoreCase);
                if (!byHandle.TryGetValue(handle, out var id)) throw new RpcException(ErrorCodes.Rejected, "not found " + handle);
                var ae = (AtomicElement)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                log.Add($"before IsMainPart={ae.IsMainPart}");
                try { ae.IsMainPart = value; log.Add("set ok"); } catch (Exception ex) { log.Add("set ERR " + ex.Message); }
                var oid = ae.WriteToDb(); log.Add($"WriteToDb null={oid == null || oid.IsNull()}");
                log.Add($"after IsMainPart={ae.IsMainPart}");
                access.Commit();
            }
        }
        var state = new List<object>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
            var byHandle = all.ToDictionary(x => x.Handle, StringComparer.OrdinalIgnoreCase);
            foreach (var h in watch)
            {
                var ae = DatabaseManager.Open(byHandle[h], FilerObject.eOpenMode.kNormal) as AtomicElement;
                ae!.GetConnectedObjects(out IEnumerable<AsObjectId> ids, AtomicElement.eAssemblyLocation.kInShop);
                var mains = (ids ?? Enumerable.Empty<AsObjectId>()).Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal) as AtomicElement)
                    .Where(m => m != null && m.IsMainPart).Select(m => m.Handle).ToList();
                state.Add(new { handle = h, isMainPart = ae.IsMainPart, shopMains = mains });
            }
        }
        return new { log, state };
    }
}
#endif

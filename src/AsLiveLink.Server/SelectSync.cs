using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsLiveLink.Contracts;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Select AS objects by handle. AS model objects cannot be put in an implied selection (eInvalidInput, Phase 3.1);
/// the selectable CAD entity is the object's display representation (DatabaseManager.GetReprId, class AstBeamRepr).</summary>
public static class SelectSync
{
    public static object Select(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (handles == null) throw new RpcException(ErrorCodes.InvalidParams, "handles required");
        var wanted = handles.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim().ToUpperInvariant()).Distinct().ToArray();
        var doc = Application.DocumentManager.MdiActiveDocument;
        var cadIds = new List<ObjectId>(); var missing = new List<string>(); var noRepr = new List<string>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
            var byHandle = new Dictionary<string, AsObjectId>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in all) byHandle[id.Handle] = id;
            foreach (var h in wanted)
            {
                if (!byHandle.TryGetValue(h, out var aid)) { missing.Add(h); continue; }
                var fo = DatabaseManager.Open(aid, FilerObject.eOpenMode.kNormal);
                var rid = fo == null ? null : DatabaseManager.GetReprId(fo);
                if (rid == null || rid.IsNull() || !long.TryParse(rid.Handle, System.Globalization.NumberStyles.HexNumber, null, out var rn)
                    || !doc.Database.TryGetObjectId(new Handle(rn), out var cad) || cad.IsNull || cad.IsErased) { noRepr.Add(h); continue; }
                cadIds.Add(cad);
            }
            doc.Editor.SetImpliedSelection(cadIds.ToArray());
            var back = doc.Editor.SelectImplied();
            int n = back.Status == PromptStatus.OK ? back.Value.Count : 0;
            return new { requested = wanted.Length, selectedCount = n, missing, noRepr };
        }
    }
}

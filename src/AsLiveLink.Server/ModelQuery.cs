using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsLiveLink.Contracts;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Phase 3.2: bring existing AS objects into Grasshopper (read only; nothing is created or tagged).
/// Dynamo equivalents: SelectAdvanceSteelObjects (user selection), GetSteelObjectsByType, SelectionFilter.FilterSelectionByType.
/// Selection: AS model objects are not CAD entities; the selectable entity is the display representation (GetReprId,
/// Phase 3.1), so the AutoCAD pick-first set is mapped back to model objects through a repr-handle -> object map.</summary>
public static class ModelQuery
{
    /// <summary>Type name exposed to GH: the .NET class name (StraightBeam, BentBeam, PolyBeam, Plate, AnchorPattern, ...).</summary>
    static string TypeOf(FilerObject fo) => fo.GetType().Name;

    static object Info(FilerObject fo)
    {
        string comp = null;
        try
        {
            var raw = fo.getXData(Protocol.XDataName);
            if (raw != null && raw.Length > 0) { using var j = JsonDocument.Parse(raw); comp = j.RootElement.TryGetProperty("c", out var c) && !SyncEngine.IsCopy(fo, j.RootElement) ? c.GetString() : null; }   // a copy made in AS is not linked
        }
        catch { }
        double? vol = null; int? holes = null;
        try { if (fo is Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement ae) vol = Math.Round(ae.Volume, 3); } catch { }
        try { if (fo is Autodesk.AdvanceSteel.Modelling.Beam bm) holes = bm.NumberOfHoles; else if (fo is Autodesk.AdvanceSteel.Modelling.Plate pl) holes = pl.NumberOfHoles; } catch { }
        return new { handle = fo.Handle, type = TypeOf(fo), linkedTo = comp, volume = vol, holes };
    }

    static IEnumerable<FilerObject> All()
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        foreach (var id in ids)
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is { } fo) yield return fo;
    }

    /// <summary>Objects whose type is in types (case-insensitive class names); all model objects when types is empty.</summary>
    public static object ByType(string[] types)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        var want = (types ?? Array.Empty<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var access = new DocumentAccess(null, true);
        var all = All().ToList();
        var known = all.Select(TypeOf).Distinct().OrderBy(x => x).ToArray();
        var res = all.Where(fo => want.Count == 0 || want.Contains(TypeOf(fo))).OrderBy(fo => Convert.ToInt64(fo.Handle, 16)).Select(Info).ToList();
        return new { objects = res, typesInModel = known, unknownTypes = want.Where(t => !known.Contains(t, StringComparer.OrdinalIgnoreCase)).ToArray() };
    }

    /// <summary>Look up handles: existing ones with their type, missing ones listed separately.</summary>
    public static object ByHandle(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var byH = All().ToDictionary(fo => fo.Handle, StringComparer.OrdinalIgnoreCase);
        var found = new List<object>(); var missing = new List<string>();
        foreach (var h in (handles ?? Array.Empty<string>()).Select(x => x?.Trim()))
        {
            if (!string.IsNullOrEmpty(h) && byH.TryGetValue(h, out var fo)) found.Add(Info(fo)); else missing.Add(h);
        }
        // 2026-11-22: AutoCAD entities written by Curve.ToAS (or any CAD entity) are found too, so BakeToAS can release them
        if (missing.Count > 0)
        {
            var cad = CadCurveSync.Owners(missing);
            foreach (dynamic o in cad) missing.RemoveAll(x => string.Equals(x, (string)o.handle, StringComparison.OrdinalIgnoreCase));
            found.AddRange(cad);
        }
        return new { objects = found, missing };
    }

    /// <summary>The current AutoCAD pick-first selection in AS, mapped to AS model objects (non-model entities are ignored).</summary>
    public static object CurrentSelection()
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        var doc = Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            var sel = doc.Editor.SelectImplied();
            var cad = sel.Status == PromptStatus.OK ? sel.Value.GetObjectIds() : Array.Empty<Autodesk.AutoCAD.DatabaseServices.ObjectId>();
            var byRepr = new Dictionary<string, FilerObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var fo in All())
            {
                var rid = DatabaseManager.GetReprId(fo);
                if (rid != null && !rid.IsNull()) byRepr[rid.Handle] = fo;
            }
            var res = new List<object>(); int other = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in cad)
            {
                var h = id.Handle.Value.ToString("X");
                if (byRepr.TryGetValue(h, out var fo)) { if (seen.Add(fo.Handle)) res.Add(Info(fo)); }
                else other++;
            }
            return new { objects = res, nonModelEntities = other, pickedEntities = cad.Length };
        }
    }
}

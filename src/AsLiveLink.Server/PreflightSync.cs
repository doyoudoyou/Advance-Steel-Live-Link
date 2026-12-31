using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;
using AsCamera = Autodesk.AdvanceSteel.ConstructionHelper.Camera;

namespace AsLiveLink.Server;

/// <summary>Drawing Link D2: read-only check before running a drawing process. Lists what would make a process skip
/// objects silently (D0b / D1.0 probes): parts without a single part / main part number, parts without a Model Role,
/// cameras without a drawing style; plus the existing drawing files (re-running a process makes new files, D1).
/// IsNumberingUpToDate is NOT used: it returned 1 while parts were "Not defined" (D0b).</summary>
public static class PreflightSync
{
    public static object Run(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var want = handles?.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var parts = new List<object>(); var cams = new List<object>(); var missing = new List<string>();
        int nParts = 0, noSp = 0, noMp = 0, noRole = 0, camNoStyle = 0;
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids)
            {
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                if (fo == null) continue;
                if (want != null && want.Count > 0 && !want.Contains(fo.Handle)) continue;
                seen.Add(fo.Handle);
                if (fo is AsCamera c)
                {
                    bool styled = c.DetailStyle >= 0 && c.DetailStyleLocation >= 0;
                    if (!styled) camNoStyle++;
                    cams.Add(new { handle = c.Handle, type = c.CameraType, description = c.Description, styled });
                    continue;
                }
                if (fo is not (Beam or PlateBase)) continue; // parts that get drawings; bolts / welds are not numbered parts
                var a = (AtomicElement)fo; nParts++;
                string sp = "", mp = "", role = ""; bool isMain = false;
                try { isMain = a.IsMainPart; } catch { }
                try { sp = a.GetSinglePartPositionNumber() ?? ""; } catch { }
                try { mp = a.GetMainPartPositionNumber() ?? ""; } catch { }
                try { role = a.Role ?? ""; } catch { }
                string und = Autodesk.AdvanceSteel.Services.EqualParts.UndefinedNumber;
                bool spOk = sp.Length > 0 && sp != und, mpOk = mp.Length > 0 && mp != und, roleOk = role.Length > 0 && role != "-";
                if (!spOk) noSp++; if (!mpOk) noMp++; if (!roleOk) noRole++;
                parts.Add(new { handle = a.Handle, type = fo.GetType().Name, role, singlePart = sp, mainPart = mp, singlePartNumbered = spOk, mainPartNumbered = mpOk, hasRole = roleOk, isMainPart = isMain });
            }
            if (want != null) missing.AddRange(want.Where(h => !seen.Contains(h)));
        }
        string dir = Path.Combine(Path.GetDirectoryName(doc.Name) ?? "", Path.GetFileNameWithoutExtension(doc.Name) ?? "", "Details");
        var drawings = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.dwg").Select(Path.GetFileName).OrderBy(x => x).ToArray() : Array.Empty<string>();
        int numberingUpToDate = -1;
        try { numberingUpToDate = Autodesk.AdvanceSteel.Services.KernelServices.IsNumberingUpToDate(); } catch { }
        bool saved = false;
        try { saved = Autodesk.AdvanceSteel.Services.KernelServices.ModelWasSaved() != 0; } catch { }
        var issues = new List<string>();
        if (!saved) issues.Add("model has never been saved (drawings are written next to the saved model)");
        if (noSp > 0) issues.Add($"{noSp} part(s) without a single part number (part processes skip them)");
        if (noMp > 0) issues.Add($"{noMp} part(s) without a main part number (assembly processes skip them)");
        if (noRole > 0) issues.Add($"{noRole} part(s) without a Model Role (style maps that use the role cannot pick a style)");
        if (camNoStyle > 0) issues.Add($"{camNoStyle} camera(s) without a drawing style (camera processes skip them)");
        if (missing.Count > 0) issues.Add($"not in the model: {string.Join(", ", missing)}");
        if (numberingUpToDate == 0) issues.Add("numbering is not up to date");
        return new { parts, cameras = cams, drawings, detailsFolder = dir, saved, numberingUpToDate, issues };
    }
}

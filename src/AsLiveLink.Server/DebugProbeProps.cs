#if ASLL_PROBES
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;

namespace AsLiveLink.Server;

public static partial class DebugProbe
{
    static Autodesk.AutoCAD.DatabaseServices.ObjectId CadIdOf(FilerObject fo, Autodesk.AutoCAD.DatabaseServices.Database db)
    {
        var rid = DatabaseManager.GetReprId(fo);
        if (rid == null || rid.IsNull() || !long.TryParse(rid.Handle, System.Globalization.NumberStyles.HexNumber, null, out var rn)) return Autodesk.AutoCAD.DatabaseServices.ObjectId.Null;
        return db.TryGetObjectId(new Autodesk.AutoCAD.DatabaseServices.Handle(rn), out var id) ? id : Autodesk.AutoCAD.DatabaseServices.ObjectId.Null;
    }

    /// <summary>mode: mark | unmark | highlight | unhighlight | transient | cleartransient</summary>
    static readonly List<Autodesk.AutoCAD.DatabaseServices.Entity> transients = new();
    public static object Show(string[] handles, string mode)
    {
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var log = new List<string>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
            var pairs = ids.Select(i => (id: i, fo: DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal))).Where(x => x.fo != null && handles.Contains(x.fo.Handle, StringComparer.OrdinalIgnoreCase)).ToList();
            var fos = pairs.Select(x => x.fo).ToList();
            log.Add($"found {fos.Count}");
            if (mode == "mark") { Autodesk.AdvanceSteel.Utils.Utils.MarkSelection(pairs.Select(x => x.id)); log.Add($"marked count {Autodesk.AdvanceSteel.Utils.Utils.markedObjectsCount()}"); }
            else if (mode == "unmark") { Autodesk.AdvanceSteel.Utils.Utils.UnmarkAll(); log.Add($"marked count {Autodesk.AdvanceSteel.Utils.Utils.markedObjectsCount()}"); }
            else
            {
                using var tr = db.TransactionManager.StartTransaction();
                foreach (var f in fos)
                {
                    var cid = CadIdOf(f, db);
                    if (cid.IsNull) { log.Add($"{f.Handle}: no repr"); continue; }
                    var en = (Autodesk.AutoCAD.DatabaseServices.Entity)tr.GetObject(cid, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                    log.Add($"{f.Handle}: repr {en.GetType().Name} color {en.Color} ci {en.ColorIndex}");
                    if (mode == "highlight") en.Highlight();
                    else if (mode == "unhighlight") en.Unhighlight();
                    else if (mode.StartsWith("transient"))
                    {
                        var cl = (Autodesk.AutoCAD.DatabaseServices.Entity)en.Clone();
                        cl.ColorIndex = 30;
                        var dm = mode == "transientmain" ? Autodesk.AutoCAD.GraphicsInterface.TransientDrawingMode.Main
                            : mode == "transientshort" ? Autodesk.AutoCAD.GraphicsInterface.TransientDrawingMode.DirectShortTerm
                            : mode == "transienttop" ? Autodesk.AutoCAD.GraphicsInterface.TransientDrawingMode.DirectTopmost
                            : Autodesk.AutoCAD.GraphicsInterface.TransientDrawingMode.Highlight;
                        bool ok = Autodesk.AutoCAD.GraphicsInterface.TransientManager.CurrentTransientManager.AddTransient(cl, dm, 128, new Autodesk.AutoCAD.Geometry.IntegerCollection());
                        transients.Add(cl); log.Add($"transient clone {cl.GetType().Name} added {ok}");
                    }
                    else if (mode == "color")
                    {
                        en.UpgradeOpen(); en.ColorIndex = 30; log.Add($"{f.Handle}: color now {en.ColorIndex}");
                    }
                    else if (mode == "uncolor")
                    {
                        en.UpgradeOpen(); en.ColorIndex = 256; log.Add($"{f.Handle}: color now {en.ColorIndex}");
                    }
                    else if (mode == "geomext") { try { log.Add($"extents {en.GeometricExtents.MinPoint} {en.GeometricExtents.MaxPoint}"); } catch (Exception ex) { log.Add("ext " + ex.Message); } }
                }
                if (mode == "cleartransient" || mode.StartsWith("transient") && false) { foreach (var t in transients) Autodesk.AutoCAD.GraphicsInterface.TransientManager.CurrentTransientManager.EraseTransient(t, new Autodesk.AutoCAD.Geometry.IntegerCollection()); transients.Clear(); }
                tr.Commit();
            }
            access.Commit();
        }
        doc.Editor.UpdateScreen();
        return log;
    }

    /// <summary>2026-11-22 colour probe: how many objects AS reports as marked (Utils.getMarkedObjects).</summary>
    public static object Marked()
    {
        using var access = new DocumentAccess(null, true);
        var l = Autodesk.AdvanceSteel.Utils.Utils.getMarkedObjects()?.Select(x => x.Handle).ToList() ?? new List<string>();
        return new { count = Autodesk.AdvanceSteel.Utils.Utils.markedObjectsCount(), handles = l };
    }

    /// <summary>2026-11-22: why MainPartPrefix / MainPartNumber read back empty on a lone beam.</summary>
    public static object MainPrefix(string handle)
    {
        var log = new List<string>();
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
            var a = ids.Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)).OfType<AtomicElement>().First(x => x.Handle.Equals(handle, StringComparison.OrdinalIgnoreCase));
            log.Add($"IsMainPart={a.IsMainPart} MPP='{a.MainPartPrefix}' MPN='{a.MainPartNumber}' SPP='{a.SinglePartPrefix}'");
            a.MainPartPrefix = "B"; a.MainPartNumber = "7"; a.WriteToDb();
            log.Add($"after set: MPP='{a.MainPartPrefix}' MPN='{a.MainPartNumber}'");
            try { a.IsMainPart = true; a.WriteToDb(); log.Add($"IsMainPart:=true -> {a.IsMainPart}"); } catch (Exception ex) { log.Add("IsMainPart set: " + ex.Message); }
            a.MainPartPrefix = "B"; a.MainPartNumber = "7"; a.WriteToDb();
            log.Add($"after set 2: MPP='{a.MainPartPrefix}' MPN='{a.MainPartNumber}' prelim='{a.PreliminaryPartPrefix}'/'{a.PreliminaryPartNumber}'");
            access.Commit();
        }
        return log;
    }
}
#endif

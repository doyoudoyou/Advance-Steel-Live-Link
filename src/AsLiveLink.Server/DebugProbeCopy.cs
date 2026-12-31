#if ASLL_PROBES
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.Modelling;
using Acad = Autodesk.AutoCAD.DatabaseServices;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>2026-11-23 probe for "copy AS objects to insertion points": can AutoCAD DeepCloneObjects copy AS objects
/// (beam with a feature, bolt pattern) as real AS parts, and does TransformBy on the clones move them correctly?</summary>
public static partial class DebugProbe
{
    public static object CopyProbe(string[] handles, double dx, double dy, double dz, bool rotate)
    {
        var log = new List<string>();
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        string Desc(FilerObject fo)
        {
            var s = $"{fo.Handle} {fo.GetType().Name}";
            if (fo is Beam b) s += $" start {b.GetPointAtStart()} end {b.GetPointAtEnd()} feat {b.GetFeatures(true)?.Count()} holes {b.NumberOfHoles} vol {b.Volume:F0}";
            if (fo is Plate p) s += $" holes {p.NumberOfHoles} vol {p.Volume:F0}";
            if (fo is BoltPattern bp) { bp.GetMidpoints(out var m); s += $" bolts {m?.Length} first {(m?.Length > 0 ? m[0].ToString() : "")} conn {Con(bp)}"; }
            return s;
        }
        string Con(AtomicElement e)
        {
            var hs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AtomicElement.eAssemblyLocation loc in Enum.GetValues(typeof(AtomicElement.eAssemblyLocation)))
            { IEnumerable<AsObjectId> con = null; try { e.GetConnectedObjects(out con, loc); } catch { } if (con != null) foreach (var c in con) hs.Add(c.Handle); }
            hs.Remove(e.Handle); return string.Join(",", hs);
        }
        int CountModel() { DatabaseManager.GetModelObjectIds(out AsObjectId[] ids); return ids.Length; }
        // AS handle -> display entity handle (CAD)
        var cad = new Acad.ObjectIdCollection();
        using (doc.LockDocument())
        {
            using (var access = new DocumentAccess(null, true))
            {
                log.Add("model objects before: " + CountModel());
                DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
                foreach (var i in ids)
                {
                    if (!handles.Contains(i.Handle, StringComparer.OrdinalIgnoreCase)) continue;
                    var fo = DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal);
                    log.Add("src " + Desc(fo));
                    var rid = DatabaseManager.GetReprId(fo);
                    if (long.TryParse(rid.Handle, System.Globalization.NumberStyles.HexNumber, null, out var v) && db.TryGetObjectId(new Acad.Handle(v), out var oid)) { cad.Add(oid); log.Add($"  repr {rid.Handle}"); }
                }
            }
            var map = new Acad.IdMapping();
            try
            {
                db.DeepCloneObjects(cad, Acad.SymbolUtilityServices.GetBlockModelSpaceId(db), map, false);
                log.Add("DeepCloneObjects ok");
            }
            catch (Exception ex) { log.Add("DeepCloneObjects threw " + ex.Message); return log; }
            var clones = new List<string>();
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var m = rotate
                    ? Autodesk.AutoCAD.Geometry.Matrix3d.Displacement(new Autodesk.AutoCAD.Geometry.Vector3d(dx, dy, dz)) * Autodesk.AutoCAD.Geometry.Matrix3d.Rotation(Math.PI / 2, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis, Autodesk.AutoCAD.Geometry.Point3d.Origin)
                    : Autodesk.AutoCAD.Geometry.Matrix3d.Displacement(new Autodesk.AutoCAD.Geometry.Vector3d(dx, dy, dz));
                foreach (Acad.IdPair pr in map)
                {
                    if (!pr.IsCloned || !pr.IsPrimary) continue;
                    var o = tr.GetObject(pr.Value, Acad.OpenMode.ForWrite);
                    log.Add($"clone {pr.Key.Handle} -> {pr.Value.Handle} {o.GetType().Name}");
                    if (o is Acad.Entity e) { try { e.TransformBy(m); log.Add("  TransformBy ok"); } catch (Exception ex) { log.Add("  TransformBy threw " + ex.Message); } }
                    clones.Add(pr.Value.Handle.ToString());
                }
                tr.Commit();
            }
            using (var access = new DocumentAccess(null, true))
            {
                log.Add("model objects after: " + CountModel());
                DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
                foreach (var i in ids)
                {
                    var fo = DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal);
                    if (fo == null) continue;
                    var rid = DatabaseManager.GetReprId(fo);
                    if (rid != null && clones.Contains(rid.Handle, StringComparer.OrdinalIgnoreCase)) log.Add("new AS " + Desc(fo) + " (repr " + rid.Handle + ") xdata " + (fo.getXData(AsLiveLink.Contracts.Protocol.XDataName)?.Length ?? 0));
                }
            }
        }
        return log;
    }
}
#endif

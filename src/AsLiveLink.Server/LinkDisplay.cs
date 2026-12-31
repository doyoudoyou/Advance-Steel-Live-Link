using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsLiveLink.Contracts;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>2026-11-22 (user: objects not baked yet in a different colour, like Rhino; selecting a component on the
/// canvas highlights its objects in AS). Measured: Utils.MarkSelection showed nothing; a transient overlay flickered;
/// the colour of the AS display entity (GetReprId, an ImpEntity) holds through REGEN and later syncs; Entity.Highlight()
/// shows the blue selection glow without changing the AutoCAD selection.
/// Linked objects get colour <see cref="Aci"/> after every sync; Bake sets them back to ByLayer.</summary>
public static class LinkDisplay
{
    /// <summary>AutoCAD colour index for linked objects; 0 = off (objects keep ByLayer).</summary>
    public static int Aci = 30;

    static ObjectId CadId(Database db, string handle)
    {
        if (!long.TryParse(handle?.Trim(), System.Globalization.NumberStyles.HexNumber, null, out var v)) return ObjectId.Null;
        return db.TryGetObjectId(new Handle(v), out var id) && !id.IsNull && !id.IsErased ? id : ObjectId.Null;
    }

    /// <summary>AS model object handle -> its display entity; any other handle -> that CAD entity.</summary>
    static List<ObjectId> Entities(Database db, IEnumerable<string> handles)
    {
        var want = new HashSet<string>(handles.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()), StringComparer.OrdinalIgnoreCase);
        var res = new List<ObjectId>();
        if (want.Count == 0) return res;
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
            foreach (var aid in ids)
            {
                if (!want.Contains(aid.Handle)) continue;
                var fo = DatabaseManager.Open(aid, FilerObject.eOpenMode.kNormal);
                var rid = fo == null ? null : DatabaseManager.GetReprId(fo);
                if (rid != null && !rid.IsNull()) { var c = CadId(db, rid.Handle); if (!c.IsNull) res.Add(c); }
                want.Remove(aid.Handle);
            }
        }
        foreach (var h in want) { var c = CadId(db, h); if (!c.IsNull) res.Add(c); }
        return res;
    }

    static int SetColor(Database db, IEnumerable<ObjectId> ids, Autodesk.AutoCAD.Colors.Color c)
    {
        int n = 0;
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var id in ids)
            if (tr.GetObject(id, OpenMode.ForRead) is Entity e && !e.Color.Equals(c)) { e.UpgradeOpen(); e.Color = c; n++; }
        tr.Commit();
        return n;
    }

    static int SetColor(Database db, IEnumerable<ObjectId> ids, int aci)
    {
        int n = 0;
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var id in ids)
            if (tr.GetObject(id, OpenMode.ForRead) is Entity e && e.ColorIndex != aci) { e.UpgradeOpen(); e.ColorIndex = aci; n++; }
        tr.Commit();
        return n;
    }

    static IEnumerable<string> LinkedHandles(string comp)
    {
        using var access = new DocumentAccess(null, true);
        return SyncEngine.FindTagged(comp).Select(t => t.Id.Handle).ToList();
    }

    /// <summary>After a sync: colour every linked object of the component (AS objects + Curve.ToAS entities), and keep a
    /// component whose Grasshopper preview is off hidden (rebuilt objects come back visible otherwise).</summary>
    public static int Apply(string comp)
    {
        if (string.IsNullOrEmpty(comp)) return 0;
        bool hide; lock (hidden) hide = hidden.Contains(comp);
        if (Aci <= 0 && !hide) return 0;
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        using (doc.LockDocument())
        {
            var ids = Entities(db, LinkedHandles(comp).Concat(CadCurveSync.HandlesOf(comp)));
            int n = Aci > 0 ? SetColor(db, ids, Aci) : 0;
            if (hide) SetVisible(db, ids, false);
            return n;
        }
    }

    // ---- 2026-11-27 (user: turning a component's preview off hides its objects in AS too) ----
    static readonly HashSet<string> hidden = new(StringComparer.OrdinalIgnoreCase);

    static int SetVisible(Database db, IEnumerable<ObjectId> ids, bool visible)
    {
        int n = 0;
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var id in ids)
            if (tr.GetObject(id, OpenMode.ForRead) is Entity e && e.Visible != visible) { e.UpgradeOpen(); e.Visible = visible; n++; }
        tr.Commit();
        return n;
    }

    /// <summary>component.visibility: show / hide every linked object of a component (the same set the link colour uses).</summary>
    public static object Visibility(string comp, bool visible)
    {
        if (string.IsNullOrWhiteSpace(comp)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        lock (hidden) { if (visible) hidden.Remove(comp); else hidden.Add(comp); }
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database; int n;
        using (doc.LockDocument())
            n = SetVisible(db, Entities(db, LinkedHandles(comp).Concat(CadCurveSync.HandlesOf(comp))), visible);
        doc.Editor.UpdateScreen();
        return new { visible, changed = n };
    }

    /// <summary>Visibility of each handle's display entity (tests): true / false, null when not found.</summary>
    public static object VisibleOf(string[] handles)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var res = new Dictionary<string, bool?>();
        using (doc.LockDocument())
            foreach (var h in handles ?? Array.Empty<string>())
            {
                var ids = Entities(db, new[] { h });
                using var tr = db.TransactionManager.StartTransaction();
                res[h] = ids.Count == 0 ? null : ((Entity)tr.GetObject(ids[0], OpenMode.ForRead)).Visible;
                tr.Commit();
            }
        return res;
    }

    /// <summary>Before Bake removes the tags: back to ByLayer, or (2026-11-25, bakeColor input) to the given true colour.</summary>
    public static int Restore(string comp, int[] rgb = null)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        using (doc.LockDocument())
        {
            var hs = LinkedHandles(comp).Concat(CadCurveSync.HandlesOf(comp));
            var ids = Entities(db, hs);
            // baked objects are no longer controlled by the component: always visible again
            lock (hidden) hidden.Remove(comp);
            SetVisible(db, ids, true);
            return rgb == null ? SetColor(db, ids, 256)
                : SetColor(db, ids, Autodesk.AutoCAD.Colors.Color.FromRgb((byte)rgb[0], (byte)rgb[1], (byte)rgb[2]));
        }
    }

    /// <summary>Colour of each handle's display entity as text: "bylayer", "aci:N" or "rgb:r,g,b" (tests).</summary>
    public static object ColorsFull(string[] handles)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var res = new Dictionary<string, string>();
        using (doc.LockDocument())
        {
            foreach (var h in handles ?? Array.Empty<string>())
            {
                var ids = Entities(db, new[] { h });
                using var tr = db.TransactionManager.StartTransaction();
                if (ids.Count == 0) res[h] = "missing";
                else
                {
                    var c = ((Entity)tr.GetObject(ids[0], OpenMode.ForRead)).Color;
                    res[h] = c.IsByLayer ? "bylayer" : c.IsByAci ? "aci:" + c.ColorIndex : $"rgb:{c.Red},{c.Green},{c.Blue}";
                }
                tr.Commit();
            }
        }
        return res;
    }

    /// <summary>linkcolor.set: change the colour (0 = off) and repaint every linked object in the model.</summary>
    public static object SetAci(int aci)
    {
        if (aci < 0 || aci > 255) throw new RpcException(ErrorCodes.InvalidParams, "color must be 0 (off) or an AutoCAD colour index 1..255");
        Aci = aci;
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database; int n;
        using (doc.LockDocument())
        {
            var hs = LinkedHandles(null).Concat(CadCurveSync.HandlesOf(null));
            n = SetColor(db, Entities(db, hs), aci == 0 ? 256 : aci);
        }
        doc.Editor.UpdateScreen();
        return new { color = Aci, changed = n };
    }

    static readonly List<ObjectId> lit = new();

    /// <summary>highlight.set: highlight exactly these objects (AS or CAD handles); the previous set is cleared.</summary>
    public static object Highlight(string[] handles)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database; int n = 0;
        using (doc.LockDocument())
        {
            var now = Entities(db, handles ?? Array.Empty<string>());
            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (var id in lit.Where(x => !x.IsErased && !now.Contains(x)))
                    try { if (tr.GetObject(id, OpenMode.ForRead) is Entity e) e.Unhighlight(); } catch { }
                foreach (var id in now)
                    if (tr.GetObject(id, OpenMode.ForRead) is Entity e) { e.Highlight(); n++; }
                tr.Commit();
            }
            lit.Clear(); lit.AddRange(now);
        }
        doc.Editor.UpdateScreen();
        return new { highlighted = n };
    }

    public static object State()
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var hs = lit.Where(x => !x.IsErased).Select(x => x.Handle.ToString()).ToList();
            tr.Commit();
            return new { color = Aci, highlighted = hs };
        }
    }

    /// <summary>Colour of each handle's display entity (tests).</summary>
    public static object Colors(string[] handles)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var res = new Dictionary<string, int>();
        using (doc.LockDocument())
        {
            foreach (var h in handles ?? Array.Empty<string>())
            {
                var ids = Entities(db, new[] { h });
                using var tr = db.TransactionManager.StartTransaction();
                res[h] = ids.Count == 0 ? -1 : ((Entity)tr.GetObject(ids[0], OpenMode.ForRead)).ColorIndex;
                tr.Commit();
            }
        }
        return res;
    }
}

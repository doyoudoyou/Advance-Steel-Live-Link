using System.Text;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AsLiveLink.Contracts;

namespace AsLiveLink.Server;

/// <summary>2026-11-22 (user: bake Rhino / Grasshopper curves to AS, option 1 = AutoCAD entities, live link):
/// Curve.ToAS. Rhino curves become plain AutoCAD entities in the AS drawing (Line, Arc, Circle, Polyline, Polyline3d,
/// Spline) on a layer. Linked like the other components: tag = XData app ASLL_LINK {c, i, h}; a changed input erases and
/// redraws the entity (new handle); deleting the component erases them; Bake removes the tag.</summary>
public static class CadCurveSync
{
    internal const string App = "ASLL_LINK";

    public sealed class Item
    {
        public int Index { get; set; }
        public string Kind { get; set; } = "";          // sat | point | line | arc | circle | lwpoly | poly3d | nurbs
        public string Layer { get; set; }
        public double[][] Points { get; set; }          // line: 2; arc: start, mid, end; lwpoly / poly3d: vertices; nurbs: control points
        public double[][] Mids { get; set; }            // lwpoly: per segment, arc mid point or null (straight)
        public double[] Normal { get; set; }            // lwpoly / circle
        public double[] Center { get; set; }
        public double Radius { get; set; }
        public bool Closed { get; set; }
        public int Degree { get; set; }
        public double[] Knots { get; set; }             // full AutoCAD knot vector (count = points + degree + 1)
        public double[] Weights { get; set; }           // null = not rational
        public string Sat { get; set; }                 // sat (Brep.ToAS, 2026-11-25): ACIS text exported by Rhino, mm
    }
    public sealed class Request { public string ComponentId { get; set; } = ""; public Item[] Items { get; set; } = Array.Empty<Item>(); }

    static Point3d P(double[] a) => new(a[0], a[1], a[2]);

    internal record Tag(string C, int I, string H);
    internal static Tag ReadTag(DBObject e)
    {
        var rb = e.GetXDataForApplication(App);
        if (rb == null) return null;
        try
        {
            var s = rb.AsArray().Skip(1).Select(v => v.Value as string).FirstOrDefault(x => x != null);
            using var j = JsonDocument.Parse(s);
            var r = j.RootElement;
            return new Tag(r.GetProperty("c").GetString(), r.GetProperty("i").GetInt32(), r.GetProperty("h").GetString());
        }
        catch { return null; }
    }

    internal static void EnsureApp(Transaction tr, Database db)
    {
        var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
        if (rat.Has(App)) return;
        rat.UpgradeOpen();
        var r = new RegAppTableRecord { Name = App };
        rat.Add(r); tr.AddNewlyCreatedDBObject(r, true);
    }

    internal static void WriteTag(DBObject e, string comp, int idx, string hash) =>
        e.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, JsonSerializer.Serialize(new { c = comp, i = idx, h = hash })));

    internal static IEnumerable<(ObjectId id, Entity e, Tag t)> Tagged(Transaction tr, Database db, string comp, OpenMode mode)
    {
        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        foreach (ObjectId id in ms)
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not Entity e) continue;
            var t = ReadTag(e);
            if (t == null || (comp != null && t.C != comp)) continue;
            if (mode == OpenMode.ForWrite) e.UpgradeOpen();
            yield return (id, e, t);
        }
    }

    static string Hash(Item it)
    {
        // the SAT header (line 2) carries the export time: leave it out so an unchanged Brep stays "unchanged"
        if (it.Sat != null)
        {
            var lines = it.Sat.Replace("\r", "").Split('\n');
            var body = string.Join("\n", lines.Where((_, k) => k != 1));
            it = new Item { Index = it.Index, Kind = it.Kind, Layer = it.Layer, Sat = body };
        }
        var s = JsonSerializer.Serialize(it);
        return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..16];
    }

    internal static Entity Build(Item it)
    {
        switch (it.Kind)
        {
            case "point":   // Point.ToAS (2026-11-24): AutoCAD POINT (PDMODE / PDSIZE of the drawing decide how it looks)
                return new DBPoint(P(it.Points[0]));
            case "line":
                return new Line(P(it.Points[0]), P(it.Points[1]));
            case "circle":
                return new Circle(P(it.Center), new Vector3d(it.Normal[0], it.Normal[1], it.Normal[2]).GetNormal(), it.Radius);
            case "arc":
                return (Entity)Curve.CreateFromGeCurve(new CircularArc3d(P(it.Points[0]), P(it.Points[1]), P(it.Points[2])));
            case "poly3d":
            {
                var pc = new Point3dCollection(); foreach (var p in it.Points) pc.Add(P(p));
                return new Polyline3d(Poly3dType.SimplePoly, pc, it.Closed);
            }
            case "lwpoly":
            {
                // planar polyline with arc segments: vertices in the OCS of the plane normal, bulge = tan(angle / 4)
                var n = new Vector3d(it.Normal[0], it.Normal[1], it.Normal[2]).GetNormal();
                var w2o = Matrix3d.WorldToPlane(n);
                var o = it.Points.Select(p => P(p).TransformBy(w2o)).ToList();
                var pl = new Polyline { Normal = n, Elevation = o[0].Z };
                int segs = it.Closed ? o.Count : o.Count - 1;
                for (int i = 0; i < o.Count; i++)
                {
                    double bulge = 0;
                    if (i < segs && it.Mids != null && i < it.Mids.Length && it.Mids[i] != null)
                    {
                        var s = o[i]; var e = o[(i + 1) % o.Count]; var m = P(it.Mids[i]).TransformBy(w2o);
                        double cx = e.X - s.X, cy = e.Y - s.Y, c = Math.Sqrt(cx * cx + cy * cy);
                        double hx = m.X - (s.X + e.X) / 2, hy = m.Y - (s.Y + e.Y) / 2, h = Math.Sqrt(hx * hx + hy * hy);
                        double cross = cx * (m.Y - s.Y) - cy * (m.X - s.X);
                        if (c > 1e-9) bulge = (cross < 0 ? 1 : -1) * 2 * h / c;
                    }
                    pl.AddVertexAt(i, new Point2d(o[i].X, o[i].Y), bulge, 0, 0);
                }
                pl.Closed = it.Closed;
                return pl;
            }
            case "nurbs":
            {
                var pc = new Point3dCollection(); foreach (var p in it.Points) pc.Add(P(p));
                var dc = new DoubleCollection(); foreach (var k in it.Knots) dc.Add(k);
                var wc = new DoubleCollection(); if (it.Weights != null) foreach (var w in it.Weights) wc.Add(w);
                return new Spline(it.Degree, it.Weights != null, it.Closed, false, pc, dc, wc, 0, 0);
            }
        }
        throw new Exception($"unknown curve kind '{it.Kind}'");
    }

    /// <summary>Brep.ToAS: ACIS text -> AutoCAD entities (Solid3d for closed, Surface / Body for open) via Body.AcisIn.</summary>
    static List<Entity> FromSat(string sat)
    {
        if (string.IsNullOrWhiteSpace(sat)) throw new Exception("empty SAT");
        var f = Path.Combine(Path.GetTempPath(), $"asll_brep_{Environment.ProcessId}_{Guid.NewGuid():N}.sat");
        File.WriteAllText(f, sat);
        try
        {
            var col = Body.AcisIn(f);
            var res = col.Cast<DBObject>().OfType<Entity>().ToList();
            foreach (DBObject o in col) if (o is not Entity) o.Dispose();
            if (res.Count == 0) throw new Exception("AutoCAD read no body from the SAT");
            return res;
        }
        finally { try { File.Delete(f); } catch { } }
    }

    public static SyncResult Sync(Request req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var results = new List<ItemResult>(); int deleted = 0;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            EnsureApp(tr, db);
            var mine = Tagged(tr, db, req.ComponentId, OpenMode.ForRead).GroupBy(x => x.t.I).ToDictionary(g => g.Key, g => g.ToList());
            var wanted = req.Items.Select(i => i.Index).ToHashSet();
            foreach (var kv in mine.Where(k => !wanted.Contains(k.Key)))
                foreach (var x in kv.Value) { x.e.UpgradeOpen(); x.e.Erase(); deleted++; }
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            foreach (var it in req.Items.OrderBy(i => i.Index))
            {
                var r = new ItemResult { Index = it.Index };
                try
                {
                    var layer = string.IsNullOrWhiteSpace(it.Layer) ? "0" : it.Layer.Trim();
                    SymbolUtilityServices.ValidateSymbolName(layer, false);
                    if (!lt.Has(layer))
                    {
                        lt.UpgradeOpen();
                        var lr = new LayerTableRecord { Name = layer }; lt.Add(lr); tr.AddNewlyCreatedDBObject(lr, true);
                    }
                    var h = Hash(it);
                    if (mine.TryGetValue(it.Index, out var ex))
                    {
                        if ((ex.Count == 1 || it.Kind == "sat") && ex.All(x => x.t.H == h)) { r.Status = "unchanged"; r.Handle = ex[0].e.Handle.ToString(); results.Add(r); continue; }
                        foreach (var x in ex) { x.e.UpgradeOpen(); x.e.Erase(); }
                        r.Status = "updated";
                    }
                    else r.Status = "created";
                    foreach (var e in it.Kind == "sat" ? FromSat(it.Sat) : new List<Entity> { Build(it) })
                    {
                        e.SetDatabaseDefaults(db);
                        e.Layer = layer;
                        ms.AppendEntity(e); tr.AddNewlyCreatedDBObject(e, true);
                        WriteTag(e, req.ComponentId, it.Index, h);
                        r.Handle ??= e.Handle.ToString();
                    }
                }
                catch (Exception ex2)
                {
                    r.Status = "failed";
                    r.Error = ex2 is Autodesk.AutoCAD.Runtime.Exception ae ? $"AutoCAD refused the curve ({ae.ErrorStatus})" : ex2.Message;
                    SpikeLog.Write($"CADCURVE item {it.Index} failed: {ex2.Message}");
                }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                tr.Abort();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                deleted = 0;
            }
            else tr.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }

    /// <summary>Erase (delete = true) or untag (bake) every entity of a component. Own AutoCAD transaction.</summary>
    public static int ForComponent(string comp, bool delete)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database; int n = 0;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (!rat.Has(App)) { tr.Commit(); return 0; }
            foreach (var x in Tagged(tr, db, comp, OpenMode.ForWrite).ToList())
            {
                if (delete) x.e.Erase();
                else x.e.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App)); // app name only = remove
                n++;
            }
            tr.Commit();
        }
        return n;
    }

    /// <summary>Handles of the linked entities of a component (all components when comp is null).</summary>
    public static List<string> HandlesOf(string comp)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database; var res = new List<string>();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (rat.Has(App)) res.AddRange(Tagged(tr, db, comp, OpenMode.ForRead).Select(x => x.e.Handle.ToString()));
            tr.Commit();
        }
        return res;
    }

    /// <summary>Owner component of CAD entities (for BakeToAS / Find): handle -> component id or null; unknown handles skipped.</summary>
    public static List<object> Owners(IEnumerable<string> handles)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database; var res = new List<object>();
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            foreach (var hs in handles)
            {
                if (!long.TryParse(hs?.Trim(), System.Globalization.NumberStyles.HexNumber, null, out var v) || !db.TryGetObjectId(new Handle(v), out var id) || id.IsNull || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is not Entity e) continue;
                res.Add(new { handle = e.Handle.ToString(), type = "Cad" + e.GetType().Name, linkedTo = ReadTag(e)?.C, volume = e is Solid3d so ? (double?)so.MassProperties.Volume : null, holes = (int?)null, area = e is Autodesk.AutoCAD.DatabaseServices.Surface su ? (double?)su.GetArea() : null });
            }
            tr.Commit();
        }
        return res;
    }
}

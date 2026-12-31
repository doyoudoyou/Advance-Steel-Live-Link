#if ASLL_PROBES
using System.Text;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;

namespace AsLiveLink.Server;

public static partial class DebugProbe
{
    public static object FoldProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, object>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture) ?? "null"; } catch (Exception ex) { return "ERR:" + ex.Message; } }
        static string F(FoldedPlate fp)
        {
            var sb = new StringBuilder($"h={fp.Handle} ");
            try { var fs = fp.GetAllFolds(); sb.Append($"folds={fs.Length} ["); foreach (var f in fs) sb.Append($"(id={Try(() => f.Id)} h={f.Handle} n={Try(() => f.Normal)} vol={Try(() => f.Volume)}) "); sb.Append("] "); } catch (Exception ex) { sb.Append("folds ERR " + ex.Message + " "); }
            try { var rs = fp.GetAllFoldRelations(); sb.Append($"rel={rs.Length} ["); foreach (var r in rs) sb.Append($"(ang={Try(() => r.Angle)} rad={Try(() => r.Radius)} just={Try(() => r.Justification)}) "); sb.Append("]"); } catch (Exception ex) { sb.Append("rel ERR " + ex.Message); }
            return sb.ToString();
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            foreach (int method in new[] { -1, 0, 1 })
            {
                var log = new List<string>();
                try
                {
                    double x0 = (method + 1) * 2000;
                    var p1 = new Plate(new Plane(new Point3d(x0, 0, 0), new Vector3d(0, 0, 1)), new[] { new Point3d(x0, 0, 0), new Point3d(x0 + 600, 0, 0), new Point3d(x0 + 600, 400, 0), new Point3d(x0, 400, 0) }, 10); p1.WriteToDb();
                    var p2 = new Plate(new Plane(new Point3d(x0, 400, 0), new Vector3d(0, 1, 0)), new[] { new Point3d(x0, 400, 0), new Point3d(x0 + 600, 400, 0), new Point3d(x0 + 600, 400, 300), new Point3d(x0, 400, 300) }, 10); p2.WriteToDb();
                    log.Add($"plates {p1.Handle} {p2.Handle}");
                    Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] feats;
                    var fp = method < 0 ? FoldedPlate.CreateFoldedPlate(R(p1), R(p2), new Point3d(x0 + 300, 390, 0), new Point3d(x0 + 300, 400, 10), 0, 0, out feats)
                                        : FoldedPlate.CreateFoldedPlate(R(p1), R(p2), new Point3d(x0 + 300, 390, 0), new Point3d(x0 + 300, 400, 10), 0, 0, out feats, method);
                    log.Add(fp == null ? "null" : $"fp {fp.GetType().Name} feats={feats?.Length} " + F(R(fp)));
                }
                catch (Exception ex) { log.Add("ERR " + ex.GetType().Name + " " + ex.Message); }
                o["create" + method] = string.Join(" | ", log);
            }
            foreach (double radius in new[] { -1.0, 20.0 })
            {
                var log = new List<string>();
                try
                {
                    double y0 = radius < 0 ? 2000 : 4000;
                    var fp = new FoldedPlate(new Plane(new Point3d(300, y0 + 200, 0), new Vector3d(0, 0, 1)), new Point3d(300, y0 + 200, 0), 600, 400, 10);
                    fp.WriteToDb(); log.Add("ctor " + F(R(fp)));
                    var fold = new PlateFold(new Plane(new Point3d(0, y0 + 400, 0), new Vector3d(0, 1, 0)), new[] { new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), new Point3d(600, y0 + 400, 300), new Point3d(0, y0 + 400, 300) }, 10);
                    var x = R(fp);
                    int r = radius < 0 ? x.ExtendBy(fold, 0, new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0)) : x.ExtendBy(fold, 0, new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), radius);
                    log.Add($"extend ret={r}"); x.WriteToDb(); log.Add("after " + F(R(fp)));
                }
                catch (Exception ex) { log.Add("ERR " + ex.GetType().Name + " " + ex.Message); }
                o["extend" + radius] = string.Join(" | ", log);
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>List every FoldedPlate in the model: handle, folds (count, thickness, vertex count), relations.</summary>
    /// <summary>debug.layers (tests, 2026-12-07): AutoCAD layer of each AS object handle ("" when not found).</summary>
    public static object Layers(string[] handles)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new Dictionary<string, string>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            var want = new HashSet<string>(handles ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (var h in want) res[h] = "";
            foreach (var id in all)
            {
                FilerObject f; try { f = DatabaseManager.Open(id); } catch { continue; }
                if (f != null && want.Contains(f.Handle)) res[f.Handle] = f.Layer ?? "";
            }
        }
        return res;
    }

    /// <summary>debug.xdata (tests, 2026-12-11): every model object (and feature) with a Live Link tag, or only the given
    /// handles: handle, type, owner part (features), repr handle, raw tag.</summary>
    public static object XData(string[] handles)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var want = new HashSet<string>(handles ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var res = new List<object>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            void Add(FilerObject f, string owner)
            {
                if (f == null) return;
                byte[] raw = null; try { raw = f.getXData(AsLiveLink.Contracts.Protocol.XDataName); } catch { }
                if (want.Count > 0 ? !want.Contains(f.Handle) : raw == null || raw.Length == 0) return;
                res.Add(new { handle = f.Handle, type = f.GetType().Name, owner, repr = DatabaseManager.GetReprId(f)?.Handle, tag = raw == null || raw.Length == 0 ? null : System.Text.Encoding.UTF8.GetString(raw) });
            }
            foreach (var id in all)
            {
                FilerObject f; try { f = DatabaseManager.Open(id); } catch { continue; }
                Add(f, null);
                if (f is Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement ae)
                    foreach (var fid in ae.GetFeatures(false) ?? Enumerable.Empty<Autodesk.AdvanceSteel.CADLink.Database.ObjectId>())
                        try { Add(DatabaseManager.Open(fid), f.Handle); } catch { }
            }
        }
        return res;
    }

    /// <summary>debug.untagowner (tests, 2026-12-11): drop "o" from the tags of these handles (a tag as written before).</summary>
    public static object UntagOwner(string[] handles)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var want = new HashSet<string>(handles ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase); int n = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            foreach (var id in all)
            {
                var f = DatabaseManager.Open(id);
                if (f == null || !want.Contains(f.Handle)) continue;
                var raw = f.getXData(AsLiveLink.Contracts.Protocol.XDataName);
                if (raw == null || raw.Length == 0 || System.Text.Json.Nodes.JsonNode.Parse(raw) is not System.Text.Json.Nodes.JsonObject t) continue;
                t.Remove("o"); t.Remove("s"); f.setXData(AsLiveLink.Contracts.Protocol.XDataName, System.Text.Encoding.UTF8.GetBytes(t.ToJsonString())); f.markChanged(false); f.WriteToDb(); n++;
            }
            access.Commit();
        }
        return new { untagged = n };
    }

    /// <summary>debug.clone (tests, 2026-12-11): what AutoCAD COPY / MIRROR do to AS objects - DeepCloneObjects of the
    /// display entities, then TransformBy (move by d, or mirror about the plane y = mirrorY). Nothing is tagged or untagged
    /// here: the clones keep whatever XData the sources had. Returns the new AS object handles.</summary>
    public static object Clone(string[] handles, double[] d, double? mirrorY)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var want = new HashSet<string>(handles ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var made = new List<string>();
        using (doc.LockDocument())
        {
            var reprs = new Autodesk.AutoCAD.DatabaseServices.ObjectIdCollection();
            using (var access = new DocumentAccess(null, true))
            {
                DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
                foreach (var id in all)
                {
                    var f = DatabaseManager.Open(id);
                    if (f == null || !want.Contains(f.Handle)) continue;
                    var rid = DatabaseManager.GetReprId(f);
                    if (db.TryGetObjectId(new Autodesk.AutoCAD.DatabaseServices.Handle(long.Parse(rid.Handle, System.Globalization.NumberStyles.HexNumber)), out var oid)) reprs.Add(oid);
                }
            }
            var map = new Autodesk.AutoCAD.DatabaseServices.IdMapping();
            db.DeepCloneObjects(reprs, Autodesk.AutoCAD.DatabaseServices.SymbolUtilityServices.GetBlockModelSpaceId(db), map, false);
            var m = mirrorY is double y
                ? Autodesk.AutoCAD.Geometry.Matrix3d.Mirroring(new Autodesk.AutoCAD.Geometry.Plane(new Autodesk.AutoCAD.Geometry.Point3d(0, y, 0), Autodesk.AutoCAD.Geometry.Vector3d.YAxis))
                : Autodesk.AutoCAD.Geometry.Matrix3d.Displacement(new Autodesk.AutoCAD.Geometry.Vector3d(d[0], d[1], d[2]));
            var cloned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (Autodesk.AutoCAD.DatabaseServices.IdPair pr in map)
                {
                    if (!pr.IsCloned) continue;
                    cloned.Add(pr.Value.Handle.ToString());
                    if (pr.IsPrimary && tr.GetObject(pr.Value, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForWrite) is Autodesk.AutoCAD.DatabaseServices.Entity e)
                        try { e.TransformBy(m); } catch (Autodesk.AutoCAD.Runtime.Exception) { }
                }
                tr.Commit();
            }
            using (var access = new DocumentAccess(null, true))
            {
                DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
                foreach (var id in all)
                {
                    var f = DatabaseManager.Open(id); var rid = f == null ? null : DatabaseManager.GetReprId(f);
                    if (rid != null && !rid.IsNull() && cloned.Contains(rid.Handle)) made.Add(f.Handle);
                }
            }
        }
        return made;
    }

    public static object FoldRead()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<object>();
        static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture) ?? "null"; } catch (Exception ex) { return "ERR:" + ex.Message; } }
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            foreach (var id in all)
            {
                FilerObject f; try { f = DatabaseManager.Open(id); } catch { continue; }
                if (f is not FoldedPlate fp) continue;
                var folds = fp.GetAllFolds(); var rels = fp.GetAllFoldRelations();
                double minx = 1e18, maxx = -1e18, miny = 1e18, maxy = -1e18, minz = 1e18, maxz = -1e18; int nv = 0;
                foreach (var fd in folds)
                {
                    try { fd.GetBaseContourPolygon(0, out Point3d[] poly); foreach (var q in poly) { nv++; minx = Math.Min(minx, q.x); maxx = Math.Max(maxx, q.x); miny = Math.Min(miny, q.y); maxy = Math.Max(maxy, q.y); minz = Math.Min(minz, q.z); maxz = Math.Max(maxz, q.z); } } catch { }
                }
                o.Add(new Dictionary<string, object> {
                    ["handle"] = fp.Handle, ["folds"] = folds.Length, ["relations"] = rels.Length,
                    ["thickness"] = Try(() => fp.Thickness), ["volume"] = Try(() => fp.Volume), ["vertices"] = nv, ["layer"] = Try(() => fp.Layer),
                    ["bbox"] = $"[{minx:F1},{miny:F1},{minz:F1}]-[{maxx:F1},{maxy:F1},{maxz:F1}]",
                    ["rel0"] = rels.Length > 0 ? $"ang={Try(() => rels[0].Angle)} rad={Try(() => rels[0].Radius)} just={Try(() => rels[0].Justification)}" : "",
                    ["fold0"] = folds.Length > 0 ? $"thk={Try(() => folds[0].Thickness)} just={Try(() => folds[0].Portioning)}" : "",
                    ["normals"] = folds.Select(fd => { try { var nn = fd.Normal; return new[] { Math.Round(nn.x, 4), Math.Round(nn.y, 4), Math.Round(nn.z, 4) }; } catch { return null; } }).ToArray(),
                    ["bodyBox"] = Try(() => { var bv = fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.ToArray(); return $"[{bv.Min(q => q.x):F1},{bv.Min(q => q.y):F1},{bv.Min(q => q.z):F1}]-[{bv.Max(q => q.x):F1},{bv.Max(q => q.y):F1},{bv.Max(q => q.z):F1}]"; }),
                    ["bodyVerts"] = Try(() => fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Count()),
                });
            }
        }
        return o;
    }

    /// <summary>Folded plate probe 2: ExtendBy semantics (angle from geometry, radius argument, chained folds, polygons read back).</summary>
    public static object FoldProbe2()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, object>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static string P(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture) ?? "null"; } catch (Exception ex) { return "ERR:" + ex.Message; } }
        static string Dump(FoldedPlate fp)
        {
            var sb = new StringBuilder();
            foreach (var f in fp.GetAllFolds())
            {
                string poly; try { f.GetBaseContourPolygon(0, out Point3d[] c); poly = string.Join(" ", c.Select(P)); } catch (Exception ex) { poly = "ERR " + ex.Message; }
                sb.Append($"[fold id={Try(() => f.Id)} thk={Try(() => f.Thickness)} portion={Try(() => f.Portioning)} n=({Try(() => f.Normal.x):0.###},{Try(() => f.Normal.y):0.###},{Try(() => f.Normal.z):0.###}) vol={Try(() => f.Volume)} poly={poly}] ");
            }
            foreach (var r in fp.GetAllFoldRelations()) sb.Append($"[rel ang={Try(() => r.Angle * 180 / Math.PI)} rad={Try(() => r.Radius)} just={Try(() => r.Justification)} drv={Try(() => r.DriverPlate.Id)} drn={Try(() => r.DrivenPlate.Id)}] ");
            sb.Append($" totalVol={Try(() => fp.Volume)}");
            return sb.ToString();
        }
        PlateFold Fold(Point3d a, Point3d b, Point3d c, Point3d d, double t)
        {
            var n = (b - a).CrossProduct(d - a); n.Normalize();
            return new PlateFold(new Plane(a, n), new[] { a, b, c, d }, t);
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            void Case(string name, double rad, Func<double, PlateFold> second, Func<double, PlateFold> third = null)
            {
                var log = new List<string>();
                try
                {
                    double y0 = row++ * 3000;
                    var fp = new FoldedPlate(new Plane(new Point3d(300, y0 + 200, 0), new Vector3d(0, 0, 1)), new Point3d(300, y0 + 200, 0), 600, 400, 10);
                    fp.WriteToDb();
                    var x = R(fp);
                    int r1 = rad < 0 ? x.ExtendBy(second(y0), 0, new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0)) : x.ExtendBy(second(y0), 0, new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), rad);
                    x.WriteToDb(); log.Add($"r1={r1}");
                    if (third != null)
                    {
                        x = R(fp); var f3 = third(y0);
                        int r2 = x.ExtendBy(f3, 1, new Point3d(0, y0 + 400, 300), new Point3d(600, y0 + 400, 300));
                        x.WriteToDb(); log.Add($"r2={r2}");
                    }
                    log.Add(Dump(R(fp)));
                }
                catch (Exception ex) { log.Add("ERR " + ex.GetType().Name + " " + ex.Message); }
                o[name] = string.Join(" | ", log);
            }
            // 90 deg up, default radius
            Case("up90_default", -1, y0 => Fold(new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), new Point3d(600, y0 + 400, 300), new Point3d(0, y0 + 400, 300), 10));
            Case("up90_rad1", 1, y0 => Fold(new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), new Point3d(600, y0 + 400, 300), new Point3d(0, y0 + 400, 300), 10));
            Case("up90_rad3", 3, y0 => Fold(new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), new Point3d(600, y0 + 400, 300), new Point3d(0, y0 + 400, 300), 10));
            // 45 deg up (fold goes y+ and z+)
            Case("up45", -1, y0 => Fold(new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), new Point3d(600, y0 + 612.1, 212.1), new Point3d(0, y0 + 612.1, 212.1), 10));
            // 90 deg down
            Case("down90", -1, y0 => Fold(new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), new Point3d(600, y0 + 400, -300), new Point3d(0, y0 + 400, -300), 10));
            // chained: up 90 then a third fold at the top edge going y+ (horizontal)
            Case("chain3", -1, y0 => Fold(new Point3d(0, y0 + 400, 0), new Point3d(600, y0 + 400, 0), new Point3d(600, y0 + 400, 300), new Point3d(0, y0 + 400, 300), 10),
                 y0 => Fold(new Point3d(0, y0 + 400, 300), new Point3d(600, y0 + 400, 300), new Point3d(600, y0 + 700, 300), new Point3d(0, y0 + 700, 300), 10));
            // partial edge: second plate narrower (x 100..500)
            row++; 
            access.Commit();
        }
        return o;
    }

    /// <summary>Folded plate probe 3: arbitrary main polygon (SetPolygonContour on the FoldedPlate / on fold 0), edge contact,
    /// edit in place (change a fold polygon / thickness after creation).</summary>
    public static object FoldProbe3()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, object>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static string P(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture) ?? "null"; } catch (Exception ex) { return "ERR:" + ex.Message; } }
        static string Dump(FoldedPlate fp)
        {
            var sb = new StringBuilder($"h={fp.Handle} ");
            foreach (var f in fp.GetAllFolds())
            {
                string poly; try { f.GetBaseContourPolygon(0, out Point3d[] c); poly = string.Join(" ", c.Select(P)); } catch (Exception ex) { poly = "ERR " + ex.Message; }
                sb.Append($"[fold {Try(() => f.Id)} thk={Try(() => f.Thickness)} vol={Try(() => Math.Round(f.Volume))} poly={poly}] ");
            }
            foreach (var r in fp.GetAllFoldRelations()) sb.Append($"[rel ang={Try(() => Math.Round(r.Angle * 180 / Math.PI, 3))} rad={Try(() => r.Radius)}] ");
            return sb.Append($"total={Try(() => Math.Round(fp.Volume))}").ToString();
        }
        PlateFold Fold(Point3d[] q, double t) { var n = (q[1] - q[0]).CrossProduct(q[^1] - q[0]); n.Normalize(); return new PlateFold(new Plane(q[0], n), q, t); }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // A: main rectangle placed with plane origin = its centre, ptCenter = 0 ; main y 0..400, fold up at y=400
            var log = new List<string>();
            try
            {
                var fp = new FoldedPlate(new Plane(new Point3d(300, 200, 0), new Vector3d(0, 0, 1)), new Point3d(0, 0, 0), 600, 400, 10); fp.WriteToDb();
                log.Add("main " + Dump(R(fp)));
                var x = R(fp); x.ExtendBy(Fold(new[] { new Point3d(0, 400, 0), new Point3d(600, 400, 0), new Point3d(600, 400, 300), new Point3d(0, 400, 300) }, 10), 0, new Point3d(0, 400, 0), new Point3d(600, 400, 0)); x.WriteToDb();
                log.Add("ext " + Dump(R(fp)));
            }
            catch (Exception ex) { log.Add("ERR " + ex.Message); }
            o["A_contact"] = string.Join(" | ", log);
            // B: pentagon main via SetPolygonContour on the FoldedPlate, then fold
            log = new List<string>();
            try
            {
                var fp = new FoldedPlate(new Plane(new Point3d(300, 2200, 0), new Vector3d(0, 0, 1)), new Point3d(0, 0, 0), 600, 400, 10); fp.WriteToDb();
                var x = R(fp);
                var pent = new[] { new Point3d(0, 2000, 0), new Point3d(600, 2000, 0), new Point3d(600, 2400, 0), new Point3d(0, 2400, 0), new Point3d(-200, 2200, 0) };
                try { x.SetPolygonContour(pent); x.WriteToDb(); log.Add("fp.SetPolygonContour ok " + Dump(R(fp))); }
                catch (Exception ex) { log.Add("fp.SetPolygonContour ERR " + ex.Message); }
                x = R(fp);
                try { var f0 = x.GetFold(0); f0.SetPolygonContour(pent); x.WriteToDb(); log.Add("fold0.SetPolygonContour " + Dump(R(fp))); }
                catch (Exception ex) { log.Add("fold0.SetPolygonContour ERR " + ex.Message); }
                x = R(fp); x.ExtendBy(Fold(new[] { new Point3d(0, 2400, 0), new Point3d(600, 2400, 0), new Point3d(600, 2400, 300), new Point3d(0, 2400, 300) }, 10), 0, new Point3d(0, 2400, 0), new Point3d(600, 2400, 0)); x.WriteToDb();
                log.Add("ext " + Dump(R(fp)));
            }
            catch (Exception ex) { log.Add("ERR " + ex.Message); }
            o["B_pentagon"] = string.Join(" | ", log);
            // C: edit in place: move fold 1's top edge (300 -> 500 high) and change thickness of the whole plate
            log = new List<string>();
            try
            {
                var fp = new FoldedPlate(new Plane(new Point3d(300, 4200, 0), new Vector3d(0, 0, 1)), new Point3d(0, 0, 0), 600, 400, 10); fp.WriteToDb();
                var x = R(fp); x.ExtendBy(Fold(new[] { new Point3d(0, 4400, 0), new Point3d(600, 4400, 0), new Point3d(600, 4400, 300), new Point3d(0, 4400, 300) }, 10), 0, new Point3d(0, 4400, 0), new Point3d(600, 4400, 0)); x.WriteToDb();
                string h0 = fp.Handle;
                x = R(fp);
                try { var f1 = x.GetFold(1); f1.SetPolygonContour(new[] { new Point3d(0, 4400, 0), new Point3d(600, 4400, 0), new Point3d(600, 4400, 500), new Point3d(0, 4400, 500) }); x.Update(); x.WriteToDb(); log.Add("fold1 edit " + Dump(R(fp))); }
                catch (Exception ex) { log.Add("fold1 edit ERR " + ex.Message); }
                x = R(fp);
                try { x.Thickness = 16; x.WriteToDb(); log.Add("thk16 " + Dump(R(fp))); } catch (Exception ex) { log.Add("thk ERR " + ex.Message); }
                x = R(fp);
                try { foreach (var f in x.GetAllFolds()) f.Thickness = 20; x.Update(); x.WriteToDb(); log.Add("folds thk20 " + Dump(R(fp))); } catch (Exception ex) { log.Add("folds thk ERR " + ex.Message); }
                x = R(fp);
                try { var rel = x.GetAllFoldRelations()[0]; rel.Radius = 50; x.Update(); x.WriteToDb(); log.Add("rel rad50 " + Dump(R(fp))); } catch (Exception ex) { log.Add("rel rad ERR " + ex.Message); }
                log.Add("handle same=" + (R(fp).Handle == h0));
            }
            catch (Exception ex) { log.Add("ERR " + ex.Message); }
            o["C_edit"] = string.Join(" | ", log);
            access.Commit();
        }
        return o;
    }

    /// <summary>Folded plate probe 4: main polygon via SetPolygonContour + Update; radius factor vs thickness; branch fold
    /// on fold 0's other edge; non-rectangular fold; fold on a partial edge.</summary>
    public static object FoldProbe4()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, object>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static string P(Point3d q) => $"({q.x:F0},{q.y:F0},{q.z:F0})";
        static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture) ?? "null"; } catch (Exception ex) { return "ERR:" + ex.Message; } }
        static string Dump(FoldedPlate fp)
        {
            var sb = new StringBuilder();
            foreach (var f in fp.GetAllFolds())
            {
                string poly; try { f.GetBaseContourPolygon(0, out Point3d[] c); poly = string.Join(" ", c.Select(P)); } catch (Exception ex) { poly = "ERR " + ex.Message; }
                sb.Append($"[fold {Try(() => f.Id)} thk={Try(() => f.Thickness)} vol={Try(() => Math.Round(f.Volume))} poly={poly}] ");
            }
            foreach (var r in fp.GetAllFoldRelations()) sb.Append($"[rel {Try(() => r.DriverPlate.Id)}->{Try(() => r.DrivenPlate.Id)} ang={Try(() => Math.Round(r.Angle * 180 / Math.PI, 3))} rad={Try(() => r.Radius)}] ");
            return sb.Append($"total={Try(() => Math.Round(fp.Volume))}").ToString();
        }
        PlateFold Fold(Point3d[] q, double t) { var n = (q[1] - q[0]).CrossProduct(q[^1] - q[0]); n.Normalize(); return new PlateFold(new Plane(q[0], n), q, t); }
        Point3d Q(double x, double y, double z) => new(x, y, z);
        FoldedPlate Main(double y0, double t)
        {
            var fp = new FoldedPlate(new Plane(Q(300, y0 + 200, 0), new Vector3d(0, 0, 1)), Q(0, 0, 0), 600, 400, t); fp.WriteToDb(); return fp;
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var log = new List<string>();
            try
            {   // A pentagon main via fold0.SetPolygonContour + Update
                var fp = Main(0, 10); var x = R(fp);
                var f0 = x.GetFold(0); f0.SetPolygonContour(new[] { Q(0, 0, 0), Q(600, 0, 0), Q(600, 400, 0), Q(0, 400, 0), Q(-200, 200, 0) }); f0.WriteToDb(); x.Update(); x.WriteToDb();
                log.Add("f0+Update " + Dump(R(fp)));
                x = R(fp); x.SetPolygonContour(new[] { Q(0, 0, 0), Q(600, 0, 0), Q(600, 400, 0), Q(0, 400, 0), Q(-200, 200, 0) }); x.Update(); x.WriteToDb();
                log.Add("fp+Update " + Dump(R(fp)));
            }
            catch (Exception ex) { log.Add("ERR " + ex.Message); }
            o["A_mainPoly"] = string.Join(" | ", log);
            foreach (var (name, t, f) in new[] { ("B_t16_f1", 16.0, 1.0), ("B_t16_f2", 16.0, 2.0), ("B_t10_f0.5", 10.0, 0.5) })
            {
                log = new List<string>();
                try
                {
                    double y0 = name == "B_t16_f1" ? 2000 : name == "B_t16_f2" ? 4000 : 6000;
                    var fp = Main(y0, t); var x = R(fp);
                    x.ExtendBy(Fold(new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300), Q(0, y0 + 400, 300) }, t), 0, Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), f); x.WriteToDb();
                    log.Add(Dump(R(fp)));
                }
                catch (Exception ex) { log.Add("ERR " + ex.Message); }
                o[name] = string.Join(" | ", log);
            }
            log = new List<string>();
            try
            {   // C: branch: fold up at y=400 AND fold down at y=0, trapezoid fold
                double y0 = 8000; var fp = Main(y0, 10); var x = R(fp);
                x.ExtendBy(Fold(new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(500, y0 + 400, 300), Q(100, y0 + 400, 300) }, 10), 0, Q(0, y0 + 400, 0), Q(600, y0 + 400, 0)); x.WriteToDb();
                x = R(fp); int r = x.ExtendBy(Fold(new[] { Q(600, y0, 0), Q(0, y0, 0), Q(0, y0, -200), Q(600, y0, -200) }, 10), 0, Q(600, y0, 0), Q(0, y0, 0)); x.WriteToDb();
                log.Add($"r={r} " + Dump(R(fp)));
            }
            catch (Exception ex) { log.Add("ERR " + ex.Message); }
            o["C_branch_trapezoid"] = string.Join(" | ", log);
            log = new List<string>();
            try
            {   // D: fold on part of the edge (x 200..400)
                double y0 = 10000; var fp = Main(y0, 10); var x = R(fp);
                int r = x.ExtendBy(Fold(new[] { Q(200, y0 + 400, 0), Q(400, y0 + 400, 0), Q(400, y0 + 400, 300), Q(200, y0 + 400, 300) }, 10), 0, Q(200, y0 + 400, 0), Q(400, y0 + 400, 0)); x.WriteToDb();
                log.Add($"r={r} " + Dump(R(fp)));
            }
            catch (Exception ex) { log.Add("ERR " + ex.Message); }
            o["D_partial"] = string.Join(" | ", log);
            log = new List<string>();
            try
            {   // E: fold polygon given in the opposite winding / plane normal flipped
                double y0 = 12000; var fp = Main(y0, 10); var x = R(fp);
                var q = new[] { Q(0, y0 + 400, 300), Q(600, y0 + 400, 300), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0) };
                int r = x.ExtendBy(Fold(q, 10), 0, Q(0, y0 + 400, 0), Q(600, y0 + 400, 0)); x.WriteToDb();
                log.Add($"r={r} " + Dump(R(fp)));
            }
            catch (Exception ex) { log.Add("ERR " + ex.Message); }
            o["E_flipped"] = string.Join(" | ", log);
            access.Commit();
        }
        return o;
    }

    /// <summary>Folded plate probe 5: a non-rectangular main plate (MainFold setter, AddFold + MainFoldId, SetPolygonContour before WriteToDb).</summary>
    public static object FoldProbe5()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, object>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static string P(Point3d q) => $"({q.x:F0},{q.y:F0},{q.z:F0})";
        static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture) ?? "null"; } catch (Exception ex) { return "ERR:" + ex.Message; } }
        static string Dump(FoldedPlate fp)
        {
            var sb = new StringBuilder($"main={Try(() => fp.MainFoldId)} ");
            foreach (var f in fp.GetAllFolds())
            {
                string poly; try { f.GetBaseContourPolygon(0, out Point3d[] c); poly = string.Join(" ", c.Select(P)); } catch (Exception ex) { poly = "ERR " + ex.Message; }
                sb.Append($"[fold {Try(() => f.Id)} vol={Try(() => Math.Round(f.Volume))} poly={poly}] ");
            }
            return sb.Append($"rel={fp.GetAllFoldRelations().Length} total={Try(() => Math.Round(fp.Volume))}").ToString();
        }
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Point3d[] Pent(double y0) => new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0), Q(-200, y0 + 200, 0) };
        PlateFold PF(Point3d[] q, double t) { var n = (q[1] - q[0]).CrossProduct(q[^1] - q[0]); n.Normalize(); return new PlateFold(new Plane(q[0], n), q, t); }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Case(string name, double y0, Func<double, FoldedPlate> make)
            {
                var log = new List<string>();
                try
                {
                    var fp = make(y0); log.Add(Dump(R(fp)));
                    var x = R(fp); int r = x.ExtendBy(PF(new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300), Q(0, y0 + 400, 300) }, 10), x.MainFoldId, Q(0, y0 + 400, 0), Q(600, y0 + 400, 0)); x.WriteToDb();
                    log.Add($"ext r={r} " + Dump(R(fp)));
                }
                catch (Exception ex) { log.Add("ERR " + ex.GetType().Name + " " + ex.Message); }
                o[name] = string.Join(" | ", log);
            }
            Case("A_setContourBeforeWrite", 0, y0 => { var fp = new FoldedPlate(new Plane(Q(0, y0, 0), new Vector3d(0, 0, 1)), Q(0, 0, 0), 600, 400, 10); fp.SetPolygonContour(Pent(y0)); fp.WriteToDb(); return fp; });
            Case("B_mainFoldSetter", 2000, y0 => { var fp = new FoldedPlate(new Plane(Q(0, y0, 0), new Vector3d(0, 0, 1)), Q(300, y0 + 200, 0), 600, 400, 10); fp.WriteToDb(); var x = R(fp); var m = PF(Pent(y0), 10); x.AddFold(m); x.WriteToDb(); x = R(fp); var all = x.GetAllFolds(); x.MainFold = all[^1]; x.RemoveFold(all[0]); x.WriteToDb(); return fp; });
            Case("C_addFold_mainId", 4000, y0 => { var fp = new FoldedPlate(new Plane(Q(0, y0, 0), new Vector3d(0, 0, 1)), Q(300, y0 + 200, 0), 600, 400, 10); fp.WriteToDb(); var x = R(fp); x.AddFold(PF(Pent(y0), 10)); x.WriteToDb(); x = R(fp); var ids = x.GetAllFolds().Select(f => f.Id).ToArray(); x.MainFoldId = ids[^1]; x.RemoveFold(x.GetFold(ids[0])); x.WriteToDb(); return fp; });
            Case("D_fold0_vertex", 6000, y0 => { var fp = new FoldedPlate(new Plane(Q(300, y0 + 200, 0), new Vector3d(0, 0, 1)), Q(0, 0, 0), 600, 400, 10); fp.WriteToDb(); var x = R(fp); var f0 = x.GetFold(0); bool a = f0.SetBaseContourVertex(0, Q(-100, y0, 0)); x.WriteToDb(); SpikeLog.Write("FOLD D setvertex " + a); return fp; });
            access.Commit();
        }
        return o;
    }

    /// <summary>Profile of a folded plate: body vertices on the end face x = xmin (y, z), for checking bend sides.</summary>
    public static object FoldProfile(string handle)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            foreach (var id in all)
            {
                if (DatabaseManager.Open(id) is not FoldedPlate fp || (handle != null && fp.Handle != handle)) continue;
                var v = fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.ToArray();
                double x0 = v.Min(q => q.x);
                return new { handle = fp.Handle, xmin = x0, pts = v.Where(q => Math.Abs(q.x - x0) < 0.01).Select(q => new[] { Math.Round(q.y, 2), Math.Round(q.z, 2) }).Distinct().ToArray(),
                    all = v.Select(q => new[] { Math.Round(q.x, 2), Math.Round(q.y, 2), Math.Round(q.z, 2) }).ToArray() };
            }
        }
        return null;
    }

    /// <summary>Bend side probe: L (base y 0..400 at z 0, flange up at y 400), variants of ExtendBy edge order, fold winding,
    /// relation Justification / Radius / Angle setters. Returns body extent near the bend.</summary>
    public static object FoldProbe6()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, object>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        PlateFold PF(Point3d[] q, double t) { var n = (q[1] - q[0]).CrossProduct(q[^1] - q[0]); n.Normalize(); return new PlateFold(new Plane(q[0], n), q, t); }
        string Ext(FoldedPlate fp, double y0)
        {
            var v = fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.ToArray();
            var r = fp.GetAllFoldRelations()[0];
            return $"y {v.Min(q => q.y) - y0:F1}..{v.Max(q => q.y) - y0:F1} z {v.Min(q => q.z):F1}..{v.Max(q => q.z):F1} | rel ang={r.Angle * 180 / Math.PI:F0} rad={r.Radius:F1} just={r.Justification:F2}";
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            void Case(string name, bool revEdge, bool revFold, Action<PlateFoldRelation> rel = null, double rf = 3)
            {
                double y0 = 20000 + row++ * 2000;
                try
                {
                    var fp = new FoldedPlate(new Plane(Q(300, y0 + 200, 0), new Vector3d(0, 0, 1)), Q(0, 0, 0), 600, 400, 10); fp.WriteToDb();
                    var q = new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300), Q(0, y0 + 400, 300) };
                    if (revFold) q = q.Reverse().ToArray();
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (revEdge) (a, b) = (b, a);
                    var x = R(fp); x.ExtendBy(PF(q, 10), 0, a, b, rf); x.WriteToDb();
                    var before = Ext(R(fp), y0);
                    if (rel != null) { x = R(fp); var r = x.GetAllFoldRelations()[0]; rel(r); r.WriteToDb(); x = R(fp); x.Update(); x.WriteToDb(); }
                    o[name] = rel == null ? before : before + "  ==>  " + Ext(R(fp), y0);
                }
                catch (Exception ex) { o[name] = "ERR " + ex.GetType().Name + " " + ex.Message; }
            }
            Case("base", false, false);
            Case("edgeRev", true, false);
            Case("foldRev", false, true);
            Case("both", true, true);
            Case("rf1", false, false, null, 1);
            Case("just1", false, false, r => r.Justification = 1);
            Case("just0.5", false, false, r => r.Justification = 0.5);
            Case("ang+90", false, false, r => r.Angle = Math.PI / 2);
            Case("radNeg", false, false, r => r.Radius = -30);
            access.Commit();
        }
        return o;
    }

    /// <summary>Bend side probe 7: main / fold Portioning (thickness side) x edge order; profile on the x = 0 end face near the bend.</summary>
    public static object FoldProbe7()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, object>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        PlateFold PF(Point3d[] q, double t) { var n = (q[1] - q[0]).CrossProduct(q[^1] - q[0]); n.Normalize(); return new PlateFold(new Plane(q[0], n), q, t); }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (double pm in new[] { 0.0, 1.0 })
            foreach (double pf in new[] { 0.0, 1.0 })
            foreach (bool rev in new[] { false, true })
            {
                double y0 = 40000 + row++ * 2000; string name = $"main{pm}_fold{pf}_{(rev ? "rev" : "fwd")}";
                try
                {
                    var fp = new FoldedPlate(new Plane(Q(300, y0 + 200, 0), new Vector3d(0, 0, 1)), Q(0, 0, 0), 600, 400, 10);
                    fp.Portioning = pm; fp.WriteToDb();
                    var x = R(fp); foreach (var f in x.GetAllFolds()) { f.Portioning = pm; } x.WriteToDb();
                    var fold = PF(new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300), Q(0, y0 + 400, 300) }, 10); fold.Portioning = pf;
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (rev) (a, b) = (b, a);
                    x = R(fp); x.ExtendBy(fold, 0, a, b, 3); x.WriteToDb();
                    var v = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Where(q => Math.Abs(q.x) < 0.01).Select(q => (y: Math.Round(q.y - y0, 1), z: Math.Round(q.z, 1))).Distinct().ToList();
                    var fs = R(fp).GetAllFolds();
                    var near = v.Where(q => q.y > 300 && q.z < 100).OrderBy(q => q.y).ThenBy(q => q.z);
                    o[name] = $"portion main={fs[0].Portioning} fold={fs[^1].Portioning} | y {v.Min(q => q.y)}..{v.Max(q => q.y)} z {v.Min(q => q.z)}..{v.Max(q => q.z)} | " + string.Join(" ", near.Select(q => $"({q.y},{q.z})"));
                }
                catch (Exception ex) { o[name] = "ERR " + ex.GetType().Name + " " + ex.Message; }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Bend side probe 8: for driver winding (+z/-z), fold shape (up90/down90/up45), fold winding, edge order:
    /// triple = ((b-a) x nFold) . nDriver sign, and the bulge = how far the body leaves the polygons' bbox grown by the thickness.</summary>
    public static object FoldProbe8()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        PlateFold PF(Point3d[] q, double t) => new(new Plane(q[0], N(q)), q, t);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10, RF = 4;
            foreach (bool mainRev in new[] { false, true })
            foreach (string shape in new[] { "up90", "down90", "up45" })
            foreach (bool foldRev in new[] { false, true })
            foreach (bool edgeRev in new[] { false, true })
            {
                double y0 = 60000 + row++ * 2000;
                try
                {
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0) };
                    if (mainRev) main = main.Reverse().ToArray();
                    Point3d[] fold = shape switch
                    {
                        "up90" => new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300), Q(0, y0 + 400, 300) },
                        "down90" => new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, -300), Q(0, y0 + 400, -300) },
                        _ => new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 612.13, 212.13), Q(0, y0 + 612.13, 212.13) },
                    };
                    if (foldRev) fold = fold.Reverse().ToArray();
                    var nm = N(main);
                    var fp = new FoldedPlate(new Plane(main[0], nm), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id; x.AddFold(PF(main, T)); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (edgeRev) (a, b) = (b, a);
                    var nf = N(fold);
                    double triple = (b - a).CrossProduct(nf).DotProduct(nm);
                    x = R(fp); x.ExtendBy(PF(fold, T), mid, a, b, RF); x.WriteToDb();
                    var v = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.ToArray();
                    var all = main.Concat(fold).ToArray();
                    double ex = 0;
                    foreach (var q in v)
                    {
                        ex = Math.Max(ex, Math.Max(all.Min(p => p.y) - T - q.y, q.y - all.Max(p => p.y) - T));
                        ex = Math.Max(ex, Math.Max(all.Min(p => p.z) - T - q.z, q.z - all.Max(p => p.z) - T));
                    }
                    var rel = R(fp).GetAllFoldRelations()[0];
                    o.Add($"main{(mainRev ? "-" : "+")} {shape,-6} fold{(foldRev ? "R" : "F")} edge{(edgeRev ? "R" : "F")} triple={Math.Sign(triple),2} bulge={ex,6:F1} {(ex < 1 ? "OK " : "BAD")} ang={rel.Angle * 180 / Math.PI:F0}");
                }
                catch (Exception e) { o.Add($"main{mainRev} {shape} {foldRev} {edgeRev} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Bend / justification probe 9: L plate (main z=0 y 0..400, flange up at y=400), main + fold Portioning, fold
    /// winding, edge order. On the x=0 end face: main slab z range (y &lt; 300), flange slab y range (z &gt; 100), and whether the
    /// corner region (y &gt; 300, z &lt; 100) stays inside both slabs' outer limits (wrong bend = arc offset by a thickness).</summary>
    public static object FoldProbe9()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10, RF = 3;
            foreach (double pm in new[] { 0.0, 0.5, 1.0 })
            foreach (double pf in new[] { 0.0, 0.5, 1.0 })
            foreach (bool foldRev in new[] { false, true })
            foreach (bool edgeRev in new[] { false, true })
            {
                double y0 = 100000 + row++ * 2000;
                try
                {
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0) };
                    var fold = new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300), Q(0, y0 + 400, 300) };
                    if (foldRev) fold = fold.Reverse().ToArray();
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = pm; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (edgeRev) (a, b) = (b, a);
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = pf;
                    x = R(fp); x.ExtendBy(ff, mid, a, b, RF); x.WriteToDb();
                    var v = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Where(q => Math.Abs(q.x) < 0.01).Select(q => (y: q.y - y0, z: q.z)).ToList();
                    var ms = v.Where(q => q.y < 300).ToList(); var fs = v.Where(q => q.z > 100).ToList(); var cr = v.Where(q => q.y > 300 && q.z < 100).ToList();
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    double bad = Math.Max(Math.Max(mz0 - cr.Min(q => q.z), cr.Max(q => q.y) - fy1), 0);
                    var fl = R(fp).GetAllFolds();
                    o.Add($"pm={pm} pf={pf} fold{(foldRev ? "R" : "F")} edge{(edgeRev ? "R" : "F")} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} corner z>={cr.Min(q => q.z):F1} y<={cr.Max(q => q.y):F1} | {(bad < 0.5 ? "OK " : "BAD")} {bad:F1} | portion read {fl[0].Portioning}/{fl[^1].Portioning} rel just={R(fp).GetAllFoldRelations()[0].Justification}");
                }
                catch (Exception e) { o.Add($"pm={pm} pf={pf} {foldRev} {edgeRev} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Probe 10, strict corner check. L: main y 0..400 at z 0, flange at y=400 going up (+z) or down (-z).
    /// Variants: main normal +z/-z, main Portioning 0/1, fold winding, ExtendBy edge order. Measured on the x=300 section:
    /// main slab z range (at y 100), flange slab y range (at |z| 200); corner vertices must not pass the main's outer face
    /// (the one away from the flange) nor the flange's outer face (the one away from the main).</summary>
    public static object FoldProbe10()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10, RF = 3;
            foreach (int dir in new[] { 1, -1 })
            foreach (bool mainRev in new[] { false, true })
            foreach (double pm in new[] { 0.0, 1.0 })
            foreach (bool foldRev in new[] { false, true })
            foreach (bool edgeRev in new[] { false, true })
            {
                double y0 = 200000 + row++ * 2000;
                string name = $"{(dir > 0 ? "up  " : "down")} main{(mainRev ? "-z" : "+z")} pm{pm} fold{(foldRev ? "R" : "F")} edge{(edgeRev ? "R" : "F")}";
                try
                {
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0) };
                    if (mainRev) main = main.Reverse().ToArray();
                    var fold = new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300 * dir), Q(0, y0 + 400, 300 * dir) };
                    if (foldRev) fold = fold.Reverse().ToArray();
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = pm; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (edgeRev) (a, b) = (b, a);
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = 0;
                    x = R(fp); x.ExtendBy(ff, mid, a, b, RF); x.WriteToDb();
                    var body = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Select(q => (x: q.x, y: q.y - y0, z: q.z)).ToList();
                    var v = body.Where(q => Math.Abs(q.x) < 0.01).ToList();   // end face x = 0
                    var ms = v.Where(q => q.y < 250).ToList(); var fs = v.Where(q => Math.Abs(q.z) > 150).ToList(); var cr = v.Where(q => q.y > 250 && Math.Abs(q.z) < 150).ToList();
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    double mainOuter = dir > 0 ? mz0 : mz1;    // face away from the flange
                    double over1 = dir > 0 ? mainOuter - cr.Min(q => q.z) : cr.Max(q => q.z) - mainOuter;
                    double over2 = cr.Max(q => q.y) - fy1;     // flange outer face = max y (away from main)
                    double bad = Math.Max(Math.Max(over1, over2), 0);
                    var rel = R(fp).GetAllFoldRelations()[0];
                    o.Add($"{name} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} | {(bad < 0.5 ? "OK " : "BAD")} {bad,5:F1} | ang={rel.Angle * 180 / Math.PI:F0} rad={rel.Radius:F0}");
                }
                catch (Exception e) { o.Add($"{name} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    public static object FoldProbe11()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10, RF = 3;
            foreach (int dir in new[] { -1 })
            foreach (bool mainRev in new[] { false })
            foreach (double pm in new[] { 0.0 })
            foreach (double pf in new[] { 0.0, 0.5, 1.0 })
            foreach (double rfac in new[] { 3.0, 1.0 })
            foreach (bool foldRev in new[] { false, true })
            foreach (bool edgeRev in new[] { false, true })
            {
                double y0 = 300000 + row++ * 2000;
                string name = $"pf{pf} rf{rfac} {(dir > 0 ? "up  " : "down")} main{(mainRev ? "-z" : "+z")} pm{pm} fold{(foldRev ? "R" : "F")} edge{(edgeRev ? "R" : "F")}";
                try
                {
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0) };
                    if (mainRev) main = main.Reverse().ToArray();
                    var fold = new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300 * dir), Q(0, y0 + 400, 300 * dir) };
                    if (foldRev) fold = fold.Reverse().ToArray();
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = pm; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (edgeRev) (a, b) = (b, a);
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = pf;
                    x = R(fp); x.ExtendBy(ff, mid, a, b, rfac); x.WriteToDb();
                    var body = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Select(q => (x: q.x, y: q.y - y0, z: q.z)).ToList();
                    var v = body.Where(q => Math.Abs(q.x) < 0.01).ToList();   // end face x = 0
                    var ms = v.Where(q => q.y < 250).ToList(); var fs = v.Where(q => Math.Abs(q.z) > 150).ToList(); var cr = v.Where(q => q.y > 250 && Math.Abs(q.z) < 150).ToList();
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    double mainOuter = dir > 0 ? mz0 : mz1;    // face away from the flange
                    double over1 = dir > 0 ? mainOuter - cr.Min(q => q.z) : cr.Max(q => q.z) - mainOuter;
                    double over2 = cr.Max(q => q.y) - fy1;     // flange outer face = max y (away from main)
                    double bad = Math.Max(Math.Max(over1, over2), 0);
                    var rel = R(fp).GetAllFoldRelations()[0];
                    o.Add($"{name} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} | {(bad < 0.5 ? "OK " : "BAD")} {bad,5:F1} | ang={rel.Angle * 180 / Math.PI:F0} rad={rel.Radius:F0}");
                }
                catch (Exception e) { o.Add($"{name} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    public static object FoldProbe12()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10, RF = 3;
            foreach (int dir in new[] { 1, -1 })
            foreach (bool mainRev in new[] { false })
            foreach (double pm in new[] { 0.0 })
            foreach (double pf in new[] { 0.0, 1.0 })
            foreach (double rfac in new[] { 3.0 })
            foreach (bool foldRev in new[] { false, true })
            foreach (bool edgeRev in new[] { false, true })
            {
                double y0 = 400000 + row++ * 2000;
                string name = $"pf{pf} rf{rfac} {(dir > 0 ? "up  " : "down")} main{(mainRev ? "-z" : "+z")} pm{pm} fold{(foldRev ? "R" : "F")} edge{(edgeRev ? "R" : "F")}";
                try
                {
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0) };
                    if (mainRev) main = main.Reverse().ToArray();
                    var fold = new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300 * dir), Q(0, y0 + 400, 300 * dir) };
                    if (foldRev) fold = fold.Reverse().ToArray();
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = pm; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (edgeRev) (a, b) = (b, a);
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = pf;
                    x = R(fp); x.ExtendBy(ff, mid, a, b, rfac); x.WriteToDb();
                    var body = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Select(q => (x: q.x, y: q.y - y0, z: q.z)).ToList();
                    var v = body.Where(q => Math.Abs(q.x) < 0.01).ToList();   // end face x = 0
                    var ms = v.Where(q => q.y < 250).ToList(); var fs = v.Where(q => Math.Abs(q.z) > 150).ToList(); var cr = v.Where(q => q.y > 250 && Math.Abs(q.z) < 150).ToList();
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    double mainOuter = dir > 0 ? mz0 : mz1;    // face away from the flange
                    double over1 = dir > 0 ? mainOuter - cr.Min(q => q.z) : cr.Max(q => q.z) - mainOuter;
                    double over2 = cr.Max(q => q.y) - fy1;     // flange outer face = max y (away from main)
                    double bad = Math.Max(Math.Max(over1, over2), 0);
                    var rel = R(fp).GetAllFoldRelations()[0];
                    o.Add($"{name} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} | {(bad < 0.5 ? "OK " : "BAD")} {bad,5:F1} | corner " + string.Join(" ", cr.Select(q => (Math.Round(q.y, 1), Math.Round(q.z, 1))).Distinct().OrderBy(q => q.Item1).ThenBy(q => q.Item2).Select(q => $"({q.Item1},{q.Item2})")));
                }
                catch (Exception e) { o.Add($"{name} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Probe 13: relation setters opened by their own ObjectId (Justification 0/0.5/1, Radius) on an inside bend
    /// (down flange, main thickness below = inside) and an outside bend (up flange), radius factor 3.</summary>
    public static object FoldProbe13()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10;
            foreach (int dir in new[] { 1, -1 })
            foreach (bool foldRev in new[] { false, true })
            foreach (bool edgeRev in new[] { false, true })
            foreach (double rj in new[] { -1.0, 0.0, 0.5, 1.0 })
            {
                double y0 = 500000 + row++ * 2000;
                string name = $"{(dir > 0 ? "up  " : "down")} fold{(foldRev ? "R" : "F")} edge{(edgeRev ? "R" : "F")} relJust={(rj < 0 ? "-" : rj.ToString())}";
                try
                {
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400, 0), Q(0, y0 + 400, 0) };
                    var fold = new[] { Q(0, y0 + 400, 0), Q(600, y0 + 400, 0), Q(600, y0 + 400, 300 * dir), Q(0, y0 + 400, 300 * dir) };
                    if (foldRev) fold = fold.Reverse().ToArray();
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = 0; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(0, y0 + 400, 0); var b = Q(600, y0 + 400, 0); if (edgeRev) (a, b) = (b, a);
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = 0;
                    x = R(fp); x.ExtendBy(ff, mid, a, b, 3); x.WriteToDb();
                    string before = "";
                    if (rj >= 0)
                    {
                        var rel0 = R(fp).GetAllFoldRelations()[0];
                        before = $"read {rel0.Justification}->";
                        var rel = (PlateFoldRelation)DatabaseManager.Open(rel0.GetObjectId(), FilerObject.eOpenMode.kNormal);
                        rel.Justification = rj; rel.WriteToDb();
                        x = R(fp); x.Update(); x.WriteToDb();
                    }
                    var v = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Where(q => Math.Abs(q.x) < 0.01).Select(q => (y: q.y - y0, z: q.z)).ToList();
                    var ms = v.Where(q => q.y < 250).ToList(); var fs = v.Where(q => Math.Abs(q.z) > 150).ToList(); var cr = v.Where(q => q.y > 250 && Math.Abs(q.z) < 150).ToList();
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    // envelope of the ideal sharp L: y <= fy1, z within [min(mz0, flange z range), max(...)]; overshoot = corner leaving it
                    double zlo = dir > 0 ? mz0 : -1e9, zhi = dir > 0 ? 1e9 : mz1;
                    double bad = Math.Max(0, Math.Max(cr.Max(q => q.y) - fy1, Math.Max(zlo - cr.Min(q => q.z), cr.Max(q => q.z) - zhi)));
                    bool consistent = dir > 0 ? (mz1 <= 0.01 ? fy0 >= 399.9 : fy1 <= 400.1) : (mz1 <= 0.01 ? fy1 <= 400.1 : fy0 >= 399.9);
                    var relA = R(fp).GetAllFoldRelations()[0];
                    o.Add($"{name} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} {(consistent ? "same-side" : "MIXED    ")} | {(bad < 0.5 ? "OK " : "BAD")} {bad,5:F1} | {before}{relA.Justification} rad={relA.Radius:F0}");
                }
                catch (Exception e) { o.Add($"{name} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Probe 14: (a) dump a native folded plate's fold Portioning / normals / relation justification;
    /// (b) reproduce "thickness inside the bend" via the API with polygons trimmed back from the shared line (as native does).</summary>
    public static object FoldProbe14(string nativeHandle)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static string V(Vector3d v) => $"({v.x:0.##},{v.y:0.##},{v.z:0.##})";
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            foreach (var id in all)
                if (DatabaseManager.Open(id) is FoldedPlate nf && nf.Handle == nativeHandle)
                {
                    foreach (var f in nf.GetAllFolds())
                    {
                        f.GetBaseContourPolygon(0, out Point3d[] c);
                        o.Add($"native fold {f.Id} portion={f.Portioning} normal={V(f.Normal)} polyNewell={V(N(c))}");
                    }
                    foreach (var r in nf.GetAllFoldRelations()) o.Add($"native rel {r.DriverPlate.Id}->{r.DrivenPlate.Id} ang={r.Angle * 180 / Math.PI:F0} rad={r.Radius} just={r.Justification}");
                }
            // (b) L up, thickness inside (main thickness +z): main ref z=0 y 0..400-trim, flange ref y=400 z trim..300
            int row = 0; const double T = 10;
            foreach (double rf in new[] { 1.0, 3.0 })
            foreach (double pm in new[] { 0.0, 1.0 })
            foreach (bool mainRev in new[] { false, true })
            foreach (bool foldRev in new[] { false, true })
            foreach (string edge in new[] { "driverF", "driverR", "sharpF", "sharpR" })
            {
                double y0 = 700000 + row++ * 2000; double tr = T;
                string name = $"rf{rf} pm{pm} main{(mainRev ? "R" : "F")} fold{(foldRev ? "R" : "F")} {edge}";
                try
                {
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400 - tr, 0), Q(0, y0 + 400 - tr, 0) };
                    if (mainRev) main = main.Reverse().ToArray();
                    var fold = new[] { Q(0, y0 + 400, tr), Q(600, y0 + 400, tr), Q(600, y0 + 400, 300), Q(0, y0 + 400, 300) };
                    if (foldRev) fold = fold.Reverse().ToArray();
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = pm; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    Point3d a, b;
                    if (edge.StartsWith("driver")) { a = Q(0, y0 + 400 - tr, 0); b = Q(600, y0 + 400 - tr, 0); } else { a = Q(0, y0 + 400, 0); b = Q(600, y0 + 400, 0); }
                    if (edge.EndsWith("R")) (a, b) = (b, a);
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = 0;
                    x = R(fp); int rid = x.ExtendBy(ff, mid, a, b, rf); x.WriteToDb();
                    var v = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Where(q => Math.Abs(q.x) < 0.01).Select(q => (y: q.y - y0, z: q.z)).ToList();
                    var ms = v.Where(q => q.y < 250).ToList(); var fs = v.Where(q => q.z > 150).ToList(); var cr = v.Where(q => q.y > 250 && q.z < 150).ToList();
                    if (ms.Count == 0 || fs.Count == 0 || cr.Count == 0) { o.Add($"{name} ret={rid} incomplete body ({v.Count} verts)"); continue; }
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    // wanted: main z 0..10, flange y 390..400, sharp outer corner (400, 0): body inside y<=400, z>=0
                    bool want = Math.Abs(mz0) < 0.01 && Math.Abs(mz1 - T) < 0.01 && Math.Abs(fy0 - (400 - T)) < 0.01 && Math.Abs(fy1 - 400) < 0.01;
                    double bad = Math.Max(0, Math.Max(cr.Max(q => q.y) - 400, -cr.Min(q => q.z)));
                    bool gap = !cr.Any(q => q.y > 395 && q.z < 15);   // body reaches the corner (no hole)
                    var rel = R(fp).GetAllFoldRelations();
                    o.Add($"{name} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} {(want ? "WANTED" : "other ")} | {(bad < 0.5 && want ? "OK " : "BAD")} over={bad:F1} | rel={rel.Length} {(rel.Length > 0 ? $"rad={rel[0].Radius:F0} just={rel[0].Justification}" : "")}");
                }
                catch (Exception e) { o.Add($"{name} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Probe 15: rebuild the user's native folded plate (handle given) with the API from its own fold polygons,
    /// portions and order, trying ExtendBy edge variants; compare the body vertex set with the native body.</summary>
    public static object FoldProbe15(string nativeHandle)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static HashSet<string> Body(FoldedPlate fp, Vector3d shift) => fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices
            .Select(q => $"{Math.Round(q.x - shift.x, 1)},{Math.Round(q.y - shift.y, 1)},{Math.Round(q.z - shift.z, 1)}").ToHashSet();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            FoldedPlate nat = null;
            foreach (var id in all) if (DatabaseManager.Open(id) is FoldedPlate f && f.Handle == nativeHandle) nat = f;
            if (nat == null) return "native not found";
            var nbody = Body(nat, new Vector3d(0, 0, 0));
            var folds = nat.GetAllFolds().ToDictionary(f => f.Id);
            var polys = folds.ToDictionary(k => k.Key, k => { k.Value.GetBaseContourPolygon(0, out Point3d[] c); return c; });
            var rels = nat.GetAllFoldRelations().Select(r => (drv: r.DriverPlate.Id, drn: r.DrivenPlate.Id, rad: r.Radius)).ToList();
            o.Add($"native main={nat.MainFoldId} verts={nbody.Count} rels=" + string.Join(" ", rels.Select(r => $"{r.drv}->{r.drn} r{r.rad}")));
            double T = nat.Thickness;
            // shared line for each relation: the two polygon edges closest to each other -> candidate edge points
            (Point3d a, Point3d b) EdgeOf(Point3d[] pg, Point3d[] other)
            {
                double best = 1e18; (Point3d, Point3d) e = default;
                for (int i = 0; i < pg.Length; i++)
                {
                    var a = pg[i]; var b = pg[(i + 1) % pg.Length];
                    double d = other.Min(q => Math.Min(q.DistanceTo(a), q.DistanceTo(b)));
                    var m = new Point3d((a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2);
                    d = other.Select((q, j) => { var c = other[(j + 1) % other.Length]; return new Point3d((q.x + c.x) / 2, (q.y + c.y) / 2, (q.z + c.z) / 2).DistanceTo(m); }).Min();
                    if (d < best) { best = d; e = (a, b); }
                }
                return e;
            }
            int row = 0;
            foreach (string mode in new[] { "drvEdgeF", "drvEdgeR", "drnEdgeF", "drnEdgeR" })
            foreach (bool useFactor in new[] { true, false })
            {
                var shift = new Vector3d(0, 900000 + row++ * 3000, 0);
                try
                {
                    Point3d S(Point3d q) => q + shift;
                    var mp = polys[nat.MainFoldId].Select(S).ToArray(); var mfd = folds[nat.MainFoldId];
                    var fp = new FoldedPlate(new Plane(mp[0], mfd.Normal), mp[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var m = new PlateFold(new Plane(mp[0], mfd.Normal), mp, T); m.Portioning = mfd.Portioning; x.AddFold(m); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var map = new Dictionary<int, int> { [nat.MainFoldId] = mid };
                    var pending = rels.ToList();
                    while (pending.Count > 0)
                    {
                        var r = pending.First(q => map.ContainsKey(q.drv)); pending.Remove(r);
                        var dp = polys[r.drv]; var np = polys[r.drn]; var nf = folds[r.drn];
                        var (a, b) = mode.StartsWith("drv") ? EdgeOf(dp, np) : EdgeOf(np, dp);
                        if (mode.EndsWith("R")) (a, b) = (b, a);
                        var pf = new PlateFold(new Plane(S(np[0]), nf.Normal), np.Select(S).ToArray(), T); pf.Portioning = nf.Portioning;
                        x = R(fp);
                        int nid = useFactor ? x.ExtendBy(pf, map[r.drv], S(a), S(b), r.rad / T) : x.ExtendBy(pf, map[r.drv], S(a), S(b));
                        x.WriteToDb(); map[r.drn] = nid;
                    }
                    var body = Body(R(fp), shift);
                    int miss = nbody.Count(v => !body.Contains(v)), extra = body.Count(v => !nbody.Contains(v));
                    o.Add($"{mode} factor={useFactor} | verts {body.Count} missing {miss} extra {extra} {(miss == 0 && extra == 0 ? "MATCH" : "")} rad=" + string.Join(",", R(fp).GetAllFoldRelations().Select(q => q.Radius)));
                }
                catch (Exception e) { o.Add($"{mode} {useFactor} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    public static object FoldProbe16(string nativeHandle)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        static HashSet<string> Body(FoldedPlate fp, Vector3d shift) => fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices
            .Select(q => $"{Math.Round(q.x - shift.x, 1)},{Math.Round(q.y - shift.y, 1)},{Math.Round(q.z - shift.z, 1)}").ToHashSet();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            FoldedPlate nat = null;
            foreach (var id in all) if (DatabaseManager.Open(id) is FoldedPlate f && f.Handle == nativeHandle) nat = f;
            if (nat == null) return "native not found";
            var nbody = Body(nat, new Vector3d(0, 0, 0));
            var folds = nat.GetAllFolds().ToDictionary(f => f.Id);
            var polys = folds.ToDictionary(k => k.Key, k => { k.Value.GetBaseContourPolygon(0, out Point3d[] c); return c; });
            var rels = nat.GetAllFoldRelations().Select(r => (drv: r.DriverPlate.Id, drn: r.DrivenPlate.Id, rad: r.Radius, just: r.Justification)).ToList();
            o.Add($"native main={nat.MainFoldId} verts={nbody.Count} rels=" + string.Join(" ", rels.Select(r => $"{r.drv}->{r.drn} r{r.rad}")));
            double T = nat.Thickness;
            // shared line for each relation: the two polygon edges closest to each other -> candidate edge points
            (Point3d a, Point3d b) EdgeOf(Point3d[] pg, Point3d[] other)
            {
                double best = 1e18; (Point3d, Point3d) e = default;
                for (int i = 0; i < pg.Length; i++)
                {
                    var a = pg[i]; var b = pg[(i + 1) % pg.Length];
                    double d = other.Min(q => Math.Min(q.DistanceTo(a), q.DistanceTo(b)));
                    var m = new Point3d((a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2);
                    d = other.Select((q, j) => { var c = other[(j + 1) % other.Length]; return new Point3d((q.x + c.x) / 2, (q.y + c.y) / 2, (q.z + c.z) / 2).DistanceTo(m); }).Min();
                    if (d < best) { best = d; e = (a, b); }
                }
                return e;
            }
            int row = 0;
            foreach (string mode in new[] { "drvEdgeF", "drvEdgeR", "drnEdgeF", "drnEdgeR" })
            foreach (bool useFactor in new[] { true })
            foreach (int jm in new[] { 0, 1, 2 })
            {
                var shift = new Vector3d(0, 950000 + row++ * 3000, 0);
                try
                {
                    Point3d S(Point3d q) => q + shift;
                    var mp = polys[nat.MainFoldId].Select(S).ToArray(); var mfd = folds[nat.MainFoldId];
                    var fp = new FoldedPlate(new Plane(mp[0], mfd.Normal), mp[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var m = new PlateFold(new Plane(mp[0], mfd.Normal), mp, T); m.Portioning = mfd.Portioning; x.AddFold(m); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var map = new Dictionary<int, int> { [nat.MainFoldId] = mid };
                    var pending = rels.ToList();
                    while (pending.Count > 0)
                    {
                        var r = pending.First(q => map.ContainsKey(q.drv)); pending.Remove(r);
                        var dp = polys[r.drv]; var np = polys[r.drn]; var nf = folds[r.drn];
                        var (a, b) = mode.StartsWith("drv") ? EdgeOf(dp, np) : EdgeOf(np, dp);
                        if (mode.EndsWith("R")) (a, b) = (b, a);
                        var pf = new PlateFold(new Plane(S(np[0]), nf.Normal), np.Select(S).ToArray(), T); pf.Portioning = nf.Portioning;
                        x = R(fp);
                        int nid = useFactor ? x.ExtendBy(pf, map[r.drv], S(a), S(b), r.rad / T) : x.ExtendBy(pf, map[r.drv], S(a), S(b));
                        x.WriteToDb(); map[r.drn] = nid;
                        if (jm > 0)
                        {
                            var rr = R(fp).GetAllFoldRelations().First(q => q.DrivenPlate.Id == nid);
                            var ro = (PlateFoldRelation)DatabaseManager.Open(rr.GetObjectId(), FilerObject.eOpenMode.kNormal);
                            ro.Justification = jm == 1 ? r.just : 1 - r.just; ro.WriteToDb();
                            x = R(fp); x.Update(); x.WriteToDb();
                        }
                    }
                    var body = Body(R(fp), shift);
                    int miss = nbody.Count(v => !body.Contains(v)), extra = body.Count(v => !nbody.Contains(v));
                    o.Add($"{mode} relJust={(jm == 0 ? "auto" : jm == 1 ? "native" : "inverse")} | verts {body.Count} missing {miss} extra {extra} {(miss == 0 && extra == 0 ? "MATCH" : "")} rad=" + string.Join(",", R(fp).GetAllFoldRelations().Select(q => q.Radius)));
                }
                catch (Exception e) { o.Add($"{mode} {useFactor} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Probe 17: join flat plates with FoldedPlate.CreateFoldedPlate (the API behind the native "create folded plate"
    /// from two plates), using the user's setup (base +z thickness, up flange, down flange). Full exception text on failure;
    /// on success compare the body with the native plate (handle) shifted.</summary>
    public static object FoldProbe17(string nativeHandle)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        Plate Pl(Point3d[] q, double t) { var p = new Plate(new Plane(q[0], N(q)), q, t); p.WriteToDb(); return p; }
        static HashSet<string> Body(Plate fp, double dy) => fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices
            .Select(q => $"{Math.Round(q.x, 1)},{Math.Round(q.y - dy, 1)},{Math.Round(q.z, 1)}").ToHashSet();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            HashSet<string> nb = null;
            foreach (var id in all) if (DatabaseManager.Open(id) is FoldedPlate f && f.Handle == nativeHandle) nb = Body(f, 0);
            int row = 0;
            foreach (int fid in new[] { 0, -1 })
            foreach (int method in new[] { -1, 0, 1, 2 })
            foreach (string pick in new[] { "near", "onEdge" })
            {
                double dy = 1000000 + row++ * 3000; string name = $"fid{fid} m{method} {pick}";
                try
                {
                    var b = Pl(new[] { Q(0, dy, 0), Q(600, dy, 0), Q(600, dy + 400, 0), Q(0, dy + 400, 0) }, 10);
                    var u = Pl(new[] { Q(0, dy + 400, 0), Q(600, dy + 400, 0), Q(600, dy + 400, 300), Q(0, dy + 400, 300) }, 10);
                    var d = Pl(new[] { Q(600, dy, 0), Q(0, dy, 0), Q(0, dy, -200), Q(600, dy, -200) }, 10);
                    Point3d p1 = pick == "near" ? Q(300, dy + 380, 0) : Q(300, dy + 400, 0), p2 = pick == "near" ? Q(300, dy + 400, 20) : Q(300, dy + 400, 0);
                    var bo = (Plate)DatabaseManager.Open(b.GetObjectId(), FilerObject.eOpenMode.kNormal); var uo = (Plate)DatabaseManager.Open(u.GetObjectId(), FilerObject.eOpenMode.kNormal);
                    Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] feats;
                    var fp = method < 0 ? FoldedPlate.CreateFoldedPlate(bo, uo, p1, p2, fid, fid, out feats) : FoldedPlate.CreateFoldedPlate(bo, uo, p1, p2, fid, fid, out feats, method);
                    if (fp == null) { o.Add($"{name} -> null"); continue; }
                    string step1 = $"fp {fp.Handle} folds={fp.GetAllFolds().Length}";
                    var fpo = (FoldedPlate)DatabaseManager.Open(fp.GetObjectId(), FilerObject.eOpenMode.kNormal); var dO = (Plate)DatabaseManager.Open(d.GetObjectId(), FilerObject.eOpenMode.kNormal);
                    int bf = fpo.GetFold(Q(300, dy + 200, 0))?.Id ?? fid;
                    Point3d p3 = pick == "near" ? Q(300, dy + 20, 0) : Q(300, dy, 0), p4 = pick == "near" ? Q(300, dy, -20) : Q(300, dy, 0);
                    var fp2 = method < 0 ? FoldedPlate.CreateFoldedPlate(fpo, dO, p3, p4, bf, fid, out feats) : FoldedPlate.CreateFoldedPlate(fpo, dO, p3, p4, bf, fid, out feats, method);
                    var fin = (FoldedPlate)DatabaseManager.Open((fp2 ?? fp).GetObjectId());
                    var body = Body(fin, dy);
                    int miss = nb == null ? -1 : nb.Count(v => !body.Contains(v)), extra = nb == null ? -1 : body.Count(v => !nb.Contains(v));
                    o.Add($"{name} | {step1} | second {(fp2 == null ? "null" : fp2.Handle)} folds={fin.GetAllFolds().Length} rels={fin.GetAllFoldRelations().Length} | vs native missing {miss} extra {extra} {(miss == 0 && extra == 0 ? "MATCH" : "")} rad=" + string.Join(",", fin.GetAllFoldRelations().Select(r => r.Radius)));
                }
                catch (Exception e) { o.Add($"{name} ERR {e.GetType().Name} {e.Message} @ {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Probe 18: thickness-inside L (main z 0..10 wanted, flange y 390..400 wanted, sharp outer corner (400,0)).
    /// Native trims each polygon back from the corner. Sweep trim (mm) x radius factor for the combos that worked at rf1;
    /// report overshoot and the inner/outer arc radii measured from the x=0 profile.</summary>
    public static object FoldProbe18()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10;
            foreach (string combo in new[] { "pm0 mainR foldR", "pm1 mainF foldR" })
            foreach (double trimK in new[] { 0.0, 1.0, 2.0, -1.0 })   // -1 = trim = radius factor x T
            foreach (double rf in new[] { 1.0, 2.0, 3.0 })
            {
                double y0 = 1200000 + row++ * 2000; double tr = trimK < 0 ? rf * T : trimK * T;
                string name = $"{combo} trim={tr,3} rf={rf}";
                try
                {
                    double pm = combo.StartsWith("pm1") ? 1 : 0; bool mainRev = combo.Contains("mainR");
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400 - tr, 0), Q(0, y0 + 400 - tr, 0) };
                    if (mainRev) main = main.Reverse().ToArray();
                    var fold = new[] { Q(0, y0 + 400, 300), Q(600, y0 + 400, 300), Q(600, y0 + 400, tr), Q(0, y0 + 400, tr) };   // foldR
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = pm; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(600, y0 + 400 - tr, 0); var b = Q(0, y0 + 400 - tr, 0);   // driver edge, reversed
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = 0;
                    x = R(fp); x.ExtendBy(ff, mid, a, b, rf); x.WriteToDb();
                    var v = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Where(q => Math.Abs(q.x) < 0.01).Select(q => (y: q.y - y0, z: q.z)).ToList();
                    var ms = v.Where(q => q.y < 200).ToList(); var fs = v.Where(q => q.z > 200).ToList(); var cr = v.Where(q => q.y > 200 && q.z < 200).ToList();
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    double over = Math.Max(0, Math.Max(cr.Max(q => q.y) - fy1, mz0 - cr.Min(q => q.z)));
                    // arcs: points strictly inside the corner box, split by distance to the outer corner (fy1, mz0)
                    var arc = cr.Where(q => q.y < fy1 - 0.05 && q.y > 200 && q.z > mz0 + 0.05 && q.z < 200).ToList();
                    string radii = "";
                    if (arc.Count > 0)
                    {
                        // centre of curvature lies at (fy1 - Ro, mz0 + Ro) for the outer arc; estimate Ro from points far from the inner faces
                        var outerPts = arc.Where(q => q.y > fy0 - 0.05 || q.z < mz1 + 0.05).ToList();
                        double Ro = arc.Max(q => Math.Max(fy1 - q.y, q.z - mz0));
                        radii = $"arcbox {fy1 - arc.Min(q => q.y):F1} x {arc.Max(q => q.z) - mz0:F1}";
                    }
                    bool want = Math.Abs(mz0) < 0.01 && Math.Abs(mz1 - T) < 0.01 && Math.Abs(fy0 - (400 - T)) < 0.01 && Math.Abs(fy1 - 400) < 0.01;
                    var rel = R(fp).GetAllFoldRelations()[0];
                    o.Add($"{name} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} {(want ? "WANTED" : "other ")} | {(over < 0.5 && want ? "OK " : "BAD")} over={over:F1} | {radii} | rel rad={rel.Radius:F0} just={rel.Justification}");
                }
                catch (Exception e) { o.Add($"{name} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    public static object FoldProbe19()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        Point3d Q(double x, double y, double z) => new(x, y, z);
        Vector3d N(Point3d[] q) { double nx = 0, ny = 0, nz = 0; for (int i = 0; i < q.Length; i++) { var a = q[i]; var b = q[(i + 1) % q.Length]; nx += (a.y - b.y) * (a.z + b.z); ny += (a.z - b.z) * (a.x + b.x); nz += (a.x - b.x) * (a.y + b.y); } var v = new Vector3d(nx, ny, nz); v.Normalize(); return v; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0; const double T = 10;
            foreach (string combo in new[] { "pm0 mainR foldR", "pm1 mainF foldR" })
            foreach (double trimK in new[] { 0.0, 1.0 })   // -1 = trim = radius factor x T
            foreach (double rf in new[] { 2.0, 3.0 })
            foreach (int how in new[] { 0, 1 })
            {
                double y0 = 1300000 + row++ * 2000; double tr = trimK < 0 ? rf * T : trimK * T;
                string name = $"{combo} trim={tr,3} rad={rf * T} via {(how == 0 ? "relObj" : "relObj+ExtendDefault")}";
                try
                {
                    double pm = combo.StartsWith("pm1") ? 1 : 0; bool mainRev = combo.Contains("mainR");
                    var main = new[] { Q(0, y0, 0), Q(600, y0, 0), Q(600, y0 + 400 - tr, 0), Q(0, y0 + 400 - tr, 0) };
                    if (mainRev) main = main.Reverse().ToArray();
                    var fold = new[] { Q(0, y0 + 400, 300), Q(600, y0 + 400, 300), Q(600, y0 + 400, tr), Q(0, y0 + 400, tr) };   // foldR
                    var fp = new FoldedPlate(new Plane(main[0], N(main)), main[0], 100, 100, T); fp.WriteToDb();
                    var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
                    var mf = new PlateFold(new Plane(main[0], N(main)), main, T); mf.Portioning = pm; x.AddFold(mf); x.WriteToDb();
                    x = R(fp); int mid = x.GetAllFolds().Select(f => f.Id).First(i => i != dummy); x.MainFoldId = mid; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
                    var a = Q(600, y0 + 400 - tr, 0); var b = Q(0, y0 + 400 - tr, 0);   // driver edge, reversed
                    var ff = new PlateFold(new Plane(fold[0], N(fold)), fold, T); ff.Portioning = 0;
                    x = R(fp); x.ExtendBy(ff, mid, a, b, 1.0); x.WriteToDb();
                    var rr = R(fp).GetAllFoldRelations()[0];
                    var ro = (PlateFoldRelation)DatabaseManager.Open(rr.GetObjectId(), FilerObject.eOpenMode.kNormal);
                    ro.Radius = rf * T; ro.WriteToDb();
                    if (how == 1) { x = R(fp); x.Update(); x.WriteToDb(); }
                    var v = R(fp).GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.Where(q => Math.Abs(q.x) < 0.01).Select(q => (y: q.y - y0, z: q.z)).ToList();
                    var ms = v.Where(q => q.y < 200).ToList(); var fs = v.Where(q => q.z > 200).ToList(); var cr = v.Where(q => q.y > 200 && q.z < 200).ToList();
                    double mz0 = ms.Min(q => q.z), mz1 = ms.Max(q => q.z), fy0 = fs.Min(q => q.y), fy1 = fs.Max(q => q.y);
                    double over = Math.Max(0, Math.Max(cr.Max(q => q.y) - fy1, mz0 - cr.Min(q => q.z)));
                    // arcs: points strictly inside the corner box, split by distance to the outer corner (fy1, mz0)
                    var arc = cr.Where(q => q.y < fy1 - 0.05 && q.y > 200 && q.z > mz0 + 0.05 && q.z < 200).ToList();
                    string radii = "";
                    if (arc.Count > 0)
                    {
                        // centre of curvature lies at (fy1 - Ro, mz0 + Ro) for the outer arc; estimate Ro from points far from the inner faces
                        var outerPts = arc.Where(q => q.y > fy0 - 0.05 || q.z < mz1 + 0.05).ToList();
                        double Ro = arc.Max(q => Math.Max(fy1 - q.y, q.z - mz0));
                        radii = $"arcbox {fy1 - arc.Min(q => q.y):F1} x {arc.Max(q => q.z) - mz0:F1}";
                    }
                    bool want = Math.Abs(mz0) < 0.01 && Math.Abs(mz1 - T) < 0.01 && Math.Abs(fy0 - (400 - T)) < 0.01 && Math.Abs(fy1 - 400) < 0.01;
                    var rel = R(fp).GetAllFoldRelations()[0];
                    o.Add($"{name} | main z {mz0:F0}..{mz1:F0} flange y {fy0:F0}..{fy1:F0} {(want ? "WANTED" : "other ")} | {(over < 0.5 && want ? "OK " : "BAD")} over={over:F1} | {radii} | rel rad={rel.Radius:F0} just={rel.Justification}");
                }
                catch (Exception e) { o.Add($"{name} ERR {e.Message}"); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Probe 20: set the bend radius of every relation of an existing folded plate (opened by its own id), then Update.</summary>
    public static object FoldSetRadius(string handle, double radius)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            foreach (var id in all)
            {
                if (DatabaseManager.Open(id) is not FoldedPlate fp || fp.Handle != handle) continue;
                foreach (var r in fp.GetAllFoldRelations())
                {
                    var ro = (PlateFoldRelation)DatabaseManager.Open(r.GetObjectId(), FilerObject.eOpenMode.kNormal);
                    double before = ro.Radius; ro.Radius = radius; ro.WriteToDb();
                    o.Add($"rel {ro.Handle}: {before} -> set {radius} -> read {((PlateFoldRelation)DatabaseManager.Open(r.GetObjectId())).Radius}");
                }
                var x = (FoldedPlate)DatabaseManager.Open(fp.GetObjectId(), FilerObject.eOpenMode.kNormal); x.Update(); x.WriteToDb();
                o.Add("after update: " + string.Join(",", ((FoldedPlate)DatabaseManager.Open(fp.GetObjectId())).GetAllFoldRelations().Select(q => q.Radius)));
            }
            access.Commit();
        }
        return o;
    }
}
#endif

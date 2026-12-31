using System.Text;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AsLiveLink.Contracts;

namespace AsLiveLink.Server;

/// <summary>2026-11-23 (user: a component that creates an AutoCAD block in AS with a custom name, block objects and a
/// block origin; a list of insertion points copies the block to every point, oriented by a matching list of normals).
/// Block.ToAS. The definition (BlockTableRecord) is tagged {c = component, i = -1, h = geometry hash}; each insertion
/// is a BlockReference in model space tagged like Curve.ToAS entities {c, i, h}, so delete / Bake / Disable / colour /
/// highlight work through the CadCurveSync paths. Geometry inside the definition is moved so the block origin is (0,0,0)
/// and drawn ByBlock on layer 0, so the reference's colour (link colour 30 / ByLayer after Bake) shows.
/// A changed geometry redefines the block in place (insertions keep their handles); a changed point / normal / rotation
/// rebuilds that insertion only.</summary>
public static class BlockSync
{
    public sealed class Insert
    {
        public int Index { get; set; }
        public double[] Point { get; set; }
        public double[] Normal { get; set; }
        public double Rotation { get; set; }       // degrees about the normal
    }
    public sealed class Request
    {
        public string ComponentId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Layer { get; set; }
        public double[] Origin { get; set; }
        public CadCurveSync.Item[] Geometry { get; set; } = Array.Empty<CadCurveSync.Item>();
        public Insert[] Items { get; set; } = Array.Empty<Insert>();
        /// <summary>2026-12-03 (user: a block made in the AS drawing, holding real AS objects, picked by name). True =
        /// insert the existing definition 'Name' as it is: no geometry, the definition is never changed, deleted or untagged.</summary>
        public bool Existing { get; set; }
    }

    static string H(object o) => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o))))[..16];
    static Point3d P(double[] a) => new(a[0], a[1], a[2]);

    /// <summary>2026-12-17 fix (user, slope points turned 90°): the start X axis was the AutoCAD arbitrary-axis rule, which
    /// switches from Y×N (≈ world +X) to Z×N (≈ world −Y) once |Nx| or |Ny| ≥ 1/64 (≈0.9° tilt, ~1.6% slope), so every
    /// insertion on a steeper normal jumped 90°. Canvas rotations are angles from world X, so the start X axis is now world X
    /// projected onto the plane; only when the normal is (almost) ±X — no projection — the arbitrary-axis rule is kept.</summary>
    internal static Vector3d StartX(Vector3d z)
    {
        var x = Vector3d.XAxis - z * Vector3d.XAxis.DotProduct(z);
        return x.Length > 1e-6 ? x.GetNormal() : ArbitraryX(z);
    }

    static Vector3d ArbitraryX(Vector3d z) => (Math.Abs(z.X) < 1.0 / 64 && Math.Abs(z.Y) < 1.0 / 64 ? Vector3d.YAxis.CrossProduct(z) : Vector3d.ZAxis.CrossProduct(z)).GetNormal();

    static Vector3d Z(double[] normal) => (normal == null ? Vector3d.ZAxis : new Vector3d(normal[0], normal[1], normal[2])).GetNormal();

    /// <summary>True when StartX differs from the pre-fix arbitrary-axis X: the hash gets a marker so insertions / copies
    /// made before the fix are rebuilt once; unaffected ones (flat, normal ±X) keep their hash and handles.</summary>
    internal static bool AxisChanged(double[] normal) { var z = Z(normal); return !StartX(z).IsEqualTo(ArbitraryX(z), new Tolerance(1e-9, 1e-9)); }

    /// <summary>Block plane at p: Z = normal, X = world X projected onto the plane (StartX), then turned by rot degrees about Z.</summary>
    internal static Matrix3d Placement(double[] p, double[] normal, double rotDeg)
    {
        var z = Z(normal);
        var x = StartX(z).RotateBy(rotDeg * Math.PI / 180, z);
        var y = z.CrossProduct(x).GetNormal();
        return Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, P(p), x, y, z);
    }

    static (ObjectId id, BlockTableRecord r) Owned(Transaction tr, Database db, string comp)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        foreach (ObjectId id in bt)
        {
            var r = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
            if (r.IsLayout || r.IsAnonymous) continue;
            var t = CadCurveSync.ReadTag(r);
            if (t != null && t.C == comp && t.I == -1) return (id, r);
        }
        return (ObjectId.Null, null);
    }

    public static SyncResult Sync(Request req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        var name = (req.Name ?? "").Trim();
        try { SymbolUtilityServices.ValidateSymbolName(name, false); }
        catch { throw new RpcException(ErrorCodes.Rejected, $"block name '{name}' is not a valid AutoCAD name (no < > / \\ \" : ; ? * | , = `)"); }
        if (name.StartsWith("*")) throw new RpcException(ErrorCodes.Rejected, "block name must not start with *");
        if (!req.Existing && (req.Geometry == null || req.Geometry.Length == 0)) throw new RpcException(ErrorCodes.Rejected, "block geometry is empty");
        var org = req.Origin ?? new double[] { 0, 0, 0 };
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var results = new List<ItemResult>(); int deleted = 0; var oldOwned = ObjectId.Null;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            CadCurveSync.EnsureApp(tr, db);
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            // a. the definition
            var (defId, def) = Owned(tr, db, req.ComponentId);
            bool redefined = false;
            if (req.Existing)
            {
                if (!bt.Has(name)) { tr.Abort(); throw new RpcException(ErrorCodes.Rejected, $"block '{name}' not found in the Advance Steel drawing"); }
                var ex0 = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
                if (ex0.IsLayout || ex0.IsAnonymous || ex0.IsFromExternalReference || ex0.IsDependent) { tr.Abort(); throw new RpcException(ErrorCodes.Rejected, $"'{name}' is not an ordinary block (layout / anonymous / xref)"); }
                var t0 = CadCurveSync.ReadTag(ex0);
                if (t0 != null && t0.I == -1 && t0.C != req.ComponentId) { tr.Abort(); throw new RpcException(ErrorCodes.Rejected, $"block '{name}' is managed by another Block.ToAS component; pick another block"); }
                if (def != null && def.ObjectId != ex0.ObjectId)
                {   // this component used to send a Rhino block: let its old definition go once no insertion uses it
                    def.UpgradeOpen(); def.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, CadCurveSync.App));
                    oldOwned = def.ObjectId;
                }
                else if (def != null && t0?.C == req.ComponentId)
                {   // the same block was sent from Rhino before: from now on it is an ordinary block, never redefined
                    def.UpgradeOpen(); def.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, CadCurveSync.App));
                }
                defId = ex0.ObjectId; def = ex0;
            }
            else if (bt.Has(name))
            {
                var other = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
                if (other.ObjectId != defId)
                {
                    var t = CadCurveSync.ReadTag(other);
                    tr.Abort();
                    throw new RpcException(ErrorCodes.Rejected, t != null && t.I == -1
                        ? $"block name '{name}' is already used by another Block.ToAS component; choose another name"
                        : $"block name '{name}' already exists in the drawing (not made by this component); choose another name");
                }
            }
            var defHash = H(new { g = req.Geometry, o = org });
            if (req.Existing) { }
            else if (def == null)
            {
                bt.UpgradeOpen();
                def = new BlockTableRecord { Name = name, Origin = Point3d.Origin };
                defId = bt.Add(def); tr.AddNewlyCreatedDBObject(def, true);
                redefined = true;
            }
            else
            {
                def.UpgradeOpen();
                if (def.Name != name) def.Name = name;
                var old = CadCurveSync.ReadTag(def);
                if (old?.H != defHash)
                {
                    foreach (ObjectId e in def) ((Entity)tr.GetObject(e, OpenMode.ForWrite)).Erase();
                    redefined = true;
                }
            }
            if (redefined)
            {
                var toOrigin = Matrix3d.Displacement(Point3d.Origin - P(org));
                int gi = 0;
                foreach (var g in req.Geometry)
                {
                    Entity e;
                    try { e = CadCurveSync.Build(g); }
                    catch (Exception ex) { tr.Abort(); throw new RpcException(ErrorCodes.Rejected, $"block geometry {gi + 1}: {(ex is Autodesk.AutoCAD.Runtime.Exception ae ? "AutoCAD refused the curve (" + ae.ErrorStatus + ")" : ex.Message)}"); }
                    e.SetDatabaseDefaults(db);
                    e.TransformBy(toOrigin);
                    e.Layer = "0"; e.ColorIndex = 0;   // ByBlock: the insertion's colour shows
                    def.AppendEntity(e); tr.AddNewlyCreatedDBObject(e, true);
                    gi++;
                }
                CadCurveSync.WriteTag(def, req.ComponentId, -1, defHash);
            }
            // b. insertions
            var layer = string.IsNullOrWhiteSpace(req.Layer) ? "0" : req.Layer.Trim();
            try { SymbolUtilityServices.ValidateSymbolName(layer, false); } catch { tr.Abort(); throw new RpcException(ErrorCodes.Rejected, $"layer '{layer}' is not a valid AutoCAD name"); }
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(layer)) { lt.UpgradeOpen(); var lr = new LayerTableRecord { Name = layer }; lt.Add(lr); tr.AddNewlyCreatedDBObject(lr, true); }
            var mine = CadCurveSync.Tagged(tr, db, req.ComponentId, OpenMode.ForRead).GroupBy(x => x.t.I).ToDictionary(g => g.Key, g => g.ToList());
            var wanted = req.Items.Select(i => i.Index).ToHashSet();
            foreach (var kv in mine.Where(k => !wanted.Contains(k.Key)))
                foreach (var x in kv.Value) { x.e.UpgradeOpen(); x.e.Erase(); deleted++; }
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            foreach (var it in req.Items.OrderBy(i => i.Index))
            {
                var r = new ItemResult { Index = it.Index };
                try
                {
                    if (it.Point?.Length != 3) throw new Exception("insertion point must be x,y,z");
                    if (it.Normal != null && (it.Normal.Length != 3 || Math.Sqrt(it.Normal.Sum(v => v * v)) < 1e-9)) throw new Exception("normal must be a non-zero vector");
                    var h = AxisChanged(it.Normal) ? H(new { it.Point, it.Normal, it.Rotation, layer, ax = 2 }) : H(new { it.Point, it.Normal, it.Rotation, layer });
                    if (mine.TryGetValue(it.Index, out var ex))
                    {
                        if (ex.Count == 1 && ex[0].t.H == h && ex[0].e is BlockReference br0 && br0.BlockTableRecord == defId)
                        {
                            r.Status = redefined ? "updated" : "unchanged"; r.Handle = br0.Handle.ToString();
                            if (redefined) { br0.UpgradeOpen(); br0.RecordGraphicsModified(true); }
                            results.Add(r); continue;
                        }
                        foreach (var x in ex) { x.e.UpgradeOpen(); x.e.Erase(); }
                        r.Status = "updated";
                    }
                    else r.Status = "created";
                    var br = new BlockReference(Point3d.Origin, defId);
                    br.SetDatabaseDefaults(db);
                    br.BlockTransform = Placement(it.Point, it.Normal, it.Rotation);
                    br.Layer = layer;
                    ms.AppendEntity(br); tr.AddNewlyCreatedDBObject(br, true);
                    CadCurveSync.WriteTag(br, req.ComponentId, it.Index, h);
                    r.Handle = br.Handle.ToString();
                }
                catch (Exception ex2)
                {
                    r.Status = "failed"; r.Error = ex2.Message;
                    SpikeLog.Write($"BLOCK item {it.Index} failed: {ex2.Message}");
                }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                tr.Abort();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                deleted = 0;
            }
            else
            {
                if (!oldOwned.IsNull)
                {
                    var od = (BlockTableRecord)tr.GetObject(oldOwned, OpenMode.ForWrite);
                    if (od.GetBlockReferenceIds(true, true).Count == 0) od.Erase();
                }
                tr.Commit();
            }
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }

    /// <summary>After CadCurveSync.ForComponent: delete = erase the component's definition when no insertion is left
    /// (baked insertions keep it); bake = untag the definition so it becomes an ordinary block.</summary>
    public static int Definitions(string comp, bool delete)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database; int n = 0;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (!rat.Has(CadCurveSync.App)) { tr.Commit(); return 0; }
            var (id, def) = Owned(tr, db, comp);
            if (def != null)
            {
                def.UpgradeOpen();
                if (delete && def.GetBlockReferenceIds(true, true).Count == 0) def.Erase();
                else def.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, CadCurveSync.App));
                n++;
            }
            tr.Commit();
        }
        return n;
    }

    /// <summary>cad.blocks.list: ordinary block definitions in the drawing (for AS.BlockList). managedBy = the Block.ToAS
    /// component that owns it (a block sent from Rhino), null for blocks made in AS; asObjects = AS objects inside.</summary>
    public static object List()
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var items = new List<object>();
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId id in bt)
            {
                var r = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (r.IsLayout || r.IsAnonymous || r.IsFromExternalReference || r.IsDependent || r.Name.StartsWith("*")) continue;
                int n = 0, asObj = 0;
                foreach (ObjectId e in r) { n++; if (e.ObjectClass.DxfName.StartsWith("ADVANCE", StringComparison.OrdinalIgnoreCase) || e.ObjectClass.Name.StartsWith("Ast", StringComparison.Ordinal)) asObj++; }
                var t = CadCurveSync.ReadTag(r);
                items.Add(new { name = r.Name, entities = n, asObjects = asObj, managedBy = t != null && t.I == -1 ? t.C : null });
            }
            tr.Commit();
        }
        return new { items };
    }

#if ASLL_PROBES
    /// <summary>debug.block.make (tests): new block 'name' (base point 0,0,0) holding deep clones of the model-space
    /// objects 'handles'; the originals are erased, like the BLOCK command.</summary>
    public static object DebugMake(string name, string[] handles)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
            var def = new BlockTableRecord { Name = name, Origin = Point3d.Origin };
            var defId = bt.Add(def); tr.AddNewlyCreatedDBObject(def, true);
            var ids = new ObjectIdCollection();
            foreach (var h in handles) ids.Add(db.GetObjectId(false, new Handle(Convert.ToInt64(h, 16)), 0));
            tr.Commit();
            string how = "deepclone";
            try { using var map = new IdMapping(); db.DeepCloneObjects(ids, defId, map, false); }
            catch (Exception ex1)
            {   // AS objects refuse DeepCloneObjects into a block: fall back to Clone + AppendEntity
                how = "clone (deepclone: " + ex1.Message + ")";
                using var trc = db.TransactionManager.StartTransaction();
                var dd = (BlockTableRecord)trc.GetObject(defId, OpenMode.ForWrite);
                foreach (ObjectId i in ids) { var c = (Entity)((Entity)trc.GetObject(i, OpenMode.ForRead)).Clone(); dd.AppendEntity(c); trc.AddNewlyCreatedDBObject(c, true); }
                trc.Commit();
            }
            using var tr2 = db.TransactionManager.StartTransaction();
            int n = 0;
            foreach (ObjectId i in ids) { ((Entity)tr2.GetObject(i, OpenMode.ForWrite)).Erase(); n++; }
            var d2 = (BlockTableRecord)tr2.GetObject(defId, OpenMode.ForRead);
            var kinds = new List<string>(); foreach (ObjectId e in d2) kinds.Add(e.ObjectClass.Name);
            tr2.Commit();
            return new { name, moved = n, kinds, how };
        }
    }
#endif

    /// <summary>cad.blocks.read: insertions (by handle) and definitions (by name), for tests and checks.</summary>
    public static object Read(string[] handles, string[] names)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var refs = new List<object>(); var defs = new List<object>();
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            foreach (var hs in handles ?? Array.Empty<string>())
            {
                if (!long.TryParse(hs?.Trim(), System.Globalization.NumberStyles.HexNumber, null, out var v) || !db.TryGetObjectId(new Handle(v), out var oid) || oid.IsNull || oid.IsErased) { refs.Add(null); continue; }
                if (tr.GetObject(oid, OpenMode.ForRead) is not BlockReference br) { refs.Add(null); continue; }
                var m = br.BlockTransform;
                Extents3d? ext = null; try { ext = br.GeometricExtents; } catch { }
                refs.Add(new
                {
                    handle = br.Handle.ToString(), block = br.Name, layer = br.Layer, color = br.ColorIndex, linkedTo = CadCurveSync.ReadTag(br)?.C,
                    position = new[] { br.Position.X, br.Position.Y, br.Position.Z },
                    xAxis = new[] { m.CoordinateSystem3d.Xaxis.X, m.CoordinateSystem3d.Xaxis.Y, m.CoordinateSystem3d.Xaxis.Z },
                    zAxis = new[] { m.CoordinateSystem3d.Zaxis.X, m.CoordinateSystem3d.Zaxis.Y, m.CoordinateSystem3d.Zaxis.Z },
                    min = ext == null ? null : new[] { ext.Value.MinPoint.X, ext.Value.MinPoint.Y, ext.Value.MinPoint.Z },
                    max = ext == null ? null : new[] { ext.Value.MaxPoint.X, ext.Value.MaxPoint.Y, ext.Value.MaxPoint.Z },
                });
            }
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (var nm in names ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(nm) || !bt.Has(nm)) { defs.Add(new { name = nm, exists = false }); continue; }
                var r = (BlockTableRecord)tr.GetObject(bt[nm], OpenMode.ForRead);
                int k = 0; var cls = new List<string>(); foreach (ObjectId e in r) { k++; cls.Add(e.ObjectClass.Name + "/" + e.ObjectClass.DxfName); }
                defs.Add(new { name = nm, exists = true, entities = k, classes = cls, references = r.GetBlockReferenceIds(true, true).Count, linkedTo = CadCurveSync.ReadTag(r)?.C });
            }
            tr.Commit();
        }
        return new { refs, defs };
    }
}

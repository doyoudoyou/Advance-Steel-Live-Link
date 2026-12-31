using System.Threading;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;

namespace AsLiveLink.Server;

/// <summary>FoldedPlate.ByPolygons: one Advance Steel folded plate per item from planar polygons. Polygon 0 is the main
/// plate; every later polygon must have one edge lying on an edge of an earlier polygon (the fold line).
/// Measured (probe debug.fold2-5, 2026-11-21):
/// - FoldedPlate ctor only makes a rectangle; a polygon main plate = AddFold(polygon) + MainFoldId = it + RemoveFold(dummy).
///   SetPolygonContour on the FoldedPlate / on fold 0 is silently ignored.
/// - ExtendBy(fold, idOfFoldToConnectTo, edgeStart, edgeEnd[, radiusFactor]) returns the new fold id. The bend radius read
///   back is radiusFactor x thickness (factor 1 default; 0.5 still gave 1 x thickness). The fold angle comes from the polygon.
/// - A fold may cover only part of the driver edge; branches (two folds on one plate) work.
/// - Bend side: correct only with consistent orientation (fold runs the shared edge opposite to its driver, ExtendBy edge in
///   the driver's direction); the server reorients folds, so the user's polyline direction does not matter.
/// Any change rebuilds the folded plate (new handle), like Plate.ByPolygon.</summary>
static class LetExt { public static void Let<T>(this T x, Action<T> a) where T : class { if (x != null) a(x); } }

public static class FoldedPlateSync
{
    const double Tol = 0.1; // mm, edge contact tolerance

    static byte[] TagBytes(string comp, int idx, string hash) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = idx, h = hash }));

    static string F(double x) => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    static string Hash(FoldedPlateItem it) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join("/", it.Polygons.Select(p => string.Join(";", p.Select(v => string.Join(",", v.Select(F)))))) + "|" + F(it.Thickness) + "|" + F(it.RadiusFactor) + "|j" + F(it.Justification) + SyncEngine.PropsHash(it.Properties))))[..16];

    static Point3d P(double[] v) => new(v[0], v[1], v[2]);

    static double[][] Normalize(double[][] pts)
    {
        var l = pts.ToList();
        if (l.Count > 1 && D(l[0], l[^1]) < 1e-6) l.RemoveAt(l.Count - 1);
        return l.ToArray();
    }
    static double D(double[] a, double[] b) => Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2) + Math.Pow(a[2] - b[2], 2));

    /// <summary>Distance from p to segment ab.</summary>
    static double SegDist(double[] p, double[] a, double[] b)
    {
        double[] ab = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, ap = { p[0] - a[0], p[1] - a[1], p[2] - a[2] };
        double L2 = ab[0] * ab[0] + ab[1] * ab[1] + ab[2] * ab[2];
        double t = L2 < 1e-12 ? 0 : Math.Clamp((ap[0] * ab[0] + ap[1] * ab[1] + ap[2] * ab[2]) / L2, 0, 1);
        return D(p, new[] { a[0] + t * ab[0], a[1] + t * ab[1], a[2] + t * ab[2] });
    }

    /// <summary>For polygon k: first (earlier polygon j, shared segment a->b in polygon j's traversal direction, whether
    /// polygon k traverses it the same way). Polygons must be normalised (oriented) in order.</summary>
    static (int j, double[] a, double[] b, bool sameDir)? Contact(double[][][] polys, int k)
    {
        var pk = polys[k];
        for (int j = 0; j < k; j++)
            for (int e = 0; e < pk.Length; e++)
            {
                var a = pk[e]; var b = pk[(e + 1) % pk.Length];
                var pj = polys[j];
                for (int f = 0; f < pj.Length; f++)
                {
                    var c = pj[f]; var d = pj[(f + 1) % pj.Length];
                    if (SegDist(a, c, d) <= Tol && SegDist(b, c, d) <= Tol && D(a, b) > 1)
                    {
                        double[] cd = { d[0] - c[0], d[1] - c[1], d[2] - c[2] }, ab = { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
                        bool same = cd[0] * ab[0] + cd[1] * ab[1] + cd[2] * ab[2] > 0;
                        return same ? (j, a, b, true) : (j, b, a, false);
                    }
                }
            }
        return null;
    }

    static void Validate(FoldedPlateSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var it in req.Items)
        {
            if (!seen.Add(it.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {it.Index}");
            if (it.Polygons == null || it.Polygons.Length < 2) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: needs at least 2 polygons (main plate + one fold)");
            if (!(it.Thickness > 0) || !double.IsFinite(it.Thickness)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: thickness must be > 0");
            if (it.Justification != 0 && it.Justification != 1) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: justification must be 0 or 1 (0.5 gives a wrong bend in Advance Steel, measured)");
            if (!(it.RadiusFactor >= 0) || !double.IsFinite(it.RadiusFactor)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: radiusFactor must be >= 0 (0 = AS default)");
            for (int k = 0; k < it.Polygons.Length; k++)
            {
                var pg = it.Polygons[k];
                if (pg == null || pg.Any(v => v == null || v.Length != 3 || v.Any(x => !double.IsFinite(x))))
                    throw new RpcException(ErrorCodes.Rejected, $"item {it.Index} polygon {k}: points must be finite x,y,z triples");
                var pts = Normalize(pg);
                if (pts.Length < 3) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index} polygon {k}: needs at least 3 vertices");
                var n = PlateSync.Newell(pts); var len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (len / 2 < PlateSync.MinAreaMm2) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index} polygon {k}: area too small or degenerate");
                double worst = pts.Max(v => Math.Abs(((v[0] - pts[0][0]) * n[0] + (v[1] - pts[0][1]) * n[1] + (v[2] - pts[0][2]) * n[2]) / len));
                if (worst > PlateSync.PlanarityToleranceMm) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index} polygon {k}: not planar (max deviation {worst:F3} mm)");
            }
            SyncEngine.ValidateProps(it.Index, it.Properties);
        }
    }

    static PlateFold Fold(double[][] pts, double t)
    {
        var n = PlateSync.Newell(pts); var len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
        return new PlateFold(new Plane(P(pts[0]), new Vector3d(n[0] / len, n[1] / len, n[2] / len)), pts.Select(P).ToArray(), t);
    }

    static T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);

    static FoldedPlate Build(FoldedPlateItem it)
    {
        var polys = it.Polygons.Select(Normalize).ToArray();
        // Justification (measured, debug.fold9, 36 cases): AS draws the bend arc correctly only when every fold has
        // Portioning 0 (thickness on the -normal side) and the polygons are consistently oriented. So the thickness side is
        // chosen by orienting the main polygon: justification 1 = thickness on the side the user's main polyline normal
        // points to, 0 = the other side. 0.5 gives a wrong bend in AS and is rejected in Validate.
        if (it.Justification >= 0.5) polys[0] = polys[0].Reverse().ToArray();
        // contacts first, so a bad input fails before anything is written. Measured (debug.fold8, 24 cases): AS bends the
        // right way only when the fold polygon runs along the shared edge opposite to its driver (consistent orientation, as
        // in a closed mesh) and ExtendBy gets the edge in the driver's direction. Reverse fold polygons as needed.
        var contacts = new (int j, double[] a, double[] b, bool sameDir)[polys.Length];
        for (int k = 1; k < polys.Length; k++)
        {
            contacts[k] = Contact(polys, k) ?? throw new Exception($"polygon {k} has no edge lying on an edge of an earlier polygon (tolerance {Tol} mm); order the polygons so each one touches one before it");
            if (contacts[k].sameDir) polys[k] = polys[k].Reverse().ToArray();
        }
        // main plate: dummy rectangle -> add the polygon -> make it main -> remove the dummy
        var m = polys[0]; var n0 = PlateSync.Newell(m); var l0 = Math.Sqrt(n0[0] * n0[0] + n0[1] * n0[1] + n0[2] * n0[2]);
        var fp = new FoldedPlate(new Plane(P(m[0]), new Vector3d(n0[0] / l0, n0[1] / l0, n0[2] / l0)), P(m[0]), 100, 100, it.Thickness);
        var oid = fp.WriteToDb();
        if (oid == null || oid.IsNull()) throw new Exception("WriteToDb returned null ObjectId");
        var x = R(fp); int dummy = x.GetAllFolds()[0].Id;
        var mainFold = Fold(m, it.Thickness); mainFold.Portioning = 0; x.AddFold(mainFold); x.WriteToDb();
        x = R(fp); int main = x.GetAllFolds().Select(f => f.Id).First(id => id != dummy);
        x.MainFoldId = main; x.RemoveFold(x.GetFold(dummy)); x.WriteToDb();
        var ids = new int[polys.Length]; ids[0] = main;
        for (int k = 1; k < polys.Length; k++)
        {
            var (j, a, b, _) = contacts[k];
            x = R(fp);
            var fk = Fold(polys[k], it.Thickness); fk.Portioning = 0;
            int id = it.RadiusFactor > 0 ? x.ExtendBy(fk, ids[j], P(a), P(b), it.RadiusFactor) : x.ExtendBy(fk, ids[j], P(a), P(b));
            x.WriteToDb();
            if (id < 0 || R(fp).GetAllFolds().Length != k + 1) throw new Exception($"Advance Steel did not add polygon {k} as a fold (ExtendBy returned {id})");
            ids[k] = id;
        }
        return R(fp);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Native path (2026-11-22). ExtendBy draws a wrong bend arc when the thickness is on the inside of a bend and the radius
    // is above the thickness (probes debug.fold9-19); AS's own command "Folded plate connect" (_AstM4FoldedPlateConnect)
    // gets it right and its relation radius can be set afterwards. So: build one flat plate per polygon (consistently
    // oriented, thickness on the +normal side), then for each fold run the native command with two typed pick points
    // (centroid of the driver polygon, centroid of the new polygon) seen along the bisector of the two normals, with only
    // those objects isolated; then set every relation radius, tag the folded plate.
    // ---------------------------------------------------------------------------------------------------------------
    public const string ConnectCommand = "_AstM4FoldedPlateConnect";
    static string Fi(double x) => x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
    static string Pt(double[] v) => $"{Fi(v[0])},{Fi(v[1])},{Fi(v[2])}";
    static double[] Centroid(double[][] p)
    {
        // area centroid of a planar polygon (fan from vertex 0)
        double ax = 0, ay = 0, az = 0, at = 0;
        for (int i = 1; i + 1 < p.Length; i++)
        {
            double[] u = { p[i][0] - p[0][0], p[i][1] - p[0][1], p[i][2] - p[0][2] }, w = { p[i + 1][0] - p[0][0], p[i + 1][1] - p[0][1], p[i + 1][2] - p[0][2] };
            double cx = u[1] * w[2] - u[2] * w[1], cy = u[2] * w[0] - u[0] * w[2], cz = u[0] * w[1] - u[1] * w[0];
            double a = Math.Sqrt(cx * cx + cy * cy + cz * cz) / 2;
            ax += a * (p[0][0] + p[i][0] + p[i + 1][0]) / 3; ay += a * (p[0][1] + p[i][1] + p[i + 1][1]) / 3; az += a * (p[0][2] + p[i][2] + p[i + 1][2]) / 3; at += a;
        }
        return new[] { ax / at, ay / at, az / at };
    }
    static double[] Unit(double[] n) { var l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); return new[] { n[0] / l, n[1] / l, n[2] / l }; }

    record Prepared(FoldedPlateItem Item, string Hash, bool Replaces, double[][][] Polys, (int j, double[] a, double[] b, bool sameDir)[] Contacts);

    static double[][][] Orient(FoldedPlateItem it, out (int j, double[] a, double[] b, bool sameDir)[] contacts)
    {
        var polys = it.Polygons.Select(Normalize).ToArray();
        if (it.Justification < 0.5) polys[0] = polys[0].Reverse().ToArray();   // 1 = thickness on the main polyline's normal side
        contacts = new (int, double[], double[], bool)[polys.Length];
        for (int k = 1; k < polys.Length; k++)
        {
            contacts[k] = Contact(polys, k) ?? throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: polygon {k} has no edge lying on an edge of an earlier polygon (tolerance {Tol} mm); order the polygons so each one touches one before it");
            if (contacts[k].sameDir) polys[k] = polys[k].Reverse().ToArray();   // consistent orientation = same sheet side
        }
        return polys;
    }

    public static async Task<SyncResult> Sync(FoldedPlateSyncRequest req, Func<Func<object>, Task<object>> onMain)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        Validate(req);
        var prepared = req.Items.Select(it => { var pol = Orient(it, out var c); return (it, pol, c); }).ToList();   // throws before touching AS
        var results = new Dictionary<int, ItemResult>();
        var plan = (Tuple<List<Prepared>, int>)await onMain(() =>
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            var work = new List<Prepared>(); int deleted = 0;
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                var ex = SyncEngine.TaggedByIndex(req.ComponentId);
                var want = req.Items.ToDictionary(i => i.Index);
                foreach (var (idx, t) in ex) if (!want.ContainsKey(idx)) { DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal)?.DelFromDb(); deleted++; }
                foreach (var (it, pol, c) in prepared)
                {
                    var h = Hash(it);
                    if (ex.TryGetValue(it.Index, out var t) && t.Hash == h && DatabaseManager.Open(t.Id) is FoldedPlate)
                    { results[it.Index] = new ItemResult { Index = it.Index, Status = "unchanged", Handle = t.Id.Handle }; continue; }
                    bool rep = ex.ContainsKey(it.Index);
                    if (rep) DatabaseManager.Open(ex[it.Index].Id, FilerObject.eOpenMode.kNormal)?.DelFromDb();
                    work.Add(new Prepared(it, h, rep, pol, c));
                }
                access.Commit();
            }
            return Tuple.Create(work, deleted);
        });
        foreach (var w in plan.Item1)
        {
            var r = new ItemResult { Index = w.Item.Index };
            try { r.Handle = await BuildNative(req.ComponentId, w, onMain); r.Status = w.Replaces ? "updated" : "created"; }
            catch (Exception ex) { r.Status = "failed"; r.Error = ex.Message; SpikeLog.Write($"FOLDED item {w.Item.Index} failed: {ex.Message}"); }
            results[w.Item.Index] = r;
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = req.Items.Select(i => results[i.Index]).ToArray(), Deleted = plan.Item2 };
    }

    static async Task WaitIdle(Func<Func<object>, Task<object>> onMain, int maxMs = 20000)
    {
        int quiet = 0;
        for (int t = 0; t < maxMs && quiet < 3; t += 40)
        {
            var st = (string)await onMain(() => Convert.ToString(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CMDNAMES")) + "|" + Convert.ToString(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CMDACTIVE")));
            quiet = st == "|0" ? quiet + 1 : 0;
            if (quiet < 3) await Task.Delay(40);
        }
        if (quiet < 3) throw new RpcException(ErrorCodes.Rejected, "Advance Steel stayed busy (a command is running); finish it and recompute");
    }

    static Task Send(Func<Func<object>, Task<object>> onMain, string s) => onMain(() => { Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument.SendStringToExecute(s, true, false, false); return null; });

    /// <summary>Queued strings run only when AS gets back to its command loop. 1.0: a marker (setvar USERI5 n) is queued
    /// right after the string; it runs only after the string has finished, so we wait exactly until then (before: a fixed
    /// 600 ms "did a command start" poll, which fast commands always ran into: every step took ~690 ms). USERI5 is restored.</summary>
    static int marker;
    static async Task SendAndWait(Func<Func<object>, Task<object>> onMain, string s)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int n = 10000 + (Interlocked.Increment(ref marker) % 20000);
        var old = await onMain(() => Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("USERI5"));
        await Send(onMain, s.TrimEnd() + " " + $"(setvar \"USERI5\" {n}) ");
        bool seen = false;
        for (int t = 0; t < 30000; t += 25)
        {
            var v = await onMain(() => Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("USERI5"));
            if (Convert.ToInt32(v) == n) { seen = true; break; }
            await Task.Delay(25);
        }
        if (!seen) SpikeLog.Write($"FOLDED marker {n} not seen after 30 s");
        await WaitIdle(onMain);
        await onMain(() => { Autodesk.AutoCAD.ApplicationServices.Application.SetSystemVariable("USERI5", old); return null; });
        SpikeLog.Write($"FOLDED   {sw.ElapsedMilliseconds,5} ms  {s.Trim().Substring(0, Math.Min(50, s.Trim().Length))}");
    }

    static async Task<string> BuildNative(string comp, Prepared w, Func<Func<object>, Task<object>> onMain)
    {
        var it = w.Item; var polys = w.Polys;
        await WaitIdle(onMain);
        var foldedBefore = (HashSet<string>)await onMain(() =>
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            using (doc.LockDocument()) using (var access = new DocumentAccess(null, true)) return FoldedHandles();
        });
        // a. flat plates (thickness on the +normal side, measured on Plate(plane, verts, t) with the Newell normal)
        var plates = (string[])await onMain(() =>
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            var hs = new string[polys.Length];
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                for (int k = 0; k < polys.Length; k++)
                {
                    var n = Unit(PlateSync.Newell(polys[k]));
                    var pl = new Plate(new Plane(P(polys[k][0]), new Vector3d(n[0], n[1], n[2])), polys[k].Select(P).ToArray(), it.Thickness);
                    var oid = pl.WriteToDb(); if (oid == null || oid.IsNull()) throw new Exception("WriteToDb returned null ObjectId");
                    hs[k] = pl.Handle;
                }
                access.Commit();
            }
            return hs;
        });
        string result = null;
        try
        {
            var vars = (string)await onMain(() => Convert.ToString(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("OSMODE")));
            var all = string.Join(" ", plates.Select(h => $"(handent \"{h}\")"));
            // isolate our plates, no object snaps, remember the view
            await SendAndWait(onMain, $"(progn (setvar \"TILEMODE\" 1) (setvar \"OSMODE\" 0) (command \"_.-VIEW\" \"_S\" \"ASLL_TMP\") (setq asllss (ssadd)) (foreach e (list {all}) (ssadd e asllss)) (command \"_.ISOLATEOBJECTS\" asllss \"\") (princ)) ");
            double[] lastView = null;
            for (int k = 1; k < polys.Length; k++)
            {
                var (j, _, _, _) = w.Contacts[k];
                var nj = Unit(PlateSync.Newell(polys[j])); var nk = Unit(PlateSync.Newell(polys[k]));
                var vd = Unit(new[] { nj[0] + nk[0], nj[1] + nk[1], nj[2] + nk[2] });
                var cj = Centroid(polys[j]); var ck = Centroid(polys[k]);
                var mid = new[] { (cj[0] + ck[0]) / 2, (cj[1] + ck[1]) / 2, (cj[2] + ck[2]) / 2 };
                double span = Math.Sqrt(Math.Pow(cj[0] - ck[0], 2) + Math.Pow(cj[1] - ck[1], 2) + Math.Pow(cj[2] - ck[2], 2));
                int before = (int)await onMain(() => CountRelations(foldedBefore));
                // view along the bisector of the two plate normals (both plates seen face-on enough to pick); only change it
                // when it differs from the previous one (each view change costs ~1.4 s)
                if (lastView == null || Math.Abs(lastView[0] - vd[0]) + Math.Abs(lastView[1] - vd[1]) + Math.Abs(lastView[2] - vd[2]) > 1e-6)
                { await SendAndWait(onMain, $"_.-VPOINT {Pt(vd)} _.ZOOM _E "); lastView = vd; }
                await SendAndWait(onMain, $"{ConnectCommand} {Pt(cj)} {Pt(ck)} ");
                int after = before;
                for (int t = 0; t < 3000 && after == before; t += 100) { after = (int)await onMain(() => CountRelations(foldedBefore)); if (after == before) await Task.Delay(100); }
                SpikeLog.Write($"FOLDED item {it.Index}: connect {j}->{k} picks {Pt(cj)} / {Pt(ck)} view {Pt(vd)}: relations {before} -> {after}");
                if (after != before + 1)
                {
                    var prompt = (string)await onMain(() => Convert.ToString(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("LASTPROMPT")));
                    throw new Exception($"Advance Steel did not connect polygon {k} to polygon {j} ({prompt})");
                }
            }
            // radius, properties, tag
            result = (string)await onMain(() =>
            {
                var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                using (doc.LockDocument())
                using (var access = new DocumentAccess())
                {
                    var fp = FindFolded(foldedBefore) ?? throw new Exception("no folded plate after the connections");
                    if (fp.GetAllFolds().Length != polys.Length) throw new Exception($"folded plate has {fp.GetAllFolds().Length} folds, expected {polys.Length}");
                    if (it.RadiusFactor > 0)
                    {
                        foreach (var r in fp.GetAllFoldRelations())
                        {
                            var ro = (PlateFoldRelation)DatabaseManager.Open(r.GetObjectId(), FilerObject.eOpenMode.kNormal);
                            ro.Radius = it.RadiusFactor * it.Thickness; ro.WriteToDb();
                        }
                        var x = (FoldedPlate)DatabaseManager.Open(fp.GetObjectId(), FilerObject.eOpenMode.kNormal); x.Update(); x.WriteToDb();
                    }
                    var fo = (FoldedPlate)DatabaseManager.Open(fp.GetObjectId(), FilerObject.eOpenMode.kNormal);
                    SyncEngine.ApplyProps(fo, it.Properties);
                    fo.setXData(Protocol.XDataName, TagBytes(comp, it.Index, w.Hash));
                    fo.markChanged(false); fo.WriteToDb();
                    access.Commit();
                    return fo.Handle;
                }
            });
            await SendAndWait(onMain, $"(progn (command \"_.UNISOLATEOBJECTS\") (command \"_.-VIEW\" \"_R\" \"ASLL_TMP\") (command \"_.-VIEW\" \"_D\" \"ASLL_TMP\") (setvar \"OSMODE\" {vars}) (princ)) ");
            return result;
        }
        catch
        {
            // leave AS clean: cancel, show everything again, remove what this item made
            try
            {
                await Send(onMain, "\x1b\x1b");
                await WaitIdle(onMain);
                await SendAndWait(onMain, "(progn (command \"_.UNISOLATEOBJECTS\") (princ)) ");
                await onMain(() =>
                {
                    var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                    using (doc.LockDocument())
                    using (var access = new DocumentAccess())
                    {
                        NewFolded(foldedBefore).ForEach(f => ((FilerObject)DatabaseManager.Open(f.GetObjectId(), FilerObject.eOpenMode.kNormal)).DelFromDb());
                        foreach (var h in plates)
                        {
                            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
                            foreach (var id in ids) { var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal); if (fo != null && fo.Handle == h) fo.DelFromDb(); }
                        }
                        access.Commit();
                    }
                    return null;
                });
            }
            catch (Exception ce) { SpikeLog.Write("FOLDED cleanup failed: " + ce.Message); }
            throw;
        }
    }

    /// <summary>Folded plates that were not in the model before this item started (the native command replaces the flat
    /// plates by a new FoldedPlate with new handles, measured 2026-11-22). Must run inside a DocumentAccess.</summary>
    static List<FoldedPlate> NewFolded(HashSet<string> before)
    {
        DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
        return ids.Select(id => DatabaseManager.Open(id)).OfType<FoldedPlate>().Where(f => !before.Contains(f.Handle)).ToList();
    }

    static HashSet<string> FoldedHandles()
    {
        DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
        return ids.Select(id => DatabaseManager.Open(id)).OfType<FoldedPlate>().Select(f => f.Handle).ToHashSet();
    }

    static FoldedPlate FindFolded(HashSet<string> before)
    {
        var n = NewFolded(before);
        return n.Count == 1 ? n[0] : n.Count == 0 ? null : throw new Exception($"{n.Count} new folded plates appeared (expected 1)");
    }

    static int CountRelations(HashSet<string> before)
    {
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
            return NewFolded(before).Sum(f => f.GetAllFoldRelations().Length);
    }

    /// <summary>Read back folded plates of the model (handles given or all): folds (polygon), relations (angle deg, radius).</summary>
    public static object Read(string[] handles)
    {
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<object>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
            foreach (var id in all)
            {
                if (DatabaseManager.Open(id) is not FoldedPlate fp) continue;
                if (handles != null && handles.Length > 0 && !handles.Contains(fp.Handle)) continue;
                var folds = fp.GetAllFolds().Select(f => { f.GetBaseContourPolygon(0, out Point3d[] c); return new { id = f.Id, thickness = f.Thickness, volume = Math.Round(f.Volume), polygon = c.Select(q => new[] { Math.Round(q.x, 3), Math.Round(q.y, 3), Math.Round(q.z, 3) }).ToArray() }; }).ToArray();
                var rels = fp.GetAllFoldRelations().Select(r => new { driver = r.DriverPlate.Id, driven = r.DrivenPlate.Id, angle = Math.Round(r.Angle * 180 / Math.PI, 3), radius = r.Radius }).ToArray();
                o.Add(new { handle = fp.Handle, mainFold = fp.MainFoldId, thickness = fp.Thickness, volume = Math.Round(fp.Volume), folds, relations = rels });
            }
        }
        return o;
    }
}

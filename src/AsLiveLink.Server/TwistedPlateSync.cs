using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Modelling;
using Acad = Autodesk.AutoCAD.DatabaseServices;
using AcGe = Autodesk.AutoCAD.Geometry;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AsLiveLink.Server;

/// <summary>Twisted folded plate between two curves. Advance Steel has no .NET API for it (probe 2026-11-21), so each
/// plate is made by the native command _AstM4CommCrTwistedFoldedPlate: the server draws the two curves as AutoCAD
/// entities, runs the command with (entity, point-near-start) picks, fills the command's dialog (division points,
/// thickness, justification, radius factor) through Win32, then tags the new FoldedPlate and erases the helper curves.
/// A changed input deletes the plate and makes a new one (new handle): the native object cannot be edited in place.</summary>
public static class TwistedPlateSync
{
    public const string Command = "_AstM4CommCrTwistedFoldedPlate";

    static byte[] TagBytes(string comp, int idx, string hash) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = idx, h = hash, k = "twisted" }));

    static string F(double x) => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    static string CurveKey(TwistCurve c) => c.Kind + ":" + string.Join(";", c.Points.Select(p => string.Join(",", p.Select(F))))
        + (c.Knots != null ? "|k" + string.Join(",", c.Knots.Select(F)) : "") + (c.Weights != null ? "|w" + string.Join(",", c.Weights.Select(F)) : "") + "|d" + c.Degree;

    static string Hash(TwistedPlateItem it) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", CurveKey(it.CurveA), CurveKey(it.CurveB),
            it.Divisions, F(it.Thickness), F(it.Justification), F(it.RadiusFactor)) + SyncEngine.PropsHash(it.Properties) + (string.IsNullOrWhiteSpace(it.Layer) ? "" : "|L" + it.Layer.Trim()) + (it.Flip ? "|F" : ""))))[..16];

    static void Validate(TwistedPlateSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var it in req.Items)
        {
            if (!seen.Add(it.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {it.Index}");
            foreach (var (c, n) in new[] { (it.CurveA, "curveA"), (it.CurveB, "curveB") })
            {
                if (c?.Points == null || c.Points.Length < 2 || c.Points.Any(v => v == null || v.Length != 3 || v.Any(x => !double.IsFinite(x))))
                    throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: {n} needs at least 2 finite x,y,z points");
                if (c.Kind is not ("line" or "poly" or "nurbs")) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: {n} kind must be line, poly or nurbs");
                if (c.Kind == "nurbs" && (c.Knots == null || c.Degree < 1)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: {n} nurbs needs degree and knots");
            }
            if (it.Divisions < 1 || it.Divisions > 500) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: divisions must be 1..500");
            if (!(it.Thickness > 0) || !double.IsFinite(it.Thickness)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: thickness must be > 0");
            if (!(it.Justification >= 0 && it.Justification <= 1)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: justification must be 0..1");
            if (!(it.RadiusFactor > 0) || !double.IsFinite(it.RadiusFactor)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: radiusFactor must be > 0");
            SyncEngine.ValidateProps(it.Index, it.Properties);
            if (!string.IsNullOrWhiteSpace(it.Layer))
                try { Acad.SymbolUtilityServices.ValidateSymbolName(it.Layer.Trim(), false); }
                catch { throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: '{it.Layer}' is not a valid layer name"); }
        }
    }

    record Work(TwistedPlateItem Item, string Hash, bool Replaces);

    public static async Task<SyncResult> Sync(TwistedPlateSyncRequest req, Func<Func<object>, Task<object>> onMain)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        Validate(req);
        var results = new Dictionary<int, ItemResult>();
        // 1. diff: unchanged items stay; changed and removed items lose their plate
        var plan = (Tuple<List<Work>, int>)await onMain(() =>
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            var work = new List<Work>(); int deleted = 0;
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                var ex = SyncEngine.TaggedByIndex(req.ComponentId);
                var want = req.Items.ToDictionary(i => i.Index);
                foreach (var (idx, t) in ex)
                    if (!want.ContainsKey(idx)) { DatabaseManager.Open(t.Id, FilerObject.eOpenMode.kNormal)?.DelFromDb(); deleted++; }
                foreach (var it in req.Items)
                {
                    var h = Hash(it);
                    if (ex.TryGetValue(it.Index, out var t) && t.Hash == h && DatabaseManager.Open(t.Id) is FoldedPlate)
                    { results[it.Index] = new ItemResult { Index = it.Index, Status = "unchanged", Handle = t.Id.Handle }; continue; }
                    bool rep = ex.ContainsKey(it.Index);
                    if (rep) DatabaseManager.Open(ex[it.Index].Id, FilerObject.eOpenMode.kNormal)?.DelFromDb();
                    work.Add(new Work(it, h, rep));
                }
                access.Commit();
            }
            return Tuple.Create(work, deleted);
        });
        // 2. one native command per changed item
        foreach (var w in plan.Item1)
        {
            var r = new ItemResult { Index = w.Item.Index };
            try { r.Handle = await CreateOne(req.ComponentId, w, onMain); r.Status = w.Replaces ? "updated" : "created"; }
            catch (Exception ex) { r.Status = "failed"; r.Error = ex.Message; SpikeLog.Write($"TWIST item {w.Item.Index} failed: {ex.Message}"); }
            results[w.Item.Index] = r;
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = req.Items.Select(i => results[i.Index]).ToArray(), Deleted = plan.Item2 };
    }

    static Acad.Entity MakeCurve(TwistCurve c)
    {
        AcGe.Point3d P(double[] v) => new(v[0], v[1], v[2]);
        switch (c.Kind)
        {
            case "line": return new Acad.Line(P(c.Points[0]), P(c.Points[^1]));
            case "poly":
                var pl = new Acad.Polyline3d(Acad.Poly3dType.SimplePoly, new AcGe.Point3dCollection(c.Points.Select(P).ToArray()), false);
                return pl;
            default:
                var cps = new AcGe.Point3dCollection(c.Points.Select(P).ToArray());
                var kn = new AcGe.DoubleCollection(c.Knots);
                bool rational = c.Weights != null && c.Weights.Any(x => Math.Abs(x - 1) > 1e-12);
                var wt = new AcGe.DoubleCollection(rational ? c.Weights : Array.Empty<double>());
                return new Acad.Spline(c.Degree, rational, false, false, cps, kn, wt, 1e-10, 1e-10);
        }
    }

    static async Task<string> CreateOne(string comp, Work w, Func<Func<object>, Task<object>> onMain)
    {
        var it = w.Item;
        await WaitIdle(onMain, it.Index);
        string lastLisp = null;
        // a. helper curves + current FoldedPlate set, then queue the command
        AcGe.Matrix3d? savedUcs = null;
        var prep = (Tuple<string, string, HashSet<string>>)await onMain(() =>
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (!string.IsNullOrEmpty(Convert.ToString(AcApp.GetSystemVariable("CMDNAMES"))))
                throw new RpcException(ErrorCodes.NotReady, $"Advance Steel is running a command ({AcApp.GetSystemVariable("CMDNAMES")}); finish it and recompute");
            var before = new HashSet<string>();
            using (doc.LockDocument())
            using (var access = new DocumentAccess(null, true))
            {
                DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
                foreach (var id in all) if (DatabaseManager.Open(id) is FoldedPlate fp) before.Add(fp.Handle);
            }
            string ha, hb;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var ms = (Acad.BlockTableRecord)tr.GetObject(Acad.SymbolUtilityServices.GetBlockModelSpaceId(doc.Database), Acad.OpenMode.ForWrite);
                var a = MakeCurve(it.CurveA); var b = MakeCurve(it.CurveB);
                ms.AppendEntity(a); tr.AddNewlyCreatedDBObject(a, true); ms.AppendEntity(b); tr.AddNewlyCreatedDBObject(b, true);
                ha = a.Handle.ToString(); hb = b.Handle.ToString();
                // thickness side (2026-12-13): AS orients the plate like its first facet at the picked end, flipped toward
                // the current UCS +Z (measured). Set a temporary UCS whose Z is the geometric normal
                // at the curve starts, so the result depends only on the inputs (not on the user's UCS / earlier runs).
                var nz = PlateNormal((Acad.Curve)a, (Acad.Curve)b);
                if (it.Flip) nz = -nz;
                var ed = doc.Editor;
                savedUcs = ed.CurrentUserCoordinateSystem;
                var ax = nz.GetPerpendicularVector().GetNormal(); var ay = nz.CrossProduct(ax).GetNormal();
                ed.CurrentUserCoordinateSystem = AcGe.Matrix3d.AlignCoordinateSystem(AcGe.Point3d.Origin, AcGe.Vector3d.XAxis, AcGe.Vector3d.YAxis, AcGe.Vector3d.ZAxis,
                    ((Acad.Curve)a).StartPoint, ax, ay, nz);
                tr.Commit();
            }
            // pick points are WCS; command input is read in the (temporary) UCS
            string Pt(double[] v) => $"(trans '({F(v[0])} {F(v[1])} {F(v[2])}) 0 1)";
            var lisp = $"(progn (setvar \"TILEMODE\" 1) (command \"{Command}\" (list (handent \"{ha}\") {Pt(it.CurveA.Points[0])}) (list (handent \"{hb}\") {Pt(it.CurveB.Points[0])})) (princ)) ";
            SpikeLog.Write($"TWIST item {it.Index}: curves {ha} {hb}, queue command");
            // test hook (ASLL_DEBUG only): ASLL_TWIST_DROP=1 skips the first queue once, to exercise the resend path
            if (Environment.GetEnvironmentVariable("ASLL_DEBUG") == "1" && Interlocked.Exchange(ref dropOnce, 0) == 1) SpikeLog.Write($"TWIST item {it.Index}: test hook dropped the command");
            else doc.SendStringToExecute(lisp, true, false, false);
            lastLisp = lisp;
            return Tuple.Create(ha, hb, before);
        });
        string handle = null;
        try
        {
            // b. the command's modal dialog: fill and confirm (off the main thread; the dialog pumps its own messages)
            var dlg = await Task.Run(() => Dialog.FillAndConfirm(it.Divisions, it.Thickness, it.Justification, it.RadiusFactor, TimeSpan.FromSeconds(6)));
            if (dlg == "not found")
            {
                // canvas (1 in 50 while dragging): the queued string never started the command. If AS is not inside the
                // command, wait for idle and queue it once more (the helper curves are still there).
                var busy = (string)await onMain(() => Convert.ToString(AcApp.GetSystemVariable("CMDNAMES")));
                SpikeLog.Write($"TWIST item {it.Index}: no dialog after 6 s, CMDNAMES='{busy}'");
                if (!busy.Contains("TWISTED", StringComparison.OrdinalIgnoreCase))
                {
                    await WaitIdle(onMain, it.Index);
                    await onMain(() => { AcApp.DocumentManager.MdiActiveDocument.SendStringToExecute(lastLisp, true, false, false); return null; });
                    SpikeLog.Write($"TWIST item {it.Index}: command queued again");
                }
                dlg = await Task.Run(() => Dialog.FillAndConfirm(it.Divisions, it.Thickness, it.Justification, it.RadiusFactor, TimeSpan.FromSeconds(15)));
            }
            SpikeLog.Write($"TWIST item {it.Index}: dialog {dlg}");
            if (!dlg.StartsWith("ok")) throw new RpcException(ErrorCodes.Rejected, "the twisted folded plate dialog did not appear: " + dlg + " (check that both curves can be picked and are not parallel / identical)");
            // c. wait for the command to finish
            for (int i = 0; i < 100; i++)
            {
                await Task.Delay(200);
                var busy = (string)await onMain(() => Convert.ToString(AcApp.GetSystemVariable("CMDNAMES")));
                if (string.IsNullOrEmpty(busy)) break;
                if (i == 99) throw new RpcException(ErrorCodes.Rejected, "the twisted folded plate command did not finish: " + busy);
            }
            // d. tag the new plate
            handle = (string)await onMain(() =>
            {
                var doc = AcApp.DocumentManager.MdiActiveDocument;
                using (doc.LockDocument())
                using (var access = new DocumentAccess())
                {
                    DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
                    var made = all.Select(id => DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal)).OfType<FoldedPlate>().Where(fp => !prep.Item3.Contains(fp.Handle)).ToList();
                    if (made.Count != 1) throw new RpcException(ErrorCodes.Rejected, $"expected 1 new folded plate after the command, found {made.Count} (curves may be unsuitable)");
                    var p = made[0];
                    if (it.Properties != null && it.Properties.Count > 0) SyncEngine.ApplyProps(p, it.Properties);
                    if (!string.IsNullOrWhiteSpace(it.Layer)) { EnsureLayer(doc.Database, it.Layer.Trim()); p.Layer = it.Layer.Trim(); }
                    p.setXData(Protocol.XDataName, TagBytes(comp, it.Index, w.Hash));
                    p.WriteToDb();
                    access.Commit();
                    return p.Handle;
                }
            });
        }
        catch
        {
            try { await onMain(() => { var d = AcApp.DocumentManager.MdiActiveDocument; if (!string.IsNullOrEmpty(Convert.ToString(AcApp.GetSystemVariable("CMDNAMES")))) d.SendStringToExecute("\x1b\x1b", true, false, false); return null; }); } catch { }
            throw;
        }
        finally
        {
            // e. erase the helper curves, restore the user's UCS
            try
            {
                await onMain(() =>
                {
                    var doc = AcApp.DocumentManager.MdiActiveDocument;
                    if (savedUcs is AcGe.Matrix3d su) try { doc.Editor.CurrentUserCoordinateSystem = su; } catch (Exception ex) { SpikeLog.Write("TWIST restore UCS failed: " + ex.Message); }
                    using (doc.LockDocument())
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        foreach (var h in new[] { prep.Item1, prep.Item2 })
                            if (doc.Database.TryGetObjectId(new Acad.Handle(Convert.ToInt64(h, 16)), out var oid) && !oid.IsErased)
                                tr.GetObject(oid, Acad.OpenMode.ForWrite).Erase();
                        tr.Commit();
                    }
                    return null;
                });
            }
            catch (Exception ex) { SpikeLog.Write("TWIST erase helper curves failed: " + ex.Message); }
        }
        return handle;
    }

    /// <summary>Normal of the plate at the curve starts: curveA start tangent x (curveB start - curveA start); falls
    /// back to curveB's tangent, then to tangentA x tangentB when the starts coincide.</summary>
    internal static AcGe.Vector3d PlateNormal(Acad.Curve a, Acad.Curve b)
    {
        var ta = a.GetFirstDerivative(a.StartParam); var tb = b.GetFirstDerivative(b.StartParam);
        var rung = b.StartPoint - a.StartPoint;
        foreach (var n in new[] { ta.CrossProduct(rung), tb.CrossProduct(rung), ta.CrossProduct(tb) })
            if (n.Length > 1e-9 * Math.Max(1, ta.Length * Math.Max(rung.Length, tb.Length))) return n.GetNormal();
        throw new RpcException(ErrorCodes.Rejected, "the two curves start at the same point and run in the same direction: no plate plane");
    }

    /// <summary>Create the AutoCAD layer when missing (own transaction; called inside the AS DocumentAccess).</summary>
    internal static void EnsureLayer(Acad.Database db, string name)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var lt = (Acad.LayerTable)tr.GetObject(db.LayerTableId, Acad.OpenMode.ForRead);
        if (!lt.Has(name))
        {
            lt.UpgradeOpen();
            var lr = new Acad.LayerTableRecord { Name = name }; lt.Add(lr); tr.AddNewlyCreatedDBObject(lr, true);
        }
        tr.Commit();
    }

    internal static Task WaitIdlePublic(Func<Func<object>, Task<object>> onMain) => WaitIdle(onMain, -1);
    internal static string FillDialog(int div, double thk, double just, double rad, TimeSpan timeout) => Dialog.FillAndConfirm(div, thk, just, rad, timeout);

    static int dropOnce;
    /// <summary>Debug RPC debug.twistdrop: drop the next queued command once (resend test).</summary>
    public static object ArmDrop() { Interlocked.Exchange(ref dropOnce, 1); return "armed"; }

    /// <summary>AS idle = no command and no LISP running for 3 polls in a row (the tail of the previous command's LISP can
    /// leave CMDNAMES empty for a moment while it is still reading input).</summary>
    static async Task WaitIdle(Func<Func<object>, Task<object>> onMain, int idx)
    {
        int quiet = 0;
        for (int i = 0; i < 100 && quiet < 3; i++)
        {
            var st = (string)await onMain(() => Convert.ToString(AcApp.GetSystemVariable("CMDNAMES")) + "|" + Convert.ToString(AcApp.GetSystemVariable("CMDACTIVE")));
            quiet = st == "|0" ? quiet + 1 : 0;
            if (quiet < 3) await Task.Delay(100);
        }
        if (quiet < 3) SpikeLog.Write($"TWIST item {idx}: AS not idle after 10 s");
    }

    /// <summary>Win32 handling of the command dialog (#32770 owned by this process; fields found by control id in the
    /// nested property page: 1008 division points, 1009 thickness, 1010 justification, 1099 radius factor; OK = 1).</summary>
    static class Dialog
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, StringBuilder l);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        static string Cls(IntPtr h) { var s = new StringBuilder(64); GetClassName(h, s, 64); return s.ToString(); }
        static List<IntPtr> Kids(IntPtr p) { var r = new List<IntPtr>(); EnumChildWindows(p, (h, l) => { r.Add(h); return true; }, IntPtr.Zero); return r; }
        static IntPtr Ctl(List<IntPtr> kids, int id) => kids.FirstOrDefault(k => GetDlgCtrlID(k) == id && Cls(k).Contains("Edit", StringComparison.OrdinalIgnoreCase));

        static IntPtr Find()
        {
            uint me = (uint)Environment.ProcessId; IntPtr found = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != me || !IsWindowVisible(h) || Cls(h) != "#32770") return true;
                var k = Kids(h);
                if (Ctl(k, 1008) != IntPtr.Zero && Ctl(k, 1099) != IntPtr.Zero && Ctl(k, 1010) != IntPtr.Zero) { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static string Get(IntPtr c) { var s = new StringBuilder(64); SendMessage(c, 0x000D, (IntPtr)64, s); return s.ToString(); }

        public static string FillAndConfirm(int div, double thk, double just, double rad, TimeSpan timeout)
        {
            var end = DateTime.UtcNow + timeout; IntPtr h = IntPtr.Zero;
            while (DateTime.UtcNow < end && (h = Find()) == IntPtr.Zero) Thread.Sleep(150);
            if (h == IntPtr.Zero) return "not found";
            Thread.Sleep(150);
            var kids = Kids(h);
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var (id, v) in new[] { (1008, div.ToString(ci)), (1009, thk.ToString("0.######", ci)), (1010, just.ToString("0.######", ci)), (1099, rad.ToString("0.######", ci)) })
            {
                var c = Ctl(kids, id); var p = GetParent(c);
                SendMessage(c, 0x000C, IntPtr.Zero, v);
                foreach (int n in new[] { 0x300, 0x200 }) SendMessage(p, 0x0111, (IntPtr)((n << 16) | id), c);   // EN_CHANGE, EN_KILLFOCUS -> MFC stores it
            }
            var got = $"div={Get(Ctl(kids, 1008))} thk={Get(Ctl(kids, 1009))} just={Get(Ctl(kids, 1010))} rad={Get(Ctl(kids, 1099))}";
            PostMessage(h, 0x0111, (IntPtr)1, IntPtr.Zero);   // IDOK
            for (int i = 0; i < 100 && IsWindow(h); i++) Thread.Sleep(100);
            return (IsWindow(h) ? "dialog still open " : "ok ") + got;
        }
    }
}

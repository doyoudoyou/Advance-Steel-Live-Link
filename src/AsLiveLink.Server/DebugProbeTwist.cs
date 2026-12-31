using System.Text.Json;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using Acad = Autodesk.AutoCAD.DatabaseServices;
using AcGe = Autodesk.AutoCAD.Geometry;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AsLiveLink.Server;

/// <summary>Debug RPC debug.twistside (2026-12-13): which side does the native twisted folded plate put its thickness on?
/// Draws two LINEs as given (start->end), runs _AstM4CommCrTwistedFoldedPlate with the given pick points and selection
/// order, fills the dialog (justification as given), then measures the body against the plane through both lines
/// (normal flipped to +Z). Returns the signed body extent along that normal, the fold normals, then erases everything.</summary>
public static class DebugProbeTwist
{
    static string F(double x) => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    public static async Task<object> TwistSide(JsonElement p, Func<Func<object>, Task<object>> onMain)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(AsLiveLink.Contracts.ErrorCodes.MethodNotFound, "debug methods disabled");
        double[] V(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();
        double[][] Seg(string n) => p.GetProperty(n).EnumerateArray().Select(V).ToArray();
        var a = Seg("a"); var b = Seg("b");
        var pa = V(p.GetProperty("pickA")); var pb = V(p.GetProperty("pickB"));
        bool bFirst = p.TryGetProperty("first", out var fe) && fe.GetString() == "b";
        double just = p.TryGetProperty("just", out var je) ? je.GetDouble() : 0;
        double thk = p.TryGetProperty("thk", out var te) ? te.GetDouble() : 20;
        int div = p.TryGetProperty("div", out var de) ? de.GetInt32() : 4;

        await TwistedPlateSync.WaitIdlePublic(onMain);
        var prep = (Tuple<string, string, HashSet<string>>)await onMain(() =>
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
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
                AcGe.Point3d P(double[] v) => new(v[0], v[1], v[2]);
                var la = new Acad.Line(P(a[0]), P(a[1])); var lb = new Acad.Line(P(b[0]), P(b[1]));
                ms.AppendEntity(la); tr.AddNewlyCreatedDBObject(la, true); ms.AppendEntity(lb); tr.AddNewlyCreatedDBObject(lb, true);
                ha = la.Handle.ToString(); hb = lb.Handle.ToString(); tr.Commit();
            }
            string Pt(double[] v) => $"'({F(v[0])} {F(v[1])} {F(v[2])})";
            string sa = $"(list (handent \"{ha}\") {Pt(pa)})", sb = $"(list (handent \"{hb}\") {Pt(pb)})";
            var lisp = $"(progn (setvar \"TILEMODE\" 1) (command \"{TwistedPlateSync.Command}\" {(bFirst ? sb : sa)} {(bFirst ? sa : sb)}) (princ)) ";
            doc.SendStringToExecute(lisp, true, false, false);
            return Tuple.Create(ha, hb, before);
        });
        string dlg = await Task.Run(() => TwistedPlateSync.FillDialog(div, thk, just, 1, TimeSpan.FromSeconds(15)));
        for (int i = 0; i < 100; i++)
        {
            await Task.Delay(200);
            if (string.IsNullOrEmpty((string)await onMain(() => Convert.ToString(AcApp.GetSystemVariable("CMDNAMES"))))) break;
        }
        return await onMain(() =>
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            object res;
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                // reference plane through line A and the start of line B, normal flipped to +Z (fallback +Y)
                Vector3d d1 = new(a[1][0] - a[0][0], a[1][1] - a[0][1], a[1][2] - a[0][2]);
                Vector3d d2 = new(b[0][0] - a[0][0], b[0][1] - a[0][1], b[0][2] - a[0][2]);
                var n = d1.CrossProduct(d2); n.Normalize();
                if (n.z < -1e-9 || (Math.Abs(n.z) < 1e-9 && n.y < 0)) n = -n;
                var o = new Point3d(a[0][0], a[0][1], a[0][2]);
                double Sd(Point3d q) => (q - o).DotProduct(n);
                DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] all);
                var made = all.Select(id => DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal)).OfType<FoldedPlate>().Where(fp => !prep.Item3.Contains(fp.Handle)).ToList();
                if (made.Count != 1) res = new { dlg, error = $"new folded plates: {made.Count}" };
                else
                {
                    var fp = made[0];
                    var v = fp.GetModeler(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal).Vertices.ToArray();
                    var folds = fp.GetAllFolds();
                    var fn = folds.Select(f =>
                    {
                        string poly = "";
                        try { f.GetBaseContourPolygon(0, out Point3d[] c); poly = $"{Sd(c[0]):0.#}..{c.Select(Sd).Max():0.#}"; } catch { }
                        return $"n.ref={f.Normal.DotProduct(n):0.###} portion={f.Portioning:0.##} poly0Dist={poly}";
                    }).Distinct().ToArray();
                    res = new { dlg, n = $"({n.x:0.###},{n.y:0.###},{n.z:0.###})", bodyMin = Math.Round(v.Min(Sd), 2), bodyMax = Math.Round(v.Max(Sd), 2), folds = folds.Length, foldInfo = fn };
                    fp.DelFromDb();
                }
                access.Commit();
            }
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                foreach (var h in new[] { prep.Item1, prep.Item2 })
                    if (doc.Database.TryGetObjectId(new Acad.Handle(Convert.ToInt64(h, 16)), out var oid) && !oid.IsErased)
                        tr.GetObject(oid, Acad.OpenMode.ForWrite).Erase();
                tr.Commit();
            }
            return res;
        });
    }
}

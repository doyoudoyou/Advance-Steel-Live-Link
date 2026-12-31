using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AsLiveLink.Contracts;

namespace AsLiveLink.Server;

/// <summary>2026-11-22 (user: curve / point / arc / circle "from AS"): plain AutoCAD geometry drawn in the Advance Steel
/// drawing (model space), read only. Points, lines, arcs, circles, ellipses, light / 2D / 3D polylines and splines are
/// returned in WCS millimetres; Grasshopper turns them into Rhino geometry.</summary>
public static class CadGeometry
{
    static double[] P(Point3d p) => new[] { p.X, p.Y, p.Z };
    static double[] V(Vector3d v) => new[] { v.X, v.Y, v.Z };

    static object Describe(Entity e)
    {
        string h = e.Handle.ToString(), layer = e.Layer;
        switch (e)
        {
            case DBPoint pt: return new { handle = h, layer, kind = "point", point = P(pt.Position) };
            case Line ln: return new { handle = h, layer, kind = "line", start = P(ln.StartPoint), end = P(ln.EndPoint) };
            case Arc ar:
                return new { handle = h, layer, kind = "arc", start = P(ar.StartPoint), mid = P(ar.GetPointAtParameter((ar.StartParam + ar.EndParam) / 2)), end = P(ar.EndPoint),
                    center = P(ar.Center), radius = ar.Radius, normal = V(ar.Normal) };
            case Circle ci: return new { handle = h, layer, kind = "circle", center = P(ci.Center), radius = ci.Radius, normal = V(ci.Normal) };
            case Polyline pl:
            {
                // segments by vertex parameter: bulge != 0 -> arc (start, mid, end)
                var segs = new List<object>();
                int n = pl.NumberOfVertices, m = pl.Closed ? n : n - 1;
                for (int i = 0; i < m; i++)
                {
                    var a = pl.GetPointAtParameter(i); var b = pl.GetPointAtParameter(i + 1 <= pl.EndParam ? i + 1 : 0);
                    if (Math.Abs(pl.GetBulgeAt(i)) > 1e-12) segs.Add(new { kind = "arc", start = P(a), mid = P(pl.GetPointAtParameter(i + 0.5)), end = P(b) });
                    else if (a.DistanceTo(b) > 1e-9) segs.Add(new { kind = "line", start = P(a), end = P(b) });
                }
                return new { handle = h, layer, kind = "polyline", closed = pl.Closed, segments = segs };
            }
            case Polyline2d or Polyline3d:
            {
                var c = (Curve)e; var pts = new List<double[]>();
                for (int i = 0; i <= (int)Math.Round(c.EndParam); i++) pts.Add(P(c.GetPointAtParameter(i)));
                bool closed = c.Closed;
                if (closed && pts.Count > 1 && Dist(pts[0], pts[^1]) < 1e-9) pts.RemoveAt(pts.Count - 1);
                // smoothed (spline-fit / curve-fit) 2D/3D polylines are not just their vertices: send them as NURBS
                if (e is Polyline2d p2 && p2.PolyType != Poly2dType.SimplePoly || e is Polyline3d p3 && p3.PolyType != Poly3dType.SimplePoly) return Nurbs(h, layer, c.Spline);
                return new { handle = h, layer, kind = "polyline", closed, segments = pts.Zip(pts.Skip(1).Concat(closed ? new[] { pts[0] } : Array.Empty<double[]>())).Select(t => (object)new { kind = "line", start = t.First, end = t.Second }).ToList() };
            }
            case Spline sp: return Nurbs(h, layer, sp);
            case Ellipse el: return Nurbs(h, layer, el.Spline);
            default: return null;
        }
    }

    static double Dist(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

    static object Nurbs(string h, string layer, Spline sp)
    {
        var nd = sp.NurbsData;
        var cps = nd.GetControlPoints(); var knots = nd.GetKnots(); var w = nd.GetWeights();
        return new
        {
            handle = h, layer, kind = "nurbs", degree = nd.Degree, rational = nd.Rational, periodic = nd.Periodic, closed = sp.Closed,
            points = Enumerable.Range(0, cps.Count).Select(i => P(cps[i])).ToList(),
            knots = Enumerable.Range(0, knots.Count).Select(i => knots[i]).ToList(),
            weights = nd.Rational ? Enumerable.Range(0, w.Count).Select(i => w[i]).ToList() : null,
        };
    }

    /// <summary>handles: CAD entity handles (hex). layers: every geometry entity in model space on these layers.
    /// selection: the current pick-first set. Exactly one source is used (selection &gt; handles &gt; layers).</summary>
    public static object Read(string[] handles, string[] layers, bool selection)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        var doc = Application.DocumentManager.MdiActiveDocument;
        var db = doc.Database;
        var items = new List<object>(); var missing = new List<string>(); int other = 0;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            IEnumerable<ObjectId> ids;
            if (selection)
            {
                var sel = doc.Editor.SelectImplied();
                ids = sel.Status == PromptStatus.OK ? sel.Value.GetObjectIds() : Array.Empty<ObjectId>();
            }
            else if (handles != null && handles.Length > 0)
            {
                var l = new List<ObjectId>();
                foreach (var hs in handles)
                {
                    var t = hs?.Trim() ?? "";
                    if (long.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out var v) && db.TryGetObjectId(new Handle(v), out var id) && !id.IsNull && !id.IsErased) l.Add(id);
                    else missing.Add(t);
                }
                ids = l;
            }
            else
            {
                var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
                var want = new HashSet<string>(layers ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                ids = ms.Cast<ObjectId>().Where(id => tr.GetObject(id, OpenMode.ForRead) is Entity en && want.Contains(en.Layer)).ToList();
            }
            foreach (var id in ids)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not Entity en) { other++; continue; }
                var d = Describe(en);
                if (d == null) other++; else items.Add(d);
            }
            tr.Commit();
        }
        return new { items, missing, other };
    }

#if ASLL_PROBES
    /// <summary>TEST ONLY: draw one of each kind on layer ASLL_GEO; returns handles by kind. Optional select = pick-first set.</summary>
    public static object DebugMake(bool select)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        var res = new Dictionary<string, string>();
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has("ASLL_GEO")) { lt.UpgradeOpen(); var lr = new LayerTableRecord { Name = "ASLL_GEO" }; lt.Add(lr); tr.AddNewlyCreatedDBObject(lr, true); }
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            void Add(string k, Entity e) { e.Layer = "ASLL_GEO"; ms.AppendEntity(e); tr.AddNewlyCreatedDBObject(e, true); res[k] = e.Handle.ToString(); }
            Add("point", new DBPoint(new Point3d(100, 200, 300)));
            Add("line", new Line(new Point3d(0, 0, 0), new Point3d(1000, 0, 500)));
            Add("arc", new Arc(new Point3d(0, 2000, 0), 500, 0, Math.PI / 2));
            Add("circle", new Circle(new Point3d(2000, 2000, 100), Vector3d.ZAxis, 300));
            var pl = new Polyline(); pl.AddVertexAt(0, new Point2d(0, 4000), 0, 0, 0); pl.AddVertexAt(1, new Point2d(1000, 4000), 1, 0, 0); pl.AddVertexAt(2, new Point2d(1000, 5000), 0, 0, 0); pl.AddVertexAt(3, new Point2d(0, 5000), 0, 0, 0); pl.Closed = true;
            Add("polyline", pl);
            var p3 = new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection { new Point3d(3000, 0, 0), new Point3d(4000, 0, 500), new Point3d(4000, 1000, 1000) }, false);
            Add("polyline3d", p3);
            Add("spline", new Spline(new Point3dCollection { new Point3d(5000, 0, 0), new Point3d(6000, 800, 0), new Point3d(7000, 0, 0), new Point3d(8000, 800, 0) }, 4, 0));
            Add("ellipse", new Ellipse(new Point3d(6000, 3000, 0), Vector3d.ZAxis, new Vector3d(800, 0, 0), 0.5, 0, 2 * Math.PI));
            tr.Commit();
        }
        if (select)
            doc.Editor.SetImpliedSelection(res.Values.Select(h => db.GetObjectId(false, new Handle(long.Parse(h, System.Globalization.NumberStyles.HexNumber)), 0)).ToArray());
        return res;
    }

    public static object DebugSelect(string[] handles)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        using (doc.LockDocument())
            doc.Editor.SetImpliedSelection(handles.Select(h => db.GetObjectId(false, new Handle(long.Parse(h, System.Globalization.NumberStyles.HexNumber)), 0)).ToArray());
        return new { selected = handles.Length };
    }

    public static object DebugMove(string handle, double dx)
    {
        var doc = Application.DocumentManager.MdiActiveDocument; var db = doc.Database;
        using (doc.LockDocument())
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var e = (Entity)tr.GetObject(db.GetObjectId(false, new Handle(long.Parse(handle, System.Globalization.NumberStyles.HexNumber)), 0), OpenMode.ForWrite);
            e.TransformBy(Matrix3d.Displacement(new Vector3d(dx, 0, 0)));
            tr.Commit();
        }
        return new { moved = handle };
    }
#endif
}

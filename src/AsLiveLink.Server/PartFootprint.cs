using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;

namespace AsLiveLink.Server;

/// <summary>"Does this connector point fall on the part?"
/// Phase 2.24: plates - the point projected onto the plate plane must be inside the outer contour (or within 1 mm of it).
/// 2026-10-14 (probe debug.footprint2): in addition, a line through the point along the connector direction (plates:
/// the plate normal; other parts: ux x uy) must intersect the part's kNormal body. This catches what the outline /
/// bounding box let through: plate interior openings (notches, cut-outs), the space beside a beam's flanges, a cope, and
/// points inside the bounding box of a diagonal beam but off the beam. A miss is retried at +-1 mm along ux / uy
/// (the 1 mm edge tolerance). Distance along the line is not checked (as before).</summary>
public static class PartFootprint
{
    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
    const double Tol = 1.0;

    /// <summary>Null if every point is on the part, else the first point that is not.</summary>
    /// <param name="bodyCheck">false = outline / bounding box only. Use it for points that already have holes in the part
    /// (existing connected bolts, PlateHoles): the line through a drilled hole misses the body.</param>
    public static Point3d? FirstOutside(AtomicElement part, IEnumerable<Point3d> pts, double[] ux, double[] uy, bool bodyCheck = true)
    {
        var list = pts.ToList();
        Vector3d dir, ex, ey;
        if (part is Plate plate)
        {
            plate.GetDefinitionPlaneCS().GetCoordSystem(out Point3d o, out Vector3d x, out Vector3d y, out Vector3d z);
            plate.GetBaseContourPolygon(0, out Point3d[] cont);
            (double, double) L(Point3d q) { var d = new Vector3d(q.x - o.x, q.y - o.y, q.z - o.z); return (d.DotProduct(x), d.DotProduct(y)); }
            var poly = cont.Select(L).ToArray();
            foreach (var p in list)
            {
                var (px, py) = L(p);
                if (!Inside(poly, px, py) && EdgeDistance(poly, px, py) > Tol) return p;
            }
            if (!bodyCheck) return null;
            dir = z; ex = x; ey = y;
        }
        else
        {
            if (!bodyCheck)
            {
                var v = part.GetModeler(NormalBody).Vertices.ToArray();
                double Pj(Point3d q, double[] u) => q.x * u[0] + q.y * u[1] + q.z * u[2];
                double u0 = v.Min(q => Pj(q, ux)), u1 = v.Max(q => Pj(q, ux)), w0 = v.Min(q => Pj(q, uy)), w1 = v.Max(q => Pj(q, uy));
                foreach (var m in list) { double pu = Pj(m, ux), pw = Pj(m, uy); if (pu < u0 - Tol || pu > u1 + Tol || pw < w0 - Tol || pw > w1 + Tol) return m; }
                return null;
            }
            ex = new Vector3d(ux[0], ux[1], ux[2]); ey = new Vector3d(uy[0], uy[1], uy[2]);
            dir = ex.CrossProduct(ey);
            if (dir.GetLength() < 1e-9) return list.FirstOrDefault();
            dir = dir.Normalize(); ex = ex.Normalize(); ey = ey.Normalize();
        }
        var body = part.GetModeler(NormalBody);
        try
        {
            bool Hits(Point3d q) => body.IntersectWith(new Line3d(q, dir), out Point3d[] h) && h != null && h.Length > 0;
            foreach (var p in list)
            {
                if (Hits(p)) continue;
                bool near = false;
                foreach (var (a, b) in new[] { (Tol, 0.0), (-Tol, 0.0), (0.0, Tol), (0.0, -Tol) })
                    if (Hits(new Point3d(p.x + a * ex.x + b * ey.x, p.y + a * ex.y + b * ey.y, p.z + a * ex.z + b * ey.z))) { near = true; break; }
                if (!near) return p;
            }
        }
        finally { try { body.Dispose(); } catch { } }
        return null;
    }

    public static Point3d? FirstOutside(AtomicElement part, IEnumerable<double[]> pts, double[] ux, double[] uy) =>
        FirstOutside(part, pts.Select(e => new Point3d(e[0], e[1], e[2])), ux, uy);

    static bool Inside((double x, double y)[] poly, double px, double py)
    {
        bool c = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > py) != (poly[j].y > py) && px < (poly[j].x - poly[i].x) * (py - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
        return c;
    }

    static double EdgeDistance((double x, double y)[] poly, double px, double py)
    {
        double best = double.MaxValue;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            double ax = poly[j].x, ay = poly[j].y, bx = poly[i].x, by = poly[i].y, dx = bx - ax, dy = by - ay;
            double t = dx * dx + dy * dy < 1e-12 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0, 1);
            best = Math.Min(best, Math.Sqrt(Math.Pow(px - ax - t * dx, 2) + Math.Pow(py - ay - t * dy, 2)));
        }
        return best;
    }
}

using System.Drawing;
using System.Drawing.Drawing2D;

namespace AsLiveLink.Gh;

/// <summary>Component icons, drawn in code (original artwork, no third-party images; user decision 2026-10-14).
/// Visual language: steel members blue-grey, plates lighter blue-grey, cuts / removed material red, bolts gold,
/// welds purple; a corner badge marks the operation kind (modify = orange pencil, extract = green arrow,
/// select = blue cursor, property = teal tag). Drawn in a 24-unit box so the same code renders the 24 px
/// Grasshopper icon and enlarged preview sheets (tools/iconsheet).</summary>
public static class IconPainter
{
    static readonly Color Steel = Color.FromArgb(143, 166, 188), SteelDark = Color.FromArgb(47, 74, 99),
        PlateFill = Color.FromArgb(178, 196, 212), PlateEdge = Color.FromArgb(120, 142, 163),
        Cut = Color.FromArgb(217, 65, 43), Bolt = Color.FromArgb(214, 166, 34), BoltDark = Color.FromArgb(107, 78, 0),
        Weld = Color.FromArgb(123, 75, 183), Modify = Color.FromArgb(240, 138, 0), Extract = Color.FromArgb(46, 158, 79),
        Select = Color.FromArgb(30, 115, 216), Prop = Color.FromArgb(0, 137, 140), Guide = Color.FromArgb(60, 60, 60);

    static readonly Dictionary<string, Bitmap> Cache = new();

    public static Bitmap For(string key)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var b)) return b;
            b = new Bitmap(24, 24);
            using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; Draw(g, key); }
            return Cache[key] = b;
        }
    }

    /// <summary>All keys that have a dedicated drawing (used by tools/iconsheet and the coverage test).</summary>
    public static IEnumerable<string> Keys => Painters.Keys;

    public static bool Draw(Graphics g, string key)
    {
        if (!Painters.TryGetValue(key, out var p)) { Fallback(g); return false; }
        p(g); return true;
    }

    // ------------------------------------------------------------------ primitives
    static Pen P(Color c, float w) => new(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
    static void Bar(Graphics g, params PointF[] pts) => Bar(g, 5f, pts);
    static void Bar(Graphics g, float w, params PointF[] pts)
    {
        using var o = new Pen(SteelDark, w + 2f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Flat, EndCap = LineCap.Flat };
        using var i = new Pen(Steel, w) { LineJoin = LineJoin.Miter, StartCap = LineCap.Flat, EndCap = LineCap.Flat };
        using var h = new Pen(Color.FromArgb(200, 255, 255, 255), 1f) { LineJoin = LineJoin.Miter };
        g.DrawLines(o, pts); g.DrawLines(i, pts);
        g.DrawLines(h, Offset(pts, -w / 2f + 1f));
    }
    static void ArcBar(Graphics g, RectangleF r, float a0, float sweep, float w = 5f)
    {
        using var o = new Pen(SteelDark, w + 2f); using var i = new Pen(Steel, w); using var h = new Pen(Color.FromArgb(200, 255, 255, 255), 1f);
        g.DrawArc(o, r, a0, sweep); g.DrawArc(i, r, a0, sweep);
        var rr = RectangleF.Inflate(r, w / 2f - 1f, w / 2f - 1f); g.DrawArc(h, rr, a0, sweep);
    }
    static PointF[] Offset(PointF[] pts, float d)
    {
        // shift a polyline sideways (upwards for left-to-right segments) by d; good enough for icon highlights
        var r = new PointF[pts.Length];
        for (int k = 0; k < pts.Length; k++)
        {
            var a = pts[Math.Max(0, k - 1)]; var b = pts[Math.Min(pts.Length - 1, k + 1)];
            float dx = b.X - a.X, dy = b.Y - a.Y, l = (float)Math.Sqrt(dx * dx + dy * dy); if (l < 1e-3) l = 1;
            r[k] = new PointF(pts[k].X - dy / l * -d * -1, pts[k].Y + dx / l * d);
        }
        return r;
    }
    static void Dot(Graphics g, float x, float y, Color c, float r = 1.8f)
    {
        using var b = new SolidBrush(c); using var o = new Pen(Color.White, 0.8f);
        g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r); g.DrawEllipse(o, x - r, y - r, 2 * r, 2 * r);
    }
    static void Arrow(Graphics g, float x0, float y0, float x1, float y1, Color c, float w = 1.4f)
    {
        using var p = P(c, w); p.CustomEndCap = new AdjustableArrowCap(3f, 3f, true); g.DrawLine(p, x0, y0, x1, y1);
    }
    static void Poly(Graphics g, Color fill, Color edge, float w, params PointF[] pts)
    {
        using var b = new SolidBrush(fill); using var p = P(edge, w); g.FillPolygon(b, pts); g.DrawPolygon(p, pts);
    }
    static PointF[] Pts(params float[] xy) { var r = new PointF[xy.Length / 2]; for (int k = 0; k < r.Length; k++) r[k] = new PointF(xy[2 * k], xy[2 * k + 1]); return r; }

    /// <summary>Isometric plate (used by the Plates subcategory).</summary>
    static void IsoPlate(Graphics g, PointF[] top)
    {
        var bot = top.Select(p => new PointF(p.X, p.Y + 2.5f)).ToArray();
        using (var b = new SolidBrush(PlateEdge)) g.FillPolygon(b, bot);
        for (int k = 0; k < top.Length; k++)
        {
            var q = Pts(top[k].X, top[k].Y, top[(k + 1) % top.Length].X, top[(k + 1) % top.Length].Y, bot[(k + 1) % top.Length].X, bot[(k + 1) % top.Length].Y, bot[k].X, bot[k].Y);
            using var b = new SolidBrush(PlateEdge); g.FillPolygon(b, q);
        }
        using (var p = P(SteelDark, 1f)) g.DrawPolygon(p, bot);
        Poly(g, PlateFill, SteelDark, 1f, top);
    }
    static readonly PointF[] IsoQuad = Pts(2, 13, 12, 18.5f, 22, 11, 12, 5.5f);
    /// <summary>Plan-view plate (features / modify / extract on plates).</summary>
    static void FlatPlate(Graphics g, float x = 3, float y = 3, float w = 18, float h = 18) => Poly(g, PlateFill, SteelDark, 1.2f, Pts(x, y, x + w, y, x + w, y + h, x, y + h));
    /// <summary>Side view of a straight beam (features / modify / extract on beams).</summary>
    static void SideBeam(Graphics g, float x0 = 2, float x1 = 22, float y = 12, float h = 8)
    {
        Poly(g, Steel, SteelDark, 1.2f, Pts(x0, y - h / 2, x1, y - h / 2, x1, y + h / 2, x0, y + h / 2));
        using var f = new Pen(SteelDark, 1f); g.DrawLine(f, x0, y - h / 2 + 1.6f, x1, y - h / 2 + 1.6f); g.DrawLine(f, x0, y + h / 2 - 1.6f, x1, y + h / 2 - 1.6f);
    }
    static void BoltHead(Graphics g, float x, float y, float r = 2.4f)
    {
        var hex = Enumerable.Range(0, 6).Select(k => new PointF(x + r * (float)Math.Cos(k * Math.PI / 3), y + r * (float)Math.Sin(k * Math.PI / 3))).ToArray();
        Poly(g, Bolt, BoltDark, 0.9f, hex);
        using var b = new SolidBrush(BoltDark); g.FillEllipse(b, x - 0.8f, y - 0.8f, 1.6f, 1.6f);
    }
    // Anchors (2026-10-14 redesign, user: bolts and anchors looked alike): side view into a concrete footing,
    // dark threaded rod with a hooked end and a small gold nut + washer on the base plate - no hex head.
    static readonly Color Concrete = Color.FromArgb(205, 205, 200), ConcreteEdge = Color.FromArgb(130, 130, 125), Rod = Color.FromArgb(70, 70, 70);
    static void Footing(Graphics g, bool ring = false)
    {
        Poly(g, Concrete, ConcreteEdge, 1f, Pts(1, 11, 23, 11, 23, 23, 1, 23));
        using (var d = new SolidBrush(ConcreteEdge)) foreach (var (x, y) in new[] { (4f, 15f), (9f, 20f), (15f, 14f), (20f, 19f), (12f, 21.5f), (6f, 18.5f), (18f, 16f) }) g.FillEllipse(d, x - 0.6f, y - 0.6f, 1.2f, 1.2f);
        Poly(g, PlateFill, SteelDark, 1.1f, Pts(2, 8, 22, 8, 22, 11, 2, 11));
        if (ring) { using var p = new Pen(Guide, 1f) { DashPattern = new[] { 2f, 1.5f } }; g.DrawEllipse(p, 3, 5.2f, 18, 4.4f); }
    }
    static void Anchor(Graphics g, float x)
    {
        using (var o = new Pen(Color.White, 2.6f) { LineJoin = LineJoin.Round }) g.DrawLines(o, Pts(x, 4.5f, x, 19, x + 3, 21));
        using (var r = new Pen(Rod, 1.6f) { LineJoin = LineJoin.Round, EndCap = LineCap.Round }) g.DrawLines(r, Pts(x, 4.5f, x, 19, x + 3, 21));
        Poly(g, Bolt, BoltDark, 0.8f, Pts(x - 2.6f, 7, x + 2.6f, 7, x + 2.6f, 8, x - 2.6f, 8));      // washer
        Poly(g, Bolt, BoltDark, 0.8f, Pts(x - 1.8f, 5, x + 1.8f, 5, x + 1.8f, 7, x - 1.8f, 7));      // nut
    }
    static void Stud(Graphics g, float x, float y)
    {
        using var p = P(BoltDark, 2.4f); g.DrawLine(p, x, y, x, y - 5);
        using var q = P(Bolt, 1.3f); g.DrawLine(q, x, y, x, y - 5);
        Poly(g, Bolt, BoltDark, 0.9f, Pts(x - 2.6f, y - 5, x + 2.6f, y - 5, x + 2.6f, y - 6.6f, x - 2.6f, y - 6.6f));
    }
    static void DashedRect(Graphics g, float x, float y, float w, float h, Color c) { using var p = new Pen(c, 1f) { DashPattern = new[] { 2f, 1.5f } }; g.DrawRectangle(p, x, y, w, h); }
    static void DashedCircle(Graphics g, float cx, float cy, float r, Color c) { using var p = new Pen(c, 1f) { DashPattern = new[] { 2f, 1.5f } }; g.DrawEllipse(p, cx - r, cy - r, 2 * r, 2 * r); }
    static void CutFill(Graphics g, params PointF[] pts) { using var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255)); using var p = P(Cut, 1.4f); g.FillPolygon(b, pts); g.DrawPolygon(p, pts); }
    static void CutEllipse(Graphics g, float x, float y, float w, float h) { using var b = new SolidBrush(Color.White); using var p = P(Cut, 1.4f); g.FillEllipse(b, x, y, w, h); g.DrawEllipse(p, x, y, w, h); }
    static void Hole(Graphics g, float cx, float cy, float r) { using var b = new SolidBrush(Color.White); using var p = P(SteelDark, 1.2f); g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r); g.DrawEllipse(p, cx - r, cy - r, 2 * r, 2 * r); }

    // ------------------------------------------------------------------ badges (bottom-right corner)
    static void Badge(Graphics g, Color c, Action<Graphics> glyph)
    {
        using var b = new SolidBrush(c); using var o = new Pen(Color.White, 1.2f);
        g.FillEllipse(b, 13, 13, 10.5f, 10.5f); g.DrawEllipse(o, 13, 13, 10.5f, 10.5f); glyph(g);
    }
    static void Pencil(Graphics g) => Badge(g, Modify, x => { using var p = P(Color.White, 1.6f); x.DrawLine(p, 15.6f, 21, 20.6f, 16); using var t = P(Color.White, 1f); x.DrawLine(t, 15.2f, 21.4f, 16.2f, 21.4f); });
    static void OutArrow(Graphics g) => Badge(g, Extract, x => Arrow(x, 15.5f, 20.8f, 20.6f, 15.7f, Color.White, 1.5f));
    static void Cursor(Graphics g) => Badge(g, Select, x => { using var b = new SolidBrush(Color.White); x.FillPolygon(b, Pts(16, 15, 16, 21.5f, 17.6f, 19.8f, 19, 22, 20.2f, 21.3f, 18.9f, 19.2f, 21, 19)); });
    static void TagBadge(Graphics g, bool set) => Badge(g, Prop, x =>
    {
        using var b = new SolidBrush(Color.White); x.FillPolygon(b, Pts(15.2f, 17, 18.6f, 15.2f, 21.4f, 18, 18, 21.6f, 15.2f, 18.8f));
        using var d = new SolidBrush(Prop); x.FillEllipse(d, 17.2f, 16.5f, 1.6f, 1.6f);
        if (set) { using var p = P(Modify, 1.2f); x.DrawLine(p, 17.6f, 20, 20, 17.6f); }
    });

    /// <summary>Camera: body + lens cone pointing at a sheet edge (own design).</summary>
    static void Cam(Graphics g, bool small)
    {
        using var b = new SolidBrush(Steel); using var o = P(SteelDark, 1.2f);
        g.FillRectangle(b, 2, 9, 11, 8); g.DrawRectangle(o, 2, 9, 11, 8);
        var cone = Pts(13, 11, 19, 8, 19, 18, 13, 15);
        using var cb = new SolidBrush(Select); g.FillPolygon(cb, cone); g.DrawPolygon(o, cone);
        g.FillEllipse(b, 4, 5, 4, 4); g.DrawEllipse(o, 4, 5, 4, 4);
    }
    static void Sheet(Graphics g) { using var b = new SolidBrush(Color.White); using var o = P(SteelDark, 1.2f); g.FillRectangle(b, 4, 3, 16, 18); g.DrawRectangle(o, 4, 3, 16, 18); }
    static void Fallback(Graphics g) { using var p = P(SteelDark, 2); g.DrawRectangle(p, 3, 3, 18, 18); }

    // ------------------------------------------------------------------ the icons
    static readonly Dictionary<string, Action<Graphics>> Painters = new()
    {
        // ---------------- Beams
        ["StraightBeamByPointsComponent"] = g => { Bar(g, Pts(3, 18, 21, 7)); Dot(g, 3, 18, Guide); Dot(g, 21, 7, Guide); },
        ["StraightBeamByLineComponent"] = g => { using (var p = new Pen(Guide, 1f) { DashPattern = new[] { 2f, 1.5f } }) g.DrawLine(p, 2, 22, 22, 10); Bar(g, Pts(3, 16, 21, 5)); },
        ["StraightBeamByStartPointDirectionLengthComponent"] = g => { Bar(g, Pts(3, 18, 17, 9.5f)); Dot(g, 3, 18, Guide); Arrow(g, 15, 15, 22, 10.5f, Guide); },
        ["BentBeamComponent"] = g => { ArcBar(g, new RectangleF(3, 9, 18, 22), 200, 140); Dot(g, 3.6f, 16.5f, Guide); Dot(g, 12, 9, Guide); Dot(g, 20.4f, 16.5f, Guide); },
        ["BentBeamByArcComponent"] = g => { ArcBar(g, new RectangleF(3, 9, 18, 22), 200, 140); using var p = new Pen(Guide, 0.9f) { DashPattern = new[] { 1.5f, 1.5f } }; g.DrawLine(p, 12, 20, 12, 10); Dot(g, 12, 20, Guide); },
        ["PolyBeamComponent"] = g => { Bar(g, 4f, Pts(3, 19, 9, 8, 15, 15, 21, 5)); },
        ["TaperedBeamComponent"] = g => { Poly(g, Steel, SteelDark, 1.2f, Pts(2, 9, 22, 4, 22, 20, 2, 15)); },
        ["UnFoldedBeamByArcComponent"] = g => { using var p = new Pen(SteelDark, 3.2f); g.DrawArc(p, 4, 6, 16, 18, 190, 160); using var q = new Pen(PlateFill, 1.6f); g.DrawArc(q, 4, 6, 16, 18, 190, 160); using var d = new Pen(Guide, 0.9f) { DashPattern = new[] { 1.5f, 1.5f } }; g.DrawLine(d, 3, 21, 21, 21); },
        ["UnFoldedBeamByPolyCurveComponent"] = g => { using var p = new Pen(SteelDark, 3.2f) { LineJoin = LineJoin.Miter }; g.DrawLines(p, Pts(3, 19, 3, 6, 21, 6, 21, 19)); using var q = new Pen(PlateFill, 1.6f) { LineJoin = LineJoin.Miter }; g.DrawLines(q, Pts(3, 19, 3, 6, 21, 6, 21, 19)); },
        ["UnFoldedBeamByThreePointArcComponent"] = g => { using var p = new Pen(SteelDark, 3.2f); g.DrawArc(p, 4, 6, 16, 18, 190, 160); using var q = new Pen(PlateFill, 1.6f); g.DrawArc(q, 4, 6, 16, 18, 190, 160); Dot(g, 4.3f, 13, Guide); Dot(g, 12, 6, Guide); Dot(g, 19.7f, 13, Guide); },
        // ---------------- Plates
        ["CameraByCSComponent"] = g => Cam(g, false),
        ["CameraByBoundingBoxComponent"] = g => { using var p = new Pen(Guide, 1f) { DashPattern = new[] { 2f, 1.5f } }; g.DrawRectangle(p, 12, 3, 10, 10); Cam(g, false); },
        ["CameraPropertiesComponent"] = g => { Cam(g, false); Arrow(g, 12, 21, 21, 21, Extract, 1.2f); },
        ["DrawingPreflightComponent"] = g => { Sheet(g); using var p = P(Extract, 2f); g.DrawLines(p, Pts(7, 12, 11, 16, 17, 7)); },
        ["DrawingProcessListComponent"] = g => { Sheet(g); using var p = P(Guide, 1.2f); for (int i = 0; i < 4; i++) { g.DrawLine(p, 7, 7 + i * 3.5f, 9, 7 + i * 3.5f); g.DrawLine(p, 11, 7 + i * 3.5f, 17, 7 + i * 3.5f); } },
        ["DrawingRunProcessComponent"] = g => { Sheet(g); using var b = new SolidBrush(Extract); g.FillPolygon(b, Pts(9, 7, 17, 12, 9, 17)); },
        // ---------------- Joints (own motif: beam end + fin plate + two bolts)
        ["JointCatalogComponent"] = g => { Sheet(g); using var p = P(Guide, 1.2f); for (int i = 0; i < 3; i++) g.DrawLine(p, 11, 7 + i * 4.5f, 17, 7 + i * 4.5f); Poly(g, PlateFill, SteelDark, 0.9f, Pts(6, 6, 9, 6, 9, 17, 6, 17)); BoltHead(g, 7.5f, 9, 1.3f); BoltHead(g, 7.5f, 14, 1.3f); },
        ["JointListParam"] = g => { Poly(g, PlateFill, SteelDark, 1.1f, Pts(2, 5, 22, 5, 22, 12, 2, 12)); Poly(g, Steel, SteelDark, 0.9f, Pts(15, 7, 20, 7, 17.5f, 10.5f)); Poly(g, PlateFill, SteelDark, 0.9f, Pts(4, 14, 10, 14, 10, 21, 4, 21)); BoltHead(g, 7, 16.5f, 1.2f); BoltHead(g, 7, 19, 1.2f); using var p = P(Guide, 1.2f); g.DrawLine(p, 4, 8.5f, 12, 8.5f); g.DrawLine(p, 13, 16, 21, 16); g.DrawLine(p, 13, 19.5f, 19, 19.5f); },
        ["RefAxisPickerComponent"] = g => { Poly(g, Color.FromArgb(70, 143, 166, 188), SteelDark, 0.8f, Pts(3, 3, 21, 3, 21, 6, 13.5f, 6, 13.5f, 18, 21, 18, 21, 21, 3, 21, 3, 18, 10.5f, 18, 10.5f, 6, 3, 6)); foreach (var x in new[] { 5f, 12f, 19f }) foreach (var y in new[] { 4.5f, 12f, 19.5f }) Dot(g, x, y, Guide, 1.2f); Dot(g, 12, 4.5f, Select, 2.2f); },
        ["SectionListParam"] = g => { Poly(g, Steel, SteelDark, 1f, Pts(3, 3, 11, 3, 11, 5, 8, 5, 8, 11, 11, 11, 11, 13, 3, 13, 3, 11, 6, 11, 6, 5, 3, 5)); using var p = P(Guide, 1.2f); g.DrawLine(p, 14, 5, 21, 5); g.DrawLine(p, 14, 9, 21, 9); g.DrawLine(p, 14, 13, 19, 13); Poly(g, PlateFill, SteelDark, 0.9f, Pts(3, 16, 21, 16, 21, 21, 3, 21)); Poly(g, Steel, SteelDark, 0.9f, Pts(16, 17.5f, 20, 17.5f, 18, 19.8f)); },
        ["JointByInputsComponent"] = g => { Poly(g, Steel, SteelDark, 1.2f, Pts(2, 3, 7, 3, 7, 21, 2, 21)); Poly(g, PlateFill, SteelDark, 1.2f, Pts(7, 7, 15, 7, 15, 17, 7, 17)); Poly(g, Steel, SteelDark, 1.2f, Pts(12, 9, 22, 9, 22, 15, 12, 15)); BoltHead(g, 13.5f, 10, 1.6f); BoltHead(g, 13.5f, 14, 1.6f); },
        ["JointDeconstructComponent"] = g => { Poly(g, PlateFill, SteelDark, 1.2f, Pts(3, 5, 11, 5, 11, 19, 3, 19)); BoltHead(g, 7, 9, 1.6f); BoltHead(g, 7, 15, 1.6f); Arrow(g, 13, 12, 21, 12, Extract, 1.4f); using var p = P(Guide, 1.2f); g.DrawLine(p, 16, 6, 21, 6); g.DrawLine(p, 16, 18, 21, 18); },
        ["JointSetParametersComponent"] = g => { Poly(g, PlateFill, SteelDark, 1.2f, Pts(3, 5, 11, 5, 11, 19, 3, 19)); BoltHead(g, 7, 9, 1.6f); BoltHead(g, 7, 15, 1.6f); using var p = P(Modify, 1.6f); g.DrawLine(p, 14, 20, 21, 4); Dot(g, 14, 20, Modify, 1.4f); },
        ["DrawingStyleListComponent"] = g => { Sheet(g); using var p = P(Guide, 1.2f); for (int i = 0; i < 4; i++) g.DrawLine(p, 7, 7 + i * 3.5f, 17, 7 + i * 3.5f); },
        ["PlateByPolygonComponent"] = g => IsoPlate(g, Pts(2, 13, 8, 18.5f, 17, 16, 22, 10, 12, 5.5f)),
        ["PlateByRectangularByCSComponent"] = g => { IsoPlate(g, IsoQuad); Arrow(g, 12, 12, 17.5f, 9.3f, Cut, 1.2f); Arrow(g, 12, 12, 7, 9.5f, Extract, 1.2f); },
        ["PlateByRectangularByPointAndNormalComponent"] = g => { IsoPlate(g, IsoQuad); Dot(g, 12, 12, Guide); Arrow(g, 12, 12, 12, 2.5f, Guide, 1.3f); },
        ["PlateByThreePointsComponent"] = g => { IsoPlate(g, IsoQuad); Dot(g, 2, 13, Guide); Dot(g, 12, 18.5f, Guide); Dot(g, 12, 5.5f, Guide); },
        ["PlateByTwoDiagonalPointsByCSComponent"] = g => { IsoPlate(g, IsoQuad); Dot(g, 2, 13, Guide); Dot(g, 22, 11, Guide); using var p = new Pen(Guide, 0.9f) { DashPattern = new[] { 1.5f, 1.5f } }; g.DrawLine(p, 2, 13, 22, 11); },
        ["PlateByLengthEdgeComponent"] = g => { IsoPlate(g, IsoQuad); using var p = P(Cut, 2f); g.DrawLine(p, 2, 13, 12, 18.5f); },
        // ---------------- Bolts / anchors / studs
        ["RectangularBoltPatternComponent"] = g => { FlatPlate(g, 3, 3, 18, 18); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) BoltHead(g, x, y); Dot(g, 12, 12, Guide, 1.2f); },
        ["RectangularBoltPatternByRectangleComponent"] = g => { FlatPlate(g, 3, 3, 18, 18); DashedRect(g, 7, 7, 10, 10, Guide); foreach (var (x, y) in new[] { (7f, 7f), (17f, 7f), (7f, 17f), (17f, 17f) }) BoltHead(g, x, y); },
        ["CircularBoltPatternAtCentrePointComponent"] = g => { FlatPlate(g); for (int k = 0; k < 6; k++) BoltHead(g, 12 + 6 * (float)Math.Cos(k * Math.PI / 3), 12 + 6 * (float)Math.Sin(k * Math.PI / 3), 2f); Dot(g, 12, 12, Guide, 1.2f); },
        ["CircularBoltPatternByCircleComponent"] = g => { FlatPlate(g); DashedCircle(g, 12, 12, 6, Guide); for (int k = 0; k < 6; k++) BoltHead(g, 12 + 6 * (float)Math.Cos(k * Math.PI / 3), 12 + 6 * (float)Math.Sin(k * Math.PI / 3), 2f); },
        ["RectangularAnchorPatternComponent"] = g => { Footing(g); Anchor(g, 7); Anchor(g, 17); Dot(g, 12, 9.5f, Guide, 1.2f); },
        ["RectangularAnchorPatternByRectangleComponent"] = g => { Footing(g); DashedRect(g, 5, 2, 14, 3, Guide); Anchor(g, 6); Anchor(g, 18); },
        ["CircularAnchorPatternAtCentrePointComponent"] = g => { Footing(g, true); Anchor(g, 5); Anchor(g, 12); Anchor(g, 19); Dot(g, 12, 9.5f, Guide, 1.2f); },
        ["CircularAnchorPatternByCircleComponent"] = g => { Footing(g, true); Anchor(g, 5); Anchor(g, 12); Anchor(g, 19); },
        ["RectangularShearStudsPatternComponent"] = g => { SideBeam(g, 2, 22, 17, 7); Stud(g, 7, 13.5f); Stud(g, 12, 13.5f); Stud(g, 17, 13.5f); },
        ["RectangularShearStudsPatternByRectangleComponent"] = g => { SideBeam(g, 2, 22, 17, 7); DashedRect(g, 4, 4, 16, 3.5f, Guide); Stud(g, 6, 13.5f); Stud(g, 12, 13.5f); Stud(g, 18, 13.5f); },
        ["CircularShearStudsPatternAtCentrePointComponent"] = g => { SideBeam(g, 2, 22, 17, 7); using (var p = new Pen(Guide, 1f) { DashPattern = new[] { 2f, 1.5f } }) g.DrawEllipse(p, 3, 11.5f, 18, 4); Stud(g, 5, 13.5f); Stud(g, 12, 12); Stud(g, 19, 13.5f); Dot(g, 12, 13.5f, Guide, 1.2f); },
        ["CircularShearStudsPatternByCircleComponent"] = g => { SideBeam(g, 2, 22, 17, 7); using (var p = new Pen(Guide, 1f) { DashPattern = new[] { 2f, 1.5f } }) g.DrawEllipse(p, 3, 11.5f, 18, 4); Stud(g, 5, 13.5f); Stud(g, 12, 12); Stud(g, 19, 13.5f); },
        // ---------------- Welds
        ["WeldPointComponent"] = g => { Poly(g, PlateFill, SteelDark, 1.2f, Pts(2, 14, 22, 14, 22, 18, 2, 18)); Poly(g, PlateFill, SteelDark, 1.2f, Pts(10, 3, 14, 3, 14, 14, 10, 14)); Poly(g, Weld, Color.FromArgb(70, 35, 120), 0.9f, Pts(14, 14, 18, 14, 14, 10)); Poly(g, Weld, Color.FromArgb(70, 35, 120), 0.9f, Pts(10, 14, 6, 14, 10, 10)); },
        ["WeldLineComponent"] = g => { FlatPlate(g, 2, 10, 20, 11); using var p = P(Weld, 2f); var w = new List<PointF>(); for (float x = 3; x <= 21; x += 1.5f) w.Add(new PointF(x, 8 + ((int)((x - 3) / 1.5f) % 2 == 0 ? -1.5f : 1.5f))); g.DrawLines(p, w.ToArray()); },
        // ---------------- Beam features
        ["BeamPlaneCutComponent"] = g => { SideBeam(g, 2, 18); CutFill(g, Pts(14, 7.5f, 22, 7.5f, 22, 16.5f, 18, 16.5f)); Arrow(g, 15, 13, 20, 10, Guide, 1f); Arrow(g, 15, 13, 13, 8, Extract, 1f); },
        ["BeamPlaneCutByStartValueComponent"] = g => { SideBeam(g, 6, 22); CutFill(g, Pts(2, 7.5f, 9, 7.5f, 5, 16.5f, 2, 16.5f)); Arrow(g, 2, 21, 7, 21, Guide, 1.1f); },
        ["BeamPlaneCutByEndValueComponent"] = g => { SideBeam(g, 2, 18); CutFill(g, Pts(15, 7.5f, 22, 7.5f, 22, 16.5f, 19, 16.5f)); Arrow(g, 22, 21, 17, 21, Guide, 1.1f); },
        ["BeamPlaneCutByPointAndNormalComponent"] = g => { SideBeam(g, 2, 18); CutFill(g, Pts(14, 7.5f, 22, 7.5f, 22, 16.5f, 18, 16.5f)); Dot(g, 16, 12, Guide); Arrow(g, 16, 12, 21, 13.8f, Guide, 1.1f); },
        ["BeamShortenAtUcsComponent"] = g => { SideBeam(g, 2, 18); CutFill(g, Pts(15, 7.5f, 22, 7.5f, 22, 16.5f, 15, 16.5f)); using (var p = new Pen(Guide, 1f) { DashPattern = new[] { 1.5f, 1.5f } }) g.DrawLine(p, 15, 3, 15, 21); Arrow(g, 15, 21, 21, 21, Cut, 1f); Arrow(g, 15, 21, 15, 17.5f, Select, 1f); },
        ["BeamCutAtObjectComponent"] = g => { Poly(g, Steel, SteelDark, 1.2f, Pts(15, 2, 21, 2, 21, 22, 15, 22)); SideBeam(g, 2, 14, 12, 8); CutFill(g, Pts(14, 7.5f, 15, 7.5f, 15, 16.5f, 14, 16.5f)); },
        ["BeamMitreComponent"] = g => { Poly(g, Steel, SteelDark, 1.2f, Pts(2, 8, 13, 8, 17, 4, 2, 4)); Poly(g, Steel, SteelDark, 1.2f, Pts(13, 8, 17, 4, 17, 22, 13, 22)); using var p = P(Cut, 1.6f); g.DrawLine(p, 13, 8, 17, 4); },
        ["BeamCopeComponent"] = g => { SideBeam(g); CutFill(g, Pts(15, 7.5f, 22.6f, 7.5f, 22.6f, 12, 15, 12)); },
        ["BeamPolycutFromPolyCurveComponent"] = g => { SideBeam(g, 2, 22, 12, 12); CutFill(g, Pts(8, 9, 15, 8.5f, 17, 13, 12, 15.5f, 7, 13.5f)); },
        ["BeamPolycutFromListCurvesComponent"] = g => { SideBeam(g, 2, 22, 12, 12); CutFill(g, Pts(8, 9, 16, 9, 16, 15, 8, 15)); foreach (var (x, y) in new[] { (8f, 9f), (16f, 9f), (16f, 15f), (8f, 15f) }) Dot(g, x, y, Cut, 1.1f); },
        ["BeamPolycutByRectangleComponent"] = g => { SideBeam(g, 2, 22, 12, 12); CutFill(g, Pts(7, 9, 17, 9, 17, 15, 7, 15)); },
        ["BeamPolycutByLengthWidthComponent"] = g => { SideBeam(g, 2, 22, 12, 12); CutFill(g, Pts(7, 9, 17, 9, 17, 15, 7, 15)); Arrow(g, 7, 20, 17, 20, Guide, 1f); },
        ["BeamPolycutByRadiusComponent"] = g => { SideBeam(g, 2, 22, 12, 12); using var path = new GraphicsPath(); path.AddArc(7, 9, 6, 6, 90, 180); path.AddArc(11, 9, 6, 6, 270, 180); path.CloseFigure(); using var b = new SolidBrush(Color.White); using var p = P(Cut, 1.4f); g.FillPath(b, path); g.DrawPath(p, path); },
        ["BeamPolycutByCircleComponent"] = g => { SideBeam(g, 2, 22, 12, 12); CutEllipse(g, 8.5f, 8.5f, 7, 7); },
        // ---------------- Plate features
        ["PlateVertexCutByChamferComponent"] = g => { Poly(g, PlateFill, SteelDark, 1.2f, Pts(3, 3, 14, 3, 21, 10, 21, 21, 3, 21)); using var p = P(Cut, 1.6f); g.DrawLine(p, 14, 3, 21, 10); using var d = new Pen(Cut, 0.9f) { DashPattern = new[] { 1.5f, 1.5f } }; g.DrawLines(d, Pts(14, 3, 21, 3, 21, 10)); },
        ["PlateVertexCutByRadiusComponent"] = g => { using var path = new GraphicsPath(); path.AddLine(3, 3, 13, 3); path.AddArc(5, 3, 16, 16, 270, 90); path.AddLine(21, 11, 21, 21); path.AddLine(21, 21, 3, 21); path.CloseFigure(); using var b = new SolidBrush(PlateFill); using var p = P(SteelDark, 1.2f); g.FillPath(b, path); g.DrawPath(p, path); using var c = P(Cut, 1.6f); g.DrawArc(c, 5, 3, 16, 16, 270, 90); },
        ["PlatePolycutFromPolyCurveComponent"] = g => { FlatPlate(g); CutFill(g, Pts(7, 8, 14, 6, 17, 12, 13, 17, 8, 15)); },
        ["PlatePolycutFromListCurvesComponent"] = g => { FlatPlate(g); CutFill(g, Pts(7, 7, 17, 7, 17, 17, 7, 17)); foreach (var (x, y) in new[] { (7f, 7f), (17f, 7f), (17f, 17f), (7f, 17f) }) Dot(g, x, y, Cut, 1.1f); },
        ["PlatePolycutByLengthAndWidthComponent"] = g => { FlatPlate(g); CutFill(g, Pts(7, 9, 17, 9, 17, 15, 7, 15)); Arrow(g, 7, 19, 17, 19, Guide, 1f); },
        ["PlatePolycutByRadiusComponent"] = g => { FlatPlate(g); using var path = new GraphicsPath(); path.AddArc(7, 8, 8, 8, 90, 180); path.AddArc(9, 8, 8, 8, 270, 180); path.CloseFigure(); using var b = new SolidBrush(Color.White); using var p = P(Cut, 1.4f); g.FillPath(b, path); g.DrawPath(p, path); },
        // holes: circular row (top) shape + variant marker
        ["PlateHolesCircleComponent"] = g => { FlatPlate(g); Hole(g, 8, 8, 2.6f); Hole(g, 16, 8, 2.6f); Hole(g, 8, 16, 2.6f); Hole(g, 16, 16, 2.6f); },
        ["PlateHolesRectComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) Poly(g, Color.White, SteelDark, 1.2f, Pts(x - 2.4f, y - 2.4f, x + 2.4f, y - 2.4f, x + 2.4f, y + 2.4f, x - 2.4f, y + 2.4f)); },
        ["PlateHolesCircularSlottedComponent"] = g => { FlatPlate(g); foreach (var y in new[] { 8f, 16f }) { using var path = new GraphicsPath(); path.AddArc(5, y - 2.4f, 4.8f, 4.8f, 90, 180); path.AddArc(14.2f, y - 2.4f, 4.8f, 4.8f, 270, 180); path.CloseFigure(); using var b = new SolidBrush(Color.White); using var p = P(SteelDark, 1.2f); g.FillPath(b, path); g.DrawPath(p, path); } },
        ["PlateHolesRectSlottedComponent"] = g => { FlatPlate(g); foreach (var y in new[] { 8f, 16f }) Poly(g, Color.White, SteelDark, 1.2f, Pts(5, y - 2.2f, 19, y - 2.2f, 19, y + 2.2f, 5, y + 2.2f)); },
        ["PlateHolesCircularBlindComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { Hole(g, x, y, 2.6f); using var b = new SolidBrush(PlateEdge); g.FillPie(b, x - 2.6f, y - 2.6f, 5.2f, 5.2f, 0, 180); } },
        ["PlateHolesRectBlindComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { Poly(g, Color.White, SteelDark, 1.2f, Pts(x - 2.4f, y - 2.4f, x + 2.4f, y - 2.4f, x + 2.4f, y + 2.4f, x - 2.4f, y + 2.4f)); using var b = new SolidBrush(PlateEdge); g.FillRectangle(b, x - 1.8f, y, 3.6f, 1.8f); } },
        ["PlateHolesCircularSunkComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { Hole(g, x, y, 3.2f); using var p = P(SteelDark, 0.9f); g.DrawEllipse(p, x - 1.5f, y - 1.5f, 3f, 3f); } },
        ["PlateHolesRectSunkComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { Poly(g, Color.White, SteelDark, 1.2f, Pts(x - 3, y - 3, x + 3, y - 3, x + 3, y + 3, x - 3, y + 3)); using var p = P(SteelDark, 0.9f); g.DrawRectangle(p, x - 1.4f, y - 1.4f, 2.8f, 2.8f); } },
        ["PlateHolesCircularThreadedComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { Hole(g, x, y, 2.6f); using var p = new Pen(SteelDark, 0.8f) { DashPattern = new[] { 1f, 1f } }; g.DrawEllipse(p, x - 1.6f, y - 1.6f, 3.2f, 3.2f); } },
        ["PlateHolesRectThreadedComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { Poly(g, Color.White, SteelDark, 1.2f, Pts(x - 2.4f, y - 2.4f, x + 2.4f, y - 2.4f, x + 2.4f, y + 2.4f, x - 2.4f, y + 2.4f)); using var p = new Pen(SteelDark, 0.8f) { DashPattern = new[] { 1f, 1f } }; g.DrawRectangle(p, x - 1.3f, y - 1.3f, 2.6f, 2.6f); } },
        ["PlateHolesCircularPunchMarkComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { using var p = P(SteelDark, 1.1f); g.DrawEllipse(p, x - 2, y - 2, 4, 4); g.DrawLine(p, x - 3, y, x + 3, y); g.DrawLine(p, x, y - 3, x, y + 3); } },
        ["PlateHolesRectPunchMarkComponent"] = g => { FlatPlate(g); foreach (var (x, y) in new[] { (8f, 8f), (16f, 8f), (8f, 16f), (16f, 16f) }) { using var p = P(SteelDark, 1.1f); g.DrawRectangle(p, x - 2, y - 2, 4, 4); g.DrawLine(p, x - 3, y, x + 3, y); g.DrawLine(p, x, y - 3, x, y + 3); } },
        // ---------------- Modify (orange pencil badge)
        ["BeamSetSectionComponent"] = g => { Poly(g, Steel, SteelDark, 1.2f, Pts(3, 3, 17, 3, 17, 6, 11.5f, 6, 11.5f, 14, 17, 14, 17, 17, 3, 17, 3, 14, 8.5f, 14, 8.5f, 6, 3, 6)); Pencil(g); },
        ["BeamSetSystemLineStartPointComponent"] = g => { Bar(g, Pts(6, 16, 21, 5)); Dot(g, 6, 16, Modify, 2.2f); using var d = new Pen(Modify, 1f) { DashPattern = new[] { 1.5f, 1.5f } }; g.DrawLine(d, 6, 16, 1.5f, 19.5f); Pencil(g); },
        ["BeamSetSystemLineEndPointComponent"] = g => { Bar(g, Pts(2, 16, 15, 7)); Dot(g, 15, 7, Modify, 2.2f); using var d = new Pen(Modify, 1f) { DashPattern = new[] { 1.5f, 1.5f } }; g.DrawLine(d, 15, 7, 21, 3); Pencil(g); },
        ["PlateSetPolygonContourComponent"] = g => { FlatPlate(g, 2, 2, 14, 14); using var d = new Pen(Modify, 1.3f) { DashPattern = new[] { 2f, 1.5f } }; g.DrawPolygon(d, Pts(2, 2, 20, 2, 20, 12, 2, 16)); Pencil(g); },
        ["BoltSetSizeComponent"] = g => { foreach (var x in new[] { 6f, 14f }) { Dot(g, x, 12, SteelDark, 3.5f); } Pencil(g); },
        ["BoltSetLayoutComponent"] = g => { foreach (var x in new[] { 4f, 10f, 16f }) foreach (var y in new[] { 8f, 15f }) Dot(g, x, y, SteelDark, 2f); Arrow(g, 14, 20, 21, 20, Modify, 1.2f); },
        ["AnchorSetSizeComponent"] = g => { Bar(g, 2.5f, Pts(9, 3, 9, 18, 13, 21)); Bar(g, 2.5f, Pts(15, 3, 15, 18)); Pencil(g); },
        ["WeldSetPropertiesComponent"] = g => { using var p = new Pen(SteelDark, 3f); g.DrawLine(p, 3, 18, 18, 18); for (int i = 0; i < 4; i++) g.DrawArc(new Pen(Modify, 1.2f), 3 + i * 4, 13, 4, 4, 180, 180); Pencil(g); },
        ["PlateSetThicknessComponent"] = g => { IsoPlate(g, Pts(2, 10, 10, 14, 18, 9, 10, 5)); Arrow(g, 20, 4, 20, 9.5f, Modify, 1.2f); Arrow(g, 20, 15, 20, 11.5f, Modify, 1.2f); Pencil(g); },
        // ---------------- Extract (green arrow badge)
        ["BeamGetBeamDataComponent"] = g => { Bar(g, Pts(2, 15, 18, 5)); using var p = P(Extract, 1.3f); g.DrawLine(p, 2, 15, 18, 5); OutArrow(g); },
        ["BeamGetPointFromStartComponent"] = g => { Bar(g, Pts(2, 15, 18, 5)); Dot(g, 2, 15, Guide); Dot(g, 10, 10, Extract, 2.2f); OutArrow(g); },
        ["PlateGetDataComponent"] = g => { FlatPlate(g, 2, 2, 14, 11); Arrow(g, 2, 15.5f, 16, 15.5f, Extract, 1f); Arrow(g, 18.5f, 2, 18.5f, 13, Extract, 1f); OutArrow(g); },
        // ---------------- Properties (teal tag badge)
        ["PropertyGetObjectPropertiesComponent"] = g => { Bar(g, Pts(2, 13, 18, 4)); using var p = P(Guide, 1.1f); g.DrawLine(p, 3, 18, 11, 18); g.DrawLine(p, 3, 21, 9, 21); TagBadge(g, false); },
        ["PropertySetObjectPropertyComponent"] = g => { Bar(g, Pts(2, 13, 18, 4)); using var p = P(Guide, 1.1f); g.DrawLine(p, 3, 18, 11, 18); g.DrawLine(p, 3, 21, 9, 21); TagBadge(g, true); },
        // ---------------- Selection (blue cursor badge)
        ["SelectAdvanceSteelObjectsComponent"] = g => { Bar(g, Pts(2, 12, 18, 3)); DashedRect(g, 1, 1, 19, 13, Select); Cursor(g); },
        ["BeamSplitComponent"] = g => { Bar(g, Pts(2, 12, 10, 12)); Bar(g, Pts(14, 12, 22, 12)); using var p = new Pen(Select, 1.4f); g.DrawLine(p, 12, 4, 12, 20); },
        ["BeamByCurveComponent"] = g => { using var p = P(Select, 1.6f); g.DrawBezier(p, 2, 20, 6, 4, 14, 22, 21, 4); Bar(g, Pts(3, 15, 19, 8)); },
        ["FoldedPlateComponent"] = g => { IsoPlate(g, Pts(3, 16, 11, 20, 19, 16, 11, 12)); Poly(g, Color.FromArgb(200, 218, 240), Select, 1.2f, Pts(11, 12, 19, 16, 19, 5, 11, 1)); },
        ["TwistedPlateComponent"] = g => { using var p = P(Select, 1.4f); g.DrawLine(p, 3, 20, 21, 17); g.DrawBezier(p, 3, 6, 9, 2, 15, 12, 21, 4);
            for (int i = 0; i <= 4; i++) { float t = i / 4f; using var q = new Pen(Color.FromArgb(70, 110, 160), 1f); g.DrawLine(q, 3 + 18 * t, 20 - 3 * t, 3 + 18 * t, 6 - 2 * t + (float)Math.Sin(t * Math.PI) * 2); } },
        ["PlateByFaceComponent"] = g => { Poly(g, Color.FromArgb(220, 232, 245), Select, 1.2f, Pts(2, 16, 10, 20, 21, 12, 13, 8)); IsoPlate(g, Pts(4, 12, 11, 15, 19, 10, 12, 7)); },
        ["AssemblyDeconstructComponent"] = g => { Bar(g, Pts(3, 18, 3, 4)); IsoPlate(g, Pts(5, 6, 12, 9, 19, 6, 12, 3)); IsoPlate(g, Pts(5, 19, 12, 22, 19, 19, 12, 16)); },
        ["AssemblySetMainPartComponent"] = g => { Bar(g, 3.4f, Pts(3, 18, 3, 4)); IsoPlate(g, Pts(8, 19, 14, 22, 20, 19, 14, 16)); TagBadge(g, true); },
        ["PropertyByValuesComponent"] = g => { Bar(g, Pts(2, 18, 12, 12)); DashedRect(g, 12, 2, 10, 4, Prop); DashedRect(g, 12, 8, 10, 4, Prop); DashedRect(g, 12, 14, 10, 4, Prop); },
        ["MaterialListParam"] = g => { DashedRect(g, 3, 5, 18, 14, Prop); Bar(g, 2.5f, Pts(6, 15, 18, 9)); },
        ["CoatingListParam"] = g => { DashedRect(g, 3, 5, 18, 14, Prop); Bar(g, 2.5f, Pts(6, 9, 18, 9)); Bar(g, 2.5f, Pts(6, 15, 18, 15)); },
        ["ModelRoleListParam"] = g => { DashedRect(g, 3, 5, 18, 14, Prop); Bar(g, 2.5f, Pts(12, 7, 12, 17)); Bar(g, 2.5f, Pts(6, 8, 18, 8)); },
        ["PointFromAsComponent"] = g => { DashedRect(g, 2, 2, 20, 20, Select); Bar(g, 4f, Pts(11, 12, 13, 12)); },
        ["CurveFromAsComponent"] = g => { DashedRect(g, 2, 2, 20, 20, Select); Bar(g, 2.5f, Pts(5, 18, 9, 9, 15, 15, 19, 6)); },
        ["ArcFromAsComponent"] = g => { DashedRect(g, 2, 2, 20, 20, Select); using var pn = new Pen(Color.FromArgb(60, 60, 60), 2.5f); g.DrawArc(pn, 5, 6, 14, 14, 180, 180); },
        ["CircleFromAsComponent"] = g => { DashedRect(g, 2, 2, 20, 20, Select); using var pn = new Pen(Color.FromArgb(60, 60, 60), 2.5f); g.DrawEllipse(pn, 6, 6, 12, 12); },
        ["CurveToAsComponent"] = g => { Bar(g, 2.5f, Pts(3, 18, 7, 9, 12, 15, 16, 6)); DashedRect(g, 13, 13, 9, 9, Select); },
        ["PointToAsComponent"] = g => { Dot(g, 5, 18, SteelDark, 2.5f); Dot(g, 10, 8, SteelDark, 2.5f); Dot(g, 15, 15, SteelDark, 2.5f); DashedRect(g, 13, 13, 9, 9, Select); },
        ["BrepToAsComponent"] = g => { using var b = new SolidBrush(Steel); using var o = new Pen(SteelDark, 1.2f); var pts = new[] { new PointF(3, 9), new PointF(11, 5), new PointF(19, 9), new PointF(19, 18), new PointF(11, 22), new PointF(3, 18) }; g.FillPolygon(b, pts); g.DrawPolygon(o, pts); g.DrawLine(o, 3, 9, 11, 13); g.DrawLine(o, 19, 9, 11, 13); g.DrawLine(o, 11, 13, 11, 22); DashedRect(g, 13, 13, 9, 9, Select); },
        ["BlockToAsComponent"] = g => { DashedRect(g, 3, 3, 9, 9, Select); Bar(g, 2.5f, Pts(14, 20, 20, 14)); DashedRect(g, 13, 13, 9, 9, Select); },
        ["RhinoBlockToAsComponent"] = g => { Poly(g, PlateFill, SteelDark, 1.1f, Pts(3, 3, 12, 3, 12, 12, 3, 12)); Dot(g, 3, 12, Select, 2.2f); Bar(g, 2.5f, Pts(14, 20, 20, 14)); DashedRect(g, 13, 13, 9, 9, Select); },
        ["RhinoBlockListParam"] = g => { DashedRect(g, 3, 5, 18, 14, Select); Poly(g, PlateFill, SteelDark, 1.1f, Pts(6, 8, 13, 8, 13, 15, 6, 15)); Poly(g, Steel, SteelDark, 0.9f, Pts(15, 10, 20, 10, 17.5f, 13.5f)); },
        ["AsBlockListParam"] = g => { DashedRect(g, 3, 5, 18, 14, Select); Bar(g, 3f, Pts(6, 9, 19, 9)); IsoPlate(g, Pts(6, 15, 11, 17.5f, 16, 15, 11, 12.5f)); },
        ["AsMoveComponent"] = g => { IsoPlate(g, Pts(2, 15, 7, 17.5f, 12, 15, 7, 12.5f)); Arrow(g, 7, 14, 18, 5, SteelDark, 2f); DashedRect(g, 14, 2, 8, 8, Select); },
        ["AsRotateComponent"] = g => { IsoPlate(g, Pts(2, 15, 7, 17.5f, 12, 15, 7, 12.5f)); using (var pn = new Pen(SteelDark, 2f)) g.DrawArc(pn, 5, 3, 14, 14, 200, 230); Arrow(g, 15.5f, 4.5f, 18.5f, 7.5f, SteelDark, 2f); DashedRect(g, 14, 13, 8, 8, Select); },
        ["AsUcsComponent"] = g => { Arrow(g, 5, 18, 19, 18, Color.FromArgb(200, 40, 40), 2f); Arrow(g, 5, 18, 5, 4, Color.FromArgb(40, 150, 40), 2f); Arrow(g, 5, 18, 13, 10, Color.FromArgb(40, 80, 200), 2f); DashedRect(g, 14, 2, 8, 8, Select); },
        ["AsObjectsCopyComponent"] = g => { Bar(g, 3f, Pts(3, 8, 11, 8)); Bar(g, 3f, Pts(13, 18, 21, 18)); Bar(g, 1.5f, Pts(8, 11, 15, 15)); },
        ["BakeToAsComponent"] = g => { Bar(g, Pts(2, 16, 14, 10)); Bar(g, Pts(2, 21, 14, 15)); DashedRect(g, 15, 2, 22, 9, Select); },
        ["FindLinkedComponentComponent"] = g => { Bar(g, Pts(2, 12, 12, 6)); DashedRect(g, 10, 1, 13, 10, Select); Cursor(g); },
        ["GetSteelObjectsByTypeComponent"] = g => { Bar(g, 3.4f, Pts(2, 6, 14, 6)); Bar(g, 3.4f, Pts(2, 12, 14, 12)); IsoPlate(g, Pts(2, 18, 7, 20.5f, 12, 18, 7, 15.5f)); Cursor(g); },
        ["FilterSelectionByTypeComponent"] = g => { Poly(g, Color.FromArgb(220, 232, 245), Select, 1.2f, Pts(2, 3, 18, 3, 12, 10, 12, 17, 8, 19, 8, 10)); Cursor(g); },
    };
}

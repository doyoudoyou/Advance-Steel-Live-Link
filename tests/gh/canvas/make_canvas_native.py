#! python 3
# Phase 4.1-4.3 canvas: native GH geometry -> AS.
#   Row 1 (y 0..): Line / Arc / Polyline / Spline -> Beam.ByCurve (value list "approx": polyline | arcs; slider "tol")
#   Row 2 (y 6000..): Box 600x400x200 + disc r300 + rectangle 1000x500 -> Plate.ByFace (value list "side")
#   FindLinkedComponent with a Button.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_native.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_native.gh")
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    if not gha: raise Exception("ASLL.LiveLink.gha not found under " + lib)
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_ValueList, GH_ValueListItem, GH_Panel, GH_NumberSlider, GH_ButtonObject
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Brep
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve, LineCurve, Line, Arc, ArcCurve, Curve, Circle, Box, Plane, Interval, Vector3d, PlaneSurface, Brep
    from System.Drawing import PointF, RectangleF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def inp(c, name): return [q for q in c.Params.Input if q.Name == name][0]
    def out(c, name): return [q for q in c.Params.Output if q.Name == name][0]
    def fix(p, *vals):
        p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
    def vlist(nick, items, x, y):
        v = GH_ValueList(); v.CreateAttributes(); v.ListItems.Clear()
        for name, expr in items: v.ListItems.Add(GH_ValueListItem(name, expr))
        v.NickName = nick; v.SelectItem(0); return place(v, x, y)
    def panel(src, x, y, nick, w=300, h=90):
        pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = nick; pn.Attributes.Pivot = PointF(x, y)
        pn.Attributes.Bounds = RectangleF(x, y, w, h); doc.AddObject(pn, False)
        if src is not None: pn.AddSource(src)
        return pn
    def proxy(name, cat=None):
        ps = [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name == name and (cat is None or q.Desc.Category == cat)]
        if not ps: raise Exception("component not found: " + name)
        return ps[0].CreateInstance()
    def geo(kind, val, nick, x, y):
        p = proxy(kind, "Params"); p.NickName = nick; place(p, x, y); fix(p, val); return p
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"

    # ---- beams
    line = LineCurve(Line(Point3d(0, 0, 0), Point3d(4000, 0, 0)))
    arc = ArcCurve(Arc(Point3d(0, 2000, 0), Point3d(2000, 3000, 0), Point3d(4000, 2000, 0)))
    poly = PolylineCurve(Polyline([Point3d(6000, 0, 0), Point3d(8000, 0, 0), Point3d(8000, 2000, 0), Point3d(10000, 2000, 0)]))
    spline = Curve.CreateInterpolatedCurve([Point3d(6000, 3000, 0), Point3d(7500, 3800, 0), Point3d(9000, 3200, 0), Point3d(10500, 4000, 0)], 3)
    cL = geo("Curve", GH_Curve(line), "Line", 40, 40)
    cA = geo("Curve", GH_Curve(arc), "Arc", 40, 90)
    cP = geo("Curve", GH_Curve(poly), "Polyline", 40, 140)
    cS = geo("Curve", GH_Curve(spline), "Spline", 40, 190)
    ap = vlist("approx", [("polyline", "\"polyline\""), ("arcs", "\"arcs\"")], 40, 250)
    tol = GH_NumberSlider(); tol.CreateAttributes(); tol.Slider.Minimum = System.Decimal(1); tol.Slider.Maximum = System.Decimal(100)
    tol.Slider.DecimalPlaces = 0; tol.SetSliderValue(System.Decimal(1)); tol.NickName = "tol"; place(tol, 40, 300)
    bc = place(G.BeamByCurveComponent(), 300, 120); bc.NickName = "beams"
    for c in (cL, cA, cP, cS): inp(bc, "curve").AddSource(c)
    fix(inp(bc, "section"), GH_String(SEC)); inp(bc, "approximation").AddSource(ap); inp(bc, "tolerance").AddSource(tol)
    panel(out(bc, "kind"), 520, 40, "kind", 220, 120)
    panel(out(bc, "deviation"), 520, 170, "deviation", 220, 120)

    # ---- plates
    box = Box(Plane(Point3d(0, 6000, 0), Vector3d.ZAxis), Interval(0, 600), Interval(0, 400), Interval(0, 200)).ToBrep()
    disc = Brep.CreatePlanarBreps(ArcCurve(Circle(Point3d(2000, 6200, 0), 300)), 0.01)[0]
    rect = Brep.CreateFromSurface(PlaneSurface(Plane(Point3d(3000, 6000, 0), Vector3d.ZAxis), Interval(0, 1000), Interval(0, 500)))
    bB = geo("Brep", GH_Brep(box), "Box", 40, 420)
    bD = geo("Brep", GH_Brep(disc), "Disc", 40, 470)
    bR = geo("Brep", GH_Brep(rect), "Rectangle", 40, 520)
    side = vlist("side", [("normal", "\"normal\""), ("reverse", "\"reverse\""), ("center", "\"center\"")], 40, 580)
    pf = place(G.PlateByFaceComponent(), 300, 480); pf.NickName = "plates"
    for b in (bB, bD, bR): inp(pf, "brep").AddSource(b)
    fix(inp(pf, "thickness"), GH_Number(20)); inp(pf, "side").AddSource(side)
    panel(out(pf, "face"), 520, 420, "face", 220, 150)

    # ---- find
    btn = GH_ButtonObject(); btn.NickName = "Find"; place(btn, 40, 700)
    fl = place(G.FindLinkedComponentComponent(), 300, 700)
    inp(fl, "run").AddSource(btn)
    panel(out(fl, "components"), 520, 660, "found components", 300, 80)
    panel(out(fl, "steelObjects"), 520, 750, "AS objects", 300, 60)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_native.txt"), "w").write("\n".join(lines))
print("\n".join(lines))

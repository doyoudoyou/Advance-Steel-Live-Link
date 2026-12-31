#! python 3
# Remaining creation components on one canvas.
#  slider L (2000..4000, start 3000):
#    StraightBeam.ByLine        (0,0,0)->(L,0,0)
#    BentBeam.ByStartPointEndPoint (0,1500)-(L/2,2100)-(L,1500)
#    BentBeam.ByArc             fixed arc (0,3000)-(1500,3500)-(3000,3000)   (no slider)
#    PolyBeam.ByPolyCurve       (0,4500)->(L,4500)->(L,5500)
#  slider P (300..600, start 400):
#    Plate.ByRectanglarByPointandNormal  origin (0,7000), normal Z, P x 300, corner 0
#    Plate.ByThreePoints        O (0,8000)  X (P,8000)  Y (0,8300)
#    Plate.ByTwoDiagonalPointsByCS  WorldXY, (0,9000) -> (P,9300)
#    Plate.ByLengthEdge         line (0,10000)->(P,10000), normal Z, width 250
#  existing notched plate (mk7) -> Plate.SetPolygonContour (0,11000)(P,11000)(P,11400)(0,11400)
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, traceback
OUT = ASLL_TMP + "/make_gh25_result.txt"
GH = ASLL_TMP + "/canvas_create.gh"
HJ = ASLL_TMP + "/mk7_handles.json"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_String, Param_Point, Param_Number
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Boolean, GH_Integer, GH_Vector, GH_Plane, GH_Arc
    from Rhino.Geometry import Point3d, Vector3d, Plane, Arc
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    h = json.load(open(HJ))
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def proxy(name, cat=None):
        return [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name.lower() == name.lower() and (cat is None or q.Desc.Category == cat)][0].CreateInstance()
    def inp(c, name):
        for p in c.Params.Input:
            if p.Name == name: return p
        raise Exception("no input %s on %s: %s" % (name, c.Name, [p.Name for p in c.Params.Input]))
    def fixv(c, name, *vals):
        p = inp(c, name); p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
    def slider(nick, lo, hi, v, x, y):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = 0; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    def pt(xsrc, y, x0, yy, xfix=None, ysrc=None):
        c = proxy("Construct Point"); place(c, x0, yy)
        if xsrc is not None: c.Params.Input[0].AddSource(xsrc)
        else: c.Params.Input[0].PersistentData.Clear(); c.Params.Input[0].PersistentData.Append(GH_Number(xfix))
        c.Params.Input[1].PersistentData.Clear(); c.Params.Input[1].PersistentData.Append(GH_Number(y))
        return c.Params.Output[0]
    def fpt(x, y, px, py):
        p = Param_Point(); p.PersistentData.Append(GH_Point(Point3d(x, y, 0))); place(p, px, py); return p
    def sec(c): fixv(c, "section", GH_String(SEC))
    L = slider("L", 2000, 4000, 3000, 40, 100)
    half = proxy("Division", "Maths"); place(half, 200, 160); half.Params.Input[0].AddSource(L)
    half.Params.Input[1].PersistentData.Clear(); half.Params.Input[1].PersistentData.Append(GH_Number(2))
    # ByLine
    ln = proxy("Line"); place(ln, 420, 60); ln.Params.Input[0].AddSource(fpt(0, 0, 300, 40)); ln.Params.Input[1].AddSource(pt(L, 0, 300, 80))
    bl = place(G.StraightBeamByLineComponent(), 620, 60); inp(bl, "line").AddSource(ln.Params.Output[0]); sec(bl)
    # BentBeam 3 points
    bb = place(G.BentBeamComponent(), 620, 180)
    inp(bb, "startPoint").AddSource(fpt(0, 1500, 300, 140)); inp(bb, "pointOnArc").AddSource(pt(half.Params.Output[0], 2100, 300, 180)); inp(bb, "endPoint").AddSource(pt(L, 1500, 300, 220)); sec(bb)
    # ByArc fixed
    ba = place(G.BentBeamByArcComponent(), 620, 300); fixv(ba, "arc", GH_Arc(Arc(Point3d(0, 3000, 0), Point3d(1500, 3500, 0), Point3d(3000, 3000, 0)))); sec(ba)
    # PolyBeam
    pl = proxy("PolyLine", "Curve"); place(pl, 420, 400)
    for s in (fpt(0, 4500, 300, 360), pt(L, 4500, 300, 400), pt(L, 5500, 300, 440)): pl.Params.Input[0].AddSource(s)
    pb = place(G.PolyBeamComponent(), 620, 400); inp(pb, "polyCurve").AddSource(pl.Params.Output[0]); sec(pb)
    # plates
    P = slider("P", 300, 600, 400, 40, 560)
    pn = place(G.PlateByRectangularByPointAndNormalComponent(), 620, 520)
    fixv(pn, "origin", GH_Point(Point3d(0, 7000, 0))); fixv(pn, "normal", GH_Vector(Vector3d.ZAxis)); inp(pn, "length").AddSource(P)
    fixv(pn, "width", GH_Number(300)); fixv(pn, "corner", GH_Integer(0)); fixv(pn, "thickness", GH_Number(15))
    tp = place(G.PlateByThreePointsComponent(), 620, 640)
    fixv(tp, "orginPoint", GH_Point(Point3d(0, 8000, 0))); inp(tp, "xDirectionPoint").AddSource(pt(P, 8000, 300, 640)); fixv(tp, "yDirectionPoint", GH_Point(Point3d(0, 8300, 0))); fixv(tp, "thickness", GH_Number(15))
    td = place(G.PlateByTwoDiagonalPointsByCSComponent(), 620, 760)
    fixv(td, "cs", GH_Plane(Plane.WorldXY)); fixv(td, "cornerPoint1", GH_Point(Point3d(0, 9000, 0))); inp(td, "cornerPoint2").AddSource(pt(P, 9300, 300, 760)); fixv(td, "thickness", GH_Number(15))
    le = proxy("Line"); place(le, 420, 880); le.Params.Input[0].AddSource(fpt(0, 10000, 300, 860)); le.Params.Input[1].AddSource(pt(P, 10000, 300, 900))
    lp = place(G.PlateByLengthEdgeComponent(), 620, 880)
    inp(lp, "line").AddSource(le.Params.Output[0]); fixv(lp, "normal", GH_Vector(Vector3d.ZAxis)); fixv(lp, "width", GH_Number(250)); fixv(lp, "thickness", GH_Number(15))
    # contour of the existing notched plate: width P+100
    cpl = proxy("PolyLine", "Curve"); place(cpl, 420, 1020)
    for s in (fpt(0, 11000, 300, 980), pt(P, 11000, 300, 1010), pt(P, 11400, 300, 1040), fpt(0, 11400, 300, 1070)): cpl.Params.Input[0].AddSource(s)
    cpl.Params.Input[1].PersistentData.Clear(); cpl.Params.Input[1].PersistentData.Append(GH_Boolean(True))
    hp = Param_String(); hp.NickName = "notched plate " + h["plate"]; hp.PersistentData.Append(GH_String(h["plate"])); place(hp, 420, 1100)
    sc = place(G.PlateSetPolygonContourComponent(), 620, 1040)
    inp(sc, "steelObject").AddSource(hp); inp(sc, "polygon").AddSource(cpl.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

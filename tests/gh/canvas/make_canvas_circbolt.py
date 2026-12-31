#! python 3
# Circular bolt canvas. Slider Radius (60..180, start 100) drives CircularBoltPattern.AtCentrePoint
# (6 x d20, centre (200,200,20)) on plate A 400x400 t20 at origin.
# Plate B 400x400 t20 at x 1000 with CircularBoltPattern.ByCircle: circle r120 at (1200,200,20), refVec X, 8 bolts (fixed).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh10_result.txt"
GH = ASLL_TMP + "/canvas_circbolt.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_Point, Param_Curve, Param_Vector, Param_Circle
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Point, GH_Curve, GH_Vector, GH_Circle
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve, Circle
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def sq(x0):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, 0, 0), Point3d(x0 + 400, 0, 0), Point3d(x0 + 400, 400, 0), Point3d(x0, 400, 0), Point3d(x0, 0, 0)])))
    pl = place(G.PlateByPolygonComponent(), 420, 60)
    pl.Params.Input[0].AddSource(par(Param_Curve, "plates A,B", [sq(0), sq(1000)], 240, 40))
    pl.Params.Input[1].AddSource(par(Param_Number, "t20", [GH_Number(20)], 240, 80))
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(60); sl.Slider.Maximum = System.Decimal(180)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(100)); sl.NickName = "Radius"
    place(sl, 40, 260)
    # first plate handle only: List Item would need a native component; use a Python-free path:
    # the AtCentrePoint bolts connect to BOTH plates? no -> split handles with Param_String is static, so use List Item.
    LI = [px for px in Grasshopper.Instances.ComponentServer.ObjectProxies if px.Desc.Name == "List Item" and px.Desc.Category == "Sets" and not px.Obsolete][0].Guid
    li0 = place(Grasshopper.Instances.ComponentServer.EmitObject(LI), 620, 160); li0.Params.Input[0].AddSource(pl.Params.Output[0]); li0.Params.Input[1].AddSource(par(Param_Integer, "i0", [GH_Integer(0)], 480, 190))
    li1 = place(Grasshopper.Instances.ComponentServer.EmitObject(LI), 620, 420); li1.Params.Input[0].AddSource(pl.Params.Output[0]); li1.Params.Input[1].AddSource(par(Param_Integer, "i1", [GH_Integer(1)], 480, 450))
    a = place(G.CircularBoltPatternAtCentrePointComponent(), 860, 220)
    a.Params.Input[0].AddSource(par(Param_Point, "centre A", [GH_Point(Point3d(200, 200, 20))], 700, 200))
    a.Params.Input[2].AddSource(sl)
    a.Params.Input[3].AddSource(li0.Params.Output[0])
    a.Params.Input[5].AddSource(par(Param_Integer, "N6", [GH_Integer(6)], 700, 280))
    b = place(G.CircularBoltPatternByCircleComponent(), 860, 460)
    b.Params.Input[0].AddSource(par(Param_Circle, "circle B r120", [GH_Circle(Circle(Plane(Point3d(1200, 200, 20), Vector3d.ZAxis), 120))], 700, 440))
    b.Params.Input[1].AddSource(par(Param_Vector, "refVec X", [GH_Vector(Vector3d(1, 0, 0))], 700, 470))
    b.Params.Input[2].AddSource(li1.Params.Output[0])
    b.Params.Input[4].AddSource(par(Param_Integer, "N8", [GH_Integer(8)], 700, 520))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

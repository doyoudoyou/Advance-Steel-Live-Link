#! python 3
# Batch 3 canvas (shape cuts). Slider R (30..60, start 40) drives PlatePolycut.ByRadius (plate y 1000) and
# BeamPolycut.ByRadius (beam y 3000) radius. Plates 400x400 t20 first vertex (0, y0); beams UB254 0..3000 along X.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh13_result.txt"
GH = ASLL_TMP + "/canvas_shapecut.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_Point, Param_String, Param_Curve, Param_Vector, Param_Circle
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Point, GH_String, GH_Curve, GH_Vector, GH_Circle
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve, Circle
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def num(nick, v, x, y): return par(Param_Number, nick, [GH_Number(v)], x, y)
    def inte(nick, v, x, y): return par(Param_Integer, nick, [GH_Integer(v)], x, y)
    sec = par(Param_String, "section", [GH_String(SEC)], 20, 20)
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(30); sl.Slider.Maximum = System.Decimal(60)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(40)); sl.NickName = "R"
    place(sl, 20, 300)
    def plate(y, row):
        p = place(G.PlateByPolygonComponent(), 300, row)
        crv = GH_Curve(PolylineCurve(Polyline([Point3d(0, y, 0), Point3d(400, y, 0), Point3d(400, y + 400, 0), Point3d(0, y + 400, 0), Point3d(0, y, 0)])))
        p.Params.Input[0].AddSource(par(Param_Curve, "plate y%d" % y, [crv], 160, row - 10))
        p.Params.Input[1].AddSource(num("t20 y%d" % y, 20, 160, row + 10)); return p
    def beam(y, row):
        b = place(G.StraightBeamByPointsComponent(), 300, row)
        b.Params.Input[0].AddSource(par(Param_Point, "s%d" % y, [GH_Point(Point3d(0, y, 0))], 160, row - 20))
        b.Params.Input[1].AddSource(par(Param_Point, "e%d" % y, [GH_Point(Point3d(3000, y, 0))], 160, row))
        b.Params.Input[2].AddSource(sec); return b
    X = 700
    # plate y 0: 100 x 60 rectangle, corner 0 at local (200, 200) -> x 200..300, y 200..260
    pa = plate(0, 60)
    c = place(G.PlatePolycutByLengthAndWidthComponent(), X, 60)
    c.Params.Input[0].AddSource(pa.Params.Output[0]); c.Params.Input[1].AddSource(num("L100", 100, X - 150, 40)); c.Params.Input[2].AddSource(num("W60", 60, X - 150, 60))
    c.Params.Input[3].AddSource(num("x200", 200, X - 150, 80)); c.Params.Input[4].AddSource(num("y200", 200, X - 150, 100)); c.Params.Input[5].AddSource(inte("corner0", 0, X - 150, 120))
    # plate y 1000: circle radius = slider, centred at local (200, 200)
    pb = plate(1000, 200)
    c = place(G.PlatePolycutByRadiusComponent(), X, 200)
    c.Params.Input[0].AddSource(pb.Params.Output[0]); c.Params.Input[1].AddSource(sl)
    c.Params.Input[2].AddSource(num("x200 b", 200, X - 150, 200)); c.Params.Input[3].AddSource(num("y200 b", 200, X - 150, 220))
    # beam y 3000: web circle radius = slider at (1500, 3000, 0)
    b0 = beam(3000, 360)
    c = place(G.BeamPolycutByRadiusComponent(), X, 360)
    c.Params.Input[0].AddSource(b0.Params.Output[0])
    c.Params.Input[1].AddSource(par(Param_Point, "web centre", [GH_Point(Point3d(1500, 3000, 0))], X - 150, 340))
    c.Params.Input[2].AddSource(par(Param_Vector, "normal Y", [GH_Vector(Vector3d(0, 1, 0))], X - 150, 360))
    c.Params.Input[3].AddSource(par(Param_Vector, "lengthVec X", [GH_Vector(Vector3d(1, 0, 0))], X - 150, 380))
    c.Params.Input[4].AddSource(sl)
    # beam y 4000: ByCircle r50 drawn at (1000, 4000, 30), normal Y
    b1 = beam(4000, 500)
    c = place(G.BeamPolycutByCircleComponent(), X, 500)
    c.Params.Input[0].AddSource(b1.Params.Output[0])
    c.Params.Input[1].AddSource(par(Param_Circle, "web circle", [GH_Circle(Circle(Plane(Point3d(1000, 4000, 30), Vector3d(0, 1, 0)), 50))], X - 150, 490))
    c.Params.Input[2].AddSource(par(Param_Vector, "lengthVec X b", [GH_Vector(Vector3d(1, 0, 0))], X - 150, 510))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

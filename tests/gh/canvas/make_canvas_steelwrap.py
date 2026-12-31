#! python 3
# Steel wrap-up canvas (batches 1+2, 9 components). Slider S (100..180, start 120) drives
# the BeamPolycut.ByLengthWidth cut length (beam y=0) and the CircularAnchorPattern.AtCentrePoint radius (plate B).
# Beams UB254 0..3000 along X at y = 0,1000,...,5000. Plates 400x400 t20 at x 5000..5400, y 0 / 1000 / 2000.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh12_result.txt"
GH = ASLL_TMP + "/canvas_steelwrap.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Data import GH_Path
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_Point, Param_String, Param_Curve, Param_Vector, Param_Circle
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Point, GH_String, GH_Curve, GH_Vector, GH_Circle
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve, LineCurve, Circle
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    TOP = 125.7
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def num(nick, v, x, y): return par(Param_Number, nick, [GH_Number(v)], x, y)
    def inte(nick, v, x, y): return par(Param_Integer, nick, [GH_Integer(v)], x, y)
    def poly(*pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts] + [Point3d(*pts[0])])))
    sec = par(Param_String, "section", [GH_String(SEC)], 20, 20)
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(100); sl.Slider.Maximum = System.Decimal(180)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(120)); sl.NickName = "S"
    place(sl, 20, 600)
    def beam(y, row):
        b = place(G.StraightBeamByPointsComponent(), 300, row)
        b.Params.Input[0].AddSource(par(Param_Point, "s%d" % y, [GH_Point(Point3d(0, y, 0))], 160, row - 20))
        b.Params.Input[1].AddSource(par(Param_Point, "e%d" % y, [GH_Point(Point3d(3000, y, 0))], 160, row))
        b.Params.Input[2].AddSource(sec); return b
    def plate(y, row):
        p = place(G.PlateByPolygonComponent(), 300, row)
        p.Params.Input[0].AddSource(par(Param_Curve, "plate y%d" % y, [poly((5000, y, 0), (5400, y, 0), (5400, y + 400, 0), (5000, y + 400, 0))], 160, row - 10))
        p.Params.Input[1].AddSource(num("t20 y%d" % y, 20, 160, row + 10)); return p
    X = 700
    # beam 0: ByLengthWidth (slider = length)
    b0 = beam(0, 60)
    c = place(G.BeamPolycutByLengthWidthComponent(), X, 60)
    c.Params.Input[0].AddSource(b0.Params.Output[0])
    c.Params.Input[1].AddSource(par(Param_Point, "insert", [GH_Point(Point3d(1500, 0, 0))], X - 150, 40))
    c.Params.Input[2].AddSource(par(Param_Vector, "normal Y", [GH_Vector(Vector3d(0, 1, 0))], X - 150, 60))
    c.Params.Input[3].AddSource(par(Param_Vector, "lengthVec X", [GH_Vector(Vector3d(1, 0, 0))], X - 150, 80))
    c.Params.Input[4].AddSource(sl); c.Params.Input[5].AddSource(num("W100", 100, X - 150, 100))
    # beam 1: ByRectangle (XZ window)
    b1 = beam(1000, 180)
    c = place(G.BeamPolycutByRectangleComponent(), X, 180)
    c.Params.Input[0].AddSource(b1.Params.Output[0])
    c.Params.Input[1].AddSource(par(Param_Curve, "rect XZ", [poly((1400, 1000, -50), (1600, 1000, -50), (1600, 1000, 50), (1400, 1000, 50))], X - 150, 180))
    # beam 2: FromListCurves (triangle window)
    b2 = beam(2000, 300)
    c = place(G.BeamPolycutFromListCurvesComponent(), X, 300)
    c.Params.Input[0].AddSource(b2.Params.Output[0])
    segs = Param_Curve(); segs.NickName = "triangle segments"
    tri = [(1400, 2000, -60), (1600, 2000, -60), (1500, 2000, 60)]
    for a, b in [(tri[0], tri[1]), (tri[1], tri[2]), (tri[2], tri[0])]: segs.PersistentData.Append(GH_Curve(LineCurve(Point3d(*a), Point3d(*b))), GH_Path(0))
    place(segs, X - 150, 300); c.Params.Input[1].AddSource(segs)
    # beam 3: rectangular studs on the top flange
    b3 = beam(3000, 420)
    c = place(G.RectangularShearStudsPatternByRectangleComponent(), X, 420)
    c.Params.Input[0].AddSource(par(Param_Curve, "stud rect", [poly((1300, 2970, TOP), (1700, 2970, TOP), (1700, 3030, TOP), (1300, 3030, TOP))], X - 150, 400))
    c.Params.Input[1].AddSource(b3.Params.Output[0]); c.Params.Input[2].AddSource(num("L100", 100, X - 150, 420)); c.Params.Input[3].AddSource(num("D19", 19, X - 150, 440))
    c.Params.Input[4].AddSource(inte("Nx3", 3, X - 150, 460))
    # beam 4: circular studs AtCentrePoint 6 x r50
    b4 = beam(4000, 540)
    c = place(G.CircularShearStudsPatternAtCentrePointComponent(), X, 540)
    c.Params.Input[0].AddSource(par(Param_Point, "stud centre", [GH_Point(Point3d(1500, 4000, TOP))], X - 150, 520))
    c.Params.Input[2].AddSource(num("r50", 50, X - 150, 540)); c.Params.Input[3].AddSource(b4.Params.Output[0])
    c.Params.Input[4].AddSource(num("L100 c", 100, X - 150, 560)); c.Params.Input[5].AddSource(num("D19 c", 19, X - 150, 580)); c.Params.Input[6].AddSource(inte("N6", 6, X - 150, 600))
    # beam 5: circular studs ByCircle 9 x r50 (Dynamo default count)
    b5 = beam(5000, 660)
    c = place(G.CircularShearStudsPatternByCircleComponent(), X, 660)
    c.Params.Input[0].AddSource(par(Param_Circle, "stud circle", [GH_Circle(Circle(Plane(Point3d(1500, 5000, TOP), Vector3d.ZAxis), 50))], X - 150, 640))
    c.Params.Input[1].AddSource(par(Param_Vector, "ref X", [GH_Vector(Vector3d(1, 0, 0))], X - 150, 660))
    c.Params.Input[2].AddSource(b5.Params.Output[0]); c.Params.Input[3].AddSource(num("L80", 80, X - 150, 680)); c.Params.Input[4].AddSource(num("D13", 13, X - 150, 700))
    # plate A: rectangular anchors 3x2 by rectangle
    pa = plate(0, 800)
    c = place(G.RectangularAnchorPatternByRectangleComponent(), X, 800)
    c.Params.Input[0].AddSource(par(Param_Curve, "anchor rect", [poly((5100, 100, 20), (5300, 100, 20), (5300, 300, 20), (5100, 300, 20))], X - 150, 780))
    c.Params.Input[1].AddSource(inte("Nx3 a", 3, X - 150, 800)); c.Params.Input[3].AddSource(pa.Params.Output[0])
    # plate B: circular anchors AtCentrePoint, radius = slider
    pb = plate(1000, 920)
    c = place(G.CircularAnchorPatternAtCentrePointComponent(), X, 920)
    c.Params.Input[0].AddSource(par(Param_Point, "anchor centre", [GH_Point(Point3d(5200, 1200, 20))], X - 150, 900))
    c.Params.Input[2].AddSource(sl); c.Params.Input[3].AddSource(pb.Params.Output[0])
    # plate C: circular anchors ByCircle r100 x 5, ref Y
    pc = plate(2000, 1040)
    c = place(G.CircularAnchorPatternByCircleComponent(), X, 1040)
    c.Params.Input[0].AddSource(par(Param_Circle, "anchor circle", [GH_Circle(Circle(Plane(Point3d(5200, 2200, 20), Vector3d.ZAxis), 100))], X - 150, 1020))
    c.Params.Input[1].AddSource(par(Param_Vector, "ref Y", [GH_Vector(Vector3d(0, 1, 0))], X - 150, 1040))
    c.Params.Input[2].AddSource(pc.Params.Output[0]); c.Params.Input[4].AddSource(inte("N5", 5, X - 150, 1060))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

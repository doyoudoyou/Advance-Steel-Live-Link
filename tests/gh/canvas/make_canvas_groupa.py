#! python 3
# Group A canvas. Slider Len (300..800, start 400) drives the length of 5 Plate.ByRectanglarByCS plates
# (width 200, t10) at origins (0, 1500*j, 0) with corner 0,1,2,3,-1. A 500 mm UB254 column
# (StraightBeam.ByStartPointDirectionLength) stands on each origin as a marker.
# Plate B 500x400 t20 at x 3000 with RectangularBoltPattern.ByRectangle 4x3 on rectangle (3100,100)-(3400,300).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh9_result.txt"
GH = ASLL_TMP + "/canvas_groupa.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_Plane, Param_Point, Param_String, Param_Curve, Param_Vector
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Plane, GH_Point, GH_String, GH_Curve, GH_Vector
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    org = [Point3d(0, 1500 * j, 0) for j in range(5)]
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(300); sl.Slider.Maximum = System.Decimal(800)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(400)); sl.NickName = "Len"
    place(sl, 40, 120)
    pc = place(G.PlateByRectangularByCSComponent(), 420, 60)
    pc.Params.Input[0].AddSource(par(Param_Plane, "origins", [GH_Plane(Plane(o, Vector3d.ZAxis)) for o in org], 240, 20))
    pc.Params.Input[1].AddSource(sl)
    pc.Params.Input[2].AddSource(par(Param_Number, "W200", [GH_Number(200)], 240, 80))
    pc.Params.Input[3].AddSource(par(Param_Integer, "corner 0,1,2,3,-1", [GH_Integer(x) for x in (0, 1, 2, 3, -1)], 240, 110))
    pc.Params.Input[4].AddSource(par(Param_Number, "t10", [GH_Number(10)], 240, 140))
    col = place(G.StraightBeamByStartPointDirectionLengthComponent(), 420, 300)
    col.Params.Input[0].AddSource(par(Param_Point, "origin markers", [GH_Point(o) for o in org], 240, 260))
    col.Params.Input[1].AddSource(par(Param_Vector, "up", [GH_Vector(Vector3d(0, 0, 1))], 240, 290))
    col.Params.Input[2].AddSource(par(Param_Vector, "orient X", [GH_Vector(Vector3d(1, 0, 0))], 240, 320))
    col.Params.Input[3].AddSource(par(Param_Number, "L500", [GH_Number(500)], 240, 350))
    col.Params.Input[4].AddSource(par(Param_String, "section", [GH_String(SEC)], 240, 380))
    pb = place(G.PlateByPolygonComponent(), 420, 520)
    pb.Params.Input[0].AddSource(par(Param_Curve, "plate B", [GH_Curve(PolylineCurve(Polyline([Point3d(3000, 0, 0), Point3d(3500, 0, 0), Point3d(3500, 400, 0), Point3d(3000, 400, 0), Point3d(3000, 0, 0)])))], 240, 500))
    pb.Params.Input[1].AddSource(par(Param_Number, "t20", [GH_Number(20)], 240, 540))
    br = place(G.RectangularBoltPatternByRectangleComponent(), 700, 520)
    br.Params.Input[0].AddSource(par(Param_Curve, "bolt rectangle", [GH_Curve(PolylineCurve(Polyline([Point3d(3100, 100, 20), Point3d(3400, 100, 20), Point3d(3400, 300, 20), Point3d(3100, 300, 20), Point3d(3100, 100, 20)])))], 560, 460))
    br.Params.Input[1].AddSource(par(Param_Integer, "Nx4", [GH_Integer(4)], 560, 490))
    br.Params.Input[2].AddSource(par(Param_Integer, "Ny3", [GH_Integer(3)], 560, 520))
    br.Params.Input[3].AddSource(pb.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

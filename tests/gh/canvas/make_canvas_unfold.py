#! python 3
# UnFoldedBeam canvas. Slider Len (500..2000, start 1000) drives the end x of 4 beams along +X (t5):
#  y=0    ByPolyCurve L (0,0,100)->(0,0,0)->(0,60,0)   thickness inside
#  y=1000 ByPolyCurve same L reversed                     thickness outside
#  y=2000 ByArc half circle r50 in YZ, bulging +Z
#  y=3000 ByThreePointArc same half circle
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh11_result.txt"
GH = ASLL_TMP + "/canvas_unfold.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Point, Param_Curve, Param_Arc
    from Grasshopper.Kernel.Types import GH_Number, GH_Point, GH_Curve, GH_Arc
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve, Arc
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    CPT = [px for px in Grasshopper.Instances.ComponentServer.ObjectProxies if px.Desc.Name == "Construct Point" and px.Desc.Category == "Vector" and not px.Obsolete][0].Guid
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(500); sl.Slider.Maximum = System.Decimal(2000)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(1000)); sl.NickName = "Len"
    place(sl, 40, 300)
    def endpt(y, py):
        c = place(Grasshopper.Instances.ComponentServer.EmitObject(CPT), 300, py)
        c.Params.Input[0].AddSource(sl); c.Params.Input[1].AddSource(par(Param_Number, "y%d" % y, [GH_Number(y)], 180, py + 20)); return c
    def pl(*pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts])))
    t5 = par(Param_Number, "t5", [GH_Number(5)], 180, 700)
    rows = []
    for j, (y, crv) in enumerate([(0, pl((0, 0, 100), (0, 0, 0), (0, 60, 0))), (1000, pl((0, 1060, 0), (0, 1000, 0), (0, 1000, 100)))]):
        c = place(G.UnFoldedBeamByPolyCurveComponent(), 600, 60 + 160 * j)
        c.Params.Input[0].AddSource(par(Param_Curve, "L section y%d" % y, [crv], 440, 40 + 160 * j))
        c.Params.Input[2].AddSource(par(Param_Point, "start y%d" % y, [GH_Point(Point3d(0, y, 0))], 440, 80 + 160 * j))
        c.Params.Input[3].AddSource(endpt(y, 60 + 160 * j).Params.Output[0]); c.Params.Input[4].AddSource(t5)
    a = place(G.UnFoldedBeamByArcComponent(), 600, 380)
    a.Params.Input[0].AddSource(par(Param_Arc, "half circle y2000", [GH_Arc(Arc(Point3d(0, 1950, 0), Point3d(0, 2000, 50), Point3d(0, 2050, 0)))], 440, 360))
    a.Params.Input[2].AddSource(par(Param_Point, "start y2000", [GH_Point(Point3d(0, 2000, 0))], 440, 400))
    a.Params.Input[3].AddSource(endpt(2000, 380).Params.Output[0]); a.Params.Input[4].AddSource(t5)
    b = place(G.UnFoldedBeamByThreePointArcComponent(), 600, 540)
    for i, p in enumerate([(0, 2950, 0), (0, 3000, 50), (0, 3050, 0)]): b.Params.Input[i].AddSource(par(Param_Point, "arc pt %d" % i, [GH_Point(Point3d(*p))], 440, 500 + 20 * i))
    b.Params.Input[4].AddSource(par(Param_Point, "start y3000", [GH_Point(Point3d(0, 3000, 0))], 440, 580))
    b.Params.Input[5].AddSource(endpt(3000, 540).Params.Output[0]); b.Params.Input[6].AddSource(t5)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

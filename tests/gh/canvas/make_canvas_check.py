#! python 3
# Canvas for the remaining canvas / visual checks. One Length slider (2000..6000, start 3000):
#   row 1: straight beam (0,0,0)->(L,0,0); BeamPlaneCut.ByStartValue 200; BeamPlaneCut.ByEndValue 300
#   row 2: plate L/10 x 300 at y=2000, t12; PlateHoles.CircularHoleByCS 6 x d14 on R60 + PlateHoles.RectHoleByCS 2x2 d22
#          both centred at (L/20, 2150)
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh4_result.txt"
GH = ASLL_TMP + "/canvas_check.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Number, Param_Integer, Param_Plane
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Number, GH_Integer, GH_Plane
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def find_guid(name, category):
        hits = [px for px in Grasshopper.Instances.ComponentServer.ObjectProxies
                if px.Desc.Name == name and px.Desc.Category == category and not px.Obsolete]
        if len(hits) != 1: raise Exception("expected exactly one %s/%s, found %d" % (category, name, len(hits)))
        return hits[0].Guid
    def emit(guid, x, y):
        return place(Grasshopper.Instances.ComponentServer.EmitObject(guid), x, y)
    CPT = find_guid("Construct Point", "Vector"); DIV = find_guid("Division", "Maths")
    RECT = find_guid("Rectangle", "Curve"); PLN = find_guid("Plane Normal", "Vector")

    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(2000); sl.Slider.Maximum = System.Decimal(6000)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(3000)); sl.NickName = "Length"
    place(sl, 40, 120)

    # row 1
    cpt = emit(CPT, 260, 120); cpt.Params.Input[0].AddSource(sl)
    beam = place(G.StraightBeamByPointsComponent(), 520, 120)
    beam.Params.Input[0].AddSource(par(Param_Point, "start", [GH_Point(Point3d(0, 0, 0))], 260, 40))
    beam.Params.Input[1].AddSource(cpt.Params.Output[0])
    beam.Params.Input[2].AddSource(par(Param_String, "section", [GH_String(SEC)], 260, 220))
    cs = place(G.BeamPlaneCutByStartValueComponent(), 820, 60)
    cs.Params.Input[0].AddSource(beam.Params.Output[0]); cs.Params.Input[1].AddSource(par(Param_Number, "200", [GH_Number(200)], 660, 260))
    ce = place(G.BeamPlaneCutByEndValueComponent(), 820, 200)
    ce.Params.Input[0].AddSource(beam.Params.Output[0]); ce.Params.Input[1].AddSource(par(Param_Number, "300", [GH_Number(300)], 660, 320))

    # row 2
    div = emit(DIV, 260, 520); div.Params.Input[0].AddSource(sl); div.Params.Input[1].AddSource(par(Param_Number, "10", [GH_Number(10)], 120, 560))
    rect = emit(RECT, 420, 520)
    rect.Params.Input[0].AddSource(par(Param_Plane, "plateCorner", [GH_Plane(Plane(Point3d(0, 2000, 0), Vector3d(0, 0, 1)))], 260, 440))
    rect.Params.Input[1].AddSource(div.Params.Output[0]); rect.Params.Input[2].AddSource(par(Param_Number, "300", [GH_Number(300)], 260, 600))
    plate = place(G.PlateByPolygonComponent(), 620, 520)
    plate.Params.Input[0].AddSource(rect.Params.Output[0]); plate.Params.Input[1].AddSource(par(Param_Number, "thick", [GH_Number(12)], 460, 640))
    half = emit(DIV, 420, 740); half.Params.Input[0].AddSource(div.Params.Output[0]); half.Params.Input[1].AddSource(par(Param_Number, "2", [GH_Number(2)], 260, 780))
    hpt = emit(CPT, 560, 740); hpt.Params.Input[0].AddSource(half.Params.Output[0]); hpt.Params.Input[1].AddSource(par(Param_Number, "2150", [GH_Number(2150)], 420, 820))
    hpl = emit(PLN, 700, 740); hpl.Params.Input[0].AddSource(hpt.Params.Output[0])
    chol = place(G.PlateHolesCircleComponent(), 900, 480)
    chol.Params.Input[0].AddSource(plate.Params.Output[0]); chol.Params.Input[1].AddSource(hpl.Params.Output[0])
    chol.Params.Input[2].AddSource(par(Param_Integer, "n", [GH_Integer(6)], 760, 860))
    chol.Params.Input[3].AddSource(par(Param_Number, "R", [GH_Number(60)], 760, 900))
    chol.Params.Input[4].AddSource(par(Param_Number, "d", [GH_Number(14)], 760, 940))
    rh = place(G.PlateHolesRectComponent(), 900, 640)
    rh.Params.Input[0].AddSource(plate.Params.Output[0]); rh.Params.Input[1].AddSource(hpl.Params.Output[0])
    rh.Params.Input[2].AddSource(par(Param_Integer, "nx", [GH_Integer(2)], 760, 980))
    rh.Params.Input[3].AddSource(par(Param_Integer, "ny", [GH_Integer(2)], 760, 1020))
    rh.Params.Input[4].AddSource(par(Param_Number, "dx", [GH_Number(100)], 760, 1060))
    rh.Params.Input[5].AddSource(par(Param_Number, "dy", [GH_Number(200)], 760, 1100))
    rh.Params.Input[6].AddSource(par(Param_Number, "dia", [GH_Number(22)], 760, 1140))

    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

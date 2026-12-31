#! python 3
# Phase 3.2 canvas: SelectAdvanceSteelObjects -> FilterSelectionByType (StraightBeam / Plate)
#   -> BeamPlaneCut.ByEndValue (slider Cut 100..600, start 300) and PlateHoles.RectHoleByCS 2x2 x 100, d22 at (200, 2200, 20).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh14_result.txt"
GH = ASLL_TMP + "/canvas_selection.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_String, Param_Plane
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_String, GH_Plane
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    sel = place(G.SelectAdvanceSteelObjectsComponent(), 100, 200)
    fb = place(G.FilterSelectionByTypeComponent(), 400, 100)
    fb.Params.Input[0].AddSource(sel.Params.Output[0]); fb.Params.Input[1].AddSource(par(Param_String, "beams", [GH_String("StraightBeam")], 250, 120))
    fp = place(G.FilterSelectionByTypeComponent(), 400, 300)
    fp.Params.Input[0].AddSource(sel.Params.Output[0]); fp.Params.Input[1].AddSource(par(Param_String, "plates", [GH_String("Plate")], 250, 320))
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(100); sl.Slider.Maximum = System.Decimal(600)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(300)); sl.NickName = "Cut"
    place(sl, 400, 30)
    cut = place(G.BeamPlaneCutByEndValueComponent(), 700, 100)
    cut.Params.Input[0].AddSource(fb.Params.Output[0]); cut.Params.Input[1].AddSource(sl)
    h = place(G.PlateHolesRectComponent(), 700, 330)
    h.Params.Input[0].AddSource(fp.Params.Output[0])
    h.Params.Input[1].AddSource(par(Param_Plane, "hole CS", [GH_Plane(Plane(Point3d(200, 2200, 20), Vector3d.ZAxis))], 550, 330))
    h.Params.Input[2].AddSource(par(Param_Integer, "Nx2", [GH_Integer(2)], 550, 350)); h.Params.Input[3].AddSource(par(Param_Integer, "Ny2", [GH_Integer(2)], 550, 370))
    h.Params.Input[4].AddSource(par(Param_Number, "Dx100", [GH_Number(100)], 550, 390)); h.Params.Input[5].AddSource(par(Param_Number, "Dy100", [GH_Number(100)], 550, 410))
    h.Params.Input[6].AddSource(par(Param_Number, "d22", [GH_Number(22)], 550, 430))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

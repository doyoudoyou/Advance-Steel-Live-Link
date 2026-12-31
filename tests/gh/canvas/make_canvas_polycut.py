#! python 3
# Polycut canvas: slider W (300..800, start 400) -> plate W x 300 t10 at origin.
#   PlatePolycut.FromPolyCurve with two curves: a fixed L-shaped cut inside, and a 100x100 rectangle centred on the
#   right edge (x = W-50 .. W+50, y 100..200) that follows the slider -> notch.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh6_result.txt"
GH = ASLL_TMP + "/canvas_polycut.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Plane, Param_Curve
    from Grasshopper.Kernel.Types import GH_Number, GH_Plane, GH_Curve
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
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
    def emit(guid, x, y): return place(Grasshopper.Instances.ComponentServer.EmitObject(guid), x, y)
    RECT = find_guid("Rectangle", "Curve"); SUB = find_guid("Subtraction", "Maths"); CPT = find_guid("Construct Point", "Vector")
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(300); sl.Slider.Maximum = System.Decimal(800)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(400)); sl.NickName = "Width"
    place(sl, 40, 120)
    rect = emit(RECT, 300, 120)
    rect.Params.Input[0].AddSource(par(Param_Plane, "origin", [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d(0, 0, 1)))], 120, 40))
    rect.Params.Input[1].AddSource(sl)
    rect.Params.Input[2].AddSource(par(Param_Number, "300", [GH_Number(300)], 120, 200))
    plate = place(G.PlateByPolygonComponent(), 500, 120)
    plate.Params.Input[0].AddSource(rect.Params.Output[0]); plate.Params.Input[1].AddSource(par(Param_Number, "t", [GH_Number(10)], 340, 240))
    # notch rectangle following the right edge
    sub = emit(SUB, 300, 360); sub.Params.Input[0].AddSource(sl); sub.Params.Input[1].AddSource(par(Param_Number, "50", [GH_Number(50)], 120, 400))
    cpt = emit(CPT, 440, 360); cpt.Params.Input[0].AddSource(sub.Params.Output[0]); cpt.Params.Input[1].AddSource(par(Param_Number, "100", [GH_Number(100)], 300, 440))
    nrect = emit(RECT, 580, 360); nrect.Params.Input[0].AddSource(cpt.Params.Output[0])
    nrect.Params.Input[1].AddSource(par(Param_Number, "100w", [GH_Number(100)], 440, 480)); nrect.Params.Input[2].AddSource(par(Param_Number, "100h", [GH_Number(100)], 440, 520))
    LC = [(60, 60), (200, 60), (200, 110), (110, 110), (110, 240), (60, 240)]
    lcut = par(Param_Curve, "L cut", [GH_Curve(PolylineCurve(Polyline([Point3d(x, y, 0) for x, y in LC + [LC[0]]])))], 580, 260)
    pcut = place(G.PlatePolycutFromPolyCurveComponent(), 800, 200)
    pcut.Params.Input[0].AddSource(plate.Params.Output[0])
    pcut.Params.Input[1].AddSource(lcut); pcut.Params.Input[1].AddSource(nrect.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

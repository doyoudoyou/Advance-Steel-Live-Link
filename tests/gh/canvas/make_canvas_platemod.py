#! python 3
# Phase 3.8 canvas: SelectAdvanceSteelObjects -> Filter(Plate) -> Plate.SetPolygonContour (closed polyline
#   (0,0)(W,0)(W,400)(0,400), slider W 300..700 start 500) and Plate.SetThickness (slider T 10..40 start 30).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh21_result.txt"
GH = ASLL_TMP + "/canvas_platemod.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_String, Param_Point
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Boolean
    from Rhino.Geometry import Point3d
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def proxy(name, cat=None):
        return [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name.lower() == name.lower() and (cat is None or q.Desc.Category == cat)][0].CreateInstance()
    def slider(nick, lo, hi, v, x, y):
        s = GH_NumberSlider(); s.CreateAttributes()
        s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi); s.Slider.DecimalPlaces = 0
        s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    def fixed_pt(nick, x, y, px, py):
        p = Param_Point(); p.NickName = nick; p.PersistentData.Append(GH_Point(Point3d(x, y, 0))); return place(p, px, py)
    sel = place(G.SelectAdvanceSteelObjectsComponent(), 80, 120)
    flt = place(G.FilterSelectionByTypeComponent(), 300, 120)
    t = Param_String(); t.NickName = "plates"; t.PersistentData.Append(GH_String("Plate")); place(t, 160, 170)
    flt.Params.Input[0].AddSource(sel.Params.Output[0]); flt.Params.Input[1].AddSource(t)
    W = slider("W", 300, 700, 500, 60, 300)
    a = proxy("Construct Point"); place(a, 300, 280); a.Params.Input[0].AddSource(W)
    b = proxy("Construct Point"); place(b, 300, 360); b.Params.Input[0].AddSource(W)
    b.Params.Input[1].PersistentData.Clear(); b.Params.Input[1].PersistentData.Append(GH_Number(400))
    p0 = fixed_pt("P00", 0, 0, 300, 240); p3 = fixed_pt("P0_400", 0, 400, 300, 430)
    pl = proxy("PolyLine", "Curve"); place(pl, 480, 320)
    for src in (p0, a.Params.Output[0], b.Params.Output[0], p3): pl.Params.Input[0].AddSource(src)
    pl.Params.Input[1].PersistentData.Clear(); pl.Params.Input[1].PersistentData.Append(GH_Boolean(True))
    c = place(G.PlateSetPolygonContourComponent(), 680, 200)
    c.Params.Input[0].AddSource(flt.Params.Output[0]); c.Params.Input[1].AddSource(pl.Params.Output[0])
    T = slider("T", 10, 40, 30, 60, 500)
    th = place(G.PlateSetThicknessComponent(), 680, 420)
    th.Params.Input[0].AddSource(flt.Params.Output[0]); th.Params.Input[1].AddSource(T)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

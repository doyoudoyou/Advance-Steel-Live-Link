#! python 3
# Canvas: existing plate (bolted) -> Plate.SetPolygonContour (0,0)(W,0)(W,400)(0,400), slider W 300..600 start 500;
# existing beam -> Beam.SetSystemLineEndPoint (4000,1000,0); WeldPoint at (200,600,0) plate+beam (must be refused).
# Handles from mk6_handles.json (no manual selection needed).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, traceback
OUT = ASLL_TMP + "/make_gh24_result.txt"
GH = ASLL_TMP + "/canvas_reopen.gh"
HJ = ASLL_TMP + "/mk6_handles.json"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Boolean, GH_Integer
    from Rhino.Geometry import Point3d
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    h = json.load(open(HJ))
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def proxy(name, cat=None):
        return [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name.lower() == name.lower() and (cat is None or q.Desc.Category == cat)][0].CreateInstance()
    def sparam(nick, val, x, y):
        p = Param_String(); p.NickName = nick; p.PersistentData.Append(GH_String(val)); return place(p, x, y)
    def ppt(nick, pt, x, y):
        p = Param_Point(); p.NickName = nick; p.PersistentData.Append(GH_Point(Point3d(*pt))); return place(p, x, y)
    plate = sparam("plate " + h["plate"], h["plate"], 80, 120)
    beam = sparam("beam " + h["beam"], h["beam"], 80, 520)
    W = GH_NumberSlider(); W.CreateAttributes(); W.Slider.Minimum = System.Decimal(300); W.Slider.Maximum = System.Decimal(600)
    W.Slider.DecimalPlaces = 0; W.SetSliderValue(System.Decimal(500)); W.NickName = "W"; place(W, 60, 260)
    a = proxy("Construct Point"); place(a, 300, 240); a.Params.Input[0].AddSource(W)
    b = proxy("Construct Point"); place(b, 300, 320); b.Params.Input[0].AddSource(W)
    b.Params.Input[1].PersistentData.Clear(); b.Params.Input[1].PersistentData.Append(GH_Number(400))
    p0 = ppt("P00", (0, 0, 0), 300, 200); p3 = ppt("P0_400", (0, 400, 0), 300, 380)
    pl = proxy("PolyLine", "Curve"); place(pl, 480, 280)
    for src in (p0, a.Params.Output[0], b.Params.Output[0], p3): pl.Params.Input[0].AddSource(src)
    pl.Params.Input[1].PersistentData.Clear(); pl.Params.Input[1].PersistentData.Append(GH_Boolean(True))
    c = place(G.PlateSetPolygonContourComponent(), 680, 160)
    c.Params.Input[0].AddSource(plate); c.Params.Input[1].AddSource(pl.Params.Output[0])
    e = place(G.BeamSetSystemLineEndPointComponent(), 680, 520)
    e.Params.Input[0].AddSource(beam); e.Params.Input[1].AddSource(ppt("end 4000", (4000, 1000, 0), 400, 560))
    w = place(G.WeldPointComponent(), 680, 680)
    w.Params.Input[0].AddSource(ppt("weld 200,600", (200, 600, 0), 400, 680))
    w.Params.Input[1].AddSource(plate); w.Params.Input[1].AddSource(beam)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

#! python 3
# Phase 3.6 canvas: SelectAdvanceSteelObjects -> Filter(StraightBeam) -> Beam.SetSystemLineEndPoint,
#   point = (X, 0, 0) with slider X (3000..5000, start 3500).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh19_result.txt"
GH = ASLL_TMP + "/canvas_beammod.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_String
    from Grasshopper.Kernel.Types import GH_String
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    sel = place(G.SelectAdvanceSteelObjectsComponent(), 80, 200)
    flt = place(G.FilterSelectionByTypeComponent(), 300, 200)
    p = Param_String(); p.NickName = "beams"; p.PersistentData.Append(GH_String("StraightBeam")); place(p, 160, 240)
    flt.Params.Input[0].AddSource(sel.Params.Output[0]); flt.Params.Input[1].AddSource(p)
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(3000); sl.Slider.Maximum = System.Decimal(5000)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(3500)); sl.NickName = "X"
    place(sl, 80, 360)
    cp = [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name == "Construct Point"][0].CreateInstance()
    place(cp, 320, 360); cp.Params.Input[0].AddSource(sl)
    e = place(G.BeamSetSystemLineEndPointComponent(), 560, 260)
    e.Params.Input[0].AddSource(flt.Params.Output[0]); e.Params.Input[1].AddSource(cp.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

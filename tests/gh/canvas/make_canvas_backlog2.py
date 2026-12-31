#! python 3
# BACKLOG canvas 2:
#  top:    Select A -> Beam.GetPointFromStart (500, 500+S, 500+2S; slider S 400..1000 start 600) -> XZ plane -> 2x2 bolts on A
#  bottom: Select B -> Beam.SetSystemLineStartPoint (X, 1000, 0; slider X 0..1000 start 500) and Beam.SetSection (UB305X165X40)
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh23_result.txt"
GH = ASLL_TMP + "/canvas_backlog2.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_String
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_String
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def proxy(name): return [p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Name == name][0].CreateInstance()
    def slider(nick, lo, hi, v, x, y):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = 0; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    # ---- top: beam A
    sa = place(G.SelectAdvanceSteelObjectsComponent(), 80, 120); sa.NickName = "Select A"
    S = slider("S", 400, 1000, 600, 60, 220)
    ser = proxy("Series"); place(ser, 300, 220)
    ser.Params.Input[0].AddSource(par(Param_Number, "start 500", [GH_Number(500)], 160, 190)); ser.Params.Input[1].AddSource(S)
    ser.Params.Input[2].AddSource(par(Param_Integer, "count 3", [GH_Integer(3)], 160, 260))
    gp = place(G.BeamGetPointFromStartComponent(), 520, 140)
    gp.Params.Input[0].AddSource(sa.Params.Output[0]); gp.Params.Input[1].AddSource(ser.Params.Output[0])
    xz = proxy("XZ Plane"); place(xz, 700, 140); xz.Params.Input[0].AddSource(gp.Params.Output[0])
    b = place(G.RectangularBoltPatternComponent(), 900, 140)
    b.Params.Input[0].AddSource(xz.Params.Output[0])
    for i, (cls, nick, v, yy) in enumerate([(Param_Integer, "nx2", GH_Integer(2), 200), (Param_Integer, "ny2", GH_Integer(2), 220), (Param_Number, "dx60", GH_Number(60), 240), (Param_Number, "dy60", GH_Number(60), 260), (Param_Number, "d20", GH_Number(20), 280)]):
        b.Params.Input[i + 1].AddSource(par(cls, nick, [v], 760, yy))
    b.Params.Input[6].AddSource(sa.Params.Output[0])
    # ---- bottom: beam B
    sb = place(G.SelectAdvanceSteelObjectsComponent(), 80, 420); sb.NickName = "Select B"
    X = slider("X", 0, 1000, 500, 60, 520)
    cp = proxy("Construct Point"); place(cp, 300, 520); cp.Params.Input[0].AddSource(X)
    cp.Params.Input[1].PersistentData.Clear(); cp.Params.Input[1].PersistentData.Append(GH_Number(1000))
    st = place(G.BeamSetSystemLineStartPointComponent(), 560, 440)
    st.Params.Input[0].AddSource(sb.Params.Output[0]); st.Params.Input[1].AddSource(cp.Params.Output[0])
    sc = place(G.BeamSetSectionComponent(), 560, 600)
    sc.Params.Input[0].AddSource(sb.Params.Output[0])
    sc.Params.Input[1].AddSource(par(Param_String, "UB305", [GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB305X165X40")], 360, 640))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

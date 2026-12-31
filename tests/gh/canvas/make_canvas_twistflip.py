#! python 3
# FoldedPlate.Twisted flip canvas (2026-12-13): near-vertical twisted strip. curveA = 0,0,0 -> 2000,0,0;
# curveB = 0,200,1000 -> 2000,Y,1000 (slider "B end Y", default -200); divisions / thickness sliders, justification 0,
# flip toggle. Thickness side must not change when the AS UCS is rotated and the plate is rebuilt.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_twistflip.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_twistflip.gh")
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider, GH_ValueList, GH_ValueListItem
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper.Kernel.Types import GH_Point
    from Rhino.Geometry import Point3d
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def slider(nick, lo, hi, v, x, y, dec=0):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = dec; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    def pt(nick, p, x, y):
        q = Param_Point(); q.NickName = nick; q.PersistentData.Append(GH_Point(p)); return place(q, x, y)
    a0 = pt("A start 0,0,0", Point3d(0, 0, 0), 40, 20); a1 = pt("A end 2000,0,0", Point3d(2000, 0, 0), 40, 70)
    b0 = pt("B start 0,200,1000", Point3d(0, 200, 1000), 40, 130)
    ez = slider("end Y", -600, 600, -200, 20, 190)
    bx = emit("Construct Point", "Vector", 260, 190)
    from Grasshopper.Kernel.Parameters import Param_Number
    from Grasshopper.Kernel.Types import GH_Number
    def num(nick, v, x, y):
        q = Param_Number(); q.NickName = nick; q.PersistentData.Append(GH_Number(v)); return place(q, x, y)
    bx.Params.Input[0].AddSource(num("2000", 2000, 180, 160)); bx.Params.Input[1].AddSource(ez); bx.Params.Input[2].AddSource(num("1000", 1000, 180, 230))
    la = emit("Line", "Curve", 260, 40); la.Params.Input[0].AddSource(a0); la.Params.Input[1].AddSource(a1)
    lb = emit("Line", "Curve", 420, 150); lb.Params.Input[0].AddSource(b0); lb.Params.Input[1].AddSource(bx.Params.Output[0])
    dv = slider("divisions", 2, 40, 20, 420, 230)
    th = slider("thickness", 5, 60, 40, 420, 280)
    jl = GH_ValueList(); jl.CreateAttributes(); jl.NickName = "justification"; jl.ListItems.Clear()
    for n, v in (("0", "0"), ("0.5", "0.5"), ("1", "1")): jl.ListItems.Add(GH_ValueListItem(n, v))
    jl.SelectItem(0); place(jl, 420, 330)
    tw = place(G.TwistedPlateComponent(), 680, 150)
    tw.Params.Input[0].AddSource(la.Params.Output[0]); tw.Params.Input[1].AddSource(lb.Params.Output[0])
    tw.Params.Input[2].AddSource(dv); tw.Params.Input[3].AddSource(th); tw.Params.Input[4].AddSource(jl)
    from Grasshopper.Kernel.Special import GH_BooleanToggle
    tg = GH_BooleanToggle(); tg.NickName = "flip"; tg.Value = False; place(tg, 420, 380)
    tw.Params.Input[[p.Name for p in tw.Params.Input].index("flip")].AddSource(tg)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_twistflip.txt"), "w").write("\n".join(lines))

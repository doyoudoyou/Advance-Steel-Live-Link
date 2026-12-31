#! python 3
# BeamCut.Mitre with lists: a rectangular frame (4 beams, slider "width" moves the right side) whose one beam list goes
# into BOTH Mitre inputs -> one mitre per corner. Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_mitrelist.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_mitrelist.gh")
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
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_String, Param_Number
    from Grasshopper.Kernel.Types import GH_String, GH_Number
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def num(nick, v, x, y):
        q = Param_Number(); q.NickName = nick; q.PersistentData.Append(GH_Number(v)); return place(q, x, y)
    w = GH_NumberSlider(); w.CreateAttributes(); w.Slider.Minimum = System.Decimal(3000); w.Slider.Maximum = System.Decimal(9000)
    w.Slider.DecimalPlaces = 0; w.SetSliderValue(System.Decimal(6000)); w.NickName = "width"; place(w, 20, 40)
    z = num("z", 3000, 40, 120); y0 = num("0", 0, 40, 170); y1 = num("depth 4000", 4000, 40, 220)
    def cpt(x, y, X, Y):
        c = emit("Construct Point", "Vector", X, Y); c.Params.Input[0].AddSource(x); c.Params.Input[1].AddSource(y); c.Params.Input[2].AddSource(z); return c
    p00 = cpt(y0, y0, 260, 0); p10 = cpt(w, y0, 260, 80); p11 = cpt(w, y1, 260, 160); p01 = cpt(y0, y1, 260, 240)
    def merge(srcs, X, Y):
        m = emit("Merge", "Sets", X, Y)
        while m.Params.Input.Count < len(srcs): m.Params.RegisterInputParam(m.CreateParameter(Grasshopper.Kernel.GH_ParameterSide.Input, m.Params.Input.Count))
        m.Params.OnParametersChanged()
        for i, s in enumerate(srcs): m.Params.Input[i].AddSource(s.Params.Output[0])
        return m
    st = merge([p00, p10, p11, p01], 420, 40); en = merge([p10, p11, p01, p00], 420, 180)
    sec = Param_String(); sec.NickName = "section"; sec.PersistentData.Append(GH_String(SEC)); place(sec, 420, 300)
    fr = place(G.StraightBeamByPointsComponent(), 600, 120); fr.NickName = "frame"
    fr.Params.Input[0].AddSource(st.Params.Output[0]); fr.Params.Input[1].AddSource(en.Params.Output[0]); fr.Params.Input[2].AddSource(sec)
    mi = place(G.BeamMitreComponent(), 820, 120)
    mi.Params.Input[0].AddSource(fr.Params.Output[0]); mi.Params.Input[1].AddSource(fr.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_mitrelist.txt"), "w").write("\n".join(lines))

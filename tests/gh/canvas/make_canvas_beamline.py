#! python 3
# Beam.GetBeamLine vector output canvas: a slider-driven end point (EZ) makes a straight beam 0,0,0 -> 3000,0,EZ;
# Beam.GetBeamLine reads it back; panels show startPoint, endPoint and vector.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_beamline.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_beamline.gh")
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
    from Grasshopper.Kernel.Special import GH_NumberSlider, GH_Panel
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String
    from Grasshopper.Kernel.Types import GH_Point, GH_String
    from Rhino.Geometry import Point3d
    from System.Drawing import PointF, RectangleF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def panel(src, x, y, nick):
        pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = nick; pn.Attributes.Pivot = PointF(x, y)
        pn.Attributes.Bounds = RectangleF(x, y, 180, 40); doc.AddObject(pn, False); pn.AddSource(src); return pn
    s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(0); s.Slider.Maximum = System.Decimal(2000)
    s.Slider.DecimalPlaces = 0; s.SetSliderValue(System.Decimal(400)); s.NickName = "EZ"; place(s, 20, 120)
    st = Param_Point(); st.NickName = "start 0,0,0"; st.PersistentData.Append(GH_Point(Point3d(0, 0, 0))); place(st, 220, 40)
    from Grasshopper.Kernel.Parameters import Param_Number
    from Grasshopper.Kernel.Types import GH_Number
    ep = emit("Construct Point", "Vector", 220, 110)
    x = Param_Number(); x.NickName = "EX 3000"; x.PersistentData.Append(GH_Number(3000)); place(x, 100, 80)
    ep.Params.Input[0].AddSource(x); ep.Params.Input[2].AddSource(s)
    sec = Param_String(); sec.NickName = "section"; sec.PersistentData.Append(GH_String(SEC)); place(sec, 220, 180)
    b = place(G.StraightBeamByPointsComponent(), 420, 80)
    b.Params.Input[0].AddSource(st); b.Params.Input[1].AddSource(ep.Params.Output[0]); b.Params.Input[2].AddSource(sec)
    bl = place(G.BeamGetBeamDataComponent(), 640, 80); bl.Params.Input[0].AddSource(b.Params.Output[0])
    outs = {p.Name: p for p in bl.Params.Output}
    panel(outs["startPoint"], 860, 20, "startPoint"); panel(outs["endPoint"], 860, 80, "endPoint"); panel(outs["vector"], 860, 140, "vector")
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_beamline.txt"), "w").write("\n".join(lines))

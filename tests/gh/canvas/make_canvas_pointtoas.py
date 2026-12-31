#! python 3
# Point.ToAS: a 5 x 4 grid of points (slider "spacing") drawn in AS on layer GH_POINTS.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_pointtoas.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_pointtoas.gh")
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
    from Grasshopper.Kernel.Parameters import Param_String, Param_Integer
    from Grasshopper.Kernel.Types import GH_String, GH_Integer
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    sp = GH_NumberSlider(); sp.CreateAttributes(); sp.Slider.Minimum = System.Decimal(500); sp.Slider.Maximum = System.Decimal(2000)
    sp.Slider.DecimalPlaces = 0; sp.SetSliderValue(System.Decimal(1000)); sp.NickName = "spacing"; place(sp, 40, 120)
    nx = Param_Integer(); nx.NickName = "nx"; nx.PersistentData.Append(GH_Integer(5)); place(nx, 40, 60)
    ny = Param_Integer(); ny.NickName = "ny"; ny.PersistentData.Append(GH_Integer(4)); place(ny, 40, 180)
    sq = emit("Square", "Vector", 260, 120)
    sq.Params.Input[1].AddSource(sp); sq.Params.Input[2].AddSource(nx); sq.Params.Input[3].AddSource(ny)
    lay = Param_String(); lay.NickName = "layer"; lay.PersistentData.Append(GH_String("GH_POINTS")); place(lay, 260, 240)
    pa = place(G.PointToAsComponent(), 480, 160)
    pa.Params.Input[0].AddSource(sq.Params.Output[1]); pa.Params.Input[1].AddSource(lay)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d square outputs=%s" % (ok, GH, doc.ObjectCount, [p.Name for p in sq.Params.Output]))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_pointtoas.txt"), "w").write("\n".join(lines))

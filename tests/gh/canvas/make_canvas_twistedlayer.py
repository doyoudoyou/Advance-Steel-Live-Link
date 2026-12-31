#! python 3
# FoldedPlate.Twisted: 3 plates (lines with a rising end), divisions list 4/8/16 from a Panel, layers from a Panel.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_twistedlayer.gh")
lines = []
try:
    import Rhino
    import Rhino.Geometry as RG
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_Panel
    from Grasshopper.Kernel.Parameters import Param_Curve
    from Grasshopper.Kernel.Types import GH_Curve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    ca = place(Param_Curve(), 60, 60); cb = place(Param_Curve(), 60, 120)
    ca.NickName = "curveA"; cb.NickName = "curveB"
    for y in (0, 3000, 6000):
        ca.PersistentData.Append(GH_Curve(RG.LineCurve(RG.Point3d(0, y, 0), RG.Point3d(3000, y, 0))))
        cb.PersistentData.Append(GH_Curve(RG.LineCurve(RG.Point3d(0, y + 1000, 0), RG.Point3d(3000, y + 1000, 900))))
    nd = place(GH_Panel(), 60, 190); nd.NickName = "divisions"; nd.UserText = "4\n8\n16"; nd.Properties.Multiline = False
    ly = place(GH_Panel(), 60, 280); ly.NickName = "layer"; ly.UserText = "TWIST_A\nTWIST_B\nTWIST_C"; ly.Properties.Multiline = False
    tw = place(G.TwistedPlateComponent(), 330, 160)
    def inp(n): return [p for p in tw.Params.Input if p.Name == n][0]
    inp("curveA").AddSource(ca); inp("curveB").AddSource(cb); inp("divisions").AddSource(nd); inp("layer").AddSource(ly)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_twistedlayer.txt"), "w").write("\n".join(lines))

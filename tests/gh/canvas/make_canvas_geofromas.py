#! python 3
# Point / Curve / Arc / Circle.FromAS. The four readers are on the canvas (empty until you pick in AS); Curve.FromAS also
# reads the layer ASLL_GEO (the test geometry drawn by the runner) and its open curves drive Beam.ByCurve, so editing a line in
# AS and pressing F5 moves the beam. Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_geofromas.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_geofromas.gh")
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
    from Grasshopper.Kernel.Parameters import Param_String
    from Grasshopper.Kernel.Types import GH_String
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def txt(nick, v, x, y):
        q = Param_String(); q.NickName = nick; q.PersistentData.Append(GH_String(v)); return place(q, x, y)
    place(G.PointFromAsComponent(), 300, 20); place(G.ArcFromAsComponent(), 300, 120); place(G.CircleFromAsComponent(), 300, 220)
    lay = txt("layer", "ASLL_GEO", 60, 340)
    cv = place(G.CurveFromAsComponent(), 300, 340); cv.Params.Input[0].AddSource(lay)
    sec = txt("section", SEC, 300, 460)
    srv = Grasshopper.Instances.ComponentServer
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    # beams need open curves: drop the closed ones (circle, closed polyline, ellipse)
    cl = emit("Closed", "Curve", 480, 300); cl.Params.Input[0].AddSource(cv.Params.Output[0])
    dp = emit("Dispatch", "Sets", 620, 340); dp.Params.Input[0].AddSource(cv.Params.Output[0]); dp.Params.Input[1].AddSource(cl.Params.Output[0])
    bc = place(G.BeamByCurveComponent(), 800, 360)
    bc.Params.Input[0].AddSource(dp.Params.Output[1]); bc.Params.Input[1].AddSource(sec)   # Dispatch B = pattern false = open curves
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d inputs=%s" % (ok, GH, doc.ObjectCount, [p.Name for p in bc.Params.Input]))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_geofromas.txt"), "w").write("\n".join(lines))

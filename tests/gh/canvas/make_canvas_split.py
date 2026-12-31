#! python 3
# Phase 4.11 canvas: Beam.Split on a line (0..6000 along X, y=0), an arc (y=3000) and an L polyline (y=6000).
# Sliders: split X1 / X2 on the line (points on the line), gap. The arc is split at its mid point, the polyline at its corner.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_split.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_split.gh")
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    if not gha: raise Exception("ASLL.LiveLink.gha not found under " + lib)
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_String, Param_Point, Param_Curve
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve
    from Rhino.Geometry import Point3d, Arc, Polyline, PolylineCurve, LineCurve, ArcCurve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def par(cls, nick, vals, x, y):
        q = cls(); q.NickName = nick
        for v in vals: q.PersistentData.Append(v)
        return place(q, x, y)
    def slider(nick, lo, hi, val, x, y):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = 0; s.SetSliderValue(System.Decimal(val)); s.NickName = nick; return place(s, x, y)
    crv = par(Param_Curve, "line + arc + L", [GH_Curve(LineCurve(Point3d(0, 0, 0), Point3d(6000, 0, 0))),
              GH_Curve(ArcCurve(Arc(Point3d(0, 3000, 0), Point3d(1500, 3500, 0), Point3d(3000, 3000, 0)))),
              GH_Curve(PolylineCurve(Polyline([Point3d(0, 6000, 0), Point3d(2000, 6000, 0), Point3d(2000, 8000, 0)])))], 380, 40)
    pts = []
    for i, (nick, v) in enumerate((("split X1", 2000), ("split X2", 4000))):
        s = slider(nick, 500, 5500, v, 20, 120 + 50 * i)
        pt = emit("Construct Point", "Vector", 260, 120 + 50 * i); pt.Params.Input[0].AddSource(s); pts.append(pt)
    fixed = par(Param_Point, "arc mid + L corner", [GH_Point(Point3d(1500, 3500, 0)), GH_Point(Point3d(2000, 6000, 0))], 380, 240)
    allp = par(Param_Point, "split points", [], 520, 160)
    for p in pts: allp.AddSource(p.Params.Output[0])
    allp.AddSource(fixed)
    gap = slider("gap", 0, 100, 0, 20, 260)
    sec = par(Param_String, "section", [GH_String(SEC)], 380, 300)
    c = place(G.BeamSplitComponent(), 720, 120)
    c.Params.Input[0].AddSource(crv); c.Params.Input[1].AddSource(allp); c.Params.Input[2].AddSource(gap); c.Params.Input[3].AddSource(sec)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_split.txt"), "w").write("\n".join(lines))

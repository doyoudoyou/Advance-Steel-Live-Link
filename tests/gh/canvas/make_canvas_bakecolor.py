#! python 3
# One-click bake: a beam, a Brep.ToAS box, a Curve.ToAS line and a Point.ToAS grid, all with bakeColor from one native
# Colour Swatch and bake from one Button. Writes Documents\ASLL_bakecolor.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_bakecolor.gh")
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
    from Grasshopper.Kernel.Special import GH_ColourSwatch, GH_ButtonObject
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Curve, Param_Brep
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Curve, GH_Brep
    from System.Drawing import PointF, Color
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def inp(c, name): return [x for x in c.Params.Input if x.Name == name][0]
    sw = place(GH_ColourSwatch(), 40, 40); sw.SwatchColour = Color.FromArgb(255, 30, 120, 220); sw.NickName = "bake colour"
    bt = place(GH_ButtonObject(), 40, 100); bt.NickName = "BAKE"
    def P(x, y, z): p = Param_Point(); p.PersistentData.Append(GH_Point(RG.Point3d(x, y, z))); return p
    s = place(P(0, 0, 0), 260, 200); e = place(P(4000, 0, 0), 260, 240)
    sec = place(Param_String(), 260, 280); sec.PersistentData.Append(GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"))
    bm = place(G.StraightBeamByPointsComponent(), 520, 220)
    bm.Params.Input[0].AddSource(s); bm.Params.Input[1].AddSource(e); bm.Params.Input[2].AddSource(sec)
    pb = place(Param_Brep(), 260, 360); pb.PersistentData.Append(GH_Brep(RG.Box(RG.Plane.WorldXY, RG.Interval(0, 800), RG.Interval(1000, 1600), RG.Interval(0, 400)).ToBrep()))
    br = place(G.BrepToAsComponent(), 520, 360); br.Params.Input[0].AddSource(pb)
    pc = place(Param_Curve(), 260, 460); pc.PersistentData.Append(GH_Curve(RG.LineCurve(RG.Point3d(0, 2500, 0), RG.Point3d(4000, 2500, 0))))
    cv = place(G.CurveToAsComponent(), 520, 460); cv.Params.Input[0].AddSource(pc)
    pp = place(Param_Point(), 260, 540)
    for i in range(5): pp.PersistentData.Append(GH_Point(RG.Point3d(i * 1000, 3500, 0)))
    pt = place(G.PointToAsComponent(), 520, 540); pt.Params.Input[0].AddSource(pp)
    for c in (bm, br, cv, pt):
        inp(c, "bakeColor").AddSource(sw); inp(c, "bake").AddSource(bt)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_bakecolor.txt"), "w").write("\n".join(lines))

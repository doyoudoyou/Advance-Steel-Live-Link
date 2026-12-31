#! python 3
# Brep.ToAS canvas: Box (slider "height") + Sphere (slider "radius") + a lofted open surface -> AS layer GH_BREP.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_breptoas.gh")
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
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_String, Param_Brep, Param_Point
    from Grasshopper.Kernel.Types import GH_String, GH_Brep, GH_Point
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat and not p.Obsolete][0]
        return place(px.CreateInstance(), x, y)
    def slider(nick, lo, hi, v, x, y):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = 0; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    # box: Center Box (X 500, Y 250, Z = height)
    cb = emit("Center Box", "Surface", 260, 60)
    hz = slider("height", 100, 1500, 400, 40, 80)
    for k, v in ((1, 500), (2, 250)): cb.Params.Input[k].PersistentData.Clear(); cb.Params.Input[k].PersistentData.Append(Grasshopper.Kernel.Types.GH_Number(v))
    cb.Params.Input[3].AddSource(hz)
    # sphere at (2500,0,500), radius slider
    sp = emit("Sphere", "Surface", 260, 160)
    cp = Param_Point(); cp.NickName = "centre"; cp.PersistentData.Append(GH_Point(RG.Point3d(2500, 0, 500))); place(cp, 40, 150)
    r = slider("radius", 100, 800, 400, 40, 190)
    sp.Params.Input[0].AddSource(cp); sp.Params.Input[1].AddSource(r)
    # open double-curved surface (internalised loft)
    crvs = [RG.NurbsCurve.CreateInterpolatedCurve([RG.Point3d(x, 1500 + y * 600, 300 * ((x / 1000.0 - 1.5) ** 2)) for x in range(0, 3001, 750)], 3) for y in range(3)]
    lo = RG.Brep.CreateFromLoft(crvs, RG.Point3d.Unset, RG.Point3d.Unset, RG.LoftType.Normal, False)[0]
    pb = Param_Brep(); pb.NickName = "surface"; pb.PersistentData.Append(GH_Brep(lo)); place(pb, 260, 260)
    lay = Param_String(); lay.NickName = "layer"; lay.PersistentData.Append(GH_String("GH_BREP")); place(lay, 260, 330)
    ba = place(G.BrepToAsComponent(), 520, 180)
    ba.Params.Input[0].AddSource(cb.Params.Output[0]); ba.Params.Input[0].AddSource(sp.Params.Output[0]); ba.Params.Input[0].AddSource(pb)
    ba.Params.Input[1].AddSource(lay)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d cb in=%s sp in=%s" % (ok, GH, doc.ObjectCount, [p.Name for p in cb.Params.Input], [p.Name for p in sp.Params.Input]))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_breptoas.txt"), "w").write("\n".join(lines))

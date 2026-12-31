#! python 3
# Block.ToAS: a 200 x 100 outline with a hole (origin at the outline's corner) inserted at points along a curve, each
# turned so its Z axis follows the curve tangent. Slider "count" changes the number of copies; slider "rot" turns them.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_blocktoas.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_blocktoas.gh")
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
    from Grasshopper.Kernel.Parameters import Param_String, Param_Curve, Param_Point
    from Grasshopper.Kernel.Types import GH_String, GH_Curve, GH_Point
    from Rhino.Geometry import Point3d, ArcCurve, Circle, Plane, Vector3d, Polyline, Curve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def slider(nick, lo, hi, v, dec, x, y):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = dec; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    nm = Param_String(); nm.NickName = "name"; nm.PersistentData.Append(GH_String("GH_BLOCK_PLATE")); place(nm, 40, 40)
    obj = Param_Curve(); obj.NickName = "objects"
    obj.PersistentData.Append(GH_Curve(Polyline([Point3d(0, 0, 0), Point3d(200, 0, 0), Point3d(200, 100, 0), Point3d(0, 100, 0), Point3d(0, 0, 0)]).ToPolylineCurve()))
    obj.PersistentData.Append(GH_Curve(ArcCurve(Circle(Plane(Point3d(100, 50, 0), Vector3d.ZAxis), 25))))
    place(obj, 40, 100)
    org = Param_Point(); org.NickName = "origin"; org.PersistentData.Append(GH_Point(Point3d(0, 0, 0))); place(org, 40, 160)
    path = Param_Curve(); path.NickName = "path"
    path.PersistentData.Append(GH_Curve(Curve.CreateInterpolatedCurve([Point3d(0, 0, 0), Point3d(2000, 1500, 500), Point3d(4000, 0, 1000), Point3d(6000, 1500, 0)], 3)))
    place(path, 40, 230)
    cnt = slider("count", 2, 20, 6, 0, 40, 290)
    rot = slider("rot", 0, 180, 0, 0, 40, 340)
    dv = emit("Divide Curve", "Curve", 260, 250)
    dv.Params.Input[0].AddSource(path); dv.Params.Input[1].AddSource(cnt)
    lay = Param_String(); lay.NickName = "layer"; lay.PersistentData.Append(GH_String("GH_BLOCKS")); place(lay, 260, 360)
    bk = place(G.BlockToAsComponent(), 520, 200)
    bk.Params.Input[0].AddSource(nm); bk.Params.Input[1].AddSource(obj); bk.Params.Input[2].AddSource(org)
    bk.Params.Input[3].AddSource(dv.Params.Output[0]); bk.Params.Input[4].AddSource(dv.Params.Output[1])
    bk.Params.Input[5].AddSource(rot); bk.Params.Input[6].AddSource(lay)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_blocktoas.txt"), "w").write("\n".join(lines))

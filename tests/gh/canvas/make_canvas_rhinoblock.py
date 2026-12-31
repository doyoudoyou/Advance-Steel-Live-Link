#! python 3
# Block.ToAS (Rhino block picked by name): two Rhino blocks in ASLL_rhinoblock.3dm, a canvas that picks one with
# Rhino.BlockList and inserts it at points along a 3D curve, Z axis = curve tangent. Sliders "count" and "rot".
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_rhinoblock.3dm and Documents\ASLL_rhinoblock.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents")
GH = os.path.join(DOCS, "ASLL_rhinoblock.gh"); M3 = os.path.join(DOCS, "ASLL_rhinoblock.3dm")
lines = []
try:
    import Rhino
    from Rhino.Geometry import Point3d, ArcCurve, Circle, Plane, Vector3d, Polyline, Curve, GeometryBase
    from System.Collections.Generic import List
    # Rhino blocks
    rdoc = Rhino.RhinoDoc.ActiveDoc
    plate = [Polyline([Point3d(0, 0, 0), Point3d(200, 0, 0), Point3d(200, 100, 0), Point3d(0, 100, 0), Point3d(0, 0, 0)]).ToPolylineCurve(),
             ArcCurve(Circle(Plane(Point3d(100, 50, 0), Vector3d.ZAxis), 25))]
    brk = [Polyline([Point3d(-50, -50, 0), Point3d(150, -50, 0), Point3d(150, 0, 0), Point3d(0, 0, 0), Point3d(0, 150, 0), Point3d(-50, 150, 0), Point3d(-50, -50, 0)]).ToPolylineCurve(),
           ArcCurve(Circle(Plane(Point3d(90, -25, 0), Vector3d.ZAxis), 11)), ArcCurve(Circle(Plane(Point3d(-25, 90, 0), Vector3d.ZAxis), 11))]
    for nm, geo in (("RH_PLATE", plate), ("RH_BRACKET", brk)):
        if rdoc.InstanceDefinitions.Find(nm) is None:
            rdoc.InstanceDefinitions.Add(nm, "", Point3d.Origin, List[GeometryBase](geo))
    # one instance of each beside the path so the user sees the block origins in Rhino
    rdoc.Objects.AddInstanceObject(rdoc.InstanceDefinitions.Find("RH_PLATE").Index, Rhino.Geometry.Transform.Translation(0, -1000, 0))
    rdoc.Objects.AddInstanceObject(rdoc.InstanceDefinitions.Find("RH_BRACKET").Index, Rhino.Geometry.Transform.Translation(600, -1000, 0))
    saved3 = rdoc.SaveAs(M3)
    lines.append("3dm saved=%s %s" % (saved3, M3))
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_String, Param_Curve
    from Grasshopper.Kernel.Types import GH_String, GH_Curve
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
    lst = place(G.RhinoBlockListParam(), 40, 120); lst.SelectBlock("RH_PLATE")
    path = Param_Curve(); path.NickName = "path"
    path.PersistentData.Append(GH_Curve(Curve.CreateInterpolatedCurve([Point3d(0, 0, 0), Point3d(2000, 1500, 500), Point3d(4000, 0, 1000), Point3d(6000, 1500, 0)], 3)))
    place(path, 40, 230)
    cnt = slider("count", 2, 20, 6, 0, 40, 290)
    rot = slider("rot", 0, 180, 0, 0, 40, 340)
    dv = emit("Divide Curve", "Curve", 260, 250)
    dv.Params.Input[0].AddSource(path); dv.Params.Input[1].AddSource(cnt)
    lay = Param_String(); lay.NickName = "layer"; lay.PersistentData.Append(GH_String("GH_BLOCKS")); place(lay, 260, 360)
    bk = place(G.RhinoBlockToAsComponent(), 520, 220)
    bk.Params.Input[0].AddSource(lst)
    bk.Params.Input[1].AddSource(dv.Params.Output[0]); bk.Params.Input[2].AddSource(dv.Params.Output[1])
    bk.Params.Input[3].AddSource(rot); bk.Params.Input[4].AddSource(lay)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_rhinoblock.txt"), "w").write("\n".join(lines))

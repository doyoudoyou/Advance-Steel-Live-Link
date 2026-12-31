#! python 3
# Curve.ToAS: Grasshopper curves (line, arc, circle, closed polyline with an arc corner, 3D polyline, spline) drawn in the
# AS drawing on layer GH_CURVES. Slider "size" scales everything, so dragging it redraws them.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_curvetoas.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_curvetoas.gh")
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
    from Rhino.Geometry import Point3d, LineCurve, ArcCurve, Arc, Circle, Plane, Vector3d, PolyCurve, Line, Polyline, Curve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    pc = PolyCurve(); pc.Append(Line(Point3d(0, 4000, 0), Point3d(1000, 4000, 0)))
    pc.Append(Arc(Point3d(1000, 4000, 0), Point3d(1500, 4500, 0), Point3d(1000, 5000, 0)))
    pc.Append(Line(Point3d(1000, 5000, 0), Point3d(0, 5000, 0))); pc.Append(Line(Point3d(0, 5000, 0), Point3d(0, 4000, 0)))
    CS = [LineCurve(Point3d(0, 0, 0), Point3d(1000, 0, 500)),
          ArcCurve(Arc(Point3d(0, 2000, 0), Point3d(500, 2500, 0), Point3d(1000, 2000, 0))),
          ArcCurve(Circle(Plane(Point3d(2000, 2000, 0), Vector3d.ZAxis), 300)), pc,
          Polyline([Point3d(3000, 0, 0), Point3d(4000, 0, 500), Point3d(4000, 1000, 1000), Point3d(3000, 1000, 0)]).ToPolylineCurve(),
          Curve.CreateInterpolatedCurve([Point3d(5000, 0, 0), Point3d(6000, 800, 300), Point3d(7000, 0, 0), Point3d(8000, 800, 0)], 3)]
    crv = Param_Curve(); crv.NickName = "curves"
    for c in CS: crv.PersistentData.Append(GH_Curve(c))
    place(crv, 40, 100)
    sz = GH_NumberSlider(); sz.CreateAttributes(); sz.Slider.Minimum = System.Decimal(0.5); sz.Slider.Maximum = System.Decimal(2)
    sz.Slider.DecimalPlaces = 2; sz.SetSliderValue(System.Decimal(1)); sz.NickName = "size"; place(sz, 40, 180)
    o = Param_Point(); o.NickName = "origin"; o.PersistentData.Append(GH_Point(Point3d(0, 0, 0))); place(o, 40, 240)
    sc = emit("Scale", "Transform", 260, 140)
    sc.Params.Input[0].AddSource(crv); sc.Params.Input[1].AddSource(o); sc.Params.Input[2].AddSource(sz)
    lay = Param_String(); lay.NickName = "layer"; lay.PersistentData.Append(GH_String("GH_CURVES")); place(lay, 260, 260)
    ta = place(G.CurveToAsComponent(), 480, 160)
    ta.Params.Input[0].AddSource(sc.Params.Output[0]); ta.Params.Input[1].AddSource(lay)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_curvetoas.txt"), "w").write("\n".join(lines))

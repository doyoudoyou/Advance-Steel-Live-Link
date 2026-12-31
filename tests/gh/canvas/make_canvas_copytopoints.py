#! python 3
# AsObjects.CopyToPoints: a small bracket (column stub UC + base plate + 4 bolts) built by Live Link components, copied
# as real AS objects to points along a curve; normal = curve tangent. Sliders: count (copies), rot (rotation).
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_copytopoints.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_copytopoints.gh")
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
    from Grasshopper.Kernel.Parameters import Param_String, Param_Curve, Param_Point, Param_Plane, Param_Number, Param_Integer
    from Grasshopper.Kernel.Types import GH_String, GH_Curve, GH_Point, GH_Plane, GH_Number, GH_Integer
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve, Curve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def param(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def slider(nick, lo, hi, v, x, y):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = 0; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    # source bracket around the origin: plate 300x300 t20 at z 0, column stub 0..600 up, 4 bolts M20
    s0 = param(Param_Point, "colStart", [GH_Point(Point3d(0, 0, 20))], 40, 40)
    s1 = param(Param_Point, "colEnd", [GH_Point(Point3d(0, 0, 620))], 40, 90)
    sec = param(Param_String, "section", [GH_String("UniversalColumn BS EN10210-2 1990#@\u00a7@#UC203x203x46")], 40, 140)
    col = place(G.StraightBeamByPointsComponent(), 260, 80)
    col.Params.Input[0].AddSource(s0); col.Params.Input[1].AddSource(s1); col.Params.Input[2].AddSource(sec)
    pl = param(Param_Curve, "plate", [GH_Curve(PolylineCurve(Polyline([Point3d(-150, -150, 0), Point3d(150, -150, 0), Point3d(150, 150, 0), Point3d(-150, 150, 0), Point3d(-150, -150, 0)])))], 40, 210)
    th = param(Param_Number, "t", [GH_Number(20)], 40, 260)
    pc = place(G.PlateByPolygonComponent(), 260, 230)
    pc.Params.Input[0].AddSource(pl); pc.Params.Input[1].AddSource(th)
    bp = place(G.RectangularBoltPatternComponent(), 480, 260)
    bpl = param(Param_Plane, "boltPlane", [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))], 260, 330)
    bp.Params.Input[0].AddSource(bpl)
    for i, v in [(1, GH_Integer(2)), (2, GH_Integer(2)), (3, GH_Number(220)), (4, GH_Number(220)), (5, GH_Number(20))]:
        bp.Params.Input[i].PersistentData.Append(v)
    bp.Params.Input[6].AddSource(pc.Params.Output[0])
    mg = emit("Merge", "Sets", 700, 150)
    mg.Params.Input[0].AddSource(col.Params.Output[0]); mg.Params.Input[1].AddSource(pc.Params.Output[0])
    if mg.Params.Input.Count < 3: mg.Params.RegisterInputParam(mg.CreateParameter(Grasshopper.Kernel.GH_ParameterSide.Input, 2))
    mg.Params.Input[2].AddSource(bp.Params.Output[0])
    path = param(Param_Curve, "path", [GH_Curve(Curve.CreateInterpolatedCurve([Point3d(2000, 0, 0), Point3d(5000, 3000, 0), Point3d(9000, 1000, 1500), Point3d(12000, 4000, 0)], 3))], 480, 420)
    cnt = slider("count", 1, 12, 4, 480, 480)
    rot = slider("rot", 0, 180, 0, 480, 530)
    dv = emit("Divide Curve", "Curve", 700, 450)
    dv.Params.Input[0].AddSource(path); dv.Params.Input[1].AddSource(cnt)
    cp = place(G.AsObjectsCopyComponent(), 940, 300)
    cp.Params.Input[0].AddSource(mg.Params.Output[0]); cp.Params.Input[3].AddSource(dv.Params.Output[0]); cp.Params.Input[4].AddSource(dv.Params.Output[1]); cp.Params.Input[5].AddSource(rot)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d merge inputs=%d" % (ok, GH, doc.ObjectCount, mg.Params.Input.Count))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_copytopoints.txt"), "w").write("\n".join(lines))

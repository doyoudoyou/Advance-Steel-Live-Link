#! python 3
# Quick-start example (measured): one beam + one plate + a bolt group through both, driven by a slider.
#   slider L (2000..5000, start 3000) -> StraightBeam.ByStartPointEndPoint (0,0,0)->(L,0,0), UB254X146X31
#   Plate.ByPolygon 300x300 t15 on the beam web side at x 1000..1300 (plane y = -3, normal -Y)
#   RectangularBoltPattern.AtCentrePoint 2x2 at (1150,-3,0), connectTo beam + plate
# Run inside Rhino: -_RunPythonScript <this file>. Writes quickstart.gh next to this script's OUT path.
import clr, System, os, traceback
HERE = os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else os.getcwd()
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_quickstart.gh")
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Plane, GH_Integer, GH_Curve
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def fix(p, *vals):
        p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
    L = GH_NumberSlider(); L.CreateAttributes(); L.Slider.Minimum = System.Decimal(2000); L.Slider.Maximum = System.Decimal(5000)
    L.Slider.DecimalPlaces = 0; L.SetSliderValue(System.Decimal(3000)); L.NickName = "L"; place(L, 40, 120)
    cp = [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name == "Construct Point" and q.Desc.Category == "Vector"][0].CreateInstance()
    place(cp, 260, 120); cp.Params.Input[0].AddSource(L)
    bm = place(G.StraightBeamByPointsComponent(), 460, 80)
    fix(bm.Params.Input[0], GH_Point(Point3d(0, 0, 0))); bm.Params.Input[1].AddSource(cp.Params.Output[0]); fix(bm.Params.Input[2], GH_String(SEC))
    pl = place(G.PlateByPolygonComponent(), 460, 260)
    fix(pl.Params.Input[0], GH_Curve(PolylineCurve(Polyline([Point3d(1000, -3, -150), Point3d(1300, -3, -150), Point3d(1300, -3, 150), Point3d(1000, -3, 150), Point3d(1000, -3, -150)]))))
    fix(pl.Params.Input[1], GH_Number(15))
    bo = place(G.RectangularBoltPatternComponent(), 760, 160)
    fix(bo.Params.Input[0], GH_Plane(Plane(Point3d(1150, -3, 0), Vector3d.XAxis, Vector3d.ZAxis)))
    fix(bo.Params.Input[1], GH_Integer(2)); fix(bo.Params.Input[2], GH_Integer(2)); fix(bo.Params.Input[3], GH_Number(100)); fix(bo.Params.Input[4], GH_Number(100)); fix(bo.Params.Input[5], GH_Number(20))
    bo.Params.Input[6].AddSource(bm.Params.Output[0]); bo.Params.Input[6].AddSource(pl.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
print("\n".join(lines))
Rhino.RhinoApp.WriteLine("\n".join(lines))

#! python 3
# Drawing Link D1 canvas: cameras.
#   StraightBeam (0,0,0)->(6000,0,0) UB254X146X31
#   Camera.ByCS  A: elevation in front of the beam, plane origin (3000,-1500,0) X=+X Y=+Z (looks +Y), fixed 7000 x 2000,
#                drawingStyle "Elevation - All,  Assembly lab.", scale 20, description "ASLL A elevation"
#   Camera.ByBoundingBox B: box (-500,-500,-500)..(6500,500,500), view Top, no style (remark expected)
#   Camera.GetCameraProperties -> panels;  DrawingStyle.List filter "Elevation" -> panel
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_camera.gh.
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_camera.gh")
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
    from Grasshopper.Kernel.Special import GH_Panel
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Plane, GH_Box
    from Rhino.Geometry import Point3d, Vector3d, Plane, Box, BoundingBox
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def fix(c, name, *vals):
        p = [q for q in c.Params.Input if q.Name == name][0]
        p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
    def panel(src, x, y, nick):
        pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = nick; pn.Attributes.Pivot = PointF(x, y)
        pn.Attributes.Bounds = System.Drawing.RectangleF(x, y, 260, 90); doc.AddObject(pn, False); pn.AddSource(src); return pn
    bm = place(G.StraightBeamByPointsComponent(), 60, 60)
    fix(bm, "startPoint", GH_Point(Point3d(0, 0, 0))); fix(bm, "endPoint", GH_Point(Point3d(6000, 0, 0))); fix(bm, "section", GH_String(SEC))
    ca = place(G.CameraByCSComponent(), 60, 260); ca.NickName = "Cam A"
    fix(ca, "coordinateSystem", GH_Plane(Plane(Point3d(3000, -1500, 0), Vector3d.XAxis, Vector3d.ZAxis)))
    fix(ca, "xCameraSize", GH_Number(7000)); fix(ca, "yCameraSize", GH_Number(2000))
    fix(ca, "drawingStyle", GH_String("Elevation - All,  Assembly lab.")); fix(ca, "scale", GH_Number(20))
    fix(ca, "description", GH_String("ASLL A elevation"))
    cb = place(G.CameraByBoundingBoxComponent(), 60, 520); cb.NickName = "Cam B"
    fix(cb, "box", GH_Box(Box(BoundingBox(Point3d(-500, -500, -500), Point3d(6500, 500, 500))))); fix(cb, "view", GH_String("Top"))
    gp = place(G.CameraPropertiesComponent(), 420, 260)
    for i, n in enumerate(["handle", "X_Length", "Y_Length", "drawingStyle", "scale"]):
        panel([q for q in gp.Params.Output if q.Name == n][0], 640, 140 + i * 100, n)
    dl = place(G.DrawingStyleListComponent(), 420, 640); fix(dl, "filter", GH_String("Elevation"))
    panel(dl.Params.Output[0], 640, 640, "styles")
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
print("\n".join(lines))
Rhino.RhinoApp.WriteLine("\n".join(lines))

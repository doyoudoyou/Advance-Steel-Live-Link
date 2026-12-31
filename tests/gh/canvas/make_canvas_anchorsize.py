#! python 3
# 3.13 canvas: anchor size inputs.
#  Plate A 600x600 t25 at (0,0): RectangularAnchorPattern.AtCentrePoint 2x2 spacing 300, diameter <- list D, grade <- list G
#  Plate B 600x600 t25 at (1000,0): CircularAnchorPattern.AtCentrePoint 6 on R200, diameter <- list D
import clr, System, os, traceback
# portable (3.13 test.2): finds the installed ASLL.LiveLink.gha under %APPDATA%\Grasshopper\Libraries and writes
# Documents\ASLL_anchorsize.gh. Run inside Rhino: -_RunPythonScript <this file>.
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_anchorsize.gh")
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
    from Grasshopper.Kernel.Special import GH_ValueList, GH_ValueListItem
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Integer, GH_Curve
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def inp(c, name): return [p for p in c.Params.Input if p.Name == name][0]
    def fix(p, *vals):
        p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
    def vlist(nick, items, x, y):
        v = GH_ValueList(); v.CreateAttributes(); v.ListItems.Clear()
        for name, expr in items: v.ListItems.Add(GH_ValueListItem(name, expr))
        v.NickName = nick; v.SelectItem(0); return place(v, x, y)
    def sq(x0, y0, w):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + w, 0), Point3d(x0, y0 + w, 0), Point3d(x0, y0, 0)])))
    pl = place(G.PlateByPolygonComponent(), 300, 60)
    fix(pl.Params.Input[0], sq(0, 0, 600), sq(1000, 0, 600)); fix(pl.Params.Input[1], GH_Number(25))
    ia = proxy = [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name == "List Item" and q.Desc.Category == "Sets"][0]
    li0 = ia.CreateInstance(); place(li0, 520, 40); li0.Params.Input[0].AddSource(pl.Params.Output[0]); fix(li0.Params.Input[1], GH_Integer(0))
    li1 = ia.CreateInstance(); place(li1, 520, 120); li1.Params.Input[0].AddSource(pl.Params.Output[0]); fix(li1.Params.Input[1], GH_Integer(1))
    D = vlist("D", [("M20", "20"), ("M24", "24"), ("M30", "30")], 300, 240)
    Gr = vlist("grade", [("4.6", "\"4.6\""), ("8.8", "\"8.8\"")], 300, 320)
    ra = place(G.RectangularAnchorPatternComponent(), 760, 40)
    fix(inp(ra, "connectionPoint"), GH_Point(Point3d(300, 300, 0))); fix(inp(ra, "spacingX"), GH_Number(300)); fix(inp(ra, "spacingY"), GH_Number(300))
    inp(ra, "objectsToConnect").AddSource(li0.Params.Output[0]); inp(ra, "anchorDiameter").AddSource(D); inp(ra, "anchorGrade").AddSource(Gr)
    ca = place(G.CircularAnchorPatternAtCentrePointComponent(), 760, 260)
    fix(inp(ca, "point"), GH_Point(Point3d(1300, 300, 0))); fix(inp(ca, "radius"), GH_Number(200)); fix(inp(ca, "noOfAnchors"), GH_Integer(6))
    inp(ca, "objectsToConnect").AddSource(li1.Params.Output[0]); inp(ca, "anchorDiameter").AddSource(D)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
print("\n".join(lines))
Rhino.RhinoApp.WriteLine("\n".join(lines))

#! python 3
# J3 canvas: joints with a plate input.
#   A (x 0): column UB254 0..4000, base plate 500x500 t20 under it, diagonal (150,0,150)->(3000,0,3000)
#            -> BracingToPlate [column, base plate, diagonal]
#   B (x 8000..11000): rafter plate 3000x150 t10 at z 2990, purlin across it at x 9500 -> SinglePurlinPlate [plate, purlin]
#   Joint.Deconstruct -> panels names / inputs / created.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_jointplate.gh.
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_jointplate.gh")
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def fix(c, name, *vals):
        p = [q for q in c.Params.Input if q.Name == name][0]
        p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
    def inp(c, name): return [q for q in c.Params.Input if q.Name == name][0]
    def out(c, name): return [q for q in c.Params.Output if q.Name == name][0]
    def panel(src, x, y, nick, w=300, h=80):
        pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = nick; pn.Attributes.Pivot = PointF(x, y)
        pn.Attributes.Bounds = System.Drawing.RectangleF(x, y, w, h); doc.AddObject(pn, False)
        if src is not None: pn.AddSource(src)
        return pn
    def rect(x0, y0, x1, y1, z):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, z), Point3d(x1, y0, z), Point3d(x1, y1, z), Point3d(x0, y1, z), Point3d(x0, y0, z)])))
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    def beam(nick, s, e, x, y):
        b = place(G.StraightBeamByPointsComponent(), x, y); b.NickName = nick
        fix(b, "startPoint", GH_Point(Point3d(*s))); fix(b, "endPoint", GH_Point(Point3d(*e))); fix(b, "section", GH_String(SEC)); return b
    def plate(nick, crv, t, x, y):
        p = place(G.PlateByPolygonComponent(), x, y); p.NickName = nick
        fix(p, "polygon", crv); fix(p, "thickness", GH_Number(t)); return p
    col = beam("A column", (0, 0, 0), (0, 0, 4000), 60, 40)
    base = plate("A base plate", rect(-250, -250, 250, 250, -20), 20, 60, 180)
    dia = beam("A diagonal", (150, 0, 150), (3000, 0, 3000), 60, 320)
    raf = plate("B rafter plate", rect(8000, -75, 11000, 75, 2990), 10, 60, 480)
    pur = beam("B purlin", (9500, -1500, 3127), (9500, 1500, 3127), 60, 620)
    jA = place(G.JointByInputsComponent(), 420, 180); jA.NickName = "A BracingToPlate"
    fix(jA, "joint", GH_String("BracingToPlate"))
    for c in (col, dia): pass
    inp(jA, "steelObjects").AddSource(out(col, "handle")); inp(jA, "steelObjects").AddSource(out(base, "handle")); inp(jA, "steelObjects").AddSource(out(dia, "handle"))
    jB = place(G.JointByInputsComponent(), 420, 540); jB.NickName = "B SinglePurlinPlate"
    fix(jB, "joint", GH_String("SinglePurlinPlate"))
    inp(jB, "steelObjects").AddSource(out(raf, "handle")); inp(jB, "steelObjects").AddSource(out(pur, "handle"))
    panel(out(jA, "status"), 680, 180, "A status", 200, 50)
    panel(out(jB, "status"), 680, 540, "B status", 200, 50)
    dc = place(G.JointDeconstructComponent(), 420, 760); dc.NickName = "Read joints"
    dc.Params.Input[0].AddSource(out(jA, "handle")); dc.Params.Input[0].AddSource(out(jB, "handle"))
    panel(out(dc, "name"), 680, 700, "names", 260, 60)
    panel(out(dc, "inputs"), 680, 770, "inputs", 260, 90)
    panel(out(dc, "created"), 960, 700, "created", 260, 160)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
print("\n".join(lines))
Rhino.RhinoApp.WriteLine("\n".join(lines))

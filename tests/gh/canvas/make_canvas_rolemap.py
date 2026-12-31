#! python 3
# Drawing Link: does a process style map pick the drawing style by Model Role?
#   Column (0,0,0)->(0,0,3500) UB305X165X40, Role=Column
#   Beam   (0,0,3500)->(6000,0,3500) UB254X146X31, Role=Girder
#   ONE Drawing.RunProcess gets BOTH handles; process text comes from an editable panel "process".
#   Button "Run" -> panels "drawings" and "log".
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_rolemap.gh.
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_rolemap.gh")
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
    from Grasshopper.Kernel.Special import GH_Panel, GH_ButtonObject
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Rhino.Geometry import Point3d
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
    def panel(src, x, y, nick, w=420, h=90):
        pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = nick; pn.Attributes.Pivot = PointF(x, y)
        pn.Attributes.Bounds = System.Drawing.RectangleF(x, y, w, h); doc.AddObject(pn, False)
        if src is not None: pn.AddSource(src)
        return pn
    col = place(G.StraightBeamByPointsComponent(), 60, 60); col.NickName = "Column"
    fix(col, "startPoint", GH_Point(Point3d(0, 0, 0))); fix(col, "endPoint", GH_Point(Point3d(0, 0, 3500)))
    fix(col, "section", GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB305X165X40")); fix(col, "properties", GH_String("Role=Column"))
    bm = place(G.StraightBeamByPointsComponent(), 60, 260); bm.NickName = "Beam"
    fix(bm, "startPoint", GH_Point(Point3d(0, 0, 3500))); fix(bm, "endPoint", GH_Point(Point3d(6000, 0, 3500)))
    fix(bm, "section", GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31")); fix(bm, "properties", GH_String("Role=Girder"))
    proc = panel(None, 260, 440, "process", 220, 30); proc.UserText = "32310"
    rp = place(G.DrawingRunProcessComponent(), 560, 420); rp.NickName = "Run both"
    inp(rp, "process").AddSource(proc)
    inp(rp, "steelObject").AddSource(out(col, "handle")); inp(rp, "steelObject").AddSource(out(bm, "handle"))
    bt = GH_ButtonObject(); bt.CreateAttributes(); bt.NickName = "Run"; bt.Attributes.Pivot = PointF(380, 520); doc.AddObject(bt, False)
    inp(rp, "run").AddSource(bt)
    panel(out(rp, "drawings"), 780, 380, "drawings", 460, 80)
    panel(out(rp, "log"), 780, 480, "log", 460, 110)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
print("\n".join(lines))
Rhino.RhinoApp.WriteLine("\n".join(lines))

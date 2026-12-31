#! python 3
# J1 canvas: native AS joints from Grasshopper.
#   Pair A (x 0..3000): girder UB254 along X at z 3000, secondary beam framing into its web at x 1500 -> ShearPlateNew
#   Pair B (x 5000..8000): same layout -> SingleSideEndPlate
#   Slider "t" (8..20, start 12) -> Concatenate "PlateThickness " + t -> parameters of both joints.
#   Joint.Deconstruct (all joints) -> panels "names", "parameters (PlateThickness)".
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_joint.gh.
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_joint.gh")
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
    from Grasshopper.Kernel.Special import GH_Panel, GH_NumberSlider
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
    def panel(src, x, y, nick, w=420, h=90, text=None):
        pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = nick; pn.Attributes.Pivot = PointF(x, y)
        pn.Attributes.Bounds = System.Drawing.RectangleF(x, y, w, h)
        if text is not None: pn.UserText = text
        doc.AddObject(pn, False)
        if src is not None: pn.AddSource(src)
        return pn
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    def pair(nick, x0, y):
        g = place(G.StraightBeamByPointsComponent(), 60, y); g.NickName = nick + " girder"
        fix(g, "startPoint", GH_Point(Point3d(x0, 0, 3000))); fix(g, "endPoint", GH_Point(Point3d(x0 + 3000, 0, 3000))); fix(g, "section", GH_String(SEC))
        b = place(G.StraightBeamByPointsComponent(), 60, y + 150); b.NickName = nick + " beam"
        fix(b, "startPoint", GH_Point(Point3d(x0 + 1500, 150, 3000))); fix(b, "endPoint", GH_Point(Point3d(x0 + 1500, 2500, 3000))); fix(b, "section", GH_String(SEC))
        return g, b
    gA, bA = pair("A", 0, 40)
    gB, bB = pair("B", 5000, 380)
    t = GH_NumberSlider(); t.CreateAttributes(); t.Slider.Minimum = System.Decimal(8); t.Slider.Maximum = System.Decimal(20)
    t.Slider.DecimalPlaces = 0; t.SetSliderValue(System.Decimal(12)); t.NickName = "t"; place(t, 60, 720)
    # "PlateThickness " + t via the standard Concatenate component
    proxy = Grasshopper.Instances.ComponentServer.FindObjectByName("Concatenate", True, True)
    if proxy is None: raise Exception("Concatenate component not found")
    cc = proxy.CreateInstance(); place(cc, 300, 720)
    cc.Params.Input[0].PersistentData.Clear(); cc.Params.Input[0].PersistentData.Append(GH_String("PlateThickness "))
    cc.Params.Input[1].AddSource(t)
    def joint(nick, name, g, b, y):
        j = place(G.JointByInputsComponent(), 560, y); j.NickName = nick
        fix(j, "joint", GH_String(name))
        inp(j, "steelObjects").AddSource(out(g, "handle")); inp(j, "steelObjects").AddSource(out(b, "handle"))
        inp(j, "parameters").AddSource(cc.Params.Output[0])
        return j
    jA = joint("A fin plate", "ShearPlateNew", gA, bA, 120)
    jB = joint("B end plate", "SingleSideEndPlate", gB, bB, 460)
    panel(out(jA, "status"), 800, 120, "A status", 200, 50)
    panel(out(jB, "status"), 800, 460, "B status", 200, 50)
    dc = place(G.JointDeconstructComponent(), 560, 800); dc.NickName = "Read joints"
    dc.Params.Input[0].AddSource(out(jA, "handle")); dc.Params.Input[0].AddSource(out(jB, "handle"))
    panel(out(dc, "name"), 800, 700, "names", 260, 60)
    panel(out(dc, "inputs"), 800, 770, "inputs", 260, 80)
    panel(out(dc, "parameters"), 1080, 700, "parameters (search PlateThickness)", 420, 300)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
print("\n".join(lines))
Rhino.RhinoApp.WriteLine("\n".join(lines))

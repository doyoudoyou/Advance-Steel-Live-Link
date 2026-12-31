#! python 3
# Connection objects canvas. Slider W (300..800, start 400):
#   plate A: W x 300 t20 at origin; beam UB254 lying on it 0..W at y=150 (centre z 145.7, bottom 20, top 271.4)
#   WeldLine x2 along both flange toes (y 77 / 223, z 20) from x 50 to W-50; WeldPoint at (W/2, 150, 20)
#   shear studs 3x1 d19 L100 spacing 100 on the top flange at (W/2, 150, 271.4)
#   plate B: 400x300 t20 at y=1000 (fixed) with anchors 2x2 200x150 centred (200, 1150, 20)
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh8_result.txt"
GH = ASLL_TMP + "/canvas_conn.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_Plane, Param_Point, Param_String, Param_Curve
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Plane, GH_Point, GH_String, GH_Curve
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def find_guid(name, category):
        hits = [px for px in Grasshopper.Instances.ComponentServer.ObjectProxies
                if px.Desc.Name == name and px.Desc.Category == category and not px.Obsolete]
        if len(hits) != 1: raise Exception("expected exactly one %s/%s, found %d" % (category, name, len(hits)))
        return hits[0].Guid
    def emit(guid, x, y): return place(Grasshopper.Instances.ComponentServer.EmitObject(guid), x, y)
    RECT = find_guid("Rectangle", "Curve"); CPT = find_guid("Construct Point", "Vector"); LINE = find_guid("Line", "Curve")
    SUB = find_guid("Subtraction", "Maths"); DIV = find_guid("Division", "Maths")
    num = lambda nick, v, x, y: par(Param_Number, nick, [GH_Number(v)], x, y)
    def cpt(xsrc, yv, zv, x, y):
        c = emit(CPT, x, y); c.Params.Input[0].AddSource(xsrc)
        c.Params.Input[1].AddSource(num("y%g" % yv, yv, x - 120, y + 20)); c.Params.Input[2].AddSource(num("z%g" % zv, zv, x - 120, y + 40)); return c
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(300); sl.Slider.Maximum = System.Decimal(800)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(400)); sl.NickName = "Width"
    place(sl, 40, 120)
    half = emit(DIV, 220, 300); half.Params.Input[0].AddSource(sl); half.Params.Input[1].AddSource(num("2", 2, 100, 340))
    wm50 = emit(SUB, 220, 400); wm50.Params.Input[0].AddSource(sl); wm50.Params.Input[1].AddSource(num("50", 50, 100, 440))
    # plate A + beam
    rect = emit(RECT, 300, 60)
    rect.Params.Input[0].AddSource(par(Param_Plane, "origin", [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d(0, 0, 1)))], 160, 20))
    rect.Params.Input[1].AddSource(sl); rect.Params.Input[2].AddSource(num("300", 300, 160, 100))
    plA = place(G.PlateByPolygonComponent(), 480, 60); plA.Params.Input[0].AddSource(rect.Params.Output[0]); plA.Params.Input[1].AddSource(num("t20", 20, 340, 140))
    bend = cpt(sl, 150, 145.7, 400, 200)
    beam = place(G.StraightBeamByPointsComponent(), 600, 200)
    beam.Params.Input[0].AddSource(par(Param_Point, "beam start", [GH_Point(Point3d(0, 150, 145.7))], 460, 160))
    beam.Params.Input[1].AddSource(bend.Params.Output[0]); beam.Params.Input[2].AddSource(par(Param_String, "section", [GH_String(SEC)], 460, 260))
    # weld lines
    wl = place(G.WeldLineComponent(), 900, 380)
    for k, yv in enumerate((77, 223)):
        e = cpt(wm50.Params.Output[0], yv, 20, 420, 480 + 90 * k)
        ln = emit(LINE, 600, 480 + 90 * k)
        ln.Params.Input[0].AddSource(par(Param_Point, "wl start %d" % yv, [GH_Point(Point3d(50, yv, 20))], 460, 460 + 90 * k)); ln.Params.Input[1].AddSource(e.Params.Output[0])
        wl.Params.Input[0].AddSource(ln.Params.Output[0])
    wl.Params.Input[1].AddSource(plA.Params.Output[0]); wl.Params.Input[1].AddSource(beam.Params.Output[0])
    # weld point
    wp = place(G.WeldPointComponent(), 900, 260)
    wp.Params.Input[0].AddSource(cpt(half.Params.Output[0], 150, 20, 420, 330).Params.Output[0])
    wp.Params.Input[1].AddSource(plA.Params.Output[0]); wp.Params.Input[1].AddSource(beam.Params.Output[0])
    # shear studs
    st = place(G.RectangularShearStudsPatternComponent(), 900, 80)
    st.Params.Input[0].AddSource(cpt(half.Params.Output[0], 150, 271.4, 420, 700).Params.Output[0])
    st.Params.Input[2].AddSource(beam.Params.Output[0])
    for i, (nick, v) in enumerate([("L100", 100), ("D19", 19)], start=3): st.Params.Input[i].AddSource(num(nick, v, 760, 600 + 20 * i))
    st.Params.Input[5].AddSource(par(Param_Integer, "Nx3", [GH_Integer(3)], 760, 720)); st.Params.Input[6].AddSource(par(Param_Integer, "Ny1", [GH_Integer(1)], 760, 740))
    st.Params.Input[7].AddSource(num("Dx100", 100, 760, 760)); st.Params.Input[8].AddSource(num("Dy0", 0, 760, 780))
    # plate B + anchors
    plB = place(G.PlateByPolygonComponent(), 480, 860)
    plB.Params.Input[0].AddSource(par(Param_Curve, "plate B", [GH_Curve(PolylineCurve(Polyline([Point3d(0, 1000, 0), Point3d(400, 1000, 0), Point3d(400, 1300, 0), Point3d(0, 1300, 0), Point3d(0, 1000, 0)])))], 300, 860))
    plB.Params.Input[1].AddSource(num("t20 B", 20, 300, 900))
    an = place(G.RectangularAnchorPatternComponent(), 900, 860)
    an.Params.Input[0].AddSource(par(Param_Point, "anchor centre", [GH_Point(Point3d(200, 1150, 20))], 760, 840))
    an.Params.Input[4].AddSource(num("Dx200", 200, 760, 900)); an.Params.Input[5].AddSource(num("Dy150", 150, 760, 920))
    an.Params.Input[6].AddSource(plB.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

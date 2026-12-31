#! python 3
# Last 7 script-only components on one canvas.
#  Beam A (0,0,0)->(3000,0,0):  BeamPlaneCut.ByPointAndNormal origin (X,0,0) normal +X   (slider X 2000..2900, start 2700)
#  Beam B (0,1000,0)->(3000,1000,0): BeamPolycut.FromPolyCurve, rectangle in XZ at x C..C+200, z 0..100 (slider C 800..2200, start 1400)
#  Plate (0,3000)-(400,3400) t20: PlatePolycut.FromListCurves, exploded square S x S at (150,3150) (slider S 50..150, start 100)
#  Read-only -> panels: GetSteelObjectsByType(StraightBeam), Beam.GetBeamLine(A) length / systemLength,
#                       Plate.GetPhysicalLengthAndWidth length / width, Property.GetObjectProperties(A) material
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh26_result.txt"
GH = ASLL_TMP + "/canvas_last7.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider, GH_Panel
    from Grasshopper.Kernel.Parameters import Param_String, Param_Point
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Vector, GH_Curve, GH_Plane, GH_Interval
    from Rhino.Geometry import Interval
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    from System.Drawing import PointF, SizeF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def proxy(name, cat=None):
        c = [q for q in Grasshopper.Instances.ComponentServer.ObjectProxies if q.Desc.Name == name and (cat is None or q.Desc.Category == cat) and not q.Obsolete]
        return c[0].CreateInstance()
    def io(params, name):
        for p in params:
            if p.Name == name: return p
        raise Exception("no param %s in %s" % (name, [p.Name for p in params]))
    def fixv(p, *vals):
        p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
    def slider(nick, lo, hi, v, x, y):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = 0; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    def panel(src, nick, x, y):
        p = GH_Panel(); p.CreateAttributes(); p.NickName = nick; p.Attributes.Bounds = System.Drawing.RectangleF(x, y, 200, 60)
        p.Attributes.Pivot = PointF(x, y); doc.AddObject(p, False); p.AddSource(src); return p
    def cpt(xsrc, y, z, px, py):
        c = proxy("Construct Point", "Vector"); place(c, px, py); c.Params.Input[0].AddSource(xsrc)
        fixv(c.Params.Input[1], GH_Number(y)); fixv(c.Params.Input[2], GH_Number(z)); return c.Params.Output[0]
    # beams
    bc = place(G.StraightBeamByPointsComponent(), 80, 80)
    fixv(bc.Params.Input[0], GH_Point(Point3d(0, 0, 0)), GH_Point(Point3d(0, 1000, 0)))
    fixv(bc.Params.Input[1], GH_Point(Point3d(3000, 0, 0)), GH_Point(Point3d(3000, 1000, 0)))
    fixv(bc.Params.Input[2], GH_String(SEC))
    item = proxy("List Item", "Sets"); place(item, 300, 60); item.Params.Input[0].AddSource(bc.Params.Output[0])
    fixv(item.Params.Input[1], Grasshopper.Kernel.Types.GH_Integer(0))
    itemB = proxy("List Item", "Sets"); place(itemB, 300, 120); itemB.Params.Input[0].AddSource(bc.Params.Output[0])
    fixv(itemB.Params.Input[1], Grasshopper.Kernel.Types.GH_Integer(1))
    A = item.Params.Output[0]; B = itemB.Params.Output[0]
    # 1. plane cut on A
    X = slider("X", 2000, 2900, 2700, 60, 200)
    pc = place(G.BeamPlaneCutByPointAndNormalComponent(), 560, 180)
    io(pc.Params.Input, "element").AddSource(A); io(pc.Params.Input, "origin").AddSource(cpt(X, 0, 0, 340, 200))
    fixv(io(pc.Params.Input, "normal"), GH_Vector(Vector3d.XAxis))
    # 2. beam polycut on B
    C = slider("C", 800, 2200, 1400, 60, 320)
    xz = proxy("XZ Plane", "Vector"); place(xz, 340, 320); xz.Params.Input[0].AddSource(cpt(C, 1000, 0, 200, 320))
    rc = proxy("Rectangle", "Curve"); place(rc, 460, 320); rc.Params.Input[0].AddSource(xz.Params.Output[0])
    fixv(rc.Params.Input[1], GH_Interval(Interval(0, 200))); fixv(rc.Params.Input[2], GH_Interval(Interval(0, 100)))
    bp = place(G.BeamPolycutFromPolyCurveComponent(), 660, 300)
    io(bp.Params.Input, "element").AddSource(B); io(bp.Params.Input, "polyCurve").AddSource(rc.Params.Output[0])
    # 3. plate + list-curves cut
    pl = place(G.PlateByPolygonComponent(), 80, 460)
    fixv(pl.Params.Input[0], GH_Curve(PolylineCurve(Polyline([Point3d(0, 3000, 0), Point3d(400, 3000, 0), Point3d(400, 3400, 0), Point3d(0, 3400, 0), Point3d(0, 3000, 0)]))))
    fixv(pl.Params.Input[1], GH_Number(20))
    Ssl = slider("S", 50, 150, 100, 60, 560)
    sqr = proxy("Rectangle", "Curve"); place(sqr, 340, 560)
    fixv(sqr.Params.Input[0], GH_Plane(Plane(Point3d(150, 3150, 0), Vector3d.ZAxis)))
    dom = proxy("Construct Domain", "Maths"); place(dom, 220, 600); fixv(dom.Params.Input[0], GH_Number(0)); dom.Params.Input[1].AddSource(Ssl)
    sqr.Params.Input[1].AddSource(dom.Params.Output[0]); sqr.Params.Input[2].AddSource(dom.Params.Output[0])
    ex = proxy("Explode", "Curve"); place(ex, 480, 560); ex.Params.Input[0].AddSource(sqr.Params.Output[0])
    lc = place(G.PlatePolycutFromListCurvesComponent(), 660, 520)
    io(lc.Params.Input, "element").AddSource(pl.Params.Output[0]); io(lc.Params.Input, "curves").AddSource(ex.Params.Output[0])
    # 4. read-only
    ty = place(G.GetSteelObjectsByTypeComponent(), 900, 60); fixv(ty.Params.Input[0], GH_String("StraightBeam"))
    panel(ty.Params.Output[0], "ByType handles", 1100, 40)
    gb = place(G.BeamGetBeamDataComponent(), 900, 180); gb.Params.Input[0].AddSource(A)
    panel(io(gb.Params.Output, "length"), "beam A length", 1100, 140); panel(io(gb.Params.Output, "systemLength"), "beam A systemLength", 1100, 210)
    gp = place(G.PlateGetDataComponent(), 900, 460); gp.Params.Input[0].AddSource(pl.Params.Output[0])
    panel(io(gp.Params.Output, "length"), "plate length", 1100, 440); panel(io(gp.Params.Output, "width"), "plate width", 1100, 510)
    pr = place(G.PropertyGetObjectPropertiesComponent(), 900, 640); pr.Params.Input[0].AddSource(A)
    panel(pr.Params.Output[0], "beam A material", 1100, 620)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d outs gb=%s pr=%s" % (ok, doc.ObjectCount, [p.Name for p in gb.Params.Output], [p.Name for p in pr.Params.Output][:2])); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

#! python 3
# BACKLOG canvas: plate A + CircularBoltPattern.AtCentrePoint (slider R 60..150, start 100, 6 bolts);
# plate B with a 140x140 PlatePolycut opening + RectangularShearStudsPattern over the opening (must be refused, 3.9).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh22_result.txt"
GH = ASLL_TMP + "/canvas_backlog.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Types import GH_Number, GH_Point, GH_Curve, GH_Plane, GH_Integer
    from Rhino.Geometry import Point3d, Plane, Polyline, PolylineCurve
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def pdata(c, i, *vals):
        c.Params.Input[i].PersistentData.Clear()
        for v in vals: c.Params.Input[i].PersistentData.Append(v)
    def sq(x0, y0, w, h):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), Point3d(x0, y0, 0)])))
    pa = place(G.PlateByPolygonComponent(), 120, 120); pdata(pa, 0, sq(0, 0, 400, 400)); pdata(pa, 1, GH_Number(20)); pa.NickName = "Plate A"
    R = GH_NumberSlider(); R.CreateAttributes(); R.Slider.Minimum = System.Decimal(60); R.Slider.Maximum = System.Decimal(150)
    R.Slider.DecimalPlaces = 0; R.SetSliderValue(System.Decimal(100)); R.NickName = "R"; place(R, 100, 260)
    cb = place(G.CircularBoltPatternAtCentrePointComponent(), 420, 180)
    pdata(cb, 0, GH_Point(Point3d(200, 200, 20))); pdata(cb, 1, GH_Plane(Plane.WorldXY))
    cb.Params.Input[2].AddSource(R); cb.Params.Input[3].AddSource(pa.Params.Output[0])
    pb = place(G.PlateByPolygonComponent(), 120, 420); pdata(pb, 0, sq(1000, 0, 400, 400)); pdata(pb, 1, GH_Number(20)); pb.NickName = "Plate B"
    cut = place(G.PlatePolycutFromPolyCurveComponent(), 420, 400)
    cut.Params.Input[0].AddSource(pb.Params.Output[0]); pdata(cut, 1, sq(1130, 130, 140, 140))
    st = place(G.RectangularShearStudsPatternComponent(), 420, 520)
    pdata(st, 0, GH_Point(Point3d(1200, 200, 20))); pdata(st, 1, GH_Plane(Plane.WorldXY)); st.Params.Input[2].AddSource(pb.Params.Output[0])
    pdata(st, 3, GH_Number(100)); pdata(st, 4, GH_Number(19)); pdata(st, 5, GH_Integer(2)); pdata(st, 6, GH_Integer(2)); pdata(st, 7, GH_Number(60)); pdata(st, 8, GH_Number(60))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

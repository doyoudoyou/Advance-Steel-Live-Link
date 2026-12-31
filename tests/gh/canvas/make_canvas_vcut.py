#! python 3
# Corner-cut canvas: slider W (300..800, start 400) -> plate W x 300 t10 at origin.
#   corner 0 chamfer 50x30 (length1 along edge to corner 1), corner 1 convex R40, corner 2 concave R40, corner 3 untouched.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh5_result.txt"
GH = ASLL_TMP + "/canvas_vcut.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_Plane
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Plane
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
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
    RECT = find_guid("Rectangle", "Curve")
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(300); sl.Slider.Maximum = System.Decimal(800)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(400)); sl.NickName = "Width"
    place(sl, 40, 120)
    rect = place(Grasshopper.Instances.ComponentServer.EmitObject(RECT), 300, 120)
    rect.Params.Input[0].AddSource(par(Param_Plane, "origin", [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d(0, 0, 1)))], 120, 40))
    rect.Params.Input[1].AddSource(sl)
    rect.Params.Input[2].AddSource(par(Param_Number, "300", [GH_Number(300)], 120, 200))
    plate = place(G.PlateByPolygonComponent(), 500, 120)
    plate.Params.Input[0].AddSource(rect.Params.Output[0]); plate.Params.Input[1].AddSource(par(Param_Number, "t", [GH_Number(10)], 340, 240))
    ch = place(G.PlateVertexCutByChamferComponent(), 780, 40)
    ch.Params.Input[0].AddSource(plate.Params.Output[0])
    ch.Params.Input[1].AddSource(par(Param_Number, "50", [GH_Number(50)], 620, 300))
    ch.Params.Input[2].AddSource(par(Param_Number, "30", [GH_Number(30)], 620, 340))
    ch.Params.Input[3].AddSource(par(Param_Integer, "c0", [GH_Integer(0)], 620, 380))
    for k, (ft, c, y) in enumerate([(0, 1, 180), (1, 2, 320)]):
        r = place(G.PlateVertexCutByRadiusComponent(), 780, y)
        r.Params.Input[0].AddSource(plate.Params.Output[0])
        r.Params.Input[1].AddSource(par(Param_Number, "R40", [GH_Number(40)], 620, 420 + 120 * k))
        r.Params.Input[2].AddSource(par(Param_Integer, "type%d" % ft, [GH_Integer(ft)], 620, 460 + 120 * k))
        r.Params.Input[3].AddSource(par(Param_Integer, "c%d" % c, [GH_Integer(c)], 620, 500 + 120 * k))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

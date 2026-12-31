#! python 3
# Hole-type canvas: slider Width (500..800, start 600) -> plate W x 300 t20 at origin.
#   x=100: 2 slots d18 L40 along X (y 90, 210)
#   x=250: 2 blind holes d18 depth 8
#   x=400: 2 sunk holes d18, countersink d30 depth 6, 45 deg
#   x=520: 4 punch marks on R40 (no cut)
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh7_result.txt"
GH = ASLL_TMP + "/canvas_holetypes.gh"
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
    sl.Slider.Minimum = System.Decimal(500); sl.Slider.Maximum = System.Decimal(800)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(600)); sl.NickName = "Width"
    place(sl, 40, 120)
    rect = place(Grasshopper.Instances.ComponentServer.EmitObject(RECT), 300, 120)
    rect.Params.Input[0].AddSource(par(Param_Plane, "origin", [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d(0, 0, 1)))], 120, 40))
    rect.Params.Input[1].AddSource(sl)
    rect.Params.Input[2].AddSource(par(Param_Number, "300", [GH_Number(300)], 120, 200))
    plate = place(G.PlateByPolygonComponent(), 500, 120)
    plate.Params.Input[0].AddSource(rect.Params.Output[0]); plate.Params.Input[1].AddSource(par(Param_Number, "t20", [GH_Number(20)], 340, 240))
    y = [0]
    def comp(cls, label, values):
        c = place(cls(), 900, 40 + 170 * y[0])
        c.Params.Input[0].AddSource(plate.Params.Output[0])
        for i, (kind, v) in enumerate(values, start=1):
            if kind == "P": p = par(Param_Plane, label + " cs", [GH_Plane(Plane(Point3d(v[0], v[1], 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))], 700, 40 + 170 * y[0] + 18 * i)
            elif kind == "I": p = par(Param_Integer, "%s %s" % (label, v), [GH_Integer(v)], 700, 40 + 170 * y[0] + 18 * i)
            else: p = par(Param_Number, "%s %s" % (label, v), [GH_Number(v)], 700, 40 + 170 * y[0] + 18 * i)
            c.Params.Input[i].AddSource(p)
        y[0] += 1
    # element, CS, nx, ny, dx, dy, extras...
    comp(G.PlateHolesRectSlottedComponent, "slot", [("P", (100, 150)), ("I", 1), ("I", 2), ("N", 0), ("N", 120), ("N", 18), ("N", 40), ("I", 1)])
    comp(G.PlateHolesRectBlindComponent, "blind", [("P", (250, 150)), ("I", 1), ("I", 2), ("N", 0), ("N", 120), ("N", 18), ("N", 8)])
    comp(G.PlateHolesRectSunkComponent, "sunk", [("P", (400, 150)), ("I", 1), ("I", 2), ("N", 0), ("N", 120), ("N", 18), ("N", 30), ("N", 6), ("N", 45)])
    comp(G.PlateHolesCircularPunchMarkComponent, "punch", [("P", (520, 150)), ("I", 4), ("N", 40)])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

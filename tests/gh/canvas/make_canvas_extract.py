#! python 3
# Phase 3.3 canvas: SelectAdvanceSteelObjects -> FilterSelectionByType(StraightBeam) -> Beam.GetPointFromStart
#   at distances 500, 500+S, 500+2S (slider S 400..1000, start 600) -> one 2x2 bolt group (dx 60, dy 60, d20)
#   on the web at each point, plane XZ (normal along the web = world Y), connected to the selected beam.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh15_result.txt"
GH = ASLL_TMP + "/canvas_extract.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Number, Param_Integer, Param_String
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_String
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    sel = place(G.SelectAdvanceSteelObjectsComponent(), 80, 200)
    flt = place(G.FilterSelectionByTypeComponent(), 300, 200)
    flt.Params.Input[0].AddSource(sel.Params.Output[0]); flt.Params.Input[1].AddSource(par(Param_String, "beams", [GH_String("StraightBeam")], 160, 230))
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(400); sl.Slider.Maximum = System.Decimal(1000)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(600)); sl.NickName = "S"
    place(sl, 80, 360)
    # distances 500, 500+S, 500+2S via a GH Python-free route: Series component
    ser = Grasshopper.Kernel.Components.GH_SeriesComponent() if hasattr(Grasshopper.Kernel.Components, "GH_SeriesComponent") else None
    if ser is None:
        import Grasshopper.Kernel as K
        proxy = [p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Name == "Series"][0]
        ser = proxy.CreateInstance()
    place(ser, 300, 360)
    ser.Params.Input[0].AddSource(par(Param_Number, "start 500", [GH_Number(500)], 160, 330))
    ser.Params.Input[1].AddSource(sl)
    ser.Params.Input[2].AddSource(par(Param_Integer, "count 3", [GH_Integer(3)], 160, 400))
    # one beam handle repeated per distance is not needed: GetPointFromStart takes 1 handle + N distances? it pairs per beam,
    # so feed the beam handle list via Repeat-free route: distance list of 3 with 1 handle -> component requires 1 or one per beam.
    gp = place(G.BeamGetPointFromStartComponent(), 520, 260)
    gp.Params.Input[0].AddSource(flt.Params.Output[0]); gp.Params.Input[1].AddSource(ser.Params.Output[0])
    # bolt plane at each point: XZ plane (normal +Y) -> Construct Plane from point + X + Y vectors
    proxy = [p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Name == "XZ Plane"][0]
    xz = proxy.CreateInstance(); place(xz, 700, 260)
    xz.Params.Input[0].AddSource(gp.Params.Output[0])
    b = place(G.RectangularBoltPatternComponent(), 900, 260)
    b.Params.Input[0].AddSource(xz.Params.Output[0])
    b.Params.Input[1].AddSource(par(Param_Integer, "nx2", [GH_Integer(2)], 760, 330)); b.Params.Input[2].AddSource(par(Param_Integer, "ny2", [GH_Integer(2)], 760, 350))
    b.Params.Input[3].AddSource(par(Param_Number, "dx60", [GH_Number(60)], 760, 370)); b.Params.Input[4].AddSource(par(Param_Number, "dy60", [GH_Number(60)], 760, 390))
    b.Params.Input[5].AddSource(par(Param_Number, "d20", [GH_Number(20)], 760, 410)); b.Params.Input[6].AddSource(flt.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d series=%s xz=%s" % (ok, doc.ObjectCount, ser.Name, xz.Name)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

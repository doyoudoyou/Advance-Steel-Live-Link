#! python 3
# Canvas for the new feature components: one slider drives
#   row 1: straight beam end x  -> BeamPlaneCut (start, -X at x=300) + BeamPlaneCut (end, oblique 30deg at x = L-300)
#   row 2: plate width          -> PlateHoles.RectHoleByCS (2x2) + PlateHoles.CircularHoleByCS (6 on R60) on a second plate
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh3_result.txt"
GH = ASLL_TMP + "/canvas_feat.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Number, Param_Integer, Param_Plane
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Number, GH_Integer, GH_Plane
    from System.Drawing import PointF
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
        lines.append("lookup %s/%s -> %s" % (category, name, [str(h.Guid) for h in hits]))
        if len(hits) != 1: raise Exception("expected exactly one %s/%s, found %d" % (category, name, len(hits)))
        return str(hits[0].Guid)
    def emit(guid, x, y):
        o = Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(guid))
        if o is None: raise Exception("component not found: " + guid)
        return place(o, x, y)
    CONSTRUCT_POINT = "3581f42a-9592-4549-bd6b-1c0fc39d067b"
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(2000); sl.Slider.Maximum = System.Decimal(6000)
    sl.Slider.DecimalPlaces = 0; sl.SetSliderValue(System.Decimal(3000)); sl.NickName = "Length"
    place(sl, 40, 120)

    # ---- row 1: beam 0..L along X at y=0, cut 300 off the start, oblique cut 300 before the end
    cpt = emit(CONSTRUCT_POINT, 260, 120); cpt.Params.Input[0].AddSource(sl)
    ps = par(Param_Point, "start", [GH_Point(Rhino.Geometry.Point3d(0, 0, 0))], 260, 40)
    sec = par(Param_String, "section", [GH_String(SEC)], 260, 220)
    beam = place(G.StraightBeamByPointsComponent(), 520, 120)
    beam.Params.Input[0].AddSource(ps); beam.Params.Input[1].AddSource(cpt.Params.Output[0]); beam.Params.Input[2].AddSource(sec)
    # start cut plane: fixed (x=300, normal -X)
    p_start = par(Param_Plane, "cutStart", [GH_Plane(Rhino.Geometry.Plane(Rhino.Geometry.Point3d(300, 0, 0), Rhino.Geometry.Vector3d(-1, 0, 0)))], 620, 300)
    cut1 = place(G.BeamPlaneCutComponent(), 820, 120)
    cut1.Params.Input[0].AddSource(beam.Params.Output[0]); cut1.Params.Input[1].AddSource(p_start)
    # end cut plane: origin at (L-300, 0, 0), normal (cos30, sin30, 0) -> follows the slider
    sub = emit(find_guid("Subtraction", "Maths"), 620, 380)   # Subtraction A-B
    sub.Params.Input[0].AddSource(sl); sub.Params.Input[1].AddSource(par(Param_Number, "300", [GH_Number(300)], 460, 420))
    cpt2 = emit(CONSTRUCT_POINT, 760, 380); cpt2.Params.Input[0].AddSource(sub.Params.Output[0])
    pln = emit(find_guid("Plane Normal", "Vector"), 900, 380)   # Plane Normal (origin, Z)
    pln.Params.Input[0].AddSource(cpt2.Params.Output[0])
    import math
    from Grasshopper.Kernel.Parameters import Param_Vector
    from Grasshopper.Kernel.Types import GH_Vector
    nrm = par(Param_Vector, "n30", [GH_Vector(Rhino.Geometry.Vector3d(math.cos(math.pi / 6), math.sin(math.pi / 6), 0))], 760, 460)
    pln.Params.Input[1].AddSource(nrm)
    cut2 = place(G.BeamPlaneCutComponent(), 1080, 380)
    cut2.Params.Input[0].AddSource(beam.Params.Output[0]); cut2.Params.Input[1].AddSource(pln.Params.Output[0])

    # ---- row 2: plate width = slider/10 (200..600) x 300, at y=2000; rect holes 2x2 centred at (w/2, 2150)
    div = emit(find_guid("Division", "Maths"), 260, 640)    # Division A/B
    div.Params.Input[0].AddSource(sl); div.Params.Input[1].AddSource(par(Param_Number, "10", [GH_Number(10)], 120, 680))
    rect = emit(find_guid("Rectangle", "Curve"), 420, 640)  # Rectangle (plane, X size, Y size, radius) - corner at plane origin
    rect.Params.Input[0].AddSource(par(Param_Plane, "plateCorner", [GH_Plane(Rhino.Geometry.Plane(Rhino.Geometry.Point3d(0, 2000, 0), Rhino.Geometry.Vector3d(0, 0, 1)))], 260, 560))
    rect.Params.Input[1].AddSource(div.Params.Output[0])
    rect.Params.Input[2].AddSource(par(Param_Number, "300", [GH_Number(300)], 260, 720))
    plate = place(G.PlateByPolygonComponent(), 620, 640)
    plate.Params.Input[0].AddSource(rect.Params.Output[0]); plate.Params.Input[1].AddSource(par(Param_Number, "thick", [GH_Number(12)], 460, 760))
    half = emit(find_guid("Division", "Maths"), 420, 860)
    half.Params.Input[0].AddSource(div.Params.Output[0]); half.Params.Input[1].AddSource(par(Param_Number, "2", [GH_Number(2)], 260, 900))
    hpt = emit(CONSTRUCT_POINT, 560, 860); hpt.Params.Input[0].AddSource(half.Params.Output[0]); hpt.Params.Input[1].AddSource(par(Param_Number, "2150", [GH_Number(2150)], 420, 940))
    hpl = emit(find_guid("Plane Normal", "Vector"), 700, 860); hpl.Params.Input[0].AddSource(hpt.Params.Output[0])
    holes = place(G.PlateHolesRectComponent(), 880, 640)
    holes.Params.Input[0].AddSource(plate.Params.Output[0]); holes.Params.Input[1].AddSource(hpl.Params.Output[0])
    holes.Params.Input[2].AddSource(par(Param_Integer, "nx", [GH_Integer(2)], 760, 980))
    holes.Params.Input[3].AddSource(par(Param_Integer, "ny", [GH_Integer(2)], 760, 1020))
    holes.Params.Input[4].AddSource(par(Param_Number, "dx", [GH_Number(100)], 760, 1060))
    holes.Params.Input[5].AddSource(par(Param_Number, "dy", [GH_Number(150)], 760, 1100))
    holes.Params.Input[6].AddSource(par(Param_Number, "dia", [GH_Number(22)], 760, 1140))
    chol = place(G.PlateHolesCircleComponent(), 1080, 640)
    chol.Params.Input[0].AddSource(plate.Params.Output[0]); chol.Params.Input[1].AddSource(hpl.Params.Output[0])
    chol.Params.Input[2].AddSource(par(Param_Integer, "n", [GH_Integer(6)], 940, 1180))
    chol.Params.Input[3].AddSource(par(Param_Number, "R", [GH_Number(50)], 940, 1220))
    chol.Params.Input[4].AddSource(par(Param_Number, "d", [GH_Number(14)], 940, 1260))

    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount))
    for o in doc.Objects:
        if hasattr(o, "Params") and o.Params is not None and o.Params.Input.Count > 0:
            lines.append("%s inputs=%d" % (o.Name, o.Params.Input.Count))
    lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

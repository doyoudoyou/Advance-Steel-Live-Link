#! python 3
# Phase 4.8 canvas: one "angle" slider (60..120 deg) drives
#   row 1: beam S along X 0..3000; BeamShorten.AtUCS at x = 2600 (end empty = nearer end)
#   row 2: main beam M along Y at x=6000; beam B from (3000,0) to M; BeamCut.AtObject(M, B)
#   row 3: L corner A1 (0,6000)->(3000,6000), A2 from (3000,6000) at "angle" -> BeamCut.Mitre(A1, A2)
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_fitting.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, math, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_fitting.gh")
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
    from Grasshopper.Kernel.Special import GH_NumberSlider, GH_Panel
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Plane, Param_Number
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Plane, GH_Number
    from Rhino.Geometry import Point3d, Plane, Vector3d
    from System.Drawing import PointF, RectangleF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    def panel(src, x, y, nick, w=160, h=40):
        pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = nick; pn.Attributes.Pivot = PointF(x, y)
        pn.Attributes.Bounds = RectangleF(x, y, w, h); doc.AddObject(pn, False); pn.AddSource(src); return pn
    def emit(name, cat, x, y):
        hits = [px for px in Grasshopper.Instances.ComponentServer.ObjectProxies if px.Desc.Name == name and px.Desc.Category == cat and not px.Obsolete]
        if len(hits) != 1: raise Exception("expected one %s/%s, found %d" % (cat, name, len(hits)))
        return place(Grasshopper.Instances.ComponentServer.EmitObject(hits[0].Guid), x, y)
    P = lambda x, y, z=0: GH_Point(Point3d(x, y, z))
    sec = par(Param_String, "section", [GH_String(SEC)], 40, 20)

    # beams: S, M, B, A1 fixed; A2 end from the slider
    starts = par(Param_Point, "starts", [P(0, 0), P(6000, -1500), P(3000, 0), P(0, 6000)], 40, 100)
    ends = par(Param_Point, "ends", [P(3000, 0), P(6000, 1500), P(6000, 0), P(3000, 6000)], 40, 160)
    beams = place(G.StraightBeamByPointsComponent(), 300, 120)
    beams.Params.Input[0].AddSource(starts); beams.Params.Input[1].AddSource(ends); beams.Params.Input[2].AddSource(sec)
    def item(i, y):
        li = emit("List Item", "Sets", 520, y); li.Params.Input[0].AddSource(beams.Params.Output[0])
        li.Params.Input[1].AddSource(par(Param_Number, "i%d" % i, [GH_Number(i)], 420, y + 20)); return li.Params.Output[0]
    hS, hM, hB, hA1 = item(0, 60), item(1, 140), item(2, 220), item(3, 300)

    # row 1: Shorten at UCS
    su = place(G.BeamShortenAtUcsComponent(), 760, 60)
    su.Params.Input[0].AddSource(hS)
    su.Params.Input[1].AddSource(par(Param_Plane, "ucs x=2600", [GH_Plane(Plane(Point3d(2600, 0, 0), Vector3d(1, 0, 0)))], 620, 40))
    panel(su.Params.Output[1], 960, 60, "UCS status")

    # row 2: Cut at object
    ca = place(G.BeamCutAtObjectComponent(), 760, 180)
    ca.Params.Input[0].AddSource(hM); ca.Params.Input[1].AddSource(hB)
    panel(ca.Params.Output[1], 960, 180, "CutObj status")

    # row 3: Mitre with slider-driven second beam
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(60); sl.Slider.Maximum = System.Decimal(120); sl.Slider.DecimalPlaces = 0
    sl.SetSliderValue(System.Decimal(90)); sl.NickName = "angle"; place(sl, 40, 420)
    # A2 end = (3000 + 3000 cos a, 6000 + 3000 sin a)
    rad = emit("Radians", "Maths", 260, 420); rad.Params.Input[0].AddSource(sl)
    cos = emit("Cosine", "Maths", 380, 400); cos.Params.Input[0].AddSource(rad.Params.Output[0])
    sin = emit("Sine", "Maths", 380, 460); sin.Params.Input[0].AddSource(rad.Params.Output[0])
    k = par(Param_Number, "3000", [GH_Number(3000)], 380, 520)
    mx = emit("Multiplication", "Maths", 500, 400); mx.Params.Input[0].AddSource(cos.Params.Output[0]); mx.Params.Input[1].AddSource(k)
    my = emit("Multiplication", "Maths", 500, 460); my.Params.Input[0].AddSource(sin.Params.Output[0]); my.Params.Input[1].AddSource(k)
    vec = emit("Vector XYZ", "Vector", 620, 430); vec.Params.Input[0].AddSource(mx.Params.Output[0]); vec.Params.Input[1].AddSource(my.Params.Output[0])
    corner = par(Param_Point, "corner", [P(3000, 6000)], 620, 520)
    mv = emit("Move", "Transform", 740, 460); mv.Params.Input[0].AddSource(corner); mv.Params.Input[1].AddSource(vec.Params.Output[0])
    a2 = place(G.StraightBeamByPointsComponent(), 900, 440)
    sec2 = par(Param_String, "section A2 (UB305)", [GH_String("Universal Beam BS EN10210-2 1990#@§@#UB305X165X40")], 740, 540)
    a2.Params.Input[0].AddSource(corner); a2.Params.Input[1].AddSource(mv.Params.Output[0]); a2.Params.Input[2].AddSource(sec2)
    mi = place(G.BeamMitreComponent(), 1100, 340)
    mi.Params.Input[0].AddSource(hA1); mi.Params.Input[1].AddSource(a2.Params.Output[0])
    panel(mi.Params.Output[1], 1300, 340, "Mitre status")
    # Phase 4.8c Mitre options: gap slider, bisectingLine / createWeld toggles
    from Grasshopper.Kernel.Special import GH_BooleanToggle
    names = [q.Name for q in mi.Params.Input]
    gs = GH_NumberSlider(); gs.CreateAttributes(); gs.Slider.Minimum = System.Decimal(0); gs.Slider.Maximum = System.Decimal(30); gs.Slider.DecimalPlaces = 0
    gs.SetSliderValue(System.Decimal(0)); gs.NickName = "mitre gap"; place(gs, 860, 560)
    mi.Params.Input[names.index("gap")].AddSource(gs)
    for j, nm in enumerate(("bisectingLine", "createWeld")):
        tg = GH_BooleanToggle(); tg.CreateAttributes(); tg.Value = (nm == "bisectingLine"); tg.NickName = nm; place(tg, 860, 600 + 40 * j)
        mi.Params.Input[names.index(nm)].AddSource(tg)

    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_fit.txt"), "w").write("\n".join(lines))

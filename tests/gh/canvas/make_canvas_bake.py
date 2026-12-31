#! python 3
# BakeToAS: the cut-at-object frame (3 columns, 3 beams, Cut at object), columns + beams merged into one BakeToAS with a button.
# Based on make_canvas_cutlist.py: 3 columns (vertical, at x = 0 / 6000 / 12000) as cutAgainst,
# 3 beams as beamToCut: two spanning between columns (stopping 300 short of each), one starting at the middle column.
# Slider "span" moves the third column, so the second beam's far end follows.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_bake.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_bake.gh")
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String
    from Grasshopper.Kernel.Types import GH_Point, GH_String
    from Rhino.Geometry import Point3d
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def pts(nick, pl, x, y):
        q = Param_Point(); q.NickName = nick
        for p in pl: q.PersistentData.Append(GH_Point(Point3d(*p)))
        return place(q, x, y)
    sec = Param_String(); sec.NickName = "section"; sec.PersistentData.Append(GH_String(SEC)); place(sec, 20, 260)
    span = GH_NumberSlider(); span.CreateAttributes(); span.Slider.Minimum = System.Decimal(9000); span.Slider.Maximum = System.Decimal(15000)
    span.Slider.DecimalPlaces = 0; span.SetSliderValue(System.Decimal(12000)); span.NickName = "span"; place(span, 20, 60)
    # columns: x = 0, 6000, span ; z 0..3000 at y 0
    from Grasshopper.Kernel.Parameters import Param_Number
    from Grasshopper.Kernel.Types import GH_Number
    def num(nick, v, x, y):
        q = Param_Number(); q.NickName = nick; q.PersistentData.Append(GH_Number(v)); return place(q, x, y)
    def cpt(xsrc, z, X, Y):
        c = emit("Construct Point", "Vector", X, Y); c.Params.Input[0].AddSource(xsrc); c.Params.Input[2].AddSource(num(str(z), z, X - 80, Y + 40)); return c
    c3b = cpt(span, 0, 260, 20); c3t = cpt(span, 3000, 260, 110)
    colS = emit("Merge", "Sets", 420, 20); colE = emit("Merge", "Sets", 420, 110)
    for m in (colS, colE):
        while m.Params.Input.Count < 3: m.Params.RegisterInputParam(m.CreateParameter(Grasshopper.Kernel.GH_ParameterSide.Input, m.Params.Input.Count))
        m.Params.OnParametersChanged()
    colS.Params.Input[0].AddSource(pts("col bases 0, 6000", [(0, 0, 0), (6000, 0, 0)], 300, -60)); colS.Params.Input[1].AddSource(c3b.Params.Output[0])
    colE.Params.Input[0].AddSource(pts("col tops 0, 6000", [(0, 0, 3000), (6000, 0, 3000)], 300, 190)); colE.Params.Input[1].AddSource(c3t.Params.Output[0])
    cols = place(G.StraightBeamByPointsComponent(), 560, 40); cols.NickName = "columns"
    cols.Params.Input[0].AddSource(colS.Params.Output[0]); cols.Params.Input[1].AddSource(colE.Params.Output[0]); cols.Params.Input[2].AddSource(sec)
    # beams at z 3000: B0 300..5700, B1 6300..span-300, B2 6000..(6000 + 2500) along y (start on the middle column)
    sub = emit("Subtraction", "Maths", 260, 300); sub.Params.Input[0].AddSource(span); sub.Params.Input[1].AddSource(num("300", 300, 180, 340))
    b1e = cpt(sub.Params.Output[0], 3000, 400, 300)
    bS = pts("beam starts", [(300, 0, 3000), (6300, 0, 3000), (6000, 0, 2700)], 400, 220)
    bE = emit("Merge", "Sets", 560, 300)
    while bE.Params.Input.Count < 3: bE.Params.RegisterInputParam(bE.CreateParameter(Grasshopper.Kernel.GH_ParameterSide.Input, bE.Params.Input.Count))
    bE.Params.OnParametersChanged()
    bE.Params.Input[0].AddSource(pts("B0 end", [(5700, 0, 3000)], 420, 380)); bE.Params.Input[1].AddSource(b1e.Params.Output[0]); bE.Params.Input[2].AddSource(pts("B2 end", [(6000, 2500, 2700)], 420, 440))
    beams = place(G.StraightBeamByPointsComponent(), 720, 240); beams.NickName = "beams"
    beams.Params.Input[0].AddSource(bS); beams.Params.Input[1].AddSource(bE.Params.Output[0]); beams.Params.Input[2].AddSource(sec)
    cut = place(G.BeamCutAtObjectComponent(), 900, 140)
    cut.Params.Input[0].AddSource(cols.Params.Output[0]); cut.Params.Input[1].AddSource(beams.Params.Output[0])
    mg = emit("Merge", "Sets", 1080, 120)
    while mg.Params.Input.Count < 3: mg.Params.RegisterInputParam(mg.CreateParameter(Grasshopper.Kernel.GH_ParameterSide.Input, mg.Params.Input.Count))
    mg.Params.OnParametersChanged()
    mg.Params.Input[0].AddSource(cols.Params.Output[0]); mg.Params.Input[1].AddSource(beams.Params.Output[0])
    btn = place(Grasshopper.Kernel.Special.GH_ButtonObject(), 1080, 260); btn.NickName = "bake"
    bk = place(G.BakeToAsComponent(), 1240, 160)
    bk.Params.Input[0].AddSource(mg.Params.Output[0]); bk.Params.Input[1].AddSource(btn)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_bake.txt"), "w").write("\n".join(lines))

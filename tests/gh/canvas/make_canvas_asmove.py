#! python 3
# AS.Move demo: a beam + a plate (Live Link components). AS.Move #1: the beam x 3 vectors -> 3 moved beams.
# AS.Move #2: beam + plate x Unit Y(slider) -> moved together, drag the slider. Writes Documents\ASLL_asmove.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents"); GH = os.path.join(DOCS, "ASLL_asmove.gh")
lines = []
try:
    import Rhino
    from Rhino.Geometry import Point3d, Polyline, Vector3d
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Curve, Param_Vector, Param_Number
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Curve, GH_Vector, GH_Number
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
    ix = lambda c, n: [i for i in range(c.Params.Input.Count) if c.Params.Input[i].Name == n][0]
    s = par(Param_Point, "start", [GH_Point(Point3d(0, 0, 0))], 40, 60)
    e = par(Param_Point, "end", [GH_Point(Point3d(6000, 0, 0))], 40, 110)
    sec = par(Param_String, "section", [GH_String(SEC)], 40, 160)
    sb = place(G.StraightBeamByPointsComponent(), 260, 100)
    sb.Params.Input[ix(sb, "startPoint")].AddSource(s); sb.Params.Input[ix(sb, "endPoint")].AddSource(e); sb.Params.Input[ix(sb, "section")].AddSource(sec)
    pg = par(Param_Curve, "polygon", [GH_Curve(Polyline([Point3d(0, -150, 300), Point3d(600, -150, 300), Point3d(600, 150, 300), Point3d(0, 150, 300), Point3d(0, -150, 300)]).ToPolylineCurve())], 40, 250)
    th = par(Param_Number, "t", [GH_Number(12)], 40, 300)
    pp = place(G.PlateByPolygonComponent(), 260, 260)
    pp.Params.Input[ix(pp, "polygon")].AddSource(pg); pp.Params.Input[ix(pp, "thickness")].AddSource(th)
    # Move 1: beam x 3 vectors
    vs = par(Param_Vector, "motion", [GH_Vector(Vector3d(0, y, 0)) for y in (3000, 6000, 9000)], 440, 40)
    m1 = place(G.AsMoveComponent(), 620, 60)
    m1.Params.Input[0].AddSource(sb.Params.Output[0]); m1.Params.Input[1].AddSource(vs)
    # Move 2: beam + plate x Unit Y(slider)
    sl = GH_NumberSlider(); sl.CreateAttributes(); sl.Slider.Minimum = System.Decimal(-12000); sl.Slider.Maximum = System.Decimal(-2000); sl.Slider.DecimalPlaces = 0
    sl.SetSliderValue(System.Decimal(-4000)); sl.NickName = "Y"; sl.Attributes.Pivot = PointF(380, 330); doc.AddObject(sl, False)
    uy = Grasshopper.Instances.ComponentServer.EmitObject(Grasshopper.Instances.ComponentServer.FindObjectByName("Unit Y", True, True).Guid)
    place(uy, 560, 330); uy.Params.Input[0].AddSource(sl)
    m2 = place(G.AsMoveComponent(), 720, 260)
    m2.Params.Input[0].AddSource(sb.Params.Output[0]); m2.Params.Input[0].AddSource(pp.Params.Output[0]); m2.Params.Input[1].AddSource(uy.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_asmove.txt"), "w").write("\n".join(lines))

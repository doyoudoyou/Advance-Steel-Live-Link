#! python 3
# AS.Rotate demo: a beam + a plate. AS.Rotate #1: beam x 3 angles (Degrees: 45/90/135) about World XY -> fan of 3 beams.
# AS.Rotate #2: beam + plate, angle slider (degrees) about a plane at (6000,0,0). Writes Documents\ASLL_asrotate.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents"); GH = os.path.join(DOCS, "ASLL_asrotate.gh")
lines = []
try:
    import Rhino
    from Rhino.Geometry import Point3d, Polyline, Plane, Vector3d
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Curve, Param_Number, Param_Plane
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Curve, GH_Number, GH_Plane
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
    pg = par(Param_Curve, "polygon", [GH_Curve(Polyline([Point3d(5400, -150, 300), Point3d(6000, -150, 300), Point3d(6000, 150, 300), Point3d(5400, 150, 300), Point3d(5400, -150, 300)]).ToPolylineCurve())], 40, 250)
    th = par(Param_Number, "t", [GH_Number(12)], 40, 300)
    pp = place(G.PlateByPolygonComponent(), 260, 260)
    pp.Params.Input[ix(pp, "polygon")].AddSource(pg); pp.Params.Input[ix(pp, "thickness")].AddSource(th)
    # Rotate 1: beam x 3 angles (degrees)
    an = par(Param_Number, "angles", [GH_Number(a) for a in (45, 90, 135)], 440, 40)
    r1 = place(G.AsRotateComponent(), 620, 60)
    r1.Params.Input[1].UseDegrees = True
    r1.Params.Input[0].AddSource(sb.Params.Output[0]); r1.Params.Input[1].AddSource(an)
    # Rotate 2: beam + plate, slider in degrees, about (6000,0,0)
    sl = GH_NumberSlider(); sl.CreateAttributes(); sl.Slider.Minimum = System.Decimal(-180); sl.Slider.Maximum = System.Decimal(180); sl.Slider.DecimalPlaces = 0
    sl.SetSliderValue(System.Decimal(-60)); sl.NickName = "deg"; sl.Attributes.Pivot = PointF(380, 330); doc.AddObject(sl, False)
    pl = par(Param_Plane, "plane", [GH_Plane(Plane(Point3d(6000, 0, 0), Vector3d.ZAxis))], 440, 380)
    r2 = place(G.AsRotateComponent(), 720, 300)
    r2.Params.Input[1].UseDegrees = True
    r2.Params.Input[0].AddSource(sb.Params.Output[0]); r2.Params.Input[0].AddSource(pp.Params.Output[0]); r2.Params.Input[1].AddSource(sl); r2.Params.Input[2].AddSource(pl)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_asrotate.txt"), "w").write("\n".join(lines))

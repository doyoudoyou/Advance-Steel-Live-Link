#! python 3
# Phase 4.10b canvas: one "angle" slider (0..315 deg, whole degrees) drives the angle input of every beam component:
# StraightBeam.ByStartPointEndPoint / ByLine / ByStartPointDirectionLength, BentBeam.ByStartPointEndPoint / ByArc,
# PolyBeam.ByPolyCurve and Beam.ByCurve (line, arc, polyline). Beams lie along X, rows 2000 apart in Y.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_angle.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_angle.gh")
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
    from Grasshopper.Kernel.Parameters import Param_String, Param_Point, Param_Line, Param_Arc, Param_Curve, Param_Vector, Param_Number
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Line, GH_Arc, GH_Curve, GH_Vector, GH_Number
    from Rhino.Geometry import Point3d, Line, Arc, Polyline, PolylineCurve, LineCurve, ArcCurve, Vector3d
    from System.Drawing import PointF, RectangleF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        q = cls(); q.NickName = nick
        for v in vals: q.PersistentData.Append(v)
        return place(q, x, y)
    sl = GH_NumberSlider(); sl.CreateAttributes()
    sl.Slider.Minimum = System.Decimal(0); sl.Slider.Maximum = System.Decimal(315); sl.Slider.DecimalPlaces = 0
    sl.SetSliderValue(System.Decimal(0)); sl.NickName = "angle"; place(sl, 20, 20)
    sec = par(Param_String, "section", [GH_String(SEC)], 20, 70)
    def arc(y): return Arc(Point3d(0, y, 0), Point3d(1500, y + 500, 0), Point3d(3000, y, 0))
    def poly(y): return PolylineCurve(Polyline([Point3d(0, y, 0), Point3d(1500, y, 0), Point3d(1500, y + 1500, 0)]))
    X, rows = 420, []
    def row(comp, y, ai, label):
        c = place(comp, X + 220, y); c.NickName = label; c.Params.Input[ai].AddSource(sl); rows.append(c); return c
    y = 20
    c = row(G.StraightBeamByPointsComponent(), y, 7, "SBeam y=0")
    c.Params.Input[0].AddSource(par(Param_Point, "s0", [GH_Point(Point3d(0, 0, 0))], X, y)); c.Params.Input[1].AddSource(par(Param_Point, "e0", [GH_Point(Point3d(3000, 0, 0))], X, y + 30)); c.Params.Input[2].AddSource(sec)
    y += 180
    c = row(G.StraightBeamByLineComponent(), y, 4, "ByLine y=2000")
    c.Params.Input[0].AddSource(par(Param_Line, "line", [GH_Line(Line(Point3d(0, 2000, 0), Point3d(3000, 2000, 0)))], X, y)); c.Params.Input[2].AddSource(sec)
    y += 150
    c = row(G.StraightBeamByStartPointDirectionLengthComponent(), y, 7, "ByDir y=4000")
    c.Params.Input[0].AddSource(par(Param_Point, "s", [GH_Point(Point3d(0, 4000, 0))], X, y)); c.Params.Input[1].AddSource(par(Param_Vector, "dir", [GH_Vector(Vector3d(1, 0, 0))], X, y + 30))
    c.Params.Input[3].AddSource(par(Param_Number, "len", [GH_Number(3000)], X, y + 60)); c.Params.Input[4].AddSource(sec)
    y += 200
    c = row(G.BentBeamComponent(), y, 6, "Bent y=6000")
    c.Params.Input[0].AddSource(par(Param_Point, "s", [GH_Point(Point3d(0, 6000, 0))], X, y)); c.Params.Input[1].AddSource(par(Param_Point, "m", [GH_Point(Point3d(1500, 6500, 0))], X, y + 30))
    c.Params.Input[2].AddSource(par(Param_Point, "e", [GH_Point(Point3d(3000, 6000, 0))], X, y + 60)); c.Params.Input[3].AddSource(sec)
    y += 200
    c = row(G.BentBeamByArcComponent(), y, 4, "BentArc y=8000")
    c.Params.Input[0].AddSource(par(Param_Arc, "arc", [GH_Arc(arc(8000))], X, y)); c.Params.Input[1].AddSource(sec)
    y += 150
    c = row(G.PolyBeamComponent(), y, 5, "Poly y=10000")
    c.Params.Input[0].AddSource(par(Param_Curve, "poly", [GH_Curve(poly(10000))], X, y)); c.Params.Input[1].AddSource(sec)
    y += 170
    c = row(G.BeamByCurveComponent(), y, 7, "ByCurve y=13000..")
    c.Params.Input[0].AddSource(par(Param_Curve, "line+arc+poly", [GH_Curve(LineCurve(Point3d(0, 13000, 0), Point3d(3000, 13000, 0))), GH_Curve(ArcCurve(arc(15000))), GH_Curve(poly(17000))], X, y))
    c.Params.Input[1].AddSource(sec)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_angle.txt"), "w").write("\n".join(lines))

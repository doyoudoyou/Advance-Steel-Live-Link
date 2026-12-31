#! python 3
# Beam layer demo: StraightBeam.ByStartPointEndPoint (3 beams, one layer each) + PolyBeam.ByPolyCurve (one layer).
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_beamlayer.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents"); GH = os.path.join(DOCS, "ASLL_beamlayer.gh")
lines = []
try:
    import Rhino
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Curve
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Curve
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
    s = par(Param_Point, "start", [GH_Point(Point3d(0, y, 0)) for y in (0, 2000, 4000)], 40, 60)
    e = par(Param_Point, "end", [GH_Point(Point3d(6000, y, 0)) for y in (0, 2000, 4000)], 40, 110)
    sec = par(Param_String, "section", [GH_String(SEC)], 40, 160)
    lay = par(Param_String, "layer", [GH_String("BEAM_A"), GH_String("BEAM_B"), GH_String("BEAM_C")], 40, 210)
    sb = place(G.StraightBeamByPointsComponent(), 320, 120)
    ix = lambda c, n: [i for i in range(c.Params.Input.Count) if c.Params.Input[i].Name == n][0]
    sb.Params.Input[ix(sb, "startPoint")].AddSource(s); sb.Params.Input[ix(sb, "endPoint")].AddSource(e)
    sb.Params.Input[ix(sb, "section")].AddSource(sec); sb.Params.Input[ix(sb, "layer")].AddSource(lay)
    pc = par(Param_Curve, "polyCurve", [GH_Curve(PolylineCurve(Polyline([Point3d(0, 7000, 0), Point3d(3000, 7000, 0), Point3d(6000, 8500, 0)])))], 40, 330)
    lay2 = par(Param_String, "layer", [GH_String("POLY_BEAMS")], 40, 380)
    pb = place(G.PolyBeamComponent(), 320, 340)
    pb.Params.Input[ix(pb, "polyCurve")].AddSource(pc); pb.Params.Input[ix(pb, "section")].AddSource(sec); pb.Params.Input[ix(pb, "layer")].AddSource(lay2)
    # 2026-12-07: Beam.RefAxis -> PolyBeam refAxis / mirror (tick Mirrored on the picker)
    pk = place(G.RefAxisPickerComponent(), 40, 470)
    pb.Params.Input[ix(pb, "refAxis")].AddSource(pk.Params.Output[0]); pb.Params.Input[ix(pb, "mirror")].AddSource(pk.Params.Output[1])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_beamlayer.txt"), "w").write("\n".join(lines))

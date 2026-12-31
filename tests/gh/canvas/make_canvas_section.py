#! python 3
# Phase 4.9/4.10 canvas: Section.List -> section, Beam.RefAxis picker -> refAxis of StraightBeam.ByStartPointEndPoint (one beam 0..3000 along X).
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_section.gh.
# The list fills itself when the canvas is opened with Advance Steel connected (right-click > Reload otherwise).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_section.gh")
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
    from Grasshopper.Kernel.Special import GH_Panel
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper.Kernel.Types import GH_Point
    from Rhino.Geometry import Point3d
    from System.Drawing import PointF, RectangleF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def pt(nick, p, x, y):
        q = Param_Point(); q.NickName = nick; q.PersistentData.Append(GH_Point(p)); return place(q, x, y)
    vl = place(G.SectionListParam(), 40, 140)
    b = place(G.StraightBeamByPointsComponent(), 360, 100)
    b.Params.Input[0].AddSource(pt("start", Point3d(0, 0, 0), 200, 40)); b.Params.Input[1].AddSource(pt("end", Point3d(3000, 0, 0), 200, 90))
    b.Params.Input[2].AddSource(vl)
    ra = place(G.RefAxisPickerComponent(), 200, 260)
    b.Params.Input[3].AddSource(ra.Params.Output[0]); b.Params.Input[7].AddSource(ra.Params.Output[2]); b.Params.Input[5].AddSource(ra.Params.Output[1])
    pn = GH_Panel(); pn.CreateAttributes(); pn.NickName = "section string"; pn.Attributes.Pivot = PointF(40, 220)
    pn.Attributes.Bounds = RectangleF(40, 220, 300, 40); doc.AddObject(pn, False); pn.AddSource(vl)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_sec.txt"), "w").write("\n".join(lines))

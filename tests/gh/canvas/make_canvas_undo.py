#! python 3
# Phase 3.5b canvas: three linked beams for Undo / Cut+Paste / Rhino exit.
#   D undo me (y 0), E cut and paste me (y 2000), F keep on Rhino exit (y 4000).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh18_result.txt"
GH = ASLL_TMP + "/canvas_undo.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_String, Param_Point
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from System.Drawing import PointF
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    sec = par(Param_String, "section", [GH_String(SEC)], 80, 300)
    for nick, y, row in (("D undo me", 0, 100), ("E cut and paste me", 2000, 300), ("F keep on Rhino exit", 4000, 500)):
        b = place(G.StraightBeamByPointsComponent(), 400, row); b.NickName = nick
        b.Params.Input[0].AddSource(par(Param_Point, "s%d" % y, [GH_Point(Point3d(0, y, 0))], 250, row - 20))
        b.Params.Input[1].AddSource(par(Param_Point, "e%d" % y, [GH_Point(Point3d(3000, y, 0))], 250, row))
        b.Params.Input[2].AddSource(sec)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

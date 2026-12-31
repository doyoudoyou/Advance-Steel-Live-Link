#! python 3
# Phase 3.5 canvas (delete vs close): A) SelectAdvanceSteelObjects -> Filter(StraightBeam) -> Property.SetObjectProperty
# (Material=S355JR, Note=ASLL delete test); B) StraightBeam.ByStartPointEndPoint (0,4000,0)->(3000,4000,0) to delete;
# C) StraightBeam.ByStartPointEndPoint (0,6000,0)->(3000,6000,0) that must survive closing the .gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh17_result.txt"
GH = ASLL_TMP + "/canvas_delete.gh"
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
    sel = place(G.SelectAdvanceSteelObjectsComponent(), 80, 100)
    flt = place(G.FilterSelectionByTypeComponent(), 300, 100)
    flt.Params.Input[0].AddSource(sel.Params.Output[0]); flt.Params.Input[1].AddSource(par(Param_String, "beams", [GH_String("StraightBeam")], 160, 140))
    s = place(G.PropertySetObjectPropertyComponent(), 550, 100); s.NickName = "A SetProps"
    s.Params.Input[0].AddSource(flt.Params.Output[0])
    s.Params.Input[1].AddSource(par(Param_String, "props", [GH_String("Material=S355JR"), GH_String("Note=ASLL delete test")], 400, 160))
    sec = par(Param_String, "section", [GH_String(SEC)], 160, 330)
    for nick, y, row in (("B delete me", 4000, 300), ("C keep on close", 6000, 450)):
        b = place(G.StraightBeamByPointsComponent(), 400, row); b.NickName = nick
        b.Params.Input[0].AddSource(par(Param_Point, "s%d" % y, [GH_Point(Point3d(0, y, 0))], 250, row - 20))
        b.Params.Input[1].AddSource(par(Param_Point, "e%d" % y, [GH_Point(Point3d(3000, y, 0))], 250, row))
        b.Params.Input[2].AddSource(sec)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

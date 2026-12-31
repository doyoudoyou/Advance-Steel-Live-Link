#! python 3
# Phase 3.4 canvas: SelectAdvanceSteelObjects -> FilterSelectionByType(StraightBeam)
#   -> Property.SetObjectProperty (Material=S355JR, Note=ASLL canvas, UserAttribute1=GH-UA1)
#   -> Property.GetObjectProperties (read back on the canvas).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, traceback
OUT = ASLL_TMP + "/make_gh16_result.txt"
GH = ASLL_TMP + "/canvas_props.gh"
LIB = ASLL_LIB
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_String
    from Grasshopper.Kernel.Types import GH_String
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(nick, vals, x, y):
        p = Param_String(); p.NickName = nick
        for v in vals: p.PersistentData.Append(GH_String(v))
        return place(p, x, y)
    sel = place(G.SelectAdvanceSteelObjectsComponent(), 80, 200)
    flt = place(G.FilterSelectionByTypeComponent(), 300, 200)
    flt.Params.Input[0].AddSource(sel.Params.Output[0]); flt.Params.Input[1].AddSource(par("beams", ["StraightBeam"], 160, 240))
    s = place(G.PropertySetObjectPropertyComponent(), 550, 200)
    s.Params.Input[0].AddSource(flt.Params.Output[0])
    s.Params.Input[1].AddSource(par("props", ["Material=S355JR", "Note=ASLL canvas", "UserAttribute1=GH-UA1"], 400, 260))
    g = place(G.PropertyGetObjectPropertiesComponent(), 800, 200)
    g.Params.Input[0].AddSource(s.Params.Output[0])
    pan = [p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Name == "Panel"][0].CreateInstance()
    place(pan, 1000, 200); pan.AddSource(g.Params.Output[7])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s objects=%d" % (ok, doc.ObjectCount)); lines.append("DONE")
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(OUT, "w", encoding="utf8").write("\n".join(lines))

#! python 3
# AS.UCS demo: AS.UCS -> Plate.ByRectanglarByCS (1000 x 600 x 12). Writes Documents\ASLL_asucs.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents"); GH = os.path.join(DOCS, "ASLL_asucs.gh")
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
    from Grasshopper.Kernel.Parameters import Param_Number
    from Grasshopper.Kernel.Types import GH_Number
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(nick, v, x, y):
        p = Param_Number(); p.NickName = nick; p.PersistentData.Append(GH_Number(v)); return place(p, x, y)
    uc = place(G.AsUcsComponent(), 80, 80)
    pl = place(G.PlateByRectangularByCSComponent(), 360, 100)
    ix = lambda c, n: [i for i in range(c.Params.Input.Count) if c.Params.Input[i].Name == n][0]
    pl.Params.Input[0].AddSource(uc.Params.Output[0])
    for n, v, y in (("length", 1000, 140), ("width", 600, 190), ("thickness", 12, 240)):
        pl.Params.Input[ix(pl, n)].AddSource(par(n, v, 200, y))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_asucs.txt"), "w").write("\n".join(lines))

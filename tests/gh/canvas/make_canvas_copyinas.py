#! python 3
# Copy-in-AS demo: one beam + a plane cut. In AS: COPY the beam, then disable the components -> the copy must stay.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_copyinas.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents"); GH = os.path.join(DOCS, "ASLL_copyinas.gh")
lines = []
try:
    import Rhino
    from Rhino.Geometry import Point3d, Plane, Vector3d
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Plane
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Plane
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
    pl = par(Param_Plane, "cut plane", [GH_Plane(Plane(Point3d(500, 0, 0), Vector3d(-1, 0, 0)))], 260, 200)
    cc = place(G.BeamPlaneCutComponent(), 480, 140)
    cc.Params.Input[0].AddSource(sb.Params.Output[0]); cc.Params.Input[1].AddSource(pl)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_copyinas.txt"), "w").write("\n".join(lines))

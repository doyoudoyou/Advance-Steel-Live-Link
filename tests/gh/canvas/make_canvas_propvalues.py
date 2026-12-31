#! python 3
# Property.ByValues + Material.List / Coating.List / ModelRole.List feeding one beam and one plate.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_propvalues.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_propvalues.gh")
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
    from Grasshopper.Kernel.Parameters import Param_Point, Param_String, Param_Curve, Param_Number
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Curve, GH_Number
    from Rhino.Geometry import Point3d, Polyline
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def txt(nick, v, x, y):
        q = Param_String(); q.NickName = nick; q.PersistentData.Append(GH_String(v)); return place(q, x, y)
    pv = place(G.PropertyByValuesComponent(), 420, 200)
    vals = {0: ("name", "MY BEAM"), 1: ("singlePartPrefix", "p"), 3: ("assemblyPrefix", "B"),
            8: ("lotPhase", "LOT 1"), 9: ("commodity", "C-01"), 10: ("freeRemark", "made in Grasshopper")}
    y = 20
    for i, (n, v) in sorted(vals.items()):
        pv.Params.Input[i].AddSource(txt(n, v, 120, y)); y += 34
    ml = place(G.MaterialListParam(), 60, 300); cl = place(G.CoatingListParam(), 60, 340); rl = place(G.ModelRoleListParam(), 60, 380)
    pv.Params.Input[5].AddSource(ml); pv.Params.Input[6].AddSource(cl); pv.Params.Input[7].AddSource(rl)
    s = Param_Point(); s.NickName = "start"; s.PersistentData.Append(GH_Point(Point3d(0, 0, 0))); place(s, 420, 20)
    e = Param_Point(); e.NickName = "end"; e.PersistentData.Append(GH_Point(Point3d(4000, 0, 0))); place(e, 420, 60)
    sec = txt("section", SEC, 420, 100)
    bm = place(G.StraightBeamByPointsComponent(), 700, 60)
    bm.Params.Input[0].AddSource(s); bm.Params.Input[1].AddSource(e); bm.Params.Input[2].AddSource(sec); bm.Params.Input[6].AddSource(pv.Params.Output[0])
    pc = Param_Curve(); pc.NickName = "plate outline"
    pc.PersistentData.Append(GH_Curve(Polyline([Point3d(0, 1000, 0), Point3d(600, 1000, 0), Point3d(600, 1400, 0), Point3d(0, 1400, 0), Point3d(0, 1000, 0)]).ToPolylineCurve()))
    place(pc, 420, 330)
    th = Param_Number(); th.NickName = "t"; th.PersistentData.Append(GH_Number(12)); place(th, 420, 370)
    pl = place(G.PlateByPolygonComponent(), 700, 330)
    pl.Params.Input[0].AddSource(pc); pl.Params.Input[1].AddSource(th); pl.Params.Input[2].AddSource(pv.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_propvalues.txt"), "w").write("\n".join(lines))

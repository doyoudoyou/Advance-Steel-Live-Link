#! python 3
# Existing (unlinked) 400x400 t20 plate at the origin with a baked 30x30 chamfer on corner 2 (400,400).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/mk_existing4_result.txt"
LIB = ASLL_LIB
log = []
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Integer, GH_Curve
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    sq = GH_Curve(PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(400, 0, 0), Point3d(400, 400, 0), Point3d(0, 400, 0), Point3d(0, 0, 0)])))
    p = add(G.PlateByPolygonComponent()); setp(p, [sq], [GH_Number(20)]); ph, e0 = solve(p)
    v = add(G.PlateVertexCutByChamferComponent()); setp(v, [GH_String(ph[0])], [GH_Number(30)], [GH_Number(30)], [GH_Integer(2)]); _, e1 = solve(v)
    v.BakeToAs(); p.BakeToAs()
    r = json.loads(str(cli.CallJson("platemod.read", json.dumps({"handles": ph}), 40000)))
    L("plate %s errs %s %s" % (ph, e0, e1)); L("read " + json.dumps(r)); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

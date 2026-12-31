#! python 3
# Existing (unlinked) UB254 beam (0,0,0)->(3000,0,0) with a baked 2x2 bolt group on the web at x 1500
# and a baked 2x1 shear stud pattern on the top flange at x 800.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/mk_existing3_result.txt"
LIB = ASLL_LIB
log = []
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Plane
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
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    b = add(G.StraightBeamByPointsComponent())
    setp(b, [GH_Point(Point3d(0, 0, 0))], [GH_Point(Point3d(3000, 0, 0))], S("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31")); bh, e0 = solve(b)
    bo = add(G.RectangularBoltPatternComponent())
    setp(bo, [GH_Plane(Plane(Point3d(1500, 0, 0), Vector3d.XAxis, Vector3d.ZAxis))], I(2), I(2), N(60), N(60), N(20), S(bh[0])); _, e1 = solve(bo)
    st = add(G.RectangularShearStudsPatternComponent())
    setp(st, [GH_Point(Point3d(800, 0, 125.7))], [GH_Plane(Plane.WorldXY)], S(bh[0]), N(100), N(19), I(2), I(1), N(100), N(100), I(2)); _, e2 = solve(st)
    bo.BakeToAs(); st.BakeToAs(); b.BakeToAs()
    con = json.loads(str(cli.CallJson("beammod.connectors", json.dumps({"handle": bh[0]}), 40000)))
    L("beam %s errs %s %s %s" % (bh, e0, e1, e2)); L("connectors " + json.dumps(con)); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

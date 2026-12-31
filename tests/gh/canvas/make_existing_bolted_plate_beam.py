#! python 3
# Existing (unlinked): plate 400x400 t20 at origin with baked 2x2 bolts (centre 300,200; x 270/330), beam (0,1000,0)->(3000,1000,0).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/mk_existing6_result.txt"
HJ = ASLL_TMP + "/mk6_handles.json"
LIB = ASLL_LIB
log = []
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Integer, GH_Curve, GH_Point, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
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
    bo = add(G.RectangularBoltPatternComponent())
    setp(bo, [GH_Plane(Plane(Point3d(300, 200, 0), Vector3d.XAxis, Vector3d.YAxis))], [GH_Integer(2)], [GH_Integer(2)], [GH_Number(60)], [GH_Number(60)], [GH_Number(20)], [GH_String(ph[0])]); _, e1 = solve(bo)
    b = add(G.StraightBeamByPointsComponent()); setp(b, [GH_Point(Point3d(0, 1000, 0))], [GH_Point(Point3d(3000, 1000, 0))], [GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31")]); bh, e2 = solve(b)
    bo.BakeToAs(); p.BakeToAs(); b.BakeToAs()
    json.dump({"plate": ph[0], "beam": bh[0]}, open(HJ, "w"))
    L("plate %s beam %s errs %s %s %s" % (ph, bh, e0, e1, e2))
    L("stats " + str(cli.CallJson("model.stats", "{}", 40000))); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

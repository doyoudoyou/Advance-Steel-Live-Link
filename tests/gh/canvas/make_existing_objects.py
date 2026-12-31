#! python 3
# Create "existing" (unlinked) objects in AS: a UB254 beam (0,0,0)->(3000,0,0) and a 400x400 t20 plate at x 0..400, y 2000..2400.
# Created by GH components, then baked (untagged); the components are discarded.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/mk_existing_result.txt"
LIB = ASLL_LIB
log = []
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point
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
        return [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
    b = add(G.StraightBeamByPointsComponent())
    setp(b, [GH_Point(Point3d(0, 0, 0))], [GH_Point(Point3d(3000, 0, 0))], [GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31")]); bh = solve(b)
    p = add(G.PlateByPolygonComponent())
    setp(p, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 2000, 0), Point3d(400, 2000, 0), Point3d(400, 2400, 0), Point3d(0, 2400, 0), Point3d(0, 2000, 0)])))], [GH_Number(20)]); ph = solve(p)
    nb = b.BakeToAs(); npl = p.BakeToAs()
    st = json.loads(str(cli.CallJson("model.stats", "{}", 40000)))
    L("beam %s plate %s baked %d %d stats %s" % (bh, ph, nb, npl, json.dumps(st)))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

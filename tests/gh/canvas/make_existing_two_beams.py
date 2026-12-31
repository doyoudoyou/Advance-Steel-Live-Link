#! python 3
# Two existing (unlinked) UB254 beams: A (0,0,0)->(3000,0,0), B (0,1000,0)->(3000,1000,0).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/mk_existing5_result.txt"
LIB = ASLL_LIB
log = []
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    b = G.StraightBeamByPointsComponent(); b.CreateAttributes(); d.AddObject(b, False)
    for i, v in enumerate([[GH_Point(Point3d(0, 0, 0)), GH_Point(Point3d(0, 1000, 0))], [GH_Point(Point3d(3000, 0, 0)), GH_Point(Point3d(3000, 1000, 0))], [GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31")]]):
        for x in v: b.Params.Input[i].SetPersistentData(x)
    b.ExpireSolution(False); b.CollectData(); b.ComputeData()
    bh = [str(x) for x in b.Params.Output[0].VolatileData.AllData(True)]
    b.BakeToAs()
    L("beams %s stats %s" % (bh, cli.CallJson("model.stats", "{}", 40000))); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

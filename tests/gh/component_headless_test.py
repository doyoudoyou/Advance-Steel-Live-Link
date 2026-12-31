#! python 3
# Headless component test: instantiate the ASLL component directly (no canvas), solve, read outputs.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, sys, json, System, traceback
out = ASLL_TMP + "/gh_test_result.txt"
log = []
def L(s):
    log.append(str(s))
    open(out, "w", encoding="utf8").write("\n".join(log))

try:
    L("start")
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    clr.AddReference(ASLL_LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll")
    clr.AddReference(ASLL_LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    import AsLiveLink.Contracts as C
    L("assemblies loaded; units=" + str(Rhino.RhinoDoc.ActiveDoc.ModelUnitSystem))

    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    doc = GH_Document()
    comp = G.StraightBeamByPointsComponent()
    comp.CreateAttributes()
    doc.AddObject(comp, False)
    doc.Enabled = True
    cid = comp.InstanceGuid.ToString("N")
    L("component id " + cid)

    def solve(starts, ends, sec):
        for i in range(3): comp.Params.Input[i].PersistentData.Clear(); comp.Params.Input[i].ClearData()
        comp.Params.Input[0].SetPersistentData(*starts)
        comp.Params.Input[1].SetPersistentData(*ends)
        comp.Params.Input[2].SetPersistentData(Grasshopper.Kernel.Types.GH_String(sec))
        comp.ExpireSolution(False)
        comp.CollectData()
        comp.ComputeData()
        L('   msg=' + str(comp.Message) + ' inCount=' + str([comp.Params.Input[i].VolatileData.DataCount for i in range(3)]))
        st = [str(x) for x in comp.Params.Output[1].VolatileData.AllData(True)]
        hd = [str(x) for x in comp.Params.Output[0].VolatileData.AllData(True)]
        errs = [m for m in comp.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        warns = [m for m in comp.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
        return st, hd, errs, warns

    def listing():
        req = C.ComponentRequest(); req.ComponentId = cid
        r = G.AsClient.Instance.Call[System.Object]("model.list", req, 40000)
        return str(r)

    # wait for AS ready
    import time
    for i in range(60):
        why = G.AsClient.Instance.CheckReady()
        if why is None: break
        L("waiting: " + str(why)); time.sleep(2)
    L("ready=" + str(why is None))

    s = [Point3d(0, 0, 0), Point3d(0, 1000, 0), Point3d(0, 2000, 0)]
    e = [Point3d(3000, 0, 0), Point3d(3000, 1000, 0), Point3d(3000, 2000, 0)]
    r = solve(s, e, SEC); L("T1 create  status=%s handles=%s errs=%s warns=%s" % r)
    L("T1 model.list " + listing())
    r = solve(s, e, SEC); L("T2 resolve  status=%s handles=%s errs=%s warns=%s" % r)
    e2 = [Point3d(3000, 0, 0), Point3d(4500, 1000, 0), Point3d(3000, 2000, 0)]
    r = solve(s, e2, SEC); L("T3 change1  status=%s handles=%s errs=%s warns=%s" % r)
    r = solve(s, e, "Nope#@\u00a7@#XYZ999"); L("T4 badsec  status=%s handles=%s errs=%s warns=%s" % r)
    L("T4 model.list (must still be 3) " + listing())
    r = solve(s[:2], e2[:2], SEC); L("T5 drop one status=%s handles=%s errs=%s warns=%s" % r)
    L("T5 model.list (must be 2) " + listing())
    r = solve(s, e[:2], SEC); L("T6 count mismatch status=%s handles=%s errs=%s warns=%s" % r)

    doc.RemoveObject(comp, False)
    L("T7 after RemoveObject model.list (must be empty) " + listing())

    # T8: closing/disposing the GH document must NOT delete the AS objects
    doc2 = GH_Document()
    comp2 = G.StraightBeamByPointsComponent(); comp2.CreateAttributes(); doc2.AddObject(comp2, False); doc2.Enabled = True
    cid = comp2.InstanceGuid.ToString("N")
    comp = comp2
    r = solve(s, e, SEC); L("T8 create in doc2 status=%s handles=%s errs=%s warns=%s" % r)
    doc2.Dispose()
    L("T8 after doc2.Dispose (ctx=%s) model.list (must still be 3) %s" % (doc2.Context, listing()))
    req = C.ComponentRequest(); req.ComponentId = cid
    G.AsClient.Instance.Call[C.SyncResult]("component.delete", req, 40000)
    L("T8 manual cleanup -> " + listing())
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

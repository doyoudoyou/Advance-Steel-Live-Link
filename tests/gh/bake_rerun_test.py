#! python 3
# Bake + double-click re-run behaviour, driven headless inside Rhino against a running AS2027 (ASLL_DEBUG=1).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_bake_result.txt"
LIB = ASLL_LIB
log = []
fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail))
    if not ok: fails[0] += 1

try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll")
    clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    import AsLiveLink.Contracts as C

    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    cli = G.AsClient.Instance
    def rpc(method, **kw):
        return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    def stats():   # model.stats also returns plates / objects counts (added after this test): compare beams + tagged only
        s = rpc("model.stats"); return {"beams": s.get("beams"), "tagged": s.get("tagged")}
    def comp_list(cid): return rpc("model.list", componentId=cid)

    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)

    doc = GH_Document(); doc.Enabled = True
    comp = G.StraightBeamByPointsComponent(); comp.CreateAttributes(); doc.AddObject(comp, False)
    cid = comp.InstanceGuid.ToString("N")
    s = [Point3d(0, 0, 0), Point3d(0, 1000, 0), Point3d(0, 2000, 0)]
    e = [Point3d(3000, 0, 0), Point3d(3000, 1000, 0), Point3d(3000, 2000, 0)]

    def solve():
        comp.ExpireSolution(False); comp.CollectData(); comp.ComputeData()
        st = [str(x) for x in comp.Params.Output[1].VolatileData.AllData(True)]
        hd = [str(x) for x in comp.Params.Output[0].VolatileData.AllData(True)]
        errs = [m for m in comp.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        return st, hd, errs
    for i in range(3): comp.Params.Input[i].PersistentData.Clear()
    comp.Params.Input[0].SetPersistentData(*s); comp.Params.Input[1].SetPersistentData(*e)
    comp.Params.Input[2].SetPersistentData(GH_String(SEC))

    base = stats()
    check("baseline model empty", base["beams"] == 0, base)

    # --- Bake ---
    st, hd, errs = solve()
    check("create 3", st == ["created"] * 3 and not errs, (st, errs))
    check("stats: 3 beams, 3 tagged", stats() == {"beams": 3, "tagged": 3}, stats())
    baked = comp.BakeToAs()
    check("BakeToAs returned 3", baked == 3, baked)
    check("after bake: 3 beams remain, 0 tagged", stats() == {"beams": 3, "tagged": 0}, stats())
    check("after bake: component owns nothing", len(comp_list(cid)) == 0)

    # same input again -> a NEW copy is created, baked ones untouched (Tekla behaviour)
    st, hd, errs = solve()
    check("re-solve after bake creates 3 new copies", st == ["created"] * 3, st)
    check("now 6 beams, 3 tagged", stats() == {"beams": 6, "tagged": 3}, stats())

    # removing the component deletes only the live (tagged) copies, not the baked ones
    doc.RemoveObject(comp, False)
    check("remove component: baked 3 survive, tagged gone", stats() == {"beams": 3, "tagged": 0}, stats())

    # --- double-click re-run recreates objects deleted in AS ---
    doc2 = GH_Document(); doc2.Enabled = True
    comp2 = G.StraightBeamByPointsComponent(); comp2.CreateAttributes(); doc2.AddObject(comp2, False)
    cid2 = comp2.InstanceGuid.ToString("N")
    for i in range(3): comp2.Params.Input[i].PersistentData.Clear()
    comp2.Params.Input[0].SetPersistentData(*s); comp2.Params.Input[1].SetPersistentData(*e)
    comp2.Params.Input[2].SetPersistentData(GH_String(SEC))
    def solve2():
        comp2.ExpireSolution(False); comp2.CollectData(); comp2.ComputeData()
        return ([str(x) for x in comp2.Params.Output[1].VolatileData.AllData(True)],
                [str(x) for x in comp2.Params.Output[0].VolatileData.AllData(True)])
    st, hd = solve2()
    check("comp2 create 3", st == ["created"] * 3, st)
    victim = hd[1]
    er = rpc("debug.erase", handle=victim)
    check("simulate user deleting beam #1 in AS", er["erased"] == 1, er)
    check("AS now has 2 live beams from comp2", len(comp_list(cid2)) == 2, comp_list(cid2))
    st, hd = solve2()   # what a double-click does: ExpireSolution(true) with unchanged inputs
    check("re-run restores only the missing beam", st == ["unchanged", "created", "unchanged"], st)
    check("comp2 owns 3 again", len(comp_list(cid2)) == 3)
    doc2.RemoveObject(comp2, False)

    # clean up the 3 baked beams from the first part (they are plain native objects now)
    L("note: 3 baked beams intentionally left in the disposable DWG")
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0]))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

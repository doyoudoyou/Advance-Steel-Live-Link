#! python 3
# Phase 4.7: Assembly.SetMainPart. B beam + P1 shop-welded to B + P3 standalone.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_setmain_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail))
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    B = rpc("beams.sync", ComponentId="sm_b", Items=[{"Index": 0, "Start": [0, 0, 0], "End": [3000, 0, 0], "Section": SEC}])["items"][0]["handle"]
    top = rpc("model.list", ComponentId="sm_b")[0]["bmax"][2]
    sq = lambda x0, z: [[x0, -100, z], [x0 + 300, -100, z], [x0 + 300, 100, z], [x0, 100, z]]
    p = rpc("plates.sync", ComponentId="sm_p", Items=[{"Index": 0, "Points": sq(500, top), "Thickness": 10}, {"Index": 1, "Points": sq(5000, 0), "Thickness": 10}])["items"]
    P1, P3 = p[0]["handle"], p[1]["handle"]
    w = rpc("welds.sync", ComponentId="sm_w", Items=[{"Index": 0, "Kind": "point", "Points": [[650, 0, top]], "ConnectTo": [B, P1], "Location": "inShop"}])["items"]
    check("setup: beam, 2 plates, shop weld", w[0]["status"] == "created", w)
    n = {B: "B", P1: "P1", P3: "P3"}
    def mains():
        r = rpc("assembly.deconstruct", handles=[B, P3], mode="shop")
        return [(n.get(a["mainPart"], a["mainPart"]), sorted(n.get(m, m) for m in a["members"])) for a in r["assemblies"]]

    d = GH_Document(); d.Enabled = True
    c = G.AssemblySetMainPartComponent(); c.CreateAttributes(); d.AddObject(c, False)
    def run(*hs):
        pr = c.Params.Input[0]; pr.PersistentData.Clear()
        for h in hs: pr.SetPersistentData(GH_String(h))
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        st = [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
        pv = [n.get(str(x), str(x)) for x in c.Params.Output[1].VolatileData.AllData(True)]
        return st, pv, [str(x) for x in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]

    check("T0 before: no main parts", mains() == [(None, ["B", "P1"]), (None, ["P3"])], mains())
    st, pv, e = run(B, P3)
    check("T1 set B and P3 -> set, set; no previous main", st == ["set", "set"] and pv == ["", ""] and e == [], (st, pv, e))
    check("T1 read back: B main of [B,P1], P3 main of [P3]", mains() == [("B", ["B", "P1"]), ("P3", ["P3"])], mains())
    st, pv, e = run(B)
    check("T2 again -> unchanged, previous B", st == ["unchanged"] and pv == ["B"], (st, pv))
    st, pv, e = run(P1)
    check("T3 set P1 -> set, previous B", st == ["set"] and pv == ["B"] and e == [], (st, pv, e))
    check("T3 read back: P1 main, B no longer main", mains()[0] == ("P1", ["B", "P1"]), mains())
    before = mains()
    st, pv, e = run(B, P1)
    check("T4 two parts of one assembly refused, nothing changed", any("same assembly" in x for x in e) and mains() == before, (e, mains()))
    st, pv, e = run(B, "FFFFFF")
    check("T5 unknown handle refused, B not set", any("not found" in x for x in e) and mains() == before, (e, mains()))
    st, pv, e = run(w[0]["handle"])
    check("T6 weld handle refused", any("not a beam or plate" in x for x in e), e)
    st, pv, e = run(B + "\n" + P3)
    check("T7 multi-line text split; B set, P3 unchanged", st == ["set", "unchanged"] and mains()[0][0] == "B", (st, mains()))
    stats = rpc("model.stats")
    d.RemoveObject(c, False); c.RemovedFromDocument(d)
    check("T8 deleting the component keeps the model and the main part", rpc("model.stats") == stats and mains()[0][0] == "B", (rpc("model.stats"), mains()))
    L("RESULT %d failures" % fails[0])
except Exception:
    L("EXCEPTION " + traceback.format_exc())
L("DONE")

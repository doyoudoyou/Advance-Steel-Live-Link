#! python 3
# Phase 4.5: Assembly.Deconstruct. Builds B (beam) + P1 (shop weld to B) + P2 (site bolt to P1) + P3 (site bolt to B)
# with Live Link components, then checks shop / connected modes, merging of inputs, refusals, read-only.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_asm_result.txt"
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
    b = rpc("beams.sync", ComponentId="asm_b", Items=[{"Index": 0, "Start": [0, 0, 0], "End": [3000, 0, 0], "Section": SEC}])
    B = b["items"][0]["handle"]
    top = rpc("model.list", ComponentId="asm_b")[0]["bmax"][2]
    sq = lambda x0, z: [[x0, -100, z], [x0 + 300, -100, z], [x0 + 300, 100, z], [x0, 100, z]]
    p = rpc("plates.sync", ComponentId="asm_p", Items=[{"Index": 0, "Points": sq(500, top), "Thickness": 10},
        {"Index": 1, "Points": sq(500, top + 10), "Thickness": 10}, {"Index": 2, "Points": sq(2000, top), "Thickness": 10}])
    P1, P2, P3 = [x["handle"] for x in p["items"]]
    w = rpc("welds.sync", ComponentId="asm_w", Items=[{"Index": 0, "Kind": "point", "Points": [[650, 0, top]], "ConnectTo": [B, P1], "Location": "inShop"}])
    bo = rpc("boltrects.sync", ComponentId="asm_bo", Items=[
        {"Index": 0, "Origin": [650, 0, top + 20], "XDir": [1, 0, 0], "YDir": [0, 1, 0], "Nx": 1, "Ny": 2, "Dx": 0, "Dy": 100, "Diameter": 20, "ConnectTo": [P2, P1], "Location": "onSite"},
        {"Index": 1, "Origin": [2150, 0, top + 10], "XDir": [1, 0, 0], "YDir": [0, 1, 0], "Nx": 1, "Ny": 2, "Dx": 0, "Dy": 100, "Diameter": 20, "ConnectTo": [P3, B], "Location": "onSite"}])
    st = [x["status"] for x in b["items"] + p["items"] + w["items"] + bo["items"]]
    check("setup: beam, 3 plates, shop weld, 2 site bolt groups", all(s == "created" for s in st), st)
    name = {B: "B", P1: "P1", P2: "P2", P3: "P3"}

    d = GH_Document(); d.Enabled = True
    a = G.AssemblyDeconstructComponent(); a.CreateAttributes(); d.AddObject(a, False)
    def run(handles, mode=None):
        pr = a.Params.Input[0]; pr.PersistentData.Clear()
        for h in handles: pr.SetPersistentData(GH_String(h))
        m = a.Params.Input[1]; m.PersistentData.Clear()
        if mode is not None: m.SetPersistentData(GH_String(mode))
        a.ExpireSolution(False); a.CollectData(); a.ComputeData()
        main = [str(x) for x in a.Params.Output[0].VolatileData.AllData(True)]
        num = [str(x) for x in a.Params.Output[1].VolatileData.AllData(True)]
        tree = a.Params.Output[2].VolatileData
        mem = [sorted(name.get(str(x), str(x)) for x in tree.get_Branch(i)) for i in range(tree.PathCount)]
        idx = [int(str(x)) for x in a.Params.Output[3].VolatileData.AllData(True)]
        err = [str(x) for x in a.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        return main, num, mem, idx, err

    before = rpc("model.stats")
    main, num, mem, idx, err = run([B])
    check("T1 shop (default) from B -> B + P1", mem == [["B", "P1"]] and err == [], (mem, err))
    check("T1 no main part set -> mainPart empty, number empty", main == [""] and num == [""], (main, num))
    main, num, mem, idx, err = run([P2, P3])
    check("T2 shop from P2, P3 -> two single-part assemblies", mem == [["P2"], ["P3"]] and idx == [0, 1], (mem, idx))
    main, num, mem, idx, err = run([B, P1, P2], "shop")
    check("T3 inputs in the same assembly merged", mem == [["B", "P1"], ["P2"]] and idx == [0, 0, 1], (mem, idx))
    main, num, mem, idx, err = run([P2], "connected")
    check("T4 connected from P2 -> all 4 parts", mem == [["B", "P1", "P2", "P3"]], mem)
    main, num, mem, idx, err = run([B, P3], "connected")
    check("T4b connected: B and P3 merged into one", len(mem) == 1 and idx == [0, 0], (mem, idx))
    main, num, mem, idx, err = run([B], "all")
    check("T5 bad mode refused", any("mode must be" in e for e in err), err)
    main, num, mem, idx, err = run(["FFFFFF"], "shop")
    check("T6 unknown handle refused", any("not found" in e for e in err), err)
    main, num, mem, idx, err = run([bo["items"][0]["handle"]], "shop")
    check("T7 bolt handle refused (not a part)", any("not a beam or plate" in e for e in err), err)
    main, num, mem, idx, err = run([B + "\n" + P2 + ", " + P3], "shop")
    check("T9 multi-line / comma text split into 3 handles", mem == [["B", "P1"], ["P2"], ["P3"]] and idx == [0, 1, 2] and err == [], (mem, idx, err))
    check("T8 read-only: model unchanged", rpc("model.stats") == before, (before, rpc("model.stats")))
    L("RESULT %d failures" % fails[0])
except Exception:
    L("EXCEPTION " + traceback.format_exc())
L("DONE")

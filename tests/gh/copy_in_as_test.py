#! python 3
# Copies made in AS of linked objects .
# AutoCAD COPY / MIRROR copy the Live Link tag; before the fix a copy looked like the component's own object and was
# deleted when the component was disabled. Now each tag records its own handle ("o"); copies are left alone.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_copyinas_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:700])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Plane
    from Rhino.Geometry import Point3d, Plane, Vector3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d)
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z)); S = lambda *a: [GH_String(x) for x in a]
    def tags(): return {x["handle"]: x for x in rpc("debug.xdata", handles=[])}
    def alive(hs): return {x["handle"] for x in rpc("debug.xdata", handles=list(hs))}
    # AutoCAD COPY / MIRROR as AS does them (deep clone of the display entities + transform; debug.clone)
    def cmd(h, d=None, mirrorY=None):
        before = set(tags()); kw = {"handles": [h]}
        if mirrorY is not None: kw["mirrorY"] = mirrorY
        else: kw["d"] = d
        made = rpc("debug.clone", **kw); L("INFO clone %s -> %s" % (h, made))
        return [x for x in tags() if x not in before]
    # GH: beam + plane cut on it; column pair + Cut at object joint
    bm = add(G.StraightBeamByPointsComponent()); setp(bm, 0, [P(0, 0, 0)]); setp(bm, 1, [P(3000, 0, 0)]); setp(bm, 2, S(SEC))
    cc = add(G.BeamPlaneCutComponent()); cc.Params.Input[0].AddSource(bm.Params.Output[0]); setp(cc, 1, [GH_Plane(Plane(Point3d(200, 0, 0), Vector3d(-1, 0, 0)))])
    d.NewSolution(False)
    B = outs(bm); T = tags()
    feat = [h for h, x in T.items() if x["owner"] == B[0]]
    L("INFO beam %s tag %s features %s" % (B, T.get(B[0], {}).get("tag"), [(h, T[h]["tag"]) for h in feat]))
    check("linked beam's tag records its own handle (o)", json.loads(T[B[0]]["tag"]).get("o") == B[0], T[B[0]]["tag"])
    check("linked plane cut's tag records its part (@beam handle)", len(feat) == 1 and json.loads(T[feat[0]]["tag"]).get("o") == "@" + B[0], [(h, T[h]["tag"]) for h in feat])
    vol0 = [x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"] if x["handle"] == B[0]][0]["volume"]
    # AutoCAD COPY of the beam (as the user does in AS)
    repr0 = T[B[0]]["repr"]
    new = cmd(B[0], d=[0, 4000, 0])
    T2 = tags(); cp = [h for h in new if T2[h]["type"] == "StraightBeam"]
    L("INFO after COPY new tagged %s" % [(h, T2[h]["type"], T2[h]["owner"], T2[h]["tag"]) for h in new])
    check("AutoCAD COPY made a beam that carries the component's tag (the cause)", len(cp) == 1 and json.loads(T2[cp[0]]["tag"])["c"] == json.loads(T2[B[0]]["tag"])["c"], [(h, T2[h]["tag"]) for h in new])
    C = cp[0] if cp else None
    cf = [h for h, x in T2.items() if x["owner"] == C]
    bt = {x["handle"]: x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"]}
    check("the copy is not reported as linked (linkedTo empty), the original is", C in bt and bt[C]["linkedTo"] is None and bt[B[0]]["linkedTo"] is not None, (bt.get(C), bt.get(B[0])))
    # MIRROR of the beam too
    newm = cmd(B[0], mirrorY=-2000)
    T3 = tags(); M = [h for h in newm if T3[h]["type"] == "StraightBeam"]
    L("INFO after MIRROR %s" % [(h, T3[h]["type"], T3[h]["tag"]) for h in newm])
    # re-solve: unchanged, copies untouched
    bm.ExpireSolution(False); cc.ExpireSolution(False); d.NewSolution(False)
    check("re-solve: beam and cut unchanged", outs(bm, 1) == ["unchanged"] and outs(cc, 1) == ["unchanged"], (outs(bm, 1), outs(cc, 1)))
    check("re-solve: the copies stay (beam + its copied cut)", C in alive([C] + M) and all(m in alive(M) for m in M) and len([h for h, x in tags().items() if x["owner"] == C]) == len(cf), (alive([C] + M), cf))
    # disable both components: only their own objects go
    cc.Locked = True; d.NewSolution(False)
    bv = {x["handle"]: x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"]}
    check("disable the cut: the original beam loses its cut, the copy keeps it", abs(bv[C]["volume"] - vol0) < 1 and bv[B[0]]["volume"] > vol0 + 1, (vol0, bv[C]["volume"], bv[B[0]]["volume"]))
    bm.Locked = True; d.NewSolution(False)
    bv = {x["handle"]: x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"]}
    L("INFO after disable: removed %s, beams %s" % (bm.RemovedOnDisable, sorted(bv)))
    check("disable the beam component: original removed, the COPY and the MIRROR copy stay", B[0] not in bv and C in bv and all(m in bv for m in M) and bm.RemovedOnDisable == 1, (bm.RemovedOnDisable, sorted(bv)))
    check("the copies left behind carry no stale tag", all(not tags().get(h) for h in [C] + M), [tags().get(h) for h in [C] + M])
    # enable again: a fresh linked beam, copies still alone
    bm.Locked = False; cc.Locked = False; d.NewSolution(False)
    B2 = outs(bm); bv = {x["handle"]: x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"]}
    check("enable again: one new linked beam + cut; copies untouched", outs(bm, 1) == ["created"] and B2[0] in bv and C in bv and abs(bv[B2[0]]["volume"] - vol0) < 1, (outs(bm, 1), outs(cc, 1), B2))
    # delete the component: same rule
    newc = cmd(B2[0], d=[0, 8000, 0])
    C2 = [h for h in newc if tags().get(h, {}).get("type") == "StraightBeam"]
    for c in (cc, bm): d.RemoveObject(c, False); c.RemovedFromDocument(d)
    bv = {x["handle"]: x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"]}
    check("delete the components: their beam goes, a copy made in AS stays", B2[0] not in bv and len(C2) == 1 and C2[0] in bv, (C2, sorted(bv)))
    # legacy tags (before this version: no "o") -> an AS copy is an identical duplicate: released, not deleted
    bm3 = add(G.StraightBeamByPointsComponent()); setp(bm3, 0, [P(0, 20000, 0)]); setp(bm3, 1, [P(3000, 20000, 0)]); setp(bm3, 2, S(SEC)); d.NewSolution(False)
    B3 = outs(bm3); cid3 = bm3.InstanceGuid.ToString("N")
    r = rpc("debug.untagowner", handles=B3)
    newl = cmd(B3[0], d=[0, 3000, 0])
    C3 = [h for h in newl if tags().get(h, {}).get("type") == "StraightBeam"]
    L("INFO legacy %s copy %s %s" % (r, C3, [tags().get(h) for h in B3 + C3]))
    bm3.Locked = True; d.NewSolution(False)
    bv = {x["handle"]: x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"]}
    check("legacy tag (no o) + AS copy: disabling deletes neither (both released)", B3[0] in bv and len(C3) == 1 and C3[0] in bv and not tags().get(B3[0]) and not tags().get(C3[0]), (sorted(bv), C3))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

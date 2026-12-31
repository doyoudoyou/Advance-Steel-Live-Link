#! python 3
# BakeToAS (2026-11-22): bake many components at once from their AS handles.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_baketoas_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:500])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Boolean
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    # 1.0: counts are relative to what the model already held when the test started, so the test also passes when it
    # shares an AS with earlier tests (objects they left behind used to make the absolute counts fail)
    base = rpc("model.stats")
    stats = lambda: {k: (v - base.get(k, 0) if isinstance(v, (int, float)) else v) for k, v in rpc("model.stats").items()}
    # two beam components (columns, beams) + a Cut at object downstream of both
    cols = add(G.StraightBeamByPointsComponent())
    setp(cols, 0, [P(0, 0, 0), P(6000, 0, 0)]); setp(cols, 1, [P(0, 0, 3000), P(6000, 0, 3000)]); setp(cols, 2, S(SEC))
    bms = add(G.StraightBeamByPointsComponent())
    setp(bms, 0, [P(300, 0, 3000)]); setp(bms, 1, [P(5700, 0, 3000)]); setp(bms, 2, S(SEC))
    cut = add(G.BeamCutAtObjectComponent())
    cut.Params.Input[0].AddSource(cols.Params.Output[0]); cut.Params.Input[1].AddSource(bms.Params.Output[0])
    d.NewSolution(False)
    C, B, J = outs(cols), outs(bms), outs(cut)
    s0 = stats(); L("INFO before: cols %s beams %s joints %s stats %s" % (C, B, J, s0))
    check("setup: 2 columns, 1 beam, 2 cut joints (both ends)", len(C) == 2 and len(B) == 1 and len(J) == 2, (C, B, J))
    bk = add(G.BakeToAsComponent())
    setp(bk, 0, S(*(C + B + ["FFFFFF"])))
    d.NewSolution(False)
    n = bk.BakeNow(); bk.ExpireSolution(False); d.NewSolution(False)
    comps, cnt, unl, mis = outs(bk, 0), outs(bk, 1), outs(bk, 2), outs(bk, 3)
    L("INFO bake: n %s comps %s counts %s unlinked %s missing %s" % (n, comps, cnt, unl, mis))
    s1 = stats(); L("INFO after: %s" % s1)
    check("3 components baked (2 connected + Cut at object downstream)", n == 3 and len(comps) == 3 and sum(1 for c in comps if "[downstream]" in c) == 1, comps)
    check("baked counts: columns 2, beam 1", cnt[:2] == ["2", "1"] or sorted(cnt[:2]) == ["1", "2"], cnt)
    check("missing handle reported", mis == ["FFFFFF"], mis)
    check("all three components locked", cols.Locked and bms.Locked and cut.Locked, (cols.Locked, bms.Locked, cut.Locked))
    check("AS: same 3 beams, none tagged any more", s1["beams"] == s0["beams"] == 3 and s1["tagged"] == 0 and s1["allTagged"] == 0, (s0, s1))
    jr = rpc("joints.read", handles=J)
    check("cut joints stay in AS", len(jr) == 2, len(jr))
    # baked = released: deleting the components now removes nothing
    d.RemoveObject(cols, False); cols.RemovedFromDocument(d); d.RemoveObject(cut, False); cut.RemovedFromDocument(d)
    s2 = stats()
    check("after deleting baked components: beams and joints stay", s2["beams"] == 3 and len(rpc("joints.read", handles=J)) == 2, s2)
    # second press: handles are no longer linked -> reported as unlinked, nothing baked
    n2 = bk.BakeNow(); bk.ExpireSolution(False); d.NewSolution(False)
    check("second bake: nothing to bake, the handles are reported unlinked", n2 == 0 and sorted(outs(bk, 2)) == sorted(C + B), (n2, outs(bk, 2)))
    rem = [str(m) for m in bk.RuntimeMessages(GH_RuntimeMessageLevel.Remark)]
    check("remark lists the unlinked handles", len(rem) == 1 and B[0] in rem[0], rem)
    # lock = false: a beam component re-solves and makes a new linked copy (same as its own menu)
    b2 = add(G.StraightBeamByPointsComponent())
    setp(b2, 0, [P(0, 5000, 0)]); setp(b2, 1, [P(4000, 5000, 0)]); setp(b2, 2, S(SEC)); d.NewSolution(False)
    H2 = outs(b2)
    setp(bk, 0, S(*H2)); setp(bk, 2, [GH_Boolean(False)]); d.NewSolution(False)
    n3 = bk.BakeNow(); d.NewSolution(False)
    H3 = outs(b2); s3 = stats()
    check("lock false: beam component not locked, re-solved into a new linked copy", n3 == 1 and not b2.Locked and len(H3) == 1 and H3 != H2 and s3["beams"] == 5 and s3["tagged"] == 1, (n3, b2.Locked, H2, H3, s3))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# Phase 3.6b: Beam.SetSystemLineEndPoint / Beam.SetSection survive save / reopen.
# PHASE "A": existing beams 0 and 1 (baked); E moves beam 0's end to (4000,0,300); C sets beam 1 to UB305X165X40;
#            save DWG, record GUIDs / handles / originals.
# PHASE "B" (new AS process on the saved DWG, new Rhino):
#   - beammod.read: moved end / new section survived; ASLL_MOD held by the same GUIDs
#   - re-create C with the same GUID and the same input -> "unchanged"
#   - component.delete for E's GUID -> beam 0 back to original end and volume, record removed
#   - re-created C deleted from the document -> beam 1 back to original section and volume
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
PHASE = "A"
OUT = ASLL_TMP + "/gh_bmodreopen_%s_result.txt" % PHASE
STATE = ASLL_TMP + "/bmod_reopen_state.json"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    SEC2 = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB305X165X40"
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    S = lambda *a: [GH_String(x) for x in a]
    def rd(*hs): return {x["handle"]: x for x in rpc("beammod.read", handles=list(hs))}
    near = lambda a, b: all(abs(x - y) < 1e-3 for x, y in zip(a, b))
    NEWEND = (4000, 0, 300)
    if PHASE == "A":
        bc = add(G.StraightBeamByPointsComponent())
        setp(bc, [GH_Point(Point3d(0, 0, 0)), GH_Point(Point3d(0, 1000, 0))], [GH_Point(Point3d(3000, 0, 0)), GH_Point(Point3d(3000, 1000, 0))], S(SEC))
        (bh, _), _ = solve(bc); bc.BakeToAs(); d.RemoveObject(bc, False); bc.RemovedFromDocument(d)
        orig = rd(*bh)
        e = add(G.BeamSetSystemLineEndPointComponent()); setp(e, S(bh[0]), [GH_Point(Point3d(*NEWEND))]); (_, st1), e1 = solve(e)
        c = add(G.BeamSetSectionComponent()); setp(c, S(bh[1]), S(SEC2)); (_, st2), e2 = solve(c)
        r = rd(*bh)
        check("A: both components created, end / section read back", st1 == ["created"] and st2 == ["created"] and not e1 and not e2
              and near(r[bh[0]]["end"], NEWEND) and r[bh[1]]["section"] == SEC2, (st1, st2, e1, e2))
        rpc("doc.save")
        json.dump({"beams": bh, "e": e.InstanceGuid.ToString("N"), "c": c.InstanceGuid.ToString("N"),
                   "orig": {h: {"end": orig[h]["end"], "section": orig[h]["section"], "volume": orig[h]["volume"]} for h in bh},
                   "moved": {h: r[h]["volume"] for h in bh}}, open(STATE, "w"))
        L("INFO saved; originals %s" % json.dumps(orig))
    else:
        st = json.load(open(STATE)); bh = st["beams"]; o = st["orig"]
        r = rd(*bh)
        check("B: moved end and new section survived save / reopen (fresh AS session)",
              near(r[bh[0]]["end"], NEWEND) and r[bh[1]]["section"] == SEC2 and abs(r[bh[0]]["volume"] - st["moved"][bh[0]]) < 1e-3, (r[bh[0]]["end"], r[bh[1]]["section"]))
        check("B: ASLL_MOD record survived (held by the same component GUIDs)",
              r[bh[0]]["held"] == {"end": st["e"]} and r[bh[1]]["held"] == {"section": st["c"]}, (r[bh[0]]["held"], r[bh[1]]["held"]))
        c = add(G.BeamSetSectionComponent()); c.NewInstanceGuid(System.Guid(st["c"]))
        setp(c, S(bh[1]), S(SEC2)); (_, st2), e2 = solve(c)
        check("B: re-created SetSection (same GUID, same input) -> unchanged", st2 == ["unchanged"] and not e2, (st2, e2))
        res = rpc("component.delete", ComponentId=st["e"]); r = rd(bh[0])
        check("B: component.delete for SetEndPoint -> beam 0 back to original end and volume, record removed",
              res["deleted"] == 1 and near(r[bh[0]]["end"], o[bh[0]]["end"]) and abs(r[bh[0]]["volume"] - o[bh[0]]["volume"]) < 1e-3 and r[bh[0]]["held"] == {}, (r[bh[0]], res))
        d.RemoveObject(c, False); c.RemovedFromDocument(d); r = rd(bh[1])
        check("B: delete re-created SetSection from the document -> beam 1 original section and volume",
              r[bh[1]]["section"] == o[bh[1]]["section"] and abs(r[bh[1]]["volume"] - o[bh[1]]["volume"]) < 1e-3 and r[bh[1]]["held"] == {}, r[bh[1]])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

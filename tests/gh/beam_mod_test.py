#! python 3
# Phase 3.6: Beam.SetSystemLineStartPoint / SetSystemLineEndPoint / SetSection on existing (baked) beams.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_bmod_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Plane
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
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def rd(*hs): return {x["handle"]: x for x in rpc("beammod.read", handles=list(hs))}
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    near = lambda a, b: all(abs(x - y) < 1e-3 for x, y in zip(a, b))
    # existing: beams 0 (y0), 1 (y1000, with plane cut ByEndValue 300 baked), 2 (y2000, with bolts baked), bent beam 3
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 0, 0), P(0, 1000, 0), P(0, 2000, 0)], [P(3000, 0, 0), P(3000, 1000, 0), P(3000, 2000, 0)], S(SEC)); (bh, _), _ = solve(bc)
    cut = add(G.BeamPlaneCutByEndValueComponent()); setp(cut, S(bh[1]), N(300)); solve(cut)
    bo = add(G.RectangularBoltPatternComponent()); setp(bo, [GH_Plane(Plane(Point3d(1500, 2000, 0), Vector3d.XAxis, Vector3d.ZAxis))], I(2), I(2), N(60), N(60), N(20), S(bh[2])); solve(bo)
    bb = add(G.BentBeamComponent()); setp(bb, [P(0, 4000, 0)], [P(1500, 4600, 0)], [P(3000, 4000, 0)], S(SEC)); (bbh, _), _ = solve(bb)
    cut.BakeFromMenu(); bo.BakeToAs()
    for c in (bc, cut, bo, bb): bake(c) if c is not cut else (d.RemoveObject(c, False), c.RemovedFromDocument(d))
    lc = add(G.StraightBeamByPointsComponent()); setp(lc, [P(0, 6000, 0)], [P(3000, 6000, 0)], S(SEC)); (lh, _), _ = solve(lc)
    r0 = rd(*(bh + bbh + lh))
    check("setup: beam 1 cut (vol < full), beam 2 has 4 holes, only the live beam tagged", r0[bh[1]]["volume"] < r0[bh[0]]["volume"] and r0[bh[2]]["holes"] == 4 and rpc("model.stats")["allTagged"] == 1, rpc("model.stats"))

    # ---- SetSystemLineEndPoint
    e = add(G.BeamSetSystemLineEndPointComponent())
    setp(e, S(bh[0], bh[1]), [P(4000, 0, 0), P(4000, 1000, 0)]); (h, st), err = solve(e); r = rd(bh[0], bh[1])
    check("SetEndPoint: both beams created, end moved to x 4000, same handle", st == ["created", "created"] and not err and near(r[bh[0]]["end"], (4000, 0, 0)) and near(r[bh[1]]["end"], (4000, 1000, 0)) and h == [bh[0], bh[1]], (st, err))
    check("volumes follow: beam 0 +1000 x section, cut beam keeps its 300 cut (+1000 x section)", abs(r[bh[0]]["volume"] - r0[bh[0]]["volume"] - 1000 * 3918.12) < 5 and abs(r[bh[1]]["volume"] - r0[bh[1]]["volume"] - 1000 * 3918.12) < 5, (r[bh[0]]["volume"], r[bh[1]]["volume"]))
    (h, st), err = solve(e); check("re-solve unchanged", st == ["unchanged", "unchanged"], st)
    setp(e, S(bh[0], bh[1]), [P(3500, 0, 200)]); (h, st), err = solve(e); r = rd(bh[0])
    check("one point for both: updated, beam 0 end (3500,0,200)", st == ["updated", "updated"] and near(r[bh[0]]["end"], (3500, 0, 200)), (st, err))
    setp(e, S(bh[0]), [P(3500, 0, 200)]); (h, st), err = solve(e); r = rd(bh[1])
    check("drop beam 1 from the input: its end restored to (3000,1000,0), volume back", near(r[bh[1]]["end"], (3000, 1000, 0)) and abs(r[bh[1]]["volume"] - r0[bh[1]]["volume"]) < 1e-3 and "end" not in r[bh[1]]["held"], r[bh[1]])

    # ---- SetSystemLineStartPoint on the same beam (different field, different component)
    s = add(G.BeamSetSystemLineStartPointComponent()); setp(s, S(bh[0]), [P(-500, 0, 0)]); (h, st), err = solve(s); r = rd(bh[0])
    check("SetStartPoint on beam 0 by another component: start (-500,0,0), end still (3500,0,200)", st == ["created"] and near(r[bh[0]]["start"], (-500, 0, 0)) and near(r[bh[0]]["end"], (3500, 0, 200)), (st, err))

    # ---- SetSection
    sc = add(G.BeamSetSectionComponent()); setp(sc, S(bh[1], bbh[0]), S(SEC2)); (h, st), err = solve(sc); r = rd(bh[1], bbh[0])
    check("SetSection on a straight + a bent beam: both UB305X165X40, cut still applied", st == ["created", "created"] and not err and r[bh[1]]["section"] == SEC2 and r[bbh[0]]["section"] == SEC2, (st, err))

    # ---- refusals (model unchanged)
    def snap(): return json.dumps(rd(*(bh + bbh + lh)), sort_keys=True)
    rj = add(G.BeamSetSystemLineEndPointComponent())
    # (3.7: a bolt on this beam only now moves with it - covered by beam_mod_follow_test)
    for name, args, msg in [("bent beam", (S(bbh[0]), [P(4000, 4000, 0)]), "only straight beams"),
                            ("beam owned by a Live Link component", (S(lh[0]), [P(4000, 6000, 0)]), "owned by a Live Link"),
                            ("end already held by another component", (S(bh[0]), [P(5000, 0, 0)]), "already changed by another"),
                            ("end on top of the start (zero length)", (S(bh[2]), [P(0, 2000, 0)]), ""),
                            ("handle that is not a beam", (S("FFFFF"), [P(1, 1, 1)]), "not a beam")]:
        before = snap(); setp(rj, *args); (h, st), err = solve(rj)
        check("refuse: " + name, len(err) > 0 and (msg == "" or any(msg in x for x in err)) and snap() == before, (err, "" if snap() == before else "MODEL CHANGED"))
    rs = add(G.BeamSetSectionComponent())
    before = snap(); setp(rs, S(bh[2]), S("Universal Beam BS EN10210-2 1990#@\u00a7@#NOPE999")); (h, st), err = solve(rs)
    check("refuse: unknown section (AS itself would accept it and collapse the volume)", any("unknown section" in x for x in err) and snap() == before, err)

    # ---- delete restores, bake keeps
    d.RemoveObject(e, False); e.RemovedFromDocument(d); r = rd(bh[0])
    check("delete SetEndPoint: beam 0 end back to (3000,0,0), start still held at -500", near(r[bh[0]]["end"], (3000, 0, 0)) and near(r[bh[0]]["start"], (-500, 0, 0)) and list(r[bh[0]]["held"]) == ["start"], r[bh[0]])
    d.RemoveObject(s, False); s.RemovedFromDocument(d); r = rd(bh[0])
    check("delete SetStartPoint: beam 0 fully original (points, volume, no record)", near(r[bh[0]]["start"], (0, 0, 0)) and abs(r[bh[0]]["volume"] - r0[bh[0]]["volume"]) < 1e-3 and r[bh[0]]["held"] == {}, r[bh[0]])
    n = sc.BakeFromMenu(); r = rd(bh[1], bbh[0])
    check("Bake SetSection: section kept, record removed, component locked", n == 2 and sc.Locked and r[bh[1]]["section"] == SEC2 and r[bh[1]]["held"] == {} and r[bbh[0]]["held"] == {}, (n, sc.Locked))
    d.RemoveObject(sc, False); sc.RemovedFromDocument(d); r = rd(bh[1])
    check("delete the baked component: section stays", r[bh[1]]["section"] == SEC2, r[bh[1]]["section"])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

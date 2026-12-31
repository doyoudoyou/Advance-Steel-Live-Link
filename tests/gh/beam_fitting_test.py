#! python 3
# BeamShorten.AtUCS / BeamCut.AtObject / BeamCut.Mitre against AS2027 (headless Rhino).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_fitting_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Plane
    from Rhino.Geometry import Point3d, Plane, Vector3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    FULL = 11754360.0; TOL = 0.01
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            prm = c.Params.Input[i]; prm.PersistentData.Clear()
            for x in v: prm.SetPersistentData(x)
            prm.ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def PL(ox, oy, oz, nx, ny, nz): return GH_Plane(Plane(Point3d(ox, oy, oz), Vector3d(nx, ny, nz)))

    # b0..b2: along +X 0..3000 at y=0/1000/2000 (shorten at UCS)
    # M (y -1500..1500 at x=6000) + B (x 3000..6000 at y=0): cut at object
    # A1 (0..3000, y=6000) + A2 (3000,6000 -> 3000,9000): mitre corner
    # F (x 0..3000 at y=20000) far from M: rejection
    bc = add(G.StraightBeamByPointsComponent())
    starts = [P(0, 0, 0), P(0, 1000, 0), P(0, 2000, 0), P(6000, -1500, 0), P(3000, 0, 0), P(0, 6000, 0), P(3000, 6000, 0), P(0, 20000, 0)]
    ends = [P(3000, 0, 0), P(3000, 1000, 0), P(3000, 2000, 0), P(6000, 1500, 0), P(6000, 0, 0), P(3000, 6000, 0), P(3000, 9000, 0), P(3000, 20000, 0)]
    setp(bc, starts, ends, S(SEC)); st, bh, e = solve(bc)
    check("beams created", st == ["created"] * 8 and not e, (st, e))
    b0, b1, b2, M, B, A1, A2, F = bh
    def info(h): return [x for x in rpc("model.list", componentId=bc.InstanceGuid.ToString("N")) if x["handle"] == h][0]
    def vol(h): return info(h)["volume"]

    # ---------------- Shorten at UCS
    su = add(G.BeamShortenAtUcsComponent())
    setp(su, S(b0), [PL(2600, 0, 0, 1, 0, 0)]); st, sh, e = solve(su)
    i0 = info(b0)
    check("UCS at x=2600, end empty -> nearer end (end) removed, body 0..2600", st == ["created"] and not e and abs(i0["bmin"][0]) < TOL and abs(i0["bmax"][0] - 2600) < TOL, (st, e, i0["bmin"], i0["bmax"]))
    st2, _, _ = solve(su); check("re-solve unchanged", st2 == ["unchanged"], st2)
    # same plane, normal flipped -> same result (side chosen by end, not by Z)
    setp(su, S(b0), [PL(2600, 0, 0, -1, 0, 0)]); st, _, e = solve(su); i0 = info(b0)
    check("UCS Z flipped -> still keeps 0..2600 (side by end)", not e and abs(i0["bmax"][0] - 2600) < TOL and abs(i0["bmin"][0]) < TOL, (st, e, i0["bmin"], i0["bmax"]))
    # explicit start at x=400 on b1 and end at x=2000 on b2
    setp(su, S(b0, b1, b2), [PL(2600, 0, 0, 1, 0, 0), PL(400, 1000, 0, 1, 0, 0), PL(2000, 2000, 0, 1, 0, 0)], S("", "start", "end")); st, _, e = solve(su)
    i1, i2 = info(b1), info(b2)
    check("end=start at x=400 -> keeps 400..3000; end=end at x=2000 -> keeps 0..2000", not e and abs(i1["bmin"][0] - 400) < TOL and abs(i1["bmax"][0] - 3000) < TOL and abs(i2["bmax"][0] - 2000) < TOL and abs(i2["bmin"][0]) < TOL,
          (st, e, i1["bmin"], i1["bmax"], i2["bmin"], i2["bmax"]))
    # oblique UCS: 30 deg in plan through (2500,1000) removing end side
    a = math.radians(30)
    setp(su, S(b0, b1, b2), [PL(2600, 0, 0, 1, 0, 0), PL(2500, 1000, 0, math.cos(a), math.sin(a), 0), PL(2000, 2000, 0, 1, 0, 0)], S("", "end", "end")); st, _, e = solve(su)
    i1 = info(b1)
    check("oblique UCS (30 deg) end side removed: b1 updated, body max x < 2600 and > 2400, volume < full", not e and st[1] == "updated" and 2400 < i1["bmax"][0] < 2600 and i1["volume"] < FULL - 1000, (st, e, i1["bmin"], i1["bmax"], i1["volume"]))
    before = [round(vol(h), 1) for h in (b0, b1, b2)]
    for name, args, frag in [
        ("plane does not cross the beam", (S(b0), [PL(5000, 0, 0, 1, 0, 0)], S("")), "does not cross the system line"),
        ("bad end text", (S(b0), [PL(2600, 0, 0, 1, 0, 0)], S("middle")), "end must be start, end"),
        ("plane parallel to the beam", (S(b0), [PL(0, 0, 0, 0, 1, 0)], S("")), "does not cross"),
    ]:
        setp(su, *args); st, _, e = solve(su); L("INFO %s -> %s" % (name, e))
        check("rejected: " + name, len(e) == 1 and frag in e[0], (st, e))
    setp(su, S(b0, b1, b2), [PL(2600, 0, 0, 1, 0, 0), PL(2500, 1000, 0, math.cos(a), math.sin(a), 0), PL(2000, 2000, 0, 1, 0, 0)], S("", "end", "end")); st, _, e = solve(su)
    check("after rejections: same model", not e and [round(vol(h), 1) for h in (b0, b1, b2)] == before, (st, e))

    # ---------------- Cut at object
    ca = add(G.BeamCutAtObjectComponent())
    vM0, vB0 = vol(M), vol(B)
    setp(ca, S(M), S(B)); st, jh, e = solve(ca)
    iB = info(B)
    L("INFO cut at object: B body %s..%s volume %s (full %s), M volume %s" % (iB["bmin"], iB["bmax"], iB["volume"], vB0, vol(M)))
    check("cut at object: created, B cut back before M's system line (x < 6000), M unchanged", st == ["created"] and not e and iB["bmax"][0] < 6000 - 1 and abs(vol(M) - vM0) < 1, (st, e, iB["bmax"], vol(M), vM0))
    jr = rpc("joints.read", handles=jh)
    check("joint read back: rule FitterJoint, inputs [M, B]", len(jr) == 1 and jr[0].get("rule") == "FitterJoint" and [x.upper() for x in jr[0]["inputs"]] == [M.upper(), B.upper()], jr)
    if jr: L("INFO FitterJoint parameters: %s" % [(p["name"], p["value"]) for p in jr[0]["parameters"]][:40])
    st, jh2, _ = solve(ca); check("re-solve unchanged, same joint", st == ["unchanged"] and jh2 == jh, (st, jh, jh2))
    for name, args, frag in [
        ("beams do not meet", (S(M), S(F)), "do not meet"),
        ("same beam twice", (S(M), S(M)), "same object"),
        # count mismatch is no longer an error: BeamCut.AtObject pairs by meeting ends (cut_object_list_test)
    ]:
        setp(ca, *args); st, _, e = solve(ca); L("INFO %s -> %s" % (name, e))
        check("rejected: " + name, len(e) == 1 and frag in e[0], (st, e))
    setp(ca, S(M), S(B)); st, jh3, e = solve(ca)
    check("back to M/B: unchanged", st == ["unchanged"] and not e, (st, e))

    # ---------------- Phase 4.8b: named joint options (values measured in fitting_param_probe*.py)
    from Grasshopper.Kernel.Types import GH_Integer, GH_Number, GH_Boolean
    I = lambda *a: [GH_Integer(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; Bo = lambda *a: [GH_Boolean(x) for x in a]
    def jparams(h): return {p["name"]: p["value"] for p in rpc("joints.read", handles=[h])[0]["parameters"]}
    def setin(c, i, vals):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in vals: prm.SetPersistentData(x)
        prm.ExpireSolution(False)
    setin(ca, 2, I(1)); st, jh4, e = solve(ca)
    check("cutType 1: same joint updated in place, B reaches M's far face 6073.05", st == ["updated"] and jh4 == jh and abs(info(B)["bmax"][0] - 6073.049) < 0.02 and jparams(jh4[0])["CutType"] == "1", (st, e, info(B)["bmax"]))
    setin(ca, 2, I(0)); setin(ca, 3, N(10)); st, jg, e = solve(ca)
    check("gap 10: B ends 10 before M's face (5916.95)", not e and abs(info(B)["bmax"][0] - 5916.949) < 0.02 and jparams(jg[0])["GapBetMems"] == "10", (st, e, info(B)["bmax"]))
    setin(ca, 3, []); setin(ca, 6, Bo(True)); setin(ca, 7, N(8)); st, jw, e = solve(ca)
    jr = rpc("joints.read", handles=jw)[0]
    check("createWeld + weldThickness 8: weld point created, read back", not e and "WeldPoint" in jr["createdTypes"] and jparams(jw[0])["CreateWeld"] == "1" and jparams(jw[0])["WeldThickness"] == "8", (st, e, jr["createdTypes"]))
    setin(ca, 6, []); setin(ca, 7, []); setin(ca, 4, Bo(True)); setin(ca, 5, Bo(True)); st, js, e = solve(ca)
    pv = jparams(js[0]); jr = rpc("joints.read", handles=js)[0]
    check("straightCut/switchSide written and read back; weld removed again", not e and pv["StraightCut"] == "1" and pv["SwitchSide"] == "1" and "WeldPoint" not in jr["createdTypes"], (st, e, pv, jr["createdTypes"]))
    setin(ca, 4, []); setin(ca, 5, [])
    for name, i, vals, frag in [("cutType 2", 2, I(2), "cutType must be 0"), ("negative gap", 3, N(-1), "gap must be >= 0"), ("weldThickness 0", 7, N(0), "weldThickness must be > 0")]:
        setin(ca, i, vals); st, _, e = solve(ca); check("rejected: " + name, len(e) == 1 and frag in e[0], e); setin(ca, i, [])
    setin(ca, 8, S("CutType 1")); st, _, e = solve(ca); check("rejected: CutType also in parameters text", len(e) == 1 and "own input" in e[0], e); setin(ca, 8, [])
    st, _, e = solve(ca); check("options cleared: back to default cut 5926.949", not e and abs(info(B)["bmax"][0] - 5926.949) < 0.02, (st, e, info(B)["bmax"]))

    # skewed beam: straightCut changes the cut (measured: face-parallel vs square to the beam)
    r30 = math.radians(30)
    kc = add(G.StraightBeamByPointsComponent()); setp(kc, [P(6000 - 3000 * math.cos(r30), 20000 - 3000 * math.sin(r30), 0), P(6000, 18500, 0)], [P(6000, 20000, 0), P(6000, 21500, 0)], S(SEC))
    _, (K, M2), _ = solve(kc)
    def kinfo(h): return [x for x in rpc("model.list", componentId=kc.InstanceGuid.ToString("N")) if x["handle"] == h][0]
    ck = add(G.BeamCutAtObjectComponent()); setp(ck, S(M2), S(K)); st, _, e = solve(ck); vk0 = kinfo(K)["volume"]
    setin(ck, 4, Bo(True)); st, _, e = solve(ck); vk1 = kinfo(K)["volume"]
    check("skewed 30 deg: straightCut removes more (square cut at the near corner)", not e and vk1 < vk0 - 1000 and abs(kinfo(K)["bmax"][1] - 20000) < 0.01, (st, e, vk0, vk1, kinfo(K)["bmax"]))
    d.RemoveObject(ck, False); d.RemoveObject(kc, False); time.sleep(0.5)

    # ---------------- Phase 4.8b: bent beams
    bb = add(G.BentBeamComponent()); setp(bb, [P(0, 12000, 0)], [P(1500, 12500, 0)], [P(3000, 12000, 0)], S(SEC)); _, (C,), e = solve(bb)
    sc2 = add(G.StraightBeamByPointsComponent()); setp(sc2, [P(1500, 10000, 0), P(-3000, 12000, 0)], [P(1500, 12500, 0), P(0, 12000, 0)], S(SEC)); _, (Dh, E), _ = solve(sc2)
    def any_info(h):
        for comp in (bb, sc2):
            for x in rpc("model.list", componentId=comp.InstanceGuid.ToString("N")):
                if x["handle"] == h: return x
    vC, vD, vE = any_info(C)["volume"], any_info(Dh)["volume"], any_info(E)["volume"]
    cb = add(G.BeamCutAtObjectComponent()); setp(cb, S(C), S(Dh)); st, _, e = solve(cb)
    check("cut at object against a bent beam: straight beam cut below the arc (y 12426.949), bent unchanged", st == ["created"] and not e and abs(any_info(Dh)["bmax"][1] - 12426.949) < 0.02 and abs(any_info(C)["volume"] - vC) < 1, (st, e, any_info(Dh)["bmax"]))
    cb2 = add(G.BeamCutAtObjectComponent()); setp(cb2, S(E), S(C)); st, _, e = solve(cb2)
    check("cut at object on a bent beam (cut the bent one against a straight one): bent beam changed", st == ["created"] and not e and abs(any_info(C)["volume"] - vC) > 1, (st, e, any_info(C)["volume"], vC))
    d.RemoveObject(cb2, False); time.sleep(0.3)
    mb = add(G.BeamMitreComponent()); setp(mb, S(E), S(C)); st, _, e = solve(mb)
    check("mitre straight + bent: both changed", st == ["created"] and not e and abs(any_info(E)["volume"] - vE) > 1 and abs(any_info(C)["volume"] - vC) > 1, (st, e))
    sb = add(G.BeamShortenAtUcsComponent()); setp(sb, S(C), [PL(2500, 12000, 0, 1, 0, 0)]); st, _, e = solve(sb)
    check("shorten at UCS on a bent beam: body ends at x 2500", st == ["created"] and not e and abs(any_info(C)["bmax"][0] - 2500) < 0.01, (st, e, any_info(C)["bmax"]))
    pc = add(G.BeamPlaneCutComponent()); setp(pc, S(C), [PL(2500, 12000, 0, 1, 0, 0)]); st, _, e = solve(pc)
    check("BeamPlaneCut.ByCS still refuses a bent beam (points to Shorten at UCS)", len(e) == 1 and "BeamShorten.AtUCS" in e[0], e)
    for c in (cb, mb, sb, pc): d.RemoveObject(c, False)
    time.sleep(0.5)
    check("bent-beam components deleted -> C, D, E full again", abs(any_info(C)["volume"] - vC) < 1 and abs(any_info(Dh)["volume"] - vD) < 1 and abs(any_info(E)["volume"] - vE) < 1,
          (any_info(C)["volume"], vC, any_info(Dh)["volume"], vD, any_info(E)["volume"], vE))
    d.RemoveObject(bb, False); d.RemoveObject(sc2, False); time.sleep(0.3)

    # ---------------- Mitre
    mi = add(G.BeamMitreComponent())
    v10, v20 = vol(A1), vol(A2)
    setp(mi, S(A1), S(A2)); st, mh, e = solve(mi)
    i1, i2 = info(A1), info(A2)
    L("INFO mitre: A1 %s..%s vol %s->%s; A2 %s..%s vol %s->%s" % (i1["bmin"], i1["bmax"], v10, i1["volume"], i2["bmin"], i2["bmax"], v20, i2["volume"]))
    check("mitre: created, both beams changed", st == ["created"] and not e and abs(i1["volume"] - v10) > 1 and abs(i2["volume"] - v20) > 1, (st, e))
    # bisecting plane: the two beams' bodies must not overlap -> A1 max x on the far flange edge ~ 3000+73, at the near edge... check symmetric volumes
    check("mitre symmetric: both beams same volume", abs(i1["volume"] - i2["volume"]) < 10, (i1["volume"], i2["volume"]))
    # corner at the system-line meeting point (3000,6000): both beams reach the outer corner (half flange 73.05 past it)
    check("mitre: A1 reaches x 3073.05, A2 reaches y 5926.95 (outer corner)", abs(i1["bmax"][0] - 3073.05) < 0.02 and abs(i2["bmin"][1] - 5926.95) < 0.02, (i1["bmax"], i2["bmin"]))
    # canvas finding: rebuilding the second beam (slider) must not stack cuts on A1
    v90 = vol(A1)
    a2c = add(G.StraightBeamByPointsComponent())
    def a2end(deg): r = math.radians(deg); return P(3000 + 3000 * math.cos(r), 6000 + 3000 * math.sin(r), 0)
    vols = {}
    for deg in (90, 110, 120, 70, 110, 90):
        setp(a2c, [P(3000, 6000, 0)], [a2end(deg)], S(SEC)); _, a2h, _ = solve(a2c)
        setp(mi, S(A1), S(a2h[0])); st, _, e = solve(mi)
        nj = [x for x in rpc("joints.read", handles=[]) if x.get("rule") == "FitterJoint2"]
        vols.setdefault(deg, []).append(round(vol(A1), 1))
        L("INFO rebuild A2 at %d deg: status %s err %s A1 vol %s joints %d" % (deg, st, e, vol(A1), len(nj)))
        check("A2 rebuilt at %d deg: mitre ok, one mitre joint" % deg, not e and len(nj) == 1, (st, e, len(nj)))
    check("A1 volume depends only on the angle (no stacked cuts)", all(len(set(v)) == 1 for v in vols.values()) and vols[90][0] != vols[110][0], vols)
    d.RemoveObject(mi, False); time.sleep(0.5)
    check("mitre component deleted after rebuilds -> A1 full again", abs(vol(A1) - FULL) < 1, vol(A1))
    mi = add(G.BeamMitreComponent()); setp(mi, S(A1), S(A2)); st, mh, e = solve(mi)
    d.RemoveObject(a2c, False)
    # Phase 4.8c: Mitre has only gap / bisectingLine / createWeld (+ weldThickness), per the AS dialog
    names = [p.Name for p in mi.Params.Input]
    check("mitre inputs: cutAgainst, beamToCut, gap, bisectingLine, createWeld, weldThickness, parameters (+ bakeColor, bake)", names == ["cutAgainst", "beamToCut", "gap", "bisectingLine", "createWeld", "weldThickness", "parameters", "bakeColor", "bake"], names)
    setin(mi, 2, N(10)); st, mg, e = solve(mi)
    check("mitre gap 10: written, both beams pulled back", not e and jparams(mg[0])["GapBetMems"] == "10" and info(A1)["bmax"][0] < 3073.0, (st, e, info(A1)["bmax"]))
    setin(mi, 2, []); setin(mi, 3, Bo(True)); setin(mi, 4, Bo(True)); st, mb2, e = solve(mi)
    jr = rpc("joints.read", handles=mb2)[0]
    check("mitre bisectingLine + createWeld: read back 1/1, weld point", not e and jparams(mb2[0])["BisectingLine"] == "1" and jparams(mb2[0])["CreateWeld"] == "1" and "WeldPoint" in jr["createdTypes"], (st, e, jr["createdTypes"]))
    setin(mi, 3, []); setin(mi, 4, [])
    setin(mi, 6, S("CutType 1")); st, mt, e = solve(mi); check("mitre: other parameters still allowed as text (CutType)", not e and jparams(mt[0])["CutType"] == "1", e)
    setin(mi, 6, S("BisectingLine 1")); st, _, e = solve(mi); check("mitre: BisectingLine in text refused (own input)", len(e) == 1 and "own input" in e[0], e)
    setin(mi, 6, []); st, mh, e = solve(mi)
    jr = rpc("joints.read", handles=mh)
    check("mitre joint read back: FitterJoint2", len(jr) == 1 and jr[0].get("rule") == "FitterJoint2", jr and jr[0].get("rule"))

    # ---------------- Bake mitre: component locks, cut stays, later delete leaves it
    vb = vol(A1)
    n = mi.BakeFromMenu()
    check("bake mitre: locked, cut kept", n >= 1 and mi.Locked and abs(vol(A1) - vb) < 1, (n, mi.Locked, vol(A1), vb))
    d.RemoveObject(mi, False); time.sleep(0.5)
    check("baked mitre stays after its component is deleted", abs(vol(A1) - vb) < 1 and len([x for x in rpc("joints.read", handles=[]) if x.get("rule") == "FitterJoint2"]) == 1, vol(A1))
    mi = add(G.BeamMitreComponent())  # empty, so the cleanup below still removes the others

    # ---------------- delete components -> restored
    d.RemoveObject(su, False); d.RemoveObject(ca, False); d.RemoveObject(mi, False); time.sleep(1)
    vols = {h: vol(h) for h in (b0, b1, b2, B)}
    check("components deleted -> beams back to full volume (A1/A2 keep the baked mitre)", all(abs(v - FULL) < 1 for v in vols.values()), vols)
    check("components deleted -> B ends at 6000", abs(info(B)["bmax"][0] - 6000) < TOL, info(B)["bmax"])
    left = rpc("joints.read", handles=[])
    check("only the baked mitre joint left", [x.get("rule") for x in left if x.get("rule") in ("FitterJoint", "FitterJoint2")] == ["FitterJoint2"], left)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

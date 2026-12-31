#! python 3
# PlateHoles typed components (PHASE-2.14): slot / blind / thread / sunk / punch, rect + circle.
# Plates 400x300x20; expected removed volumes come from probe 2.14 (AS draws d18 as an octagon, area 229.1).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_holetypes_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Integer, GH_Curve, GH_Plane, GH_Boolean
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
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
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    B = lambda *a: [GH_Boolean(x) for x in a]
    def CS(x, y): return [GH_Plane(Plane(Point3d(x, y, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))]
    def rect(x0, y0, w, h):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), Point3d(x0, y0, 0)])))
    T = 20.0; V0 = 400 * 300 * T
    NP = 12
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [rect(0, 1000 * k, 400, 300) for k in range(NP)], N(*([T] * NP)))
    st, ph, e = solve(pc); check("%d plates created" % NP, st == ["created"] * NP and not e, (st, e))
    def hl(comp): return rpc("holes.list", componentId=comp.InstanceGuid.ToString("N"))
    def allholes(): return sorted((x["plate"], x["handle"], x["plateHoles"]) for x in rpc("holes.list"))
    def stats(): return rpc("model.stats")
    def body(plate):
        l = [x for x in rpc("holes.list") if x["plate"] == plate]
        return l[0]["plateBodyVolume"] if l else V0
    def removed(plate): return V0 - body(plate)
    def ok_created(st, e, n=1): return st == ["created"] * n and not e

    # ---- slot, rect, along X: 2 slots d18 L40 (probe A2: 25007.9)
    sr = add(G.PlateHolesRectSlottedComponent())
    setp(sr, S(ph[0]), CS(200, 150), I(2), I(1), N(150), N(0), N(18), N(40), I(1)); st, _, e = solve(sr)
    l = hl(sr)
    check("slot rect X: created, 2 holes, type kSlottedHole, length 40, dir kXAxis", ok_created(st, e) and l and l[0]["plateHoles"] == 2 and l[0]["holeType"] == "kSlottedHole" and abs(l[0]["slotLength"] - 40) < 1e-6 and l[0]["slotDirection"] == "kXAxis", (st, e, l and {k: l[0][k] for k in ("plateHoles", "holeType", "slotLength", "slotDirection")}))
    check("slot rect X: removed 25007.9 (probe A2)", abs(removed(ph[0]) - 25007.9) < 1, removed(ph[0]))
    setp(sr, S(ph[0]), CS(200, 150), I(2), I(1), N(150), N(0), N(18), N(40), I(2)); st, _, e = solve(sr)
    check("slot rect: direction X -> Y updated, same volume (probe A3)", st == ["updated"] and not e and abs(removed(ph[0]) - 25007.9) < 1 and hl(sr)[0]["slotDirection"] == "kYAxis", (st, e, removed(ph[0])))
    # ---- slot, circle (probe R1/R2: 4 slots R80 -> 50133.0)
    sc = add(G.PlateHolesCircularSlottedComponent())
    setp(sc, S(ph[1]), CS(200, 1150), I(4), N(80), N(18), N(40), I(0)); st, _, e = solve(sc)
    check("slot circle: 4 slots created, removed 50133.0", ok_created(st, e) and abs(removed(ph[1]) - 50133.0) < 1, (st, e, removed(ph[1])))

    # ---- blind (probe C1: d18 depth 8 -> 3665.6 for 2)
    br = add(G.PlateHolesRectBlindComponent())
    setp(br, S(ph[2]), CS(200, 2150), I(2), I(1), N(150), N(0), N(18), N(8)); st, _, e = solve(br)
    l = hl(br)
    check("blind rect: created, removed 3665.6, depth read-back 8", ok_created(st, e) and abs(removed(ph[2]) - 3665.6) < 1 and abs(l[0]["sunkDepth"] - 8) < 1e-6, (st, e, removed(ph[2])))
    bc = add(G.PlateHolesCircularBlindComponent())
    setp(bc, S(ph[3]), CS(200, 3150), I(6), N(80), N(18), N(8)); st, _, e = solve(bc)
    check("blind circle: 6 created, removed 3*3665.6", ok_created(st, e) and abs(removed(ph[3]) - 3 * 3665.6) < 2, (st, e, removed(ph[3])))

    # ---- threaded (probe D1: d18 depth 12 -> 5498.5 for 2), right-hand, tapping 16, taper 0
    tr = add(G.PlateHolesRectThreadedComponent())
    setp(tr, S(ph[4]), CS(200, 4150), I(2), I(1), N(150), N(0), N(18), B(True), N(16), N(12), N(0)); st, _, e = solve(tr)
    l = hl(tr)
    check("thread rect: created, removed 5498.5", ok_created(st, e) and abs(removed(ph[4]) - 5498.5) < 1, (st, e, removed(ph[4])))
    check("thread read-back: kThreadHole, tapping 16, right-hand True", l and l[0]["holeType"] == "kThreadHole" and abs(l[0]["headDiameter"] - 16) < 1e-6 and l[0]["tappingRight"] is True, l and {k: l[0][k] for k in ("holeType", "headDiameter", "tappingRight", "sunkDepth")})
    tc = add(G.PlateHolesCircularThreadedComponent())
    setp(tc, S(ph[5]), CS(200, 5150), I(4), N(80), N(18), B(False), N(16), N(12), N(0)); st, _, e = solve(tc)
    check("thread circle: 4 created, removed 2*5498.5", ok_created(st, e) and abs(removed(ph[5]) - 2 * 5498.5) < 2, (st, e, removed(ph[5])))

    # ---- sunk (probe E2: d18 SD30 depth 6 taper 45deg -> 12343.8 for 2)
    kr = add(G.PlateHolesRectSunkComponent())
    setp(kr, S(ph[6]), CS(200, 6150), I(2), I(1), N(150), N(0), N(18), N(30), N(6), N(45)); st, _, e = solve(kr)
    l = hl(kr)
    check("sunk rect: created, removed 12343.8", ok_created(st, e) and abs(removed(ph[6]) - 12343.8) < 1, (st, e, removed(ph[6])))
    check("sunk read-back: kSunkBolt, sunkDiameter 30, alpha pi/4 rad", l and l[0]["holeType"] == "kSunkBolt" and abs(l[0]["headDiameter"] - 30) < 1e-6 and abs(l[0]["alpha"] - math.pi / 4) < 1e-9, l and {k: l[0][k] for k in ("holeType", "headDiameter", "alpha")})
    kc = add(G.PlateHolesCircularSunkComponent())
    setp(kc, S(ph[7]), CS(200, 7150), I(4), N(80), N(18), N(30), N(6), N(45)); st, _, e = solve(kc)
    check("sunk circle: 4 created, removed 2*12343.8", ok_created(st, e) and abs(removed(ph[7]) - 2 * 12343.8) < 2, (st, e, removed(ph[7])))

    # ---- punch marks: counted as holes, no body change
    pr = add(G.PlateHolesRectPunchMarkComponent())
    setp(pr, S(ph[8]), CS(200, 8150), I(3), I(2), N(50), N(50)); st, _, e = solve(pr)
    l = hl(pr)
    check("punch rect 3x2: created, plate holes 6, body unchanged", ok_created(st, e) and l and l[0]["plateHoles"] == 6 and l[0]["holeType"] == "kPunchMark" and abs(removed(ph[8])) < 1e-3, (st, e, l and l[0]["plateHoles"], removed(ph[8])))
    pcm = add(G.PlateHolesCircularPunchMarkComponent())
    setp(pcm, S(ph[9]), CS(200, 9150), I(5), N(60)); st, _, e = solve(pcm)
    check("punch circle 5: created, plate holes 5, body unchanged", ok_created(st, e) and hl(pcm)[0]["plateHoles"] == 5 and abs(removed(ph[9])) < 1e-3, (st, e))

    # ---- rejections (model unchanged after each). All on plate 10.
    rj = [
        ("blind depth = plate thickness", G.PlateHolesRectBlindComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), N(20)), "smaller than the plate thickness"),
        ("blind depth 0", G.PlateHolesRectBlindComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), N(0)), "depth must be > 0"),
        ("thread depth > thickness", G.PlateHolesRectThreadedComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), B(True), N(16), N(25), N(0)), "smaller than the plate thickness"),
        ("thread tapping size 0", G.PlateHolesRectThreadedComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), B(True), N(0), N(12), N(0)), "tappingHoleSize"),
        ("sunk diameter <= hole diameter", G.PlateHolesRectSunkComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), N(10), N(6), N(45)), "sunkDiameter must be larger"),
        ("sunk depth >= thickness", G.PlateHolesRectSunkComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), N(30), N(25), N(45)), "smaller than the plate thickness"),
        ("sunk taper 90", G.PlateHolesRectSunkComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), N(30), N(6), N(90)), "between 0 and 90"),
        ("slot length <= diameter", G.PlateHolesRectSlottedComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), N(10), I(1)), "slotLength"),
        ("rect slot direction 0 (along arc)", G.PlateHolesRectSlottedComponent, (S(ph[10]), CS(200, 10150), I(1), I(1), N(0), N(0), N(18), N(40), I(0)), "slotDirection must be 1"),
        ("slots overlapping along X (spacing 30 < length 40)", G.PlateHolesRectSlottedComponent, (S(ph[10]), CS(200, 10150), I(2), I(1), N(30), N(0), N(18), N(40), I(1)), "spacingBoltsX must be larger"),
        ("sunk heads overlapping (spacing 25 < sunk diameter 30)", G.PlateHolesRectSunkComponent, (S(ph[10]), CS(200, 10150), I(2), I(1), N(25), N(0), N(18), N(30), N(6), N(45)), "spacingBoltsX must be larger"),
    ]
    for name, cls, args, msg in rj:
        c = add(cls())
        before = (allholes(), stats()); setp(c, *args); st, _, e = solve(c); after = (allholes(), stats())
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))
        d.RemoveObject(c, False); c.RemovedFromDocument(d)

    # ---- overlap with another type: a plain hole inside the countersink footprint of the sunk holes on plate 6
    ov = add(G.PlateHolesRectComponent())
    before = (allholes(), stats())
    # sunk holes at (125, 6150) and (275, 6150), countersink r15; a d10 hole at 12 mm from the axis overlaps the countersink (15+5 > 12)
    setp(ov, S(ph[6]), CS(137, 6150), I(1), I(1), N(0), N(0), N(10)); st, _, e = solve(ov); after = (allholes(), stats())
    check("plain hole inside a countersink footprint: rejected (overlaps)", len(e) >= 1 and "overlaps" in " ".join(e) and after == before, (st, e))
    setp(ov, S(ph[6]), CS(200, 6150), I(1), I(1), N(0), N(0), N(10)); st, _, e = solve(ov)
    check("plain hole between the sunk holes (no overlap): created", ok_created(st, e), (st, e))

    # ---- existing component unchanged: RectHoleByCS on plate 11 (through hole, the default type)
    hr = add(G.PlateHolesRectComponent())
    setp(hr, S(ph[11]), CS(200, 11150), I(2), I(2), N(100), N(100), N(22)); st, _, e = solve(hr)
    l = hl(hr)
    check("RectHoleByCS still makes through-holes (type kHole, depths = 20)", ok_created(st, e) and l[0]["holeType"] == "kHole" and all(abs(x - 20) < 1e-3 for x in l[0]["depths"]), (st, e, l and l[0]["depths"]))

    # ---- unchanged on re-solve, update, bake + lock
    st, _, e = solve(kr)
    check("sunk rect re-solve: unchanged", st == ["unchanged"] and not e, (st, e))
    setp(kr, S(ph[6]), CS(200, 6150), I(2), I(1), N(150), N(0), N(18), N(36), N(8), N(45)); st, _, e = solve(kr)
    check("sunk rect: change sunk diameter/depth -> updated, more material removed", st == ["updated"] and not e and removed(ph[6]) > 12343.8 + 1, (st, e, removed(ph[6])))
    n = br.BakeFromMenu()
    check("blind rect: bake 1, locked", n == 1 and br.Locked, (n, br.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# Phase 3.7: connectors follow a moved existing beam (Beam.SetSystemLineStartPoint / EndPoint).
# Rule: bolts / anchors connected only to this beam and shear studs (with their weld point) are moved rigidly with the
# beam's start coordinate system; bolts through other parts, welds between parts, and Live Link connectors block the move.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_bfollow_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Integer, GH_Plane, GH_Curve
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"; TOP = 125.7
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
    def poly(*pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts + (pts[0],)])))
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def conn(h): return rpc("beammod.connectors", handle=h)
    def rd(*hs): return {x["handle"]: x for x in rpc("beammod.read", handles=list(hs))}
    def pts(c): return {x["handle"]: x["points"] for x in c["connectors"]}
    dist = lambda a, b: math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b)))
    def bolt(y, targets):
        b = add(G.RectangularBoltPatternComponent())
        setp(b, [GH_Plane(Plane(Point3d(1500, y, 0), Vector3d.XAxis, Vector3d.ZAxis))], I(2), I(2), N(60), N(60), N(20), S(*targets)); return b, solve(b)

    # ---- setup: existing beams A (y0) B (y1000) C (y2000) D (y3000)
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, y, 0) for y in (0, 1000, 2000, 3000)], [P(3000, y, 0) for y in (0, 1000, 2000, 3000)], S(SEC)); (bh, _), _ = solve(bc); bake(bc)
    A, B, C, D = bh
    ba, (_, ea) = bolt(0, [A]); bake(ba)                                                  # bolt on A only -> movable
    st = add(G.RectangularShearStudsPatternComponent())
    setp(st, [P(800, 0, TOP)], [GH_Plane(Plane.WorldXY)], S(A), N(100), N(19), I(2), I(1), N(100), N(100), I(2)); _, es = solve(st); bake(st)   # studs on A -> movable
    pb = add(G.PlateByPolygonComponent()); setp(pb, [poly((1400, 1010, -100), (1600, 1010, -100), (1600, 1010, 100), (1400, 1010, 100))], N(10)); (ph, _), _ = solve(pb); bake(pb)
    bb, (_, eb) = bolt(1000, [B, ph[0]]); bake(bb)                                         # bolt through B + plate -> blocks
    pc = add(G.PlateByPolygonComponent()); setp(pc, [poly((1400, 1950, TOP), (1600, 1950, TOP), (1600, 2050, TOP), (1400, 2050, TOP))], N(10)); (pch, _), _ = solve(pc); bake(pc)
    wp = add(G.WeldPointComponent()); setp(wp, [P(1500, 2000, TOP)], S(C, pch[0]), I(2)); _, ew = solve(wp); bake(wp)   # weld C-plate -> blocks
    bd, (_, ed) = bolt(3000, [D])                                                          # live bolt on D (not baked) -> blocks
    cA = conn(A)
    check("setup: A has a bolt + a stud pattern + its weld point, all movable; nothing blocking; 4 holes",
          not (ea or es or eb or ew or ed) and len(cA["connectors"]) == 3 and all(x["movable"] for x in cA["connectors"]) and cA["blocking"] == [] and cA["holes"] == 4,
          (ea, es, eb, ew, ed, cA))
    check("setup: B, C, D each have one blocking connector", all(len(conn(h)["blocking"]) == 1 for h in (B, C, D)), [conn(h)["blocking"] for h in (B, C, D)])
    p0 = pts(cA); v0 = rd(A)[A]["volume"]

    # ---- start along the axis: connectors shift with it
    s = add(G.BeamSetSystemLineStartPointComponent()); setp(s, S(A), [P(500, 0, 0)]); (_, ss), e1 = solve(s)
    c1 = conn(A); p1 = pts(c1)
    ok = all(all(dist(q, r) < 1e-3 for q, r in zip(p1[h], p0[h])) for h in p0)
    check("SetStartPoint +500 along X (pivot = end, pure shortening): connectors stay in place; holes still 4", ss == ["created"] and not e1 and ok and c1["holes"] == 4, (ss, e1, p1))

    # ---- end swung upward (rotation about the start): rigid motion, distances to the start kept
    e = add(G.BeamSetSystemLineEndPointComponent()); setp(e, S(A), [P(2500, 0, 2000)]); (_, se), e2 = solve(e)
    c2 = conn(A); p2 = pts(c2); start = (500, 0, 0)
    rigid = all(abs(dist(q, start) - dist(r, start)) < 1e-2 for h in p1 for q, r in zip(p2[h], p1[h]))
    moved = all(dist(q, r) > 1 for h in p1 for q, r in zip(p2[h], p1[h]))
    check("SetEndPoint swings the beam: connectors rotate with it (moved, same distance to the start), holes 4",
          se == ["created"] and not e2 and rigid and moved and c2["holes"] == 4, (se, e2, p2))
    # bolt midpoint should still sit on the beam (along the new axis, 1000 from the start)
    ax = [2500 - 500, 0, 2000]; n = math.sqrt(sum(x * x for x in ax)); ax = [x / n for x in ax]
    bps = [x for x in c2["connectors"] if x["type"].endswith("BoltPattern")][0]["points"]
    bm = [sum(q[i] for q in bps) / len(bps) for i in range(3)]   # centre of the 2x2 group (each bolt is 30 off it)
    along = sum((bm[i] - start[i]) * ax[i] for i in range(3))
    check("bolt group centre still at 1000 along the new beam axis", abs(along - 1000) < 1, along)

    # ---- delete both -> everything back exactly
    d.RemoveObject(e, False); e.RemovedFromDocument(d); d.RemoveObject(s, False); s.RemovedFromDocument(d)
    c3 = conn(A); p3 = pts(c3); r3 = rd(A)[A]
    back = all(dist(q, r) < 1e-3 for h in p0 for q, r in zip(p3[h], p0[h]))
    check("delete both components: beam and all connectors back to original positions, volume, 4 holes",
          back and abs(r3["volume"] - v0) < 1e-3 and c3["holes"] == 4 and r3["held"] == {}, (p3, r3))

    # ---- refusals: model unchanged
    def snap(): return json.dumps([conn(h) for h in (B, C, D)] + [rd(B, C, D)], sort_keys=True)
    rj = add(G.BeamSetSystemLineStartPointComponent())
    for name, h, y, msg in [("bolt also through a plate", B, 1000, "also connects"), ("weld between beam and plate", C, 2000, "(weld)"), ("Live Link bolt on the beam", D, 3000, "made by a Live Link")]:
        before = snap(); setp(rj, S(h), [P(500, y, 0)]); _, err = solve(rj)
        check("refuse: " + name, any(msg in x for x in err) and snap() == before, (err, "" if snap() == before else "MODEL CHANGED"))
    # ---- shortening past a connector: refused, model unchanged
    before = json.dumps([conn(A), rd(A)], sort_keys=True)
    sh = add(G.BeamSetSystemLineStartPointComponent()); setp(sh, S(A), [P(1700, 0, 0)]); _, err = solve(sh)
    check("refuse: new start at x 1700 leaves the bolt (x 1500) and studs (x 750-850) behind the start", any("beyond the beam end" in x for x in err) and json.dumps([conn(A), rd(A)], sort_keys=True) == before, err)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

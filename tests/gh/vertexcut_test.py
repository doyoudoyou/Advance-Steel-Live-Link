#! python 3
# PlateVertexCut.ByChamfer / ByRadius: creation, read-back, corner numbering = GH polygon vertex order,
# validation / rejection with unchanged model, update, delete, bake + lock, overlap with a baked corner cut, plate rebuild.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_vertexcut_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Integer, GH_Curve
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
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
    def poly(pts):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x, y, 0) for x, y in pts + [pts[0]]])))
    def vlist(comp=None):
        return rpc("vertexcuts.list", componentId=comp.InstanceGuid.ToString("N")) if comp else rpc("vertexcuts.list")
    def pvol():
        return {x["handle"]: round(x.get("volume") or 0, 3) for x in rpc("model.list")}
    def snap():
        return (pvol(), sorted((v["plate"], v["corner"], v["type"]) for v in vlist()))
    T = 10.0
    RECT = [(0, 0), (400, 0), (400, 300), (0, 300)]
    # pentagon, deliberately not starting at the lowest-left vertex, clockwise in GH, with an obtuse corner
    PENT = [(1300, 0), (1000, 0), (900, 200), (1100, 350), (1300, 250)]
    # L-shape with a reflex corner at index 3 (500,1150)
    LSH = [(0, 1000), (600, 1000), (600, 1150), (150, 1150), (150, 1400), (0, 1400)]
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [poly(RECT), poly(PENT), poly(LSH), poly([(2000, 0), (2400, 0), (2400, 300), (2000, 300)])], N(T, T, T, T))
    st, ph, e = solve(pc); check("4 plates created", st == ["created"] * 4 and not e, (st, e))
    v0 = pvol()

    # --- 1) chamfer + read-back
    cc = add(G.PlateVertexCutByChamferComponent())
    setp(cc, S(ph[0]), N(50), N(30), I(0)); st, fh, e = solve(cc)
    l = vlist(cc)
    check("chamfer 50x30 corner 0: created", st == ["created"] and not e and len(l) == 1, (st, e))
    check("chamfer read-back: type straight, corner 0, l1 50, l2 30", l and l[0]["type"] == "kFilletStraight" and l[0]["corner"] == 0 and abs(l[0]["length1"] - 50) < 1e-6 and abs(l[0]["length2"] - 30) < 1e-6, l)
    check("chamfer volume removed = 1/2*50*30*10 = 7500", abs(v0[ph[0]] - pvol()[ph[0]] - 7500) < 0.01, v0[ph[0]] - pvol()[ph[0]])
    check("chamfer: corner 0 gone, other 3 corners kept", l and l[0]["cornersPresent"] == [False, True, True, True], l and l[0]["cornersPresent"])

    # --- 2) corner numbering = GH vertex order (pentagon, clockwise, odd start)
    for k in range(5):
        setp(cc, S(ph[1]), N(20), N(20), I(k)); st, _, e = solve(cc)
        l = vlist(cc)
        ok = st in (["created"], ["updated"]) and not e and len(l) == 1
        pts = l[0]["contourPts"] if l else []
        gone = [i for i, p in enumerate(l[0]["cornersPresent"])] if l else []
        cut_xy = None
        if l:
            missing = [i for i, p in enumerate(l[0]["cornersPresent"]) if not p]
            cut_xy = [tuple(pts[i][:2]) for i in missing]
        check("pentagon cornerIndex %d cuts GH vertex %s" % (k, PENT[k]), ok and cut_xy == [tuple(float(v) for v in PENT[k])], (st, e, cut_xy))
    L("INFO pentagon AS contour order: %s" % (vlist(cc)[0]["contourPts"] if vlist(cc) else None))

    # --- 3) radius convex / concave on the rectangle, chamfer volume on an obtuse corner via sin(angle)
    rc = add(G.PlateVertexCutByRadiusComponent())
    setp(rc, S(ph[0], ph[0]), N(40, 40), I(0, 1), I(1, 2)); st, rh, e = solve(rc)
    l = vlist(rc)
    check("radius convex@1 + concave@2: created", st == ["created"] * 2 and not e and len(l) == 2, (st, e))
    check("radius read-back types", sorted((x["corner"], x["type"], x["radius"]) for x in l) == [(1, "kFilletConvex", 40.0), (2, "kFilletConcav", 40.0)], [(x["corner"], x["type"], x["radius"]) for x in l])
    removed = v0[ph[0]] - pvol()[ph[0]]
    # the chamfer of step 1 moved to the pentagon in step 2 (same component, same index), so only the two fillets are on the rect
    check("rect plate removed = convex 3754.1 + concave 12245.9 (4-segment arcs, probe 2.12)", abs(removed - (3754.1 + 12245.9)) < 0.5, removed)
    check("rect plate: corners 1,2 gone, 0 and 3 kept", vlist(rc)[0]["cornersPresent"] == [True, False, False, True], vlist(rc)[0]["cornersPresent"])

    # --- 4) rejections: model must be unchanged after each
    bad = [
        ("cornerIndex out of range (rect has 4)", cc, (S(ph[3]), N(20), N(20), I(4)), "out of range"),
        ("chamfer longer than both edges (410 > 400, 300)", cc, (S(ph[3]), N(410), N(20), I(0)), "does not fit"),
        ("chamfer zero length", cc, (S(ph[3]), N(0), N(20), I(0)), "must be > 0"),
        ("radius bigger than the edge", rc, (S(ph[3]), N(301), I(0), I(0)), "does not fit"),
        ("reflex corner of the L-shape", cc, (S(ph[2]), N(20), N(20), I(3)), "reflex"),
        ("same corner twice in one component", cc, (S(ph[3], ph[3]), N(20), N(20), I(0, 0)), "already cuts corner"),
        ("corner already cut by another component (linked)", cc, (S(ph[0]), N(20), N(20), I(1)), "already has a linked"),
        ("handle is a non-plate / unknown", cc, (S("FFFFF"), N(20), N(20), I(0)), "no object"),
        ("filletType 2", rc, (S(ph[3]), N(20), I(2), I(0)), "filletType must be"),
        ("negative corner", cc, (S(ph[3]), N(20), N(20), I(-1)), ">= 0"),
    ]
    for name, comp, args, msg in bad:
        before = snap(); setp(comp, *args); st, _, e = solve(comp); after = snap()
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else (before, after)))
    # 310 x 20 at corner 0: fits only if length1 runs along the 400 edge. Record what AS does (server logs the direction).
    before = snap(); setp(cc, S(ph[3]), N(310), N(20), I(0)); st, _, e = solve(cc)
    L("INFO 310x20 at corner 0 of 400x300 -> %s %s removed=%s" % (st, e, v0[ph[3]] - pvol()[ph[3]]))
    check("310x20 at corner 0: if accepted, removed volume = 1/2*310*20*10 = 31000", e or abs(v0[ph[3]] - pvol()[ph[3]] - 31000) < 0.01, (st, e, v0[ph[3]] - pvol()[ph[3]]))
    setp(cc, S(ph[1]), N(20), N(20), I(4)); solve(cc)   # back to the pentagon so plate 4 is free again
    # a reject in one item rolls back the good item too
    before = snap(); setp(cc, S(ph[3], ph[3]), N(20, 400), N(20, 20), I(0, 1)); st, _, e = solve(cc); after = snap()
    check("batch with one bad item: whole batch rejected, model unchanged", len(e) >= 1 and after == before and "rolledback" in st, (st, e))

    # --- 5) unchanged / update / delete
    setp(cc, S(ph[3]), N(20), N(20), I(0)); st, h1, e = solve(cc); st2, h2, e2 = solve(cc)
    # index 0 of this component already exists (on the pentagon) -> moving it to plate 4 is an update
    check("same input twice: updated then unchanged, same handle", st == ["updated"] and st2 == ["unchanged"] and h1 == h2, (st, st2))
    setp(cc, S(ph[3]), N(60), N(20), I(0)); st, h3, e = solve(cc)
    check("length change: updated, new volume 1/2*60*20*10", st == ["updated"] and abs(v0[ph[3]] - pvol()[ph[3]] - 6000) < 0.01, (st, v0[ph[3]] - pvol()[ph[3]]))
    setp(cc, S(ph[3]), N(60), N(20), I(2)); st, _, e = solve(cc)
    l = vlist(cc)
    check("move to corner 2: only corner 2 cut", st == ["updated"] and l[0]["cornersPresent"] == [True, True, False, True], (st, l and l[0]["cornersPresent"]))
    # same as every other component: an empty required input stops the solve before any sync, so AS is left as it was
    before = snap(); setp(cc, [], N(60), N(20), I(2)); cc.ExpireSolution(False); cc.CollectData(); cc.ComputeData()
    check("empty element input: no sync, AS unchanged (consistent with the other components)", snap() == before and len(vlist(cc)) == 1, len(vlist(cc)))
    d.RemoveObject(cc, False); cc.RemovedFromDocument(d)
    check("component removed from canvas: its cut deleted, plate volume back", len(rpc("vertexcuts.list", componentId=cc.InstanceGuid.ToString("N"))) == 0 and abs(pvol()[ph[3]] - v0[ph[3]]) < 0.01, pvol()[ph[3]])

    # --- 6) bake + lock, and overlap with the baked corner cut
    n = rc.BakeFromMenu()
    check("radius component bake: 2 baked, locked", n == 2 and rc.Locked, (n, rc.Locked))
    c2 = add(G.PlateVertexCutByChamferComponent())
    before = snap(); setp(c2, S(ph[0]), N(20), N(20), I(1)); st, _, e = solve(c2); after = snap()
    check("new cut on a corner that has a baked fillet: rejected (unlinked), unchanged", len(e) >= 1 and "an unlinked" in " ".join(e) and after == before, (st, e))

    # --- 7) plate rebuild: corner cut follows the new plate handle
    c3 = add(G.PlateVertexCutByChamferComponent())
    setp(c3, S(ph[3]), N(50), N(30), I(1)); st, _, e = solve(c3)
    check("chamfer on plate 4: created", st == ["created"] and not e, (st, e))
    setp(pc, [poly(RECT), poly(PENT), poly(LSH), poly([(2000, 0), (2500, 0), (2500, 300), (2000, 300)])], N(T, T, T, T))
    st, ph2, e = solve(pc)
    check("plate 4 rebuilt (new handle)", st[3] == "updated" and ph2[3] != ph[3], (st, ph, ph2))
    setp(c3, S(ph2[3]), N(50), N(30), I(1)); st, _, e = solve(c3)
    l = vlist(c3)
    check("chamfer follows the rebuilt plate", st == ["created"] and len(l) == 1 and l[0]["plate"] == ph2[3] and abs(500 * 300 * 10 - 7500 - pvol()[ph2[3]]) < 0.01, (st, l and l[0]["plate"], pvol().get(ph2[3])))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# Phase 3.8: Plate.SetPolygonContour / Plate.SetThickness on existing (baked) plates.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_pmod_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Integer, GH_Plane, GH_Curve
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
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
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    def poly(*pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts + (pts[0],)])))
    def sq(y, w=400, h=400, z=0): return poly((0, y, z), (w, y, z), (w, y + h, z), (0, y + h, z))
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def rd(*hs): return {x["handle"]: x for x in rpc("platemod.read", handles=list(hs))}
    near = lambda a, b: abs(a - b) < 1e-3
    # existing plates: P0 y0, P1 y1000 (vertex cut on corner 2), P2 y2000 (bolts at x300), P3 y3000 (polycut corner), live P4 y5000
    pc = add(G.PlateByPolygonComponent()); setp(pc, [sq(0), sq(1000), sq(2000), sq(3000)], N(20)); (ph, _), _ = solve(pc)
    P0, P1, P2, P3 = ph
    vc = add(G.PlateVertexCutByChamferComponent()); setp(vc, S(P1), N(30), N(30), I(2)); _, e1 = solve(vc)
    bo = add(G.RectangularBoltPatternComponent()); setp(bo, [GH_Plane(Plane(Point3d(300, 2200, 0), Vector3d.XAxis, Vector3d.YAxis))], I(2), I(2), N(60), N(60), N(20), S(P2)); _, e2 = solve(bo)
    cu = add(G.PlatePolycutFromPolyCurveComponent()); setp(cu, S(P3), [poly((350, 3350, 0), (450, 3350, 0), (450, 3450, 0), (350, 3450, 0))]); _, e3 = solve(cu)
    for c in (vc, bo, cu): bake(c)
    bake(pc)
    lc = add(G.PlateByPolygonComponent()); setp(lc, [sq(5000)], N(20)); (lh, _), _ = solve(lc)
    r0 = rd(P0, P1, P2, P3)
    check("setup: 4 existing plates, P1 cut corner, P2 4 holes, P3 notched", not (e1 or e2 or e3) and r0[P0]["volume"] == 3200000 and r0[P1]["volume"] < 3200000 and r0[P2]["holes"] == 4 and r0[P3]["volume"] < 3200000, (e1, e2, e3, {h: r0[h]["volume"] for h in r0}))

    # ---- SetPolygonContour
    c = add(G.PlateSetPolygonContourComponent())
    five = poly((0, 0, 0), (600, 0, 0), (600, 300, 0), (300, 500, 0), (0, 300, 0))
    setp(c, S(P0), [five]); (h, st), err = solve(c); r = rd(P0)[P0]
    check("P0 -> 5-gon: created, same handle, 5 vertices, volume 4800000", st == ["created"] and h == [P0] and not err and len(r["contour"]) == 5 and near(r["volume"], 4800000), (st, err, r["volume"]))
    (h, st), err = solve(c); check("re-solve unchanged", st == ["unchanged"], st)
    setp(c, S(P0, P3), [sq(0, 500, 400), sq(3000, 500, 500)]); (h, st), err = solve(c); r = rd(P0, P3)
    check("P0 updated + P3 (notched) enlarged: notch still cut (vol < full)", st == ["updated", "created"] and not err and near(r[P0]["volume"], 4000000) and r[P3]["volume"] < 5000000 and r[P3]["features"] == r0[P3]["features"], (st, err, r[P3]["volume"]))
    setp(c, S(P0), [sq(0, 500, 400)]); (h, st), err = solve(c); r = rd(P3)[P3]
    check("drop P3 from the input: restored exactly (contour, volume, record)", near(r["volume"], r0[P3]["volume"]) and r["contour"] == r0[P3]["contour"] and r["held"] == {}, r)
    c1 = add(G.PlateSetPolygonContourComponent()); setp(c1, S(P1), [sq(1000, 600, 400)]); (h, st), err = solve(c1); r = rd(P1)[P1]
    check("P1 with vertex cut, 4 -> 4 vertices wider: accepted, cut kept (vol = 600x400x20 minus the same chamfer)",
          st == ["created"] and not err and near(r["volume"], 4800000 - (3200000 - r0[P1]["volume"])), (st, err, r["volume"]))

    # ---- SetThickness
    t = add(G.PlateSetThicknessComponent()); setp(t, S(P0, P2), N(35)); (h, st), err = solve(t); r = rd(P0, P2)
    check("SetThickness 35 on P0 (contour held by another component) and P2 (bolted)", st == ["created", "created"] and not err and r[P0]["thickness"] == 35 and r[P2]["thickness"] == 35 and r[P2]["holes"] == 4 and near(r[P0]["volume"], 7000000), (st, err, r[P0]["volume"]))

    # ---- refusals
    def snap(): return json.dumps(rd(P0, P1, P2, P3, lh[0]), sort_keys=True)
    rj = add(G.PlateSetPolygonContourComponent())
    for name, args, msg in [("off the plate plane (z 100)", (S(P2), [sq(2000, z=100)]), "off the plate's plane"),
                            ("non-planar", (S(P2), [poly((0, 2000, 0), (400, 2000, 0), (400, 2400, 300), (0, 2400, 0))]), "off the plate's plane"),
                            ("self-intersecting", (S(P2), [poly((0, 2000, 0), (400, 2400, 0), (400, 2000, 0), (0, 2400, 0))]), "cross"),
                            ("bolts left off the plate", (S(P2), [sq(2000, 200, 400)]), "off the new contour"),
                            ("contour already held by another component", (S(P0), [sq(0)]), "already changed by another"),
                            ("Live Link plate", (S(lh[0]), [sq(5000, 500)]), "owned by a Live Link"),
                            ("not a plate", (S("FFFFF"), [sq(0)]), "not a plate")]:
        before = snap(); setp(rj, *args); _, err = solve(rj)
        check("refuse: " + name, any(msg in x for x in err) and snap() == before, (err, "" if snap() == before else "MODEL CHANGED"))
    # vertex-count change on P1 through its own component c1 (another component would be refused as "already changed")
    before = snap(); setp(c1, S(P1), [poly((0, 1000, 0), (400, 1000, 0), (400, 1300, 0), (200, 1500, 0), (0, 1300, 0))]); _, err = solve(c1)
    check("refuse: vertex cut + vertex count change (own component)", any("keep 4 vertices" in x for x in err) and snap() == before, (err, "" if snap() == before else "MODEL CHANGED"))
    setp(c1, S(P1), [sq(1000, 600, 400)]); (_, st), err = solve(c1)
    check("c1 back to its 4-vertex input -> unchanged", st == ["unchanged"] and not err, (st, err))
    rt = add(G.PlateSetThicknessComponent()); before = snap(); setp(rt, S(P3), N(0)); _, err = solve(rt)
    check("refuse: thickness 0 (AS would silently ignore it)", any("thickness must be > 0" in x for x in err) and snap() == before, err)

    # ---- delete restores, bake keeps
    for comp in (c, t): d.RemoveObject(comp, False); comp.RemovedFromDocument(d)
    r = rd(P0, P2)
    check("delete SetPolygonContour + SetThickness: P0 and P2 back to original contour / 20 / volume, no record",
          all(r[x]["contour"] == r0[x]["contour"] and r[x]["thickness"] == 20 and near(r[x]["volume"], r0[x]["volume"]) and r[x]["held"] == {} for x in (P0, P2)) and r[P2]["holes"] == 4, r)
    n = c1.BakeFromMenu(); r = rd(P1)[P1]
    check("Bake P1 contour: kept, record removed, locked", n == 1 and c1.Locked and len(r["contour"]) == 4 and r["held"] == {} and r["volume"] > r0[P1]["volume"], (n, c1.Locked, r["volume"]))
    d.RemoveObject(c1, False); c1.RemovedFromDocument(d)
    check("delete the baked component: contour stays", rd(P1)[P1]["volume"] == r["volume"])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

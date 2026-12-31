#! python 3
# Range check v2 (2026-10-14, probe debug.footprint2): connector points must hit the part body along the connector
# direction. Loopholes of the outline / bounding-box check that must now be refused:
#   L1 bolts beside a beam's flange (inside the bounding box, in the air)       -> refused
#   L2 bolts inside the bounding box of a diagonal beam but off the beam        -> refused
#   L3 bolts on a plate inside an interior opening (PlatePolycut)               -> refused
#   L4 bolts in a beam's cope zone                                               -> refused
# Old-DLL run: bolts in L2-L4 were already refused by the hole-count read-back (0 new holes); the real loophole was
# shear studs (no holes): S1 / S2 below. L1 (y 100) was outside the bounding box anyway and was dropped.
# Controls that must still be accepted: web bolts, flange-edge bolts (y 60), plate solid, studs on the flange.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_fp2_result.txt"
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
    def pl(o, x, y): return [GH_Plane(Plane(Point3d(*o), Vector3d(*x), Vector3d(*y)))]
    def stats(): return rpc("model.stats")
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 0, 0), P(0, 1000, 0), P(0, 6000, 0)], [P(3000, 0, 0), P(3000, 4000, 0), P(3000, 6000, 0)], S(SEC)); (bh, _), _ = solve(bc)
    B0, BD, BC = bh
    cope = add(G.BeamCopeComponent()); setp(cope, S(BC), S("start"), S("upper"), N(200), N(50)); _, ec = solve(cope)
    pc = add(G.PlateByPolygonComponent()); setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 8000, 0), Point3d(400, 8000, 0), Point3d(400, 8400, 0), Point3d(0, 8400, 0), Point3d(0, 8000, 0)])))], N(20)); (ph, _), _ = solve(pc)
    cut = add(G.PlatePolycutFromPolyCurveComponent()); setp(cut, S(ph[0]), [GH_Curve(PolylineCurve(Polyline([Point3d(130, 8130, 0), Point3d(270, 8130, 0), Point3d(270, 8270, 0), Point3d(130, 8270, 0), Point3d(130, 8130, 0)])))]); _, ep = solve(cut)
    check("setup: 3 beams (one diagonal, one coped), plate with a 140x140 opening", not (ec or ep), (ec, ep))

    def bolt(case, plane, target, expect_ok, nx=2, ny=2, dx=60, dy=60):
        b = add(G.RectangularBoltPatternComponent()); before = stats()
        setp(b, plane, I(nx), I(ny), N(dx), N(dy), N(20), S(target)); (h, st), err = solve(b)
        if expect_ok:
            check(case, st == ["created"] and not err, (st, err))
        else:
            after = stats()
            check(case, any("fall on" in x or "not on" in x or "outside" in x or "off" in x for x in err) and after == before, (err, before, after))
        d.RemoveObject(b, False); b.RemovedFromDocument(d)
    # beam web bolts: plane X along beam, Y up -> direction = X x Z = -Y (through the web)
    bolt("control: web bolts on the straight beam accepted", pl((1500, 0, 0), (1, 0, 0), (0, 0, 1)), B0, True)
    # L1: bolts through the flange in Z direction, beside the flange (y 100: flange half-width 73)
    bolt("control: bolts through the flange near its edge (y 60) accepted", pl((1500, 60, 0), (1, 0, 0), (0, 1, 0)), B0, True, nx=2, ny=1, dy=0)
    # L2: diagonal beam (0,1000)->(3000,4000): point (2500,1500) inside its bounding box, 1414 mm off the beam
    bolt("L2: bolts in the diagonal beam's bounding box but off the beam refused", pl((2500, 1500, 0), (1, 0, 0), (0, 1, 0)), BD, False)
    bolt("control: bolts through the diagonal beam's flanges accepted", pl((1500, 2500, 0), (1, 1, 0), (-1, 1, 0)), BD, True, nx=2, ny=1, dy=0)
    # L4: cope zone at the start (200 long, 50 deep from the top): web bolts at z 110 are in the removed corner
    bolt("L4: web bolts inside the cope (x 50, z 110) refused", pl((60, 6000, 110), (1, 0, 0), (0, 0, 1)), BC, False, nx=2, ny=1, dy=0, dx=40)
    bolt("control: web bolts below the cope (x 60, z -50) accepted", pl((60, 6000, -50), (1, 0, 0), (0, 0, 1)), BC, True, nx=2, ny=1, dy=0, dx=40)
    # L3: plate opening 130..270
    bolt("L3: bolts inside the plate opening refused", pl((200, 8200, 20), (1, 0, 0), (0, 1, 0)), ph[0], False)
    bolt("control: bolts on solid plate (x 60) accepted", pl((60, 8200, 20), (1, 0, 0), (0, 1, 0)), ph[0], True)
    # ---- shear studs: no holes, so the old outline / bounding-box check was the only guard
    def stud(case, pt, target, expect_ok, nx=2, ny=2, dx=60, dy=60):
        c = add(G.RectangularShearStudsPatternComponent()); before = stats()
        setp(c, [P(*pt)], [GH_Plane(Plane.WorldXY)], S(target), N(100), N(19), I(nx), I(ny), N(dx), N(dy), I(2)); (h, st), err = solve(c)
        if expect_ok: check(case, st == ["created"] and not err, (st, err))
        else: check(case, len(err) > 0 and stats() == before, (err, "" if stats() == before else "MODEL CHANGED"))
        d.RemoveObject(c, False); c.RemovedFromDocument(d)
    stud("control: studs on the top flange accepted", (800, 0, TOP), B0, True)
    stud("S1: studs on the diagonal beam's bounding-box top but off the beam refused", (2500, 1500, TOP), BD, False)
    stud("control: studs on the diagonal beam's flange accepted", (1500, 2500, TOP), BD, True, nx=1, ny=1)
    stud("S2: studs over the plate opening refused", (200, 8200, 20), ph[0], False)
    stud("control: studs on solid plate (x 60) accepted", (60, 8200, 20), ph[0], True, nx=1, ny=2, dy=200)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

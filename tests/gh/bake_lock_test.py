#! python 3
# Bake from the menu: feature components lock themselves (no error, no AS change afterwards); host components keep the
# Tekla behaviour (next solve creates a new linked copy). Uses the same code path as the right-click menu (BakeFromMenu).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_bakelock_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Plane, GH_Number, GH_Integer, GH_Curve
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        # what GH does on a real solve: a locked component is skipped entirely
        c.ExpireSolution(False)
        if not c.Locked:
            c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    def errs(c): return [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    def PL(x, y): return [GH_Plane(Plane(Point3d(x, y, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))]
    def rect(x0, y0, w, h):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), Point3d(x0, y0, 0)])))
    def snapshot():
        s = rpc("model.stats")
        return (s["beams"], s["plates"], s["allTagged"],
                sorted((x["handle"], x["holes"], round(x.get("volume") or 0, 1)) for x in rpc("model.list")),
                len(rpc("holes.list")), len(rpc("planecuts.list")), len(rpc("copes.list")))

    pc = add(G.PlateByPolygonComponent()); setp(pc, [rect(0, 0, 400, 400)], N(12)); _, ph, _ = solve(pc)
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 1000, 0), P(0, 2000, 0), P(0, 3000, 0), P(0, 4000, 0)], [P(3000, 1000, 0), P(3000, 2000, 0), P(3000, 3000, 0), P(3000, 4000, 0)], S(SEC)); _, bh, _ = solve(bc)

    features = [
        ("PlateHoles.RectHoleByCS", G.PlateHolesRectComponent(), (S(ph[0]), PL(120, 120), I(2), I(1), N(80), N(0), N(18)),
                                    (S(ph[0]), PL(120, 300), I(2), I(1), N(80), N(0), N(18))),
        ("PlateHoles.CircularHoleByCS", G.PlateHolesCircleComponent(), (S(ph[0]), PL(280, 200), I(4), N(50), N(14)),
                                        (S(ph[0]), PL(280, 200), I(6), N(50), N(14))),
        ("BeamPlaneCut.ByCS", G.BeamPlaneCutComponent(), (S(bh[0]), [GH_Plane(Plane(Point3d(2800, 1000, 0), Vector3d(1, 0, 0)))]),
                              (S(bh[0]), [GH_Plane(Plane(Point3d(2500, 1000, 0), Vector3d(1, 0, 0)))])),
        ("BeamPlaneCut.ByStartValue", G.BeamPlaneCutByStartValueComponent(), (S(bh[1]), N(200)), (S(bh[1]), N(400))),
        ("BeamPlaneCut.ByEndValue", G.BeamPlaneCutByEndValueComponent(), (S(bh[2]), N(200)), (S(bh[2]), N(400))),
        ("BeamCope.ByRectangularOrthoCope", G.BeamCopeComponent(), (S(bh[3]), S("start"), S("upper"), N(100), N(30)),
                                            (S(bh[3]), S("start"), S("upper"), N(150), N(30))),
    ]
    for name, comp, first, changed in features:
        add(comp); setp(comp, *first); st, _, e = solve(comp)
        check(name + ": created", st == ["created"] and not e, (st, e))
        n = comp.BakeFromMenu()
        check(name + ": bake from menu -> baked 1, component locked, no error, message says locked",
              n == 1 and comp.Locked and not errs(comp) and "locked" in (comp.Message or ""), (n, comp.Locked, errs(comp), comp.Message))
        before = snapshot()
        setp(comp, *changed); st, _, e = solve(comp)
        after = snapshot()
        check(name + ": input changed while locked -> AS untouched, no error", after == before and not e, "" if after == before else (before, after, e))

    # host components: Bake keeps the Tekla behaviour (not locked, next solve creates a new linked copy)
    # BakeFromMenu ends with ExpireSolution(true); inside an enabled document that already re-solves the component,
    # so the new linked copy exists right after the menu action and a further solve reports "unchanged".
    n = pc.BakeFromMenu()
    st, ph2, e = solve(pc)
    check("Plate.ByPolygon: bake -> not locked, a new linked plate with a new handle (old one kept, untagged)", n == 1 and not pc.Locked and st in (["created"], ["unchanged"]) and ph2[0] != ph[0] and not e, (n, pc.Locked, st, ph, ph2, e))
    check("Plate.ByPolygon: model has 2 plates, 1 tagged", rpc("model.stats")["plates"] == 2 and rpc("model.stats")["platesTagged"] == 1, rpc("model.stats"))
    n = bc.BakeFromMenu()
    st, bh2, e = solve(bc)
    check("StraightBeam: bake -> not locked, 4 new linked beams with new handles", n == 4 and not bc.Locked and st in (["created"] * 4, ["unchanged"] * 4) and len(bh2) == 4 and not set(bh2) & set(bh) and not e, (n, bc.Locked, st, bh, bh2, e))

    # unlock a feature component again -> it solves and reports the baked-feature conflict (documented behaviour)
    comp = features[0][1]; comp.Locked = False; st, _, e = solve(comp)
    L("INFO rect holes unlocked again -> %s %s" % (st, e))
    check("unlocking a baked hole component: still guarded (no stacked holes)", len(rpc("holes.list", componentId=comp.InstanceGuid.ToString("N"))) <= 1, rpc("holes.list", componentId=comp.InstanceGuid.ToString("N")))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

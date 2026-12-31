#! python 3
# After Bake, a feature component's next solve must not stack a duplicate feature on the same host.
# Covers PlateHoles (rect, circle), BeamPlaneCut.ByCS, BeamCope. Also: overlapping holes from two live components are rejected,
# while non-overlapping holes on the same plate are still allowed.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_bakefeat_result.txt"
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
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    def PL(x, y, z=0): return [GH_Plane(Plane(Point3d(x, y, z), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))]
    def rect(x0, y0, w, h):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), Point3d(x0, y0, 0)])))

    pc = add(G.PlateByPolygonComponent())
    setp(pc, [rect(0, 0, 400, 400), rect(0, 1000, 400, 400)], N(12, 12)); st, ph, e = solve(pc)
    check("plates created", st == ["created"] * 2 and not e, (st, e))
    def plate_holes(h): return [x["holes"] for x in rpc("model.list", componentId=pc.InstanceGuid.ToString("N")) if x["handle"] == h][0]

    # --- 1) rect holes: bake, then re-solve -> must NOT stack (the canvas bug: 10 -> 14)
    rh = add(G.PlateHolesRectComponent())
    setp(rh, S(ph[0]), PL(200, 200), I(2), I(2), N(100), N(100), N(22)); st, _, e = solve(rh)
    check("rect 2x2 created, plate has 4 holes", st == ["created"] and not e and plate_holes(ph[0]) == 4, (st, e, plate_holes(ph[0])))
    n = rh.BakeToAs(); check("rect bake reports 1", n == 1, n)
    st, _, e = solve(rh)
    L("INFO rect re-solve after bake: %s %s" % (st, e))
    check("rect re-solve after bake: rejected as overlap, plate still 4 holes (was the bug: 8)", len(e) == 1 and "overlaps an unlinked" in e[0] and plate_holes(ph[0]) == 4, (st, e, plate_holes(ph[0])))

    # --- 2) a non-overlapping live hole set on the same plate is still allowed next to the baked one
    setp(rh, S(ph[0]), PL(200, 330), I(2), I(1), N(100), N(0), N(22)); st, _, e = solve(rh)
    check("non-overlapping 2 holes next to the baked 4: created, plate 6", st == ["created"] and not e and plate_holes(ph[0]) == 6, (st, e, plate_holes(ph[0])))

    # --- 3) circle holes: bake, then re-solve
    ch = add(G.PlateHolesCircleComponent())
    setp(ch, S(ph[1]), PL(200, 1200), I(6), N(80), N(14)); st, _, e = solve(ch)
    check("circle 6 created, plate 6", st == ["created"] and not e and plate_holes(ph[1]) == 6, (st, e))
    ch.BakeToAs(); st, _, e = solve(ch)
    check("circle re-solve after bake: rejected as overlap, plate still 6", len(e) == 1 and "overlaps an unlinked" in e[0] and plate_holes(ph[1]) == 6, (st, e, plate_holes(ph[1])))

    # --- 4) two LIVE components with overlapping holes: second one rejected
    ch2 = add(G.PlateHolesCircleComponent())
    # 1 hole d20 within 5 mm of the baked hole at (250,250) (radii 10 + 11 > 5 -> must overlap whatever the start angle)
    setp(ch2, S(ph[0]), PL(250, 250), I(1), N(5), N(20)); st, _, e = solve(ch2)
    L("INFO overlap with baked hole -> %s" % e)
    check("new hole overlapping a baked hole: rejected, plate still 6", len(e) == 1 and "overlaps an unlinked" in e[0] and plate_holes(ph[0]) == 6, (st, e, plate_holes(ph[0])))
    # 1 hole d20 within 5 mm of the LINKED live hole at (250,330) from the rect component
    setp(ch2, S(ph[0]), PL(250, 330), I(1), N(5), N(20)); st, _, e = solve(ch2)
    L("INFO overlap with linked hole -> %s" % e)
    check("new hole overlapping a linked hole of another component: rejected, plate still 6", len(e) == 1 and "overlaps a linked" in e[0] and plate_holes(ph[0]) == 6, (st, e, plate_holes(ph[0])))
    setp(ch2, S(ph[1]), PL(200, 1200), I(4), N(30), N(10)); st, _, e = solve(ch2)
    check("small circle inside the baked ring (R30 vs R80, no touch): allowed", st == ["created"] and not e and plate_holes(ph[1]) == 10, (st, e, plate_holes(ph[1])))

    # --- 5) the component's own update is not counted as overlap (old set deleted first)
    setp(rh, S(ph[0]), PL(200, 332), I(2), I(1), N(100), N(0), N(22)); st, _, e = solve(rh)
    check("moving a live hole set by 2 mm (overlaps its own old position): updated", st == ["updated"] and not e and plate_holes(ph[0]) == 6, (st, e, plate_holes(ph[0])))

    # --- 6) plane cut: bake, then re-solve -> already blocked before this fix; must stay blocked, beam volume unchanged
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 3000, 0), P(0, 4000, 0)], [P(3000, 3000, 0), P(3000, 4000, 0)], S(SEC)); st, bh, e = solve(bc)
    def bvol(h): return [x["volume"] for x in rpc("model.list", componentId=bc.InstanceGuid.ToString("N")) if x["handle"] == h][0]
    cc = add(G.BeamPlaneCutComponent())
    setp(cc, S(bh[0]), [GH_Plane(Plane(Point3d(2700, 3000, 0), Vector3d(1, 0, 0)))]); st, _, e = solve(cc)
    v1 = bvol(bh[0]); cc.BakeToAs(); st, _, e = solve(cc)
    check("plane cut re-solve after bake: rejected, beam volume unchanged", len(e) == 1 and abs(bvol(bh[0]) - v1) < 1e-3, (st, e, v1, bvol(bh[0])))

    # --- 7) cope: bake, then re-solve
    cp = add(G.BeamCopeComponent())
    setp(cp, S(bh[1]), S("start"), S("upper"), N(100), N(30)); st, _, e = solve(cp)
    v1 = bvol(bh[1]); cp.BakeToAs(); st, _, e = solve(cp)
    v2 = bvol(bh[1])
    L("INFO cope re-solve after bake: %s %s volume %s -> %s" % (st, e, v1, v2))
    check("cope re-solve after bake: does not change the beam (rejected or no extra material removed)", abs(v2 - v1) < 1e-3, (st, e, v1, v2))
    check("cope re-solve after bake: reports an error (not a silent duplicate)", len(e) == 1, (st, e))

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

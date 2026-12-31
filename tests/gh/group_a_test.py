#! python 3
# Phase 2 group A: 11 alternative-input components. Each is checked against what AS actually built (model.list bbox,
# bolt midpoints, cut read-back) and against the matching original component where one exists.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_groupa_result.txt"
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
    from Grasshopper.Kernel.Data import GH_Path
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Plane, GH_Line, GH_Vector, GH_Arc
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane, Line, Arc, LineCurve, Circle
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    PERMM = 11754360 / 3000.0
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            if isinstance(v, dict):
                for path, xs in v.items():
                    for x in xs: c.Params.Input[i].PersistentData.Append(x, GH_Path(path))
            else:
                for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z)); V = lambda x, y, z: GH_Vector(Vector3d(x, y, z))
    LN = lambda a, b: GH_Line(Line(Point3d(*a), Point3d(*b)))
    def ml(c): return {x["handle"]: x for x in rpc("model.list", componentId=c.InstanceGuid.ToString("N"))}
    def box(x): return [round(v, 1) for v in x["bmin"]] + [round(v, 1) for v in x["bmax"]]
    def close(a, b, tol=0.15): return len(a) == len(b) and all(abs(p - q) <= tol for p, q in zip(a, b))
    HB, HW = 251.4 / 2, 146.1 / 2

    # ---------- 1 StraightBeam.ByLine (Z orientation default and explicit) vs ByStartPointEndPoint
    c = add(G.StraightBeamByLineComponent())
    setp(c, [LN((0, 0, 0), (3000, 0, 0)), LN((0, 1000, 0), (3000, 1000, 0))], [], S(SEC)); st, h, e = solve(c)
    m = ml(c)
    check("ByLine: 2 beams created, length 3000, volume = UB254 x 3000", st == ["created"] * 2 and not e and all(abs(m[x]["length"] - 3000) < 1e-6 and abs(m[x]["volume"] - 11754360) < 1 for x in h), (st, e))
    check("ByLine: default orientation -> web vertical (bbox z +-125.7, y +-73.05)", close(box(m[h[0]]), [0, -HW, -HB, 3000, HW, HB]), box(m[h[0]]))
    setp(c, [LN((0, 0, 0), (3000, 0, 0)), LN((0, 1000, 0), (3000, 1000, 0))], [V(0, 1, 0)], S(SEC)); st, h, e = solve(c); m = ml(c)
    check("ByLine: orientation (0,1,0) -> web horizontal (bbox y +-125.7)", st == ["updated"] * 2 and close(box(m[h[0]]), [0, -HB, -HW, 3000, HB, HW]), (st, box(m[h[0]])))
    st, _, _ = solve(c); check("ByLine: re-solve unchanged", st == ["unchanged"] * 2, st)

    # ---------- 2 StraightBeam.ByStartPointDirectionLength
    c = add(G.StraightBeamByStartPointDirectionLengthComponent())
    setp(c, [P(0, 2000, 0)], [V(0, 0, 5)], [V(1, 0, 0)], N(2500), S(SEC)); st, h, e = solve(c); m = ml(c)
    check("DirLength: column up, length 2500 (direction 0,0,5 normalised)", st == ["created"] and not e and abs(m[h[0]]["length"] - 2500) < 1e-6 and abs(m[h[0]]["bmax"][2] - 2500) < 0.1 and abs(m[h[0]]["bmin"][2]) < 0.1, (st, e, m and box(m[h[0]])))
    setp(c, [P(0, 2000, 0)], [V(1, 1, 0)], [], N(1000), S(SEC), S("upperSys")); st, h, e = solve(c); m = ml(c)
    check("DirLength: diagonal 1000 + refAxis upperSys -> updated, refAxis read back", st == ["updated"] and m[h[0]]["refAxis"] == "kUpperSys" and abs(m[h[0]]["length"] - 1000) < 1e-6, (st, e, m[h[0]]["refAxis"]))
    for name, args, msg in [("zero direction", ([P(0, 2000, 0)], [V(0, 0, 0)], [], N(1000), S(SEC)), "direction is zero"),
                            ("length 0", ([P(0, 2000, 0)], [V(1, 0, 0)], [], N(0), S(SEC)), "length must be > 0")]:
        before = rpc("model.stats"); setp(c, *args); st, _, e = solve(c)
        check("DirLength reject: " + name, any(msg in x for x in e) and rpc("model.stats") == before, e)

    # ---------- 3 BentBeam.ByArc vs BentBeam.ByStartPointEndPoint
    arc = Arc(Point3d(0, 3000, 0), Point3d(1500, 3500, 0), Point3d(3000, 3000, 0))
    c = add(G.BentBeamByArcComponent()); setp(c, [GH_Arc(arc)], S(SEC)); st, h, e = solve(c); m = ml(c)
    ref = add(G.BentBeamComponent()); setp(ref, [P(0, 4500, 0)], [P(1500, 5000, 0)], [P(3000, 4500, 0)], S(SEC)); _, rh, _ = solve(ref); rm = ml(ref)
    check("ByArc: created, same volume as BentBeam.ByStartPointEndPoint through the same 3 points", st == ["created"] and not e and abs(m[h[0]]["volume"] - rm[rh[0]]["volume"]) < 1, (st, e, m and m[h[0]]["volume"], rm[rh[0]]["volume"]))
    bb, rb = box(m[h[0]]), box(rm[rh[0]])
    check("ByArc: same bbox as the reference shifted by 1500 in y", close(bb, [rb[0], rb[1] - 1500, rb[2], rb[3], rb[4] - 1500, rb[5]], 0.2), (bb, rb))

    # ---------- 4 BeamPlaneCut.ByPointAndNormal (beam 0 of ByLine comp is at y 0)
    bl = add(G.StraightBeamByPointsComponent()); setp(bl, [P(0, 6000, 0)], [P(3000, 6000, 0)], S(SEC)); _, beam, _ = solve(bl)
    c = add(G.BeamPlaneCutByPointAndNormalComponent()); setp(c, S(beam[0]), [P(2700, 6000, 0)], [V(1, 0, 0)]); st, h, e = solve(c)
    vol = list(ml(bl).values())[0]["volume"]
    check("PlaneCut by point+normal: end 300 cut off (volume = 2700 / 3000)", st == ["created"] and not e and abs(vol - 2700 * PERMM) < 5, (st, e, vol, 2700 * PERMM))
    setp(c, S(beam[0]), [P(2700, 6000, 0)], [V(-1, 0, 0)]); st, h, e = solve(c); vol = list(ml(bl).values())[0]["volume"]
    check("PlaneCut normal flipped: keeps the last 300 only", st == ["updated"] and abs(vol - 300 * PERMM) < 5, (st, e, vol))

    # ---------- 5 Plate.ByRectanglarByCS: corners 0..3 and centred (400 x 200 at origins along y 8000..)
    c = add(G.PlateByRectangularByCSComponent())
    org = [(0, 8000 + 1000 * j, 0) for j in range(5)]
    setp(c, [GH_Plane(Plane(Point3d(*o), Vector3d.ZAxis)) for o in org], N(400), N(200), I(0, 1, 2, 3, -1), N(10)); st, h, e = solve(c); m = ml(c)
    want = [[0, 0], [-400, 0], [-400, -200], [0, -200], [-200, -100]]   # plate min corner relative to origin (probe debug.plateoffset)
    got = [[round(m[x]["bmin"][0] - o[0], 1), round(m[x]["bmin"][1] - o[1], 1)] for x, o in zip(h, org)] if len(h) == 5 else []
    check("ByRectanglarByCS: corner 0/1/2/3/-1 place the plate like Dynamo's Offset (probe)", st == ["created"] * 5 and not e and got == want, (st, e, got))
    check("ByRectanglarByCS: 400 x 200 x 10, thickness on +Z (z 0..10)", all(abs(m[x]["volume"] - 800000) < 1 and abs(m[x]["bmin"][2]) < 1e-3 and abs(m[x]["bmax"][2] - 10) < 1e-3 for x in h), [box(m[x]) for x in h[:1]])
    rot = Plane(Point3d(0, 13000, 0), Vector3d(1, 1, 0), Vector3d(-1, 1, 0))
    setp(c, [GH_Plane(rot)], N(400), N(200), I(0), N(10)); st, h, e = solve(c); m = ml(c)
    check("ByRectanglarByCS: rotated 45 deg plane, corner 0 -> bbox x -141.4..141.4, y 0..424.3", st[0] in ("updated", "created") and close(box(m[h[0]])[:2] + box(m[h[0]])[3:5], [-141.4, 13000, 282.8, 13424.3], 0.2), (st, box(m[h[0]])))

    # ---------- 6 Plate.ByRectanglarByPointandNormal (normal Y and tilted: AS arbitrary axis, measured)
    c = add(G.PlateByRectangularByPointAndNormalComponent())
    setp(c, [P(2000, 14000, 0), P(6000, 14000, 0)], [V(0, 1, 0), V(1, 0, 1)], N(400), N(200), I(-1), N(10)); st, h, e = solve(c); m = ml(c)
    b0, b1 = box(m[h[0]]), box(m[h[1]])
    check("PointAndNormal: normal Y -> 400 along X, 200 along Z (probe N_y), thickness y 14000..14010", st == ["created"] * 2 and not e and close(b0, [1800, 14000, -100, 2200, 14010, 100]), (st, e, b0))
    check("PointAndNormal: normal (1,0,1) -> 400 along Y (probe N_tilt_x0z)", close([b1[1], b1[4]], [13800, 14200]), b1)

    # ---------- 7 Plate.ByThreePoints
    c = add(G.PlateByThreePointsComponent())
    setp(c, [P(0, 16000, 0)], [P(500, 16000, 0)], [P(123, 16300, 0)], N(12)); st, h, e = solve(c); m = ml(c)
    check("ByThreePoints: 500 x 300 (Y point's offset along X ignored), z 0..12", st == ["created"] and not e and close(box(m[h[0]]), [0, 16000, 0, 500, 16300, 12]), (st, e, m and box(m[h[0]])))
    for name, args, msg in [("Y point on the X line", ([P(0, 16000, 0)], [P(500, 16000, 0)], [P(900, 16000, 0)], N(12)), "on the line"),
                            ("X point on the origin", ([P(0, 16000, 0)], [P(0, 16000, 0)], [P(0, 16300, 0)], N(12)), "on the origin")]:
        before = rpc("model.stats"); setp(c, *args); st, _, e = solve(c)
        check("ByThreePoints reject: " + name, any(msg in x for x in e) and rpc("model.stats") == before, e)

    # ---------- 8 Plate.ByTwoDiagonalPointsByCS (corners given in either order)
    c = add(G.PlateByTwoDiagonalPointsByCSComponent())
    setp(c, [GH_Plane(Plane.WorldXY)], [P(0, 17000, 0), P(600, 17800, 0)], [P(600, 17400, 0), P(0, 18200, 0)], N(10)); st, h, e = solve(c); m = ml(c)
    check("TwoDiagonal: 600 x 400 both ways round, thickness on +Z", st == ["created"] * 2 and not e and close(box(m[h[0]]), [0, 17000, 0, 600, 17400, 10]) and close(box(m[h[1]]), [0, 17800, 0, 600, 18200, 10]), (st, e, [box(m[x]) for x in h]))
    before = rpc("model.stats"); setp(c, [GH_Plane(Plane.WorldXY)], [P(0, 17000, 0)], [P(600, 17400, 5)], N(10)); st, _, e = solve(c)
    check("TwoDiagonal reject: corners 5 mm apart along Z", any("plane parallel to the CS" in x for x in e) and rpc("model.stats") == before, e)

    # ---------- 9 Plate.ByLengthEdge
    c = add(G.PlateByLengthEdgeComponent())
    setp(c, [LN((0, 19000, 0), (800, 19000, 0))], [V(0, 0, 1)], N(250), N(15)); st, h, e = solve(c); m = ml(c)
    check("ByLengthEdge: edge on the line, width on line x normal side (-Y), thickness +Z", st == ["created"] and not e and close(box(m[h[0]]), [0, 18750, 0, 800, 19000, 15]), (st, e, m and box(m[h[0]])))
    before = rpc("model.stats"); setp(c, [LN((0, 19000, 0), (800, 19000, 0))], [V(1, 0, 1)], N(250), N(15)); st, _, e = solve(c)
    check("ByLengthEdge reject: normal not square to the line", any("not square" in x for x in e) and rpc("model.stats") == before, e)

    # ---------- 10 RectangularBoltPattern.ByRectangle on a plate (corner bolts on the corners, probe debug.boltrectdef)
    pl = add(G.PlateByPolygonComponent())
    setp(pl, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 20000, 0), Point3d(500, 20000, 0), Point3d(500, 20400, 0), Point3d(0, 20400, 0), Point3d(0, 20000, 0)])))], N(20))
    _, ph, _ = solve(pl)
    rect = GH_Curve(PolylineCurve(Polyline([Point3d(100, 20100, 20), Point3d(400, 20100, 20), Point3d(400, 20300, 20), Point3d(100, 20300, 20), Point3d(100, 20100, 20)])))
    c = add(G.RectangularBoltPatternByRectangleComponent())
    setp(c, [rect], I(4), I(3), S(ph[0]), I(2)); st, h, e = solve(c); m = ml(c)
    mids = sorted((round(p[0]), round(p[1])) for p in m[h[0]]["mids"]) if h else []
    want = sorted((x, y) for x in (100, 200, 300, 400) for y in (20100, 20200, 20300))
    check("ByRectangle 4x3: bolts on the corners and evenly between (Dx 100, Dy 100), plate gets 12 holes", st == ["created"] and not e and mids == want and list(ml(pl).values())[0]["holes"] == 12, (st, e, mids[:4], list(ml(pl).values())[0]["holes"]))
    setp(c, [rect], I(1), I(1), [], I(2)); st, h, e = solve(c); m = ml(c)
    check("ByRectangle 1x1: single bolt at the centre", st == ["updated"] and [round(v) for v in m[h[0]]["mids"][0][:2]] == [250, 20200], (st, e, m[h[0]]["mids"]))
    skew = GH_Curve(PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(300, 0, 0), Point3d(350, 200, 0), Point3d(50, 200, 0), Point3d(0, 0, 0)])))
    before = rpc("model.stats"); setp(c, [skew], I(2), I(2), [], I(2)); st, _, e = solve(c)
    check("ByRectangle reject: parallelogram", any("not a rectangle" in x for x in e) and rpc("model.stats") == before, e)
    # half off the plate: server-side in-part check (bolt fix)
    off = GH_Curve(PolylineCurve(Polyline([Point3d(300, 20100, 20), Point3d(600, 20100, 20), Point3d(600, 20300, 20), Point3d(300, 20300, 20), Point3d(300, 20100, 20)])))
    before = rpc("model.stats"); setp(c, [off], I(2), I(2), S(ph[0]), I(2)); st, _, e = solve(c)
    check("ByRectangle reject: half off the plate (server in-part check)", any("do not fall on" in x for x in e) and rpc("model.stats") == before, e)

    # ---------- 11 PlatePolycut.FromListCurves vs FromPolyCurve (one branch = one cut)
    p2 = add(G.PlateByPolygonComponent())
    setp(p2, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 21000 + 1000 * j, 0), Point3d(400, 21000 + 1000 * j, 0), Point3d(400, 21300 + 1000 * j, 0), Point3d(0, 21300 + 1000 * j, 0), Point3d(0, 21000 + 1000 * j, 0)]))) for j in range(2)], N(10))
    _, ph2, _ = solve(p2)
    v0 = {x["handle"]: x["volume"] for x in ml(p2).values()}
    def seg(a, b): return GH_Curve(LineCurve(Point3d(*a), Point3d(*b)))
    tri = [(100, 21100, 0), (300, 21100, 0), (200, 21250, 0)]
    c = add(G.PlatePolycutFromListCurvesComponent())
    # segments deliberately out of order / one reversed: JoinCurves must still close them
    setp(c, S(ph2[0]), {0: [seg(tri[1], tri[2]), seg(tri[0], tri[1]), seg(tri[0], tri[2])]}); st, h, e = solve(c)
    v1 = {x["handle"]: x["volume"] for x in ml(p2).values()}
    check("FromListCurves: 3 segments (shuffled, one reversed) -> triangle 200x150 cut, volume -150000 (+ AS overcut <= 10)", st == ["created"] and not e and 0 <= (v0[ph2[0]] - v1[ph2[0]]) - 150000 <= 10, (st, e, v0[ph2[0]] - v1[ph2[0]]))
    ref = add(G.PlatePolycutFromPolyCurveComponent())
    setp(ref, S(ph2[1]), [GH_Curve(PolylineCurve(Polyline([Point3d(x, y + 1000, z) for x, y, z in tri + [tri[0]]])))]); solve(ref)
    v2 = {x["handle"]: x["volume"] for x in ml(p2).values()}
    check("FromListCurves: same volume as FromPolyCurve with the same triangle", abs(v2[ph2[0]] - v2[ph2[1]]) < 1e-3, (v2[ph2[0]], v2[ph2[1]]))
    before = rpc("model.stats"); setp(c, S(ph2[0]), {0: [seg(tri[0], tri[1]), seg(tri[1], tri[2])]}); st, _, e = solve(c)
    check("FromListCurves reject: open chain", any("do not join into one closed polygon" in x for x in e) and rpc("model.stats") == before, e)
    arcseg = GH_Curve(Arc(Point3d(100, 21100, 0), Point3d(200, 21050, 0), Point3d(300, 21100, 0)).ToNurbsCurve())
    before = rpc("model.stats"); setp(c, S(ph2[0]), {0: [arcseg, seg(tri[1], tri[2]), seg(tri[2], tri[0])]}); st, _, e = solve(c)
    check("FromListCurves reject: arc segment", any("straight segment" in x for x in e) and rpc("model.stats") == before, e)

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

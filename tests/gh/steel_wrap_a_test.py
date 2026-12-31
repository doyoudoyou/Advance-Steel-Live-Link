#! python 3
# Steel wrap-up batch 1: BeamPolycut.ByLengthWidth / ByRectangle / FromListCurves,
# RectangularAnchorPattern.ByRectangle, RectangularShearStudsPattern.ByRectangle.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_swa_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Vector
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, LineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    TOP = 125.7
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
    def poly(*pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts] + [Point3d(*pts[0])])))
    def seg(a, b): return GH_Curve(LineCurve(Point3d(*a), Point3d(*b)))
    def vols(): return {x["handle"]: x.get("volume") for x in rpc("model.list")}
    def snap(): return (rpc("model.stats"), vols())

    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 1000 * k, 0) for k in range(5)], [P(3000, 1000 * k, 0) for k in range(5)], S(SEC)); _, bh, _ = solve(bc)
    v0 = vols()
    WEB = 200 * 100 * 6.0   # 200 x 100 window through the 6 mm web (probe 2.15: 120003.6)
    def removed(h): return v0[h] - vols()[h]

    # 1) ByLengthWidth centred / corner 0
    c1 = add(G.BeamPolycutByLengthWidthComponent())
    setp(c1, S(bh[0]), [P(1500, 0, 0)], [V(0, 1, 0)], [V(1, 0, 0)], N(200), N(100), I(-1)); st, _, e = solve(c1)
    check("ByLengthWidth centred 200x100 through the web: removed ~120000", st == ["created"] and not e and abs(removed(bh[0]) - WEB) < 10, (st, e, removed(bh[0])))
    # corner 0 at (1400, y, 50): local x = +X, local y = n x X = (0,1,0)x(1,0,0) = -Z -> rect x 1400..1600, z 50..-50 (same window)
    c1b = add(G.BeamPolycutByLengthWidthComponent())
    setp(c1b, S(bh[1]), [P(1400, 1000, 50)], [V(0, 1, 0)], [V(1, 0, 0)], N(200), N(100), I(0)); st, _, e = solve(c1b)
    check("ByLengthWidth corner 0 at (1400, 50): same window -> same removed volume", st == ["created"] and not e and abs(removed(bh[1]) - removed(bh[0])) < 1e-3, (st, e, removed(bh[1]), removed(bh[0])))
    st, _, _ = solve(c1); check("re-solve unchanged", st == ["unchanged"], st)
    # 2) ByRectangle drawn in XZ on the web
    c2 = add(G.BeamPolycutByRectangleComponent())
    setp(c2, S(bh[2]), [poly((1400, 2000, -50), (1600, 2000, -50), (1600, 2000, 50), (1400, 2000, 50))]); st, _, e = solve(c2)
    check("ByRectangle: same window -> same removed volume", st == ["created"] and not e and abs(removed(bh[2]) - removed(bh[0])) < 1e-3, (st, e, removed(bh[2])))
    # 3) FromListCurves: same rectangle as 4 shuffled segments, one reversed
    c3 = add(G.BeamPolycutFromListCurvesComponent())
    r = [(1400, 3000, -50), (1600, 3000, -50), (1600, 3000, 50), (1400, 3000, 50)]
    setp(c3, S(bh[3]), {0: [seg(r[2], r[3]), seg(r[0], r[1]), seg(r[2], r[1]), seg(r[3], r[0])]}); st, _, e = solve(c3)
    check("FromListCurves: 4 segments (shuffled, one reversed) -> same removed volume", st == ["created"] and not e and abs(removed(bh[3]) - removed(bh[0])) < 1e-3, (st, e, removed(bh[3])))
    # rejections
    rj = add(G.BeamPolycutByLengthWidthComponent())
    for name, args, msg in [("lengthVec parallel to normal", (S(bh[4]), [P(1500, 4000, 0)], [V(0, 1, 0)], [V(0, 2, 0)], N(200), N(100), I(-1)), "parallel to the normal"),
                            ("width 0", (S(bh[4]), [P(1500, 4000, 0)], [V(0, 1, 0)], [V(1, 0, 0)], N(200), N(0), I(-1)), "must be > 0")]:
        before = snap(); setp(rj, *args); st, _, e = solve(rj)
        check("ByLengthWidth reject: " + name, any(msg in x for x in e) and snap() == before, e)
    rr = add(G.BeamPolycutByRectangleComponent())
    before = snap(); setp(rr, S(bh[4]), [poly((1400, 4000, -50), (1600, 4000, -50), (1650, 4000, 50), (1450, 4000, 50))]); st, _, e = solve(rr)
    check("ByRectangle reject: parallelogram", any("not a rectangle" in x for x in e) and snap() == before, e)
    rl = add(G.BeamPolycutFromListCurvesComponent())
    before = snap(); setp(rl, S(bh[4]), {0: [seg(r[0], r[1]), seg(r[1], r[2])]}); st, _, e = solve(rl)
    check("FromListCurves reject: open chain", any("do not join" in x for x in e) and snap() == before, e)

    # 4) RectangularAnchorPattern.ByRectangle on a 400x300 t20 plate
    pc = add(G.PlateByPolygonComponent()); setp(pc, [poly((0, 6000, 0), (400, 6000, 0), (400, 6300, 0), (0, 6300, 0))], N(20)); _, ph, _ = solve(pc)
    a = add(G.RectangularAnchorPatternByRectangleComponent())
    setp(a, [poly((100, 6050, 20), (300, 6050, 20), (300, 6250, 20), (100, 6250, 20))], I(3), I(2), S(ph[0]), I(2)); st, _, e = solve(a)
    al = rpc("anchors.list", componentId=a.InstanceGuid.ToString("N"))
    mids = sorted((round(m[0]), round(m[1])) for m in al[0]["midpoints"]) if al else []
    check("Anchor ByRectangle 3x2: anchors at corners + middle (x 100/200/300, y 6050/6250), 6 holes",
          st == ["created"] and not e and mids == sorted((x, y) for x in (100, 200, 300) for y in (6050, 6250)) and [x for x in rpc("model.list") if x["handle"] == ph[0]][0]["holes"] == 6, (st, e, mids))
    before = snap(); setp(a, [poly((300, 6050, 20), (500, 6050, 20), (500, 6250, 20), (300, 6250, 20))], I(2), I(2), S(ph[0]), I(2)); st, _, e = solve(a)
    check("Anchor ByRectangle reject: half off the plate (server check), model unchanged", any("do not fall on" in x for x in e) and snap() == before, e)

    # 5) RectangularShearStudsPattern.ByRectangle on the top flange of beam 4
    s = add(G.RectangularShearStudsPatternByRectangleComponent())
    setp(s, [poly((1300, 3970, TOP), (1700, 3970, TOP), (1700, 4030, TOP), (1300, 4030, TOP))], S(bh[4]), N(100), N(19), I(3), I(2), I(2)); st, _, e = solve(s)
    sl = rpc("studs.list", componentId=s.InstanceGuid.ToString("N"))
    org = sorted((round(o[0]), round(o[1])) for o in sl[0]["origins"]) if sl else []
    check("Studs ByRectangle 3x2 on the top flange: x 1300/1500/1700, y 3970/4030, body z 125.7..225.7",
          st == ["created"] and not e and org == sorted((x, y) for x in (1300, 1500, 1700) for y in (3970, 4030)) and sl[0]["bodyZ"] == [125.7, 225.7], (st, e, org, sl and sl[0]["bodyZ"]))
    rs = add(G.RectangularShearStudsPatternByRectangleComponent())
    before = snap(); setp(rs, [poly((1300, 3970, TOP + 30), (1700, 3970, TOP + 30), (1700, 4030, TOP + 30), (1300, 4030, TOP + 30))], S(bh[4]), N(100), N(19), I(2), I(2), I(2)); st, _, e = solve(rs)
    check("Studs ByRectangle reject: rectangle 30 mm above the flange", any("do not stand on" in x for x in e) and snap() == before, e)

    # 6) bake: feature component locked, object components not
    n1 = c2.BakeFromMenu(); n2 = a.BakeFromMenu()
    check("bake: BeamPolycut.ByRectangle locked; anchor pattern not locked", n1 == 1 and c2.Locked and n2 == 1 and not a.Locked, (n1, c2.Locked, n2, a.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

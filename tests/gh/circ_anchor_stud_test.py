#! python 3
# Steel wrap-up batch 2: CircularAnchorPattern.AtCentrePoint / ByCircle, CircularShearStudsPattern.AtCentrePoint / ByCircle.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_cas_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Plane, GH_Vector, GH_Circle
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane, Circle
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
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z)); V = lambda x, y, z: GH_Vector(Vector3d(x, y, z))
    XY = [GH_Plane(Plane.WorldXY)]
    def sq(cx, cy, h=200, z=0):
        return GH_Curve(PolylineCurve(Polyline([Point3d(cx - h, cy - h, z), Point3d(cx + h, cy - h, z), Point3d(cx + h, cy + h, z), Point3d(cx - h, cy + h, z), Point3d(cx - h, cy - h, z)])))
    def holes(): return {x["handle"]: x.get("holes") for x in rpc("model.list")}
    def snap(): return (rpc("model.stats"), holes(), rpc("studs.weldpoints"))
    def polar(pts, cx, cy):
        return sorted(((round(math.hypot(m[0] - cx, m[1] - cy), 3), round(math.degrees(math.atan2(m[1] - cy, m[0] - cx)), 1)) for m in pts), key=lambda t: t[1])
    def even(pol, n, r): return len(pol) == n and all(abs(p[0] - r) < 2e-3 for p in pol) and all(abs((pol[(i + 1) % n][1] - pol[i][1]) % 360 - 360.0 / n) < 0.2 for i in range(n))

    pc = add(G.PlateByPolygonComponent()); setp(pc, [sq(0, 1000 * k) for k in range(3)], N(20)); _, ph, _ = solve(pc)
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 5000 + 1000 * k, 0) for k in range(3)], [P(3000, 5000 + 1000 * k, 0) for k in range(3)], S(SEC)); _, bh, _ = solve(bc)

    # ---- anchors
    a = add(G.CircularAnchorPatternAtCentrePointComponent())
    setp(a, [P(0, 0, 20)], XY, N(120), S(ph[0]), I(2), I(6)); st, _, e = solve(a)
    al = rpc("anchors.list", componentId=a.InstanceGuid.ToString("N"))
    pol = polar(al[0]["midpoints"], 0, 0) if al else []
    check("CircularAnchor AtCentrePoint 6 x r120: created, evenly spaced on r120, 6 holes", st == ["created"] and not e and even(pol, 6, 120) and holes()[ph[0]] == 6, (st, e, pol, holes()[ph[0]]))
    st, _, _ = solve(a); check("re-solve unchanged", st == ["unchanged"], st)
    setp(a, [P(0, 0, 20)], XY, N(150), S(ph[0]), I(0), I(8)); st, _, e = solve(a)
    pol = polar(rpc("anchors.list", componentId=a.InstanceGuid.ToString("N"))[0]["midpoints"], 0, 0)
    check("update to 8 x r150 on site: updated, 8 holes (old ones gone)", st == ["updated"] and not e and even(pol, 8, 150) and holes()[ph[0]] == 8, (st, e, pol, holes()[ph[0]]))
    ac = add(G.CircularAnchorPatternByCircleComponent())
    setp(ac, [GH_Circle(Circle(Plane(Point3d(0, 1000, 20), Vector3d.ZAxis), 100))], [V(0, 1, 0)], S(ph[1]), I(2), I(5)); st, _, e = solve(ac)
    pol = polar(rpc("anchors.list", componentId=ac.InstanceGuid.ToString("N"))[0]["midpoints"], 0, 1000)
    L("INFO ByCircle refVec Y 5 anchors world angles " + str([p[1] for p in pol]))
    check("CircularAnchor ByCircle r100 x 5 (refVec Y): radius from circle, 5 holes", st == ["created"] and not e and even(pol, 5, 100) and holes()[ph[1]] == 5, (st, e, pol))
    ra = add(G.CircularAnchorPatternAtCentrePointComponent())
    for name, args, msg in [("circle off the plate", ([P(0, 2000, 20)], XY, N(300), S(ph[2]), I(2), I(6)), "do not fall on"),
                            ("radius 0", ([P(0, 2000, 20)], XY, N(0), S(ph[2]), I(2), I(6)), "radius must be > 0"),
                            ("M20 anchors overlap (12 on r30)", ([P(0, 2000, 20)], XY, N(30), S(ph[2]), I(2), I(12)), "overlap"),
                            ("1 anchor", ([P(0, 2000, 20)], XY, N(100), S(ph[2]), I(2), I(1)), ">= 2")]:
        before = snap(); setp(ra, *args); st, _, e = solve(ra)
        check("CircularAnchor reject: " + name, any(msg in x for x in e) and snap() == before, (e, "" if snap() == before else "MODEL CHANGED"))

    # ---- studs
    s = add(G.CircularShearStudsPatternAtCentrePointComponent())
    setp(s, [P(1500, 5000, TOP)], XY, N(60), S(bh[0]), N(120), N(19), I(6), I(2)); st, _, e = solve(s)
    sl = rpc("studs.list", componentId=s.InstanceGuid.ToString("N"))
    pol = polar(sl[0]["origins"], 1500, 5000) if sl else []
    check("CircularStuds AtCentrePoint 6 x r60 d19 L120: on the circle, body z 125.7..245.7", st == ["created"] and not e and even(pol, 6, 60) and sl[0]["bodyZ"] == [125.7, 245.7], (st, e, pol, sl and sl[0]["bodyZ"]))
    w0 = len(rpc("studs.weldpoints"))
    setp(s, [P(1500, 5000, TOP)], XY, N(50), S(bh[0]), N(100), N(16), I(5), I(2)); st, _, e = solve(s); sl = rpc("studs.list", componentId=s.InstanceGuid.ToString("N"))
    check("update 5 x r50 d16 L100: updated, body z 125.7..225.7, still one weld point", st == ["updated"] and not e and even(polar(sl[0]["origins"], 1500, 5000), 5, 50) and sl[0]["bodyZ"] == [125.7, 225.7] and len(rpc("studs.weldpoints")) == w0, (st, e, sl[0]["bodyZ"], len(rpc("studs.weldpoints")), w0))
    sc = add(G.CircularShearStudsPatternByCircleComponent())
    setp(sc, [GH_Circle(Circle(Plane(Point3d(1000, 6000, TOP), Vector3d.ZAxis), 50))], [V(1, 0, 0)], S(bh[1]), N(80), N(13), I(9), I(2)); st, _, e = solve(sc)
    sl = rpc("studs.list", componentId=sc.InstanceGuid.ToString("N"))
    check("CircularStuds ByCircle 9 x r50 (Dynamo default count): on the circle, body z 125.7..205.7", st == ["created"] and not e and even(polar(sl[0]["origins"], 1000, 6000), 9, 50) and sl[0]["bodyZ"] == [125.7, 205.7], (st, e, sl and sl[0]["bodyZ"]))
    rs = add(G.CircularShearStudsPatternAtCentrePointComponent())
    for name, args, msg in [("circle wider than the flange (r100 on a 146 wide flange)", ([P(1500, 7000, TOP)], XY, N(100), S(bh[2]), N(100), N(19), I(6), I(2)), "do not fall on"),
                            ("centre 40 mm above the flange", ([P(1500, 7000, TOP + 40)], XY, N(50), S(bh[2]), N(100), N(19), I(6), I(2)), "do not stand on"),
                            ("studs overlap (12 x d19 on r30)", ([P(1500, 7000, TOP)], XY, N(30), S(bh[2]), N(100), N(19), I(12), I(2)), "overlap"),
                            ("radius 0", ([P(1500, 7000, TOP)], XY, N(0), S(bh[2]), N(100), N(19), I(6), I(2)), "patternRadius")]:
        before = snap(); setp(rs, *args); st, _, e = solve(rs)
        check("CircularStuds reject: " + name, any(msg in x for x in e) and snap() == before, (e, "" if snap() == before else "MODEL CHANGED"))

    # ---- remove + bake
    d.RemoveObject(sc, False); sc.RemovedFromDocument(d)
    check("remove ByCircle studs: pattern and its weld point gone", len(rpc("studs.list", componentId=sc.InstanceGuid.ToString("N"))) == 0 and len(rpc("studs.weldpoints")) == w0, len(rpc("studs.weldpoints")))
    n = ac.BakeFromMenu()
    check("bake anchors: not locked, new linked copy", n == 1 and not ac.Locked and len(rpc("anchors.list", componentId=ac.InstanceGuid.ToString("N"))) == 1, (n, ac.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

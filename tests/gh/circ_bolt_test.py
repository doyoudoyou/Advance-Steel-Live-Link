#! python 3
# CircularBoltPattern.AtCentrePoint / ByCircle on 400x400 t20 plates.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_circbolt_result.txt"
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
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [sq(0, 1000 * k) for k in range(4)] + [sq(0, 3000, 200, 20)], N(20)); st, ph, e = solve(pc)
    check("5 plates (plate 4 stacked on plate 3)", st == ["created"] * 5 and not e, (st, e))
    def holes(): return {x["handle"]: x.get("holes") for x in rpc("model.list")}
    def cl(c): return rpc("circbolts.list", componentId=c.InstanceGuid.ToString("N"))
    def snap(): return (rpc("model.stats"), holes(), sorted((x["handle"], x["count"]) for x in rpc("circbolts.list")))
    def polar(l, cx, cy, ux=(1, 0), uy=(0, 1)):
        out = []
        for m in l["midpoints"]:
            dx, dy = m[0] - cx, m[1] - cy
            ex, ey = dx * ux[0] + dy * ux[1], dx * uy[0] + dy * uy[1]
            out.append((round(math.hypot(ex, ey), 3), round(math.degrees(math.atan2(ey, ex)), 1)))
        return sorted(out, key=lambda t: t[1])

    # 1) AtCentrePoint defaults (6, r100, d20), standalone
    a = add(G.CircularBoltPatternAtCentrePointComponent())
    setp(a, [P(0, 0, 20)], XY); st, _, e = solve(a); l = cl(a)
    check("AtCentrePoint defaults: 6 bolts r100 d20 created", st == ["created"] and not e and l and l[0]["count"] == 6 and l[0]["radius"] == 100 and l[0]["diameter"] == 20, (st, e, l))
    pol = polar(l[0], 0, 0) if l else []
    L("INFO default angles " + str([p[1] for p in pol]))
    check("all 6 on radius 100, 60 deg apart", all(abs(p[0] - 100) < 1e-3 for p in pol) and all(abs((pol[i + 1][1] - pol[i][1]) - 60) < 0.2 for i in range(5)), pol)
    st, _, _ = solve(a); check("re-solve unchanged", st == ["unchanged"], st)
    # 2) update: 5 bolts r80 connected to plate 0, in shop
    setp(a, [P(0, 0, 20)], XY, N(80), S(ph[0]), I(2), I(5), N(16)); st, _, e = solve(a); l = cl(a)
    check("5 x r80 d16 on plate 0: updated, plate 5 holes", st == ["updated"] and not e and l[0]["count"] == 5 and holes()[ph[0]] == 5, (st, e, holes()[ph[0]]))
    pol = polar(l[0], 0, 0)
    check("5 on radius 80, 72 deg apart", all(abs(p[0] - 80) < 1e-3 for p in pol) and all(abs((pol[i + 1][1] - pol[i][1]) - 72) < 0.2 for i in range(4)), pol)
    # 3) rotated CS: 45 deg; angles must follow the CS (same local angles as world-aligned)
    b = add(G.CircularBoltPatternAtCentrePointComponent())
    rot = [GH_Plane(Plane(Point3d(0, 1000, 20), Vector3d(1, 1, 0), Vector3d(-1, 1, 0)))]
    setp(b, [P(0, 1000, 20)], rot, N(100), S(ph[1]), I(0), I(6), N(20)); st, _, e = solve(b); l = cl(b)
    s2 = 1 / math.sqrt(2)
    loc = polar(l[0], 0, 1000, (s2, s2), (-s2, s2)) if l else []
    check("rotated 45 deg CS, on site: same local angles as default (-150..150), 6 holes", st == ["created"] and not e and [p[1] for p in loc] == [-150, -90, -30, 30, 90, 150] and holes()[ph[1]] == 6, (st, e, loc, holes()[ph[1]]))
    # 4) ByCircle: circle r120 at plate 2, reference vector X
    c = add(G.CircularBoltPatternByCircleComponent())
    setp(c, [GH_Circle(Circle(Plane(Point3d(0, 2000, 20), Vector3d.ZAxis), 120))], [V(1, 0, 0)], S(ph[2]), I(2), I(8), N(20)); st, _, e = solve(c); l = cl(c)
    pol = polar(l[0], 0, 2000) if l else []
    check("ByCircle r120 x 8: radius from the circle, 45 deg apart, 8 holes", st == ["created"] and not e and all(abs(p[0] - 120) < 1e-3 for p in pol) and len(pol) == 8 and holes()[ph[2]] == 8, (st, e, pol, holes()[ph[2]]))
    # 5) ByCircle: reference vector Y -> pattern rotated 90 deg vs X
    setp(c, [GH_Circle(Circle(Plane(Point3d(0, 2000, 20), Vector3d.ZAxis), 120))], [V(0, 1, 0)], S(ph[2]), I(2), I(5), N(20)); st, _, e = solve(c); l = cl(c)
    pol = polar(l[0], 0, 2000)
    L("INFO ByCircle refVec Y, 5 bolts, world angles " + str([p[1] for p in pol]))
    check("ByCircle refVec Y, 5 bolts: updated, one bolt on world -X (local +Y = world -X)", st == ["updated"] and any(abs(abs(p[1]) - 180) < 0.2 for p in pol) and holes()[ph[2]] == 5, (st, e, pol))
    # 6) through 2 stacked plates
    t = add(G.CircularBoltPatternAtCentrePointComponent())
    setp(t, [P(0, 3000, 40)], XY, N(100), S(ph[3], ph[4]), I(2), I(4), N(20)); st, _, e = solve(t)
    check("through 2 stacked plates: 4 holes each", st == ["created"] and not e and holes()[ph[3]] == 4 and holes()[ph[4]] == 4, (st, e, holes()[ph[3]], holes()[ph[4]]))
    # 7) rejections
    r = add(G.CircularBoltPatternAtCentrePointComponent())
    bad = [
        ("circle completely off the plate (AS would silently add 0 holes)", ([P(0, 3000, 20)], XY, N(300), S(ph[3]), I(2), I(8), N(20)), "do not fall on"),
        ("circle half off the plate", ([P(150, 3000, 20)], XY, N(100), S(ph[3]), I(2), I(6), N(20)), "do not fall on"),
        ("bolts overlap (12 x d30 on r50)", ([P(0, 3000, 20)], XY, N(50), [], I(2), I(12), N(30)), "overlap"),
        ("1 bolt", ([P(0, 3000, 20)], XY, N(100), [], I(2), I(1), N(20)), ">= 2"),
        ("radius 0", ([P(0, 3000, 20)], XY, N(0), [], I(2), I(6), N(20)), "radius must be > 0"),
        ("connection type 3", ([P(0, 3000, 20)], XY, N(100), [], I(3), I(6), N(20)), "boltConnectionType"),
        ("unknown handle", ([P(0, 3000, 20)], XY, N(100), S("FFFFF"), I(2), I(6), N(20)), "no object"),
    ]
    for name, args, msg in bad:
        before = snap(); setp(r, *args); st, _, e = solve(r); after = snap()
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))
    cb = add(G.CircularBoltPatternByCircleComponent())
    before = snap(); setp(cb, [GH_Circle(Circle(Plane(Point3d(0, 2000, 20), Vector3d.ZAxis), 120))], [V(0, 0, 3)], [], I(2), I(6), N(20)); st, _, e = solve(cb)
    check("ByCircle reject: reference vector parallel to the normal", any("parallel to the circle normal" in x for x in e) and snap() == before, e)
    # 8) remove component: bolts and holes go
    d.RemoveObject(b, False); b.RemovedFromDocument(d)
    check("component removed: pattern deleted, plate 1 holes back to 0", len(cl(b)) == 0 and holes()[ph[1]] == 0, holes()[ph[1]])
    # 9) bake: object -> not locked, new linked copy
    n = a.BakeFromMenu()
    check("bake: 1 baked, not locked, new linked pattern", n == 1 and not a.Locked and len(cl(a)) == 1, (n, a.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

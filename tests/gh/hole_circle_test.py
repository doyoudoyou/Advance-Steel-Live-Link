#! python 3
# PlateHoles.CircularHoleByCS against AS2027 (headless Rhino).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_holecircle_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Curve, GH_Number, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane, Transform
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
    def rect(x0, y0, w, h, xf=None):
        pts = [Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), Point3d(x0, y0, 0)]
        if xf is not None:
            for p in pts: p.Transform(xf)
        return GH_Curve(PolylineCurve(Polyline(pts)))
    def PL(o, x=Vector3d(1, 0, 0), y=Vector3d(0, 1, 0)): return GH_Plane(Plane(o, x, y))

    tilt = Transform.Rotation(math.radians(30), Vector3d(1, 0, 0), Point3d(0, 2000, 0))
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [rect(0, 0, 400, 400), rect(0, 1000, 400, 400, None), rect(0, 2000, 400, 400, tilt)], N(10, 40, 10))
    st, ph, e = solve(pc); check("plates created", st == ["created"] * 3 and not e, (st, e))
    A, B, C = ph
    hc = add(G.PlateHolesCircleComponent()); hid = hc.InstanceGuid.ToString("N")
    def holes():
        r = rpc("holes.list", componentId=hid)
        for x in r: x["plateBodyVolume"] = round(x["plateBodyVolume"], 3)   # float noise ~1e-10 between reads (tilted plate)
        return r

    def circle_ok(x, cx, cy, n, r):
        o = x["origins"]
        if len(o) != n: return False, ("count", len(o))
        rr = [math.hypot(p[0] - cx, p[1] - cy) for p in o]
        ang = sorted(math.degrees(math.atan2(p[1] - cy, p[0] - cx)) % 360 for p in o)
        gaps = [(ang[(i + 1) % n] - ang[i]) % 360 for i in range(n)] if n > 1 else [360]
        ok = all(abs(v - r) < 1e-3 for v in rr) and all(abs(g - 360.0 / n) < 1e-3 for g in gaps)
        return ok, {"radii": [round(v, 3) for v in rr], "angles": [round(a, 3) for a in ang]}

    # 1) 6 holes d22 on R100 about plate centre
    setp(hc, S(A), [PL(Point3d(200, 200, 0))], I(6), N(100), N(22))
    st, hh, e = solve(hc); r = holes()
    check("6 x d22 on R100: created", st == ["created"] and not e and len(r) == 1, (st, e))
    if r:
        x = r[0]; ok, info = circle_ok(x, 200, 200, 6, 100)
        check("6 holes, pattern circle, radius 100, diameter 22", x["plateHoles"] == 6 and x["pattern"] == "circle" and abs(x["radius"] - 100) < 1e-6 and abs(x["diameter"] - 22) < 1e-6, x)
        check("holes at distance 100 from the centre, 60 deg apart", ok, info)
        check("all 6 hole walls span 10 mm", len(x["depths"]) == 6 and all(abs(v - 10) < 1e-3 for v in x["depths"]), x["depths"])
        L("INFO start angles (X axis +X): %s" % info.get("angles") if isinstance(info, dict) else info)
    st, hh2, _ = solve(hc); check("re-solve unchanged", st == ["unchanged"] and hh2 == hh, (st, hh, hh2))

    # 2) rotate X axis 45 deg -> pattern rotates (record start angle)
    xa = Vector3d(1, 1, 0); xa.Unitize(); ya = Vector3d(-1, 1, 0); ya.Unitize()
    setp(hc, S(A), [PL(Point3d(200, 200, 0), xa, ya)], I(6), N(100), N(22))
    st, _, e = solve(hc); r = holes()
    if r:
        ok, info = circle_ok(r[0], 200, 200, 6, 100)
        check("X axis at 45 deg: updated, still a 60-deg circle", st == ["updated"] and not e and ok, (st, e, info))
        L("INFO start angles (X axis 45deg): %s" % (info.get("angles") if isinstance(info, dict) else info))

    # 3) change count and radius
    setp(hc, S(A), [PL(Point3d(200, 200, 0))], I(8), N(150), N(18))
    st, _, e = solve(hc); r = holes()
    if r:
        ok, info = circle_ok(r[0], 200, 200, 8, 150)
        check("8 x d18 on R150: updated, 45 deg apart, old 6 gone", st == ["updated"] and not e and ok and r[0]["plateHoles"] == 8, (st, e, info, r[0]["plateHoles"]))

    # 4) single hole on the circle
    setp(hc, S(A), [PL(Point3d(200, 200, 0))], I(1), N(50), N(30))
    st, _, e = solve(hc); r = holes()
    check("1 hole on R50", st == ["updated"] and not e and r and r[0]["plateHoles"] == 1 and abs(math.hypot(r[0]["origins"][0][0] - 200, r[0]["origins"][0][1] - 200) - 50) < 1e-3, (st, e, r and r[0]["origins"]))

    # 5) per-plate values: t40 and tilted plate
    o3 = Point3d(200, 2200, 0); o3.Transform(tilt); y3 = Vector3d(0, 1, 0); y3.Transform(tilt)
    setp(hc, S(A, B, C), [PL(Point3d(200, 200, 0)), PL(Point3d(200, 1200, 0)), PL(o3, Vector3d(1, 0, 0), y3)], I(4, 6, 5), N(100, 120, 90), N(20, 26, 22))
    st, _, e = solve(hc); r = sorted(holes(), key=lambda x: x["idx"])
    check("three plates: counts 4 / 6 / 5", not e and [x["plateHoles"] for x in r] == [4, 6, 5], (st, e, [x["plateHoles"] for x in r]))
    if len(r) == 3:
        check("t40 plate: 6 walls span 40 mm", all(abs(v - 40) < 1e-3 for v in r[1]["depths"]) and len(r[1]["depths"]) == 6, r[1]["depths"])
        check("tilted plate: 5 walls span 10 mm along the tilted normal", all(abs(v - 10) < 1e-3 for v in r[2]["depths"]) and len(r[2]["depths"]) == 5, r[2]["depths"])
        dist = [math.sqrt(sum((p[k] - o3[k]) ** 2 for k in range(3))) for p in r[2]["origins"]]
        L("INFO tilted origins distance to the given centre: %s (centre is projected onto the top face, so ~sqrt(90^2+10^2) if the given origin was on the bottom face)" % [round(v, 3) for v in dist])

    # 6) rejections, nothing changes
    before = holes()
    for name, args, frag in [
        ("holes overlap on the circle", (S(A), [PL(Point3d(200, 200, 0))], I(12), N(30), N(22)), "overlap"),
        ("zero radius", (S(A), [PL(Point3d(200, 200, 0))], I(6), N(0), N(22)), "radius must be > 0"),
        ("zero diameter", (S(A), [PL(Point3d(200, 200, 0))], I(6), N(100), N(0)), "diameter must be > 0"),
        ("zero holes", (S(A), [PL(Point3d(200, 200, 0))], I(0), N(100), N(22)), "noOfHoles must be >= 1"),
        ("plane not parallel", (S(A), [PL(Point3d(200, 200, 0), Vector3d(1, 0, 0), Vector3d(0, 0, 1))], I(6), N(100), N(22)), "parallel to the plate"),
        ("circle partly outside the plate", (S(A), [PL(Point3d(200, 200, 0))], I(6), N(300), N(22)), "do not go through"),
        ("list length mismatch", (S(A), [PL(Point3d(200, 200, 0))], I(6, 6), N(100), N(22)), "1 value or one per plate"),
    ]:
        setp(hc, *args); st, _, e = solve(hc); L("INFO %s -> %s" % (name, e))
        check("rejected: " + name, len(e) == 1 and frag in e[0], (st, e))
    after = holes()
    def diff(b, a):
        out = ["count %d -> %d" % (len(b), len(a))]
        for x, y in zip(sorted(b, key=lambda z: z["idx"]), sorted(a, key=lambda z: z["idx"])):
            for k in sorted(set(x) | set(y)):
                if x.get(k) != y.get(k): out.append("idx%s.%s: %s -> %s" % (x["idx"], k, json.dumps(x.get(k))[:120], json.dumps(y.get(k))[:120]))
        return out
    check("rejections changed nothing", after == before, "" if after == before else diff(before, after))

    # 7) rect and circle components on the same plate coexist
    rc = add(G.PlateHolesRectComponent())
    setp(rc, S(A), [PL(Point3d(200, 200, 0))], I(1), I(1), N(0), N(0), N(30))
    st, _, e = solve(rc)
    plate_holes = [x for x in rpc("model.list", componentId=pc.InstanceGuid.ToString("N")) if x["handle"] == A][0]["holes"]
    check("rect component adds a centre hole next to the 4 circle holes (plate has 5)", st == ["created"] and not e and plate_holes == 5, (st, e, plate_holes))
    d.RemoveObject(hc, False); time.sleep(1)
    left = [x for x in rpc("model.list", componentId=pc.InstanceGuid.ToString("N")) if x["handle"] == A][0]["holes"]
    check("deleting the circle component keeps the rect hole (plate has 1)", holes() == [] and left == 1, (holes(), left))
    d.RemoveObject(rc, False)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

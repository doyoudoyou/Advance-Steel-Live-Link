#! python 3
# UnFoldedBeam.ByPolyCurve / ByArc / ByThreePointArc.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_unfold_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Number, GH_Curve, GH_Point, GH_Vector, GH_Arc
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane, Arc, LineCurve, ArcCurve, PolyCurve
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
    N = lambda *a: [GH_Number(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z)); V = lambda x, y, z: GH_Vector(Vector3d(x, y, z))
    def pl(*pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts])))
    def ml(c): return {x["handle"]: x for x in rpc("model.list", componentId=c.InstanceGuid.ToString("N"))}
    def box(x): return [round(v, 1) for v in x["bmin"] + x["bmax"]]
    def close(a, b, t=0.2): return len(a) == len(b) and all(abs(p - q) <= t for p, q in zip(a, b))
    Z = [V(0, 0, 1)]

    # 1) L section along X, drawn in world YZ at the start (x=0): leg up 100, leg along +Y 60; t5
    c = add(G.UnFoldedBeamByPolyCurveComponent())
    setp(c, [pl((0, 0, 100), (0, 0, 0), (0, 60, 0))], Z, [P(0, 0, 0)], [P(1000, 0, 0)], N(5)); st, h, e = solve(c); m = ml(c)
    L("INFO L along X: " + str(m and box(m[h[0]])))
    # this direction (down, then +Y, looking along +X) puts the thickness on the inside of the L: (100 + 60 - 5) x 5 x 1000
    check("ByPolyCurve L along X: created, thickness inside -> volume 775000", st == ["created"] and not e and abs(m[h[0]]["volume"] - 775000) < 1, (st, e, m and m[h[0]]["volume"]))
    b = box(m[h[0]]) if h else []
    check("L along X: legs where drawn (y 0..60, z 0..100), thickness 5 outside the drawn lines", b and abs(b[4] - 60) < 0.2 and abs(b[5] - 100) < 0.2 and abs(b[1] - 0) < 5.2 and abs(b[2] - 0) < 5.2 and b[1] >= -5.2 and b[2] >= -5.2, b)
    st, _, _ = solve(c); check("re-solve unchanged", st == ["unchanged"], st)
    # 2) reversed curve -> thickness on the other side; same volume
    setp(c, [pl((0, 60, 0), (0, 0, 0), (0, 0, 100))], Z, [P(0, 0, 0)], [P(1000, 0, 0)], N(5)); st, h, e = solve(c); m = ml(c); b2 = box(m[h[0]])
    L("INFO reversed: " + str(b2))
    check("reversed curve: updated, same volume, box differs (thickness flipped side)", st == ["updated"] and abs(m[h[0]]["volume"] - 825000) < 1 and not close(b, b2, 0.5), (st, b, b2))
    # 3) beam along world Y, L drawn in world XZ plane at y = 2000
    c2 = add(G.UnFoldedBeamByPolyCurveComponent())
    setp(c2, [pl((0, 2000, 100), (0, 2000, 0), (60, 2000, 0))], Z, [P(0, 2000, 0)], [P(0, 3000, 0)], N(5)); st, h, e = solve(c2); m = ml(c2); b3 = box(m[h[0]]) if h else []
    check("beam along Y, L in XZ: legs where drawn (x 0..60, z 0..100)", st == ["created"] and not e and abs(b3[3] - 60) < 0.2 and abs(b3[5] - 100) < 0.2 and b3[0] >= -5.2 and b3[2] >= -5.2, (st, e, b3))
    # 4) rounded corner (line - tangent arc r20 - line)
    seg1 = LineCurve(Point3d(0, 4000, 100), Point3d(0, 4000, 20))
    arc = Arc(Point3d(0, 4000, 20), Point3d(0, 4000 + 20 - 20 * math.cos(math.pi / 4), 20 - 20 * math.sin(math.pi / 4)), Point3d(0, 4020, 0))
    seg3 = LineCurve(Point3d(0, 4020, 0), Point3d(0, 4060, 0))
    pc = PolyCurve(); pc.Append(seg1); pc.Append(ArcCurve(arc)); pc.Append(seg3)
    pc.Reverse()   # thickness outside, the mirror image of probe A5 -> same volume
    c3 = add(G.UnFoldedBeamByPolyCurveComponent())
    setp(c3, [GH_Curve(pc)], Z, [P(0, 4000, 0)], [P(1000, 4000, 0)], N(5)); st, h, e = solve(c3); m = ml(c3)
    check("rounded corner r20: created, volume matches probe A5 (772207.5)", st == ["created"] and not e and abs(m[h[0]]["volume"] - 772207.5) < 1, (st, e, m and m[h[0]]["volume"]))
    # 5) ByArc: half circle r50 at the start of a beam along X (section in YZ, bulging +Z)
    a = Arc(Point3d(0, 5950, 0), Point3d(0, 6000, 50), Point3d(0, 6050, 0))
    c4 = add(G.UnFoldedBeamByArcComponent())
    setp(c4, [GH_Arc(a)], Z, [P(0, 6000, 0)], [P(1000, 6000, 0)], N(5)); st, h, e = solve(c4); m = ml(c4); b5 = box(m[h[0]]) if h else []
    L("INFO ByArc half circle: vol %s box %s (pi*(55^2-50^2)/2*1000 = %.1f, inner %.1f)" % (m and m[h[0]]["volume"], b5, math.pi * (55 ** 2 - 50 ** 2) / 2 * 1000, math.pi * (50 ** 2 - 45 ** 2) / 2 * 1000))
    check("ByArc half circle r50: created, spans y 5950..6050 and z up to 50 (+t)", st == ["created"] and not e and b5[1] <= 5950.2 and b5[4] >= 6049.8 and 49.8 <= b5[5] <= 55.2, (st, e, b5))
    # 6) ByThreePointArc same arc -> same volume
    c5 = add(G.UnFoldedBeamByThreePointArcComponent())
    setp(c5, [P(0, 7950, 0)], [P(0, 8000, 50)], [P(0, 8050, 0)], Z, [P(0, 8000, 0)], [P(1000, 8000, 0)], N(5)); st, h, e = solve(c5); m5 = ml(c5)
    check("ByThreePointArc: same volume as ByArc", st == ["created"] and not e and abs(m5[h[0]]["volume"] - list(ml(c4).values())[0]["volume"]) < 1e-3, (st, e))
    # 7) rejections
    r = add(G.UnFoldedBeamByPolyCurveComponent())
    bad = [
        ("section not at the start point", ([pl((500, 10000, 100), (500, 10000, 0), (500, 10060, 0))], Z, [P(0, 10000, 0)], [P(1000, 10000, 0)], N(5)), "off the plane"),
        ("orientation parallel to the beam", ([pl((0, 10000, 100), (0, 10000, 0), (0, 10060, 0))], [V(1, 0, 0)], [P(0, 10000, 0)], [P(1000, 10000, 0)], N(5)), "parallel to the beam"),
        ("thickness 0", ([pl((0, 10000, 100), (0, 10000, 0), (0, 10060, 0))], Z, [P(0, 10000, 0)], [P(1000, 10000, 0)], N(0)), "thickness"),
        ("closed section", ([pl((0, 10000, 100), (0, 10000, 0), (0, 10060, 0), (0, 10000, 100))], Z, [P(0, 10000, 0)], [P(1000, 10000, 0)], N(5)), "closed"),
    ]
    kinked = PolyCurve(); kinked.Append(LineCurve(Point3d(0, 10000, 100), Point3d(0, 10000, 20))); kinked.Append(ArcCurve(Arc(Point3d(0, 10000, 20), Point3d(0, 10030, 30), Point3d(0, 10060, 20))))
    bad.append(("arc not tangent", ([GH_Curve(kinked)], Z, [P(0, 10000, 0)], [P(1000, 10000, 0)], N(5)), "not tangent"))
    for name, args, msg in bad:
        before = rpc("model.stats"); setp(r, *args); st, _, e = solve(r)
        check("reject: " + name, any(msg in x for x in e) and rpc("model.stats") == before, e)
    # 8) bake: host object, not locked
    n = c.BakeFromMenu()
    check("bake: 1 baked, not locked, new linked copy", n == 1 and not c.Locked and len(ml(c)) == 1, (n, c.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

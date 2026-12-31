#! python 3
# RectangularShearStudsPattern.AtCentrePoint on UB254 beams (top flange z = 125.7) and a plate.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_stud_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane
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
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    XY = [GH_Plane(Plane.WorldXY)]
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 1000 * k, 0) for k in range(4)], [P(3000, 1000 * k, 0) for k in range(4)], S(SEC))
    st, bh, e = solve(bc); check("4 beams created", st == ["created"] * 4 and not e, (st, e))
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 5000, 0), Point3d(400, 5000, 0), Point3d(400, 5300, 0), Point3d(0, 5300, 0), Point3d(0, 5000, 0)])))], N(20))
    st, ph, e = solve(pc)
    def sl(c): return rpc("studs.list", componentId=c.InstanceGuid.ToString("N"))
    def wps(): return rpc("studs.weldpoints")
    def vols(): return {x["handle"]: round(x.get("volume") or 0, 1) for x in rpc("model.list")}
    def snap(): return (rpc("model.stats"), sorted((x["handle"], x["count"]) for x in rpc("studs.list")), wps())
    wp0 = wps()

    # --- 1) 3x2 on beam 0, d22 L150 (the size the Dynamo order would lose)
    s1 = add(G.RectangularShearStudsPatternComponent())
    v0 = vols()[bh[0]]
    setp(s1, [P(1500, 0, TOP)], XY, S(bh[0]), N(150), N(22), I(3), I(2), N(200), N(60), I(2)); st, _, e = solve(s1)
    l = sl(s1)
    check("3x2 d22 L150: created", st == ["created"] and not e and len(l) == 1, (st, e))
    check("body: z from the flange top 125.7 to 275.7 (= length 150)", l and l[0]["bodyZ"] == [125.7, 275.7], l and l[0]["bodyZ"])
    org = sorted((round(o[0]), round(o[1])) for o in l[0]["origins"]) if l else []
    check("positions centred on the point: x 1300/1500/1700, y -30/30", org == [(1300, -30), (1300, 30), (1500, -30), (1500, 30), (1700, -30), (1700, 30)], org)
    check("connected to the beam; beam volume unchanged; a weld point was added", l and bh[0].upper() in l[0]["connected"] and vols()[bh[0]] == v0 and len(wps()) == len(wp0) + 1, (l and l[0]["connected"], len(wps()), len(wp0)))
    L("INFO stud body volume %s (6 x 16-gon r11 x 150 = %.1f)" % (l[0]["bodyVolume"], 6 * 0.5 * 16 * 11 * 11 * math.sin(math.pi / 8) * 150))
    st, _, _ = solve(s1); check("re-solve: unchanged", st == ["unchanged"], st)
    # --- 2) update size: body follows
    setp(s1, [P(1500, 0, TOP)], XY, S(bh[0]), N(100), N(19), I(3), I(2), N(200), N(60), I(2)); st, _, e = solve(s1)
    l = sl(s1)
    check("size 19 x 100: updated, body z 125.7..225.7", st == ["updated"] and not e and l[0]["bodyZ"] == [125.7, 225.7], (st, e, l and l[0]["bodyZ"]))
    L("INFO weld points after the update: %d (before the pattern %d)" % (len(wps()), len(wp0)))
    check("update leaves no orphan weld point (still exactly 1 for this pattern)", len(wps()) == len(wp0) + 1, (len(wps()), len(wp0)))
    # --- 3) studs pointing down from the bottom flange (CS Z = -Z), on site
    s2 = add(G.RectangularShearStudsPatternComponent())
    down = [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d(1, 0, 0), Vector3d(0, -1, 0)))]
    setp(s2, [P(1000, 1000, -TOP)], down, S(bh[1]), N(80), N(16), I(2), I(1), N(300), N(0), I(0)); st, _, e = solve(s2)
    l = sl(s2)
    check("2x1 downward under the bottom flange, on site: body z -205.7..-125.7", st == ["created"] and not e and l and l[0]["bodyZ"] == [-205.7, -125.7], (st, e, l and l[0]["bodyZ"]))
    # --- 4) on a plate
    s3 = add(G.RectangularShearStudsPatternComponent())
    setp(s3, [P(200, 5150, 20)], XY, S(ph[0]), N(75), N(13), I(2), I(2), N(150), N(100), I(2)); st, _, e = solve(s3)
    check("2x2 on a plate: created, body z 20..95", st == ["created"] and not e and sl(s3)[0]["bodyZ"] == [20, 95], (st, e, sl(s3)))

    # --- 5) rejections
    r = add(G.RectangularShearStudsPatternComponent())
    bad = [
        ("pattern off the beam end", ([P(2950, 2000, TOP)], XY, S(bh[2]), N(100), N(19), I(3), I(1), N(200), N(0), I(2)), "outside the part"),
        ("base floating 50 mm above the flange", ([P(1500, 2000, TOP + 50)], XY, S(bh[2]), N(100), N(19), I(1), I(1), N(0), N(0), I(2)), "do not stand on"),
        ("spacing smaller than the diameter", ([P(1500, 2000, TOP)], XY, S(bh[2]), N(100), N(19), I(2), I(1), N(15), N(0), I(2)), "studs would overlap"),
        ("length 0", ([P(1500, 2000, TOP)], XY, S(bh[2]), N(0), N(19), I(1), I(1), N(0), N(0), I(2)), "studLength"),
        ("diameter 0", ([P(1500, 2000, TOP)], XY, S(bh[2]), N(100), N(0), I(1), I(1), N(0), N(0), I(2)), "studDiameter"),
        ("connection type 1", ([P(1500, 2000, TOP)], XY, S(bh[2]), N(100), N(19), I(1), I(1), N(0), N(0), I(1)), "shearStudConnectionType"),
        ("unknown handle", ([P(1500, 2000, TOP)], XY, S("FFFFF"), N(100), N(19), I(1), I(1), N(0), N(0), I(2)), "no object"),
    ]
    for name, args, msg in bad:
        before = snap(); setp(r, *args); st, _, e = solve(r); after = snap()
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))

    # --- 6) remove: studs gone; does the auto weld point go too?
    n_before = len(wps())
    d.RemoveObject(s3, False); s3.RemovedFromDocument(d)
    L("INFO weld points before / after removing the plate studs: %d / %d" % (n_before, len(wps())))
    check("component removed: studs deleted", len(sl(s3)) == 0, sl(s3))
    check("component removed: its auto weld point deleted too (no orphan weld)", len(wps()) == n_before - 1, (n_before, len(wps())))
    # --- 7) bake: object -> not locked, new linked copy
    n = s2.BakeFromMenu()
    check("bake: 1 baked, not locked, new linked pattern", n == 1 and not s2.Locked and len(sl(s2)) == 1, (n, s2.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

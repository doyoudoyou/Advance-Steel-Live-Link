#! python 3
# Steel wrap-up batch 3: BeamPolycut.ByRadius / ByCircle, PlatePolycut.ByLengthAndWidth / ByRadius (native rect / circle cuts).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_shape_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Vector, GH_Circle
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane, Circle
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    G16 = 8 * math.sin(math.pi / 8)  # 16-gon area / r^2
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
    def vol(): return {x["handle"]: round(x.get("volume") or 0, 3) for x in rpc("model.list")}
    def snap(): return (rpc("model.stats"), vol())
    def diff(a, b): return "" if a == b else "MODEL CHANGED " + str([a[0], b[0]] if a[0] != b[0] else [(k, a[1].get(k), b[1].get(k)) for k in set(a[1]) | set(b[1]) if a[1].get(k) != b[1].get(k)])
    def lst(c): return rpc("shapecuts.list", componentId=c.InstanceGuid.ToString("N"))
    def rect(x0, y0, w=400, h=400):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), Point3d(x0, y0, 0)])))
    pc = add(G.PlateByPolygonComponent()); setp(pc, [rect(0, 1000 * k) for k in range(4)], N(20)); _, ph, _ = solve(pc)
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 5000 + 1000 * k, 0) for k in range(3)], [P(3000, 5000 + 1000 * k, 0) for k in range(3)], S(SEC)); _, bh, _ = solve(bc)
    v0 = vol()

    # ---- PlatePolycut.ByLengthAndWidth
    a = add(G.PlatePolycutByLengthAndWidthComponent())
    setp(a, S(ph[0]), N(100), N(60), N(200), N(150), I(-1)); st, h, e = solve(a); l = lst(a)
    rem = v0[ph[0]] - vol()[ph[0]]
    check("PlateLW 100x60 centred at (200,150): RECTANGLE, box 150..250 x 120..180, removed 120000", st == ["created"] and not e and l[0]["type"] == "RECTANGLE" and l[0]["box"][:2] == [150, 120] and l[0]["box"][3:5] == [250, 180] and abs(rem - 120000) < 20, (st, e, l and l[0]["box"], rem))
    st, _, _ = solve(a); check("re-solve unchanged", st == ["unchanged"], st)
    setp(a, S(ph[0]), N(100), N(60), N(200), N(150), I(2)); st, _, e = solve(a); l = lst(a)
    check("corner 2 -> box 100..200 x 90..150 (shape at -L -W)", st == ["updated"] and l[0]["box"][:2] == [100, 90] and l[0]["box"][3:5] == [200, 150], (st, e, l[0]["box"]))
    setp(a, S(ph[0]), N(100), N(60), N(200), N(150), I(0)); st, _, e = solve(a); l = lst(a)
    check("corner 0 -> box 200..300 x 150..210 (+L +W)", st == ["updated"] and l[0]["box"][:2] == [200, 150] and l[0]["box"][3:5] == [300, 210] and abs(v0[ph[0]] - vol()[ph[0]] - 120000) < 20, (st, e, l[0]["box"]))
    # plate whose first vertex is the top-right corner: offsets measured from there, plate X still = world X
    p2 = add(G.PlateByPolygonComponent())
    setp(p2, [GH_Curve(PolylineCurve(Polyline([Point3d(400, 4400, 0), Point3d(0, 4400, 0), Point3d(0, 4000, 0), Point3d(400, 4000, 0), Point3d(400, 4400, 0)])))], N(20)); _, ph2, _ = solve(p2)
    a2 = add(G.PlatePolycutByLengthAndWidthComponent())
    setp(a2, S(ph2[0]), N(100), N(60), N(-200), N(-200), I(-1)); st, _, e = solve(a2); l = lst(a2)
    check("first vertex at top-right (400,4400): offset (-200,-200) centres the cut at (200,4200)", st == ["created"] and not e and l[0]["box"][:2] == [150, 4170] and l[0]["box"][3:5] == [250, 4230], (st, e, l and l[0]["box"]))
    # ---- PlatePolycut.ByRadius
    b = add(G.PlatePolycutByRadiusComponent())
    setp(b, S(ph[1], ph[2]), N(40, 60), N(200), N(200), I(-1)); st, _, e = solve(b); l = lst(b); vv = vol()
    r1, r2 = v0[ph[1]] - vv[ph[1]], v0[ph[2]] - vv[ph[2]]
    G32 = 16 * math.sin(math.pi / 16)
    check("PlateRadius r40 + r60 on two plates: CIRCLE, removed = 16-gon (r40) / 32-gon (r60) area x 20", st == ["created", "created"] and not e and [x["type"] for x in l] == ["CIRCLE", "CIRCLE"] and abs(r1 - G16 * 1600 * 20) < 10 and abs(r2 - G32 * 3600 * 20) < 10, (st, e, r1, r2))
    rp = add(G.PlatePolycutByRadiusComponent())
    for name, args, msg in [("circle crosses the plate edge", (S(ph[3]), N(60), N(20), N(200), I(-1)), "does not lie fully inside"),
                            ("radius 0", (S(ph[3]), N(0), N(200), N(200), I(-1)), "radius must be > 0"),
                            ("handle is a beam", (S(bh[0]), N(40), N(200), N(200), I(-1)), "needs a plate"),
                            ("overlaps the existing r40 cut on plate 1", (S(ph[1]), N(40), N(220), N(200), I(-1)), "overlaps")]:
        before = snap(); setp(rp, *args); st, _, e = solve(rp)
        after = snap(); check("PlateRadius reject: " + name, any(msg in x for x in e) and after == before, (e, diff(before, after)))
    ra = add(G.PlatePolycutByLengthAndWidthComponent())
    before = snap(); setp(ra, S(ph[3], ph[3]), N(100), N(60), N(200, 380), N(200), I(-1)); st, _, e = solve(ra)
    check("PlateLW batch with one bad item (2nd off the edge): whole batch refused, model unchanged", any("does not lie fully inside" in x for x in e) and snap() == before, (st, e))

    # ---- BeamPolycut.ByRadius (web, normal Y)
    c = add(G.BeamPolycutByRadiusComponent())
    setp(c, S(bh[0]), [P(1500, 5000, 0)], [V(0, 1, 0)], [V(1, 0, 0)], N(50), I(-1)); st, _, e = solve(c); l = lst(c)
    rem = v0[bh[0]] - vol()[bh[0]]
    check("BeamRadius r50 through the web: CIRCLE, box x 1450..1550 z -50..50, removed ~ 16-gon x 6", st == ["created"] and not e and l[0]["type"] == "CIRCLE" and l[0]["box"][0] == 1450 and l[0]["box"][3] == 1550 and l[0]["box"][2] == -50 and l[0]["box"][5] == 50 and abs(rem - G16 * 2500 * 6) < 20, (st, e, l and l[0]["box"], rem))
    setp(c, S(bh[0]), [P(1500, 5000, 0)], [V(0, 1, 0)], [V(1, 0, 0)], N(50), I(3)); st, _, e = solve(c); l = lst(c)
    check("corner 3 -> +L along lengthVec, -W along normal x lengthVec (= +Z here): box x 1500..1600, z 0..100", st == ["updated"] and l[0]["box"][0] == 1500 and l[0]["box"][3] == 1600 and l[0]["box"][2] == 0 and l[0]["box"][5] == 100, (st, e, l[0]["box"]))
    # ---- BeamPolycut.ByCircle
    cc = add(G.BeamPolycutByCircleComponent())
    setp(cc, S(bh[1]), [GH_Circle(Circle(Plane(Point3d(1000, 6000, 30), Vector3d(0, 1, 0)), 40))], [V(1, 0, 0)], I(-1)); st, _, e = solve(cc); l = lst(cc)
    check("BeamCircle r40 drawn at (1000,6000,30), normal Y: box x 960..1040 z -10..70", st == ["created"] and not e and l[0]["box"][0] == 960 and l[0]["box"][3] == 1040 and l[0]["box"][2] == -10 and l[0]["box"][5] == 70, (st, e, l and l[0]["box"]))
    rb = add(G.BeamPolycutByRadiusComponent())
    for name, args, msg in [("circle above the beam", (S(bh[2]), [P(1500, 7000, 400)], [V(0, 1, 0)], [V(1, 0, 0)], N(50), I(-1)), "removed no material"),
                            ("lengthVec parallel to normal", (S(bh[2]), [P(1500, 7000, 0)], [V(0, 1, 0)], [V(0, 2, 0)], N(50), I(-1)), "parallel to the normal"),
                            ("handle is a plate", (S(ph[3]), [P(1500, 7000, 0)], [V(0, 1, 0)], [V(1, 0, 0)], N(50), I(-1)), "straight beams")]:
        before = snap(); setp(rb, *args); st, _, e = solve(rb); after = snap()
        check("BeamRadius reject: " + name, any(msg in x for x in e) and after == before, (e, diff(before, after)))
    # partial overlap with an existing beam cut: accepted, removes only the new part (same as BeamPolycut.FromListCurves)
    vb0 = vol()[bh[0]]
    setp(rb, S(bh[0]), [P(1560, 5000, 50)], [V(0, 1, 0)], [V(1, 0, 0)], N(50), I(-1)); st, _, e = solve(rb)
    part = vb0 - vol()[bh[0]]
    check("BeamRadius partial overlap with the corner-3 cut: accepted, removes less than a full circle", st == ["created"] and not e and 0 < part < G16 * 2500 * 6 - 100, (st, e, part))

    # ---- remove + bake
    vb = vol()[bh[1]]
    d.RemoveObject(cc, False); cc.RemovedFromDocument(d)
    check("remove BeamCircle component: cut gone, beam volume restored", len(lst(cc)) == 0 and abs(vol()[bh[1]] - v0[bh[1]]) < 1e-3, (vb, vol()[bh[1]], v0[bh[1]]))
    d.RemoveObject(b, False); b.RemovedFromDocument(d)
    check("remove PlateRadius component: both cuts gone, plate volumes restored", len(lst(b)) == 0 and abs(vol()[ph[1]] - v0[ph[1]]) < 1e-3 and abs(vol()[ph[2]] - v0[ph[2]]) < 1e-3, "")
    n = a.BakeFromMenu(); vv = vol()
    check("bake PlateLW: locked, cut stays in AS untagged", n == 1 and a.Locked and len(lst(a)) == 0 and abs(v0[ph[0]] - vv[ph[0]] - 120000) < 20, (n, a.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

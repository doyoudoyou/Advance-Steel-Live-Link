#! python 3
# BACKLOG script items (2026-10-14):
#  1. circular bolt / anchor / shear stud patterns follow a moved existing beam (3.7 covered rectangular only)
#  2. Beam.SetSection on a PolyBeam (3.6 covered straight + bent)
#  3. Property.SetObjectProperty / GetObjectProperties on a bolt pattern and a weld point (3.4 covered beams / plates)
#  4. GetSteelObjectsByType with class names other than StraightBeam / Plate (3.2)
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_backlog_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Integer, GH_Plane, GH_Curve
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"; SEC2 = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB305X165X40"; TOP = 125.7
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
        return ([[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def kill(c): d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def conn(h): return rpc("beammod.connectors", handle=h)
    def rdb(*hs): return {x["handle"]: x for x in rpc("beammod.read", handles=list(hs))}
    def pts(c): return {x["handle"]: x["points"] for x in c["connectors"]}
    dist = lambda a, b: math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b)))
    WEB = [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d.XAxis, Vector3d.ZAxis))]

    # ---------- 1. circular connectors follow
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 0, 0)], [P(3000, 0, 0)], S(SEC)); (bh, _), _, _ = solve(bc); bake(bc); A = bh[0]
    cb = add(G.CircularBoltPatternAtCentrePointComponent()); setp(cb, [P(1500, 0, 0)], [GH_Plane(Plane(Point3d(1500, 0, 0), Vector3d.XAxis, Vector3d.ZAxis))], N(60), S(A), I(2), I(6), N(20)); _, e1, _ = solve(cb)
    ca = add(G.CircularAnchorPatternAtCentrePointComponent()); setp(ca, [P(2400, 0, 0)], [GH_Plane(Plane(Point3d(2400, 0, 0), Vector3d.XAxis, Vector3d.ZAxis))], N(60), S(A), I(2), I(4)); _, e2, _ = solve(ca)
    cs = add(G.CircularShearStudsPatternAtCentrePointComponent()); setp(cs, [P(700, 0, TOP)], [GH_Plane(Plane.WorldXY)], N(40), S(A), N(100), N(19), I(5), I(2)); _, e3, _ = solve(cs)
    for c in (cb, ca, cs): bake(c)
    c0 = conn(A); p0 = pts(c0); v0 = rdb(A)[A]["volume"]
    types = sorted(x["type"] for x in c0["connectors"])
    check("1 setup: circular bolt + circular anchor + circular studs (+ weld) on beam A, all movable, nothing blocking",
          not (e1 or e2 or e3) and len(c0["connectors"]) == 4 and all(x["movable"] for x in c0["connectors"]) and c0["blocking"] == [], (e1, e2, e3, types, c0["blocking"]))
    holes0 = c0["holes"]
    e = add(G.BeamSetSystemLineEndPointComponent()); setp(e, S(A), [P(2500, 0, 1800)]); (_, st), err, _ = solve(e)
    c1 = conn(A); p1 = pts(c1); start = (0, 0, 0)
    rigid = all(abs(dist(q, start) - dist(r, start)) < 1e-2 for h in p0 for q, r in zip(p1[h], p0[h]))
    moved = all(dist(q, r) > 1 for h in p0 for q, r in zip(p1[h], p0[h]))
    check("1 end swung up: every circular connector point rotated rigidly about the start, holes unchanged",
          st == ["created"] and not err and rigid and moved and c1["holes"] == holes0, (st, err, holes0, c1["holes"]))
    kill(e); c2 = conn(A); p2 = pts(c2)
    check("1 delete: beam and all circular connectors back exactly, volume and holes",
          all(dist(q, r) < 1e-3 for h in p0 for q, r in zip(p2[h], p0[h])) and abs(rdb(A)[A]["volume"] - v0) < 1e-3 and c2["holes"] == holes0, p2)

    # ---------- 2. SetSection on a PolyBeam
    pb = add(G.PolyBeamComponent()); setp(pb, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 4000, 0), Point3d(2000, 4000, 0), Point3d(2000, 5500, 0)])))], S(SEC)); (pbh, _), _, _ = solve(pb); bake(pb)
    PB = pbh[0]; r0 = rdb(PB)[PB]
    ss = add(G.BeamSetSectionComponent()); setp(ss, S(PB), S(SEC2)); (_, st), err, _ = solve(ss); r = rdb(PB)[PB]
    check("2 PolyBeam SetSection -> UB305X165X40, volume grows", st == ["created"] and not err and r["section"] == SEC2 and r["volume"] > r0["volume"], (st, err, r["section"], r0["volume"], r["volume"]))
    kill(ss); r = rdb(PB)[PB]
    check("2 delete: PolyBeam back to UB254X146X31 and original volume", r["section"] == SEC and abs(r["volume"] - r0["volume"]) < 1e-3 and r["held"] == {}, r)
    mv = add(G.BeamSetSystemLineEndPointComponent()); before = json.dumps(rdb(PB), sort_keys=True); setp(mv, S(PB), [P(2000, 6000, 0)]); _, err, _ = solve(mv)
    check("2 moving a PolyBeam end is refused (straight beams only), model unchanged", any("only straight beams" in x for x in err) and json.dumps(rdb(PB), sort_keys=True) == before, err)
    kill(mv)

    # ---------- 3. properties on a bolt pattern and a weld point
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 8000, 0), Point3d(400, 8000, 0), Point3d(400, 8400, 0), Point3d(0, 8400, 0), Point3d(0, 8000, 0)]))),
              GH_Curve(PolylineCurve(Polyline([Point3d(0, 8000, 20), Point3d(400, 8000, 20), Point3d(400, 8400, 20), Point3d(0, 8400, 20), Point3d(0, 8000, 20)])))], N(20)); (ph, _), _, _ = solve(pc)
    bo = add(G.RectangularBoltPatternComponent()); setp(bo, [GH_Plane(Plane(Point3d(200, 8200, 20), Vector3d.XAxis, Vector3d.YAxis))], I(2), I(2), N(60), N(60), N(20), S(ph[0])); (boh, _), eb, _ = solve(bo)
    wp = add(G.WeldPointComponent()); setp(wp, [P(0, 8200, 20)], S(ph[0], ph[1]), I(2)); (wph, _), ew, _ = solve(wp)
    for c in (bo, wp, pc): bake(c)
    BO, WP = boh[0], wph[0]
    def pr(*hs): return {x["handle"]: x for x in rpc("props.read", handles=list(hs))}
    o = pr(BO, WP)
    sp = add(G.PropertySetObjectPropertyComponent()); setp(sp, S(BO, WP), S("Note=backlog note", "ItemNumber=BL-7", "UserAttribute3=UA3")); (_, st), err, _ = solve(sp); r = pr(BO, WP)
    ok = all(r[h]["values"]["Note"] == "backlog note" and r[h]["values"]["ItemNumber"] == "BL-7" and r[h]["values"]["UserAttribute3"] == "UA3" for h in (BO, WP))
    check("3 SetObjectProperty on a bolt pattern and a weld point: Note / ItemNumber / UserAttribute3 read back",
          not (eb or ew) and st == ["created", "created"] and not err and ok, (eb, ew, st, err, {h: r[h]["values"] for h in r}))
    gp = add(G.PropertyGetObjectPropertiesComponent()); setp(gp, S(BO, WP)); outs, ge, gw = solve(gp)
    check("3 GetObjectProperties reads the same values for both", not ge and outs[0] == [r[BO]["values"]["Material"], r[WP]["values"]["Material"]] and "BL-7" in " ".join(outs[-2]), (outs[0], ge, gw))
    kill(sp); r = pr(BO, WP)
    check("3 delete: bolt and weld properties restored", all(r[h]["values"] == o[h]["values"] and r[h]["heldBy"] is None for h in (BO, WP)), {h: r[h]["values"] for h in r})

    # ---------- 4. GetSteelObjectsByType class names
    want = {"PolyBeam": PB, "AnchorPattern": None, "Connector": None, "WeldPoint": WP, "FinitRectScrewBoltPattern": BO, "CircleScrewBoltPattern": None}
    q = add(G.GetSteelObjectsByTypeComponent()); res = {}
    for cls, h in want.items():
        setp(q, S(cls)); outs, qe, qw = solve(q)
        res[cls] = (len(outs[0]), sorted(set(outs[1])), h in outs[0] if h else None, qe)
    ok = all(v[0] >= 1 and v[1] == [k] and v[2] in (True, None) and not v[3] for k, v in res.items())
    check("4 GetSteelObjectsByType finds PolyBeam, AnchorPattern, Connector, WeldPoint, FinitRectScrewBoltPattern, CircleScrewBoltPattern", ok, res)
    setp(q, S("NopeClass")); outs, qe, qw = solve(q); qr = [m for m in q.RuntimeMessages(GH_RuntimeMessageLevel.Remark)]
    check("4 unknown class name: no output, remark lists the types present in the model", outs[0] == [] and any("NopeClass" in x and "PolyBeam" in x for x in qr), (outs[0], qe, qw, qr))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

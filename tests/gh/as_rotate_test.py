#! python 3
# AS.Rotate . Native Rotate semantics: geometry G + angle A (radians, Degrees
# option, default 0.5π) + plane P (default World XY), longest list, NEW rotated objects (input stays), outputs G / X.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_asrotate_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:600])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number, GH_Plane, GH_Integer
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve, Transform
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 120000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    outs = lambda c, k=0: [None if x is None else str(x) for x in c.Params.Output[k].VolatileData.AllData(False)]
    errs = lambda c: [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def solve(c): c.ExpireSolution(False); d.NewSolution(False); return outs(c, 0), outs(c, 1), errs(c)
    near = lambda a, b, t=0.01: all(abs(x - y) < t for x, y in zip(a, b))
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    PL = lambda o, z=(0, 0, 1): GH_Plane(Plane(Point3d(*o), Vector3d(*z)))
    beam = lambda h: rpc("extract.beams", handles=[h])[0]
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    bm = add(G.StraightBeamByPointsComponent()); setp(bm, 0, [GH_Point(Point3d(0, 0, 0))]); setp(bm, 1, [GH_Point(Point3d(3000, 0, 0))]); setp(bm, 2, S(SEC))
    B, _, e = solve(bm)
    cc = add(G.BeamPlaneCutComponent()); setp(cc, 0, S(B[0])); setp(cc, 1, [GH_Plane(Plane(Point3d(200, 0, 0), Vector3d(-1, 0, 0)))]); solve(cc)
    pc = add(G.PlateByPolygonComponent())
    setp(pc, 0, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 1000, 0), Point3d(400, 1000, 0), Point3d(400, 1300, 0), Point3d(0, 1300, 0), Point3d(0, 1000, 0)])))]); setp(pc, 1, N(10))
    P, _, e = solve(pc)
    bc = add(G.RectangularBoltPatternComponent())
    for i, v in enumerate([[GH_Plane(Plane(Point3d(200, 1150, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))], I(2), I(2), N(160), N(100), N(20), S(P[0]), S("inShop")]): setp(bc, i, v)
    BP, _, e = solve(bc)
    srcv = {x["handle"]: x for x in rpc("model.list")}
    rt = add(G.AsRotateComponent()); cid = rt.InstanceGuid.ToString("N")
    check("inputs geometry(G) / angle(A) / plane(P), outputs geometry(G) / status / transform(X), like the native Rotate",
          [(p.Name, p.NickName) for p in rt.Params.Input][:3] == [("geometry", "G"), ("angle", "A"), ("plane", "P")] and [(p.Name, p.NickName) for p in rt.Params.Output] == [("geometry", "G"), ("status", "St"), ("transform", "X")],
          ([(p.Name, p.NickName) for p in rt.Params.Input], [(p.Name, p.NickName) for p in rt.Params.Output]))
    # defaults: 0.5π about World XY origin -> beam (0,0,0)-(3000,0,0) becomes (0,0,0)-(0,3000,0)
    setp(rt, 0, S(B[0])); H, st, e = solve(rt); b1 = beam(H[0]) if H and H[0] else {}
    L("INFO default %s %s %s %s" % (H, st, e, b1))
    check("default angle 0.5π, World XY: beam turned to +Y", st == ["created"] and not e and H[0] != B[0] and near(b1.get("start", []), [0, 0, 0]) and near(b1.get("end", []), [0, 3000, 0]), (H, st, e, b1.get("start"), b1.get("end")))
    check("rotated beam keeps the plane cut (volume = source)", abs(rpc("model.list", componentId=cid)[0]["volume"] - srcv[B[0]]["volume"]) < 1, rpc("model.list", componentId=cid)[0]["volume"])
    check("input beam stays where it was", near(beam(B[0])["end"], [3000, 0, 0]), beam(B[0])["end"])
    X = [x.Value for x in rt.Params.Output[2].VolatileData.AllData(True)]
    check("transform output = rotation 0.5π about Z at origin", len(X) == 1 and all(abs(X[0][i, j] - Transform.Rotation(math.pi / 2, Vector3d.ZAxis, Point3d.Origin)[i, j]) < 1e-9 for i in range(4) for j in range(4)), [str(x) for x in X])
    # plane origin elsewhere: about (3000,0,0) by π -> (6000,0,0)-(3000,0,0)
    setp(rt, 1, N(math.pi)); setp(rt, 2, [PL((3000, 0, 0))]); H2, st2, e2 = solve(rt); b2 = beam(H2[0])
    check("angle π about a plane at (3000,0,0): beam to (6000,0,0)-(3000,0,0), updated", st2 == ["updated"] and near(b2["start"], [6000, 0, 0]) and near(b2["end"], [3000, 0, 0]), (st2, b2["start"], b2["end"]))
    # Degrees
    rt.Params.Input[1].UseDegrees = True; setp(rt, 1, N(90)); setp(rt, 2, []); H3, st3, e3 = solve(rt); b3 = beam(H3[0])
    check("Degrees on, 90: same as 0.5π", near(b3["end"], [0, 3000, 0]) and not e3, (st3, b3["end"], e3))
    # 1 object x 3 angles = 3 rotated copies
    setp(rt, 1, N(90, 180, 270)); H4, st4, e4 = solve(rt)
    ends = [beam(h)["end"] for h in H4]
    check("1 beam x 3 angles: 3 rotated beams (+Y, -X, -Y)", len(set(H4)) == 3 and near(ends[0], [0, 3000, 0]) and near(ends[1], [-3000, 0, 0]) and near(ends[2], [0, -3000, 0]) and not e4, (H4, ends, e4))
    H5, st5, _ = solve(rt)
    check("re-solve: all unchanged, same handles", st5 == ["unchanged"] * 3 and H5 == H4, (st5, H5))
    setp(rt, 1, N(90, 135, 270)); H6, st6, _ = solve(rt)
    check("change angle 2 only: only that one rebuilt", st6 == ["unchanged", "updated", "unchanged"] and H6[0] == H4[0] and H6[2] == H4[2] and len(rpc("copies.list", componentId=cid)) == 3, (st6, H6))
    # vertical plane (XZ, normal -Y): rotate about the Y axis -> beam goes up/down in Z
    setp(rt, 1, N(90)); setp(rt, 2, [PL((0, 0, 0), (0, -1, 0))]); H7, st7, _ = solve(rt); b7 = beam(H7[0])
    check("plane with normal -Y, 90°: beam turned to vertical (+Z)", near(b7["end"], [0, 0, 3000]), b7["end"])
    # beam + plate + bolts rotated together: plate keeps 4 holes, contour rotated
    setp(rt, 0, S(B[0], P[0], BP[0])); setp(rt, 2, []); H8, st8, e8 = solve(rt)
    types = {x["handle"]: x["type"] for x in rpc("copies.list", componentId=cid)}
    pm = {x["handle"]: x for x in rpc("model.list", componentId=cid)}
    pl = rpc("extract.plates", handles=[H8[1]])[0]
    check("beam + plate + bolts x 1 angle: 3 rotated objects in input order", [types.get(h) for h in H8] == ["StraightBeam", "Plate", "FinitRectScrewBoltPattern"] and not e8, ([types.get(h) for h in H8], e8))
    check("rotated plate keeps its 4 bolt holes; corner (0,1000) -> (-1000,0)", pm[H8[1]]["holes"] == 4 and any(near(c, [-1000, 0, 0]) for c in pl["contour"]), (pm[H8[1]]["holes"], pl["contour"]))
    # zero angle -> input object itself
    setp(rt, 0, S(B[0])); setp(rt, 1, N(0)); H9, st9, e9 = solve(rt)
    check("angle 0: output = input object, nothing copied", H9 == [B[0]] and st9 == ["unchanged"] and len(rpc("copies.list", componentId=cid)) == 0, (H9, st9))
    # mismatch is longest list (no error); bad handle error
    setp(rt, 0, S(B[0], "FFFFF")); setp(rt, 1, N(90)); _, _, e10 = solve(rt)
    check("unknown handle refused", any("FFFFF" in x for x in e10), e10)
    # delete component
    setp(rt, 0, S(B[0])); solve(rt); s0 = rpc("model.stats"); d.RemoveObject(rt, False); rt.RemovedFromDocument(d); s1 = rpc("model.stats")
    check("delete component: rotated beam erased, source stays", s1["beams"] == s0["beams"] - 1 and len(rpc("copies.list", componentId=cid)) == 0, (s0["beams"], s1["beams"]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

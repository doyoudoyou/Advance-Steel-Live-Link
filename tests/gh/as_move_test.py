#! python 3
# AS.Move . Native Move semantics: geometry G + motion T,
# longest list, NEW moved objects (input stays), outputs G / X. Real AS copies (pure translation), linked to the component.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_asmove_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number, GH_Plane, GH_Integer, GH_Vector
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
    V = lambda *vs: [GH_Vector(Vector3d(*v)) for v in vs]
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    base = rpc("model.stats")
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
    mv = add(G.AsMoveComponent()); cid = mv.InstanceGuid.ToString("N")
    check("inputs geometry(G) / motion(T), outputs geometry(G) / status / transform(X), like the native Move",
          [(p.Name, p.NickName) for p in mv.Params.Input][:2] == [("geometry", "G"), ("motion", "T")] and [(p.Name, p.NickName) for p in mv.Params.Output] == [("geometry", "G"), ("status", "St"), ("transform", "X")],
          ([(p.Name, p.NickName) for p in mv.Params.Input], [(p.Name, p.NickName) for p in mv.Params.Output]))
    # 1 object x 1 vector
    setp(mv, 0, S(B[0])); setp(mv, 1, V((0, 5000, 0)))
    H, st, e = solve(mv)
    b1 = rpc("extract.beams", handles=[H[0]])[0] if H and H[0] else {}
    L("INFO 1x1 %s %s %s %s" % (H, st, e, b1))
    check("beam moved by (0,5000,0): new object, start/end shifted", st == ["created"] and not e and H[0] != B[0] and near(b1.get("start", []), [0, 5000, 0]) and near(b1.get("end", []), [3000, 5000, 0]), (H, st, e))
    check("moved beam keeps the plane cut (volume = source)", abs(rpc("model.list", componentId=cid)[0]["volume"] - srcv[B[0]]["volume"]) < 1, rpc("model.list", componentId=cid)[0]["volume"])
    src_after = rpc("extract.beams", handles=[B[0]])[0]
    check("input beam stays where it was", near(src_after["start"], [0, 0, 0]) and near(src_after["end"], [3000, 0, 0]), src_after)
    X = [x.Value for x in mv.Params.Output[2].VolatileData.AllData(True)]
    check("transform output = translation (0,5000,0)", len(X) == 1 and X[0] == Transform.Translation(Vector3d(0, 5000, 0)), [str(x) for x in X])
    # default motion (0,0,10)
    setp(mv, 1, []); H0, st0, e0 = solve(mv)
    b0 = rpc("extract.beams", handles=[H0[0]])[0]
    check("motion not set: default (0,0,10)", near(b0["start"], [0, 0, 10]), b0["start"])
    # 1 object x 3 vectors = 3 moved copies
    setp(mv, 1, V((0, 5000, 0), (0, 10000, 0), (0, 15000, 0)))
    H2, st2, e2 = solve(mv)
    ys = [rpc("extract.beams", handles=[h])[0]["start"][1] for h in H2]
    check("1 beam x 3 vectors: 3 moved beams at y 5000 / 10000 / 15000", len(H2) == 3 and len(set(H2)) == 3 and [round(y) for y in ys] == [5000, 10000, 15000] and not e2, (H2, st2, ys, e2))
    H2b, st2b, _ = solve(mv)
    check("re-solve: all unchanged, same handles", st2b == ["unchanged"] * 3 and H2b == H2, (st2b, H2b))
    setp(mv, 1, V((0, 5000, 0), (0, 11000, 0), (0, 15000, 0))); H3, st3, e3 = solve(mv)
    check("change vector 2: only that one rebuilt", st3 == ["unchanged", "updated", "unchanged"] and H3[0] == H2[0] and H3[2] == H2[2] and len(rpc("copies.list", componentId=cid)) == 3, (st3, H3))
    # 3 objects (beam, plate, bolts) x 1 vector: moved together, the bolts connect the moved plate
    setp(mv, 0, S(B[0], P[0], BP[0])); setp(mv, 1, V((8000, 0, 0)))
    H4, st4, e4 = solve(mv); lst = rpc("copies.list", componentId=cid)
    types = {x["handle"]: x["type"] for x in lst}
    L("INFO 3x1 %s %s %s %s" % (H4, st4, e4, lst))
    check("3 objects x 1 vector: 3 moved objects in input order (beam, plate, bolt pattern)", len(H4) == 3 and [types.get(h) for h in H4] == ["StraightBeam", "Plate", "FinitRectScrewBoltPattern"] and not e4 and len(lst) == 3, (H4, [types.get(h) for h in H4], e4))
    pm = rpc("model.list", componentId=cid); pmh = {x["handle"]: x for x in pm}
    check("moved plate keeps its 4 bolt holes (bolts moved with it)", pmh[H4[1]]["holes"] == 4 and abs(pmh[H4[1]]["volume"] - srcv[P[0]]["volume"]) < 1, pmh[H4[1]])
    pl = rpc("extract.plates", handles=[H4[1]])[0]
    check("moved plate corner at (8000,1000,0)", near(pl["contour"][0], [8000, 1000, 0]), pl["contour"][:1])
    # zero motion = the object itself, nothing copied
    setp(mv, 0, S(B[0], P[0])); setp(mv, 1, V((0, 0, 0), (0, 3000, 0)))
    H5, st5, e5 = solve(mv); lst5 = rpc("copies.list", componentId=cid)
    check("zero motion: output = input object, nothing copied for it", H5[0] == B[0] and st5[0] == "unchanged" and len(lst5) == 1 and lst5[0]["type"] == "Plate" and not e5, (H5, st5, lst5))
    setp(mv, 0, S(B[0])); setp(mv, 1, V((0, 0, 0))); H5b, st5b, _ = solve(mv)
    check("all motions zero: output = input, earlier moved objects removed", H5b == [B[0]] and len(rpc("copies.list", componentId=cid)) == 0, (H5b, rpc("copies.list", componentId=cid)))
    # source edit -> moved copies follow
    setp(mv, 0, S(B[0])); setp(mv, 1, V((0, 5000, 0))); solve(mv)
    setp(bm, 1, [GH_Point(Point3d(4000, 0, 0))]); solve(bm); solve(cc)
    B2 = outs(bm); setp(mv, 0, S(B2[0])); H6, st6, e6 = solve(mv)
    b6 = rpc("extract.beams", handles=[H6[0]])[0]
    check("source beam end 3000 -> 4000: moved beam follows", st6 == ["updated"] and near(b6["end"], [4000, 5000, 0]), (st6, b6["end"]))
    # bad handle
    setp(mv, 0, S(B2[0], "FFFFF")); _, st7, e7 = solve(mv)
    check("unknown handle refused", any("FFFFF" in x for x in e7), e7)
    setp(mv, 0, S(B2[0])); solve(mv)
    # delete component -> moved objects erased, sources stay
    s0 = rpc("model.stats"); d.RemoveObject(mv, False); mv.RemovedFromDocument(d); s1 = rpc("model.stats")
    check("delete component: moved beam erased, source stays", len(rpc("copies.list", componentId=cid)) == 0 and s1["beams"] == s0["beams"] - 1 and B2[0] in [x["handle"] for x in rpc("model.list")], (s0, s1))
    # Bake keeps them
    mv2 = add(G.AsMoveComponent()); setp(mv2, 0, S(P[0])); setp(mv2, 1, V((0, -3000, 0))); H8, st8, e8 = solve(mv2)
    s7 = rpc("model.stats"); mv2.BakeToAs(); d.RemoveObject(mv2, False); mv2.RemovedFromDocument(d); s8 = rpc("model.stats")
    pl8 = rpc("extract.plates", handles=[H8[0]])
    check("Bake then delete component: moved plate stays as a plain AS object", st8 == ["created"] and s8["plates"] == s7["plates"] and s8["allTagged"] == s7["allTagged"] - 1 and pl8 and near(pl8[0]["contour"][0], [0, -2000, 0]), (st8, e8, s7, s8, pl8[:1]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

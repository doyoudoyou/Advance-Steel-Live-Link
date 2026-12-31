#! python 3
# Block.ToAS (2026-11-23): AutoCAD block from Rhino curves, custom name + origin, inserted at a list of points,
# each turned to the matching normal. Linked: redefine in place, per-point rebuild, delete / Bake.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_blocktoas_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Curve, GH_Point, GH_Vector, GH_Number
    from Rhino.Geometry import Point3d, Vector3d, LineCurve, Circle, ArcCurve, Plane, Polyline
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    errs = lambda c: [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def solve(c): c.ExpireSolution(False); d.NewSolution(False); return outs(c, 0), outs(c, 1), errs(c)
    near = lambda a, b, t=1e-3: all(abs(x - y) < t for x, y in zip(a, b))
    def read(h=(), n=()): return rpc("cad.blocks.read", handles=list(h), names=list(n))
    # objects drawn around (1000, 1000, 0): a 200 x 100 rectangle with its corner on the origin point + a circle r 30
    O = Point3d(1000, 1000, 0)
    rect = Polyline([Point3d(1000, 1000, 0), Point3d(1200, 1000, 0), Point3d(1200, 1100, 0), Point3d(1000, 1100, 0), Point3d(1000, 1000, 0)]).ToPolylineCurve()
    circ = ArcCurve(Circle(Plane(Point3d(1100, 1050, 0), Vector3d.ZAxis), 30))
    P = [Point3d(0, 0, 0), Point3d(5000, 0, 0), Point3d(0, 5000, 2000)]
    N = [Vector3d(0, 0, 1), Vector3d(1, 0, 0), Vector3d(0, -1, 0)]
    b = add(G.BlockToAsComponent())
    setp(b, 0, [GH_String("ASLL_TEST_BLK")]); setp(b, 1, [GH_Curve(rect), GH_Curve(circ)]); setp(b, 2, [GH_Point(O)])
    setp(b, 3, [GH_Point(p) for p in P]); setp(b, 4, [GH_Vector(n) for n in N]); setp(b, 6, [GH_String("ASLL_BLOCKS")])
    H, st, e = solve(b)
    L("INFO handles %s status %s err %s" % (H, st, e))
    check("3 insertions created, no error", len(H) == 3 and st == ["created"] * 3 and not e, (st, e))
    r = read(H, ["ASLL_TEST_BLK"]); refs, dfs = r["refs"], r["defs"]
    L("INFO refs %s" % json.dumps(refs)); L("INFO defs %s" % json.dumps(dfs))
    check("definition ASLL_TEST_BLK: 2 entities, 3 references, linked", dfs[0]["exists"] and dfs[0]["entities"] == 2 and dfs[0]["references"] == 3 and dfs[0]["linkedTo"], dfs)
    check("insertions on layer ASLL_BLOCKS, block ASLL_TEST_BLK, link colour 30", all(x and x["layer"] == "ASLL_BLOCKS" and x["block"] == "ASLL_TEST_BLK" and x["color"] == 30 for x in refs), [(x["layer"], x["color"]) for x in refs if x])
    check("positions = insertion points", all(near(x["position"], [p.X, p.Y, p.Z]) for x, p in zip(refs, P)), [x["position"] for x in refs])
    check("Z axis of each insertion = its normal", all(near(x["zAxis"], [n.X, n.Y, n.Z]) for x, n in zip(refs, N)), [x["zAxis"] for x in refs])
    # extents: origin moved to the block base point -> insertion 1 (Z up): x 0..200, y 0..100
    e0 = refs[0]
    check("block origin = given origin: insertion 1 spans x 0..200, y 0..100 (rectangle corner on the point)", near(e0["min"][:2], [0, 0], 0.01) and near(e0["max"][:2], [200, 100], 0.01), (e0["min"], e0["max"]))
    e1 = refs[1]
    check("insertion 2 (normal +X) stands in the YZ plane at x = 5000", abs(e1["min"][0] - 5000) < 0.01 and abs(e1["max"][0] - 5000) < 0.01 and e1["max"][2] - e1["min"][2] > 99, (e1["min"], e1["max"]))
    # re-solve unchanged
    H2, st2, e = solve(b)
    check("re-solve: all unchanged, same handles", st2 == ["unchanged"] * 3 and H2 == H, (st2, H2))
    # rotation 90 for all
    setp(b, 5, [GH_Number(90)]); H3, st3, e = solve(b); r3 = read(H3)["refs"]
    check("rotation 90: rebuilt, X axis of insertion 1 = +Y", st3 == ["updated"] * 3 and near(r3[0]["xAxis"], [0, 1, 0]), (st3, r3[0]["xAxis"]))
    setp(b, 5, [])
    # move one point only
    P2 = list(P); P2[1] = Point3d(6000, 0, 0); setp(b, 3, [GH_Point(p) for p in P2]); H4, st4, e = solve(b)
    L("INFO after rotation removed + point 2 moved: %s" % st4)
    H4b, st4b, e = solve(b)
    check("re-solve after the move: unchanged", st4b == ["unchanged"] * 3, st4b)
    setp(b, 3, [GH_Point(p) for p in P]); H5, st5, e = solve(b)
    check("moving point 2 back: only insertion 2 updated", st5 == ["unchanged", "updated", "unchanged"] and H5[0] == H4b[0] and H5[2] == H4b[2], st5)
    # redefine: drop the circle -> definition 1 entity, insertions keep handles
    setp(b, 1, [GH_Curve(rect)]); H6, st6, e = solve(b); dd = read([], ["ASLL_TEST_BLK"])["defs"][0]
    check("objects changed: block redefined in place (1 entity), insertions keep their handles", dd["entities"] == 1 and H6 == H5 and st6 == ["updated"] * 3, (dd, st6, H6, H5))
    # list of 1 normal for all
    setp(b, 4, [GH_Vector(Vector3d(0, 0, -1))]); H7, st7, e = solve(b); r7 = read(H7)["refs"]
    check("one normal for all points", not e and all(near(x["zAxis"], [0, 0, -1]) for x in r7), [x["zAxis"] for x in r7])
    # count mismatch -> error, nothing sent
    setp(b, 4, [GH_Vector(Vector3d(0, 0, 1)), GH_Vector(Vector3d(1, 0, 0))]); H8, st8, e = solve(b)
    check("2 normals for 3 points: error", any("one per insertion point" in x for x in e), e)
    setp(b, 4, [GH_Vector(n) for n in N]); solve(b)
    # name already used by a block not made by us
    b2 = add(G.BlockToAsComponent())
    setp(b2, 0, [GH_String("ASLL_TEST_BLK")]); setp(b2, 1, [GH_Curve(rect)]); setp(b2, 3, [GH_Point(Point3d(0, -3000, 0))])
    _, _, e2 = solve(b2)
    check("second component with the same name refused", any("already used by another Block.ToAS" in x for x in e2), e2)
    d.RemoveObject(b2, False); b2.RemovedFromDocument(d)
    # rename
    setp(b, 0, [GH_String("ASLL_TEST_BLK2")]); H9, st9, e = solve(b); dd = read(H9, ["ASLL_TEST_BLK", "ASLL_TEST_BLK2"])
    check("rename: definition renamed, insertions follow", not e and not dd["defs"][0]["exists"] and dd["defs"][1]["exists"] and all(x["block"] == "ASLL_TEST_BLK2" for x in dd["refs"]), (e, dd["defs"]))
    # fewer points -> extra insertion erased
    setp(b, 3, [GH_Point(p) for p in P[:2]]); setp(b, 4, [GH_Vector(n) for n in N[:2]]); H10, st10, e = solve(b)
    check("2 points: third insertion erased", len(H10) == 2 and read([], ["ASLL_TEST_BLK2"])["defs"][0]["references"] == 2, (H10, st10))
    # Bake keeps insertions + definition (untagged, ByLayer)
    b.BakeToAs(); d.RemoveObject(b, False); b.RemovedFromDocument(d)
    dd = read(H10, ["ASLL_TEST_BLK2"])
    check("Bake then delete component: 2 insertions and the block stay, unlinked, colour ByLayer", all(x and x["linkedTo"] is None and x["color"] == 256 for x in dd["refs"]) and dd["defs"][0]["exists"] and dd["defs"][0]["linkedTo"] is None, dd)
    # delete without bake erases insertions and the definition
    b3 = add(G.BlockToAsComponent())
    setp(b3, 0, [GH_String("ASLL_TEST_BLK3")]); setp(b3, 1, [GH_Curve(circ)]); setp(b3, 3, [GH_Point(p) for p in P])
    H11, st11, e = solve(b3)
    d.RemoveObject(b3, False); b3.RemovedFromDocument(d)
    dd = read(H11, ["ASLL_TEST_BLK3"])
    check("delete component: its 3 insertions and the definition are erased", st11 == ["created"] * 3 and all(x is None for x in dd["refs"]) and not dd["defs"][0]["exists"], (st11, dd))
    # 2026-12-17 slope normals (user: points with > ~1.6% slope turned 90°): rotation is measured from world X projected
    # onto the insertion plane, never from the arbitrary-axis X (which jumps to ~ -Y once |Nx| or |Ny| >= 1/64)
    def unit(v): l = math.sqrt(sum(c * c for c in v)); return [c / l for c in v]
    def startx(n):
        n = unit(n); x = [1 - n[0] * n[0], -n[0] * n[1], -n[0] * n[2]]; return unit(x)
    def turn(x, n, deg):   # Rodrigues, x perpendicular to n
        n = unit(n); a = math.radians(deg); c, s = math.cos(a), math.sin(a)
        nx = [n[1] * x[2] - n[2] * x[1], n[2] * x[0] - n[0] * x[2], n[0] * x[1] - n[1] * x[0]]
        return [x[i] * c + nx[i] * s for i in range(3)]
    SN = [[0.05, 0, 1], [0, 0.05, 1], [0.03, 0.04, 1], [0.01, 0.01, 1], [0.3, -0.2, 1]]
    SR = [0, 0, 90, 30, 45]
    bs = add(G.BlockToAsComponent())
    setp(bs, 0, [GH_String("ASLL_TEST_SLOPE")]); setp(bs, 1, [GH_Curve(rect)]); setp(bs, 2, [GH_Point(O)])
    setp(bs, 3, [GH_Point(Point3d(20000 + 1000 * i, 0, 0)) for i in range(len(SN))]); setp(bs, 4, [GH_Vector(Vector3d(*n)) for n in SN])
    setp(bs, 5, [GH_Number(r) for r in SR])
    HS, sts, e = solve(bs); rs = read(HS)["refs"]
    want = [turn(startx(n), n, r) for n, r in zip(SN, SR)]
    L("INFO slope xAxis %s want %s" % ([x["xAxis"] for x in rs], want))
    check("slope normals: X axis = world X projected onto the plane, turned by rotation (no 90° jump)", not e and len(rs) == len(SN) and all(x and near(x["xAxis"], w) for x, w in zip(rs, want)), ([x["xAxis"] for x in rs if x], want))
    check("slope 5% along X, rotation 0: X axis points ~ world +X", rs[0]["xAxis"][0] > 0.99 and rs[1]["xAxis"][0] > 0.99, (rs[0]["xAxis"], rs[1]["xAxis"]))
    check("slope (0.03,0.04,1), rotation 90: X axis points ~ world +Y", rs[2]["xAxis"][1] > 0.99, rs[2]["xAxis"])
    d.RemoveObject(bs, False); bs.RemovedFromDocument(d)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

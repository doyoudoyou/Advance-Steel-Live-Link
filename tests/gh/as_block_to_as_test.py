#! python 3
# Block.ToAS with a block made in the Advance Steel drawing (2026-12-03, user: "I put an AS plate in a block, the
# component errors"; then: "I make the block in AS myself, GH only places it"): AS.BlockList lists the drawing's blocks as 'AS:<name>'; Block.ToAS inserts that block as it is
# (block origin = base point, insertion point + normal), never redefines / deletes it.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_asblock_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Vector, GH_Number, GH_Curve
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve
    from System.Collections.Generic import List
    import AsLiveLink.Gh as G
    rdoc = Rhino.RhinoDoc.ActiveDoc
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    import Grasshopper; Grasshopper.Instances.DocumentServer.AddDocument(d)
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    msgs = lambda c, lv=GH_RuntimeMessageLevel.Error: [str(m) for m in c.RuntimeMessages(lv)]
    def solve(c): c.ExpireSolution(False); d.NewSolution(False); return outs(c, 0), outs(c, 1), msgs(c)
    near = lambda a, b, t=1e-3: all(abs(x - y) < t for x, y in zip(a, b))
    def read(h=(), n=()): return rpc("cad.blocks.read", handles=list(h), names=list(n))
    # 1. the user makes the block in AS: here a 400x200 rectangle + a 3D face-free solid stand-in = two plain AutoCAD
    #    entities made by Curve.ToAS, baked, then moved into block "22t橫梁" (base point 0,0,0). (Real AS plates cannot be
    #    put into an AutoCAD block: AS 2027 leaves them out of BLOCK - checked 2026-12-03.)
    cv = add(G.CurveToAsComponent())
    setp(cv, 0, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(400, 0, 0), Point3d(400, 200, 0), Point3d(0, 200, 0), Point3d(0, 0, 0)]))),
                 GH_Curve(PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(0, 0, 22)])))])
    ph, pst, pe = solve(cv)
    check("2 AutoCAD curves created", pst == ["created"] * 2 and not pe, (pst, pe))
    rpc("component.bake", componentId=cv.InstanceGuid.ToString("N"))
    d.RemoveObject(cv, False); cv.RemovedFromDocument(d)
    BN = "22t橫梁"
    mk = rpc("debug.block.make", name=BN, handles=ph); L("INFO block.make %s" % json.dumps(mk, ensure_ascii=False))
    check("block '%s' made in AS holds the 2 curves" % BN, mk["moved"] == 2 and len(mk["kinds"]) == 2, mk)
    # 2. AS.BlockList
    lst = add(G.AsBlockListParam())
    ok = lst.Reload()
    vals = [str(x.Expression).strip('"') for x in lst.ListItems]; labels = [str(x.Name) for x in lst.ListItems]
    L("INFO AS.BlockList %s %s" % (vals, labels))
    check("AS.BlockList lists 'AS:%s' (2 objects)" % BN, ok and ("AS:" + BN) in vals and any(BN in x and "2 objects" in x for x in labels), (vals, labels))
    check("SelectBlock", lst.SelectBlock(BN) and lst.Selected == "AS:" + BN, lst.Selected)
    # 3. Block.ToAS inserts it: 3 points, normals
    b = add(G.RhinoBlockToAsComponent())
    b.Params.Input[0].AddSource(lst)
    P = [Point3d(0, 0, 0), Point3d(5000, 0, 0), Point3d(0, 5000, 2000)]
    N = [Vector3d(0, 0, 1), Vector3d(1, 0, 0), Vector3d(0, -1, 0)]
    setp(b, 1, [GH_Point(p) for p in P]); setp(b, 2, [GH_Vector(n) for n in N])
    H, st, e = solve(b)
    L("INFO handles %s status %s err %s" % (H, st, e))
    check("3 insertions of the AS block, no error", len(H) == 3 and st == ["created"] * 3 and not e, (st, e))
    r = read(H, [BN]); refs, dfs = r["refs"], r["defs"]
    L("INFO refs %s" % json.dumps(refs, ensure_ascii=False)); L("INFO defs %s" % json.dumps(dfs, ensure_ascii=False))
    check("definition untouched: 2 entities, not linked, 3 references", dfs[0]["exists"] and dfs[0]["entities"] == 2 and not dfs[0]["linkedTo"] and dfs[0]["references"] == 3, dfs)
    check("positions = insertion points, Z = normals", all(x and near(x["position"], [p.X, p.Y, p.Z]) and near(x["zAxis"], [n.X, n.Y, n.Z]) for x, p, n in zip(refs, P, N)), [(x["position"], x["zAxis"]) for x in refs if x])
    e0, e1 = refs[0], refs[1]
    check("block origin = AS base point: insertion 1 spans 0..400 x 0..200 x 0..22", e0["min"] and near(e0["min"][:2], [0, 0], 0.5) and near(e0["max"][:2], [400, 200], 0.5) and abs(e0["max"][2] - e0["min"][2] - 22) < 0.5, (e0["min"], e0["max"]))
    check("insertion 2 (normal +X): stands in the YZ plane, 22 along X", e1["min"] and abs(e1["max"][0] - e1["min"][0] - 22) < 0.5 and e1["max"][2] - e1["min"][2] > 199, (e1["min"], e1["max"]))
    H2, st2, e = solve(b)
    check("re-solve: unchanged, same handles", st2 == ["unchanged"] * 3 and H2 == H, (st2, H2))
    setp(b, 3, [GH_Number(90)]); H3, st3, e = solve(b); r3 = read(H3)["refs"]
    check("rotation 90: insertion 1 X axis = +Y", st3 == ["updated"] * 3 and near(r3[0]["xAxis"], [0, 1, 0]), (st3, r3[0]["xAxis"]))
    setp(b, 3, []); Hr, _, _ = solve(b)
    # 3b. opening the drop-down re-reads AS (2026-12-07): attributes hook + quiet reload (expire only on change)
    check("AS.BlockList uses the reload-on-open attributes", lst.Attributes.GetType().Name == "AsBlockListAttributes", lst.Attributes.GetType().Name)
    cv2 = add(G.CurveToAsComponent())
    setp(cv2, 0, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(100, 0, 0), Point3d(100, 100, 0), Point3d(0, 0, 0)])))])
    h2, _, _ = solve(cv2); rpc("component.bake", componentId=cv2.InstanceGuid.ToString("N")); d.RemoveObject(cv2, False); cv2.RemovedFromDocument(d)
    rpc("debug.block.make", name="NEW_BLK", handles=h2)
    ok2 = lst.Reload(None, False, 5000)
    vals2 = [str(x.Expression).strip('"') for x in lst.ListItems]
    check("block made in AS after the list was filled shows on the next open; choice kept", ok2 and "AS:NEW_BLK" in vals2 and lst.Selected == "AS:" + BN, (vals2, lst.Selected))
    Hn, stn, _ = solve(b)
    check("reload with no change: Block.ToAS stays unchanged", stn == ["unchanged"] * 3 and Hn == Hr, stn)
    # 4. typed text 'AS:<name>' works too; unknown AS block -> error
    b2 = add(G.RhinoBlockToAsComponent())
    setp(b2, 0, [GH_String("AS:NO_SUCH")]); setp(b2, 1, [GH_Point(Point3d(0, 0, 0))])
    _, st6, e6 = solve(b2); L("INFO unknown %s %s" % (st6, e6))
    check("unknown AS block: error 'not found in the Advance Steel drawing'", any("not found in the Advance Steel drawing" in x for x in e6), (st6, e6))
    d.RemoveObject(b2, False); b2.RemovedFromDocument(d)
    # 5. Rhino block error message points to AS.BlockList
    rdoc.InstanceDefinitions.Add("RH_SOLID", "", Point3d.Origin, List[Rhino.Geometry.GeometryBase]([Rhino.Geometry.Sphere(Point3d.Origin, 50).ToBrep()]))
    b3 = add(G.RhinoBlockToAsComponent())
    setp(b3, 0, [GH_String("RH_SOLID")]); setp(b3, 1, [GH_Point(Point3d(0, 0, 0))])
    _, _, e7 = solve(b3)
    check("Rhino block without curves: error mentions AS.BlockList", any("AS.BlockList" in x for x in e7), e7)
    d.RemoveObject(b3, False); b3.RemovedFromDocument(d)
    # 6. delete the component: insertions go, the AS block stays
    d.RemoveObject(b, False); b.RemovedFromDocument(d)
    dd = read(Hr, [BN])
    check("delete component: insertions erased, AS block kept (2 entities)", all(x is None for x in dd["refs"]) and dd["defs"][0]["exists"] and dd["defs"][0]["entities"] == 2, dd)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

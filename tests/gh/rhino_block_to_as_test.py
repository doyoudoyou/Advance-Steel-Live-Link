#! python 3
# Block.ToAS (2026-12-03): pick a Rhino block definition by name (Rhino.BlockList drop-down or text); the block's own
# origin is the AutoCAD base point; insertion points + normals as before. Nested blocks flattened, non-curves skipped.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_rhblock_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Vector, GH_Number
    from Rhino.Geometry import Point3d, Vector3d, Circle, ArcCurve, Plane, Polyline, Sphere, Transform, InstanceReferenceGeometry
    from System.Collections.Generic import List
    import AsLiveLink.Gh as G
    rdoc = Rhino.RhinoDoc.ActiveDoc
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    # Rhino blocks: RH_PLATE = 200x100 rectangle + circle r30, base point at the rectangle corner (1000,1000,0)
    O = Point3d(1000, 1000, 0)
    rect = Polyline([Point3d(1000, 1000, 0), Point3d(1200, 1000, 0), Point3d(1200, 1100, 0), Point3d(1000, 1100, 0), Point3d(1000, 1000, 0)]).ToPolylineCurve()
    circ = ArcCurve(Circle(Plane(Point3d(1100, 1050, 0), Vector3d.ZAxis), 30))
    ia = rdoc.InstanceDefinitions.Add("RH_PLATE", "", O, List[Rhino.Geometry.GeometryBase]([rect, circ]))
    # RH_NEST = a sphere (skipped) + RH_PLATE instance moved by (0,0,500)
    nested = InstanceReferenceGeometry(rdoc.InstanceDefinitions[ia].Id, Transform.Translation(0, 0, 500))
    ib = rdoc.InstanceDefinitions.Add("RH_NEST", "", Point3d.Origin, List[Rhino.Geometry.GeometryBase]([nested, Sphere(Point3d.Origin, 50).ToBrep()]))
    L("INFO idef indices %s %s" % (ia, ib))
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
    # drop-down
    lst = add(G.RhinoBlockListParam())
    names = [str(x.Expression).strip('"') for x in lst.ListItems]
    check("Rhino.BlockList lists the Rhino blocks", "RH_PLATE" in names and "RH_NEST" in names, names)
    check("SelectBlock RH_PLATE", lst.SelectBlock("RH_PLATE") and lst.SelectedBlock == "RH_PLATE", lst.SelectedBlock)
    b = add(G.RhinoBlockToAsComponent())
    b.Params.Input[0].AddSource(lst)
    P = [Point3d(0, 0, 0), Point3d(5000, 0, 0), Point3d(0, 5000, 2000)]
    N = [Vector3d(0, 0, 1), Vector3d(1, 0, 0), Vector3d(0, -1, 0)]
    setp(b, 1, [GH_Point(p) for p in P]); setp(b, 2, [GH_Vector(n) for n in N]); setp(b, 4, [GH_String("ASLL_BLOCKS")])
    H, st, e = solve(b)
    L("INFO handles %s status %s err %s" % (H, st, e))
    check("3 insertions created from the drop-down, no error", len(H) == 3 and st == ["created"] * 3 and not e, (st, e))
    r = read(H, ["RH_PLATE"]); refs, dfs = r["refs"], r["defs"]
    L("INFO refs %s" % json.dumps(refs)); L("INFO defs %s" % json.dumps(dfs))
    check("AS block named like the Rhino block: 2 entities, 3 references, linked", dfs[0]["exists"] and dfs[0]["entities"] == 2 and dfs[0]["references"] == 3 and dfs[0]["linkedTo"], dfs)
    check("insertions on layer ASLL_BLOCKS, block RH_PLATE", all(x and x["layer"] == "ASLL_BLOCKS" and x["block"] == "RH_PLATE" for x in refs), [(x["layer"], x["block"]) for x in refs if x])
    check("positions = insertion points", all(near(x["position"], [p.X, p.Y, p.Z]) for x, p in zip(refs, P)), [x["position"] for x in refs])
    check("Z axis of each insertion = its normal", all(near(x["zAxis"], [n.X, n.Y, n.Z]) for x, n in zip(refs, N)), [x["zAxis"] for x in refs])
    e0 = refs[0]
    check("block origin = Rhino block base point: insertion 1 spans x 0..200, y 0..100", near(e0["min"][:2], [0, 0], 0.01) and near(e0["max"][:2], [200, 100], 0.01), (e0["min"], e0["max"]))
    e1 = refs[1]
    check("insertion 2 (normal +X) stands in the YZ plane at x = 5000", abs(e1["min"][0] - 5000) < 0.01 and abs(e1["max"][0] - 5000) < 0.01 and e1["max"][2] - e1["min"][2] > 99, (e1["min"], e1["max"]))
    H2, st2, e = solve(b)
    check("re-solve: all unchanged, same handles", st2 == ["unchanged"] * 3 and H2 == H, (st2, H2))
    # rotation still available
    setp(b, 3, [GH_Number(90)]); H3, st3, e = solve(b); r3 = read(H3)["refs"]
    check("rotation 90: X axis of insertion 1 = +Y", st3 == ["updated"] * 3 and near(r3[0]["xAxis"], [0, 1, 0]), (st3, r3[0]["xAxis"]))
    setp(b, 3, []); Hr, _, _ = solve(b)
    # edit the Rhino block (drop the circle) -> redefined in place, handles kept
    rect2 = rect.DuplicateCurve(); rect2.Translate(Vector3d(-1000, -1000, 0))   # ModifyGeometry takes definition coordinates
    ok = rdoc.InstanceDefinitions.ModifyGeometry(ia, List[Rhino.Geometry.GeometryBase]([rect2]), List[Rhino.DocObjects.ObjectAttributes]([rdoc.CreateDefaultAttributes()]))
    # a canvas runs ScheduleSolution callbacks on its timer; this headless document runs them at the next solution.
    # No manual expire here: only the InstanceDefinitionTableEvent hook can make the component re-solve.
    t0 = time.time()
    while time.time() - t0 < 2: Rhino.RhinoApp.Wait(); time.sleep(0.05)
    d.NewSolution(False); Rhino.RhinoApp.Wait()
    dd = read([], ["RH_PLATE"])["defs"][0]
    L("INFO statuses after the event-driven solution: %s" % outs(b, 1))
    check("Rhino block edited: component re-solved by itself (no manual expire), AS block redefined (1 entity)", ok and dd["entities"] == 1, (ok, dd, outs(b, 1)))
    H4, st4, e = solve(b)
    check("after the edit: insertions keep their handles, re-solve unchanged", H4 == Hr and st4 == ["unchanged"] * 3, (st4, H4, Hr))
    # text input + nested block + non-curve warning
    b2 = add(G.RhinoBlockToAsComponent())
    setp(b2, 0, [GH_String("RH_NEST")]); setp(b2, 1, [GH_Point(Point3d(0, -3000, 0))])
    H5, st5, e5 = solve(b2); w5 = msgs(b2, GH_RuntimeMessageLevel.Warning)
    r5 = read(H5, ["RH_NEST"])
    L("INFO nest %s warn %s" % (json.dumps(r5), w5))
    check("text name RH_NEST: nested RH_PLATE flattened (1 curve), sphere skipped with a warning", not e5 and st5 == ["created"] and r5["defs"][0]["entities"] == 1 and any("non-curve" in x for x in w5), (e5, st5, r5["defs"], w5))
    x5 = r5["refs"][0]
    check("nested instance keeps its transform: z 500", x5 and abs(x5["min"][2] - 500) < 0.01, x5 and (x5["min"], x5["max"]))
    d.RemoveObject(b2, False); b2.RemovedFromDocument(d)
    # unknown name
    b3 = add(G.RhinoBlockToAsComponent())
    setp(b3, 0, [GH_String("NO_SUCH_BLOCK")]); setp(b3, 1, [GH_Point(Point3d(0, 0, 0))])
    _, _, e6 = solve(b3)
    check("unknown block name: error, nothing sent", any("not found in the Rhino document" in x for x in e6), e6)
    d.RemoveObject(b3, False); b3.RemovedFromDocument(d)
    # new Rhino block appears in the list
    rdoc.InstanceDefinitions.Add("RH_NEW", "", Point3d.Origin, List[Rhino.Geometry.GeometryBase]([circ.DuplicateCurve()]))
    lst.Fill(None)
    check("new Rhino block appears after refresh, selection kept", "RH_NEW" in [str(x.Expression).strip('"') for x in lst.ListItems] and lst.SelectedBlock == "RH_PLATE", lst.SelectedBlock)
    # delete the component -> insertions + definition erased
    d.RemoveObject(b, False); b.RemovedFromDocument(d)
    dd = read(H4, ["RH_PLATE"])
    check("delete component: insertions and AS block erased", all(x is None for x in dd["refs"]) and not dd["defs"][0]["exists"], dd)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# Trees on Live Link components (2026-11-27): every branch keeps its objects; fewer branches remove the extra ones;
# delete / bake / Preview cover every branch; BakeToAS and Find map branch ids back to the component; save + reopen.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, os
OUT = ASLL_TMP + "/gh_tree_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:600])
    if not ok: fails[0] += 1
try:
    import Rhino, Rhino.Geometry as RG
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_DocumentIO, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Curve
    from Grasshopper.Kernel.Data import GH_Path
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(m, **kw): return json.loads(str(cli.CallJson(m, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d)
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    H = lambda c: [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
    def alive(hs): return set(x["handle"] for x in rpc("objects.byhandle", handles=hs)["objects"])
    bm = add(G.StraightBeamByPointsComponent())
    def beams(nb, per=1, y0=0):
        for q in (bm.Params.Input[0], bm.Params.Input[1]): q.PersistentData.Clear()
        for k in range(nb):
            for j in range(per):
                y = y0 + k * 2000 + j * 500
                bm.Params.Input[0].PersistentData.Append(GH_Point(RG.Point3d(0, y, 0)), GH_Path(k))
                bm.Params.Input[1].PersistentData.Append(GH_Point(RG.Point3d(3000, y, 0)), GH_Path(k))
        bm.Params.Input[0].ExpireSolution(False); bm.Params.Input[1].ExpireSolution(False)
        d.NewSolution(False)
    bm.Params.Input[2].PersistentData.Append(GH_String(SEC))
    beams(3, 2)
    h1 = H(bm)
    check("3 branches x 2 beams: 6 handles, 6 beams in AS", len(h1) == 6 and len(alive(h1)) == 6 and bm.LastIterations == 3, (h1, alive(h1), bm.LastIterations))
    check("output keeps the branches (3 branches of 2)", bm.Params.Output[0].VolatileData.PathCount == 3, bm.Params.Output[0].VolatileData.PathCount)
    d.NewSolution(False); bm.ExpireSolution(False); d.NewSolution(False)
    st = [str(x) for x in bm.Params.Output[1].VolatileData.AllData(True)]
    check("re-solve: all unchanged, same handles", st == ["unchanged"] * 6 and H(bm) == h1, (st, H(bm)))
    beams(2, 2)
    h2 = H(bm); a = alive(h1)
    check("3 -> 2 branches: branch 3's 2 beams removed, other 4 kept", len(h2) == 4 and h2 == h1[:4] and a == set(h1[:4]), (h2, a))
    beams(1, 2)
    h3 = H(bm)
    check("back to a flat list (1 branch): 2 beams, the same as branch 0", h3 == h1[:2] and alive(h1) == set(h1[:2]), (h3, alive(h1)))
    beams(3, 1)
    h4 = H(bm)
    check("3 branches again: 3 beams", len(h4) == 3 and len(alive(h4)) == 3, (h4, alive(h4)))
    # BakeToAS maps branch handles to the component
    bk = add(G.BakeToAsComponent()); bk.Params.Input[0].PersistentData.Append(GH_String(h4[2])); d.NewSolution(False)
    n = bk.BakeNow(); bk.ExpireSolution(False); d.NewSolution(False)
    comps = [str(x) for x in bk.Params.Output[0].VolatileData.AllData(True)]
    ob = {x["handle"]: x["linkedTo"] for x in rpc("objects.byhandle", handles=h4)["objects"]}
    check("BakeToAS with a branch-3 handle bakes the whole component (all 3 branches)", n == 1 and len(comps) == 1 and all(ob[x] is None for x in h4), (n, comps, ob))
    d.RemoveObject(bk, False)
    # Curve.ToAS: delete removes every branch
    cv = add(G.CurveToAsComponent())
    for k in range(3): cv.Params.Input[0].PersistentData.Append(GH_Curve(RG.LineCurve(RG.Point3d(0, 9000 + k * 500, 0), RG.Point3d(1000, 9000 + k * 500, 0))), GH_Path(k))
    d.NewSolution(False); hc = H(cv)
    check("Curve.ToAS 3 branches: 3 lines", len(hc) == 3 and len(alive(hc)) == 3, (hc, alive(hc)))
    cv.Hidden = True; G.LiveLinkComponent.CheckPreviews(); time.sleep(0.3)
    vis = rpc("visibility.read", handles=hc)
    check("Preview off: all 3 branches hidden", all(vis[x] is False for x in hc), vis)
    cv.Hidden = False; G.LiveLinkComponent.CheckPreviews(); time.sleep(0.3)
    # save + reopen with the curve component; shrink to 1 branch after reopening
    path = os.path.join(ASLL_TMP, "tree_test.gh")
    GH_DocumentIO(d).SaveQuiet(path)
    io = GH_DocumentIO(); io.Open(path); d2 = io.Document; d2.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d2)
    cv2 = [o for o in d2.Objects if isinstance(o, G.CurveToAsComponent)][0]
    d2.NewSolution(False)
    check("reopened file: same 3 lines, unchanged", H(cv2) == hc and [str(x) for x in cv2.Params.Output[1].VolatileData.AllData(True)] == ["unchanged"] * 3, (H(cv2), hc))
    cv2.Params.Input[0].PersistentData.Clear(); cv2.Params.Input[0].PersistentData.Append(GH_Curve(RG.LineCurve(RG.Point3d(0, 9000, 0), RG.Point3d(1000, 9000, 0))))
    cv2.Params.Input[0].ExpireSolution(False); d2.NewSolution(False)
    check("reopened, 3 -> 1 branch: lines of branches 2 and 3 removed", alive(hc) == set(hc[:1]), alive(hc))
    # d2 came from GH_DocumentIO.Open (Context=Open = "closing", deletion kept on purpose); delete through the live copy
    Grasshopper.Instances.DocumentServer.RemoveDocument(d2)
    d.RemoveObject(cv, False); cv.RemovedFromDocument(d)
    check("delete component: remaining line removed", len(alive(hc)) == 0, alive(hc))
    d.RemoveObject(bm, False); bm.RemovedFromDocument(d)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

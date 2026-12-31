#! python 3
# Disable removes a component's AS objects; Enable rebuilds them; Bake's lock keeps them (2026-11-22).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_disable_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:500])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve
    from Rhino.Geometry import Point3d, LineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    # a document registered with the server like a canvas (Context Loaded / None)
    d = GH_Document(); d.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d)
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    # 1.0: counts are relative to what the model already held when the test started, so the test also passes when it
    # shares an AS with earlier tests (objects they left behind used to make the absolute counts fail)
    base = rpc("model.stats")
    stats = lambda: {k: (v - base.get(k, 0) if isinstance(v, (int, float)) else v) for k, v in rpc("model.stats").items()}
    P = lambda x, y, z: GH_Point(Point3d(x, y, z)); S = lambda *a: [GH_String(x) for x in a]
    L("INFO document context %s" % d.Context)
    # beams: 2 columns + 1 beam, Cut at object, SetObjectProperty on the beam, Curve.ToAS
    cols = add(G.StraightBeamByPointsComponent()); setp(cols, 0, [P(0, 0, 0), P(6000, 0, 0)]); setp(cols, 1, [P(0, 0, 3000), P(6000, 0, 3000)]); setp(cols, 2, S(SEC))
    bm = add(G.StraightBeamByPointsComponent()); setp(bm, 0, [P(300, 0, 3000)]); setp(bm, 1, [P(5700, 0, 3000)]); setp(bm, 2, S(SEC))
    cut = add(G.BeamCutAtObjectComponent()); cut.Params.Input[0].AddSource(cols.Params.Output[0]); cut.Params.Input[1].AddSource(bm.Params.Output[0])
    crv = add(G.CurveToAsComponent()); setp(crv, 0, [GH_Curve(LineCurve(Point3d(0, 5000, 0), Point3d(3000, 5000, 0)))])
    d.NewSolution(False)
    B = outs(bm); J = outs(cut); C = outs(crv)
    s0 = stats(); L("INFO start %s joints %s curve %s" % (s0, J, C))
    check("setup: 3 beams, 2 cut joints, 1 curve", s0["beams"] == 3 and len(J) == 2 and len(C) == 1, (s0, J, C))
    # 1. disable Curve.ToAS -> entity erased; enable -> redrawn
    crv.Locked = True; d.NewSolution(False)
    g = rpc("cad.geometry", handles=C)
    check("disable Curve.ToAS: its entity is erased", len(g["items"]) == 0 and crv.RemovedOnDisable == 1, (g, crv.RemovedOnDisable))
    crv.Locked = False; crv.ExpireSolution(False); d.NewSolution(False)
    C2 = outs(crv)
    check("enable again: redrawn (new handle)", len(C2) == 1 and len(rpc("cad.geometry", handles=C2)["items"]) == 1, C2)
    # 2. disable a beam component -> beam gone; enable -> back
    bm.Locked = True; d.NewSolution(False)
    s1 = stats()
    check("disable the beam component: its beam removed (2 beams left)", s1["beams"] == 2 and bm.RemovedOnDisable >= 1, (s1, bm.RemovedOnDisable))
    bm.Locked = False; bm.ExpireSolution(False); d.NewSolution(False)
    s2 = stats(); B2 = outs(bm); J2 = outs(cut)
    check("enable again: beam rebuilt and the cut joints follow (3 beams, 2 joints)", s2["beams"] == 3 and len(B2) == 1 and len(J2) == 2 and len(rpc("joints.read", handles=J2)) == 2, (s2, B2, J2))
    # 3. disable the cut component -> joints removed, beam back to full length
    v_cut = [b for b in rpc("model.list", componentId=bm.InstanceGuid.ToString("N"))][0]["volume"]
    cut.Locked = True; d.NewSolution(False)
    v_full = [b for b in rpc("model.list", componentId=bm.InstanceGuid.ToString("N"))][0]["volume"]
    jr = rpc("joints.read", handles=J2)
    check("disable Cut at object: joints removed, beam body changes back", all(x.get("status") == "not in the model" for x in jr) and abs(v_full - v_cut) > 1, (v_cut, v_full, jr))
    cut.Locked = False; cut.ExpireSolution(False); d.NewSolution(False)
    J3 = outs(cut)
    check("enable Cut at object: 2 joints again", len(J3) == 2 and len(rpc("joints.read", handles=J3)) == 2, J3)
    # 4. Bake from the menu: the baked entity stays; then disabling removes only the new linked copy
    n = crv.BakeFromMenu(); d.NewSolution(False)
    C3 = outs(crv)
    crv.Locked = True; d.NewSolution(False)
    kept = rpc("cad.geometry", handles=C2)["items"]; gone = rpc("cad.geometry", handles=C3)["items"]
    check("after Bake, Disable removes only the new linked copy; the baked curve stays", n == 1 and len(kept) == 1 and C3 != C2 and len(gone) == 0, (n, C2, C3, len(kept), len(gone)))
    crv.Locked = False
    # 5. BakeToAS with lock: beam components locked, objects kept
    bk = add(G.BakeToAsComponent()); setp(bk, 0, S(*(outs(cols) + outs(bm)))); d.NewSolution(False)
    nb = bk.BakeNow(); d.NewSolution(False)
    s3 = stats()
    check("BakeToAS: components locked, all 3 beams and joints stay", nb >= 2 and cols.Locked and bm.Locked and s3["beams"] == 3 and len(rpc("joints.read", handles=J3)) == 2, (nb, s3))
    # 6. a definition being closed does not delete
    Grasshopper.Instances.DocumentServer.RemoveDocument(d)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

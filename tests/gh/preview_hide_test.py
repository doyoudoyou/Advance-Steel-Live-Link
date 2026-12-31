#! python 3
# Preview off -> objects hidden in AS (2026-11-27): beam (AS object), plate cut (feature: hides nothing extra, must not
# break), Curve.ToAS / Brep.ToAS (CAD), BoltPattern-less simple set. Read back with visibility.read.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_preview_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:600])
    if not ok: fails[0] += 1
try:
    import Rhino
    import Rhino.Geometry as RG
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Brep, GH_Number
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    srv = Grasshopper.Instances.ComponentServer
    nonprev = [p.Desc.Name for p in srv.ObjectProxies if p.Desc.Category == "AS Live Link" for o in [p.CreateInstance()] if isinstance(o, G.LiveLinkComponent) and not o.IsPreviewCapable]
    check("every Live Link component offers Preview", not nonprev, nonprev[:10])
    d = GH_Document(); d.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d)   # CheckPreviews walks the open documents
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    H = lambda c: [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    bm = add(G.StraightBeamByPointsComponent())
    bm.Params.Input[0].PersistentData.Append(GH_Point(RG.Point3d(0, 0, 0))); bm.Params.Input[1].PersistentData.Append(GH_Point(RG.Point3d(3000, 0, 0)))
    bm.Params.Input[2].PersistentData.Append(GH_String(SEC))
    cv = add(G.CurveToAsComponent()); cv.Params.Input[0].PersistentData.Append(GH_Curve(RG.LineCurve(RG.Point3d(0, 1000, 0), RG.Point3d(2000, 1000, 0))))
    br = add(G.BrepToAsComponent()); br.Params.Input[0].PersistentData.Append(GH_Brep(RG.Box(RG.Plane.WorldXY, RG.Interval(0, 500), RG.Interval(2000, 2500), RG.Interval(0, 300)).ToBrep()))
    d.NewSolution(False)
    hb, hc, hr = H(bm), H(cv), H(br)
    allh = hb + hc + hr
    check("beam, curve, brep created", len(hb) == 1 and len(hc) == 1 and len(hr) == 1, allh)
    v0 = rpc("visibility.read", handles=allh)
    check("preview on: all visible", all(v0[h] is True for h in allh), v0)
    bm.Hidden = True; cv.Hidden = True; br.Hidden = True
    G.LiveLinkComponent.CheckPreviews(); time.sleep(0.3)
    v1 = rpc("visibility.read", handles=allh)
    check("preview off on all three: all hidden in AS", all(v1[h] is False for h in allh), v1)
    # change an input while hidden: rebuilt object stays hidden
    bm.Params.Input[1].PersistentData.Clear(); bm.Params.Input[1].PersistentData.Append(GH_Point(RG.Point3d(4000, 0, 0))); bm.Params.Input[1].ExpireSolution(False); d.NewSolution(False)
    hb2 = H(bm)
    v2 = rpc("visibility.read", handles=hb2)
    check("beam changed while preview off: still hidden", len(hb2) == 1 and v2[hb2[0]] is False, (hb2, v2))
    br.Params.Input[0].PersistentData.Clear(); br.Params.Input[0].PersistentData.Append(GH_Brep(RG.Box(RG.Plane.WorldXY, RG.Interval(0, 800), RG.Interval(2000, 2500), RG.Interval(0, 300)).ToBrep())); br.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    hr2 = H(br); v3 = rpc("visibility.read", handles=hr2)
    check("Brep.ToAS rebuilt (new handle) while preview off: still hidden", len(hr2) == 1 and hr2 != hr and v3[hr2[0]] is False, (hr, hr2, v3))
    bm.Hidden = False; cv.Hidden = False
    G.LiveLinkComponent.CheckPreviews(); time.sleep(0.3)
    v4 = rpc("visibility.read", handles=hb2 + hc + hr2)
    check("preview back on (beam, curve): visible again; brep still hidden", v4[hb2[0]] is True and v4[hc[0]] is True and v4[hr2[0]] is False, v4)
    # a feature component: plane cut on the beam; hiding it must not hide the beam (beam belongs to its own component)
    pc = add(G.BeamPlaneCutComponent()); pc.Params.Input[0].PersistentData.Append(GH_String(hb2[0]))
    pc.Params.Input[1].PersistentData.Append(Grasshopper.Kernel.Types.GH_Plane(RG.Plane(RG.Point3d(3500, 0, 0), RG.Vector3d.XAxis))); d.NewSolution(False)
    pc.Hidden = True; G.LiveLinkComponent.CheckPreviews(); time.sleep(0.3)
    v5 = rpc("visibility.read", handles=hb2)
    check("plane cut preview off: the beam it cuts stays visible", v5[hb2[0]] is True and not [str(m) for m in pc.RuntimeMessages(GH_RuntimeMessageLevel.Error)], v5)
    pc.Hidden = False
    # bake while hidden: baked objects become visible (no longer controlled)
    br.BakeToAs(); time.sleep(0.3)
    v6 = rpc("visibility.read", handles=hr2)
    check("Bake a hidden Brep.ToAS: baked solid visible again", v6[hr2[0]] is True, v6)
    # delete a hidden component: objects removed
    cv.Hidden = True; G.LiveLinkComponent.CheckPreviews(); time.sleep(0.3)
    d.RemoveObject(cv, False); cv.RemovedFromDocument(d)
    check("delete a hidden component: its objects removed", rpc("visibility.read", handles=hc)[hc[0]] is None, rpc("visibility.read", handles=hc))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

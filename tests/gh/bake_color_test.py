#! python 3
# bakeColor + bake inputs on every Live Link component (2026-11-25).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_bakecolor_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:700])
    if not ok: fails[0] += 1
try:
    import Rhino
    import Rhino.Geometry as RG
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Brep, GH_Boolean, GH_Colour, GH_Number
    from Grasshopper.Kernel.Special import GH_ColourSwatch, GH_BooleanToggle
    from System.Drawing import Color
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    # 1. every Live Link component has the two inputs last, optional, right types
    srv = Grasshopper.Instances.ComponentServer
    ll = [p for p in srv.ObjectProxies if p.Desc.Category == "AS Live Link"]
    bad = []; withBake = 0
    for px in ll:
        o = px.CreateInstance()
        if not isinstance(o, G.LiveLinkComponent): continue
        withBake += 1
        ins = list(o.Params.Input)
        nm = [x.Name for x in ins][-2:]
        if nm != ["bakeColor", "bake"] or not ins[-1].Optional or not ins[-2].Optional or ins[-2].TypeName != "Colour" or ins[-1].TypeName != "Boolean":
            bad.append((px.Desc.Name, nm))
    L("INFO Live Link components with Bake to AS: %d of %d in the category" % (withBake, len(ll)))
    check("every component with Bake to AS ends with optional bakeColor (Colour) + bake (Boolean)", withBake > 80 and not bad, bad[:10])
    d = GH_Document(); d.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d)
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, name, l):
        prm = [x for x in c.Params.Input if x.Name == name][0]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    def solve(): d.NewSolution(False)
    def pump(sec=3):
        # a canvas runs ScheduleSolution callbacks on its timer; this headless document runs them at the next solution
        t0 = time.time()
        while time.time() - t0 < sec: Rhino.RhinoApp.Wait(); time.sleep(0.05)
        d.NewSolution(False)
        Rhino.RhinoApp.Wait()
    H = lambda c: [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
    sw = add(GH_ColourSwatch()); sw.SwatchColour = Color.FromArgb(255, 200, 40, 120)
    tg = add(GH_BooleanToggle()); tg.Value = False
    def wire(c):
        [x for x in c.Params.Input if x.Name == "bakeColor"][0].AddSource(sw)
        [x for x in c.Params.Input if x.Name == "bake"][0].AddSource(tg)
    # beam (AS object), Curve.ToAS (CAD), Brep.ToAS (CAD solid)
    bm = add(G.StraightBeamByPointsComponent())
    bm.Params.Input[0].PersistentData.Append(GH_Point(RG.Point3d(0, 0, 0))); bm.Params.Input[1].PersistentData.Append(GH_Point(RG.Point3d(3000, 0, 0)))
    bm.Params.Input[2].PersistentData.Append(GH_String("Universal Beam BS EN10210-2 1990#@§@#UB254X146X31"))
    cv = add(G.CurveToAsComponent()); cv.Params.Input[0].PersistentData.Append(GH_Curve(RG.LineCurve(RG.Point3d(0, 1000, 0), RG.Point3d(2000, 1000, 0))))
    br = add(G.BrepToAsComponent()); br.Params.Input[0].PersistentData.Append(GH_Brep(RG.Box(RG.Plane.WorldXY, RG.Interval(0, 500), RG.Interval(2000, 2500), RG.Interval(0, 300)).ToBrep()))
    comps = [bm, cv, br]
    for c in comps: wire(c)
    solve()
    hs = [H(c) for c in comps]
    L("INFO handles %s errors %s" % (hs, [[str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)] for c in comps]))
    check("beam, curve, brep created with the two inputs wired", all(len(h) == 1 for h in hs), hs)
    allh = [h[0] for h in hs]
    c0 = rpc("linkcolor.readfull", handles=allh)
    check("while linked: orange (aci:30), toggle off -> no bake", all(c0[h] == "aci:30" for h in allh) and all(c.BakesByInput == 0 for c in comps), c0)
    tg.Value = True; tg.ExpireSolution(False); solve(); pump(4)
    c1 = rpc("linkcolor.readfull", handles=allh)
    ob = {x["handle"]: x["linkedTo"] for x in rpc("objects.byhandle", handles=allh)["objects"]}
    L("INFO after toggle on: colours %s linked %s bakes %s msgs %s" % (c1, ob, [c.BakesByInput for c in comps], [c.Message for c in comps]))
    check("toggle false -> true: all three baked once (one switch, one click)", all(c.BakesByInput == 1 for c in comps) and all(ob.get(h) is None for h in allh), ([c.BakesByInput for c in comps], ob))
    check("baked objects have the swatch colour rgb:200,40,120", all(c1[h] == "rgb:200,40,120" for h in allh), c1)
    nh = [H(c) for c in comps]
    check("hosts re-solved: new linked copies (Tekla behaviour)", all(len(n) == 1 and n[0] not in allh for n in nh), nh)
    tg.Value = True; tg.ExpireSolution(False); solve(); pump(2)
    check("toggle stays true: no second bake", all(c.BakesByInput == 1 for c in comps), [c.BakesByInput for c in comps])
    tg.Value = False; tg.ExpireSolution(False); solve(); pump(1)
    # no colour connected -> ByLayer
    [x for x in cv.Params.Input if x.Name == "bakeColor"][0].RemoveAllSources(); cv.ExpireSolution(False); solve()
    h2 = H(cv)[0]
    tg.Value = True; tg.ExpireSolution(False); solve(); pump(4)
    c2 = rpc("linkcolor.readfull", handles=[h2])
    check("bakeColor not connected: baked object is ByLayer", c2[h2] == "bylayer" and cv.BakesByInput == 2, (c2, cv.BakesByInput))
    tg.Value = False; tg.ExpireSolution(False); solve(); pump(1)
    # feature component (plane cut) locks after the bake input, like its menu
    fb = H(bm)[0]
    pc = add(G.BeamPlaneCutComponent()) if hasattr(G, "BeamPlaneCutComponent") else None
    if pc is not None:
        pc.Params.Input[0].PersistentData.Append(GH_String(fb))
        pc.Params.Input[1].PersistentData.Append(Grasshopper.Kernel.Types.GH_Plane(RG.Plane(RG.Point3d(2500, 0, 0), RG.Vector3d.XAxis)))
        [x for x in pc.Params.Input if x.Name == "bake"][0].AddSource(tg); solve()
        tg.Value = True; tg.ExpireSolution(False); solve(); pump(4)
        check("feature (plane cut): bake input bakes and locks it", pc.BakesByInput == 1 and pc.Locked, (pc.BakesByInput, pc.Locked, pc.Message))
        tg.Value = False; tg.ExpireSolution(False); solve(); pump(1)
    else: L("INFO no BeamPlaneCutComponent class")
    # BakeToAS bakeColor overrides
    pt = add(G.PointToAsComponent()); pt.Params.Input[0].PersistentData.Append(GH_Point(RG.Point3d(0, 4000, 0))); solve()
    hp = H(pt)[0]
    bk = add(G.BakeToAsComponent()); bk.Params.Input[0].PersistentData.Append(GH_String(hp))
    bk.Params.Input[3].PersistentData.Append(GH_Colour(Color.FromArgb(255, 10, 180, 60))); solve()
    n = bk.BakeNow(); solve()
    c3 = rpc("linkcolor.readfull", handles=[hp])
    check("BakeToAS bakeColor: baked point is rgb:10,180,60", n == 1 and c3[hp] == "rgb:10,180,60", (n, c3))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

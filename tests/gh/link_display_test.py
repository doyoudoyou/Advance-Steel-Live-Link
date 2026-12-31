#! python 3
# Linked objects in the link colour, Bake back to ByLayer, canvas selection -> AS highlight (2026-11-22).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_linkdisplay_result.txt"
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
    d = GH_Document(); d.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d)
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z)); S = lambda *a: [GH_String(x) for x in a]
    col = lambda hs: rpc("linkcolor.read", handles=hs)
    bm = add(G.StraightBeamByPointsComponent()); setp(bm, 0, [P(0, 0, 0), P(0, 2000, 0)]); setp(bm, 1, [P(3000, 0, 0), P(3000, 2000, 0)]); setp(bm, 2, S(SEC))
    cv = add(G.CurveToAsComponent()); setp(cv, 0, [GH_Curve(LineCurve(Point3d(0, 5000, 0), Point3d(3000, 5000, 0)))])
    d.NewSolution(False)
    B = outs(bm); C = outs(cv)
    c0 = col(B + C); L("INFO colours after sync %s" % c0)
    check("linked beams and the linked curve shown in colour 30", all(v == 30 for v in c0.values()) and len(c0) == 3, c0)
    # a beam that was never linked keeps ByLayer
    rpc("beams.sync", componentId="000000000000000000000000000d0a01", items=[{"index": 0, "start": [0, 8000, 0], "end": [3000, 8000, 0], "section": SEC}])
    other = rpc("model.list", componentId="000000000000000000000000000d0a01")[0]["handle"]
    rpc("component.bake", componentId="000000000000000000000000000d0a01")
    check("a baked beam is back to ByLayer (256)", col([other])[other] == 256, col([other]))
    # rebuild keeps the colour (new handle coloured too)
    setp(bm, 1, [P(4000, 0, 0), P(4000, 2000, 0)]); d.NewSolution(False)
    B2 = outs(bm)
    check("rebuilt beams (new handles) in colour 30", all(v == 30 for v in col(B2).values()), col(B2))
    # Bake from the menu -> ByLayer; the next solve makes a new linked (coloured) copy
    bm.BakeFromMenu(); d.NewSolution(False)
    B3 = outs(bm); cb = col(B2); cn = col(B3)
    check("after Bake: baked beams ByLayer, the new linked copy coloured", all(v == 256 for v in cb.values()) and all(v == 30 for v in cn.values()) and set(B3).isdisjoint(B2), (cb, cn))
    # colour switch
    r = rpc("linkcolor.set", color=1)
    check("linkcolor.set 1: every linked object repainted red", all(v == 1 for v in col(B3 + C).values()) and all(v == 256 for v in col(B2).values()), (r, col(B3 + C)))
    rpc("linkcolor.set", color=0)
    check("linkcolor.set 0 (off): linked objects back to ByLayer", all(v == 256 for v in col(B3 + C).values()), col(B3 + C))
    rpc("linkcolor.set", color=30)
    # canvas selection -> highlight
    for o in d.Objects: o.Attributes.Selected = False
    bm.Attributes.Selected = True
    hs = list(G.CanvasHighlight.SelectedHandles(d))
    check("selected beam component -> its 2 beam handles", sorted(hs) == sorted(B3), (hs, B3))
    r = rpc("highlight.set", handles=hs); st = rpc("highlight.state")
    check("highlight.set: 2 display entities highlighted", r["highlighted"] == 2 and len(st["highlighted"]) == 2, (r, st))
    cv.Attributes.Selected = True
    hs2 = list(G.CanvasHighlight.SelectedHandles(d)); r2 = rpc("highlight.set", handles=hs2)
    check("beam + curve components selected -> 3 highlighted", r2["highlighted"] == 3, r2)
    cv.Locked = True; d.NewSolution(False)
    hs3 = list(G.CanvasHighlight.SelectedHandles(d))
    check("a disabled component is left out", sorted(hs3) == sorted(B3), hs3)
    cv.Locked = False
    r3 = rpc("highlight.set", handles=[]); st3 = rpc("highlight.state")
    check("empty selection clears the highlight", r3["highlighted"] == 0 and st3["highlighted"] == [], (r3, st3))
    Grasshopper.Instances.DocumentServer.RemoveDocument(d)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

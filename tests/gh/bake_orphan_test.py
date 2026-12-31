#! python 3
# Regression for the orphan beam seen on the canvas: Bake a plane cut, let its component re-solve (it fails: the baked
# cut is in the same place), then rebuild the beam. The beam must keep its tag throughout and no beam may be orphaned.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_bakeorphan_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail))
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def PN(o, n):
        v = Vector3d(*n); v.Unitize(); return GH_Plane(Plane(Point3d(*o), v))
    def stats(): return rpc("model.stats")
    def beams(): return [x for x in rpc("model.list") if x["kind"] == "beam"]
    def step(tag):
        s = stats(); b = beams()
        L("STATE %-28s stats beams=%s tagged=%s allTagged=%s | tagged beams=%s | cuts=%s" % (tag, s["beams"], s["tagged"], s["allTagged"], [x["handle"] for x in b], [(x["beam"], x["handle"]) for x in rpc("planecuts.list")]))
        return s, b

    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 0, 0)], [P(3000, 0, 0)], S(SEC)); st, bh, e = solve(bc)
    cc = add(G.BeamPlaneCutComponent())
    setp(cc, S(bh[0]), [PN((2700, 0, 0), (1, 0, 0))]); st, ch, e = solve(cc)
    check("beam + cut created", not e and st == ["created"], (st, e))
    step("1 created")

    # Bake the cut exactly as the menu does: component.bake, then ExpireSolution -> re-solve
    n = cc.BakeToAs()
    check("bake reports 1", n == 1, n)
    s, b = step("2 after bake")
    check("after bake: beam still tagged", s["tagged"] == 1 and len(b) == 1 and b[0]["handle"] == bh[0], (s, b))
    st, _, e = solve(cc)
    L("INFO re-solve after bake: %s %s" % (st, e))
    s, b = step("3 after failed re-solve")
    check("after the cut component's failed re-solve: beam still tagged", s["tagged"] == 1 and len(b) == 1 and b[0]["handle"] == bh[0], (s, b))
    st, _, e = solve(cc)
    s, b = step("4 after 2nd re-solve")
    check("after a 2nd failed re-solve: beam still tagged", s["tagged"] == 1 and len(b) == 1, (s, b))

    # rebuild the beam (slider drag equivalent)
    setp(bc, [P(0, 0, 0)], [P(3500, 0, 0)], S(SEC)); st, bh2, e = solve(bc)
    s, b = step("5 beam rebuilt")
    check("beam rebuilt: status updated (old one found and replaced)", st == ["updated"] and not e, (st, e))
    check("no orphan: exactly 1 beam in the model, and it is tagged", s["beams"] == 1 and s["tagged"] == 1, s)
    setp(cc, S(bh2[0]), [PN((3200, 0, 0), (1, 0, 0))]); st, _, e = solve(cc)
    check("cut re-created on the new beam", st == ["created"] and not e, (st, e))
    step("6 cut re-fed")
    d.RemoveObject(cc, False); d.RemoveObject(bc, False); time.sleep(1)
    s, _ = step("7 components deleted")
    check("cleanup: no beams left", s["beams"] == 0, s)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

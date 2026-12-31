#! python 3
# Hypothesis test for the canvas orphan: after a beam is rebuilt (old one deleted, new one created), a FAILING sync of a
# feature component (DiscardAllChanges) brings the deleted old beam back without its tag.
# Variant A: no Bake anywhere. Variant B: a baked cut on the old beam (as on the canvas).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_discard_result.txt"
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
    def state(tag):
        s = rpc("model.stats")
        L("STATE %-34s beams=%s tagged=%s" % (tag, s["beams"], s["tagged"]))
        return s

    for variant, y0, bake in [("A_noBake", 0, False), ("B_bakedCut", 2000, True)]:
        bc = add(G.StraightBeamByPointsComponent())
        setp(bc, [P(0, y0, 0)], [P(3000, y0, 0)], S(SEC)); st, bh, e = solve(bc)
        base = rpc("model.stats")["beams"] - 1
        cc = add(G.BeamPlaneCutComponent())
        setp(cc, S(bh[0]), [PN((2700, y0, 0), (1, 0, 0))]); solve(cc)
        if bake:
            cc.BakeToAs()
        state(variant + " 1 setup")
        # rebuild the beam: old handle deleted, new one created
        setp(bc, [P(0, y0, 0)], [P(3500, y0, 0)], S(SEC)); st, bh2, e = solve(bc)
        s = state(variant + " 2 beam rebuilt")
        check(variant + ": after rebuild, beams = base+1, all tagged", st == ["updated"] and s["beams"] - base == 1, (st, s, base))
        # now a FAILING cut sync on the new beam (plane misses it)
        setp(cc, S(bh2[0]), [PN((9000, y0, 0), (1, 0, 0))]); st, _, e = solve(cc)
        L("INFO %s failing cut: %s %s" % (variant, st, e))
        s = state(variant + " 3 after failing cut sync")
        check(variant + ": failing feature sync does not bring the old beam back", s["beams"] - base == 1 and s["beams"] == s["tagged"], (s, base))
        d.RemoveObject(cc, False); d.RemoveObject(bc, False); time.sleep(1)
        s = state(variant + " 4 components deleted")
        L("INFO %s leftover beams after cleanup: %s (untagged %s)" % (variant, s["beams"], s["beams"] - s["tagged"]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

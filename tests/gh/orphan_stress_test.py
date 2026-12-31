#! python 3
# Orphan beam (2.11) reproduction attempt: the canvas sequence never re-tested -- drag the beam BEFORE baking a cut,
# bake, then drag again, with an intermediate solve where a cut misses the beam (rejected, like 4F2 in 2.11).
# 12 combos: drags before bake {0,1,2} x baked cut {straight, angled} x intermediate miss {no, yes}.
# After every step: every beam in the model must be tagged (beams == tagged); after deleting the components: 0 beams.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_orphanstress_result.txt"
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
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def PN(o, n):
        v = Vector3d(*n); v.Unitize(); return GH_Plane(Plane(Point3d(*o), v))
    total_steps = [0]
    for pre in (0, 1, 2):
        for which in ("straight", "angled"):
            for miss in (False, True):
                tag = "pre%d_%s_%s" % (pre, which, "miss" if miss else "nomiss")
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
                bad = []
                def ok_state(step):
                    total_steps[0] += 1
                    s = rpc("model.stats")
                    if s["beams"] != s["tagged"]: bad.append((step, s))
                    return s
                bc = add(G.StraightBeamByPointsComponent()); cs = add(G.BeamPlaneCutComponent()); ca = add(G.BeamPlaneCutComponent())
                def drag(Lx, cut_miss=False):
                    setp(bc, [P(0, 0, 0)], [P(Lx, 0, 0)], S(SEC)); st, bh, e = solve(bc)
                    # downstream cuts re-solve on the new beam (like a GH solution); unbaked ones follow L
                    res = [st]
                    for c, o, n in ((cs, Lx - 300, (1, 0, 0)), (ca, Lx - 700, (1, 0, 0.6))):
                        if cut_miss and c is ca: o = Lx + 800
                        setp(c, S(bh[0]), [PN((o, 0, 0), n)]); res.append(solve(c)[0])
                    return bh[0], res
                h, r = drag(3000); ok_state("create")
                Lx = 3000
                for k in range(pre):
                    Lx += 250; h, r = drag(Lx); ok_state("pre-drag %d" % k)
                ncut = len(rpc("planecuts.list"))
                if ncut != 2: bad.append(("cuts before bake", ncut, r))
                n = (cs if which == "straight" else ca).BakeToAs(); ok_state("bake")
                if n != 1: bad.append(("bake n", n))
                r1 = []
                for k in range(3):
                    Lx += 170
                    h, r = drag(Lx, cut_miss=(miss and k == 1)); r1.append(r); ok_state("post-drag %d%s" % (k, " (miss)" if miss and k == 1 else ""))
                s = ok_state("final")
                nfinal = len(rpc("planecuts.list"))
                d.RemoveObject(ca, False); d.RemoveObject(cs, False); d.RemoveObject(bc, False); time.sleep(1)
                s2 = rpc("model.stats")
                check("%s: no untagged beam at any step, 0 beams after delete" % tag, not bad and s2["beams"] == 0 and s["beams"] == 1,
                      ("bake n=%s cutsTaggedFinal=%s" % (n, nfinal), "bad=%s" % bad, "final=%s" % s, "afterDelete=%s" % s2, "post statuses=%s" % r1))
    L("steps checked: %d" % total_steps[0])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

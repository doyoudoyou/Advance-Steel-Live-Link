#! python 3
# Cope: volume restored after component removal; then re-cope, save DWG (phase B reopens in a new AS session).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_copepersist_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Number, GH_String, GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    bm = G.StraightBeamByPointsComponent(); bm.CreateAttributes(); d.AddObject(bm, False)
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]
    N = lambda *a: [GH_Number(x) for x in a]
    setp(bm, [GH_Point(Point3d(0, 0, 0))], [GH_Point(Point3d(3000, 0, 0))], S(SEC))
    st, hd, e = solve(bm); b1 = hd[0]
    def bvol(): return [x["volume"] for x in rpc("model.list") if x["handle"] == b1][0]
    v0 = bvol()
    check("beam volume baseline", abs(v0 - 11754360) < 1, v0)
    cp = G.BeamCopeComponent(); cp.CreateAttributes(); d.AddObject(cp, False)
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(30)); st, _, e = solve(cp)
    check("cope created", st == ["created"] and not e, (st, e))
    v1 = bvol()
    check("volume reduced", abs((v0 - v1) - 213906) < 1, v0 - v1)
    d.RemoveObject(cp, False)
    v2 = bvol()
    check("removing component restores beam volume", abs(v2 - v0) < 1e-3, (v0, v2))
    cp2 = G.BeamCopeComponent(); cp2.CreateAttributes(); d.AddObject(cp2, False)
    cid2 = cp2.InstanceGuid.ToString("N")
    setp(cp2, S(b1, b1), S("start", "end"), S("upper", "lower"), N(100, 150), N(30, 40)); st, _, e = solve(cp2)
    check("two copes created for persistence check", st == ["created", "created"] and not e, (st, e))
    L("EXPECT beam=" + b1 + " vol=" + str(bvol()) + " comp=" + cid2)
    rpc("doc.save"); time.sleep(8)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

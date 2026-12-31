#! python 3
# BeamCope cornerType / cornerRadius. Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_copecorner_result.txt"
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
    cp = G.BeamCopeComponent(); cp.CreateAttributes(); d.AddObject(cp, False)
    cid = cp.InstanceGuid.ToString("N")
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    setp(bm, [P(0, 0, 0)], [P(3000, 0, 0)], S(SEC)); st, hd, e = solve(bm); b1 = hd[0]
    base = 11754360.0
    def listed(): return rpc("copes.list", componentId=cid)
    def dvol(c): return base - c["beamVolume"]

    # 1 five-input call still works (corner inputs optional) and defaults to straight
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(30)); st, _, e = solve(cp)
    c = listed()[0]
    check("no corner inputs -> straight, radius 0", st == ["created"] and not e and c["cornerType"] == "kStraight" and c["cornerRadius"] == 0, (st, e, c))
    check("straight volume 213906", abs(dvol(c) - 213906) < 1, dvol(c))
    # 2 round r20
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(30), S("round"), N(20)); st, _, e = solve(cp)
    c = listed()[0]
    check("round r20 -> updated, read back", st == ["updated"] and not e and c["cornerType"] == "kRound" and c["cornerRadius"] == 20, (st, e, c))
    check("round r20 volume 213343 (measured in probe)", abs(dvol(c) - 213343) < 1, dvol(c))
    # 3 boringHole r20
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(30), S("boringHole"), N(20)); st, _, e = solve(cp)
    c = listed()[0]
    check("boringHole r20 -> updated, read back", st == ["updated"] and not e and c["cornerType"] == "kBoringOut" and c["cornerRadius"] == 20, (st, e, c))
    check("boringHole r20 volume 219417 (measured in probe)", abs(dvol(c) - 219417) < 1, dvol(c))
    st2, _, _ = solve(cp)
    check("re-solve unchanged", st2 == ["unchanged"], st2)
    # 4 radius change -> updated; only cornerRadius changes
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(30), S("boringHole"), N(25)); st, _, e = solve(cp)
    check("radius 20 -> 25 updated", st == ["updated"] and not e and listed()[0]["cornerRadius"] == 25, (st, e))
    # 5 back to straight by clearing the optional inputs
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(30), [], []); st, _, e = solve(cp)
    c = listed()[0]
    check("cleared corner inputs -> straight again", st == ["updated"] and c["cornerType"] == "kStraight" and abs(dvol(c) - 213906) < 1, (st, c))
    # 6 validation: nothing may change
    before = listed()
    bad = [
        ("round radius 0", (S(b1), S("start"), S("upper"), N(100), N(30), S("round"), N(0)), "needs CornerRadius > 0"),
        ("boringHole without radius", (S(b1), S("start"), S("upper"), N(100), N(30), S("boringHole"), []), "needs CornerRadius > 0"),
        ("straight with radius", (S(b1), S("start"), S("upper"), N(100), N(30), S("straight"), N(10)), "must be 0"),
        ("unknown type", (S(b1), S("start"), S("upper"), N(100), N(30), S("bevel"), N(10)), "CornerType must be"),
        ("negative radius", (S(b1), S("start"), S("upper"), N(100), N(30), S("round"), N(-5)), "CornerRadius must be"),
        ("cornerType count mismatch", (S(b1), S("start"), S("upper"), N(100), N(30), S("round", "round"), N(5)), "1 value or one per beam"),
    ]
    for name, args, frag in bad:
        setp(cp, *args); _, _, e = solve(cp)
        check("rejected: " + name, len(e) == 1 and frag in e[0], e)
    check("rejections changed nothing", listed() == before)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

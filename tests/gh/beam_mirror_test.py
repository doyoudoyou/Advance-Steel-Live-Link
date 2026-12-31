#! python 3
# StraightBeam optional mirror input. Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_beammirror_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Boolean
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
    cid = bm.InstanceGuid.ToString("N")
    def setp(*vals):
        for i, v in enumerate(vals):
            bm.Params.Input[i].PersistentData.Clear()
            for x in v: bm.Params.Input[i].SetPersistentData(x)
            bm.Params.Input[i].ExpireSolution(False)
    def solve():
        bm.ExpireSolution(False); bm.CollectData(); bm.ComputeData()
        return ([str(x) for x in bm.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in bm.Params.Output[0].VolatileData.AllData(True)],
                [m for m in bm.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    def listed():
        r = rpc("model.list", componentId=cid)
        for x in r:
            for k in ("volume", "length"):
                if x.get(k) is not None: x[k] = round(x[k], 2)
        return r
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    B = lambda *a: [GH_Boolean(x) for x in a]
    A = ([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC))

    setp(*A); st, hd, e = solve(); h0 = hd[0]
    check("no mirror input: created, mirrored False", st == ["created"] and not e and listed()[0]["mirrored"] is False, (st, e))
    setp(*A, [], [], B(False)); st, hd, _ = solve()
    check("explicit mirror=false: unchanged, same handle", st == ["unchanged"] and hd == [h0], (st, hd))
    setp(*A, S("upperLeft"), [], B(False)); st, _, e = solve()
    check("upperLeft, mirror false", st == ["updated"] and not e and listed()[0]["mirrored"] is False, (st, e))
    setp(*A, S("upperLeft"), [], B(True)); st, _, e = solve()
    check("upperLeft + mirror true -> updated, read back True", st == ["updated"] and not e and listed()[0]["mirrored"] is True and listed()[0]["refAxis"] == "kUpperLeft", (st, e, listed()))
    st, _, _ = solve(); check("re-solve unchanged", st == ["unchanged"], st)
    setp(*A, [], [], B(True)); st, _, e = solve()
    check("sysSys + mirror true accepted (symmetric section: no visible change)", not e and listed()[0]["mirrored"] is True and listed()[0]["refAxis"] == "kSysSys", (st, e, listed()))
    setp(*A, S("lowerRight"), [], B(True)); st, _, e = solve()
    check("lowerRight + mirror true: both read back", not e and listed()[0]["mirrored"] is True and listed()[0]["refAxis"] == "kLowerRight", (st, e, listed()))
    setp(*A, S("lowerRight"), [], B(False)); st, _, e = solve()
    check("mirror true -> false: updated, read back False", st == ["updated"] and not e and listed()[0]["mirrored"] is False, (st, e))
    setp([P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC), S("upperLeft"), [], B(True, False)); st, _, e = solve()
    got = sorted(x["mirrored"] for x in listed()); check("per-beam mirror", not e and got == [False, True], (st, e, got))
    before = (rpc("model.stats"), listed())
    setp([P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC), [], [], B(True, False, True)); _, _, e = solve()
    check("rejected: mirror count mismatch", len(e) == 1 and "1 value or one per beam" in e[0], e)
    after = (rpc("model.stats"), listed())
    check("rejection changed nothing", after == before, "" if after == before else "BEFORE=%s AFTER=%s" % (json.dumps(before)[:400], json.dumps(after)[:400]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

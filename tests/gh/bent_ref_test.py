#! python 3
# BentBeam optional refAxis. Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_bentref_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    bc = G.BentBeamComponent(); bc.CreateAttributes(); d.AddObject(bc, False)
    cid = bc.InstanceGuid.ToString("N")
    def setp(*vals):
        for i, v in enumerate(vals):
            bc.Params.Input[i].PersistentData.Clear()
            for x in v: bc.Params.Input[i].SetPersistentData(x)
            bc.Params.Input[i].ExpireSolution(False)
    def solve():
        bc.ExpireSolution(False); bc.CollectData(); bc.ComputeData()
        return ([str(x) for x in bc.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in bc.Params.Output[0].VolatileData.AllData(True)],
                [m for m in bc.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    def listed():
        r = rpc("model.list", componentId=cid)
        for x in r:
            for k in ("volume", "length"):
                if x.get(k) is not None: x[k] = round(x[k], 2)   # float noise between reads
        return r
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    A = ([P(0, 0, 0)], [P(1500, 500, 0)], [P(3000, 0, 0)])

    setp(*A, S(SEC)); st, hd, e = solve(); h0 = hd[0]
    check("four inputs only: created, refAxis kSysSys", st == ["created"] and not e and listed()[0]["refAxis"] == "kSysSys", (st, e))
    st, hd, _ = solve(); check("re-solve unchanged, same handle", st == ["unchanged"] and hd == [h0], (st, hd))
    setp(*A, S(SEC), S("sysSys")); st, _, e = solve(); check("explicit sysSys: unchanged", st == ["unchanged"] and not e, (st, e))
    vols = {}
    for name, expect in [("upperLeft", "kUpperLeft"), ("lowerRight", "kLowerRight"), ("midLeft", "kMidLeft"), ("contourCenter", "kContourCenter")]:
        setp(*A, S(SEC), S(name)); st, _, e = solve(); r = listed()[0]; vols[name] = r["volume"]
        check("refAxis " + name, st == ["updated"] and not e and r["refAxis"] == expect, (st, e, r["refAxis"]))
    check("arc length unchanged by refAxis (3217.5)", abs(listed()[0]["length"] - 3217.5) < 0.1, listed()[0]["length"])
    # probe measured volumes: upperLeft/midLeft 12233334, lowerRight 12969768, contourCenter 12601551
    check("volume follows the probe (upperLeft 12233334, lowerRight 12969768, contourCenter 12601551)",
          abs(vols["upperLeft"] - 12233334) < 2 and abs(vols["lowerRight"] - 12969768) < 2 and abs(vols["contourCenter"] - 12601551) < 2, vols)
    st, _, _ = solve(); check("refAxis re-solve unchanged", st == ["unchanged"], st)
    setp([P(0, 0, 0), P(0, 5000, 0)], [P(1500, 500, 0), P(1500, 5500, 0)], [P(3000, 0, 0), P(3000, 5000, 0)], S(SEC), S("upperLeft", "lowerLeft")); st, _, e = solve()
    got = sorted(x["refAxis"] for x in listed()); check("per-beam refAxis", not e and got == ["kLowerLeft", "kUpperLeft"], (st, e, got))
    before = (rpc("model.stats"), listed())
    for name, args, frag in [
        ("unknown refAxis", (*A, S(SEC), S("top")), "RefAxis must be"),
        ("refAxis count mismatch", ([P(0, 0, 0), P(0, 5000, 0)], [P(1500, 500, 0), P(1500, 5500, 0)], [P(3000, 0, 0), P(3000, 5000, 0)], S(SEC), S("upperLeft", "lowerLeft", "midLeft")), "1 value or one per beam"),
        ("collinear points still rejected", ([P(0, 0, 0)], [P(1500, 0, 0)], [P(3000, 0, 0)], S(SEC), S("upperLeft")), "collinear"),
    ]:
        setp(*args); _, _, e = solve(); check("rejected: " + name, len(e) == 1 and frag in e[0], e)
    after = (rpc("model.stats"), listed())
    check("rejections changed nothing", after == before, "" if after == before else "BEFORE=%s AFTER=%s" % (json.dumps(before)[:500], json.dumps(after)[:500]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

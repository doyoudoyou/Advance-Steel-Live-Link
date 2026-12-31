#! python 3
# PolyBeam optional refAxis / zAxis. Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_polyref_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Curve, GH_Vector
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    pc = G.PolyBeamComponent(); pc.CreateAttributes(); d.AddObject(pc, False)
    cid = pc.InstanceGuid.ToString("N")
    def setp(*vals):
        for i, v in enumerate(vals):
            pc.Params.Input[i].PersistentData.Clear()
            for x in v: pc.Params.Input[i].SetPersistentData(x)
            pc.Params.Input[i].ExpireSolution(False)
    def solve():
        pc.ExpireSolution(False); pc.CollectData(); pc.ComputeData()
        return ([str(x) for x in pc.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in pc.Params.Output[0].VolatileData.AllData(True)],
                [m for m in pc.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]
    V = lambda x, y, z: GH_Vector(Vector3d(x, y, z))
    def poly(y0=0):
        return GH_Curve(PolylineCurve(Polyline([Point3d(0, y0, 0), Point3d(2000, y0, 0), Point3d(2000, y0 + 1000, 0), Point3d(4000, y0 + 1000, 0)])))
    def listed():
        r = rpc("model.list", componentId=cid)
        for x in r:
            if x.get("volume") is not None: x["volume"] = round(x["volume"])   # float noise ~1e-8 between reads
        return r

    setp([poly()], S(SEC)); st, hd, e = solve(); h0 = hd[0]
    check("two inputs only: created, refAxis kSysSys", st == ["created"] and not e and listed()[0]["refAxis"] == "kSysSys", (st, e))
    st, hd, _ = solve()
    check("re-solve unchanged, same handle", st == ["unchanged"] and hd == [h0], (st, hd))
    setp([poly()], S(SEC), S("sysSys")); st, _, e = solve()
    check("explicit sysSys == default: unchanged", st == ["unchanged"] and not e, (st, e))
    for name, expect in [("upperLeft", "kUpperLeft"), ("lowerRight", "kLowerRight"), ("midLeft", "kMidLeft"), ("contourCenter", "kContourCenter")]:
        setp([poly()], S(SEC), S(name)); st, _, e = solve()
        check("refAxis " + name, st == ["updated"] and not e and listed()[0]["refAxis"] == expect, (st, e, listed()[0]["refAxis"]))
    st, _, _ = solve(); check("refAxis re-solve unchanged", st == ["unchanged"], st)
    setp([poly(0), poly(5000)], S(SEC), S("upperLeft", "lowerLeft")); st, _, e = solve()
    got = sorted(x["refAxis"] for x in listed())
    check("per-beam refAxis", not e and got == ["kLowerLeft", "kUpperLeft"], (st, e, got))
    setp([poly()], S(SEC), [], [V(0, 1, 0)]); st, _, e = solve()
    check("explicit zAxis (0,1,0) accepted", not e and st[0] in ("created", "updated"), (st, e))
    st, _, _ = solve(); check("zAxis re-solve unchanged", st == ["unchanged"], st)
    before = (rpc("model.stats"), listed())
    bad = [
        ("unknown refAxis", ([poly()], S(SEC), S("top"), []), "RefAxis must be"),
        ("zero zAxis", ([poly()], S(SEC), [], [V(0, 0, 0)]), "non-zero"),
        ("refAxis count mismatch", ([poly(0), poly(5000)], S(SEC), S("upperLeft", "lowerLeft", "midLeft"), []), "1 value or one per beam"),
        ("zAxis count mismatch", ([poly(0), poly(5000)], S(SEC), [], [V(0, 1, 0), V(0, 1, 0), V(0, 1, 0)]), "1 value or one per beam"),
    ]
    for name, args, frag in bad:
        setp(*args); _, _, e = solve()
        check("rejected: " + name, len(e) == 1 and frag in e[0], e)
    after = (rpc("model.stats"), listed())
    check("rejections changed nothing", after == before, "" if after == before else ("BEFORE=" + json.dumps(before)[:700] + " AFTER=" + json.dumps(after)[:700]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

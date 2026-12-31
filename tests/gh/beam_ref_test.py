#! python 3
# StraightBeam refAxis / zAxis optional inputs. Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_beamref_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Vector
    from Rhino.Geometry import Point3d, Vector3d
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
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    V = lambda x, y, z: GH_Vector(Vector3d(x, y, z))
    def listed(): return rpc("model.list", componentId=cid)

    setp([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC)); st, hd, e = solve(); h0 = hd[0]
    check("3 inputs only: created, refAxis default sysSys", st == ["created"] and not e and listed()[0]["refAxis"] == "kSysSys", (st, e, listed()))
    st, hd, _ = solve()
    check("re-solve unchanged, same handle (default stays out of hash)", st == ["unchanged"] and hd == [h0], (st, hd))
    # explicit sysSys must not rebuild
    setp([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC), S("sysSys")); st, _, e = solve()
    check("explicit sysSys == default: unchanged", st == ["unchanged"] and not e, (st, e))
    for name, expect in [("upperLeft", "kUpperLeft"), ("lowerRight", "kLowerRight"), ("midLeft", "kMidLeft"), ("contourCenter", "kContourCenter")]:
        setp([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC), S(name)); st, _, e = solve()
        check("refAxis " + name, st == ["updated"] and not e and listed()[0]["refAxis"] == expect, (st, e, listed()[0]["refAxis"]))
    st, _, _ = solve()
    check("refAxis re-solve unchanged", st == ["unchanged"], st)
    # per-beam refAxis
    setp([P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC), S("upperLeft", "lowerLeft")); st, _, e = solve()
    got = sorted(x["refAxis"] for x in listed())
    check("per-beam refAxis", not e and got == ["kLowerLeft", "kUpperLeft"], (st, e, got))
    # explicit zAxis
    setp([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC), [], [V(0, 1, 0)]); st, _, e = solve()
    check("explicit zAxis (0,1,0) accepted", not e and st[0] in ("created", "updated"), (st, e))
    st, _, _ = solve()
    check("zAxis re-solve unchanged", st == ["unchanged"], st)
    # validation
    before = (rpc("model.stats"), listed())
    bad = [
        ("unknown refAxis", ([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC), S("top"), []), "RefAxis must be"),
        ("zero zAxis", ([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC), [], [V(0, 0, 0)]), "non-zero"),
        ("zAxis parallel to beam", ([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC), [], [V(1, 0, 0)]), "parallel"),
        ("refAxis count mismatch", ([P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC), S("upperLeft", "lowerLeft", "midLeft"), []), "1 value or one per beam"),
        ("zAxis count mismatch", ([P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC), [], [V(0, 1, 0), V(0, 1, 0), V(0, 1, 0)]), "1 value or one per beam"),
    ]
    for name, args, frag in bad:
        setp(*args); _, _, e = solve()
        check("rejected: " + name, len(e) == 1 and frag in e[0], e)
    check("rejections changed nothing", (rpc("model.stats"), listed()) == before)
    # vertical column with default zAxis keeps working (default is not checked for parallelism)
    setp([P(0, 0, 0)], [P(0, 0, 3000)], S(SEC), [], []); st, _, e = solve()
    check("vertical column with default ZAxis still works", not e and st[0] in ("created", "updated"), (st, e))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

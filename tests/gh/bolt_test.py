#! python 3
# RectangularBoltPattern.AtCentrePoint: create, unchanged, update, validation, remove. Headless in Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_bolt_result.txt"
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
    clr.AddReference("Grasshopper")
    clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll")
    clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G

    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)

    d = GH_Document(); d.Enabled = True
    c = G.RectangularBoltPatternComponent(); c.CreateAttributes(); d.AddObject(c, False)
    cid = c.InstanceGuid.ToString("N")
    def setin(*vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
    def solve():
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        st = [str(x) for x in c.Params.Output[1].VolatileData.AllData(True)]
        hd = [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
        errs = [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        return st, hd, errs
    pln = lambda *a: [GH_Plane(a_) for a_ in a]
    ints = lambda *a: [GH_Integer(x) for x in a]
    nums = lambda *a: [GH_Number(x) for x in a]
    xy = Plane(Point3d(1000, 2000, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0))
    rot = Plane(Point3d(5000, 0, 0), Vector3d(0, 1, 0), Vector3d(0, 0, 1))   # pattern in a YZ-direction plane

    base = rpc("model.stats")["allTagged"]
    setin(pln(xy, rot), ints(3), ints(2), nums(80), nums(60), nums(22))
    st, hd, errs = solve()
    check("create 2 patterns", st == ["created", "created"] and not errs, (st, errs))
    lst = rpc("model.list", componentId=cid)
    check("kind=boltrect, Nx/Ny/Dx/Dy/diameter read back",
          len(lst) == 2 and all(x["kind"] == "boltrect" and x["nx"] == 3 and x["ny"] == 2 and x["dx"] == 80 and x["dy"] == 60 and x["diameter"] == 22 for x in lst), lst)
    st2, hd2, _ = solve()
    check("resolve unchanged, handles stable", st2 == ["unchanged"] * 2 and hd2 == hd, (st2, hd2, hd))
    setin(pln(xy, rot), ints(3, 4), ints(2), nums(80), nums(60), nums(22)); st3, _, _ = solve()
    check("change Nx of second -> only it updated", st3 == ["unchanged", "updated"], st3)
    lst = rpc("model.list", componentId=cid)
    check("updated one now has Nx=4", sorted(x["nx"] for x in lst) == [3, 4], lst)
    setin(pln(xy, rot), ints(3, 4), ints(2), nums(80), nums(60), nums(22)); st3b, _, _ = solve()
    check("re-solve after update is stable", st3b == ["unchanged"] * 2, st3b)
    setin(pln(xy), ints(1), ints(1), nums(0), nums(0), nums(22)); st4, _, e4 = solve()
    check("single bolt (1x1, spacing 0) accepted; second pattern deleted", st4 == ["updated"] and not e4 and len(rpc("model.list", componentId=cid)) == 1, (st4, e4))

    before = rpc("model.stats")
    cases = [
        ("Nx=0", (pln(xy), ints(0), ints(2), nums(80), nums(60), nums(22)), ">= 1"),
        ("Dx=0 with Nx>1", (pln(xy), ints(3), ints(2), nums(0), nums(60), nums(22)), "Dx must be > 0"),
        ("negative Dy", (pln(xy), ints(3), ints(2), nums(80), nums(-5), nums(22)), "Dy"),
        ("diameter 0", (pln(xy), ints(3), ints(2), nums(80), nums(60), nums(0)), "Diameter"),
        ("over limit 40x30", (pln(xy), ints(40), ints(30), nums(10), nums(10), nums(22)), "limit"),
        ("count mismatch", (pln(xy, rot), ints(3, 3, 3), ints(2), nums(80), nums(60), nums(22)), "1 value or one per plane"),
    ]
    for name, args, frag in cases:
        setin(*args); _, _, e = solve()
        check("rejected: " + name, len(e) == 1 and frag in e[0], e)
    check("rejections changed nothing", rpc("model.stats") == before)

    setin(pln(xy), ints(3), ints(2), nums(80), nums(60), nums(22)); solve()
    n = c.BakeToAs(); s = rpc("model.stats")
    check("bake keeps objects, drops tags", n == 1 and s["allTagged"] == base, (n, s))
    d.RemoveObject(c, False)
    check("removing component after bake keeps baked pattern", rpc("model.stats")["objects"] >= 2, rpc("model.stats"))

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0]))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

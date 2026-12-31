#! python 3
# Bent / Poly / Tapered beam components: create, unchanged, update, validation, remove. Headless in Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_beamkinds_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number, GH_String, GH_Point
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve, ArcCurve, Arc
    import AsLiveLink.Gh as G

    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"

    def make(cls):
        d = GH_Document(); d.Enabled = True
        c = cls(); c.CreateAttributes(); d.AddObject(c, False)
        return d, c
    def setin(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        st = [str(x) for x in c.Params.Output[1].VolatileData.AllData(True)]
        hd = [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
        errs = [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        return st, hd, errs
    pts = lambda *a: [GH_Point(Point3d(*p)) for p in a]
    sec = lambda s=SEC: [GH_String(s)]
    nums = lambda *a: [GH_Number(x) for x in a]

    base = rpc("model.stats")
    check("baseline empty", base["objects"] == 0 or base["allTagged"] == 0, base)

    # ---------- Bent beam ----------
    d, c = make(G.BentBeamComponent); cid = c.InstanceGuid.ToString("N")
    S = pts((0, 0, 0), (0, 3000, 0)); M = pts((1500, 500, 0), (1500, 3500, 0)); E = pts((3000, 0, 0), (3000, 3000, 0))
    setin(c, S, M, E, sec())
    st, hd, errs = solve(c)
    check("bent: create 2", st == ["created", "created"] and not errs, (st, errs))
    lst = rpc("model.list", componentId=cid)
    check("bent: kind=bent, section read back", all(x["kind"] == "bent" and x["section"] == SEC for x in lst), lst)
    arc_len = [round(x["length"]) for x in lst]
    check("bent: arc longer than chord (3000)", all(l > 3000 for l in arc_len), arc_len)
    st2, hd2, _ = solve(c)
    check("bent: resolve unchanged, handles stable", st2 == ["unchanged"] * 2 and hd2 == hd, (st2, hd2, hd))
    M2 = pts((1500, 800, 0), (1500, 3500, 0)); setin(c, S, M2, E, sec())
    st3, _, _ = solve(c)
    check("bent: change one mid point -> only it updated", st3 == ["updated", "unchanged"], st3)
    before = rpc("model.stats")
    setin(c, pts((0, 0, 0)), pts((1500, 0, 0)), pts((3000, 0, 0)), sec()); _, _, e1 = solve(c)
    check("bent: collinear points rejected", len(e1) == 1 and "collinear" in e1[0], e1)
    setin(c, pts((0, 0, 0)), pts((0, 0, 0)), pts((3000, 0, 0)), sec()); _, _, e2 = solve(c)
    check("bent: duplicate points rejected", len(e2) == 1, e2)
    setin(c, S, M, pts((3000, 0, 0)), sec()); _, _, e3 = solve(c)
    check("bent: count mismatch rejected (GH side)", len(e3) == 1 and "counts differ" in e3[0], e3)
    setin(c, S, M, E, sec("Nope#@\u00a7@#XYZ")); _, _, e4 = solve(c)
    check("bent: unknown section rejected", len(e4) == 1 and "unknown section" in e4[0], e4)
    check("bent: rejections changed nothing", rpc("model.stats") == before)
    d.RemoveObject(c, False)
    check("bent: remove component deletes its beams", rpc("model.stats")["allTagged"] == 0, rpc("model.stats"))

    # ---------- Poly beam ----------
    d, c = make(G.PolyBeamComponent); cid = c.InstanceGuid.ToString("N")
    pl1 = PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(2000, 0, 0), Point3d(2000, 2000, 0), Point3d(4000, 2000, 0)]))
    setin(c, [GH_Curve(pl1)], sec())
    st, hd, errs = solve(c)
    check("poly: create 1", st == ["created"] and not errs, (st, errs))
    lst = rpc("model.list", componentId=cid)
    check("poly: kind=poly, length = 2000+2000+2000", len(lst) == 1 and lst[0]["kind"] == "poly" and abs(lst[0]["length"] - 6000) < 1, lst)
    st2, hd2, _ = solve(c)
    check("poly: resolve unchanged", st2 == ["unchanged"] and hd2 == hd, (st2, hd2))
    pl2 = PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(2000, 0, 0), Point3d(2000, 2500, 0), Point3d(4000, 2500, 0)]))
    setin(c, [GH_Curve(pl2)], sec()); st3, _, _ = solve(c)
    check("poly: change a vertex -> updated", st3 == ["updated"], st3)
    before = rpc("model.stats")
    closed = PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(1000, 0, 0), Point3d(1000, 1000, 0), Point3d(0, 0, 0)]))
    setin(c, [GH_Curve(closed)], sec()); _, _, e1 = solve(c)
    check("poly: closed polyline rejected", len(e1) == 1 and "closed" in e1[0], e1)
    arc = ArcCurve(Arc(Point3d(0, 0, 0), Point3d(100, 100, 0), Point3d(200, 0, 0)))
    setin(c, [GH_Curve(arc)], sec()); _, _, e2 = solve(c)
    check("poly: arc rejected", len(e2) == 1 and "polyline" in e2[0], e2)
    setin(c, [GH_Curve(pl1)], sec("Nope#@\u00a7@#XYZ")); _, _, e3 = solve(c)
    check("poly: unknown section rejected", len(e3) == 1, e3)
    check("poly: rejections changed nothing", rpc("model.stats") == before)
    d.RemoveObject(c, False)
    check("poly: remove deletes", rpc("model.stats")["allTagged"] == 0)

    # ---------- Tapered beam ----------
    d, c = make(G.TaperedBeamComponent); cid = c.InstanceGuid.ToString("N")
    S = pts((0, 0, 0), (0, 2000, 0)); E = pts((6000, 0, 0), (6000, 2000, 0))
    setin(c, S, E, nums(500), nums(250), nums(10))
    st, hd, errs = solve(c)
    check("tapered: create 2", st == ["created", "created"] and not errs, (st, errs))
    lst = rpc("model.list", componentId=cid)
    check("tapered: kind=tapered, length 6000", len(lst) == 2 and all(x["kind"] == "tapered" and abs(x["length"] - 6000) < 1 for x in lst), lst)
    st2, hd2, _ = solve(c)
    check("tapered: resolve unchanged", st2 == ["unchanged"] * 2 and hd2 == hd, (st2, hd2))
    setin(c, S, E, nums(500, 600), nums(250), nums(10)); st3, _, _ = solve(c)
    check("tapered: change start height of second -> updated", st3 == ["unchanged", "updated"], st3)
    before = rpc("model.stats")
    setin(c, S, E, nums(0), nums(250), nums(10)); _, _, e1 = solve(c)
    check("tapered: zero height rejected", len(e1) == 1 and "> 0" in e1[0], e1)
    setin(c, S, E, nums(500), nums(250), nums(-3)); _, _, e2 = solve(c)
    check("tapered: negative web thickness rejected", len(e2) == 1, e2)
    setin(c, pts((0, 0, 0)), pts((0, 0, 0)), nums(500), nums(250), nums(10)); _, _, e3 = solve(c)
    check("tapered: start==end rejected", len(e3) == 1, e3)
    setin(c, S, E, nums(500, 400, 300), nums(250), nums(10)); _, _, e4 = solve(c)
    check("tapered: wrong value count rejected", len(e4) == 1 and "1 value" in e4[0], e4)
    check("tapered: rejections changed nothing", rpc("model.stats") == before)
    setin(c, S, E, nums(500), nums(250), nums(10)); solve(c)
    n = c.BakeToAs()
    s = rpc("model.stats")
    check("tapered: bake keeps objects, drops tags", n == 2 and s["allTagged"] == 0 and s["objects"] >= 2, (n, s))
    d.RemoveObject(c, False)
    check("tapered: removing component after bake keeps baked beams", rpc("model.stats")["objects"] >= 2, rpc("model.stats"))

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0]))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# Phase 4.2: Beam.ByCurve. Native GH curves -> straight / bent / poly beams; splines approximated; closed curves refused.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_bycurve_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve, LineCurve, Line, Arc, ArcCurve, Curve, Circle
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
    def setp(c, idx, vals):
        prm = c.Params.Input[idx]; prm.PersistentData.Clear()
        for x in vals: prm.SetPersistentData(x)
        prm.ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        outs = [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output]
        return outs, [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Remark)]
    gid = lambda c: c.InstanceGuid.ToString("N")
    def listed(c): return rpc("model.list", ComponentId=gid(c))
    C = lambda crv: GH_Curve(crv)

    line = LineCurve(Line(Point3d(0, 0, 0), Point3d(4000, 0, 0)))
    arc = ArcCurve(Arc(Point3d(0, 2000, 0), Point3d(2000, 3000, 0), Point3d(4000, 2000, 0)))
    poly = PolylineCurve(Polyline([Point3d(0, 5000, 0), Point3d(2000, 5000, 0), Point3d(2000, 7000, 0), Point3d(4000, 7000, 0)]))
    spline = Curve.CreateInterpolatedCurve([Point3d(0, 9000, 0), Point3d(1500, 9800, 0), Point3d(3000, 9200, 0), Point3d(4500, 10000, 0)], 3)
    L("INFO spline is linear/arc/polyline: %s %s %s" % (spline.IsLinear(), spline.IsArc(), spline.IsPolyline()))

    b = add(G.BeamByCurveComponent())
    setp(b, 0, [C(line), C(arc), C(poly), C(spline)]); setp(b, 1, [GH_String(SEC)])
    (h, st, kind, ci, dev), e, rm = solve(b)
    check("T1 4 curves -> 4 beams created, no errors", len(h) == 4 and st == ["created"] * 4 and e == [], (h, st, e))
    check("T1 kinds straight / bent / poly / poly(approx)", kind == ["straight", "bent", "poly", "poly (approx)"], kind)
    check("T1 curveIndex 0..3", ci == ["0", "1", "2", "3"], ci)
    check("T1 deviation 0 for exact, <= 1 for spline", [float(x) for x in dev[:3]] == [0, 0, 0] and 0 < float(dev[3]) <= 1.0, dev)
    lst = listed(b)
    check("T1 AS kinds read back beam / bent / poly / poly", [x["kind"] for x in lst] == ["beam", "bent", "poly", "poly"], [x["kind"] for x in lst])
    check("T1 straight length 4000", abs(lst[0]["length"] - 4000) < 1e-3, lst[0]["length"])
    check("T1 approximation remark", any("approximated" in x for x in rm), rm)

    # T2 re-solve: unchanged
    (h2, st2, _, _, _), e, _ = solve(b)
    check("T2 re-solve unchanged, same handles", st2 == ["unchanged"] * 4 and h2 == h, st2)

    # T3 arcs mode: spline -> several straight / bent beams; first three unchanged
    setp(b, 3, [GH_String("arcs")])
    (h3, st3, k3, ci3, dev3), e, _ = solve(b)
    n_sp = len([x for x in ci3 if x == "3"])
    check("T3 arcs mode: spline -> >=2 segments of straight/bent", n_sp >= 2 and all(k.endswith("(approx)") and k.split()[0] in ("straight", "bent") for k, c in zip(k3, ci3) if c == "3"), (k3, ci3))
    check("T3 exact curves unchanged", st3[:3] == ["unchanged"] * 3 and e == [], (st3, e))
    check("T3 deviation within tolerance", all(float(x) <= 1.0 for x in dev3), dev3)
    lst3 = listed(b)
    check("T3 AS count matches pieces", len(lst3) == len(h3), (len(lst3), len(h3)))

    # T4 closed curve -> refused, model unchanged
    before = rpc("model.stats")
    circ = ArcCurve(Circle(Point3d(0, 12000, 0), 500))
    setp(b, 0, [C(line), C(circ)]); setp(b, 3, [GH_String("polyline")])
    (h4, st4, _, _, _), e, _ = solve(b)
    after = rpc("model.stats")
    check("T4 closed curve refused, nothing sent", any("closed" in x for x in e) and h4 == [] and before == after, (e, before, after))

    # T5 tolerance change -> spline rebuilt with different vertices
    setp(b, 0, [C(spline)]); setp(b, 2, [GH_Number(1.0)])
    (h5a, st5a, _, _, d5a), e, _ = solve(b)
    setp(b, 2, [GH_Number(50.0)])
    (h5, st5, k5, _, d5), e, _ = solve(b)
    check("T5 coarser tolerance -> updated, larger deviation", st5 == ["updated"] and float(d5[0]) > float(d5a[0]) and float(d5[0]) <= 50, (st5a, st5, d5a, d5))
    check("T5 only 1 beam left for the component", len(listed(b)) == 1, len(listed(b)))

    # T6 bad section -> rollback
    setp(b, 1, [GH_String("Nope#@\u00a7@#X")]); (h6, st6, _, _, _), e, _ = solve(b)
    check("T6 unknown section rejected", len(e) > 0 and len(listed(b)) == 1, e)
    setp(b, 1, [GH_String(SEC)]); solve(b)

    # T7 delete component -> its beams go
    d.RemoveObject(b, False); b.RemovedFromDocument(d)
    check("T7 component deleted -> 0 tagged", rpc("model.stats")["allTagged"] == 0, rpc("model.stats"))
    L("RESULT %d failures" % fails[0])
except Exception:
    L("EXCEPTION " + traceback.format_exc())
L("DONE")

#! python 3
# Weld range check v2 (2026-10-14, probe debug.weldfp): weld points / line vertices / segment midpoints must be within
# 1 mm of every connected part's BODY (was: bounding box). Loopholes of the bbox check:
#   W1 weld point beside a beam flange (inside the beam's bbox, in the air)
#   W2 weld point in a diagonal beam's bbox but off the beam
#   W3 weld point over a plate opening
#   W4 weld line whose ends are on the parts but whose middle crosses a plate opening
# Controls: weld point on flange top / plate top, weld line along the plate edge on the beam flange.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_weldfp_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Integer, GH_Curve
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"; TOP = 125.7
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
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def poly(pts, closed=False):
        ps = [Point3d(*p) for p in pts] + ([Point3d(*pts[0])] if closed else [])
        return GH_Curve(PolylineCurve(Polyline(ps)))
    def stats(): return rpc("model.stats")
    # beam B0 along X, diagonal beam BD, plate PL on top of B0's flange (y -100..300 at x 1000..1400) with an opening
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 4000, 0)], S(SEC)); (bh, _), _ = solve(bc)
    B0, BD = bh
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [poly([(1000, -100, TOP), (1400, -100, TOP), (1400, 300, TOP), (1000, 300, TOP)], True), poly([(1000, 2000, TOP), (1400, 2000, TOP), (1400, 2400, TOP), (1000, 2400, TOP)], True)], N(20)); (ph, _), _ = solve(pc)
    PL, PD = ph
    cut = add(G.PlatePolycutFromPolyCurveComponent()); setp(cut, S(PL), [poly([(1150, -60, TOP), (1250, -60, TOP), (1250, 60, TOP), (1150, 60, TOP)], True)]); _, ec = solve(cut)
    check("setup: 2 beams, plate on the flange with a 100x120 opening over the beam, plate near the diagonal beam", not ec, ec)
    def weld(case, kind, geom, parts, ok):
        c = add(G.WeldPointComponent() if kind == "p" else G.WeldLineComponent()); before = stats()
        setp(c, geom, S(*parts), I(2)); (h, st), err = solve(c)
        if ok: check(case, st == ["created"] and not err, (st, err))
        else: check(case, any("is not at part" in x for x in err) and stats() == before, (err, "" if stats() == before else "MODEL CHANGED"))
        d.RemoveObject(c, False); c.RemovedFromDocument(d)
    weld("control: weld point on the flange top at the plate edge accepted", "p", [P(1000, 0, TOP)], (PL, B0), True)
    weld("control: weld line along the plate edge on the flange accepted", "l", [poly([(1000, -60, TOP), (1000, 60, TOP)])], (PL, B0), True)
    weld("W1: weld point beside the flange (y 70, z 0: in the beam bbox, in the air) refused", "p", [P(1000, 70, 0)], (B0, PL), False)
    weld("W3: weld point over the plate opening (on the flange) refused", "p", [P(1200, 0, TOP)], (PL, B0), False)
    weld("W4: weld line, ends on solid plate, middle over the opening refused", "l", [poly([(1100, 0, TOP), (1300, 0, TOP)])], (PL, B0), False)
    # W5: long segment whose MIDPOINT is on solid plate but which crosses the opening (x 1150..1250) off-centre
    weld("W5: weld line x 1020..1380 at y 0: midpoint 1200 over the opening -> refused (also 3.10)", "l", [poly([(1020, 0, TOP), (1380, 0, TOP)])], (PL, B0), False)
    # W6: vertices (1140 / 1400) and midpoint (1270) on solid plate, but x 1150..1250 of the segment is over the opening
    weld("W6: weld line x 1140..1400 at y 0: ends and midpoint solid, crosses the opening off-centre -> refused (3.10 missed it)", "l", [poly([(1140, 0, TOP), (1400, 0, TOP)])], (PL, B0), False)
    weld("W8: weld line x 1010..1390 at y 65 (beside the opening, still on the flange) accepted", "l", [poly([(1010, 65, TOP), (1390, 65, TOP)])], (PL, B0), True)
    weld("W2: weld point in the diagonal beam's bbox but off it refused", "p", [P(1200, 2000, TOP)], (PD, BD), False)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

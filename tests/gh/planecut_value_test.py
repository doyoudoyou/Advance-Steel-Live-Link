#! python 3
# BeamPlaneCut.ByStartValue / ByEndValue against AS2027 (headless Rhino).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_planecutval_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Number
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    FULL = 11754360.0; TOL = 0.01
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
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z)); N = lambda *a: [GH_Number(x) for x in a]

    # beams: b0 along +X (y=0); b1 along +X (y=1000); b2 along -X from 3000 to 0 (y=2000);
    # b3 diagonal in plan (0,3000)->(2121.32,5121.32) = 3000 long at 45 deg; b4 sloped (0,7000,0)->(2400,7000,1800) = 3000 long
    bc = add(G.StraightBeamByPointsComponent())
    a = 3000 / math.sqrt(2)
    starts = [P(0, 0, 0), P(0, 1000, 0), P(3000, 2000, 0), P(0, 3000, 0), P(0, 7000, 0)]
    ends = [P(3000, 0, 0), P(3000, 1000, 0), P(0, 2000, 0), P(a, 3000 + a, 0), P(2400, 7000, 1800)]
    setp(bc, starts, ends, S(SEC)); st, bh, e = solve(bc)
    check("beams created", st == ["created"] * 5 and not e, (st, e))
    sc = add(G.BeamPlaneCutByStartValueComponent()); ec = add(G.BeamPlaneCutByEndValueComponent())
    def cuts(c): return sorted(rpc("planecuts.list", componentId=c.InstanceGuid.ToString("N")), key=lambda x: x["idx"])
    def vol(h): return [x["volume"] for x in rpc("model.list", componentId=bc.InstanceGuid.ToString("N")) if x["handle"] == h][0]

    # 1) start 200 on b0 -> x 200..3000
    setp(sc, S(bh[0]), N(200)); st, sh, e = solve(sc); r = cuts(sc)
    check("ByStartValue 200: created", st == ["created"] and not e and len(r) == 1, (st, e))
    if r:
        check("start 200: body x 200..3000, volume 2800/3000", abs(r[0]["bodyMin"][0] - 200) < TOL and abs(r[0]["bodyMax"][0] - 3000) < TOL and abs(r[0]["beamVolume"] - FULL * 2800 / 3000) < 10, r[0])
    st, sh2, _ = solve(sc); check("re-solve unchanged", st == ["unchanged"] and sh2 == sh, (st, sh, sh2))

    # 2) end 300 on b1 -> x 0..2700
    setp(ec, S(bh[1]), N(300)); st, _, e = solve(ec); r = cuts(ec)
    check("ByEndValue 300: body x 0..2700", st == ["created"] and not e and r and abs(r[0]["bodyMin"][0]) < TOL and abs(r[0]["bodyMax"][0] - 2700) < TOL, (st, e, r and (r[0]["bodyMin"], r[0]["bodyMax"])))

    # 3) start and end on the same beam b0 (two components) -> 200..2500
    setp(ec, S(bh[0], bh[1]), N(500, 300)); st, _, e = solve(ec); r = cuts(ec)
    rb0 = [x for x in r if x["beam"] == bh[0]]
    check("start 200 (one component) + end 500 (other) on one beam: body 200..2500, volume 2300/3000",
          not e and rb0 and abs(rb0[0]["bodyMin"][0] - 200) < TOL and abs(rb0[0]["bodyMax"][0] - 2500) < TOL and abs(rb0[0]["beamVolume"] - FULL * 2300 / 3000) < 10, (st, e, rb0))

    # 4) beam drawn -X: "start" is at x=3000 -> start 400 keeps x 0..2600
    setp(sc, S(bh[0], bh[2]), N(200, 400)); st, _, e = solve(sc); r = cuts(sc)
    rb2 = [x for x in r if x["beam"] == bh[2]]
    check("reversed beam: start is at x=3000, start 400 keeps x 0..2600", not e and rb2 and abs(rb2[0]["bodyMin"][0]) < TOL and abs(rb2[0]["bodyMax"][0] - 2600) < TOL, (st, e, rb2 and (rb2[0]["bodyMin"], rb2[0]["bodyMax"])))

    # 5) diagonal beam in plan: start 600 -> volume 2400/3000, square cut (body min x along axis ~ 600*cos45 - half flange * sin45)
    setp(sc, S(bh[0], bh[2], bh[3]), N(200, 400, 600)); st, _, e = solve(sc); r = cuts(sc)
    rb3 = [x for x in r if x["beam"] == bh[3]]
    check("45-deg plan beam: start 600 -> volume 2400/3000", not e and rb3 and abs(rb3[0]["beamVolume"] - FULL * 2400 / 3000) < 10, (st, e, rb3 and rb3[0]["beamVolume"]))
    if rb3: L("INFO 45-deg beam body min %s max %s angleY %s angleZ %s" % (rb3[0]["bodyMin"], rb3[0]["bodyMax"], rb3[0]["angleY"], rb3[0]["angleZ"]))

    # 6) sloped beam: end 1000 -> volume 2000/3000; square to the sloped axis (angles 0)
    setp(ec, S(bh[0], bh[1], bh[4]), N(500, 300, 1000)); st, _, e = solve(ec); r = cuts(ec)
    rb4 = [x for x in r if x["beam"] == bh[4]]
    check("sloped beam: end 1000 -> volume 2000/3000, cut square to the axis (angles 0)", not e and rb4 and abs(rb4[0]["beamVolume"] - FULL * 2000 / 3000) < 10 and abs(rb4[0]["angleY"]) < 1e-6 and abs(rb4[0]["angleZ"]) < 1e-6, (st, e, rb4))

    # 7) change the length -> updated, not stacked
    setp(sc, S(bh[0], bh[2], bh[3]), N(700, 400, 600)); st, _, e = solve(sc); r = cuts(sc)
    rb0 = [x for x in r if x["beam"] == bh[0]]
    check("start 200 -> 700: item 0 updated, body starts at 700", st[0] == "updated" and st[1:] == ["unchanged", "unchanged"] and not e and rb0 and abs(rb0[0]["bodyMin"][0] - 700) < TOL, (st, e, rb0 and rb0[0]["bodyMin"]))

    # 8) rejections, nothing changes
    def snap(): return (cuts(sc), cuts(ec), [round(vol(h), 1) for h in bh])
    before = snap()
    for name, comp, args, frag in [
        ("length 0", sc, (S(bh[1]), N(0)), "shorteningLength must be > 0"),
        ("negative length", ec, (S(bh[1]), N(-50)), "shorteningLength must be > 0"),
        ("length = beam length", sc, (S(bh[1]), N(3000)), "must be shorter than the beam"),
        ("length longer than the beam", ec, (S(bh[1]), N(5000)), "must be shorter than the beam"),
        ("start + end overlap (start 700 + end 2500 on b0)", ec, (S(bh[0]), N(2500)), "whole beam"),
        ("unknown handle", sc, (S("FFFFF"), N(100)), "no object with handle"),
        ("list length mismatch", sc, (S(bh[1]), N(100, 200)), "1 value or one per beam"),
    ]:
        keep = [list(comp.Params.Input[i].PersistentData.AllData(True)) for i in range(2)]
        setp(comp, *args); st, _, e = solve(comp); L("INFO %s -> %s" % (name, e))
        check("rejected: " + name, len(e) == 1 and frag in e[0], (st, e))
        setp(comp, *keep); solve(comp)
    after = snap()
    check("rejections changed nothing", after == before, "" if after == before else (before, after))

    # 9) delete both components -> beams back to full volume
    d.RemoveObject(sc, False); d.RemoveObject(ec, False); time.sleep(1)
    vols = [vol(h) for h in bh]
    check("components deleted -> all 5 beams back to full volume", all(abs(v - FULL) < 10 for v in vols), vols)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

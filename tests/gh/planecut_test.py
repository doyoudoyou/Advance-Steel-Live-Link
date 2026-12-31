#! python 3
# BeamPlaneCut.ByCS against AS2027 (headless Rhino).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_planecut_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Plane, GH_Number
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    TOL = 0.01          # AS leaves the cut face 0.001 mm inside the plane (measured 200.001 / 2699.999); same as the server SideTol
    FULL = 11754360.0   # UB254X146X31, 3000 mm (measured earlier)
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
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def PN(o, n):
        v = Vector3d(*n); v.Unitize(); return GH_Plane(Plane(Point3d(*o), v))

    # five straight beams along +X, length 3000, at y = 0, 1000, 2000, 3000, 4000
    bc = add(G.StraightBeamByPointsComponent())
    ys = [0, 1000, 2000, 3000, 4000]
    setp(bc, [P(0, y, 0) for y in ys], [P(3000, y, 0) for y in ys], S(SEC))
    st, bh, e = solve(bc); check("beams created", st == ["created"] * 5 and not e, (st, e))
    b0, b1, b2, b3, b4 = bh
    cc = add(G.BeamPlaneCutComponent()); cid = cc.InstanceGuid.ToString("N")
    def cuts():
        r = rpc("planecuts.list", componentId=cid)
        return sorted(r, key=lambda x: x["idx"])

    # 1) remove the first 200 mm (normal -X at x=200 removes x<200)
    setp(cc, S(b0), [PN((200, 0, 0), (-1, 0, 0))])
    st, ch, e = solve(cc); r = cuts()
    check("start cut: created", st == ["created"] and not e and len(r) == 1, (st, e))
    if r:
        x = r[0]
        check("start cut: body x 200..3000, volume 2800/3000", abs(x["bodyMin"][0] - 200) < TOL and abs(x["bodyMax"][0] - 3000) < TOL and abs(x["beamVolume"] - FULL * 2800 / 3000) < 10, x)
        L("INFO start cut end=%s" % x["end"])
    st, ch2, _ = solve(cc); check("re-solve unchanged, same handle", st == ["unchanged"] and ch2 == ch, (st, ch, ch2))

    # 2) move the plane -> updated, old cut replaced (not stacked)
    setp(cc, S(b0), [PN((500, 0, 0), (-1, 0, 0))])
    st, _, e = solve(cc); r = cuts()
    check("move plane to x=500: updated, body starts at 500 (old cut gone)", st == ["updated"] and not e and r and abs(r[0]["bodyMin"][0] - 500) < TOL, (st, e, r and r[0]["bodyMin"]))

    # 3) both ends of one beam (two items on the same beam), oblique cuts on other beams
    setp(cc, S(b0, b0, b1, b2), [PN((200, 0, 0), (-1, 0, 0)), PN((2700, 0, 0), (1, 0, 0)),
                                PN((200, 1000, 0), (-1, 0, -1)), PN((200, 2000, 0), (-math.cos(math.pi / 6), -math.sin(math.pi / 6), 0))])
    st, _, e = solve(cc); r = cuts()
    check("4 cuts: no errors", not e and len(r) == 4, (st, e, len(r)))
    if len(r) == 4:
        a, b, c, dd = r
        check("both ends on one beam: body x 200..2700, volume 2500/3000", abs(b["bodyMin"][0] - 200) < TOL and abs(b["bodyMax"][0] - 2700) < TOL and abs(b["beamVolume"] - FULL * 2500 / 3000) < 10, (b["bodyMin"], b["bodyMax"], b["beamVolume"]))
        check("oblique XZ 45: body x from 74.3 (200-125.7), angleY 45 deg", abs(c["bodyMin"][0] - 74.3) < 0.05 and abs(abs(c["angleY"]) - math.pi / 4) < 1e-4, (c["bodyMin"], c["angleY"], c["angleZ"]))
        check("oblique XY 30: body x from 157.8 (200-73*tan30), angleZ 30 deg", abs(dd["bodyMin"][0] - (200 - 73.05 * math.tan(math.pi / 6))) < 0.1 and abs(abs(dd["angleZ"]) - math.pi / 6) < 1e-4, (dd["bodyMin"], dd["angleY"], dd["angleZ"]))
        check("oblique cuts keep 2800 mm of axis: volume ~ 2800/3000", abs(c["beamVolume"] - FULL * 2800 / 3000) < 50 and abs(dd["beamVolume"] - FULL * 2800 / 3000) < 50, (c["beamVolume"], dd["beamVolume"]))
    st, _, _ = solve(cc); check("re-solve with 4 cuts unchanged", st == ["unchanged"] * 4, st)

    # 4) cope + plane cut on the same beam coexist (CopeSync must ignore plane cuts)
    cp = add(G.BeamCopeComponent())
    setp(cp, S(b3), S("end"), S("upper"), [GH_Number(100)], [GH_Number(30)])
    st, _, e = solve(cp)
    setp(cc, S(b3), [PN((200, 3000, 0), (-1, 0, 0))])
    st2, _, e2 = solve(cc)
    copes = rpc("copes.list", componentId=cp.InstanceGuid.ToString("N")); r = cuts()
    check("cope (end) + plane cut (start) on one beam", not e and not e2 and len(copes) == 1 and len(r) == 1 and r[0]["beam"] == b3, (st, e, st2, e2, len(copes), len(r)))
    st, _, _ = solve(cp); check("cope re-solve unchanged next to the plane cut", st == ["unchanged"], st)
    d.RemoveObject(cp, False); time.sleep(1)
    check("deleting the cope component leaves the plane cut", len(cuts()) == 1 and rpc("copes.list", componentId=cp.InstanceGuid.ToString("N")) == [], len(cuts()))

    # 5) beam rebuilt (length change) -> new handle; old cut gone with it; re-fed cut lands on the new beam
    setp(cc, S(b4), [PN((200, 4000, 0), (-1, 0, 0))]); solve(cc)
    setp(bc, [P(0, y, 0) for y in ys], [P(3000, 0, 0), P(3000, 1000, 0), P(3000, 2000, 0), P(3000, 3000, 0), P(3600, 4000, 0)], S(SEC))
    st, bh2, e = solve(bc)
    check("beam 4 rebuilt with a new handle", st[4] == "updated" and bh2[4] != b4, (st, b4, bh2[4]))
    check("old cut went away with the old beam", cuts() == [], cuts())
    setp(cc, S(bh2[4]), [PN((200, 4000, 0), (-1, 0, 0))]); st, _, e = solve(cc); r = cuts()
    check("cut re-created on the new beam (3600 long -> 3400 kept)", st == ["created"] and not e and r and r[0]["beam"] == bh2[4] and abs(r[0]["bodyMax"][0] - 3600) < TOL and abs(r[0]["bodyMin"][0] - 200) < TOL, (st, e, r))
    b4 = bh2[4]

    # 6) rejections: nothing changes
    def snap(): return (cuts(), [round(x["volume"], 1) for x in rpc("model.list", componentId=bc.InstanceGuid.ToString("N"))])
    before = snap()
    for name, args, frag in [
        ("plane misses the beam", (S(b4), [PN((5000, 4000, 0), (1, 0, 0))]), "removes no material"),
        ("plane removes the whole beam", (S(b4), [PN((5000, 4000, 0), (-1, 0, 0))]), "whole beam"),
        ("plane parallel to the beam", (S(b4), [PN((200, 4000, 0), (0, 1, 0))]), "parallel to the beam axis"),
        ("unknown handle", (S("FFFFF"), [PN((200, 0, 0), (-1, 0, 0))]), "no object with handle"),
        ("list length mismatch", (S(b4, b0), [PN((200, 4000, 0), (-1, 0, 0)), PN((200, 0, 0), (-1, 0, 0)), PN((200, 0, 0), (-1, 0, 0))]), "1 value or one per beam"),
    ]:
        setp(cc, *args); st, _, e = solve(cc); L("INFO %s -> %s" % (name, e))
        check("rejected: " + name, len(e) == 1 and frag in e[0], (st, e))
    after = snap()
    check("rejections changed nothing", after == before, "" if after == before else (before, after))

    # 7) plate handle -> rejected
    pc = add(G.PlateByPolygonComponent())
    from Rhino.Geometry import Polyline, PolylineCurve
    from Grasshopper.Kernel.Types import GH_Curve
    setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 6000, 0), Point3d(400, 6000, 0), Point3d(400, 6300, 0), Point3d(0, 6300, 0), Point3d(0, 6000, 0)])))], [GH_Number(10)])
    _, ph, _ = solve(pc)
    setp(cc, S(ph[0]), [PN((200, 6100, 0), (-1, 0, 0))]); st, _, e = solve(cc)
    check("rejected: plate handle", len(e) == 1 and "only supported on straight beams" in e[0], e)

    # 8) delete component removes its cuts
    setp(cc, S(b4), [PN((200, 4000, 0), (-1, 0, 0))]); solve(cc)
    d.RemoveObject(cc, False); time.sleep(1)
    vol = [x["volume"] for x in rpc("model.list", componentId=bc.InstanceGuid.ToString("N")) if x["handle"] == b4]
    check("component deleted -> cut removed, beam volume back to full 3600", cuts() == [] and vol and abs(vol[0] - FULL * 3600 / 3000) < 10, vol)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

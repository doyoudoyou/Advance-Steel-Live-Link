#! python 3
# Phase 3.8b: extra modify checks.
# PHASE "A":
#   - tilted plate (30 deg about X) and vertical plate (normal +X): SetPolygonContour on their own plane works,
#     a contour shifted 5 mm along the normal is refused, delete restores
#   - plate with PlateHoles (2x2 at x 300): shrinking the contour past the holes is refused, keeping them is accepted
#   - save state: plate contour + thickness held (PlateMod), bolted beam end held (BeamMod, bolt follows); save DWG
# PHASE "B" (new AS session on the saved DWG):
#   - records survived; component.delete restores plate contour / thickness and beam end with its bolt
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
PHASE = "A"
OUT = ASLL_TMP + "/gh_modx_%s_result.txt" % PHASE
STATE = ASLL_TMP + "/modx_state.json"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Integer, GH_Plane, GH_Curve, GH_Point
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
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
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    def polyp(pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in list(pts) + [pts[0]]])))
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def rdp(*hs): return {x["handle"]: x for x in rpc("platemod.read", handles=list(hs))}
    def rdb(*hs): return {x["handle"]: x for x in rpc("beammod.read", handles=list(hs))}
    def kill(c): d.RemoveObject(c, False); c.RemovedFromDocument(d)
    near = lambda a, b: abs(a - b) < 1e-2
    # plane frames: rect (w x h) in a plane given by origin, u, v
    def rect(o, u, v, w, h, off=0.0):
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        P = lambda a, b: tuple(o[i] + a * u[i] + b * v[i] + off * n[i] for i in range(3))
        return [P(0, 0), P(w, 0), P(w, h), P(0, h)]
    c30, s30 = math.cos(math.radians(30)), math.sin(math.radians(30))
    TILT = ((0, 0, 0), (1, 0, 0), (0, c30, s30))        # plate tilted 30 deg about X
    VERT = ((2000, 0, 0), (0, 1, 0), (0, 0, 1))         # vertical plate, normal +X
    if PHASE == "A":
        pc = add(G.PlateByPolygonComponent())
        setp(pc, [polyp(rect(*TILT, w=400, h=400)), polyp(rect(*VERT, w=400, h=400)), polyp(rect((0, 3000, 0), (1, 0, 0), (0, 1, 0), 400, 400)),
                  polyp(rect((0, 5000, 0), (1, 0, 0), (0, 1, 0), 400, 400))], N(20)); (ph, _), _ = solve(pc)
        PT, PV, PH, PS = ph
        hl = add(G.PlateHolesRectComponent()); setp(hl, S(PH), [GH_Plane(Plane(Point3d(300, 3200, 0), Vector3d.XAxis, Vector3d.YAxis))], I(2), I(2), N(60), N(60), N(18)); _, eh = solve(hl)
        bake(hl); bake(pc)
        r0 = rdp(PT, PV, PH, PS)
        check("setup: tilted, vertical, holed (4 holes), spare plate; no errors", not eh and r0[PH]["holes"] == 4 and all(near(r0[h]["volume"], 3200000) for h in (PT, PV, PS)), (eh, r0[PH]["holes"]))
        c = add(G.PlateSetPolygonContourComponent())
        setp(c, S(PT, PV), [polyp(rect(*TILT, w=600, h=400)), polyp(rect(*VERT, w=400, h=700))]); (_, st), err = solve(c); r = rdp(PT, PV)
        check("tilted + vertical plates: contour on their own plane accepted, volumes 600x400 / 400x700 x 20",
              st == ["created", "created"] and not err and near(r[PT]["volume"], 4800000) and near(r[PV]["volume"], 5600000), (st, err, r[PT]["volume"], r[PV]["volume"]))
        before = json.dumps(rdp(PT, PV), sort_keys=True)
        # refusals through c itself (the plates' contours are held by c)
        setp(c, S(PT, PV), [polyp(rect(*TILT, w=600, h=400, off=5)), polyp(rect(*VERT, w=400, h=700))]); _, err = solve(c)
        check("refuse: tilted contour 5 mm off its plane (model unchanged)", any("off the plate's plane" in x for x in err) and json.dumps(rdp(PT, PV), sort_keys=True) == before, err)
        setp(c, S(PT, PV), [polyp(rect(*TILT, w=600, h=400)), polyp(rect(*VERT, w=400, h=700, off=-5))]); _, err = solve(c)
        check("refuse: vertical contour 5 mm off its plane (model unchanged)", any("off the plate's plane" in x for x in err) and json.dumps(rdp(PT, PV), sort_keys=True) == before, err)
        kill(c); r = rdp(PT, PV)
        check("delete: tilted and vertical plates restored exactly", all(r[h]["contour"] == r0[h]["contour"] and near(r[h]["volume"], 3200000) and r[h]["held"] == {} for h in (PT, PV)), r)
        # holes
        hc = add(G.PlateSetPolygonContourComponent()); before = json.dumps(rdp(PH), sort_keys=True)
        setp(hc, S(PH), [polyp(rect((0, 3000, 0), (1, 0, 0), (0, 1, 0), 250, 400))]); _, err = solve(hc)
        check("refuse: contour shrunk past the PlateHoles at x 270-330", any("hole" in x and "off the new contour" in x for x in err) and json.dumps(rdp(PH), sort_keys=True) == before, err)
        setp(hc, S(PH), [polyp(rect((0, 3000, 0), (1, 0, 0), (0, 1, 0), 350, 400))]); (_, st), err = solve(hc); r = rdp(PH)[PH]
        check("contour 350 wide keeps the holes inside: accepted, 4 holes", st == ["created"] and not err and r["holes"] == 4, (st, err, r["holes"]))
        kill(hc)
        # save state: spare plate contour + thickness, bolted beam end
        sc = add(G.PlateSetPolygonContourComponent()); setp(sc, S(PS), [polyp(rect((0, 5000, 0), (1, 0, 0), (0, 1, 0), 600, 400))]); (_, s1), e1 = solve(sc)
        st_ = add(G.PlateSetThicknessComponent()); setp(st_, S(PS), N(35)); (_, s2), e2 = solve(st_)
        bc = add(G.StraightBeamByPointsComponent()); setp(bc, [GH_Point(Point3d(0, 7000, 0))], [GH_Point(Point3d(3000, 7000, 0))], S(SEC)); (bh, _), _ = solve(bc)
        bo = add(G.RectangularBoltPatternComponent()); setp(bo, [GH_Plane(Plane(Point3d(1500, 7000, 0), Vector3d.XAxis, Vector3d.ZAxis))], I(2), I(2), N(60), N(60), N(20), S(bh[0])); _, eb = solve(bo)
        bake(bo); bake(bc)
        cb0 = rpc("beammod.connectors", handle=bh[0]); b0 = rdb(bh[0])[bh[0]]
        be = add(G.BeamSetSystemLineEndPointComponent()); setp(be, S(bh[0]), [GH_Point(Point3d(3000, 7000, 1500))]); (_, s3), e3 = solve(be)
        cb1 = rpc("beammod.connectors", handle=bh[0])
        check("A: plate contour + thickness and bolted beam end set (bolt moved)", s1 == ["created"] and s2 == ["created"] and s3 == ["created"] and not (e1 or e2 or e3 or eb)
              and cb1["connectors"][0]["points"] != cb0["connectors"][0]["points"], (s1, s2, s3, e1, e2, e3, eb))
        rpc("doc.save")
        json.dump({"plate": PS, "beam": bh[0], "sc": sc.InstanceGuid.ToString("N"), "st": st_.InstanceGuid.ToString("N"), "be": be.InstanceGuid.ToString("N"),
                   "plate0": r0[PS], "plate1": rdp(PS)[PS], "beam0": b0, "bolt0": cb0["connectors"][0]["points"], "bolt1": cb1["connectors"][0]["points"]}, open(STATE, "w"))
        L("INFO saved")
    else:
        s = json.load(open(STATE)); PS = s["plate"]; B = s["beam"]
        r = rdp(PS)[PS]; b = rdb(B)[B]; cb = rpc("beammod.connectors", handle=B)
        check("B: plate contour / thickness and beam end survived; bolt still at the moved position",
              r["contour"] == s["plate1"]["contour"] and r["thickness"] == 35 and b["end"] == [3000, 7000, 1500] and cb["connectors"][0]["points"] == s["bolt1"], (r["thickness"], b["end"]))
        check("B: records held by the same component GUIDs", r["held"] == {"contour": s["sc"], "thickness": s["st"]} and b["held"] == {"end": s["be"]}, (r["held"], b["held"]))
        for k in ("sc", "st"): rpc("component.delete", ComponentId=s[k])
        r = rdp(PS)[PS]
        check("B: delete both plate components -> plate back to 400x400 t20, original volume", r["contour"] == s["plate0"]["contour"] and r["thickness"] == 20 and near(r["volume"], s["plate0"]["volume"]) and r["held"] == {}, r)
        rpc("component.delete", ComponentId=s["be"]); b = rdb(B)[B]; cb = rpc("beammod.connectors", handle=B)
        check("B: delete beam component -> beam end and its bolt back to the original positions, 4 holes",
              b["end"] == s["beam0"]["end"] and near(b["volume"], s["beam0"]["volume"]) and cb["connectors"][0]["points"] == s["bolt0"] and cb["holes"] == 4 and b["held"] == {}, (b["end"], cb["connectors"][0]["points"]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

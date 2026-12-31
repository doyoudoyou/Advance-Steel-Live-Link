#! python 3
# Component.SelectInAs(): beam / plate / bolt / cope. Headless Rhino against AS2027 (reads back the AS selection count).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_select_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Number, GH_String, GH_Point, GH_Curve, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Plane, Vector3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    bm = add(G.StraightBeamByPointsComponent())
    check("beam select before any solve: nothing to select", bm.SelectInAs() == 0)
    setp(bm, [P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC))
    st, hd, e = solve(bm); check("2 beams", st == ["created", "created"] and not e, (st, e))
    check("beam component selects 2", bm.SelectInAs() == 2)
    check("message shows count", "selected 2" in bm.Message, bm.Message)
    pc = add(G.PlateByPolygonComponent())
    pl = PolylineCurve(Polyline([Point3d(0, 2000, 0), Point3d(400, 2000, 0), Point3d(400, 2300, 0), Point3d(0, 2300, 0), Point3d(0, 2000, 0)]))
    setp(pc, [GH_Curve(pl)], N(10)); st, ph, e = solve(pc)
    check("plate component selects 1", not e and pc.SelectInAs() == 1)
    bc = add(G.RectangularBoltPatternComponent())
    setp(bc, [GH_Plane(Plane(Point3d(200, 2150, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))], I(2), I(2), N(160), N(100), N(20), S(ph[0]), [])
    st, gh, e = solve(bc)
    check("bolt component selects 1", st == ["created"] and not e and bc.SelectInAs() == 1, (st, e))
    cp = add(G.BeamCopeComponent())
    setp(cp, S(hd[0]), S("start"), S("upper"), N(100), N(30)); st, _, e = solve(cp)
    check("cope component selects the beam it cuts (1)", st == ["created"] and not e and cp.SelectInAs() == 1, (st, e))
    # a stale handle: delete beam 2 behind the component's back, then select
    cli.CallJson("component.delete", json.dumps({"ComponentId": bm.InstanceGuid.ToString("N")}), 40000)
    n = bm.SelectInAs()
    check("deleted objects: 0 selected, warning shown", n == 0 and "not selectable" in bm.Message, (n, bm.Message))
    check("warning message raised", len(list(bm.RuntimeMessages(GH_RuntimeMessageLevel.Warning))) >= 1)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

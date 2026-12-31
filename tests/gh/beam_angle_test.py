#! python 3
# Phase 4.10b: angle input on every beam component (straight by line / by direction, bent, bent by arc, poly, Beam.ByCurve).
# Each beam lies in a horizontal plane, so the section's z extent shows the rotation: 0 deg -> +-125.7 (UB254 half height),
# 90 deg -> +-73.05 (half flange), 45 deg -> about +-140.5.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_angle_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:400])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Number, GH_Line, GH_Arc, GH_Curve, GH_Vector
    from Rhino.Geometry import Point3d, Line, Arc, Polyline, PolylineCurve, Vector3d, LineCurve, ArcCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, *vals):
        c.Params.Input[i].ClearData(); c.Params.Input[i].PersistentData.Clear()
        for v in vals: c.Params.Input[i].PersistentData.Append(v)
        c.Params.Input[i].ExpireSolution(False)
    def arc(y): return Arc(Point3d(0, y, 0), Point3d(1500, y + 500, 0), Point3d(3000, y, 0))
    comps = {}
    c = add(G.StraightBeamByLineComponent()); setp(c, 0, GH_Line(Line(Point3d(0, 0, 0), Point3d(3000, 0, 0)))); setp(c, 2, GH_String(SEC)); comps["StraightBeam.ByLine"] = (c, 4)
    c = add(G.StraightBeamByStartPointDirectionLengthComponent()); setp(c, 0, GH_Point(Point3d(0, 2000, 0))); setp(c, 1, GH_Vector(Vector3d(1, 0, 0))); setp(c, 3, GH_Number(3000)); setp(c, 4, GH_String(SEC)); comps["StraightBeam.ByStartPointDirectionLength"] = (c, 7)
    c = add(G.BentBeamComponent()); setp(c, 0, GH_Point(Point3d(0, 4000, 0))); setp(c, 1, GH_Point(Point3d(1500, 4500, 0))); setp(c, 2, GH_Point(Point3d(3000, 4000, 0))); setp(c, 3, GH_String(SEC)); comps["BentBeam.ByStartPointEndPoint"] = (c, 6)
    c = add(G.BentBeamByArcComponent()); setp(c, 0, GH_Arc(arc(6000))); setp(c, 1, GH_String(SEC)); comps["BentBeam.ByArc"] = (c, 4)
    pl = Polyline([Point3d(0, 8000, 0), Point3d(1500, 8000, 0), Point3d(1500, 9500, 0)])
    c = add(G.PolyBeamComponent()); setp(c, 0, GH_Curve(PolylineCurve(pl))); setp(c, 1, GH_String(SEC)); comps["PolyBeam.ByPolyCurve"] = (c, 5)
    c = add(G.BeamByCurveComponent())
    setp(c, 0, GH_Curve(LineCurve(Point3d(0, 11000, 0), Point3d(3000, 11000, 0))), GH_Curve(ArcCurve(arc(13000))), GH_Curve(PolylineCurve(Polyline([Point3d(0, 15000, 0), Point3d(1500, 15000, 0), Point3d(1500, 16500, 0)]))))
    setp(c, 1, GH_String(SEC)); comps["Beam.ByCurve (line, arc, polyline)"] = (c, 7)

    for name, (c, ai) in comps.items():
        n_own = c.Params.Input.Count - 2   # 2026-11-25: bakeColor, bake follow the own inputs
        check("%s: angle input after the original inputs (then only optional layer / mirror, bakeColor, bake)" % name, c.Params.Input[ai].Name == "angle" and all(x.Name in ("layer", "mirror") and x.Optional for x in list(c.Params.Input)[ai + 1:n_own]) and c.Params.Input[ai].Optional and [p.Name for p in c.Params.Input][-2:] == ["bakeColor", "bake"], [p.Name for p in c.Params.Input])

    def rows(c): return rpc("model.list", componentId=c.InstanceGuid.ToString("N"))
    def solve():
        d.NewSolution(True)
        return {n: ([str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], rows(c)) for n, (c, ai) in comps.items()}
    def zext(r): return (r["bmax"][2] - r["bmin"][2]) / 2
    base = solve()
    handles0 = {n: sorted(r["handle"] for r in v[1]) for n, v in base.items()}
    for n, (e, rs) in base.items():
        check("%s: angle not connected -> section upright (z +-125.7)" % n, not e and rs and all(abs(zext(r) - 125.7) < 0.2 for r in rs), (e, [round(zext(r), 2) for r in rs]))
    # angle 0 given explicitly -> same hash, nothing rebuilt
    for n, (c, ai) in comps.items(): setp(c, ai, GH_Number(0))
    r0 = solve()
    check("angle 0 given: no beam rebuilt (same handles)", all(sorted(r["handle"] for r in r0[n][1]) == handles0[n] for n in comps), {n: sorted(r["handle"] for r in r0[n][1]) for n in comps})
    for deg, want in ((90, 73.05), (45, 140.5), (270, 73.05)):
        for n, (c, ai) in comps.items(): setp(c, ai, GH_Number(deg))
        res = solve()
        for n, (e, rs) in res.items():
            L("INFO %s %s -> %s" % (deg, n, [(r["handle"], round(zext(r), 2), round(r["bmax"][0] - r["bmin"][0], 1)) for r in rs]))
            check("%s: angle %s -> z +-%s" % (n, deg, want), not e and rs and all(abs(zext(r) - want) < 0.6 for r in rs), (e, [round(zext(r), 2) for r in rs]))
    # one value per beam on Beam.ByCurve (3 curves)
    c, ai = comps["Beam.ByCurve (line, arc, polyline)"]
    setp(c, ai, GH_Number(0), GH_Number(90), GH_Number(45)); res = solve()[ "Beam.ByCurve (line, arc, polyline)"]
    zs = [round(zext(r), 2) for r in sorted(res[1], key=lambda r: r["bmin"][1])]
    check("Beam.ByCurve: one angle per curve (0, 90, 45)", not res[0] and len(zs) == 3 and abs(zs[0] - 125.7) < 0.6 and abs(zs[1] - 73.05) < 0.6 and abs(zs[2] - 140.5) < 0.6, (res[0], zs))
    setp(c, ai, GH_Number(0), GH_Number(90)); d.NewSolution(True)
    err = [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    check("Beam.ByCurve: 2 angles for 3 curves refused", any("angle" in m for m in err), err)
    # Beam.RefAxis picker angle output wired to a bent beam
    pk = add(G.RefAxisPickerComponent())
    c, ai = comps["BentBeam.ByStartPointEndPoint"]
    c.Params.Input[ai].PersistentData.Clear(); c.Params.Input[ai].AddSource(pk.Params.Output[2])
    pk.SelectAngle(90); r = solve()["BentBeam.ByStartPointEndPoint"]
    check("Beam.RefAxis angle 90 -> bent beam turned", not r[0] and r[1] and abs(zext(r[1][0]) - 73.05) < 0.6, (r[0], [round(zext(x), 2) for x in r[1]]))
    # angle with refAxis on a poly beam: upperSys + 90 -> section turned and offset, still one beam
    c, ai = comps["PolyBeam.ByPolyCurve"]; setp(c, ai, GH_Number(90)); setp(c, 2, GH_String("upperSys")); r = solve()["PolyBeam.ByPolyCurve"]
    check("PolyBeam: refAxis upperSys + angle 90 builds, ref read back", not r[0] and len(r[1]) == 1 and r[1][0]["refAxis"] == "kUpperSys" and abs(zext(r[1][0]) - 73.05) < 0.6, (r[0], r[1] and (r[1][0]["refAxis"], r[1][0]["bmin"], r[1][0]["bmax"])))
    for n, (c, ai) in comps.items(): d.RemoveObject(c, False)
    time.sleep(0.5)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

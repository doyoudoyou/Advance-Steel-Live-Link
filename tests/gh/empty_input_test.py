#! python 3
# 2026-11-21: disconnecting / emptying a required input removes the component's AS objects (user: Beam.ByCurve curve removed, beams stayed).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_empty_result.txt"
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
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Curve
    from Grasshopper.Kernel.Types import GH_Curve, GH_String, GH_Point
    from Rhino.Geometry import Point3d, LineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    src = Param_Curve(); src.CreateAttributes(); d.AddObject(src, False)
    for y in (0, 2000): src.PersistentData.Append(GH_Curve(LineCurve(Point3d(0, y, 0), Point3d(3000, y, 0))))
    bc = G.BeamByCurveComponent(); bc.CreateAttributes(); d.AddObject(bc, False)
    bc.Params.Input[0].AddSource(src); bc.Params.Input[1].SetPersistentData(GH_String(SEC))
    sb = G.StraightBeamByPointsComponent(); sb.CreateAttributes(); d.AddObject(sb, False)
    sb.Params.Input[0].SetPersistentData(GH_Point(Point3d(0, 5000, 0))); sb.Params.Input[1].SetPersistentData(GH_Point(Point3d(3000, 5000, 0))); sb.Params.Input[2].SetPersistentData(GH_String(SEC))
    def n(c): return len(rpc("model.list", componentId=c.InstanceGuid.ToString("N")))
    d.NewSolution(True)
    check("Beam.ByCurve 2 beams, StraightBeam 1 beam", n(bc) == 2 and n(sb) == 1, (n(bc), n(sb)))
    bc.Params.Input[0].RemoveAllSources(); bc.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    check("curve wire removed -> Beam.ByCurve beams removed; other component untouched", n(bc) == 0 and n(sb) == 1, (n(bc), n(sb), bc.Message))
    d.NewSolution(True)
    check("solving again while empty: still 0, no error", n(bc) == 0, n(bc))
    bc.Params.Input[0].AddSource(src); bc.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    check("wire back -> 2 beams again", n(bc) == 2, n(bc))
    src.PersistentData.Clear(); src.ExpireSolution(False); d.NewSolution(False)
    check("source curve list emptied (wire kept) -> beams removed", n(bc) == 0, n(bc))
    sb.Params.Input[1].PersistentData.Clear(); sb.Params.Input[1].ExpireSolution(False); d.NewSolution(False)
    check("StraightBeam endPoint emptied -> its beam removed", n(sb) == 0, n(sb))
    sb.Params.Input[1].SetPersistentData(GH_Point(Point3d(3000, 5000, 0))); sb.Params.Input[1].ExpireSolution(False); d.NewSolution(False)
    check("endPoint back -> beam rebuilt", n(sb) == 1, n(sb))
    # Bake on a host component (not locked): the baked beam is a plain AS beam and must survive; the new linked copy
    # (Tekla behaviour, created by the next solve) is what an empty input removes.
    sb.BakeFromMenu(); d.NewSolution(True); h0 = rpc("model.stats")
    sb.Params.Input[1].PersistentData.Clear(); sb.Params.Input[1].ExpireSolution(False); d.NewSolution(False); h1 = rpc("model.stats")
    check("after Bake: empty input removes only the new linked copy (beams -1, tagged -1), the baked beam stays", not sb.Locked and h0["beams"] - h1["beams"] == 1 and h0["tagged"] - h1["tagged"] == 1 and n(sb) == 0, (h0, h1))
    # locked feature component (Bake locks it): empty input must not touch AS
    cut = G.BeamPlaneCutComponent(); cut.CreateAttributes(); d.AddObject(cut, False); cut.Locked = True
    cut.Params.Input[0].PersistentData.Clear(); d.NewSolution(False)
    check("locked component with empty input sends nothing", rpc("model.stats") == h1, rpc("model.stats"))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

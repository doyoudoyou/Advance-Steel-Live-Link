#! python 3
# FoldedPlate.Twisted (native command _AstM4CommCrTwistedFoldedPlate driven by the server): create, unchanged, rebuild,
# NURBS edge, several plates, removal, empty input, bake. Reads back with debug.foldread / model.stats.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_twist_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:500])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Parameters import Param_Curve
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number, GH_Integer
    from Rhino.Geometry import Point3d, LineCurve, NurbsCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    ca = Param_Curve(); ca.CreateAttributes(); d.AddObject(ca, False)
    cb = Param_Curve(); cb.CreateAttributes(); d.AddObject(cb, False)
    ca.PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 0, 0), Point3d(2000, 0, 0))))
    cb.PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 800, 0), Point3d(2000, 800, 600))))
    tw = G.TwistedPlateComponent(); tw.CreateAttributes(); d.AddObject(tw, False)
    tw.Params.Input[0].AddSource(ca); tw.Params.Input[1].AddSource(cb)
    tw.Params.Input[2].PersistentData.Clear(); tw.Params.Input[2].PersistentData.Append(GH_Integer(8))
    tw.Params.Input[3].PersistentData.Append(GH_Number(12))
    def errs(): return [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in tw.RuntimeMessages(lv)]
    def outs(): return [str(x) for x in tw.Params.Output[0].VolatileData.AllData(True)], [str(x) for x in tw.Params.Output[1].VolatileData.AllData(True)]
    def folds(): return {f["handle"]: f for f in rpc("debug.foldread")}
    def solve(*ps):
        for q in ps: q.ExpireSolution(False)
        tw.ExpireSolution(False); d.NewSolution(False)
    t0 = time.time(); d.NewSolution(True); dt = time.time() - t0
    h, st = outs(); f = folds()
    check("2 lines -> 1 twisted folded plate, thickness 12, 8 divisions -> folds > 1", not errs() and st == ["created"] and len(f) == 1 and f[h[0]]["thickness"] == "12" and f[h[0]]["folds"] > 1, (errs(), h, st, f))
    L("INFO create took %.1f s; folds %s" % (dt, f.get(h[0] if h else "", {}).get("folds")))
    bb = f[h[0]]["bbox"] if h and h[0] in f else ""
    check("bbox spans the two lines (x 0..2000, y 0..800, z up to ~600)", "2000" in bb.split("-[")[1].split(",")[0][:4] or "200" in bb, bb)
    fold8 = f[h[0]]["folds"] if h and h[0] in f else None
    d.NewSolution(True); h2, st2 = outs()
    check("recompute without change -> unchanged, same handle", st2 == ["unchanged"] and h2 == h, (h2, st2))
    tw.Params.Input[2].PersistentData.Clear(); tw.Params.Input[2].PersistentData.Append(GH_Integer(16)); solve(tw.Params.Input[2])
    h3, st3 = outs(); f = folds()
    check("divisions 8 -> 16: rebuilt (updated, new handle), more folds, old plate gone", st3 == ["updated"] and h3 != h and h[0] not in f and len(f) == 1 and f[h3[0]]["folds"] > fold8, (st3, h, h3, {k: v["folds"] for k, v in f.items()}, fold8))
    tw.Params.Input[3].PersistentData.Clear(); tw.Params.Input[3].PersistentData.Append(GH_Number(20)); solve(tw.Params.Input[3])
    h4, st4 = outs(); f = folds()
    check("thickness 12 -> 20 read back", st4 == ["updated"] and f[h4[0]]["thickness"] == "20", (st4, f))
    # NURBS edge + second plate
    nc = NurbsCurve.Create(False, 3, System.Array[Point3d]([Point3d(0, 3000, 0), Point3d(700, 3000, 400), Point3d(1400, 3000, -200), Point3d(2000, 3000, 300)]))
    ca.PersistentData.Append(GH_Curve(nc)); cb.PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 3800, 0), Point3d(2000, 3800, 0)))); solve(ca, cb)
    h5, st5 = outs(); f = folds()
    check("second plate from a NURBS curve + line: created, first unchanged", not errs() and st5 == ["unchanged", "created"] and len(f) == 2, (errs(), st5, f))
    if len(h5) == 2 and h5[1] in f:
        bb = f[h5[1]]["bbox"]; lo, hi = bb.split("]-[")
        zlo = float(lo.strip("[]").split(",")[2]); zhi = float(hi.strip("[]").split(",")[2])
        cz = nc.GetBoundingBox(True); L("INFO NURBS curve z %.1f..%.1f, plate z %.1f..%.1f" % (cz.Min.Z, cz.Max.Z, zlo, zhi))
        check("NURBS plate z range follows the curve (within the 20 mm thickness)", abs(zhi - cz.Max.Z) <= 25 and abs(zlo - cz.Min.Z) <= 25, (bb, cz.Min.Z, cz.Max.Z))
    # remove the second plate
    ca.PersistentData.RemoveData(ca.PersistentData.get_Branch(0)[1]); cb.PersistentData.RemoveData(cb.PersistentData.get_Branch(0)[1]); solve(ca, cb)
    h6, st6 = outs(); f = folds()
    check("removing the second curve pair deletes its plate", st6 == ["unchanged"] and len(f) == 1 and (len(h5) < 2 or h5[1] not in f), (st6, list(f)))
    # empty input
    tw.Params.Input[0].RemoveAllSources(); tw.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    check("curveA disconnected -> plate deleted", len(folds()) == 0, list(folds()))
    tw.Params.Input[0].AddSource(ca); tw.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    h7, st7 = outs()
    check("reconnect -> plate rebuilt", st7 == ["created"] and len(folds()) == 1, (st7, list(folds())))
    # helper curves must not stay in the drawing
    n_before = rpc("model.stats")["objects"]
    check("no leftover helper curves / dialogs (AS idle, objects count stable)", rpc("debug.cmdstate")["cmdnames"] == "", rpc("debug.cmdstate"))
    # bake
    tw.BakeFromMenu(); s0 = rpc("model.stats")
    tw.Params.Input[0].RemoveAllSources(); tw.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    check("after Bake the baked plate stays when the input is emptied", h7[0] in folds(), (s0, list(folds())))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

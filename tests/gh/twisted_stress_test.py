#! python 3
# FoldedPlate.Twisted stress: change divisions 60 times back to back (like a fast slider drag); every solve must
# end with exactly one twisted plate and no error. Reproduces the canvas "dialog not found" (1 in 50).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_twstress_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Curve, GH_Integer
    from Rhino.Geometry import Point3d, LineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    f0 = len(rpc("debug.foldread"))  # 1.0: relative, the AS may be shared with earlier tests
    d = GH_Document(); d.Enabled = True
    tw = G.TwistedPlateComponent(); tw.CreateAttributes(); d.AddObject(tw, False)
    tw.Params.Input[0].PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 0, 0), Point3d(2000, 0, 0))))
    tw.Params.Input[1].PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 800, 0), Point3d(2000, 800, 600))))
    bad = []; t0 = time.time(); N = 60
    for k in range(N):
        n = 8 + (k * 7) % 30
        tw.Params.Input[2].PersistentData.Clear(); tw.Params.Input[2].PersistentData.Append(GH_Integer(n))
        tw.Params.Input[2].ExpireSolution(False); d.NewSolution(False)
        e = [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in tw.RuntimeMessages(lv)]
        st = [str(x) for x in tw.Params.Output[1].VolatileData.AllData(True)]
        if e or st not in (["created"], ["updated"]): bad.append((k, n, st, e))
    dt = time.time() - t0
    f = rpc("debug.foldread")
    L("INFO %d solves in %.1f s" % (N, dt))
    check("%d back-to-back rebuilds: no error" % N, not bad, bad)
    check("exactly one twisted plate left, no command running", len(f) - f0 == 1 and rpc("debug.cmdstate")["cmdnames"] == "", (len(f), rpc("debug.cmdstate")))
    # resend path: the server drops the next queued command once; the solve must still succeed (one resend)
    rpc("debug.twistdrop")
    tw.Params.Input[2].PersistentData.Clear(); tw.Params.Input[2].PersistentData.Append(GH_Integer(11)); tw.Params.Input[2].ExpireSolution(False)
    t1 = time.time(); d.NewSolution(False); dt1 = time.time() - t1
    e = [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in tw.RuntimeMessages(lv)]
    st = [str(x) for x in tw.Params.Output[1].VolatileData.AllData(True)]
    check("dropped command is queued again: updated, no error, one plate (%.1f s)" % dt1, not e and st == ["updated"] and len(rpc("debug.foldread")) - f0 == 1, (e, st))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

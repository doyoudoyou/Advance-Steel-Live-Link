#! python 3
# Drawing.RunProcess trigger through a real GH document solution (not ComputeData):
# process from a Panel, run from a Button pressed/released via GH_ButtonObject.ButtonDown + NewSolution.
# Reproduces: "change the process panel, press Run again -> nothing ran" (2026-10-15).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, os
OUT = ASLL_TMP + "/gh_trigger_result.txt"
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
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Special import GH_Panel, GH_ButtonObject, GH_BooleanToggle
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    Grasshopper.Instances.DocumentServer.AddDocument(d)
    def add(o):
        o.CreateAttributes(); d.AddObject(o, False); return o
    def inp(c, n): return [q for q in c.Params.Input if q.Name == n][0]
    def out(c, n): return [q for q in c.Params.Output if q.Name == n][0]
    def fix(c, n, v):
        p = inp(c, n); p.PersistentData.Clear(); p.PersistentData.Append(v)
    def solve():
        d.NewSolution(False)
    SEC = u"Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    bm = add(G.StraightBeamByPointsComponent())
    fix(bm, "startPoint", GH_Point(Point3d(0, 0, 0))); fix(bm, "endPoint", GH_Point(Point3d(5000, 0, 0))); fix(bm, "section", GH_String(SEC))
    panel = add(GH_Panel()); panel.SetUserText("20")
    btn = add(GH_ButtonObject())
    rp = add(G.DrawingRunProcessComponent())
    inp(rp, "process").AddSource(panel); inp(rp, "steelObject").AddSource(out(bm, "handle")); inp(rp, "run").AddSource(btn)
    solve()
    def state():
        dr = [str(x) for x in out(rp, "drawings").VolatileData.AllData(True)]
        lg = [str(x) for x in out(rp, "log").VolatileData.AllData(True)]
        msgs = [str(m) for lv in (GH_RuntimeMessageLevel.Warning, GH_RuntimeMessageLevel.Error) for m in rp.RuntimeMessages(lv)]
        return dr, lg, msgs
    def press():
        btn.ButtonDown = True; btn.ExpireSolution(False); solve()
        s = state()
        btn.ButtonDown = False; btn.ExpireSolution(False); solve()
        return s
    def files(): return sorted(json.loads(str(cli.CallJson("drawing.preflight", "{}", 60000)))["drawings"])
    f0 = files()
    dr, lg, m = press()
    f1 = files()
    check("T1 first press (process 20): one new drawing", len(f1) == len(f0) + 1 and len(dr) == 1, (dr, lg, m))
    dr2, lg2, m2 = state()
    check("T2 after release the panel still shows the last result", dr2 == dr, dr2)
    # change the panel text (what the user did), commit, solve
    panel.SetUserText("3"); panel.ExpireSolution(False); solve()
    f2 = files()
    check("T3 changing the panel alone does not run", f2 == f1, len(f2))
    dr, lg, m = press()
    f3 = files()
    check("T4 press after changing panel to 3: one new drawing by process 3", len(f3) == len(f2) + 1 and any("process 3 " in x for x in lg), (dr, lg, m))
    # trailing newline / spaces as typed in a panel
    panel.SetUserText("20\r\n"); panel.ExpireSolution(False); solve()
    dr, lg, m = press()
    f4 = files()
    check("T5 panel text with trailing newline still runs", len(f4) == len(f3) + 1, (dr, lg, m, [str(x) for x in inp(rp, "process").VolatileData.AllData(True)]))
    # Toggle left on: changing process must not silently swallow; documented behaviour = needs off->on
    tg = add(GH_BooleanToggle()); inp(rp, "run").RemoveAllSources(); inp(rp, "run").AddSource(tg)
    tg.Value = False; tg.ExpireSolution(False); solve()
    tg.Value = True; tg.ExpireSolution(False); solve()
    f5 = files()
    check("T6 toggle off->on runs once", len(f5) == len(f4) + 1, len(f5))
    panel.SetUserText("3"); panel.ExpireSolution(False); solve()
    dr, lg, m = state(); f6 = files()
    check("T7 toggle still on + process changed: no run, warning says to set run false then true", f6 == f5 and any("still true" in x for x in m), m)
    tg.Value = False; tg.ExpireSolution(False); solve()
    tg.Value = True; tg.ExpireSolution(False); solve()
    f7 = files(); dr, lg, m = state()
    check("T8 toggle off->on after the change runs process 3 once, warning gone", len(f7) == len(f6) + 1 and any("process 3 " in x for x in lg) and not any("still true" in x for x in m), (lg, m))
    # short component id must not crash the server log
    r = json.loads(str(cli.CallJson("beams.sync", json.dumps({"componentId": "abc", "items": [{"index": 0, "start": [0, 9000, 0], "end": [3000, 9000, 0], "section": SEC}]}), 60000)))
    check("T9 beams.sync with a 3-character componentId works", r["items"][0]["status"] == "created", r)
    json.loads(str(cli.CallJson("beams.sync", json.dumps({"componentId": "abc", "items": []}), 60000)))
    d.Enabled = False
    for o in list(d.Objects):
        d.RemoveObject(o, False)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

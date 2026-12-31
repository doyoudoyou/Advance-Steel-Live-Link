#! python 3
# Phase 4.12 canvas replay: open Documents\ASLL_connmod.gh (after runner/setup_connmod.sh), drive its sliders / value lists
# the way the user did, read back from AS.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, os, time, traceback
OUT = ASLL_TMP + "/gh_connmodcv_result.txt"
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
    from Grasshopper.Kernel import GH_DocumentIO, GH_RuntimeMessageLevel
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    h = json.load(open(os.path.join(ASLL_TMP, "connmod_handles.json")))
    io = GH_DocumentIO(); io.Open(os.path.join(os.path.expanduser("~"), "Documents", "ASLL_connmod.gh")); d = io.Document; d.Enabled = True
    obj = {o.NickName: o for o in d.Objects}
    def errs():
        return ["%s: %s" % (o.Name, m) for o in d.Objects if hasattr(o, "RuntimeMessages") for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in o.RuntimeMessages(lv)]
    def rd(x): return rpc("connmod.read", handles=[x])[0]
    d.NewSolution(True); check("canvas solves without errors", not errs(), errs())
    def slide(nick, v):
        s = obj[nick]; s.SetSliderValue(System.Decimal(v)); d.NewSolution(False)
    def pick(nick, name):
        v = obj[nick]; i = [k for k in range(v.ListItems.Count) if v.ListItems[k].Name == name][0]; v.SelectItem(i); v.ExpireSolution(False); d.NewSolution(False)
    slide("nx", 4)
    for dx in (100, 95, 90, 85, 80):
        slide("dx", dx); r = rd(h["rect"])
        check("nx 4, drag dx to %d -> layout dx %d, 8 bolts, 8+8 holes, no error" % (dx, dx), not errs() and r["values"]["layout"]["dx"] == str(dx) and r["bolts"] == 8 and [p["holes"] for p in r["parts"]] == [8, 8], (errs(), r["values"]["layout"], r["bolts"], r["parts"]))
    slide("nx", 3); r = rd(h["rect"])
    check("back to nx 3 with dx 80 -> 6 bolts, dx 80", not errs() and r["bolts"] == 6 and r["values"]["layout"]["dx"] == "80", (errs(), r["values"]["layout"], r["bolts"]))
    slide("upper thickness", 10); pick("lower type", "kVWeld"); w = rd(h["weld"])["values"]["weld"]
    L("INFO lower type list value: %s" % [str(x) for x in obj["lower type"].VolatileData.AllData(True)])
    check("weld: upper 10, lower kVWeld", not errs() and w["thicknessUpper"] == "10" and w["typeLower"] == "kVWeld", (errs(), w))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

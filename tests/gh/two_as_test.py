#! python 3
# 1.0 / INSTALL "two AS at once": the discovery file names the AS that started its server last. When that AS is closed
# while another AS with the server is still open, the GH client falls back to the other one (pipe AsLiveLink-<pid>).
# Run with two AS open, the second one already closed by the runner (discovery file stale).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_twoas_result.txt"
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
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    disc = json.load(open(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_pipe.json")))
    want = int(open(ASLL_TMP + "/asll_run/two/alive.txt").read().strip())
    L("INFO discovery file names pid %s (closed); AS still open: %s" % (disc["pid"], want))
    st = json.loads(str(cli.CallJson("status", "{}", 20000)))
    check("status reaches the AS that is still open", st["pid"] == want and st["ready"], st)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# 0.1.0-test.3: plugin and server report the same version; the server's status and hello carry it; every component has an icon.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_version_result.txt"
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
    import Grasshopper
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    pv = G.LiveLinkInfo.PluginVersion
    check("plugin version is 1.8.8", pv == "1.8.8", pv)
    st = json.loads(str(cli.CallJson("status", "{}", 10000)))
    check("status carries the server version", st.get("version") == pv, st)
    he = json.loads(str(cli.CallJson("hello", "{}", 10000)))
    check("hello carries the server version", he.get("Version", he.get("version")) == pv, he)
    check("no version mismatch reported", cli.VersionMismatch is None, cli.VersionMismatch)
    info = [a for a in Grasshopper.Instances.ComponentServer.Libraries if a.Name == "AS Live Link"]
    check("GH library info shows the version", info and info[0].Version == pv, [(a.Name, a.Version) for a in info])
    proxies = [p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Category == "AS Live Link"]
    blank = []
    for p in proxies:
        o = p.CreateInstance(); ic = o.Icon_24x24
        if ic is None or ic.Width != 24: blank.append(p.Desc.Name)
    check("all %d components have a 24 px icon" % len(proxies), len(proxies) == 121 and not blank, blank)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

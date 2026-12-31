#! python 3
# Every-component smoke test . Runs the same in Rhino 8 and 9:
# for EVERY "AS Live Link" proxy: create, 24 px icon, add to a document, solve with no inputs (AS running), no exception /
# no "Solution exception" message, inputs/outputs non-null, then save the whole canvas, reopen it, and check every
# component comes back with the same inputs/outputs. Writes one INFO line per component (name, in, out, messages) so the
# Rhino 8 and Rhino 9 result files can be diffed.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, os
OUT = ASLL_TMP + "/gh_allcomp_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:900])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_DocumentIO, GH_RuntimeMessageLevel
    import AsLiveLink.Gh as G
    L("INFO rhino %s, .NET %s, grasshopper %s" % (Rhino.RhinoApp.Version, System.Environment.Version, Grasshopper.Versioning.Version))
    cli = G.AsClient.Instance
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    L("INFO AS ready: %s" % (cli.CheckReady() is None))
    proxies = sorted([p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Category == "AS Live Link"], key=lambda p: p.Desc.Name)
    check("component count 121", len(proxies) == 121, len(proxies))
    d = GH_Document(); d.Enabled = True
    made, bad, noicon = [], [], []
    for p in proxies:
        try:
            o = p.CreateInstance()
            if o is None: bad.append((p.Desc.Name, "CreateInstance null")); continue
            ic = p.Icon
            if ic is None or ic.Width != 24: noicon.append(p.Desc.Name)
            o.CreateAttributes(); d.AddObject(o, False); made.append(o)
        except Exception as ex:
            bad.append((p.Desc.Name, repr(ex)[:200]))
    check("all components created and added", not bad and len(made) == len(proxies), bad)
    check("all icons 24 px", not noicon, noicon)
    try:
        d.NewSolution(False); solved = True; sx = ""
    except Exception as ex:
        solved = False; sx = repr(ex)
    check("solve the canvas with every component (no inputs) without exception", solved, sx)
    crash, sig = [], {}
    for o in made:
        msgs = []
        if hasattr(o, "RuntimeMessages"):
            for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning):
                msgs += [str(m) for m in o.RuntimeMessages(lv)]
        if any("exception" in m.lower() or "object reference" in m.lower() or "could not load" in m.lower() or "method not found" in m.lower() or "missingmethod" in m.lower() for m in msgs):
            crash.append((o.Name, msgs))
        ins = [(x.Name, x.NickName) for x in o.Params.Input] if hasattr(o, "Params") else []
        outs = [(x.Name, x.NickName) for x in o.Params.Output] if hasattr(o, "Params") else []
        sig[str(o.InstanceGuid)] = (o.Name, ins, outs)
        L("INFO %s | in %s | out %s | msg %s" % (o.Name, [n for _, n in ins], [n for _, n in outs], [m[:70] for m in msgs][:3]))
    check("no component reports an exception / missing method / load error", not crash, crash)
    # menus (right-click) build without exception
    mx = []
    for o in made:
        try:
            m = System.Windows.Forms.ToolStripDropDownMenu()
            o.AppendMenuItems(m)
        except Exception as ex:
            mx.append((o.Name, repr(ex)[:150]))
    check("right-click menu builds for every component", not mx, mx)
    path = os.path.join(ASLL_TMP, "asll_allcomp.gh")
    ok = GH_DocumentIO(d).SaveQuiet(path)
    check("canvas with all components saves", ok, path)
    io = GH_DocumentIO(); rd = io.Open(path); d2 = io.Document
    back = {}
    if d2 is not None:
        for o in d2.Objects:   # value-list pickers (Section.List, ...) have no Params: compare name only
            back[str(o.InstanceGuid)] = (o.Name, [(x.Name, x.NickName) for x in o.Params.Input] if hasattr(o, "Params") else [], [(x.Name, x.NickName) for x in o.Params.Output] if hasattr(o, "Params") else [])
    diff = [(v[0]) for k, v in sig.items() if back.get(k) != v]
    check("reopened: all %d components back with the same inputs / outputs" % len(sig), d2 is not None and not diff and len(back) == len(sig), (rd, len(back), diff[:20]))
    if d2 is not None:
        d2.Enabled = True
        try: d2.NewSolution(False); s2 = ""
        except Exception as ex: s2 = repr(ex)
        check("reopened canvas solves without exception", s2 == "", s2)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

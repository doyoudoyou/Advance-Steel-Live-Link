#! python 3
# Drawing Link D3: Drawing.ProcessList + Drawing.RunProcess (rising-edge run, save + number + process, new DWG list).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, os
OUT = ASLL_TMP + "/gh_d3_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Plane, GH_Boolean
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setn(c, name, *vals):
        p = [q for q in c.Params.Input if q.Name == name][0]
        p.PersistentData.Clear()
        for v in vals: p.SetPersistentData(v)
        p.ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        outs = {p.Name: [str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output}
        return outs, [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
    SEC = u"Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"

    pl = add(G.DrawingProcessListComponent())
    o, e, w = solve(pl)
    check("L1 process list has 'Parts A3 - Single' = 20 and 'Cameras - Selected - A3' = 76", "Parts A3 - Single" in o["description"] and "20" in o["number"] and "76" in o["number"], (len(o["description"]), e))
    lf = rpc("drawingprocesses.list")["file"] or ""
    tbdir = os.path.dirname(lf)
    want = "astprocessesdata_user.xml" if os.path.exists(os.path.join(tbdir, "astprocessesdata_User.xml")) else "astprocessesdata.xml"
    check("L2 process list reads the palette file AS uses (_User.xml when present)", os.path.basename(lf).lower() == want, lf)
    setn(pl, "filter", GH_String("HH"))
    o, e, w = solve(pl)
    L("INFO  HH processes: %s" % list(zip(o["description"], o["number"]))[:12])

    bm = add(G.StraightBeamByPointsComponent())
    setn(bm, "startPoint", GH_Point(Point3d(0, 0, 0))); setn(bm, "endPoint", GH_Point(Point3d(5000, 0, 0))); setn(bm, "section", GH_String(SEC))
    o, e, w = solve(bm); hb = o["handle"][0]
    cam = add(G.CameraByCSComponent())
    setn(cam, "coordinateSystem", GH_Plane(Plane(Point3d(2500, -1500, 0), Vector3d.XAxis, Vector3d.ZAxis))); setn(cam, "drawingStyle", GH_String("3 37"))
    o, e, w = solve(cam); hc = o["handle"][0]

    rp = add(G.DrawingRunProcessComponent())
    setn(rp, "process", GH_String("Parts A3 - Single")); setn(rp, "steelObject", GH_String(hb)); setn(rp, "run", GH_Boolean(False))
    o, e, w = solve(rp)
    check("X1 run=false: nothing runs", o["drawings"] == [] and not e, o)
    setn(rp, "run", GH_Boolean(True))
    o, e, w = solve(rp)
    check("X2 run false->true: one part drawing, file exists", not e and len(o["drawings"]) == 1 and os.path.exists(o["drawings"][0]), (o, e, w))
    first = list(o["drawings"])
    rec_path = o["runRecord"][0] if o.get("runRecord") else None
    rec = json.load(open(rec_path, encoding="utf8")) if rec_path and os.path.exists(rec_path) else None
    import hashlib
    ok = bool(rec) and rec["schema"] == "asll.drawing_run.v1" and len(rec["drawings"]) == 1 and rec["drawings"][0]["path"] == first[0] \
        and rec["drawings"][0]["sha256"] == hashlib.sha256(open(first[0], "rb").read()).hexdigest() and rec["process"]["key"] == 20 \
        and rec["manifest_fragment"]["sources"]["detail_source_dwgs"] == first and rec["objects"] == [hb]
    check("X2b run record next to the model: sha256 / process / objects match", ok, (rec_path, rec and rec["drawings"]))
    L("INFO  RECORD " + str(rec_path))
    o, e, w = solve(rp)
    check("X3 re-solve with run still true: no new run, same output", o["drawings"] == first, o)
    pf = rpc("drawing.preflight", handles=[hb])
    check("X4 beam is numbered after the run", pf["parts"] and pf["parts"][0]["singlePartNumbered"] and pf["parts"][0]["mainPartNumbered"], pf["parts"])
    try:
        nr = rpc("debug.dwg.number", run=False)
        check("X5 numbering parameters restored (detectMP back to default False)", "detectMP=False" in json.dumps(nr), None)
    except Exception as ex:
        L("SKIP  X5 numbering parameters restored: needs the Debug server (" + str(ex)[:80] + ")")
    # assembly by number
    setn(rp, "process", GH_String("3")); setn(rp, "run", GH_Boolean(False)); solve(rp)
    setn(rp, "run", GH_Boolean(True))
    o, e, w = solve(rp)
    check("X6 process by number 3 (Assemblies A3 - Single): one drawing", not e and len(o["drawings"]) == 1, (o, e, w))
    # camera
    setn(rp, "process", GH_String("Cameras - Selected - A3")); setn(rp, "steelObject", GH_String(hc)); setn(rp, "run", GH_Boolean(False)); solve(rp)
    setn(rp, "run", GH_Boolean(True))
    o, e, w = solve(rp)
    check("X7 camera process: one drawing", not e and len(o["drawings"]) == 1, (o, e, w))
    # validation
    before = rpc("drawing.preflight")["drawings"]
    setn(rp, "process", GH_String("no such process")); setn(rp, "run", GH_Boolean(False)); solve(rp); setn(rp, "run", GH_Boolean(True))
    o, e, w = solve(rp)
    check("V1 unknown process refused", bool(e) and "unknown process" in " ".join(e), e)
    setn(rp, "process", GH_String("20")); setn(rp, "steelObject", GH_String("FFFFFF")); setn(rp, "run", GH_Boolean(False)); solve(rp); setn(rp, "run", GH_Boolean(True))
    o, e, w = solve(rp)
    check("V2 missing handle refused, nothing run", bool(e) and "not in the model" in " ".join(e) and rpc("drawing.preflight")["drawings"] == before, e)
    setn(rp, "process", GH_String("99999")); setn(rp, "steelObject", GH_String(hb)); setn(rp, "run", GH_Boolean(False)); solve(rp); setn(rp, "run", GH_Boolean(True))
    o, e, w = solve(rp)
    check("V3 number not in palette refused", bool(e) and "not in the Drawing Processes palette" in " ".join(e), e)
    # delete component: drawings stay
    n0 = len(rpc("drawing.preflight")["drawings"])
    d.RemoveObject(rp, False); time.sleep(1)
    check("K1 deleting Drawing.RunProcess keeps the drawings", len(rpc("drawing.preflight")["drawings"]) == n0 and n0 >= 3, n0)
    for c in (cam, bm, pl): d.RemoveObject(c, False)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

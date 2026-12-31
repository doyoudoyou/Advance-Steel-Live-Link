#! python 3
# Drawing Link D2: Model Role through properties (create component + Property.SetObjectProperty) and Drawing.Preflight.
# Runs on the Release server: saving, numbering and the process run go through the public drawing.preflight / drawing.run.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, os
OUT = ASLL_TMP + "/gh_d2_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Plane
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
        return outs, [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Remark)]
    SEC = u"Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"

    # A: created beam with Role=Column via properties
    ba = add(G.StraightBeamByPointsComponent())
    setn(ba, "startPoint", GH_Point(Point3d(0, 0, 0))); setn(ba, "endPoint", GH_Point(Point3d(0, 0, 3000))); setn(ba, "section", GH_String(SEC))
    setn(ba, "properties", GH_String("Role=Column"))
    o, e, r = solve(ba); ha = o["handle"][0] if o.get("handle") else None
    pr = rpc("props.read", handles=[ha])
    check("R1 created beam Role=Column read back", not e and pr[0]["values"]["Role"] == "Column", (o, e, pr[:1]))
    # B: plain beam (no role) as an "existing" object, role set by Property.SetObjectProperty
    bb = add(G.StraightBeamByPointsComponent())
    setn(bb, "startPoint", GH_Point(Point3d(0, 3000, 3000))); setn(bb, "endPoint", GH_Point(Point3d(5000, 3000, 3000))); setn(bb, "section", GH_String(SEC))
    o, e, r = solve(bb); hb = o["handle"][0]
    bb.BakeToAs()   # unlink so it behaves like an existing object
    role0 = rpc("props.read", handles=[hb])[0]["values"]["Role"]
    sp = add(G.PropertySetObjectPropertyComponent())
    setn(sp, "steelObject", GH_String(hb)); setn(sp, "properties", GH_String("Role=Beam"))
    o, e, r = solve(sp)
    check("R2a unknown role 'Beam' (AS stores '-') refused before writing (not in the ModelRole list), role unchanged", bool(e) and "not in the Advance Steel role list" in " ".join(e) and rpc("props.read", handles=[hb])[0]["values"]["Role"] == role0, (role0, o, e))
    setn(sp, "properties", GH_String("Role=Girder"))
    o, e, r = solve(sp)
    check("R2 SetObjectProperty Role=Girder", not e and rpc("props.read", handles=[hb])[0]["values"]["Role"] == "Girder", (role0, o, e))
    # get props component exposes role (last output)
    gp = add(G.PropertyGetObjectPropertiesComponent())
    setn(gp, "steelObject", GH_String(ha), GH_String(hb))
    o, e, r = solve(gp)
    check("R3 GetObjectProperties role output", o.get("role") == ["Column", "Girder"], o.get("role"))
    check("R4 GetObjectProperties first output unchanged (material)", list(o.keys())[0] == "material", list(o.keys()))

    # preflight before numbering
    pf = add(G.DrawingPreflightComponent())
    cam = add(G.CameraByCSComponent())
    setn(cam, "coordinateSystem", GH_Plane(Plane(Point3d(2500, -1500, 1500), Vector3d.XAxis, Vector3d.ZAxis)))
    solve(cam); hc = rpc("cameras.list", componentId=cam.InstanceGuid.ToString("N"))[0]["handle"]
    rpc("drawing.preflight")  # saves the model
    o, e, r = solve(pf)
    L("INFO  preflight before: " + json.dumps(o))
    check("P1 before numbering: not ready, both beams not numbered", o["ready"] == ["False"] and set(o["notNumbered"]) >= {ha, hb}, o)
    check("P2 camera without style listed", hc in o["cameraNoStyle"], o["cameraNoStyle"])
    check("P3 no part lacks a role", o["noRole"] == [], o["noRole"])
    # number single + main parts, add a style to the camera
    setn(cam, "drawingStyle", GH_String("3 37")); solve(cam)
    hc2 = rpc("cameras.list", componentId=cam.InstanceGuid.ToString("N"))[0]["handle"]
    rr = rpc("drawing.run", process="76", handles=[hc2], number=True, mainParts=True, save=True)  # numbers single + main parts, then runs
    o, e, r = solve(pf)
    L("INFO  preflight after: " + json.dumps(o))
    check("P4 after numbering + style: ready, no issues", o["ready"] == ["True"] and o["issues"] == [] and o["notNumbered"] == [] and o["cameraNoStyle"] == [], o)
    # existing drawings listed after the process run
    check("P5 drawings output lists the new drawing", rr["drawings"] and all(os.path.basename(x) in o["drawings"] for x in rr["drawings"]), (rr["drawings"], o["drawings"]))
    # handle filter + missing handle
    setn(pf, "steelObject", GH_String(ha), GH_String("FFFFFF"))
    o, e, r = solve(pf)
    check("P6 filtered: missing handle reported", any("FFFFFF" in x for x in o["issues"]), o["issues"])
    # cleanup: delete SetObjectProperty -> role restored
    d.RemoveObject(sp, False); time.sleep(1)
    check("C1 deleting SetObjectProperty restores the original role", rpc("props.read", handles=[hb])[0]["values"]["Role"] == role0, (role0, rpc("props.read", handles=[hb])))
    for c in (pf, gp, cam, bb, ba): d.RemoveObject(c, False)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

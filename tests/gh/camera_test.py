#! python 3
# Drawing Link D1: Camera.ByCS / Camera.ByBoundingBox / Camera.GetCameraProperties / DrawingStyle.List.
# Uses the public drawing.run (Release server) to check that a camera with a style produces exactly one
# drawing through "Cameras - Selected - A3" (process 76), and that one without a style produces none.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_camera_result.txt"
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
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Plane, GH_Box
    from Rhino.Geometry import Point3d, Vector3d, Plane, Box, BoundingBox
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
    def cams(comp=None):
        return rpc("cameras.list", componentId=comp.InstanceGuid.ToString("N")) if comp else rpc("cameras.list")
    def close(a, b, t=1e-6): return abs(a - b) < t

    # --- DrawingStyle.List
    dl = add(G.DrawingStyleListComponent())
    setn(dl, "filter", GH_String("Elevation"))
    o, e, r = solve(dl)
    check("S1 style list has 'Elevation - All,  Assembly lab.' = 3 37", "3 37" in o["numbers"] and any("Assembly lab" in x for x in o["description"]), (o["numbers"][:8], e))

    # --- Camera.ByCS: elevation looking +Y, fixed size, style by description, scale, type, description, clipping
    cs = add(G.CameraByCSComponent())
    pl = Plane(Point3d(2000, -1000, 0), Vector3d.XAxis, Vector3d.ZAxis)   # normal = X x Z = -Y -> camera looks +Y
    setn(cs, "coordinateSystem", GH_Plane(pl))
    setn(cs, "xCameraSize", GH_Number(5000)); setn(cs, "yCameraSize", GH_Number(3000))
    setn(cs, "drawingStyle", GH_String("Elevation - All,  Assembly lab.")); setn(cs, "scale", GH_Number(50))
    setn(cs, "description", GH_String("ASLL elevation A")); setn(cs, "clipUpper", GH_Number(10)); setn(cs, "clipLower", GH_Number(2000))
    o, e, r = solve(cs)
    c = cams(cs)
    check("C1 ByCS created one camera", not e and len(c) == 1 and o["status"] == ["created"], (o, e))
    if c:
        c0 = c[0]
        check("C2 style 3 37 + scale 50 read back", c0["styleLocation"] == 3 and c0["style"] == 37 and close(c0["scale"], 50), c0)
        check("C3 fixed 5000 x 3000", c0["extents"] == "kFixed" and close(c0["sizeX"], 5000) and close(c0["sizeY"], 3000), c0)
        check("C4 clipping both 10 / 2000", c0["clipping"] == "kBoth" and close(c0["clipUpper"], 10) and close(c0["clipLower"], 2000), c0)
        check("C5 origin, X axis, Z = -Y", all(close(a, b, 1e-6) for a, b in zip(c0["origin"], [2000, -1000, 0])) and close(c0["xAxis"][0], 1) and close(c0["zAxis"][1], -1, 1e-9), c0)
        check("C6 description", c0["description"] == "ASLL elevation A", c0["description"])
    h1 = o["handle"][0] if o.get("handle") else None
    o2, e2, r2 = solve(cs)
    check("C7 re-solve unchanged, same handle", o2["status"] == ["unchanged"] and o2["handle"][0] == h1, o2)
    setn(cs, "scale", GH_Number(20))
    o3, e3, r3 = solve(cs); c = cams(cs)
    check("C8 change scale -> updated, scale 20", o3["status"] == ["updated"] and len(c) == 1 and close(c[0]["scale"], 20), (o3, c[:1]))
    setn(cs, "scale", GH_Number(50)); solve(cs)

    # --- validation: fail closed, model unchanged
    before = cams()
    setn(cs, "drawingStyle", GH_String("no such style xyz"))
    o, e, r = solve(cs)
    check("V1 unknown style refused", bool(e) and "unknown drawing style" in " ".join(e), e)
    check("V2 refused -> cameras unchanged", [x["handle"] for x in cams()] == [x["handle"] for x in before], None)
    setn(cs, "drawingStyle", GH_String("3 37"))
    setn(cs, "xCameraSize", GH_Number(5000)); setn(cs, "yCameraSize")
    o, e, r = solve(cs)
    check("V3 only one fixed size refused", bool(e) and "SizeX and SizeY" in " ".join(e), e)
    setn(cs, "yCameraSize", GH_Number(3000))
    o, e, r = solve(cs)
    check("V4 numbers '3 37' accepted (same values -> unchanged)", not e and o["status"] == ["unchanged"], (o, e))

    # --- Camera.ByBoundingBox: plan over a box, no style -> remark
    bb = add(G.CameraByBoundingBoxComponent())
    setn(bb, "box", GH_Box(Box(BoundingBox(Point3d(0, 25000, -500), Point3d(6000, 35000, 3500)))))
    setn(bb, "view", GH_String("Top"))
    o, e, r = solve(bb); c = cams(bb)
    check("B1 box Top: one camera, origin at box top centre", not e and len(c) == 1 and all(close(a, b) for a, b in zip(c[0]["origin"], [3000, 30000, 3500])), (o, e, c[:1]))
    if c:
        check("B2 box size 6000 x 10000, clip lower 4000", close(c[0]["sizeX"], 6000) and close(c[0]["sizeY"], 10000) and close(c[0]["clipLower"], 4000), c[0])
        check("B3 no style -> not detailed + remark", c[0]["detailed"] is False and any("drawingStyle" in x for x in r), (c[0]["detailed"], r))
    setn(bb, "view", GH_String("Front"))
    o, e, r = solve(bb); c = cams(bb)
    check("B4 box Front: origin at min Y face, size 6000 x 4000, Z = -Y", c and all(close(a, b) for a, b in zip(c[0]["origin"], [3000, 25000, 1500])) and close(c[0]["sizeX"], 6000) and close(c[0]["sizeY"], 4000) and close(c[0]["zAxis"][1], -1, 1e-9), c[:1])
    setn(bb, "view", GH_String("Sideways"))
    o, e, r = solve(bb)
    check("B5 bad view refused", bool(e), e)
    setn(bb, "view", GH_String("Top"))
    solve(bb)

    # --- Camera.GetCameraProperties
    gp = add(G.CameraPropertiesComponent())
    o, e, r = solve(gp)
    check("G1 all cameras listed (2)", len(o["handle"]) == 2 and o["linked"] == ["True", "True"], o)
    setn(gp, "steelObject", GH_String(cams(cs)[0]["handle"]))
    o, e, r = solve(gp)
    check("G2 one handle: sizes 5000 / 3000, clipping 10 / 2000, style '3 37 ...'", o["X_Length"] == ["5000"] and o["Y_Length"] == ["3000"] and o["Nearside_Clipping"] == ["10"] and o["Farside_Clipping"] == ["2000"] and o["drawingStyle"][0].startswith("3 37"), o)

    # --- drawings: process 76 Cameras - Selected - A3, with a beam inside the camera view
    bm = add(G.StraightBeamByPointsComponent())
    setn(bm, "startPoint", GH_Point(Point3d(500, 30000, 0))); setn(bm, "endPoint", GH_Point(Point3d(5500, 30000, 0)))
    setn(bm, "section", GH_String(u"Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"))
    o, e, r = solve(bm)
    check("D0 beam for the views", not e and o["status"] == ["created"], (o, e))
    hcs = cams(cs)[0]["handle"]; hbb = cams(bb)[0]["handle"]
    def runon(h):  # public drawing.run: save + number + process 76
        return rpc("drawing.run", process="76", handles=[h], number=True, mainParts=False, save=True)
    r1 = runon(hcs); n1 = r1["drawings"]
    check("D1 styled camera, 'Cameras - Selected - A3' -> exactly one drawing", len(n1) == 1, r1)
    r2 = runon(hbb); n2 = r2["drawings"]
    check("D2 camera without style -> no drawing", len(n2) == 0, r2)
    r3 = runon(hcs); n3 = r3["drawings"]
    L("INFO  D3 same camera again -> new files: %s" % n3)

    # --- Bake keeps the camera untagged; delete removes linked cameras
    hb = cams(bb)[0]["handle"]
    n = bb.BakeToAs()
    allc = cams()
    check("K1 bake: box camera stays, no longer linked", n >= 1 and any(x["handle"] == hb and x["linkedTo"] is None for x in allc), (n, allc))
    for comp in (cs, bb, bm, gp, dl): d.RemoveObject(comp, False)
    time.sleep(1)
    allc = cams()
    check("K2 delete: linked camera gone, baked one stays", [x["handle"] for x in allc] == [hb], allc)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

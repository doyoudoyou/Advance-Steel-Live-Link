#! python 3
# RectangularAnchorPattern.AtCentrePoint: base plates 400x300x20.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_anchor_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    XY = [GH_Plane(Plane.WorldXY)]
    def rect(x0, y0, w, h, z=0):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, z), Point3d(x0 + w, y0, z), Point3d(x0 + w, y0 + h, z), Point3d(x0, y0 + h, z), Point3d(x0, y0, z)])))
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [rect(0, 1000 * k, 400, 300) for k in range(4)] + [rect(0, 3000, 400, 300, 20)], N(20, 20, 20, 20, 20))
    st, ph, e = solve(pc); check("plates created (plate 4 stacked on plate 3)", st == ["created"] * 5 and not e, (st, e))
    def holes(): return {x["handle"]: x.get("holes") for x in rpc("model.list")}
    def al(c): return rpc("anchors.list", componentId=c.InstanceGuid.ToString("N"))
    def snap(): return (holes(), sorted((x["handle"], x["count"]) for x in rpc("anchors.list")))
    # --- 1) 2x2 centred, Dynamo probe values
    a1 = add(G.RectangularAnchorPatternComponent())
    setp(a1, [P(200, 150, 20)], XY, I(2), I(2), N(200), N(150), S(ph[0]), I(2)); st, _, e = solve(a1)
    l = al(a1)
    check("2x2 anchors: created", st == ["created"] and not e and len(l) == 1, (st, e))
    mids = sorted((round(m[0]), round(m[1])) for m in l[0]["midpoints"]) if l else []
    check("positions centred on the point: (100/300, 75/225)", mids == [(100, 75), (100, 225), (300, 75), (300, 225)], mids)
    check("plate gained 4 holes; connected to the plate; in shop", holes()[ph[0]] == 4 and l[0]["connected"] == [ph[0].upper()] and l[0]["location"] == "kInShop", (holes()[ph[0]], l[0]["connected"], l[0]["location"]))
    L("INFO defaults: dia=%s len=%s std=%s grade=%s part=%s" % (l[0]["diameter"], l[0]["screwLength"], l[0]["standard"], l[0]["grade"], l[0]["partName"]))
    st, _, _ = solve(a1); check("re-solve: unchanged", st == ["unchanged"], st)
    # --- 2) 3x1 rotated 90 deg (X along world Y), single row -> Dy ignored
    a2 = add(G.RectangularAnchorPatternComponent())
    rot = [GH_Plane(Plane(Point3d(0, 0, 0), Vector3d(0, 1, 0), Vector3d(-1, 0, 0)))]
    setp(a2, [P(200, 1150, 20)], rot, I(3), I(1), N(100), N(0), S(ph[1]), I(0)); st, _, e = solve(a2)
    l = al(a2); mids = sorted((round(m[0]), round(m[1])) for m in l[0]["midpoints"]) if l else []
    check("3x1 along world Y, on site: positions (200, 1050/1150/1250), 3 holes", st == ["created"] and not e and mids == [(200, 1050), (200, 1150), (200, 1250)] and holes()[ph[1]] == 3 and l[0]["location"] == "kOnSite", (st, e, mids, holes()[ph[1]]))
    # --- 3) two stacked plates: 4 holes in each
    a3 = add(G.RectangularAnchorPatternComponent())
    setp(a3, [P(200, 3150, 40)], XY, I(2), I(2), N(200), N(150), S(ph[3], ph[4]), I(2)); st, _, e = solve(a3)
    check("through 2 stacked plates: 4 holes in each, connected to both", st == ["created"] and not e and holes()[ph[3]] == 4 and holes()[ph[4]] == 4 and set(al(a3)[0]["connected"]) == {ph[3].upper(), ph[4].upper()}, (st, e, holes()[ph[3]], holes()[ph[4]]))
    # --- 4) update spacing
    setp(a1, [P(200, 150, 20)], XY, I(2), I(2), N(300), N(200), S(ph[0]), I(2)); st, _, e = solve(a1)
    mids = sorted((round(m[0]), round(m[1])) for m in al(a1)[0]["midpoints"])
    check("spacing 300x200: updated, positions (50/350, 50/250), plate still 4 holes", st == ["updated"] and not e and mids == [(50, 50), (50, 250), (350, 50), (350, 250)] and holes()[ph[0]] == 4, (st, e, mids, holes()[ph[0]]))
    # --- 5) rejections
    r = add(G.RectangularAnchorPatternComponent())
    bad = [
        ("anchors partly off the plate", ([P(380, 2150, 20)], XY, I(2), I(2), N(200), N(150), S(ph[2]), I(2)), "do not fall on"),
        ("unknown handle", ([P(200, 2150, 20)], XY, I(2), I(2), N(200), N(150), S("FFFFF"), I(2)), "no object"),
        ("connection type 5", ([P(200, 2150, 20)], XY, I(2), I(2), N(200), N(150), S(ph[2]), I(5)), "boltConnectionType"),
        ("zero spacing with 2 anchors", ([P(200, 2150, 20)], XY, I(2), I(1), N(0), N(0), S(ph[2]), I(2)), "spacingX must be > 0"),
        ("0 anchors", ([P(200, 2150, 20)], XY, I(0), I(2), N(200), N(150), S(ph[2]), I(2)), ">= 1"),
        ("duplicate parts", ([P(200, 2150, 20)], XY, I(2), I(2), N(200), N(150), S(ph[2], ph[2]), I(2)), "duplicate"),
    ]
    for name, args, msg in bad:
        before = snap(); setp(r, *args); st, _, e = solve(r); after = snap()
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))
    # empty objectsToConnect: like every component, an empty required input stops the solve before any sync
    before = snap(); setp(r, [P(200, 2150, 20)], XY, I(2), I(2), N(200), N(150), [], I(2)); r.ExpireSolution(False); r.CollectData(); r.ComputeData()
    check("empty objectsToConnect: no sync, model unchanged", snap() == before and len(al(r)) == 0, len(al(r)))
    # --- 6) remove component: anchors and their holes go
    d.RemoveObject(a2, False); a2.RemovedFromDocument(d)
    check("component removed: anchors deleted, plate holes back to 0", len(al(a2)) == 0 and holes()[ph[1]] == 0, holes()[ph[1]])
    # --- 7) bake: not locked, new linked copy (anchors are objects)
    n = a1.BakeFromMenu()
    L("INFO after bake: locked=%s list=%s holes=%s" % (a1.Locked, len(al(a1)), holes()[ph[0]]))
    check("bake: 1 baked, not locked, a new linked pattern exists", n == 1 and not a1.Locked and len(al(a1)) == 1, (n, a1.Locked))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

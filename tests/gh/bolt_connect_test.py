#! python 3
# RectangularBoltPattern connectTo / location, driven through real components (plate + bolt). Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_boltconnect_result.txt"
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
    clr.AddReference("Grasshopper")
    clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll")
    clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number, GH_Integer, GH_Plane, GH_String
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G

    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)

    d = GH_Document(); d.Enabled = True
    pc = G.PlateByPolygonComponent(); pc.CreateAttributes(); d.AddObject(pc, False)
    bc = G.RectangularBoltPatternComponent(); bc.CreateAttributes(); d.AddObject(bc, False)
    bcid = bc.InstanceGuid.ToString("N")
    def rect(x0, y0, w, h, z=0.0):
        return PolylineCurve(Polyline([Point3d(x0, y0, z), Point3d(x0 + w, y0, z), Point3d(x0 + w, y0 + h, z), Point3d(x0, y0 + h, z), Point3d(x0, y0, z)]))
    def setp(comp, *vals):
        for i, v in enumerate(vals):
            comp.Params.Input[i].PersistentData.Clear()
            for x in v: comp.Params.Input[i].SetPersistentData(x)
            comp.Params.Input[i].ExpireSolution(False)
    def solve(comp):
        comp.ExpireSolution(False); comp.CollectData(); comp.ComputeData()
        st = [str(x) for x in comp.Params.Output[1].VolatileData.AllData(True)]
        hd = [str(x) for x in comp.Params.Output[0].VolatileData.AllData(True)]
        errs = [m for m in comp.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        return st, hd, errs
    S = lambda *a: [GH_String(x) for x in a]
    I = lambda *a: [GH_Integer(x) for x in a]
    N = lambda *a: [GH_Number(x) for x in a]
    PL = lambda x, y: [GH_Plane(Plane(Point3d(x, y, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))]
    def bolts(plane, co=None, loc=None, nx=2, ny=2):
        setp(bc, plane, I(nx), I(ny), N(160), N(100), N(20), co or [], S(loc) if loc else [])

    # two stacked plates 400x300x10 at z=0 and z=10 (plate 2 from a second component call is not needed: one component, two curves)
    setp(pc, [GH_Curve(rect(0, 0, 400, 300, 0)), GH_Curve(rect(0, 0, 400, 300, 10))], N(10))
    st, hd, errs = solve(pc)
    check("two plates created", st == ["created", "created"] and not errs, (st, errs))
    h1, h2 = hd

    def holes(h):
        # model.list returns holes for tagged objects of the plate component
        return {x["handle"]: x["holes"] for x in rpc("model.list", componentId=pc.InstanceGuid.ToString("N"))}
    check("plates start with 0 holes", set(holes(h1).values()) == {0}, holes(h1))

    # 1 connect to one plate
    bolts(PL(200, 150), [GH_String(h1)], "inShop")
    st, hd, errs = solve(bc)
    check("connect to plate 1 -> created", st == ["created"] and not errs, (st, errs))
    hs = holes(h1)
    check("plate 1 has 4 holes, plate 2 has 0", hs[h1] == 4 and hs[h2] == 0, hs)
    st2, _, _ = solve(bc)
    check("re-solve unchanged", st2 == ["unchanged"], st2)

    # 2 change connection to both plates -> updated, both have 4 holes (old bolt deleted first)
    bolts(PL(200, 150), [GH_String(h1), GH_String(h2)], "inShop")
    st, hd, errs = solve(bc)
    hs = holes(h1)
    check("connect to both plates -> updated, 4 holes each", st == ["updated"] and not errs and hs[h1] == 4 and hs[h2] == 4, (st, errs, hs))

    # 3 change location only -> updated
    bolts(PL(200, 150), [GH_String(h1), GH_String(h2)], "siteDrill")
    st, _, errs = solve(bc)
    check("location change -> updated", st == ["updated"] and not errs, (st, errs))

    # 4 bolts outside the plate -> rejected, nothing changed
    before = rpc("model.stats"); hs_before = holes(h1)
    bolts(PL(900, 150), [GH_String(h1)], "inShop")
    st, _, errs = solve(bc)
    check("bolts outside plate rejected", len(errs) == 1 and "do not fall on" in errs[0], errs)
    check("rejection rolled back (stats + holes unchanged)", rpc("model.stats") == before and holes(h1) == hs_before, (rpc("model.stats"), before))

    # 4b half of the grid off the plate (centre x=370: columns at 290 and 450, plate 0..400) -> rejected, nothing changed
    before = rpc("model.stats"); hs_before = holes(h1)
    bolts(PL(370, 150), [GH_String(h1)], "inShop")
    st, _, errs = solve(bc)
    L("INFO half off the plate -> %s %s holes=%s" % (st, errs, holes(h1)))
    check("bolts half off the plate rejected", len(errs) == 1 and "do not fall on" in errs[0], (st, errs))
    check("half-off rejection rolled back", rpc("model.stats") == before and holes(h1) == hs_before, (rpc("model.stats"), before, holes(h1), hs_before))

    # 5 unknown handle / bad location / duplicate handle / wrong object type
    bolts(PL(200, 150), [GH_String("FFFF")], "inShop"); _, _, e = solve(bc)
    check("unknown handle rejected", len(e) == 1 and "no object with handle" in e[0], e)
    bolts(PL(200, 150), [GH_String(h1)], "nowhere"); _, _, e = solve(bc)
    check("bad location rejected", len(e) == 1 and "Location" in e[0], e)
    bolts(PL(200, 150), [GH_String(h1), GH_String(h1)], "inShop"); _, _, e = solve(bc)
    check("duplicate handle rejected", len(e) == 1 and "duplicate" in e[0], e)
    bolts(PL(200, 150), [GH_String("")], "inShop"); _, _, e = solve(bc)
    check("empty handle rejected", len(e) == 1 and "empty" in e[0], e)
    own = [x["handle"] for x in rpc("model.list", componentId=bcid)][0]
    bolts(PL(200, 150), [GH_String(own)], "inShop"); _, _, e = solve(bc)
    check("connecting to a bolt pattern rejected", len(e) == 1 and "only beams and plates" in e[0], e)

    # 6 unconnected pattern still works (no regression), and an unset location is not a validation error
    bolts(PL(200, 150)); st, _, errs = solve(bc)
    check("without connectTo/location still works", st[0] in ("updated", "unchanged") and not errs, (st, errs))
    # 7 connect with location left unset -> default inShop, no error
    bolts(PL(200, 150), [GH_String(h1)]); st, _, errs = solve(bc)
    check("connectTo with unset location uses default", st == ["updated"] and not errs and holes(h1)[h1] == 4, (st, errs, holes(h1)))

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0]))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

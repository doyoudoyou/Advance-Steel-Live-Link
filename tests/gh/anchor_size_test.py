#! python 3
# Phase 3.13: optional anchor size / standard / grade on the anchor components.
# Probe debug.conndef: values set before WriteToDb drive the anchor; a diameter / standard / grade outside the AS anchor
# table is accepted silently by AS (empty part name, length 40) -> the sync must reject it and leave the model unchanged.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_anchorsize_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Point, GH_Plane, GH_Integer, GH_Curve, GH_Circle, GH_Vector
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve, Circle
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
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
        return outs, [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def sq(x0, y0, w):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + w, 0), Point3d(x0, y0 + w, 0), Point3d(x0, y0, 0)])))
    pc = add(G.PlateByPolygonComponent())
    pc.Params.Input[0].PersistentData.Clear()
    for i in range(6): pc.Params.Input[0].SetPersistentData(sq(i * 1000, 0, 600))
    pc.Params.Input[1].PersistentData.Clear(); pc.Params.Input[1].SetPersistentData(GH_Number(25))
    po, e = solve(pc); plates = po[[k for k in po if k != "status"][0]] if "steelObject" not in po else po["steelObject"]
    plates = [x for x in plates if len(x) < 8]
    check("6 plates", len(plates) == 6, (plates, e))
    def anchors(comp): return rpc("anchors.list", componentId=comp.InstanceGuid.ToString("N"))
    def stats(): return rpc("model.stats")
    # --- rectangular at centre point
    ra = add(G.RectangularAnchorPatternComponent())
    setn(ra, "connectionPoint", GH_Point(Point3d(300, 300, 0))); setn(ra, "spacingX", GH_Number(200)); setn(ra, "spacingY", GH_Number(200))
    setn(ra, "objectsToConnect", GH_String(plates[0]))
    def ra_case(name, expect_ok, d=None, l=None, std=None, gr=None, want=None):
        setn(ra, "anchorDiameter", *([GH_Number(d)] if d is not None else []))
        setn(ra, "anchorLength", *([GH_Number(l)] if l is not None else []))
        setn(ra, "anchorStandard", *([GH_String(std)] if std is not None else []))
        setn(ra, "anchorGrade", *([GH_String(gr)] if gr is not None else []))
        s0 = stats(); a0 = anchors(ra)
        o, e = solve(ra); s1 = stats(); a1 = anchors(ra)
        if expect_ok:
            x = a1[0] if a1 else {}
            got = (x.get("diameter"), x.get("screwLength"), x.get("standard"), x.get("grade"), x.get("partName"))
            ok = not e and len(a1) == 1 and bool(got[4]) and (want is None or all(w is None or w == g for w, g in zip(want, got)))
            check(name, ok, (o.get("status"), got, e))
        else:
            msg = " ".join(str(m) for m in e)
            same = s0 == s1 and [y.get("handle") for y in a0] == [y.get("handle") for y in a1]
            check(name, bool(e) and same, (msg[:200], "model unchanged" if same else ("CHANGED", s0, s1)))
    ra_case("R1 default: M20 x 300 HOLDING DOWN BOLTS 4.6", True, want=(20, 300, "HOLDING DOWN BOLTS", "4.6", "M20 x 300 HD BOLT"))
    ra_case("R2 diameter 24 only: AS picks the length (375 on this t25 plate; 400 in the t20 probe), part name valid", True, d=24, want=(24, None, None, None, None))
    ra_case("R3 diameter 24 + length 500", True, d=24, l=500, want=(24, 500, None, None, "M24 x 500 HD BOLT"))
    ra_case("R4 grade 8.8", True, gr="8.8", want=(20, 300, None, "8.8", "M20 x 300 HD BOLT"))
    ra_case("R5 diameter 17 (not in the table) refused", False, d=17)
    ra_case("R6 unknown standard refused", False, std="NO SUCH STANDARD")
    ra_case("R7 unknown grade 99.9 refused", False, gr="99.9")
    ra_case("R8 negative diameter refused (validation)", False, d=-5)
    ra_case("R9 back to diameter 30: part M30 x 450", True, d=30, want=(30, 450, None, None, "M30 x 450 HD BOLT"))
    holes = [x for x in rpc("objects.byhandle", handles=[plates[0]])["objects"]] if True else []
    check("R10 plate still has exactly 4 holes", holes and holes[0].get("holes") == 4, holes[:1])
    # --- circular at centre point
    ca = add(G.CircularAnchorPatternAtCentrePointComponent())
    setn(ca, "point", GH_Point(Point3d(1300, 300, 0))); setn(ca, "radius", GH_Number(150)); setn(ca, "objectsToConnect", GH_String(plates[1]))
    setn(ca, "noOfAnchors", GH_Integer(6)); setn(ca, "anchorDiameter", GH_Number(30))
    o, e = solve(ca); a = anchors(ca)
    check("C1 circular, diameter 30", not e and a and a[0].get("diameter") == 30 and a[0].get("partName") == "M30 x 450 HD BOLT", (o.get("status"), a[:1], e))
    setn(ca, "radius", GH_Number(20)); setn(ca, "noOfAnchors", GH_Integer(6))
    o, e = solve(ca)
    check("C2 6 x M30 on radius 20 overlap -> refused", bool(e) and "overlap" in " ".join(str(m) for m in e), e)
    # --- circular by circle
    cc = add(G.CircularAnchorPatternByCircleComponent())
    setn(cc, "circle", GH_Circle(Circle(Plane(Point3d(2300, 300, 0), Vector3d.ZAxis), 180))); setn(cc, "referenceVector", GH_Vector(Vector3d.XAxis))
    setn(cc, "objectsToConnect", GH_String(plates[2])); setn(cc, "anchorDiameter", GH_Number(24)); setn(cc, "anchorLength", GH_Number(600))
    o, e = solve(cc); a = anchors(cc)
    check("C3 by circle, M24 x 600", not e and a and a[0].get("screwLength") == 600 and a[0].get("partName") == "M24 x 600 HD BOLT", (a[:1], e))
    # --- rectangular by rectangle
    rr = add(G.RectangularAnchorPatternByRectangleComponent())
    setn(rr, "rectangle", sq(3150, 150, 300)); setn(rr, "objectsToConnect", GH_String(plates[3])); setn(rr, "anchorGrade", GH_String("8.8"))
    o, e = solve(rr); a = anchors(rr)
    check("B1 by rectangle, grade 8.8", not e and a and a[0].get("grade") == "8.8", (a[:1], e))
    # --- default with no size inputs on an old-style call still works (all empty)
    for c in (rr, cc, ca, ra, pc): d.RemoveObject(c, False)
    time.sleep(1)
    s = stats()
    check("cleanup: everything removed", s["beams"] == 0 and s["plates"] == 0 and s["allTagged"] == 0, s)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

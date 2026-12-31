#! python 3
# Open questions (PHASE-2.24): connectors on a plate rotated 45 deg in plan - points inside the plate's bounding box but
# off the plate must be refused; shape cut on a tilted plate; anchor length read-back.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_fp_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Plane, GH_Boolean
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
    def PL(x, y, z): return [GH_Plane(Plane(Point3d(x, y, z), Vector3d.XAxis, Vector3d.YAxis))]
    def holes(): return {x["handle"]: x.get("holes") for x in rpc("model.list")}
    def snap(): return (rpc("model.stats"), holes(), {x["handle"]: round(x.get("volume") or 0, 3) for x in rpc("model.list")}, len(rpc("studs.weldpoints")))
    def poly(pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts] + [Point3d(*pts[0])])))
    # diamond plate: square 400 rotated 45 deg, centred (0, 2000); |x| + |y - 2000| <= 282.8. bbox x -282.8..282.8
    r = 200 * math.sqrt(2)
    dia = poly([(0, 2000 - r, 0), (r, 2000, 0), (0, 2000 + r, 0), (-r, 2000, 0)])
    pc = add(G.PlateByPolygonComponent()); setp(pc, [dia], N(20)); _, ph, _ = solve(pc)
    plate = ph[0]
    # two points: (0, 2100) on the plate, (200, 2100) off the plate (|200| + 100 = 300 > 282.8) but inside its bbox
    cases = [
        ("RectangularAnchorPattern 2x1 dx200 at (100,2100)", G.RectangularAnchorPatternComponent(),
         lambda c: setp(c, [P(100, 2100, 20)], PL(100, 2100, 20), I(2), I(1), N(200), N(100), S(plate), I(2))),
        ("RectangularBoltPattern 2x1 dx200 at (100,2100)", G.RectangularBoltPatternComponent(),
         lambda c: setp(c, PL(100, 2100, 20), I(2), I(1), N(200), N(100), N(20), S(plate))),
        ("RectangularShearStudsPattern 2x1 sx200 at (100,2100)", G.RectangularShearStudsPatternComponent(),
         lambda c: setp(c, [P(100, 2100, 20)], PL(100, 2100, 20), S(plate), N(100), N(19), I(2), I(1), N(200), N(100), I(2))),
        ("CircularBoltPattern 4 x r100 at (100,2100)", G.CircularBoltPatternAtCentrePointComponent(),
         lambda c: setp(c, [P(100, 2100, 20)], PL(100, 2100, 20), N(100), S(plate), I(2), I(4), N(20))),
        ("CircularAnchorPattern 4 x r100 at (100,2100)", G.CircularAnchorPatternAtCentrePointComponent(),
         lambda c: setp(c, [P(100, 2100, 20)], PL(100, 2100, 20), N(100), S(plate), I(2), I(4))),
    ]
    for name, comp, setter in cases:
        c = add(comp); before = snap(); setter(c); st, _, e = solve(c); after = snap()
        L("INFO %s -> %s %s holes %s -> %s" % (name, st, e, before[1].get(plate), after[1].get(plate)))
        check("reject on the 45-deg plate (one point in bbox but off the plate): " + name,
              any("is outside the part" in x for x in e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))
    # positives on the same plate
    ok = add(G.RectangularAnchorPatternComponent()); h0 = holes()[plate]
    setp(ok, [P(0, 2000, 20)], PL(0, 2000, 20), I(2), I(2), N(200), N(200), S(plate), I(2)); st, _, e = solve(ok)
    check("anchors 2x2 x 200 at the centre of the 45-deg plate (corners at |x|+|y| = 200): created, +4 holes", st == ["created"] and not e and holes()[plate] - h0 == 4, (st, e, h0, holes()[plate]))
    al = rpc("anchors.list", componentId=ok.InstanceGuid.ToString("N"))[0]
    L("INFO anchor read-back " + json.dumps({k: al.get(k) for k in ("length", "screwLength", "arrangerLength", "partName", "bodyZ")}))
    check("anchor length read-back: screwLength 300 = part name 'M20 x 300', body z span 300; arrangerLength 200 = Dx",
          al.get("screwLength") == 300 and "x 300" in al.get("partName", "") and al.get("bodyZ") and abs(al["bodyZ"][1] - al["bodyZ"][0] - 300) < 1e-3 and al.get("arrangerLength") == 200, al)
    sok = add(G.RectangularShearStudsPatternComponent())
    setp(sok, [P(0, 2000, 20)], PL(0, 2000, 20), S(plate), N(100), N(19), I(2), I(1), N(200), N(100), I(2)); st, _, e = solve(sok)
    check("studs 2x1 x 200 at the centre of the 45-deg plate: created", st == ["created"] and not e, (st, e))
    # tilted plate (30 deg about X) + PlatePolycut.ByLengthAndWidth
    c30, s30 = math.cos(math.pi / 6), math.sin(math.pi / 6)
    tp = add(G.PlateByPolygonComponent()); setp(tp, [poly([(0, 4000, 0), (400, 4000, 0), (400, 4000 + 300 * c30, 300 * s30), (0, 4000 + 300 * c30, 300 * s30)])], N(20)); _, th, _ = solve(tp)
    v0 = snap()[2][th[0]]
    cut = add(G.PlatePolycutByLengthAndWidthComponent()); setp(cut, S(th[0]), N(100), N(60), N(200), N(150), I(-1)); st, _, e = solve(cut)
    box = rpc("shapecuts.list", componentId=cut.InstanceGuid.ToString("N"))
    L("INFO tilted cut box " + str(box and box[0]["box"]))
    check("PlatePolycut.ByLengthAndWidth on a plate tilted 30 deg: created, removed 120000, centred at plate-local (200,150)",
          st == ["created"] and not e and abs(v0 - snap()[2][th[0]] - 120000) < 20 and box and abs(box[0]["box"][0] - 150) < 1e-3 and abs(box[0]["box"][3] - 250) < 1e-3
          and abs((box[0]["box"][1] + box[0]["box"][4]) / 2 - (4000 + 150 * c30)) < 1e-2 and abs((box[0]["box"][2] + box[0]["box"][5]) / 2 - 150 * s30) < 1e-2, (st, e, box))
    bad = add(G.PlatePolycutByRadiusComponent()); before = snap(); setp(bad, S(th[0]), N(60), N(30), N(150), I(-1)); st, _, e = solve(bad)
    check("PlatePolycut.ByRadius crossing the edge of the tilted plate: refused, model unchanged", any("does not lie fully inside" in x for x in e) and snap() == before, (st, e))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

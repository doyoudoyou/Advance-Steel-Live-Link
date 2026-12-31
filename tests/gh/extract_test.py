#! python 3
# Phase 3.3 Extract: Beam.GetBeamLine, Plate.GetPhysicalLengthAndWidth, Beam.GetPointFromStart on existing (baked) objects,
# and round trip: extracted data rebuilds an identical object through the create components.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_ext_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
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
        outs = [list(p.VolatileData.AllData(False)) for p in c.Params.Output]
        return outs, [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def near(p, q, tol=1e-3): return p.DistanceTo(Point3d(*q)) < tol
    def vals(items): return [None if x is None else x.Value for x in items]
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)

    # existing objects: straight beam on a slope, bent beam, poly beam, L-shaped plate tilted? (horizontal L), all baked
    sb = add(G.StraightBeamByPointsComponent()); setp(sb, [P(0, 0, 0)], [P(3000, 0, 400)], S(SEC)); (sh, _), _, _ = solve(sb)
    bb = add(G.BentBeamComponent()); setp(bb, [P(0, 2000, 0)], [P(1500, 2600, 0)], [P(3000, 2000, 0)], S(SEC)); (bh, _), _, _ = solve(bb)
    pbc = add(G.PolyBeamComponent()); setp(pbc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 4000, 0), Point3d(2000, 4000, 0), Point3d(2000, 5500, 0)])))], S(SEC)); (pbh, _), _, _ = solve(pbc)
    Lpts = [(0, 7000, 0), (600, 7000, 0), (600, 7200, 0), (200, 7200, 0), (200, 7500, 0), (0, 7500, 0)]
    pc = add(G.PlateByPolygonComponent()); setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(*q) for q in Lpts + [Lpts[0]]])))], N(15)); (ph, _), _, _ = solve(pc)
    sh, bh, pbh, ph = [str(x) for x in sh], [str(x) for x in bh], [str(x) for x in pbh], [str(x) for x in ph]
    for c in (sb, bb, pbc, pc): bake(c)
    check("setup: 3 beams + 1 plate, none tagged", rpc("model.stats")["allTagged"] == 0, rpc("model.stats"))

    def vnear(v, t): return abs(v.X - t[0]) < 1e-3 and abs(v.Y - t[1]) < 1e-3 and abs(v.Z - t[2]) < 1e-3
    # ---- Beam.GetBeamLine
    bl = add(G.BeamGetBeamDataComponent())
    setp(bl, S(sh[0], bh[0], pbh[0], ph[0], "FFFFF"))
    (crv, st, en, sec, ln, sl, wt, ty, vec), e, w = solve(bl)
    L("INFO types %s lengths %s syslen %s weights %s" % ([None if x is None else str(x) for x in ty], vals(ln), vals(sl), vals(wt)))
    check("5 inputs -> 5 items, warnings for the plate and the missing handle, beams OK", len(crv) == 5 and crv[3] is None and crv[4] is None and any("not a beam" in x for x in w) and any("not in the model" in x for x in w), w)
    check("straight beam: start / end, section string, length 3026.5", near(st[0].Value, (0, 0, 0)) and near(en[0].Value, (3000, 0, 400)) and str(sec[0]) == SEC and abs(ln[0].Value - math.hypot(3000, 400)) < 1e-3 and str(ty[0]) == "StraightBeam", (st[0], en[0], sec[0], ln[0]))
    a = crv[1].Value
    check("bent beam: arc through the 3 input points", str(ty[1]) == "BentBeam" and a.IsArc() and near(a.PointAtStart, (0, 2000, 0)) and near(a.PointAtEnd, (3000, 2000, 0)) and abs(a.ClosestPoint(Point3d(1500, 2600, 0))[1] is not None) and a.PointAt(a.ClosestPoint(Point3d(1500, 2600, 0))[1]).DistanceTo(Point3d(1500, 2600, 0)) < 1e-3, (str(ty[1]), a.PointAtStart, a.PointAtEnd))
    pl = crv[2].Value
    ok, poly = pl.TryGetPolyline()
    check("poly beam: polyline with the 3 input vertices", str(ty[2]) == "PolyBeam" and ok and poly.Count == 3 and near(poly[0], (0, 4000, 0)) and near(poly[1], (2000, 4000, 0)) and near(poly[2], (2000, 5500, 0)), [str(q) for q in poly] if ok else crv[2])
    check("vector output = endPoint - startPoint for straight (3000,0,400), bent (3000,0,0), poly (2000,1500,0); None for the plate / missing", vnear(vec[0].Value, (3000, 0, 400)) and vnear(vec[1].Value, (3000, 0, 0)) and vnear(vec[2].Value, (2000, 1500, 0)) and vec[3] is None and vec[4] is None and [p.Name for p in bl.Params.Output][-1] == "vector", [None if x is None else str(x.Value) for x in vec])
    check("weights > 0 and straight-beam weight / length = 31 kg/m (UB254x146x31)", wt[0].Value > 0 and abs(wt[0].Value / (ln[0].Value / 1000) - 31.1) < 1.0, wt[0].Value / (ln[0].Value / 1000))

    # ---- Plate.GetPhysicalLengthAndWidth
    pd = add(G.PlateGetDataComponent()); setp(pd, S(ph[0], sh[0]))
    (cont, th, pln, pl_, pw, cf, pwt), e, w = solve(pd)
    ok, cp = cont[0].Value.TryGetPolyline()
    L("INFO plate length %s width %s circ %s weight %s plane %s" % (pl_[0].Value, pw[0].Value, cf[0].Value, pwt[0].Value, pln[0].Value))
    check("plate contour = the 6 input vertices, closed; beam handle warns", ok and cp.IsClosed and cp.Count == 7 and all(near(cp[i], Lpts[i]) for i in range(6)) and cont[1] is None and any("not a plate" in x for x in w), [str(q) for q in cp] if ok else cont)
    check("thickness 15, physical length 600 / width 500, circumference 2200", abs(th[0].Value - 15) < 1e-6 and abs(pl_[0].Value - 600) < 1e-3 and abs(pw[0].Value - 500) < 1e-3 and abs(cf[0].Value - 2200) < 1e-3, (th[0].Value, pl_[0].Value, pw[0].Value, cf[0].Value))
    check("plane origin = first contour vertex (0,7000,0), Z up", near(pln[0].Value.Origin, (0, 7000, 0)) and abs(pln[0].Value.ZAxis.Z - 1) < 1e-9, pln[0].Value)

    # ---- Beam.GetPointFromStart
    gp = add(G.BeamGetPointFromStartComponent()); setp(gp, S(sh[0], sh[0], pbh[0], bh[0]), N(0, -500, 2500, 1e6))
    (pts,), e, w = solve(gp)
    u = (3000 / math.hypot(3000, 400), 400 / math.hypot(3000, 400))
    Lb = math.hypot(3000, 400)
    check("GetPointFromStart: 0 = start, -500 = 500 back from the end, 2500 on the poly beam's 2nd segment, beyond the end -> null + warning",
          near(pts[0].Value, (0, 0, 0)) and near(pts[1].Value, ((Lb - 500) * u[0], 0, (Lb - 500) * u[1])) and near(pts[2].Value, (2000, 4500, 0)) and pts[3] is None and any("outside the system line" in x for x in w), ([str(p) for p in pts], w))

    setp(gp, S(sh[0]), N(0, 1000, 2000)); (pts,), e, w = solve(gp)
    check("one beam + 3 distances -> 3 points along it", len(pts) == 3 and all(near(pts[i].Value, (k * u[0], 0, k * u[1])) for i, k in enumerate((0, 1000, 2000))) and not e, ([str(p) for p in pts], e))
    # ---- round trip: rebuild from extracted data with the create components -> same geometry / volume
    v = {x["handle"]: x["volume"] for x in rpc("objects.bytype", types=[])["objects"]}
    rb = add(G.StraightBeamByPointsComponent()); rb.Params.Input[0].AddSource(bl.Params.Output[1]); rb.Params.Input[1].AddSource(bl.Params.Output[2]); rb.Params.Input[2].AddSource(bl.Params.Output[3])
    flt = add(G.FilterSelectionByTypeComponent())
    # only the straight beam: feed its own data via a single-handle extract
    bl1 = add(G.BeamGetBeamDataComponent()); setp(bl1, S(sh[0])); bl1.CollectData(); bl1.ComputeData()
    rb.Params.Input[0].RemoveAllSources(); rb.Params.Input[1].RemoveAllSources(); rb.Params.Input[2].RemoveAllSources()
    rb.Params.Input[0].AddSource(bl1.Params.Output[1]); rb.Params.Input[1].AddSource(bl1.Params.Output[2]); rb.Params.Input[2].AddSource(bl1.Params.Output[3])
    (rh, rst), e, _ = solve(rb)
    nv = {x["handle"]: x["volume"] for x in rpc("objects.bytype", types=[])["objects"]}
    check("rebuild the straight beam from GetBeamLine (start, end, section): created, same volume", [str(x) for x in rst] == ["created"] and not e and abs(nv[str(rh[0])] - v[sh[0]]) < 1e-3, (rst, e, nv.get(str(rh[0])), v[sh[0]]))
    pd1 = add(G.PlateGetDataComponent()); setp(pd1, S(ph[0])); pd1.CollectData(); pd1.ComputeData()
    rp = add(G.PlateByPolygonComponent()); rp.Params.Input[0].AddSource(pd1.Params.Output[0]); rp.Params.Input[1].AddSource(pd1.Params.Output[1])
    (rph, rpst), e, _ = solve(rp)
    nv = {x["handle"]: x["volume"] for x in rpc("objects.bytype", types=[])["objects"]}
    check("rebuild the plate from contour + thickness: created, same volume", [str(x) for x in rpst] == ["created"] and not e and abs(nv[str(rph[0])] - v[ph[0]]) < 1e-3, (rpst, e, nv.get(str(rph[0])), v[ph[0]]))

    # ---- read only: removing the extract components changes nothing
    before = set(nv)
    for c in (bl, pd, gp, bl1, pd1, flt): d.RemoveObject(c, False); c.RemovedFromDocument(d)
    check("removing extract components: model unchanged", set(x["handle"] for x in rpc("objects.bytype", types=[])["objects"]) == before, "")
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# BeamPolycut.FromPolyCurve on straight UB254x146x31 beams (web 6.0 thick, section 3918.12 mm2), probe 2.15 values.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_beampolycut_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Vector, GH_Point
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Circle, ArcCurve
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
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def poly(pts): return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts + [pts[0]]])))
    def xz(y, pts): return poly([(x, y, z) for x, z in pts])           # curve in a plane y = const (normal +-Y -> through the web)
    def xy(z, pts): return poly([(x, y, z) for x, y in pts])           # curve in a plane z = const (normal Z -> through flanges + web)
    NB = 8
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 1000 * k, 0) for k in range(NB)], [P(3000, 1000 * k, 0) for k in range(NB)], S(SEC))
    st, bh, e = solve(bc); check("%d beams created" % NB, st == ["created"] * NB and not e, (st, e))
    def vols(): return {x["handle"]: round(x.get("volume") or 0, 3) for x in rpc("model.list")}
    v0 = vols()
    def removed(h): return v0[h] - vols()[h]
    def blist(comp=None): return rpc("beampolycuts.list", componentId=comp.InstanceGuid.ToString("N")) if comp else rpc("beampolycuts.list")
    def snap(): return (vols(), sorted((x["beam"], x["handle"]) for x in blist()))
    RECT = [(900, -50), (1100, -50), (1100, 50), (900, 50)]

    # --- 1) rectangle through the web (probe A: 120003.6)
    c1 = add(G.BeamPolycutFromPolyCurveComponent())
    setp(c1, S(bh[0]), [xz(0, RECT)]); st, _, e = solve(c1)
    l = blist(c1)
    check("web rect 200x100: created, removed 120003.6", st == ["created"] and not e and abs(removed(bh[0]) - 120003.6) < 1, (st, e, removed(bh[0])))
    check("list: POLYGONE, normal along Y", l and l[0]["contourType"] == "POLYGONE" and abs(abs(l[0]["normal"][1]) - 1) < 1e-6, l and (l[0]["contourType"], l[0]["normal"]))
    # --- 2) reversed orientation: same
    setp(c1, S(bh[0]), [xz(0, RECT[::-1])]); st, _, e = solve(c1)
    check("reversed polygon: updated, same removed volume", st == ["updated"] and not e and abs(removed(bh[0]) - 120003.6) < 1, (st, e, removed(bh[0])))
    # --- 3) curve 500 mm beside the beam: same (probe F)
    setp(c1, S(bh[0]), [xz(500, RECT)]); st, _, e = solve(c1)
    check("curve 500 mm beside the beam: same removed volume", st == ["updated"] and not e and abs(removed(bh[0]) - 120003.6) < 1, (st, e, removed(bh[0])))
    # --- 4) triangle through the web (probe E: 60002.9)
    c2 = add(G.BeamPolycutFromPolyCurveComponent())
    setp(c2, S(bh[1]), [xz(1000, [(900, -50), (1100, -50), (1000, 50)])]); st, _, e = solve(c2)
    check("web triangle: created, removed 60002.9", st == ["created"] and not e and abs(removed(bh[1]) - 60002.9) < 1, (st, e, removed(bh[1])))
    # --- 5) top-face rectangle crossing the beam end: whole section over 100 mm (probe G: 391815.9)
    c3 = add(G.BeamPolycutFromPolyCurveComponent())
    setp(c3, S(bh[2]), [xy(200, [(2900, 1900), (3100, 1900), (3100, 2100), (2900, 2100)])]); st, _, e = solve(c3)
    check("top-face rect across the end: created, removed 391815.9 (whole section, 100 mm)", st == ["created"] and not e and abs(removed(bh[2]) - 391815.9) < 1, (st, e, removed(bh[2])))
    # --- 6) tilted normal (45 deg about X): bounds only
    c4 = add(G.BeamPolycutFromPolyCurveComponent())
    s2 = math.sqrt(0.5)
    tilt = [(x, 3000 + z * s2, z * s2) for x, z in [(1400, -40), (1600, -40), (1600, 40), (1400, 40)]]
    setp(c4, S(bh[3]), [poly(tilt)]); st, _, e = solve(c4)
    L("INFO tilted 45 deg cut: %s %s removed=%s" % (st, e, removed(bh[3])))
    check("tilted 45 deg cut: created, 0 < removed", st == ["created"] and not e and removed(bh[3]) > 0, (st, e, removed(bh[3])))

    # --- 7) rejections: model unchanged after each
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 9000, 0), Point3d(400, 9000, 0), Point3d(400, 9300, 0), Point3d(0, 9300, 0), Point3d(0, 9000, 0)])))], N(10))
    st, ph, e = solve(pc)
    c5 = add(G.BeamPolycutFromPolyCurveComponent())
    bad = [
        ("misses the beam (above it, normal Y)", (S(bh[4]), [xz(4000, [(900, 300), (1100, 300), (1100, 400), (900, 400)])]), "removed no material"),
        ("self-intersecting", (S(bh[4]), [xz(4000, [(900, -50), (1100, 50), (1100, -50), (900, 50)])]), "intersects itself"),
        ("not planar", (S(bh[4]), [poly([(900, 4000, -50), (1100, 4000, -50), (1100, 4050, 50), (900, 4000, 50)])]), "not planar"),
        ("open polyline", (S(bh[4]), [GH_Curve(PolylineCurve(Polyline([Point3d(900, 4000, -50), Point3d(1100, 4000, -50), Point3d(1100, 4000, 50)])))]), "not closed"),
        ("circle (arc)", (S(bh[4]), [GH_Curve(ArcCurve(Circle(Point3d(1000, 4000, 0), 30)))]), "not a polyline"),
        ("collinear points", (S(bh[4]), [xz(4000, [(900, 0), (1000, 0), (1100, 0)])]), "no area"),
        ("unknown handle", (S("FFFFF"), [xz(4000, RECT)]), "no object"),
        ("handle is a plate", (S(ph[0]), [xz(4000, RECT)]), "only supported on straight beams"),
        ("cut fully inside an existing linked cut (beam 0)", (S(bh[0]), [xz(0, [(950, -20), (1050, -20), (1050, 20), (950, 20)])]), "removed no material"),
    ]
    for name, args, msg in bad:
        before = snap(); setp(c5, *args); st, _, e = solve(c5); after = snap()
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))
    before = snap(); setp(c5, S(bh[4]), [xz(4000, RECT)], [GH_Vector(Vector3d(0, 1, 0))]); st, _, e = solve(c5); after = snap()
    check("reject: lengthVec along the cut normal", len(e) >= 1 and "lengthVec" in " ".join(e) and after == before, (st, e))
    before = snap(); setp(c5, S(bh[4], bh[4]), [xz(4000, RECT), xz(4000, [(900, 300), (1100, 300), (1100, 400), (900, 400)])], []); st, _, e = solve(c5); after = snap()
    check("batch with one bad item: rolled back", len(e) >= 1 and "rolledback" in st and after == before, (st, e))

    # --- 8) unchanged / two cuts / drop one / remove component
    setp(c5, S(bh[4], bh[4]), [xz(4000, RECT), xz(4000, [(1900, -50), (2100, -50), (2100, 50), (1900, 50)])], []); st, h1, e = solve(c5); st2, h2, _ = solve(c5)
    check("two cuts on one beam: created, then unchanged", st == ["created"] * 2 and st2 == ["unchanged"] * 2 and h1 == h2 and abs(removed(bh[4]) - 2 * 120003.6) < 2, (st, st2, removed(bh[4])))
    setp(c5, S(bh[4]), [xz(4000, RECT)], []); st, _, e = solve(c5)
    check("drop the second curve: its cut deleted", st == ["unchanged"] and abs(removed(bh[4]) - 120003.6) < 1, (st, removed(bh[4])))
    d.RemoveObject(c5, False); c5.RemovedFromDocument(d)
    check("component removed: beam volume back", len(blist(c5)) == 0 and abs(removed(bh[4])) < 0.01, removed(bh[4]))

    # --- 9) partial overlap with an existing linked cut: accepted, removes only the new part (documented behaviour)
    c6 = add(G.BeamPolycutFromPolyCurveComponent())
    setp(c6, S(bh[0]), [xz(0, [(1000, -50), (1200, -50), (1200, 50), (1000, 50)])]); st, _, e = solve(c6)
    L("INFO partial overlap with c1 -> %s %s removed total %s (c1 alone 120003.6)" % (st, e, removed(bh[0])))
    check("partial overlap (half inside an existing cut): accepted, removes only the new half", st == ["created"] and not e and abs(removed(bh[0]) - 1.5 * 120003.6) < 5, (st, e, removed(bh[0])))
    d.RemoveObject(c6, False); c6.RemovedFromDocument(d)

    # --- 10) bake + lock; then a new cut inside the baked one is rejected
    n = c2.BakeFromMenu()
    check("bake: 1, locked", n == 1 and c2.Locked, (n, c2.Locked))
    c7 = add(G.BeamPolycutFromPolyCurveComponent())
    before = snap(); setp(c7, S(bh[1]), [xz(1000, [(980, -40), (1020, -40), (1000, 0)])]); st, _, e = solve(c7); after = snap()
    check("cut inside the baked triangle: rejected, unchanged", len(e) >= 1 and "removed no material" in " ".join(e) and after == before, (st, e))

    # --- 11) beam rebuild (new handle), cut follows via the handle
    setp(bc, [P(0, 1000 * k, 0) for k in range(NB)], [P(3000, 1000 * k, 0) for k in range(NB - 1)] + [P(4000, 7000, 0)], S(SEC))
    st, bh2, e = solve(bc)
    check("beam 7 rebuilt (new handle)", st[7] == "updated" and bh2[7] != bh[7], (st[7],))
    c8 = add(G.BeamPolycutFromPolyCurveComponent())
    setp(c8, S(bh2[7]), [xz(7000, [(3900, -50), (4100, -50), (4100, 50), (3900, 50)])]); st, _, e = solve(c8)
    v = vols()[bh2[7]]
    check("cut across the new end (x=4000) of the rebuilt beam: removed = 100x100x6", st == ["created"] and not e and abs(11754360 / 3000 * 4000 - v - 60001.8) < 3, (st, e, 11754360 / 3000 * 4000 - v))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# PlatePolycut.FromPolyCurve: inside / crossing-edge / concave polygon, orientation independence, curve offset along the
# normal, tilted plate, rejections (model unchanged), overlap with an existing cut / baked cut, update, delete, bake+lock,
# plate rebuild.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_polycut_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Vector, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Circle, Plane, ArcCurve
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
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]
    def poly(pts, z=0.0):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x, y, z) for x, y in pts + [pts[0]]])))
    def poly3(pts):
        return GH_Curve(PolylineCurve(Polyline([Point3d(*p) for p in pts + [pts[0]]])))
    def pvol():
        return {x["handle"]: round(x.get("volume") or 0, 3) for x in rpc("model.list")}
    def plist(comp=None):
        return rpc("polycuts.list", componentId=comp.InstanceGuid.ToString("N")) if comp else rpc("polycuts.list")
    def snap():
        return (pvol(), sorted((x["plate"], x["handle"]) for x in plist()))
    T = 10.0
    # probe 2.13: AS removes a few mm3 more than the polygon (3.2 for 3-4 vertices, 8.0 for the 6-vertex L);
    # use the same tolerance as the server: 1e-4 * expected + 5
    TOL = 6.0
    def near(got, exp): return abs(got - exp) <= 1e-4 * exp + 5
    def rect(x0, y0, w, h): return [(x0, y0), (x0 + w, y0), (x0 + w, y0 + h), (x0, y0 + h)]
    pc = add(G.PlateByPolygonComponent())
    # plate 0..3: 400x300 at y = 0, 1000, 2000, 3000; plate 4: L-shape (non-convex)
    LSH = [(0, 4000), (600, 4000), (600, 4150), (150, 4150), (150, 4400), (0, 4400)]
    setp(pc, [poly(rect(0, 1000 * k, 400, 300)) for k in range(4)] + [poly(LSH)], N(T, T, T, T, T))
    st, ph, e = solve(pc); check("5 plates created", st == ["created"] * 5 and not e, (st, e))
    v0 = pvol()
    def removed(h): return v0[h] - pvol()[h]

    # --- 1) triangle inside, counter-clockwise
    c1 = add(G.PlatePolycutFromPolyCurveComponent())
    setp(c1, S(ph[0]), [poly([(150, 100), (250, 100), (200, 200)])]); st, fh, e = solve(c1)
    check("triangle inside: created", st == ["created"] and not e and len(plist(c1)) == 1, (st, e))
    check("triangle removed = 5000*10 = 50000 (+-%g)" % TOL, abs(removed(ph[0]) - 50000) < TOL, removed(ph[0]))
    L("INFO list: %s" % json.dumps(plist(c1))[:400])

    # --- 2) same triangle clockwise -> same result
    setp(c1, S(ph[0]), [poly([(150, 100), (200, 200), (250, 100)])]); st, _, e = solve(c1)
    check("clockwise triangle: updated, same removed volume", st == ["updated"] and not e and abs(removed(ph[0]) - 50000) < TOL, (st, e, removed(ph[0])))

    # --- 3) curve 500 mm above the plate (projected along the normal)
    setp(c1, S(ph[0]), [poly([(150, 100), (250, 100), (200, 200)], 500.0)]); st, _, e = solve(c1)
    check("curve at z=500: projected, same removed volume", st == ["updated"] and not e and abs(removed(ph[0]) - 50000) < TOL, (st, e, removed(ph[0])))

    # --- 4) rectangle crossing the right edge -> notch, clipped area 50x100
    c2 = add(G.PlatePolycutFromPolyCurveComponent())
    setp(c2, S(ph[1]), [poly(rect(350, 1100, 100, 100))]); st, _, e = solve(c2)
    check("rect crossing the edge: created, removed = 50*100*10 = 50000", st == ["created"] and not e and abs(removed(ph[1]) - 50000) < TOL, (st, e, removed(ph[1])))

    # --- 5) concave (L-shaped) cut inside
    c3 = add(G.PlatePolycutFromPolyCurveComponent())
    LCUT = [(100, 2050), (300, 2050), (300, 2100), (150, 2100), (150, 2250), (100, 2250)]
    setp(c3, S(ph[2]), [poly(LCUT)]); st, _, e = solve(c3)
    area = 200 * 50 + 50 * 150
    check("concave L cut inside: created, removed = %d*10" % area, st == ["created"] and not e and near(removed(ph[2]), area * T), (st, e, removed(ph[2])))

    # --- 6) crossing the edge of the non-convex L plate: only bounds-checked
    c4 = add(G.PlatePolycutFromPolyCurveComponent())
    setp(c4, S(ph[4]), [poly(rect(550, 4050, 100, 50))]); st, _, e = solve(c4)
    check("crossing edge of a non-convex plate: created, 0 < removed <= 50*50*10", st == ["created"] and not e and 0 < removed(ph[4]) <= 25000 + TOL, (st, e, removed(ph[4])))
    L("INFO non-convex crossing removed %s (expected 25000)" % removed(ph[4]))

    # --- 7) rejections: model unchanged after each
    c5 = add(G.PlatePolycutFromPolyCurveComponent())
    bad = [
        ("self-intersecting (bow tie)", (S(ph[3]), [poly([(100, 3100), (200, 3200), (200, 3100), (100, 3200)])]), "intersects itself"),
        ("fully outside the plate", (S(ph[3]), [poly(rect(1000, 3000, 50, 50))]), "does not touch"),
        ("encloses the whole plate", (S(ph[3]), [poly(rect(-50, 2950, 500, 400))]), "encloses the whole plate"),
        ("touches the plate edge only", (S(ph[3]), [poly(rect(400, 3100, 50, 50))]), "only touches"),
        ("not parallel to the plate", (S(ph[3]), [poly3([(100, 3100, 0), (200, 3100, 0), (200, 3200, 50)])]), "parallel to the plate"),
        ("open polyline", (S(ph[3]), [GH_Curve(PolylineCurve(Polyline([Point3d(100, 3100, 0), Point3d(200, 3100, 0), Point3d(200, 3200, 0)])))]), "not closed"),
        ("circle (arc) curve", (S(ph[3]), [GH_Curve(ArcCurve(Circle(Point3d(200, 3150, 0), 30)))]), "not a polyline"),
        ("collinear points", (S(ph[3]), [poly([(100, 3100), (200, 3100), (300, 3100)])]), "no area"),
        ("unknown handle", (S("FFFFF"), [poly(rect(100, 3100, 50, 50))]), "no object"),
        # (180..220, 120..160) lies fully inside the triangle -> nothing left to cut; (230..290) is partly over it
        ("fully inside the linked triangle of another component", (S(ph[0]), [poly(rect(180, 120, 40, 40))]), "no material"),
        ("partly over the linked triangle of another component", (S(ph[0]), [poly(rect(230, 120, 60, 40))]), "overlaps"),
    ]
    for name, args, msg in bad:
        before = snap(); setp(c5, *args); st, _, e = solve(c5); after = snap()
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))
    before = snap(); setp(c5, S(ph[3], ph[3]), [poly(rect(100, 3100, 50, 50)), poly(rect(1000, 3000, 50, 50))]); st, _, e = solve(c5); after = snap()
    check("batch with one bad item: rolled back, model unchanged", len(e) >= 1 and after == before and "rolledback" in st, (st, e))

    # --- 8) unchanged / two cuts on one plate / delete
    setp(c5, S(ph[3], ph[3]), [poly(rect(50, 3050, 50, 50)), poly(rect(300, 3200, 50, 50))]); st, h1, e = solve(c5); st2, h2, _ = solve(c5)
    check("two cuts on one plate: created, then unchanged with same handles", st == ["created"] * 2 and st2 == ["unchanged"] * 2 and h1 == h2 and abs(removed(ph[3]) - 50000) < 2 * TOL, (st, st2, removed(ph[3])))
    setp(c5, S(ph[3]), [poly(rect(50, 3050, 50, 50))]); st, _, e = solve(c5)
    check("drop the second curve: second cut deleted, removed back to 25000", st == ["unchanged"] and abs(removed(ph[3]) - 25000) < TOL, (st, removed(ph[3])))
    d.RemoveObject(c5, False); c5.RemovedFromDocument(d)
    check("component removed: its cut deleted, plate volume back", len(plist(c5)) == 0 and abs(removed(ph[3])) < 0.01, removed(ph[3]))

    # --- 9) lengthVec: accepted, shape unchanged; parallel to the normal rejected
    setp(c2, S(ph[1]), [poly(rect(350, 1100, 100, 100))], [GH_Vector(Vector3d(0, 1, 0))]); st, _, e = solve(c2)
    check("lengthVec (0,1,0): updated, same removed volume", st == ["updated"] and not e and abs(removed(ph[1]) - 50000) < TOL, (st, e, removed(ph[1])))
    before = snap(); setp(c2, S(ph[1]), [poly(rect(350, 1100, 100, 100))], [GH_Vector(Vector3d(0, 0, 1))]); st, _, e = solve(c2); after = snap()
    check("lengthVec along the plate normal: rejected, unchanged", len(e) >= 1 and "lengthVec" in " ".join(e) and after == before, (st, e))

    # --- 10) tilted plate (rotated 30 deg about X), cut given on the plate
    pt = add(G.PlateByPolygonComponent())
    a = math.radians(30); cy, sz = math.cos(a), math.sin(a)
    P = lambda x, y: (x, 6000 + y * cy, y * sz)
    setp(pt, [poly3([P(0, 0), P(400, 0), P(400, 300), P(0, 300)])], N(T)); st, tph, e = solve(pt)
    tv0 = pvol()[tph[0]]
    c6 = add(G.PlatePolycutFromPolyCurveComponent())
    setp(c6, S(tph[0]), [poly3([P(150, 100), P(250, 100), P(200, 200)])]); st, _, e = solve(c6)
    check("tilted plate 30 deg: triangle cut created, removed 50000", st == ["created"] and not e and abs(tv0 - pvol()[tph[0]] - 50000) < TOL, (st, e, tv0 - pvol()[tph[0]]))

    # --- 11) bake + lock; a new cut over the baked one is rejected
    n = c3.BakeFromMenu()
    check("bake: 1 baked, locked", n == 1 and c3.Locked, (n, c3.Locked))
    c7 = add(G.PlatePolycutFromPolyCurveComponent())
    before = snap(); setp(c7, S(ph[2]), [poly(rect(110, 2060, 30, 30))]); st, _, e = solve(c7); after = snap()
    check("cut fully inside the baked L cut: rejected (no material), unchanged", len(e) >= 1 and "no material" in " ".join(e) and after == before, (st, e))
    before = snap(); setp(c7, S(ph[2]), [poly(rect(130, 2080, 60, 60))]); st, _, e = solve(c7); after = snap()
    check("cut partly over the baked L cut: rejected (overlaps), unchanged", len(e) >= 1 and "overlaps" in " ".join(e) and after == before, (st, e))

    # --- 12) plate rebuild: cut follows the new handle
    setp(pc, [poly(rect(0, 1000 * k, 400, 300)) for k in range(3)] + [poly(rect(0, 3000, 500, 300))] + [poly(LSH)], N(T, T, T, T, T))
    st, ph2, e = solve(pc)
    check("plate 3 rebuilt (new handle)", st[3] == "updated" and ph2[3] != ph[3], (st,))
    c8 = add(G.PlatePolycutFromPolyCurveComponent())
    setp(c8, S(ph2[3]), [poly(rect(450, 3100, 100, 100))]); st, _, e = solve(c8)
    v = pvol()[ph2[3]]
    check("cut on the rebuilt plate crossing its new edge (x=500): removed 50*100*10", st == ["created"] and not e and abs(500 * 300 * 10 - v - 50000) < TOL, (st, e, 500 * 300 * 10 - v))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

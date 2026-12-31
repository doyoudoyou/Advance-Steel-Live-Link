#! python 3
# PlateHoles.RectHoleByCS against AS2027 (headless Rhino). Plates come from Plate.ByPolygon; holes reference plate handles.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_hole_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Curve, GH_Number, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane, Transform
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
    S = lambda *a: [GH_String(x) for x in a]
    N = lambda *a: [GH_Number(x) for x in a]
    I = lambda *a: [GH_Integer(x) for x in a]
    def rect(x0, y0, w, h, z=0, xf=None):
        pts = [Point3d(x0, y0, z), Point3d(x0 + w, y0, z), Point3d(x0 + w, y0 + h, z), Point3d(x0, y0 + h, z), Point3d(x0, y0, z)]
        if xf is not None:
            for p in pts: p.Transform(xf)
        return GH_Curve(PolylineCurve(Polyline(pts)))
    def PL(o, x=Vector3d(1, 0, 0), y=Vector3d(0, 1, 0)): return GH_Plane(Plane(o, x, y))

    # --- plates: A flat t10 at y0=0, B flat t10 at y0=1000, C t60 at y0=2000, D tilted 30deg about X at y0=3000
    pc = add(G.PlateByPolygonComponent())
    tilt = Transform.Rotation(math.radians(30), Vector3d(1, 0, 0), Point3d(0, 3000, 0))
    setp(pc, [rect(0, 0, 400, 300), rect(0, 1000, 400, 300), rect(0, 2000, 400, 300), rect(0, 3000, 400, 300, 0, tilt)], N(10, 10, 60, 10))
    st, ph, e = solve(pc)
    check("plates created", st == ["created"] * 4 and not e, (st, e))
    A, B, C, D = ph

    hc = add(G.PlateHolesRectComponent()); hid = hc.InstanceGuid.ToString("N")
    def holes(): return rpc("holes.list", componentId=hid)
    def plate_vol(handle):
        return [x for x in rpc("model.list", componentId=pc.InstanceGuid.ToString("N")) if x["handle"] == handle]

    # 1) single hole d30 at plate centre, CS given at z=0 (bottom face) -> must still go through (origin projected to the top face)
    setp(hc, S(A), [PL(Point3d(200, 150, 0))], I(1), I(1), N(0), N(0), N(30))
    st, hh, e = solve(hc); r = holes()
    check("1x1 d30: created", st == ["created"] and not e, (st, e))
    if r:
        x = r[0]; through = math.pi * 15 * 15 * 10
        removed = 400 * 300 * 10 - x["plateBodyVolume"]
        check("1x1: plate holes 1, diameter 30, thickness 10", x["plateHoles"] == 1 and abs(x["diameter"] - 30) < 1e-6 and abs(x["thickness"] - 10) < 1e-6, x)
        check("1x1: hole wall spans the 10 mm thickness", x["depths"] == [10.0] or all(abs(v - 10) < 1e-3 for v in x["depths"]), (x["depths"], removed))
        o = x["origins"]
        check("1x1: hole origin at (200,150) in plan", len(o) == 1 and abs(o[0][0] - 200) < 1e-3 and abs(o[0][1] - 150) < 1e-3, o)
        L("INFO 1x1 origin z = %s" % (o[0][2] if o else None))
    st, hh2, _ = solve(hc); check("re-solve unchanged, same handle", st == ["unchanged"] and hh2 == hh, (st, hh, hh2))

    # 2) 3x2 pattern d22, spacing 100 x 80
    setp(hc, S(A), [PL(Point3d(200, 150, 10))], I(3), I(2), N(100), N(80), N(22))
    st, _, e = solve(hc); r = holes()
    check("3x2 d22: updated", st == ["updated"] and not e, (st, e))
    if r:
        x = r[0]; o = sorted((round(p[0], 3), round(p[1], 3)) for p in x["origins"])
        exp_centered = sorted((200 + i * 100 - 100, 150 + j * 80 - 40) for i in range(3) for j in range(2))
        exp_corner = sorted((200 + i * 100, 150 + j * 80) for i in range(3) for j in range(2))
        L("INFO 3x2 origins %s" % o)
        check("3x2: plate holes 6 (old single hole gone)", x["plateHoles"] == 6, x["plateHoles"])
        check("3x2: hole positions form the 100x80 grid centred on the CS origin", o == exp_centered, {"got": o, "centred": exp_centered, "corner": exp_corner})
        removed = 400 * 300 * 10 - x["plateBodyVolume"]; through = 6 * math.pi * 11 * 11 * 10
        check("3x2: all 6 hole walls span 10 mm", len(x["depths"]) == 6 and all(abs(v - 10) < 1e-3 for v in x["depths"]), (x["depths"], removed, through))

    # 3) X axis rotated 90deg -> grid turns
    setp(hc, S(A), [PL(Point3d(200, 150, 10), Vector3d(0, 1, 0), Vector3d(-1, 0, 0))], I(3), I(2), N(100), N(80), N(22))
    st, _, e = solve(hc); r = holes()
    if r:
        o = sorted((round(p[0], 3), round(p[1], 3)) for p in r[0]["origins"])
        exp = sorted((200 - (j * 80 - 40), 150 + (i * 100 - 100)) for i in range(3) for j in range(2))
        check("X axis along +Y: grid rotated 90deg", st == ["updated"] and not e and o == exp, {"got": o, "exp": exp, "st": st, "e": e})

    # 4) two plates, per-plate values; 5) t60 and tilted plate reported
    setp(hc, S(A, B), [PL(Point3d(200, 150, 0)), PL(Point3d(200, 1150, 0))], I(1, 2), I(1, 2), N(0, 100), N(0, 100), N(30, 18))
    st, _, e = solve(hc); r = holes()
    check("two plates, per-plate values", not e and len(r) == 2 and sorted(x["plateHoles"] for x in r) == [1, 4], (st, e, [(x["plate"], x["plateHoles"]) for x in r]))

    setp(hc, S(C), [PL(Point3d(200, 2150, 0))], I(1), I(1), N(0), N(0), N(30))
    st, _, e = solve(hc); r = holes()
    check("t60: created, every hole wall spans 60 mm", not e and r and all(abs(x - 60) < 1e-3 for x in r[0]["depths"]), (st, e, r and r[0]))
    if r: L("INFO t60 cutDepth=%s depths=%s removed=%.1f" % (r[0]["cutDepth"], r[0]["depths"], 400 * 300 * 60 - r[0]["plateBodyVolume"]))

    tilted_o = Point3d(200, 3150, 0); tilted_o.Transform(tilt)
    xax = Vector3d(1, 0, 0); yax = Vector3d(0, 1, 0); yax.Transform(tilt)
    setp(hc, S(D), [PL(tilted_o, xax, yax)], I(2), I(1), N(120), N(0), N(26))
    st, _, e = solve(hc); r = holes()
    if r:
        removed = 400 * 300 * 10 - r[0]["plateBodyVolume"]; through = 2 * math.pi * 13 * 13 * 10
        check("tilted 30deg plate: 2 holes, walls span 10 mm along the tilted normal", st == ["updated"] and not e and r[0]["plateHoles"] == 2 and len(r[0]["depths"]) == 2 and all(abs(v - 10) < 1e-3 for v in r[0]["depths"]), (st, e, r[0]["depths"], removed, through))
    else:
        check("tilted 30deg plate: 2 holes through", False, (st, e))

    # 6) plate rebuilt (thickness change) -> new handle -> hole follows when re-fed
    setp(hc, S(A), [PL(Point3d(200, 150, 0))], I(1), I(1), N(0), N(0), N(30)); solve(hc)
    setp(pc, [rect(0, 0, 400, 300), rect(0, 1000, 400, 300), rect(0, 2000, 400, 300), rect(0, 3000, 400, 300, 0, tilt)], N(12, 10, 60, 10))
    st, ph2, e = solve(pc)
    check("plate A rebuilt with new handle", st[0] == "updated" and ph2[0] != A, (st, A, ph2[0]))
    check("old hole went away with the old plate", holes() == [], holes())
    setp(hc, S(ph2[0]), [PL(Point3d(200, 150, 0))], I(1), I(1), N(0), N(0), N(30)); st, _, e = solve(hc); r = holes()
    check("hole re-created on the new plate (t12, through)", st == ["created"] and not e and r and r[0]["plate"] == ph2[0] and all(abs(v - 12) < 1e-3 for v in r[0]["depths"]), (st, e, r))
    A = ph2[0]

    # 6b) hole centred on the plate edge: AS cuts a half-circle notch; accepted (documented behaviour, not rejected)
    setp(hc, S(A), [PL(Point3d(400, 150, 0))], I(1), I(1), N(0), N(0), N(30)); st, _, e = solve(hc); r = holes()
    check("hole on the plate edge: accepted as an edge notch, wall spans 12 mm", st == ["updated"] and not e and r and r[0]["plateHoles"] == 1 and all(abs(v - 12) < 1e-3 for v in r[0]["depths"]), (st, e, r and r[0]["depths"]))
    setp(hc, S(A), [PL(Point3d(200, 150, 0))], I(1), I(1), N(0), N(0), N(30)); solve(hc)

    # 7) rejections: nothing changes
    before = (holes(), plate_vol(A))
    for name, args, frag in [
        ("plane not parallel to plate", (S(A), [PL(Point3d(200, 150, 0), Vector3d(1, 0, 0), Vector3d(0, 0, 1))], I(1), I(1), N(0), N(0), N(30)), "parallel to the plate"),
        ("holes overlap (spacing <= diameter)", (S(A), [PL(Point3d(200, 150, 0))], I(2), I(1), N(20), N(0), N(30)), "overlap"),
        ("zero diameter", (S(A), [PL(Point3d(200, 150, 0))], I(1), I(1), N(0), N(0), N(0)), "diameter must be > 0"),
        ("zero count", (S(A), [PL(Point3d(200, 150, 0))], I(0), I(1), N(0), N(0), N(30)), ">= 1"),
        ("handle is a beam / unknown", (S("FFFFF"), [PL(Point3d(200, 150, 0))], I(1), I(1), N(0), N(0), N(30)), "no object with handle"),
        ("hole outside the plate", (S(A), [PL(Point3d(2000, 150, 0))], I(1), I(1), N(0), N(0), N(30)), "do not go through"),
        ("list length mismatch", (S(A), [PL(Point3d(200, 150, 0))], I(1, 1), I(1), N(0), N(0), N(30)), "1 value or one per plate"),
    ]:
        setp(hc, *args); st, _, e = solve(hc)
        L("INFO %s -> %s" % (name, e))
        check("rejected: " + name, len(e) == 1 and frag in e[0], (st, e))
    after = (holes(), plate_vol(A))
    check("rejections changed nothing", after == before, "" if after == before else "BEFORE=%s AFTER=%s" % (json.dumps(before)[:400], json.dumps(after)[:400]))

    # 8) Bake keeps the hole without tag; delete component removes holes
    setp(hc, S(A), [PL(Point3d(200, 150, 0))], I(1), I(1), N(0), N(0), N(30)); solve(hc)
    d.RemoveObject(hc, False)
    time.sleep(1)
    check("component deleted -> holes removed", holes() == [] and plate_vol(A) and plate_vol(A)[0]["holes"] == 0, plate_vol(A))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

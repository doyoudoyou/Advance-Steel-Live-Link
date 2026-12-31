#! python 3
# Phase 4.3: Plate.ByFace. Planar Surface / Brep faces -> plates; curved edges approximated; non-planar refused; openings reported.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_byface_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Number, GH_Brep, GH_String
    from Rhino.Geometry import Point3d, Plane, Interval, PlaneSurface, Brep, Box, Circle, ArcCurve, Curve, Vector3d, NurbsSurface, Sphere
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, idx, vals):
        prm = c.Params.Input[idx]; prm.PersistentData.Clear()
        for x in vals: prm.SetPersistentData(x)
        prm.ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        outs = [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output]
        msg = lambda lv: [str(m) for m in c.RuntimeMessages(lv)]
        return outs, msg(GH_RuntimeMessageLevel.Error), msg(GH_RuntimeMessageLevel.Warning) + msg(GH_RuntimeMessageLevel.Remark)
    gid = lambda c: c.InstanceGuid.ToString("N")
    listed = lambda c: rpc("model.list", ComponentId=gid(c))
    B = lambda b: GH_Brep(b)

    # 1 flat rectangle surface 1000x500 in XY at z 0
    rect = Brep.CreateFromSurface(PlaneSurface(Plane.WorldXY, Interval(0, 1000), Interval(0, 500)))
    # 2 vertical surface (XZ plane) 800x400 at y 3000
    vpl = Plane(Point3d(0, 3000, 0), Vector3d(1, 0, 0), Vector3d(0, 0, 1))
    vert = Brep.CreateFromSurface(PlaneSurface(vpl, Interval(0, 800), Interval(0, 400)))
    # 3 disc r=300 at (3000,0,0): curved boundary
    disc = Brep.CreatePlanarBreps(ArcCurve(Circle(Point3d(3000, 0, 0), 300)), 0.01)[0]
    # 4 box 600x400x200 at x 6000 -> 6 faces
    box = Box(Plane(Point3d(6000, 0, 0), Vector3d.ZAxis), Interval(0, 600), Interval(0, 400), Interval(0, 200)).ToBrep()

    p = add(G.PlateByFaceComponent())
    setp(p, 0, [B(rect), B(vert), B(disc), B(box)]); setp(p, 1, [GH_Number(20)])
    (h, st, face, dev, op), e, w = solve(p)
    check("T1 1+1+1+6 faces -> 9 plates created", len(h) == 9 and st == ["created"] * 9 and e == [], (len(h), st, e))
    check("T1 face sources", face[:3] == ["0:0", "1:0", "2:0"] and face[3:] == ["3:%d" % i for i in range(6)], face)
    lst = listed(p)
    check("T1 all read back as plates, thickness 20", all(x["kind"] == "plate" and abs(x["thickness"] - 20) < 1e-6 for x in lst) and len(lst) == 9, [(x["kind"], x["thickness"]) for x in lst])
    a = lst[0]["area"]; check("T1 rect area 500000 mm2", abs(a - 500000) < 1, a)
    bx = lst[1]; check("T1 vertical plate: x 0..800, z 0..400, ~20 thick in y", abs(bx["bmax"][0] - bx["bmin"][0] - 800) < 1 and abs(bx["bmax"][2] - bx["bmin"][2] - 400) < 1 and abs(bx["bmax"][1] - bx["bmin"][1] - 20) < 1, (bx["bmin"], bx["bmax"]))
    da_ = lst[2]["area"]; check("T1 disc area within 1% of pi*300^2, deviation <= 1", abs(da_ - math.pi * 90000) / (math.pi * 90000) < 0.01 and 0 < float(dev[2]) <= 1.0, (da_, dev[2]))
    check("T1 approximation remark", any("approximated" in x for x in w), w)
    # plate normal follows face normal: rect normal +Z -> plate thickness above or below? record z range
    r0 = lst[0]; L("INFO rect plate z range %s..%s (face normal +Z)" % (r0["bmin"][2], r0["bmax"][2]))
    # box faces: each plate bbox should stay within box bbox +- 20
    inside = all(x["bmin"][0] >= 6000 - 20.5 and x["bmax"][0] <= 6600 + 20.5 and x["bmin"][2] >= -20.5 and x["bmax"][2] <= 220.5 for x in lst[3:])
    check("T1 box plates sit on the box (within thickness)", inside, [(x["bmin"], x["bmax"]) for x in lst[3:]])
    outward = sum(1 for x in lst[3:] if x["bmin"][0] < 6000 - 1 or x["bmax"][0] > 6600 + 1 or x["bmin"][1] < -1 or x["bmax"][1] > 401 or x["bmin"][2] < -1 or x["bmax"][2] > 201)
    L("INFO box plates sticking outside the box: %d of 6 (thickness side)" % outward)

    # T2 re-solve unchanged
    (h2, st2, _, _, _), e, _ = solve(p)
    check("T2 re-solve unchanged", st2 == ["unchanged"] * 9 and h2 == h, st2)

    # T3 thickness change per brep -> only rect updated
    setp(p, 1, [GH_Number(10), GH_Number(20), GH_Number(20), GH_Number(20)])
    (h3, st3, _, _, _), e, _ = solve(p)
    check("T3 thickness per brep: only plate 0 updated", st3 == ["updated"] + ["unchanged"] * 8, st3)

    # T4 non-planar face -> refused, model unchanged
    before = rpc("model.stats")
    sph = Sphere(Point3d(0, 8000, 0), 500).ToBrep()
    setp(p, 0, [B(rect), B(sph)]); setp(p, 1, [GH_Number(20)])
    (h4, _, _, _, _), e, _ = solve(p)
    check("T4 curved face refused, nothing sent", any("not planar" in x for x in e) and h4 == [] and rpc("model.stats") == before, (e,))

    # T5 face with an opening -> plate + warning, openings = 1
    outer = Curve.CreateInterpolatedCurve  # unused
    sq = Brep.CreateFromSurface(PlaneSurface(Plane(Point3d(0, 10000, 0), Vector3d.ZAxis), Interval(0, 1000), Interval(0, 1000)))
    holed = Brep.CreatePlanarBreps([Curve.JoinCurves([x.DuplicateCurve() for x in sq.Edges])[0], ArcCurve(Circle(Point3d(500, 10500, 0), 100))], 0.01)[0]
    setp(p, 0, [B(holed)])
    (h5, st5, _, _, op5), e, w5 = solve(p)
    check("T5 opening not cut: 1 plate, openings 1, warning", len(h5) == 1 and op5 == ["1"] and any("opening" in x for x in w5), (h5, op5, w5))
    a5 = listed(p)[0]["area"]; check("T5 plate area = full square (opening not cut)", abs(a5 - 1e6) < 1, a5)

    # T7 side: rect (normal +Z, 20 thick) -> normal z 0..20, reverse -20..0, center -10..10; bad value refused
    setp(p, 0, [B(rect)]); setp(p, 1, [GH_Number(20)])
    zr = {}
    for sv in ("normal", "reverse", "center"):
        setp(p, 3, [GH_String(sv)]); (hs, sts, _, _, _), e, _ = solve(p)
        x = listed(p)[0]; zr[sv] = (x["bmin"][2], x["bmax"][2], round(x["area"]), sts, e)
    check("T7 side normal z 0..20", zr["normal"][:2] == (0, 20) and zr["normal"][4] == [], zr["normal"])
    check("T7 side reverse z -20..0, updated, same area", zr["reverse"][:3] == (-20, 0, 500000) and zr["reverse"][3] == ["updated"], zr["reverse"])
    check("T7 side center z -10..10", zr["center"][:2] == (-10, 10), zr["center"])
    setp(p, 3, [GH_String("up")]); (_, _, _, _, _), e, _ = solve(p)
    check("T7 bad side refused", any("side must be" in m for m in e), e)
    setp(p, 3, [])

    # T6 delete
    d.RemoveObject(p, False); p.RemovedFromDocument(d)
    check("T6 component deleted -> 0 tagged", rpc("model.stats")["allTagged"] == 0, rpc("model.stats"))
    L("RESULT %d failures" % fails[0])
except Exception:
    L("EXCEPTION " + traceback.format_exc())
L("DONE")

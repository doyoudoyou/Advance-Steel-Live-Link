#! python 3
# AsObjects.CopyToPoints (2026-11-23): AS objects (beam + plane cut, plate + bolt pattern) copied as real AS objects to a
# list of insertion points, turned to matching normals. Linked: unchanged / per-point rebuild / follows source edits /
# delete / Bake. Sources: live GH objects and plain (baked) AS objects.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_copytopoints_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:600])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number, GH_Plane, GH_Integer, GH_Vector
    from Rhino.Geometry import Point3d, Vector3d, Plane, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 120000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    errs = lambda c: [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def solve(c): c.ExpireSolution(False); d.NewSolution(False); return outs(c, 0), outs(c, 1), errs(c)
    near = lambda a, b, t=0.01: all(abs(x - y) < t for x, y in zip(a, b))
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    base = rpc("model.stats")
    # sources (live GH components): beam 0..3000 on X with a plane cut at x 200; plate 400x300 t10 at y 1000 with 4 bolts
    bm = add(G.StraightBeamByPointsComponent()); setp(bm, 0, [GH_Point(Point3d(0, 0, 0))]); setp(bm, 1, [GH_Point(Point3d(3000, 0, 0))]); setp(bm, 2, S(SEC))
    B, _, e = solve(bm)
    cc = add(G.BeamPlaneCutComponent()); setp(cc, 0, S(B[0])); setp(cc, 1, [GH_Plane(Plane(Point3d(200, 0, 0), Vector3d(-1, 0, 0)))]); solve(cc)
    pc = add(G.PlateByPolygonComponent())
    setp(pc, 0, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 1000, 0), Point3d(400, 1000, 0), Point3d(400, 1300, 0), Point3d(0, 1300, 0), Point3d(0, 1000, 0)])))]); setp(pc, 1, N(10))
    P, _, e = solve(pc)
    bc = add(G.RectangularBoltPatternComponent())
    for i, v in enumerate([[GH_Plane(Plane(Point3d(200, 1150, 0), Vector3d(1, 0, 0), Vector3d(0, 1, 0)))], I(2), I(2), N(160), N(100), N(20), S(P[0]), S("inShop")]): setp(bc, i, v)
    BP, _, e = solve(bc)
    srcv = {x["handle"]: x for x in rpc("model.list")}
    L("INFO sources beam %s plate %s bolts %s" % (B, P, BP))
    # copy
    cp = add(G.AsObjectsCopyComponent())
    PTS = [Point3d(0, 5000, 0), Point3d(8000, 0, 0), Point3d(0, 10000, 3000)]
    NS = [Vector3d(0, 0, 1), Vector3d(0, 0, 1), Vector3d(0, 1, 0)]
    setp(cp, 0, S(B[0], P[0], BP[0])); setp(cp, 3, [GH_Point(p) for p in PTS]); setp(cp, 4, [GH_Vector(n) for n in NS]); setp(cp, 5, N(0, 90, 0))
    H, st, e = solve(cp)
    cid = cp.InstanceGuid.ToString("N")
    lst = rpc("copies.list", componentId=cid)
    L("INFO copies %s" % lst)
    check("3 insertions created, no error", st == ["created"] * 3 and not e, (st, e))
    by = {}
    for x in lst: by.setdefault(x["idx"], []).append(x)
    check("each insertion has a beam, a plate and a bolt pattern (3 objects)", sorted(by) == [0, 1, 2] and all(sorted(y["type"] for y in v) == sorted(["StraightBeam", "Plate", "FinitRectScrewBoltPattern"]) for v in by.values()), {k: [y["type"] for y in v] for k, v in by.items()})
    def hof(idx, typ): return [y["handle"] for y in by[idx] if y["type"] == typ][0]
    bl = {i: rpc("extract.beams", handles=[hof(i, "StraightBeam")])[0] for i in by}
    pl = {i: rpc("extract.plates", handles=[hof(i, "Plate")])[0] for i in by}
    L("INFO beams %s" % {i: (bl[i]["start"], bl[i]["end"]) for i in bl})
    check("copy 1 (normal Z): beam moved by (0,5000,0)", near(bl[0]["start"], [0, 5000, 0]) and near(bl[0]["end"], [3000, 5000, 0]), bl[0])
    check("copy 2 (rotation 90): beam turned to +Y at x 8000", near(bl[1]["start"], [8000, 0, 0]) and near(bl[1]["end"], [8000, 3000, 0]), bl[1])
    b2s, b2e = bl[2]["start"], bl[2]["end"]
    check("copy 3 (normal +Y): beam lies in the plane y = 10000 (XZ plane), length 3000", abs(b2s[1] - 10000) < 0.01 and abs(b2e[1] - 10000) < 0.01 and abs(math.dist(b2s, b2e) - 3000) < 0.01, (b2s, b2e))
    cm = {x["handle"]: x for x in rpc("model.list", componentId=cid)}
    L("INFO copy volumes/holes %s" % {h: (round(x.get("volume") or 0), x.get("holes")) for h, x in cm.items()})
    vb, vp = srcv[B[0]]["volume"], srcv[P[0]]["volume"]
    check("copied beams keep the plane cut (volume = source beam %.0f)" % vb, all(abs(cm[hof(i, "StraightBeam")]["volume"] - vb) < 1 for i in by), [cm[hof(i, "StraightBeam")]["volume"] for i in by])
    check("copied plates keep the 4 bolt holes (volume = source plate %.0f, holes 4)" % vp, all(abs(cm[hof(i, "Plate")]["volume"] - vp) < 1 and cm[hof(i, "Plate")]["holes"] == 4 for i in by), [(cm[hof(i, "Plate")]["volume"], cm[hof(i, "Plate")]["holes"]) for i in by])
    H2, st2, e = solve(cp)
    check("re-solve: all unchanged", st2 == ["unchanged"] * 3 and not e, st2)
    keep0 = sorted(y["handle"] for y in by[0])
    PTS2 = list(PTS); PTS2[1] = Point3d(9000, 0, 0); setp(cp, 3, [GH_Point(p) for p in PTS2])
    H3, st3, e = solve(cp); lst3 = rpc("copies.list", componentId=cid)
    check("move insertion 2: only that copy rebuilt", st3 == ["unchanged", "updated", "unchanged"] and sorted(x["handle"] for x in lst3 if x["idx"] == 0) == keep0 and len(lst3) == 9, (st3, len(lst3)))
    # source edit: beam end 3000 -> 4000 -> all copies rebuilt
    setp(bm, 1, [GH_Point(Point3d(4000, 0, 0))]); solve(bm); solve(cc); solve(bc)
    B2 = outs(bm); setp(cp, 0, S(B2[0], P[0], BP[0]))
    H4, st4, e = solve(cp); lst4 = rpc("copies.list", componentId=cid)
    b0 = rpc("extract.beams", handles=[[x["handle"] for x in lst4 if x["idx"] == 0 and x["type"] == "StraightBeam"][0]])[0]
    check("source beam changed (end 4000): copies follow", st4 == ["updated"] * 3 and near(b0["end"], [4000, 5000, 0]) and len(lst4) == 9, (st4, b0["end"], len(lst4)))
    # source objects untouched / still linked to their own components
    check("sources still linked to their own components", outs(bm, 1) in (["unchanged"], ["updated"]) and B2[0] in [x["handle"] for x in rpc("model.list", componentId=bm.InstanceGuid.ToString("N"))], outs(bm, 1))
    # fewer points
    setp(cp, 3, [GH_Point(p) for p in PTS2[:2]]); setp(cp, 4, [GH_Vector(n) for n in NS[:2]]); setp(cp, 5, N(0, 90))
    H5, st5, e = solve(cp); lst5 = rpc("copies.list", componentId=cid)
    check("2 points: third copy erased (6 objects left)", len(lst5) == 6 and st5 == ["unchanged", "unchanged"], (st5, len(lst5)))
    # mismatch
    setp(cp, 4, [GH_Vector(n) for n in NS]); _, _, e6 = solve(cp)
    check("3 normals for 2 points: error", any("one per insertion point" in x for x in e6), e6)
    setp(cp, 4, [GH_Vector(n) for n in NS[:2]]); solve(cp)
    # bad handle
    setp(cp, 0, S(B2[0], "FFFFF")); _, st7, e7 = solve(cp)
    check("unknown handle refused, copies kept", any("FFFFF" in x for x in e7) and len(rpc("copies.list", componentId=cid)) == 6, e7)
    setp(cp, 0, S(B2[0], P[0], BP[0])); solve(cp)
    # delete component -> copies erased, sources stay
    stats_before = rpc("model.stats")
    d.RemoveObject(cp, False); cp.RemovedFromDocument(d)
    s1 = rpc("model.stats")
    check("delete component: 6 copies erased, sources stay", len(rpc("copies.list", componentId=cid)) == 0 and s1["beams"] == stats_before["beams"] - 2 and s1["plates"] == stats_before["plates"] - 2, (stats_before, s1))
    # baked sources (plain AS objects, as if picked in AS) + Bake of the copy component
    for c in (bm, cc, pc, bc): c.BakeToAs()
    for c in (bc, pc, cc, bm): d.RemoveObject(c, False); c.RemovedFromDocument(d)
    cp2 = add(G.AsObjectsCopyComponent())
    setp(cp2, 0, S(B2[0], P[0], BP[0])); setp(cp2, 1, [GH_Point(Point3d(0, 1000, 0))]); setp(cp2, 3, [GH_Point(Point3d(20000, 0, 0)), GH_Point(Point3d(20000, 5000, 0))])
    H8, st8, e8 = solve(cp2); c2 = cp2.InstanceGuid.ToString("N"); l8 = rpc("copies.list", componentId=c2)
    pl8 = rpc("extract.plates", handles=[x["handle"] for x in l8 if x["idx"] == 0 and x["type"] == "Plate"])[0]
    check("plain AS objects (not from GH) copied; origin (0,1000,0) lands on the point: plate corner at (20000,0,0)", st8 == ["created"] * 2 and not e8 and near(pl8["contour"][0], [20000, 0, 0]), (st8, e8, pl8["contour"][:1]))
    cp2.BakeToAs(); d.RemoveObject(cp2, False); cp2.RemovedFromDocument(d)
    s9 = rpc("model.stats")
    check("Bake then delete component: the 6 copies stay as plain AS objects", s9["beams"] - base["beams"] == 3 and s9["plates"] - base["plates"] == 3 and s9["allTagged"] - base["allTagged"] == 0, (base, s9))
    # objects on different branches (as from Merge of several components): still one set of copies
    from Grasshopper.Kernel.Data import GH_Path
    cp3 = add(G.AsObjectsCopyComponent())
    prm = cp3.Params.Input[0]; prm.PersistentData.Clear()
    prm.PersistentData.Append(GH_String(B2[0]), GH_Path(0)); prm.PersistentData.Append(GH_String(P[0]), GH_Path(1)); prm.PersistentData.Append(GH_String(BP[0]), GH_Path(2))
    setp(cp3, 3, [GH_Point(Point3d(30000, 0, 0))])
    _, st10, e10 = solve(cp3); l10 = rpc("copies.list", componentId=cp3.InstanceGuid.ToString("N"))
    check("objects on 3 branches: one copy set with all 3 objects", st10 == ["created"] and len(l10) == 3, (st10, e10, l10))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

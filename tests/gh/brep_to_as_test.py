#! python 3
# Brep.ToAS (2026-11-25): Breps -> AutoCAD Solid3d (closed) / Surface (open) via SAT, linked (Curve.ToAS path, kind sat).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_breptoas_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:700])
    if not ok: fails[0] += 1
try:
    import Rhino
    import Rhino.Geometry as RG
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Brep
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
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
    def box(x0): return RG.Box(RG.Plane.WorldXY, RG.Interval(x0, x0 + 1000), RG.Interval(0, 500), RG.Interval(0, 200)).ToBrep()
    pts = [RG.Point3d(x * 500, 1000 + y * 500, 300 * ((x - 1.5) ** 2 / 2.25)) for x in range(4) for y in range(4)]
    sb = RG.NurbsSurface.CreateFromPoints(pts, 4, 4, 3, 3).ToBrep()
    cyl = RG.Brep.CreateFromCylinder(RG.Cylinder(RG.Circle(RG.Plane(RG.Point3d(750, 1750, -500), RG.Vector3d.ZAxis), 200), 2000), True, True)
    trimmed = max(sb.Split(cyl, 0.01), key=lambda b: b.GetArea())
    sph = RG.Brep.CreateFromSphere(RG.Sphere(RG.Point3d(3000, 0, 500), 400))
    BS = [box(0), trimmed, sph]
    A_trim = trimmed.GetArea(); V_sph = sph.GetVolume()
    L("INFO rhino: trimmed area %.1f faces %d loops %d; sphere vol %.1f" % (A_trim, trimmed.Faces.Count, trimmed.Loops.Count, V_sph))
    ba = add(G.BrepToAsComponent())
    setp(ba, 0, [GH_Brep(b) for b in BS]); setp(ba, 1, [GH_String("ASLL_BREP")])
    t0 = time.time(); H, st, e = solve(ba)
    L("INFO handles %s status %s err %s (%.1f s)" % (H, st, e, time.time() - t0))
    check("3 Breps drawn, no error", len(H) == 3 and st == ["created"] * 3 and not e, (st, e))
    o = {x["handle"]: x for x in rpc("objects.byhandle", handles=H)["objects"]}
    L("INFO objects %s" % json.dumps(list(o.values())))
    t = [o.get(h, {}).get("type") for h in H]
    check("box and sphere are 3D solids, trimmed patch is a surface", t[0] == "CadSolid3d" and t[2] == "CadSolid3d" and t[1] is not None and "Surface" in t[1], t)
    check("box volume 1e8 mm3 (exact)", abs((o[H[0]].get("volume") or 0) - 1e8) < 1, o[H[0]].get("volume"))
    check("sphere volume matches Rhino (NURBS kept, < 0.01 %)", abs((o[H[2]].get("volume") or 0) - V_sph) / V_sph < 1e-4, (o[H[2]].get("volume"), V_sph))
    check("trimmed surface area matches Rhino (hole kept, < 0.1 %)", abs((o[H[1]].get("area") or 0) - A_trim) / A_trim < 1e-3, (o[H[1]].get("area"), A_trim))
    g = rpc("cad.geometry", layers=["ASLL_BREP"])
    check("all on layer ASLL_BREP", len(g["items"]) + g.get("other", 0) >= 3, (len(g["items"]), g.get("other")))
    lc = rpc("linkcolor.read", handles=H)
    check("linked Breps shown in colour 30", isinstance(lc, dict) and all(lc.get(h) == 30 for h in H), lc)
    _, st2, _ = solve(ba)
    check("re-solve: all unchanged", st2 == ["unchanged"] * 3, st2)
    BS2 = [box(-2000), trimmed, sph]; setp(ba, 0, [GH_Brep(b) for b in BS2]); H3, st3, _ = solve(ba)
    check("move the box: only it is redrawn", st3 == ["updated", "unchanged", "unchanged"] and H3[1:] == H[1:] and H3[0] != H[0], (st3, H3))
    setp(ba, 0, [GH_Brep(b) for b in BS2[:2]]); H4, st4, _ = solve(ba)
    o4 = rpc("objects.byhandle", handles=H3)["objects"]
    check("2 Breps: sphere erased", len(H4) == 2 and H3[2] not in [x["handle"] for x in o4], (H4, [x["handle"] for x in o4]))
    setp(ba, 1, [GH_String("A"), GH_String("B"), GH_String("C")]); _, _, e5 = solve(ba)
    check("3 layers for 2 Breps: error", any("one per Brep" in x for x in e5), e5)
    setp(ba, 1, [GH_String("ASLL_BREP")]); H6, _, _ = solve(ba)
    ba.BakeToAs(); d.RemoveObject(ba, False); ba.RemovedFromDocument(d)
    o6 = rpc("objects.byhandle", handles=H6)["objects"]
    check("Bake then delete component: 2 stay, unlinked", len(o6) == 2 and all(x["linkedTo"] is None for x in o6), o6)
    be = add(G.BrepToAsComponent()); setp(be, 0, [GH_Brep(box(5000))]); HE, _, _ = solve(be)
    d.RemoveObject(be, False); be.RemovedFromDocument(d)
    check("delete component (not baked): its solid erased", len(rpc("objects.byhandle", handles=HE)["objects"]) == 0, HE)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

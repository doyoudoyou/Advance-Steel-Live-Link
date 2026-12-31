#! python 3
# Point.ToAS (2026-11-24): Grasshopper points -> AutoCAD POINT entities, linked (same path as Curve.ToAS).
# Read back through Point.FromAS (layer) and cad.geometry; colour 30 while linked; Bake keeps; delete erases.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_pointtoas_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Rhino.Geometry import Point3d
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
    PTS = [Point3d(0, 0, 0), Point3d(1000, 500, 0), Point3d(2000, -300, 750.5)]
    pa = add(G.PointToAsComponent())
    setp(pa, 0, [GH_Point(p) for p in PTS]); setp(pa, 1, [GH_String("ASLL_PTS")])
    H, st, e = solve(pa)
    L("INFO handles %s status %s err %s" % (H, st, e))
    check("3 points drawn, no error", len(H) == 3 and st == ["created"] * 3 and not e, (st, e))
    g = rpc("cad.geometry", handles=H)
    L("INFO geometry %s" % json.dumps(g)[:600])
    check("entities are AutoCAD points on layer ASLL_PTS", len(g["items"]) == 3 and all(str(x.get("kind", "")).lower() == "point" and x.get("layer") == "ASLL_PTS" for x in g["items"]), [(x.get("type", x.get("kind")), x.get("layer")) for x in g["items"]])
    rd = add(G.PointFromAsComponent()); setp(rd, 0, [GH_String("ASLL_PTS")]); d.NewSolution(False)
    back = [x.Value for x in rd.Params.Output[0].VolatileData.AllData(True)]
    hb = [str(x) for x in rd.Params.Output[1].VolatileData.AllData(True)]
    pos = {h: p for h, p in zip(hb, back)}
    check("Point.FromAS reads the 3 points back at the same coordinates", len(back) == 3 and all(h in pos and pos[h].DistanceTo(p) < 1e-6 for h, p in zip(H, PTS)), [(h, str(pos.get(h))) for h in H])
    lc = rpc("linkcolor.read", handles=H) if True else None
    L("INFO linkcolor %s" % lc)
    check("linked points shown in colour 30", isinstance(lc, dict) and sorted(lc) == sorted(H) and all(lc[h] == 30 for h in H), lc)
    _, st2, _ = solve(pa)
    check("re-solve: all unchanged", st2 == ["unchanged"] * 3, st2)
    P2 = list(PTS); P2[1] = Point3d(1500, 500, 0); setp(pa, 0, [GH_Point(p) for p in P2]); H3, st3, _ = solve(pa)
    check("move point 2: only it is redrawn", st3 == ["unchanged", "updated", "unchanged"] and H3[0] == H[0] and H3[2] == H[2] and H3[1] != H[1], (st3, H3))
    setp(pa, 0, [GH_Point(p) for p in P2[:2]]); H4, st4, _ = solve(pa)
    check("2 points: third erased", len(H4) == 2 and len(rpc("cad.geometry", layers=["ASLL_PTS"])["items"]) == 2, (H4, st4))
    setp(pa, 1, [GH_String("A"), GH_String("B"), GH_String("C")]); _, _, e5 = solve(pa)
    check("3 layers for 2 points: error", any("one per point" in x for x in e5), e5)
    setp(pa, 1, [GH_String("ASLL_PTS")]); H6, _, _ = solve(pa)
    pa.BakeToAs(); d.RemoveObject(pa, False); pa.RemovedFromDocument(d)
    g = rpc("cad.geometry", handles=H6); o = rpc("objects.byhandle", handles=H6)
    check("Bake then delete component: 2 points stay, unlinked", len(g["items"]) == 2 and all(x["linkedTo"] is None for x in o["objects"]), (len(g["items"]), o))
    pe = add(G.PointToAsComponent()); setp(pe, 0, [GH_Point(Point3d(9, 9, 9))]); HE, _, _ = solve(pe)
    d.RemoveObject(pe, False); pe.RemovedFromDocument(d)
    check("delete component (not baked): its point erased", len(rpc("cad.geometry", handles=HE)["items"]) == 0, HE)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

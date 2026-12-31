#! python 3
# Plate.ByPolygon + regression of the beam component's bake/delete after the base-class refactor.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_plate_result.txt"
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
    clr.AddReference("Grasshopper")
    clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll")
    clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number, GH_String
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve, ArcCurve, Arc
    import AsLiveLink.Gh as G

    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)

    def rect(x0, y0, w, h, z=0.0):
        return PolylineCurve(Polyline([Point3d(x0, y0, z), Point3d(x0 + w, y0, z), Point3d(x0 + w, y0 + h, z), Point3d(x0, y0 + h, z), Point3d(x0, y0, z)]))

    doc = GH_Document(); doc.Enabled = True
    comp = G.PlateByPolygonComponent(); comp.CreateAttributes(); doc.AddObject(comp, False)
    cid = comp.InstanceGuid.ToString("N")

    def setin(curves, ths):
        for i in range(2): comp.Params.Input[i].PersistentData.Clear()
        comp.Params.Input[0].SetPersistentData(*[GH_Curve(c) for c in curves])
        comp.Params.Input[1].SetPersistentData(*[GH_Number(t) for t in ths])
    def solve():
        comp.ExpireSolution(False); comp.CollectData(); comp.ComputeData()
        st = [str(x) for x in comp.Params.Output[1].VolatileData.AllData(True)]
        hd = [str(x) for x in comp.Params.Output[0].VolatileData.AllData(True)]
        errs = [m for m in comp.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        return st, hd, errs

    base = rpc("model.stats")
    check("baseline empty", base["plates"] == 0 and base["beams"] == 0, base)

    # 1 create two plates: 400x200 t=10 (area 80000) and 300x300 t=20 (area 90000)
    setin([rect(0, 0, 400, 200), rect(1000, 0, 300, 300)], [10, 20])
    st, hd, errs = solve()
    check("create 2 plates", st == ["created", "created"] and not errs, (st, errs))
    lst = rpc("model.list", componentId=cid)
    th = sorted(round(x["thickness"], 3) for x in lst)
    ar = sorted(round(x["area"]) for x in lst)
    check("thickness read back = 10,20", th == [10.0, 20.0], th)
    check("area read back = 80000,90000 mm2", ar == [80000, 90000], ar)
    check("all kind=plate", all(x["kind"] == "plate" for x in lst))

    # 2 same input -> unchanged, same handles
    st2, hd2, _ = solve()
    check("resolve unchanged", st2 == ["unchanged", "unchanged"] and hd2 == hd, (st2, hd2, hd))

    # 3 change thickness of second -> only it updated
    setin([rect(0, 0, 400, 200), rect(1000, 0, 300, 300)], [10, 25])
    st3, hd3, _ = solve()
    check("change one thickness -> unchanged,updated", st3 == ["unchanged", "updated"], st3)
    lst = rpc("model.list", componentId=cid)
    check("new thickness 25 present", 25.0 in [round(x["thickness"], 3) for x in lst], lst)

    # 4 non-horizontal planar plate (vertical, in XZ plane) is accepted
    vert = PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(500, 0, 0), Point3d(500, 0, 300), Point3d(0, 0, 300), Point3d(0, 0, 0)]))
    setin([rect(0, 0, 400, 200), vert], [10, 12])
    st4, _, errs4 = solve()
    check("vertical plate accepted", st4[0] == "unchanged" and st4[1] in ("updated", "created") and not errs4, (st4, errs4))

    # 5 validation: non-planar, open, arc, zero thickness  -> error, nothing changes
    before = rpc("model.stats")
    warped = PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(400, 0, 0), Point3d(400, 200, 50), Point3d(0, 200, 0), Point3d(0, 0, 0)]))
    setin([warped], [10]); st5, _, e5 = solve()
    check("non-planar rejected", len(e5) == 1 and "planar" in e5[0], e5)
    opened = PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(400, 0, 0), Point3d(400, 200, 0), Point3d(0, 200, 0)]))
    setin([opened], [10]); _, _, e6 = solve()
    check("open polygon rejected (GH side)", len(e6) == 1 and "not closed" in e6[0], e6)
    arc = ArcCurve(Arc(Point3d(0, 0, 0), Point3d(100, 100, 0), Point3d(200, 0, 0)))
    setin([arc], [10]); _, _, e7 = solve()
    check("arc (not a polyline) rejected", len(e7) == 1 and "polyline" in e7[0], e7)
    setin([rect(0, 0, 400, 200)], [0]); _, _, e8 = solve()
    check("zero thickness rejected", len(e8) == 1 and "Thickness" in e8[0], e8)
    setin([rect(0, 0, 400, 200), rect(0, 0, 400, 200)], [10, -5]); _, _, e9 = solve()
    check("negative thickness rejected", len(e9) == 1, e9)
    after = rpc("model.stats")
    check("rejections changed nothing in AS", before == after, (before, after))
    check("component still owns its 2 plates", len(rpc("model.list", componentId=cid)) == 2)

    # 6 Bake + remove (shared base class)
    setin([rect(0, 0, 400, 200), vert], [10, 12]); solve()
    n = comp.BakeToAs()
    s6 = rpc("model.stats")
    check("bake 2 plates", n == 2 and s6["plates"] == 2 and s6["platesTagged"] == 0, (n, s6))
    st, _, _ = solve()
    check("re-solve after bake makes 2 new copies", st == ["created", "created"], st)
    doc.RemoveObject(comp, False)
    s7 = rpc("model.stats")
    check("remove component keeps the 2 baked plates only", s7["plates"] == 2 and s7["platesTagged"] == 0, s7)

    # 7 doc close must not delete
    doc2 = GH_Document(); doc2.Enabled = True
    comp = G.PlateByPolygonComponent(); comp.CreateAttributes(); doc2.AddObject(comp, False)
    cid = comp.InstanceGuid.ToString("N")
    setin([rect(5000, 0, 100, 100)], [8]); solve()
    doc2.Dispose()
    check("document close keeps the live plate", rpc("model.stats")["platesTagged"] == 1, rpc("model.stats"))
    rpc("component.delete", componentId=cid)

    # 8 beams still work after the refactor
    comp_b = G.StraightBeamByPointsComponent(); comp_b.CreateAttributes()
    doc3 = GH_Document(); doc3.Enabled = True; doc3.AddObject(comp_b, False)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    for i in range(3): comp_b.Params.Input[i].PersistentData.Clear()
    comp_b.Params.Input[0].SetPersistentData(Point3d(0, 5000, 0)); comp_b.Params.Input[1].SetPersistentData(Point3d(3000, 5000, 0))
    comp_b.Params.Input[2].SetPersistentData(GH_String(SEC))
    comp_b.ExpireSolution(False); comp_b.CollectData(); comp_b.ComputeData()
    sb = [str(x) for x in comp_b.Params.Output[1].VolatileData.AllData(True)]
    check("beam component still works after refactor", sb == ["created"], sb)
    doc3.RemoveObject(comp_b, False)
    check("beam removed with its component", rpc("model.stats")["beams"] == 0, rpc("model.stats"))

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0]))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

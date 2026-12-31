#! python 3
# Phase 3.2: bring existing AS objects into GH (SelectAdvanceSteelObjects, GetSteelObjectsByType, SelectionFilter.FilterSelectionByType)
# and use them as hosts for features / connectors. "Existing" objects = beams / plates created by GH and then baked (untagged).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_sel_result.txt"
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
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer, GH_Plane
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, Plane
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
        outs = [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output]
        return outs, [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def ml():
        # every model object (tagged or not) with volume / holes, via objects.bytype
        return {x["handle"]: x for x in rpc("objects.bytype", types=[])["objects"]}
    # existing (unlinked) objects: 2 beams + 1 plate, created by GH then baked; the GH components are then removed
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC)); (bh, _), _, _ = solve(bc)
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 3000, 0), Point3d(400, 3000, 0), Point3d(400, 3400, 0), Point3d(0, 3400, 0), Point3d(0, 3000, 0)])))], N(20)); (ph, _), _, _ = solve(pc)
    bc.BakeToAs(); pc.BakeToAs(); d.RemoveObject(bc, False); bc.RemovedFromDocument(d); d.RemoveObject(pc, False); pc.RemovedFromDocument(d)
    m = ml(); st = rpc("model.stats")
    check("setup: 2 beams + 1 plate exist, none tagged", all(h in m for h in bh + ph) and st["allTagged"] == 0, st)
    # a linked beam too (owned by a live component)
    lc = add(G.StraightBeamByPointsComponent()); setp(lc, [P(0, 2000, 0)], [P(3000, 2000, 0)], S(SEC)); (lh, _), _, _ = solve(lc)

    # ---- GetSteelObjectsByType
    t = add(G.GetSteelObjectsByTypeComponent())
    setp(t, S("StraightBeam")); (h, ty, lk), e, w = solve(t)
    check("GetSteelObjectsByType StraightBeam: the 3 beams, linked flag only on the live one", sorted(h) == sorted(bh + lh) and set(ty) == {"StraightBeam"} and dict(zip(h, lk)) == {bh[0]: "False", bh[1]: "False", lh[0]: "True"}, (h, ty, lk, e))
    setp(t, S("Plate", "StraightBeam")); (h, ty, _), _, _ = solve(t)
    check("two types: 3 beams + plate", sorted(h) == sorted(bh + ph + lh), (h, ty))
    t.Params.Input[0].PersistentData.Clear(); t.Params.Input[0].ExpireSolution(False); (h, ty, _), _, _ = solve(t)
    L("INFO all model objects " + str(list(zip(h, ty))))
    check("no type = every model object (>= 4)", set(bh + ph + lh) <= set(h), h)
    setp(t, S("Nonsense")); (h, _, _), e, _ = solve(t)
    rem = [m_ for m_ in t.RuntimeMessages(GH_RuntimeMessageLevel.Remark)]
    check("unknown type: empty, remark lists the types present", h == [] and any("Types present" in x for x in rem), rem)

    # ---- SelectionFilter.FilterSelectionByType
    f = add(G.FilterSelectionByTypeComponent())
    setp(f, S(bh[0], ph[0], "FFFFF"), S("Plate")); (h, ty, _), e, w = solve(f)
    check("FilterSelectionByType: keeps the plate, warns about the missing handle", h == ph and any("FFFFF" in x for x in w), (h, w))

    # ---- SelectAdvanceSteelObjects: simulate the user's AS selection with select.handles (sets the pick-first set)
    s = add(G.SelectAdvanceSteelObjectsComponent())
    (h, _, _), _, _ = solve(s)
    check("empty before taking a selection", h == [] and s.Message == "empty", s.Message)
    sel = rpc("select.handles", handles=[bh[0], ph[0]])
    cur = rpc("select.current")
    L("INFO select.handles " + json.dumps(sel) + " select.current " + json.dumps(cur))
    n = s.TakeSelection(); (h, ty, _), e, w = solve(s)
    check("Get selection from AS: beam + plate, types read", n == 2 and sorted(h) == sorted([bh[0], ph[0]]) and sorted(ty) == ["Plate", "StraightBeam"], (n, h, ty, e))
    rpc("select.handles", handles=[])
    cur0 = rpc("select.current")
    check("empty AS selection reads back 0 objects", cur0["objects"] == [], cur0)
    # save / reload keeps the handles
    path = ASLL_TMP + "/sel_roundtrip.gh"
    Grasshopper.Kernel.GH_DocumentIO(d).SaveQuiet(path)
    io = Grasshopper.Kernel.GH_DocumentIO(); io.Open(path); d2 = io.Document
    s2 = [o for o in d2.Objects if isinstance(o, G.SelectAdvanceSteelObjectsComponent)][0]
    check("handles survive save / reopen of the .gh", sorted(s2.Stored) == sorted([bh[0], ph[0]]), list(s2.Stored))

    # ---- use the selected (unlinked) objects as hosts
    v0 = ml()
    cut = add(G.BeamPlaneCutByEndValueComponent())
    cut.Params.Input[0].AddSource(s.Params.Output[0]); setp(cut, [], N(300))
    # element comes from the selection component: solve upstream first
    s.ExpireSolution(False); s.CollectData(); s.ComputeData()
    flt = add(G.FilterSelectionByTypeComponent()); flt.Params.Input[0].AddSource(s.Params.Output[0]); setp(flt, [], S("StraightBeam"))
    flt.CollectData(); flt.ComputeData()
    cut.Params.Input[0].RemoveAllSources(); cut.Params.Input[0].AddSource(flt.Params.Output[0])
    (ch, cst), e, _ = solve(cut)
    rem = v0[bh[0]]["volume"] - ml()[bh[0]]["volume"]
    check("BeamPlaneCut.ByEndValue 300 on the selected (unlinked) beam: created, removes 300 x section", cst == ["created"] and not e and abs(rem - 300 * 3918.12) < 5, (cst, e, rem))
    hol = add(G.PlateHolesRectComponent())
    pf = add(G.FilterSelectionByTypeComponent()); pf.Params.Input[0].AddSource(s.Params.Output[0]); setp(pf, [], S("Plate")); pf.CollectData(); pf.ComputeData()
    hol.Params.Input[0].AddSource(pf.Params.Output[0])
    setp(hol, [], [GH_Plane(Plane(Point3d(200, 3200, 20), Vector3d.ZAxis))], I(2), I(2), N(100), N(100), N(22))
    (hh, hst), e, _ = solve(hol)
    check("PlateHoles.RectHoleByCS 2x2 on the selected (unlinked) plate: created, plate +4 holes", hst == ["created"] and not e and ml()[ph[0]]["holes"] - (v0[ph[0]]["holes"] or 0) == 4, (hst, e, ml()[ph[0]]["holes"]))
    bo = add(G.RectangularBoltPatternComponent())
    setp(bo, [GH_Plane(Plane(Point3d(1500, 1000, 0), Vector3d.XAxis, Vector3d.ZAxis))], I(2), I(2), N(80), N(60), N(20), S(bh[1]))
    (boh, bost), e, _ = solve(bo)
    check("bolts connected to the other unlinked beam (handle typed in): created, beam +4 holes", bost == ["created"] and not e and (ml()[bh[1]]["holes"] or 0) == 4, (bost, e, ml()[bh[1]]["holes"]))

    # ---- removing components: features / bolts go, the existing hosts stay
    for c in (cut, hol, bo): d.RemoveObject(c, False); c.RemovedFromDocument(d)
    m2 = ml()
    check("remove cut / holes / bolts: hosts still there, untagged, beam volume and plate holes restored",
          all(h_ in m2 for h_ in bh + ph) and abs(m2[bh[0]]["volume"] - v0[bh[0]]["volume"]) < 1e-3 and (m2[ph[0]]["holes"] or 0) == (v0[ph[0]]["holes"] or 0) and (m2[bh[1]]["holes"] or 0) == 0 and rpc("model.stats")["allTagged"] == 1,
          (rpc("model.stats"), m2[ph[0]]["holes"], m2[bh[1]]["holes"]))
    for c in (s, t, f, flt, pf): d.RemoveObject(c, False); c.RemovedFromDocument(d)
    check("remove the selection components: model unchanged", set(ml()) == set(m2), "")
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

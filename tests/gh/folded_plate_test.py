#! python 3
# FoldedPlate.ByPolygons: create (main + branch + chain), unchanged, rebuild on change, angle / radius read back,
# two plates (two branches), bad input rollback, flipped winding, empty input, bake. Reads back with foldedplates.read.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_folded_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:500])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Data import GH_Path
    from Grasshopper.Kernel.Parameters import Param_Curve
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number, GH_Integer
    from Rhino.Geometry import Point3d, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    def poly(*pts):
        l = [Point3d(*p) for p in pts] + [Point3d(*pts[0])]
        from Rhino.Geometry import Polyline
        pl = Polyline()
        for q in l: pl.Add(q)
        return GH_Curve(pl.ToPolylineCurve())
    def channel(y0=0, h=300):
        return [poly((0, y0, 0), (600, y0, 0), (600, y0 + 400, 0), (0, y0 + 400, 0), (-200, y0 + 200, 0)),   # main: pentagon
                poly((0, y0 + 400, 0), (600, y0 + 400, 0), (600, y0 + 400, h), (0, y0 + 400, h)),              # up flange
                poly((600, y0, 0), (0, y0, 0), (0, y0, -200), (600, y0, -200)),                                # down flange (branch)
                poly((0, y0 + 400, h), (600, y0 + 400, h), (600, y0 + 600, h), (0, y0 + 600, h))]              # lip (chain)
    d = GH_Document(); d.Enabled = True
    src = Param_Curve(); src.CreateAttributes(); d.AddObject(src, False)
    def setsrc(branches):
        src.PersistentData.Clear()
        for bi, b in enumerate(branches):
            for c in b: src.PersistentData.Append(c, GH_Path(bi))
        src.ExpireSolution(False)
    fp = G.FoldedPlateComponent(); fp.CreateAttributes(); d.AddObject(fp, False)
    fp.Params.Input[0].AddSource(src); fp.Params.Input[1].PersistentData.Append(GH_Number(10))
    def errs(): return [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in fp.RuntimeMessages(lv)]
    def outs(): return [str(x) for x in fp.Params.Output[0].VolatileData.AllData(True)], [str(x) for x in fp.Params.Output[1].VolatileData.AllData(True)]
    def mine(): return {p["handle"]: p for p in rpc("foldedplates.read")}
    setsrc([channel()]); d.NewSolution(True)
    h, st = outs(); m = mine()
    p = m.get(h[0]) if h else None
    check("4 polylines -> 1 folded plate with 4 folds, 3 relations, thickness 10", not errs() and st == ["created"] and p and len(p["folds"]) == 4 and len(p["relations"]) == 3 and p["thickness"] == 10, (errs(), st, p and (len(p["folds"]), len(p["relations"]))))
    if p:
        main = [f for f in p["folds"] if f["id"] == p["mainFold"]][0]
        check("main fold is the pentagon (5 vertices, incl. -200,200,0)", len(main["polygon"]) == 5 and [-200, 200, 0] in main["polygon"], main["polygon"])
        angs = [r["angle"] for r in p["relations"]]
        # the sign AS stores depends on polygon orientation (the server reorients folds); the bend side is checked on the body below
        check("bend angles read back: three 90 degree bends", sorted(abs(x) for x in angs) == [90, 90, 90], angs)
        L("INFO default bend radius (radiusFactor empty) = %s" % [r["radius"] for r in p["relations"]])
        check("default bend radius is the same on every bend and > 0", len(set(r["radius"] for r in p["relations"])) == 1 and p["relations"][0]["radius"] > 0, [r["radius"] for r in p["relations"]])
        drivers = sorted((r["driver"], r["driven"]) for r in p["relations"])
        check("branch + chain: main drives 2 folds, the up flange drives the lip", sum(1 for a, b in drivers if a == p["mainFold"]) == 2 and len(set(a for a, b in drivers)) == 2, drivers)
    def mainz(hh):
        # main plate corners away from the bends: (600, 0..400) side and the pentagon tip (-200, 200)
        pr = rpc("debug.foldprofile", handle=hh); zs = [v[2] for v in pr["all"] if abs(v[0] + 200) < 0.01 and abs(v[1] - 200) < 0.01]
        return min(zs), max(zs)
    def bulge(hh):
        q = rpc("foldedplates.read", handles=[hh])[0]; pr = rpc("debug.foldprofile", handle=hh)
        allp = [v for f in q["folds"] for v in f["polygon"]]; t = q["thickness"]; out = 0
        for v in pr["all"]:
            for ax in (1, 2): out = max(out, min(w[ax] for w in allp) - t - v[ax], v[ax] - max(w[ax] for w in allp) - t)
        return out
    check("justification 1 (default): main plate thickness on the +z side (z 0..10; main polyline is counter-clockwise from above)", h and mainz(h[0]) == (0, 10), h and mainz(h[0]))
    fp.Params.Input[2].PersistentData.Append(GH_Number(3)); fp.Params.Input[2].ExpireSolution(False); d.NewSolution(False); hj, _ = outs()
    check("justification 1, radiusFactor 3: bends the right way (bulge %.1f mm)" % bulge(hj[0]), bulge(hj[0]) <= 1, bulge(hj[0]))
    fp.Params.Input[3].PersistentData.Clear(); fp.Params.Input[3].PersistentData.Append(GH_Integer(0)); fp.Params.Input[3].ExpireSolution(False); d.NewSolution(False); hj, _ = outs()
    check("justification 0: main thickness on the -z side (z -10..0)", mainz(hj[0]) == (-10, 0), mainz(hj[0]))
    check("justification 0, radiusFactor 3: bends the right way (bulge %.1f mm)" % bulge(hj[0]), bulge(hj[0]) <= 1, bulge(hj[0]))
    fp.Params.Input[3].PersistentData.Clear(); fp.Params.Input[3].PersistentData.Append(GH_Integer(1)); fp.Params.Input[3].ExpireSolution(False)
    fp.Params.Input[2].PersistentData.Clear(); fp.Params.Input[2].ExpireSolution(False); d.NewSolution(False); h, _ = outs()
    d.NewSolution(True); h2, st2 = outs()
    check("recompute without change -> unchanged, same handle", st2 == ["unchanged"] and h2 == h, (h2, st2))
    setsrc([channel(h=450)]); d.NewSolution(False); h3, st3 = outs(); m = mine()
    p = m.get(h3[0]) if h3 else None
    check("flange height 300 -> 450: updated, new plate, old one gone", st3 == ["updated"] and h[0] not in m and p and any(max(v[2] for v in f["polygon"]) == 450 for f in p["folds"]), (st3, list(m)))
    fp.Params.Input[1].PersistentData.Clear(); fp.Params.Input[1].PersistentData.Append(GH_Number(16)); fp.Params.Input[1].ExpireSolution(False)
    fp.Params.Input[2].PersistentData.Append(GH_Number(2)); fp.Params.Input[2].ExpireSolution(False); d.NewSolution(False)
    h4, st4 = outs(); p = mine().get(h4[0]) if h4 else None
    check("thickness 16 + radiusFactor 2 -> thickness 16, bend radius 32", st4 == ["updated"] and p and p["thickness"] == 16 and all(r["radius"] == 32 for r in p["relations"]), (st4, p and (p["thickness"], [r["radius"] for r in p["relations"]])))
    # two plates
    setsrc([channel(), channel(3000)]); d.NewSolution(False); h5, st5 = outs()
    check("two branches -> two folded plates", not errs() and len(h5) == 2 and len(mine()) == 2, (errs(), st5))
    # flipped winding of the up flange -> bend angle sign flips
    c = channel(3000); c[1] = poly((0, 3400, 300), (600, 3400, 300), (600, 3400, 0), (0, 3400, 0))
    setsrc([channel(), c]); d.NewSolution(False); h6, st6 = outs(); p = mine().get(h6[1]) if len(h6) == 2 else None
    check("reversed fold polyline still builds (updated, 4 folds, no error)", not errs() and st6 == ["unchanged", "updated"] and p and len(p["folds"]) == 4, (errs(), st6))
    # bend side: the body must stay within the polygons' extent grown by the thickness (a bend the wrong way sticks out
    # by about 2 x radius). Checked on both plates (normal + reversed polyline) with radiusFactor 2.
    for hh in h6:
        q = rpc("foldedplates.read", handles=[hh])[0]; pr = rpc("debug.foldprofile", handle=hh)
        allp = [v for f in q["folds"] for v in f["polygon"]]; t = q["thickness"]
        out = 0
        for v in pr["all"]:
            for ax in (1, 2):
                out = max(out, min(w[ax] for w in allp) - t - v[ax], v[ax] - max(w[ax] for w in allp) - t)
        check("plate %s: bends the right way (body leaves the polygon extent + thickness by %.1f mm <= 1)" % (hh, out), out <= 1, out)
    # bad: a fold that touches nothing -> error, the plates of the previous solve stay
    before = sorted(mine())
    bad = channel(3000) + [poly((0, 9000, 0), (100, 9000, 0), (100, 9100, 0))]
    setsrc([channel(), bad]); d.NewSolution(False)
    check("polyline that touches nothing -> error message, AS unchanged (rolled back)", any("no edge lying on an edge" in e for e in errs()) and sorted(mine()) == before, (errs(), sorted(mine()), before))
    setsrc([channel()]); d.NewSolution(False)
    check("one branch again -> second plate deleted", len(mine()) == 1, list(mine()))
    # empty input
    fp.Params.Input[0].RemoveAllSources(); fp.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    check("polygons disconnected -> folded plate deleted", len(mine()) == 0, list(mine()))
    fp.Params.Input[0].AddSource(src); fp.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    h7, st7 = outs()
    check("reconnect -> rebuilt", st7 == ["created"] and len(mine()) == 1, st7)
    fp.BakeFromMenu(); fp.Params.Input[0].RemoveAllSources(); fp.Params.Input[0].ExpireSolution(False); d.NewSolution(False)
    check("after Bake the folded plate stays when the input is emptied", h7 and h7[0] in mine(), list(mine()))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# FoldedPlate.Twisted 2026-11-27: layer input + divisions as a list (one per plate). Reads back with debug.foldread.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_twistlayer_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number, GH_Integer, GH_String
    from Rhino.Geometry import Point3d, LineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    tw = G.TwistedPlateComponent(); tw.CreateAttributes(); d.AddObject(tw, False)
    names = [p.Name for p in tw.Params.Input]
    check("inputs: ... properties, layer, flip (2026-12-13), then bakeColor, bake", names[-5:] == ["properties", "layer", "flip", "bakeColor", "bake"] and tw.Params.Input[7].Optional, names)
    def inp(n): return [p for p in tw.Params.Input if p.Name == n][0]
    def setp(n, vals):
        p = inp(n); p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
        p.ExpireSolution(False)
    def errs(): return [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in tw.RuntimeMessages(lv)]
    def outs(): return [str(x) for x in tw.Params.Output[0].VolatileData.AllData(True)], [str(x) for x in tw.Params.Output[1].VolatileData.AllData(True)]
    # 2026-11-27: only this test's plates (a shared AS can hold folded plates baked by earlier groups)
    pre = set(f["handle"] for f in rpc("debug.foldread"))
    def folds(): return {f["handle"]: f for f in rpc("debug.foldread") if f["handle"] not in pre}
    def solve(): tw.ExpireSolution(False); d.NewSolution(False)
    A = [GH_Curve(LineCurve(Point3d(0, y, 0), Point3d(2000, y, 0))) for y in (0, 3000, 6000)]
    B = [GH_Curve(LineCurve(Point3d(0, y + 800, 0), Point3d(2000, y + 800, 600))) for y in (0, 3000, 6000)]
    setp("curveA", A); setp("curveB", B); setp("thickness", [GH_Number(10)])
    setp("divisions", [GH_Integer(4), GH_Integer(8), GH_Integer(16)])
    setp("layer", [GH_String("TWIST_A"), GH_String("TWIST_B"), GH_String("TWIST_C")])
    t0 = time.time(); solve(); dt = time.time() - t0
    h, st = outs(); f = folds()
    L("INFO 3 plates in %.1f s: %s" % (dt, [(x, f.get(x, {}).get("folds"), f.get(x, {}).get("layer")) for x in h]))
    check("3 plates created with divisions 4 / 8 / 16", not errs() and st == ["created"] * 3 and len(f) == 3, (errs(), st))
    fo = [f[x]["folds"] for x in h] if all(x in f for x in h) else []
    check("folds increase with the per-plate divisions (4 < 8 < 16)", len(fo) == 3 and fo[0] < fo[1] < fo[2], fo)
    o = {x["handle"]: x for x in rpc("objects.byhandle", handles=h)["objects"]}
    lay = {x: f[x].get("layer") for x in h if x in f}
    L("INFO layers %s" % lay)
    check("each plate on its own layer TWIST_A / B / C", isinstance(lay, dict) and [lay.get(x) for x in h] == ["TWIST_A", "TWIST_B", "TWIST_C"], lay)
    solve(); h2, st2 = outs()
    check("re-solve: all unchanged", st2 == ["unchanged"] * 3 and h2 == h, st2)
    setp("divisions", [GH_Integer(4), GH_Integer(12), GH_Integer(16)]); solve(); h3, st3 = outs()
    check("change only plate 2's divisions: only it rebuilt", st3 == ["unchanged", "updated", "unchanged"] and h3[0] == h[0] and h3[2] == h[2], st3)
    setp("layer", [GH_String("TWIST_A"), GH_String("TWIST_Z"), GH_String("TWIST_C")]); solve(); h4, st4 = outs()
    f4 = folds(); lay4 = {x: f4[x].get("layer") for x in h4 if x in f4}
    check("change only plate 2's layer: only it rebuilt, now on TWIST_Z", st4 == ["unchanged", "updated", "unchanged"] and lay4.get(h4[1]) == "TWIST_Z", (st4, lay4))
    setp("divisions", [GH_Integer(10)]); setp("layer", [GH_String("TWIST_ALL")]); solve(); h5, st5 = outs(); f5 = folds()
    lay5 = {x: f5[x].get("layer") for x in h5 if x in f5}
    check("one division value and one layer for all 3 plates", st5 == ["updated"] * 3 and len(set(f5[x]["folds"] for x in h5)) == 1 and all(lay5.get(x) == "TWIST_ALL" for x in h5), (st5, [f5[x]["folds"] for x in h5], lay5))
    setp("divisions", [GH_Integer(4), GH_Integer(8)]); solve()
    check("2 divisions for 3 plates: error, nothing changed", any("divisions must have 1 value or one per plate (3); got 2" in e for e in errs()) and len(folds()) == 3, errs())
    setp("divisions", [GH_Integer(10)]); setp("layer", [GH_String("A"), GH_String("B")]); solve()
    check("2 layers for 3 plates: error", any("layer must have 1 value or one per plate (3); got 2" in e for e in errs()), errs())
    setp("layer", [GH_String("bad<name>")]); solve()
    check("invalid layer name: rejected", any("not a valid layer name" in e for e in errs()), errs())
    setp("layer", []); solve(); h8, st8 = outs(); f8 = folds(); lay8 = {x: f8[x].get("layer") for x in h8 if x in f8}
    L("INFO no layer: %s %s" % (st8, lay8))
    check("layer not connected: plates rebuilt on the Advance Steel default layer (Plates, as before)", all(lay8.get(x) == "Plates" for x in h8) and len(h8) == 3, (st8, lay8))
    # 2026-11-27 (user chose option 1): no default Flatten on any input
    fl = [p.Name for p in tw.Params.Input if str(p.DataMapping) != "None"]
    check("no input flattened by default", not fl, fl)
    # tree data without Flatten (INFO only: measured behaviour, reported to the user)
    from Grasshopper.Kernel.Data import GH_Path
    for n in ("curveA", "curveB"):
        q = inp(n); q.PersistentData.Clear()
        src = A if n == "curveA" else B
        q.PersistentData.Append(src[0], GH_Path(0)); q.PersistentData.Append(src[1], GH_Path(1))
        q.ExpireSolution(False)
    setp("layer", []); setp("divisions", [GH_Integer(10)]); solve(); ht, stt = outs(); ft = folds()
    L("INFO tree 2 branches x 1 curve: outputs %s status %s, plates in AS %d" % (ht, stt, len(ft)))
    d.RemoveObject(tw, False); tw.RemovedFromDocument(d)
    check("delete component: plates removed", len(folds()) == 0, list(folds()))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

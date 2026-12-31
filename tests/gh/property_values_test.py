#! python 3
# Property.ByValues + Material.List / Coating.List / ModelRole.List (2026-11-22).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_propvalues_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Number, GH_Curve
    from Rhino.Geometry import Point3d, Polyline
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    errs = lambda c: [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def props(h): return rpc("props.read", handles=[h])[0]["values"]
    # ---- catalog lists
    ml = add(G.MaterialListParam()); cl = add(G.CoatingListParam()); rl = add(G.ModelRoleListParam())
    okm, okc, okr = ml.Reload(), cl.Reload(), rl.Reload()
    L("INFO lists: material %d (sel %s), coating %d (sel %s), role %d (sel %s)" % (ml.ListItems.Count, ml.Selected, cl.ListItems.Count, cl.Selected, rl.ListItems.Count, rl.Selected))
    check("Material.List loads > 100 items, default S355JR", okm and ml.ListItems.Count > 100 and ml.Selected == "S355JR", (ml.ListItems.Count, ml.Selected))
    check("Coating.List loads > 5 items, first is '-' (None)", okc and cl.ListItems.Count > 5 and cl.Selected == "-", (cl.ListItems.Count, cl.Selected))
    check("ModelRole.List loads > 50 items, default Beam (key Horizontal_Beam)", okr and rl.ListItems.Count > 50 and rl.Selected == "Horizontal_Beam", (rl.ListItems.Count, rl.Selected))
    check("select by value works, unknown value refused", ml.SelectValue("S275JR") and cl.SelectValue("1 layer Coating") and rl.SelectValue("Column") and not ml.SelectValue("NO_SUCH"), (ml.Selected, cl.Selected, rl.Selected))
    # ---- Property.ByValues -> beam
    pv = add(G.PropertyByValuesComponent())
    names = [pv.Params.Input[i].Name for i in range(pv.Params.Input.Count)]
    L("INFO inputs: %s" % names)
    check("11 named inputs in Naming-tab order", names == ["name", "singlePartPrefix", "singlePartNumber", "assemblyPrefix", "assemblyNumber", "material", "coating", "modelRole", "lotPhase", "commodity", "freeRemark"], names)
    vals = {"name": "BEAM-NAME", "singlePartPrefix": "p", "singlePartNumber": "101", "assemblyPrefix": "B", "assemblyNumber": "7", "lotPhase": "LOT1", "commodity": "COM-9", "freeRemark": "free text"}
    for i, n in enumerate(names):
        if n in vals: setp(pv, i, S(vals[n]))
    pv.Params.Input[5].AddSource(ml); pv.Params.Input[6].AddSource(cl); pv.Params.Input[7].AddSource(rl)
    beams0 = rpc("model.stats")["beams"]  # 1.0: relative, the AS may be shared with earlier tests
    bm = add(G.StraightBeamByPointsComponent())
    setp(bm, 0, [P(0, 0, 0)]); setp(bm, 1, [P(3000, 0, 0)]); setp(bm, 2, S(SEC))
    bm.Params.Input[6].AddSource(pv.Params.Output[0])
    d.NewSolution(False)
    po = outs(pv); L("INFO properties out: %s" % po)
    check("output is Name=Value list (11 entries)", len(po) == 11 and "Denotation=BEAM-NAME" in po and "Material=S275JR" in po and "Note=free text" in po, po)
    H = outs(bm); e = errs(bm)
    check("beam created with the properties, no error", len(H) == 1 and not e, (H, e))
    v = props(H[0]) if H else {}
    L("INFO read back: %s" % {k: v.get(k) for k in ["Denotation", "SinglePartPrefix", "SinglePartNumber", "MainPartPrefix", "MainPartNumber", "Material", "Coating", "Role", "Assembly", "ItemNumber", "Note"]})
    exp = {"Denotation": "BEAM-NAME", "SinglePartPrefix": "p", "SinglePartNumber": "101", "MainPartPrefix": "B", "MainPartNumber": "7", "Material": "S275JR", "Coating": "1 layer Coating", "Role": "Column", "Assembly": "LOT1", "ItemNumber": "COM-9", "Note": "free text"}
    bad = {k: (v.get(k), x) for k, x in exp.items() if v.get(k) != x}
    check("all 11 values read back from AS (assembly prefix/number via main part)", not bad, bad)
    # change the material in the drop-down -> beam updated in place
    ml.SelectValue("S355JR"); d.NewSolution(False)
    H2 = outs(bm); st = outs(bm, 1)
    # straight beams are replaced on any input change (new handle; existing Live Link behaviour)
    check("material changed in the list -> beam rebuilt with Material S355JR, still one beam", len(H2) == 1 and props(H2[0]).get("Material") == "S355JR" and rpc("model.stats")["beams"] - beams0 == 1, (H, H2, st))
    # empty input -> property removed from the list (AS keeps its value / default)
    setp(pv, 0, []); d.NewSolution(False)
    check("empty name input -> no Denotation entry", not any(x.startswith("Denotation=") for x in outs(pv)), outs(pv))
    # unknown role refused by the existing read-back check
    rl.SelectItem(0); d.NewSolution(False)
    L("INFO role '-' -> %s %s" % (outs(bm, 1), errs(bm)))
    # ---- plate
    pc = add(G.PlateByPolygonComponent())
    setp(pc, 0, [GH_Curve(Polyline([Point3d(0, 2000, 0), Point3d(400, 2000, 0), Point3d(400, 2400, 0), Point3d(0, 2400, 0), Point3d(0, 2000, 0)]).ToPolylineCurve())])
    setp(pc, 1, [GH_Number(12)]); pc.Params.Input[2].AddSource(pv.Params.Output[0])
    rl.SelectValue("Plate"); d.NewSolution(False)
    PH = outs(pc); pe = errs(pc)
    pvv = props(PH[0]) if PH else {}
    check("plate gets the same properties (material, role Plate, prefix, lot)", len(PH) == 1 and not pe and pvv.get("Material") == "S355JR" and pvv.get("Role") == "Plate" and pvv.get("SinglePartPrefix") == "p" and pvv.get("Assembly") == "LOT1", (PH, pe, pvv))
    # control characters refused
    setp(pv, 10, S("two\nlines")); d.NewSolution(False)
    check("multi-line value refused with a clear error", any("one line" in x for x in errs(pv)), errs(pv))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

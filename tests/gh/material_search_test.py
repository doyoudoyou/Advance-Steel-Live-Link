#! python 3
# Material.List search + SN400B (2026-12-07, user: "Material.List needs search; once I picked SN400B and got an error").
# Cause: GBR AstorBase keys of 27 JIS grades end with a space ('SN400B '); Property.ByValues trims the value, so the
# exact-key check refused 'SN400B'. Now accepted and written as the exact key.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_matsearch_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number
    from Rhino.Geometry import Point3d, Polyline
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
    def props(h): return rpc("props.read", handles=[h])[0]["values"]
    ml = add(G.MaterialListParam()); ok = ml.Reload()
    check("Material.List loaded", ok and ml.ListItems.Count > 100, ml.ListItems.Count)
    # ---- search
    check("Material.List uses the search drop-down", ml.Attributes.GetType().Name == "SearchableListAttributes", ml.Attributes.GetType().Name)
    names = lambda ix: [str(ml.ListItems[i].Name).strip() for i in ix]
    f1 = names(G.SearchableListAttributes.Filter(ml.ListItems, "sn400"))
    check("search 'sn400' (any case) -> SN400A/B/C", f1 == ["SN400A", "SN400B", "SN400C"], f1)
    f2 = names(G.SearchableListAttributes.Filter(ml.ListItems, "s355 jr"))
    check("two words 's355 jr' -> only names with both", len(f2) > 0 and all("S355" in x.upper() and "JR" in x.upper() for x in f2), f2)
    check("empty search -> all items", G.SearchableListAttributes.Filter(ml.ListItems, "  ").Count == ml.ListItems.Count)
    check("no match -> empty", G.SearchableListAttributes.Filter(ml.ListItems, "zz_no_such").Count == 0)
    # 2026-12-07 fix: only the arrow box opens the search list; the rest of the body is left to GH (drag / select)
    from System.Drawing import PointF
    ml.Attributes.Pivot = PointF(100, 100); ml.Attributes.ExpireLayout(); ml.Attributes.PerformLayout()
    bx = ml.Attributes.Bounds; br = ml.FirstSelectedItem.BoxRight
    arrow = PointF(br.X + br.Width / 2, br.Y + br.Height / 2); body = PointF(bx.X + 8, bx.Y + bx.Height / 2)
    check("arrow box opens the search list", G.SearchableListAttributes.OnArrow(ml, arrow), (str(bx), str(br)))
    check("body (left part) does not: object can be dragged", bx.Contains(body) and not br.Contains(body) and not G.SearchableListAttributes.OnArrow(ml, body), (str(bx), str(br)))
    bl = add(G.AsBlockListParam())
    check("AS.BlockList uses the same arrow-only rule (no item -> never)", not G.SearchableListAttributes.OnArrow(bl, body))
    cl = add(G.CoatingListParam()); rl = add(G.ModelRoleListParam())
    check("Coating.List / ModelRole.List use it too", cl.Attributes.GetType().Name == "SearchableListAttributes" and rl.Attributes.GetType().Name == "SearchableListAttributes")
    # ---- SN400B on a plate
    sk = [str(x.Expression).strip('"') for x in ml.ListItems if str(x.Expression).strip('"').strip() == "SN400B"]
    L("INFO SN400B key in the list: %s" % [repr(x) for x in sk])
    check("select SN400B", ml.SelectValue(sk[0]) if sk else False, sk)
    pv = add(G.PropertyByValuesComponent()); pv.Params.Input[5].AddSource(ml)
    pc = add(G.PlateByPolygonComponent())
    setp(pc, 0, [GH_Curve(Polyline([Point3d(0, 0, 0), Point3d(400, 0, 0), Point3d(400, 400, 0), Point3d(0, 400, 0), Point3d(0, 0, 0)]).ToPolylineCurve())])
    setp(pc, 1, [GH_Number(12)])
    pi = [i for i in range(pc.Params.Input.Count) if pc.Params.Input[i].Name == "properties"][0]
    pc.Params.Input[pi].AddSource(pv.Params.Output[0])
    d.NewSolution(False)
    H = outs(pc); e = errs(pc); L("INFO plate %s %s %s; props %s" % (H, outs(pc, 1), e, outs(pv)))
    check("plate with SN400B: created, no error", len(H) == 1 and not e, (H, e))
    m = props(H[0]).get("Material") if H else None
    L("INFO read back Material %r" % m)
    check("AS stores SN400B (catalog key)", m is not None and m.strip() == "SN400B", repr(m))
    # typed text without the space, Property.SetObjectProperty path
    sp = add(G.PropertySetObjectPropertyComponent())
    bm = add(G.StraightBeamByPointsComponent())
    setp(bm, 0, [GH_Point(Point3d(0, 2000, 0))]); setp(bm, 1, [GH_Point(Point3d(3000, 2000, 0))]); setp(bm, 2, [GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31")])
    d.NewSolution(False); bh = outs(bm)
    rpc("component.bake", componentId=bm.InstanceGuid.ToString("N")); d.RemoveObject(bm, False); bm.RemovedFromDocument(d)
    setp(sp, 0, [GH_String(bh[0])]); setp(sp, 1, [GH_String("Material=SM490YA")])
    sp.ExpireSolution(False); d.NewSolution(False)
    e2 = errs(sp); m2 = props(bh[0]).get("Material")
    L("INFO SetObjectProperty %s %s -> %r" % (outs(sp, 0), e2, m2))
    check("Property.SetObjectProperty Material=SM490YA (key 'SM490YA '): no error, stored", not e2 and m2 is not None and m2.strip() == "SM490YA", (e2, repr(m2)))
    # an unknown material is still refused
    setp(sp, 1, [GH_String("Material=NO_SUCH_STEEL")]); sp.ExpireSolution(False); d.NewSolution(False)
    check("unknown material still refused", any("not in the Advance Steel material list" in x for x in errs(sp)), errs(sp))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

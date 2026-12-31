#! python 3
# 1.0 known issue: Material / Coating / Role values are checked against the AstorBase lists before writing
# (AS itself stores any text). Wrong case -> hint with the right key; unknown -> refused; "-" and empty allowed.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_propcheck_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Point, GH_String
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def inp(c, name): return [p for p in c.Params.Input if p.NickName == name or p.Name == name][0]
    def setn(c, name, *vals):
        p = inp(c, name); p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
        p.ExpireSolution(False)
    def errs(c): return [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in c.RuntimeMessages(lv)]
    def beams(): return rpc("model.list", componentId=bm.InstanceGuid.ToString("N"))
    bm = add(G.StraightBeamByPointsComponent())
    bm.Params.Input[0].PersistentData.Append(GH_Point(Point3d(0, 0, 0))); bm.Params.Input[1].PersistentData.Append(GH_Point(Point3d(3000, 0, 0))); bm.Params.Input[2].PersistentData.Append(GH_String("Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"))
    def run(props):
        setn(bm, "properties", *[GH_String(x) for x in props]); bm.ExpireSolution(False); d.NewSolution(False)
        bl = beams(); return errs(bm), bl
    e, bl = run(["Material=S275JR", "Coating=Paint", "Role=Girder"])
    v = rpc("props.read", handles=[bl[0]["handle"]])[0]["values"] if len(bl) == 1 else {}
    check("valid Material / Coating / Role written", not e and v.get("Material") == "S275JR" and v.get("Coating") == "Paint" and v.get("Role") == "Girder", (e, v))
    h0 = bl[0]["handle"] if bl else None
    for props, frag, name in [(["Material=S999XX"], "not in the Advance Steel material list", "unknown material"),
                              (["Material=s275jr"], "did you mean 'S275JR'", "wrong case material: hint"),
                              (["Coating=ZINC"], "not in the Advance Steel coating list", "unknown coating"),
                              (["Role=Beam"], "not in the Advance Steel role list", "unknown role")]:
        e, bl = run(props)
        v = rpc("props.read", handles=[h0])[0]["values"] if h0 else {}
        check(name + " refused before writing, beam and its values unchanged", any(frag in x for x in e) and [b["handle"] for b in bl] == [h0] and v.get("Material") == "S275JR", (e, [b["handle"] for b in bl], v.get("Material")))
    e, bl = run(["Material=S355JR", "Coating=-"])
    v = rpc("props.read", handles=[bl[0]["handle"]])[0]["values"] if len(bl) == 1 else {}
    check("'-' (None) allowed", not e and v.get("Coating") == "-" and v.get("Material") == "S355JR", (e, v))
    # existing object (SetObjectProperty) uses the same check
    sp = add(G.PropertySetObjectPropertyComponent())
    setn(sp, "steelObject", GH_String(bl[0]["handle"])); setn(sp, "properties", GH_String("Material=Steel 42"))
    sp.ExpireSolution(False); d.NewSolution(False); e = errs(sp)
    check("SetObjectProperty: unknown material refused", any("not in the Advance Steel material list" in x for x in e), e)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# Joint.List: drop-down of joint names feeding Joint.ByInputs 'joint'.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, os
OUT = ASLL_TMP + "/gh_jlist_result.txt"
LIB = ASLL_LIB
GHF = ASLL_TMP + "/asll_run/jlist_roundtrip.gh"
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:400])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_DocumentIO, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Grasshopper.Kernel.Data import GH_Path
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)

    prox = [p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Name == "Joint.List"]
    check("Joint.List is in the AS Live Link > Joints tab with a 24 px icon",
          len(prox) == 1 and prox[0].Desc.Category == "AS Live Link" and prox[0].Desc.SubCategory == "Joints" and prox[0].CreateInstance().Icon_24x24.Width == 24,
          [(p.Desc.Category, p.Desc.SubCategory) for p in prox])

    srv = [j["rule"] for j in rpc("joints.catalog")["joints"]]
    cats = {}
    for j in rpc("joints.catalog")["joints"]: cats.setdefault(j["category"], []).append(j["rule"])
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    vl = add(G.JointListParam())
    items = [str(x.Expression).strip('"') for x in vl.ListItems]
    check("list = the joints Joint.Catalog returns, same order (read without AS)", items == srv and len(items) > 100, (len(items), len(srv)))
    check("drop-down mode, first joint selected", str(vl.ListMode) == "DropDown" and vl.SelectedRule == srv[0], (str(vl.ListMode), vl.SelectedRule))
    lab = [str(x.Name) for x in vl.ListItems if str(x.Expression).strip('"') == "ShearPlateNew"]
    check("item label shows rule and description", lab and lab[0].startswith("ShearPlateNew") and len(lab[0]) > len("ShearPlateNew"), lab)

    def val(p):
        p.ExpireSolution(False); p.CollectData(); p.ComputeData()
        return [str(x) for x in p.VolatileData.AllData(True)]
    check("select ShearPlateNew -> outputs the text ShearPlateNew", vl.SelectRule("ShearPlateNew") and val(vl) == ["ShearPlateNew"], val(vl))
    check("unknown name is refused, selection kept", (not vl.SelectRule("NoSuchJoint")) and vl.SelectedRule == "ShearPlateNew", vl.SelectedRule)

    cb = [c for c in cats if "ShearPlateNew" in cats[c]][0]
    vl.SetJointCategory(cb)
    items = [str(x.Expression).strip('"') for x in vl.ListItems]
    check("category filter '%s' lists only its joints, selection kept" % cb, items == cats[cb] and vl.SelectedRule == "ShearPlateNew", (len(items), len(cats[cb]), vl.SelectedRule))
    other = [c for c in cats if "ShearPlateNew" not in cats[c]][0]
    vl.SetJointCategory(other)
    check("switch to a category without it -> its first joint", vl.SelectedRule == cats[other][0], (other, vl.SelectedRule))
    vl.SetJointCategory(cb); vl.SelectRule("ShearPlateNew")

    # save / open keeps category + choice
    if os.path.exists(GHF): os.remove(GHF)
    io = GH_DocumentIO(d); io.SaveQuiet(GHF)
    io2 = GH_DocumentIO(); io2.Open(GHF)
    v2 = [o for o in io2.Document.Objects if isinstance(o, G.JointListParam)]
    check("save + reopen keeps category and joint", len(v2) == 1 and v2[0].JointCategory == cb and v2[0].SelectedRule == "ShearPlateNew" and len(v2[0].ListItems) == len(cats[cb]),
          [(o.JointCategory, o.SelectedRule, len(o.ListItems)) for o in v2])

    # drive Joint.ByInputs from the drop-down
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    bc = add(G.StraightBeamByPointsComponent())
    for i, v in enumerate([[GH_Point(Point3d(0, 0, 0)), GH_Point(Point3d(-3000, 3000, 0))], [GH_Point(Point3d(0, 3000, 0)), GH_Point(Point3d(-130, 3000, 0))], [GH_String(SEC)]]):
        bc.Params.Input[i].PersistentData.Clear()
        for x in v: bc.Params.Input[i].SetPersistentData(x)
    bc.ExpireSolution(False); bc.CollectData(); bc.ComputeData()
    bh = [str(x) for x in bc.Params.Output[0].VolatileData.AllData(True)]
    bc.BakeToAs(); d.RemoveObject(bc, False); bc.RemovedFromDocument(d)
    j = add(G.JointByInputsComponent())
    j.Params.Input[0].AddSource(vl)
    j.Params.Input[1].PersistentData.Clear()
    for h in bh: j.Params.Input[1].PersistentData.Append(GH_String(h), GH_Path(0))
    def solve():
        val(vl); j.ExpireSolution(False); j.CollectData(); j.ComputeData()
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in j.Params.Output], [str(m) for m in j.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    (jh, st), e = solve()
    r = rpc("joints.read", handles=jh) if jh else []
    check("drop-down ShearPlateNew -> Joint.ByInputs creates it", st == ["created"] and not e and r and r[0]["rule"] == "ShearPlateNew", (st, e, [x["rule"] for x in r]))
    # SelectRule expires the list with recompute (like a click in the drop-down), so the enabled document already
    # re-solves Joint.ByInputs; the explicit solve below then reports 'unchanged'. Check the model, not the status.
    vl.SetJointCategory(""); ok = vl.SelectRule("SingleSideEndPlate")
    (jh2, st), e = solve()
    r = rpc("joints.read", handles=jh2) if jh2 else []
    old = rpc("joints.read", handles=jh) if jh else []
    check("pick SingleSideEndPlate in the drop-down -> joint replaced (new handle, old joint gone)",
          ok and not e and r and r[0]["rule"] == "SingleSideEndPlate" and jh2 != jh and not [x for x in old if x.get("rule") == "ShearPlateNew"],
          (st, e, jh, jh2, [x["rule"] for x in r], [x.get("rule") for x in old]))
    d.RemoveObject(j, False); j.RemovedFromDocument(d)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

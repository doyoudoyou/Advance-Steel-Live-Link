#! python 3
# Phase 4.9c: Section.List on regions other than GBR. The runner sets the AS region (registry Content\Current)
# and ASLL_EXPECT_REGION before starting AS; this checks the catalog follows that region and its sections build beams.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, os, time, traceback
REG = os.environ.get("ASLL_EXPECT_REGION", "?")
OUT = ASLL_TMP + "/gh_secregion_result.txt"
LIB = ASLL_LIB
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
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEP = "#@\u00a7@#"
    t = rpc("sections.list")
    types = t["types"]; names = [x["name"] for x in types]
    L("INFO region %s database %s default %s types %d" % (t["region"], t["database"], t["default"], len(names)))
    check("catalog region is %s and reads %s's AstorProfiles" % (REG, REG), t["region"] == REG and ("\\%s\\STEEL\\DATA\\ASTORPROFILES.MDF" % REG) in t["database"].upper(), (t["region"], t["database"]))
    check("> 100 types, default type among them, no zzz", len(names) > 100 and t["default"].split(SEP)[0] in names and not any(n.lower().startswith("zzz") for n in names), (len(names), t["default"]))
    # sizes for a spread of shapes
    shapes = {}
    for x in types: shapes.setdefault(x["shape"], x["name"])
    bad = []; counts = {}
    for sh, nm in list(shapes.items())[:15]:
        try:
            n = len(rpc("sections.list", type=nm)["sections"]); counts[sh] = n
            if n == 0: bad.append(nm)
        except Exception as ex: bad.append(nm + ": " + str(ex)[:80])
    L("INFO sizes per shape %s" % counts)
    check("one type of each shape (%d shapes) lists sizes" % len(counts), not bad, bad)
    # Section.List on the canvas -> beam, default and two more sizes of the default type
    d = GH_Document(); d.Enabled = True
    vl = G.SectionListParam(); vl.CreateAttributes(); d.AddObject(vl, False)
    check("Section.List fills with the %s default" % REG, vl.SelectedSection == t["default"] and vl.ListItems.Count > 0, (vl.SectionType, vl.SelectedSection, vl.ListItems.Count))
    bc = G.StraightBeamByPointsComponent(); bc.CreateAttributes(); d.AddObject(bc, False)
    bc.Params.Input[0].SetPersistentData(GH_Point(Point3d(0, 0, 0))); bc.Params.Input[1].SetPersistentData(GH_Point(Point3d(3000, 0, 0)))
    bc.Params.Input[2].AddSource(vl)
    secs = [x["section"] for x in rpc("sections.list", type=vl.SectionType)["sections"]]
    picks = [t["default"]] + [s for s in (secs[0], secs[len(secs) // 2], secs[-1]) if s != t["default"]]
    for s in picks:
        ok = vl.SelectSection(s); vl.ExpireSolution(False); d.NewSolution(True)
        e = [str(m) for m in bc.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        r = rpc("model.list", componentId=bc.InstanceGuid.ToString("N"))
        got = r[0]["section"] if r else None
        check("beam with %s reads back the same section" % s.split(SEP)[1], ok and not e and got == s, (ok, e, got))
    # a type of another shape (first non-I shape with sizes)
    other = [nm for sh, nm in shapes.items() if sh != shapes.get("I") and counts.get(sh)]
    if other:
        ok = vl.SetSectionType(other[0]); vl.ExpireSolution(False); d.NewSolution(True)
        r = rpc("model.list", componentId=bc.InstanceGuid.ToString("N")); e = [str(m) for m in bc.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        check("switch type to %s -> beam rebuilt with it" % other[0], ok and not e and r and r[0]["section"].split(SEP)[0] == other[0], (ok, e, r and r[0]["section"]))
    d.RemoveObject(bc, False); time.sleep(0.5)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

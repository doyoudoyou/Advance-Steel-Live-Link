#! python 3
# Phase 4.9: Section.List drop-down -> section input of StraightBeam.ByStartPointEndPoint (headless Rhino + AS2027).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, os, time, traceback
OUT = ASLL_TMP + "/gh_seclist_result.txt"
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
    import Grasshopper
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel, GH_DocumentIO
    from Grasshopper.Kernel.Types import GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEP = "#@\u00a7@#"
    # server catalog
    t = rpc("sections.list")
    names = [x["name"] for x in t["types"]]
    check("database is the active region's AstorProfiles (GBR on this PC)", t["region"] == "GBR" and "\\GBR\\STEEL\\DATA\\ASTORPROFILES.MDF" in t["database"].upper(), (t["region"], t["database"]))
    L("INFO database %s, default %s, %d types" % (t["database"], t["default"], len(names)))
    check("sections.list types: > 500 types, default type among them, no zzz placeholders", len(names) > 500 and t["default"].split(SEP)[0] in names and not any(n.lower().startswith("zzz") for n in names), (len(names), t["default"]))
    ub = rpc("sections.list", type="Universal Beam BS EN10210-2 1990")["sections"]
    check("UK UB sizes: 72 rows, first UB127X76X13 (SortOrder), display UB127x76x13", len(ub) >= 70 and ub[0]["section"] == "Universal Beam BS EN10210-2 1990" + SEP + "UB127X76X13" and ub[0]["display"] == "UB127x76x13", (len(ub), ub[:2]))
    flt = rpc("sections.list", type="Universal Beam BS EN10210-2 1990", filter="305X165")["sections"]
    check("filter 305X165 -> 3 sizes", len(flt) == 3 and all("305X165" in x["section"] for x in flt), flt)
    try: rpc("sections.list", type="No Such Type"); check("unknown type refused", False)
    except Exception as ex: check("unknown type refused", "unknown section type" in str(ex), ex)
    # every type of the I shape group resolves at least one size (catches tables without SectionName)
    bad = []
    for x in [x for x in t["types"] if x["shape"] == "I"][:40]:
        try:
            if not rpc("sections.list", type=x["name"])["sections"]: bad.append(x["name"])
        except Exception as ex: bad.append(x["name"] + ": " + str(ex)[:60])
    check("40 I-shape types each list sizes", not bad, bad)

    d = GH_Document(); d.Enabled = True
    vl = G.SectionListParam(); vl.CreateAttributes(); d.AddObject(vl, False)
    check("dropped on canvas with AS connected -> filled with the AS default type, default section selected", vl.SectionType == t["default"].split(SEP)[0] and vl.SelectedSection == t["default"] and vl.ListItems.Count > 10, (vl.SectionType, vl.SelectedSection, vl.ListItems.Count))
    ok = vl.SetSectionType("Universal Beam BS EN10210-2 1990") and vl.SelectSection("Universal Beam BS EN10210-2 1990" + SEP + "UB305X165X40")
    check("switch to UK UB and pick UB305X165X40", ok and vl.SelectedSection.endswith("UB305X165X40") and vl.ListItems.Count == len(ub), (ok, vl.SelectedSection, vl.ListItems.Count))
    # 4.9b searchable type menu
    h1 = list(vl.FindTypes("UB 305")); h2 = list(vl.FindTypes("universal beam bs")); h3 = list(vl.FindTypes("CNS H")); h4 = list(vl.FindTypes("qqqzz"))
    L("INFO search UB 305 -> %s; 'universal beam bs' -> %s; 'CNS H' -> %s" % (h1[:5], h2[:5], h3[:8]))
    check("search: 'universal beam bs' finds UK UB; 'CNS H' finds CNS_H_New; nonsense finds nothing", "Universal Beam BS EN10210-2 1990" in h2 and "CNS_H_New" in h3 and not h4, (h2[:5], h3[:8]))
    from System.Windows.Forms import ToolStripDropDownMenu, ToolStripTextBox
    m = ToolStripDropDownMenu(); vl.AppendSectionMenu(m)
    root = [x for x in m.Items if str(x.Text).startswith("Section type")][0]
    boxes = [x for x in root.DropDownItems if isinstance(x, ToolStripTextBox)]
    n0 = root.DropDownItems.Count
    if boxes: boxes[0].Text = "CNS H"
    labels = [str(x.Text) for x in root.DropDownItems]
    check("menu: has a search box, typing 'CNS H' lists CNS_H_New and at most 40 types", len(boxes) == 1 and any(l.startswith("CNS_H_New") for l in labels) and len(labels) <= 45, (len(boxes), n0, len(labels), labels[:6]))
    ok = vl.PickType("CNS_H_New")
    m2 = ToolStripDropDownMenu(); vl.AppendSectionMenu(m2)
    root2 = [x for x in m2.Items if str(x.Text).startswith("Section type")][0]; l2 = [str(x.Text) for x in root2.DropDownItems]
    check("picked type shows under Recent with empty search, menu short", ok and "Recent" in l2 and any(l.startswith("CNS_H_New") for l in l2) and len(l2) < 20, l2)
    vl.SetSectionType("Universal Beam BS EN10210-2 1990", "Universal Beam BS EN10210-2 1990" + SEP + "UB305X165X40")
    bc = G.StraightBeamByPointsComponent(); bc.CreateAttributes(); d.AddObject(bc, False)
    bc.Params.Input[0].SetPersistentData(GH_Point(Point3d(0, 0, 0))); bc.Params.Input[1].SetPersistentData(GH_Point(Point3d(3000, 0, 0)))
    bc.Params.Input[2].AddSource(vl)
    d.NewSolution(False)
    st = [str(x) for x in bc.Params.Output[1].VolatileData.AllData(True)]; bh = [str(x) for x in bc.Params.Output[0].VolatileData.AllData(True)]
    e = [str(m) for m in bc.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    rows = rpc("model.list", componentId=bc.InstanceGuid.ToString("N"))
    check("beam created with the list's section", st == ["created"] and not e and rows and rows[0]["section"].endswith("UB305X165X40"), (st, e, rows and rows[0]["section"]))
    # change selection -> beam section updated
    vl.SelectSection("Universal Beam BS EN10210-2 1990" + SEP + "UB406X178X54"); d.NewSolution(False)
    rows = rpc("model.list", componentId=bc.InstanceGuid.ToString("N"))
    check("pick UB406X178X54 -> beam section follows", rows and rows[0]["section"].endswith("UB406X178X54"), rows and rows[0]["section"])
    # save + reopen keeps type and selection
    p = ASLL_TMP + "/seclist.gh"
    GH_DocumentIO(d).SaveQuiet(p)
    io = GH_DocumentIO(); io.Open(p); d2 = io.Document
    v2 = [o for o in d2.Objects if isinstance(o, G.SectionListParam)]
    check("save + reopen keeps type, items and selection", len(v2) == 1 and v2[0].SectionType == "Universal Beam BS EN10210-2 1990" and v2[0].SelectedSection.endswith("UB406X178X54") and v2[0].ListItems.Count == len(ub),
          [(o.SectionType, o.SelectedSection, o.ListItems.Count) for o in v2])
    d.RemoveObject(bc, False); time.sleep(0.5)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

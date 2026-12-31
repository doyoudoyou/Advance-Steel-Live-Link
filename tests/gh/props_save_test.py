#! python 3
# Properties survive save + a fresh AS session.
# PHASE "A": build straight/bent/poly beams and a plate with properties, QSAVE, record component GUIDs.
# PHASE "B" (new AS process on the saved DWG, new Rhino): re-create the components with the same
#   InstanceGuids and the same inputs -> expect "unchanged" and the properties read back from the DWG.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, os, time, traceback
PHASE = "A"
OUT = ASLL_TMP + "/gh_propssave_%s_result.txt" % PHASE
STATE = ASLL_TMP + "/props_save_state.json"
DWG = ASLL_TMP + "/asll_run/gh_GBR.dwg"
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
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    PROPS = {
        "beam":  ["Material=S355JR", "Note=straight note", "Coating=Paint", "Denotation=DB", "Assembly=ASM-B", "ItemNumber=B-1"],
        "bent":  ["Material=S355J2", "Note=bent note", "ItemNumber=C-2"],
        "poly":  ["Material=S235JR", "Note=poly note", "Assembly=ASM-P"],
        "plate": ["Material=S355JR", "Note=plate note", "Coating=1 layer Coating", "ItemNumber=P-4"],
    }
    def parse(lst): return {k: v for k, v in (x.split("=", 1) for x in lst)}
    sq = PolylineCurve(Polyline([Point3d(0, 6000, 0), Point3d(400, 6000, 0), Point3d(400, 6300, 0), Point3d(0, 6300, 0), Point3d(0, 6000, 0)]))
    pl = PolylineCurve(Polyline([Point3d(0, 4000, 0), Point3d(2000, 4000, 0), Point3d(2000, 5000, 0), Point3d(4000, 5000, 0)]))
    SPECS = [  # kind, factory, inputs (properties last)
        ("beam",  G.StraightBeamByPointsComponent, lambda: [[P(0, 0, 0)], [P(3000, 0, 0)], S(SEC), [], [], [], S(*PROPS["beam"])]),
        ("bent",  G.BentBeamComponent,             lambda: [[P(0, 2000, 0)], [P(1500, 2500, 0)], [P(3000, 2000, 0)], S(SEC), [], S(*PROPS["bent"])]),
        ("poly",  G.PolyBeamComponent,             lambda: [[GH_Curve(pl)], S(SEC), [], [], S(*PROPS["poly"])]),
        ("plate", G.PlateByPolygonComponent,       lambda: [[GH_Curve(sq)], [GH_Number(12.0)], S(*PROPS["plate"])]),
    ]
    state = json.load(open(STATE)) if PHASE == "B" else {}
    d = GH_Document(); d.Enabled = True
    comps = {}
    for kind, fac, inputs in SPECS:
        c = fac()
        if PHASE == "B": c.NewInstanceGuid(System.Guid(state[kind]["guid"]))
        c.CreateAttributes(); d.AddObject(c, False)
        for i, v in enumerate(inputs()):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        st = [str(x) for x in c.Params.Output[1].VolatileData.AllData(True)]
        hd = [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)]
        e = [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        comps[kind] = (c, st, hd, e)
        want = ["created"] if PHASE == "A" else ["unchanged"]
        detail = (st, hd, e) if PHASE == "A" else (st, hd, e, "phase A handle", state[kind]["handle"])
        ok = st == want and not e and (PHASE == "A" or hd == [state[kind]["handle"]])
        check("%s: status %s%s" % (kind, want[0], "" if PHASE == "A" else " and same handle as phase A"), ok, detail)

    fields = {"Material": "material", "Note": "note", "Coating": "coating", "Denotation": "denotation", "Assembly": "assembly", "ItemNumber": "itemNumber"}
    for kind, (c, st, hd, e) in comps.items():
        r = rpc("model.list", componentId=c.InstanceGuid.ToString("N"))
        exp = parse(PROPS[kind])
        got = {k: (r[0].get(f) if r else None) for k, f in fields.items() if k in exp}
        check("%s: properties read back (%s)" % (kind, "fresh session from DWG" if PHASE == "B" else "same session"), len(r) == 1 and got == exp and r[0]["kind"] == kind, (got, exp))

    if PHASE == "A":
        st0 = os.path.getmtime(DWG)
        rpc("doc.save")
        for i in range(30):
            time.sleep(1)
            if os.path.getmtime(DWG) > st0: break
        time.sleep(3)
        check("DWG saved (mtime changed)", os.path.getmtime(DWG) > st0, (st0, os.path.getmtime(DWG)))
        json.dump({k: {"guid": v[0].InstanceGuid.ToString("N"), "handle": v[2][0] if v[2] else None} for k, v in comps.items()}, open(STATE, "w"))
    else:
        stats = rpc("model.stats")
        L("model.stats " + json.dumps(stats))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

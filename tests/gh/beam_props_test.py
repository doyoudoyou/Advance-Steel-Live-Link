#! python 3
# StraightBeam optional properties input (Name=Value). Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_beamprops_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    bm = G.StraightBeamByPointsComponent(); bm.CreateAttributes(); d.AddObject(bm, False)
    cid = bm.InstanceGuid.ToString("N")
    def setp(*vals):
        for i, v in enumerate(vals):
            bm.Params.Input[i].PersistentData.Clear()
            for x in v: bm.Params.Input[i].SetPersistentData(x)
            bm.Params.Input[i].ExpireSolution(False)
    def solve():
        bm.ExpireSolution(False); bm.CollectData(); bm.ComputeData()
        return ([str(x) for x in bm.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in bm.Params.Output[0].VolatileData.AllData(True)],
                [m for m in bm.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    def listed():
        r = rpc("model.list", componentId=cid)
        for x in r:
            for k in ("volume", "length"):
                if x.get(k) is not None: x[k] = round(x[k], 2)
        return r
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    A = ([P(0, 0, 0)], [P(3000, 0, 0)], S(SEC))
    NOPROP = ([], [], [])

    setp(*A); st, hd, e = solve(); h0 = hd[0]
    r = listed()[0]
    check("no properties: AS defaults (Material S275JR, Note empty)", st == ["created"] and not e and r["material"] == "S275JR" and r["note"] == "", (st, e, r))
    st, hd, _ = solve(); check("re-solve unchanged", st == ["unchanged"] and hd == [h0], (st, hd))
    setp(*A, *NOPROP, S("Material=S355JR", "Note=first floor", "ItemNumber=B-12")); st, _, e = solve(); r = listed()[0]
    check("three properties -> updated, read back", st == ["updated"] and not e and r["material"] == "S355JR" and r["note"] == "first floor" and r["itemNumber"] == "B-12", (st, e, r))
    st, _, _ = solve(); check("re-solve unchanged", st == ["unchanged"], st)
    setp(*A, *NOPROP, S("note=lower case name works", "MATERIAL=S355JR", "Material=S355JR")); st, _, e = solve()
    check("duplicate property name rejected (case-insensitive)", len(e) == 1 and "twice" in e[0], e)
    setp(*A, *NOPROP, S("Note=changed", "Material=S355JR", "ItemNumber=B-12")); st, _, e = solve(); r = listed()[0]
    check("change one value -> updated", st == ["updated"] and not e and r["note"] == "changed", (st, e, r))
    setp(*A, *NOPROP, S("Note=a=b=c")); st, _, e = solve(); r = listed()[0]
    check("value may contain '=' (split on first)", not e and r["note"] == "a=b=c", (st, e, r))
    setp(*A, *NOPROP, S("Note=")); st, _, e = solve(); r = listed()[0]
    check("empty value accepted and read back", not e and r["note"] == "", (st, e, r))
    setp(*A, *NOPROP, S("Coating=Paint", "Denotation=D1", "Assembly=ASM-7")); st, _, e = solve(); r = listed()[0]
    check("Coating / Denotation / Assembly", not e and r["coating"] == "Paint" and r["denotation"] == "D1" and r["assembly"] == "ASM-7", (st, e, r))
    setp(*A, *NOPROP, []); st, _, e = solve(); r = listed()[0]
    check("clearing the input returns to AS defaults (rebuilt)", st == ["updated"] and not e and r["material"] == "S275JR" and r["coating"] == "CAS" and r["note"] == "", (st, e, r))
    before = (rpc("model.stats"), listed())
    for name, props, frag in [
        ("unsupported name", S("Colour=red"), "not supported"),
        ("no equals sign", S("Material"), "Name=Value"),
        ("control character in value", S("Note=line1\nline2"), "control characters"),
    ]:
        setp(*A, *NOPROP, props); _, _, e = solve(); check("rejected: " + name, len(e) == 1 and frag in e[0], e)
    after = (rpc("model.stats"), listed())
    check("rejections changed nothing", after == before, "" if after == before else "BEFORE=%s AFTER=%s" % (json.dumps(before)[:400], json.dumps(after)[:400]))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

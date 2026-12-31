#! python 3
# Phase 3.4b: Property.SetObjectProperty survives save / reopen.
# PHASE "A": existing beams (baked) 1 and 2; Set component S1 on beam 1 (Material, Note, UA2), S2 on beam 2 (ItemNumber);
#            save DWG, record GUIDs / handles / originals.
# PHASE "B" (new AS process on the saved DWG, new Rhino):
#   - props.read: values and ASLL_PROPS record survived (heldBy = S1 / S2 GUID, originals kept)
#   - re-create S2 with the same GUID and the same input -> "unchanged" (no rewrite)
#   - component.delete for S1's GUID (as the GH component would on deletion) -> originals restored
#   - re-created S2 deleted from the document -> originals restored
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
PHASE = "A"
OUT = ASLL_TMP + "/gh_propsreopen_%s_result.txt" % PHASE
STATE = ASLL_TMP + "/props_reopen_state.json"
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
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    S = lambda *a: [GH_String(x) for x in a]
    def rd(*hs): return {x["handle"]: x for x in rpc("props.read", handles=list(hs))}
    P1 = ("Material=S355JR", "Note=reopen test", "UserAttribute2=UA2-A")
    P2 = ("ItemNumber=R-42",)
    if PHASE == "A":
        bc = add(G.StraightBeamByPointsComponent())
        setp(bc, [GH_Point(Point3d(0, 0, 0)), GH_Point(Point3d(0, 1000, 0))], [GH_Point(Point3d(3000, 0, 0)), GH_Point(Point3d(3000, 1000, 0))], S(SEC))
        (bh, _), _ = solve(bc); bc.BakeToAs(); d.RemoveObject(bc, False); bc.RemovedFromDocument(d)
        orig = rd(*bh)
        s1 = add(G.PropertySetObjectPropertyComponent()); setp(s1, S(bh[0]), S(*P1)); (_, st1), e1 = solve(s1)
        s2 = add(G.PropertySetObjectPropertyComponent()); setp(s2, S(bh[1]), S(*P2)); (_, st2), e2 = solve(s2)
        r = rd(*bh)
        check("A: both Set components created, values read back", st1 == ["created"] and st2 == ["created"] and not e1 and not e2
              and r[bh[0]]["values"]["Material"] == "S355JR" and r[bh[1]]["values"]["ItemNumber"] == "R-42", (st1, st2, e1, e2))
        rpc("doc.save")
        json.dump({"beams": bh, "s1": s1.InstanceGuid.ToString("N"), "s2": s2.InstanceGuid.ToString("N"),
                   "orig": {h: orig[h]["values"] for h in bh}}, open(STATE, "w"))
        L("INFO saved; state written. originals beam1 Material=%s Note=%r UA2=%r ItemNumber=%r" % (orig[bh[0]]["values"]["Material"], orig[bh[0]]["values"]["Note"], orig[bh[0]]["values"]["UserAttribute2"], orig[bh[1]]["values"]["ItemNumber"]))
        # documents are dropped without deleting (Context Close) by the process exit
    else:
        st = json.load(open(STATE)); bh = st["beams"]; o = st["orig"]
        r = rd(*bh)
        check("B: values survived save / reopen (fresh AS session)", r[bh[0]]["values"]["Material"] == "S355JR" and r[bh[0]]["values"]["Note"] == "reopen test"
              and r[bh[0]]["values"]["UserAttribute2"] == "UA2-A" and r[bh[1]]["values"]["ItemNumber"] == "R-42", {h: r[h]["values"]["Material"] for h in bh})
        check("B: ASLL_PROPS record survived (held by the same component GUIDs, originals kept)",
              r[bh[0]]["heldBy"] == st["s1"] and r[bh[1]]["heldBy"] == st["s2"] and r[bh[0]]["originals"]["Material"] == o[bh[0]]["Material"]
              and r[bh[0]]["originals"]["Note"] == o[bh[0]]["Note"], (r[bh[0]]["heldBy"], r[bh[0]]["originals"]))
        s2 = add(G.PropertySetObjectPropertyComponent()); s2.NewInstanceGuid(System.Guid(st["s2"]))
        setp(s2, S(bh[1]), S(*P2)); (_, st2), e2 = solve(s2)
        check("B: re-created S2 (same GUID, same input) -> unchanged", st2 == ["unchanged"] and not e2, (st2, e2))
        res = rpc("component.delete", ComponentId=st["s1"]); r = rd(bh[0])
        check("B: component.delete for S1 -> beam 1 back to its pre-A values, record removed",
              res["deleted"] == 1 and r[bh[0]]["values"] == o[bh[0]] and r[bh[0]]["heldBy"] is None, ({k: v for k, v in r[bh[0]]["values"].items() if o[bh[0]][k] != v}, res))
        d.RemoveObject(s2, False); s2.RemovedFromDocument(d); r = rd(bh[1])
        check("B: delete re-created S2 from the document -> beam 2 restored", r[bh[1]]["values"] == o[bh[1]] and r[bh[1]]["heldBy"] is None, r[bh[1]]["values"]["ItemNumber"])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

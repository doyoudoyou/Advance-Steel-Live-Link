#! python 3
# Phase 3.4: Property.GetObjectProperties / Property.SetObjectProperty on existing (unlinked) objects.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_pex_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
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
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def rd(*hs): return {x["handle"]: x for x in rpc("props.read", handles=list(hs))}
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    # existing: 2 beams + plate (baked); linked beam (live component)
    tag0 = rpc("model.stats")["allTagged"]  # 1.0: relative, so the test also passes on an AS shared with earlier tests
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC)); (bh, _), _, _ = solve(bc)
    pc = add(G.PlateByPolygonComponent()); setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 3000, 0), Point3d(400, 3000, 0), Point3d(400, 3400, 0), Point3d(0, 3400, 0), Point3d(0, 3000, 0)])))], N(20)); (ph, _), _, _ = solve(pc)
    bake(bc); bake(pc)
    lc = add(G.StraightBeamByPointsComponent()); setp(lc, [P(0, 2000, 0)], [P(3000, 2000, 0)], S(SEC)); (lh, _), _, _ = solve(lc)
    r0 = rd(bh[0], bh[1], ph[0])
    L("INFO defaults " + json.dumps({h: {k: v for k, v in r0[h]["values"].items() if k in ("Material", "Coating", "Note", "UserAttribute1")} for h in r0}))

    # ---- Get
    g = add(G.PropertyGetObjectPropertiesComponent()); setp(g, S(bh[0], ph[0], "FFFFF"))
    outs, e, w = solve(g)
    check("GetObjectProperties: material for beam + plate, null + warning for a missing handle", outs[0][:2] == [r0[bh[0]]["values"]["Material"], r0[ph[0]]["values"]["Material"]] and any("FFFFF" in x for x in w), (outs[0], w))
    check("properties tree: 21 Name=Value per object (11 writable + 10 user attributes since test.11)", len(outs[7]) == 42 and "Material=" + r0[bh[0]]["values"]["Material"] in outs[7], len(outs[7]))

    # ---- Set
    s = add(G.PropertySetObjectPropertyComponent())
    setp(s, S(bh[0], ph[0]), S("Material=S355JR", "Note=from GH", "UserAttribute3=ASLL-UA3"))
    (h, st), e, _ = solve(s); r = rd(bh[0], ph[0], bh[1])
    check("set Material / Note / UserAttribute3 on beam + plate: created, read back", st == ["created", "created"] and not e and all(r[x]["values"]["Material"] == "S355JR" and r[x]["values"]["Note"] == "from GH" and r[x]["values"]["UserAttribute3"] == "ASLL-UA3" for x in (bh[0], ph[0])), (st, e))
    check("the other beam untouched; objects stay untagged (not linked)", r[bh[1]]["values"] == r0[bh[1]]["values"] and rpc("model.stats")["allTagged"] - tag0 == 1 and r[bh[0]]["linkedTo"] is None and r[bh[0]]["heldBy"] == s.InstanceGuid.ToString("N"), rpc("model.stats"))
    (h, st), e, _ = solve(s); check("re-solve unchanged", st == ["unchanged", "unchanged"], st)
    # change one value
    setp(s, S(bh[0], ph[0]), S("Material=S460", "Note=from GH", "UserAttribute3=ASLL-UA3")); (h, st), e, _ = solve(s); r = rd(bh[0])
    check("change Material: updated, originals remembered from before the first write", st == ["updated", "updated"] and r[bh[0]]["values"]["Material"] == "S460" and r[bh[0]]["originals"]["Material"] == r0[bh[0]]["values"]["Material"], (st, r[bh[0]]["originals"]))
    # drop a name -> that value is restored
    setp(s, S(bh[0], ph[0]), S("Material=S460", "UserAttribute3=ASLL-UA3")); (h, st), e, _ = solve(s); r = rd(bh[0])
    check("drop Note from the input: Note back to its original", r[bh[0]]["values"]["Note"] == r0[bh[0]]["values"]["Note"] and r[bh[0]]["values"]["Material"] == "S460", r[bh[0]]["values"]["Note"])
    # drop an object -> restored
    setp(s, S(bh[0]), S("Material=S460", "UserAttribute3=ASLL-UA3")); (h, st), e, _ = solve(s); r = rd(ph[0])
    check("drop the plate from steelObject: plate fully restored, no longer held", r[ph[0]]["values"] == r0[ph[0]]["values"] and r[ph[0]]["heldBy"] is None, r[ph[0]]["heldBy"])

    # ---- refusals (model unchanged)
    def snap(): return json.dumps(rd(bh[0], bh[1], ph[0], lh[0]), sort_keys=True)
    rj = add(G.PropertySetObjectPropertyComponent())
    for name, args, msg in [("object created by a Live Link component", (S(lh[0]), S("Note=x")), "owned by a Live Link component"),
                            ("object held by another property component", (S(bh[0]), S("Note=x")), "another Property.SetObjectProperty"),
                            ("unknown property name", (S(bh[1]), S("Colour=red")), "not supported"),
                            ("UserAttribute11", (S(bh[1]), S("UserAttribute11=x")), "not supported"),
                            ("missing handle in a batch (bh[1] valid)", (S(bh[1], "FFFFF"), S("Note=x")), "not in the model")]:
        before = snap(); setp(rj, *args); (h, st), e, _ = solve(rj)
        check("refuse: " + name, any(msg in x for x in e) and snap() == before, (e, "" if snap() == before else "MODEL CHANGED"))

    # ---- delete -> restore; bake -> keep
    d.RemoveObject(s, False); s.RemovedFromDocument(d); r = rd(bh[0])
    check("delete the component: beam values restored to the originals, no longer held", r[bh[0]]["values"] == r0[bh[0]]["values"] and r[bh[0]]["heldBy"] is None, {k: v for k, v in r[bh[0]]["values"].items() if r0[bh[0]]["values"][k] != v})
    s2 = add(G.PropertySetObjectPropertyComponent()); setp(s2, S(bh[1]), S("ItemNumber=B-17", "UserAttribute10=keep")); (h, st), e, _ = solve(s2)
    n = s2.BakeFromMenu(); r = rd(bh[1])
    check("Bake: values kept, not held, component locked", n == 1 and s2.Locked and r[bh[1]]["values"]["ItemNumber"] == "B-17" and r[bh[1]]["values"]["UserAttribute10"] == "keep" and r[bh[1]]["heldBy"] is None, (n, s2.Locked, r[bh[1]]["heldBy"]))
    d.RemoveObject(s2, False); s2.RemovedFromDocument(d); r = rd(bh[1])
    check("delete the baked component: values stay", r[bh[1]]["values"]["ItemNumber"] == "B-17", r[bh[1]]["values"]["ItemNumber"])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# J1: Joint.Catalog / Joint.ByInputs / Joint.Deconstruct / Joint.SetParameters (native AS joints).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_joint_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point
    from Grasshopper.Kernel.Data import GH_Path
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            prm = c.Params.Input[i]; prm.PersistentData.Clear()
            if isinstance(v, dict):
                for path, xs in v.items():
                    for x in xs: prm.PersistentData.Append(x, GH_Path(path))
            else:
                for x in v: prm.SetPersistentData(x)
            prm.ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def rd(*hs): return {x["handle"]: x for x in rpc("joints.read", handles=list(hs))}
    def prm(j, n): return next((p["value"] for p in j["parameters"] if p["name"] == n), None)
    def handles(): return set(rpc("debug.model.handles"))

    # Beams (baked, so the joint inputs are "existing" objects): girder along X at top of column-height,
    # two secondary beams framing into its web (fin plate pairs), one far-away beam.
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 0, 3000), P(1500, 150, 3000), P(4000, 0, 3000), P(5500, 150, 3000), P(9000, 5000, 3000)],
             [P(3000, 0, 3000), P(1500, 2500, 3000), P(7000, 0, 3000), P(5500, 2500, 3000), P(9000, 8000, 3000)], S(SEC))
    (bh, st), e, _ = solve(bc)
    check("beams created", len(bh) == 5 and not e, (st, e))
    bake(bc)
    G1, B1, G2, B2, FAR = bh

    # ---- Catalog
    cat = add(G.JointCatalogComponent()); setp(cat, S("fin plate"))
    outs, e, w = solve(cat)
    check("Joint.Catalog filter 'fin plate' -> ShearPlateNew, selection 1. Beam, 2. Beam", "ShearPlateNew" in outs[0] and any("1. Beam, 2. Beam" in s for s in outs[2]), (outs[0], outs[2]))
    cat2 = add(G.JointCatalogComponent()); outs2, _, _ = solve(cat2)
    check("Joint.Catalog unfiltered: >= 150 joints", len(outs2[0]) >= 150, len(outs2[0]))

    # ---- ByInputs: two fin plates, PlateThickness 12
    j = add(G.JointByInputsComponent())
    setp(j, S("ShearPlateNew"), {0: S(G1, B1), 1: S(G2, B2)}, S("PlateThickness 12"))
    (jh, st), e, _ = solve(j)
    check("ByInputs: 2 joints created", st == ["created", "created"] and not e, (st, e))
    r = rd(*jh)
    check("joints read back: ShearPlateNew, inputs in order, PlateThickness 12, created objects present",
          all(r[h]["rule"] == "ShearPlateNew" and prm(r[h], "PlateThickness") == "12" and len(r[h]["created"]) >= 5 for h in jh)
          and r[jh[0]]["inputs"] == [G1, B1] and r[jh[1]]["inputs"] == [G2, B2], {h: (r[h]["inputs"], prm(r[h], "PlateThickness"), len(r[h]["created"])) for h in jh})
    created0 = set(r[jh[0]]["created"]) | set(r[jh[1]]["created"])
    (jh2, st), e, _ = solve(j)
    check("re-solve: unchanged", st == ["unchanged", "unchanged"], st)

    # ---- parameter change -> in place (handle kept), created objects rebuilt
    setp(j, S("ShearPlateNew"), {0: S(G1, B1), 1: S(G2, B2)}, S("PlateThickness=15;BoltsDiameter 16"))
    (jh3, st), e, _ = solve(j); r = rd(*jh3)
    check("parameter change: updated in place (same joint handles), t15, bolt dia 16", st == ["updated", "updated"] and jh3 == jh and all(prm(r[h], "PlateThickness") == "15" and prm(r[h], "BoltsDiameter") == "16" for h in jh3), (st, jh3, jh))
    created1 = set(r[jh3[0]]["created"]) | set(r[jh3[1]]["created"])
    check("rebuild: created objects have new handles, the old ones are gone", not (created0 & created1) and not (created0 & handles()), len(created0 & handles()))

    # ---- rejections (whole batch, model unchanged)
    before = handles()
    def rej(name, rule, tree, pl, expect):
        setp(j, S(*rule), tree, S(*pl)); (_, st2), e2, _ = solve(j)
        msg = " ".join(str(x) for x in e2)
        check("reject " + name, any(expect in str(x) for x in e2) and handles() == before and set(rd(*jh).keys()) == set(jh), (st2, msg[:250]))
    rej("unknown joint name", ["ShearPlateNEW"], {0: S(G1, B1), 1: S(G2, B2)}, ["PlateThickness 15"], "did you mean")
    rej("wrong input count", ["ShearPlateNew"], {0: S(G1), 1: S(G2, B2)}, ["PlateThickness 15"], "takes 2 input")
    rej("members that do not meet (Advance Steel itself would build it)", ["ShearPlateNew"], {0: S(G1, B1), 1: S(G2, FAR)}, ["PlateThickness 15"], "do not meet")
    rej("unknown parameter name", ["ShearPlateNew"], {0: S(G1, B1), 1: S(G2, B2)}, ["platethickness 15"], "has no parameter")
    rej("text for a number", ["ShearPlateNew"], {0: S(G1, B1), 1: S(G2, B2)}, ["PlateThickness thick"], "needs a number")
    rej("same members twice", ["ShearPlateNew"], {0: S(G1, B1), 1: S(B1, G1)}, ["PlateThickness 15"], "same objects")
    r = rd(*jh)
    check("after rejections: joints still t15", all(prm(r[h], "PlateThickness") == "15" for h in jh), [prm(r[h], "PlateThickness") for h in jh])

    # ---- Deconstruct (all joints)
    dc = add(G.JointDeconstructComponent()); outs, e, w = solve(dc)
    check("Deconstruct (no input): both joints, names, 144 parameters each, owner = ByInputs", sorted(outs[0]) == sorted(jh) and outs[1] == ["ShearPlateNew"] * 2 and len(outs[4]) == 288 and set(outs[6]) == {j.InstanceGuid.ToString("N")}, (outs[0], outs[1], len(outs[4]), outs[6]))
    check("Deconstruct parameters contain 'PlateThickness 15'", "PlateThickness 15" in outs[4], [x for x in outs[4] if x.startswith("PlateThickness")])

    # ---- drop a joint from the input -> deleted with its created objects
    r = rd(jh[1]); gone = set(r[jh[1]]["created"]) | {jh[1]}
    setp(j, S("ShearPlateNew"), {0: S(G1, B1)}, S("PlateThickness=15;BoltsDiameter 16"))
    (jh4, st), e, _ = solve(j)
    check("drop branch 1: joint and its created objects deleted, beams kept", jh4 == [jh[0]] and not (gone & handles()) and {G2, B2} <= handles(), (st, gone & handles()))

    # ---- Bake joint 0 -> unlinked; then SetParameters on it (existing joint)
    bake(j)
    js = add(G.JointSetParametersComponent()); setp(js, S(jh[0]), S("PlateThickness 20"))
    (sh, st), e, _ = solve(js); r = rd(jh[0])
    check("SetParameters on baked joint: t20, heldBy = SetParameters", st == ["created"] and not e and prm(r[jh[0]], "PlateThickness") == "20" and r[jh[0]]["heldBy"] == js.InstanceGuid.ToString("N"), (st, e, prm(r[jh[0]], "PlateThickness")))
    setp(js, S(jh[0]), S("PlateThickness 999abc")); (_, st), e, _ = solve(js); r = rd(jh[0])
    check("SetParameters bad value rejected, joint stays t20", any("needs a number" in str(x) for x in e) and prm(r[jh[0]], "PlateThickness") == "20", (st, e))
    setp(js, S(jh[0]), S("PlateThickness 20"))
    solve(js)
    d.RemoveObject(js, False); js.RemovedFromDocument(d); r = rd(jh[0])
    check("delete SetParameters: original value 15 restored, joint kept", prm(r[jh[0]], "PlateThickness") == "15" and r[jh[0]]["heldBy"] is None, prm(r[jh[0]], "PlateThickness"))

    # ---- new ByInputs + delete component -> joints + created objects removed
    j2 = add(G.JointByInputsComponent()); setp(j2, S("ShearPlateNew"), {0: S(G2, B2)}, S())
    (h5, st), e, _ = solve(j2); r = rd(*h5)
    check("defaults (no parameters): created, PlateThickness = AS default 10", st == ["created"] and prm(r[h5[0]], "PlateThickness") == "10", (st, e, prm(r[h5[0]], "PlateThickness") if h5 else None))
    gone = set(r[h5[0]]["created"]) | {h5[0]}
    d.RemoveObject(j2, False); j2.RemovedFromDocument(d)
    check("delete ByInputs component: joint + created objects removed, beams kept", not (gone & handles()) and {G2, B2} <= handles(), gone & handles())

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

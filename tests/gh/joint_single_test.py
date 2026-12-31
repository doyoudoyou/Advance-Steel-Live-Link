#! python 3
# J2: single-input joints (BasePlate on a column, CapPlate on a beam end) through Joint.ByInputs + point.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_jsingle_result.txt"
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
        return [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output], [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def rd(*hs): return {x["handle"]: x for x in rpc("joints.read", handles=list(hs))}
    def handles(): return set(rpc("debug.model.handles"))
    def plates_z(j):
        # z range of the joint's plates, from model.list-free path: use joints.read created + debug body via props? use model.handles count only
        return None

    # column 0..3000 vertical, column drawn top-down (start at top) to test "lower end" default, beam horizontal
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 0, 3000), P(3000, 0, 0), P(6000, 0, 3000), P(9000, 0, 1000)], [P(0, 0, 0), P(3000, 0, 3000), P(9000, 0, 3000), P(12000, 0, 1000)], S(SEC))
    (bh, st), e = solve(bc)
    check("members created", len(bh) == 4 and not e, (st, e))
    bake(bc)
    C1, C2, B1, B2 = bh

    j = add(G.JointByInputsComponent())
    # C1 drawn top-down: default end must be its lower end (z 0); C2 drawn bottom-up
    setp(j, S("BasePlate"), {0: S(C1), 1: S(C2)}, S(), [])
    (jh, st), e = solve(j)
    r = rd(*jh) if jh else {}
    check("BasePlate x2 (no point): created", st == ["created", "created"] and not e, (st, e))
    ok = all(r[h]["rule"] == "BasePlate" and len(r[h]["created"]) >= 2 for h in jh) if jh else False
    check("BasePlate read back with created objects", ok, {h: (r[h]["rule"], len(r[h]["created"])) for h in jh})
    pb = {x["handle"]: x for x in rpc("joints.read", handles=jh)}
    L("INFO BasePlate params PlateThickness? " + str([[p for p in pb[h]["parameters"] if "Thick" in p["name"]][:4] for h in jh]))
    (_, st), e = solve(j)
    check("re-solve unchanged", st == ["unchanged", "unchanged"], st)

    # rejections
    before = handles()
    # BasePlate ignores the end (J2 first run: plate stayed at the bottom) -> a point is refused up front
    setp(j, S("BasePlate"), {0: S(C1), 1: S(C2)}, S(), [P(0, 0, -100), P(3000, 0, 3100)])
    (_, st), e = solve(j)
    check("reject point on a column-base joint (BasePlate), model unchanged", any("column-base joint" in x for x in e) and handles() == before, e)
    setp(j, S("ShearPlateNew"), {0: S(B1, C2)}, S(), [P(0, 0, 0)])
    (_, st), e = solve(j)
    check("reject point on a 2-input joint (model unchanged)", any("only for single-input" in x for x in e) and handles() == before, e)
    setp(j, S("BasePlate"), {0: S(C1, C2)}, S(), [])
    (_, st), e = solve(j)
    check("reject BasePlate with 2 inputs", any("takes 1 input" in x for x in e) and handles() == before, e)

    # CapPlate on beam end, chosen by point: start end (x 6000) then the other end (x 9000) -> rebuilt
    j2 = add(G.JointByInputsComponent())
    setp(j2, S("CapPlate"), {0: S(B1)}, S(), [P(5900, 0, 3000)])
    (ch, st), e = solve(j2); r = rd(*ch) if ch else {}
    check("CapPlate at the x 6000 end: created", st == ["created"] and not e and r[ch[0]]["rule"] == "CapPlate", (st, e))
    setp(j2, S("CapPlate"), {0: S(B1)}, S(), [P(9100, 0, 3000)])
    (ch2, st), e = solve(j2)
    check("point to the x 9000 end: rebuilt there (plates near the end check passed)", st == ["updated"] and not e, (st, e))
    setp(j, S("BasePlate"), {0: S(C1)}, S(), [])
    (jh3, st), e = solve(j)
    r = rd(*(jh3 + ch2))
    check("drop C2: one base plate left", st == ["unchanged"] and not e, (st, e))
    d.RemoveObject(j2, False); j2.RemovedFromDocument(d)

    # delete component -> joints and created objects removed, members kept
    gone = set()
    for h in jh3: gone |= set(r[h]["created"]) | {h}
    d.RemoveObject(j, False); j.RemovedFromDocument(d)
    check("delete component: joints + created objects removed, members kept", not (gone & handles()) and {C1, C2, B1, B2} <= handles(), gone & handles())

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

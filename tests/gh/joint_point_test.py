#! python 3
# J4: joints that ask for a point (Stiffener "1. Beam, 2. Point") through Joint.ByInputs 'point'.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_jpoint_result.txt"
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
    def rd(*hs): return {x["handle"]: x for x in rpc("joints.read", handles=list(hs))}
    def handles(): return set(rpc("debug.model.handles"))
    def platex(h):
        """x of the centre of the created plates' bodies (debug read of plate geometry via model.list is not available; use joints.read created + plates.read)"""
        return None

    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 0, 0), P(0, 3000, 0)], [P(4000, 0, 0), P(4000, 3000, 0)], S(SEC))
    (bh, st), e = solve(bc)
    check("two beams created", len(bh) == 2 and not e, (st, e))
    B1, B2 = bh
    bc.BakeToAs(); d.RemoveObject(bc, False); bc.RemovedFromDocument(d)

    j = add(G.JointByInputsComponent())
    setp(j, S("Stiffener"), {0: S(B1), 1: S(B2)}, S(), [P(1000, 0, 0), P(3000, 3000, 0)])
    (jh, st), e = solve(j); r = rd(*jh) if jh else {}
    check("Stiffener on two beams at x 1000 / x 3000: created", st == ["created", "created"] and not e, (st, e))
    check("read back: rule, beam input, one point object each, plates created",
          len(jh) == 2 and all(r[h]["rule"] == "Stiffener" and len(r[h]["points"]) == 1 and "Plate" in r[h]["createdTypes"] for h in jh)
          and r[jh[0]]["inputs"] == [B1] and r[jh[1]]["inputs"] == [B2],
          {h: (r[h]["rule"], r[h]["inputs"], r[h]["points"], r[h]["createdTypes"]) for h in jh})
    pts1 = set(p for h in jh for p in r[h]["points"])
    check("point objects are in the model", pts1 <= handles(), pts1 - handles())
    (_, st), e = solve(j)
    check("re-solve unchanged", st == ["unchanged", "unchanged"], st)

    # move the first stiffener: rebuilt at the new point; old point object gone
    setp(j, S("Stiffener"), {0: S(B1), 1: S(B2)}, S(), [P(2500, 0, 0), P(3000, 3000, 0)])
    (jh2, st), e = solve(j); r2 = rd(*jh2) if jh2 else {}
    check("move point 1 to x 2500: joint 0 rebuilt, joint 1 unchanged", st == ["updated", "unchanged"] and not e and jh2[1] == jh[1], (st, e))
    check("old point object of joint 0 removed", not (set(r[jh[0]]["points"]) & handles()) and set(r2[jh2[0]]["points"]) <= handles(),
          (r[jh[0]]["points"], r2[jh2[0]]["points"]))

    # parameter on a point joint
    pn = [p["name"] for p in r2[jh2[0]]["parameters"]]
    dbl = [p for p in r2[jh2[0]]["parameters"] if p["type"] == "Double" and "hick" in p["name"]]
    L("INFO Stiffener params %d, thickness-like: %s" % (len(pn), [(p["name"], p["value"]) for p in dbl]))
    if dbl:
        nm = dbl[0]["name"]; nv = str(float(dbl[0]["value"]) + 5)
        setp(j, S("Stiffener"), {0: S(B1), 1: S(B2)}, S("%s %s" % (nm, nv)), [P(2500, 0, 0), P(3000, 3000, 0)])
        (jh3, st), e = solve(j); r3 = rd(*jh3) if jh3 else {}
        check("parameter %s -> %s on both, in place (handles kept)" % (nm, nv),
              st == ["updated", "updated"] and not e and jh3 == jh2 and all([float(p["value"]) for p in r3[h]["parameters"] if p["name"] == nm] == [float(nv)] for h in jh3),
              (st, e, {h: [p["value"] for p in r3[h]["parameters"] if p["name"] == nm] for h in jh3}))
    else:
        check("Stiffener has a thickness parameter", False, pn[:40])

    before = handles()
    def rej(name, rule, tree, pts, expect):
        setp(j, S(*rule), tree, S(), pts); (_, st2), e2 = solve(j)
        check("reject " + name, any(expect in x for x in e2) and handles() == before, (st2, e2))
    rej("Stiffener without a point (AS would hang)", ["Stiffener"], {0: S(B1), 1: S(B2)}, [], "needs a point")
    rej("point 900 mm off the beam", ["Stiffener"], {0: S(B1), 1: S(B2)}, [P(2500, 900, 0), P(3000, 3000, 0)], "system line")
    rej("point beyond the beam end", ["Stiffener"], {0: S(B1), 1: S(B2)}, [P(4500, 0, 0), P(3000, 3000, 0)], "beyond the ends")
    rej("two-point joint (TensionRods) not supported yet", ["TensionRods"], {0: S(B1, B2)}, [P(0, 0, 0)], "at most one point")

    gone = set()
    for h in jh2: gone |= set(r2[h]["created"]) | set(r2[h]["points"]) | {h}
    d.RemoveObject(j, False); j.RemovedFromDocument(d)
    left = gone & handles()
    check("delete component: joints, created objects and point objects removed; beams kept", not left and {B1, B2} <= handles(), left)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# J3: joints with a PLATE input through Joint.ByInputs (BracingToPlate with a base plate, SinglePurlinPlate on a plate).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_jplate_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number
    from Grasshopper.Kernel.Data import GH_Path
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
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
    def rect(x0, y0, x1, y1, z):
        return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, z), Point3d(x1, y0, z), Point3d(x1, y1, z), Point3d(x0, y1, z), Point3d(x0, y0, z)])))
    def bake(c): c.BakeToAs(); d.RemoveObject(c, False); c.RemovedFromDocument(d)
    def rd(*hs): return {x["handle"]: x for x in rpc("joints.read", handles=list(hs))}
    def handles(): return set(rpc("debug.model.handles"))

    # members (as in probe debug.joints.plate): column, diagonal, base plate under the column; rafter plate + purlin; far plate
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 0, 0), P(150, 0, 150), P(9500, -1500, 3127)], [P(0, 0, 4000), P(3000, 0, 3000), P(9500, 1500, 3127)], S(SEC))
    (bh, st), e = solve(bc)
    check("beams created", len(bh) == 3 and not e, (st, e))
    COL, DIA, PUR = bh
    pc = add(G.PlateByPolygonComponent())
    setp(pc, [rect(-250, -250, 250, 250, -20), rect(8000, -75, 11000, 75, 2990), rect(20000, 20000, 20500, 20500, 0)], [GH_Number(20), GH_Number(10), GH_Number(20)])
    (ph, st), e = solve(pc)
    check("plates created", len(ph) == 3 and not e, (st, e))
    BASE, RAF, FAR = ph
    bake(bc); bake(pc)

    j = add(G.JointByInputsComponent())
    setp(j, S("BracingToPlate", "SinglePurlinPlate"), {0: S(COL, BASE, DIA), 1: S(RAF, PUR)}, S(), [])
    (jh, st), e = solve(j); r = rd(*jh) if jh else {}
    check("BracingToPlate (base plate) + SinglePurlinPlate (plate): created", st == ["created", "created"] and not e, (st, e))
    check("read back: rules, inputs in order (plate included), created objects",
          len(jh) == 2 and r[jh[0]]["rule"] == "BracingToPlate" and r[jh[0]]["inputs"] == [COL, BASE, DIA] and len(r[jh[0]]["created"]) >= 3
          and r[jh[1]]["rule"] == "SinglePurlinPlate" and r[jh[1]]["inputs"] == [RAF, PUR] and len(r[jh[1]]["created"]) >= 3,
          {h: (r[h]["rule"], r[h]["inputs"], len(r[h]["created"])) for h in jh})
    (_, st), e = solve(j)
    check("re-solve unchanged", st == ["unchanged", "unchanged"], st)

    before = handles()
    def rej(name, rule, tree, expect):
        setp(j, S(*rule), tree, S(), []); (_, st2), e2 = solve(j)
        check("reject " + name, any(expect in x for x in e2) and handles() == before, (st2, e2))
    rej("plate for a joint that takes no plate (ShearPlateNew)", ["BracingToPlate", "ShearPlateNew"], {0: S(COL, BASE, DIA), 1: S(RAF, PUR)}, "takes no plate")
    rej("plate that does not meet the column (far plate)", ["BracingToPlate", "SinglePurlinPlate"], {0: S(COL, FAR, DIA), 1: S(RAF, PUR)}, "do not meet")
    rej("purlin far from the plate", ["BracingToPlate", "SinglePurlinPlate"], {0: S(COL, BASE, DIA), 1: S(FAR, PUR)}, "do not meet")

    gone = set()
    for h in jh: gone |= set(r[h]["created"]) | {h}
    d.RemoveObject(j, False); j.RemovedFromDocument(d)
    check("delete component: joints + created objects removed, members kept", not (gone & handles()) and {COL, DIA, PUR, BASE, RAF, FAR} <= handles(), gone & handles())

    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# Phase A: bolt pattern through a beam web, then save the DWG. Phase B (separate AS session) is checked by asdump.ps1.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_boltbeam_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Number, GH_Integer, GH_Plane, GH_String, GH_Point
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    bm = G.StraightBeamByPointsComponent()
    bm.CreateAttributes(); d.AddObject(bm, False)
    bc = G.RectangularBoltPatternComponent(); bc.CreateAttributes(); d.AddObject(bc, False)
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    setp(bm, [GH_Point(Point3d(0, 0, 0))], [GH_Point(Point3d(3000, 0, 0))], [GH_String(SEC)])
    st, hd, e = solve(bm)
    check("beam created", st == ["created"] and not e, (st, e))
    bh = hd[0]
    # plane with normal along -Y (x-axis X, y-axis Z): bolts run across the web
    pl = Plane(Point3d(1500, 0, 0), Vector3d(1, 0, 0), Vector3d(0, 0, 1))
    setp(bc, [GH_Plane(pl)], [GH_Integer(2)], [GH_Integer(2)], [GH_Number(100)], [GH_Number(60)], [GH_Number(16)], [GH_String(bh)], [GH_String("inShop")])
    st, hd2, e = solve(bc)
    check("bolts connected to beam -> created", st == ["created"] and not e, (st, e))
    lst = rpc("model.list")
    beam = [x for x in lst if x["kind"] == "beam"]
    check("beam has 4 holes", len(beam) == 1 and beam[0]["holes"] == 4, beam)
    # not tagged-bolt-only check: bolt reads back
    bolt = [x for x in lst if x["kind"] == "boltrect"]
    check("bolt pattern present with Nx=Ny=2", len(bolt) == 1 and bolt[0]["nx"] == 2 and bolt[0]["ny"] == 2, bolt)
    L("BEAMHANDLE " + bh + " BOLTHANDLE " + hd2[0])
    rpc("doc.save")
    time.sleep(8)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0]))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

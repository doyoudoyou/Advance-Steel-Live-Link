#! python 3
# AS.UCS .
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math, os
OUT = ASLL_TMP + "/gh_asucs_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:600])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_DocumentIO, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Number
    from Rhino.Geometry import Point3d, Vector3d, Plane
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    def plane(c):
        v = list(c.Params.Output[0].VolatileData.AllData(True)); return v[0].Value if v else None
    near = lambda a, b, t=1e-6: all(abs(x - y) < t for x, y in zip(a, b))
    P3 = lambda p: [p.X, p.Y, p.Z]
    c30, s30 = math.cos(math.radians(30)), math.sin(math.radians(30))
    U1 = dict(origin=[1000, 2000, 500], xAxis=[c30, s30, 0], yAxis=[-s30, c30, 0])
    U2 = dict(origin=[0, 0, 3000], xAxis=[1, 0, 0], yAxis=[0, 0, 1])
    rpc("debug.setucs", **U1); r = rpc("cad.ucs")
    check("cad.ucs reads the UCS just set", near(r["origin"], U1["origin"]) and near(r["xAxis"], U1["xAxis"]) and near(r["yAxis"], U1["yAxis"]), r)
    uc = add(G.AsUcsComponent()); uc.ExpireSolution(False); d.NewSolution(False); p1 = plane(uc)
    L("INFO plane %s message %s" % (p1, uc.Message))
    check("placed: captures the current UCS (origin, X, Y, Z)", p1 is not None and near(P3(p1.Origin), U1["origin"]) and near(P3(p1.XAxis), U1["xAxis"]) and near(P3(p1.YAxis), U1["yAxis"]) and near(P3(p1.ZAxis), [0, 0, 1]), p1)
    nml = [x.Value for x in uc.Params.Output[2].VolatileData.AllData(True)]
    check("normal output (Nml) = UCS Z axis", [p.Name for p in uc.Params.Output] == ["plane", "name", "normal"] and len(nml) == 1 and near(P3(nml[0]), [0, 0, 1]), ([p.Name for p in uc.Params.Output], nml))
    rpc("debug.setucs", **U2); uc.ExpireSolution(False); d.NewSolution(False); p2 = plane(uc)
    check("AS UCS changed + recompute: plane unchanged", near(P3(p2.Origin), U1["origin"]) and near(P3(p2.XAxis), U1["xAxis"]), p2)
    # used as a working plane: a rectangular plate on it lies in that UCS
    pl = add(G.PlateByRectangularByCSComponent()); pl.Params.Input[0].AddSource(uc.Params.Output[0])
    nm = lambda n: [x for x in pl.Params.Input if x.Name == n][0]
    for n, v in (("length", 800), ("width", 400), ("thickness", 10)): setp(pl, pl.Params.Input.IndexOf(nm(n)), [GH_Number(v)])
    pl.ExpireSolution(False); d.NewSolution(False)
    h = [str(x) for x in pl.Params.Output[0].VolatileData.AllData(True)]
    ep = rpc("extract.plates", handles=h)[0]
    c = ep["contour"]; e0 = [c[1][i] - c[0][i] for i in range(3)]; ln = math.sqrt(sum(v * v for v in e0)); ctr = [sum(q[i] for q in c) / 4 for i in range(3)]
    check("Plate.ByRectanglarByCS on the captured plane: in the UCS XY plane (z 500), length along UCS X (30°), centred on the UCS origin", near(ep["normal"], [0, 0, 1], 1e-6) and all(abs(q[2] - 500) < 0.01 for q in c) and near([v / ln for v in e0], U1["xAxis"], 1e-6) and abs(ln - 800) < 0.01 and near(ctr, U1["origin"], 0.01), (ctr, [v / ln for v in e0]))
    # right-click capture again -> new UCS
    uc.Capture(); uc.ExpireSolution(False); d.NewSolution(False); p3 = plane(uc)
    n3 = [x.Value for x in uc.Params.Output[2].VolatileData.AllData(True)][0]
    check("after Capture: normal = new UCS Z (0,-1,0)", near(P3(n3), [0, -1, 0]), n3)
    check("Capture UCS from AS: takes the new UCS (origin 0,0,3000, Y = world Z)", near(P3(p3.Origin), U2["origin"]) and near(P3(p3.YAxis), U2["yAxis"]) and near(P3(p3.ZAxis), [0, -1, 0]), p3)
    # saved with the canvas: reopen while AS has yet another UCS -> stored plane
    path = os.path.join(ASLL_TMP, "asll_ucs_test.gh")
    GH_DocumentIO(d).SaveQuiet(path)
    rpc("debug.setucs", **U1)
    io = GH_DocumentIO(); io.Open(path); d2 = io.Document; d2.Enabled = True; d2.NewSolution(False)
    u2 = [o for o in d2.Objects if o.Name == "AS.UCS"][0]; p4 = plane(u2)
    check("reopened canvas keeps the captured plane (AS UCS is different now)", p4 is not None and near(P3(p4.Origin), U2["origin"]) and near(P3(p4.YAxis), U2["yAxis"]), p4)
    rpc("debug.setucs", origin=[0, 0, 0], xAxis=[1, 0, 0], yAxis=[0, 1, 0])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

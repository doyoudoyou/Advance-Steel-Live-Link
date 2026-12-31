#! python 3
# Existing (unlinked) plate 400x400 t20 at (0,11000) with a baked PlatePolycut opening (150..250, 11150..11250).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/mk_existing7_result.txt"
HJ = ASLL_TMP + "/mk7_handles.json"
LIB = ASLL_LIB
log = []
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)], [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def sq(x0, y0, w, h): return GH_Curve(PolylineCurve(Polyline([Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), Point3d(x0, y0, 0)])))
    p = add(G.PlateByPolygonComponent()); setp(p, [sq(0, 11000, 400, 400)], [GH_Number(20)]); ph, e0 = solve(p)
    c = add(G.PlatePolycutFromPolyCurveComponent()); setp(c, [GH_String(ph[0])], [sq(150, 11150, 100, 100)]); _, e1 = solve(c)
    c.BakeToAs(); p.BakeToAs()
    r = json.loads(str(cli.CallJson("platemod.read", json.dumps({"handles": ph}), 40000)))
    json.dump({"plate": ph[0]}, open(HJ, "w"))
    L("plate %s errs %s %s read %s" % (ph, e0, e1, json.dumps(r))); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

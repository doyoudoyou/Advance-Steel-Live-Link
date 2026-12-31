#! python 3
# FoldedPlate.Twisted thickness side (2026-12-13): the plate normal comes from the geometry only (curveA start tangent x
# (curveB start - curveA start)); flip turns it round; the AS UCS does not matter and is restored after the command.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_twistflip_result.txt"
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
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Parameters import Param_Curve
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number, GH_Integer, GH_Boolean
    from Rhino.Geometry import Point3d, LineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    ca = Param_Curve(); ca.CreateAttributes(); d.AddObject(ca, False)
    cb = Param_Curve(); cb.CreateAttributes(); d.AddObject(cb, False)
    ca.PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 0, 0), Point3d(2000, 0, 0))))
    cb.PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 1000, 500), Point3d(2000, 1000, 500))))
    tw = G.TwistedPlateComponent(); tw.CreateAttributes(); d.AddObject(tw, False)
    names = [p.Name for p in tw.Params.Input]
    check("inputs: flip after layer", names[7:9] == ["layer", "flip"], names)
    tw.Params.Input[0].AddSource(ca); tw.Params.Input[1].AddSource(cb)
    def setp(i, v):
        p = tw.Params.Input[i]; p.PersistentData.Clear(); p.PersistentData.Append(v); p.ExpireSolution(False)
    setp(2, GH_Integer(4)); setp(3, GH_Number(20)); setp(4, GH_Number(0))
    def errs(): return [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in tw.RuntimeMessages(lv)]
    def outs(): return [str(x) for x in tw.Params.Output[0].VolatileData.AllData(True)], [str(x) for x in tw.Params.Output[1].VolatileData.AllData(True)]
    def plate(h): return {f["handle"]: f for f in rpc("debug.foldread")}.get(h)
    def dots(f, n): return [sum(a * b for a, b in zip(v, n)) for v in f["normals"] if v]
    def box(f):
        lo, hi = f["bodyBox"].split("]-["); return [float(x) for x in lo.strip("[]").split(",")], [float(x) for x in hi.strip("[]").split(",")]
    def ucs(): return rpc("cad.ucs")["zAxis"]
    def solve(): tw.ExpireSolution(False); d.NewSolution(False)
    N1 = (0, -0.4472, 0.8944)   # (1,0,0) x (0,1000,500)
    d.NewSolution(True); h, st = outs(); f = plate(h[0]) if h else None
    check("world UCS, J=0: created, every fold normal = geometric normal (0,-.447,.894)", not errs() and st == ["created"] and f and min(dots(f, N1)) > 0.99, (errs(), st, f and f["normals"]))
    lo, hi = box(f); check("J=0: thickness on the normal side (body z max ~ 500 + 20*0.894)", abs(hi[2] - 517.9) < 1 and abs(lo[2]) < 0.5, f["bodyBox"])
    # user turns the UCS upside down in AS; rebuild must keep the side and restore that UCS
    rpc("debug.setucs", origin=[0, 0, 0], xAxis=[1, 0, 0], yAxis=[0, -1, 0])
    check("test UCS set to Z down", ucs()[2] < -0.99, ucs())
    setp(2, GH_Integer(6)); solve(); h2, st2 = outs(); f2 = plate(h2[0]) if h2 else None
    check("UCS Z down + rebuild: same side as before (normals = geometric normal)", st2 == ["updated"] and f2 and min(dots(f2, N1)) > 0.99, (errs(), st2, f2 and f2["normals"]))
    z = ucs(); check("user's UCS restored after the command (Z still down)", z[2] < -0.99, z)
    # flip
    setp(8, GH_Boolean(True)); solve(); h3, st3 = outs(); f3 = plate(h3[0]) if h3 else None
    check("flip=True: rebuilt, normals reversed", st3 == ["updated"] and f3 and max(dots(f3, N1)) < -0.99, (st3, f3 and f3["normals"]))
    lo, hi = box(f3); check("flip=True, J=0: thickness below the plane (body z min ~ -17.9)", abs(lo[2] + 17.9) < 1 and abs(hi[2] - 500) < 0.5, f3["bodyBox"])
    setp(8, GH_Boolean(False)); solve(); h4, st4 = outs(); f4 = plate(h4[0]) if h4 else None
    check("flip back to False: normals = geometric normal again", st4 == ["updated"] and f4 and min(dots(f4, N1)) > 0.99, (st4, f4 and f4["normals"]))
    d.NewSolution(True); h5, st5 = outs()
    check("recompute without change -> unchanged", st5 == ["unchanged"] and h5 == h4, (st5, h5, h4))
    # near-vertical twisted strip: whole plate follows the start normal, in world and in flipped UCS
    cb.PersistentData.Clear(); cb.PersistentData.Append(GH_Curve(LineCurve(Point3d(0, 200, 1000), Point3d(2000, -200, 1000)))); cb.ExpireSolution(False)
    rpc("debug.setucs", origin=[0, 0, 0], xAxis=[1, 0, 0], yAxis=[0, 1, 0])
    d.NewSolution(False); h6, st6 = outs(); f6 = plate(h6[0]) if h6 else None
    N2 = (0, -0.9806, 0.1961)   # (1,0,0) x (0,200,1000)
    check("near-vertical twist, world UCS: consistent normals, start side = geometric normal", f6 and min(dots(f6, N2)) > 0.85 and len(f6["normals"]) > 2, (st6, f6 and f6["normals"]))
    rpc("debug.setucs", origin=[0, 0, 0], xAxis=[1, 0, 0], yAxis=[0, -1, 0])
    setp(2, GH_Integer(5)); solve(); h7, st7 = outs(); f7 = plate(h7[0]) if h7 else None
    check("near-vertical twist, UCS Z down: same side", st7 == ["updated"] and f7 and min(dots(f7, N2)) > 0.85, (st7, f7 and f7["normals"]))
    # picking the other end used to flip it: reverse both curves (start now at x=2000) -> normal from the new starts
    ca.PersistentData.Clear(); ca.PersistentData.Append(GH_Curve(LineCurve(Point3d(2000, 0, 0), Point3d(0, 0, 0)))); ca.ExpireSolution(False)
    cb.PersistentData.Clear(); cb.PersistentData.Append(GH_Curve(LineCurve(Point3d(2000, -200, 1000), Point3d(0, 200, 1000)))); cb.ExpireSolution(False)
    d.NewSolution(False); h8, st8 = outs(); f8 = plate(h8[0]) if h8 else None
    N3 = (0, -0.9806, -0.1961)   # (-1,0,0) x (0,-200,1000) = (0,1000,200)?? computed below
    ta = (-1, 0, 0); rung = (0, -200, 1000)
    n3 = (ta[1] * rung[2] - ta[2] * rung[1], ta[2] * rung[0] - ta[0] * rung[2], ta[0] * rung[1] - ta[1] * rung[0]); m = sum(x * x for x in n3) ** 0.5; n3 = tuple(x / m for x in n3)
    check("both curves reversed: normal follows the new start (A tangent x rung)", f8 and min(dots(f8, n3)) > 0.85, (st8, n3, f8 and f8["normals"]))
    rpc("debug.setucs", origin=[0, 0, 0], xAxis=[1, 0, 0], yAxis=[0, 1, 0])
    check("AS idle at the end", rpc("debug.cmdstate")["cmdnames"] == "", rpc("debug.cmdstate"))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

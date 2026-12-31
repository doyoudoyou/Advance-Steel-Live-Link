#! python 3
# Curve.ToAS (2026-11-22): Rhino curves -> AutoCAD entities in the AS drawing, linked.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_curvetoas_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Curve
    from Rhino.Geometry import Point3d, Line, LineCurve, Arc, ArcCurve, Circle, Plane, Vector3d, PolyCurve, Polyline, Curve, Ellipse, CurveKnotStyle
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
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    errs = lambda c: [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def solve(c): c.ExpireSolution(False); d.NewSolution(False); return outs(c, 0), outs(c, 1), outs(c, 2), errs(c)
    near = lambda a, b, t=1e-3: abs(a - b) < t
    # curves
    line = LineCurve(Point3d(0, 0, 0), Point3d(1000, 0, 500))
    arc = ArcCurve(Arc(Point3d(0, 2000, 0), Point3d(500, 2500, 0), Point3d(1000, 2000, 0)))     # half circle r500
    circ = ArcCurve(Circle(Plane(Point3d(2000, 2000, 100), Vector3d(0, 1, 1)), 300))               # tilted plane
    pc = PolyCurve(); pc.Append(Line(Point3d(0, 4000, 0), Point3d(1000, 4000, 0)))
    pc.Append(Arc(Point3d(1000, 4000, 0), Point3d(1500, 4500, 0), Point3d(1000, 5000, 0)))
    pc.Append(Line(Point3d(1000, 5000, 0), Point3d(0, 5000, 0))); pc.Append(Line(Point3d(0, 5000, 0), Point3d(0, 4000, 0)))   # closed, one arc
    p3 = Polyline([Point3d(3000, 0, 0), Point3d(4000, 0, 500), Point3d(4000, 1000, 1000), Point3d(3000, 1000, 0)]).ToPolylineCurve()   # 4 points, not planar
    sp = Curve.CreateInterpolatedCurve([Point3d(5000, 0, 0), Point3d(6000, 800, 300), Point3d(7000, 0, 0), Point3d(8000, 800, 0)], 3)
    el = Ellipse(Plane(Point3d(6000, 3000, 0), Vector3d.ZAxis), 800, 400).ToNurbsCurve()           # rational, closed
    per = Curve.CreateInterpolatedCurve([Point3d(9000, 0, 0), Point3d(10000, 500, 0), Point3d(9500, 1500, 200), Point3d(8800, 800, 0)], 3, CurveKnotStyle.ChordPeriodic)
    p3p = Polyline([Point3d(3000, 2000, 0), Point3d(4000, 2000, 500), Point3d(4000, 3000, 1000)]).ToPolylineCurve()   # 3 points: always planar (tilted)
    CS = [line, arc, circ, pc, p3, sp, el, per, p3p]
    names = ["line", "arc", "circle", "polycurve", "poly3d", "spline", "ellipse", "periodic", "tilted3pt"]
    ca = add(G.CurveToAsComponent())
    setp(ca, 0, [GH_Curve(c) for c in CS]); setp(ca, 1, [GH_String("ASLL_TOAS")])
    H, st, kinds, e = solve(ca)
    L("INFO handles %s status %s kinds %s err %s" % (H, st, kinds, e))
    check("9 curves drawn, no error", len(H) == 9 and st == ["created"] * 9 and not e, (st, e))
    check("entity kinds: Line, Arc, Circle, Polyline, Polyline3d (non-planar), Spline x3, Polyline (3 points = planar, tilted)", kinds == ["Line", "Arc", "Circle", "Polyline", "Polyline3d", "Spline", "Spline", "Spline", "Polyline"], kinds)
    # read back through Curve.FromAS
    rd = add(G.CurveFromAsComponent()); setp(rd, 0, [GH_String("ASLL_TOAS")]); d.NewSolution(False)
    back = dict(zip(outs(rd, 1), [x.Value for x in rd.Params.Output[0].VolatileData.AllData(True)]))
    check("all 9 read back on layer ASLL_TOAS", len(back) == 9 and set(back) == set(H), (len(back), sorted(back), H))
    rows = []
    for nm, c, h in zip(names, CS, H):
        b = back.get(h)
        if b is None: rows.append((nm, None)); continue
        dl = abs(b.GetLength() - c.GetLength())
        ds = b.PointAtStart.DistanceTo(c.PointAtStart) if not c.IsClosed else 0
        # shape check: 20 points on the original, distance to the read-back curve
        dev = 0
        for t in [c.Domain.ParameterAt(i / 19.0) for i in range(20)]:
            p = c.PointAt(t); ok, u = b.ClosestPoint(p); dev = max(dev, p.DistanceTo(b.PointAt(u)))
        rows.append((nm, round(dl, 4), round(ds, 4), round(dev, 4), b.IsClosed == c.IsClosed))
    L("INFO compare (name, dLength, dStart, maxDev, closedSame): %s" % rows)
    check("every curve matches its original (length diff < 0.01, shape dev < 0.01, closed state kept)", all(r[1] is not None and r[1] < 0.01 and r[2] < 0.01 and r[3] < 0.01 and r[4] for r in rows), rows)
    # unchanged re-solve
    _, st2, _, _ = solve(ca)
    check("re-solve: all unchanged", st2 == ["unchanged"] * 9, st2)
    # change one curve -> only that one redrawn (new handle)
    CS2 = list(CS); CS2[0] = LineCurve(Point3d(0, 0, 0), Point3d(2000, 0, 0))
    setp(ca, 0, [GH_Curve(c) for c in CS2]); H3, st3, _, _ = solve(ca)
    g = rpc("cad.geometry", handles=H)
    check("change curve 1: it is updated (new handle, old erased), others unchanged", st3 == ["updated"] + ["unchanged"] * 8 and H3[0] != H[0] and H3[1:] == H[1:] and H[0] in g["missing"], (st3, H3[:2], g["missing"]))
    # fewer curves -> extra entity erased
    setp(ca, 0, [GH_Curve(c) for c in CS2[:6]]); H4, st4, _, _ = solve(ca)
    g = rpc("cad.geometry", layers=["ASLL_TOAS"])
    check("6 curves: 3 entities erased, 6 left on the layer", len(H4) == 6 and len(g["items"]) == 6, (len(H4), len(g["items"])))
    # per-curve layers
    setp(ca, 1, [GH_String("L%d" % i) for i in range(6)]); H5, st5, _, e5 = solve(ca)
    g = rpc("cad.geometry", handles=H5)
    check("one layer per curve: L0..L5 (created)", not e5 and [x["layer"] for x in g["items"]] == ["L%d" % i for i in range(6)], (e5, [x["layer"] for x in g["items"]]))
    setp(ca, 1, [GH_String("bad|name")]); _, st6, _, e6 = solve(ca)
    check("invalid layer name refused, nothing changed", len(e6) == 1 and len(rpc("cad.geometry", handles=H5)["items"]) == 6, (st6, e6))
    setp(ca, 1, [GH_String("ASLL_TOAS")]); H7, _, _, _ = solve(ca)
    # delete the component -> entities erased
    d.RemoveObject(ca, False); ca.RemovedFromDocument(d)
    g = rpc("cad.geometry", handles=H7)
    check("delete component: its 6 entities erased", len(g["items"]) == 0 and len(g["missing"]) == 6, (len(g["items"]), len(g["missing"])))
    # Bake (BakeToAS) -> entities stay, no longer linked
    cb = add(G.CurveToAsComponent()); setp(cb, 0, [GH_Curve(line), GH_Curve(circ)]); HB, _, _, _ = solve(cb)
    bk = add(G.BakeToAsComponent()); setp(bk, 0, [GH_String(h) for h in HB]); d.NewSolution(False)
    nb = bk.BakeNow(); d.NewSolution(False)
    check("BakeToAS finds the Curve.ToAS component and bakes it (locked)", nb == 1 and cb.Locked, (nb, cb.Locked, [str(x) for x in bk.Params.Output[0].VolatileData.AllData(True)]))
    d.RemoveObject(cb, False); cb.RemovedFromDocument(d)
    check("after Bake, deleting the component keeps the 2 entities", len(rpc("cad.geometry", handles=HB)["items"]) == 2, rpc("cad.geometry", handles=HB))
    o = rpc("objects.byhandle", handles=HB)
    check("baked entities are unlinked (no owner)", len(o["objects"]) == 2 and all(x["linkedTo"] is None for x in o["objects"]), o)
    # empty input -> entities removed (empty-input rule)
    ce = add(G.CurveToAsComponent()); setp(ce, 0, [GH_Curve(line)]); HE, _, _, _ = solve(ce)
    setp(ce, 0, []); solve(ce)
    check("curve input emptied: its entity erased", len(rpc("cad.geometry", handles=HE)["items"]) == 0, rpc("cad.geometry", handles=HE))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

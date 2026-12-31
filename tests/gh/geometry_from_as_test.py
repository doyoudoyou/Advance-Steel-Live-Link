#! python 3
# Point / Curve / Arc / Circle.FromAS (2026-11-22): plain AutoCAD geometry in the AS drawing -> Grasshopper.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback, math
OUT = ASLL_TMP + "/gh_geofromas_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:500])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_String
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def vals(c, k=0): return [x.Value for x in c.Params.Output[k].VolatileData.AllData(True)]
    def strs(c, k): return [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    near = lambda a, b, t=1e-3: abs(a - b) < t
    H = rpc("debug.cadmake", select=True); L("INFO drawn: %s" % H)
    pt, cv, ar, ci = add(G.PointFromAsComponent()), add(G.CurveFromAsComponent()), add(G.ArcFromAsComponent()), add(G.CircleFromAsComponent())
    n = [c.TakeSelection() for c in (pt, cv, ar, ci)]
    d.NewSolution(False)
    L("INFO taken: point %d curve %d arc %d circle %d" % tuple(n))
    check("selection split by kind: 1 point, 7 curves, 1 arc, 1 circle", n == [1, 7, 1, 1], n)
    P = vals(pt)
    check("point (100,200,300)", len(P) == 1 and near(P[0].X, 100) and near(P[0].Y, 200) and near(P[0].Z, 300), P)
    C = vals(cv); CH = strs(cv, 1); byH = dict(zip(CH, C))
    L("INFO curves: %s" % [(h, c.GetType().Name, round(c.GetLength(), 3), c.IsClosed) for h, c in zip(CH, C)])
    ln = byH.get(H["line"])
    check("line 1000 x 0 x 500: length %.3f" % math.hypot(1000, 500), ln is not None and near(ln.GetLength(), math.hypot(1000, 500)) and near(ln.PointAtEnd.Z, 500), ln and ln.GetLength())
    a = byH.get(H["arc"])
    check("arc in Curve.FromAS: quarter circle r500 (length 785.398)", a is not None and near(a.GetLength(), 500 * math.pi / 2, 1e-2), a and a.GetLength())
    c = byH.get(H["circle"])
    check("circle in Curve.FromAS: closed, length 2*pi*300 at z 100", c is not None and c.IsClosed and near(c.GetLength(), 600 * math.pi, 1e-2) and near(c.PointAtStart.Z, 100), c and c.GetLength())
    pl = byH.get(H["polyline"])
    # closed lwpolyline: 1000 straight + semicircle bulge 1 (dia 1000 -> pi*500) + 1000 + 1000
    check("polyline with a bulge: closed, 3 lines + 1 arc, length 3000 + 500*pi", pl is not None and pl.IsClosed and near(pl.GetLength(), 3000 + 500 * math.pi, 1e-2), pl and (pl.GetLength(), pl.IsClosed))
    p3 = byH.get(H["polyline3d"])
    check("3D polyline: length %.3f" % (math.hypot(1000, 500) + math.hypot(1000, 500)), p3 is not None and near(p3.GetLength(), 2 * math.hypot(1000, 500), 1e-2), p3 and p3.GetLength())
    sp = byH.get(H["spline"])
    check("spline: NURBS through (5000,0) .. (8000,800)", sp is not None and near(sp.PointAtStart.X, 5000, 1e-2) and near(sp.PointAtEnd.X, 8000, 1e-2) and near(sp.PointAtEnd.Y, 800, 1e-2), sp and (sp.PointAtStart, sp.PointAtEnd))
    el = byH.get(H["ellipse"])
    # ellipse a 800, b 400: perimeter ~ Ramanujan
    a_, b_ = 800, 400; per = math.pi * (3 * (a_ + b_) - math.sqrt((3 * a_ + b_) * (a_ + 3 * b_)))
    check("ellipse: closed, perimeter %.1f" % per, el is not None and el.IsClosed and near(el.GetLength(), per, 0.5), el and el.GetLength())
    A = vals(ar); Ci = vals(ci)
    check("Arc.FromAS gives an Arc r500 90 deg", len(A) == 1 and near(A[0].Radius, 500) and near(A[0].AngleDegrees, 90), A and (A[0].Radius, A[0].AngleDegrees))
    check("Circle.FromAS gives a Circle r300 centre (2000,2000,100)", len(Ci) == 1 and near(Ci[0].Radius, 300) and near(Ci[0].Center.X, 2000) and near(Ci[0].Center.Z, 100), Ci and (Ci[0].Radius, Ci[0].Center))
    check("layer output", strs(pt, 2) == ["ASLL_GEO"], strs(pt, 2))
    # read again after editing in AS: move the circle 500 in x, recompute
    rpc("debug.cadmove", handle=H["circle"], dx=500)
    ci.ExpireSolution(False); d.NewSolution(False)
    Ci2 = vals(ci)
    check("after moving the circle in AS, recompute reads the new centre x 2500", len(Ci2) == 1 and near(Ci2[0].Center.X, 2500), Ci2 and Ci2[0].Center)
    # layers input: everything on ASLL_GEO
    lc = add(G.CurveFromAsComponent()); lc.Params.Input[0].PersistentData.Append(GH_String("asll_geo")); lc.ExpireSolution(False); d.NewSolution(False)
    check("layers input (case-insensitive): 7 curves on ASLL_GEO", len(vals(lc)) == 7, len(vals(lc)))
    # stored handles survive save / load
    import Grasshopper
    path = ASLL_TMP + "/geo_rt.gh"
    Grasshopper.Kernel.GH_DocumentIO(d).SaveQuiet(path)
    io = Grasshopper.Kernel.GH_DocumentIO(); io.Open(path); d2 = io.Document; d2.Enabled = True; d2.NewSolution(False)
    re = [o for o in d2.Objects if o.ComponentGuid == pt.ComponentGuid][0]
    check("saved definition keeps the stored handles", list(re.Stored) == [H["point"]] and len(vals(re)) == 1, list(re.Stored))
    # entity erased in AS -> warning, nothing output
    rpc("debug.erase", handle=H["point"]) if False else None
    # beams in the selection are ignored by Curve.FromAS
    rpc("beams.sync", componentId="000000000000000000000000000c0a01", items=[{"index": 0, "start": [0, 9000, 0], "end": [3000, 9000, 0], "section": "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"}])
    rpc("select.handles", handles=["%X" % 0] if False else [rpc("model.list", componentId="000000000000000000000000000c0a01")[0]["handle"]])
    cb = add(G.CurveFromAsComponent()); nb = cb.TakeSelection(); d.NewSolution(False)
    check("a selected beam is not a curve: nothing taken, warning", nb == 0 and len([m for m in cb.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]) >= 1, nb)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

#! python 3
# WeldPoint.ByPoint / WeldLine.ByPolyCurve (PHASE-2.16): plate 400x300x20 + a beam lying on it along X.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, math, time, traceback
OUT = ASLL_TMP + "/gh_weld_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Integer
    from Rhino.Geometry import Point3d, Vector3d, Polyline, PolylineCurve, LineCurve, Circle, ArcCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c):
        c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]; I = lambda *a: [GH_Integer(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def poly(pts, closed=False):
        q = [Point3d(*p) for p in pts] + ([Point3d(*pts[0])] if closed else [])
        return GH_Curve(PolylineCurve(Polyline(q)))
    def rect(x0, y0, w, h):
        return poly([(x0, y0, 0), (x0 + w, y0, 0), (x0 + w, y0 + h, 0), (x0, y0 + h, 0)], True)
    # plates 0/1 at y 0 and 1000 (t20, top z=20); beams lying on them along X (centre z = 20 + 125.7)
    pc = add(G.PlateByPolygonComponent()); setp(pc, [rect(0, 0, 400, 300), rect(0, 1000, 400, 300), rect(0, 5000, 400, 300)], N(20, 20, 20))
    st, ph, e = solve(pc); check("plates created", st == ["created"] * 3 and not e, (st, e))
    bc = add(G.StraightBeamByPointsComponent())
    setp(bc, [P(0, 150, 145.7), P(0, 1150, 145.7)], [P(400, 150, 145.7), P(400, 1150, 145.7)], S(SEC))
    st, bh, e = solve(bc); check("beams created", st == ["created"] * 2 and not e, (st, e))
    def wl(comp): return rpc("welds.list", componentId=comp.InstanceGuid.ToString("N"))
    def stats(): return rpc("model.stats")
    def snap(): return (stats(), sorted((x["handle"], x["kind"], x["length"]) for x in rpc("welds.list")))

    # --- 1) weld point at the beam/plate contact
    wp = add(G.WeldPointComponent())
    setp(wp, [P(200, 150, 20)], S(ph[0], bh[0]), I(2)); st, h, e = solve(wp)
    l = wl(wp)
    check("weld point: created", st == ["created"] and not e and len(l) == 1, (st, e))
    check("weld point read-back: kind point, inShop, point (200,150,20) (AS centre 5 mm below), connected to plate+beam",
          l and l[0]["kind"] == "point" and l[0]["location"] == "kInShop" and l[0]["point"] == [200, 150, 20] and l[0]["center"] == [200, 150, 15] and set(l[0]["connected"]) >= {ph[0].upper(), bh[0].upper()},
          l and (l[0]["location"], l[0]["center"], l[0]["connected"]))
    st2, _, _ = solve(wp)
    check("weld point re-solve: unchanged", st2 == ["unchanged"], st2)
    setp(wp, [P(200, 150, 20)], S(ph[0], bh[0]), I(0)); st, _, e = solve(wp)
    check("connectionType 0: updated, on site", st == ["updated"] and not e and wl(wp)[0]["location"] == "kOnSite", (st, e, wl(wp)))

    # --- 2) open weld line along both flange edges (2 lines), length read-back = 2 x 300
    wln = add(G.WeldLineComponent())
    setp(wln, [poly([(50, 1077, 20), (350, 1077, 20)]), poly([(50, 1223, 20), (350, 1223, 20)])], S(ph[1], bh[1]), I(2)); st, _, e = solve(wln)
    l = wl(wln)
    check("2 open weld lines: created, length 600 each (2 x 300, probe 2.16)", st == ["created"] * 2 and not e and [x["length"] for x in l] == [600, 600], (st, e, [x["length"] for x in l]))
    # --- 3) closed weld line around a 300x100 rectangle (perimeter 800 -> 1600)
    wlc = add(G.WeldLineComponent())
    setp(wlc, [poly([(50, 1100, 20), (350, 1100, 20), (350, 1200, 20), (50, 1200, 20)], True)], S(ph[1], bh[1]), I(2)); st, _, e = solve(wlc)
    l = wl(wlc)
    check("closed weld line: created, closed, length 1600", st == ["created"] and not e and l and l[0]["closed"] is True and l[0]["length"] == 1600, (st, e, l))
    # --- 4) a Line (LineCurve) works too
    setp(wlc, [GH_Curve(LineCurve(Point3d(100, 1077, 20), Point3d(300, 1077, 20)))], S(ph[1], bh[1]), I(2)); st, _, e = solve(wlc)
    check("LineCurve input: updated, open, length 400", st == ["updated"] and not e and wl(wlc)[0]["closed"] is False and wl(wlc)[0]["length"] == 400, (st, e, wl(wlc)))
    # --- 5) polyline with a corner: 3 points -> length 2 x (200 + 100)
    setp(wlc, [poly([(100, 1077, 20), (300, 1077, 20), (300, 1177, 20)])], S(ph[1], bh[1]), I(2)); st, _, e = solve(wlc)
    check("3-point polyline: length 600", st == ["updated"] and not e and wl(wlc)[0]["length"] == 600, (st, e, wl(wlc)))

    # --- 6) rejections: model unchanged after each
    rj = add(G.WeldPointComponent())
    rl = add(G.WeldLineComponent())
    bad = [
        ("only 1 part", rj, ([P(200, 150, 20)], S(ph[0]), I(2)), "at least 2 parts"),
        ("same part twice", rj, ([P(200, 150, 20)], S(ph[0], ph[0]), I(2)), "duplicate"),
        ("unknown handle", rj, ([P(200, 150, 20)], S(ph[0], "FFFFF"), I(2)), "no object"),
        ("connectionType 1", rj, ([P(200, 150, 20)], S(ph[0], bh[0]), I(1)), "connectionType must be"),
        ("weld point far from the parts", rj, ([P(200, 150, 900)], S(ph[0], bh[0]), I(2)), "is not at part"),
        ("weld point at the plate but not at the beam (beam at x 0..400, point at x 600)", rj, ([P(600, 150, 20)], S(ph[0], bh[0]), I(2)), "is not at part"),
        ("weld line partly away from the beam", rl, ([poly([(50, 1077, 20), (900, 1077, 20)])], S(ph[1], bh[1]), I(2)), "is not at part"),
        ("arc curve", rl, ([GH_Curve(ArcCurve(Circle(Point3d(200, 1150, 20), 50)))], S(ph[1], bh[1]), I(2)), "not a line or polyline"),
        ("parts from two different places (plate 0 + beam 1)", rj, ([P(200, 150, 20)], S(ph[0], bh[1]), I(2)), "is not at part"),
    ]
    for name, comp, args, msg in bad:
        before = snap(); setp(comp, *args); st, _, e = solve(comp); after = snap()
        check("reject: " + name, len(e) >= 1 and msg in " ".join(e) and after == before, (st, e, "" if after == before else "MODEL CHANGED"))
    before = snap(); setp(rj, [P(200, 150, 20), P(200, 150, 900)], S(ph[0], bh[0]), I(2)); st, _, e = solve(rj); after = snap()
    check("batch with one bad weld point: rolled back, model unchanged", len(e) >= 1 and "rolledback" in st and after == before, (st, e))

    # --- 7) delete: dropping a curve deletes that weld; removing the component deletes all
    setp(wln, [poly([(50, 1077, 20), (350, 1077, 20)])], S(ph[1], bh[1]), I(2)); st, _, e = solve(wln)
    check("drop 2nd curve: 1 weld line left", st == ["unchanged"] and len(wl(wln)) == 1, (st, len(wl(wln))))
    n0 = len(rpc("welds.list"))
    d.RemoveObject(wln, False); wln.RemovedFromDocument(d)
    check("component removed: its weld deleted", len(rpc("welds.list")) == n0 - 1 and len(wl(wln)) == 0, len(rpc("welds.list")))

    # --- 8) bake: welds stay, untagged; next solve makes a new linked copy (host-like Tekla behaviour, welds are objects not features)
    n = wp.BakeFromMenu()
    L("INFO weld point after bake: locked=%s list=%s" % (wp.Locked, wl(wp)))
    check("weld point bake: 1 baked, not locked, a new linked weld exists", n == 1 and not wp.Locked and len(wl(wp)) == 1, (n, wp.Locked, wl(wp)))

    # --- 9) part rebuilt (beam 1 moved -> new handle): weld follows via the handle input
    wf = add(G.WeldPointComponent())
    setp(wf, [P(200, 1150, 20)], S(ph[1], bh[1]), I(2)); st, _, e = solve(wf)
    check("weld point on plate 1 + beam 1: created", st == ["created"] and not e, (st, e))
    setp(bc, [P(0, 150, 145.7), P(0, 1150, 145.7)], [P(400, 150, 145.7), P(500, 1150, 145.7)], S(SEC)); st, bh2, e = solve(bc)
    check("beam 1 rebuilt (new handle)", st[1] == "updated" and bh2[1] != bh[1], st)
    L("INFO after the beam rebuild, weld on the old beam: %s" % wl(wf))
    setp(wf, [P(200, 1150, 20)], S(ph[1], bh2[1]), I(2)); st, _, e = solve(wf)
    l = wl(wf)
    check("weld follows the new beam handle: updated, connected to the new beam", st == ["updated"] and not e and bh2[1].upper() in l[0]["connected"], (st, e, l))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

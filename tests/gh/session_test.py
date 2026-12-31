#! python 3
# Earlier-session objects (2026-12-11; rule: objects made in an earlier session are only unlinked
# when the component is disabled / deleted; only objects made in this session are deleted).
# A "reopened canvas" = new component instances with the same InstanceGuid (as a .gh file load gives).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_session_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:700])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Plane, GH_Curve, GH_Number
    from Rhino.Geometry import Point3d, Plane, Vector3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    P = lambda x, y, z: GH_Point(Point3d(x, y, z)); S = lambda *a: [GH_String(x) for x in a]
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    def tags(): return {x["handle"]: x for x in rpc("debug.xdata", handles=[])}
    def tag(h): t = tags().get(h); return json.loads(t["tag"]) if t and t["tag"] else None
    def beams(): return {x["handle"]: x for x in rpc("objects.bytype", types=["StraightBeam"])["objects"]}
    def plates(): return {x["handle"]: x for x in rpc("objects.bytype", types=["Plate"])["objects"]}
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    def canvas(guids=None):
        # session: a document registered like a canvas; guids = same InstanceGuids as an earlier session (reopened .gh)
        d = GH_Document(); d.Enabled = True; Grasshopper.Instances.DocumentServer.AddDocument(d)
        bm = G.StraightBeamByPointsComponent(); cc = G.BeamPlaneCutComponent(); pc = G.PlateByPolygonComponent()
        for k, c in enumerate((bm, cc, pc)):
            c.CreateAttributes()
            if guids: c.NewInstanceGuid(guids[k])
            d.AddObject(c, False)
        setp(bm, 0, [P(0, 0, 0), P(0, 2000, 0)]); setp(bm, 1, [P(3000, 0, 0), P(3000, 2000, 0)]); setp(bm, 2, S(SEC))
        cc.Params.Input[0].AddSource(bm.Params.Output[0]); setp(cc, 1, [GH_Plane(Plane(Point3d(200, 0, 0), Vector3d(-1, 0, 0)))])
        setp(pc, 0, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 5000, 0), Point3d(400, 5000, 0), Point3d(400, 5300, 0), Point3d(0, 5300, 0), Point3d(0, 5000, 0)])))]); setp(pc, 1, [GH_Number(10)])
        d.NewSolution(False)
        return d, bm, cc, pc
    # ---- session 1
    d1, bm1, cc1, pc1 = canvas()
    B = outs(bm1); PL = outs(pc1); guids = [c.InstanceGuid for c in (bm1, cc1, pc1)]
    t0 = tag(B[0]); L("INFO session 1 beams %s plate %s tag %s" % (B, PL, t0))
    check("session 1: 2 beams + plate created, tags carry a session (s) and owner (o)", outs(bm1, 1) == ["created"] * 2 and t0 and t0.get("s") and t0.get("o") == B[0], (outs(bm1, 1), t0))
    s1 = t0["s"]
    # "close Rhino": the canvas goes away without touching AS (document closing is not a user deletion)
    # ---- session 2: same canvas reopened (new instances, same ids)
    d2, bm2, cc2, pc2 = canvas(guids)
    check("session 2 (reopened): same objects relinked, unchanged", outs(bm2) == B and outs(bm2, 1) == ["unchanged"] * 2 and outs(pc2, 1) == ["unchanged"], (outs(bm2), outs(bm2, 1), outs(pc2, 1)))
    check("unchanged objects keep the session-1 stamp", tag(B[0]).get("s") == s1, tag(B[0]))
    vol_cut = beams()[B[0]]["volume"]
    # disable the cut, then the beams: earlier-session objects unlinked, not deleted
    cc2.Locked = True; d2.NewSolution(False)
    check("disable the cut (made in session 1): the cut stays on the beam, unlinked", abs(beams()[B[0]]["volume"] - vol_cut) < 1 and not [h for h, x in tags().items() if x["owner"] == B[0]], (beams()[B[0]]["volume"], vol_cut))
    bm2.Locked = True; d2.NewSolution(False); bv = beams()
    check("disable the beam component: the 2 session-1 beams stay, unlinked, nothing removed", all(h in bv for h in B) and all(bv[h]["linkedTo"] is None for h in B) and bm2.RemovedOnDisable == 0, (bm2.RemovedOnDisable, [bv.get(h) for h in B]))
    # this session's objects ARE deleted: change the plate (updated in session 2) and add a new beam component
    pts2 = [Point3d(0, 5000, 0), Point3d(600, 5000, 0), Point3d(600, 5300, 0), Point3d(0, 5300, 0), Point3d(0, 5000, 0)]
    setp(pc2, 0, [GH_Curve(PolylineCurve(Polyline(pts2)))]); d2.NewSolution(False)
    P2 = outs(pc2); L("INFO plate updated in session 2: %s %s tag %s" % (P2, outs(pc2, 1), tag(P2[0])))
    nb = G.StraightBeamByPointsComponent(); nb.CreateAttributes(); d2.AddObject(nb, False)
    setp(nb, 0, [P(0, 9000, 0)]); setp(nb, 1, [P(3000, 9000, 0)]); setp(nb, 2, S(SEC)); d2.NewSolution(False)
    NB = outs(nb)
    check("session-2 objects stamped with the new session", tag(NB[0]).get("s") not in (None, s1) and tag(P2[0]).get("s") not in (None, s1), (tag(NB[0]), tag(P2[0])))
    nb.Locked = True; d2.NewSolution(False)
    check("disable a component made in session 2: its beam IS deleted", NB[0] not in beams() and nb.RemovedOnDisable == 1, (nb.RemovedOnDisable,))
    d2.RemoveObject(pc2, False); pc2.RemovedFromDocument(d2)
    check("delete the plate component: the plate updated in session 2 IS deleted", P2[0] not in plates(), P2)
    # deleting a component whose objects are from session 1: kept
    d3, bm3, cc3, pc3 = canvas()
    B3 = outs(bm3); P3 = outs(pc3)
    d4, bm4, cc4, pc4 = canvas([c.InstanceGuid for c in (bm3, cc3, pc3)])
    for c in (cc4, bm4, pc4): d4.RemoveObject(c, False); c.RemovedFromDocument(d4)
    bv = beams()
    check("reopened canvas, delete the components: session-1 beams + plate stay (unlinked)", all(h in bv and bv[h]["linkedTo"] is None for h in B3) and P3[0] in plates(), ([bv.get(h) for h in B3], P3))
    # legacy tags (no o / s, made by an earlier version): first sync marks them as an earlier session
    d5, bm5, cc5, pc5 = canvas()
    B5 = outs(bm5); rpc("debug.untagowner", handles=B5)
    L("INFO legacy tags %s" % [tag(h) for h in B5])
    d6, bm6, cc6, pc6 = canvas([c.InstanceGuid for c in (bm5, cc5, pc5)])
    check("legacy objects: unchanged, stamped as an earlier session (s = '-')", outs(bm6, 1) == ["unchanged"] * 2 and all(tag(h).get("s") == "-" for h in B5), [tag(h) for h in B5])
    bm6.Locked = True; d6.NewSolution(False)
    check("legacy objects: disabling keeps them", all(h in beams() for h in B5), B5)
    # callers without a session (scripts, old plug-ins): component.delete deletes as before
    d7, bm7, cc7, pc7 = canvas(); B7 = outs(bm7)
    rpc("component.delete", componentId=cc7.InstanceGuid.ToString("N")); r = rpc("component.delete", componentId=bm7.InstanceGuid.ToString("N"))
    check("component.delete without a session: deletes as before", r["deleted"] == 2 and not [h for h in B7 if h in beams()], r)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

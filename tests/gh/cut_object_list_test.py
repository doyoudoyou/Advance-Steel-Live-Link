#! python 3
# BeamCut.AtObject with lists of different length (2026-11-22): each beamToCut is cut against the cutAgainst beam it
# meets. Layout: 3 cross members M0..M2 along Y at x = 0 / 6000 / 12000; 4 beams along X:
#   B0  x 300..5700 at y 0     -> start meets M0, end meets M1: both ends (2 joints; AS extends it to the faces)
#   B1  x 6300..11700 at y 2000 -> M1 and M2: both ends
#   B2  x 6000..9000 at y 4000  -> only its start (on M1): 1 joint
#   B3  x 20000..23000          -> meets nothing -> warning, not cut
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_cutlist_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Number
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setp(c, *lists):
        for i, l in enumerate(lists):
            prm = c.Params.Input[i]; prm.PersistentData.Clear()
            for x in l: prm.PersistentData.Append(x)
            prm.ExpireSolution(False)
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    def solve(c):
        c.ExpireSolution(False); d.NewSolution(False)
        return [str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)], \
            [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
    mc = add(G.StraightBeamByPointsComponent()); setp(mc, [P(0, -1000, 0), P(6000, -1000, 0), P(12000, -1000, 0)], [P(0, 5000, 0), P(6000, 5000, 0), P(12000, 5000, 0)], S(SEC))
    bc = add(G.StraightBeamByPointsComponent()); setp(bc, [P(300, 0, 0), P(6300, 2000, 0), P(6000, 4000, 0), P(20000, 0, 0)], [P(5700, 0, 0), P(11700, 2000, 0), P(9000, 4000, 0), P(23000, 0, 0)], S(SEC))
    d.NewSolution(False)
    M = [str(x) for x in mc.Params.Output[0].VolatileData.AllData(True)]; B = [str(x) for x in bc.Params.Output[0].VolatileData.AllData(True)]
    check("setup: 3 members + 4 beams", len(M) == 3 and len(B) == 4, (M, B))
    def binfo():
        return {x["handle"]: x for x in rpc("model.list", componentId=bc.InstanceGuid.ToString("N"))}
    v0 = {h: x["volume"] for h, x in binfo().items()}
    ca = add(G.BeamCutAtObjectComponent())
    setp(ca, S(*M), S(*B)); st, jh, e, w = solve(ca)
    L("INFO status %s joints %s errors %s warnings %s" % (st, jh, e, w))
    check("3 cutAgainst x 4 beamToCut: no error, 5 joints (B0 and B1 both ends, B2 one end)", not e and st == ["created"] * 5 and len(jh) == 5, (st, e))
    check("warning names the beam that meets nothing (B3)", len(w) == 1 and B[3] in w[0], w)
    jr = rpc("joints.read", handles=jh)
    pairs = sorted((j["inputs"][0].upper(), j["inputs"][1].upper()) for j in jr)
    L("INFO pairs (against, cut): %s" % pairs)
    U = [h.upper() for h in M]; V = [h.upper() for h in B]
    check("pairs: M0-B0, M1-B0, M1-B1, M2-B1, M1-B2", pairs == sorted([(U[0], V[0]), (U[1], V[0]), (U[1], V[1]), (U[2], V[1]), (U[1], V[2])]), pairs)
    bi = binfo()
    ext = {h: (round(bi[h]["bmin"][0], 2), round(bi[h]["bmax"][0], 2)) for h in B}
    L("INFO x extents after: %s" % ext)
    check("B0 runs face to face 73.05..5926.95 (both ends)", abs(ext[B[0]][0] - 73.05) < 0.05 and abs(ext[B[0]][1] - 5926.95) < 0.05, ext[B[0]])
    check("B1 runs face to face 6073.05..11926.95 (both ends)", abs(ext[B[1]][0] - 6073.05) < 0.05 and abs(ext[B[1]][1] - 11926.95) < 0.05, ext[B[1]])
    check("B2 start cut at M1's face 6073.05, end stays 9000", abs(ext[B[2]][0] - 6073.05) < 0.05 and abs(ext[B[2]][1] - 9000) < 0.05, ext[B[2]])
    check("B3 unchanged", abs(bi[B[3]]["volume"] - v0[B[3]]) < 1, (v0[B[3]], bi[B[3]]["volume"]))
    st2, jh2, e2, _ = solve(ca)
    check("re-solve: unchanged, same joints", st2 == ["unchanged"] * 5 and sorted(jh2) == sorted(jh), (st2, jh2))
    # option with auto pairing: one value applies to all
    from Grasshopper.Kernel.Types import GH_Integer
    setp_i = ca.Params.Input[3]; setp_i.PersistentData.Clear(); setp_i.PersistentData.Append(GH_Number(10)); setp_i.ExpireSolution(False)
    st3, jh3, e3, _ = solve(ca)
    gaps = [{p["name"]: p["value"] for p in j["parameters"]}.get("GapBetMems") for j in rpc("joints.read", handles=jh3)]
    check("gap 10 (one value) applied to every auto pair", not e3 and st3 == ["updated"] * 5 and gaps == ["10"] * 5, (st3, e3, gaps))
    setp_i.PersistentData.Append(GH_Number(20)); setp_i.ExpireSolution(False)
    st4, _, e4, _ = solve(ca)
    check("two gap values with auto pairing -> clear error", len(e4) == 1 and "one value for all pairs" in e4[0], e4)
    setp_i.PersistentData.Clear(); setp_i.ExpireSolution(False)
    # equal counts keep the old one-to-one meaning
    setp(ca, S(M[1], M[2]), S(B[2], B[1])); st5, jh5, e5, _ = solve(ca)
    jr5 = rpc("joints.read", handles=jh5)
    check("equal counts still pair one-to-one in order (M1-B2, M2-B1)", not e5 and sorted((j["inputs"][0].upper(), j["inputs"][1].upper()) for j in jr5) == sorted([(M[1].upper(), B[2].upper()), (M[2].upper(), B[1].upper())]), (e5, [(j["inputs"]) for j in jr5]))
    # equal counts whose ordered pairs do not all meet -> automatic pairing + remark (canvas case: 3 x 3)
    setp(ca, S(*M), S(B[0], B[1], B[2])); st6, jh6, e6, w6 = solve(ca)
    rem = [str(m) for m in ca.RuntimeMessages(GH_RuntimeMessageLevel.Remark)]
    pairs6 = sorted((j["inputs"][0].upper(), j["inputs"][1].upper()) for j in rpc("joints.read", handles=jh6))
    check("3 x 3 where B2 meets M1 not M2: no error, auto pairs (5 joints), remark names the pair", not e6 and len(jh6) == 5 and len(rem) == 1 and B[2] in rem[0], (st6, e6, rem, pairs6))
    # error text: Mitre with a pair that does not meet -> readable message
    mi = add(G.BeamMitreComponent()); setp(mi, S(M[0]), S(B[3])); _, _, e7, _ = solve(mi)
    L("INFO mitre error: %s" % e7)
    check("error names the pair and says the beams do not meet (mm apart)", len(e7) == 1 and ("pair 1 (" in e7[0]) and B[3] in e7[0] and "do not meet" in e7[0] and "mm apart" in e7[0] and "rolledback" not in e7[0], e7)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

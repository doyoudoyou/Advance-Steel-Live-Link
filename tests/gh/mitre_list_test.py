#! python 3
# BeamCut.Mitre with lists (2026-11-22): automatic corner pairing.
# Square frame F0..F3 (6000 x 4000, z 3000, corners at the system-line intersections) + a beam T that ends at the middle
# of F0 (a T joint, not a corner) + a far beam X.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_mitrelist_result.txt"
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
    def setp(c, i, l):
        prm = c.Params.Input[i]; prm.PersistentData.Clear()
        for x in l: prm.PersistentData.Append(x)
        prm.ExpireSolution(False)
    S = lambda *a: [GH_String(x) for x in a]; P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    outs = lambda c, k=0: [str(x) for x in c.Params.Output[k].VolatileData.AllData(True)]
    msgs = lambda c, lv: [str(m) for m in c.RuntimeMessages(lv)]
    def solve(c):
        c.ExpireSolution(False); d.NewSolution(False)
        return outs(c, 1), outs(c, 0), msgs(c, GH_RuntimeMessageLevel.Error), msgs(c, GH_RuntimeMessageLevel.Warning), msgs(c, GH_RuntimeMessageLevel.Remark)
    z = 3000
    corners = [(0, 0), (6000, 0), (6000, 4000), (0, 4000)]
    fr = add(G.StraightBeamByPointsComponent())
    setp(fr, 0, [P(x, y, z) for x, y in corners]); setp(fr, 1, [P(*(corners[(i + 1) % 4] + (z,))) for i in range(4)]); setp(fr, 2, S(SEC))
    ot = add(G.StraightBeamByPointsComponent())
    setp(ot, 0, [P(3000, 0, z), P(20000, 0, z)]); setp(ot, 1, [P(3000, 2000, z), P(23000, 0, z)]); setp(ot, 2, S(SEC))
    d.NewSolution(False)
    F = outs(fr); O = outs(ot); T, X = O
    check("setup: 4 frame beams + T + X", len(F) == 4 and len(O) == 2, (F, O))
    def joints(hs): return sorted(tuple(sorted(h.upper() for h in j["inputs"])) for j in rpc("joints.read", handles=hs))
    U = [h.upper() for h in F]
    want4 = sorted(tuple(sorted((U[i], U[(i + 1) % 4]))) for i in range(4))
    mi = add(G.BeamMitreComponent())
    # 1. whole frame (+ T + X) into both inputs -> 4 corner mitres, each corner once; T (end on F0's middle) and X not mitred
    setp(mi, 0, S(*(F + [T, X]))); setp(mi, 1, S(*(F + [T, X])))
    st, jh, e, w, rm = solve(mi)
    L("INFO frame in both: status %s joints %s err %s warn %s remark %s" % (st, jh, e, w, rm))
    pr = joints(jh); L("INFO pairs %s" % pr)
    check("frame in both inputs: 4 mitres, one per corner", not e and len(jh) == 4 and pr == want4, (st, e, pr))
    check("T (meets F0 mid-span) and X get no mitre, both named in the warning", len(w) == 1 and T in w[0] and X in w[0], w)
    check("remark explains the automatic pairing", len(rm) >= 1, rm)
    bi = {b["handle"]: b for b in rpc("model.list", componentId=fr.InstanceGuid.ToString("N"))}
    L("INFO F0 x %s..%s" % (bi[F[0]]["bmin"][0], bi[F[0]]["bmax"][0]))
    check("F0 mitred at both ends (reaches the outer corners -73.05 and 6073.05)", abs(bi[F[0]]["bmin"][0] + 73.05) < 0.05 and abs(bi[F[0]]["bmax"][0] - 6073.05) < 0.05, (bi[F[0]]["bmin"], bi[F[0]]["bmax"]))
    st2, jh2, _, _, _ = solve(mi)
    check("re-solve: unchanged, same 4 joints", st2 == ["unchanged"] * 4 and sorted(jh2) == sorted(jh), (st2, jh2))
    # 2. counts differ: F0 against F1, F3 -> 2 mitres
    setp(mi, 0, S(F[0])); setp(mi, 1, S(F[1], F[3], F[2]))
    st3, jh3, e3, w3, _ = solve(mi)
    L("INFO 1x3: status %s joints %s err %s warn %s raw %s" % (st3, jh3, e3, w3, rpc("joints.read", handles=jh3)))
    pr3 = joints([h for h in jh3 if h])
    check("1 x 3: F0 is cut with F1 and F3 (2 mitres); F2 has no corner with F0 -> warning", not e3 and pr3 == sorted([tuple(sorted((U[0], U[1]))), tuple(sorted((U[0], U[3])))]) and len(w3) == 1 and F[2] in w3[0], (pr3, e3, w3))
    # 3. equal counts that meet in order -> one-to-one (old behaviour)
    setp(mi, 0, S(F[0], F[2])); setp(mi, 1, S(F[1], F[3]))
    st4, jh4, e4, _, rm4 = solve(mi)
    check("2 x 2 that meet in order: one-to-one, no remark", not e4 and joints(jh4) == sorted([tuple(sorted((U[0], U[1]))), tuple(sorted((U[2], U[3])))]) and not rm4, (joints(jh4), e4, rm4))
    # 4. option with one value applies to all pairs
    setp(mi, 0, S(*F)); setp(mi, 1, S(*F)); setp(mi, 2, [GH_Number(5)])
    st5, jh5, e5, _, _ = solve(mi)
    gaps = [{p["name"]: p["value"] for p in j["parameters"]}.get("GapBetMems") for j in rpc("joints.read", handles=jh5)]
    check("gap 5 applied to all 4 mitres", not e5 and gaps == ["5"] * 4, (e5, gaps))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

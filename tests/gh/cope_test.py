#! python 3
# BeamNotch.ByEndSideLengthDepth driven through real components (beam + cope). Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_cope_result.txt"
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
    from Grasshopper.Kernel.Types import GH_Number, GH_String, GH_Point
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    check("AS ready", cli.CheckReady() is None)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    bm = G.StraightBeamByPointsComponent(); bm.CreateAttributes(); d.AddObject(bm, False)
    cp = G.BeamCopeComponent(); cp.CreateAttributes(); d.AddObject(cp, False)
    ccid = cp.InstanceGuid.ToString("N")
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        return ([str(x) for x in c.Params.Output[1].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)],
                [m for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
    S = lambda *a: [GH_String(x) for x in a]
    N = lambda *a: [GH_Number(x) for x in a]
    setp(bm, [GH_Point(Point3d(0, 0, 0)), GH_Point(Point3d(0, 1000, 0))], [GH_Point(Point3d(3000, 0, 0)), GH_Point(Point3d(3000, 1000, 0))], S(SEC))
    st, hd, e = solve(bm)
    check("two beams created", st == ["created", "created"] and not e, (st, e))
    b1, b2 = hd
    def vol(h): return {x["handle"]: x["volume"] for x in rpc("model.list")}.get(h)
    def copes(): return rpc("copes.list", componentId=ccid)
    v1, v2 = None, None
    def beamvol():
        # beam volume via copes.list is only for coped beams; use debug-free path: model.list has no volume, so read through copes.list beamVolume when present
        return {c["beam"]: c["beamVolume"] for c in copes()}
    base = 11754360.0

    setp(cp, S(b1, b2), S("start"), S("upper"), N(100), N(30))
    st, hd, e = solve(cp)
    check("cope two beams -> created", st == ["created", "created"] and not e, (st, e))
    cl = copes()
    check("2 copes listed, end/side/length read back", len(cl) == 2 and all(c["end"] == "kStart" and c["side"] == "kUpper" and c["length"] == 100 for c in cl), cl)
    check("refDepth = depth + 125.7", all(abs(c["refDepth"] - 155.7) < 1e-6 for c in cl), [c["refDepth"] for c in cl])
    check("volume reduced by 213906 on both", all(abs((base - c["beamVolume"]) - 213906) < 1 for c in cl), [base - c["beamVolume"] for c in cl])
    st2, hd2, _ = solve(cp)
    check("resolve unchanged", st2 == ["unchanged", "unchanged"] and hd2 == hd, (st2, hd2, hd))

    setp(cp, S(b1, b2), S("start"), S("upper"), N(100, 200), N(30))
    st3, _, e = solve(cp)
    cl = copes()
    check("change one length -> only it updated", st3 == ["unchanged", "updated"] and not e, (st3, e))
    vs = sorted(round(base - c["beamVolume"]) for c in cl)
    check("volumes now 213906 and 427812", vs == [213906, 427812], vs)
    check("no duplicate cope features after update", len(cl) == 2, len(cl))

    # delete one item by shrinking the list -> cope removed, volume restored
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(30))
    st4, _, e = solve(cp)
    cl = copes()
    check("shrink list -> second cope removed", len(cl) == 1 and cl[0]["beam"] == b1 and not e, (st4, cl))

    # validation (nothing may change)
    before = copes()
    bad = [
        ("end=middle", (S(b1), S("middle"), S("upper"), N(100), N(30)), "End must be"),
        ("side=top", (S(b1), S("start"), S("top"), N(100), N(30)), "Side must be"),
        ("length 0", (S(b1), S("start"), S("upper"), N(0), N(30)), "Length must be"),
        ("depth -5", (S(b1), S("start"), S("upper"), N(100), N(-5)), "Depth must be"),
        ("length >= beam", (S(b1), S("start"), S("upper"), N(3000), N(30)), "shorter than the beam"),
        ("unknown handle", (S("FFFF"), S("start"), S("upper"), N(100), N(30)), "no object with handle"),
        ("same spot twice", (S(b1, b1), S("start"), S("upper"), N(100), N(30)), "already copes"),
        ("count mismatch", (S(b1, b2), S("start", "end", "start"), S("upper"), N(100), N(30)), "1 value or one per beam"),
    ]
    for name, args, frag in bad:
        setp(cp, *args); _, _, e = solve(cp)
        check("rejected: " + name, len(e) == 1 and frag in e[0], e)
    check("rejections changed nothing", copes() == before)

    # depth too shallow to reach the section? depth just above 0 still removes flange material; verify tiny depth
    setp(cp, S(b1), S("start"), S("upper"), N(100), N(1)); st, _, e = solve(cp)
    check("depth 1 accepted (still removes flange)", st == ["updated"] and not e, (st, e))

    # opposite end + lower side on the same beam via a second item
    setp(cp, S(b1, b1), S("start", "end"), S("upper", "lower"), N(100), N(30)); st, _, e = solve(cp)
    cl = copes()
    check("two different spots on one beam", len(cl) == 2 and not e, (st, e, cl))


    # Bake: copes stay, tags removed
    n = cp.BakeToAs()
    check("bake reports 2", n == 2, n)
    check("no tagged copes after bake", len(copes()) == 0)
    d.RemoveObject(cp, False)

    # delete path: new component, create, then remove -> volume restored
    cp2 = G.BeamCopeComponent(); cp2.CreateAttributes(); d.AddObject(cp2, False)
    c2 = cp2.InstanceGuid.ToString("N")
    setp(cp2, S(b2), S("end"), S("lower"), N(100), N(30)); st, _, e = solve(cp2)
    check("second component cope created on beam 2", st == ["created"] and not e, (st, e))
    vol_cut = rpc("copes.list", componentId=c2)[0]["beamVolume"]
    d.RemoveObject(cp2, False)
    check("removing component deletes its cope", rpc("copes.list", componentId=c2) == [])
    L("VOL_CUT " + str(vol_cut))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0]))
    L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

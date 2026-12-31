#! python 3
# PolyBeam mirror . PolyBeam.ByPolyCurve had no mirror input; now it has one,
# applied after refAxis like straight beams. Checks IsCrossSectionMirrored and that the beam's bounding box moves.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_polymirror_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Curve, GH_Boolean
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    pc = G.PolyBeamComponent(); pc.CreateAttributes(); d.AddObject(pc, False); cid = pc.InstanceGuid.ToString("N")
    def inp(n): return [x for x in pc.Params.Input if x.Name == n][0]
    def setn(n, vals):
        p = inp(n); p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
        p.ExpireSolution(False)
    def solve(): pc.ExpireSolution(False); d.NewSolution(False)
    def outs(): return [str(x) for x in pc.Params.Output[0].VolatileData.AllData(True)], [str(x) for x in pc.Params.Output[1].VolatileData.AllData(True)]
    def errs(): return [str(m) for m in pc.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    def listed(): return rpc("model.list", componentId=cid)
    box = lambda x: [round(v, 1) for v in x["bmin"] + x["bmax"]]
    def poly(y0=0): return GH_Curve(PolylineCurve(Polyline([Point3d(0, y0, 0), Point3d(3000, y0, 0), Point3d(5000, y0 + 1500, 0)])))
    names = [p.Name for p in pc.Params.Input]
    check("PolyBeam has an optional 'mirror' input", "mirror" in names and inp("mirror").Optional, names)
    setn("polyCurve", [poly()]); setn("section", [GH_String(SEC)]); setn("refAxis", [GH_String("upperLeft")]); solve()
    h0, st0 = outs(); r0 = listed()[0]; b0 = box(r0)
    L("INFO no mirror: %s %s mirrored=%s box=%s" % (st0, errs(), r0.get("mirrored"), b0))
    check("upperLeft, no mirror: created, mirrored false", st0 == ["created"] and not errs() and r0.get("mirrored") is False, (st0, errs(), r0.get("mirrored")))
    setn("mirror", [GH_Boolean(True)]); solve(); h1, st1 = outs(); r1 = listed()[0]; b1 = box(r1)
    L("INFO mirror: %s %s mirrored=%s box=%s" % (st1, errs(), r1.get("mirrored"), b1))
    check("mirror true: updated, IsCrossSectionMirrored true, refAxis kept", st1 == ["updated"] and r1.get("mirrored") is True and r1.get("refAxis") == "kUpperLeft", (st1, errs(), r1.get("mirrored"), r1.get("refAxis")))
    check("mirror moves the section: bounding box changes", b1 != b0, (b0, b1))
    # the section goes to the other side of the corner, so the mitre changes the volume a little (measured -1.8 %)
    check("volume within 5 % (corner mitre on the other side)", abs(r1["volume"] - r0["volume"]) < 0.05 * r0["volume"], (r0["volume"], r1["volume"]))
    solve(); _, st2 = outs(); check("re-solve unchanged", st2 == ["unchanged"], st2)
    setn("mirror", [GH_Boolean(False)]); solve(); _, st3 = outs(); r3 = listed()[0]
    check("mirror back to false: updated, box back", st3 == ["updated"] and r3.get("mirrored") is False and box(r3) == b0, (st3, r3.get("mirrored"), box(r3), b0))
    # per beam + count error
    setn("polyCurve", [poly(0), poly(4000)]); setn("mirror", [GH_Boolean(True), GH_Boolean(False)]); solve(); r4 = listed()
    check("one mirror per beam", [x.get("mirrored") for x in r4] == [True, False] and not errs(), ([x.get("mirrored") for x in r4], errs()))
    setn("mirror", [GH_Boolean(True), GH_Boolean(False), GH_Boolean(True)]); solve()
    check("3 mirror values for 2 beams: error", any("mirror must have 1 value or one per beam (2)" in e for e in errs()), errs())
    # Beam.RefAxis picker wired in (the user's set-up)
    pk = G.RefAxisPickerComponent(); pk.CreateAttributes(); d.AddObject(pk, False)
    setn("mirror", []); setn("refAxis", []); setn("polyCurve", [poly()])
    inp("refAxis").AddSource(pk.Params.Output[0]); inp("mirror").AddSource(pk.Params.Output[1])
    pk.SetSelected("upperLeft") if hasattr(pk, "SetSelected") else None
    pk.SetMirror(True); d.NewSolution(False); r5 = listed()
    L("INFO picker: %s %s" % ([(x.get("refAxis"), x.get("mirrored")) for x in r5], errs()))
    check("Beam.RefAxis Mirrored ticked -> poly beam mirrored", len(r5) == 1 and r5[0].get("mirrored") is True and not errs(), ([(x.get("refAxis"), x.get("mirrored")) for x in r5], errs()))
    pk.SetMirror(False); d.NewSolution(False); r6 = listed()
    check("Mirrored unticked -> not mirrored", len(r6) == 1 and r6[0].get("mirrored") is False, [x.get("mirrored") for x in r6])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

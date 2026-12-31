#! python 3
# Phase 4.1: FindLinkedComponent. AS selection -> owning GH components are found, selected; unlinked / other-document cases reported.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_find_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Curve, GH_Point, GH_Boolean
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    def add(c, doc=None):
        c.CreateAttributes(); (doc or d).AddObject(c, False); return c
    def setp(c, *vals):
        for i, v in enumerate(vals):
            c.Params.Input[i].PersistentData.Clear()
            for x in v: c.Params.Input[i].SetPersistentData(x)
            c.Params.Input[i].ExpireSolution(False)
    def solve(c):
        c.ExpireSolution(False); c.CollectData(); c.ComputeData()
        outs = [[str(x) for x in p.VolatileData.AllData(True)] for p in c.Params.Output]
        return outs, [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Warning)]
    S = lambda *a: [GH_String(x) for x in a]; N = lambda *a: [GH_Number(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))
    B = lambda v: [GH_Boolean(v)]
    def gid(c): return c.InstanceGuid.ToString("N")

    # owners in this document: a beam component with 2 beams, a plate component with 1 plate
    bc = add(G.StraightBeamByPointsComponent()); bc.NickName = "beams"
    setp(bc, [P(0, 0, 0), P(0, 1000, 0)], [P(3000, 0, 0), P(3000, 1000, 0)], S(SEC)); (bh, _), _, _ = solve(bc)
    pc = add(G.PlateByPolygonComponent()); pc.NickName = "plate"
    setp(pc, [GH_Curve(PolylineCurve(Polyline([Point3d(0, 3000, 0), Point3d(400, 3000, 0), Point3d(400, 3400, 0), Point3d(0, 3400, 0), Point3d(0, 3000, 0)])))], N(20)); (ph, _), _, _ = solve(pc)
    # an owner in ANOTHER document
    d2 = GH_Document(); d2.Enabled = True
    oc = add(G.StraightBeamByPointsComponent(), d2); setp(oc, [P(0, 5000, 0)], [P(3000, 5000, 0)], S(SEC)); (oh, _), _, _ = solve(oc)
    # an unlinked (baked) beam
    kc = add(G.StraightBeamByPointsComponent()); setp(kc, [P(0, 7000, 0)], [P(3000, 7000, 0)], S(SEC)); (kh, _), _, _ = solve(kc)
    kc.BakeToAs(); d.RemoveObject(kc, False); kc.RemovedFromDocument(d)
    check("setup: 2 beams + plate + other-doc beam + baked beam", len(bh) == 2 and len(ph) == 1 and len(oh) == 1 and len(kh) == 1, (bh, ph, oh, kh))

    f = add(G.FindLinkedComponentComponent())
    (c, i, h, u, n), e, w = solve(f)
    check("idle: no outputs, message waiting", c == [] and f.Message == "waiting", (c, f.Message))

    # T1: select one beam of the beam component -> finds the beam component only
    rpc("select.handles", handles=[bh[0]])
    setp(f, B(True)); (c, i, h, u, n), e, w = solve(f)
    check("T1 one beam -> its component, selected", i == [gid(bc)] and h == [bh[0]] and u == [] and n == [] and bc.Attributes.Selected and not pc.Attributes.Selected, (c, i, h, u, n, e, w))
    # same input true again (no rising edge) -> keeps result, no new call
    (c2, i2, _, _, _), _, _ = solve(f)
    check("T1b run stays true: result kept", i2 == i, i2)

    # T2: both beams + plate + other-doc beam + baked beam
    rpc("select.handles", handles=bh + ph + oh + kh)
    setp(f, B(False)); solve(f); setp(f, B(True)); (c, i, h, u, n), e, w = solve(f)
    got = dict(zip(i, h))
    check("T2 two owners found with their handles", set(i) == {gid(bc), gid(pc)} and sorted(got[gid(bc)].split(",")) == sorted(bh) and got[gid(pc)] == ph[0], (c, i, h))
    check("T2 baked beam reported unlinked", u == kh, u)
    check("T2 other-document owner reported + warning", n == [gid(oc)] and any("not in this Grasshopper document" in x for x in w), (n, w))
    check("T2 both owners selected on canvas", bc.Attributes.Selected and pc.Attributes.Selected and not f.Attributes.Selected, "")
    check("T2 component names output", any("beams" in x for x in c) and any("plate" in x for x in c), c)

    # T3: nothing selected
    rpc("select.handles", handles=[])
    setp(f, B(False)); solve(f); setp(f, B(True)); (c, i, h, u, n), e, w = solve(f)
    check("T3 empty AS selection -> warning, no outputs", c == [] and u == [] and any("Nothing usable" in x for x in w), (c, w))

    # T4: menu path Find() directly
    rpc("select.handles", handles=ph)
    k = f.Find()
    check("T4 Find() (menu) returns 1 and selects the plate component", k == 1 and pc.Attributes.Selected and not bc.Attributes.Selected, k)

    # T5: read-only: model unchanged
    st = rpc("model.stats")
    check("T5 model untouched (5 objects: 4 tagged + 1 baked)", st["allTagged"] == 4, st)
    L("RESULT %d failures" % fails[0])
except Exception:
    L("EXCEPTION " + traceback.format_exc())
L("DONE")

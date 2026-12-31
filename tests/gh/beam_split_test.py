#! python 3
# Phase 4.11: Beam.Split (split curves in Grasshopper, one beam per piece) + duplicate-tag release after AS 'Split Beams'.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_split_result.txt"
LIB = ASLL_LIB
log = []; fails = [0]
def L(s):
    log.append(str(s)); open(OUT, "w", encoding="utf8").write("\n".join(log))
def check(name, ok, detail=""):
    L(("PASS  " if ok else "FAIL  ") + name + " " + str(detail)[:400])
    if not ok: fails[0] += 1
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper"); clr.AddReference(LIB.replace("/", "\\") + "AsLiveLink.Contracts.dll"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel
    from Grasshopper.Kernel.Types import GH_Point, GH_String, GH_Number, GH_Curve
    from Rhino.Geometry import Point3d, Arc, Polyline, PolylineCurve, LineCurve, ArcCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    d = GH_Document(); d.Enabled = True
    c = G.BeamSplitComponent(); c.CreateAttributes(); d.AddObject(c, False)
    def setp(i, *vals):
        p = c.Params.Input[i]; p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
        p.ExpireSolution(False)
    line = LineCurve(Point3d(0, 0, 0), Point3d(3000, 0, 0))
    arc = ArcCurve(Arc(Point3d(0, 3000, 0), Point3d(1500, 3500, 0), Point3d(3000, 3000, 0)))
    poly = PolylineCurve(Polyline([Point3d(0, 6000, 0), Point3d(2000, 6000, 0), Point3d(2000, 8000, 0)]))
    setp(0, GH_Curve(line), GH_Curve(arc), GH_Curve(poly)); setp(3, GH_String(SEC))
    def solve():
        d.NewSolution(True)
        e = [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
        r = rpc("model.list", componentId=c.InstanceGuid.ToString("N"))
        return e, sorted(r, key=lambda x: (x["bmin"][1], x["bmin"][0]))
    def desc(r): return [(x["kind"], round(x["bmin"][0], 1), round(x["bmax"][0], 1), round(x["bmin"][1], 1), round(x["bmax"][1], 1)) for x in r]
    # no split points -> one beam per curve
    e, r = solve(); L("INFO none %s" % desc(r))
    check("no split points: 3 beams (straight, bent, poly)", not e and [x["kind"] for x in r] == ["beam", "bent", "poly"], (e, desc(r)))
    # split: line at 1000, arc at its mid, poly at its corner (2000,6000) and at (2000,7000)
    setp(1, GH_Point(Point3d(1000, 0, 0)), GH_Point(Point3d(1500, 3500, 0)), GH_Point(Point3d(2000, 6000, 0)), GH_Point(Point3d(2000, 7000, 0)))
    e, r = solve(); L("INFO split %s" % desc(r))
    ln = [x for x in r if abs(x["bmin"][1] + 73.05) < 1 and x["kind"] == "beam" and x["bmax"][1] < 100]
    check("line split at 1000 -> straight 0..1000 and 1000..3000", not e and sorted((round(x["bmin"][0], 1), round(x["bmax"][0], 1)) for x in ln) == [(0, 1000), (1000, 3000)], (e, desc(ln)))
    bt = [x for x in r if x["kind"] == "bent"]
    check("arc split at its mid -> 2 bent beams, equal volume, sum = whole arc beam (12601551)", len(bt) == 2 and abs(bt[0]["volume"] - bt[1]["volume"]) < 5 and abs(bt[0]["volume"] + bt[1]["volume"] - 12601551) < 30, [round(x["volume"]) for x in bt])
    pl = [x for x in r if x["bmin"][1] > 5000]
    check("polyline split at its corner and at (2000,7000) -> 3 straight beams", len(pl) == 3 and all(x["kind"] == "beam" for x in pl), desc(pl))
    check("pieces output = 7 curves, curveIndex 0,0,1,1,2,2,2", c.Params.Output[2].VolatileData.DataCount == 7 and [int(str(v)) for v in c.Params.Output[3].VolatileData.AllData(True)] == [0, 0, 1, 1, 2, 2, 2], [str(v) for v in c.Params.Output[3].VolatileData.AllData(True)])
    h_before = sorted(x["handle"] for x in r)
    # gap 20
    setp(2, GH_Number(20)); e, r = solve(); ln = [x for x in r if x["kind"] == "beam" and x["bmax"][1] < 100]
    L("INFO gap %s" % desc(r))
    check("gap 20 -> line pieces 0..990 and 1010..3000 (like AS: 1990 / 2010)", not e and sorted((round(x["bmin"][0], 2), round(x["bmax"][0], 2)) for x in ln) == [(0, 990), (1010, 3000)], desc(ln))
    bt = [x for x in r if x["kind"] == "bent"]
    check("gap 20 on the arc -> 2 bent pieces, total volume smaller by about 20 mm of section", len(bt) == 2 and 12601551 - (bt[0]["volume"] + bt[1]["volume"]) > 70000, [round(x["volume"]) for x in bt])
    # drag the line split point -> only the line pieces rebuild
    setp(2, GH_Number(0)); solve()
    hs0 = {x["handle"]: x for x in solve()[1]}
    setp(1, GH_Point(Point3d(1800, 0, 0)), GH_Point(Point3d(1500, 3500, 0)), GH_Point(Point3d(2000, 6000, 0)), GH_Point(Point3d(2000, 7000, 0)))
    e, r = solve(); ln = [x for x in r if x["kind"] == "beam" and x["bmax"][1] < 100]
    check("move split point to 1800 -> 0..1800 and 1800..3000, still 7 beams, other pieces unchanged", not e and len(r) == 7 and sorted((round(x["bmin"][0], 1), round(x["bmax"][0], 1)) for x in ln) == [(0, 1800), (1800, 3000)] and len(set(hs0) & set(x["handle"] for x in r)) == 5, (e, desc(ln), len(set(hs0) & set(x["handle"] for x in r))))
    # errors: point off every curve, point at an end, gap too big
    for pts, gap, word, name in (([Point3d(500, 500, 0)], 0, "not on any curve", "split point off the curves refused"),
                                 ([Point3d(3000, 0, 0)], 0, "at an end", "split point at a curve end refused"),
                                 ([Point3d(1000, 0, 0)], 2500, "too short", "gap longer than a piece refused")):
        setp(1, *[GH_Point(p) for p in pts]); setp(2, GH_Number(gap)); e, r2 = solve()
        check(name + ", model unchanged (7 beams)", any(word in m for m in e) and len(r2) == 7, (e, len(r2)))
    setp(1); setp(2, GH_Number(0)); setp(0, GH_Curve(line)); e, r = solve()
    check("split points removed -> back to one beam per curve", not e and len(r) == 1 and abs(r[0]["bmax"][0] - 3000) < 0.01, (e, desc(r)))
    # ---- AS native split of a GH beam: the tag lands on both pieces; next sync must not crash
    hs = r[0]["handle"]
    # AS commands refuse on a layout tab ("This command only applies to model DWGs"); the GBR template opens on Layout1
    rpc("debug.dwg.cmd", cmd="_TILEMODE 1 "); time.sleep(3)
    objs0 = set(k for k, v in rpc("debug.objects").items() if "StraightBeam" in str(v))
    rpc("select.handles", handles=[hs])
    for cmd in ("_AstM4CommSeparateBeams ", "1500,0,0 ", " "):
        rpc("debug.dwg.cmd", cmd=cmd); time.sleep(4)
    # 2026-12-12: since the owner stamp ("o", copy_in_as), AS split pieces are new objects carrying a copied tag -> like
    # AS COPY they are no longer linked: not listed for the component, not updated, not deleted
    pieces = sorted(k for k, v in rpc("debug.objects").items() if "StraightBeam" in str(v) and k not in objs0)
    r2 = rpc("model.list", componentId=c.InstanceGuid.ToString("N"))
    L("INFO after AS split: linked %s, new pieces %s" % (desc(r2), pieces))
    check("AS split the GH beam into 2 new pieces; neither is linked to the component", len(pieces) == 2 and hs not in pieces and r2 == [], (pieces, desc(r2)))
    e, r3 = solve()
    check("next solve: no error, one new linked beam 0..3000", not e and len(r3) == 1 and r3[0]["handle"] not in pieces and abs(r3[0]["bmax"][0] - 3000) < 0.01, (e, desc(r3)))
    flat = rpc("model.list")   # lists linked objects only
    sel = rpc("select.handles", handles=pieces)
    check("the two AS pieces are not linked and still in the model", not [x for x in flat if x["handle"] in pieces] and not sel["missing"] and sel["selectedCount"] == 2, (sel, [x["handle"] for x in flat]))
    d.RemoveObject(c, False); c.RemovedFromDocument(d); time.sleep(0.5)
    sel2 = rpc("select.handles", handles=pieces)
    check("delete the component: the AS pieces stay (only the new linked beam goes)", not sel2["missing"] and sel2["selectedCount"] == 2 and rpc("model.list", componentId=c.InstanceGuid.ToString("N")) == [], sel2)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

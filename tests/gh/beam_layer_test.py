#! python 3
# Create-beam components: 'layer' input .
# Every beam-creating component in Beams gets an optional 'layer' input (one value or one per beam); the server puts the
# beam on that AutoCAD layer (created when missing). Reads back with debug.layers.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_beamlayer_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number, GH_Line, GH_Arc, GH_Vector
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve, Line, Arc, Vector3d, LineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    def add(c): c.CreateAttributes(); d.AddObject(c, False); return c
    def setn(c, n, vals):
        p = [x for x in c.Params.Input if x.Name == n][0]; p.PersistentData.Clear()
        for v in vals: p.PersistentData.Append(v)
        p.ExpireSolution(False)
    def solve(c): c.ExpireSolution(False); d.NewSolution(False)
    def outs(c): return [str(x) for x in c.Params.Output[0].VolatileData.AllData(True)], [str(x) for x in c.Params.Output[1].VolatileData.AllData(True)]
    def errs(c): return [str(m) for lv in (GH_RuntimeMessageLevel.Error, GH_RuntimeMessageLevel.Warning) for m in c.RuntimeMessages(lv)]
    def layers(hs): return rpc("debug.layers", handles=hs)
    pt = lambda x, y, z=0: GH_Point(Point3d(x, y, z))
    comps = []
    y = [0]
    def Y(): y[0] += 2000; return y[0]
    # one of each create-beam component, all on layer GH_BEAMS
    a = Y(); c = add(G.StraightBeamByPointsComponent()); setn(c, "startPoint", [pt(0, a)]); setn(c, "endPoint", [pt(3000, a)]); setn(c, "section", [GH_String(SEC)]); comps.append(("StraightBeam.ByStartPointEndPoint", c))
    a = Y(); c = add(G.StraightBeamByLineComponent()); setn(c, "line", [GH_Line(Line(Point3d(0, a, 0), Point3d(3000, a, 0)))]); setn(c, "section", [GH_String(SEC)]); comps.append(("StraightBeam.ByLine", c))
    a = Y(); c = add(G.StraightBeamByStartPointDirectionLengthComponent()); setn(c, "start", [pt(0, a)]); setn(c, "direction", [GH_Vector(Vector3d(1, 0, 0))]); setn(c, "length", [GH_Number(3000)]); setn(c, "section", [GH_String(SEC)]); comps.append(("StraightBeam.ByStartPointDirectionLength", c))
    a = Y(); c = add(G.BentBeamComponent()); setn(c, "startPoint", [pt(0, a)]); setn(c, "pointOnArc", [pt(1500, a + 400)]); setn(c, "endPoint", [pt(3000, a)]); setn(c, "section", [GH_String(SEC)]); comps.append(("BentBeam.ByStartPointEndPoint", c))
    a = Y(); c = add(G.BentBeamByArcComponent()); setn(c, "arc", [GH_Arc(Arc(Point3d(0, a, 0), Point3d(1500, a + 400, 0), Point3d(3000, a, 0)))]); setn(c, "section", [GH_String(SEC)]); comps.append(("BentBeam.ByArc", c))
    a = Y(); c = add(G.PolyBeamComponent()); setn(c, "polyCurve", [GH_Curve(PolylineCurve(Polyline([Point3d(0, a, 0), Point3d(1500, a, 0), Point3d(3000, a + 800, 0)])))]); setn(c, "section", [GH_String(SEC)]); comps.append(("PolyBeam.ByPolyCurve", c))
    a = Y(); c = add(G.BeamByCurveComponent()); setn(c, "curve", [GH_Curve(LineCurve(Point3d(0, a, 0), Point3d(3000, a, 0)))]); setn(c, "section", [GH_String(SEC)]); comps.append(("Beam.ByCurve", c))
    a = Y(); c = add(G.UnFoldedBeamByPolyCurveComponent()); setn(c, "polyCurve", [GH_Curve(PolylineCurve(Polyline([Point3d(0, a, 0), Point3d(0, a + 200, 0), Point3d(0, a + 200, 150)])))])
    setn(c, "startPoint", [pt(0, a)]); setn(c, "endPoint", [pt(3000, a)]); setn(c, "thickness", [GH_Number(8)]); setn(c, "orientation", [GH_Vector(Vector3d(0, 0, 1))]); comps.append(("UnFoldedBeam.ByPolyCurve", c))
    a = Y(); c = add(G.UnFoldedBeamByArcComponent()); setn(c, "arc", [GH_Arc(Arc(Point3d(0, a, 0), Point3d(0, a + 150, 80), Point3d(0, a + 300, 0)))])
    setn(c, "startPoint", [pt(0, a)]); setn(c, "endPoint", [pt(3000, a)]); setn(c, "thickness", [GH_Number(8)]); setn(c, "orientation", [GH_Vector(Vector3d(0, 0, 1))]); comps.append(("UnFoldedBeam.ByArc", c))
    a = Y(); c = add(G.UnFoldedBeamByThreePointArcComponent()); setn(c, "startPointCurve", [pt(0, a)]); setn(c, "pointOnCurve", [pt(0, a + 150, 80)]); setn(c, "endPointCurve", [pt(0, a + 300)])
    setn(c, "startPoint", [pt(0, a)]); setn(c, "endPoint", [pt(3000, a)]); setn(c, "thickness", [GH_Number(8)]); setn(c, "orientation", [GH_Vector(Vector3d(0, 0, 1))]); comps.append(("UnFoldedBeam.ByThreePointArc", c))
    for name, c in comps:
        names = [p.Name for p in c.Params.Input]
        li = names.index("layer") if "layer" in names else -1
        check("%s has an optional 'layer' input" % name, li >= 0 and c.Params.Input[li].Optional, names)
    # no layer first: default layer, remember it
    for name, c in comps: solve(c)
    H0 = {name: outs(c)[0] for name, c in comps}
    lay0 = layers([h for hs in H0.values() for h in hs])
    L("INFO no layer: %s" % [(n, [lay0.get(h) for h in H0[n]], errs(c)) for n, c in comps])
    check("all 10 created without a layer", all(len(H0[n]) >= 1 and not errs(c) for n, c in comps), [(n, H0[n], errs(c)) for n, c in comps])
    for name, c in comps:
        setn(c, "layer", [GH_String("GH_BEAMS")]); solve(c)
        h, st = outs(c); lay = layers(h)
        check("%s: layer GH_BEAMS -> beam updated and on GH_BEAMS" % name, len(h) >= 1 and not errs(c) and all(s == "updated" for s in st) and all(lay.get(x) == "GH_BEAMS" for x in h), (st, lay, errs(c)))
    # unchanged on re-solve
    c = comps[0][1]; solve(c); h, st = outs(c)
    check("same layer again: unchanged", st == ["unchanged"], st)
    # one per beam
    setn(c, "startPoint", [pt(0, 30000), pt(0, 31000), pt(0, 32000)]); setn(c, "endPoint", [pt(3000, 30000), pt(3000, 31000), pt(3000, 32000)])
    setn(c, "layer", [GH_String("L_A"), GH_String("L_B"), GH_String("L_C")]); solve(c); h, st = outs(c); lay = layers(h)
    check("one layer per beam: L_A / L_B / L_C", [lay.get(x) for x in h] == ["L_A", "L_B", "L_C"], (st, lay, errs(c)))
    setn(c, "layer", [GH_String("L_A"), GH_String("L_Z"), GH_String("L_C")]); solve(c); h2, st2 = outs(c); lay2 = layers(h2)
    check("change beam 2's layer only: only it updated, now L_Z", st2 == ["unchanged", "updated", "unchanged"] and lay2.get(h2[1]) == "L_Z", (st2, lay2))
    setn(c, "layer", [GH_String("L_A"), GH_String("L_B")]); solve(c)
    check("2 layers for 3 beams: error", any("layer must have 1 value or one per beam (3)" in e for e in errs(c)), errs(c))
    setn(c, "layer", [GH_String("bad<name>")]); solve(c)
    check("invalid layer name: rejected", any("not a valid layer name" in e for e in errs(c)), errs(c))
    # layer input wins over Layer= in properties; Layer= in properties alone also works
    setn(c, "layer", []); setn(c, "properties", [GH_String("Layer=FROM_PROPS")]); solve(c); h3, st3 = outs(c); lay3 = layers(h3)
    check("Layer=FROM_PROPS in properties (no layer input) works", all(lay3.get(x) == "FROM_PROPS" for x in h3) and not errs(c), (lay3, errs(c)))
    setn(c, "layer", [GH_String("INPUT_WINS")]); solve(c); h4, _ = outs(c); lay4 = layers(h4)
    check("layer input wins over Layer= in properties", all(lay4.get(x) == "INPUT_WINS" for x in h4), lay4)
    # material still applied together with a layer
    setn(c, "properties", [GH_String("Material=S355JR")]); solve(c); h5, _ = outs(c)
    pv = rpc("props.read", handles=[h5[0]])[0]["values"]; lay5 = layers(h5)
    check("layer + Material together", pv.get("Material", "").strip() == "S355JR" and lay5.get(h5[0]) == "INPUT_WINS", (pv.get("Material"), lay5))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

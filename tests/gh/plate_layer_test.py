#! python 3
# Create-plate components: 'layer' input .
# Plate.ByFace (surfaces) and the other plate-creating components get an optional 'layer' input (server side is the
# Layer property added for beams). Reads back with debug.layers.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_platelayer_result.txt"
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
    from Grasshopper.Kernel.Data import GH_Path
    from Grasshopper.Kernel.Parameters import Param_Curve
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number, GH_Line, GH_Vector, GH_Plane, GH_Brep
    from Rhino.Geometry import Point3d, Polyline, Line, Vector3d, Plane, Brep, NurbsSurface
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    d = GH_Document(); d.Enabled = True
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
    def closed(*pts):
        pl = Polyline([Point3d(*p) for p in pts] + [Point3d(*pts[0])]); return GH_Curve(pl.ToPolylineCurve())
    def srf(x0, y0, w=1000, h=600):
        return GH_Brep(Brep.CreateFromCornerPoints(Point3d(x0, y0, 0), Point3d(x0 + w, y0, 0), Point3d(x0 + w, y0 + h, 0), Point3d(x0, y0 + h, 0), 0.01))
    comps = []
    y = [0]
    def Y(): y[0] += 2000; return y[0]
    a = Y(); c = add(G.PlateByFaceComponent()); setn(c, "brep", [srf(0, a)]); setn(c, "thickness", [GH_Number(10)]); comps.append(("Plate.ByFace", c))
    a = Y(); c = add(G.PlateByPolygonComponent()); setn(c, "polygon", [closed((0, a, 0), (800, a, 0), (800, a + 500, 0), (0, a + 500, 0))]); setn(c, "thickness", [GH_Number(10)]); comps.append(("Plate.ByPolygon", c))
    a = Y(); c = add(G.PlateByRectangularByCSComponent()); setn(c, "coordinateSystem", [GH_Plane(Plane(Point3d(0, a, 0), Vector3d.ZAxis))]); setn(c, "length", [GH_Number(800)]); setn(c, "width", [GH_Number(500)]); setn(c, "thickness", [GH_Number(10)]); comps.append(("Plate.ByRectanglarByCS", c))
    a = Y(); c = add(G.PlateByRectangularByPointAndNormalComponent()); setn(c, "origin", [pt(0, a)]); setn(c, "normal", [GH_Vector(Vector3d.ZAxis)]); setn(c, "length", [GH_Number(800)]); setn(c, "width", [GH_Number(500)]); setn(c, "thickness", [GH_Number(10)]); comps.append(("Plate.ByRectanglarByPointandNormal", c))
    a = Y(); c = add(G.PlateByThreePointsComponent()); setn(c, "orginPoint", [pt(0, a)]); setn(c, "xDirectionPoint", [pt(800, a)]); setn(c, "yDirectionPoint", [pt(0, a + 500)]); setn(c, "thickness", [GH_Number(10)]); comps.append(("Plate.ByThreePoints", c))
    a = Y(); c = add(G.PlateByTwoDiagonalPointsByCSComponent()); setn(c, "cs", [GH_Plane(Plane.WorldXY)]); setn(c, "cornerPoint1", [pt(0, a)]); setn(c, "cornerPoint2", [pt(800, a + 500)]); setn(c, "thickness", [GH_Number(10)]); comps.append(("Plate.ByTwoDiagonalPointsByCS", c))
    a = Y(); c = add(G.PlateByLengthEdgeComponent()); setn(c, "line", [GH_Line(Line(Point3d(0, a, 0), Point3d(800, a, 0)))]); setn(c, "normal", [GH_Vector(Vector3d.ZAxis)]); setn(c, "width", [GH_Number(500)]); setn(c, "thickness", [GH_Number(10)]); comps.append(("Plate.ByLengthEdge", c))
    a = Y(); fp = add(G.FoldedPlateComponent()); src = Param_Curve(); src.CreateAttributes(); d.AddObject(src, False)
    for cv in [closed((0, a, 0), (600, a, 0), (600, a + 400, 0), (0, a + 400, 0)), closed((0, a + 400, 0), (600, a + 400, 0), (600, a + 400, 300), (0, a + 400, 300))]:
        src.PersistentData.Append(cv, GH_Path(0))
    fp.Params.Input[0].AddSource(src); setn(fp, "thickness", [GH_Number(10)]); comps.append(("FoldedPlate.ByPolygons", fp))
    for name, c in comps:
        names = [p.Name for p in c.Params.Input]
        check("%s has an optional 'layer' input" % name, "layer" in names and c.Params.Input[names.index("layer")].Optional, names)
    for name, c in comps: solve(c)
    H0 = {n: outs(c)[0] for n, c in comps}
    lay0 = layers([h for hs in H0.values() for h in hs])
    L("INFO no layer: %s" % [(n, [lay0.get(h) for h in H0[n]], errs(c)) for n, c in comps])
    check("all 8 created without a layer", all(len(H0[n]) >= 1 and not errs(c) for n, c in comps), [(n, H0[n], errs(c)) for n, c in comps])
    for name, c in comps:
        setn(c, "layer", [GH_String("GH_PLATES")]); solve(c)
        h, st = outs(c); lay = layers(h)
        check("%s: layer GH_PLATES -> updated and on GH_PLATES" % name, len(h) >= 1 and not errs(c) and all(s == "updated" for s in st) and all(lay.get(x) == "GH_PLATES" for x in h), (st, lay, errs(c)))
    c = comps[0][1]; solve(c); _, st = outs(c); check("Plate.ByFace same layer again: unchanged", st == ["unchanged"], st)
    # one per brep, only the changed one updates
    setn(c, "brep", [srf(0, 30000), srf(0, 31000), srf(0, 32000)]); setn(c, "layer", [GH_String("P_A"), GH_String("P_B"), GH_String("P_C")]); solve(c)
    h, st = outs(c); lay = layers(h)
    check("Plate.ByFace one layer per surface: P_A / P_B / P_C", [lay.get(x) for x in h] == ["P_A", "P_B", "P_C"] and not errs(c), (st, lay, errs(c)))
    setn(c, "layer", [GH_String("P_A"), GH_String("P_Z"), GH_String("P_C")]); solve(c); h2, st2 = outs(c); lay2 = layers(h2)
    check("change surface 2's layer only: only it updated", st2 == ["unchanged", "updated", "unchanged"] and lay2.get(h2[1]) == "P_Z", (st2, lay2))
    setn(c, "layer", [GH_String("P_A"), GH_String("P_B")]); solve(c)
    check("2 layers for 3 surfaces: error", any("layer must have 1 value or one per brep (3)" in e for e in errs(c)), errs(c))
    setn(c, "layer", [GH_String("bad<name>")]); solve(c)
    check("invalid layer name: rejected", any("not a valid layer name" in e for e in errs(c)), errs(c))
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

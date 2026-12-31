#! python 3
# Optional `properties` input on BentBeam, PolyBeam and Plate components. Headless Rhino against AS2027.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_propsall_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Point, GH_Curve, GH_Number
    from Rhino.Geometry import Point3d, Polyline, PolylineCurve
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 40000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"
    S = lambda *a: [GH_String(x) for x in a]
    P = lambda x, y, z: GH_Point(Point3d(x, y, z))

    def harness(comp):
        d = GH_Document(); d.Enabled = True
        comp.CreateAttributes(); d.AddObject(comp, False)
        cid = comp.InstanceGuid.ToString("N")
        def setp(*vals):
            for i, v in enumerate(vals):
                comp.Params.Input[i].PersistentData.Clear()
                for x in v: comp.Params.Input[i].SetPersistentData(x)
                comp.Params.Input[i].ExpireSolution(False)
        def solve():
            comp.ExpireSolution(False); comp.CollectData(); comp.ComputeData()
            return ([str(x) for x in comp.Params.Output[1].VolatileData.AllData(True)],
                    [m for m in comp.RuntimeMessages(GH_RuntimeMessageLevel.Error)])
        def listed():
            r = rpc("model.list", componentId=cid)
            for x in r:
                for k in ("volume", "length"):
                    if x.get(k) is not None: x[k] = round(x[k], 2)
            return r
        return setp, solve, listed

    def suite(label, comp, base, nopad):
        """base: positional input values; nopad: placeholder lists for the optional inputs before `properties`."""
        setp, solve, listed = harness(comp)
        setp(*base, *nopad); st, e = solve(); r = listed()[0]
        check(label + ": no properties -> AS defaults", st == ["created"] and not e and r["material"] == "S275JR" and r["note"] == "", (st, e, r))
        st, _ = solve(); check(label + ": re-solve unchanged", st == ["unchanged"], st)
        setp(*base, *nopad, S("Material=S355JR", "Note=floor 2", "ItemNumber=X-9")); st, e = solve(); r = listed()[0]
        check(label + ": three properties -> updated + read back", st == ["updated"] and not e and r["material"] == "S355JR" and r["note"] == "floor 2" and r["itemNumber"] == "X-9" and r["kind"] == label_kind[label], (st, e, r))
        st, _ = solve(); check(label + ": re-solve unchanged", st == ["unchanged"], st)
        setp(*base, *nopad, S("Note=changed", "Material=S355JR", "ItemNumber=X-9")); st, e = solve()
        check(label + ": change one value -> updated", st == ["updated"] and not e and listed()[0]["note"] == "changed", (st, e))
        setp(*base, *nopad, []); st, e = solve(); r = listed()[0]
        check(label + ": clearing returns to AS defaults", st == ["updated"] and not e and r["material"] == "S275JR" and r["note"] == "", (st, e, r))
        before = (rpc("model.stats"), listed())
        for name, props, frag in [("unsupported name", S("Colour=red"), "not supported"), ("no equals sign", S("Material"), "Name=Value"),
                                  ("duplicate name", S("Note=a", "note=b"), "twice"), ("control character", S("Note=a\nb"), "control characters")]:
            setp(*base, *nopad, props); _, e = solve(); check(label + ": rejected " + name, len(e) == 1 and frag in e[0], e)
        after = (rpc("model.stats"), listed())
        check(label + ": rejections changed nothing", after == before, "" if after == before else "BEFORE=%s AFTER=%s" % (json.dumps(before)[:300], json.dumps(after)[:300]))

    label_kind = {"bent": "bent", "poly": "poly", "plate": "plate"}
    suite("bent", G.BentBeamComponent(), ([P(0, 0, 0)], [P(1500, 500, 0)], [P(3000, 0, 0)], S(SEC)), ([], ))
    suite("poly", G.PolyBeamComponent(), ([GH_Curve(PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(2000, 0, 0), Point3d(2000, 1000, 0), Point3d(4000, 1000, 0)])))], S(SEC)), ([], [], ))
    sq = GH_Curve(PolylineCurve(Polyline([Point3d(0, 0, 0), Point3d(400, 0, 0), Point3d(400, 300, 0), Point3d(0, 300, 0), Point3d(0, 0, 0)])))
    suite("plate", G.PlateByPolygonComponent(), ([sq], [GH_Number(12.0)]), ())
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

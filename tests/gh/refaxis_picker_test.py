#! python 3
# Phase 4.10: Beam.RefAxis picker -> StraightBeam refAxis (headless Rhino + AS2027).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_refpick_result.txt"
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
    from Grasshopper.Kernel import GH_Document, GH_RuntimeMessageLevel, GH_DocumentIO
    from Grasshopper.Kernel.Types import GH_Point, GH_String
    from Rhino.Geometry import Point3d
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"   # h 251.4, b 146.1
    d = GH_Document(); d.Enabled = True
    pk = G.RefAxisPickerComponent(); pk.CreateAttributes(); d.AddObject(pk, False)
    pk.Attributes.PerformLayout()
    a = pk.Attributes
    # every dot: its centre hit-tests back to itself, and distinct dots are > 12 px apart
    keys = list(G.RefAxisPickerComponent.Keys)
    centers = {k: a.DotCenter(k) for k in keys}
    check("each dot centre hit-tests to its own key", all(a.KeyAt(centers[k]) == k for k in keys), [(k, a.KeyAt(centers[k])) for k in keys])
    mind = min(((centers[p].X - centers[q].X) ** 2 + (centers[p].Y - centers[q].Y) ** 2) ** 0.5 for p in keys for q in keys if p < q)
    check("dots at least 12 px apart (clickable)", mind >= 12, mind)
    check("dots inside the component bounds", all(a.Bounds.Contains(c) for c in centers.values()), str(a.Bounds))
    check("default output sysSys", pk.Selected == "sysSys", pk.Selected)
    outs = [p.Name for p in pk.Params.Output]
    check("outputs in order refAxis, mirror, angle", outs == ["refAxis", "mirror", "angle"], outs)

    bc = G.StraightBeamByPointsComponent(); bc.CreateAttributes(); d.AddObject(bc, False)
    bc.Params.Input[0].SetPersistentData(GH_Point(Point3d(0, 0, 0))); bc.Params.Input[1].SetPersistentData(GH_Point(Point3d(3000, 0, 0)))
    bc.Params.Input[2].SetPersistentData(GH_String(SEC))
    bc.Params.Input[3].AddSource(pk.Params.Output[0])
    def solve():
        d.NewSolution(False)
        r = rpc("model.list", componentId=bc.InstanceGuid.ToString("N"))
        return r[0] if r else None, [str(m) for m in bc.RuntimeMessages(GH_RuntimeMessageLevel.Error)]
    res = {}
    for k in keys:
        ok = pk.Select(k); row, e = solve()
        res[k] = (row and row["refAxis"], row and (row["bmin"][1], row["bmin"][2], row["bmax"][1], row["bmax"][2]))
        L("INFO %-13s -> %s y/z box %s %s" % (k, res[k][0], res[k][1], e))
        check("pick %s -> beam refAxis k%s%s" % (k, k[0].upper(), k[1:]), ok and not e and row and row["refAxis"].lower() == ("k" + k).lower(), (row and row["refAxis"], e))
    # position sanity: upper* puts the body below the system line, lower* above; left/right opposite in y
    zmax = {k: res[k][1][3] for k in keys}; zmin = {k: res[k][1][1] for k in keys}; ymin = {k: res[k][1][0] for k in keys}; ymax = {k: res[k][1][2] for k in keys}
    check("upper row: body top at z 0 (hangs below)", all(abs(zmax[k]) < 0.01 for k in ("upperLeft", "upperSys", "upperRight")), {k: zmax[k] for k in keys})
    check("lower row: body bottom at z 0", all(abs(zmin[k]) < 0.01 for k in ("lowerLeft", "lowerSys", "lowerRight")), {k: zmin[k] for k in keys})
    check("left and right column on opposite sides in y", abs(ymin["midLeft"]) < 0.01 or abs(ymax["midLeft"]) < 0.01, (ymin["midLeft"], ymax["midLeft"], ymin["midRight"], ymax["midRight"]))
    check("midLeft and midRight mirror each other", abs(ymin["midLeft"] + ymax["midRight"]) < 0.01 and abs(ymax["midLeft"] + ymin["midRight"]) < 0.01, (ymin["midLeft"], ymax["midLeft"], ymin["midRight"], ymax["midRight"]))
    check("bad key refused", not pk.Select("middle"), pk.Selected)

    # ---- angle + mirror (wired like the canvas: picker angle/mirror -> beam angle/mirror)
    pk.Select("sysSys")
    bc.Params.Input[7].AddSource(pk.Params.Output[2]); bc.Params.Input[5].AddSource(pk.Params.Output[1])
    angs = list(G.RefAxisPickerComponent.Angles)
    ac = {x: a.AngleCenter(x) for x in angs}
    check("each angle dot hit-tests to its angle; 0 deg at the top", all(a.AngleAt(ac[x]) == x for x in angs) and ac[0].Y < ac[180].Y and abs(ac[0].X - ac[180].X) < 0.5, [(x, a.AngleAt(ac[x])) for x in angs])
    check("angle dots and offset dots do not overlap the mirror box", all(not a.MirrorBox.Contains(c) for c in list(ac.values()) + list(centers.values())), str(a.MirrorBox))
    rot = {}
    for x in (0, 90, 45, 180, 270):
        pk.SelectAngle(x); row, e = solve(); rot[x] = row and (0, row["bmin"][1], row["bmin"][2], row["bmax"][1], row["bmax"][2])
        L("INFO angle %s -> %s %s" % (x, rot[x], e))
        check("angle %s: beam built, no error" % x, row and not e, e)
    # 0: y +-73.05, z +-125.7 ; 90: y/z swapped ; 180/270 same boxes as 0/90 (symmetric section) ; 45: box grows in both
    y0, z0 = rot[0][3], rot[0][4]; y90, z90 = rot[90][3], rot[90][4]
    check("90 deg swaps the section's y and z extent", abs(y0 - 73.05) < 0.02 and abs(z0 - 125.7) < 0.02 and abs(y90 - 125.7) < 0.02 and abs(z90 - 73.05) < 0.02, (rot[0], rot[90]))
    check("45 deg: both extents larger than half flange", rot[45][3] > 100 and rot[45][4] > 100, rot[45])
    check("180 / 270 deg boxes equal 0 / 90 (symmetric UB)", abs(rot[180][3] - y0) < 0.02 and abs(rot[270][4] - z90) < 0.02, (rot[180], rot[270]))
    pk.SelectAngle(0); pk.Select("midLeft"); row0, _ = solve()
    pk.SetMirror(True); row, e = solve()
    check("mirror with midLeft: mirrored read back, section flips to the other side (y 0..146.1)", row and row["mirrored"] and not e and abs(row["bmin"][1]) < 0.02 and abs(row["bmax"][1] - 146.1) < 0.02, (row0 and (row0["bmin"], row0["bmax"]), row and (row["mirrored"], row["bmin"], row["bmax"]), e))
    check("bad angle refused", not pk.SelectAngle(30), pk.Angle)
    pk.SetMirror(False)
    pk.Select("upperLeft"); pk.SelectAngle(90); pk.SetMirror(True)
    p = ASLL_TMP + "/refpick.gh"; GH_DocumentIO(d).SaveQuiet(p)
    io = GH_DocumentIO(); io.Open(p); v = [o for o in io.Document.Objects if isinstance(o, G.RefAxisPickerComponent)]
    check("save + reopen keeps refAxis, angle and mirror", len(v) == 1 and v[0].Selected == "upperLeft" and v[0].Angle == 90 and v[0].Mirror, [(o.Selected, o.Angle, o.Mirror) for o in v])
    d.RemoveObject(bc, False); time.sleep(0.5)
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

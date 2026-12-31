#! python 3
# Phase 4.12: Bolt.SetSize / Bolt.SetLayout / Anchor.SetSize / Weld.SetProperties on EXISTING objects
# (created through the sync RPCs, then baked so they are plain AS objects).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, json, time, traceback
OUT = ASLL_TMP + "/gh_connmod_result.txt"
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
    from Grasshopper.Kernel.Types import GH_String, GH_Number, GH_Integer
    import AsLiveLink.Gh as G
    cli = G.AsClient.Instance
    def rpc(method, **kw): return json.loads(str(cli.CallJson(method, json.dumps(kw), 60000)))
    for i in range(90):
        if cli.CheckReady() is None: break
        time.sleep(2)
    def plate(cid, z, t):
        r = rpc("plates.sync", componentId=cid, items=[{"index": 0, "points": [[0, 0, z], [600, 0, z], [600, 400, z], [0, 400, z]], "thickness": t}])
        return r["items"][0]["handle"]
    P = lambda i: "00000000000000000000000000c0%04d" % i
    pa, pb = plate(P(1), 0, 20), plate(P(2), 20, 20)
    pc = plate(P(3), 200, 20); pd = plate(P(4), 400, 30); pw1, pw2 = plate(P(5), 600, 20), plate(P(6), 620, 20)
    rb = rpc("boltrects.sync", componentId=P(10), items=[{"index": 0, "origin": [300, 200, 40], "xDir": [1, 0, 0], "yDir": [0, 1, 0], "nx": 3, "ny": 2, "dx": 100, "dy": 100, "diameter": 20, "connectTo": [pa, pb]}])["items"][0]
    cb = rpc("circbolts.sync", componentId=P(11), items=[{"index": 0, "origin": [300, 200, 220], "xDir": [1, 0, 0], "yDir": [0, 1, 0], "count": 6, "radius": 100, "diameter": 20, "connectTo": [pc]}])["items"][0]
    an = rpc("anchors.sync", componentId=P(12), items=[{"index": 0, "origin": [300, 200, 430], "xDir": [1, 0, 0], "yDir": [0, 1, 0], "nx": 2, "ny": 2, "dx": 200, "dy": 200, "location": 0, "connectTo": [pd]}])["items"][0]
    wl = rpc("welds.sync", componentId=P(13), items=[{"index": 0, "kind": "line", "points": [[0, 0, 620], [600, 0, 620]], "connectTo": [pw1, pw2]}])["items"][0]
    L("INFO made %s" % [(x["status"], x["handle"], x.get("error")) for x in (rb, cb, an, wl)])
    for i in range(1, 14):
        try: rpc("component.bake", componentId=P(i))
        except Exception: pass
    RB, CB, AN, WL = rb["handle"], cb["handle"], an["handle"], wl["handle"]
    def rd(h): return rpc("connmod.read", handles=[h])[0]
    r0 = {h: rd(h) for h in (RB, CB, AN, WL)}
    L("INFO before " + json.dumps(r0)[:900])
    check("setup: rect 6 bolts M20 through 2 plates (6 holes each), circle 6, anchor 4, weld line kTWeld 6/6", r0[RB]["bolts"] == 6 and [p["holes"] for p in r0[RB]["parts"]] == [6, 6] and r0[CB]["bolts"] == 6 and r0[AN]["bolts"] == 4 and r0[WL]["values"]["weld"]["typeUpper"] == "kTWeld", "")

    d = GH_Document(); d.Enabled = True
    def comp(cls, handles):
        c = cls(); c.CreateAttributes(); d.AddObject(c, False)
        c.Params.Input[0].PersistentData.Clear()
        for h in handles: c.Params.Input[0].PersistentData.Append(GH_String(h))
        return c
    def setv(c, name, val):
        p = [q for q in c.Params.Input if q.Name == name][0]; p.PersistentData.Clear()
        if val is not None: p.PersistentData.Append(GH_String(val) if isinstance(val, str) else (GH_Integer(val) if isinstance(val, int) else GH_Number(val)))
        p.ExpireSolution(False)
    def solve(c):
        d.NewSolution(True); return [str(m) for m in c.RuntimeMessages(GH_RuntimeMessageLevel.Error)], [str(v) for v in c.Params.Output[1].VolatileData.AllData(True)]

    # ---- Bolt.SetSize
    bs = comp(G.BoltSetSizeComponent, [RB, CB])
    setv(bs, "diameter", 24.0); e, st = solve(bs); a, b = rd(RB), rd(CB)
    check("SetSize diameter 24 on rect + circle bolts: M24 read back, part name M24", not e and st == ["created", "created"] and a["values"]["bolt"]["diameter"] == "24" and "M24" in (a["name"] or "") and b["values"]["bolt"]["diameter"] == "24", (e, st, a["name"]))
    setv(bs, "grade", "10.9"); e, st = solve(bs); a = rd(RB)
    check("grade 10.9 refused: XOX has no 10.9 in the GBR bolt table (only 4.6 / 8.8 / HSFG)", any("bolt table" in m for m in e) and a["values"]["bolt"]["grade"] == "8.8", (e, a["values"]["bolt"]))
    setv(bs, "grade", "4.6"); e, st = solve(bs); a = rd(RB)
    check("+ grade 4.6 -> grade and name 4.6, diameter still 24", not e and a["values"]["bolt"]["grade"] == "4.6" and "4.6" in a["name"] and a["values"]["bolt"]["diameter"] == "24", (e, a["values"]["bolt"], a["name"]))
    e, st = solve(bs); check("re-solve -> unchanged", not e and st == ["unchanged", "unchanged"], st)
    for key, val, word in (("diameter", 17.0, "bolt table"), ("grade", "99.9", "bolt table"), ("standard", "NO SUCH STD", "bolt table"), ("assembly", "NoSuchSet", "bolt table"), ("diameter", -5.0, "out of range")):
        keep = rd(RB)["values"]["bolt"]
        setv(bs, key, val); e, st = solve(bs); now = rd(RB)["values"]["bolt"]
        check("SetSize %s=%s refused, bolt unchanged" % (key, val), any(word in m for m in e) and now == keep, (e, now))
        setv(bs, key, {"diameter": 24.0, "grade": "4.6"}.get(key)); solve(bs)
    setv(bs, "grade", None); e, st = solve(bs); a = rd(RB)
    check("grade input removed -> grade back to original 8.8, diameter stays 24", not e and a["values"]["bolt"]["grade"] == "8.8" and a["values"]["bolt"]["diameter"] == "24", (e, a["values"]["bolt"]))

    # ---- Bolt.SetLayout
    bl = comp(G.BoltSetLayoutComponent, [RB])
    setv(bl, "nx", 4); setv(bl, "dx", 80.0); e, st = solve(bl); a = rd(RB)
    check("SetLayout nx 4 dx 80 -> 8 bolts and 8 holes in both plates, dx 80 after reconnect", not e and a["bolts"] == 8 and [p["holes"] for p in a["parts"]] == [8, 8] and a["values"]["layout"]["dx"] == "80", (e, a["bolts"], a["parts"], a["values"].get("layout")))
    setv(bl, "nx", 9); setv(bl, "dx", 100.0); e, st = solve(bl); a = rd(RB)
    check("nx 9 dx 100 (off the 600 plate) refused, still 8 bolts / 8 holes", any("off part" in m for m in e) and a["bolts"] == 8 and [p["holes"] for p in a["parts"]] == [8, 8], (e, a["bolts"], a["parts"]))
    setv(bl, "nx", 4); setv(bl, "dx", 80.0); solve(bl)
    blc = comp(G.BoltSetLayoutComponent, [CB]); setv(blc, "count", 8); setv(blc, "radius", 150.0); e, st = solve(blc); b = rd(CB)
    check("SetLayout circle count 8 radius 150 -> 8 bolts, plate 8 holes", not e and b["bolts"] == 8 and [p["holes"] for p in b["parts"]] == [8], (e, b["bolts"], b["parts"]))
    bad = comp(G.BoltSetLayoutComponent, [CB]); setv(bad, "nx", 3); e, st = solve(bad)
    check("nx on a circular pattern refused", any("circular" in m for m in e), e)
    d.RemoveObject(bad, False)
    cl = comp(G.BoltSetLayoutComponent, [CB]); setv(cl, "radius", 120.0); e, st = solve(cl)
    check("second component on the same layout refused", any("another component" in m for m in e), e)
    d.RemoveObject(cl, False)

    # ---- Anchor.SetSize
    asz = comp(G.AnchorSetSizeComponent, [AN])
    setv(asz, "diameter", 24.0); e, st = solve(asz); a = rd(AN)
    check("Anchor diameter 24 -> M24, AS picks the length", not e and a["values"]["anchor"]["diameter"] == "24" and float(a["values"]["anchor"]["length"]) > 300, (e, a["values"]["anchor"]))
    setv(asz, "length", 500.0); e, st = solve(asz); a = rd(AN)
    check("+ length 500 -> 500", not e and a["values"]["anchor"]["length"] == "500", (e, a["values"]["anchor"]))
    setv(asz, "diameter", 17.0); e, st = solve(asz); a = rd(AN)
    check("anchor diameter 17 refused (not in the anchor table), stays M24 x 500", any("anchor table" in m for m in e) and a["values"]["anchor"]["diameter"] == "24", (e, a["values"]["anchor"]))
    setv(asz, "diameter", 24.0); solve(asz)
    sb = comp(G.BoltSetSizeComponent, [AN]); setv(sb, "diameter", 24.0); e, st = solve(sb)
    check("Bolt.SetSize on an anchor refused", any("not a bolt pattern" in m for m in e), e); d.RemoveObject(sb, False)

    # ---- Weld.SetProperties
    ws = comp(G.WeldSetPropertiesComponent, [WL])
    setv(ws, "thicknessUpper", 8.0); setv(ws, "typeLower", "kVWeld"); setv(ws, "mainText", "A1"); e, st = solve(ws); w = rd(WL)["values"]["weld"]
    check("Weld upper 8, lower kVWeld, text A1 read back; lower thickness still 6", not e and w["thicknessUpper"] == "8" and w["typeLower"] == "kVWeld" and w["mainText"] == "A1" and w["thicknessLower"] == "6", (e, w))
    setv(ws, "typeUpper", "kNoSuchWeld"); e, st = solve(ws)
    check("unknown weld type refused", any("unknown weld type" in m for m in e), e)
    setv(ws, "typeUpper", None); setv(ws, "thicknessLower", 0.0); e, st = solve(ws)
    check("lower thickness 0 refused", any("out of range" in m for m in e), e); setv(ws, "thicknessLower", None); solve(ws)

    # ---- delete restores, bake keeps
    for c in (bs, bl, blc, ws): d.RemoveObject(c, False)
    time.sleep(1)
    a, b, w = rd(RB), rd(CB), rd(WL)
    check("deleted Bolt.SetSize / SetLayout / Weld: rect back to M20 8.8, 6 bolts, 6+6 holes", a["values"]["bolt"]["diameter"] == "20" and a["values"]["bolt"]["grade"] == "8.8" and a["bolts"] == 6 and [p["holes"] for p in a["parts"]] == [6, 6] and not a["held"], (a["values"], a["bolts"], a["parts"], a["held"]))
    check("circle back to 6 bolts R100, 6 holes", b["bolts"] == 6 and b["values"]["layout"]["radius"] == "100" and [p["holes"] for p in b["parts"]] == [6], (b["bolts"], b["values"], b["parts"]))
    check("weld back to kTWeld 6/6, no text", w["values"]["weld"] == r0[WL]["values"]["weld"], w["values"]["weld"])
    asz.BakeFromMenu(); time.sleep(0.5); a = rd(AN)
    check("Bake Anchor.SetSize -> keeps M24 x 500, record removed, component locked", a["values"]["anchor"]["diameter"] == "24" and a["values"]["anchor"]["length"] == "500" and not a["held"] and asz.Locked, (a["values"]["anchor"], a["held"], asz.Locked))
    d.RemoveObject(asz, False); time.sleep(0.5); a = rd(AN)
    check("deleting the baked component keeps M24 x 500", a["values"]["anchor"]["length"] == "500", a["values"]["anchor"])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

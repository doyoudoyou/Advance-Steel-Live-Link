#! python 3
# Canvases saved before an input was appended (test.4 and older, no 'angle') must open without IO errors,
# keep their wires and persistent data, and get the new input with its default.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
OUT = ASLL_TMP + "/gh_oldcanvas_result.txt"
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
    clr.AddReference("Grasshopper"); clr.AddReference("GH_IO"); clr.AddReference(LIB.replace("/", "\\") + "ASLL.LiveLink.gha")
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    import AsLiveLink.Gh as G
    docs = os.path.join(os.path.expanduser("~"), "Documents")
    files = sorted(f for f in os.listdir(docs) if f.startswith("ASLL_") and f.endswith(".gh"))
    check("found the example canvases", len(files) >= 10, files)
    for f in files:
        a = GH_Archive(); a.ReadFromFile(os.path.join(docs, f))
        d = GH_Document(); ok = a.ExtractObject(d, "Definition")
        errs = [str(m.Message) for m in a.Messages if str(m.Type).lower() != "info"]
        check("%s opens without IO errors" % f, ok and not errs, errs)
        if errs:
            for o in d.Objects:
                if hasattr(o, "Params"): L("INFO   %s in=%d out=%d" % (o.Name, o.Params.Input.Count, o.Params.Output.Count))
        # wires / data: every saved source GUID still connected
        x = a.Serialize_Xml(); nsrc = x.count('name="Source"')
        nwired = sum(p.SourceCount for o in d.Objects if hasattr(o, "Params") for p in o.Params.Input)
        nwired += sum(o.SourceCount for o in d.Objects if hasattr(o, "SourceCount") and not hasattr(o, "Params"))
        check("%s keeps all %d wires" % (f, nsrc), nwired == nsrc, (nwired, nsrc))
        beams = [o for o in d.Objects if hasattr(o, "Params") and any(p.Name == "angle" for p in o.Params.Input) and o.Name not in ("Beam.Split", "AS.Rotate")]   # Beam.Split (4.11) was created with angle mid-list; only components that got angle appended are checked
        if beams:
            had = 'name="angle"' in x or '>angle<' in x   # canvas saved after 4.10 (angle already there, may be wired)
            # 2026-11-25: bakeColor / bake appended after; 2026-12-07: layer after angle, then PolyBeam's mirror -> own inputs = those before 'layer'
            own = lambda o: [q for q in o.Params.Input if q.Name not in ("bakeColor", "bake")][:[q.Name for q in o.Params.Input].index("layer")] if "layer" in [q.Name for q in o.Params.Input] else [q for q in o.Params.Input if q.Name not in ("bakeColor", "bake")]
            lay = [[q for q in o.Params.Input if q.Name == "layer"] for o in beams]
            hadLay = 'name="layer"' in x or '>layer<' in x
            pm = [o for o in beams if o.Name == "PolyBeam.ByPolyCurve"]
            hadLay0 = 'name="layer"' in x or '>layer<' in x   # files saved before 2026-12-07 have neither layer nor the PolyBeam mirror
            check("%s: PolyBeam got 'mirror' after layer%s" % (f, "" if hadLay0 else ", added empty"), all([q.Name for q in o.Params.Input][-3:] == ["mirror", "bakeColor", "bake"] for o in pm) and (hadLay0 or all(o.Params.Input[o.Params.Input.Count - 3].SourceCount == 0 and o.Params.Input[o.Params.Input.Count - 3].PersistentData.DataCount == 0 for o in pm)), [[q.Name for q in o.Params.Input] for o in pm])
            check("%s: beam components got 'layer' right after angle%s" % (f, "" if hadLay else ", added empty"), all(len(l) == 1 and o.Params.Input.IndexOf(l[0]) == o.Params.Input.IndexOf(own(o)[-1]) + 1 and (hadLay or (l[0].SourceCount == 0 and l[0].PersistentData.DataCount == 0)) for o, l in zip(beams, lay)), [(o.Name, [q.Name for q in o.Params.Input]) for o in beams][:3])
            last = [own(o)[-1] for o in beams]
            hadBake = 'name="bakeColor"' in x or '>bakeColor<' in x   # canvas saved after 2026-11-25 (inputs already there, may be wired)
            check("%s: beam components end with bakeColor, bake%s" % (f, "" if hadBake else " (added empty)"), all([q.Name for q in o.Params.Input][-2:] == ["bakeColor", "bake"] and (hadBake or all(q.SourceCount == 0 and q.PersistentData.DataCount == 0 for q in list(o.Params.Input)[-2:])) for o in beams), [(o.Name, [q.Name for q in o.Params.Input][-3:]) for o in beams][:3])
            check("%s: beam components have angle as last input%s" % (f, "" if had else ", added empty"), all(p.Name == "angle" and (had or (p.SourceCount == 0 and p.PersistentData.DataCount == 0)) for p in last), [(o.Name, o.Params.Input[o.Params.Input.Count - 1].SourceCount) for o in beams])
    L("RESULT: " + ("PASS" if fails[0] == 0 else "FAIL (%d)" % fails[0])); L("DONE")
except Exception as ex:
    L("EXCEPTION " + repr(ex) + "\n" + traceback.format_exc())

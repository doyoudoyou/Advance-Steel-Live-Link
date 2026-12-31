#! python 3
# Writes docs/COMPONENTS.md from the installed plug-in, so the list always matches the code.
# Run inside Rhino with ASLL.LiveLink installed: -_RunPythonScript <this file>
# Output path: %ASLL_COMPONENTS_MD%, or docs/COMPONENTS.md of this repo.
import os, clr, System, traceback
OUT = os.environ.get("ASLL_COMPONENTS_MD") or os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "docs", "COMPONENTS.md")
ORDER = ["Beams", "Plates", "Features", "Bolts", "Welds", "Joints", "Modify", "Extract", "Properties", "Assembly", "Selection", "Drawing"]
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    import Grasshopper
    from Grasshopper.Kernel import GH_Exposure
    ps = [p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Category == "AS Live Link"]
    esc = lambda s: str(s).replace("|", "\\|").replace("\r", "").replace("\n", " ")
    hid = [p for p in ps if p.Exposure == GH_Exposure.hidden]; vis = [p for p in ps if p.Exposure != GH_Exposure.hidden]
    o = ["# Components", "", "Generated from the plug-in by `tools/list_components.py`; do not edit by hand.", "",
         "%d components: %d on the \"AS Live Link\" tab, %d hidden (kept so old files still open)." % (len(ps), len(vis), len(hid)), "",
         "Optional inputs are in *italics*. Every component that creates objects also ends with the optional inputs `bakeColor` and `bake`; they are left out below.", ""]
    subs = sorted({p.Desc.SubCategory for p in vis}, key=lambda s: (ORDER.index(s) if s in ORDER else 99, s))
    for s in subs:
        g = sorted([p for p in vis if p.Desc.SubCategory == s], key=lambda p: p.Desc.Name)
        o += ["## %s (%d)" % (s, len(g)), "", "| Component | What it does | Inputs | Outputs |", "|---|---|---|---|"]
        for p in g:
            c = p.CreateInstance(); ins = outs = ""
            if hasattr(c, "Params"):
                ins = ", ".join(("*%s*" if q.Optional or q.DataType.ToString() == "local" else "%s") % q.Name for q in c.Params.Input if q.Name not in ("bakeColor", "bake"))
                outs = ", ".join(q.Name for q in c.Params.Output)
            o.append("| `%s` | %s | %s | %s |" % (p.Desc.Name, esc(p.Desc.Description), ins, outs))
        o.append("")
    if hid: o += ["## Hidden (%d)" % len(hid), ""] + ["- `%s`: %s" % (p.Desc.Name, esc(p.Desc.Description)) for p in sorted(hid, key=lambda p: p.Desc.Name)] + [""]
    text = "\n".join(o)
except Exception as ex:
    text = "EXCEPTION " + repr(ex) + traceback.format_exc()
open(OUT, "w", encoding="utf-8", newline="\n").write(text)

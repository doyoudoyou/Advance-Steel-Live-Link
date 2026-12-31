#! python 3
# Phase 4.12 canvas: existing bolts / anchor / weld are made by the "setup" step (setup_connmod in the runner) and baked;
# their handles are written to %LOCALAPPDATA%\asll_tests\connmod_handles.json. This canvas wires:
#   Bolt.SetSize (rect + circle bolts): value list D (M16 / M20 / M24), grade (4.6 / 8.8)
#   Bolt.SetLayout (rect bolts): nx slider 2..5, dx slider 60..120
#   Anchor.SetSize: value list D (M20 / M24 / M30)
#   Weld.SetProperties: upper thickness slider 4..12, lower type value list (kTWeld / kVWeld / kIWeld)
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_connmod.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, json, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_connmod.gh")
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_NumberSlider, GH_ValueList, GH_ValueListItem
    from Grasshopper.Kernel.Parameters import Param_String
    from Grasshopper.Kernel.Types import GH_String
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    h = json.load(open(os.path.join(ASLL_TMP, "connmod_handles.json")))
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def handles(nick, hs, x, y):
        q = Param_String(); q.NickName = nick
        for v in hs: q.PersistentData.Append(GH_String(v))
        return place(q, x, y)
    def slider(nick, lo, hi, val, x, y, dec=0):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = dec; s.SetSliderValue(System.Decimal(val)); s.NickName = nick; return place(s, x, y)
    def vlist(nick, items, x, y):
        v = GH_ValueList(); v.CreateAttributes(); v.ListItems.Clear(); v.NickName = nick
        for name, expr in items: v.ListItems.Add(GH_ValueListItem(name, expr))
        v.SelectItem(0); return place(v, x, y)
    def inp(c, name): return [q for q in c.Params.Input if q.Name == name][0]
    bs = place(G.BoltSetSizeComponent(), 420, 40); inp(bs, "steelObject").AddSource(handles("rect + circle bolts", [h["rect"], h["circle"]], 200, 20))
    inp(bs, "diameter").AddSource(vlist("bolt D", [("M20", "20"), ("M16", "16"), ("M24", "24")], 200, 70))
    inp(bs, "grade").AddSource(vlist("grade", [("8.8", "\"8.8\""), ("4.6", "\"4.6\"")], 200, 120))
    bl = place(G.BoltSetLayoutComponent(), 420, 220); inp(bl, "steelObject").AddSource(handles("rect bolts", [h["rect"]], 200, 200))
    inp(bl, "nx").AddSource(slider("nx", 2, 5, 3, 20, 240)); inp(bl, "dx").AddSource(slider("dx", 60, 120, 100, 20, 280))
    asz = place(G.AnchorSetSizeComponent(), 420, 380); inp(asz, "steelObject").AddSource(handles("anchor", [h["anchor"]], 200, 360))
    inp(asz, "diameter").AddSource(vlist("anchor D", [("M20", "20"), ("M24", "24"), ("M30", "30")], 200, 400))
    ws = place(G.WeldSetPropertiesComponent(), 420, 500); inp(ws, "steelObject").AddSource(handles("weld line", [h["weld"]], 200, 480))
    inp(ws, "thicknessUpper").AddSource(slider("upper thickness", 4, 12, 6, 20, 520))
    inp(ws, "typeLower").AddSource(vlist("lower type", [("kTWeld", "\"kTWeld\""), ("kVWeld", "\"kVWeld\""), ("kIWeld", "\"kIWeld\"")], 200, 560))
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_connmod.txt"), "w").write("\n".join(lines))

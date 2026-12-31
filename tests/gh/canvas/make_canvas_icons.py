#! python 3
# Every AS Live Link component on one canvas, grouped by subcategory, for an icon check (no inputs wired).
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_icons.gh")
lines = []
try:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from System.Drawing import PointF
    doc = GH_Document(); doc.Enabled = False
    proxies = sorted([p for p in Grasshopper.Instances.ComponentServer.ObjectProxies if p.Desc.Category == "AS Live Link"], key=lambda p: (p.Desc.SubCategory, p.Desc.Name))
    subs = sorted(set(p.Desc.SubCategory for p in proxies))
    for p in proxies:
        col = subs.index(p.Desc.SubCategory); row = [q for q in proxies if q.Desc.SubCategory == p.Desc.SubCategory].index(p)
        o = p.CreateInstance(); o.CreateAttributes(); o.IconDisplayMode = Grasshopper.Kernel.GH_IconDisplayMode.icon
        o.Attributes.Pivot = PointF(80 + col * 170, 60 + row * 70); doc.AddObject(o, False)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
print("\n".join(lines)); Rhino.RhinoApp.WriteLine("\n".join(lines))
open(os.path.join(ASLL_TMP, "make_icons_result.txt"), "w").write("\n".join(lines) + "\nDONE")

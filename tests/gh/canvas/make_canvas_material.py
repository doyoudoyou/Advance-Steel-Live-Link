#! python 3
# Material.List search: Material.List -> Property.ByValues (material) -> Plate.ByPolygon (400x400, t 12).
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_material.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents"); GH = os.path.join(DOCS, "ASLL_material.gh")
lines = []
try:
    import Rhino
    from Rhino.Geometry import Point3d, Polyline
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Curve, Param_Number
    from Grasshopper.Kernel.Types import GH_Curve, GH_Number
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    ml = place(G.MaterialListParam(), 40, 100)
    pv = place(G.PropertyByValuesComponent(), 300, 60); pv.Params.Input[5].AddSource(ml)
    crv = Param_Curve(); crv.NickName = "polygon"
    crv.PersistentData.Append(GH_Curve(Polyline([Point3d(0, 0, 0), Point3d(400, 0, 0), Point3d(400, 400, 0), Point3d(0, 400, 0), Point3d(0, 0, 0)]).ToPolylineCurve()))
    place(crv, 300, 300)
    th = Param_Number(); th.NickName = "t"; th.PersistentData.Append(GH_Number(12)); place(th, 300, 350)
    pl = place(G.PlateByPolygonComponent(), 540, 250)
    pl.Params.Input[0].AddSource(crv); pl.Params.Input[1].AddSource(th); pl.Params.Input[2].AddSource(pv.Params.Output[0])
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_material.txt"), "w").write("\n".join(lines))

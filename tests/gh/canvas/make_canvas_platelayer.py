#! python 3
# Plate layer demo: Plate.ByFace (3 surfaces, one layer each) + Plate.ByPolygon (one layer).
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_platelayer.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
DOCS = os.path.join(os.path.expanduser("~"), "Documents"); GH = os.path.join(DOCS, "ASLL_platelayer.gh")
lines = []
try:
    import Rhino
    from Rhino.Geometry import Point3d, Polyline, Brep
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("b45a29b1-4343-4035-989e-044e8580d9cf"))
    clr.AddReference("Grasshopper")
    lib = os.path.join(os.environ["APPDATA"], "Grasshopper", "Libraries")
    gha = [os.path.join(r, f) for r, _, fs in os.walk(lib) for f in fs if f == "ASLL.LiveLink.gha"]
    clr.AddReference(os.path.join(os.path.dirname(gha[0]), "AsLiveLink.Contracts.dll")); clr.AddReference(gha[0])
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Brep, Param_String, Param_Curve, Param_Number
    from Grasshopper.Kernel.Types import GH_Brep, GH_String, GH_Curve, GH_Number
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document()
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def par(cls, nick, vals, x, y):
        p = cls(); p.NickName = nick
        for v in vals: p.PersistentData.Append(v)
        return place(p, x, y)
    ix = lambda c, n: [i for i in range(c.Params.Input.Count) if c.Params.Input[i].Name == n][0]
    def srf(x0, y0, z0=0, w=2000, h=1200):
        return GH_Brep(Brep.CreateFromCornerPoints(Point3d(x0, y0, z0), Point3d(x0 + w, y0, z0), Point3d(x0 + w, y0 + h, z0 + 600), Point3d(x0, y0 + h, z0 + 600), 0.01))
    br = par(Param_Brep, "surfaces", [srf(0, y) for y in (0, 2000, 4000)], 40, 60)
    th = par(Param_Number, "t", [GH_Number(12)], 40, 110)
    lay = par(Param_String, "layer", [GH_String("PL_A"), GH_String("PL_B"), GH_String("PL_C")], 40, 160)
    pf = place(G.PlateByFaceComponent(), 320, 100)
    pf.Params.Input[ix(pf, "brep")].AddSource(br); pf.Params.Input[ix(pf, "thickness")].AddSource(th); pf.Params.Input[ix(pf, "layer")].AddSource(lay)
    pg = par(Param_Curve, "polygon", [GH_Curve(Polyline([Point3d(0, 7000, 0), Point3d(1500, 7000, 0), Point3d(1500, 8000, 0), Point3d(0, 8000, 0), Point3d(0, 7000, 0)]).ToPolylineCurve())], 40, 300)
    lay2 = par(Param_String, "layer", [GH_String("PL_POLY")], 40, 350)
    pp = place(G.PlateByPolygonComponent(), 320, 300)
    pp.Params.Input[ix(pp, "polygon")].AddSource(pg); pp.Params.Input[ix(pp, "thickness")].AddSource(th); pp.Params.Input[ix(pp, "layer")].AddSource(lay2)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("gh saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_platelayer.txt"), "w").write("\n".join(lines))

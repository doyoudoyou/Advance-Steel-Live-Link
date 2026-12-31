#! python 3
# FoldedPlate.ByPolygons canvas: a GhPython-free channel built from native GH components.
# Main plate = pentagon (0,0)-(600,0)-(600,400)-(0,400)-(-200,200); up flange on the y=400 edge (height slider "flange H"),
# down flange on the y=0 edge (branch), lip on top of the up flange (width slider "lip W"). Thickness and radiusFactor sliders.
# Polylines are given as fixed point lists plus sliders through Construct Point, then merged into one branch.
# Run inside Rhino: -_RunPythonScript <this file>. Writes Documents\ASLL_folded.gh.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import clr, System, os, traceback
GH = os.path.join(os.path.expanduser("~"), "Documents", "ASLL_folded.gh")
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
    from Grasshopper.Kernel.Special import GH_NumberSlider
    from Grasshopper.Kernel.Parameters import Param_Point, Param_Number
    from Grasshopper.Kernel.Types import GH_Point, GH_Number
    from Rhino.Geometry import Point3d
    from System.Drawing import PointF
    import AsLiveLink.Gh as G
    doc = GH_Document(); srv = Grasshopper.Instances.ComponentServer
    def place(o, x, y):
        o.CreateAttributes(); o.Attributes.Pivot = PointF(x, y); doc.AddObject(o, False); return o
    def emit(name, cat, x, y):
        px = [p for p in srv.ObjectProxies if p.Desc.Name == name and p.Desc.Category == cat][0]
        return place(px.CreateInstance(), x, y)
    def slider(nick, lo, hi, v, x, y, dec=0):
        s = GH_NumberSlider(); s.CreateAttributes(); s.Slider.Minimum = System.Decimal(lo); s.Slider.Maximum = System.Decimal(hi)
        s.Slider.DecimalPlaces = dec; s.SetSliderValue(System.Decimal(v)); s.NickName = nick; return place(s, x, y)
    def pts(nick, plist, x, y):
        q = Param_Point(); q.NickName = nick
        for p in plist: q.PersistentData.Append(GH_Point(Point3d(*p)))
        return place(q, x, y)
    def num(nick, v, x, y):
        q = Param_Number(); q.NickName = nick; q.PersistentData.Append(GH_Number(v)); return place(q, x, y)
    H = slider("flange H", 50, 800, 300, 20, 300)
    W = slider("lip W", 20, 400, 200, 20, 360)
    def cpt(x0, y0, zsrc, ysrc, X, Y):
        # point (x0, y0 [+ ysrc], zsrc) built with Construct Point; zsrc/ysrc are params or numbers
        c = emit("Construct Point", "Vector", X, Y)
        c.Params.Input[0].AddSource(num(str(x0), x0, X - 90, Y - 20))
        if ysrc is None: c.Params.Input[1].AddSource(num(str(y0), y0, X - 90, Y))
        else:
            a = emit("Addition", "Maths", X - 60, Y + 30); a.Params.Input[0].AddSource(num(str(y0), y0, X - 150, Y + 30)); a.Params.Input[1].AddSource(ysrc)
            c.Params.Input[1].AddSource(a.Params.Output[0])
        c.Params.Input[2].AddSource(zsrc)
        return c
    def pline(name, plist_params, X, Y):
        m = emit("Merge", "Sets", X, Y)
        while m.Params.Input.Count < len(plist_params) + 1:
            m.Params.RegisterInputParam(m.CreateParameter(Grasshopper.Kernel.GH_ParameterSide.Input, m.Params.Input.Count))
        m.Params.OnParametersChanged()
        for i, p in enumerate(plist_params): m.Params.Input[i].AddSource(p)
        pl = emit("PolyLine", "Curve", X + 120, Y); pl.Params.Input[0].AddSource(m.Params.Output[0])
        pl.Params.Input[1].PersistentData.Clear(); pl.Params.Input[1].PersistentData.Append(Grasshopper.Kernel.Types.GH_Boolean(True))
        pl.NickName = name
        return pl
    # main pentagon (fixed)
    mainp = pts("main 5 pts", [(0, 0, 0), (600, 0, 0), (600, 400, 0), (0, 400, 0), (-200, 200, 0)], 300, 40)
    pm = emit("PolyLine", "Curve", 420, 40); pm.Params.Input[0].AddSource(mainp); pm.Params.Input[1].PersistentData.Clear(); pm.Params.Input[1].PersistentData.Append(Grasshopper.Kernel.Types.GH_Boolean(True)); pm.NickName = "main"
    # up flange: (0,400,0) (600,400,0) (600,400,H) (0,400,H)
    base_up = pts("up base", [(0, 400, 0), (600, 400, 0)], 300, 130)
    u2 = cpt(600, 400, H, None, 300, 200); u3 = cpt(0, 400, H, None, 300, 270)
    pu = pline("up flange", [base_up, u2.Params.Output[0], u3.Params.Output[0]], 420, 160)
    # down flange (fixed)
    downp = pts("down 4 pts", [(600, 0, 0), (0, 0, 0), (0, 0, -200), (600, 0, -200)], 300, 360)
    pd = emit("PolyLine", "Curve", 420, 360); pd.Params.Input[0].AddSource(downp); pd.Params.Input[1].PersistentData.Clear(); pd.Params.Input[1].PersistentData.Append(Grasshopper.Kernel.Types.GH_Boolean(True)); pd.NickName = "down flange"
    # lip: (0,400,H) (600,400,H) (600,400+W,H) (0,400+W,H)
    l2 = cpt(600, 400, H, W, 300, 450); l3 = cpt(0, 400, H, W, 300, 540)
    pl = pline("lip", [u3.Params.Output[0], u2.Params.Output[0], l2.Params.Output[0], l3.Params.Output[0]], 420, 470)
    # wait: lip must start with (0,400,H),(600,400,H) -> u3 then u2 gives reversed edge; fine (shared edge either direction)
    allp = emit("Merge", "Sets", 640, 250)
    while allp.Params.Input.Count < 5:
        allp.Params.RegisterInputParam(allp.CreateParameter(Grasshopper.Kernel.GH_ParameterSide.Input, allp.Params.Input.Count))
    allp.Params.OnParametersChanged()
    for i, c in enumerate((pm, pu, pd, pl)): allp.Params.Input[i].AddSource(c.Params.Output[0])
    T = slider("thickness", 4, 30, 10, 640, 380)
    RF = slider("radiusFactor", 1, 5, 1, 640, 430, 1)
    from Grasshopper.Kernel.Special import GH_ValueList, GH_ValueListItem
    JL = GH_ValueList(); JL.CreateAttributes(); JL.NickName = "justification"; JL.ListItems.Clear()
    for n, v in (("1 (normal side)", "1"), ("0 (other side)", "0")): JL.ListItems.Add(GH_ValueListItem(n, v))
    JL.SelectItem(0); place(JL, 640, 480)
    fp = place(G.FoldedPlateComponent(), 860, 280)
    fp.Params.Input[0].AddSource(allp.Params.Output[0]); fp.Params.Input[1].AddSource(T); fp.Params.Input[2].AddSource(RF); fp.Params.Input[3].AddSource(JL)
    ok = Grasshopper.Kernel.GH_DocumentIO(doc).SaveQuiet(GH)
    lines.append("saved=%s %s objects=%d" % (ok, GH, doc.ObjectCount))
except Exception as ex:
    lines.append("EXCEPTION " + repr(ex) + traceback.format_exc())
open(os.path.join(ASLL_TMP, "mk_folded.txt"), "w").write("\n".join(lines))

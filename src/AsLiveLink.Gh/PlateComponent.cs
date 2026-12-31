using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Plate.ByPolygon - one native Advance Steel plate per closed planar polyline.</summary>
public class PlateByPolygonComponent : LiveLinkComponent
{
    public PlateByPolygonComponent()
        : base("Plate.ByPolygon", "Plate", "Create Advance Steel plates (live) from closed planar polylines.", "Plates") { }

    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c002");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("polygon", "P", "Closed planar polylines, one per plate", GH_ParamAccess.list);
        p.AddNumberParameter("thickness", "T", "Plate thickness in Rhino document units. One value, or one per plate.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", PlateLayerHelp, GH_ParamAccess.list);
        p[2].Optional = true; p[3].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("handle", "H", "AS object handles", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per plate", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var curves = new List<Curve>(); var th = new List<double>();
        if (!da.GetDataList(0, curves) || !da.GetDataList(1, th)) return;
        if (th.Count != 1 && th.Count != curves.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "thickness must have 1 value or one per plate."); return; }

        var pr = new List<string>(); da.GetDataList(2, pr);
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, curves.Count, out var lay, "plate")) return;

        double k = RhinoMath.UnitScale(RhinoDoc.ActiveDoc?.ModelUnitSystem ?? UnitSystem.Millimeters, UnitSystem.Millimeters);
        var items = new PlateItem[curves.Count];
        for (int i = 0; i < curves.Count; i++)
        {
            var c = curves[i];
            if (c == null || !c.TryGetPolyline(out var pl))
            { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polygon #{i} is not a polyline (convert arcs/splines to a polyline first)."); return; }
            if (!pl.IsClosed) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polygon #{i} is not closed."); return; }
            var pts = pl.Select(p => new[] { p.X * k, p.Y * k, p.Z * k }).ToList();
            pts.RemoveAt(pts.Count - 1); // drop the closing vertex; server also tolerates it
            items[i] = new PlateItem { Index = i, Points = pts.ToArray(), Thickness = (th.Count == 1 ? th[0] : th[i]) * k, Properties = PropsFor(props, lay, i) };
        }

        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return; }
        if (AsClient.Instance.VersionMismatch is string vm) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, vm);

        try
        {
            var res = AsClient.Instance.Call<SyncResult>("plates.sync", new PlateSyncRequest { ComponentId = ComponentId, Items = items });
            var failed = res.Items.Where(x => x.Status == "failed" || x.Status == "rolledback").ToList();
            if (failed.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Error, string.Join("; ", failed.Select(f => $"#{f.Index}: {f.Status} {f.Error}")));
            da.SetDataList(0, res.Items.Select(x => x.Handle));
            da.SetDataList(1, res.Items.Select(x => x.Status));
            Message = $"{res.Items.Count(x => x.Status == "created")}+ {res.Items.Count(x => x.Status == "updated")}~ {res.Deleted}-";
        }
        catch (AsException ex) { AddRuntimeMessage(LevelFor(ex), ex.Message); }
    }
}

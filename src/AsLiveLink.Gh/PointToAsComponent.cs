using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Grasshopper points become AutoCAD POINT entities in the Advance Steel
/// drawing on a layer, linked exactly like Curve.ToAS (same server path, kind "point"): moved points redraw, deleting /
/// disabling the component erases them, Bake / BakeToAS keeps them. No Dynamo equivalent, own name (pair of Point.FromAS).</summary>
public class PointToAsComponent : SyncComponent
{
    public PointToAsComponent() : base("Point.ToAS", "PtToAS",
        "Draw Grasshopper points in the Advance Steel drawing as AutoCAD POINT entities on a layer. Linked like other Live Link components: " +
        "changes redraw them, deleting the component erases them, Bake (or BakeToAS) keeps them as plain points. How points look follows the drawing's PDMODE / PDSIZE.", "Selection") { }
    public override Guid ComponentGuid => new("2f9c4e71-6a3b-4d58-8e0f-b1c7a2d59e36");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("point", "P", "Points to draw in Advance Steel", GH_ParamAccess.list);
        p.AddTextParameter("layer", "L", "AutoCAD layer (created when missing). One value, or one per point. Default 0.", GH_ParamAccess.list);
        p[1].Optional = true;
        p[0].DataMapping = GH_DataMapping.Flatten; p[1].DataMapping = GH_DataMapping.Flatten;
    }

    protected override string ItemLabel(int index) => $"point {index + 1}";

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var ps = new List<Point3d>(); if (!da.GetDataList(0, ps) || ps.Count == 0) return;
        var ls = new List<string>(); da.GetDataList(1, ls);
        if (ls.Count > 1 && ls.Count != ps.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"layer must have 1 value or one per point ({ps.Count}); got {ls.Count}."); return; }
        double k = Units.ToMm;
        var items = new List<Dictionary<string, object>>();
        for (int i = 0; i < ps.Count; i++)
        {
            if (!ps[i].IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"point {i + 1} is not valid. Nothing was sent to Advance Steel."); return; }
            var it = new Dictionary<string, object> { ["index"] = i, ["kind"] = "point", ["points"] = new[] { new[] { ps[i].X * k, ps[i].Y * k, ps[i].Z * k } } };
            var lay = ls.Count == 0 ? null : (ls.Count == 1 ? ls[0] : ls[i]);
            if (!string.IsNullOrWhiteSpace(lay)) it["layer"] = lay.Trim();
            items.Add(it);
        }
        Send(da, "cad.curves.sync", new { componentId = ComponentId, items });
    }
}

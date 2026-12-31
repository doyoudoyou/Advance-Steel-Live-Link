using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>2026-11-23 (user: create an AS block with a custom name, block objects and a block origin; insertion points
/// as a list, the block copied to every point and turned to the matching normal). No Dynamo equivalent, own name.
/// The block definition is redefined in place when the objects / origin change; each insertion point is one linked
/// BlockReference (delete / Disable erase them, Bake keeps them and the definition as an ordinary block).</summary>
public class BlockToAsComponent : SyncComponent
{
    public BlockToAsComponent() : base("Block.ToAS (curves)", "BlkCrvToAS",
        "Create an AutoCAD block in the Advance Steel drawing from Rhino curves and insert it at every insertion point. " +
        "The block's Z axis follows the matching normal. Linked: changes update the block and its insertions, deleting the component erases them, Bake keeps them.", "Selection") { }
    public override Guid ComponentGuid => new("c4a2f7e1-8b3d-4f6a-9e21-5d7c0b9a3e48");
    // 2026-12-03: replaced in the ribbon by RhinoBlockToAsComponent (Block.ToAS picks a Rhino block by name, block origin
    // = base point). Hidden, kept so old files still load and keep working.
    public override GH_Exposure Exposure => GH_Exposure.hidden;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("name", "N", "Block name (AutoCAD block definition name). Must not be used by another block in the drawing.", GH_ParamAccess.item);
        p.AddCurveParameter("objects", "O", "Block objects: curves (lines, arcs, circles, polylines, polycurves, NURBS). Drawn in the block on layer 0, colour ByBlock.", GH_ParamAccess.list);
        p.AddPointParameter("origin", "B", "Block origin (base point) in the objects' coordinates. Default 0,0,0.", GH_ParamAccess.item);
        p.AddPointParameter("insertionPoint", "P", "Insertion points: one block reference per point.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "Nml", "Block Z axis at each insertion point (aligns the block's XY plane). One value for all, or one per point. Default 0,0,1.", GH_ParamAccess.list);
        p.AddNumberParameter("rotation", "R", "Rotation about the normal in degrees, measured from world X projected onto the insertion plane (normal ±X: from the AutoCAD arbitrary axis). One value for all, or one per point. Default 0.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "L", "AutoCAD layer of the insertions (created when missing). Default 0.", GH_ParamAccess.item);
        p[2].Optional = true; p[4].Optional = true; p[5].Optional = true; p[6].Optional = true;
        foreach (int i in new[] { 1, 3, 4, 5 }) p[i].DataMapping = GH_DataMapping.Flatten;   // one block, one set of insertions
    }

    protected override string ItemLabel(int index) => $"insertion {index + 1}";

    protected override void SolveInstance(IGH_DataAccess da)
    {
        string name = null; if (!da.GetData(0, ref name) || string.IsNullOrWhiteSpace(name)) return;
        var objs = new List<Curve>(); if (!da.GetDataList(1, objs) || objs.Count == 0) return;
        var org = Point3d.Origin; da.GetData(2, ref org);
        var pts = new List<Point3d>(); if (!da.GetDataList(3, pts) || pts.Count == 0) return;
        var ns = new List<Vector3d>(); da.GetDataList(4, ns);
        var rs = new List<double>(); da.GetDataList(5, rs);
        string layer = null; da.GetData(6, ref layer);
        if (ns.Count > 1 && ns.Count != pts.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"normal must have 1 value or one per insertion point ({pts.Count}); got {ns.Count}."); return; }
        if (rs.Count > 1 && rs.Count != pts.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rotation must have 1 value or one per insertion point ({pts.Count}); got {rs.Count}."); return; }
        for (int i = 0; i < ns.Count; i++)
            if (!ns[i].IsValid || ns[i].Length < 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"normal {i + 1} is zero or not valid."); return; }
        double k = Units.ToMm;
        var geo = new List<Dictionary<string, object>>();
        for (int i = 0; i < objs.Count; i++)
        {
            if (objs[i] == null || !objs[i].IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"object {i + 1} is not a valid curve. Nothing was sent to Advance Steel."); return; }
            try { geo.Add(CurveToAsComponent.ToItem(objs[i], k, out _)); }
            catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"object {i + 1}: {ex.Message}. Nothing was sent to Advance Steel."); return; }
        }
        double[] M(Point3d p) => new[] { p.X * k, p.Y * k, p.Z * k };
        var items = pts.Select((p, i) =>
        {
            var n = ns.Count == 0 ? Vector3d.ZAxis : ns[ns.Count == 1 ? 0 : i]; n.Unitize();
            return new { index = i, point = M(p), normal = new[] { n.X, n.Y, n.Z }, rotation = rs.Count == 0 ? 0 : rs[rs.Count == 1 ? 0 : i] };
        }).ToList();
        Send(da, "cad.blocks.sync", new { componentId = ComponentId, name = name.Trim(), layer = string.IsNullOrWhiteSpace(layer) ? null : layer.Trim(), origin = M(org), geometry = geo, items });
    }
}

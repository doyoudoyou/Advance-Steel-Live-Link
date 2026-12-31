using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>2026-11-23 (user: put AS objects into the block idea; option A = real AS objects copied to every insertion
/// point and turned to the matching normal; sources from GH components or picked in AS; Block.ToAS kept). No Dynamo
/// equivalent, own name. Copies are ordinary AS parts (BOM, numbering, drawings) linked to this component.</summary>
public class AsObjectsCopyComponent : SyncComponent
{
    public AsObjectsCopyComponent() : base("AsObjects.CopyToPoints", "CopyAS",
        "Copy Advance Steel objects (beams, plates, bolts... with their cuts and holes) to every insertion point. The objects' base plane " +
        "(origin + baseNormal) is moved onto each insertion plane (point + normal, turned by rotation). The copies are real Advance Steel objects, linked: " +
        "changes rebuild them, deleting the component erases them, Bake keeps them.", "Modify") { }
    public override Guid ComponentGuid => new("7e3b9d24-1a6f-4c8e-b5d0-92f4a6c1e837");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("objects", "O", "AS handles of the objects to copy: outputs of Live Link components, or objects picked in AS (SelectAdvanceSteelObjects). Bolts / welds are copied together with the parts they connect when all of them are listed.", GH_ParamAccess.list);
        p.AddPointParameter("origin", "B", "Base point of the objects (it lands on each insertion point). Default 0,0,0.", GH_ParamAccess.item);
        p.AddVectorParameter("baseNormal", "BN", "Base Z direction of the objects (it turns to each normal). Default 0,0,1.", GH_ParamAccess.item);
        p.AddPointParameter("insertionPoint", "P", "Insertion points: one copy of all objects per point.", GH_ParamAccess.list);
        p.AddVectorParameter("normal", "Nml", "Z direction at each insertion point. One value for all, or one per point. Default 0,0,1.", GH_ParamAccess.list);
        p.AddNumberParameter("rotation", "R", "Rotation about the normal in degrees, measured from world X projected onto the insertion plane (normal ±X: from the AutoCAD arbitrary axis). One value for all, or one per point. Default 0.", GH_ParamAccess.list);
        p[1].Optional = true; p[2].Optional = true; p[4].Optional = true; p[5].Optional = true;
        // one component = one set of copies: objects from several upstream components (Merge) arrive on different branches,
        // which made Grasshopper run the component once per branch, each run replacing the last (canvas, 2026-11-23)
        foreach (int i in new[] { 0, 3, 4, 5 }) p[i].DataMapping = GH_DataMapping.Flatten;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        base.RegisterOutputParams(p);
        p.AddTextParameter("copies", "C", "Handles of every copied object, one branch per insertion point", GH_ParamAccess.tree);
    }

    protected override string ItemLabel(int index) => $"insertion {index + 1}";

    protected override IEnumerable<string> SelectionHandles() =>
        Params.Output.Count < 3 ? Array.Empty<string>() : Params.Output[2].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>(); if (!da.GetDataList(0, hs) || hs.Count == 0) return;
        var org = Point3d.Origin; da.GetData(1, ref org);
        var bn = Vector3d.ZAxis; da.GetData(2, ref bn);
        var pts = new List<Point3d>(); if (!da.GetDataList(3, pts) || pts.Count == 0) return;
        var ns = new List<Vector3d>(); da.GetDataList(4, ns);
        var rs = new List<double>(); da.GetDataList(5, rs);
        if (ns.Count > 1 && ns.Count != pts.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"normal must have 1 value or one per insertion point ({pts.Count}); got {ns.Count}."); return; }
        if (rs.Count > 1 && rs.Count != pts.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"rotation must have 1 value or one per insertion point ({pts.Count}); got {rs.Count}."); return; }
        if (!bn.IsValid || bn.Length < 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "baseNormal is zero or not valid."); return; }
        for (int i = 0; i < ns.Count; i++)
            if (!ns[i].IsValid || ns[i].Length < 1e-9) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"normal {i + 1} is zero or not valid."); return; }
        double k = Units.ToMm;
        double[] M(Point3d p) => new[] { p.X * k, p.Y * k, p.Z * k };
        double[] V(Vector3d v) { v.Unitize(); return new[] { v.X, v.Y, v.Z }; }
        var items = pts.Select((p, i) => new { index = i, point = M(p), normal = V(ns.Count == 0 ? Vector3d.ZAxis : ns[ns.Count == 1 ? 0 : i]), rotation = rs.Count == 0 ? 0 : rs[rs.Count == 1 ? 0 : i] }).ToList();
        Send(da, "copies.sync", new { componentId = ComponentId, handles = hs.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).ToArray(), origin = M(org), baseNormal = V(bn), items });
        // every copied object, grouped by insertion
        try
        {
            var json = AsClient.Instance.CallJson("copies.list", System.Text.Json.JsonSerializer.Serialize(new { componentId = ComponentId }));
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var tree = new Grasshopper.DataTree<string>();
            foreach (var x in doc.RootElement.EnumerateArray())
                tree.Add(x.GetProperty("handle").GetString(), new Grasshopper.Kernel.Data.GH_Path(x.GetProperty("idx").GetInt32()));
            da.SetDataTree(2, tree);
        }
        catch (AsException) { }
    }
}

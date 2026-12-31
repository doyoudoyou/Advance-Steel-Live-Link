using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>FoldedPlate.ByPolygons: Advance Steel folded plate from planar closed polylines. One folded plate per data
/// tree branch; the first polyline of a branch is the main plate, every later one must share an edge (or part of one)
/// with an earlier one: that edge becomes the fold line. The bend angle comes from the geometry; the direction of the fold
/// polylines does not matter (the server orients them so AS bends the right way); justification picks the thickness side
/// relative to the main polyline's normal. Any change rebuilds the plate.</summary>
public class FoldedPlateComponent : LiveLinkComponent
{
    public FoldedPlateComponent() : base("FoldedPlate.ByPolygons", "FoldPl",
        "Advance Steel folded plate from planar closed polylines. One folded plate per branch: the first polyline is the main plate, each later one must share an edge (or part of one) with an earlier one; that edge is the fold line.", "Plates") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c0a2");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("polygons", "P", "Closed planar polylines. One branch per folded plate; first polyline = main plate, the others in an order where each touches an earlier one.", GH_ParamAccess.tree);
        p.AddNumberParameter("thickness", "T", "Plate thickness in Rhino units. One value, or one per folded plate (branch).", GH_ParamAccess.list);
        p.AddNumberParameter("radiusFactor", "R", "Optional bend radius as a factor of the thickness (radius = factor x thickness, measured on the reference side). Empty = Advance Steel default (2 x thickness in this setup).", GH_ParamAccess.list);
        p.AddIntegerParameter("justification", "J", "Thickness side for the whole folded plate: 1 = on the side the main polyline's normal points to (right-hand rule), 0 = the other side. Default 1. 0.5 (centred) is not offered: Advance Steel draws the bends wrong (measured). One value, or one per folded plate.", GH_ParamAccess.list, 1);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", "Optional AutoCAD layer (created when missing). One value, or one per folded plate (branch). Not connected = the Advance Steel default layer.", GH_ParamAccess.list);
        p[2].Optional = true; p[4].Optional = true; p[5].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("handle", "H", "AS folded plate handles (one per branch)", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per folded plate", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        if (!da.GetDataTree(0, out GH_Structure<GH_Curve> tree)) return;
        var th = new List<double>(); var rf = new List<double>(); var ju = new List<int>(); var pr = new List<string>();
        if (!da.GetDataList(1, th)) return;
        da.GetDataList(2, rf); da.GetDataList(3, ju); da.GetDataList(4, pr);
        if (ju.Count > 1 && ju.Count != tree.Branches.Count(b => b.Count > 0)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "justification must have 1 value or one per folded plate."); return; }
        if (ju.Any(v => v != 0 && v != 1)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "justification must be 0 or 1."); return; }
        var branches = tree.Branches.Where(b => b.Count > 0).ToList();
        if (branches.Count == 0) return;
        if (th.Count != 1 && th.Count != branches.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"thickness must have 1 value or one per folded plate ({branches.Count} branches)."); return; }
        if (rf.Count > 1 && rf.Count != branches.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "radiusFactor must have 1 value or one per folded plate."); return; }
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (!LayerInput(da, branches.Count, out var lay, "folded plate")) return;
        var k = Units.ToMm;
        var items = new FoldedPlateItem[branches.Count];
        for (int i = 0; i < branches.Count; i++)
        {
            var polys = new List<double[][]>();
            for (int j = 0; j < branches[i].Count; j++)
            {
                var c = branches[i][j]?.Value;
                if (c == null || !c.TryGetPolyline(out var pl)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"plate {i} polygon {j} is not a polyline."); return; }
                if (!pl.IsClosed) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"plate {i} polygon {j} is not closed."); return; }
                var pts = pl.Select(q => new[] { q.X * k, q.Y * k, q.Z * k }).ToList(); pts.RemoveAt(pts.Count - 1);
                polys.Add(pts.ToArray());
            }
            if (polys.Count < 2) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"plate {i}: a folded plate needs at least 2 polylines (use Plate.ByPolygon for a flat plate)."); return; }
            items[i] = new FoldedPlateItem { Index = i, Polygons = polys.ToArray(), Thickness = (th.Count == 1 ? th[0] : th[i]) * k, RadiusFactor = rf.Count == 0 ? 0 : rf.Count == 1 ? rf[0] : rf[i], Justification = ju.Count == 0 ? 1 : ju.Count == 1 ? ju[0] : ju[i], Properties = PropsFor(props, lay, i) };
        }
        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return; }
        if (AsClient.Instance.VersionMismatch is string vm) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, vm);
        try
        {
            // native "Folded plate connect" per bend (~0.7 s each) + view changes
            var res = AsClient.Instance.Call<SyncResult>("foldedplates.sync", new FoldedPlateSyncRequest { ComponentId = ComponentId, Items = items }, 30000 + 5000 * items.Sum(x => x.Polygons.Length));
            var failed = res.Items.Where(x => x.Status == "failed" || x.Status == "rolledback").ToList();
            if (failed.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Error, string.Join("; ", failed.Select(f => $"#{f.Index}: {f.Status} {f.Error}")));
            da.SetDataList(0, res.Items.Select(x => x.Handle));
            da.SetDataList(1, res.Items.Select(x => x.Status));
            Message = $"{res.Items.Count(x => x.Status == "created")}+ {res.Items.Count(x => x.Status == "updated")}~ {res.Deleted}-";
        }
        catch (AsException ex) { AddRuntimeMessage(LevelFor(ex), ex.Message); }
    }
}

using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Breps / surfaces become AutoCAD 3D solids (closed) or surfaces
/// (open) in the Advance Steel drawing, exact NURBS and trims: Rhino writes ACIS (SAT) text, the server reads it with
/// Body.AcisIn. Linked like Curve.ToAS / Point.ToAS (same server path, kind "sat"). No Dynamo equivalent, own name.</summary>
public class BrepToAsComponent : SyncComponent
{
    public BrepToAsComponent() : base("Brep.ToAS", "BrepToAS",
        "Draw Grasshopper Breps / surfaces in the Advance Steel drawing as AutoCAD 3D solids (closed Breps) or surfaces (open), exact NURBS with trims. " +
        "Linked like other Live Link components: changes redraw them, deleting the component erases them, Bake (or BakeToAS) keeps them as plain AutoCAD solids / surfaces.", "Selection") { }
    public override Guid ComponentGuid => new("8d3a61f2-4c7e-49b5-a0d8-5e2f7b9c1a64");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddBrepParameter("brep", "B", "Breps or surfaces to draw in Advance Steel (closed -> 3D solid, open -> surface)", GH_ParamAccess.list);
        p.AddTextParameter("layer", "L", "AutoCAD layer (created when missing). One value, or one per Brep. Default 0.", GH_ParamAccess.list);
        p[1].Optional = true;
        p[0].DataMapping = GH_DataMapping.Flatten; p[1].DataMapping = GH_DataMapping.Flatten;
    }

    protected override string ItemLabel(int index) => $"brep {index + 1}";

    /// <summary>ACIS text of one Brep in millimetres (headless Rhino document + SAT export, default options).</summary>
    internal static string ToSat(Brep b)
    {
        var path = Path.Combine(Path.GetTempPath(), $"asll_brep_{Environment.ProcessId}_{Guid.NewGuid():N}.sat");
        using var doc = Rhino.RhinoDoc.CreateHeadless(null);
        doc.ModelUnitSystem = Rhino.UnitSystem.Millimeters;
        doc.Objects.AddBrep(b);
        try
        {
            if (!doc.Export(path) || !File.Exists(path)) throw new Exception("Rhino could not write the Brep as ACIS (SAT)");
            return File.ReadAllText(path);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var bs = new List<Brep>(); if (!da.GetDataList(0, bs) || bs.Count == 0) return;
        var ls = new List<string>(); da.GetDataList(1, ls);
        if (ls.Count > 1 && ls.Count != bs.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"layer must have 1 value or one per Brep ({bs.Count}); got {ls.Count}."); return; }
        double k = Units.ToMm;
        var items = new List<Dictionary<string, object>>();
        for (int i = 0; i < bs.Count; i++)
        {
            if (bs[i] == null || !bs[i].IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"brep {i + 1} is not valid. Nothing was sent to Advance Steel."); return; }
            var b = bs[i].DuplicateBrep();
            if (Math.Abs(k - 1) > 1e-12) b.Transform(Transform.Scale(Point3d.Origin, k));
            string sat;
            try { sat = ToSat(b); }
            catch (Exception ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"brep {i + 1}: {ex.Message}. Nothing was sent to Advance Steel."); return; }
            var it = new Dictionary<string, object> { ["index"] = i, ["kind"] = "sat", ["sat"] = sat };
            var lay = ls.Count == 0 ? null : (ls.Count == 1 ? ls[0] : ls[i]);
            if (!string.IsNullOrWhiteSpace(lay)) it["layer"] = lay.Trim();
            items.Add(it);
        }
        Send(da, "cad.curves.sync", new { componentId = ComponentId, items });
    }
}

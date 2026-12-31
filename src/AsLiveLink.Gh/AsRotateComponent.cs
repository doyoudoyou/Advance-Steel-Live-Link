using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Same inputs / matching as the native Transform > Euclidean > Rotate:
/// geometry + angle (radians; right-click Degrees like the native one, default 0.5π) + plane (default World XY), longest
/// list. Like AS.Move it makes NEW rotated objects (real AS copies, CopySync with a full matrix) linked to the component;
/// the input objects stay. Objects sharing one rotation are copied together (bolts stay connected). Zero angle = the
/// input object itself.</summary>
public class AsRotateComponent : SyncComponent
{
    public AsRotateComponent() : base("AS.Rotate", "ASRot",
        "Rotate Advance Steel objects in a plane, like the native Rotate: one rotated object per geometry / angle / plane set (longest list). " +
        "The rotated objects are new, real Advance Steel objects (with their cuts, holes, bolts) linked to this component; the input objects stay where they are. " +
        "Changes rebuild them, deleting the component erases them, Bake keeps them.", "Modify") { }
    public override Guid ComponentGuid => new("8d2e6b1f-4a97-4c35-b8e2-1f7c9a3d5e60");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("geometry", "G", "AS handles of the objects to rotate: outputs of Live Link components, or objects picked in AS (SelectAdvanceSteelObjects).", GH_ParamAccess.list);
        p.AddAngleParameter("angle", "A", "Rotation angle in radians (right-click > Degrees to type degrees). One for all, or one per object (longest list). Default 0.5π.", GH_ParamAccess.list, Math.PI / 2);
        p.AddPlaneParameter("plane", "P", "Rotation plane: rotates about its Z axis through its origin. One for all, or one per object. Default World XY.", GH_ParamAccess.list, Plane.WorldXY);
        p[1].Optional = true; p[2].Optional = true;
        foreach (int i in new[] { 0, 1, 2 }) p[i].DataMapping = GH_DataMapping.Flatten;   // one component = one set of rotated objects
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("geometry", "G", "Handles of the rotated objects, one per geometry / angle / plane set (the input object for a zero angle)", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per rotated object", GH_ParamAccess.list);
        p.AddTransformParameter("transform", "X", "Transformation data (rotation), one per set", GH_ParamAccess.list);
    }

    protected override string ItemLabel(int index) => $"rotation {index + 1}";

    protected override IEnumerable<string> SelectionHandles() =>
        Params.Output.Count < 1 ? Array.Empty<string>() : Params.Output[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>(); if (!da.GetDataList(0, hs)) return;
        hs = hs.Select(h => h?.Trim()).ToList();
        if (hs.Count == 0 || hs.Any(string.IsNullOrEmpty)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "geometry has empty handles."); return; }
        var an = new List<double>(); da.GetDataList(1, an);
        if (an.Count == 0) an.Add(Math.PI / 2);
        if (Params.Input[1] is Param_Number pn && pn.UseDegrees) an = an.Select(Rhino.RhinoMath.ToRadians).ToList();
        var pl = new List<Plane>(); da.GetDataList(2, pl);
        if (pl.Count == 0) pl.Add(Plane.WorldXY);
        if (an.Any(a => double.IsNaN(a) || double.IsInfinity(a))) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "angle has invalid values."); return; }
        if (pl.Any(x => !x.IsValid)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "plane has invalid planes."); return; }
        int n = new[] { hs.Count, an.Count, pl.Count }.Max();
        T At<T>(List<T> l, int i) => l[Math.Min(i, l.Count - 1)];
        double k = Units.ToMm;
        var pairs = Enumerable.Range(0, n).Select(i => (h: At(hs, i), x: Transform.Rotation(At(an, i), At(pl, i).ZAxis, At(pl, i).Origin))).ToList();
        // model units -> mm: only the translation column scales
        double[] Mm(Transform x) => new[] { x.M00, x.M01, x.M02, x.M03 * k, x.M10, x.M11, x.M12, x.M13 * k, x.M20, x.M21, x.M22, x.M23 * k, 0, 0, 0, 1.0 };
        string Key(Transform x) => string.Join(",", Mm(x).Select(v => Math.Round(v, 9).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        bool Identity(Transform x) => Mm(x).Zip(new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }).All(t => Math.Abs(t.First - t.Second) < 1e-9);
        var keys = new List<string>(); var sets = new List<(Transform x, List<string> hs)>();
        foreach (var (h, x) in pairs)
        {
            if (Identity(x)) continue;
            var key = Key(x); int s = keys.IndexOf(key);
            if (s < 0) { keys.Add(key); sets.Add((x, new List<string>())); s = sets.Count - 1; }
            if (!sets[s].hs.Contains(h, StringComparer.OrdinalIgnoreCase)) sets[s].hs.Add(h);
        }
        da.SetDataList(2, pairs.Select(p => new GH_Transform(p.x)));
        var outH = pairs.Select(p => Identity(p.x) ? p.h : null).ToList();
        var outS = pairs.Select(p => Identity(p.x) ? "unchanged" : null).ToList();
        if (sets.Count == 0)
        {
            // nothing to copy (all zero): earlier copies of this component go, like any other emptied component
            int del = 0;
            try { if (AsClient.Instance.CheckReady() == null) del = AsClient.Instance.Call<AsLiveLink.Contracts.SyncResult>("component.delete", new AsLiveLink.Contracts.ComponentRequest { ComponentId = ComponentId }).Deleted; }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
            da.SetDataList(0, outH); da.SetDataList(1, outS); Message = $"0+ 0~ {del}-"; return;
        }
        var items = sets.Select((s, i) => new { index = i, handles = s.hs.ToArray(), matrix = Mm(s.x) }).ToList();
        var res = Send(da, "copies.sync", new { componentId = ComponentId, handles = Array.Empty<string>(), items }, setOutputs: false);
        if (res == null) { da.SetDataList(0, outH); da.SetDataList(1, outS); return; }
        var st = res.Items.ToDictionary(x => x.Index, x => x.Status);
        try
        {
            var json = AsClient.Instance.CallJson("copies.list", System.Text.Json.JsonSerializer.Serialize(new { componentId = ComponentId }));
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var map = new Dictionary<(int, string), string>();
            foreach (var x in doc.RootElement.EnumerateArray())
                if (x.TryGetProperty("source", out var so) && so.ValueKind == System.Text.Json.JsonValueKind.String)
                    map[(x.GetProperty("idx").GetInt32(), so.GetString().ToUpperInvariant())] = x.GetProperty("handle").GetString();
            for (int i = 0; i < n; i++)
            {
                if (outH[i] != null) continue;
                int s = keys.IndexOf(Key(pairs[i].x));
                outH[i] = map.TryGetValue((s, pairs[i].h.ToUpperInvariant()), out var c) ? c : null;
                outS[i] = st.TryGetValue(s, out var ss) ? ss : null;
            }
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
        da.SetDataList(0, outH); da.SetDataList(1, outS);
    }
}

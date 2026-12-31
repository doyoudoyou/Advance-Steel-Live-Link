using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Same inputs / matching as the native
/// Transform > Euclidean > Move: geometry + motion vector, longest list (1 object x N vectors = N moved copies, N objects x
/// 1 vector = N moved). Like the native one it makes NEW moved objects and leaves the input where it is: real Advance
/// Steel copies (CopySync, pure translation), linked to this component (changes rebuild them, deleting the component
/// erases them, Bake keeps them). Objects that share a motion are copied together, so a bolt pattern listed with its
/// parts stays connected to the copied parts. A zero motion gives the input object itself (nothing copied).</summary>
public class AsMoveComponent : SyncComponent
{
    public AsMoveComponent() : base("AS.Move", "ASMove",
        "Move Advance Steel objects along a vector, like the native Move: one moved object per geometry / motion pair (longest list). " +
        "The moved objects are new, real Advance Steel objects (with their cuts, holes, bolts) linked to this component; the input objects stay where they are. " +
        "Changes rebuild them, deleting the component erases them, Bake keeps them.", "Modify") { }
    public override Guid ComponentGuid => new("4c9a2f6e-8b13-4d7a-a5e0-3f6b1d2c9e84");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("geometry", "G", "AS handles of the objects to move: outputs of Live Link components, or objects picked in AS (SelectAdvanceSteelObjects).", GH_ParamAccess.list);
        p.AddVectorParameter("motion", "T", "Translation vector. One for all, or one per object (longest list, like the native Move). Default 0,0,10.", GH_ParamAccess.list, new Vector3d(0, 0, 10));
        p[1].Optional = true;   // emptied = default 0,0,10
        foreach (int i in new[] { 0, 1 }) p[i].DataMapping = GH_DataMapping.Flatten;   // one component = one set of moved objects (see CopyToPoints)
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("geometry", "G", "Handles of the moved objects, one per geometry / motion pair (the input object for a zero motion)", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per moved object", GH_ParamAccess.list);
        p.AddTransformParameter("transform", "X", "Transformation data (translation), one per pair", GH_ParamAccess.list);
    }

    protected override string ItemLabel(int index) => $"motion {index + 1}";

    protected override IEnumerable<string> SelectionHandles() =>
        Params.Output.Count < 1 ? Array.Empty<string>() : Params.Output[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>(); if (!da.GetDataList(0, hs)) return;
        hs = hs.Select(h => h?.Trim()).ToList();
        if (hs.Count == 0 || hs.Any(string.IsNullOrEmpty)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "geometry has empty handles."); return; }
        var ts = new List<Vector3d>(); da.GetDataList(1, ts);
        if (ts.Count == 0) ts.Add(new Vector3d(0, 0, 10));
        if (ts.Any(v => !v.IsValid)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "motion has invalid vectors."); return; }
        int n = Math.Max(hs.Count, ts.Count);
        double k = Units.ToMm;
        string Key(Vector3d v) => FormattableString.Invariant($"{Math.Round(v.X * k, 6)},{Math.Round(v.Y * k, 6)},{Math.Round(v.Z * k, 6)}");
        var pairs = Enumerable.Range(0, n).Select(i => (h: hs[Math.Min(i, hs.Count - 1)], v: ts[Math.Min(i, ts.Count - 1)])).ToList();
        // objects sharing a motion are copied together (bolts stay connected); zero motion = the object itself
        var keys = new List<string>(); var sets = new List<(Vector3d v, List<string> hs)>();
        foreach (var (h, v) in pairs)
        {
            if (v.Length * k < 1e-6) continue;
            var key = Key(v); int s = keys.IndexOf(key);
            if (s < 0) { keys.Add(key); sets.Add((v, new List<string>())); s = sets.Count - 1; }
            if (!sets[s].hs.Contains(h, StringComparer.OrdinalIgnoreCase)) sets[s].hs.Add(h);
        }
        da.SetDataList(2, pairs.Select(x => new GH_Transform(Transform.Translation(x.v))));
        var outH = pairs.Select(x => x.v.Length * k < 1e-6 ? x.h : null).ToList();
        var outS = pairs.Select(x => x.v.Length * k < 1e-6 ? "unchanged" : null).ToList();
        if (sets.Count == 0)
        {
            // nothing to copy (all zero): earlier copies of this component go, like any other emptied component
            int del = 0;
            try { if (AsClient.Instance.CheckReady() == null) del = AsClient.Instance.Call<AsLiveLink.Contracts.SyncResult>("component.delete", new AsLiveLink.Contracts.ComponentRequest { ComponentId = ComponentId }).Deleted; }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
            da.SetDataList(0, outH); da.SetDataList(1, outS); Message = $"0+ 0~ {del}-"; return;
        }
        var items = sets.Select((s, i) => new { index = i, handles = s.hs.ToArray(), motion = new[] { s.v.X * k, s.v.Y * k, s.v.Z * k } }).ToList();
        var res = Send(da, "copies.sync", new { componentId = ComponentId, handles = Array.Empty<string>(), items }, setOutputs: false);
        if (res == null) { da.SetDataList(0, outH); da.SetDataList(1, outS); return; }
        // the pair's moved object: copy of its source in the set of its motion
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
                int s = keys.IndexOf(Key(pairs[i].v));
                outH[i] = map.TryGetValue((s, pairs[i].h.ToUpperInvariant()), out var c) ? c : null;
                outS[i] = st.TryGetValue(s, out var ss) ? ss : null;
            }
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
        da.SetDataList(0, outH); da.SetDataList(1, outS);
    }
}

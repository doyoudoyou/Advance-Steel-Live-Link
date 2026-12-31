using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

/// <summary>No Dynamo equivalent, own name:
/// one component that bakes many objects at once. It reads the ASLL_LINK owner of every given AS handle and bakes those
/// owning components (the same "Bake to AS" as their right-click menu: tag removed, native objects kept).
/// A component is always baked as a whole: baking only some of its objects would make it rebuild the others as duplicates.</summary>
public class BakeToAsComponent : QueryComponentBase
{
    public BakeToAsComponent() : base("BakeToAS", "Bake",
        "Bake many Live Link objects at once: connect AS handles from any components, then set bake to true (a button works) or right-click > Bake now. " +
        "Every component that owns one of the handles is baked as a whole (link cut, objects stay in Advance Steel).",
        "Selection") { }
    public override Guid ComponentGuid => new("8c2f4e1a-6b3d-4f7a-9e5c-1d0a2b7c9e43");

    bool lastRun;
    readonly List<string> baked = new(), counts = new(), unlinked = new(), missing = new();

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObjects", "H", "AS handles to bake (any number, from any components; trees are flattened).", GH_ParamAccess.list);
        p.AddBooleanParameter("bake", "B", "Bake on the change from false to true (a button works). Without it, use the right-click menu.", GH_ParamAccess.item, false);
        p.AddBooleanParameter("lock", "L", "True (default) = lock every baked component, so nothing is rebuilt after the bake; Live Link components downstream of them (cuts, joints, bolts on the baked beams) are baked and locked too. " +
            "False = same as each component's own menu: features are locked, beams / plates / bolts re-solve and make a new linked copy.", GH_ParamAccess.item, true);
        p.AddColourParameter("bakeColor", "BkC", "Colour of all baked objects (native Colour Swatch or any colour). Not connected = each component's own bakeColor, else ByLayer.", GH_ParamAccess.item);
        p[0].Optional = true; p[1].Optional = true; p[2].Optional = true; p[3].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("components", "C", "Baked components (nickname, name); [downstream] = baked because it uses a baked component's output", GH_ParamAccess.list);
        p.AddTextParameter("bakedCount", "N", "Objects released per baked component, same order", GH_ParamAccess.list);
        p.AddTextParameter("unlinked", "U", "Handles with no Live Link owner (never linked, or already baked)", GH_ParamAccess.list);
        p.AddTextParameter("missing", "M", "Handles that are not in the Advance Steel model", GH_ParamAccess.list);
    }

    List<string> _handles = new(); bool _lock = true; int[] _rgb;
    readonly HashSet<string> downstream = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The Live Link component itself, or (for plain GH components in between, e.g. List Item) every Live Link
    /// component further downstream.</summary>
    static IEnumerable<IGH_Component> Downstream(IGH_Component c, int depth = 0)
    {
        if (c is LiveLinkComponent) { yield return c; yield break; }
        if (depth > 50) yield break;
        foreach (var rec in c.Params.Output.SelectMany(o => o.Recipients))
            if (rec.Attributes?.GetTopLevel?.DocObject is IGH_Component d)
                foreach (var x in Downstream(d, depth + 1)) yield return x;
    }

    /// <summary>Bakes the owners of the current handles. Must run outside a solution (it expires other components).
    /// Returns the number of components baked, -1 when AS is not ready.</summary>
    public int BakeNow()
    {
        baked.Clear(); counts.Clear(); unlinked.Clear(); missing.Clear(); downstream.Clear();
        if (!Ready()) return -1;
        var hs = _handles.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (hs.Length == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "No handles connected to steelObjects."); return 0; }
        var r = Call("objects.byhandle", new { handles = hs });
        foreach (var m in r.GetProperty("missing").EnumerateArray()) missing.Add(m.GetString());
        var owners = new List<string>();
        var doc0 = OnPingDocument();
        foreach (var o in r.GetProperty("objects").EnumerateArray())
        {
            var c = o.TryGetProperty("linkedTo", out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
            if (string.IsNullOrEmpty(c)) unlinked.Add(o.GetProperty("handle").GetString());
            else if (doc0?.Objects.OfType<LiveLinkComponent>().Any(x => x.InstanceGuid.ToString("N").Equals(LiveLinkComponent.OwnerOf(c), StringComparison.OrdinalIgnoreCase)) == true)
            { var oc = LiveLinkComponent.OwnerOf(c); if (!owners.Contains(oc, StringComparer.OrdinalIgnoreCase)) owners.Add(oc); }
            else if (!owners.Contains(c, StringComparer.OrdinalIgnoreCase)) owners.Add(c);
        }
        var doc = OnPingDocument();
        // Locked components output nothing, so a live component fed by one would see an empty input and delete its own AS
        // objects (empty-input rule). With lock on, every Live Link component downstream of a baked one is baked too.
        if (_lock && doc != null)
        {
            var queue = new Queue<string>(owners);
            while (queue.Count > 0)
            {
                var curId = queue.Dequeue();
                var cur = doc.Objects.OfType<IGH_Component>().FirstOrDefault(x => x.InstanceGuid.ToString("N").Equals(curId, StringComparison.OrdinalIgnoreCase));
                if (cur == null) continue;
                foreach (var rec in cur.Params.Output.SelectMany(o => o.Recipients))
                {
                    if (rec.Attributes?.GetTopLevel?.DocObject is not IGH_Component down) continue;
                    foreach (var ll in Downstream(down))
                    {
                        var key = ll.InstanceGuid.ToString("N");
                        if (owners.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
                        owners.Add(key); queue.Enqueue(key); downstream.Add(key);
                    }
                }
            }
        }
        int n = 0;
        foreach (var id in owners)
        {
            var comp = doc?.Objects.OfType<LiveLinkComponent>().FirstOrDefault(x => x.InstanceGuid.ToString("N").Equals(id, StringComparison.OrdinalIgnoreCase));
            int k;
            string label;
            if (comp != null)
            {
                k = comp.BakeToAs(_rgb);
                if (k < 0) continue;
                label = $"{comp.NickName} ({comp.Name})" + (downstream.Contains(id) ? " [downstream]" : "");
                if (_lock) { comp.ClearRuntimeMessages(); comp.LockAfterBaking(); comp.Message = $"baked {k}, locked"; }
                else if (comp.LockAfterBakeIsSet) { comp.ClearRuntimeMessages(); comp.LockAfterBaking(); comp.Message = $"baked {k}, locked"; }
                else comp.ExpireSolution(false);
            }
            else
            {
                // owner not in this document (another definition, or deleted): cut the link on the AS side only
                var res = AsClient.Instance.Call<AsLiveLink.Contracts.SyncResult>("component.bake", new AsLiveLink.Contracts.ComponentRequest { ComponentId = id, Rgb = _rgb });
                k = res.Deleted; label = $"{id} (not in this document)";
            }
            baked.Add(label); counts.Add(k.ToString()); n++;
        }
        return n;
    }

    void Schedule()
    {
        var doc = OnPingDocument();
        if (doc == null) return;
        doc.ScheduleSolution(1, _ =>
        {
            try { BakeNow(); }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); }
            ExpireSolution(false);
        });
    }

    protected override void AppendAdditionalComponentMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalComponentMenuItems(menu);
        Menu_AppendItem(menu, "Bake now", (s, e) => Schedule());
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>(); da.GetDataList(0, hs);
        bool run = false; da.GetData(1, ref run);
        bool lk = true; da.GetData(2, ref lk);
        var col = System.Drawing.Color.Empty; _rgb = Params.Input.Count > 3 && da.GetData(3, ref col) ? new[] { (int)col.R, col.G, col.B } : null;
        _handles = hs; _lock = lk;
        bool rising = run && !lastRun; lastRun = run;
        if (rising) Schedule();
        if (unlinked.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{unlinked.Count} handle(s) have no Live Link owner (never linked or already baked): {string.Join(", ", unlinked)}");
        if (missing.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{missing.Count} handle(s) are not in the Advance Steel model: {string.Join(", ", missing)}");
        da.SetDataList(0, baked); da.SetDataList(1, counts); da.SetDataList(2, unlinked); da.SetDataList(3, missing);
        Message = baked.Count == 0 ? (hs.Count == 0 ? "waiting" : $"{hs.Count} handles") : $"baked {baked.Count} comp.";
    }
}

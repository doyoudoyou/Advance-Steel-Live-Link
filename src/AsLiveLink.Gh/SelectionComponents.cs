using System.Text.Json;
using Grasshopper.Kernel;
using GH_IO.Serialization;

namespace AsLiveLink.Gh;

/// <summary>Phase 3.2: components that bring existing Advance Steel objects into Grasshopper. They never create, change
/// or delete AS objects (plain GH_Component, not LiveLinkComponent): removing them leaves the model untouched.
/// Output handles plug into the element / objectsToConnect inputs of the feature and connector components.</summary>
public abstract class QueryComponentBase : GH_Component
{
    public override bool Read(GH_IReader reader) => ParamCompat.Read(this, reader, () => base.Read(reader));

    /// <summary>Read-only components get the same original icons as the sync components (IconPainter).</summary>
    protected override System.Drawing.Bitmap Icon => IconPainter.For(GetType().Name);

    protected QueryComponentBase(string name, string nick, string desc, string sub) : base(name, nick, desc, "AS Live Link", sub) { }

    protected static JsonElement Call(string method, object prms)
    {
        var json = AsClient.Instance.CallJson(method, JsonSerializer.Serialize(prms));
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    protected bool Ready()
    {
        var nr = AsClient.Instance.CheckReady();
        if (nr != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, nr); return false; }
        if (AsClient.Instance.VersionMismatch is string vm) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, vm);
        return true;
    }

    public override void CreateAttributes() => m_attributes = new LiveLinkAttributes(this);
}

public abstract class QueryComponent : QueryComponentBase
{
    protected QueryComponent(string name, string nick, string desc) : base(name, nick, desc, "Selection") { }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("steelObjects", "H", "AS object handles", GH_ParamAccess.list);
        p.AddTextParameter("type", "T", "Object type (Advance Steel class name: StraightBeam, BentBeam, PolyBeam, Plate, AnchorPattern, ...)", GH_ParamAccess.list);
        p.AddBooleanParameter("linked", "L", "True when the object is owned by a Live Link component (changing it there will rebuild it)", GH_ParamAccess.list);
    }

    protected void Output(IGH_DataAccess da, IEnumerable<JsonElement> objs)
    {
        var l = objs.ToList();
        da.SetDataList(0, l.Select(o => o.GetProperty("handle").GetString()));
        da.SetDataList(1, l.Select(o => o.GetProperty("type").GetString()));
        da.SetDataList(2, l.Select(o => o.TryGetProperty("linkedTo", out var c) && c.ValueKind == JsonValueKind.String));
        Message = $"{l.Count} object(s)";
    }

}

/// <summary>Dynamo: SelectAdvanceSteelObjects. Select objects in AS, then right-click "Get selection from AS". The handles are
/// stored in the .gh file; each solve re-checks them against the model and drops (and warns about) deleted ones.</summary>
public class SelectAdvanceSteelObjectsComponent : QueryComponent
{
    public SelectAdvanceSteelObjectsComponent() : base("SelectAdvanceSteelObjects", "ASSel",
        "Objects selected in Advance Steel. Select them in AS, then right-click this component > Get selection from AS. The handles are saved with the definition.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c040");
    readonly List<string> stored = new();
    public IReadOnlyList<string> Stored => stored;

    protected override void RegisterInputParams(GH_InputParamManager p) { }

    /// <summary>Menu action: replace the stored handles with AS's current selection. Returns the count, or -1 when AS is not ready.</summary>
    public int TakeSelection()
    {
        if (!Ready()) return -1;
        var r = Call("select.current", new { });
        var hs = r.GetProperty("objects").EnumerateArray().Select(o => o.GetProperty("handle").GetString()).ToList();
        int other = r.GetProperty("nonModelEntities").GetInt32();
        RecordUndoEvent("Get selection from AS");
        stored.Clear(); stored.AddRange(hs);
        if (hs.Count == 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Nothing usable is selected in Advance Steel (select objects there first).");
        if (other > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{other} selected entit(ies) are not Advance Steel model objects and were ignored.");
        ExpireSolution(true);
        return hs.Count;
    }

    protected override void AppendAdditionalComponentMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalComponentMenuItems(menu);
        Menu_AppendItem(menu, "Get selection from AS", (s, e) =>
        {
            try { TakeSelection(); }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); }
        });
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        if (stored.Count == 0) { Message = "empty"; AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Select objects in Advance Steel, then right-click > Get selection from AS."); return; }
        if (!Ready()) return;
        try
        {
            var r = Call("objects.byhandle", new { handles = stored });
            var miss = r.GetProperty("missing").EnumerateArray().Select(x => x.GetString()).ToList();
            if (miss.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{miss.Count} stored object(s) no longer exist in the model: {string.Join(", ", miss)}");
            Output(da, r.GetProperty("objects").EnumerateArray());
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }

    public override bool Write(GH_IWriter writer)
    {
        writer.SetString("asll_handles", string.Join(",", stored));
        return base.Write(writer);
    }

    public override bool Read(GH_IReader reader)
    {
        stored.Clear();
        if (reader.ItemExists("asll_handles"))
            stored.AddRange(reader.GetString("asll_handles").Split(',', StringSplitOptions.RemoveEmptyEntries));
        return base.Read(reader);
    }
}

/// <summary>Dynamo: GetSteelObjectsByType.</summary>
public class GetSteelObjectsByTypeComponent : QueryComponent
{
    public GetSteelObjectsByTypeComponent() : base("GetSteelObjectsByType", "ASByType",
        "All Advance Steel objects of the given types in the current model. Re-reads the model on every solve (double-click to refresh).") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c041");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("objectTypes", "T", "Advance Steel class names, e.g. StraightBeam, BentBeam, PolyBeam, Plate, AnchorPattern, InfinitMidScrewBoltPattern, CircleScrewBoltPattern, Connector, WeldPoint, WeldLine. Empty = every model object.", GH_ParamAccess.list);
        p[0].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var t = new List<string>(); da.GetDataList(0, t);
        if (!Ready()) return;
        try
        {
            var r = Call("objects.bytype", new { types = t });
            var unk = r.GetProperty("unknownTypes").EnumerateArray().Select(x => x.GetString()).ToList();
            if (unk.Count > 0)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"No object of type {string.Join(", ", unk)} in the model. Types present: {string.Join(", ", r.GetProperty("typesInModel").EnumerateArray().Select(x => x.GetString()))}");
            Output(da, r.GetProperty("objects").EnumerateArray());
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Dynamo: SelectionFilter.FilterSelectionByType.</summary>
public class FilterSelectionByTypeComponent : QueryComponent
{
    public FilterSelectionByTypeComponent() : base("SelectionFilter.FilterSelectionByType", "ASFilter",
        "Keep only the handles whose Advance Steel type is in objectTypeFilters. Handles not in the model are dropped with a warning.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c042");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObjects", "H", "AS handles", GH_ParamAccess.list);
        p.AddTextParameter("objectTypeFilters", "T", "Accepted Advance Steel class names (see GetSteelObjectsByType)", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var h = new List<string>(); var t = new List<string>();
        if (!da.GetDataList(0, h) || !da.GetDataList(1, t)) return;
        if (!Ready()) return;
        try
        {
            var r = Call("objects.byhandle", new { handles = h });
            var miss = r.GetProperty("missing").EnumerateArray().Select(x => x.GetString()).ToList();
            if (miss.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{miss.Count} handle(s) not in the model: {string.Join(", ", miss)}");
            var want = t.Select(x => x.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Output(da, r.GetProperty("objects").EnumerateArray().Where(o => want.Contains(o.GetProperty("type").GetString())));
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

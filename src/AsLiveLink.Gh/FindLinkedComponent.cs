using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

/// <summary>Phase 4.1 (Tekla Live Link 2026 "Find Linked Component"; no Dynamo equivalent, own name): select objects in
/// Advance Steel, then run this component. It reads AS's current selection (select.current), takes the owning component id
/// from each object's ASLL_LINK tag (= the owner's InstanceGuid "N") and selects + zooms to those components on the canvas.
/// Read-only: it never changes AS objects.</summary>
public class FindLinkedComponentComponent : QueryComponentBase
{
    public FindLinkedComponentComponent() : base("FindLinkedComponent", "ASFind",
        "Select objects in Advance Steel, then set run to true (or right-click > Find from AS selection). Selects and zooms to the Grasshopper components that own them.",
        "Selection") { }
    public override Guid ComponentGuid => new("3f6c2a71-8d4e-4b0f-9c1a-5e2d7b8a4c61");

    bool lastRun;
    readonly List<string> names = new(), ids = new(), handles = new(), unlinked = new(), elsewhere = new();

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddBooleanParameter("run", "R", "Find on the change from false to true (a button works). Without it, use the right-click menu.", GH_ParamAccess.item, false);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("components", "C", "Found components (nickname, name)", GH_ParamAccess.list);
        p.AddTextParameter("componentIds", "I", "Their ids (InstanceGuid, N format), same order", GH_ParamAccess.list);
        p.AddTextParameter("steelObjects", "H", "Selected AS objects owned by each found component (comma separated handles), same order", GH_ParamAccess.list);
        p.AddTextParameter("unlinked", "U", "Selected AS objects with no Live Link owner (never linked, or baked)", GH_ParamAccess.list);
        p.AddTextParameter("notInThisDocument", "N", "Owner ids that are not in this Grasshopper document (another definition, or the component was deleted)", GH_ParamAccess.list);
    }

    /// <summary>Reads AS's selection and selects the owning components in this document. Returns the number found, -1 when AS is not ready.</summary>
    public int Find()
    {
        if (!Ready()) return -1;
        var r = Call("select.current", new { });
        var byOwner = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        names.Clear(); ids.Clear(); handles.Clear(); unlinked.Clear(); elsewhere.Clear();
        foreach (var o in r.GetProperty("objects").EnumerateArray())
        {
            var h = o.GetProperty("handle").GetString();
            if (o.TryGetProperty("linkedTo", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.String && !string.IsNullOrEmpty(c.GetString()))
            {
                var own = LiveLinkComponent.OwnerOf(c.GetString());
                if (!byOwner.TryGetValue(own, out var l)) byOwner[own] = l = new List<string>();
                l.Add(h);
            }
            else unlinked.Add(h);
        }
        var doc = OnPingDocument();
        var found = new List<IGH_DocumentObject>();
        foreach (var kv in byOwner)
        {
            var obj = doc?.Objects.FirstOrDefault(x => x.InstanceGuid.ToString("N").Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
            if (obj == null) { elsewhere.Add(kv.Key); continue; }
            found.Add(obj);
            names.Add($"{obj.NickName} ({obj.Name})"); ids.Add(kv.Key); handles.Add(string.Join(",", kv.Value));
        }
        if (doc != null && found.Count > 0)
        {
            foreach (var x in doc.Objects) x.Attributes.Selected = false;
            foreach (var x in found) x.Attributes.Selected = true;
            var canvas = Grasshopper.Instances.ActiveCanvas;
            if (canvas != null && canvas.Document == doc)
            {
                canvas.Viewport.Focus(found.Select(x => (IGH_Attributes)x.Attributes).ToList());
                canvas.Refresh();
            }
        }
        int other = r.GetProperty("nonModelEntities").GetInt32();
        if (r.GetProperty("objects").GetArrayLength() == 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Nothing usable is selected in Advance Steel (select objects there first).");
        if (other > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{other} selected entit(ies) are not Advance Steel model objects and were ignored.");
        if (elsewhere.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{elsewhere.Count} owner(s) are not in this Grasshopper document.");
        return found.Count;
    }

    protected override void AppendAdditionalComponentMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalComponentMenuItems(menu);
        Menu_AppendItem(menu, "Find from AS selection", (s, e) =>
        {
            try { Find(); ExpireSolution(true); }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); }
        });
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        bool run = false; da.GetData(0, ref run);
        bool rising = run && !lastRun; lastRun = run;
        if (rising)
        {
            try { Find(); }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
        }
        da.SetDataList(0, names); da.SetDataList(1, ids); da.SetDataList(2, handles); da.SetDataList(3, unlinked); da.SetDataList(4, elsewhere);
        Message = names.Count + unlinked.Count + elsewhere.Count == 0 ? "waiting" : $"{names.Count} found";
    }
}

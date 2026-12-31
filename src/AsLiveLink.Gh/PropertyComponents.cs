using System.Text.Json;
using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;

namespace AsLiveLink.Gh;

/// <summary>Phase 3.4 (Dynamo: Property.GetObjectProperties + SteelObject.GetUserAttribute). Read only.</summary>
public class PropertyGetObjectPropertiesComponent : QueryComponentBase
{
    public PropertyGetObjectPropertiesComponent() : base("Property.GetObjectProperties", "GetProps",
        "Material, Note, Coating, Denotation, Assembly, ItemNumber, Role and user attributes 1..10 of existing AS objects. Read only.", "Properties") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c060");

    static readonly string[] Six = { "Material", "Note", "Coating", "Denotation", "Assembly", "ItemNumber" };

    protected override void RegisterInputParams(GH_InputParamManager p) =>
        p.AddTextParameter("steelObject", "H", "AS handles", GH_ParamAccess.list);

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        foreach (var n in Six) p.AddTextParameter(char.ToLowerInvariant(n[0]) + n[1..], n[..Math.Min(3, n.Length)], n, GH_ParamAccess.list);
        p.AddTextParameter("userAttributes", "UA", "User attributes 1..10, one branch per object", GH_ParamAccess.tree);
        p.AddTextParameter("properties", "P", "All values as Name=Value, one branch per object (edit and feed into Property.SetObjectProperty)", GH_ParamAccess.tree);
        p.AddTextParameter("role", "Rol", "Model Role (appended last so saved definitions keep their wiring)", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>();
        if (!da.GetDataList(0, hs) || !Ready()) return;
        try
        {
            var arr = Call("props.read", new { handles = hs }).EnumerateArray().ToList();
            var bad = arr.Where(o => o.GetProperty("status").GetString() != "ok").Select(o => $"{o.GetProperty("handle").GetString()}: {o.GetProperty("status").GetString()}").ToList();
            if (bad.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, string.Join("; ", bad));
            for (int k = 0; k < Six.Length; k++)
                da.SetDataList(k, arr.Select(o => o.GetProperty("status").GetString() == "ok" ? o.GetProperty("values").GetProperty(Six[k]).GetString() : null));
            var ua = new GH_Structure<GH_String>(); var all = new GH_Structure<GH_String>();
            for (int i = 0; i < arr.Count; i++)
            {
                var path = new GH_Path(i);
                ua.EnsurePath(path); all.EnsurePath(path);
                if (arr[i].GetProperty("status").GetString() != "ok") continue;
                foreach (var pr in arr[i].GetProperty("values").EnumerateObject())
                {
                    all.Append(new GH_String(pr.Name + "=" + pr.Value.GetString()), path);
                    if (pr.Name.StartsWith("UserAttribute")) ua.Append(new GH_String(pr.Value.GetString()), path);
                }
            }
            da.SetDataTree(Six.Length, ua); da.SetDataTree(Six.Length + 1, all);
            da.SetDataList(Six.Length + 2, arr.Select(o => o.GetProperty("status").GetString() == "ok" ? o.GetProperty("values").GetProperty("Role").GetString() : null));
            Message = $"{arr.Count - bad.Count} / {arr.Count}";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Phase 3.4 (Dynamo: Property.SetObjectProperty + SteelObject.SetUserAttribute) on existing objects.
/// Live: deleting the component restores the original values; Bake keeps the values (and locks the component).</summary>
public class PropertySetObjectPropertyComponent : SyncComponent
{
    public PropertySetObjectPropertyComponent() : base("Property.SetObjectProperty", "SetProps",
        "Set string properties of existing AS objects (e.g. from SelectAdvanceSteelObjects). Deleting this component restores the original values; Bake keeps them. Objects created by a Live Link component are refused: use its properties input.", "Properties") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c061");
    protected override bool LockAfterBake => true;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", "AS handles of existing objects (not owned by another Live Link component)", GH_ParamAccess.list);
        p.AddTextParameter("properties", "P", "Name=Value entries applied to every object. Names: Material, Note, Coating, Denotation, Assembly, ItemNumber, Role, UserAttribute1..UserAttribute10. Role = Model Role (e.g. Beam, Column); drawing processes pick styles by it. Advance Steel does not validate the values (a misspelt material is stored as typed).", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>(); var pr = new List<string>();
        if (!da.GetDataList(0, hs) || !da.GetDataList(1, pr)) return;
        if (!TryParseProps(pr, out var props, out var err)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err); return; }
        Send(da, "props.sync", new PropsSyncRequest { ComponentId = ComponentId, Handles = hs.ToArray(), Properties = props });
    }
}

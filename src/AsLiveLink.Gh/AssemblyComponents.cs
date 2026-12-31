using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;

namespace AsLiveLink.Gh;

/// <summary>Phase 4.5 Assembly.Deconstruct (own name; Tekla Get Assembly / Deconstruct Assembly): parts -> their assemblies.
/// mode shop (default) = shop-connected parts (the fabricated assembly); connected = shop + site connections.
/// One output item / branch per distinct assembly; inputs in the same assembly are merged. Read-only.</summary>
public class AssemblyDeconstructComponent : QueryComponentBase
{
    public AssemblyDeconstructComponent() : base("Assembly.Deconstruct", "AsmDec",
        "Read the assemblies of Advance Steel parts: main part, members (beams and plates) and assembly number. Read-only.", "Assembly") { }
    public override Guid ComponentGuid => new("e2b7c4a9-3d1f-4c8e-a65b-9f0d2e7a1b53");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObjects", "E", "AS handles of beams / plates (any member of an assembly).", GH_ParamAccess.list);
        p.AddTextParameter("mode", "M", "shop (default): parts connected in the shop = the fabricated assembly. connected: shop and site connections (everything connected).", GH_ParamAccess.item, "shop");
        p[1].Optional = true;   // empty = shop
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("mainPart", "Main", "Main part handle per assembly (empty when no main part is set)", GH_ParamAccess.list);
        p.AddTextParameter("assemblyNumber", "No", "Assembly (main part position) number, e.g. T-1; empty when not numbered", GH_ParamAccess.list);
        p.AddTextParameter("members", "Mem", "Member handles, one branch per assembly (main part first)", GH_ParamAccess.tree);
        p.AddIntegerParameter("assemblyIndex", "Idx", "For each input, the index of its assembly in the outputs", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>(); string mode = "shop";
        if (!da.GetDataList(0, hs)) return;
        da.GetData(1, ref mode);
        // a multi-line Panel sends "15E1\n15DB" as one string: split on line breaks, commas, semicolons and spaces
        hs = hs.Where(x => x != null).SelectMany(x => x.Split(new[] { '\r', '\n', ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)).ToList();
        if (hs.Count == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "No handles given."); return; }
        if (!Ready()) return;
        try
        {
            var r = Call("assembly.deconstruct", new { handles = hs, mode });
            var asm = r.GetProperty("assemblies").EnumerateArray().ToList();
            var tree = new GH_Structure<GH_String>();
            for (int i = 0; i < asm.Count; i++)
                tree.AppendRange(asm[i].GetProperty("members").EnumerateArray().Select(x => new GH_String(x.GetString())), new GH_Path(i));
            string Main(System.Text.Json.JsonElement a) => a.GetProperty("mainPart").ValueKind == System.Text.Json.JsonValueKind.String ? a.GetProperty("mainPart").GetString() : "";
            da.SetDataList(0, asm.Select(Main));
            da.SetDataList(1, asm.Select(a => a.GetProperty("assemblyNumber").GetString()));
            da.SetDataTree(2, tree);
            da.SetDataList(3, r.GetProperty("inputs").EnumerateArray().Select(x => x.GetProperty("assembly").GetInt32()));
            if (asm.Any(a => Main(a) == "")) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Some assemblies have no main part set.");
            Message = asm.Count == 1 ? "1 assembly" : $"{asm.Count} assemblies";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); }
    }
}

/// <summary>Phase 4.7 Assembly.SetMainPart (own name; Tekla "set as main part"): makes each part the main part of its
/// shop assembly. AS clears the previous main part. This MODIFIES existing objects: deleting or baking the component does
/// not restore the previous main part, and a main part cannot be unset (AS 2027 ignores IsMainPart = false).
/// To put parts into an assembly, connect them in the shop (WeldPoint / WeldLine / bolts with connectionType 2).</summary>
public class AssemblySetMainPartComponent : QueryComponentBase
{
    public AssemblySetMainPartComponent() : base("Assembly.SetMainPart", "AsmMain",
        "Make each part the main part of its assembly (AS clears the old one). Changes existing objects; not undone when the component is deleted.", "Assembly") { }
    public override Guid ComponentGuid => new("5c9e1f3a-7b2d-4e8a-b1c6-3d4f9a2e8b75");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObjects", "E", "AS handles of beams / plates; one per assembly.", GH_ParamAccess.list);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("status", "St", "set / unchanged (already the main part) per input", GH_ParamAccess.list);
        p.AddTextParameter("previousMain", "Prev", "Main part of the assembly before the change (empty when there was none)", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>();
        if (!da.GetDataList(0, hs)) return;
        hs = hs.Where(x => x != null).SelectMany(x => x.Split(new[] { '\r', '\n', ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)).ToList();
        if (hs.Count == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "No handles given."); return; }
        if (!Ready()) return;
        try
        {
            var r = Call("assembly.setmain", new { handles = hs });
            var items = r.GetProperty("items").EnumerateArray().ToList();
            da.SetDataList(0, items.Select(x => x.GetProperty("status").GetString()));
            da.SetDataList(1, items.Select(x => x.GetProperty("previousMain").ValueKind == System.Text.Json.JsonValueKind.String ? x.GetProperty("previousMain").GetString() : ""));
            int set = items.Count(x => x.GetProperty("status").GetString() == "set");
            Message = $"{set} set, {items.Count - set} unchanged";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); }
    }
}

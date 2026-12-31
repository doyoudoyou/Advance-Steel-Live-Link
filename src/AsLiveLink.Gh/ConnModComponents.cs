using AsLiveLink.Contracts;
using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

/// <summary>Phase 4.12: modify existing bolts / anchors / welds (no Dynamo equivalent; names follow Plate.Set...).
/// Every value input is optional: only connected values are changed, the rest stay as they are. One value applies to every object.
/// Deleting the component restores the original values; Bake keeps them (component locks).</summary>
public abstract class ConnModBase : SyncComponent
{
    protected ConnModBase(string name, string nick, string desc) : base(name, nick, desc + " Works on existing objects (not on ones created by a Live Link component). Only connected values change. Deleting this component restores the original; Bake keeps the change.", "Modify") { }
    protected override bool LockAfterBake => true;
    protected abstract string Field { get; }
    /// <summary>(input name, nick, help, kind: n = number in Rhino units, i = integer, r = number without units, t = text)</summary>
    protected abstract (string name, string nick, string help, char kind)[] Values { get; }
    protected abstract string HandleHelp { get; }

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", HandleHelp, GH_ParamAccess.list);
        foreach (var v in Values)
        {
            int i = v.kind switch
            {
                'i' => p.AddIntegerParameter(v.name, v.nick, v.help, GH_ParamAccess.item),
                't' => p.AddTextParameter(v.name, v.nick, v.help, GH_ParamAccess.item),
                _ => p.AddNumberParameter(v.name, v.nick, v.help, GH_ParamAccess.item),
            };
            p[i].Optional = true;
        }
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var hs = new List<string>();
        if (!da.GetDataList(0, hs)) return;
        var k = Units.ToMm; var inv = System.Globalization.CultureInfo.InvariantCulture;
        var vals = new Dictionary<string, string>();
        for (int j = 0; j < Values.Length; j++)
        {
            var v = Values[j];
            if (v.kind == 't') { string s = null; if (da.GetData(j + 1, ref s) && s != null) vals[v.name] = s.Trim(); }
            else if (v.kind == 'i') { int n = 0; if (da.GetData(j + 1, ref n)) vals[v.name] = n.ToString(inv); }
            else { double n = 0; if (da.GetData(j + 1, ref n)) vals[v.name] = (v.kind == 'n' ? n * k : n).ToString("R", inv); }
        }
        if (vals.Count == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "No value connected: nothing to change."); return; }
        Send(da, "connmod.sync", new ConnModSyncRequest
        {
            ComponentId = ComponentId, Field = Field,
            Items = hs.Select((h, i) => new ConnModItem { Index = i, Handle = h?.Trim(), Values = new Dictionary<string, string>(vals) }).ToArray()
        });
    }
}

public class BoltSetSizeComponent : ConnModBase
{
    public BoltSetSizeComponent() : base("Bolt.SetSize", "BoltSize", "Change diameter, standard, grade, bolt assembly or hole tolerance of existing bolt patterns. The combination must be in the Advance Steel bolt table of the active region.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c08d");
    protected override string Field => "bolt";
    protected override string HandleHelp => "AS handles of existing bolt patterns (rectangular or circular; not anchors)";
    protected override (string, string, string, char)[] Values => new[]
    {
        ("diameter", "D", "Bolt diameter (Rhino units)", 'n'),
        ("standard", "Std", "Bolt standard, e.g. XOX", 't'),
        ("grade", "Gr", "Grade, e.g. 8.8", 't'),
        ("assembly", "Asm", "Bolt assembly (set), e.g. Standard", 't'),
        ("holeTolerance", "Tol", "Hole tolerance (Rhino units, >= 0)", 'n'),
    };
}

public class BoltSetLayoutComponent : ConnModBase
{
    public BoltSetLayoutComponent() : base("Bolt.SetLayout", "BoltLayout", "Change the arrangement of existing bolt patterns: nx / ny / dx / dy for rectangular, count / radius for circular. The holes follow (bolts are reconnected); every bolt must stay on every connected part.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c08e");
    protected override string Field => "layout";
    protected override string HandleHelp => "AS handles of existing rectangular or circular bolt patterns";
    protected override (string, string, string, char)[] Values => new[]
    {
        ("nx", "Nx", "Rectangular: bolts in x (>= 1)", 'i'),
        ("ny", "Ny", "Rectangular: bolts in y (>= 1)", 'i'),
        ("dx", "Dx", "Rectangular: spacing in x (Rhino units)", 'n'),
        ("dy", "Dy", "Rectangular: spacing in y (Rhino units)", 'n'),
        ("count", "N", "Circular: number of bolts (>= 2)", 'i'),
        ("radius", "R", "Circular: radius (Rhino units)", 'n'),
    };
}

public class AnchorSetSizeComponent : ConnModBase
{
    public AnchorSetSizeComponent() : base("Anchor.SetSize", "AnchorSize", "Change diameter, length, standard or grade of existing anchor patterns. Without a length AS picks its table length for the diameter; sizes outside the AS anchor table are refused.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c08f");
    protected override string Field => "anchor";
    protected override string HandleHelp => "AS handles of existing anchor patterns";
    protected override (string, string, string, char)[] Values => new[]
    {
        ("diameter", "D", "Anchor diameter (Rhino units)", 'n'),
        ("length", "L", "Anchor length (Rhino units)", 'n'),
        ("standard", "Std", "Anchor standard, e.g. HOLDING DOWN BOLTS", 't'),
        ("grade", "Gr", "Grade, e.g. 4.6", 't'),
    };
}

public class WeldSetPropertiesComponent : ConnModBase
{
    public WeldSetPropertiesComponent() : base("Weld.SetProperties", "WeldProps", "Change existing weld points / weld lines: seam thickness and weld type of the upper and lower seam, weld texts and prefix. Weld types: kTWeld (fillet, AS default), kVWeld, kIWeld, kHVWeld, ...") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c090");
    protected override string Field => "weld";
    protected override string HandleHelp => "AS handles of existing weld points or weld lines";
    protected override (string, string, string, char)[] Values => new[]
    {
        ("thicknessUpper", "TU", "Upper seam thickness (Rhino units, > 0)", 'n'),
        ("thicknessLower", "TL", "Lower seam thickness (Rhino units, > 0)", 'n'),
        ("typeUpper", "WU", "Upper seam weld type, e.g. kTWeld, kVWeld", 't'),
        ("typeLower", "WL", "Lower seam weld type", 't'),
        ("mainText", "Txt", "Main weld text", 't'),
        ("doubleText", "Txt2", "Double (second) weld text", 't'),
        ("prefix", "Pre", "Weld prefix", 't'),
    };
}

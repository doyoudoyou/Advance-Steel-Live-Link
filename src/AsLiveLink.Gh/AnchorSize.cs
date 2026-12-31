using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

/// <summary>3.13: optional anchor size inputs shared by the anchor components (appended after the existing inputs).
/// Dynamo-AS sets these through additionalAnchorBoltParameters; here they are plain optional inputs.
/// Lives on SyncComponent because GH_InputParamManager is protected inside GH_Component.</summary>
public abstract partial class SyncComponent
{
    protected static int AddAnchorSize(GH_InputParamManager p)
    {
        int first = p.AddNumberParameter("anchorDiameter", "D", "Optional anchor diameter (Rhino units). Empty = Advance Steel default (GBR: M20). AS then uses its table length for this diameter unless anchorLength is given.", GH_ParamAccess.item);
        p.AddNumberParameter("anchorLength", "L", "Optional anchor length (Rhino units). Empty = AS table length for the diameter.", GH_ParamAccess.item);
        p.AddTextParameter("anchorStandard", "Std", "Optional AS anchor standard, e.g. HOLDING DOWN BOLTS. Empty = AS default.", GH_ParamAccess.item);
        p.AddTextParameter("anchorGrade", "Gr", "Optional grade, e.g. 4.6 or 8.8. Empty = AS default.", GH_ParamAccess.item);
        for (int i = first; i < first + 4; i++) p[i].Optional = true;
        return first;
    }

    protected static (double d, double l, string std, string gr) GetAnchorSize(IGH_DataAccess da, int first)
    {
        double d = 0, l = 0; string std = null, gr = null;
        da.GetData(first, ref d); da.GetData(first + 1, ref l); da.GetData(first + 2, ref std); da.GetData(first + 3, ref gr);
        var k = Units.ToMm;
        return (d * k, l * k, std, gr);
    }
}

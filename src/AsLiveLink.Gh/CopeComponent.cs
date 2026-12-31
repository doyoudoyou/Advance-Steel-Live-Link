using AsLiveLink.Contracts;
using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

public class BeamCopeComponent : SyncComponent
{
    protected override bool LockAfterBake => true;
    public BeamCopeComponent() : base("BeamCope.ByRectangularOrthoCope", "Cope", "Cope a beam end (Advance Steel BeamNotch2Ortho). Side is beam-local: upper cuts the half opposite the beam ZAxis. Depth is measured from the section centre line to the cut edge.", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c007");

    // Cope features have no display entity; select the beams they cut instead.
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("beam", "B", "AS handles of the beams (handle output of a beam component)", GH_ParamAccess.list);
        p.AddTextParameter("end", "E", "start or end. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("side", "Sd", "upper or lower (beam-local). One value, or one per beam.", GH_ParamAccess.list);
        p.AddNumberParameter("length", "L", "Cope length along the beam (Rhino units). One value, or one per beam.", GH_ParamAccess.list);
        p.AddNumberParameter("depth", "D", "Depth from the section centre line (Rhino units). One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("cornerType", "Ct", "Optional: straight (default), round or boringHole. One value, or one per beam.", GH_ParamAccess.list);
        p.AddNumberParameter("cornerRadius", "Cr", "Optional corner radius (Rhino units): required > 0 for round/boringHole, 0 for straight.", GH_ParamAccess.list);
        p[5].Optional = true; p[6].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var beam = new List<string>(); var end = new List<string>(); var side = new List<string>();
        var len = new List<double>(); var dep = new List<double>();
        if (!da.GetDataList(0, beam) || !da.GetDataList(1, end) || !da.GetDataList(2, side) || !da.GetDataList(3, len) || !da.GetDataList(4, dep)) return;
        var ct = new List<string>(); var cr = new List<double>(); da.GetDataList(5, ct); da.GetDataList(6, cr);
        foreach (var (name, n) in new[] { ("cornerType", ct.Count), ("cornerRadius", cr.Count) })
            if (n > 1 && n != beam.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per beam ({beam.Count})."); return; }
        foreach (var (name, n) in new[] { ("end", end.Count), ("side", side.Count), ("length", len.Count), ("depth", dep.Count) })
            if (n != 1 && n != beam.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per beam ({beam.Count})."); return; }
        var k = Units.ToMm;
        T Pick<T>(List<T> l, int i) => l.Count == 1 ? l[0] : l[i];
        var items = beam.Select((b, i) => new CopeItem
        {
            Index = i, Beam = b, End = Pick(end, i)?.Trim().ToLowerInvariant(), Side = Pick(side, i)?.Trim().ToLowerInvariant(),
            Length = Pick(len, i) * k, Depth = Pick(dep, i) * k,
            CornerType = ct.Count == 0 ? null : Pick(ct, i)?.Trim(), CornerRadius = cr.Count == 0 ? 0 : Pick(cr, i) * k
        }).ToArray();
        Send(da, "copes.sync", new CopeSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

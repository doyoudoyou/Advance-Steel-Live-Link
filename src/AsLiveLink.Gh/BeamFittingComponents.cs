using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Advance Steel Features palette "Shorten at UCS" (astm14crShortUCS): cut a straight beam at a plane (the UCS XY
/// plane) and remove the part on the side of the chosen end. Same BeamShortening feature as BeamPlaneCut.ByCS; only the
/// side rule differs (by beam end, not by the plane's Z direction). Own name (Dynamo has no such node).</summary>
public class BeamShortenAtUcsComponent : SyncComponent
{
    protected override bool LockAfterBake => true;
    public BeamShortenAtUcsComponent() : base("BeamShorten.AtUCS", "ShortUCS",
        "Advance Steel 'Shorten at UCS': cut straight or bent beams at the XY plane of a coordinate system and remove the part beyond it on the chosen end. The plane must cross the beam's system line.", "Features") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c087");
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("element", "E", "AS handles of straight or bent beams", GH_ParamAccess.list);
        p.AddPlaneParameter("ucs", "UCS", "Coordinate system; the beam is cut at its XY plane. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("end", "End", "Which end is removed: start, end, or empty = the end nearer the plane (like picking the beam near that end in AS). One value, or one per beam.", GH_ParamAccess.list);
        p[2].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var el = new List<string>(); var cs = new List<Plane>(); var ends = new List<string>();
        if (!da.GetDataList(0, el) || !da.GetDataList(1, cs)) return;
        da.GetDataList(2, ends);
        if (!GA.Counts(this, el.Count, ("ucs", cs.Count, false), ("end", ends.Count, true))) return;
        var k = Units.ToMm;
        var items = el.Select((h, i) =>
        {
            var pl = GA.Pick(cs, i);
            var e = ends.Count == 0 ? "" : (GA.Pick(ends, i) ?? "").Trim().ToLowerInvariant();
            return new PlaneCutItem { Index = i, Beam = h?.Trim(), Point = Units.Mm(pl.Origin, k), Normal = GA.V(pl.ZAxis), RemoveEnd = e.Length == 0 ? "auto" : e };
        }).ToArray();
        Send(da, "planecuts.sync", new PlaneCutSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

/// <summary>Advance Steel Features palette "Cut at object" (FitterJoint) and "Mitre" (FitterJoint2): native joints between two
/// straight or bent beams, written through joints.sync like Joint.ByInputs. Each component exposes the options of its AS dialog
/// as named inputs (Phase 4.8b/c, measured in tests/gh/fitting_param_probe*.py); other parameters can still be given as text.</summary>
public abstract class BeamFitterComponentBase : SyncComponent
{
    readonly string _rule;
    /// <summary>After Bake the joint stays on the beams; a new solve would add a second cut, so lock like other features.</summary>
    protected override bool LockAfterBake => true;
    protected BeamFitterComponentBase(string name, string nick, string desc, string rule) : base(name, nick, desc, "Features") { _rule = rule; }
    protected override IEnumerable<string> SelectionHandles() =>
        Params.Input[0].VolatileData.AllData(true).Concat(Params.Input[1].VolatileData.AllData(true)).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));
    protected abstract string FirstHelp { get; }
    /// <summary>Different list lengths: pair each second input with the first input it meets (Cut at object only).</summary>
    protected virtual bool AutoPairs => false;
    /// <summary>Automatic pairing for Mitre: corners only (both beams meet with an end), each pair once.</summary>
    protected virtual bool IsMitre => false;
    sealed class PairResult { public string Cut { get; set; } public string Against { get; set; } public string End { get; set; } public double? Gap { get; set; } }
    protected abstract string SecondHelp { get; }
    List<(string a, string b)> _pairs = new();
    protected override string ItemLabel(int i) => i < _pairs.Count ? $"pair {i + 1} ({Params.Input[0].NickName} {_pairs[i].a?.Trim()} / {Params.Input[1].NickName} {_pairs[i].b?.Trim()})" : base.ItemLabel(i);
    protected override string FailureText(string e)
    {
        var m = System.Text.RegularExpressions.Regex.Match(e ?? "", @"is (\d+) mm from .* \(more than (\d+) mm (between system lines|to the plate body)\)");
        return m.Success ? $"the two beams do not meet ({m.Groups[1].Value} mm apart, limit {m.Groups[2].Value} mm)." : e;
    }

    protected enum Kind { Int01, Length, Bool, PositiveLength }
    /// <summary>(input name, nick, AS parameter, kind, help) in input order after the two beams.</summary>
    protected abstract (string name, string nick, string param, Kind kind, string help)[] Options { get; }

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("cutAgainst", "A", FirstHelp, GH_ParamAccess.list);
        p.AddTextParameter("beamToCut", "B", SecondHelp, GH_ParamAccess.list);
        foreach (var o in Options)
        {
            var h = o.help + " One value, or one per pair.";
            if (o.kind == Kind.Int01) p.AddIntegerParameter(o.name, o.nick, h, GH_ParamAccess.list);
            else if (o.kind == Kind.Bool) p.AddBooleanParameter(o.name, o.nick, h, GH_ParamAccess.list);
            else p.AddNumberParameter(o.name, o.nick, h, GH_ParamAccess.list);
            p[p.ParamCount - 1].Optional = true;
        }
        p.AddTextParameter("parameters", "P", "Optional other joint parameters as 'Name value' lines (names from Joint.Deconstruct). Applied to every pair; must not repeat a named input.", GH_ParamAccess.list);
        p[p.ParamCount - 1].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("joint", "J", "AS joint handles (connection box); use Joint.Deconstruct to read parameters", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per joint", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var a = new List<string>(); var b = new List<string>();
        if (!da.GetDataList(0, a) || !da.GetDataList(1, b)) return;
        var opts = Options; var vals = new List<string>[opts.Length];
        string Num(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        var k = Units.ToMm;
        for (int i = 0; i < opts.Length; i++)
        {
            var o = opts[i]; vals[i] = new List<string>();
            if (o.kind == Kind.Int01)
            {
                var l = new List<int>(); da.GetDataList(2 + i, l);
                if (l.Any(v => v != 0 && v != 1)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{o.name} must be 0 or 1."); return; }
                vals[i].AddRange(l.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
            else if (o.kind == Kind.Bool) { var l = new List<bool>(); da.GetDataList(2 + i, l); vals[i].AddRange(l.Select(v => v ? "1" : "0")); }
            else
            {
                var l = new List<double>(); da.GetDataList(2 + i, l);
                if (o.kind == Kind.Length && l.Any(v => !(v >= 0) || double.IsInfinity(v))) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{o.name} must be >= 0."); return; }
                if (o.kind == Kind.PositiveLength && l.Any(v => !(v > 0) || double.IsInfinity(v))) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{o.name} must be > 0."); return; }
                vals[i].AddRange(l.Select(v => Num(v * k)));
            }
        }
        var pl = new List<string>(); da.GetDataList(2 + opts.Length, pl);
        var extra = JointText.Parse(pl, out var err);
        if (extra == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err); return; }
        if (extra.Keys.FirstOrDefault(x => opts.Any(o => o.param == x)) is string dup) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{dup} has its own input; remove it from parameters."); return; }
        int n = Math.Max(a.Count, b.Count);
        bool auto = a.Count != 1 && a.Count != n || b.Count != 1 && b.Count != n;
        // the same beam on both sides of a pair (e.g. one frame list connected to both inputs) -> automatic pairing
        if (!auto && IsMitre && a.Count > 1 && a.Count == b.Count && a.Zip(b).Any(t => string.Equals(t.First?.Trim(), t.Second?.Trim(), StringComparison.OrdinalIgnoreCase)))
        { auto = true; AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "the same beams are in both inputs, so every meeting end was paired automatically."); }
        if (!auto && AutoPairs && n > 1)
        {
            // equal counts: keep the one-to-one order only when every ordered pair meets; otherwise pair automatically
            // (canvas 2026-11-22: 3 columns x 3 beams where the 3rd beam meets the 2nd column, not the 3rd)
            if (AsClient.Instance.CheckReady() == null)
            {
                try
                {
                    // equal counts, or one value used for every pair
                    var pa = Enumerable.Range(0, n).Select(i => GA.Pick(a, i)?.Trim()).ToArray();
                    var pb = Enumerable.Range(0, n).Select(i => GA.Pick(b, i)?.Trim()).ToArray();
                    var g = AsClient.Instance.Call<List<double?>>("joints.pairgaps", new { against = pa, cut = pb });
                    if (g.Any(x => x == null || x > 600))
                    {
                        auto = true;
                        AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"pair{(g.Count(x => x == null || x > 600) > 1 ? "s" : "")} {string.Join(", ", g.Select((x, i) => (x, i)).Where(t => t.x == null || t.x > 600).Select(t => $"{pa[t.i]}/{pb[t.i]}"))} in list order do not meet, so every beamToCut end was paired with the cutAgainst beam it meets.");
                    }
                }
                catch (AsException) { }
            }
        }
        if (auto)
        {
            // 2026-11-22: different counts -> each END of each beamToCut is paired with the cutAgainst beam it meets there (both ends cut when both meet one)
            if (!AutoPairs) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"cutAgainst ({a.Count}) and beamToCut ({b.Count}) must have the same count, or one of them 1 value."); return; }
            if (opts.Select((o, i) => vals[i].Count).Any(c => c > 1)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "with automatic pairing (cutAgainst and beamToCut counts differ) each option takes one value for all pairs."); return; }
            var nr = AsClient.Instance.CheckReady();
            if (nr != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, nr); return; }
            List<PairResult> prs;
            try { prs = AsClient.Instance.Call<List<PairResult>>("joints.nearestpairs", new { against = a.Select(x => x?.Trim()).ToArray(), cut = b.Select(x => x?.Trim()).ToArray(), mitre = IsMitre }); }
            catch (AsException ex) { AddRuntimeMessage(LevelFor(ex), ex.Message); return; }
            // a beam is only "not cut" when it is in no pair at all (Mitre: a frame beam whose corners were all taken by the
            // pairs of its neighbours is fine)
            var paired = new HashSet<string>(prs.Where(x => x.Against != null).SelectMany(x => new[] { x.Cut, x.Against }), StringComparer.OrdinalIgnoreCase);
            var miss = prs.Where(x => x.Against == null && !paired.Contains(x.Cut)).ToList();
            if (miss.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, IsMitre ? $"{string.Join(", ", miss.Select(x => x.Cut))}: no corner with a cutAgainst beam (ends more than 600 mm apart, or already paired); not cut." : $"no cutAgainst beam meets {string.Join(", ", miss.Select(x => x.Cut))} (nearest system line more than {600} mm away); not cut.");
            var pairs = prs.Where(x => x.Against != null).ToList();
            a = pairs.Select(x => x.Against).ToList(); b = pairs.Select(x => x.Cut).ToList(); n = pairs.Count;
            if (n == 0) { da.SetDataList(0, new string[0]); return; }
        }
        if (!GA.Counts(this, n, opts.Select((o, i) => (o.name, vals[i].Count, true)).ToArray())) return;
        var items = Enumerable.Range(0, n).Select(i =>
        {
            var prms = new Dictionary<string, string>(extra, StringComparer.Ordinal);
            for (int j = 0; j < opts.Length; j++) if (vals[j].Count > 0) prms[opts[j].param] = GA.Pick(vals[j], i);
            return new JointItem { Index = i, Rule = _rule, Inputs = new[] { GA.Pick(a, i)?.Trim(), GA.Pick(b, i)?.Trim() }, Parameters = prms };
        }).ToArray();
        _pairs = Enumerable.Range(0, n).Select(i => (a.Count == 1 ? a[0] : a[i], b.Count == 1 ? b[0] : b[i])).ToList();
        Send(da, "joints.sync", new JointSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class BeamCutAtObjectComponent : BeamFitterComponentBase
{
    public BeamCutAtObjectComponent() : base("BeamCut.AtObject", "CutObj",
        "Advance Steel 'Cut at object' (joint FitterJoint): cut beamToCut back where it meets cutAgainst (cutAgainst is not changed). Straight or bent beams.", "FitterJoint") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c088");
    protected override bool AutoPairs => true;
    protected override string FirstHelp => "AS handles of the beams to cut against (not changed; straight or bent). One value, one per pair, or any number. Automatic pairing (when the counts differ, or when equal counts in list order do not all meet): each end of each beamToCut is cut against the cutAgainst beam it meets at that end (nearest system line, within 600 mm of the end); a beam between two of them is cut at both ends. Equal counts whose pairs all meet keep the one-to-one order.";
    protected override string SecondHelp => "AS handles of the beams to cut (the end near cutAgainst is cut; straight or bent). One value, one per pair, or any number (see cutAgainst).";
    protected override (string, string, string, Kind, string)[] Options => new[]
    {
        ("cutType", "CT", "CutType", Kind.Int01, "0 = cut at the near face of the other beam (default); 1 = through to its far face. (Advance Steel CutType; 2-4 behaved like 1 in tests and are refused.)"),
        ("gap", "Gap", "GapBetMems", Kind.Length, "Gap between the members (Rhino units, >= 0; Advance Steel GapBetMems)."),
        ("straightCut", "SC", "StraightCut", Kind.Bool, "True = cut square to the beam's own axis instead of along the other beam's face (visible when the beams meet at an angle; Advance Steel StraightCut)."),
        ("switchSide", "SS", "SwitchSide", Kind.Bool, "Advance Steel SwitchSide. Written and read back; no change in the cut was measured in the tested geometries."),
        ("createWeld", "W", "CreateWeld", Kind.Bool, "True = Advance Steel also creates a weld point between the beams (CreateWeld)."),
        ("weldThickness", "WT", "WeldThickness", Kind.PositiveLength, "Weld thickness (Rhino units, > 0; Advance Steel WeldThickness, default 6 mm)."),
    };
}

/// <summary>Mitre: the AS dialog has only gap, bisecting line and create weld (user, 2026-11-20).</summary>
public class BeamMitreComponent : BeamFitterComponentBase
{
    public BeamMitreComponent() : base("BeamCut.Mitre", "Mitre",
        "Advance Steel 'Mitre' (joint FitterJoint2): cut two beams that meet at the bisecting plane. Straight or bent beams.", "FitterJoint2") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c089");
    protected override bool AutoPairs => true;
    protected override bool IsMitre => true;
    protected override string FirstHelp => "AS handles of the first beams (Advance Steel: 'beam to cut against'). One value, one per pair, or any number. Automatic pairing (counts differ, or equal counts in list order do not all meet): every corner where an end of a beamToCut meets an end of a cutAgainst beam (within 600 mm) gets one mitre; the same two beams are paired once, so a whole frame can go into both inputs.";
    protected override string SecondHelp => "AS handles of the second beams ('beam to cut'). One value, one per pair, or any number (see cutAgainst).";
    protected override (string, string, string, Kind, string)[] Options => new[]
    {
        ("gap", "Gap", "GapBetMems", Kind.Length, "Gap between the two beams (Rhino units, >= 0; Advance Steel GapBetMems)."),
        ("bisectingLine", "BL", "BisectingLine", Kind.Bool, "Advance Steel BisectingLine. Measured: same-section 90 deg corners do not change; with different sections or a 3D corner the mitre plane moves (e.g. UB254 + UB305: the UB254 end goes from 3082.5 to 3073.0)."),
        ("createWeld", "W", "CreateWeld", Kind.Bool, "True = Advance Steel also creates a weld point between the beams (CreateWeld)."),
        ("weldThickness", "WT", "WeldThickness", Kind.PositiveLength, "Weld thickness (Rhino units, > 0; Advance Steel WeldThickness, default 6 mm)."),
    };
}

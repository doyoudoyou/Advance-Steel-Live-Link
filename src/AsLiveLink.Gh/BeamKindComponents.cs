using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

static class Units
{
    public static double ToMm => RhinoMath.UnitScale(RhinoDoc.ActiveDoc?.ModelUnitSystem ?? UnitSystem.Millimeters, UnitSystem.Millimeters);
    public static double[] Mm(Point3d p, double k) => new[] { p.X * k, p.Y * k, p.Z * k };
}

/// <summary>Common solve flow for the object kinds: build request, check AS is ready, sync, report.</summary>
public abstract partial class SyncComponent : LiveLinkComponent
{
    protected SyncComponent(string name, string nick, string desc, string sub) : base(name, nick, desc, sub) { }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("handle", "H", "AS object handles", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per object", GH_ParamAccess.list);
    }

    /// <summary>How an item index is named in error messages (default "item N").</summary>
    protected virtual string ItemLabel(int index) => $"item {index + 1}";
    /// <summary>Rewrites a server failure message for the user (default unchanged).</summary>
    protected virtual string FailureText(string error) => error;

    protected SyncResult Send(IGH_DataAccess da, string method, object request, bool setOutputs = true)
    {
        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return null; }
        if (AsClient.Instance.VersionMismatch is string vm) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, vm);
        try
        {
            var res = AsClient.Instance.Call<SyncResult>(method, request);
            var failed = res.Items.Where(x => x.Status == "failed").ToList();
            var rolled = res.Items.Count(x => x.Status == "rolledback");
            if (failed.Count > 0 || rolled > 0)
            {
                // one line per real failure, named by the subclass; the rolled-back
                // items only get a count, since they did nothing wrong themselves
                var lines = failed.Select(f => $"{ItemLabel(f.Index)}: {FailureText(f.Error)}").ToList();
                if (rolled > 0) lines.Add(failed.Count > 0
                    ? $"Because of this, nothing was changed in Advance Steel (the other {rolled} item{(rolled > 1 ? "s were" : " was")} rolled back too)."
                    : $"{rolled} item{(rolled > 1 ? "s were" : " was")} rolled back; nothing was changed in Advance Steel.");
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, string.Join("\n", lines));
            }
            if (setOutputs) { da.SetDataList(0, res.Items.Select(x => x.Handle)); da.SetDataList(1, res.Items.Select(x => x.Status)); }
            Message = $"{res.Items.Count(x => x.Status == "created")}+ {res.Items.Count(x => x.Status == "updated")}~ {res.Deleted}-";
            return res;
        }
        catch (AsException ex) { AddRuntimeMessage(LevelFor(ex), ex.Message); return null; }
    }

    protected bool Section(List<string> sec, int n, out string err)
    {
        err = null;
        if (sec.Count != 1 && sec.Count != n) err = "section must have 1 value or one per beam.";
        return err == null;
    }
}

public class BentBeamComponent : SyncComponent
{
    public BentBeamComponent() : base("BentBeam.ByStartPointEndPoint", "BBeam", "Create Advance Steel bent (arc) beams through start, a point on the arc, and end.", "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c003");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("startPoint", "S", "Arc start points", GH_ParamAccess.list);
        p.AddPointParameter("pointOnArc", "M", "A point on the arc between start and end", GH_ParamAccess.list);
        p.AddPointParameter("endPoint", "E", "Arc end points", GH_ParamAccess.list);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("refAxis", "Ref", "Optional reference axis: upperLeft, upperSys, upperRight, midLeft, sysSys (default), midRight, lowerLeft, lowerSys, lowerRight, contourCenter. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees (Advance Steel beam dialog 'Angle'; Beam.RefAxis angle output). Default 0. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", LayerHelp, GH_ParamAccess.list);
        p[4].Optional = true; p[5].Optional = true; p[6].Optional = true; p[7].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var s = new List<Point3d>(); var m = new List<Point3d>(); var e = new List<Point3d>(); var sec = new List<string>();
        if (!da.GetDataList(0, s) || !da.GetDataList(1, m) || !da.GetDataList(2, e) || !da.GetDataList(3, sec)) return;
        if (s.Count != m.Count || s.Count != e.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"startPoint ({s.Count}), pointOnArc ({m.Count}) and endPoint ({e.Count}) counts differ."); return; }
        if (!Section(sec, s.Count, out var err)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err); return; }
        var rf = new List<string>(); da.GetDataList(4, rf);
        var pr = new List<string>(); da.GetDataList(5, pr);
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (rf.Count > 1 && rf.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"refAxis must have 1 value or one per beam ({s.Count})."); return; }
        var an = new List<double>(); if (Params.Input.Count > 6) da.GetDataList(6, an);
        if (an.Count > 1 && an.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"angle must have 1 value or one per beam ({s.Count})."); return; }
        if (!LayerInput(da, s.Count, out var lay)) return;
        var k = Units.ToMm;
        var items = s.Select((_, i) => new BentBeamItem { Index = i, Start = Units.Mm(s[i], k), OnArc = Units.Mm(m[i], k), End = Units.Mm(e[i], k), Section = sec.Count == 1 ? sec[0] : sec[i], RefAxis = rf.Count == 0 ? null : (rf.Count == 1 ? rf[0] : rf[i])?.Trim(), Properties = PropsFor(props, lay, i), Angle = an.Count == 0 ? 0 : (an.Count == 1 ? an[0] : an[i]) }).ToArray();
        Send(da, "bentbeams.sync", new BentBeamSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class PolyBeamComponent : SyncComponent
{
    public PolyBeamComponent() : base("PolyBeam.ByPolyCurve", "PBeam", "Create Advance Steel poly beams from open polylines.", "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c004");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddCurveParameter("polyCurve", "C", "Open polylines (straight segments only), one per beam", GH_ParamAccess.list);
        p.AddTextParameter("section", "Sec", "Full section string Type#@§@#Size. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("refAxis", "Ref", "Optional reference axis: upperLeft, upperSys, upperRight, midLeft, sysSys (default), midRight, lowerLeft, lowerSys, lowerRight, contourCenter. One value, or one per beam.", GH_ParamAccess.list);
        p.AddVectorParameter("zAxis", "Z", "Optional section orientation vector (default 0,0,1). One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees (Advance Steel beam dialog 'Angle'; Beam.RefAxis angle output). Default 0. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", LayerHelp, GH_ParamAccess.list);
        p.AddBooleanParameter("mirror", "Mir", "Optional: mirror the cross section (Advance Steel beam dialog 'Mirrored'; Beam.RefAxis mirror output). Default false. One value, or one per beam.", GH_ParamAccess.list);
        p[2].Optional = true; p[3].Optional = true; p[4].Optional = true; p[5].Optional = true; p[6].Optional = true; p[7].Optional = true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var curves = new List<Curve>(); var sec = new List<string>();
        if (!da.GetDataList(0, curves) || !da.GetDataList(1, sec)) return;
        if (!Section(sec, curves.Count, out var err)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, err); return; }
        var rf = new List<string>(); var zv = new List<Vector3d>(); da.GetDataList(2, rf); da.GetDataList(3, zv);
        var pr = new List<string>(); da.GetDataList(4, pr);
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (rf.Count > 1 && rf.Count != curves.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"refAxis must have 1 value or one per beam ({curves.Count})."); return; }
        if (zv.Count > 1 && zv.Count != curves.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"zAxis must have 1 value or one per beam ({curves.Count})."); return; }
        var an = new List<double>(); if (Params.Input.Count > 5) da.GetDataList(5, an);
        if (an.Count > 1 && an.Count != curves.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"angle must have 1 value or one per beam ({curves.Count})."); return; }
        if (!LayerInput(da, curves.Count, out var lay)) return;
        var mr = new List<bool>(); int mi = Params.Input.FindIndex(x => x.Name == "mirror"); if (mi >= 0) da.GetDataList(mi, mr);
        if (mr.Count > 1 && mr.Count != curves.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"mirror must have 1 value or one per beam ({curves.Count})."); return; }
        var k = Units.ToMm;
        var items = new PolyBeamItem[curves.Count];
        for (int i = 0; i < curves.Count; i++)
        {
            if (curves[i] == null || !curves[i].TryGetPolyline(out var pl)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve #{i} is not a polyline (convert arcs/splines first)."); return; }
            if (pl.IsClosed) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"polyCurve #{i} is closed; a poly beam needs an open polyline."); return; }
            items[i] = new PolyBeamItem { Index = i, Points = pl.Select(p => Units.Mm(p, k)).ToArray(), Section = sec.Count == 1 ? sec[0] : sec[i],
                Properties = PropsFor(props, lay, i), Angle = an.Count == 0 ? 0 : (an.Count == 1 ? an[0] : an[i]),
                Mirror = mr.Count != 0 && (mr.Count == 1 ? mr[0] : mr[i]),
                RefAxis = rf.Count == 0 ? null : (rf.Count == 1 ? rf[0] : rf[i])?.Trim(),
                ZAxis = zv.Count == 0 ? null : (zv.Count == 1 ? new[] { zv[0].X, zv[0].Y, zv[0].Z } : new[] { zv[i].X, zv[i].Y, zv[i].Z }) };
        }
        Send(da, "polybeams.sync", new PolyBeamSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

public class TaperedBeamComponent : SyncComponent
{
    public TaperedBeamComponent() : base("TaperedBeam.ByStartPointEndPointHeights", "TBeam", "Create Advance Steel tapered (welded) beams whose height changes from start to end.", "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c005");
    // Hidden from the ribbon: it creates a beam without a body (no CreateComponents) and segment heights were not
    // verified against the inputs (measured). Kept so old files still load.
    public override GH_Exposure Exposure => GH_Exposure.hidden;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("startPoint", "S", "Beam start points", GH_ParamAccess.list);
        p.AddPointParameter("endPoint", "E", "Beam end points", GH_ParamAccess.list);
        p.AddNumberParameter("startHeight", "H1", "Section height at start (Rhino units). One value, or one per beam.", GH_ParamAccess.list);
        p.AddNumberParameter("endHeight", "H2", "Section height at end (Rhino units). One value, or one per beam.", GH_ParamAccess.list);
        p.AddNumberParameter("webThickness", "Tw", "Web thickness (Rhino units). One value, or one per beam.", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var s = new List<Point3d>(); var e = new List<Point3d>(); var h1 = new List<double>(); var h2 = new List<double>(); var tw = new List<double>();
        if (!da.GetDataList(0, s) || !da.GetDataList(1, e) || !da.GetDataList(2, h1) || !da.GetDataList(3, h2) || !da.GetDataList(4, tw)) return;
        if (s.Count != e.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"startPoint ({s.Count}) and endPoint ({e.Count}) counts differ."); return; }
        foreach (var (name, l) in new[] { ("startHeight", h1), ("endHeight", h2), ("webThickness", tw) })
            if (l.Count != 1 && l.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"{name} must have 1 value or one per beam."); return; }
        var k = Units.ToMm;
        double Pick(List<double> l, int i) => (l.Count == 1 ? l[0] : l[i]) * k;
        var items = s.Select((_, i) => new TaperedBeamItem { Index = i, Start = Units.Mm(s[i], k), End = Units.Mm(e[i], k), StartHeight = Pick(h1, i), EndHeight = Pick(h2, i), WebThickness = Pick(tw, i) }).ToArray();
        Send(da, "taperedbeams.sync", new TaperedBeamSyncRequest { ComponentId = ComponentId, Items = items });
    }
}

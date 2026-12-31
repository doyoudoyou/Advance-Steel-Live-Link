using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>StraightBeam.ByStartPointEndPoint - creates/updates native Advance Steel straight beams owned by this component.</summary>
public class StraightBeamByPointsComponent : LiveLinkComponent
{
    public StraightBeamByPointsComponent()
        : base("StraightBeam.ByStartPointEndPoint", "SBeam", "Create Advance Steel straight beams (live). Section format: Type#@§@#Size.", "Beams") { }

    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c001");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPointParameter("startPoint", "S", "Beam start points", GH_ParamAccess.list);
        p.AddPointParameter("endPoint", "E", "Beam end points", GH_ParamAccess.list);
        p.AddTextParameter("section", "Sec", "Full section string, e.g. Universal Beam BS EN10210-2 1990#@§@#UB254X146X31. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("refAxis", "Ref", "Optional reference axis: upperLeft, upperSys, upperRight, midLeft, sysSys (default), midRight, lowerLeft, lowerSys, lowerRight, contourCenter. One value, or one per beam.", GH_ParamAccess.list);
        p.AddVectorParameter("zAxis", "Z", "Optional section orientation vector (default 0,0,1). Must not be parallel to the beam. One value, or one per beam.", GH_ParamAccess.list);
        p.AddBooleanParameter("mirror", "Mir", "Optional: mirror the cross section (crossSectionMirror in Dynamo-AS). Default false. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("properties", "Prop", PropsHelp, GH_ParamAccess.list);
        p.AddNumberParameter("angle", "Ang", "Optional section rotation about the beam axis in degrees (Advance Steel beam dialog 'Angle'). Default 0. One value, or one per beam.", GH_ParamAccess.list);
        p.AddTextParameter("layer", "Lay", LayerHelp, GH_ParamAccess.list);
        p[3].Optional = true; p[4].Optional = true; p[5].Optional = true; p[6].Optional = true; p[7].Optional = true; p[8].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("handle", "H", "AS object handles", GH_ParamAccess.list);
        p.AddTextParameter("status", "St", "created / updated / unchanged per beam", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty; // never show a stale result after an error
        var s = new List<Point3d>(); var e = new List<Point3d>(); var sec = new List<string>();
        if (!da.GetDataList(0, s) || !da.GetDataList(1, e) || !da.GetDataList(2, sec)) return;
        if (s.Count != e.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"startPoint ({s.Count}) and endPoint ({e.Count}) counts differ."); return; }
        if (sec.Count != 1 && sec.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "section must have 1 value or one per beam."); return; }
        var rf = new List<string>(); var zv = new List<Vector3d>(); var mr = new List<bool>(); da.GetDataList(3, rf); da.GetDataList(4, zv); da.GetDataList(5, mr);
        var pr = new List<string>(); da.GetDataList(6, pr);
        if (!TryParseProps(pr, out var props, out var perr)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, perr); return; }
        if (mr.Count > 1 && mr.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"mirror must have 1 value or one per beam ({s.Count})."); return; }
        if (rf.Count > 1 && rf.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"refAxis must have 1 value or one per beam ({s.Count})."); return; }
        if (zv.Count > 1 && zv.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"zAxis must have 1 value or one per beam ({s.Count})."); return; }
        var an = new List<double>(); if (Params.Input.Count > 7) da.GetDataList(7, an);
        if (an.Count > 1 && an.Count != s.Count) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"angle must have 1 value or one per beam ({s.Count})."); return; }
        if (!LayerInput(da, s.Count, out var lay)) return;

        double k = RhinoMath.UnitScale(RhinoDoc.ActiveDoc?.ModelUnitSystem ?? UnitSystem.Millimeters, UnitSystem.Millimeters);
        var items = new BeamItem[s.Count];
        for (int i = 0; i < s.Count; i++)
            items[i] = new BeamItem
            {
                Index = i,
                Start = new[] { s[i].X * k, s[i].Y * k, s[i].Z * k },
                End = new[] { e[i].X * k, e[i].Y * k, e[i].Z * k },
                Section = sec.Count == 1 ? sec[0] : sec[i],
                RefAxis = rf.Count == 0 ? null : (rf.Count == 1 ? rf[0] : rf[i])?.Trim(),
                Mirror = mr.Count != 0 && (mr.Count == 1 ? mr[0] : mr[i]),
                Angle = an.Count == 0 ? 0 : (an.Count == 1 ? an[0] : an[i]),
                Properties = PropsFor(props, lay, i),
                ZAxis = zv.Count == 0 ? null : (zv.Count == 1 ? new[] { zv[0].X, zv[0].Y, zv[0].Z } : new[] { zv[i].X, zv[i].Y, zv[i].Z })
            };

        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return; }
        if (AsClient.Instance.VersionMismatch is string vm) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, vm);

        try
        {
            var res = AsClient.Instance.Call<SyncResult>("beams.sync", new BeamSyncRequest { ComponentId = ComponentId, Items = items });
            var failed = res.Items.Where(x => x.Status == "failed" || x.Status == "rolledback").ToList();
            if (failed.Count > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Error, string.Join("; ", failed.Select(f => $"#{f.Index}: {f.Status} {f.Error}")));
            da.SetDataList(0, res.Items.Select(x => x.Handle));
            da.SetDataList(1, res.Items.Select(x => x.Status));
            Message = $"{res.Items.Count(x => x.Status == "created")}+ {res.Items.Count(x => x.Status == "updated")}~ {res.Deleted}-";
        }
        catch (AsException ex)
        {
            AddRuntimeMessage(LevelFor(ex), ex.Message);
        }
    }
}

/// <summary>Double-click re-runs the component (and re-creates AS objects that were deleted in AS), like the Tekla link.</summary>
public class LiveLinkAttributes : Grasshopper.Kernel.Attributes.GH_ComponentAttributes
{
    public LiveLinkAttributes(IGH_Component owner) : base(owner) { }

    public override Grasshopper.GUI.Canvas.GH_ObjectResponse RespondToMouseDoubleClick(Grasshopper.GUI.Canvas.GH_Canvas sender, Grasshopper.GUI.GH_CanvasMouseEvent e)
    {
        Owner.ExpireSolution(true);
        return Grasshopper.GUI.Canvas.GH_ObjectResponse.Handled;
    }
}

public class LiveLinkInfo : GH_AssemblyInfo
{
    public override string Name => "AS Live Link";
    public override string Description => "Grasshopper live link for Autodesk Advance Steel 2027 (version " + PluginVersion + ")";
    public override Guid Id => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c000");
    public override string AuthorName => "doyoudoyou";
    public override string AssemblyVersion => PluginVersion;
    /// <summary>Informational version from Directory.Build.props (e.g. 0.1.0-test.3).</summary>
    public static readonly string PluginVersion = (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(LiveLinkInfo).Assembly)?.InformationalVersion ?? "?").Split('+')[0];
}

using System.Text.Json;
using GH_IO.Serialization;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>
/// Reads the current UCS of the active Advance Steel document ONCE (when placed, or right-click > Capture UCS from AS) and
/// keeps that plane: later UCS changes in AS do not change the output. The plane is saved with the canvas.</summary>
public class AsUcsComponent : QueryComponentBase
{
    public AsUcsComponent() : base("AS.UCS", "ASUCS",
        "Working plane from the current Advance Steel UCS, captured once: when the component is placed, or right-click > Capture UCS from AS. " +
        "Later UCS changes in AS do not affect it (capture again to update). Saved with the canvas.", "Selection") { }
    public override Guid ComponentGuid => new("2f8c4e91-6d3a-4b7e-9c15-a0e7d4b6f382");

    // captured UCS in WCS mm (origin, x axis, y axis); null = not captured yet
    double[] origin, xAxis, yAxis; string ucsName = "", capturedAt = "";
    string captureError;
    public bool Captured => origin != null;

    protected override void RegisterInputParams(GH_InputParamManager p) { }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddPlaneParameter("plane", "P", "The captured UCS as a plane (document units)", GH_ParamAccess.item);
        p.AddTextParameter("name", "N", "UCS name in AS at capture time (empty = unnamed / World)", GH_ParamAccess.item);
        // normal output (UCS Z axis)
        p.AddVectorParameter("normal", "Nml", "Normal of the captured UCS (its Z axis, unit vector)", GH_ParamAccess.item);
    }

    /// <summary>Reads the current UCS from AS and stores it. Returns false (message set) when AS is not reachable.</summary>
    public bool Capture()
    {
        captureError = null;
        try
        {
            var nr = AsClient.Instance.CheckReady();
            if (nr != null) { captureError = nr; return false; }
            var r = Call("cad.ucs", new { });
            double[] A(string n) => r.GetProperty(n).EnumerateArray().Select(x => x.GetDouble()).ToArray();
            RecordUndoEvent("Capture UCS from AS");
            origin = A("origin"); xAxis = A("xAxis"); yAxis = A("yAxis");
            ucsName = r.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
            capturedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            return true;
        }
        catch (AsException ex) { captureError = ex.Message; return false; }
    }

    protected override void AppendAdditionalComponentMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalComponentMenuItems(menu);
        Menu_AppendItem(menu, "Capture UCS from AS", (s, e) => { Capture(); ExpireSolution(true); });
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        // first solve of a new component: capture once (a loaded canvas keeps what it saved)
        if (!Captured && captureError == null) Capture();
        if (!Captured)
        {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, (captureError ?? "No UCS captured.") + " Right-click > Capture UCS from AS when Advance Steel is running.");
            captureError = null; Message = "not captured"; return;
        }
        if (captureError != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Capture failed, the previous UCS is kept: " + captureError); captureError = null; }
        double k = 1.0 / Units.ToMm;
        var pl = new Plane(new Point3d(origin[0] * k, origin[1] * k, origin[2] * k), new Vector3d(xAxis[0], xAxis[1], xAxis[2]), new Vector3d(yAxis[0], yAxis[1], yAxis[2]));
        da.SetData(0, pl); da.SetData(1, ucsName); da.SetData(2, pl.ZAxis);
        Message = string.IsNullOrEmpty(ucsName) ? capturedAt : $"{ucsName} {capturedAt}";
    }

    static string J(double[] v) => string.Join(",", v.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
    static double[] D(string s) => s.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    public override bool Write(GH_IWriter writer)
    {
        if (Captured) { writer.SetString("asll_ucs", $"{J(origin)};{J(xAxis)};{J(yAxis)}"); writer.SetString("asll_ucs_name", ucsName); writer.SetString("asll_ucs_at", capturedAt); }
        return base.Write(writer);
    }

    public override bool Read(GH_IReader reader)
    {
        if (reader.ItemExists("asll_ucs"))
        {
            var parts = reader.GetString("asll_ucs").Split(';');
            origin = D(parts[0]); xAxis = D(parts[1]); yAxis = D(parts[2]);
            ucsName = reader.ItemExists("asll_ucs_name") ? reader.GetString("asll_ucs_name") : "";
            capturedAt = reader.ItemExists("asll_ucs_at") ? reader.GetString("asll_ucs_at") : "";
        }
        return base.Read(reader);
    }
}

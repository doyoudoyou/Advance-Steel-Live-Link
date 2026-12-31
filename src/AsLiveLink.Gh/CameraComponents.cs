using System.Text.Json;
using AsLiveLink.Contracts;
using Grasshopper.Kernel;
using Rhino.Geometry;

namespace AsLiveLink.Gh;

/// <summary>Drawing Link D1 shared camera inputs. Dynamo has Camera.ByCS + SetXYExtents + SetZClipping as separate nodes acting
/// on an existing camera; here they are optional inputs of the creating components (the camera is rebuilt on change anyway).</summary>
public abstract class CameraComponentBase : SyncComponent
{
    protected CameraComponentBase(string name, string nick, string desc) : base(name, nick, desc, "Drawing") { }

    protected int AddCameraOptions(GH_InputParamManager p)
    {
        int f = p.AddTextParameter("drawingStyle", "DS", "Drawing style used by camera processes: a description from DrawingStyle.List (e.g. 'Elevation - All,  Assembly lab.') or the two numbers 'location style' (e.g. '3 37'). Empty = no style: Advance Steel then skips this camera (D1.0 probe).", GH_ParamAccess.item);
        p.AddNumberParameter("scale", "Sc", "Scale denominator, 50 = 1:50. Empty = Advance Steel default. Written as the ratio 1/scale, the same value the AS camera dialog override stores. NOTE: with the GBR camera processes the drawing scale comes from the style / process (dialog override also gave 1:10), so this may have no effect.", GH_ParamAccess.item);
        p.AddTextParameter("cameraType", "Ty", "Camera type, the filter used by camera processes (e.g. Overview). Empty = Advance Steel default (Overview).", GH_ParamAccess.item);
        p.AddTextParameter("description", "De", "Camera description; drawings show it through the %Note token.", GH_ParamAccess.item);
        p.AddNumberParameter("clipUpper", "CU", "Z clipping in front of the camera plane (Rhino units). Empty / 0 = not clipped. (Dynamo: Camera.SetZClipping)", GH_ParamAccess.item);
        p.AddNumberParameter("clipLower", "CL", "Z clipping behind the camera plane (Rhino units). Empty / 0 = not clipped.", GH_ParamAccess.item);
        for (int i = f; i < f + 6; i++) p[i].Optional = true;
        return f;
    }

    protected bool ReadOptions(IGH_DataAccess da, int f, CameraItem it)
    {
        string ds = null, ty = null, de = null; double sc = 0, cu = 0, cl = 0;
        da.GetData(f, ref ds); da.GetData(f + 1, ref sc); da.GetData(f + 2, ref ty); da.GetData(f + 3, ref de); da.GetData(f + 4, ref cu); da.GetData(f + 5, ref cl);
        var k = Units.ToMm;
        it.DrawingStyle = string.IsNullOrWhiteSpace(ds) ? null : ds; it.Scale = sc; it.Type = string.IsNullOrWhiteSpace(ty) ? null : ty; it.Description = de;
        it.ClipUpper = cu * k; it.ClipLower = cl * k;
        if (it.DrawingStyle == null) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "No drawingStyle: Advance Steel camera processes will not create a drawing from this camera.");
        return true;
    }

    protected void SendCameras(IGH_DataAccess da, CameraItem[] items) =>
        Send(da, "cameras.sync", new CameraSyncRequest { ComponentId = ComponentId, Items = items });

    protected static double[] V(Vector3d v) => new[] { v.X, v.Y, v.Z };
}

/// <summary>Dynamo: Camera.ByCS. The camera looks along -Z of the plane (AS: view direction against Z of the camera CS),
/// drawing X / Y = plane X / Y. Optional fixed size = Dynamo Camera.SetXYExtents (both &gt; 0 = fixed, else automatic).</summary>
public class CameraByCSComponent : CameraComponentBase
{
    public CameraByCSComponent() : base("Camera.ByCS", "Cam", "Advance Steel cameras (live) from planes. The camera looks against the plane Z axis; the drawing X / Y follow the plane X / Y.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c075");
    int opt;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddPlaneParameter("coordinateSystem", "CS", "Camera planes, one camera per plane", GH_ParamAccess.list);
        p.AddNumberParameter("xCameraSize", "X", "Fixed camera size along plane X (Rhino units). Empty / 0 with Y = automatic extents. (Dynamo: Camera.SetXYExtents)", GH_ParamAccess.item);
        p.AddNumberParameter("yCameraSize", "Y", "Fixed camera size along plane Y (Rhino units).", GH_ParamAccess.item);
        p[1].Optional = true; p[2].Optional = true;
        opt = AddCameraOptions(p);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var pl = new List<Plane>(); double sx = 0, sy = 0;
        if (!da.GetDataList(0, pl)) return;
        da.GetData(1, ref sx); da.GetData(2, ref sy);
        var k = Units.ToMm;
        var items = new CameraItem[pl.Count];
        for (int i = 0; i < pl.Count; i++)
        {
            if (!pl[i].IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"coordinateSystem #{i} is not a valid plane."); return; }
            items[i] = new CameraItem { Index = i, Origin = Units.Mm(pl[i].Origin, k), XAxis = V(pl[i].XAxis), YAxis = V(pl[i].YAxis), SizeX = sx * k, SizeY = sy * k };
            ReadOptions(da, opt, items[i]);
        }
        SendCameras(da, items);
    }
}

/// <summary>Own name (Tekla Drawing Link: model view by box). One camera per box: plane at the box face the camera looks at,
/// fixed size = the box face, clipping = the box depth. view: Top / Bottom / Front / Back / Left / Right (world directions).</summary>
public class CameraByBoundingBoxComponent : CameraComponentBase
{
    public CameraByBoundingBoxComponent() : base("Camera.ByBoundingBox", "CamBox", "Advance Steel cameras (live) that show exactly the content of world-aligned boxes, looking from one side (Top, Bottom, Front, Back, Left, Right). Size and clipping come from the box.") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c076");
    int opt;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddBoxParameter("box", "B", "Boxes (their world-aligned bounding box is used), one camera per box", GH_ParamAccess.list);
        p.AddTextParameter("view", "V", "Top (plan, default), Bottom, Front (looking +Y), Back, Left (looking +X), Right", GH_ParamAccess.item, "Top");
        opt = AddCameraOptions(p);
    }

    /// <summary>Camera plane for a box seen from a side: origin = centre of the face nearest the viewer, X / Y = drawing axes,
    /// Z = towards the viewer. Returns the face size and the depth.</summary>
    public static bool Frame(BoundingBox b, string view, out Point3d o, out Vector3d x, out Vector3d y, out double sx, out double sy, out double depth)
    {
        var c = b.Center; var d = b.Diagonal; o = c; x = Vector3d.XAxis; y = Vector3d.YAxis; sx = d.X; sy = d.Y; depth = d.Z;
        switch ((view ?? "Top").Trim().ToLowerInvariant())
        {
            case "top": o = new Point3d(c.X, c.Y, b.Max.Z); break;
            case "bottom": o = new Point3d(c.X, c.Y, b.Min.Z); x = -Vector3d.XAxis; break;
            case "front": o = new Point3d(c.X, b.Min.Y, c.Z); x = Vector3d.XAxis; y = Vector3d.ZAxis; sx = d.X; sy = d.Z; depth = d.Y; break;
            case "back": o = new Point3d(c.X, b.Max.Y, c.Z); x = -Vector3d.XAxis; y = Vector3d.ZAxis; sx = d.X; sy = d.Z; depth = d.Y; break;
            case "left": o = new Point3d(b.Min.X, c.Y, c.Z); x = -Vector3d.YAxis; y = Vector3d.ZAxis; sx = d.Y; sy = d.Z; depth = d.X; break;
            case "right": o = new Point3d(b.Max.X, c.Y, c.Z); x = Vector3d.YAxis; y = Vector3d.ZAxis; sx = d.Y; sy = d.Z; depth = d.X; break;
            default: return false;
        }
        return true;
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = string.Empty;
        var boxes = new List<Box>(); string view = "Top";
        if (!da.GetDataList(0, boxes)) return;
        da.GetData(1, ref view);
        var k = Units.ToMm;
        var items = new CameraItem[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
        {
            var bb = boxes[i].BoundingBox;
            if (!bb.IsValid) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"box #{i} is not valid."); return; }
            if (!Frame(bb, view, out var o, out var x, out var y, out var sx, out var sy, out var depth)) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"view '{view}' must be Top, Bottom, Front, Back, Left or Right."); return; }
            if (sx <= 0 || sy <= 0 || depth <= 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"box #{i} is flat in the {view} view."); return; }
            items[i] = new CameraItem { Index = i, Origin = Units.Mm(o, k), XAxis = V(x), YAxis = V(y), SizeX = sx * k, SizeY = sy * k };
            ReadOptions(da, opt, items[i]);
            // the box decides the clipping unless given: nothing in front of the face, the box depth behind it
            if (items[i].ClipUpper == 0 && items[i].ClipLower == 0) { items[i].ClipUpper = 1; items[i].ClipLower = depth * k; }
        }
        SendCameras(da, items);
    }
}

/// <summary>Read back cameras (Dynamo: Camera.GetCameraExtents + Camera.GetCameraClipping, plus type / style / scale).</summary>
public class CameraPropertiesComponent : QueryComponentBase
{
    public CameraPropertiesComponent() : base("Camera.GetCameraProperties", "CamGet", "Read Advance Steel cameras: extents (Dynamo: Camera.GetCameraExtents), clipping (Dynamo: Camera.GetCameraClipping), type, drawing style, scale. Read only.", "Drawing") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c077");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", "Camera handles. Empty = every camera in the model.", GH_ParamAccess.list);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("handle", "H", "Camera handles", GH_ParamAccess.list);
        p.AddPlaneParameter("coordinateSystem", "CS", "Camera planes (Rhino units)", GH_ParamAccess.list);
        p.AddNumberParameter("X_Length", "X", "Fixed size along X (Rhino units); 0 when automatic", GH_ParamAccess.list);
        p.AddNumberParameter("Y_Length", "Y", "Fixed size along Y (Rhino units); 0 when automatic", GH_ParamAccess.list);
        p.AddNumberParameter("Nearside_Clipping", "CU", "Clipping in front (Rhino units); 0 when not clipped", GH_ParamAccess.list);
        p.AddNumberParameter("Farside_Clipping", "CL", "Clipping behind (Rhino units); 0 when not clipped", GH_ParamAccess.list);
        p.AddTextParameter("cameraType", "Ty", "Camera type", GH_ParamAccess.list);
        p.AddTextParameter("drawingStyle", "DS", "Drawing style 'location style' numbers and name; empty = none (not detailed by processes)", GH_ParamAccess.list);
        p.AddNumberParameter("scale", "Sc", "Scale denominator (-1 = AS default)", GH_ParamAccess.list);
        p.AddBooleanParameter("linked", "L", "Owned by a Live Link component", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>(); da.GetDataList(0, hs);
        if (!Ready()) return;
        try
        {
            var arr = Call("cameras.list", new { handles = hs }).EnumerateArray().ToList();
            double k = 1 / Units.ToMm;
            double D(JsonElement e, string n) => e.GetProperty(n).GetDouble();
            Vector3d Vv(JsonElement e, string n) { var a = e.GetProperty(n); return new Vector3d(a[0].GetDouble(), a[1].GetDouble(), a[2].GetDouble()); }
            bool fixedExt(JsonElement e) => e.GetProperty("extents").GetString() == "kFixed";
            string clip(JsonElement e) => e.GetProperty("clipping").GetString();
            da.SetDataList(0, arr.Select(e => e.GetProperty("handle").GetString()));
            da.SetDataList(1, arr.Select(e => { var o = Vv(e, "origin"); return new Plane(new Point3d(o.X * k, o.Y * k, o.Z * k), Vv(e, "xAxis"), Vv(e, "yAxis")); }));
            da.SetDataList(2, arr.Select(e => fixedExt(e) ? D(e, "sizeX") * k : 0));
            da.SetDataList(3, arr.Select(e => fixedExt(e) ? D(e, "sizeY") * k : 0));
            da.SetDataList(4, arr.Select(e => clip(e) is "kUpper" or "kBoth" ? D(e, "clipUpper") * k : 0));
            da.SetDataList(5, arr.Select(e => clip(e) is "kLower" or "kBoth" ? D(e, "clipLower") * k : 0));
            da.SetDataList(6, arr.Select(e => e.GetProperty("type").GetString()));
            da.SetDataList(7, arr.Select(e => e.GetProperty("detailed").GetBoolean()
                ? $"{e.GetProperty("styleLocation").GetInt32()} {e.GetProperty("style").GetInt32()}" + (e.GetProperty("styleName").ValueKind == JsonValueKind.String ? " " + e.GetProperty("styleName").GetString() : "") : ""));
            da.SetDataList(8, arr.Select(e => D(e, "scale")));
            da.SetDataList(9, arr.Select(e => e.GetProperty("linkedTo").ValueKind == JsonValueKind.String));
            var none = arr.Count(e => !e.GetProperty("detailed").GetBoolean());
            if (none > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{none} camera(s) without drawing style: camera processes skip them.");
            Message = $"{arr.Count} camera(s)";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Own name. The drawing styles of the Advance Steel Drawing Styles palette (AstDetailsData.xml), for drawingStyle inputs.</summary>
public class DrawingStyleListComponent : QueryComponentBase
{
    public DrawingStyleListComponent() : base("DrawingStyle.List", "DSList", "Drawing styles from the Advance Steel Drawing Styles palette (Standard group). Feed a description or the 'location style' numbers into a camera's drawingStyle. Read only.", "Drawing") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c078");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("filter", "F", "Optional text; only styles whose category or description contains it (case-insensitive)", GH_ParamAccess.item);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("description", "De", "Style descriptions", GH_ParamAccess.list);
        p.AddTextParameter("numbers", "N", "'location style' numbers (unambiguous drawingStyle value)", GH_ParamAccess.list);
        p.AddTextParameter("category", "C", "Palette category", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        string f = null; da.GetData(0, ref f);
        if (!Ready()) return;
        try
        {
            var r = Call("drawingstyles.list", new { });
            if (r.GetProperty("file").ValueKind != JsonValueKind.String) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "AstDetailsData.xml not found: give drawingStyle as the two numbers 'location style'."); return; }
            var l = r.GetProperty("styles").EnumerateArray()
                .Where(s => string.IsNullOrWhiteSpace(f) || (s.GetProperty("category").GetString() + " " + s.GetProperty("description").GetString()).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            da.SetDataList(0, l.Select(s => s.GetProperty("description").GetString()));
            da.SetDataList(1, l.Select(s => $"{s.GetProperty("location").GetInt32()} {s.GetProperty("style").GetInt32()}"));
            da.SetDataList(2, l.Select(s => s.GetProperty("category").GetString()));
            Message = $"{l.Count} style(s)";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Drawing Link D2 (own name). Read-only check before running a drawing process: lists parts without numbers or
/// Model Role, cameras without a drawing style, and the drawings already in the Details folder.</summary>
public class DrawingPreflightComponent : QueryComponentBase
{
    public DrawingPreflightComponent() : base("Drawing.Preflight", "DwgCheck", "Before running an Advance Steel drawing process: which parts are not numbered or have no Model Role, which cameras have no drawing style (processes skip them silently), and which drawings already exist. Read only.", "Drawing") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c079");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("steelObject", "H", "Handles to check (parts and cameras). Empty = the whole model.", GH_ParamAccess.list);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddBooleanParameter("ready", "OK", "True when no issue was found", GH_ParamAccess.item);
        p.AddTextParameter("issues", "I", "What would make a process skip objects", GH_ParamAccess.list);
        p.AddTextParameter("notNumbered", "NN", "Parts without a single part or main part number", GH_ParamAccess.list);
        p.AddTextParameter("noRole", "NR", "Parts without a Model Role", GH_ParamAccess.list);
        p.AddTextParameter("cameraNoStyle", "NS", "Cameras without a drawing style", GH_ParamAccess.list);
        p.AddTextParameter("drawings", "D", "Drawing files already in the Details folder", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        var hs = new List<string>(); da.GetDataList(0, hs);
        if (!Ready()) return;
        try
        {
            var r = Call("drawing.preflight", new { handles = hs.Count > 0 ? hs : null });
            var issues = r.GetProperty("issues").EnumerateArray().Select(x => x.GetString()).ToList();
            var parts = r.GetProperty("parts").EnumerateArray().ToList();
            da.SetData(0, issues.Count == 0);
            da.SetDataList(1, issues);
            da.SetDataList(2, parts.Where(x => !x.GetProperty("singlePartNumbered").GetBoolean() || !x.GetProperty("mainPartNumbered").GetBoolean()).Select(x => x.GetProperty("handle").GetString()));
            da.SetDataList(3, parts.Where(x => !x.GetProperty("hasRole").GetBoolean()).Select(x => x.GetProperty("handle").GetString()));
            da.SetDataList(4, r.GetProperty("cameras").EnumerateArray().Where(x => !x.GetProperty("styled").GetBoolean()).Select(x => x.GetProperty("handle").GetString()));
            da.SetDataList(5, r.GetProperty("drawings").EnumerateArray().Select(x => x.GetString()));
            foreach (var i in issues) AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, i);
            Message = issues.Count == 0 ? "ready" : $"{issues.Count} issue(s)";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Drawing Link D3 (own name). Processes of the AS Drawing Processes palette (Standard group, incl. user-added ones).</summary>
public class DrawingProcessListComponent : QueryComponentBase
{
    public DrawingProcessListComponent() : base("Drawing.ProcessList", "DPList", "Drawing processes from the Advance Steel Drawing Processes palette (astprocessesdata_User.xml when present, else AstProcessesData.xml). Feed a description or its number into Drawing.RunProcess. Read only.", "Drawing") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c080");

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("filter", "F", "Optional text; only processes whose category or description contains it", GH_ParamAccess.item);
        p[0].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("description", "De", "Process descriptions", GH_ParamAccess.list);
        p.AddIntegerParameter("number", "N", "Process numbers (unambiguous Drawing.RunProcess value)", GH_ParamAccess.list);
        p.AddTextParameter("category", "C", "Palette category", GH_ParamAccess.list);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        string f = null; da.GetData(0, ref f);
        if (!Ready()) return;
        try
        {
            var r = Call("drawingprocesses.list", new { });
            if (r.GetProperty("file").ValueKind != JsonValueKind.String) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Drawing Processes palette file not found: give the process number."); return; }
            var l = r.GetProperty("processes").EnumerateArray()
                .Where(s => string.IsNullOrWhiteSpace(f) || (s.GetProperty("category").GetString() + " " + s.GetProperty("description").GetString()).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            da.SetDataList(0, l.Select(s => s.GetProperty("description").GetString()));
            da.SetDataList(1, l.Select(s => s.GetProperty("key").GetInt32()));
            da.SetDataList(2, l.Select(s => s.GetProperty("category").GetString()));
            Message = $"{l.Count} process(es)";
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, ex.Message); }
    }
}

/// <summary>Drawing Link D3 (own name). One-click drawings: save -> number -> AS drawing process -> new DWG list.
/// Runs only when `run` goes from false to true (a button / toggle), never on an ordinary re-solve, because every run
/// creates new drawings (AS does not update the old ones). Deleting the component never deletes drawings.</summary>
public class DrawingRunProcessComponent : QueryComponentBase
{
    public DrawingRunProcessComponent() : base("Drawing.RunProcess", "DwgRun", "Run an Advance Steel drawing process on objects / cameras: saves the model, numbers it, runs the process and lists the new drawing files. Runs only when 'run' changes from false to true; every run makes NEW drawings. Drawings are never deleted by this component.", "Drawing") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c081");

    bool lastRun; string[] lastDrawings = Array.Empty<string>(); string lastMessage = ""; string lastRecord; string lastKey;

    protected override void RegisterInputParams(GH_InputParamManager p)
    {
        p.AddTextParameter("process", "P", "Process description (Drawing.ProcessList) or its number", GH_ParamAccess.item);
        p.AddTextParameter("steelObject", "H", "Handles of parts or cameras to detail (a 'Selected' process uses them; an 'All' process ignores them)", GH_ParamAccess.list);
        p.AddBooleanParameter("number", "Num", "Number the model first (needed: un-numbered parts are skipped silently). Default true.", GH_ParamAccess.item, true);
        p.AddBooleanParameter("mainParts", "MP", "Also number main parts (needed for assembly drawings). Default true.", GH_ParamAccess.item, true);
        p.AddBooleanParameter("run", "R", "Connect a Button or Toggle. The process runs once each time this goes from false to true.", GH_ParamAccess.item, false);
        p[1].Optional = true;
    }

    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("drawings", "D", "New drawing files made by the last run (full paths)", GH_ParamAccess.list);
        p.AddTextParameter("log", "L", "What the last run did", GH_ParamAccess.list);
        p.AddTextParameter("runRecord", "Rec", "JSON hand-off file for a downstream drawing-package tool (model\\ASLL_runs\\...): new drawings with path / bytes / sha256 in its planner's record format, plus a manifest sources fragment", GH_ParamAccess.item);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        string proc = null; var hs = new List<string>(); bool num = true, mp = true, run = false;
        if (!da.GetData(0, ref proc)) return;
        da.GetDataList(1, hs); da.GetData(2, ref num); da.GetData(3, ref mp); da.GetData(4, ref run);
        bool rising = run && !lastRun; lastRun = run;
        string key = (proc ?? "").Trim() + "|" + string.Join(",", hs) + "|" + num + "|" + mp;
        if (rising) lastKey = key;
        else if (run && lastKey != null && key != lastKey)
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Inputs changed but 'run' is still true, so nothing ran. Set 'run' to false, then true (or use a Button) to run again.");
        if (rising)
        {
            if (!Ready()) return;
            try
            {
                var r = AsClient.Instance.CallJson("drawing.run", JsonSerializer.Serialize(new { process = proc, handles = hs, number = num, mainParts = mp, save = true }), 600000);
                var j = JsonDocument.Parse(r).RootElement;
                lastDrawings = j.GetProperty("drawings").EnumerateArray().Select(x => x.GetString()).ToArray();
                lastRecord = j.TryGetProperty("runRecord", out var rr) && rr.ValueKind == JsonValueKind.String ? rr.GetString() : null;
                var steps = j.GetProperty("steps").EnumerateArray().Select(x => x.GetString()).ToList();
                steps.Add($"{lastDrawings.Length} new drawing(s) in {j.GetProperty("detailsFolder").GetString()}");
                lastMessage = string.Join("\n", steps);
                if (lastDrawings.Length == 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "The process made no drawing. Check Drawing.Preflight (numbers, Model Role, camera style) and that the process fits the objects.");
            }
            catch (AsException ex) { lastDrawings = Array.Empty<string>(); lastRecord = null; lastMessage = ex.Message; AddRuntimeMessage(LevelFor(ex), ex.Message); }
        }
        da.SetDataList(0, lastDrawings);
        da.SetDataList(1, lastMessage.Split('\n'));
        da.SetData(2, lastRecord);
        Message = rising ? $"{lastDrawings.Length} new" : "waiting for run";
    }

    static GH_RuntimeMessageLevel LevelFor(AsException ex) => GH_RuntimeMessageLevel.Error;
}

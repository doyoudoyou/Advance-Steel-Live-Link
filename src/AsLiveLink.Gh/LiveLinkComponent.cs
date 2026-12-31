using AsLiveLink.Contracts;
using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

/// <summary>Shared behaviour of every component that owns native AS objects: stable ComponentId, Bake, double-click re-run,
/// and deletion of its objects only on a real user deletion (never on document close).</summary>
public abstract class LiveLinkComponent : GH_Component
{
    protected LiveLinkComponent(string name, string nick, string desc, string subCategory)
        : base(name, nick, desc, "AS Live Link", subCategory) { ObjectChanged += OnEnabledChanged; ObjectChanged += OnPreviewChanged; }

    // ---- 2026-11-27 (user: disabling a component's preview hides its objects in AS too). The Preview toggle (menu,
    // canvas toolbar) is offered on every Live Link component, even those with text outputs only. Off = the component's
    // linked objects are hidden in AS (the same objects shown in orange) and stay hidden after later solves; On = shown.
    public override bool IsPreviewCapable => true;
    bool? sentVisible;
    /// <summary>Visibility last sent to AS (tests): null = never sent.</summary>
    public bool? SentVisible => sentVisible;

    void OnPreviewChanged(IGH_DocumentObject sender, GH_ObjectChangedEventArgs e)
    {
        if (e.Type != GH_ObjectEventType.Preview) return;
        SendVisibility(!Hidden, force: true);
    }

    /// <summary>Preview menus / Ctrl+Q set Hidden without always raising ObjectChanged(Preview), so a UI timer compares
    /// every Live Link component's Hidden with what AS was told (0.4 s).</summary>
    static System.Windows.Forms.Timer previewTimer;
    static void StartPreviewWatch()
    {
        if (previewTimer != null) return;
        try
        {
            previewTimer = new System.Windows.Forms.Timer { Interval = 400 };
            previewTimer.Tick += (_, _) => CheckPreviews();
            previewTimer.Start();
        }
        catch (Exception ex) { GhLog.Write("Preview watch not started: " + ex.Message); }
    }

    /// <summary>Send the visibility of every component whose Preview changed (all open documents). Returns how many.</summary>
    public static int CheckPreviews()
    {
        int n = 0;
        try
        {
            var docs = Grasshopper.Instances.DocumentServer?.ToList() ?? new List<GH_Document>();
            foreach (var doc in docs)
                foreach (var c in doc.Objects.OfType<LiveLinkComponent>())
                {
                    bool want = !c.Hidden;
                    if (c.Locked || want == (c.sentVisible ?? true)) continue;
                    c.SendVisibility(want, force: true); n++;
                }
        }
        catch (Exception ex) { GhLog.Write("Preview watch: " + ex.Message); }
        return n;
    }

    /// <summary>Tell AS to show / hide this component's objects. Without force, only a change (or hidden) is sent.</summary>
    public void SendVisibility(bool visible, bool force = false)
    {
        if (!force && visible && sentVisible != false) return;       // normal case: visible, nothing to do
        try
        {
            if (AsClient.Instance.CheckReady() != null) return;
            foreach (var id in AllIds().ToList())
                AsClient.Instance.CallJson("component.visibility", System.Text.Json.JsonSerializer.Serialize(new { componentId = id, visible }));
            sentVisible = visible;
            GhLog.Write($"Preview {Name} {BaseId[..8]} -> visible {visible}");
        }
        catch (Exception ex) { GhLog.Write($"Preview {Name} {BaseId[..8]} visibility failed: {ex.Message}"); }
    }

    /// <summary>Set while Bake locks the component: its objects are already released, nothing to remove.</summary>
    bool lockingAfterBake;
    /// <summary>True when the last Disable removed this component's AS objects (shown in the log / for tests).</summary>
    public int RemovedOnDisable { get; private set; } = -1;

    /// <summary>2026-11-22 (user: disabling Curve.ToAS left its AS objects): Disable now acts like deleting the component
    /// (objects removed, original values restored); Enable solves again and rebuilds them. Bake's own lock is skipped, and
    /// so is a definition being opened (the component is not in a live document yet).</summary>
    void OnEnabledChanged(IGH_DocumentObject sender, GH_ObjectChangedEventArgs e)
    {
        if (e.Type != GH_ObjectEventType.Enabled || lockingAfterBake || !Locked) return;
        var doc = OnPingDocument();
        if (doc == null || !IsUserDeletion(doc.Context)) return;
        try
        {
            if (AsClient.Instance.CheckReady() != null) return;
            var r = DeleteAll();
            RemovedOnDisable = r.Deleted;
            Message = $"disabled: {r.Deleted} removed";
            GhLog.Write($"Disable {Name} {BaseId[..8]} -> component.delete {r.Deleted}");
        }
        catch (AsException ex) { GhLog.Write($"Disable {Name} {BaseId[..8]} delete failed: {ex.Message}"); }
    }

    /// <summary>Lock without removing (Bake, BakeToAS).</summary>
    public void LockAfterBaking() { lockingAfterBake = true; try { Locked = true; } finally { lockingAfterBake = false; } }

    /// <summary>Id of the component itself (InstanceGuid). Lifecycle calls (delete / bake / visibility) use every
    /// iteration id of it (AllIds).</summary>
    protected string BaseId => InstanceGuid.ToString("N");

    // ---- 2026-11-27 (user chose "every component supports trees"): Grasshopper runs SolveInstance once per branch
    // combination, and every run synced the whole component under one id, so each branch deleted the previous branch's
    // objects. Now each iteration syncs under its own id: iteration 0 keeps the plain id (old canvases still own their
    // objects), iteration k > 0 uses "<id>_k". Ids of iterations that disappear are deleted after the solution.
    bool inSolve;
    int maxIter;                // highest iteration count seen (saved in the file, so a reopened canvas can still clean up)
    /// <summary>Iteration count of the last solution (tests).</summary>
    public int LastIterations { get; private set; }

    /// <summary>Sync id of the iteration being solved (outside a solution: the base id).</summary>
    protected string ComponentId { get { SessionIds.Register(BaseId, session); return inSolve && RunCount > 1 ? $"{BaseId}_{RunCount - 1}" : BaseId; } }

    // 2026-12-11 (user: objects made in an earlier session - Rhino closed, model edited and saved in AS - were deleted when
    // the component was disabled after reopening; user chose: earlier-session objects are only unlinked, never deleted).
    // A new token per component instance: reopening the canvas (or Rhino) makes new instances, so a new session.
    readonly string session = Guid.NewGuid().ToString("N");

    /// <summary>Every id this component may own objects under.</summary>
    protected IEnumerable<string> AllIds()
    {
        yield return BaseId;
        for (int k = 1; k < Math.Max(maxIter, LastIterations); k++) yield return $"{BaseId}_{k}";
    }

    /// <summary>"<guid>_k" -> "<guid>" (BakeToAS / Find linked map AS owners back to components).</summary>
    public static string OwnerOf(string syncId) { var i = syncId?.IndexOf('_') ?? -1; return i > 0 ? syncId[..i] : syncId; }

    SyncResult DeleteAll()
    {
        SessionIds.Register(BaseId, session);
        var total = new SyncResult { ComponentId = BaseId, Items = Array.Empty<ItemResult>() };
        foreach (var id in AllIds().ToList())
            total.Deleted += AsClient.Instance.Call<SyncResult>("component.delete", new ComponentRequest { ComponentId = id }).Deleted;
        return total;
    }

    public override bool Write(GH_IO.Serialization.GH_IWriter writer)
    {
        writer.SetInt32("asll_iterations", Math.Max(maxIter, LastIterations));
        return base.Write(writer);
    }

    /// <summary>Original code-drawn icon per component class (IconPainter, 2026-10-14).</summary>
    protected override System.Drawing.Bitmap Icon => IconPainter.For(GetType().Name);

    public override void CreateAttributes() => m_attributes = new LiveLinkAttributes(this);

    // ---- 2026-11-25 (user: every component with Bake to AS gets an output colour and a bake boolean for one-click bake;
    // a native Colour Swatch / any GH colour plugs into bakeColor). Two optional inputs appended after the component's own
    // inputs, so every existing input keeps its index; older files load through ParamCompat (missing trailing params added).
    public const string BakeColorName = "bakeColor", BakeName = "bake";
    int bakeColorIdx = -1, bakeIdx = -1;
    bool? lastBake;
    /// <summary>[r, g, b] from the bakeColor input at the last solve; null = not connected (baked objects go ByLayer).</summary>
    public int[] BakeRgb { get; private set; }
    /// <summary>Number of bakes started by the bake input (tests).</summary>
    public int BakesByInput { get; private set; }

    protected override void PostConstructor()
    {
        base.PostConstructor();
        StartPreviewWatch();
        if (Params.Input.Any(x => x.Name == BakeName)) return;
        var pc = new Grasshopper.Kernel.Parameters.Param_Colour
        {
            Name = BakeColorName, NickName = "BkC", Access = GH_ParamAccess.item, Optional = true,
            Description = "Colour of the objects after Bake to AS (native Colour Swatch or any colour). Not connected = ByLayer. While linked they stay orange (colour 30).",
        };
        var pb = new Grasshopper.Kernel.Parameters.Param_Boolean
        {
            Name = BakeName, NickName = "Bk", Access = GH_ParamAccess.item, Optional = true,
            Description = "Bake to AS on the change from false to true (a Button or Toggle; one Button can drive many components for a one-click bake). Same as right-click > Bake to AS.",
        };
        Params.RegisterInputParam(pc); Params.RegisterInputParam(pb);
        StartPreviewWatch();
    }

    int IndexOf(string name, ref int cache)
    {
        if (cache >= 0 && cache < Params.Input.Count && Params.Input[cache].Name == name) return cache;
        cache = Params.Input.FindIndex(x => x.Name == name);
        return cache;
    }

    protected override void AfterSolveInstance()
    {
        base.AfterSolveInstance();
        inSolve = false;
        int runs = RunCount;
        LastIterations = runs;
        // branches that went away: their objects go (ids "<id>_k" for k >= runs)
        if (runs > 0 && !Locked && Math.Max(maxIter, runs) > runs && AsClient.Instance.CheckReady() == null)
        {
            int gone = 0;
            for (int k = Math.Max(1, runs); k < maxIter; k++)
                try { gone += AsClient.Instance.Call<SyncResult>("component.delete", new ComponentRequest { ComponentId = $"{BaseId}_{k}" }).Deleted; }
                catch (AsException ex) { GhLog.Write($"Prune {Name} {BaseId[..8]}_{k} failed: {ex.Message}"); }
            if (gone > 0) GhLog.Write($"Prune {Name} {BaseId[..8]}: {maxIter} -> {runs} branches, {gone} removed");
        }
        if (runs > 0 && !Locked) maxIter = runs;
        // preview off: keep AS hidden (also after AS restarted / the file was opened with preview off)
        if (!Locked) SendVisibility(!Hidden);
        int ci = IndexOf(BakeColorName, ref bakeColorIdx), bi = IndexOf(BakeName, ref bakeIdx);
        BakeRgb = null;
        if (ci >= 0 && Params.Input[ci].VolatileData.AllData(true).FirstOrDefault() is Grasshopper.Kernel.Types.GH_Colour gc)
            BakeRgb = new int[] { gc.Value.R, gc.Value.G, gc.Value.B };
        bool now = bi >= 0 && Params.Input[bi].VolatileData.AllData(true).FirstOrDefault() is Grasshopper.Kernel.Types.GH_Boolean gb && gb.Value;
        bool rising = lastBake.HasValue && now && !lastBake.Value;   // first solve (file opened with the toggle on) never bakes
        lastBake = now;
        if (!rising || Locked) return;
        var doc = OnPingDocument();
        if (doc == null) return;
        doc.ScheduleSolution(1, _ => BakeByInput());
    }

    /// <summary>The bake input rose: same as the menu Bake (lock features, re-solve hosts). Runs outside a solution.</summary>
    public int BakeByInput()
    {
        try
        {
            BakesByInput++;
            int n = BakeToAs();
            if (n < 0) return n;
            GhLog.Write($"Bake input {Name} {BaseId[..8]} -> baked {n} colour {(BakeRgb == null ? "ByLayer" : string.Join(",", BakeRgb))}");
            if (LockAfterBake) { ClearRuntimeMessages(); LockAfterBaking(); Message = $"baked {n}, locked"; }
            ExpireSolution(false);
            return n;
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); return -1; }
    }

    /// <summary>Cut the link: AS objects stay as plain native objects; later input changes create a new copy (Tekla "Bake").
    /// The objects take the bakeColor input (rgbOverride from BakeToAS wins), else ByLayer.</summary>
    public int BakeToAs(int[] rgbOverride = null)
    {
        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return -1; }
        int n = 0;
        foreach (var id in AllIds().ToList())
            n += AsClient.Instance.Call<SyncResult>("component.bake", new ComponentRequest { ComponentId = id, Rgb = rgbOverride ?? BakeRgb }).Deleted;
        Message = $"baked {n}";
        return n; // server reuses "Deleted" as the baked count
    }

    /// <summary>True for feature components (cope, plane cut, holes): after Bake their next solve would hit the baked feature
    /// (no material left / overlapping hole) and show an error, so the component is locked instead. Host components (beams,
    /// plates, bolts) keep the Tekla behaviour: after Bake the next solve creates a new linked copy (Phase 1.4).</summary>
    protected virtual bool LockAfterBake => false;
    /// <summary>For BakeToAS: whether this component locks after Bake from its own menu.</summary>
    public bool LockAfterBakeIsSet => LockAfterBake;

    /// <summary>Menu action: Bake, then either lock (feature components) or re-solve (host components). Returns the baked count.</summary>
    public int BakeFromMenu()
    {
        int n = BakeToAs();
        if (n < 0) return n;
        if (LockAfterBake)
        {
            ClearRuntimeMessages();
            LockAfterBaking();
            Message = $"baked {n}, locked";
            ExpireSolution(true);
        }
        else ExpireSolution(true);
        return n;
    }

    /// <summary>AS handles this component wants highlighted: its first output by default (the handle list).</summary>
    protected virtual IEnumerable<string> SelectionHandles() =>
        Params.Output.Count == 0 ? Array.Empty<string>()
        : Params.Output[0].VolatileData.AllData(true).Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x));

    /// <summary>For the canvas-selection highlight (CanvasHighlight).</summary>
    public IEnumerable<string> HighlightHandles() => SelectionHandles();

    /// <summary>Select this component's objects in Advance Steel. Returns the number AS reports as selected, or -1 when not done.</summary>
    public int SelectInAs()
    {
        var notReady = AsClient.Instance.CheckReady();
        if (notReady != null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, notReady); return -1; }
        var hs = SelectionHandles().Distinct().ToArray();
        if (hs.Length == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Nothing to select: no handles yet."); return 0; }
        var json = AsClient.Instance.CallJson("select.handles", System.Text.Json.JsonSerializer.Serialize(new { handles = hs }));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var r = doc.RootElement;
        int n = r.GetProperty("selectedCount").GetInt32();
        int missing = r.GetProperty("missing").GetArrayLength() + r.GetProperty("noRepr").GetArrayLength();
        Message = missing == 0 ? $"selected {n}" : $"selected {n}, {missing} not selectable";
        if (missing > 0) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{missing} of {hs.Length} object(s) could not be selected (not in the model or no display entity).");
        return n;
    }

    protected override void AppendAdditionalComponentMenuItems(System.Windows.Forms.ToolStripDropDown menu)
    {
        base.AppendAdditionalComponentMenuItems(menu);
        Menu_AppendItem(menu, "Select in AS", (s, e) =>
        {
            try { SelectInAs(); OnDisplayExpired(false); }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); }
        });
        Menu_AppendItem(menu, "Bake to AS (cut link, keep objects)", (s, e) =>
        {
            try { BakeFromMenu(); }
            catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message); }
        });
    }

    // Only a real user deletion (document Context == None) removes AS objects. Closing/disposing/unloading
    // the GH document (Context == Close/Unloaded/...) must leave the model untouched. Measured in Rhino 8.24:
    // RemoveObject -> Context=None; Dispose / DocumentServer.RemoveDocument -> Context=Close.
    // PHASE-3.5: on a real canvas the open document's Context is Loaded (scripts saw None), so the old None-only test
    // skipped every user deletion. Delete on None or Loaded; skip Close / Unloaded (document closing / unloading).
    // Every decision is logged to %TEMP%sll_gh.log so the context can be checked after a canvas session.
    public static bool IsUserDeletion(GH_DocumentContext c) => c == GH_DocumentContext.None || c == GH_DocumentContext.Loaded;

    public override void RemovedFromDocument(GH_Document document)
    {
        var ctx = document?.Context ?? GH_DocumentContext.Unknown;
        string outcome;
        if (document != null && IsUserDeletion(ctx))
        {
            try
            {
                var nr = AsClient.Instance.CheckReady();
                if (nr == null) { var r = DeleteAll(); outcome = $"deleted {r.Deleted}"; }
                else outcome = "AS not ready: " + nr;
            }
            catch (Exception ex) { outcome = "error: " + ex.Message; /* objects stay and can be cleaned up later */ }
        }
        else outcome = "kept (document closing)";
        GhLog.Write($"RemovedFromDocument {Name} {(ComponentId?.Length > 8 ? BaseId[..8] : ComponentId)} context={ctx} -> {outcome}");
        base.RemovedFromDocument(document);
    }

    /// <summary>2026-11-21: when a required input is empty (curve disconnected / list emptied), Grasshopper skips SolveInstance,
    /// so nothing reached Advance Steel and the old objects stayed. After GH collects data, an empty required input now means
    /// "this component has nothing": its objects are deleted and its modifications restored (component.delete, the same as
    /// deleting the component). Done once per empty state; any real solve re-arms it.</summary>
    bool clearedForEmpty;
    protected override void BeforeSolveInstance() { clearedForEmpty = false; inSolve = true; base.BeforeSolveInstance(); }

    public override void ComputeData()
    {
        base.ComputeData();
        if (Locked || clearedForEmpty) return;
        var empty = Params.Input.FirstOrDefault(p => !p.Optional && p.VolatileDataCount == 0);
        if (empty == null) return;
        if (AsClient.Instance.CheckReady() != null) return;   // AS not connected: nothing to clean, try again on the next solve
        try
        {
            var r = DeleteAll();
            clearedForEmpty = true;
            Message = r.Deleted > 0 ? $"input empty: {r.Deleted} removed" : "input empty";
            GhLog.Write($"ComputeData {Name} {BaseId[..8]} required input '{empty.Name}' empty -> component.delete {r.Deleted}");
        }
        catch (AsException ex) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "input empty, but removing the old objects failed: " + ex.Message); }
    }

    /// <summary>Files saved before an optional input / output was appended (e.g. Phase 4.10b 'angle') have fewer param chunks;
    /// GH_Component.Read then reports "Input parameter chunk is missing. Archive is corrupt." and shows the IO dialog.
    /// Read only the params the file has; the new trailing ones keep their defaults.</summary>
    public override bool Read(GH_IO.Serialization.GH_IReader reader)
    {
        if (reader.ItemExists("asll_iterations")) maxIter = reader.GetInt32("asll_iterations");
        return ParamCompat.Read(this, reader, () => base.Read(reader));
    }

    protected void Fail(GH_RuntimeMessageLevel level, string msg) { Message = string.Empty; AddRuntimeMessage(level, msg); }

    /// <summary>Help of the 'layer' input of the create-beam components (2026-12-07).</summary>
    protected const string LayerHelp = "Optional AutoCAD layer (created when missing). One value, or one per beam. Not connected = the Advance Steel default layer.";

    /// <summary>Reads the input named 'layer' (when the component has it): 0, 1 or n values. False after an error message.</summary>
    /// <summary>Help of the 'layer' input of the create-plate components (2026-12-07).</summary>
    protected const string PlateLayerHelp = "Optional AutoCAD layer (created when missing). One value, or one per plate. Not connected = the Advance Steel default layer.";

    protected bool LayerInput(IGH_DataAccess da, int n, out System.Collections.Generic.List<string> layers, string what = "beam")
    {
        layers = new System.Collections.Generic.List<string>();
        int li = Params.Input.FindIndex(x => x.Name == "layer");
        if (li < 0) return true;
        da.GetDataList(li, layers);
        if (layers.Count > 1 && layers.Count != n) { Fail(GH_RuntimeMessageLevel.Error, $"layer must have 1 value or one per {what} ({n})."); return false; }
        return true;
    }

    /// <summary>props of item i with the layer input put in as 'Layer' (wins over a Layer=... entry); props unchanged when no layer.</summary>
    protected static System.Collections.Generic.Dictionary<string, string> PropsFor(System.Collections.Generic.Dictionary<string, string> props, System.Collections.Generic.List<string> layers, int i)
    {
        if (layers == null || layers.Count == 0) return props;
        var l = (layers.Count == 1 ? layers[0] : layers[i])?.Trim();
        if (string.IsNullOrEmpty(l)) return props;
        var d = props == null ? new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : new System.Collections.Generic.Dictionary<string, string>(props, StringComparer.OrdinalIgnoreCase);
        d["Layer"] = l;
        return d;
    }

    /// <summary>Parses "Name=Value" entries (split on the first '='). props stays null when the list is empty.</summary>
    protected static bool TryParseProps(System.Collections.Generic.List<string> entries, out System.Collections.Generic.Dictionary<string, string> props, out string error)
    {
        props = null; error = null;
        if (entries == null || entries.Count == 0) return true;
        props = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var eq = entry?.IndexOf('=') ?? -1;
            if (eq <= 0) { error = $"properties entry '{entry}' must look like Name=Value."; return false; }
            var key = entry.Substring(0, eq).Trim();
            if (props.ContainsKey(key)) { error = $"properties: '{key}' given twice."; return false; }
            props[key] = entry.Substring(eq + 1);
        }
        return true;
    }

    protected const string PropsHelp = "Optional property assignments as Name=Value text (Property.ByValues builds them): Material, Note, Coating, Denotation, Assembly, ItemNumber, Role, SinglePartPrefix, SinglePartNumber, MainPartPrefix, MainPartNumber, Layer (AutoCAD layer, created when missing). Applied to every object of the component. Advance Steel does not check the values.";

    protected static GH_RuntimeMessageLevel LevelFor(AsException ex) =>
        ex.Code == ErrorCodes.Rejected || ex.Code == ErrorCodes.InvalidParams ? GH_RuntimeMessageLevel.Error : GH_RuntimeMessageLevel.Warning;
}

/// <summary>Component base id -> session token of the live component instance; AsClient adds it to every request that
/// names a componentId, so the server stamps objects with the session that made them (2026-12-11).</summary>
public static class SessionIds
{
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
    public static void Register(string baseId, string session) => map[baseId] = session;
    public static string For(string componentId)
    {
        if (string.IsNullOrEmpty(componentId)) return null;
        var i = componentId.IndexOf('_');
        return map.TryGetValue(i > 0 ? componentId[..i] : componentId, out var s) ? s : null;
    }
}

public static class ParamCompat
{
    /// <summary>Input names stored in the file (param_input chunks), null when a chunk has no readable name.</summary>
    static List<string> FileInputNames(GH_IO.Serialization.GH_IReader reader)
    {
        var res = new List<string>();
        for (int i = 0; reader.ChunkExists("param_input", i); i++)
        {
            var ch = reader.FindChunk("param_input", i);
            if (ch == null || !ch.ItemExists("Name")) return null;
            res.Add(ch.GetString("Name"));
        }
        return res;
    }

    public static bool Read(GH_Component c, GH_IO.Serialization.GH_IReader reader, Func<bool> baseRead)
    {
        // 2026-11-27 (FoldedPlate.Twisted 'layer' added before the 1.4 bakeColor / bake inputs): inputs the file does not
        // have are taken out by NAME, wherever they sit, so each saved chunk (wires, values) lands on the input of the same
        // name; they go back to their place afterwards, empty. Falls back to the old trailing-count rule when names are missing.
        var names = FileInputNames(reader);
        if (names != null && names.Count > 0 && names.Count < c.Params.Input.Count
            && names.All(n => c.Params.Input.Any(p => p.Name == n)) && c.Params.Input.Select(p => p.Name).Distinct().Count() == c.Params.Input.Count)
        {
            var missing = c.Params.Input.Select((p, i) => (p, i)).Where(x => !names.Contains(x.p.Name)).ToList();
            foreach (var (p, _) in missing) c.Params.UnregisterInputParameter(p, false);
            bool ok2;
            try { ok2 = baseRead(); }
            finally
            {
                foreach (var (p, i) in missing.OrderBy(x => x.i)) c.Params.RegisterInputParam(p, Math.Min(i, c.Params.Input.Count));
                c.Params.OnParametersChanged();
                GhLog.Write($"Read {c.Name}: file lacked input(s) {string.Join(", ", missing.Select(x => x.p.Name))}, added empty by name");
            }
            return ok2;
        }
        var extraIn = new List<IGH_Param>(); var extraOut = new List<IGH_Param>();
        // only trim when the file has at least one param chunk (otherwise it is not a normal component archive)
        if (reader.ChunkExists("param_input", 0) || reader.ChunkExists("param_output", 0))
        {
            while (c.Params.Input.Count > 0 && !reader.ChunkExists("param_input", c.Params.Input.Count - 1))
            { var p = c.Params.Input[^1]; extraIn.Insert(0, p); c.Params.UnregisterInputParameter(p, false); }
            while (c.Params.Output.Count > 0 && !reader.ChunkExists("param_output", c.Params.Output.Count - 1))
            { var p = c.Params.Output[^1]; extraOut.Insert(0, p); c.Params.UnregisterOutputParameter(p, false); }
        }
        bool ok;
        try { ok = baseRead(); }
        finally
        {
            foreach (var p in extraIn) c.Params.RegisterInputParam(p);
            foreach (var p in extraOut) c.Params.RegisterOutputParam(p);
            if (extraIn.Count + extraOut.Count > 0) { c.Params.OnParametersChanged(); GhLog.Write($"Read {c.Name}: file had {extraIn.Count} input(s) / {extraOut.Count} output(s) fewer, added with defaults"); }
        }
        return ok;
    }
}

public static class GhLog
{
    static readonly string PathName = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_gh.log");
    public static void Write(string line)
    {
        try { System.IO.File.AppendAllText(PathName, DateTime.Now.ToString("HH:mm:ss ") + line + Environment.NewLine); } catch { }
    }
}

using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AutoCAD.ApplicationServices;

namespace AsLiveLink.Server;

/// <summary>Line-delimited JSON-RPC 2.0 over a current-user-only named pipe (ADR-001).
/// Methods that touch Advance Steel are marshalled to the AutoCAD main thread.</summary>
public sealed class PipeServer
{
    /// <summary>Informational version from Directory.Build.props.</summary>
    public static readonly string ServerVersion = (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(PipeServer).Assembly)?.InformationalVersion ?? "?").Split('+')[0];

    static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };
    static readonly JsonSerializerOptions Out = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    readonly string _name;
    readonly System.Threading.SynchronizationContext _ui;
    readonly int _mainThreadId;
    readonly CancellationTokenSource _cts = new();

    public PipeServer(string name, System.Threading.SynchronizationContext ui, int mainThreadId)
    { _name = name; _ui = ui; _mainThreadId = mainThreadId; }

    public void Start() => Task.Run(AcceptLoop);
    public void Stop() => _cts.Cancel();

    async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var ps = new PipeSecurity();
                ps.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
                var s = NamedPipeServerStreamAcl.Create(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, ps);
                await s.WaitForConnectionAsync(_cts.Token);
                _ = Task.Run(() => Handle(s));
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { SpikeLog.Write("PIPE accept error " + ex.Message); await Task.Delay(200); }
        }
    }

    async Task Handle(NamedPipeServerStream s)
    {
        using (s)
        using (var r = new StreamReader(s, new System.Text.UTF8Encoding(false)))
        using (var w = new StreamWriter(s, new System.Text.UTF8Encoding(false)) { AutoFlush = true })
        {
            string line;
            while ((line = await r.ReadLineAsync()) != null)
            {
                string reply;
                try { reply = await Dispatch(line); }
                catch (Exception ex) { reply = Err(null, ErrorCodes.Internal, ex.Message); }
                await w.WriteLineAsync(reply);
            }
        }
    }

    static string Err(JsonElement? id, int code, string msg) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id = id.HasValue ? (object)id.Value : null, error = new { code, message = msg } });

    static string Ok(JsonElement? id, object result) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id = id.HasValue ? (object)id.Value : null, result }, Out);

    async Task<string> Dispatch(string line)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(line); }
        catch (JsonException ex) { return Err(null, ErrorCodes.ParseError, "parse error: " + ex.Message); }

        using (doc)
        {
            var root = doc.RootElement;
            var id = root.TryGetProperty("id", out var idEl) ? idEl.Clone() : (JsonElement?)null;
            try
            {
                var method = root.GetProperty("method").GetString();
                // 2026-12-11: the session of the GH component instance that sent this (AsClient adds it); used to stamp
                // the objects it makes and to decide what disabling / deleting it may delete
                if (root.TryGetProperty("params", out var p0) && p0.ValueKind == JsonValueKind.Object && p0.TryGetProperty("session", out var se) && se.ValueKind == JsonValueKind.String
                    && (p0.TryGetProperty("componentId", out var ci0) || p0.TryGetProperty("ComponentId", out ci0)) && ci0.ValueKind == JsonValueKind.String)
                    SyncEngine.Sessions[ci0.GetString()] = se.GetString();
                T P<T>() => JsonSerializer.Deserialize<T>(root.GetProperty("params").GetRawText(), Opt);

                switch (method)
                {
                    case "ping":
                        return Ok(id, new { pong = true, thread = Environment.CurrentManagedThreadId, isMain = Environment.CurrentManagedThreadId == _mainThreadId });
                    case "status": // never touches the main thread
                        return Ok(id, new { version = ServerVersion, protocol = Contracts.Protocol.Version, pid = Environment.ProcessId, ready = Readiness.Ready, document = Readiness.Document, lastIdleUtc = Readiness.LastIdleUtc });
                    case "doc.save":
                        return Ok(id, await OnMain(() =>
                        {
                            Application.DocumentManager.MdiActiveDocument.SendStringToExecute("_.QSAVE ", true, false, false);
                            return new { queued = true };
                        }));
                    case "hello":
                        return Ok(id, await OnMain(() => new HelloResult
                        {
                            Version = ServerVersion,
                            Protocol = Contracts.Protocol.Version,
                            Pid = Environment.ProcessId,
                            Document = Application.DocumentManager.MdiActiveDocument?.Name,
                            DocumentRegistered = SyncEngine.DocumentRegistered()
                        }));
                    case "beams.sync":
                    {
                        var req = P<BeamSyncRequest>();
                        return Ok(id, await OnMain(() => SyncEngine.SyncBeams(req)));
                    }
                    case "bentbeams.sync": { var req = P<BentBeamSyncRequest>(); return Ok(id, await OnMain(() => BeamKinds.SyncBent(req))); }
                    case "polybeams.sync": { var req = P<PolyBeamSyncRequest>(); return Ok(id, await OnMain(() => BeamKinds.SyncPoly(req))); }
                    case "curvebeams.sync": { var req = P<CurveBeamSyncRequest>(); return Ok(id, await OnMain(() => BeamKinds.SyncCurve(req))); }
                    case "taperedbeams.sync": { var req = P<TaperedBeamSyncRequest>(); return Ok(id, await OnMain(() => BeamKinds.SyncTapered(req))); }
                    case "extract.beams": { var eh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => ExtractSync.Beams(eh))); }
                    case "extract.plates": { var eh2 = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => ExtractSync.Plates(eh2))); }
                    case "connmod.sync": { var req = P<ConnModSyncRequest>(); return Ok(id, await OnMain(() => ConnModSync.Sync(req))); }
                    case "connmod.read": { var ch = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => ConnModSync.ReadObjects(ch))); }
                    case "platemod.sync": { var req = P<PlateModSyncRequest>(); return Ok(id, await OnMain(() => PlateModSync.Sync(req))); }
                    case "platemod.read": { var ph = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => PlateModSync.ReadPlates(ph))); }
                    case "beammod.sync": { var req = P<BeamModSyncRequest>(); return Ok(id, await OnMain(() => BeamModSync.Sync(req))); }
                    case "beammod.connectors": { var bh1 = root.GetProperty("params").GetProperty("handle").GetString(); return Ok(id, await OnMain(() => BeamModSync.ReadConnectors(bh1))); }
                    case "beammod.read": { var bh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => BeamModSync.ReadBeams(bh))); }
                    case "props.sync": { var req = P<PropsSyncRequest>(); return Ok(id, await OnMain(() => PropsSync.Sync(req))); }
                    case "props.read": { var ph = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => PropsSync.Read(ph))); }
                    case "select.current": return Ok(id, await OnMain(() => ModelQuery.CurrentSelection()));
                    case "copies.sync": { var req = P<CopySync.Request>(); return Ok(id, await OnMain(() => CopySync.Sync(req))); }
                    case "copies.list": { var cc = root.GetProperty("params").GetProperty("componentId").GetString(); return Ok(id, await OnMain(() => CopySync.List(cc))); }
                    case "cad.blocks.sync": { var req = P<BlockSync.Request>(); return Ok(id, await OnMain(() => BlockSync.Sync(req))); }
                    case "cad.blocks.list": return Ok(id, await OnMain(() => BlockSync.List()));
                    case "cad.blocks.read":
                    {
                        var pp = root.GetProperty("params");
                        string[] Arr(string k) => pp.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString()).ToArray() : Array.Empty<string>();
                        var hh = Arr("handles"); var nn = Arr("names");
                        return Ok(id, await OnMain(() => BlockSync.Read(hh, nn)));
                    }
                    case "cad.curves.sync": { var req = P<CadCurveSync.Request>(); return Ok(id, await OnMain(() => CadCurveSync.Sync(req))); }
                    case "highlight.set": { var hh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => LinkDisplay.Highlight(hh))); }
                    case "highlight.state": return Ok(id, await OnMain(() => LinkDisplay.State()));
                    case "linkcolor.set": { var ac = root.GetProperty("params").GetProperty("color").GetInt32(); return Ok(id, await OnMain(() => LinkDisplay.SetAci(ac))); }
                    case "linkcolor.read": { var hh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => LinkDisplay.Colors(hh))); }
                    case "component.visibility": { var vp = root.GetProperty("params"); var vc = vp.GetProperty("componentId").GetString(); var vv = vp.GetProperty("visible").GetBoolean(); return Ok(id, await OnMain(() => LinkDisplay.Visibility(vc, vv))); }
                    case "visibility.read": { var vh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => LinkDisplay.VisibleOf(vh))); }
                    case "linkcolor.readfull": { var hh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => LinkDisplay.ColorsFull(hh))); }
                    // 2026-12-11 (AS.UCS): the current UCS of the active AS document (WCS, mm)
                    case "cad.ucs": return Ok(id, await OnMain(() =>
                    {
                        var d = Application.DocumentManager.MdiActiveDocument ?? throw new RpcException(ErrorCodes.NotReady, "no active document");
                        var cs = d.Editor.CurrentUserCoordinateSystem.CoordinateSystem3d;
                        double[] A(Autodesk.AutoCAD.Geometry.Vector3d v) => new[] { v.X, v.Y, v.Z };
                        return new { origin = new[] { cs.Origin.X, cs.Origin.Y, cs.Origin.Z }, xAxis = A(cs.Xaxis), yAxis = A(cs.Yaxis), zAxis = A(cs.Zaxis), name = Application.GetSystemVariable("UCSNAME") as string ?? "", document = d.Name };
                    }));
                    // tests: set the current UCS (origin, x axis, y axis; mm)
                    case "debug.setucs" when Environment.GetEnvironmentVariable("ASLL_DEBUG") == "1":
                    {
                        var up = root.GetProperty("params"); double[] D(string n) => up.GetProperty(n).EnumerateArray().Select(x => x.GetDouble()).ToArray();
                        var o = D("origin"); var xa = D("xAxis"); var ya = D("yAxis");
                        return Ok(id, await OnMain(() =>
                        {
                            var d = Application.DocumentManager.MdiActiveDocument;
                            var po = new Autodesk.AutoCAD.Geometry.Point3d(o[0], o[1], o[2]);
                            var vx = new Autodesk.AutoCAD.Geometry.Vector3d(xa[0], xa[1], xa[2]).GetNormal();
                            var vy = new Autodesk.AutoCAD.Geometry.Vector3d(ya[0], ya[1], ya[2]).GetNormal();
                            d.Editor.CurrentUserCoordinateSystem = Autodesk.AutoCAD.Geometry.Matrix3d.AlignCoordinateSystem(
                                Autodesk.AutoCAD.Geometry.Point3d.Origin, Autodesk.AutoCAD.Geometry.Vector3d.XAxis, Autodesk.AutoCAD.Geometry.Vector3d.YAxis, Autodesk.AutoCAD.Geometry.Vector3d.ZAxis,
                                po, vx, vy, vx.CrossProduct(vy).GetNormal());
                            return new { set = true };
                        }));
                    }
                    case "cad.geometry":
                    {
                        var gp = root.TryGetProperty("params", out var gpp) ? gpp : default;
                        string[] Arr(string k) => gp.ValueKind == System.Text.Json.JsonValueKind.Object && gp.TryGetProperty(k, out var x) && x.ValueKind == System.Text.Json.JsonValueKind.Array ? x.EnumerateArray().Select(y => y.GetString()).ToArray() : null;
                        bool sel = gp.ValueKind == System.Text.Json.JsonValueKind.Object && gp.TryGetProperty("selection", out var sp) && sp.ValueKind == System.Text.Json.JsonValueKind.True;
                        var hh = Arr("handles"); var ll = Arr("layers");
                        return Ok(id, await OnMain(() => CadGeometry.Read(hh, ll, sel)));
                    }
                    case "assembly.setmain": { var mhs = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => AssemblyQuery.SetMain(mhs))); }
                    case "assembly.deconstruct": { var apr = root.GetProperty("params"); var ahs = apr.GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); var amd = apr.TryGetProperty("mode", out var amv) ? amv.GetString() : null; return Ok(id, await OnMain(() => AssemblyQuery.Deconstruct(ahs, amd))); }
                    case "assembly.read": { var hs = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => AssemblyQuery.Read(hs))); }
                    case "objects.byhandle": { var hs2 = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => ModelQuery.ByHandle(hs2))); }
                    case "objects.bytype": { var ts = root.GetProperty("params").TryGetProperty("types", out var tp) ? tp.EnumerateArray().Select(x => x.GetString()).ToArray() : Array.Empty<string>(); return Ok(id, await OnMain(() => ModelQuery.ByType(ts))); }
                    case "select.handles": { var hs = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => SelectSync.Select(hs))); }

                    case "copes.sync": { var req = P<CopeSyncRequest>(); return Ok(id, await OnMain(() => CopeSync.Sync(req))); }

                    case "holes.sync": { var req = P<HoleRectSyncRequest>(); return Ok(id, await OnMain(() => HoleSync.Sync(req))); }
                    case "holes.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var hp) ? hp.GetString() : null; return Ok(id, await OnMain(() => HoleSync.List(cid))); }
                    case "planecuts.sync": { var req = P<PlaneCutSyncRequest>(); return Ok(id, await OnMain(() => CutSync.Sync(req))); }
                    case "planecuts.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var pcp) ? pcp.GetString() : null; return Ok(id, await OnMain(() => CutSync.List(cid))); }
                    case "shapecuts.sync": { var req = P<ShapeCutSyncRequest>(); return Ok(id, await OnMain(() => ShapeCutSync.Sync(req))); }
                    case "shapecuts.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var scp2) ? scp2.GetString() : null; return Ok(id, await OnMain(() => ShapeCutSync.List(cid))); }
                    case "beampolycuts.sync": { var req = P<BeamPolycutSyncRequest>(); return Ok(id, await OnMain(() => BeamPolycutSync.Sync(req))); }
                    case "beampolycuts.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var bpp) ? bpp.GetString() : null; return Ok(id, await OnMain(() => BeamPolycutSync.List(cid))); }
                    case "polycuts.sync": { var req = P<PolycutSyncRequest>(); return Ok(id, await OnMain(() => PolycutSync.Sync(req))); }
                    case "polycuts.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var pcp) ? pcp.GetString() : null; return Ok(id, await OnMain(() => PolycutSync.List(cid))); }
                    case "vertexcuts.sync": { var req = P<VertexCutSyncRequest>(); return Ok(id, await OnMain(() => VertexCutSync.Sync(req))); }
                    case "vertexcuts.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var vcp) ? vcp.GetString() : null; return Ok(id, await OnMain(() => VertexCutSync.List(cid))); }
                    case "copes.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var cp) ? cp.GetString() : null; return Ok(id, await OnMain(() => CopeSync.List(cid))); }

                    case "studs.sync": { var req = P<StudSyncRequest>(); return Ok(id, await OnMain(() => StudSync.Sync(req))); }
                    case "studs.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var scp) ? scp.GetString() : null; return Ok(id, await OnMain(() => StudSync.List(cid))); }
                    case "studs.weldpoints": return Ok(id, await OnMain(() => StudSync.WeldPoints()));
                    case "joints.catalog": return Ok(id, JointSync.ListCatalog());
                    case "props.catalog": { var kd = root.GetProperty("params").GetProperty("kind").GetString(); return Ok(id, await OnMain(() => SectionCatalog.Catalog(kd))); }
                    case "sections.list":
                    {
                        var pp = root.GetProperty("params");
                        string ty = pp.TryGetProperty("type", out var tp) ? tp.GetString() : null, fl = pp.TryGetProperty("filter", out var fp) ? fp.GetString() : null;
                        return Ok(id, await OnMain(() => SectionCatalog.List(ty, fl)));
                    }
                    case "joints.sync": { var req = P<JointSyncRequest>(); return Ok(id, await OnMain(() => JointSync.Sync(req))); }
                    case "joints.set": { var req = P<JointSetRequest>(); return Ok(id, await OnMain(() => JointSync.Set(req))); }
                    case "joints.read": { var jh = root.TryGetProperty("params", out var jrp) && jrp.TryGetProperty("handles", out var jha) ? jha.EnumerateArray().Select(x => x.GetString()).ToArray() : null; return Ok(id, await OnMain(() => JointSync.Read(jh))); }
                    case "anchors.sync": { var req = P<AnchorSyncRequest>(); return Ok(id, await OnMain(() => AnchorSync.Sync(req))); }
                    case "anchors.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var acp) ? acp.GetString() : null; return Ok(id, await OnMain(() => AnchorSync.List(cid))); }
                    case "welds.sync": { var req = P<WeldSyncRequest>(); return Ok(id, await OnMain(() => WeldSync.Sync(req))); }
                    case "welds.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var wcp) ? wcp.GetString() : null; return Ok(id, await OnMain(() => WeldSync.List(cid))); }
                    case "unfoldbeams.sync": { var req = P<UnfoldSyncRequest>(); return Ok(id, await OnMain(() => UnfoldSync.Sync(req))); }
                    case "circbolts.sync": { var req = P<CircBoltSyncRequest>(); return Ok(id, await OnMain(() => CircleBoltSync.Sync(req))); }
                    case "circbolts.list": { var cid = root.GetProperty("params").TryGetProperty("componentId", out var ccp) ? ccp.GetString() : null; return Ok(id, await OnMain(() => CircleBoltSync.List(cid))); }
                    case "boltrects.sync": { var req = P<BoltRectSyncRequest>(); return Ok(id, await OnMain(() => BoltSync.Sync(req))); }
                    case "cameras.sync": { var req = P<CameraSyncRequest>(); return Ok(id, await OnMain(() => CameraSync.Sync(req))); }
                    case "cameras.list":
                    {
                        var pa = root.TryGetProperty("params", out var pp0) ? pp0 : default;
                        string cid = pa.ValueKind == JsonValueKind.Object && pa.TryGetProperty("componentId", out var cc) ? cc.GetString() : null;
                        string[] hs = pa.ValueKind == JsonValueKind.Object && pa.TryGetProperty("handles", out var hh) ? hh.EnumerateArray().Select(x => x.GetString()).ToArray() : null;
                        return Ok(id, await OnMain(() => CameraSync.List(cid, hs)));
                    }
                    case "drawingstyles.list": return Ok(id, CameraSync.ListStyles());
                    case "drawingprocesses.list": return Ok(id, DrawingRunSync.List());
                    case "drawing.run":
                    {
                        var pa = root.GetProperty("params");
                        string proc = pa.GetProperty("process").GetString();
                        string[] hs = pa.TryGetProperty("handles", out var hh) && hh.ValueKind == JsonValueKind.Array ? hh.EnumerateArray().Select(x => x.GetString()).ToArray() : null;
                        bool Bo(string n, bool d) => pa.TryGetProperty(n, out var v) ? v.GetBoolean() : d;
                        return Ok(id, await OnMain(() => DrawingRunSync.Run(proc, hs, Bo("number", true), Bo("mainParts", true), Bo("save", true))));
                    }
                    case "drawing.preflight":
                    {
                        var pa = root.TryGetProperty("params", out var pp1) ? pp1 : default;
                        string[] hs = pa.ValueKind == JsonValueKind.Object && pa.TryGetProperty("handles", out var hh) && hh.ValueKind == JsonValueKind.Array ? hh.EnumerateArray().Select(x => x.GetString()).ToArray() : null;
                        return Ok(id, await OnMain(() => PreflightSync.Run(hs)));
                    }
                    case "joints.pairgaps":
                    {
                        var gp = root.GetProperty("params");
                        var ag = gp.GetProperty("against").EnumerateArray().Select(x => x.GetString()).ToArray();
                        var ct = gp.GetProperty("cut").EnumerateArray().Select(x => x.GetString()).ToArray();
                        return Ok(id, await OnMain(() => JointSync.PairGaps(ag, ct)));
                    }
                    case "joints.nearestpairs":
                    {
                        var np = root.GetProperty("params");
                        var ag = np.GetProperty("against").EnumerateArray().Select(x => x.GetString()).ToArray();
                        var ct = np.GetProperty("cut").EnumerateArray().Select(x => x.GetString()).ToArray();
                        bool mt = np.TryGetProperty("mitre", out var mtp) && mtp.ValueKind == System.Text.Json.JsonValueKind.True;
                        return Ok(id, await OnMain(() => JointSync.NearestPairs(ag, ct, mt)));
                    }
                    case "foldedplates.sync":
                    {
                        // not wrapped in OnMain: the native connect command needs the main thread free
                        var req = P<FoldedPlateSyncRequest>();
                        return Ok(id, await FoldedPlateSync.Sync(req, f => OnMain(f)));
                    }
                    case "foldedplates.read":
                    {
                        var fh = root.TryGetProperty("params", out var fpp) && fpp.ValueKind == System.Text.Json.JsonValueKind.Object && fpp.TryGetProperty("handles", out var fha) ? fha.EnumerateArray().Select(x => x.GetString()).ToArray() : null;
                        return Ok(id, await OnMain(() => FoldedPlateSync.Read(fh)));
                    }
                    case "twistedplates.sync":
                    {
                        // not wrapped in OnMain: the native command needs the main thread free to show its dialog
                        var req = P<TwistedPlateSyncRequest>();
                        return Ok(id, await TwistedPlateSync.Sync(req, f => OnMain(f)));
                    }
                    case "plates.sync":
                    {
                        var req = P<PlateSyncRequest>();
                        return Ok(id, await OnMain(() => PlateSync.Sync(req)));
                    }
                    case "component.delete":
                    {
                        var req = P<ComponentRequest>();
                        SyncEngine.Sessions.TryGetValue(req.ComponentId ?? "", out var dsess);
                        if (!root.GetProperty("params").TryGetProperty("session", out _)) dsess = null;   // callers without a session (tests, old plug-ins): as before
                        return Ok(id, await OnMain(() => SyncEngine.DeleteComponent(req.ComponentId, dsess)));
                    }
                    case "component.bake":
                    {
                        var req = P<ComponentRequest>();
                        return Ok(id, await OnMain(() => SyncEngine.BakeComponent(req.ComponentId, req.Rgb)));
                    }
#if ASLL_PROBES // debug.* probes: Debug configuration only (V0.1.0-CHECKLIST item 3)
                    case "debug.delfeature":
                    {
                        var fh = root.GetProperty("params").GetProperty("handle").GetString();
                        return Ok(id, await OnMain(() => DebugProbe.DeleteFeature(fh)));
                    }
                    case "debug.erase":
                    {
                        var h = root.GetProperty("params").GetProperty("handle").GetString();
                        return Ok(id, await OnMain(() => SyncEngine.DebugErase(h)));
                    }
                    case "debug.view": // fixed command only: zoom extents + SW iso + conceptual style
                        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
                        return Ok(id, await OnMain(() => { Application.DocumentManager.MdiActiveDocument.SendStringToExecute("_.-VIEW _SWISO _.ZOOM _E _.VSCURRENT _Conceptual ", true, false, false); return new { queued = true }; }));
                    case "debug.block.make":   // tests: what BLOCK does (move model objects into a new definition, base 0,0,0)
                    {
                        var pp = root.GetProperty("params");
                        var bn = pp.GetProperty("name").GetString(); var hs = pp.GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray();
                        return Ok(id, await OnMain(() => BlockSync.DebugMake(bn, hs)));
                    }
                    case "debug.undelete":
                        return Ok(id, await OnMain(() => DebugProbe.UndeleteProbe()));
                    case "debug.rollback":
                        return Ok(id, await OnMain(() => DebugProbe.RollbackProbe()));
                    case "debug.orphan":
                        return Ok(id, await OnMain(() => DebugProbe.OrphanProbe()));
                    case "debug.holetypes2":
                        return Ok(id, await OnMain(() => DebugProbe.HoleTypes2Probe()));
                    case "debug.plateoffset":
                        return Ok(id, await OnMain(() => DebugProbe.PlateOffsetProbe()));
                    case "debug.boltrectdef":
                        return Ok(id, await OnMain(() => DebugProbe.BoltRectDefProbe()));
                    case "debug.circrot":
                        return Ok(id, await OnMain(() => DebugProbe.CircRotProbe()));
                    case "debug.rotcope2":
                        return Ok(id, await OnMain(() => DebugProbe.RotCope2Probe()));
                    case "debug.groupc":
                        return Ok(id, await OnMain(() => DebugProbe.GroupCProbe()));
                    case "debug.unfold2":
                        return Ok(id, await OnMain(() => DebugProbe.Unfold2Probe()));
                    case "debug.oddities":
                        return Ok(id, await OnMain(() => DebugProbe.OdditiesProbe()));
                    case "debug.circac":
                        return Ok(id, await OnMain(() => DebugProbe.CircACProbe()));
                    case "debug.oddities3":
                        return Ok(id, await OnMain(() => DebugProbe.Oddities3Probe()));
                    case "debug.intsec.create":
                        return Ok(id, await OnMain(() => DebugProbe.IntSectionProbe(true)));
                    case "debug.intsec.read":
                        return Ok(id, await OnMain(() => DebugProbe.IntSectionProbe(false)));
                    case "debug.conndef":
                        return Ok(id, await OnMain(() => DebugProbe.ConnDefProbe()));
                    case "debug.dwg.camera":
                        return Ok(id, await OnMain(() => DrawingProbe.Camera()));
                    case "debug.dwg.docs":
                    {
                        var pa = root.GetProperty("params"); var pos = pa.TryGetProperty("positions", out var pp) ? pp.EnumerateArray().Select(x => x.GetString()).ToArray() : null;
                        return Ok(id, await OnMain(() => DrawingProbe.Docs(pos)));
                    }
                    case "debug.dwg.number":
                    {
                        var pa = root.GetProperty("params"); bool run = pa.TryGetProperty("run", out var rr) && rr.GetBoolean();
                        bool mn = pa.TryGetProperty("main", out var mm) && mm.GetBoolean(); bool rs = pa.TryGetProperty("restore", out var re) && re.GetBoolean();
                        return Ok(id, await OnMain(() => DrawingProbe.Number(run, mn, rs)));
                    }
                    case "debug.dwg.cmd":
                    {
                        var c = root.GetProperty("params").GetProperty("cmd").GetString() ?? "";
                        return Ok(id, await OnMain(() => DrawingProbe.Cmd(c)));
                    }
                    case "debug.dwg.camrun":
                    {
                        var pa = root.GetProperty("params");
                        string S(string n, string d) => pa.TryGetProperty(n, out var v) ? v.GetString() ?? d : d;
                        double D(string n, double d) => pa.TryGetProperty(n, out var v) ? v.GetDouble() : d;
                        bool B(string n) => pa.TryGetProperty(n, out var v) && v.GetBoolean();
                        return Ok(id, await OnMain(() => DrawingProbe.CamRun(S("type", ""), (int)D("style", -1), (int)D("loc", 0), D("scale", 0), (int)D("key", 56), B("elevation"), D("ox", 2000), D("oy", 30000), D("oz", 0))));
                    }
                    case "debug.dwg.runon":
                    {
                        var pa = root.GetProperty("params"); int key = pa.GetProperty("key").GetInt32();
                        var hs = pa.GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray();
                        return Ok(id, await OnMain(() => DrawingProbe.RunOn(key, hs)));
                    }
                    case "debug.dwg.inventory":
                    {
                        var pa = root.GetProperty("params");
                        var ip = pa.GetProperty("path").GetString();
                        int sm = pa.TryGetProperty("samples", out var sv) ? sv.GetInt32() : 3;
                        return Ok(id, await OnMain(() => DrawingProbe.Inventory(ip, sm)));
                    }
                    case "debug.dwg.readdwg":
                    {
                        var rp = root.GetProperty("params").GetProperty("path").GetString();
                        return Ok(id, await OnMain(() => DrawingProbe.ReadDwg(rp)));
                    }
                    case "debug.dwg.files":
                        return Ok(id, await OnMain(() => DrawingProbe.Files()));
                    case "debug.dwg.run":
                    {
                        var pa = root.GetProperty("params"); int key = pa.GetProperty("key").GetInt32(); bool mk = !pa.TryGetProperty("makeBeam", out var mb) || mb.GetBoolean();
                        string[] rh = pa.TryGetProperty("handles", out var rhh) && rhh.ValueKind == JsonValueKind.Array ? rhh.EnumerateArray().Select(x => x.GetString()).ToArray() : null;
                        return Ok(id, await OnMain(() => DrawingProbe.RunProcess(key, mk, rh)));
                    }
                    case "debug.weldfp":
                        return Ok(id, await OnMain(() => DebugProbe.WeldFootprintProbe()));
                    case "debug.footprint2":
                        return Ok(id, await OnMain(() => DebugProbe.Footprint2Probe()));
                    case "debug.platemod":
                        return Ok(id, await OnMain(() => DebugProbe.PlateModProbe()));
                    case "debug.connmove":
                        return Ok(id, await OnMain(() => DebugProbe.ConnMoveProbe()));
                    case "debug.beammod":
                        return Ok(id, await OnMain(() => DebugProbe.BeamModProbe()));
                    case "debug.oddities2":
                        return Ok(id, await OnMain(() => DebugProbe.Oddities2Probe()));
                    case "debug.shapecut":
                        return Ok(id, await OnMain(() => DebugProbe.ShapeCutProbe()));
                    case "debug.studs2":
                        return Ok(id, await OnMain(() => DebugProbe.Studs2Probe()));
                    case "debug.studs":
                        return Ok(id, await OnMain(() => DebugProbe.StudsProbe()));
                    case "debug.weld2":
                        return Ok(id, await OnMain(() => DebugProbe.Weld2Probe()));
                    case "debug.joints.set":
                    {
                        var sp = root.GetProperty("params");
                        var pn = sp.GetProperty("name").GetString()!;
                        var pv = sp.GetProperty("value").GetDouble();
                        bool up = !sp.TryGetProperty("update", out var uv) || uv.GetBoolean();
                        return Ok(id, await OnMain(() => JointProbe.SetParam(pn, pv, up)));
                    }
                    case "debug.joints.create":
                    {
                        var cp = root.GetProperty("params");
                        var cdx = cp.GetProperty("dx").GetDouble();
                        bool cf = cp.TryGetProperty("useFiler", out var cfv) && cfv.GetBoolean();
                        return Ok(id, await OnMain(() => JointProbe.Create(cdx, cf)));
                    }
                    case "debug.joints.scenario":
                    {
                        var sw = root.GetProperty("params").GetProperty("which").GetString()!;
                        return Ok(id, await OnMain(() => JointProbe.Scenario(sw)));
                    }
                    case "debug.joints.plate":
                    {
                        var pw = root.GetProperty("params").GetProperty("which").GetString()!;
                        return Ok(id, await OnMain(() => JointProbe.PlateScenario(pw)));
                    }
                    case "debug.joints.points":
                    {
                        var pw = root.GetProperty("params").GetProperty("which").GetString()!;
                        return Ok(id, await OnMain(() => JointProbe.PointScenario(pw)));
                    }
                    case "debug.joints.save":
                        return Ok(id, await OnMain(() => JointProbe.SaveInPlace()));
                    case "debug.asm.setmain": { var sp = root.GetProperty("params"); var sh = sp.GetProperty("handle").GetString(); var sv = sp.GetProperty("value").GetBoolean(); var sw = sp.GetProperty("watch").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => AssemblyProbe.SetMain(sh, sv, sw))); }
                    case "debug.model.handles":
                        return Ok(id, await OnMain(() => { using var acc = new Autodesk.AdvanceSteel.DocumentManagement.DocumentAccess(null, true); Autodesk.AdvanceSteel.CADAccess.DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] mids); return (object)mids.Select(x => x.Handle).ToArray(); }));
                    case "debug.joints.params":
                        return Ok(id, await OnMain(() => JointProbe.Params()));
                    case "debug.joints":
                    {
                        bool deep = root.TryGetProperty("params", out var jp) && jp.TryGetProperty("deep", out var dv) && dv.GetBoolean();
                        return Ok(id, await OnMain(() => JointProbe.Inventory(deep)));
                    }
                    case "debug.connobj":
                        return Ok(id, await OnMain(() => DebugProbe.ConnObjProbe()));
                    case "debug.beampolycut":
                        return Ok(id, await OnMain(() => DebugProbe.BeamPolycutProbe()));
                    case "debug.holetypes":
                        return Ok(id, await OnMain(() => DebugProbe.HoleTypesProbe()));
                    case "debug.polycut":
                        return Ok(id, await OnMain(() => DebugProbe.PolycutProbe()));
                    case "debug.vertexcut":
                        return Ok(id, await OnMain(() => DebugProbe.VertexCutProbe()));
                    case "debug.planecut":
                        return Ok(id, await OnMain(() => DebugProbe.PlaneCutProbe()));
                    case "debug.platehole7":
                        return Ok(id, await OnMain(() => DebugProbe.PlateHole7()));
                    case "debug.platehole6":
                        return Ok(id, await OnMain(() => DebugProbe.PlateHole6()));
                    case "debug.platehole5":
                        return Ok(id, await OnMain(() => DebugProbe.PlateHole5()));
                    case "debug.platehole4":
                        return Ok(id, await OnMain(() => DebugProbe.PlateHole4()));
                    case "debug.objects":
                        return Ok(id, await OnMain(() => DebugProbe.ListObjects()));
                    case "debug.stringprops":

                        return Ok(id, await OnMain(() => DebugProbe.StringProps()));

                    case "debug.mirror":

                        return Ok(id, await OnMain(() => DebugProbe.MirrorProbe()));

                    case "debug.profiles":

                        return Ok(id, await OnMain(() => DebugProbe.ProfilesList()));

                    case "debug.twistside":
                        return Ok(id, await DebugProbeTwist.TwistSide(root.GetProperty("params"), f => OnMain(f)));
                    case "debug.twistdrop":
                        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
                        return Ok(id, TwistedPlateSync.ArmDrop());
                    case "debug.foldprofile":
                    {
                        var hh = root.TryGetProperty("params", out var pp) && pp.TryGetProperty("handle", out var hv) ? hv.GetString() : null;
                        return Ok(id, await OnMain(() => DebugProbe.FoldProfile(hh)));
                    }
                    case "debug.foldradius":
                    {
                        var pr = root.GetProperty("params"); var fh = pr.GetProperty("handle").GetString(); var fr = pr.GetProperty("radius").GetDouble();
                        return Ok(id, await OnMain(() => DebugProbe.FoldSetRadius(fh, fr)));
                    }
                    case "debug.fold19":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe19()));
                    case "debug.fold18":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe18()));
                    case "debug.fold17":
                    {
                        var nh = root.TryGetProperty("params", out var p17) && p17.TryGetProperty("handle", out var h17) ? h17.GetString() : null;
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe17(nh)));
                    }
                    case "debug.fold16":
                    {
                        var nh = root.TryGetProperty("params", out var p16) && p16.TryGetProperty("handle", out var h16) ? h16.GetString() : null;
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe16(nh)));
                    }
                    case "debug.fold15":
                    {
                        var nh = root.TryGetProperty("params", out var p15) && p15.TryGetProperty("handle", out var h15) ? h15.GetString() : null;
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe15(nh)));
                    }
                    case "debug.fold14":
                    {
                        var nh = root.TryGetProperty("params", out var p14) && p14.TryGetProperty("handle", out var h14) ? h14.GetString() : null;
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe14(nh)));
                    }
                    case "debug.fold13":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe13()));
                    case "debug.fold12":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe12()));
                    case "debug.fold11":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe11()));
                    case "debug.fold10":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe10()));
                    case "debug.fold9":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe9()));
                    case "debug.fold8":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe8()));
                    case "debug.fold7":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe7()));
                    case "debug.fold6":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe6()));
                    case "debug.fold5":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe5()));
                    case "debug.fold4":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe4()));
                    case "debug.fold3":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe3()));
                    case "debug.fold2":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe2()));
                    // 2026-12-11: run an AutoCAD command line (COPY / MIRROR... in tests); queued, returns at once
                    case "debug.cmd" when Environment.GetEnvironmentVariable("ASLL_DEBUG") == "1": { var cl = root.GetProperty("params").GetProperty("cmd").GetString(); return Ok(id, await OnMain(() => { Application.DocumentManager.MdiActiveDocument.SendStringToExecute(cl, true, false, false); return new { queued = true }; })); }
                    case "debug.xdata": { var xh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => DebugProbe.XData(xh))); }
                    case "debug.untagowner": { var uh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => DebugProbe.UntagOwner(uh))); }
                    case "debug.clone": { var cp = root.GetProperty("params"); var chs = cp.GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); var cd = cp.TryGetProperty("d", out var dd) ? dd.EnumerateArray().Select(x => x.GetDouble()).ToArray() : new double[] { 0, 0, 0 }; double? my = cp.TryGetProperty("mirrorY", out var mm) ? mm.GetDouble() : null; return Ok(id, await OnMain(() => DebugProbe.Clone(chs, cd, my))); }
                    case "debug.layers": { var lh = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => DebugProbe.Layers(lh))); }
                    case "debug.foldread":
                        return Ok(id, await OnMain(() => DebugProbe.FoldRead()));
                    case "debug.fold":
                        return Ok(id, await OnMain(() => DebugProbe.FoldProbe()));
                    case "debug.layout":
                        return Ok(id, await OnMain(() => DebugProbe.LayoutProbe()));
                    case "debug.connmod2":
                        return Ok(id, await OnMain(() => DebugProbe.ConnModProbe2()));
                    case "debug.connmod":
                        return Ok(id, await OnMain(() => DebugProbe.ConnModProbe()));
                    case "debug.angle":
                        return Ok(id, await OnMain(() => DebugProbe.AngleProbe()));
                    case "debug.bentref":

                        return Ok(id, await OnMain(() => DebugProbe.BentRefAxis()));

                    case "debug.polyref":

                        return Ok(id, await OnMain(() => DebugProbe.PolyRefAxis()));

                    case "debug.zaxisbp":

                        return Ok(id, await OnMain(() => DebugProbe.ZAxisBentPoly()));

                    case "debug.zaxis":

                        return Ok(id, await OnMain(() => DebugProbe.ZAxisProbe()));

                    case "debug.refaxis":

                        return Ok(id, await OnMain(() => DebugProbe.RefAxisProbe()));

                    case "debug.copecorner":

                        return Ok(id, await OnMain(() => DebugProbe.CopeCorner()));

                    case "debug.show": { var sp = root.GetProperty("params"); var hs = sp.GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); var md = sp.GetProperty("mode").GetString(); return Ok(id, await OnMain(() => DebugProbe.Show(hs, md))); }
                    case "debug.marked": return Ok(id, await OnMain(() => DebugProbe.Marked()));
                    case "debug.copyprobe":
                    {
                        var pp = root.GetProperty("params");
                        var hh = pp.GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray();
                        double G(string k) => pp.TryGetProperty(k, out var v) ? v.GetDouble() : 0;
                        var rot = pp.TryGetProperty("rotate", out var rv) && rv.GetBoolean();
                        return Ok(id, await OnMain(() => DebugProbe.CopyProbe(hh, G("dx"), G("dy"), G("dz"), rot)));
                    }
                    case "debug.mainprefix": { var mh = root.GetProperty("params").GetProperty("handle").GetString(); return Ok(id, await OnMain(() => DebugProbe.MainPrefix(mh))); }
                    case "debug.cadmake": { bool s2 = root.TryGetProperty("params", out var cm) && cm.TryGetProperty("select", out var cs) && cs.ValueKind == System.Text.Json.JsonValueKind.True; return Ok(id, await OnMain(() => CadGeometry.DebugMake(s2))); }
                    case "debug.cadselect": { var hs = root.GetProperty("params").GetProperty("handles").EnumerateArray().Select(x => x.GetString()).ToArray(); return Ok(id, await OnMain(() => CadGeometry.DebugSelect(hs))); }
                    case "debug.cadmove": { var mp = root.GetProperty("params"); var mh = mp.GetProperty("handle").GetString(); var dx = mp.GetProperty("dx").GetDouble(); return Ok(id, await OnMain(() => CadGeometry.DebugMove(mh, dx))); }
                    case "debug.sendcmd":
                    {
                        var sc = root.GetProperty("params").GetProperty("cmd").GetString();
                        return Ok(id, await OnMain(() => { Application.DocumentManager.MdiActiveDocument.SendStringToExecute(sc, true, false, false); return (object)new { sent = sc }; }));
                    }
                    case "debug.cmdstate":

                        return Ok(id, await OnMain(() => DebugProbe.CmdState()));

                    case "debug.startline":

                        return Ok(id, await OnMain(() => DebugProbe.StartLine()));

                    case "debug.taperedcomp":

                        return Ok(id, await OnMain(() => DebugProbe.TaperedComponents()));

                    case "debug.tapered":

                        return Ok(id, await OnMain(() => DebugProbe.TaperedProbe()));

                    case "debug.copetag":

                        return Ok(id, await OnMain(() => DebugProbe.CopeTag()));

                    case "debug.copewhere":

                        return Ok(id, await OnMain(() => DebugProbe.CopeWhere()));

                    case "debug.copesweep":

                        return Ok(id, await OnMain(() => DebugProbe.CopeSweep()));

                    case "debug.copeonly":

                        return Ok(id, await OnMain(() => DebugProbe.CopeOnly()));

                    case "debug.beamcuts":

                        return Ok(id, await OnMain(() => DebugProbe.BeamCuts()));

                    case "debug.boltconnect2":

                        return Ok(id, await OnMain(() => DebugProbe.BoltConnect2()));

                    case "debug.boltconnect":

                        return Ok(id, await OnMain(() => DebugProbe.BoltConnect()));

                    case "debug.platehole3":

                        return Ok(id, await OnMain(() => DebugProbe.PlateHole3()));

                    case "debug.platehole2":

                        return Ok(id, await OnMain(() => DebugProbe.PlateHole2()));

                    case "debug.platehole":

                        return Ok(id, await OnMain(() => DebugProbe.PlateHole()));

                    case "debug.boltrect":
                        return Ok(id, await OnMain(() => DebugProbe.BoltRect()));
#endif
                    case "model.stats":
                        return Ok(id, await OnMain(() => SyncEngine.Stats()));
                    case "model.list":
                    {
                        var req = P<ComponentRequest>();
                        return Ok(id, await OnMain(() => SyncEngine.List(req?.ComponentId)));
                    }
                    case "main.sleep":
                    {
                        int ms = root.GetProperty("params").GetProperty("ms").GetInt32();
                        return Ok(id, await OnMain(() => { Thread.Sleep(ms); return (object)new { slept = ms }; }));
                    }
                    default:
                        return Err(id, ErrorCodes.MethodNotFound, "method not found: " + method);
                }
            }
            catch (RpcException rex) { return Err(id, rex.Code, rex.Message); }
            catch (JsonException jex) { return Err(id, ErrorCodes.InvalidParams, jex.Message); }
            catch (KeyNotFoundException kex) { return Err(id, ErrorCodes.InvalidParams, kex.Message); }
            catch (Exception ex) { SpikeLog.Write("RPC internal error: " + ex); return Err(id, ErrorCodes.Internal, ex.Message); }
        }
    }

    // Hybrid dispatch: the same job is posted to the UI SynchronizationContext (fast path) AND queued for
    // Application.Idle (fallback when Post is not pumped). Whichever runs first wins; the other is a no-op.
    Task<T> OnMain<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        int claimed = 0;
        void Run()
        {
            if (Interlocked.Exchange(ref claimed, 1) != 0) return;
            try
            {
                var res = f();
                // 2026-12-11 (user: disabling a component sometimes deleted model objects it had not made): every linked
                // object records its own handle, so copies made in AS (COPY / MIRROR / ARRAY copy the tag) are told apart
                if (res is SyncResult so && !string.IsNullOrEmpty(so.ComponentId))
                    try { SyncEngine.StampOwners(so.ComponentId, (so.Items ?? Array.Empty<ItemResult>()).Where(x => x.Status is "created" or "updated").Select(x => x.Index).ToHashSet()); } catch (Exception ex) { SpikeLog.Write("STAMP " + ex.Message); }
                // 2026-11-22: linked objects shown in the link colour after every successful sync
                if (res is SyncResult sr && !string.IsNullOrEmpty(sr.ComponentId) && sr.Items != null && sr.Items.Length > 0 && sr.Items.All(x => x.Status != "failed" && x.Status != "rolledback"))
                    try { LinkDisplay.Apply(sr.ComponentId); } catch (Exception ex) { SpikeLog.Write("LINKCOLOR " + ex.Message); }
                tcs.SetResult(res);
            }
            catch (Exception ex) { tcs.SetException(ex); }
        }
        _ui.Post(_ => Run(), null);
        Readiness.Enqueue(Run);
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}

/// <summary>Updated on the main thread from Application.Idle; read from any thread.</summary>
public static class Readiness
{
    static volatile bool _ready; static volatile string _doc; static long _ticks;
    public static bool Ready => _ready;
    public static string Document => _doc;
    public static string LastIdleUtc => new DateTime(Interlocked.Read(ref _ticks), DateTimeKind.Utc).ToString("o");
    static readonly System.Collections.Concurrent.ConcurrentQueue<Action> _q = new();
    public static void Enqueue(Action a) => _q.Enqueue(a);
    public static void Attach()
    {
        Application.Idle += (s, e) =>
        {
            while (_q.TryDequeue(out var work)) work(); // main thread, between AutoCAD messages
            _ready = SyncEngine.DocumentRegistered();
            _doc = Application.DocumentManager.MdiActiveDocument?.Name;
            Interlocked.Exchange(ref _ticks, DateTime.UtcNow.Ticks);
        };
    }
}

static class SpikeLog
{
    /// <summary>First 8 chars of an id for log lines; safe for short or null ids.</summary>
    public static string Short(string id) => id == null ? "-" : id.Length > 8 ? id[..8] : id;

    public static void Write(string s) { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "asll_spike.log"), $"{DateTime.Now:HH:mm:ss} {s}\n"); } catch { } }
}

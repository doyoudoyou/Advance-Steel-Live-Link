#if ASLL_PROBES // Drawing Link D0 probes (DRAWING-LINK-ROADMAP §2): Debug configuration only
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsLiveLink.Contracts;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

public static class DrawingProbe
{
    const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
    static string TracePath => Path.Combine(Path.GetTempPath(), "asll_probe_trace.txt");
    static Dictionary<string, string> Start(string what)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.AppendAllText(TracePath, $"=== {what} {DateTime.Now:HH:mm:ss}{Environment.NewLine}");
        return new Dictionary<string, string>();
    }
    static void Log(Dictionary<string, string> o, string k, string v) { o[k] = v; File.AppendAllText(TracePath, k + " = " + v + Environment.NewLine); }
    static void T(string m) => File.AppendAllText(TracePath, "  .. " + m + Environment.NewLine);
    static string Err(Exception ex) => "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message;

    /// <summary>D0.3 cameras: create (ctor(Matrix3d) as Dynamo), WriteToDb, XData tag, extents / clipping set+get, read back, delete.</summary>
    public static object Camera()
    {
        var o = Start("camera");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        string handle = null;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            try
            {
                T("ctor");
                var m = new Matrix3d(); m.SetCoordSystem(new Point3d(1000, 2000, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                var c = new Autodesk.AdvanceSteel.ConstructionHelper.Camera(m);
                T("write");
                var id = c.WriteToDb();
                handle = c.Handle;
                Log(o, "C1_create", $"idNull={id.IsNull()} handle={handle} type='{c.CameraType}' desc='{c.Description}' scale={c.Scale} detailStyle={c.DetailStyle} loc={c.DetailStyleLocation} typeDesc='{c.TypeDescription}'");
                T("xdata");
                c.setXData(Protocol.XDataName, System.Text.Encoding.UTF8.GetBytes("{\"c\":\"probe\",\"i\":0}")); c.markChanged(false); c.WriteToDb();
                Log(o, "C2_xdata", "readback bytes=" + (c.getXData(Protocol.XDataName)?.Length ?? -1));
                T("extents");
                foreach (int ext in new[] { 0, 3 })
                    try
                    {
                        c.setXYExtents((Autodesk.AdvanceSteel.ConstructionHelper.Camera.eXYExtents)ext, 4000, 2500);
                        c.getXYExtents(out var e, out double x, out double y);
                        Log(o, "C3_extents_" + ext, $"{e} {x} {y}");
                    }
                    catch (Exception ex) { Log(o, "C3_extents_" + ext, Err(ex)); }
                T("clip");
                try
                {
                    c.setZClipping((Autodesk.AdvanceSteel.ConstructionHelper.eZClip)3, 500, 300);
                    c.getZClipping(out var side, out double up, out double lo);
                    Log(o, "C4_clip", $"{side} {up} {lo}");
                }
                catch (Exception ex) { Log(o, "C4_clip", Err(ex)); }
                T("cs readback");
                var cs = c.CameraCS; cs.GetCoordSystem(out Point3d org, out Vector3d vx, out Vector3d vy, out Vector3d vz);
                Log(o, "C5_cs", $"origin ({org.x},{org.y},{org.z}) x ({vx.x},{vx.y},{vx.z}) z ({vz.x},{vz.y},{vz.z})");
                T("type + scale");
                try { c.Scale = 20; c.Description = "ASLL probe"; c.WriteToDb(); Log(o, "C6_scale_desc", $"scale={c.Scale} desc='{c.Description}'"); } catch (Exception ex) { Log(o, "C6_scale_desc", Err(ex)); }
                access.Commit();
            }
            catch (Exception ex) { Log(o, "camera", Err(ex)); }
        }
        // reopen by handle in a new access, then delete
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            try
            {
                T("reopen");
                DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
                var found = ids.Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)).OfType<Autodesk.AdvanceSteel.ConstructionHelper.Camera>().ToList();
                Log(o, "C7_listed", $"cameras in model {found.Count}; probe one found={found.Any(f => f.Handle == handle)}");
                var mine = found.FirstOrDefault(f => f.Handle == handle);
                if (mine != null) { mine.getXYExtents(out var e, out double x, out double y); Log(o, "C8_reopen", $"extents {e} {x} {y} xdataBytes={mine.getXData(Protocol.XDataName)?.Length ?? -1}"); }
                access.Commit();
            }
            catch (Exception ex) { Log(o, "reopen", Err(ex)); }
        }
        Log(o, "camera_handle", handle ?? "");
        return o;
    }

    /// <summary>D0.2 list drawings: KernelServices.GetDerivedDocumentsForDwg on the current database; per document type, file,
    /// info, derived objects with style / process / scale / parts. Plus GetMainPartDetailDrawingsOf for position numbers.</summary>
    public static object Docs(string[] positions)
    {
        var o = Start("docs");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            try
            {
                T("numbering");
                try { Log(o, "D0_state", $"numberingUpToDate={Autodesk.AdvanceSteel.Services.KernelServices.IsNumberingUpToDate()} modelWasSaved={Autodesk.AdvanceSteel.Services.KernelServices.ModelWasSaved()} dwg={doc.Name}"); } catch (Exception ex) { Log(o, "D0_state", Err(ex)); }
                T("current db");
                var db = CADDocumentManager.GetCurrentDatabase();
                Log(o, "D1_db", db == null ? "null" : "ok");
                T("derived docs");
                var dd = Autodesk.AdvanceSteel.Services.KernelServices.GetDerivedDocumentsForDwg(db);
                Log(o, "D2_count", (dd?.Length ?? -1).ToString());
                int k = 0;
                foreach (var d in dd ?? Array.Empty<Autodesk.AdvanceSteel.DerivedDocuments.DerivedDocument>())
                {
                    if (k++ >= 20) break;
                    string line;
                    try { line = $"type={d.GetType()} sub={d.GetSubType()} file='{d.GetFullFileName()}'"; } catch (Exception ex) { line = Err(ex); }
                    try
                    {
                        var inf = Autodesk.AdvanceSteel.DerivedDocuments.DerivedDocumentExtension.GetInfo(d);
                        inf.GetDwgNo(out string no, out string pre);
                        line += $" dwgNo={pre}{no} proto='{inf.GetPrototypeName()}' rev='{inf.GetLastRevIdx()}' approval={inf.GetApprovalStatus()}";
                    }
                    catch (Exception ex) { line += " info " + Err(ex); }
                    try
                    {
                        var objs = Autodesk.AdvanceSteel.DerivedDocuments.DerivedDocumentExtension.GetDerivedObjects(d);
                        line += $" objects={objs.Length}";
                        foreach (var ob in objs.Take(3))
                        {
                            var oi = ob.GetInfo();
                            line += $" | title='{oi.GetTitle()}'";
                            if (oi is Autodesk.AdvanceSteel.DerivedDocuments.DerivedObjectDetailInfo di)
                                line += $" style='{di.GetStyleName()}' proc='{di.GetProcessDescription()}' scale={di.GetScale()} handle={di.GetHandle()} main=[{string.Join(",", di.GetMainPartsDetailed() ?? Array.Empty<string>())}] single=[{string.Join(",", di.GetSinglePartsDetailed() ?? Array.Empty<string>())}] dtype={di.GetDetailType()}";
                        }
                    }
                    catch (Exception ex) { line += " objects " + Err(ex); }
                    Log(o, "D3_doc" + k, line);
                }
                foreach (var pn in positions ?? Array.Empty<string>())
                    try { Log(o, "D4_mainpart_" + pn, string.Join(" ; ", Autodesk.AdvanceSteel.Services.KernelServices.GetMainPartDetailDrawingsOf(pn) ?? Array.Empty<string>())); }
                    catch (Exception ex) { Log(o, "D4_mainpart_" + pn, Err(ex)); }
            }
            catch (Exception ex) { Log(o, "docs", Err(ex)); }
        }
        return o;
    }

    /// <summary>D0b.1 numbering via EqualParts.RunEqualPartsDetection (no dialog); read part marks / role / status per object.</summary>
    public static object Number(bool run, bool main = false, bool restore = false)
    {
        var o = Start("number run=" + run + " main=" + main);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        try
        {
            var p = Autodesk.AdvanceSteel.Services.EqualPartsParameters.GetCurrentParameters();
            Log(o, "N_params", $"detectSP={p.DetectSingleParts} detectMP={p.DetectMainParts} spMethod={p.SinglePartNumberingMethod} mpMethod={p.MainPartNumberingMethod} spTpl='{p.SinglePartNumberTemplate}' mpTpl='{p.MainPartNumberTemplate}' mpStart={p.MainPartStartValue} warnDup={p.ShowWarningForPreventDuplication} warnMany={p.ShowWarningForTooManyObjects}");
            if (restore)
            {
                p.DetectMainParts = false; p.ShowWarningForTooManyObjects = true; p.SetAsCurrent();
                var r = Autodesk.AdvanceSteel.Services.EqualPartsParameters.GetCurrentParameters();
                Log(o, "N_restored", $"detectSP={r.DetectSingleParts} detectMP={r.DetectMainParts} warnMany={r.ShowWarningForTooManyObjects}");
                return o;
            }
            if (main)
            {
                p.DetectSingleParts = true; p.DetectMainParts = true; p.ShowWarningForPreventDuplication = false; p.ShowWarningForTooManyObjects = false; p.SetAsCurrent();
                var q = Autodesk.AdvanceSteel.Services.EqualPartsParameters.GetCurrentParameters();
                Log(o, "N_params2", $"detectSP={q.DetectSingleParts} detectMP={q.DetectMainParts}");
            }
        }
        catch (Exception ex) { Log(o, "N_params", Err(ex)); }
        try { Log(o, "N0_state", $"numberingUpToDate={Autodesk.AdvanceSteel.Services.KernelServices.IsNumberingUpToDate()} undefined='{Autodesk.AdvanceSteel.Services.EqualParts.UndefinedNumber}'"); } catch (Exception ex) { Log(o, "N0_state", Err(ex)); }
        if (run)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                try
                {
                    Autodesk.AdvanceSteel.Services.EqualParts.RunEqualPartsDetection(out var pp, out var sp, out var mp);
                    Log(o, "N1_run", $"returned {sw.ElapsedMilliseconds} ms reports pp={pp?.NumItems} sp={sp?.NumItems} mp={mp?.NumItems}");
                    access.Commit();
                }
                catch (Exception ex) { Log(o, "N1_run", Err(ex) + $" after {sw.ElapsedMilliseconds} ms"); }
            }
            try { Log(o, "N2_state", $"numberingUpToDate={Autodesk.AdvanceSteel.Services.KernelServices.IsNumberingUpToDate()}"); } catch (Exception ex) { Log(o, "N2_state", Err(ex)); }
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            try
            {
                DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
                int k = 0;
                foreach (var i in all)
                {
                    if (DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal) is not Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement a) continue;
                    if (k++ >= 15) break;
                    string line;
                    try
                    {
                        a.GetNumberingStatus(out bool spOk, out bool mpOk);
                        line = $"{a.GetType().Name} role='{a.Role}' sp='{a.GetSinglePartPositionNumber()}' mp='{a.GetMainPartPositionNumber()}' spOk={spOk} mpOk={mpOk}";
                    }
                    catch (Exception ex) { line = Err(ex); }
                    Log(o, "N3_" + a.Handle, line);
                }
            }
            catch (Exception ex) { Log(o, "N3", Err(ex)); }
        }
        return o;
    }

    /// <summary>D1.0 camera detailing: create a camera over the model (plan or elevation), set type / style / scale,
    /// run a camera process with the camera id, report new files. style &lt; 0 keeps the default.</summary>
    public static object CamRun(string type, int style, int loc, double scale, int key, bool elevation, double ox, double oy, double oz)
    {
        var o = Start($"camrun type={type} style={style} loc={loc} scale={scale} key={key} elev={elevation}");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        string dir = Path.GetDirectoryName(doc.Name) ?? "";
        string[] Files() => Directory.GetFiles(dir, "*.dwg", SearchOption.AllDirectories).Select(f => f.Substring(dir.Length)).ToArray();
        var before = Files();
        AsObjectId camId = default;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            try
            {
                var m = new Matrix3d();
                if (elevation) m.SetCoordSystem(new Point3d(ox, oy, oz), new Vector3d(1, 0, 0), new Vector3d(0, 0, 1), new Vector3d(0, -1, 0));
                else m.SetCoordSystem(new Point3d(ox, oy, oz), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                var c = new Autodesk.AdvanceSteel.ConstructionHelper.Camera(m);
                camId = c.WriteToDb();
                Log(o, "K0_default", $"type='{c.CameraType}' typeDesc='{c.TypeDescription}' style={c.DetailStyle} loc={c.DetailStyleLocation} scale={c.Scale} disable={c.DisableDetailing} filter={c.DetailingFilterEnabled}");
                if (!string.IsNullOrEmpty(type)) try { c.CameraType = type; } catch (Exception ex) { Log(o, "K1_type", Err(ex)); }
                if (style >= 0) try { c.DetailStyle = style; c.DetailStyleLocation = loc; } catch (Exception ex) { Log(o, "K1_style", Err(ex)); }
                if (scale > 0) try { c.Scale = scale; } catch (Exception ex) { Log(o, "K1_scale", Err(ex)); }
                c.Description = "ASLL D1 probe";
                c.WriteToDb();
                Log(o, "K2_set", $"handle={c.Handle} type='{c.CameraType}' typeDesc='{c.TypeDescription}' style={c.DetailStyle} loc={c.DetailStyleLocation} scale={c.Scale}");
                access.Commit();
            }
            catch (Exception ex) { Log(o, "K2", Err(ex)); }
        }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try { Autodesk.AdvanceSteel.Services.KernelServices.RunDetailProcess(key, new[] { camId }); Log(o, "K3_run", $"returned {sw.ElapsedMilliseconds} ms"); }
        catch (Exception ex) { Log(o, "K3_run", Err(ex)); }
        Log(o, "K4_new", string.Join(" ; ", Files().Except(before)));
        return o;
    }

    /// <summary>D1 test helper: RunDetailProcess(key, objects by handle); returns new files under the model folder.</summary>
    public static object RunOn(int key, string[] handles)
    {
        var o = Start($"runon {key} [{string.Join(",", handles ?? Array.Empty<string>())}]");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        string dir = Path.GetDirectoryName(doc.Name) ?? "";
        string[] Files() => Directory.GetFiles(dir, "*.dwg", SearchOption.AllDirectories).Select(f => f.Substring(dir.Length)).ToArray();
        var before = Files();
        var ids = new List<AsObjectId>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
            var want = (handles ?? Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            ids.AddRange(all.Where(i => want.Contains(i.Handle)));
        }
        try { Autodesk.AdvanceSteel.Services.KernelServices.RunDetailProcess(key, ids.ToArray()); Log(o, "run", $"ids={ids.Count}"); }
        catch (Exception ex) { Log(o, "run", Err(ex)); }
        Log(o, "new", string.Join(" ; ", Files().Except(before)));
        return o;
    }

    /// <summary>D1.1 scale probe: read a generated drawing without opening it in the editor: texts containing ':' (scale
    /// labels), viewport custom scales, entity count and extents per layout.</summary>
    public static object ReadDwg(string relPath)
    {
        var o = Start("readdwg " + relPath);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var full = Path.Combine(Path.GetDirectoryName(doc.Name) ?? "", relPath.TrimStart('\\'));
        try
        {
            using var db = new Autodesk.AutoCAD.DatabaseServices.Database(false, true);
            db.ReadDwgFile(full, Autodesk.AutoCAD.DatabaseServices.FileOpenMode.OpenForReadAndAllShare, true, "");
            using var tr = db.TransactionManager.StartTransaction();
            var bt = (Autodesk.AutoCAD.DatabaseServices.BlockTable)tr.GetObject(db.BlockTableId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
            int k = 0;
            foreach (var btrId in bt)
            {
                var btr = (Autodesk.AutoCAD.DatabaseServices.BlockTableRecord)tr.GetObject(btrId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                if (!btr.IsLayout && !btr.Name.StartsWith("*")) continue;
                int n = 0;
                foreach (var eid in btr)
                {
                    n++;
                    var e = tr.GetObject(eid, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                    string txt = e switch { Autodesk.AutoCAD.DatabaseServices.MText m => m.Contents, Autodesk.AutoCAD.DatabaseServices.DBText t => t.TextString, _ => null };
                    if (txt != null && txt.Contains(':') && k < 80) Log(o, $"T{k++}_{btr.Name}", txt.Length > 120 ? txt[..120] : txt);
                    if (e is Autodesk.AutoCAD.DatabaseServices.Viewport vp && k < 40) Log(o, $"V{k++}_{btr.Name}", $"customScale={vp.CustomScale} w={vp.Width:F1} h={vp.Height:F1}");
                    if (e is Autodesk.AutoCAD.DatabaseServices.BlockReference br && k < 40) Log(o, $"B{k++}_{btr.Name}", $"{br.Name} scale={br.ScaleFactors.X}");
                    if (e is Autodesk.AutoCAD.DatabaseServices.BlockReference br2)
                        foreach (Autodesk.AutoCAD.DatabaseServices.ObjectId aid in br2.AttributeCollection)
                            if (tr.GetObject(aid, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead) is Autodesk.AutoCAD.DatabaseServices.AttributeReference ar && k < 80) Log(o, $"A{k++}_{br2.Name}_{ar.Tag}", ar.TextString);
                    if (k < 80 && e is not Autodesk.AutoCAD.DatabaseServices.BlockReference && e is not Autodesk.AutoCAD.DatabaseServices.Viewport) { string ext; try { var ge = ((Autodesk.AutoCAD.DatabaseServices.Entity)e).GeometricExtents; ext = $" ext=({ge.MinPoint.X:F1},{ge.MinPoint.Y:F1})-({ge.MaxPoint.X:F1},{ge.MaxPoint.Y:F1}) w={ge.MaxPoint.X - ge.MinPoint.X:F1}"; } catch { ext = ""; } Log(o, $"E{k++}_{btr.Name}", e.GetType().Name + " " + e.GetRXClass().Name + ext); }
                }
                Log(o, "N_" + btr.Name, n.ToString());
            }
            tr.Commit();
        }
        catch (Exception ex) { Log(o, "readdwg", Err(ex)); }
        return o;
    }

    /// <summary>Style-from-drawing feasibility (read only): open a detail DWG as a side database and inventory every
    /// block table record — entity counts by RX class / DXF name, xdata app names, extension-dictionary keys, and for
    /// AutoCAD dimensions the measurement and definition points. Writes nothing; no AS API calls on the entities.</summary>
    public static object Inventory(string fullPath, int sampleMax)
    {
        var o = Start("inventory " + fullPath);
        var res = new Dictionary<string, object> { ["file"] = fullPath };
        try
        {
            using var db = new Autodesk.AutoCAD.DatabaseServices.Database(false, true);
            db.ReadDwgFile(fullPath, Autodesk.AutoCAD.DatabaseServices.FileOpenMode.OpenForReadAndAllShare, true, "");
            using var tr = db.TransactionManager.StartTransaction();
            var bt = (Autodesk.AutoCAD.DatabaseServices.BlockTable)tr.GetObject(db.BlockTableId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
            var blocks = new List<object>();
            var samples = new Dictionary<string, List<object>>();
            foreach (var btrId in bt)
            {
                var btr = (Autodesk.AutoCAD.DatabaseServices.BlockTableRecord)tr.GetObject(btrId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                var counts = new Dictionary<string, int>();
                foreach (var eid in btr)
                {
                    var e = tr.GetObject(eid, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                    var cls = e.GetRXClass();
                    var key = cls.Name + "/" + cls.DxfName;
                    counts[key] = counts.TryGetValue(key, out var c) ? c + 1 : 1;
                    if (!samples.TryGetValue(key, out var sl)) samples[key] = sl = new List<object>();
                    if (sl.Count >= sampleMax) continue;
                    var s = new Dictionary<string, object> { ["handle"] = e.Handle.ToString(), ["block"] = btr.Name, ["managed"] = e.GetType().FullName };
                    try
                    {
                        var xd = e.XData;
                        if (xd != null)
                        {
                            var vals = xd.AsArray();
                            s["xdata"] = vals.Take(40).Select(v => $"{v.TypeCode}:{v.Value}").ToArray();
                            xd.Dispose();
                        }
                    }
                    catch (Exception ex) { s["xdataErr"] = ex.GetType().Name; }
                    try
                    {
                        if (!e.ExtensionDictionary.IsNull)
                        {
                            var dict = (Autodesk.AutoCAD.DatabaseServices.DBDictionary)tr.GetObject(e.ExtensionDictionary, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                            s["extDict"] = dict.Cast<Autodesk.AutoCAD.DatabaseServices.DBDictionaryEntry>().Select(d => d.Key + "=" + tr.GetObject(d.Value, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead).GetRXClass().Name).Take(20).ToArray();
                        }
                    }
                    catch (Exception ex) { s["extDictErr"] = ex.GetType().Name; }
                    if (e is Autodesk.AutoCAD.DatabaseServices.Dimension dim)
                    {
                        s["measurement"] = dim.Measurement; s["text"] = dim.DimensionText; s["style"] = dim.DimensionStyleName;
                        if (dim is Autodesk.AutoCAD.DatabaseServices.RotatedDimension rd) s["pts"] = $"{rd.XLine1Point} {rd.XLine2Point} rot={rd.Rotation:F3}";
                        if (dim is Autodesk.AutoCAD.DatabaseServices.AlignedDimension ad) s["pts"] = $"{ad.XLine1Point} {ad.XLine2Point}";
                    }
                    if (e is Autodesk.AutoCAD.DatabaseServices.BlockReference br) s["blockRef"] = br.Name;
                    if (e is Autodesk.AutoCAD.DatabaseServices.Entity en) { try { var ge = en.GeometricExtents; s["ext"] = $"({ge.MinPoint.X:F0},{ge.MinPoint.Y:F0})-({ge.MaxPoint.X:F0},{ge.MaxPoint.Y:F0})"; } catch { } s["layer"] = en.Layer; }
                    sl.Add(s);
                }
                if (counts.Count > 0) blocks.Add(new { name = btr.Name, layout = btr.IsLayout, anonymous = btr.IsAnonymous, counts });
            }
            res["blocks"] = blocks; res["samples"] = samples;
            tr.Commit();
        }
        catch (Exception ex) { res["error"] = Err(ex); }
        Log(o, "inventory", fullPath);
        return res;
    }

    /// <summary>D0b.2 queue a command line string (SendStringToExecute) — returns at once; caller polls files.</summary>
    public static object Cmd(string cmd)
    {
        var o = Start("cmd " + cmd);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        doc.SendStringToExecute(cmd, true, false, true);
        Log(o, "Q_queued", cmd);
        return o;
    }

    /// <summary>List every *.dwg under the model folder with time (no AS calls).</summary>
    public static object Files()
    {
        var o = new Dictionary<string, string>();
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        string dir = Path.GetDirectoryName(doc.Name) ?? "";
        foreach (var f in Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".dwl") && !f.EndsWith(".dwl2")).Take(60))
            o[f.Substring(dir.Length)] = File.GetLastWriteTime(f).ToString("HH:mm:ss") + " " + new FileInfo(f).Length;
        return o;
    }

    /// <summary>D0.1 run a drawing process on a fresh beam: KernelServices.RunDetailProcess(processKey, ids).
    /// processKey is the number in the Drawing Processes palette command (AstProcessesData.xml, e.g. "... Standard 1").
    /// Records state before / after, the Details folder content, and whether the call returns.</summary>
    public static object RunProcess(int processKey, bool makeBeam, string[] handles = null)
    {
        var o = Start("runprocess " + processKey);
        if (handles != null && handles.Length > 0) makeBeam = false;
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var ids = new List<AsObjectId>();
        string dir = Path.GetDirectoryName(doc.Name) ?? "";
        string[] Files() => Directory.Exists(dir) ? Directory.GetFiles(dir, "*.dwg", SearchOption.AllDirectories).Select(f => f.Substring(dir.Length)).OrderBy(f => f).ToArray() : Array.Empty<string>();
        var before = Files();
        Log(o, "R0_files_before", before.Length + ": " + string.Join(" ", before.Take(10)));
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            try
            {
                DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
                if (makeBeam)
                {
                    T("beam");
                    var b = new StraightBeam(SEC, new Point3d(0, 30000, 0), new Point3d(4000, 30000, 0), new Vector3d(0, 0, 1));
                    ids.Add(b.WriteToDb());
                    Log(o, "R1_beam", b.Handle);
                }
                else if (handles != null && handles.Length > 0)
                {
                    // only the given objects (e.g. one main part), so a test process does not detail the whole model
                    var want = new HashSet<string>(handles.Select(h => h.Trim()), StringComparer.OrdinalIgnoreCase);
                    foreach (var i in all) { var fo = DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal); if (fo != null && want.Contains(fo.Handle)) ids.Add(i); }
                    Log(o, "R1_handles", $"{ids.Count} of {want.Count} found");
                }
                else foreach (var i in all) if (DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal) is Beam) ids.Add(i);
                access.Commit();
            }
            catch (Exception ex) { Log(o, "R1_beam", Err(ex)); }
        }
        try { Log(o, "R2_state", $"numberingUpToDate={Autodesk.AdvanceSteel.Services.KernelServices.IsNumberingUpToDate()} modelWasSaved={Autodesk.AdvanceSteel.Services.KernelServices.ModelWasSaved()} ids={ids.Count}"); } catch (Exception ex) { Log(o, "R2_state", Err(ex)); }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            T("RunDetailProcess (no lock, no access)");
            Autodesk.AdvanceSteel.Services.KernelServices.RunDetailProcess(processKey, ids.ToArray());
            Log(o, "R3_run", $"returned after {sw.ElapsedMilliseconds} ms");
        }
        catch (Exception ex) { Log(o, "R3_run", $"{Err(ex)} after {sw.ElapsedMilliseconds} ms"); }
        var after = Files();
        Log(o, "R4_files_after", after.Length + ": " + string.Join(" ", after.Except(before).Take(10)));
        return o;
    }
}
#endif

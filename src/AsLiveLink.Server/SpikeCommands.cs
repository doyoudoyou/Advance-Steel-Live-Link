using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using Autodesk.AdvanceSteel.Profiles;

[assembly: CommandClass(typeof(AsLiveLink.Server.SpikeCommands))]

namespace AsLiveLink.Server;

public class SpikeCommands
{
    static string LogPath => Path.Combine(Path.GetTempPath(), "asll_spike.log");
    static void Log(string s) { File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss} {s}\n"); }

    static void CountEntities(Document doc, string tag)
    {
        using var tr = doc.Database.TransactionManager.StartTransaction();
        var bt = (Autodesk.AutoCAD.DatabaseServices.BlockTable)tr.GetObject(doc.Database.BlockTableId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
        var ms = (Autodesk.AutoCAD.DatabaseServices.BlockTableRecord)tr.GetObject(bt[Autodesk.AutoCAD.DatabaseServices.BlockTableRecord.ModelSpace], Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
        int n = 0;
        foreach (Autodesk.AutoCAD.DatabaseServices.ObjectId oid in ms)
        {
            n++;
            Log($"ENT[{tag}] class={oid.ObjectClass.Name} dxf={oid.ObjectClass.DxfName} handle={oid.Handle}");
        }
        Log($"ENT[{tag}] total={n}");
        tr.Commit();
    }

    [CommandMethod("ASLL_DIAG")]
    public void Diag()
    {
        try
        {
            string V(string k) { try { return Application.GetSystemVariable(k)?.ToString(); } catch (System.Exception e) { return "ERR:" + e.Message; } }
            Log($"DIAG product={V("PRODUCT")} program={V("PROGRAM")} acadDocs={Application.DocumentManager.Count} dwg={V("DWGNAME")}");
            var proc = System.Diagnostics.Process.GetCurrentProcess();
            Log("DIAG cmdline=" + Environment.CommandLine);
            Log("DIAG modules=" + string.Join(",", proc.Modules.Cast<System.Diagnostics.ProcessModule>().Select(m => m.ModuleName).Where(n => n.StartsWith("Ast", StringComparison.OrdinalIgnoreCase) || n.StartsWith("AS", StringComparison.Ordinal)).Distinct().Take(40)));
            try { Log("DIAG profile=" + Application.GetSystemVariable("CPROFILE")); } catch (System.Exception e) { Log("DIAG cprofile ERR " + e.Message); }
            try { var n = Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetAllDocuments()?.Count; Log($"DIAG asDocs={n}"); } catch (System.Exception e) { Log("DIAG asDocs ERR " + e.Message); }
            try { Log($"DIAG asCurNull={Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetCurrentDocument() == null}"); } catch (System.Exception e) { Log("DIAG asCur ERR " + e.Message); }
        }
        catch (System.Exception ex) { Log("DIAG FAIL " + ex.Message); }
    }

    static DateTime _armedAt; static int _idleRuns;
    [CommandMethod("ASLL_ARM")]
    public void Arm()
    {
        _armedAt = DateTime.Now; _idleRuns = 0;
        Application.Idle += OnIdle;
        Log("ARM registered");
    }
    static void OnIdle(object sender, EventArgs e)
    {
        if ((DateTime.Now - _armedAt).TotalSeconds < 20) return;
        Application.Idle -= OnIdle;
        var doc = Application.DocumentManager.MdiActiveDocument;
        try
        {
            var n = Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetAllDocuments()?.Count;
            var cur = Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetCurrentDocument();
            Log($"IDLE asDocs={n} curNull={cur == null} cmdnames='{Application.GetSystemVariable("CMDNAMES")}'");
        }
        catch (System.Exception ex) { Log("IDLE ERR " + ex.Message); }
        var mode = Environment.GetEnvironmentVariable("ASLL_MODE") ?? "create";
        var outPath = Environment.GetEnvironmentVariable("ASLL_OUT");
        if (mode == "tag")
            doc.SendStringToExecute("ASLL_TAG_CREATE ASLL_SAVE ", true, false, false);
        else if (mode == "tagverify")
            doc.SendStringToExecute("ASLL_TAG_VERIFY ASLL_EXIT ", true, false, false);
        else if (mode == "create")
            doc.SendStringToExecute("ASLL_SPIKE_BEAM ASLL_SAVE ", true, false, false);
        else
            doc.SendStringToExecute("ASLL_SPIKE_VERIFY ASLL_EXIT ", true, false, false);
    }

    [CommandMethod("ASLL_STATE")]
    public void State()
    {
        Log($"STATE dbmod={Application.GetSystemVariable("DBMOD")} cmdnames='{Application.GetSystemVariable("CMDNAMES")}'");
    }

    // Clean shutdown: QSAVE the disposable work copy, log state, then a normal QUIT command.
    [CommandMethod("ASLL_SAVE")]
    public void Save()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        doc.SendStringToExecute("_.QSAVE ASLL_STATE _.QUIT ", true, false, false);
    }

    [CommandMethod("ASLL_EXIT")]
    public void Exit()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        doc.SendStringToExecute("ASLL_STATE _.QUIT ", true, false, false);
    }

    static PipeServer _pipe;
    [CommandMethod("ASLL_PIPE_START")]
    public void PipeStart()
    {
        System.Threading.SynchronizationContext ctx = System.Threading.SynchronizationContext.Current;
        Log($"PIPE ctx={(ctx == null ? "null" : ctx.GetType().Name)} mainThread={Environment.CurrentManagedThreadId}");
        if (ctx == null) { Log("PIPE no SynchronizationContext - abort"); return; }
        var name = "AsLiveLink-" + Environment.ProcessId;
        if (_pipe != null)
        {
            // 2026-11-24 (HH Tools button pressed twice): keep the running server, just point the discovery file here again
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "asll_pipe.json"), System.Text.Json.JsonSerializer.Serialize(new { pid = Environment.ProcessId, pipe = name, protocol = 1 }));
            Log("PIPE already running " + name + "; discovery file refreshed");
            Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n[Live Link] The link is already running (" + name + ").");
            return;
        }
        _pipe = new PipeServer(name, ctx, Environment.CurrentManagedThreadId);
        Readiness.Attach();
        _pipe.Start();
        var info = System.Text.Json.JsonSerializer.Serialize(new { pid = Environment.ProcessId, pipe = name, protocol = 1 });
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "asll_pipe.json"), info);
        Log("PIPE started " + name);
    }

    const string XName = "ASLL_LINK";
    static byte[] Tag(string comp, int idx) => System.Text.Encoding.UTF8.GetBytes($"{{\"c\":\"{comp}\",\"i\":{idx}}}");

    // returns (objectId, comp, idx) for every AS object carrying our tag
    static List<(Autodesk.AdvanceSteel.CADLink.Database.ObjectId id, string comp, int idx)> FindTagged()
    {
        var res = new List<(Autodesk.AdvanceSteel.CADLink.Database.ObjectId, string, int)>();
        Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids;
        Autodesk.AdvanceSteel.CADAccess.DatabaseManager.GetModelObjectIds(out ids);
        foreach (var id in ids)
        {
            var fo = Autodesk.AdvanceSteel.CADAccess.DatabaseManager.Open(id, Autodesk.AdvanceSteel.CADAccess.FilerObject.eOpenMode.kNormal);
            if (fo == null) continue;
            var raw = fo.getXData(XName);
            if (raw == null || raw.Length == 0) continue;
            using var j = System.Text.Json.JsonDocument.Parse(raw);
            res.Add((id, j.RootElement.GetProperty("c").GetString(), j.RootElement.GetProperty("i").GetInt32()));
        }
        return res;
    }

    [CommandMethod("ASLL_TAG_CREATE")]
    public void TagCreate()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        try
        {
            string section = ProfilesManager.GetProfTypeAsDefault("B").Name;
            using (doc.LockDocument())
            using (var access = new Autodesk.AdvanceSteel.DocumentManagement.DocumentAccess())
            {
                int k = 0;
                foreach (var comp in new[] { "C1", "C1", "C1", "C2", "C2" })
                {
                    int idx = comp == "C1" ? k : k - 3;
                    var b = new StraightBeam(section, new Point3d(0, k * 1000, 0), new Point3d(3000, k * 1000, 0), new Vector3d(0, 0, 1));
                    var wid = b.WriteToDb();
                    b.setXData(XName, Tag(comp, idx));
                    b.markChanged(false);
                    b.WriteToDb();
                    Log($"TAG created comp={comp} idx={idx} handle={b.Handle} idNull={wid.IsNull()}");
                    k++;
                }
                access.Commit();
            }
            using (var access = new Autodesk.AdvanceSteel.DocumentManagement.DocumentAccess())
            {
                var all = FindTagged();
                Log("TAG found after create: " + string.Join(";", all.Select(a => $"{a.comp}/{a.idx}")));
                var c1 = all.Where(a => a.comp == "C1").ToList();
                foreach (var a in c1)
                {
                    var fo = Autodesk.AdvanceSteel.CADAccess.DatabaseManager.Open(a.id, Autodesk.AdvanceSteel.CADAccess.FilerObject.eOpenMode.kNormal);
                    fo.DelFromDb();
                }
                access.Commit();
                Log($"TAG deleted C1 count={c1.Count}");
            }
            using (var access = new Autodesk.AdvanceSteel.DocumentManagement.DocumentAccess(null, true))
            {
                var after = FindTagged();
                Log("TAG found after delete: " + string.Join(";", after.Select(a => $"{a.comp}/{a.idx}")));
            }
            CountEntities(doc, "after-delete");
        }
        catch (System.Exception ex) { Log("TAG FAIL " + ex); }
    }

    [CommandMethod("ASLL_TAG_VERIFY")]
    public void TagVerify()
    {
        try
        {
            using (var access = new Autodesk.AdvanceSteel.DocumentManagement.DocumentAccess(null, true))
            {
                var all = FindTagged();
                Log("TAGV reopened: " + string.Join(";", all.Select(a => $"{a.comp}/{a.idx}")));
            }
            CountEntities(Application.DocumentManager.MdiActiveDocument, "tagv");
        }
        catch (System.Exception ex) { Log("TAGV FAIL " + ex); }
    }

    [CommandMethod("ASLL_PING")]
    public void Ping()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        Log($"PING doc={doc?.Name} runtime={Environment.Version}");
        doc?.Editor.WriteMessage($"\nASLL ok (.NET {Environment.Version})\n");
    }

    // Phase 0.2: create one native StraightBeam in the active (disposable) DWG.
    [CommandMethod("ASLL_SPIKE_BEAM")]
    public void SpikeBeam()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        try
        {
            Log($"BEAM start doc={doc.Name}");
            ProfileName pn = ProfilesManager.GetProfTypeAsDefault("B");
            Log($"default profile for B: {pn?.Name}");
            string section = pn?.Name;
            var asDoc = Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetCurrentDocument();
            var asDb = Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetCurrentDatabase();
            Log($"asDoc null={asDoc == null} asDb null={asDb == null} cmdnames='{Application.GetSystemVariable("CMDNAMES")}' dbmod={Application.GetSystemVariable("DBMOD")}");
            using (doc.LockDocument())
            using (var access = new Autodesk.AdvanceSteel.DocumentManagement.DocumentAccess(Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetCurrentDocument()))
            {
                var inDoc = Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetCurrentDocument();
                var inDb = Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetCurrentDatabase();
                Log($"inside access: doc null={inDoc == null} db null={inDb == null} alldocs={Autodesk.AdvanceSteel.DocumentManagement.DocumentManager.GetAllDocuments()?.Count}");
                Log("modules: " + string.Join(",", System.AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name).Where(n => n.StartsWith("AS") || n.Contains("Graitec"))));
                var beam = new StraightBeam(section, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1));
                var pt = ProfilesManager.GetProfileType(new ProfileName(section));
                Log($"profileType null={pt == null} type={pt?.GetType().Name}");
                var wid = beam.WriteToDb();
                Log($"BEAM written type={beam.Type()} handle='{beam.Handle}' asid={beam.ASId} idNull={wid == null} idStr={wid} widNull={wid.IsNull()} widHandle={wid.Handle}");
                Log($"beam sys len={beam.SysLength} profName={beam.ProfName} sect={beam.ProfSectionName}");
                access.Commit();
            }
            CountEntities(doc, "after-commit");
            doc.Editor.WriteMessage("\nASLL beam done\n");
        }
        catch (System.Exception ex)
        {
            Log("BEAM FAIL " + ex);
            doc?.Editor.WriteMessage("\nASLL beam failed, see log\n");
        }
    }

    [CommandMethod("ASLL_SPIKE_VERIFY")]
    public void SpikeVerify()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        try
        {
            Log($"VERIFY pre dbmod={Application.GetSystemVariable("DBMOD")}");
            CountEntities(doc, "verify");
            Log($"VERIFY after-count dbmod={Application.GetSystemVariable("DBMOD")}");
            using (var da = new Autodesk.AdvanceSteel.DocumentManagement.DocumentAccess(null, true))
            {
                Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids;
                Autodesk.AdvanceSteel.CADAccess.DatabaseManager.GetModelObjectIds(out ids);
                Log($"VERIFY doc={doc.Name} asModelObjects={ids.Length} dbmod={Application.GetSystemVariable("DBMOD")}");
                foreach (var id in ids)
                {
                    var fo = Autodesk.AdvanceSteel.CADAccess.DatabaseManager.Open(id, Autodesk.AdvanceSteel.CADAccess.FilerObject.eOpenMode.kNormal);
                    Log($"VERIFY obj null={fo == null} id={id.Handle} type={fo?.GetType().FullName} handle={fo?.Handle} sect={(fo as Autodesk.AdvanceSteel.Modelling.Beam)?.ProfSectionName} stype={(fo as Autodesk.AdvanceSteel.Modelling.Beam)?.ProfSectionType} prof={(fo as Autodesk.AdvanceSteel.Modelling.Beam)?.ProfName} len={(fo as Autodesk.AdvanceSteel.Modelling.Beam)?.SysLength}");
                }
            }
        }
        catch (System.Exception ex) { Log("VERIFY FAIL " + ex); }
    }
}

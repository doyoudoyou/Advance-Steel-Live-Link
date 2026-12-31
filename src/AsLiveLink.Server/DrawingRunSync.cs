using System.Text.RegularExpressions;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Drawing Link D3: run an Advance Steel drawing process from GH (probes D0b / D1).
/// Order: save the model -> number (EqualParts, main parts optional) -> KernelServices.RunDetailProcess(key, ids) ->
/// list the new DWG files in &lt;model&gt;\Details. Numbering parameters changed for the run are restored afterwards.
/// Never deletes drawings. Re-running makes new drawings (AS behaviour), the caller decides when to run.</summary>
public static class DrawingRunSync
{
    public record Proc(string Category, string Description, int Key);
    static List<Proc> catalog; static string catalogFile; static DateTime catalogStamp;

    /// <summary>Processes of the "Standard" and "User" groups of the AS Drawing Processes palette (user-made processes live in User) (AstProcessesData.xml). The number in
    /// its command "_AstM4CommDetailingProc_ Standard n" is the key for RunDetailProcess (D0b.3).</summary>
    public static List<Proc> Catalog()
    {
        // Re-read when the palette file changes: processes made in the Drawing Process Manager while AS is open show up.
        if (catalog != null && catalogFile != null && File.Exists(catalogFile) && File.GetLastWriteTimeUtc(catalogFile) == catalogStamp) return catalog;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "Advance Steel 2027");
        var res = new List<Proc>();
        foreach (var dir in Directory.Exists(root) ? Directory.GetDirectories(root).OrderBy(d => d) : Enumerable.Empty<string>())
        {
            // AS reads the user copy (astprocessesdata_User.xml) when it exists; fall back to the shipped AstProcessesData.xml.
            var tb = Path.Combine(dir, "Steel", "Support", "Toolbars");
            var f = new[] { "astprocessesdata_User.xml", "AstProcessesData.xml" }.Select(n => Path.Combine(tb, n)).FirstOrDefault(File.Exists);
            if (f == null) continue;
            var s = File.ReadAllText(f);
            foreach (Match cat in Regex.Matches(s, @"<PaletteCategory>\s*<Name>([^<]*)</Name>(.*?)</PaletteCategory>", RegexOptions.Singleline))
                foreach (Match it in Regex.Matches(cat.Groups[2].Value, @"<Description>([^<]*)</Description>.*?<Command>[^<]*_AstM4CommDetailingProc_\s+(?:Standard|User)\s+(\d+)\s*</Command>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
                {
                    var p = new Proc(System.Net.WebUtility.HtmlDecode(cat.Groups[1].Value.Trim()), System.Net.WebUtility.HtmlDecode(it.Groups[1].Value.Trim()), int.Parse(it.Groups[2].Value));
                    if (res.All(x => x.Key != p.Key)) res.Add(p);
                }
            catalogFile = f; catalogStamp = File.GetLastWriteTimeUtc(f); break;
        }
        return catalog = res;
    }

    public static object List() => new { file = Catalog().Count > 0 ? catalogFile : null, processes = Catalog().Select(p => new { category = p.Category, description = p.Description, key = p.Key }) };

    static string Norm(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim().ToLowerInvariant();

    public static (int key, string name) Resolve(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new RpcException(ErrorCodes.Rejected, "process is empty");
        if (int.TryParse(text.Trim(), out int k))
        {
            var hit = Catalog().FirstOrDefault(p => p.Key == k);
            if (hit == null && Catalog().Count > 0) throw new RpcException(ErrorCodes.Rejected, $"process number {k} is not in the Drawing Processes palette (see Drawing.ProcessList)");
            return (k, hit?.Description);
        }
        var c = Catalog().Where(p => Norm(p.Description) == Norm(text) || Norm(p.Category + "/" + p.Description) == Norm(text)).ToList();
        if (c.Count == 1) return (c[0].Key, c[0].Description);
        if (c.Count > 1) throw new RpcException(ErrorCodes.Rejected, $"process '{text}' is ambiguous ({string.Join(", ", c.Select(p => $"{p.Category}/{p.Description} = {p.Key}"))}); give the number");
        throw new RpcException(ErrorCodes.Rejected, $"unknown process '{text}' (see Drawing.ProcessList, or give its number)");
    }

    static string[] Dwgs(string dir) => Directory.Exists(dir) ? Directory.GetFiles(dir, "*.dwg", SearchOption.TopDirectoryOnly) : Array.Empty<string>();

    public static object Run(string process, string[] handles, bool number, bool mainParts, bool save)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        var (key, name) = Resolve(process);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        if (string.IsNullOrEmpty(doc.Name) || !Path.IsPathRooted(doc.Name) || !File.Exists(doc.Name))
            throw new RpcException(ErrorCodes.Rejected, "the model has never been saved to a file: save it once in AS (drawings are written next to it)");
        var ids = new List<AsObjectId>(); var missing = new List<string>();
        var want = (handles ?? Array.Empty<string>()).Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).ToList();
        using (var access = new DocumentAccess(null, true))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] all);
            var byH = all.GroupBy(i => i.Handle, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (var h in want) if (byH.TryGetValue(h, out var id)) ids.Add(id); else missing.Add(h);
        }
        if (missing.Count > 0) throw new RpcException(ErrorCodes.Rejected, $"not in the model: {string.Join(", ", missing)} (nothing was run)");

        var steps = new List<string>();
        if (save)
        {
            using (doc.LockDocument()) doc.Database.SaveAs(doc.Name, true, Autodesk.AutoCAD.DatabaseServices.DwgVersion.Current, doc.Database.SecurityParameters);
            steps.Add("saved");
        }
        if (number)
        {
            var p = Autodesk.AdvanceSteel.Services.EqualPartsParameters.GetCurrentParameters();
            bool oldMp = p.DetectMainParts, oldSp = p.DetectSingleParts, oldMany = p.ShowWarningForTooManyObjects;
            try
            {
                p.DetectSingleParts = true; p.DetectMainParts = mainParts || oldMp; p.ShowWarningForTooManyObjects = false; p.SetAsCurrent();
                using (doc.LockDocument())
                using (var access = new DocumentAccess())
                {
                    Autodesk.AdvanceSteel.Services.EqualParts.RunEqualPartsDetection(out _, out _, out _);
                    access.Commit();
                }
                steps.Add(mainParts ? "numbered (single + main parts)" : "numbered (single parts)");
            }
            finally
            {
                var q = Autodesk.AdvanceSteel.Services.EqualPartsParameters.GetCurrentParameters();
                q.DetectMainParts = oldMp; q.DetectSingleParts = oldSp; q.ShowWarningForTooManyObjects = oldMany; q.SetAsCurrent();
            }
        }
        string dir = Path.Combine(Path.GetDirectoryName(doc.Name) ?? "", Path.GetFileNameWithoutExtension(doc.Name) ?? "", "Details");
        var before = Dwgs(dir).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Autodesk.AdvanceSteel.Services.KernelServices.RunDetailProcess(key, ids.ToArray());
        steps.Add($"process {key} returned after {sw.ElapsedMilliseconds} ms");
        var created = Dwgs(dir).Where(f => !before.Contains(f)).OrderBy(f => f).ToArray();
        SpikeLog.Write($"TRACE drawing.run {key} ids={ids.Count} new={created.Length}");
        string record = null;
        try { record = WriteRunRecord(doc.Name, key, name, want, created, steps); steps.Add("run record " + record); }
        catch (Exception ex) { steps.Add("run record not written: " + ex.Message); }
        return new { process = key, processName = name, objects = ids.Count, drawings = created, existingBefore = before.Count, detailsFolder = dir, steps, runRecord = record };
    }

    static string Sha256(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs)).ToLowerInvariant();
    }

    /// <summary>D4: hand-off record for a downstream drawing-package tool. Each drawing uses the same fields as its planner's record_file()
    /// (role, kind, path, bytes, mtime_ns, sha256, suffix, mark, detected_marks), role = detail_drawings; plus a
    /// `sources` fragment to paste into a steel-drawing-package manifest. Written to &lt;model&gt;\ASLL_runs\.</summary>
    static string WriteRunRecord(string model, int key, string name, List<string> handles, string[] created, List<string> steps)
    {
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        object Rec(string p)
        {
            var fi = new FileInfo(p);
            return new Dictionary<string, object>
            {
                ["role"] = "detail_drawings", ["kind"] = "file", ["path"] = fi.FullName, ["bytes"] = fi.Length,
                ["mtime_ns"] = (fi.LastWriteTimeUtc - epoch).Ticks * 100, ["sha256"] = Sha256(fi.FullName),
                ["suffix"] = fi.Extension.ToLowerInvariant(), ["mark"] = null, ["detected_marks"] = Array.Empty<string>()
            };
        }
        var mfi = new FileInfo(model);
        var rec = new Dictionary<string, object>
        {
            ["schema"] = "asll.drawing_run.v1",
            ["created_utc"] = DateTime.UtcNow.ToString("o"),
            ["plugin_version"] = typeof(DrawingRunSync).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false).OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion,
            ["model"] = new Dictionary<string, object> { ["path"] = mfi.FullName, ["bytes"] = mfi.Length, ["sha256"] = Sha256(mfi.FullName) },
            ["process"] = new Dictionary<string, object> { ["key"] = key, ["description"] = name },
            ["objects"] = handles,
            ["steps"] = steps.ToArray(),
            ["drawings"] = created.Select(Rec).ToArray(),
            ["manifest_fragment"] = new Dictionary<string, object> { ["sources"] = new Dictionary<string, object> { ["detail_source_dwgs"] = created.Select(p => Path.GetFullPath(p)).ToArray() } },
            ["note"] = "AS file names do not carry GA-### marks; the planner reports mark_not_detected (warning) until frame_apply renumbers them."
        };
        var dir = Path.Combine(Path.GetDirectoryName(model) ?? "", Path.GetFileNameWithoutExtension(model) ?? "", "ASLL_runs");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-process{key}.json");
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(rec, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        File.Move(tmp, path);
        return path;
    }
}

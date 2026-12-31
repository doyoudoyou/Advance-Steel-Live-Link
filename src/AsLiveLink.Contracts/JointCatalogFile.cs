using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace AsLiveLink.Contracts
{
    /// <summary>One joint of the Advance Steel Connection Vault palette.</summary>
    public class JointCatalogEntry
    {
        public string Rule { get; set; }
        public string Description { get; set; }
        public string Category { get; set; }
        public string Selection { get; set; }
        public string Region { get; set; }
    }

    /// <summary>Reads the Connection Vault palette (ConnectionVaultData.xml, user copy first) of Advance Steel 2027.
    /// Shared by the AS server (Joint.Catalog, validation) and the GH plugin (Joint.List drop-down, works without AS).
    /// Only "_AstM4CrConByVb_ rule" commands; first occurrence of a rule wins; GBR first, then other regions.</summary>
    public static class JointCatalogFile
    {
        static List<JointCatalogEntry> cache; static string cacheKey;
        static readonly object Gate = new object();

        public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "Advance Steel 2027");

        public static List<JointCatalogEntry> Read()
        {
            lock (Gate)
            {
                var files = new List<KeyValuePair<string, string>>();
                if (Directory.Exists(Root))
                    foreach (var dir in Directory.GetDirectories(Root).OrderBy(d => Path.GetFileName(d) == "GBR" ? 0 : 1).ThenBy(d => d))
                    {
                        var tb = Path.Combine(dir, "Steel", "Support", "Toolbars");
                        var f = new[] { "connectionvaultdata_User.xml", "ConnectionVaultData.xml" }.Select(n => Path.Combine(tb, n)).FirstOrDefault(File.Exists);
                        if (f != null) files.Add(new KeyValuePair<string, string>(Path.GetFileName(dir), f));
                    }
                var key = string.Join("|", files.Select(x => x.Value + "@" + File.GetLastWriteTimeUtc(x.Value).Ticks));
                if (cache != null && key == cacheKey) return cache;
                var res = new List<JointCatalogEntry>();
                foreach (var rf in files)
                {
                    var s = File.ReadAllText(rf.Value);
                    foreach (Match cat in Regex.Matches(s, @"<PaletteCategory>\s*<Name>([^<]*)</Name>(.*?)</PaletteCategory>", RegexOptions.Singleline))
                        foreach (Match it in Regex.Matches(cat.Groups[2].Value, @"<PaletteItem>(.*?)</PaletteItem>", RegexOptions.Singleline))
                        {
                            var body = it.Groups[1].Value;
                            var cmd = Regex.Match(body, @"<Command>[^<]*_AstM4CrConByVb_\s+(\S+?)\s*</Command>");
                            if (!cmd.Success) continue;
                            var rule = WebUtility.HtmlDecode(cmd.Groups[1].Value);
                            if (res.Any(e => e.Rule == rule)) continue;
                            var desc = WebUtility.HtmlDecode(Regex.Match(body, @"<Description>([^<]*)</Description>").Groups[1].Value.Trim());
                            var sel = Regex.Match(WebUtility.HtmlDecode(Regex.Match(body, @"<PreviewText>([^<]*)</PreviewText>", RegexOptions.Singleline).Groups[1].Value), @"Selection order:\s*(.+)");
                            res.Add(new JointCatalogEntry
                            {
                                Rule = rule, Description = desc, Category = WebUtility.HtmlDecode(cat.Groups[1].Value.Trim()),
                                Selection = sel.Success ? sel.Groups[1].Value.Trim() : "", Region = rf.Key
                            });
                        }
                }
                // "Cut at object" is only on the Features tool palette (AstPaletteData.xml: _AstM4CrConByVB_ FitterJoint),
                // not in the Connection Vault; same selection order as Mitre (FitterJoint2). Live Link builds it like a joint.
                if (res.Count > 0 && !res.Any(e => e.Rule == "FitterJoint"))
                    res.Add(new JointCatalogEntry { Rule = "FitterJoint", Description = "Cut at object", Category = "Miscellaneous", Selection = "1. Beam to cut against, 2. Beam to cut", Region = "Features palette" });
                cacheKey = key;
                return cache = res;
            }
        }
    }
}

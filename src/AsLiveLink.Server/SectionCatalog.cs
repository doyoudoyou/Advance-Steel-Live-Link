using System.Data.SqlClient;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.Profiles;

namespace AsLiveLink.Server;

/// <summary>Section.List (Phase 4.9): the section catalog of the AstorProfiles database Advance Steel itself uses
/// (LocalDB instance AdvanceSteel2027, already attached by AS). Read-only SELECTs only; never attaches a database.
/// Section string = ProfileMasterTable.TypeNameText + "#@§@#" + section table SectionName (the form beams.sync expects).
/// Rows named "zzz..." (AS placeholders / obsolete tables) are skipped.</summary>
public static class SectionCatalog
{
    public record Type(string Name, string Run, string Shape, string Table);
    public record Size(string Section, string Display);

    static List<Type> types; static string db;
    static readonly Dictionary<string, List<Size>> sizes = new(StringComparer.Ordinal);
    const string Sep = "#@§@#";

    static SqlConnection Open()
    {
        var c = new SqlConnection(@"Server=(localdb)\AdvanceSteel2027;Integrated Security=true;Connect Timeout=10");
        c.Open(); return c;
    }

    /// <summary>Active Advance Steel content region (GBR, USA, ...): HKCU ...\ACAD-A126:409\ProductSpecific\Content "Current".
    /// Seen in practice: GBR active while LocalDB has both USA and GBR AstorProfiles attached (USA listed first).</summary>
    public static string Region()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Autodesk\AutoCAD\R26.0\ACAD-A126:409\ProductSpecific\Content");
            return (k?.GetValue("Current") as string)?.Trim();
        }
        catch { return null; }
    }

    /// <summary>The attached AstorProfiles database of the active region; fails closed when it is not attached.</summary>
    static string Db(SqlConnection c)
    {
        if (db != null) return db;
        var cands = new List<string>();
        using (var cmd = new SqlCommand("SELECT name FROM sys.databases WHERE name LIKE '%ASTORPROFILES.MDF'", c))
        using (var r = cmd.ExecuteReader()) while (r.Read()) cands.Add(r.GetString(0));
        if (cands.Count == 0) throw new RpcException(ErrorCodes.NotReady, "the Advance Steel profile database (AstorProfiles) is not attached in LocalDB AdvanceSteel2027");
        var reg = Region();
        if (string.IsNullOrEmpty(reg)) throw new RpcException(ErrorCodes.NotReady, "could not read the active Advance Steel region from the registry");
        var hit = cands.Where(n => n.IndexOf("\\ADVANCE STEEL 2027\\" + reg + "\\", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        if (hit.Count != 1) throw new RpcException(ErrorCodes.NotReady, $"region {reg}: found {hit.Count} attached AstorProfiles databases ({string.Join("; ", cands)})");
        return db = hit[0];
    }

    static string Q(string name) => "[" + name.Replace("]", "]]") + "]";

    public static List<Type> Types()
    {
        if (types != null) return types;
        using var c = Open();
        var d = Db(c);
        var res = new List<Type>();
        using (var cmd = new SqlCommand($"SELECT TypeNameText, RunName, SubTypeName, TableName FROM {Q(d)}.dbo.ProfileMasterTable WHERE TypeNameText IS NOT NULL ORDER BY RunName", c))
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                var t = new Type(r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? "" : r.GetString(3));
                if (t.Name.StartsWith("zzz", StringComparison.OrdinalIgnoreCase) || t.Run.StartsWith("zzz", StringComparison.OrdinalIgnoreCase) || t.Table.StartsWith("zzz", StringComparison.OrdinalIgnoreCase)) continue;
                res.Add(t);
            }
        return types = res;
    }

    public static List<Size> Sizes(string typeName)
    {
        if (sizes.TryGetValue(typeName, out var cached)) return cached;
        var t = Types().FirstOrDefault(x => x.Name == typeName) ?? throw new RpcException(ErrorCodes.Rejected, $"unknown section type '{typeName}' (see Section.List types)");
        using var c = Open();
        var d = Db(c);
        bool hasSort, hasStd;
        using (var cmd = new SqlCommand($"SELECT COLUMN_NAME FROM {Q(d)}.INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = @t", c))
        {
            cmd.Parameters.AddWithValue("@t", t.Table);
            var cols = new List<string>(); using var r = cmd.ExecuteReader(); while (r.Read()) cols.Add(r.GetString(0));
            if (!cols.Contains("SectionName")) throw new RpcException(ErrorCodes.Rejected, $"section table {t.Table} has no SectionName column");
            hasSort = cols.Contains("SortOrder"); hasStd = cols.Contains("StandardName");
        }
        var res = new List<Size>();
        var order = hasSort ? "SortOrder, SectionName" : "SectionName";
        using (var cmd = new SqlCommand($"SELECT SectionName{(hasStd ? ", StandardName" : "")} FROM {Q(d)}.dbo.{Q(t.Table)} ORDER BY {order}", c))
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                if (r.IsDBNull(0)) continue;
                var s = r.GetString(0);
                if (s.StartsWith("zzz", StringComparison.OrdinalIgnoreCase)) continue;
                var disp = hasStd && !r.IsDBNull(1) ? r.GetString(1) : s;
                res.Add(new Size(typeName + Sep + s, disp));
            }
        sizes[typeName] = res;
        return res;
    }

    /// <summary>The section string AS uses for new beams (GetProfTypeAsDefault("B")).</summary>
    public static string Default() { try { return ProfilesManager.GetProfTypeAsDefault("B")?.Name; } catch { return null; } }

    public static object List(string type, string filter)
    {
        if (string.IsNullOrWhiteSpace(type))
            return new { database = DbName(), region = Region(), @default = Default(), types = Types().Where(t => Match(filter, t.Name, t.Run, t.Shape)).Select(t => new { name = t.Name, run = t.Run, shape = t.Shape }) };
        return new { database = DbName(), type, sections = Sizes(type).Where(s => Match(filter, s.Section, s.Display)).Select(s => new { section = s.Section, display = s.Display }) };
    }

    static string DbName() { using var c = Open(); return Db(c); }

    // ---- 2026-11-22 Property lists: Material / Coating / ModelRole tables of AstorBase (same LocalDB, same region rule)
    static string baseDb;
    static readonly Dictionary<string, List<(string key, string run)>> catalogs = new(StringComparer.OrdinalIgnoreCase);
    static string BaseDb(SqlConnection c)
    {
        if (baseDb != null) return baseDb;
        var reg = Region();
        if (string.IsNullOrEmpty(reg)) throw new RpcException(ErrorCodes.NotReady, "could not read the active Advance Steel region from the registry");
        var cands = new List<string>();
        using (var cmd = new SqlCommand("SELECT name FROM sys.databases WHERE name LIKE '%ASTORBASE.MDF'", c))
        using (var r = cmd.ExecuteReader()) while (r.Read()) cands.Add(r.GetString(0));
        var hit = cands.Where(n => n.IndexOf("\\ADVANCE STEEL 2027\\" + reg + "\\", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        if (hit.Count != 1) throw new RpcException(ErrorCodes.NotReady, $"region {reg}: found {hit.Count} attached AstorBase databases");
        return baseDb = hit[0];
    }

    /// <summary>kind = material | coating | role. Key = value AS stores; run = display name. "-" (None) is listed first.</summary>
    public static object Catalog(string kind)
    {
        var table = (kind ?? "").ToLowerInvariant() switch { "material" => "Material", "coating" => "Coating", "role" => "ModelRole", _ => throw new RpcException(ErrorCodes.InvalidParams, "kind must be material, coating or role") };
        if (!catalogs.TryGetValue(table, out var list))
        {
            using var c = Open();
            var d = BaseDb(c);
            list = new List<(string, string)>();
            using (var cmd = new SqlCommand($"SELECT [Key], RunName FROM {Q(d)}.dbo.{Q(table)} ORDER BY CASE WHEN [Key] = '-' THEN 0 ELSE 1 END, [Key]", c))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) if (!r.IsDBNull(0)) list.Add((r.GetString(0), r.IsDBNull(1) ? r.GetString(0) : r.GetString(1)));
            catalogs[table] = list;
        }
        return new { database = baseDb, region = Region(), kind, items = list.Select(x => new { key = x.key, display = x.run }) };
    }
    /// <summary>1.0: Material / Coating / Role values must exist in the region's AstorBase table (AS itself stores any text;
    /// an unknown Role is stored as "-"). Exact key match. Empty and "-" are allowed. Returns null when OK.
    /// If the catalog cannot be read (LocalDB not attached), the check is skipped and logged, so writes still work.</summary>
    public static string CheckValue(string prop, string value)
    {
        var kind = prop.Equals("Material", StringComparison.OrdinalIgnoreCase) ? "material" : prop.Equals("Coating", StringComparison.OrdinalIgnoreCase) ? "coating" : prop.Equals("Role", StringComparison.OrdinalIgnoreCase) ? "role" : null;
        if (kind == null || string.IsNullOrEmpty(value) || value == "-") return null;
        List<(string key, string run)> list;
        try { Catalog(kind); list = catalogs[kind == "role" ? "ModelRole" : kind == "material" ? "Material" : "Coating"]; }
        catch (Exception ex) { SpikeLog.Write($"PROPS check {prop} skipped: {ex.Message}"); return null; }
        // 2026-12-07: some AstorBase keys carry a trailing space (GBR: 27 JIS grades, e.g. 'SN400B '); a value that matches
        // a key apart from surrounding spaces is accepted and written as the exact key (Canonical)
        if (list.Any(x => x.key == value || x.key.Trim() == value.Trim())) return null;
        var ci = list.FirstOrDefault(x => string.Equals(x.key, value, StringComparison.OrdinalIgnoreCase) || string.Equals(x.run, value, StringComparison.OrdinalIgnoreCase));
        var hint = ci.key != null ? $"did you mean '{ci.key}'?" : $"use {(kind == "role" ? "ModelRole" : kind == "material" ? "Material" : "Coating")}.List for the {list.Count} values of region {Region()}";
        return $"{prop} '{value}' is not in the Advance Steel {kind} list ({hint})";
    }
    /// <summary>The exact catalog key for a Material / Coating / Role value that matches it apart from surrounding
    /// spaces (AstorBase 'SN400B ' for 'SN400B'); any other value is returned unchanged.</summary>
    public static string Canonical(string prop, string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        var table = prop.Equals("Material", StringComparison.OrdinalIgnoreCase) ? "Material" : prop.Equals("Coating", StringComparison.OrdinalIgnoreCase) ? "Coating" : prop.Equals("Role", StringComparison.OrdinalIgnoreCase) ? "ModelRole" : null;
        if (table == null) return value;
        try { Catalog(table == "ModelRole" ? "role" : table.ToLowerInvariant()); } catch { return value; }
        if (!catalogs.TryGetValue(table, out var list) || list.Any(x => x.key == value)) return value;
        var hit = list.FirstOrDefault(x => x.key.Trim() == value.Trim());
        return hit.key ?? value;
    }
    static bool Match(string f, params string[] xs) => string.IsNullOrWhiteSpace(f) || xs.Any(x => x != null && x.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
}

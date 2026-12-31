using System.Data.SqlClient;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Phase 4.12: modify EXISTING bolts / anchors / welds in place .
/// Field groups: "bolt" (diameter, standard, grade, assembly, holeTolerance), "layout" (rect nx ny dx dy / circle count radius),
/// "anchor" (diameter, length, standard, grade), "weld" (thicknessUpper/Lower, typeUpper/Lower, mainText, doubleText, prefix).
/// AS accepts wrong standards / grades / sets / diameters silently, so a bolt must match a row of the region's ASTORBASE
/// ScrewNew table (Standard, Set, Material = grade, Diameter); anchors must keep a part name (3.13). Layout changes move the
/// bolts but not the holes, so the bolt is disconnected and connected again, every bolt must stay on every part, and each
/// part's hole count must change by the bolt count change.
/// Ownership as PlateModSync: XData "ASLL_CMOD" per field (component, original full snapshot, applied keys); delete restores,
/// Bake keeps.</summary>
public static class ConnModSync
{
    const string X = "ASLL_CMOD";
    record Held(string Comp, Dictionary<string, string> Orig, Dictionary<string, string> Applied);
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static readonly Dictionary<string, string[]> Keys = new()
    {
        ["bolt"] = new[] { "standard", "assembly", "grade", "diameter", "holeTolerance" },
        ["layout"] = new[] { "nx", "ny", "dx", "dy", "count", "radius" },
        ["anchor"] = new[] { "standard", "grade", "diameter", "length" },
        ["weld"] = new[] { "thicknessUpper", "thicknessLower", "typeUpper", "typeLower", "mainText", "doubleText", "prefix" },
    };
    static readonly HashSet<string> NumKeys = new() { "diameter", "holeTolerance", "nx", "ny", "dx", "dy", "count", "radius", "length", "thicknessUpper", "thicknessLower" };

    // ---------------- XData
    static Dictionary<string, Held> Read(FilerObject a)
    {
        var d = new Dictionary<string, Held>();
        byte[] raw = null; try { raw = a.getXData(X); } catch { }
        if (raw == null || raw.Length == 0) return d;
        try
        {
            using var j = JsonDocument.Parse(raw);
            foreach (var p in j.RootElement.EnumerateObject())
                d[p.Name] = new Held(p.Value.GetProperty("c").GetString(),
                    JsonSerializer.Deserialize<Dictionary<string, string>>(p.Value.GetProperty("o").GetRawText()),
                    JsonSerializer.Deserialize<Dictionary<string, string>>(p.Value.GetProperty("a").GetRawText()));
        }
        catch { }
        return d;
    }
    static void Write(FilerObject a, Dictionary<string, Held> d)
    {
        if (d.Count == 0) { try { a.removeXData(X); } catch { } return; }
        a.setXData(X, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(d.ToDictionary(k => k.Key, k => (object)new { c = k.Value.Comp, o = k.Value.Orig, a = k.Value.Applied }))));
    }

    static string N(double v) => v.ToString("R", Inv);
    static double D(string s) => double.Parse(s, Inv);

    // ---------------- read / apply one field group
    static bool Fits(FilerObject fo, string field) => field switch
    {
        "bolt" => fo is ScrewBoltPattern and not AnchorPattern,
        "layout" => fo is CountableScrewBoltPattern or CircleScrewBoltPattern,
        "anchor" => fo is AnchorPattern,
        "weld" => fo is WeldPattern,
        _ => false
    };

    static string What(string field) => field switch { "bolt" => "a bolt pattern", "layout" => "a rectangular or circular bolt pattern", "anchor" => "an anchor pattern", _ => "a weld point or weld line" };

    public static Dictionary<string, string> Snapshot(FilerObject fo, string field)
    {
        var d = new Dictionary<string, string>();
        switch (field)
        {
            case "bolt":
            {
                var b = (ScrewBoltPattern)fo;
                d["standard"] = b.Standard; d["assembly"] = b.BoltAssembly; d["grade"] = b.Grade; d["diameter"] = N(b.ScrewDiameter); d["holeTolerance"] = N(b.HoleTolerance);
                break;
            }
            case "layout":
                if (fo is CountableScrewBoltPattern r) { d["nx"] = r.Nx.ToString(Inv); d["ny"] = r.Ny.ToString(Inv); d["dx"] = N(r.Dx); d["dy"] = N(r.Dy); }
                else if (fo is CircleScrewBoltPattern c) { d["count"] = c.NumberOfScrews.ToString(Inv); d["radius"] = N(c.Radius); }
                break;
            case "anchor":
            {
                var a = (AnchorPattern)fo;
                d["standard"] = a.Standard; d["grade"] = a.Grade; d["diameter"] = N(a.ScrewDiameter); d["length"] = N(a.ScrewLength);
                break;
            }
            case "weld":
            {
                var w = (WeldPattern)fo;
                d["thicknessUpper"] = N(w.GetSeamThickness(WeldPattern.eSeamPosition.kUpper)); d["thicknessLower"] = N(w.GetSeamThickness(WeldPattern.eSeamPosition.kLower));
                d["typeUpper"] = w.GetWeldType(WeldPattern.eSeamPosition.kUpper).ToString(); d["typeLower"] = w.GetWeldType(WeldPattern.eSeamPosition.kLower).ToString();
                d["mainText"] = w.MainWeldText ?? ""; d["doubleText"] = w.DoubleWeldText ?? ""; d["prefix"] = w.Prefix ?? "";
                break;
            }
        }
        return d;
    }

    static bool SameVal(string k, string a, string b) =>
        NumKeys.Contains(k) ? double.TryParse(a, NumberStyles.Float, Inv, out var x) && double.TryParse(b, NumberStyles.Float, Inv, out var y) && Math.Abs(x - y) < 1e-6 : a == b;

    /// <summary>True when every key of want has the same value in have.</summary>
    static bool Matches(Dictionary<string, string> have, Dictionary<string, string> want) =>
        want.All(kv => have.TryGetValue(kv.Key, out var v) && SameVal(kv.Key, v, kv.Value));

    /// <summary>Set the keys present in v, in the order of Keys[field] (anchor: diameter resets the length, so length last).</summary>
    static void Set(FilerObject fo, string field, Dictionary<string, string> v)
    {
        if (field == "layout" && fo is FinitRectScrewBoltPattern fr) { SetRect(fr, v); return; }
        foreach (var k in Keys[field].Where(v.ContainsKey))
        {
            var s = v[k];
            switch (field)
            {
                case "bolt":
                {
                    var b = (ScrewBoltPattern)fo;
                    if (k == "standard") b.Standard = s; else if (k == "assembly") b.BoltAssembly = s; else if (k == "grade") b.Grade = s;
                    else if (k == "diameter") b.ScrewDiameter = D(s); else b.HoleTolerance = D(s);
                    break;
                }
                case "layout":
                    if (fo is CircleScrewBoltPattern c)
                    { if (k == "count") c.NumberOfScrews = int.Parse(s, Inv); else if (k == "radius") c.Radius = D(s); }
                    break;   // rectangular: see SetRect
                case "anchor":
                {
                    var a = (AnchorPattern)fo;
                    if (k == "standard") a.Standard = s; else if (k == "grade") a.Grade = s; else if (k == "diameter") a.ScrewDiameter = D(s); else a.ScrewLength = D(s);
                    break;
                }
                case "weld":
                {
                    var w = (WeldPattern)fo;
                    switch (k)
                    {
                        case "thicknessUpper": w.SetSeamThickness(WeldPattern.eSeamPosition.kUpper, D(s)); break;
                        case "thicknessLower": w.SetSeamThickness(WeldPattern.eSeamPosition.kLower, D(s)); break;
                        case "typeUpper": w.SetWeldType(WeldPattern.eSeamPosition.kUpper, (WeldPattern.eWeldType)Enum.Parse(typeof(WeldPattern.eWeldType), s)); break;
                        case "typeLower": w.SetWeldType(WeldPattern.eSeamPosition.kLower, (WeldPattern.eWeldType)Enum.Parse(typeof(WeldPattern.eWeldType), s)); break;
                        case "mainText": w.MainWeldText = s; break;
                        case "doubleText": w.DoubleWeldText = s; break;
                        default: w.Prefix = s; break;
                    }
                    break;
                }
            }
        }
        fo.WriteToDb();
    }

    /// <summary>Probe debug.layout: AS re-derives Dx = Length / (Nx - 1) unless the rectangle size is set in the same write.
    /// Nx, Ny, Dx, Dy, Length, Height together in one write keep the wanted spacing and the pattern centre.</summary>
    static void SetRect(FinitRectScrewBoltPattern r, Dictionary<string, string> v)
    {
        int nx = v.TryGetValue("nx", out var a) ? int.Parse(a, Inv) : r.Nx, ny = v.TryGetValue("ny", out var b) ? int.Parse(b, Inv) : r.Ny;
        double dx = v.TryGetValue("dx", out var c) ? D(c) : r.Dx, dy = v.TryGetValue("dy", out var e) ? D(e) : r.Dy;
        SpikeLog.Write($"TRACE setrect {r.Handle} before Nx={r.Nx} Ny={r.Ny} Dx={r.Dx:F2} Dy={r.Dy:F2} Len={r.Length:F2} H={r.Height:F2} -> nx={nx} ny={ny} dx={dx} dy={dy}");
        r.Nx = nx; r.Ny = ny; r.Dx = dx; r.Dy = dy;
        if (nx > 1) r.Length = dx * (nx - 1);
        if (ny > 1) r.Height = dy * (ny - 1);
        r.WriteToDb();
        // measured on the canvas: after an earlier change AS keeps an offset, Dx = (Length - c) / (Nx - 1); correct the
        // rectangle by the difference (linear, so one or two passes converge).
        for (int pass = 0; pass < 3; pass++)
        {
            bool ok = true;
            if (nx > 1 && Math.Abs(r.Dx - dx) > 1e-6) { r.Length += (dx - r.Dx) * (nx - 1); ok = false; }
            if (ny > 1 && Math.Abs(r.Dy - dy) > 1e-6) { r.Height += (dy - r.Dy) * (ny - 1); ok = false; }
            if (ok) break;
            r.WriteToDb();
        }
        SpikeLog.Write($"TRACE setrect {r.Handle} after  Nx={r.Nx} Ny={r.Ny} Dx={r.Dx:F2} Dy={r.Dy:F2} Len={r.Length:F2} H={r.Height:F2}");
    }

    // ---------------- connections (layout)
    static List<AtomicElement> Parts(BoltPattern bp)
    {
        var res = new List<AtomicElement>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AtomicElement.eAssemblyLocation loc in Enum.GetValues(typeof(AtomicElement.eAssemblyLocation)))
        {
            IEnumerable<AsObjectId> con = null;
            try { bp.GetConnectedObjects(out con, loc); } catch { }
            foreach (var id in con ?? Enumerable.Empty<AsObjectId>())
                if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is AtomicElement e && e is not (BoltPattern or WeldPattern or Connector) && seen.Add(e.Handle)) res.Add(e);
        }
        return res;
    }
    static Point3d[] Mids(BoltPattern bp) { bp.GetMidpoints(out Point3d[] m); return m ?? Array.Empty<Point3d>(); }
    static Point3d Centre(Point3d[] m) => m.Length == 0 ? new Point3d(0, 0, 0) : new Point3d(m.Average(p => p.x), m.Average(p => p.y), m.Average(p => p.z));

    /// <summary>Apply a value set; for layout reconnect so the holes follow, and check bolts stay on the parts.</summary>
    static void Apply(FilerObject fo, string field, Dictionary<string, string> v)
    {
        if (field != "layout") { Set(fo, field, v); return; }
        var bp = (BoltPattern)fo;
        var parts = Parts(bp);
        int before = Mids(bp).Length; var holes0 = parts.Select(p => p.NumberOfHoles).ToArray();
        var loc = ((ScrewBoltPattern)bp).AssemblyLocation;
        var c0 = Centre(Mids(bp));
        Set(fo, field, v);
        var mids = Mids(bp);
        if (Centre(mids).DistanceTo(c0) > 0.5) throw new Exception($"{fo.Handle}: the pattern centre moved from ({c0.x:F1},{c0.y:F1},{c0.z:F1}) to ({Centre(mids).x:F1},{Centre(mids).y:F1},{Centre(mids).z:F1})");
        var x = bp.XDirection; var y = bp.YDirection;
        foreach (var p in parts)
            if (PartFootprint.FirstOutside(p, mids, new[] { x.x, x.y, x.z }, new[] { y.x, y.y, y.z }) is Point3d q)
                throw new Exception($"{fo.Handle}: bolt at ({q.x:F1},{q.y:F1},{q.z:F1}) would be off part {p.Handle}");
        if (parts.Count > 0)
        {
            bp.RemoveConnectedObjects(parts.Cast<FilerObject>().ToArray()); bp.WriteToDb();
            bp.Connect(parts.Cast<FilerObject>().ToArray(), loc); bp.WriteToDb();
            foreach (var p in parts) p.WriteToDb();
            if (bp is FinitRectScrewBoltPattern fr2) SpikeLog.Write($"TRACE reconnect {fr2.Handle} Nx={fr2.Nx} Dx={fr2.Dx:F2} Len={fr2.Length:F2}");
            var after = Mids(bp);
            if (after.Length != mids.Length || Centre(after).DistanceTo(c0) > 0.5) throw new Exception($"{fo.Handle}: reconnecting changed the bolts ({after.Length} bolts, centre moved {Centre(after).DistanceTo(c0):F1} mm)");
            for (int i = 0; i < parts.Count; i++)
            {
                int got = parts[i].NumberOfHoles - holes0[i], want = mids.Length - before;
                if (got != want) throw new Exception($"{fo.Handle}: part {parts[i].Handle} holes changed by {got}, expected {want}");
            }
        }
    }

    // ---------------- validation
    static string BoltDb;
    static string BaseDb(SqlConnection c)
    {
        if (BoltDb != null) return BoltDb;
        var reg = SectionCatalog.Region();
        if (string.IsNullOrEmpty(reg)) throw new Exception("could not read the active Advance Steel region from the registry");
        var cands = new List<string>();
        using (var cmd = new SqlCommand("SELECT name FROM sys.databases WHERE name LIKE '%ASTORBASE.MDF'", c))
        using (var r = cmd.ExecuteReader()) while (r.Read()) cands.Add(r.GetString(0));
        var hit = cands.Where(n => n.IndexOf("\\ADVANCE STEEL 2027\\" + reg + "\\", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        if (hit.Count != 1) throw new Exception($"region {reg}: found {hit.Count} attached AstorBase databases, cannot check the bolt table");
        return BoltDb = hit[0];
    }

    /// <summary>The bolt's standard / set / grade / diameter is a row of the region's bolt table (ASTORBASE ScrewNew).</summary>
    public static bool InBoltTable(string std, string set, string grade, double dia)
    {
        using var c = new SqlConnection(@"Server=(localdb)\AdvanceSteel2027;Integrated Security=true;Connect Timeout=10"); c.Open();
        var db = "[" + BaseDb(c).Replace("]", "]]") + "]";
        using var cmd = new SqlCommand($"SELECT COUNT(*) FROM {db}.dbo.ScrewNew WHERE Standard=@s AND [Set]=@a AND Material=@g AND ABS(CAST(Diameter AS float)-@d)<0.001", c);
        cmd.Parameters.AddWithValue("@s", std ?? ""); cmd.Parameters.AddWithValue("@a", set ?? ""); cmd.Parameters.AddWithValue("@g", grade ?? ""); cmd.Parameters.AddWithValue("@d", dia);
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    static void CheckValues(int idx, string field, Dictionary<string, string> v)
    {
        if (v == null || v.Count == 0) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: nothing to change");
        foreach (var kv in v)
        {
            if (!Keys[field].Contains(kv.Key)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: '{kv.Key}' is not a {field} value ({string.Join(", ", Keys[field])})");
            if (NumKeys.Contains(kv.Key))
            {
                if (!double.TryParse(kv.Value, NumberStyles.Float, Inv, out var n) || double.IsNaN(n) || double.IsInfinity(n)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: {kv.Key} must be a number");
                bool ok = kv.Key switch { "holeTolerance" => n >= 0, "nx" or "ny" => n >= 1 && n == Math.Floor(n), "count" => n >= 2 && n == Math.Floor(n), _ => n > 0 };
                if (!ok) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: {kv.Key} {kv.Value} is out of range (Advance Steel would ignore it or build a broken pattern)");
            }
            else if (field != "weld" || kv.Key.StartsWith("type"))
            {
                if (string.IsNullOrWhiteSpace(kv.Value)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: {kv.Key} is empty");
                if (kv.Key.StartsWith("type") && !Enum.GetNames(typeof(WeldPattern.eWeldType)).Contains(kv.Value))
                    throw new RpcException(ErrorCodes.Rejected, $"item {idx}: unknown weld type '{kv.Value}' ({string.Join(", ", Enum.GetNames(typeof(WeldPattern.eWeldType)))})");
            }
        }
        if (field == "layout" && v.Keys.Any(k => k is "nx" or "ny" or "dx" or "dy") && v.Keys.Any(k => k is "count" or "radius"))
            throw new RpcException(ErrorCodes.Rejected, $"item {idx}: give nx / ny / dx / dy (rectangular) or count / radius (circular), not both");
    }

    /// <summary>After applying: read back and reject what AS accepted silently.</summary>
    static void Verify(FilerObject fo, string field, Dictionary<string, string> target)
    {
        var now = Snapshot(fo, field);
        if (field == "anchor")
        {
            string part; try { part = ((AnchorPattern)fo).AnchorPartName; } catch { part = null; }
            if (string.IsNullOrWhiteSpace(part)) throw new Exception($"{fo.Handle}: anchor size not in the Advance Steel anchor table (standard '{now["standard"]}', grade '{now["grade"]}', diameter {now["diameter"]}, length {now["length"]})");
        }
        foreach (var kv in target)
            if (!SameVal(kv.Key, now[kv.Key], kv.Value)) throw new Exception($"{fo.Handle}: {kv.Key} read back {now[kv.Key]}, expected {kv.Value} (Advance Steel did not take it)");
        if (field == "bolt" && !InBoltTable(now["standard"], now["assembly"], now["grade"], D(now["diameter"])))
            throw new Exception($"{fo.Handle}: standard '{now["standard"]}' / assembly '{now["assembly"]}' / grade '{now["grade"]}' / diameter {now["diameter"]} is not in the Advance Steel bolt table (AS would accept it and build a bolt without a valid part)");
    }

    // ---------------- model scan
    static List<FilerObject> AllConnectors()
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var res = new List<FilerObject>();
        foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is FilerObject fo && fo is BoltPattern or WeldPattern) res.Add(fo);
        return res;
    }
    static bool Owned(FilerObject fo) { try { var raw = fo.getXData(Protocol.XDataName); return raw != null && raw.Length > 0; } catch { return false; } }

    public static int RestoreAll(string comp)
    {
        int n = 0;
        foreach (var fo in AllConnectors())
        {
            var d = Read(fo);
            var mine = d.Where(k => k.Value.Comp == comp).Select(k => k.Key).ToList();
            if (mine.Count == 0) continue;
            foreach (var f in mine) { try { Apply(fo, f, d[f].Orig); } catch (Exception ex) { SpikeLog.Write($"CONNMOD restore {fo.Handle} {f}: {ex.Message}"); } d.Remove(f); }
            Write(fo, d); fo.WriteToDb(); n++;
        }
        return n;
    }

    public static int ReleaseAll(string comp)
    {
        int n = 0;
        foreach (var fo in AllConnectors())
        {
            var d = Read(fo);
            if (d.Values.All(h => h.Comp != comp)) continue;
            foreach (var f in d.Where(k => k.Value.Comp == comp).Select(k => k.Key).ToList()) d.Remove(f);
            Write(fo, d); fo.WriteToDb(); n++;
        }
        return n;
    }

    public static SyncResult Sync(ConnModSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Field == null || !Keys.ContainsKey(req.Field)) throw new RpcException(ErrorCodes.InvalidParams, $"field must be {string.Join(", ", Keys.Keys)}");
        var items = req.Items ?? Array.Empty<ConnModItem>();
        if (items.Select(i => i.Handle?.Trim().ToUpperInvariant()).Distinct().Count() != items.Length) throw new RpcException(ErrorCodes.Rejected, "steelObject contains the same object twice");
        foreach (var it in items)
        {
            if (string.IsNullOrWhiteSpace(it.Handle)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: empty handle");
            CheckValues(it.Index, req.Field, it.Values);
        }
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>(); int released = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var all = AllConnectors();
            var byH = all.ToDictionary(b => b.Handle, StringComparer.OrdinalIgnoreCase);
            var want = items.Select(i => i.Handle.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var fo in all)
            {
                if (want.Contains(fo.Handle)) continue;
                var d = Read(fo);
                if (d.TryGetValue(req.Field, out var h0) && h0.Comp == req.ComponentId) { Apply(fo, req.Field, h0.Orig); d.Remove(req.Field); Write(fo, d); fo.WriteToDb(); released++; }
            }
            foreach (var it in items)
            {
                var r = new ItemResult { Index = it.Index, Handle = it.Handle.Trim() };
                try
                {
                    if (!byH.TryGetValue(r.Handle, out var fo) || !Fits(fo, req.Field)) throw new Exception($"{r.Handle} is not {What(req.Field)} in the model");
                    r.Handle = fo.Handle;
                    if (Owned(fo)) throw new Exception($"{fo.Handle} is owned by a Live Link component: change it on that component's inputs");
                    if (req.Field == "layout" && (fo is CircleScrewBoltPattern) != it.Values.Keys.Any(k => k is "count" or "radius"))
                        throw new Exception($"{fo.Handle} is a {(fo is CircleScrewBoltPattern ? "circular" : "rectangular")} pattern: use {(fo is CircleScrewBoltPattern ? "count / radius" : "nx / ny / dx / dy")}");
                    var d = Read(fo);
                    if (d.TryGetValue(req.Field, out var held) && held.Comp != req.ComponentId) throw new Exception($"{fo.Handle}: its {req.Field} values are already changed by another component");
                    var target = new Dictionary<string, string>(it.Values);
                    if (held != null && Matches(held.Applied, target) && held.Applied.Count == target.Count && Matches(Snapshot(fo, req.Field), target)) { r.Status = "unchanged"; results.Add(r); continue; }
                    var orig = held?.Orig ?? Snapshot(fo, req.Field);
                    r.Status = held == null ? "created" : "updated";
                    if (held != null) Apply(fo, req.Field, held.Orig);   // start from the original, so keys dropped from the input go back
                    Apply(fo, req.Field, target);
                    Verify(fo, req.Field, target);
                    d[req.Field] = new Held(req.ComponentId, orig, target);
                    Write(fo, d); fo.WriteToDb();
                }
                catch (Exception ex) { r.Status = "failed"; r.Error = ex.Message; SpikeLog.Write($"CONNMOD item {it.Index} failed: {ex.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                released = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = released };
    }

    /// <summary>connmod.read: every field group's values, the part name, connected parts and hole counts.</summary>
    public static object ReadObjects(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var byH = AllConnectors().ToDictionary(b => b.Handle, StringComparer.OrdinalIgnoreCase);
        return (handles ?? Array.Empty<string>()).Select(h =>
        {
            if (!byH.TryGetValue(h?.Trim() ?? "", out var fo)) return (object)new { handle = h, status = "not a bolt / anchor / weld" };
            string name = null; try { name = ((AtomicElement)fo).GetName(out int _); } catch { }
            return new
            {
                handle = fo.Handle, status = "ok", type = fo.GetType().Name, name,
                values = Keys.Keys.Where(f => Fits(fo, f)).ToDictionary(f => f, f => Snapshot(fo, f)),
                bolts = fo is BoltPattern bp ? Mids(bp).Length : (int?)null,
                parts = fo is BoltPattern bp2 ? Parts(bp2).Select(p => new { handle = p.Handle, holes = p.NumberOfHoles }).ToArray() : null,
                held = Read(fo).ToDictionary(k => k.Key, k => k.Value.Comp)
            };
        }).ToList();
    }
}

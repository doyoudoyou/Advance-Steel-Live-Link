using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using AsCamera = Autodesk.AdvanceSteel.ConstructionHelper.Camera;

namespace AsLiveLink.Server;

/// <summary>Drawing Link D1: Advance Steel cameras (Dynamo: Camera.ByCS + SetXYExtents + SetZClipping in one item).
/// Probe D1.0: a camera is only detailed by a camera process when DetailStyle + DetailStyleLocation are set; with the
/// default -1 the process skips it silently. Same contract as beams: XData tag, hash diff, update = replace, all-or-nothing.</summary>
public static class CameraSync
{
    public record Style(string Category, string Description, int Location, int Number);

    static List<Style> catalog;
    static string catalogFile;

    /// <summary>Drawing styles of the "Standard" group of the AS Drawing Styles palette (AstDetailsData.xml). The first country
    /// folder that has the file is used (on this machine only GBR has one).</summary>
    public static List<Style> Catalog()
    {
        if (catalog != null) return catalog;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Autodesk", "Advance Steel 2027");
        var res = new List<Style>();
        foreach (var dir in Directory.Exists(root) ? Directory.GetDirectories(root).OrderBy(d => d) : Enumerable.Empty<string>())
        {
            // Prefer the user copy AS reads when present (same rule as the processes palette).
            var tb = Path.Combine(dir, "Steel", "Support", "Toolbars");
            var f = new[] { "astdetailsdata_User.xml", "AstDetailsData.xml" }.Select(n => Path.Combine(tb, n)).FirstOrDefault(File.Exists);
            if (f == null) continue;
            var s = File.ReadAllText(f);
            foreach (Match cat in Regex.Matches(s, @"<PaletteCategory>\s*<Name>([^<]*)</Name>(.*?)</PaletteCategory>", RegexOptions.Singleline))
                foreach (Match it in Regex.Matches(cat.Groups[2].Value, @"<Description>([^<]*)</Description>.*?<Command>[^<]*_astm4CommDetailing_\s+Standard\s+(\d+)\s+(\d+)\s*</Command>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
                    res.Add(new Style(System.Net.WebUtility.HtmlDecode(cat.Groups[1].Value.Trim()), System.Net.WebUtility.HtmlDecode(it.Groups[1].Value.Trim()), int.Parse(it.Groups[2].Value), int.Parse(it.Groups[3].Value)));
            catalogFile = f;
            break;
        }
        return catalog = res;
    }

    static string Norm(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim().ToLowerInvariant();

    /// <summary>"location style" numbers, "Description" or "Category/Description" -> (location, style). Throws with a reason.</summary>
    public static (int loc, int style, string name) ResolveStyle(string text)
    {
        var m = Regex.Match(text.Trim(), @"^(\d+)\s+(\d+)$");
        if (m.Success)
        {
            int l = int.Parse(m.Groups[1].Value), n = int.Parse(m.Groups[2].Value);
            var hit = Catalog().FirstOrDefault(c => c.Location == l && c.Number == n);
            return (l, n, hit?.Description);
        }
        var want = Norm(text);
        var cands = Catalog().Where(c => Norm(c.Description) == want || Norm(c.Category + "/" + c.Description) == want).ToList();
        var distinct = cands.Select(c => (c.Location, c.Number)).Distinct().ToList();
        if (distinct.Count == 1) return (distinct[0].Location, distinct[0].Number, cands[0].Description);
        if (distinct.Count > 1) throw new Exception($"drawing style '{text}' is ambiguous ({string.Join(", ", cands.Select(c => $"{c.Category}/{c.Description} = {c.Location} {c.Number}"))}); give 'Category/Description' or the two numbers");
        throw new Exception(Catalog().Count == 0 ? $"drawing style '{text}': no AstDetailsData.xml found, give the two numbers 'location style' (e.g. '3 37')"
                                                 : $"unknown drawing style '{text}' (see DrawingStyle.List; or give the two numbers 'location style')");
    }

    public static object ListStyles() => new { file = Catalog().Count > 0 ? catalogFile : null, styles = Catalog().Select(c => new { category = c.Category, description = c.Description, location = c.Location, style = c.Number }) };

    static double[] Unit(double[] v) { var l = Math.Sqrt(v.Sum(x => x * x)); return v.Select(x => x / l).ToArray(); }
    static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));

    record Prepared(CameraItem It, double[] X, double[] Y, double[] Z, int Loc, int Style, string Hash);

    static Prepared Prepare(CameraItem c)
    {
        if (!Finite(c.Origin) || !Finite(c.XAxis) || !Finite(c.YAxis)) throw new Exception("Origin / XAxis / YAxis must be finite x,y,z");
        if (Math.Sqrt(c.XAxis.Sum(x => x * x)) < 1e-9 || Math.Sqrt(c.YAxis.Sum(x => x * x)) < 1e-9) throw new Exception("XAxis / YAxis must be non-zero");
        var x = Unit(c.XAxis); var z0 = Cross(x, Unit(c.YAxis));
        if (Math.Sqrt(z0.Sum(v => v * v)) < 1e-6) throw new Exception("XAxis and YAxis are parallel");
        var z = Unit(z0); var y = Cross(z, x);
        foreach (var (n, v) in new[] { ("Scale", c.Scale), ("SizeX", c.SizeX), ("SizeY", c.SizeY), ("ClipUpper", c.ClipUpper), ("ClipLower", c.ClipLower) })
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) throw new Exception($"{n} must be a finite value >= 0");
        if ((c.SizeX > 0) != (c.SizeY > 0)) throw new Exception("SizeX and SizeY must both be > 0 (fixed size) or both 0 (automatic)");
        if (c.Type != null && (c.Type.Trim().Length == 0 || c.Type.Any(char.IsControl))) throw new Exception("Type must be text without control characters");
        if (c.Description != null && c.Description.Any(ch => char.IsControl(ch) && ch != '\n' && ch != '\r')) throw new Exception("Description has control characters");
        int loc = -1, st = -1;
        if (!string.IsNullOrWhiteSpace(c.DrawingStyle)) (loc, st, _) = ResolveStyle(c.DrawingStyle);
        var s = string.Join("|", string.Join(",", c.Origin.Select(v => v.ToString("R"))), string.Join(",", x.Select(v => v.ToString("R"))), string.Join(",", y.Select(v => v.ToString("R"))),
            c.Type ?? "", c.Description ?? "", loc, st, c.Scale.ToString("R"), c.SizeX.ToString("R"), c.SizeY.ToString("R"), c.ClipUpper.ToString("R"), c.ClipLower.ToString("R"));
        return new Prepared(c, x, y, z, loc, st, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16]);
    }

    static byte[] TagBytes(string comp, int idx, string hash) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = idx, h = hash }));

    static void Write(AsCamera cam, Prepared p)
    {
        var c = p.It;
        if (c.Type != null) cam.CameraType = c.Type.Trim();
        if (c.Description != null) cam.Description = c.Description;
        if (p.Style >= 0) { cam.DetailStyle = p.Style; cam.DetailStyleLocation = p.Loc; }
        if (c.Scale > 0) cam.Scale = 1.0 / c.Scale; // AS stores the ratio: the camera dialog writes 0.05 for 1:20 (D1.1, user-set)
        if (c.SizeX > 0) cam.setXYExtents(AsCamera.eXYExtents.kFixed, c.SizeX, c.SizeY);
        var side = c.ClipUpper > 0 && c.ClipLower > 0 ? Autodesk.AdvanceSteel.ConstructionHelper.eZClip.kBoth
                 : c.ClipUpper > 0 ? Autodesk.AdvanceSteel.ConstructionHelper.eZClip.kUpper
                 : c.ClipLower > 0 ? Autodesk.AdvanceSteel.ConstructionHelper.eZClip.kLower : Autodesk.AdvanceSteel.ConstructionHelper.eZClip.kNone;
        if (side != Autodesk.AdvanceSteel.ConstructionHelper.eZClip.kNone) cam.setZClipping(side, c.ClipUpper, c.ClipLower);
        cam.WriteToDb();
        // read back
        if (c.Type != null && cam.CameraType != c.Type.Trim()) throw new Exception($"type read-back '{cam.CameraType}' (AS may not know camera type '{c.Type}')");
        if (c.Description != null && cam.Description != c.Description) throw new Exception($"description read-back '{cam.Description}'");
        if (p.Style >= 0 && (cam.DetailStyle != p.Style || cam.DetailStyleLocation != p.Loc)) throw new Exception($"drawing style read-back {cam.DetailStyleLocation} {cam.DetailStyle}");
        if (c.Scale > 0 && Math.Abs(cam.Scale - 1.0 / c.Scale) > 1e-12) throw new Exception($"scale read-back {cam.Scale} (expected 1/{c.Scale})");
        if (c.SizeX > 0)
        {
            cam.getXYExtents(out var e, out double sx, out double sy);
            if (e != AsCamera.eXYExtents.kFixed || Math.Abs(sx - c.SizeX) > 1e-6 || Math.Abs(sy - c.SizeY) > 1e-6) throw new Exception($"extents read-back {e} {sx} {sy}");
        }
        if (side != Autodesk.AdvanceSteel.ConstructionHelper.eZClip.kNone)
        {
            cam.getZClipping(out var s2, out double up, out double lo);
            if (s2 != side || (c.ClipUpper > 0 && Math.Abs(up - c.ClipUpper) > 1e-6) || (c.ClipLower > 0 && Math.Abs(lo - c.ClipLower) > 1e-6)) throw new Exception($"clipping read-back {s2} {up} {lo}");
        }
    }

    public static SyncResult Sync(CameraSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var prepared = new List<Prepared>(); var seen = new HashSet<int>();
        foreach (var it in req.Items)
        {
            if (!seen.Add(it.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {it.Index}");
            try { prepared.Add(Prepare(it)); }
            catch (Exception ex) { throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: {ex.Message}"); }
        }

        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>(); int deleted = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var existing = SyncEngine.TaggedByIndex(req.ComponentId);
            var wanted = prepared.Select(p => p.It.Index).ToHashSet();
            foreach (var kv in existing.Where(k => !wanted.Contains(k.Key)).ToList())
            { DatabaseManager.Open(kv.Value.Id, FilerObject.eOpenMode.kNormal)?.DelFromDb(); deleted++; }

            foreach (var p in prepared.OrderBy(q => q.It.Index))
            {
                var r = new ItemResult { Index = p.It.Index };
                try
                {
                    if (existing.TryGetValue(p.It.Index, out var ex))
                    {
                        if (ex.Hash == p.Hash) { r.Status = "unchanged"; r.Handle = ex.Id.Handle; results.Add(r); continue; }
                        DatabaseManager.Open(ex.Id, FilerObject.eOpenMode.kNormal)?.DelFromDb();
                        r.Status = "updated";
                    }
                    else r.Status = "created";
                    var o = p.It.Origin;
                    var m = new Matrix3d();
                    m.SetCoordSystem(new Point3d(o[0], o[1], o[2]), new Vector3d(p.X[0], p.X[1], p.X[2]), new Vector3d(p.Y[0], p.Y[1], p.Y[2]), new Vector3d(p.Z[0], p.Z[1], p.Z[2]));
                    var cam = new AsCamera(m);
                    var oid = cam.WriteToDb();
                    if (oid == null || oid.IsNull()) throw new Exception("WriteToDb returned null ObjectId");
                    Write(cam, p);
                    cam.setXData(Protocol.XDataName, TagBytes(req.ComponentId, p.It.Index, p.Hash));
                    cam.markChanged(false);
                    cam.WriteToDb();
                    r.Handle = cam.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"CAMERA item {p.It.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                deleted = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }

    static string LinkedTo(FilerObject fo)
    {
        try
        {
            var raw = fo.getXData(Protocol.XDataName);
            if (raw == null || raw.Length == 0) return null;
            using var j = JsonDocument.Parse(raw); return j.RootElement.GetProperty("c").GetString();
        }
        catch { return null; }
    }

    /// <summary>Read back cameras: of one component, of the given handles, or every camera in the model.</summary>
    public static object List(string comp, string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
        var want = handles?.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var res = new List<object>();
        foreach (var id in ids)
        {
            if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not AsCamera c) continue;
            var link = LinkedTo(c);
            if (comp != null && link != comp) continue;
            if (want != null && want.Count > 0 && !want.Contains(c.Handle)) continue;
            c.getXYExtents(out var e, out double sx, out double sy);
            c.getZClipping(out var side, out double up, out double lo);
            c.CameraCS.GetCoordSystem(out Point3d org, out Vector3d vx, out Vector3d vy, out Vector3d vz);
            var st = Catalog().FirstOrDefault(s => s.Location == c.DetailStyleLocation && s.Number == c.DetailStyle);
            res.Add(new
            {
                handle = c.Handle, linkedTo = link, type = c.CameraType, description = c.Description,
                styleLocation = c.DetailStyleLocation, style = c.DetailStyle, styleName = st?.Description, scale = c.Scale > 0 ? Math.Round(1.0 / c.Scale, 6) : c.Scale, scaleRaw = c.Scale,
                extents = e.ToString(), sizeX = sx, sizeY = sy, clipping = side.ToString(), clipUpper = up, clipLower = lo,
                origin = new[] { org.x, org.y, org.z }, xAxis = new[] { vx.x, vx.y, vx.z }, yAxis = new[] { vy.x, vy.y, vy.z }, zAxis = new[] { vz.x, vz.y, vz.z },
                detailed = c.DetailStyle >= 0 && c.DetailStyleLocation >= 0
            });
        }
        return res;
    }
}

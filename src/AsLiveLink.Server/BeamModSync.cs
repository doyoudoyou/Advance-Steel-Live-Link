using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using Autodesk.AdvanceSteel.Profiles;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Phase 3.6: modify EXISTING beams in place (Dynamo: Beam.SetSystemLineStartPoint / SetSystemLineEndPoint /
/// SetSection). Probe debug.beammod: SetSysStart / SetSysEnd / ChangeProfile keep the handle, plane cuts and copes follow,
/// restoring the original points gives the exact original volume; connected bolts do not follow by themselves (3.7 moves
/// them, see Connectors); ChangeProfile accepts any name (bogus name -> volume collapses); start == end is accepted (zero length).
/// Ownership as PropsSync: the beam is never tagged; XData "ASLL_MOD" records per field (start / end / section) the owning
/// component, the original and the applied value. One component per field per beam. Delete -> original restored; Bake ->
/// record removed, value kept. Refused: beams owned by a Live Link create component, moving a beam whose connectors
/// cannot follow (see Connectors), unknown sections, start == end (&lt; 1 mm).</summary>
public static class BeamModSync
{
    const string X = "ASLL_MOD";
    static readonly string[] Fields = { "start", "end", "section" };

    record Held(string Comp, JsonElement Orig, JsonElement Applied);

    static Dictionary<string, Held> Read(FilerObject a)
    {
        var d = new Dictionary<string, Held>();
        byte[] raw = null;
        try { raw = a.getXData(X); } catch { }
        if (raw == null || raw.Length == 0) return d;
        try
        {
            using var j = JsonDocument.Parse(raw);
            foreach (var p in j.RootElement.EnumerateObject())
                d[p.Name] = new Held(p.Value.GetProperty("c").GetString(), p.Value.GetProperty("o").Clone(), p.Value.GetProperty("a").Clone());
        }
        catch { }
        return d;
    }

    static void Write(FilerObject a, Dictionary<string, Held> d)
    {
        if (d.Count == 0) { try { a.removeXData(X); } catch { } return; }
        var obj = d.ToDictionary(k => k.Key, k => (object)new { c = k.Value.Comp, o = k.Value.Orig, a = k.Value.Applied });
        a.setXData(X, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(obj)));
    }

    static JsonElement J(object v) => JsonDocument.Parse(JsonSerializer.Serialize(v)).RootElement.Clone();
    static double[] P(Point3d p) => new[] { p.x, p.y, p.z };
    static Point3d Pt(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());

    static JsonElement Current(Beam b, string field) => field switch
    {
        "start" => J(P(b.GetPointAtStart())),
        "end" => J(P(b.GetPointAtEnd())),
        _ => J(b.ProfSectionType + "#@\u00a7@#" + b.ProfSectionName)
    };

    static void Apply(Beam b, string field, JsonElement v)
    {
        switch (field)
        {
            case "start": if (!b.SetSysStart(Pt(v))) throw new Exception("SetSysStart returned false"); break;
            case "end": if (!b.SetSysEnd(Pt(v))) throw new Exception("SetSysEnd returned false"); break;
            default:
                var s = v.GetString()!; var i = s.IndexOf("#@\u00a7@#", StringComparison.Ordinal);
                b.ChangeProfile(s[..i], s[(i + 5)..]); break;
        }
        b.WriteToDb();
    }

    static bool Same(JsonElement a, JsonElement b, string field) =>
        field == "section" ? a.GetString() == b.GetString() : Pt(a).DistanceTo(Pt(b)) < 1e-6;

    static List<Beam> AllBeams()
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var res = new List<Beam>();
        foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is Beam b) res.Add(b);
        return res;
    }

    static HashSet<string> Conn(AtomicElement e)
    {
        var hs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AtomicElement.eAssemblyLocation loc in Enum.GetValues(typeof(AtomicElement.eAssemblyLocation)))
        {
            IEnumerable<AsObjectId> con = null;
            try { e.GetConnectedObjects(out con, loc); } catch { }
            foreach (var c in con ?? Enumerable.Empty<AsObjectId>()) if (c.Handle != null) hs.Add(c.Handle);
        }
        hs.Remove(e.Handle);
        return hs;
    }

    /// <summary>Connectors on the beam (Phase 3.7, probe debug.connmove). Movable = a bolt / anchor pattern connected only to
    /// this beam, or a shear stud pattern on this beam (with the weld point AS made for it). TransformBy(newCS * inv(oldCS))
    /// moves them with the beam, holes follow (translation and rotation measured). The stud's weld point does NOT follow by
    /// itself, so it is transformed too. Blocking = anything else: a bolt / anchor through another part too (it would leave
    /// that part), a weld point / line between parts, connectors owned by a Live Link component (its rebuild would put them back).</summary>
    static (List<AtomicElement> movable, List<string> blocking) Connectors(Beam b)
    {
        var movable = new List<AtomicElement>(); var blocking = new List<string>();
        var studWelds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var welds = new List<WeldPattern>();
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var all = ids.Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)).Where(f => f != null).ToList();
        var byH = all.GroupBy(f => f.Handle, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var fo in all)
        {
            if (fo is not (BoltPattern or WeldPattern or Connector)) continue;
            var ae = (AtomicElement)fo;
            var con = Conn(ae);
            if (!con.Contains(b.Handle)) continue;
            if (fo is WeldPattern w) { welds.Add(w); continue; }
            if (Owned(fo)) { blocking.Add($"{fo.Handle} (made by a Live Link component)"); continue; }
            if (fo is Connector c)
            {
                foreach (var h in con)
                    if (byH.TryGetValue(h, out var hf) && hf is WeldPattern sw && Conn(sw).Count <= 2) { studWelds.Add(sw.Handle); movable.Add(sw); }
                movable.Add(c); continue;
            }
            if (con.Count == 1) movable.Add(ae);
            else blocking.Add($"{fo.Handle} (also connects {string.Join(", ", con.Where(h => !string.Equals(h, b.Handle, StringComparison.OrdinalIgnoreCase)))})");
        }
        foreach (var w in welds) if (!studWelds.Contains(w.Handle)) blocking.Add($"{w.Handle} (weld)");
        return (movable, blocking);
    }

    /// <summary>Set a field; for start / end, movable connectors follow the beam. strict: blocking connectors throw.</summary>
    static void Move(Beam b, string field, JsonElement v, bool strict)
    {
        if (field == "section") { Apply(b, field, v); return; }
        var (movable, blocking) = Connectors(b);
        if (strict && blocking.Count > 0)
            throw new Exception($"{b.Handle} has connectors that cannot follow the move: {string.Join("; ", blocking)}");
        // pivot = the end that does not move: moving the end keeps connectors' distance from the start, and vice versa
        bool pivotStart = field == "end";
        var oldCs = pivotStart ? b.SysCSStart : b.SysCSEnd; int holes = b.NumberOfHoles;
        Apply(b, field, v);
        var t = pivotStart ? b.SysCSStart : b.SysCSEnd; t.PostMultBy(oldCs.GetInverse());
        foreach (var m in movable) { m.TransformBy(t); m.WriteToDb(); }
        if (b.NumberOfHoles != holes) throw new Exception($"{b.Handle}: holes {holes} -> {b.NumberOfHoles} after moving its connectors");
        if (strict)
        {
            // a shortened beam can leave connectors past its end: refuse (AS would keep them hanging in the air)
            var s0 = b.GetPointAtStart(); var e0 = b.GetPointAtEnd();
            var ax = new Vector3d(e0.x - s0.x, e0.y - s0.y, e0.z - s0.z); double len = ax.GetLength(); ax = ax.Normalize();
            foreach (var m in movable)
            {
                Point3d[] ps = m switch { BoltPattern bp => Mids(bp), Connector c => c.GetElementOrigins(), _ => Array.Empty<Point3d>() };
                foreach (var q in ps)
                {
                    double tt = new Vector3d(q.x - s0.x, q.y - s0.y, q.z - s0.z).DotProduct(ax);
                    if (tt < -1 || tt > len + 1) throw new Exception($"{b.Handle}: connector {m.Handle} would end up beyond the beam end ({tt:F1} along a {len:F1} beam)");
                }
            }
        }
        if (movable.Count > 0) SpikeLog.Write($"TRACE beammod moved {b.Handle} with {string.Join(",", movable.Select(m => m.Handle))}");
    }

    static bool Owned(FilerObject fo)
    {
        try { var raw = fo.getXData(Protocol.XDataName); return raw != null && raw.Length > 0; } catch { return false; }
    }

    public static int RestoreAll(string comp)
    {
        int n = 0;
        foreach (var b in AllBeams())
        {
            var d = Read(b);
            var mine = d.Where(k => k.Value.Comp == comp).Select(k => k.Key).ToList();
            if (mine.Count == 0) continue;
            foreach (var f in mine) { Move(b, f, d[f].Orig, false); d.Remove(f); }
            Write(b, d); b.WriteToDb(); n++;
        }
        return n;
    }

    public static int ReleaseAll(string comp)
    {
        int n = 0;
        foreach (var b in AllBeams())
        {
            var d = Read(b);
            if (d.Values.All(h => h.Comp != comp)) continue;
            foreach (var f in d.Where(k => k.Value.Comp == comp).Select(k => k.Key).ToList()) d.Remove(f);
            Write(b, d); b.WriteToDb(); n++;
        }
        return n;
    }

    public static SyncResult Sync(BeamModSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (!Fields.Contains(req.Field)) throw new RpcException(ErrorCodes.InvalidParams, "field must be start, end or section");
        var items = req.Items ?? Array.Empty<BeamModItem>();
        if (items.Select(i => i.Handle?.Trim().ToUpperInvariant()).Distinct().Count() != items.Length) throw new RpcException(ErrorCodes.Rejected, "steelObject contains the same beam twice");
        foreach (var it in items)
        {
            if (string.IsNullOrWhiteSpace(it.Handle)) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: empty handle");
            if (req.Field == "section")
            {
                var sec = it.Section ?? "";
                if (!sec.Contains("#@\u00a7@#")) throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: section must be 'Type#@\u00a7@#Size'");
                var pt = ProfilesManager.GetProfileType(new ProfileName(sec));
                if (pt == null || pt.Type.ToString() == "Dummy") throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: unknown section '{sec}'");
            }
            else if (it.Point == null || it.Point.Length != 3 || it.Point.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
                throw new RpcException(ErrorCodes.Rejected, $"item {it.Index}: point must be finite x,y,z");
        }

        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>(); int released = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var beams = AllBeams();
            var byH = beams.ToDictionary(b => b.Handle, StringComparer.OrdinalIgnoreCase);
            var want = items.Select(i => i.Handle.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var b in beams)
            {
                if (want.Contains(b.Handle)) continue;
                var d = Read(b);
                if (d.TryGetValue(req.Field, out var h0) && h0.Comp == req.ComponentId) { Move(b, req.Field, h0.Orig, false); d.Remove(req.Field); Write(b, d); b.WriteToDb(); released++; }
            }
            foreach (var it in items)
            {
                var r = new ItemResult { Index = it.Index, Handle = it.Handle.Trim() };
                try
                {
                    if (!byH.TryGetValue(r.Handle, out var b)) throw new Exception($"{r.Handle} is not a beam in the model");
                    r.Handle = b.Handle;
                    if (Owned(b)) throw new Exception($"{b.Handle} is owned by a Live Link component: change it on that component's inputs (a rebuild there would undo this change)");
                    if (req.Field != "section" && b is not StraightBeam) throw new Exception($"{b.Handle} is a {b.GetType().Name}: only straight beams can be moved (moving a bent beam's end changes its arc radius)");
                    var d = Read(b);
                    if (d.TryGetValue(req.Field, out var held) && held.Comp != req.ComponentId) throw new Exception($"{b.Handle}: its {req.Field} is already changed by another component");
                    var target = req.Field == "section" ? J(it.Section) : J(it.Point);
                    if (held != null && Same(held.Applied, target, req.Field) && Same(Current(b, req.Field), target, req.Field)) { r.Status = "unchanged"; results.Add(r); continue; }
                    if (req.Field != "section")
                    {
                        var other = req.Field == "start" ? b.GetPointAtEnd() : b.GetPointAtStart();
                        if (Pt(target).DistanceTo(other) < 1) throw new Exception($"{b.Handle}: the new {req.Field} point coincides with the other end (zero-length beam)");
                    }
                    var orig = held?.Orig ?? Current(b, req.Field);
                    r.Status = held == null ? "created" : "updated";
                    Move(b, req.Field, target, true);
                    if (!Same(Current(b, req.Field), target, req.Field)) throw new Exception($"{b.Handle}: {req.Field} read-back {Current(b, req.Field)}, expected {target}");
                    if (!(b.Volume > 1e-3)) throw new Exception($"{b.Handle}: the beam has no volume after the change");
                    d[req.Field] = new Held(req.ComponentId, orig, target);
                    Write(b, d); b.WriteToDb();
                }
                catch (Exception ex) { r.Status = "failed"; r.Error = ex.Message; SpikeLog.Write($"BEAMMOD item {it.Index} failed: {ex.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE beammod.sync {req.ComponentId[..Math.Min(8, req.ComponentId.Length)]} ROLLBACK (DiscardAllChanges)");
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                released = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = released };
    }

    /// <summary>Read-only: every bolt / anchor / stud / weld connected to the beam with its points and holes (tests).</summary>
    public static object ReadConnectors(string handle)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var b = AllBeams().FirstOrDefault(x => string.Equals(x.Handle, handle?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (b == null) return new { status = "not a beam" };
        var (movable, blocking) = Connectors(b);
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var res = new List<object>();
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo is not (BoltPattern or WeldPattern or Connector)) continue;
            var con = Conn((AtomicElement)fo);
            if (!con.Contains(b.Handle)) continue;
            Point3d[] pts = fo switch
            {
                BoltPattern bp => Mids(bp),
                Connector c => c.GetElementOrigins(),
                WeldPattern w => new[] { w.GetCenterPoint() },
                _ => Array.Empty<Point3d>()
            };
            res.Add(new { handle = fo.Handle, type = fo.GetType().Name, points = pts.Select(p => new[] { Math.Round(p.x, 3), Math.Round(p.y, 3), Math.Round(p.z, 3) }).ToArray(),
                movable = movable.Any(m => m.Handle == fo.Handle), connects = con.OrderBy(h => h).ToArray() });
        }
        return new { status = "ok", holes = b.NumberOfHoles, blocking, connectors = res };
    }

    static Point3d[] Mids(BoltPattern bp) { bp.GetMidpoints(out Point3d[] m); return m ?? Array.Empty<Point3d>(); }

    public static object ReadBeams(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var byH = AllBeams().ToDictionary(b => b.Handle, StringComparer.OrdinalIgnoreCase);
        return (handles ?? Array.Empty<string>()).Select(h =>
        {
            if (!byH.TryGetValue(h?.Trim() ?? "", out var b)) return (object)new { handle = h, status = "not a beam" };
            var d = Read(b);
            return new
            {
                handle = b.Handle, status = "ok", start = P(b.GetPointAtStart()), end = P(b.GetPointAtEnd()),
                section = b.ProfSectionType + "#@\u00a7@#" + b.ProfSectionName, volume = Math.Round(b.Volume, 3), holes = b.NumberOfHoles,
                angle = SafeAngle(b), cs = SafeCs(b),
                held = d.ToDictionary(k => k.Key, k => k.Value.Comp)
            };
        }).ToList();
    }

    static object SafeAngle(Beam b) { try { return Math.Round(b.Angle, 6); } catch (Exception ex) { return "ERR " + ex.GetType().Name; } }
    static object SafeCs(Beam b)
    {
        try
        {
            var m = b.SysCSStart;
            m.GetCoordSystem(out var o, out var x, out var y, out var z);
            static double[] V(Autodesk.AdvanceSteel.Geometry.Vector3d v) => new[] { Math.Round(v.x, 4), Math.Round(v.y, 4), Math.Round(v.z, 4) };
            return new { x = V(x), y = V(y), z = V(z) };
        }
        catch (Exception ex) { return "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message; }
    }
}

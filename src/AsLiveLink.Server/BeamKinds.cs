using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using Autodesk.AdvanceSteel.Profiles;

namespace AsLiveLink.Server;

/// <summary>Shared create / update / delete core: XData-tagged, hash-diffed, all-or-nothing. Used by the newer object kinds.</summary>
public static class SyncCore
{
    public record Entry(int Index, string Hash, Func<FilerObject> Create, Action<FilerObject> Verify);

    public static string HashOf(string canonical) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..16];

    public static string F(double[] v) => string.Join(",", v.Select(x => x.ToString("R")));

    public static SyncResult Run(string comp, IReadOnlyList<Entry> entries)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>();
        int deleted = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var existing = SyncEngine.TaggedByIndex(comp);
            var wanted = entries.Select(e => e.Index).ToHashSet();
            foreach (var kv in existing.Where(k => !wanted.Contains(k.Key)).ToList())
            { { if (DatabaseManager.Open(kv.Value.Id, FilerObject.eOpenMode.kNormal) is { } __d) StudSync.DeleteWithOwnWelds(__d); }; deleted++; }

            foreach (var e in entries.OrderBy(x => x.Index))
            {
                var r = new ItemResult { Index = e.Index };
                try
                {
                    if (existing.TryGetValue(e.Index, out var ex))
                    {
                        if (ex.Hash == e.Hash) { r.Status = "unchanged"; r.Handle = ex.Id.Handle; results.Add(r); continue; }
                        { if (DatabaseManager.Open(ex.Id, FilerObject.eOpenMode.kNormal) is { } __d) StudSync.DeleteWithOwnWelds(__d); };
                        r.Status = "updated";
                    }
                    else r.Status = "created";

                    var fo = e.Create();
                    var oid = fo.WriteToDb();
                    if (oid == null || oid.IsNull()) throw new Exception("WriteToDb returned null ObjectId");
                    e.Verify(fo);
                    fo.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = e.Index, h = e.Hash })));
                    fo.markChanged(false);
                    fo.WriteToDb();
                    r.Handle = fo.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"SYNC item {e.Index} failed: {ex2.Message}"); }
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
        return new SyncResult { ComponentId = comp, Items = results.ToArray(), Deleted = deleted };
    }
}

public static class BeamKinds
{
    static readonly double[] DefaultZ = { 0, 0, 1 };

    static Point3d P(double[] v) => new Point3d(v[0], v[1], v[2]);
    static Vector3d V(double[] v) => new Vector3d(v[0], v[1], v[2]);
    static bool Finite(double[] v, int n = 3) => v != null && v.Length == n && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));
    static double Dist(double[] a, double[] b) => Math.Sqrt(a.Zip(b, (x, y) => (x - y) * (x - y)).Sum());
    static double Len(double[] v) => Math.Sqrt(v.Sum(x => x * x));

    static void CheckSection(int idx, string section)
    {
        if (string.IsNullOrWhiteSpace(section) || !section.Contains("#@§@#")) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: Section must be 'Type#@§@#Size'");
        var pt = ProfilesManager.GetProfileType(new ProfileName(section));
        if (pt == null || pt.Type.ToString() == "Dummy") throw new RpcException(ErrorCodes.Rejected, $"item {idx}: unknown section '{section}'");
    }

    static void CheckComp(string comp, Array items)
    {
        if (string.IsNullOrWhiteSpace(comp)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
    }

    static void CheckZ(int idx, double[] z)
    {
        if (z != null && (!Finite(z) || Len(z) < 1e-9)) throw new RpcException(ErrorCodes.Rejected, $"item {idx}: ZAxis must be a non-zero x,y,z vector");
    }

    static void CheckUnique(IEnumerable<int> idx)
    {
        var seen = new HashSet<int>();
        foreach (var i in idx) if (!seen.Add(i)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {i}");
    }

    // ---- Bent beam (arc through 3 points) ----
    public static SyncResult SyncBent(BentBeamSyncRequest req)
    {
        CheckComp(req.ComponentId, req.Items);
        CheckUnique(req.Items.Select(i => i.Index));
        foreach (var b in req.Items)
        {
            if (!Finite(b.Start) || !Finite(b.OnArc) || !Finite(b.End)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Start/OnArc/End must be finite x,y,z");
            CheckZ(b.Index, b.ZAxis); CheckSection(b.Index, b.Section);
            if (double.IsNaN(b.Angle) || double.IsInfinity(b.Angle)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Angle must be a finite number of degrees");
            SyncEngine.ValidateProps(b.Index, b.Properties);
            if (b.RefAxis != null && !SyncEngine.RefAxisNames.ContainsKey(b.RefAxis)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: RefAxis must be one of {string.Join(", ", SyncEngine.RefAxisNames.Keys)}");
            if (Dist(b.Start, b.OnArc) < 1e-6 || Dist(b.OnArc, b.End) < 1e-6 || Dist(b.Start, b.End) < 1e-6)
                throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Start, OnArc and End must be three distinct points");
            var u = b.OnArc.Zip(b.Start, (x, y) => x - y).ToArray(); var w = b.End.Zip(b.Start, (x, y) => x - y).ToArray();
            var cross = new[] { u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0] };
            if (Len(cross) < 1e-6 * Len(u) * Len(w)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: the three points are collinear (no arc)");
        }
        var entries = req.Items.Select(b =>
        {
            var z = b.ZAxis ?? DefaultZ;
            var refKey = string.IsNullOrEmpty(b.RefAxis) ? "sysSys" : b.RefAxis;
            var h = SyncCore.HashOf($"bent|{b.Section}|{SyncCore.F(b.Start)}|{SyncCore.F(b.OnArc)}|{SyncCore.F(b.End)}|{SyncCore.F(z)}" + (refKey == "sysSys" ? "" : "|ref=" + refKey) + (b.Angle == 0 ? "" : "|angle=" + b.Angle.ToString("R", System.Globalization.CultureInfo.InvariantCulture)) + SyncEngine.PropsHash(b.Properties));
            return new SyncCore.Entry(b.Index, h,
                () => new BentBeam(b.Section, V(z), P(b.Start), P(b.OnArc), P(b.End)),
                fo =>
                {
                    if (fo is not Beam bm || bm.ProfName != b.Section) throw new Exception($"section read-back mismatch: '{(fo as Beam)?.ProfName}'");
                    if (refKey != "sysSys")
                    {
                        bm.RefAxis = (dynamic)Enum.Parse(typeof(Beam).GetProperty("RefAxis")!.PropertyType, SyncEngine.RefAxisNames[refKey]);
                        bm.WriteToDb();
                        if (bm.RefAxis.ToString() != SyncEngine.RefAxisNames[refKey]) throw new Exception($"RefAxis read-back mismatch: {bm.RefAxis}");
                    }
                    ApplyAngle(bm, "bent", b.Angle);
                    SyncEngine.ApplyProps(bm, b.Properties);
                });
        }).ToList();
        return SyncCore.Run(req.ComponentId, entries);
    }

    /// <summary>Phase 4.10b section rotation. Probe (AS2027): the Angle setter (radians) turns straight and poly beams and reads back,
    /// but does nothing on bent beams; SetXRotation(degrees) turns bent beams (Angle still reads 0). Straight beams are turned
    /// through the orientation vector before creation instead (see SyncEngine.RotateAbout), so they never get here.</summary>
    static void ApplyAngle(Beam bm, string kind, double deg)
    {
        if (deg == 0) return;
        if (kind == "bent")
        {
            var rc = bm.SetXRotation(deg); bm.WriteToDb();
            SpikeLog.Write($"TRACE bent angle {deg} -> SetXRotation rc {rc}");
            if (rc != 1) throw new Exception($"SetXRotation({deg}) returned {rc}");
            return;
        }
        double want = deg * Math.PI / 180;
        bm.Angle = want; bm.WriteToDb();
        if (Math.Abs(Math.IEEERemainder(bm.Angle - want, 2 * Math.PI)) > 1e-6) throw new Exception($"angle read-back mismatch: {bm.Angle} rad for {deg} deg");
    }

    // ---- Poly beam (open polyline) ----
    public static SyncResult SyncPoly(PolyBeamSyncRequest req)
    {
        CheckComp(req.ComponentId, req.Items);
        CheckUnique(req.Items.Select(i => i.Index));
        foreach (var b in req.Items)
        {
            if (b.Points == null || b.Points.Length < 2 || b.Points.Any(p => !Finite(p))) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Points must be at least 2 finite x,y,z vertices");
            for (int i = 0; i + 1 < b.Points.Length; i++)
                if (Dist(b.Points[i], b.Points[i + 1]) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: consecutive duplicate vertices at {i}");
            CheckZ(b.Index, b.ZAxis); CheckSection(b.Index, b.Section);
            if (double.IsNaN(b.Angle) || double.IsInfinity(b.Angle)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Angle must be a finite number of degrees");
            SyncEngine.ValidateProps(b.Index, b.Properties);
            if (b.RefAxis != null && !SyncEngine.RefAxisNames.ContainsKey(b.RefAxis)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: RefAxis must be one of {string.Join(", ", SyncEngine.RefAxisNames.Keys)}");
        }
        var entries = req.Items.Select(b =>
        {
            var z = b.ZAxis ?? DefaultZ;
            var refKey = string.IsNullOrEmpty(b.RefAxis) ? "sysSys" : b.RefAxis;
            var h = SyncCore.HashOf($"poly|{b.Section}|{string.Join(";", b.Points.Select(SyncCore.F))}|{SyncCore.F(z)}" + (refKey == "sysSys" ? "" : "|ref=" + refKey) + (b.Angle == 0 ? "" : "|angle=" + b.Angle.ToString("R", System.Globalization.CultureInfo.InvariantCulture)) + (b.Mirror ? "|mirror" : "") + SyncEngine.PropsHash(b.Properties));
            return new SyncCore.Entry(b.Index, h,
                () =>
                {
                    var pts = b.Points.Select(P).ToArray();
                    var line = new Polyline3d(pts, new double[pts.Length], false, V(z), false, 1e-6, false, false);
                    return new PolyBeam(b.Section, line, V(z));
                },
                fo =>
                {
                    if (fo is not Beam bm || bm.ProfName != b.Section) throw new Exception($"section read-back mismatch: '{(fo as Beam)?.ProfName}'");
                    if (refKey != "sysSys")
                    {
                        bm.RefAxis = (dynamic)Enum.Parse(typeof(Beam).GetProperty("RefAxis")!.PropertyType, SyncEngine.RefAxisNames[refKey]);
                        bm.WriteToDb();
                        if (bm.RefAxis.ToString() != SyncEngine.RefAxisNames[refKey]) throw new Exception($"RefAxis read-back mismatch: {bm.RefAxis}");
                    }
                    if (b.Mirror)
                    {
                        // 2026-12-07 (user: poly beam mirror did nothing - PolyBeam had no mirror input): same order as straight
                        // beams, RefAxis first, then mirror
                        bm.SetCrossSectionMirrored(true, null); bm.WriteToDb();
                        if (!bm.IsCrossSectionMirrored) throw new Exception("mirror read-back mismatch: IsCrossSectionMirrored is false");
                    }
                    ApplyAngle(bm, "poly", b.Angle);
                    SyncEngine.ApplyProps(bm, b.Properties);
                });
        }).ToList();
        return SyncCore.Run(req.ComponentId, entries);
    }

    // ---- Tapered beam (welded, height changes along the length) ----
    public static SyncResult SyncTapered(TaperedBeamSyncRequest req)
    {
        CheckComp(req.ComponentId, req.Items);
        CheckUnique(req.Items.Select(i => i.Index));
        foreach (var b in req.Items)
        {
            if (!Finite(b.Start) || !Finite(b.End)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Start/End must be finite x,y,z");
            if (Dist(b.Start, b.End) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Start == End");
            CheckZ(b.Index, b.ZAxis);
            if (!(b.StartHeight > 0) || !(b.EndHeight > 0) || !(b.WebThickness > 0) || double.IsInfinity(b.StartHeight + b.EndHeight + b.WebThickness))
                throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: StartHeight, EndHeight and WebThickness must be > 0");
        }
        var entries = req.Items.Select(b =>
        {
            var z = b.ZAxis ?? DefaultZ;
            var h = SyncCore.HashOf($"tapered|{SyncCore.F(b.Start)}|{SyncCore.F(b.End)}|{SyncCore.F(z)}|{b.StartHeight:R}|{b.EndHeight:R}|{b.WebThickness:R}");
            return new SyncCore.Entry(b.Index, h,
                () => new BeamTapered(P(b.Start), P(b.End), V(z), b.StartHeight, b.EndHeight, b.WebThickness),
                fo =>
                {
                    var expected = Dist(b.Start, b.End);
                    var len = (fo as Beam)?.SysLength ?? double.NaN;
                    if (double.IsNaN(len) || Math.Abs(len - expected) > 1e-3) throw new Exception($"length read-back mismatch: {len} vs {expected}");
                });
        }).ToList();
        return SyncCore.Run(req.ComponentId, entries);
    }

    // ---- Mixed beams from curves (Phase 4.2 Beam.ByCurve): one component owns straight, bent and poly beams ----
    public static SyncResult SyncCurve(CurveBeamSyncRequest req)
    {
        CheckComp(req.ComponentId, req.Items);
        CheckUnique(req.Items.Select(i => i.Index));
        foreach (var b in req.Items)
        {
            var pts = b.Points;
            if (pts == null || pts.Any(p => !Finite(p))) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Points must be finite x,y,z");
            switch (b.Kind)
            {
                case "straight":
                    if (pts.Length != 2 || Dist(pts[0], pts[1]) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: straight needs 2 distinct points");
                    break;
                case "bent":
                {
                    if (pts.Length != 3 || Dist(pts[0], pts[1]) < 1e-6 || Dist(pts[1], pts[2]) < 1e-6 || Dist(pts[0], pts[2]) < 1e-6)
                        throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: bent needs 3 distinct points (start, on arc, end)");
                    var u = pts[1].Zip(pts[0], (x, y) => x - y).ToArray(); var w = pts[2].Zip(pts[0], (x, y) => x - y).ToArray();
                    var cross = new[] { u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0] };
                    if (Len(cross) < 1e-6 * Len(u) * Len(w)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: the three arc points are collinear");
                    break;
                }
                case "poly":
                    if (pts.Length < 2) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: poly needs at least 2 vertices");
                    for (int i = 0; i + 1 < pts.Length; i++)
                        if (Dist(pts[i], pts[i + 1]) < 1e-6) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: consecutive duplicate vertices at {i}");
                    break;
                default: throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Kind must be straight, bent or poly");
            }
            CheckZ(b.Index, b.ZAxis); CheckSection(b.Index, b.Section);
            if (double.IsNaN(b.Angle) || double.IsInfinity(b.Angle)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Angle must be a finite number of degrees");
            SyncEngine.ValidateProps(b.Index, b.Properties);
            if (b.RefAxis != null && !SyncEngine.RefAxisNames.ContainsKey(b.RefAxis)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: RefAxis must be one of {string.Join(", ", SyncEngine.RefAxisNames.Keys)}");
        }
        var entries = req.Items.Select(b =>
        {
            var z = b.ZAxis ?? DefaultZ;
            var refKey = string.IsNullOrEmpty(b.RefAxis) ? "sysSys" : b.RefAxis;
            var zc = b.Kind == "straight" && b.Angle != 0 ? SyncEngine.RotateAbout(z, b.Points[1].Zip(b.Points[0], (x, y) => x - y).ToArray(), b.Angle) : z;
            var h = SyncCore.HashOf($"curve|{b.Kind}|{b.Section}|{string.Join(";", b.Points.Select(SyncCore.F))}|{SyncCore.F(z)}" + (refKey == "sysSys" ? "" : "|ref=" + refKey) + (b.Angle == 0 ? "" : "|angle=" + b.Angle.ToString("R", System.Globalization.CultureInfo.InvariantCulture)) + SyncEngine.PropsHash(b.Properties));
            return new SyncCore.Entry(b.Index, h,
                () =>
                {
                    var p = b.Points.Select(P).ToArray();
                    return b.Kind switch
                    {
                        "straight" => new StraightBeam(b.Section, p[0], p[1], V(zc)),
                        "bent" => new BentBeam(b.Section, V(z), p[0], p[1], p[2]),
                        _ => (FilerObject)new PolyBeam(b.Section, new Polyline3d(p, new double[p.Length], false, V(z), false, 1e-6, false, false), V(z)),
                    };
                },
                fo =>
                {
                    if (fo is not Beam bm || bm.ProfName != b.Section) throw new Exception($"section read-back mismatch: '{(fo as Beam)?.ProfName}'");
                    var kindOk = b.Kind switch { "straight" => fo is StraightBeam, "bent" => fo is BentBeam, _ => fo is PolyBeam };
                    if (!kindOk) throw new Exception($"kind read-back mismatch: {fo.GetType().Name}");
                    if (b.Kind == "straight")
                    {
                        var expected = Dist(b.Points[0], b.Points[1]);
                        if (Math.Abs(bm.SysLength - expected) > 1e-3) throw new Exception($"length read-back mismatch: {bm.SysLength} vs {expected}");
                    }
                    if (refKey != "sysSys")
                    {
                        bm.RefAxis = (dynamic)Enum.Parse(typeof(Beam).GetProperty("RefAxis")!.PropertyType, SyncEngine.RefAxisNames[refKey]);
                        bm.WriteToDb();
                        if (bm.RefAxis.ToString() != SyncEngine.RefAxisNames[refKey]) throw new Exception($"RefAxis read-back mismatch: {bm.RefAxis}");
                    }
                    if (b.Kind != "straight") ApplyAngle(bm, b.Kind, b.Angle);
                    SyncEngine.ApplyProps(bm, b.Properties);
                });
        }).ToList();
        return SyncCore.Run(req.ComponentId, entries);
    }
}

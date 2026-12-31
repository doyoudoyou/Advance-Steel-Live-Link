using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>J1 native AS joints (connection boxes), after the J0-J0e probes (measured).
/// - Catalog: Connection Vault palette (ConnectionVaultData.xml): rule name from "_AstM4CrConByVb_ rule" + "Selection order".
/// - Create: new UserAutoConstructionObject(rule, [(input, point)], []) -> WriteToDb -> parameters via IJoint.Save() /
///   IFiler.WriteItem / Load -> UpdateDrivenConstruction. Points are automatic (J0e: the points did not matter for a fin plate).
/// - Read: IJoint.Save().GetItems() (never RuleParameterSet getters: ASId crashes AS).
/// - Every rebuild gives the created objects new handles, so they are always re-read from the joint, never stored.
/// - AS builds a joint even on members that do not touch (J0e), so inputs are checked here first.</summary>
public static class JointSync
{
    const string PropsX = "ASLL_JPROPS";
    /// <summary>Max system-line distance between the first input and every other input (heuristic, J1).</summary>
    public const double MaxGap = 600;

    // ------------------------------------------------------------------ catalog
    public record Entry(string Rule, string Description, string Category, string Selection, string Region);
    static List<Entry> catalog; static List<AsLiveLink.Contracts.JointCatalogEntry> catalogSrc;

    /// <summary>Connection Vault palette, parsed by the shared Contracts reader (also used by the GH Joint.List drop-down).</summary>
    public static List<Entry> Catalog()
    {
        var src = AsLiveLink.Contracts.JointCatalogFile.Read();
        if (catalog != null && ReferenceEquals(src, catalogSrc)) return catalog;
        catalogSrc = src;
        return catalog = src.Select(e => new Entry(e.Rule, e.Description, e.Category, e.Selection, e.Region)).ToList();
    }

    public const string CutAtObjectRule = "FitterJoint", MitreRule = "FitterJoint2";
    /// <summary>Joints that only add cut features to their input beams (no plates/bolts): checked by body volume, not CreatedObjects.</summary>
    static bool IsCutJoint(string rule) => rule == CutAtObjectRule || rule == MitreRule;

    /// <summary>Cut joints: the beam to cut (2nd input) must change body (cut back, or lengthened to meet) and keep some;
    /// Mitre must change both inputs.</summary>
    static void CheckCut(string rule, IReadOnlyList<Beam> beams, IReadOnlyList<double> v0, IReadOnlyList<(Point3d min, Point3d max)> b0)
    {
        for (int i = 0; i < beams.Count; i++)
        {
            bool mustCut = i == 1 || (rule == MitreRule && i == 0);
            double v1 = beams[i].Volume;
            var bx = BodyBox(beams[i]);
            SpikeLog.Write($"TRACE cutjoint {rule} {beams[i].Handle} volume {v0[i]:F0} -> {v1:F0}");
            if (!(v1 > 1e-3)) throw new Exception($"{rule} removed the whole beam {beams[i].Handle}");
            bool boxSame = D(bx.min, b0[i].min) < 0.01 && D(bx.max, b0[i].max) < 0.01;
            if (mustCut && !(Math.Abs(v0[i] - v1) > 1e-3) && boxSame) throw new Exception($"{rule} did not change beam {beams[i].Handle} (body unchanged): the beams may not meet");
        }
    }

    // ------------------------------------------------------------------ cut joints: own tags on their BeamShortening features
    /// <summary>Canvas finding (Phase 4.8): when an input beam of a Cut at object / Mitre joint is rebuilt by another component,
    /// Advance Steel deletes the joint but leaves its BeamShortening on the other beam; the next solve then stacked a second cut.
    /// The features are tagged with their component so such orphans can be found and removed.</summary>
    const string CutJX = "ASLL_CUTJ";

    static List<(Beam b, FeatureObject f, string comp, string joint)> CutTagged()
    {
        var res = new List<(Beam, FeatureObject, string, string)>();
        foreach (var b in All().Values.OfType<Beam>().ToList())
            foreach (var fid in b.GetFeatures(false))
            {
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is not FeatureObject f) continue;
                byte[] raw = null; try { raw = f.getXData(CutJX); } catch { }
                if (raw == null || raw.Length == 0) continue;
                try { using var d = JsonDocument.Parse(raw); res.Add((b, f, d.RootElement.GetProperty("c").GetString(), d.RootElement.GetProperty("j").GetString())); }
                catch { }
            }
        return res;
    }

    static void TagCuts(UserAutoConstructionObject j, string comp)
    {
        if (!IsCutJoint(j.NewRuleTypeRunName)) return;
        foreach (var o in j.CreatedObjects ?? Enumerable.Empty<FilerObject>())
            if (o is FeatureObject f)
            {
                f.setXData(CutJX, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, j = j.Handle })));
                f.markChanged(false); f.WriteToDb();
            }
    }

    /// <summary>Remove this component's cut features whose joint is gone (all = every one of them).</summary>
    public static int CleanCuts(string comp, bool all)
    {
        var live = All().Values.OfType<UserAutoConstructionObject>().Select(x => x.Handle).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int n = 0;
        foreach (var g in CutTagged().Where(x => x.comp == comp && (all || !live.Contains(x.joint))).GroupBy(x => x.b.Handle))
        {
            var b = g.First().b;
            foreach (var x in g) { SpikeLog.Write($"TRACE cutjoint orphan cut {x.f.Handle} on {b.Handle} (joint {x.joint}) removed"); b.DelFeature(x.f); n++; }
            b.WriteToDb();
        }
        return n;
    }

    /// <summary>Bake: the cuts stay as plain native features.</summary>
    public static int UntagCuts(string comp)
    {
        int n = 0;
        foreach (var x in CutTagged().Where(x => x.comp == comp)) { x.f.removeXData(CutJX); x.f.markChanged(false); x.f.WriteToDb(); n++; }
        return n;
    }

    // ------------------------------------------------------------------ Phase 4.8b: bent beams in cut joints
    /// <summary>System line as a polyline: straight = 2 points; bent = the arc sampled every ~2 degrees (min 16 segments).</summary>
    static List<Point3d> Axis(Beam b)
    {
        if (b is not BentBeamBase bb) return new List<Point3d> { b.GetPointAtStart(), b.GetPointAtEnd() };
        bb.Get3dSystemlineArc(out CircArc3d a, true);
        var c = a.Center; var n = a.Normal; double r = a.Radius, ang = a.IncludedAngle;
        var u = new Vector3d(a.StartPoint.x - c.x, a.StartPoint.y - c.y, a.StartPoint.z - c.z).Normalize();
        var v = n.CrossProduct(u).Normalize();
        // direction: the arc must go from StartPoint through MidPoint
        var m = a.MidPoint; double h = ang / 2;
        var tryM = new Point3d(c.x + r * (Math.Cos(h) * u.x + Math.Sin(h) * v.x), c.y + r * (Math.Cos(h) * u.y + Math.Sin(h) * v.y), c.z + r * (Math.Cos(h) * u.z + Math.Sin(h) * v.z));
        if (D(tryM, m) > 1e-3 * Math.Max(1, r)) v = v.Negate();
        int k = Math.Max(16, (int)Math.Ceiling(ang / (Math.PI / 90)));
        var res = new List<Point3d>();
        for (int i = 0; i <= k; i++)
        {
            double t = ang * i / k;
            res.Add(new Point3d(c.x + r * (Math.Cos(t) * u.x + Math.Sin(t) * v.x), c.y + r * (Math.Cos(t) * u.y + Math.Sin(t) * v.y), c.z + r * (Math.Cos(t) * u.z + Math.Sin(t) * v.z)));
        }
        return res;
    }

    static Point3d OnSeg(Point3d p, Point3d a, Point3d b)
    {
        double ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, L2 = ux * ux + uy * uy + uz * uz;
        double t = L2 < 1e-12 ? 0 : Math.Clamp(((p.x - a.x) * ux + (p.y - a.y) * uy + (p.z - a.z) * uz) / L2, 0, 1);
        return new Point3d(a.x + t * ux, a.y + t * uy, a.z + t * uz);
    }
    static Point3d OnPoly(Point3d p, List<Point3d> pl)
    {
        var best = pl[0]; double bd = double.MaxValue;
        for (int i = 0; i + 1 < pl.Count; i++) { var q = OnSeg(p, pl[i], pl[i + 1]); var d = D(p, q); if (d < bd) { bd = d; best = q; } }
        return best;
    }
    static (double d, Point3d onA, Point3d onB) PolyDist(List<Point3d> a, List<Point3d> b)
    {
        (double, Point3d, Point3d) best = (double.MaxValue, a[0], b[0]);
        for (int i = 0; i + 1 < a.Count; i++)
            for (int j = 0; j + 1 < b.Count; j++)
            {
                var d = SegDist(a[i], a[i + 1], b[j], b[j + 1]);
                if (d < best.Item1) { var pb = OnSeg(OnSeg(b[j], a[i], a[i + 1]), b[j], b[j + 1]); best = (d, OnPoly(pb, a), pb); }
            }
        return best;
    }

    /// <summary>Cut joint pick points with bent beams: beam to cut = its end nearer the other beam's system line;
    /// beam to cut against = the point of its system line nearest that end (same rule as Drivers for straight beams).</summary>
    static List<Tuple<FilerObject, Point3d>> CutDrivers(List<Beam> ins)
    {
        var a = Axis(ins[0]); var s = ins[1].GetPointAtStart(); var e = ins[1].GetPointAtEnd();
        var end = D(s, OnPoly(s, a)) <= D(e, OnPoly(e, a)) ? s : e;
        return new List<Tuple<FilerObject, Point3d>> { Tuple.Create<FilerObject, Point3d>(ins[0], OnPoly(end, a)), Tuple.Create<FilerObject, Point3d>(ins[1], end) };
    }

    public static object ListCatalog() => new { joints = Catalog().Select(e => new { rule = e.Rule, description = e.Description, category = e.Category, selection = e.Selection, region = e.Region }) };

    /// <summary>(required, max) number of inputs from the selection text "1. Beam, 2. Beam (optional)". Null if unknown.</summary>
    public static (int min, int max)? InputCount(string selection)
    {
        var parts = SelectionParts(selection).Where(p => !IsPointPart(p)).ToList();
        if (parts.Count == 0) return null;
        return (parts.Count(p => !p.Contains("optional", StringComparison.OrdinalIgnoreCase)), parts.Count);
    }

    static List<string> SelectionParts(string selection) => string.IsNullOrWhiteSpace(selection) ? new List<string>()
        : Regex.Split(selection, @"(?=\b\d+\.?\s)").Select(x => x.Trim().TrimEnd(',')).Where(x => Regex.IsMatch(x, @"^\d+")).ToList();

    /// <summary>J4: a selection entry that asks for a point ("2. Point", "3. Start point for diagonal", "2. Reference point (optional)").</summary>
    static bool IsPointPart(string p) => Regex.IsMatch(p, @"\bpoint\b", RegexOptions.IgnoreCase);

    /// <summary>J4: (required, max) number of points the selection asks for; mixed entries ("Object or reference point") count as -1 (unsupported).</summary>
    public static (int min, int max) PointCount(string selection)
    {
        var pp = SelectionParts(selection).Where(IsPointPart).ToList();
        if (pp.Any(p => Regex.IsMatch(p, @"\bobject\b", RegexOptions.IgnoreCase))) return (-1, -1);
        return (pp.Count(p => !p.Contains("optional", StringComparison.OrdinalIgnoreCase)), pp.Count);
    }

    /// <summary>J4: AS turns each joint point into a UserDefinedPoint input object (probe debug.joints.points).</summary>
    static bool IsPointObject(FilerObject o) => o != null && o.GetType().Name == "UserDefinedPoint";

    // ------------------------------------------------------------------ helpers
    static Dictionary<string, FilerObject> All()
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var d = new Dictionary<string, FilerObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids) { var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal); if (fo != null) d[fo.Handle] = fo; }
        return d;
    }

    static Dictionary<string, object> Params(UserAutoConstructionObject j)
    {
        using var f = ((IJoint)j).Save();
        return f.GetItems().ToDictionary(k => k.Key, k => k.Value);
    }

    public static string Text(object v) => v switch
    {
        null => "",
        double x => x.ToString("R", CultureInfo.InvariantCulture),
        float x => x.ToString("R", CultureInfo.InvariantCulture),
        IFormattable x => x.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? ""
    };

    /// <summary>Text -> value of the same CLR type as the joint's current value. Throws with a reason.</summary>
    static object Convert(string name, object current, string text)
    {
        var t = text.Trim();
        switch (current)
        {
            case double:
                if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || double.IsNaN(d) || double.IsInfinity(d)) throw new Exception($"parameter {name} needs a number, got '{text}'");
                return d;
            case int:
                if (!int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) throw new Exception($"parameter {name} needs a whole number (an option index), got '{text}'");
                return i;
            case bool:
                if (t == "1" || t.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
                if (t == "0" || t.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
                throw new Exception($"parameter {name} needs true/false, got '{text}'");
            case string:
                return text;
            default:
                throw new Exception($"parameter {name} has type {current?.GetType().Name ?? "null"}, which Live Link does not write");
        }
    }

    static bool Same(object a, object b) => a is double x && b is double y ? Math.Abs(x - y) <= 1e-6 * Math.Max(1, Math.Abs(y)) : Equals(a, b);

    /// <summary>Write the parameters, rebuild the joint and read every one back. Throws on any problem.</summary>
    static void Apply(UserAutoConstructionObject j, Dictionary<string, string> prms)
    {
        if (prms == null || prms.Count == 0) return;
        var filer = ((IJoint)j).Save();
        var items = filer.GetItems();
        var want = new Dictionary<string, object>();
        foreach (var kv in prms)
        {
            if (!items.TryGetValue(kv.Key, out var cur)) throw new Exception($"joint {j.NewRuleTypeRunName} has no parameter '{kv.Key}' (names are case-sensitive; see Joint.Deconstruct)");
            want[kv.Key] = Convert(kv.Key, cur, kv.Value);
        }
        foreach (var kv in want) filer.WriteItem(kv.Value, kv.Key);
        ((IJoint)j).Load(filer);
        ((IJoint)j).UpdateDrivenConstruction();
        var back = Params(j);
        foreach (var kv in want)
            if (!back.TryGetValue(kv.Key, out var got) || !Same(got, kv.Value))
                throw new Exception($"parameter {kv.Key} read-back {Text(got)}, expected {Text(kv.Value)} (Advance Steel may not accept this value)");
    }

    /// <summary>Delete a joint and everything it created (Live Link components only). Returns objects removed.</summary>
    public static int DeleteJoint(UserAutoConstructionObject j)
    {
        var created = (j.CreatedObjects ?? Enumerable.Empty<FilerObject>()).Select(c => c.Handle).ToList();
        // J4: the joint's point objects (UserDefinedPoint inputs) were made for this joint only; remove them too
        try { created.AddRange((j.InputObjects ?? Enumerable.Empty<FilerObject>()).Where(IsPointObject).Select(o => o.Handle)); } catch { }
        SpikeLog.Write($"TRACE joint delete {j.Handle} created+points [{string.Join(",", created)}]");
        // Cut at object / Mitre create BeamShortening features on their input beams; features are not in
        // GetModelObjectIds (CopeSync), so remove them through the owning beam (measured: left behind otherwise).
        int n = 1;
        var createdSet = created.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var b in (j.InputObjects ?? Enumerable.Empty<FilerObject>()).OfType<Beam>().ToList())
        {
            bool any = false;
            foreach (var fid in b.GetFeatures(false))
                if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is FeatureObject f && createdSet.Contains(f.Handle))
                { b.DelFeature(f); createdSet.Remove(f.Handle); any = true; n++; }
            if (any) b.WriteToDb();
        }
        created = created.Where(createdSet.Contains).ToList();
        j.DelFromDb();
        var all = All();
        foreach (var h in created)
            if (all.TryGetValue(h, out var fo))
            {
                try { if (fo is Connector) StudSync.DeleteWithOwnWelds(fo); else fo.DelFromDb(); n++; }
                catch (Exception ex) { SpikeLog.Write($"TRACE joint delete leftover {h} failed: {ex.Message}"); }
            }
        return n;
    }

    /// <summary>Component deleted: remove its joints and what they created (before the generic tagged-object pass).</summary>
    public static int DeleteAll(string comp)
    {
        int n = 0;
        foreach (var j in All().Values.OfType<UserAutoConstructionObject>().ToList())
            if (ReadTag(j) is { } t && t.Comp == comp) n += DeleteJoint(j);
        n += CleanCuts(comp, true);
        return n;
    }

    static Point3d Proj(Point3d p, Point3d a, Point3d b)
    {
        double ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, L2 = ux * ux + uy * uy + uz * uz;
        if (L2 < 1e-12) return a;
        double t = ((p.x - a.x) * ux + (p.y - a.y) * uy + (p.z - a.z) * uz) / L2;
        return new Point3d(a.x + t * ux, a.y + t * uy, a.z + t * uz);
    }
    static double D(Point3d a, Point3d b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z));

    /// <summary>Closest distance between two finite segments.</summary>
    static double SegDist(Point3d p1, Point3d q1, Point3d p2, Point3d q2)
    {
        double[] d1 = { q1.x - p1.x, q1.y - p1.y, q1.z - p1.z }, d2 = { q2.x - p2.x, q2.y - p2.y, q2.z - p2.z }, r = { p1.x - p2.x, p1.y - p2.y, p1.z - p2.z };
        double Dot(double[] u, double[] v) => u[0] * v[0] + u[1] * v[1] + u[2] * v[2];
        double a = Dot(d1, d1), e = Dot(d2, d2), f = Dot(d2, r), s, t;
        if (a < 1e-12 && e < 1e-12) return D(p1, p2);
        if (a < 1e-12) { s = 0; t = Math.Clamp(f / e, 0, 1); }
        else
        {
            double c = Dot(d1, r);
            if (e < 1e-12) { t = 0; s = Math.Clamp(-c / a, 0, 1); }
            else
            {
                double b = Dot(d1, d2), den = a * e - b * b;
                s = den > 1e-12 ? Math.Clamp((b * f - c * e) / den, 0, 1) : 0;
                t = (b * s + f) / e;
                if (t < 0) { t = 0; s = Math.Clamp(-c / a, 0, 1); } else if (t > 1) { t = 1; s = Math.Clamp((b - c) / a, 0, 1); }
            }
        }
        var c1 = new Point3d(p1.x + d1[0] * s, p1.y + d1[1] * s, p1.z + d1[2] * s);
        var c2 = new Point3d(p2.x + d2[0] * t, p2.y + d2[1] * t, p2.z + d2[2] * t);
        return D(c1, c2);
    }

    /// <summary>J2: the end of a single-input member the joint goes on: nearest to the given point; without a point the
    /// lower end of a vertical-ish member (column base), else the start point.</summary>
    public static Point3d SingleEnd(Beam b, double[] point)
    {
        var s = b.GetPointAtStart(); var e = b.GetPointAtEnd();
        if (point != null) { var p = new Point3d(point[0], point[1], point[2]); return D(s, p) <= D(e, p) ? s : e; }
        double len = D(s, e), dz = Math.Abs(e.z - s.z);
        if (len > 1e-9 && dz / len > 0.7) return s.z <= e.z ? s : e;
        return s;
    }

    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext BodyNormal =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");

    /// <summary>J2: the centre of the box around the plates the joint created must be within 1000 mm of the chosen end;
    /// otherwise Advance Steel put the joint somewhere else (e.g. the other end).</summary>
    static double PlatesFromEnd(UserAutoConstructionObject j, Point3d end)
    {
        var pts = new List<Point3d>();
        foreach (var c in j.CreatedObjects ?? Enumerable.Empty<FilerObject>())
            if (c is PlateBase pl)
                try { pts.AddRange(pl.GetModeler(BodyNormal).Vertices); } catch { }
        if (pts.Count == 0) return 0;
        var ctr = new Point3d((pts.Min(q => q.x) + pts.Max(q => q.x)) / 2, (pts.Min(q => q.y) + pts.Max(q => q.y)) / 2, (pts.Min(q => q.z) + pts.Max(q => q.z)) / 2);
        return D(ctr, end);
    }

    /// <summary>Automatic pick points (J0d): first input = projection of the second input's nearer end on it; other inputs =
    /// their end nearest the first input's axis; a single input = its start point.</summary>
    static List<Tuple<FilerObject, Point3d>> Drivers(List<Beam> ins, double[] point)
    {
        var res = new List<Tuple<FilerObject, Point3d>>();
        if (ins.Count == 1) { res.Add(Tuple.Create<FilerObject, Point3d>(ins[0], SingleEnd(ins[0], point))); return res; }
        var m0 = ins[0].GetPointAtStart(); var m1 = ins[0].GetPointAtEnd();
        var ends = ins.Skip(1).Select(b => { var s = b.GetPointAtStart(); var e = b.GetPointAtEnd(); return D(s, Proj(s, m0, m1)) <= D(e, Proj(e, m0, m1)) ? s : e; }).ToList();
        res.Add(Tuple.Create<FilerObject, Point3d>(ins[0], Proj(ends[0], m0, m1)));
        for (int i = 1; i < ins.Count; i++) res.Add(Tuple.Create<FilerObject, Point3d>(ins[i], ends[i - 1]));
        return res;
    }

    // ------------------------------------------------------------------ J3: plate inputs
    /// <summary>Axis-aligned box of a part's kNormal body (plates).</summary>
    static (Point3d min, Point3d max) BodyBox(AtomicElement a)
    {
        var v = a.GetModeler(BodyNormal).Vertices.ToArray();
        if (v.Length == 0) throw new Exception($"{a.Handle}: no body");
        return (new Point3d(v.Min(q => q.x), v.Min(q => q.y), v.Min(q => q.z)), new Point3d(v.Max(q => q.x), v.Max(q => q.y), v.Max(q => q.z)));
    }
    static Point3d Clamp(Point3d p, (Point3d min, Point3d max) b) =>
        new(Math.Clamp(p.x, b.min.x, b.max.x), Math.Clamp(p.y, b.min.y, b.max.y), Math.Clamp(p.z, b.min.z, b.max.z));

    /// <summary>Closest point of a box to a segment, and the distance (segment sampled every ~10 mm, max 2000 samples).</summary>
    static (Point3d onBox, Point3d onSeg, double d) BoxSeg((Point3d min, Point3d max) b, Point3d s, Point3d e)
    {
        int n = (int)Math.Clamp(D(s, e) / 10, 1, 2000);
        (Point3d, Point3d, double) best = (s, s, double.MaxValue);
        for (int i = 0; i <= n; i++)
        {
            double t = (double)i / n;
            var p = new Point3d(s.x + (e.x - s.x) * t, s.y + (e.y - s.y) * t, s.z + (e.z - s.z) * t);
            var q = Clamp(p, b); var d = D(p, q);
            if (d < best.Item3) best = (q, p, d);
        }
        return best;
    }
    static double BoxBox((Point3d min, Point3d max) a, (Point3d min, Point3d max) b)
    {
        double G(double a0, double a1, double b0, double b1) => Math.Max(0, Math.Max(b0 - a1, a0 - b1));
        double gx = G(a.min.x, a.max.x, b.min.x, b.max.x), gy = G(a.min.y, a.max.y, b.min.y, b.max.y), gz = G(a.min.z, a.max.z, b.min.z, b.max.z);
        return Math.Sqrt(gx * gx + gy * gy + gz * gz);
    }

    /// <summary>J3 member: a straight beam (system line) or a plate (body box).</summary>
    record Member(AtomicElement Obj, Beam Beam, (Point3d min, Point3d max)? Box);

    /// <summary>Distance between two members (beam-beam: system lines; with a plate: plate body box).</summary>
    /// <summary>Gap between system lines of each ordered pair (against[i], cut[i]); read only.</summary>
    public static object PairGaps(string[] against, string[] cut)
    {
        if (against == null || cut == null || against.Length != cut.Length) throw new RpcException(ErrorCodes.InvalidParams, "against and cut must have the same length");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            var all = All();
            Member M(string h) => all.TryGetValue(h.Trim(), out var fo) ? fo switch { StraightBeam sb => new Member(sb, sb, null), BentBeamBase bb => new Member(bb, bb, null), _ => null } : null;
            return against.Select((h, i) => { var x = M(h); var y = M(cut[i]); return x == null || y == null ? (double?)null : Math.Round(Gap(x, y), 3); }).ToArray();
        }
    }

    /// <summary>2026-11-22 (BeamCut.AtObject with lists of different length): pairs (cut-against, beam to cut) per beam end,
    /// see below. Returns { cut, against (null when no end meets anything), end, gap }. Read only.</summary>
    public static object NearestPairs(string[] against, string[] cut, bool mitre = false)
    {
        if (against == null || cut == null || against.Length == 0 || cut.Length == 0) throw new RpcException(ErrorCodes.InvalidParams, "against and cut are required");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new List<object>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess(null, true))
        {
            var allObj = All();
            Member Open(string h)
            {
                if (!allObj.TryGetValue(h.Trim(), out var id)) throw new RpcException(ErrorCodes.Rejected, $"{h} is not in the model");
                return id switch
                {
                    StraightBeam sb => new Member(sb, sb, null),
                    BentBeamBase bb => new Member(bb, bb, null),
                    _ => throw new RpcException(ErrorCodes.Rejected, $"{h} is a {id.GetType().Name}; cut joints take straight or bent beams"),
                };
            }
            var A = against.Select(h => (h: h.Trim(), m: Open(h))).ToList();
            var seenPair = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            static string PairKey(string x, string y) { x = x.Trim(); y = y.Trim(); return string.Compare(x, y, StringComparison.OrdinalIgnoreCase) < 0 ? x + "|" + y : y + "|" + x; }
            // each END of a beam to cut gets its own pair: the nearest cut-against beam whose
            // closest point on this beam lies within MaxGap of that end. A beam between two columns is cut at both ends;
            // a cut-against beam crossing the middle of the beam is ignored.
            foreach (var hc in cut)
            {
                var mc = Open(hc); var axis = Axis(mc.Beam!);
                Point3d s0 = axis[0], s1 = axis[^1];
                var cand = A.Where(x => !x.h.Equals(hc.Trim(), StringComparison.OrdinalIgnoreCase)).Select(x =>
                {
                    var (g, onA, onB) = PolyDist(Axis(x.m.Beam!), axis);
                    bool atStart = D(onB, s0) <= D(onB, s1);
                    double toEnd = atStart ? D(onB, s0) : D(onB, s1);
                    return (x.h, g, end: atStart ? "start" : "end", toEnd);
                }).Where(x => x.g <= MaxGap && x.toEnd <= MaxGap).ToList();
                // Mitre (2026-11-22): a corner, so the other beam must meet with one of ITS ends too; the same two beams are
                // paired once even when both lists hold both (a whole frame connected to both inputs)
                if (mitre) cand = cand.Where(x =>
                {
                    var ax = Axis(A.First(y => y.h == x.h).m.Beam!);
                    var (_, onA, _) = PolyDist(ax, axis);
                    return Math.Min(D(onA, ax[0]), D(onA, ax[^1])) <= MaxGap && !seenPair.Contains(PairKey(x.h, hc));
                }).ToList();
                bool any = false;
                foreach (var end in new[] { "start", "end" })
                {
                    var best = cand.Where(x => x.end == end).OrderBy(x => x.g).ThenBy(x => x.toEnd).FirstOrDefault();
                    if (best.h == null) continue;
                    any = true;
                    if (mitre) seenPair.Add(PairKey(best.h, hc));
                    res.Add(new { cut = hc.Trim(), against = best.h, end, gap = Math.Round(best.g, 3) });
                }
                if (!any) res.Add(new { cut = hc.Trim(), against = (string)null, end = (string)null, gap = (double?)null });
            }
        }
        return res;
    }

    static double Gap(Member a, Member b)
    {
        if (a.Beam is BentBeamBase || b.Beam is BentBeamBase) return PolyDist(Axis(a.Beam!), Axis(b.Beam!)).d;
        if (a.Beam != null && b.Beam != null) return SegDist(a.Beam.GetPointAtStart(), a.Beam.GetPointAtEnd(), b.Beam.GetPointAtStart(), b.Beam.GetPointAtEnd());
        if (a.Box != null && b.Box != null) return BoxBox(a.Box.Value, b.Box.Value);
        var (box, bm) = a.Box != null ? (a.Box.Value, b.Beam!) : (b.Box!.Value, a.Beam!);
        return BoxSeg(box, bm.GetPointAtStart(), bm.GetPointAtEnd()).d;
    }

    /// <summary>J3 pick points when an input is a plate (probe debug.joints.plate): a plate gets its body-box point
    /// closest to the reference member (the first input, or the second when the first is the plate); a beam gets its end
    /// nearest the reference (the first input beam gets the projection of the next input's nearest point).</summary>
    static List<Tuple<FilerObject, Point3d>> DriversMixed(List<Member> ms)
    {
        var refM = ms[0].Beam != null ? ms[0] : ms[1];
        Point3d Near(Member m, Member to)
        {
            if (m.Box != null)
            {
                if (to.Beam != null) return BoxSeg(m.Box.Value, to.Beam.GetPointAtStart(), to.Beam.GetPointAtEnd()).onBox;
                var c = to.Box!.Value; return Clamp(new Point3d((c.min.x + c.max.x) / 2, (c.min.y + c.max.y) / 2, (c.min.z + c.max.z) / 2), m.Box.Value);
            }
            var s = m.Beam!.GetPointAtStart(); var e = m.Beam.GetPointAtEnd();
            if (to.Beam != null) { var a = to.Beam.GetPointAtStart(); var b = to.Beam.GetPointAtEnd(); return D(s, Proj(s, a, b)) <= D(e, Proj(e, a, b)) ? s : e; }
            return D(s, Clamp(s, to.Box!.Value)) <= D(e, Clamp(e, to.Box.Value)) ? s : e;
        }
        var res = new List<Tuple<FilerObject, Point3d>>();
        for (int i = 0; i < ms.Count; i++)
        {
            var m = ms[i]; Point3d p;
            if (ReferenceEquals(m, refM))
            {
                var other = ms.First(x => !ReferenceEquals(x, refM));
                var o = Near(other, refM);
                p = m.Beam != null ? Proj(o, m.Beam.GetPointAtStart(), m.Beam.GetPointAtEnd()) : Clamp(o, m.Box!.Value);
            }
            else p = Near(m, refM);
            res.Add(Tuple.Create<FilerObject, Point3d>(m.Obj, p));
        }
        return res;
    }

    // ------------------------------------------------------------------ Joint.ByInputs
    static void Validate(JointSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var cat = Catalog();
        var seen = new HashSet<int>();
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var it in req.Items)
        {
            if (!seen.Add(it.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {it.Index}");
            if (string.IsNullOrWhiteSpace(it.Rule)) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: name is empty");
            var e = cat.FirstOrDefault(x => x.Rule == it.Rule.Trim());
            if (e == null && cat.Count > 0)
            {
                var ci = cat.FirstOrDefault(x => string.Equals(x.Rule, it.Rule.Trim(), StringComparison.OrdinalIgnoreCase));
                throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: '{it.Rule}' is not in the Connection Vault catalog" + (ci != null ? $" (did you mean '{ci.Rule}'?)" : " (see Joint.Catalog)"));
            }
            var ins = it.Inputs ?? Array.Empty<string>();
            if (ins.Length == 0) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: no input objects");
            if (ins.Any(string.IsNullOrWhiteSpace)) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: an input handle is empty");
            if (ins.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ins.Length) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: the same object is given twice");
            if (e != null && InputCount(e.Selection) is { } n && (ins.Length < n.min || ins.Length > n.max))
                throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: {e.Rule} takes {(n.min == n.max ? n.min.ToString() : $"{n.min}-{n.max}")} input object(s) ({e.Selection}), got {ins.Length}");
            foreach (var kv in it.Parameters ?? new Dictionary<string, string>())
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Key.Any(char.IsWhiteSpace)) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: bad parameter name '{kv.Key}'");
                if (kv.Value == null || kv.Value.Any(char.IsControl)) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: value of {kv.Key} must be text without control characters");
            }
            if (it.Point != null && (it.Point.Length != 3 || it.Point.Any(v => double.IsNaN(v) || double.IsInfinity(v)))) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: point must be 3 finite numbers");
            var pc = e != null ? PointCount(e.Selection) : (min: 0, max: 0);
            if (pc.min < 0 || pc.max > 1)
                throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: {e!.Rule} asks for {(pc.min < 0 ? "an object or a point" : pc.max + " points")} ({e.Selection}); Live Link supports joints with at most one point so far");
            if (pc.max == 1)
            {
                // J4: the point is one of the joint's inputs; without it Advance Steel hangs (probe: no reply), so refuse first
                if (it.Point == null && pc.min == 1) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: {e!.Rule} needs a point ({e.Selection}); give one in 'point'");
                if (it.Point != null && ins.Length != 1) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: {e!.Rule} with a point takes one member, {ins.Length} given");
            }
            else
            {
                if (it.Point != null && ins.Length != 1) throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: point is only for single-input joints (e.g. CapPlate) and joints that ask for a point (e.g. Stiffener); {ins.Length} inputs given");
                // J2 (joint_single_test): column-base joints ("1. Column") ignore the end and always go on the column's lower end.
                if (it.Point != null && e != null && e.Selection.StartsWith("1. Column", StringComparison.OrdinalIgnoreCase))
                    throw new RpcException(ErrorCodes.Rejected, $"joint {it.Index}: {e.Rule} is a column-base joint; Advance Steel always places it at the column's lower end, so leave point empty");
            }
            var key = string.Join(",", ins.Select(h => h.Trim().ToUpperInvariant()).OrderBy(h => h));
            if (pc.max == 1 && it.Point != null) key += "@" + string.Join(",", it.Point.Select(v => v.ToString("F1", CultureInfo.InvariantCulture)));
            if (used.TryGetValue(key, out var other)) throw new RpcException(ErrorCodes.Rejected, $"joints {other} and {it.Index} connect the same objects");
            used[key] = it.Index;
        }
    }

    record Tag(string Comp, int Idx, string Hash, string Rule, string[] Inputs, Dictionary<string, string> Prms, string End);

    static Tag ReadTag(FilerObject fo)
    {
        byte[] raw = null; try { raw = fo.getXData(Protocol.XDataName); } catch { }
        if (raw == null || raw.Length == 0) return null;
        try
        {
            using var j = JsonDocument.Parse(raw); var r = j.RootElement;
            if (SyncEngine.IsCopy(fo, r)) return null;   // 2026-12-11: joint copied in AS
            return new Tag(r.GetProperty("c").GetString(), r.GetProperty("i").GetInt32(), r.TryGetProperty("h", out var h) ? h.GetString() : null,
                r.TryGetProperty("r", out var rr) ? rr.GetString() : null,
                r.TryGetProperty("in", out var ii) ? ii.EnumerateArray().Select(x => x.GetString()).ToArray() : Array.Empty<string>(),
                r.TryGetProperty("p", out var pp) ? pp.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "") : new Dictionary<string, string>(),
                r.TryGetProperty("e", out var ee) ? ee.GetString() ?? "" : "");
        }
        catch { return null; }
    }

    static string HashOf(string rule, string[] ins, Dictionary<string, string> p, string end) =>
        SyncCore.HashOf($"joint|{rule}|{string.Join(",", ins)}|{end}|{string.Join(";", p.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value))}");

    public static SyncResult Sync(JointSyncRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        Validate(req);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>(); int deleted = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            deleted += CleanCuts(req.ComponentId, false);
            var all = All();
            var mine = all.Values.OfType<UserAutoConstructionObject>().Select(j => (j, t: ReadTag(j))).Where(x => x.t != null && x.t.Comp == req.ComponentId)
                .GroupBy(x => x.t.Idx).ToDictionary(g => g.Key, g => g.First());
            var wanted = req.Items.Select(i => i.Index).ToHashSet();
            foreach (var kv in mine.Where(k => !wanted.Contains(k.Key)).ToList()) deleted += DeleteJoint(kv.Value.j);
            // 2026-11-22 (Mitre lists): a cut joint whose inputs change is deleted BEFORE any new joint is built. Otherwise a later
            // index that still holds the old cut on the same corner makes the new joint change nothing (body unchanged).
            var preDeleted = new HashSet<int>();
            foreach (var it in req.Items)
                if (mine.TryGetValue(it.Index, out var old) && IsCutJoint(old.t.Rule)
                    && !(old.t.Rule == it.Rule.Trim() && old.t.Inputs.SequenceEqual(it.Inputs.Select(h => h.Trim().ToUpperInvariant()))))
                { deleted += DeleteJoint(old.j); mine.Remove(it.Index); preDeleted.Add(it.Index); }

            foreach (var it in req.Items.OrderBy(i => i.Index))
            {
                var r = new ItemResult { Index = it.Index };
                try
                {
                    var rule = it.Rule.Trim();
                    var ins = it.Inputs.Select(h => h.Trim().ToUpperInvariant()).ToArray();
                    var prms = (it.Parameters ?? new Dictionary<string, string>()).ToDictionary(k => k.Key.Trim(), k => k.Value);
                    all = All();
                    var members = new List<Member>();
                    var catE = Catalog().FirstOrDefault(x => x.Rule == rule);
                    foreach (var h in ins)
                    {
                        if (!all.TryGetValue(h, out var fo)) throw new Exception($"{h} is not in the model");
                        if (fo is StraightBeam sb) members.Add(new Member(sb, sb, null));
                        // Phase 4.8b: Cut at object / Mitre also take bent beams (the AS commands do)
                        else if (fo is BentBeamBase bb && IsCutJoint(rule)) members.Add(new Member(bb, bb, null));
                        else if (fo is Plate pl)
                        {
                            // J3: only joints whose palette selection mentions a plate take one
                            if (catE != null && !catE.Selection.Contains("plate", StringComparison.OrdinalIgnoreCase))
                                throw new Exception($"{h} is a plate, but {rule} takes no plate ({catE.Selection})");
                            members.Add(new Member(pl, null, BodyBox(pl)));
                        }
                        else throw new Exception($"{h} is a {fo.GetType().Name}; Live Link joints take straight beams and plates" + (IsCutJoint(rule) ? " (cut joints: straight or bent beams)" : ""));
                    }
                    var beams = members.Where(m => m.Beam != null).Select(m => m.Beam!).ToList();
                    if (IsCutJoint(rule) && beams.Count != members.Count) throw new Exception($"{rule} takes two straight or bent beams");
                    bool mixed = members.Any(m => m.Box != null);
                    if (mixed && members.Count < 2) throw new Exception("a plate cannot be the only input of a joint");
                    if (mixed && members.Count(m => m.Box != null) == members.Count) throw new Exception("at least one input must be a beam");
                    // J4: joints that ask for a point (e.g. Stiffener): the point goes to Advance Steel as a joint point;
                    // the member's pick point is the point projected on its system line
                    bool pointJoint = catE != null && PointCount(catE.Selection).max == 1 && it.Point != null;
                    Point3d jp = default, onBeam = default;
                    if (pointJoint)
                    {
                        if (members.Count != 1 || beams.Count != 1) throw new Exception($"{rule} with a point takes one straight beam");
                        jp = new Point3d(it.Point[0], it.Point[1], it.Point[2]);
                        var a = beams[0].GetPointAtStart(); var b = beams[0].GetPointAtEnd();
                        onBeam = Proj(jp, a, b);
                        double L = D(a, b), t = L < 1e-9 ? 0 : ((onBeam.x - a.x) * (b.x - a.x) + (onBeam.y - a.y) * (b.y - a.y) + (onBeam.z - a.z) * (b.z - a.z)) / (L * L);
                        var off = SegDist(jp, jp, a, b);
                        if (off > MaxGap) throw new Exception($"the point is {off:F0} mm from {beams[0].Handle}'s system line (more than {MaxGap:F0} mm)");
                        if (t < -1e-6 || t > 1 + 1e-6) throw new Exception($"the point lies beyond the ends of {beams[0].Handle}");
                    }
                    // single input: the chosen end (or the joint point) is part of the identity (moving it rebuilds)
                    string endKey = "";
                    if (pointJoint) endKey = $"P{jp.x:F3},{jp.y:F3},{jp.z:F3}";
                    else if (members.Count == 1) { var ep = SingleEnd(beams[0], it.Point); endKey = $"{ep.x:F3},{ep.y:F3},{ep.z:F3}"; }
                    var hash = HashOf(rule, ins, prms, endKey);
                    for (int i = 1; i < members.Count; i++)
                    {
                        var g = Gap(members[0], members[i]);
                        if (g > MaxGap) throw new Exception($"{members[i].Obj.Handle} is {g:F0} mm from {members[0].Obj.Handle} (more than {MaxGap:F0} mm {(mixed ? "to the plate body" : "between system lines")}): the members do not meet, and Advance Steel would still build a joint");
                    }
                    if (mine.TryGetValue(it.Index, out var ex))
                    {
                        if (ex.t.Hash == hash) { r.Status = "unchanged"; r.Handle = ex.j.Handle; results.Add(r); continue; }
                        // same rule + inputs and no parameter dropped: change the parameters in place (handle kept)
                        if (ex.t.Rule == rule && ex.t.Inputs.SequenceEqual(ins) && ex.t.Prms.Keys.All(prms.ContainsKey) && ex.t.End == endKey)
                        {
                            Apply(ex.j, prms);
                            WriteTag(ex.j, req.ComponentId, it.Index, hash, rule, ins, prms, endKey);
                            CheckCreated(ex.j);
                            TagCuts(ex.j, req.ComponentId);
                            r.Status = "updated"; r.Handle = ex.j.Handle; results.Add(r); continue;
                        }
                        deleted += DeleteJoint(ex.j) - 1;
                        r.Status = "updated";
                    }
                    else r.Status = preDeleted.Contains(it.Index) ? "updated" : "created";

                    var v0 = beams.Select(b => b.Volume).ToList();
                    var b0 = IsCutJoint(rule) ? beams.Select(b => BodyBox(b)).ToList() : null;
                    var drv = pointJoint ? new List<Tuple<FilerObject, Point3d>> { Tuple.Create<FilerObject, Point3d>(beams[0], onBeam) }
                        : IsCutJoint(rule) && beams.Any(b => b is BentBeamBase) ? CutDrivers(beams)
                        : mixed ? DriversMixed(members) : Drivers(beams, it.Point);
                    var j = new UserAutoConstructionObject(rule, drv, pointJoint ? new List<Point3d> { jp } : new List<Point3d>());
                    var oid = j.WriteToDb();
                    if (oid == null || oid.IsNull()) throw new Exception("WriteToDb returned null ObjectId");
                    ((IJoint)j).UpdateDrivenConstruction();
                    if (j.NewRuleTypeRunName != rule) throw new Exception($"joint type read-back '{j.NewRuleTypeRunName}', expected '{rule}'");
                    var inObjs = j.InputObjects.ToList();
                    var got = inObjs.Where(x => !IsPointObject(x)).Select(x => x.Handle.ToUpperInvariant()).ToArray();
                    if (!got.SequenceEqual(ins)) throw new Exception($"joint inputs read-back [{string.Join(",", got)}], expected [{string.Join(",", ins)}]");
                    if (pointJoint && inObjs.Count(IsPointObject) != 1) throw new Exception($"joint point read-back: {inObjs.Count(IsPointObject)} point object(s), expected 1");
                    Apply(j, prms);
                    if (IsCutJoint(rule)) CheckCut(rule, beams, v0, b0!); else CheckCreated(j);
                    if (pointJoint && PlatesFromEnd(j, onBeam) is var farP && farP > 500)
                        throw new Exception($"the joint's plates are {farP:F0} mm from the point ({onBeam.x:F0},{onBeam.y:F0},{onBeam.z:F0}); Advance Steel put the joint elsewhere");
                    if (!pointJoint && members.Count == 1 && PlatesFromEnd(j, drv[0].Item2) is var far && far > 1000)
                        throw new Exception($"the joint's plates are {far:F0} mm from the chosen end ({drv[0].Item2.x:F0},{drv[0].Item2.y:F0},{drv[0].Item2.z:F0}); Advance Steel put the joint elsewhere");
                    WriteTag(j, req.ComponentId, it.Index, hash, rule, ins, prms, endKey);
                    TagCuts(j, req.ComponentId);
                    r.Handle = j.Handle;
                }
                catch (Exception ex2) { r.Status = "failed"; r.Error = ex2.Message; SpikeLog.Write($"JOINT item {it.Index} failed: {ex2.Message}"); }
                results.Add(r);
            }
            if (results.Any(x => x.Status == "failed"))
            {
                SpikeLog.Write($"TRACE joints.sync {SpikeLog.Short(req.ComponentId)} ROLLBACK (DiscardAllChanges)");
                access.DiscardAllChanges();
                foreach (var x in results.Where(x => x.Status != "failed")) x.Status = "rolledback";
                deleted = 0;
            }
            else access.Commit();
        }
        return new SyncResult { ComponentId = req.ComponentId, Items = results.ToArray(), Deleted = deleted };
    }

    static void CheckCreated(UserAutoConstructionObject j)
    {
        if (IsCutJoint(j.NewRuleTypeRunName))
        {
            // cut joints create no objects; the cut beams must still have a body
            foreach (var b in (j.InputObjects ?? Enumerable.Empty<FilerObject>()).OfType<Beam>())
                if (!(b.Volume > 1e-3)) throw new Exception($"{j.NewRuleTypeRunName} removed the whole beam {b.Handle}");
            return;
        }
        var n = j.CreatedObjects?.Count() ?? 0;
        if (n == 0) throw new Exception($"joint {j.NewRuleTypeRunName} created no objects (the inputs may not suit this joint)");
    }

    static void WriteTag(UserAutoConstructionObject j, string comp, int idx, string hash, string rule, string[] ins, Dictionary<string, string> prms, string end)
    {
        j.setXData(Protocol.XDataName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, i = idx, h = hash, r = rule, @in = ins, p = prms, e = end })));
        j.markChanged(false);
        j.WriteToDb();
    }

    // ------------------------------------------------------------------ Joint.Deconstruct
    public static object Read(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var all = All();
        var joints = all.Values.OfType<UserAutoConstructionObject>().ToList();
        IEnumerable<(string h, UserAutoConstructionObject j)> pick = handles == null || handles.Length == 0
            ? joints.Select(j => (j.Handle, j))
            : handles.Select(h => (h?.Trim() ?? "", all.TryGetValue(h?.Trim() ?? "", out var fo) ? fo as UserAutoConstructionObject : null));
        return pick.Select(x =>
        {
            if (x.j == null) return (object)new { handle = x.h, status = all.ContainsKey(x.h) ? "not a joint" : "not in the model" };
            Dictionary<string, object> p; string perr = null;
            try { p = Params(x.j); } catch (Exception ex) { p = new(); perr = ex.Message; }
            var tag = ReadTag(x.j);
            var held = ReadHeld(x.j);
            return new
            {
                handle = x.j.Handle, status = perr == null ? "ok" : "parameters unreadable: " + perr, rule = x.j.NewRuleTypeRunName,
                description = Catalog().FirstOrDefault(e => e.Rule == x.j.NewRuleTypeRunName)?.Description,
                inputs = x.j.InputObjects.Where(o => !IsPointObject(o)).Select(o => o.Handle).ToArray(),
                points = x.j.InputObjects.Where(IsPointObject).Select(o => o.Handle).ToArray(),
                created = x.j.CreatedObjects.Select(o => o.Handle).ToArray(),
                createdTypes = x.j.CreatedObjects.Select(o => o.GetType().Name).ToArray(),
                parameters = p.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new { name = k.Key, type = k.Value?.GetType().Name ?? "null", value = Text(k.Value) }).ToArray(),
                owner = tag?.Comp, heldBy = held?.Comp
            };
        }).ToList();
    }

    // ------------------------------------------------------------------ Joint.SetParameters (existing joints)
    record Held(string Comp, Dictionary<string, string> Orig, Dictionary<string, string> Applied);

    static Held ReadHeld(FilerObject fo)
    {
        byte[] raw = null; try { raw = fo.getXData(PropsX); } catch { }
        if (raw == null || raw.Length == 0) return null;
        try
        {
            using var j = JsonDocument.Parse(raw); var r = j.RootElement;
            Dictionary<string, string> D(string k) => r.GetProperty(k).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");
            return new Held(r.GetProperty("c").GetString(), D("o"), D("a"));
        }
        catch { return null; }
    }

    static void WriteHeld(FilerObject fo, string comp, Dictionary<string, string> orig, Dictionary<string, string> applied)
    {
        fo.setXData(PropsX, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { c = comp, o = orig, a = applied })));
        fo.markChanged(false); fo.WriteToDb();
    }

    static void Restore(UserAutoConstructionObject j, Held h)
    {
        Apply(j, h.Orig);
        j.removeXData(PropsX); j.markChanged(false); j.WriteToDb();
    }

    public static int RestoreAll(string comp)
    {
        int n = 0;
        foreach (var j in All().Values.OfType<UserAutoConstructionObject>())
            if (ReadHeld(j) is { } h && h.Comp == comp)
            {
                try { Restore(j, h); n++; } catch (Exception ex) { SpikeLog.Write($"TRACE joint restore {j.Handle} failed: {ex.Message}"); }
            }
        return n;
    }

    public static int ReleaseAll(string comp)
    {
        int n = 0;
        foreach (var j in All().Values.OfType<UserAutoConstructionObject>())
            if (ReadHeld(j) is { } h && h.Comp == comp) { j.removeXData(PropsX); j.markChanged(false); j.WriteToDb(); n++; }
        return n;
    }

    public static SyncResult Set(JointSetRequest req)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        var handles = (req.Handles ?? Array.Empty<string>()).Select(h => h?.Trim() ?? "").ToArray();
        if (handles.Any(string.IsNullOrEmpty)) throw new RpcException(ErrorCodes.Rejected, "joint contains an empty handle");
        if (handles.Distinct(StringComparer.OrdinalIgnoreCase).Count() != handles.Length) throw new RpcException(ErrorCodes.Rejected, "joint contains the same joint twice");
        var prms = (req.Parameters ?? new Dictionary<string, string>()).ToDictionary(k => k.Key.Trim(), k => k.Value);
        if (prms.Count == 0) throw new RpcException(ErrorCodes.Rejected, "parameters is empty");
        if (prms.Keys.Any(k => k.Length == 0 || k.Any(char.IsWhiteSpace))) throw new RpcException(ErrorCodes.Rejected, "bad parameter name");
        if (prms.Values.Any(v => v == null || v.Any(char.IsControl))) throw new RpcException(ErrorCodes.Rejected, "parameter values must be text without control characters");

        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var results = new List<ItemResult>(); int released = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var all = All();
            var want = handles.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var j0 in all.Values.OfType<UserAutoConstructionObject>().ToList())
                if (!want.Contains(j0.Handle) && ReadHeld(j0) is { } h0 && h0.Comp == req.ComponentId) { Restore(j0, h0); released++; }

            for (int i = 0; i < handles.Length; i++)
            {
                var r = new ItemResult { Index = i, Handle = handles[i] };
                try
                {
                    if (!all.TryGetValue(handles[i], out var fo)) throw new Exception($"{handles[i]} is not in the model");
                    if (fo is not UserAutoConstructionObject j) throw new Exception($"{handles[i]} is a {fo.GetType().Name}, not a joint");
                    r.Handle = j.Handle;
                    if (ReadTag(j) is { } t) throw new Exception($"{j.Handle} was created by a Live Link Joint.ByInputs component: change its parameters there");
                    var held = ReadHeld(j);
                    if (held != null && held.Comp != req.ComponentId) throw new Exception($"{j.Handle} is already changed by another Joint.SetParameters component");
                    var cur = Params(j);
                    if (held != null && held.Applied.Count == prms.Count && held.Applied.All(kv => prms.TryGetValue(kv.Key, out var v) && v == kv.Value))
                    { r.Status = "unchanged"; results.Add(r); continue; }
                    var orig = new Dictionary<string, string>(held?.Orig ?? new Dictionary<string, string>());
                    // names dropped since the last run go back to their original values
                    var restore = orig.Where(kv => !prms.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                    foreach (var k in restore.Keys) orig.Remove(k);
                    foreach (var kv in prms)
                    {
                        if (!cur.TryGetValue(kv.Key, out var v)) throw new Exception($"joint {j.NewRuleTypeRunName} has no parameter '{kv.Key}' (names are case-sensitive; see Joint.Deconstruct)");
                        if (!orig.ContainsKey(kv.Key)) orig[kv.Key] = Text(v);
                    }
                    Apply(j, restore.Concat(prms).ToDictionary(k => k.Key, k => k.Value));
                    CheckCreated(j);
                    WriteHeld(j, req.ComponentId, orig, prms);
                    r.Status = held == null ? "created" : "updated";
                }
                catch (Exception ex) { r.Status = "failed"; r.Error = ex.Message; SpikeLog.Write($"JOINTSET item {i} failed: {ex.Message}"); }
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
}

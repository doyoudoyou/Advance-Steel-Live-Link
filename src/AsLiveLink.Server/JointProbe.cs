using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>J0 (read only): inventory native AS joints (connection boxes) in the active model. For every
/// construction object found: type, handle, rule name, input (driver) and created (driven) objects, and the
/// rule's parameter table as far as public members expose it. Uses reflection on getters only (no setters,
/// no Update, no UpdateDrivenConstruction) and logs each step to a trace file so a crash can be located.</summary>
public static class JointProbe
{
    static readonly string Trace = Path.Combine(Path.GetTempPath(), "asll_joint_trace.txt");
    static void T(string m) => File.AppendAllText(Trace, DateTime.Now.ToString("HH:mm:ss.fff ") + m + Environment.NewLine);

    // getters known to crash AS elsewhere, never touched
    static readonly HashSet<string> Skip = new(StringComparer.Ordinal)
    { "CompoundClassName", "CompoundTypeName", "NumberOfConnectedHoles" };

    public static object Inventory(bool deep)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.WriteAllText(Trace, "start" + Environment.NewLine);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new Dictionary<string, object> { ["dwg"] = doc?.Name ?? "" };
        var joints = new List<object>();
        var typeCounts = new SortedDictionary<string, int>();
        using (doc!.LockDocument())
        using (var access = new DocumentAccess(null, true, false))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
            T("ids " + ids.Length);
            foreach (var id in ids)
            {
                FilerObject fo;
                try { fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal); } catch (Exception ex) { T("open fail " + ex.GetType().Name); continue; }
                if (fo == null) continue;
                var tn = fo.GetType().Name;
                typeCounts[tn] = typeCounts.TryGetValue(tn, out var c) ? c + 1 : 1;
                if (fo is not PassiveConstructionObject && fo is not UserAutoConstructionObject && !tn.Contains("Construction") && !tn.Contains("Connection")) continue;
                T("joint candidate " + tn + " " + fo.Handle);
                joints.Add(Describe(fo, deep));
            }
        }
        res["typeCounts"] = typeCounts;
        res["joints"] = joints;
        T("done");
        return res;
    }

    /// <summary>J0b (read only): for each UserAutoConstructionObject, IJoint.Save() → IFiler.GetItems() (parameter
    /// name → value, with CLR type) and ReadVersion(). Never calls SaveData / Load / Update / setters / ASId.</summary>
    public static object Params()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.WriteAllText(Trace, "params start" + Environment.NewLine);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var outList = new List<object>();
        using (doc!.LockDocument())
        using (var access = new DocumentAccess(null, true, false))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
            foreach (var id in ids)
            {
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                if (fo is not UserAutoConstructionObject uac) continue;
                var d = new Dictionary<string, object> { ["handle"] = fo.Handle };
                T("joint " + fo.Handle);
                try { d["rule"] = uac.NewRuleTypeRunName; } catch (Exception ex) { d["rule"] = "ERR " + ex.GetType().Name; }
                try
                {
                    T("  Save()");
                    using var filer = ((IJoint)uac).Save();
                    if (filer == null) { d["filer"] = "null"; outList.Add(d); continue; }
                    T("  Length");
                    try { d["length"] = filer.Length(); } catch (Exception ex) { d["length"] = "ERR " + ex.GetType().Name; }
                    T("  ReadVersion");
                    try { d["version"] = filer.ReadVersion(); } catch (Exception ex) { d["version"] = "ERR " + ex.GetType().Name; }
                    T("  GetItems");
                    var items = filer.GetItems();
                    var rows = new List<object>();
                    if (items != null)
                        foreach (var kv in items.OrderBy(k => k.Key, StringComparer.Ordinal))
                        {
                            string vs;
                            try
                            {
                                vs = kv.Value switch
                                {
                                    null => "null",
                                    string s => s,
                                    double x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                                    System.Collections.IEnumerable e => "[" + string.Join(", ", e.Cast<object>().Take(20)) + "]",
                                    _ => kv.Value.ToString() ?? ""
                                };
                            }
                            catch (Exception ex) { vs = "ERR " + ex.GetType().Name; }
                            rows.Add(new { name = kv.Key, type = kv.Value?.GetType().Name ?? "null", value = vs });
                        }
                    d["items"] = rows;
                    T("  items " + rows.Count);
                }
                catch (Exception ex) { d["error"] = "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
                outList.Add(d);
            }
        }
        T("done");
        return new { joints = outList };
    }

    /// <summary>J0c (WRITES, throwaway DWG only): set one parameter on the first joint via Save() → WriteItem →
    /// Load(filer) → UpdateDrivenConstruction, inside a committed DocumentAccess. The value keeps the type of the
    /// existing item. Returns before/after snapshots (param value, created-object handles, plate thickness, bolt
    /// midpoints). Each step is traced.</summary>
    public static object SetParam(string name, double value, bool update)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.WriteAllText(Trace, "setparam " + name + "=" + value + Environment.NewLine);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new Dictionary<string, object> { ["param"] = name, ["value"] = value, ["update"] = update };
        using (doc!.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
            UserAutoConstructionObject? j = null;
            foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is UserAutoConstructionObject u) { j = u; break; }
            if (j == null) throw new RpcException(ErrorCodes.Rejected, "no joint");
            res["before"] = Snap(j, name);
            T("Save");
            var filer = ((IJoint)j).Save();
            var items = filer.GetItems();
            if (!items.TryGetValue(name, out var old)) throw new RpcException(ErrorCodes.Rejected, "no parameter " + name);
            object nv = old is int ? (object)(int)Math.Round(value) : old is double ? value : throw new RpcException(ErrorCodes.Rejected, "unsupported type " + old?.GetType().Name);
            T("WriteItem " + nv.GetType().Name);
            filer.WriteItem(nv, name);
            T("filer readback " + filer.GetItems()[name]);
            res["filerReadback"] = filer.GetItems()[name]?.ToString() ?? "null";
            T("Load");
            ((IJoint)j).Load(filer);
            if (update) { T("UpdateDrivenConstruction"); ((IJoint)j).UpdateDrivenConstruction(); }
            T("commit");
            access.Commit();
        }
        using (doc.LockDocument())
        using (var access2 = new DocumentAccess(null, true, false))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids2);
            foreach (var id in ids2) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is UserAutoConstructionObject u2) { res["after"] = Snap(u2, name); break; }
        }
        T("done");
        return res;
    }

    /// <summary>J0d (WRITES, throwaway DWG only): copy the input beams of the first joint, shifted by dx, and create a
    /// NEW joint of the same rule on the copies via new UserAutoConstructionObject(rule, drivers+pickpoints, filer, []).
    /// useFiler=true passes the existing joint's parameters; false lets AS use defaults. Traces every step.</summary>
    public static object Create(double dx, bool useFiler)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.WriteAllText(Trace, $"create dx={dx} filer={useFiler}" + Environment.NewLine);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new Dictionary<string, object> { ["dx"] = dx, ["useFiler"] = useFiler };
        string newHandle = "";
        using (doc!.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
            UserAutoConstructionObject? src = null;
            foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is UserAutoConstructionObject u) { src = u; break; }
            if (src == null) throw new RpcException(ErrorCodes.Rejected, "no source joint");
            var rule = src.NewRuleTypeRunName; res["rule"] = rule;
            var ins = src.InputObjects.Cast<Autodesk.AdvanceSteel.Modelling.StraightBeam>().ToList();
            if (ins.Count != 2) throw new RpcException(ErrorCodes.Rejected, "expected 2 straight-beam inputs, got " + ins.Count);
            var copies = new List<Autodesk.AdvanceSteel.Modelling.StraightBeam>();
            foreach (var b in ins)
            {
                var cs = b.SysCSStart;
                var o = new Autodesk.AdvanceSteel.Geometry.Point3d(0, 0, 0).TransformBy(cs);
                var zt = new Autodesk.AdvanceSteel.Geometry.Point3d(0, 0, 1).TransformBy(cs);
                var z = new Autodesk.AdvanceSteel.Geometry.Vector3d(zt.x - o.x, zt.y - o.y, zt.z - o.z);
                var s = b.GetPointAtStart(); var e = b.GetPointAtEnd();
                var prof = b.ProfSectionType + "#@\u00a7@#" + b.ProfSectionName;
                T($"copy {b.Handle} {prof} z=({z.x:F2},{z.y:F2},{z.z:F2})");
                var c = new Autodesk.AdvanceSteel.Modelling.StraightBeam(prof,
                    new Autodesk.AdvanceSteel.Geometry.Point3d(s.x + dx, s.y, s.z), new Autodesk.AdvanceSteel.Geometry.Point3d(e.x + dx, e.y, e.z), z);
                var cid = c.WriteToDb();
                if (cid == null || cid.IsNull()) throw new RpcException(ErrorCodes.Rejected, "beam copy WriteToDb returned null");
                copies.Add(c);
            }
            res["copies"] = copies.Select(c => c.Handle).ToArray();
            // pick points: secondary end nearest the main axis, and its projection on the main axis
            var m0 = copies[0].GetPointAtStart(); var m1 = copies[0].GetPointAtEnd();
            Autodesk.AdvanceSteel.Geometry.Point3d Proj(Autodesk.AdvanceSteel.Geometry.Point3d p)
            {
                double ux = m1.x - m0.x, uy = m1.y - m0.y, uz = m1.z - m0.z, L2 = ux * ux + uy * uy + uz * uz;
                double t = ((p.x - m0.x) * ux + (p.y - m0.y) * uy + (p.z - m0.z) * uz) / L2;
                return new Autodesk.AdvanceSteel.Geometry.Point3d(m0.x + t * ux, m0.y + t * uy, m0.z + t * uz);
            }
            double D(Autodesk.AdvanceSteel.Geometry.Point3d a, Autodesk.AdvanceSteel.Geometry.Point3d b2) => Math.Sqrt(Math.Pow(a.x - b2.x, 2) + Math.Pow(a.y - b2.y, 2) + Math.Pow(a.z - b2.z, 2));
            var s1 = copies[1].GetPointAtStart(); var e1 = copies[1].GetPointAtEnd();
            var sec = D(s1, Proj(s1)) <= D(e1, Proj(e1)) ? s1 : e1;
            var mainPick = Proj(sec);
            res["picks"] = $"main ({mainPick.x:F1},{mainPick.y:F1},{mainPick.z:F1}) sec ({sec.x:F1},{sec.y:F1},{sec.z:F1})";
            var drivers = new List<Tuple<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>>
            { Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(copies[0], mainPick), Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(copies[1], sec) };
            UserAutoConstructionObject j;
            if (useFiler) { T("src.Save"); var f = ((IJoint)src).Save(); T("ctor(rule,drivers,filer,[])"); j = new UserAutoConstructionObject(rule, drivers, f, new List<Autodesk.AdvanceSteel.Geometry.Point3d>()); }
            else { T("ctor(rule,drivers,[])"); j = new UserAutoConstructionObject(rule, drivers, new List<Autodesk.AdvanceSteel.Geometry.Point3d>()); }
            T("joint WriteToDb");
            var jid = j.WriteToDb();
            res["jointWrite"] = jid == null || jid.IsNull() ? "NULL" : j.Handle;
            T("UpdateDrivenConstruction");
            try { ((IJoint)j).UpdateDrivenConstruction(); res["update"] = "ok"; } catch (Exception ex) { res["update"] = "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
            newHandle = j.Handle ?? "";
            T("commit");
            access.Commit();
        }
        using (doc.LockDocument())
        using (var access2 = new DocumentAccess(null, true, false))
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids2);
            var joints = new List<object>();
            foreach (var id in ids2)
                if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is UserAutoConstructionObject u2)
                {
                    var sn = Snap(u2, "PlateThickness");
                    sn["handle"] = u2.Handle; sn["rule"] = u2.NewRuleTypeRunName; sn["isNew"] = u2.Handle == newHandle;
                    sn["inputs"] = u2.InputObjects.Select(x => x.Handle).ToArray();
                    joints.Add(sn);
                }
            res["joints"] = joints;
        }
        T("done");
        return res;
    }

    /// <summary>J0e (WRITES, throwaway DWG only): one named scenario per call, each on fresh beam copies of the first
    /// joint's inputs at its own X offset. Scenarios: endplate (SingleSideEndPlate, same picks), baseplate (BasePlate on
    /// a new vertical column), swapped (ShearPlateNew, secondary first), zeropoints (both points at origin), apart
    /// (secondary moved 1500 in Y, not touching). Returns write/update result and created-object summary.</summary>
    public static object Scenario(string which)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.WriteAllText(Trace, "scenario " + which + Environment.NewLine);
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new Dictionary<string, object> { ["scenario"] = which };
        using (doc!.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
            UserAutoConstructionObject? src = null;
            foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is UserAutoConstructionObject u && u.Handle == "2ED") { src = u; break; }
            if (src == null) throw new RpcException(ErrorCodes.Rejected, "no source joint 2ED");
            var ins = src.InputObjects.Cast<Autodesk.AdvanceSteel.Modelling.StraightBeam>().ToList();
            double dx = which switch { "endplate" => 10000, "baseplate" => 13000, "swapped" => 16000, "zeropoints" => 19000, "apart" => 22000, _ => throw new RpcException(ErrorCodes.Rejected, "unknown scenario") };
            Autodesk.AdvanceSteel.Modelling.StraightBeam Copy(Autodesk.AdvanceSteel.Modelling.StraightBeam b, double ddx, double ddy)
            {
                var cs = b.SysCSStart;
                var o = new Autodesk.AdvanceSteel.Geometry.Point3d(0, 0, 0).TransformBy(cs);
                var zt = new Autodesk.AdvanceSteel.Geometry.Point3d(0, 0, 1).TransformBy(cs);
                var s = b.GetPointAtStart(); var e = b.GetPointAtEnd();
                var c = new Autodesk.AdvanceSteel.Modelling.StraightBeam(b.ProfSectionType + "#@\u00a7@#" + b.ProfSectionName,
                    new Autodesk.AdvanceSteel.Geometry.Point3d(s.x + ddx, s.y + ddy, s.z), new Autodesk.AdvanceSteel.Geometry.Point3d(e.x + ddx, e.y + ddy, e.z),
                    new Autodesk.AdvanceSteel.Geometry.Vector3d(zt.x - o.x, zt.y - o.y, zt.z - o.z));
                var cid = c.WriteToDb();
                if (cid == null || cid.IsNull()) throw new RpcException(ErrorCodes.Rejected, "copy WriteToDb null");
                return c;
            }
            Autodesk.AdvanceSteel.Geometry.Point3d P(double x, double y, double z) => new(x, y, z);
            string rule; var drivers = new List<Tuple<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>>();
            if (which == "baseplate")
            {
                rule = "BasePlate";
                var col = new Autodesk.AdvanceSteel.Modelling.StraightBeam(ins[0].ProfSectionType + "#@\u00a7@#" + ins[0].ProfSectionName, P(dx, 0, 0), P(dx, 0, 3000), new Autodesk.AdvanceSteel.Geometry.Vector3d(1, 0, 0));
                var cid = col.WriteToDb();
                if (cid == null || cid.IsNull()) throw new RpcException(ErrorCodes.Rejected, "column WriteToDb null");
                res["inputs"] = new[] { col.Handle };
                drivers.Add(Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(col, P(dx, 0, 0)));
            }
            else
            {
                var main = Copy(ins[0], dx, 0); var sec = Copy(ins[1], dx, which == "apart" ? 1500 : 0);
                res["inputs"] = new[] { main.Handle, sec.Handle };
                var m0 = main.GetPointAtStart(); var m1 = main.GetPointAtEnd();
                Autodesk.AdvanceSteel.Geometry.Point3d Proj(Autodesk.AdvanceSteel.Geometry.Point3d p)
                {
                    double ux = m1.x - m0.x, uy = m1.y - m0.y, uz = m1.z - m0.z, L2 = ux * ux + uy * uy + uz * uz;
                    double t = ((p.x - m0.x) * ux + (p.y - m0.y) * uy + (p.z - m0.z) * uz) / L2;
                    return P(m0.x + t * ux, m0.y + t * uy, m0.z + t * uz);
                }
                double D(Autodesk.AdvanceSteel.Geometry.Point3d a, Autodesk.AdvanceSteel.Geometry.Point3d b2) => Math.Sqrt(Math.Pow(a.x - b2.x, 2) + Math.Pow(a.y - b2.y, 2) + Math.Pow(a.z - b2.z, 2));
                var s1 = sec.GetPointAtStart(); var e1 = sec.GetPointAtEnd();
                var secPt = D(s1, Proj(s1)) <= D(e1, Proj(e1)) ? s1 : e1; var mainPt = Proj(secPt);
                if (which == "zeropoints") { mainPt = P(0, 0, 0); secPt = P(0, 0, 0); }
                res["picks"] = $"main ({mainPt.x:F1},{mainPt.y:F1},{mainPt.z:F1}) sec ({secPt.x:F1},{secPt.y:F1},{secPt.z:F1})";
                rule = which == "endplate" ? "SingleSideEndPlate" : "ShearPlateNew";
                var a = Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(main, mainPt);
                var b = Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(sec, secPt);
                if (which == "swapped") { drivers.Add(b); drivers.Add(a); } else { drivers.Add(a); drivers.Add(b); }
            }
            res["rule"] = rule;
            T("ctor " + rule);
            var j = new UserAutoConstructionObject(rule, drivers, new List<Autodesk.AdvanceSteel.Geometry.Point3d>());
            T("WriteToDb");
            var jid = j.WriteToDb();
            res["jointWrite"] = jid == null || jid.IsNull() ? "NULL" : j.Handle;
            if (jid != null && !jid.IsNull())
            {
                T("UpdateDrivenConstruction");
                try { ((IJoint)j).UpdateDrivenConstruction(); res["update"] = "ok"; } catch (Exception ex) { res["update"] = "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
                T("summarise");
                try { res["jointInputs"] = j.InputObjects.Select(x => x.Handle).ToArray(); } catch (Exception ex) { res["jointInputs"] = "ERR " + ex.GetType().Name; }
                try
                {
                    var created = j.CreatedObjects?.ToList() ?? new List<FilerObject>();
                    res["createdCount"] = created.Count;
                    res["createdTypes"] = created.GroupBy(c => c.GetType().Name).ToDictionary(g => g.Key, g => g.Count());
                    res["plates"] = created.OfType<Autodesk.AdvanceSteel.Modelling.Plate>().Select(p => $"{p.Handle} t{p.Thickness:F1}").ToArray();
                }
                catch (Exception ex) { res["created"] = "ERR " + ex.GetType().Name; }
                try { using var f = ((IJoint)j).Save(); res["paramCount"] = f.GetItems().Count; } catch (Exception ex) { res["paramCount"] = "ERR " + ex.GetType().Name; }
            }
            T("commit");
            access.Commit();
        }
        T("done");
        return res;
    }

    /// <summary>J3 (WRITES, throwaway DWG only): joints that take a PLATE as an input. Builds its own members at an X offset
    /// per scenario and tries the palette rule with (object, pick point) drivers. Scenarios:
    ///   bracing    BracingToPlate: 1 column, 2 base plate, 3 diagonal
    ///   bracingB   BracingToPlate: 1 column, 2 horizontal beam, 3 diagonal (beam variant, for comparison)
    ///   purlinP    SinglePurlinPlate: 1 plate (rafter flange stand-in), 2 purlin
    ///   purlinB    SinglePurlinPlate: 1 beam (rafter), 2 purlin (comparison)
    /// Returns write / update / created objects per scenario. Each step traced.</summary>
    public static object PlateScenario(string which)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.WriteAllText(Trace, "plate scenario " + which + Environment.NewLine);
        const string UB = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new Dictionary<string, object> { ["scenario"] = which };
        Autodesk.AdvanceSteel.Geometry.Point3d P(double x, double y, double z) => new(x, y, z);
        Autodesk.AdvanceSteel.Geometry.Vector3d V(double x, double y, double z) => new(x, y, z);
        using (doc!.LockDocument())
        using (var access = new DocumentAccess())
        {
            double ox = which switch { "bracing" => 0, "bracingB" => 8000, "purlinP" => 16000, "purlinB" => 24000, _ => throw new RpcException(ErrorCodes.Rejected, "unknown scenario") };
            Autodesk.AdvanceSteel.Modelling.StraightBeam Beam(Autodesk.AdvanceSteel.Geometry.Point3d a, Autodesk.AdvanceSteel.Geometry.Point3d b, Autodesk.AdvanceSteel.Geometry.Vector3d z)
            {
                var bm = new Autodesk.AdvanceSteel.Modelling.StraightBeam(UB, a, b, z);
                var id = bm.WriteToDb(); if (id == null || id.IsNull()) throw new RpcException(ErrorCodes.Rejected, "beam WriteToDb null"); return bm;
            }
            Autodesk.AdvanceSteel.Modelling.Plate Plate(double x0, double y0, double x1, double y1, double z, double t)
            {
                var verts = new[] { P(x0, y0, z), P(x1, y0, z), P(x1, y1, z), P(x0, y1, z) };
                var pl = new Autodesk.AdvanceSteel.Modelling.Plate(new Autodesk.AdvanceSteel.Geometry.Plane(verts[0], V(0, 0, 1)), verts, t);
                var id = pl.WriteToDb(); if (id == null || id.IsNull()) throw new RpcException(ErrorCodes.Rejected, "plate WriteToDb null"); return pl;
            }
            var drv = new List<Tuple<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>>();
            string rule;
            switch (which)
            {
                case "bracing":
                case "bracingB":
                {
                    rule = "BracingToPlate";
                    var col = Beam(P(ox, 0, 0), P(ox, 0, 4000), V(1, 0, 0));
                    FilerObject second; Autodesk.AdvanceSteel.Geometry.Point3d sp;
                    if (which == "bracing") { second = Plate(ox - 250, -250, ox + 250, 250, -20, 20); sp = P(ox + 200, 0, 0); }
                    else { second = Beam(P(ox, 0, 0), P(ox + 4000, 0, 0), V(0, 0, 1)); sp = P(ox + 200, 0, 0); }
                    var dia = Beam(P(ox + 150, 0, 150), P(ox + 3000, 0, 3000), V(0, 1, 0));
                    drv.Add(Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(col, P(ox, 0, 0)));
                    drv.Add(Tuple.Create(second, sp));
                    drv.Add(Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(dia, P(ox + 150, 0, 150)));
                    break;
                }
                default:
                {
                    rule = "SinglePurlinPlate";
                    FilerObject raf; Autodesk.AdvanceSteel.Geometry.Point3d rp = P(ox + 1500, 0, 3000);
                    if (which == "purlinP") raf = Plate(ox, -75, ox + 3000, 75, 2990, 10);
                    else raf = Beam(P(ox, 0, 2873), P(ox + 3000, 0, 2873), V(0, 0, 1));
                    var pur = Beam(P(ox + 1500, -1500, 3127), P(ox + 1500, 1500, 3127), V(0, 0, 1));
                    drv.Add(Tuple.Create(raf, rp));
                    drv.Add(Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(pur, P(ox + 1500, 0, 3127)));
                    break;
                }
            }
            res["rule"] = rule;
            res["inputs"] = drv.Select(d => d.Item1.GetType().Name + ":" + d.Item1.Handle).ToArray();
            try
            {
                T("ctor " + rule);
                var j = new UserAutoConstructionObject(rule, drv, new List<Autodesk.AdvanceSteel.Geometry.Point3d>());
                T("WriteToDb");
                var jid = j.WriteToDb();
                res["jointWrite"] = jid == null || jid.IsNull() ? "NULL" : j.Handle;
                if (jid != null && !jid.IsNull())
                {
                    T("UpdateDrivenConstruction");
                    try { ((IJoint)j).UpdateDrivenConstruction(); res["update"] = "ok"; } catch (Exception ex) { res["update"] = "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
                    T("summarise");
                    try { res["jointInputs"] = j.InputObjects.Select(x => x.GetType().Name + ":" + x.Handle).ToArray(); } catch (Exception ex) { res["jointInputs"] = "ERR " + ex.GetType().Name; }
                    var created = j.CreatedObjects?.ToList() ?? new List<FilerObject>();
                    res["createdCount"] = created.Count;
                    res["createdTypes"] = created.GroupBy(c => c.GetType().Name).ToDictionary(g => g.Key, g => g.Count());
                    try { using var f = ((IJoint)j).Save(); res["paramCount"] = f.GetItems().Count; } catch (Exception ex) { res["paramCount"] = "ERR " + ex.GetType().Name; }
                }
            }
            catch (Exception ex) { res["error"] = "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
            T("commit");
            access.Commit();
        }
        T("done");
        return res;
    }

    /// <summary>J4 (WRITES, throwaway DWG only): joints whose selection asks for POINTS. Points go into the ctor's second
    /// list (List&lt;Point3d&gt;). Scenarios (own members at an X offset each):
    ///   stiff      Stiffener: beam x 0..4000, point (2000,0,0)
    ///   stiffNone  Stiffener without the point (control)
    ///   rods       TensionRods: columns x 0 / x 6000 (h 4000), start (0,0,500), end (6000,0,3500)
    ///   rodsSwap   TensionRods with start/end swapped
    ///   wind2      WindBracingAG2: same members and points as rods
    /// Reports write / update / created types, created beams' end points, plate box centres.</summary>
    public static object PointScenario(string which)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        File.WriteAllText(Trace, "point scenario " + which + Environment.NewLine);
        const string UB = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var res = new Dictionary<string, object> { ["scenario"] = which };
        Autodesk.AdvanceSteel.Geometry.Point3d P(double x, double y, double z) => new(x, y, z);
        Autodesk.AdvanceSteel.Geometry.Vector3d V(double x, double y, double z) => new(x, y, z);
        string F(Autodesk.AdvanceSteel.Geometry.Point3d p) => $"{p.x:F0},{p.y:F0},{p.z:F0}";
        using (doc!.LockDocument())
        using (var access = new DocumentAccess())
        {
            double ox = which switch { "stiff" => 0, "stiffNone" => 8000, "rods" => 16000, "rodsSwap" => 26000, "wind2" => 36000, _ => throw new RpcException(ErrorCodes.Rejected, "unknown scenario") };
            Autodesk.AdvanceSteel.Modelling.StraightBeam Beam(Autodesk.AdvanceSteel.Geometry.Point3d a, Autodesk.AdvanceSteel.Geometry.Point3d b, Autodesk.AdvanceSteel.Geometry.Vector3d z)
            {
                var bm = new Autodesk.AdvanceSteel.Modelling.StraightBeam(UB, a, b, z);
                var id = bm.WriteToDb(); if (id == null || id.IsNull()) throw new RpcException(ErrorCodes.Rejected, "beam WriteToDb null"); return bm;
            }
            var drv = new List<Tuple<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>>();
            var pts = new List<Autodesk.AdvanceSteel.Geometry.Point3d>();
            string rule;
            if (which.StartsWith("stiff"))
            {
                rule = "Stiffener";
                var b = Beam(P(ox, 0, 0), P(ox + 4000, 0, 0), V(0, 0, 1));
                drv.Add(Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(b, P(ox + 2000, 0, 0)));
                if (which == "stiff") pts.Add(P(ox + 2000, 0, 0));
            }
            else
            {
                rule = which == "wind2" ? "WindBracingAG2" : "TensionRods";
                var c1 = Beam(P(ox, 0, 0), P(ox, 0, 4000), V(1, 0, 0));
                var c2 = Beam(P(ox + 6000, 0, 0), P(ox + 6000, 0, 4000), V(1, 0, 0));
                drv.Add(Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(c1, P(ox, 0, 500)));
                drv.Add(Tuple.Create<FilerObject, Autodesk.AdvanceSteel.Geometry.Point3d>(c2, P(ox + 6000, 0, 3500)));
                var s = P(ox, 0, 500); var e = P(ox + 6000, 0, 3500);
                if (which == "rodsSwap") { pts.Add(e); pts.Add(s); } else { pts.Add(s); pts.Add(e); }
            }
            res["rule"] = rule; res["points"] = pts.Select(F).ToArray();
            try
            {
                T("ctor " + rule);
                var j = new UserAutoConstructionObject(rule, drv, pts);
                T("WriteToDb");
                var jid = j.WriteToDb();
                res["jointWrite"] = jid == null || jid.IsNull() ? "NULL" : j.Handle;
                if (jid != null && !jid.IsNull())
                {
                    T("UpdateDrivenConstruction");
                    try { ((IJoint)j).UpdateDrivenConstruction(); res["update"] = "ok"; } catch (Exception ex) { res["update"] = "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
                    T("summarise");
                    try { res["jointInputs"] = j.InputObjects.Select(x => x.GetType().Name + ":" + x.Handle).ToArray(); } catch (Exception ex) { res["jointInputs"] = "ERR " + ex.GetType().Name; }
                    var created = j.CreatedObjects?.ToList() ?? new List<FilerObject>();
                    res["createdCount"] = created.Count;
                    res["createdTypes"] = created.GroupBy(c => c.GetType().Name).ToDictionary(g => g.Key, g => g.Count());
                    res["beams"] = created.OfType<Autodesk.AdvanceSteel.Modelling.Beam>().Select(b => b.GetType().Name + " " + F(b.GetPointAtStart()) + " -> " + F(b.GetPointAtEnd())).ToArray();
                    res["plateCentres"] = created.OfType<Autodesk.AdvanceSteel.Modelling.Plate>().Select(pl =>
                    {
                        try { var v = pl.GetModeler((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal")).Vertices.ToArray(); return F(P(v.Average(q => q.x), v.Average(q => q.y), v.Average(q => q.z))); }
                        catch (Exception ex) { return "ERR " + ex.GetType().Name; }
                    }).ToArray();
                    try { using var f = ((IJoint)j).Save(); res["paramCount"] = f.GetItems().Count; } catch (Exception ex) { res["paramCount"] = "ERR " + ex.GetType().Name; }
                }
            }
            catch (Exception ex) { res["error"] = "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
            T("commit");
            access.Commit();
        }
        T("done");
        return res;
    }

    /// <summary>J0e: save the active (throwaway) drawing in place.</summary>
    public static object SaveInPlace()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        if (doc == null || !doc.Name.Contains(@"\asll_run\")) throw new RpcException(ErrorCodes.Rejected, "refusing to save outside asll_run: " + doc?.Name);
        using (doc.LockDocument()) doc.Database.SaveAs(doc.Name, true, Autodesk.AutoCAD.DatabaseServices.DwgVersion.Current, doc.Database.SecurityParameters);
        return new { saved = doc.Name };
    }

    static Dictionary<string, object> Snap(UserAutoConstructionObject j, string name)
    {
        T("snap");
        var d = new Dictionary<string, object>();
        try { using var f = ((IJoint)j).Save(); d["param"] = f.GetItems().TryGetValue(name, out var v) ? v?.ToString() ?? "null" : "missing"; }
        catch (Exception ex) { d["param"] = "ERR " + ex.GetType().Name; }
        var created = new List<string>();
        foreach (var c in j.CreatedObjects ?? Enumerable.Empty<FilerObject>())
        {
            if (c is Autodesk.AdvanceSteel.Modelling.Plate p) created.Add($"Plate:{p.Handle} t{p.Thickness:F1}");
            else if (c is Autodesk.AdvanceSteel.Modelling.BoltPattern bp)
            {
                bp.GetMidpoints(out Autodesk.AdvanceSteel.Geometry.Point3d[] m);
                created.Add($"{bp.GetType().Name}:{bp.Handle} n{m?.Length} " + string.Join(" ", (m ?? Array.Empty<Autodesk.AdvanceSteel.Geometry.Point3d>()).Select(q => $"({q.x:F1},{q.y:F1},{q.z:F1})")));
            }
            else created.Add(c.GetType().Name + ":" + c.Handle);
        }
        d["created"] = created;
        return d;
    }

    static Dictionary<string, object> Describe(FilerObject fo, bool deep)
    {
        var d = new Dictionary<string, object> { ["type"] = fo.GetType().FullName!, ["handle"] = fo.Handle };
        var chain = new List<string>(); for (var t = fo.GetType(); t != null && t != typeof(object); t = t.BaseType) chain.Add(t.Name);
        d["typeChain"] = chain;
        if (fo is PassiveConstructionObject pco)
        {
            d["drivers"] = Handles(() => pco.Drivers, "drivers");
            d["drivens"] = Handles(() => pco.Drivens, "drivens");
            d["rule"] = Getters(() => pco.Rule, "rule", deep);
            d["parameterSet"] = Getters(() => pco.ParameterSet, "parameterSet", deep);
        }
        if (fo is UserAutoConstructionObject uac)
        {
            d["inputObjects"] = Handles(() => uac.InputObjects, "input");
            d["createdObjects"] = Handles(() => uac.CreatedObjects, "created");
        }
        d["getters"] = Getters(() => fo, "self", deep);
        return d;
    }

    static object Handles(Func<object?> get, string what)
    {
        T("  handles " + what);
        try
        {
            var v = get();
            if (v is null) return "null";
            if (v is System.Collections.IEnumerable e && v is not string)
            {
                var list = new List<string>();
                foreach (var x in e)
                {
                    if (x is AsObjectId oid)
                    {
                        try { var f = DatabaseManager.Open(oid, FilerObject.eOpenMode.kNormal); list.Add(f == null ? "null" : f.GetType().Name + ":" + f.Handle + ProfileOf(f)); }
                        catch (Exception ex) { list.Add("ERR " + ex.GetType().Name); }
                    }
                    else if (x is FilerObject f2) list.Add(f2.GetType().Name + ":" + f2.Handle + ProfileOf(f2));
                    else list.Add(x?.GetType().Name + ":" + x);
                }
                return list;
            }
            return v.GetType().Name + ":" + v;
        }
        catch (Exception ex) { return "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
    }

    static string ProfileOf(FilerObject f)
    {
        try { return f is Autodesk.AdvanceSteel.Modelling.Beam b ? " [" + b.ProfSectionName + "]" : f is Autodesk.AdvanceSteel.Modelling.Plate p ? $" [plate t{p.Thickness:F1}]" : ""; }
        catch { return ""; }
    }

    /// <summary>Public parameterless instance property getters of the object (declared on AS types only).</summary>
    static object Getters(Func<object?> get, string what, bool deep)
    {
        T("  getters " + what);
        object? o;
        try { o = get(); } catch (Exception ex) { return "ERR " + (ex.InnerException ?? ex).GetType().Name; }
        if (o is null) return "null";
        var d = new SortedDictionary<string, object> { ["$type"] = o.GetType().FullName! };
        foreach (var p in o.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !p.CanRead || Skip.Contains(p.Name)) continue;
            if (p.DeclaringType?.Namespace?.StartsWith("Autodesk.AdvanceSteel") != true) continue;
            if (!deep && p.DeclaringType != o.GetType()) continue;
            T("    " + what + "." + p.Name);
            try
            {
                var v = p.GetValue(o);
                d[p.Name] = v switch
                {
                    null => "null",
                    string s => s,
                    System.Collections.IEnumerable e => string.Join(", ", e.Cast<object>().Take(30).Select(x => x?.ToString() ?? "null")),
                    _ => v.ToString() ?? ""
                };
            }
            catch (Exception ex) { d[p.Name] = "ERR " + (ex.InnerException ?? ex).GetType().Name; }
        }
        return d;
    }
}

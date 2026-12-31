#if ASLL_PROBES // whole file: Debug configuration only
using System.Text;
using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;

namespace AsLiveLink.Server;

/// <summary>TEST ONLY (ASLL_DEBUG=1). Exploratory probes whose results are written into docs; never used by components.</summary>
public static partial class DebugProbe
{
    static string Try(Func<object> f) { try { return Convert.ToString(f(), System.Globalization.CultureInfo.InvariantCulture); } catch (Exception ex) { return "ERR:" + ex.GetType().Name + ":" + ex.Message; } }

    public static object BoltRect()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var b = new FinitRectScrewBoltPattern(new Point3d(0, 0, 0), new Point3d(200, 100, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
            o["defaults.Nx"] = Try(() => b.Nx); o["defaults.Ny"] = Try(() => b.Ny);
            o["defaults.Dx"] = Try(() => b.Dx); o["defaults.Dy"] = Try(() => b.Dy);
            o["defaults.Length"] = Try(() => b.Length); o["defaults.Height"] = Try(() => b.Height);
            o["defaults.Wx"] = Try(() => b.Wx); o["defaults.Wy"] = Try(() => b.Wy);
            o["defaults.ScrewDiameter"] = Try(() => b.ScrewDiameter); o["defaults.ScrewLength"] = Try(() => b.ScrewLength);
            o["defaults.Standard"] = Try(() => b.Standard); o["defaults.Grade"] = Try(() => b.Grade); o["defaults.BoltAssembly"] = Try(() => b.BoltAssembly);
            o["defaults.UpperLeft"] = Try(() => $"{b.MidpointOnUpperLeft.x},{b.MidpointOnUpperLeft.y},{b.MidpointOnUpperLeft.z}");
            o["defaults.LowerRight"] = Try(() => $"{b.MidpointOnLowerRight.x},{b.MidpointOnLowerRight.y},{b.MidpointOnLowerRight.z}");
            o["set.Nx"] = Try(() => { b.Nx = 3; return b.Nx; });
            o["set.Ny"] = Try(() => { b.Ny = 2; return b.Ny; });
            o["set.Dx"] = Try(() => { b.Dx = 80; return b.Dx; });
            o["set.Dy"] = Try(() => { b.Dy = 60; return b.Dy; });
            o["after.Length"] = Try(() => b.Length); o["after.Height"] = Try(() => b.Height);
            o["after.UpperLeft"] = Try(() => $"{b.MidpointOnUpperLeft.x},{b.MidpointOnUpperLeft.y},{b.MidpointOnUpperLeft.z}");
            o["after.LowerRight"] = Try(() => $"{b.MidpointOnLowerRight.x},{b.MidpointOnLowerRight.y},{b.MidpointOnLowerRight.z}");
            var oid = b.WriteToDb();
            o["write.idNull"] = Try(() => oid == null || oid.IsNull());
            o["write.handle"] = Try(() => b.Handle);
            o["written.Nx"] = Try(() => b.Nx); o["written.Ny"] = Try(() => b.Ny);
            o["written.Dx"] = Try(() => b.Dx); o["written.Dy"] = Try(() => b.Dy);
            o["written.ScrewDiameter"] = Try(() => b.ScrewDiameter);
            access.Commit();
        }
        return o;
    }

    public static object PlateHole()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var mt = typeof(Matrix3d);
        int k = 0;
        foreach (var c in mt.GetConstructors()) o["matrix.ctor" + k++] = string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name));
        foreach (var m in mt.GetMethods().Where(m => m.Name.StartsWith("Set") || m.Name.Contains("Coord") || m.Name.Contains("Origin"))) o["matrix.m." + m.Name + "." + m.GetParameters().Length] = string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name));
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var verts = new[] { new Point3d(0, 0, 0), new Point3d(400, 0, 0), new Point3d(400, 300, 0), new Point3d(0, 300, 0) };
            var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 10);
            var oid = plate.WriteToDb();
            o["plate.idNull"] = Try(() => oid == null || oid.IsNull());
            o["plate.area0"] = Try(() => plate.GetArea());
            o["plate.defPlane"] = Try(() => $"{plate.DefinitionPlane.Origin.x},{plate.DefinitionPlane.Origin.y},{plate.DefinitionPlane.Origin.z} n={plate.DefinitionPlane.Normal.x},{plate.DefinitionPlane.Normal.y},{plate.DefinitionPlane.Normal.z}");
            o["plate.holes0"] = Try(() => { plate.GetNumberOfConnectedHoles(out int a, out int b); return a + "/" + b; });
            access.Commit();
        }
        return o;
    }

    public static object PlateHole2()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var verts = new[] { new Point3d(0, 0, 0), new Point3d(400, 0, 0), new Point3d(400, 300, 0), new Point3d(0, 300, 0) };
            var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 10);
            plate.WriteToDb();
            o["area0"] = Try(() => plate.GetArea());
            var cs = new Matrix3d();
            cs.SetCoordSystem(new Point3d(200, 150, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
            ConnectionHolePlate h = null;
            o["ctor"] = Try(() => { h = new ConnectionHolePlate(plate, cs); return "ok"; });
            o["setHole"] = Try(() => { h.Hole = new Autodesk.AdvanceSteel.Contours.Hole(30); return h.Hole.Diameter; });
            o["write"] = Try(() => { var id = h.WriteToDb(); return id == null || id.IsNull() ? "NULL" : h.Handle; });
            o["area1"] = Try(() => plate.GetArea());
            o["holes1"] = Try(() => { plate.GetNumberOfConnectedHoles(out int a, out int b); return a + "/" + b; });
            o["hole.diameter"] = Try(() => h.Hole.Diameter);
            o["hole.type"] = Try(() => h.Hole.Type);
            o["h.isNew"] = Try(() => h.IsKindOf(FilerObject.eObjectType.kConnectionHolePlate));
            access.Commit();
        }
        return o;
    }

    public static object PlateHole3()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var verts = new[] { new Point3d(0, 0, 0), new Point3d(400, 0, 0), new Point3d(400, 300, 0), new Point3d(0, 300, 0) };
            var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 10);
            plate.WriteToDb();
            var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
            System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
            void T(string m) => System.IO.File.AppendAllText(trace, m + Environment.NewLine);
            void Snap(string tag)
            {
                void R(string k, Func<object> f) { T("try " + tag + "." + k); var v = Try(f); o[tag + "." + k] = v; T("  " + tag + "." + k + " = " + v); }
                R("volume", () => plate.Volume);
                R("numFeatures", () => plate.NumFeatures());
                R("connHoles", () => { plate.GetNumberOfConnectedHoles(out int a, out int b); return a + "/" + b; });
                R("numHoles", () => plate.NumberOfHoles);
            }
            Snap("0.before");
            var cs = new Matrix3d();
            cs.SetCoordSystem(new Point3d(200, 150, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
            var h = new ConnectionHolePlate(plate, cs);
            h.Hole = new Autodesk.AdvanceSteel.Contours.Hole(30);
            o["1.write"] = Try(() => { var id = h.WriteToDb(); return id == null || id.IsNull() ? "NULL" : h.Handle; });
            T("after h.WriteToDb"); Snap("1.afterWriteOnly");
            T("before AddFeature"); o["2.addFeature"] = Try(() => plate.AddFeature(h)); T("after AddFeature");
            o["2.plateWrite"] = Try(() => { var id = plate.WriteToDb(); return id == null || id.IsNull() ? "NULL" : "ok"; });
            Snap("2.afterAddFeature");
            o["3.expectedVolume"] = (400.0 * 300 * 10 - Math.PI * 15 * 15 * 10).ToString("F1");
            access.Commit();
        }
        return o;
    }

    public static object BoltConnect()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void R(string k, Func<object> f) { System.IO.File.AppendAllText(trace, "try " + k + Environment.NewLine); var v = Try(f); o[k] = v; System.IO.File.AppendAllText(trace, "  " + k + " = " + v + Environment.NewLine); }
        o["enum.eAssemblyLocation"] = string.Join(",", string.Join(",", Enum.GetNames(typeof(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation)).Select((n, i) => n + "=" + Convert.ToInt32(Enum.GetValues(typeof(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation)).GetValue(i)))));
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var verts = new[] { new Point3d(0, 0, 0), new Point3d(400, 0, 0), new Point3d(400, 300, 0), new Point3d(0, 300, 0) };
            var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 10);
            plate.WriteToDb();
            var bolt = new FinitRectScrewBoltPattern(new Point3d(120, 100, 0), new Point3d(280, 200, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
            bolt.Nx = 2; bolt.Ny = 2; bolt.Dx = 160; bolt.Dy = 100; bolt.ScrewDiameter = 20;
            bolt.WriteToDb();
            R("before.volume", () => plate.Volume);
            R("before.features", () => plate.NumFeatures());
            R("connect", () => { bolt.Connect(new FilerObject[] { plate }, (Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation)Enum.GetValues(typeof(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation)).GetValue(0)); return "ok"; });
            R("after.bolt.write", () => { var id = bolt.WriteToDb(); return id == null || id.IsNull() ? "NULL" : "ok"; });
            R("after.plate.write", () => { var id = plate.WriteToDb(); return id == null || id.IsNull() ? "NULL" : "ok"; });
            R("after.volume", () => plate.Volume);
            R("after.features", () => plate.NumFeatures());
            R("after.numHoles", () => plate.NumberOfHoles);
            R("bolt.holes", () => { bolt.GetHoles(out var hs); return hs == null ? "null" : hs.Length + ""; });
            R("expected.volume", () => (400.0 * 300 * 10 - 4 * Math.PI * Math.Pow(10 + 1, 2) * 10).ToString("F0") + "(if hole d=22) or " + (400.0 * 300 * 10 - 4 * Math.PI * 100 * 10).ToString("F0") + "(d=20)");
            access.Commit();
        }
        return o;
    }

    public static object BoltConnect2()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void R(string k, Func<object> f) { System.IO.File.AppendAllText(trace, "try " + k + Environment.NewLine); var v = Try(f); o[k] = v; System.IO.File.AppendAllText(trace, "  " + k + " = " + v + Environment.NewLine); }
        var loc = typeof(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation);
        Plate MkPlate(double z) { var v = new[] { new Point3d(0, 0, z), new Point3d(400, 0, z), new Point3d(400, 300, z), new Point3d(0, 300, z) }; var pl = new Plate(new Plane(v[0], new Vector3d(0, 0, 1)), v, 10); pl.WriteToDb(); return pl; }
        FinitRectScrewBoltPattern MkBolt(double cx, double cy) { var b = new FinitRectScrewBoltPattern(new Point3d(cx - 80, cy - 50, 0), new Point3d(cx + 80, cy + 50, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); b.Nx = 2; b.Ny = 2; b.Dx = 160; b.Dy = 100; b.ScrewDiameter = 20; b.WriteToDb(); return b; }
        object L(string n) => Enum.Parse(loc, n);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // A: bolt outside the plate
            var pA = MkPlate(0); var bA = MkBolt(900, 100);
            R("A.outside.connect", () => { bA.Connect(new FilerObject[] { pA }, (dynamic)L("kInShop")); bA.WriteToDb(); pA.WriteToDb(); return "ok"; });
            R("A.outside.plateHoles", () => pA.NumberOfHoles);
            R("A.outside.plateFeatures", () => pA.NumFeatures());
            // B: one bolt through two stacked plates
            var p1 = MkPlate(0); var p2 = MkPlate(10); var bB = MkBolt(200, 150);
            R("B.two.connect", () => { bB.Connect(new FilerObject[] { p1, p2 }, (dynamic)L("kInShop")); bB.WriteToDb(); p1.WriteToDb(); p2.WriteToDb(); return "ok"; });
            R("B.two.plate1Holes", () => p1.NumberOfHoles); R("B.two.plate2Holes", () => p2.NumberOfHoles);
            R("B.two.boltHoleObjs", () => { bB.GetHoles(out var hs); return hs == null ? "null" : hs.Length + ""; });
            R("B.two.holeDiameter", () => { bB.GetHoles(out var hs); return hs[0].Hole.Diameter; });
            R("B.two.holeTolerance", () => bB.HoleTolerance);
            R("B.two.screwDiameter", () => bB.ScrewDiameter);
            // C: remove one connected object
            R("C.remove.plate2", () => { bB.RemoveConnectedObjects(new FilerObject[] { p2 }); bB.WriteToDb(); p1.WriteToDb(); p2.WriteToDb(); return "ok"; });
            R("C.remove.plate1Holes", () => p1.NumberOfHoles); R("C.remove.plate2Holes", () => p2.NumberOfHoles);
            // D: assembly locations
            foreach (var n in Enum.GetNames(loc).Where(x => x.StartsWith("kO") || x.StartsWith("kS") || x.StartsWith("kI")))
            {
                var pd = MkPlate(0); var bd = MkBolt(200, 150);
                R("D." + n + ".connect", () => { bd.Connect(new FilerObject[] { pd }, (dynamic)L(n)); bd.WriteToDb(); pd.WriteToDb(); return "ok"; });
                R("D." + n + ".plateHoles", () => pd.NumberOfHoles);
                R("D." + n + ".boltLocation", () => bd.AssemblyLocation);
            }
            access.Commit();
        }
        return o;
    }

    public static object BeamCuts()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void R(string k, Func<object> f) { System.IO.File.AppendAllText(trace, "try " + k + Environment.NewLine); var v = Try(f); o[k] = v; System.IO.File.AppendAllText(trace, "  " + k + " = " + v + Environment.NewLine); }
        string Names(Type t) => string.Join(",", Enum.GetNames(t).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(t, n))));
        o["enum.eEnd"] = Try(() => Names(typeof(Autodesk.AdvanceSteel.Modelling.Beam).Assembly.GetType("Autodesk.AdvanceSteel.ConstructionTypes.FeatureObject+eEnd") ?? typeof(BeamShortening).GetProperty("End").PropertyType));
        o["enum.eSide"] = Try(() => Names(typeof(BeamNotch).GetProperty("Side").PropertyType));
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        object Parse(Type t, int i) => Enum.GetValues(t).GetValue(i);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            Beam Mk(double y) { var b = new StraightBeam(SEC, new Point3d(0, y, 0), new Point3d(3000, y, 0), new Vector3d(0, 0, 1)); b.WriteToDb(); return b; }
            void Snap(string tag, Beam b) { R(tag + ".sysLength", () => b.SysLength); R(tag + ".features", () => b.NumFeatures()); }
            // Plane cut (shortening with angle)
            var b1 = Mk(0); Snap("cut.0", b1);
            var endT = typeof(BeamShortening).GetProperty("End").PropertyType;
            void T(string m) => System.IO.File.AppendAllText(trace, "  step: " + m + Environment.NewLine);
            R("cut.add", () =>
            {
                T("ctor(end,length)"); var cut = new BeamShortening((dynamic)Parse(endT, 1), 100.0);
                T("props"); o["cut.insLength"] = Try(() => cut.InsLength); o["cut.end"] = Try(() => cut.End);
                T("AddFeature"); var r = b1.AddFeature(cut);
                T("AddFeature returned " + r); b1.WriteToDb(); T("WriteToDb done"); return "ok";
            });
            Snap("cut.1", b1);
            // Angled plane cut: plane normal tilted 30 deg about Z
            var b2 = Mk(1000); Snap("angled.0", b2);
            R("angled.add", () =>
            {
                T("ctor"); var cut = new BeamShortening((dynamic)Parse(endT, 1), 100.0);
                T("set AngleOnZ"); cut.AngleOnZ = Math.PI / 6;
                T("readback AngleOnZ=" + cut.AngleOnZ); o["angled.angleOnZ"] = cut.AngleOnZ.ToString("R");
                b2.AddFeature(cut); b2.WriteToDb(); return "ok";
            });
            Snap("angled.1", b2);
            R("cut.insLengths", () => { foreach (var fid in b2.GetFeatures(false)) if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is BeamShortening sh) return sh.InsLength + " angleZ=" + sh.AngleOnZ + " end=" + sh.End; return "none"; });
            // Cope (notch)
            var b3 = Mk(2000); Snap("cope.0", b3);
            var sideT = typeof(BeamNotch).GetProperty("Side").PropertyType;
            R("cope.add", () =>
            {
                var nt = new BeamNotch2Ortho((dynamic)Parse(endT, 0), (dynamic)Parse(sideT, 0), 100, 30);
                b3.AddFeature(nt); b3.WriteToDb(); return "ok";
            });
            Snap("cope.1", b3);
            R("cope.depth", () => { foreach (var fid in b3.GetFeatures(false)) if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is BeamNotch n) return n.ReferenceDepth + "x" + n.ReferenceLength + " side=" + n.Side + " end=" + n.End; return "none"; });
            access.Commit();
        }
        return o;
    }

    public static object CopeOnly()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void T(string m) => System.IO.File.AppendAllText(trace, m + Environment.NewLine);
        void R(string k, Func<object> f) { T("try " + k); var v = Try(f); o[k] = v; T("  " + k + " = " + v); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var b = new StraightBeam(SEC, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1));
            b.WriteToDb();
            var endT = typeof(BeamNotch).GetProperty("End").PropertyType;
            var sideT = typeof(BeamNotch).GetProperty("Side").PropertyType;
            R("enum.end", () => string.Join(",", Enum.GetNames(endT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(endT, n)))));
            R("enum.side", () => string.Join(",", Enum.GetNames(sideT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(sideT, n)))));
            R("enum.bodyContext", () => string.Join(",", Enum.GetNames(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), n)))));
            R("beam.volume0", () => b.Volume);
            R("beam.weight0", () => b.GetWeight(0));
            R("modeler.type", () => { var m = b.GetModeler(((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0))); return m == null ? "null" : m.GetType().FullName; });
            R("modeler.members", () =>
            {
                var m = b.GetModeler(((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0)));
                return string.Join(";", m.GetType().GetMembers().Where(x => x.MemberType == System.Reflection.MemberTypes.Property || x.MemberType == System.Reflection.MemberTypes.Method)
                    .Select(x => x.Name).Distinct().Where(n => !n.StartsWith("get_") && !n.StartsWith("set_")).Where(n => n.IndexOf("Vol", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Box", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Vert", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Extent", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Bound", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Area", StringComparison.OrdinalIgnoreCase) >= 0));
            });
            R("modeler.volume0", () => { var m = b.GetModeler(((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0))); return m.GetType().GetProperty("Volume")?.GetValue(m) ?? m.GetType().GetMethod("GetVolume")?.Invoke(m, null) ?? "n/a"; });
            R("cope.add", () =>
            {
                T("ctor"); var nt = new BeamNotch2Ortho((dynamic)Enum.GetValues(endT).GetValue(0), (dynamic)Enum.GetValues(sideT).GetValue(0), 100.0, 30.0);
                T("AddFeature"); var r = b.AddFeature(nt); T("AddFeature returned " + r);
                b.WriteToDb(); T("WriteToDb"); return "ok";
            });
            R("beam.features1", () => b.NumFeatures());
            R("beam.volume1", () => b.Volume);
            R("modeler.volume1", () => { var m = b.GetModeler(((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0))); return m.GetType().GetProperty("Volume")?.GetValue(m) ?? m.GetType().GetMethod("GetVolume")?.Invoke(m, null) ?? "n/a"; });
            R("cope.readback", () => { foreach (var fid in b.GetFeatures(false)) if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is BeamNotch n) return $"depth={n.ReferenceDepth} length={n.ReferenceLength} side={n.Side} end={n.End}"; return "none"; });
            access.Commit();
        }
        return o;
    }

    public static object CopeSweep()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void T(string m) => System.IO.File.AppendAllText(trace, m + Environment.NewLine);
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var endT = typeof(BeamNotch).GetProperty("End").PropertyType;
        var sideT = typeof(BeamNotch).GetProperty("Side").PropertyType;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (en, sn, len, dep) in new[] { ("kStart", "kUpper", 100.0, 30.0), ("kStart", "kUpper", 100.0, 60.0), ("kStart", "kUpper", 200.0, 30.0), ("kEnd", "kUpper", 100.0, 30.0), ("kStart", "kLower", 100.0, 30.0) })
            {
                string key = $"r{row++}.{en}.{sn}.L{len}.D{dep}";
                try
                {
                    var b = new StraightBeam(SEC, new Point3d(0, row * 1000.0, 0), new Point3d(3000, row * 1000.0, 0), new Vector3d(0, 0, 1));
                    b.WriteToDb();
                    double v0 = b.Volume;
                    T(key + " ctor");
                    var nt = new BeamNotch2Ortho((dynamic)Enum.Parse(endT, en), (dynamic)Enum.Parse(sideT, sn), len, dep);
                    b.AddFeature(nt); b.WriteToDb();
                    double v1 = b.Volume;
                    string rb = "none";
                    foreach (var fid in b.GetFeatures(false)) if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is BeamNotch n) rb = $"refDepth={n.ReferenceDepth} refLength={n.ReferenceLength} side={n.Side} end={n.End} cornerR={n.CornerRadius}";
                    o[key] = $"dVol={v0 - v1:F0} {rb}";
                    T(key + " = " + o[key]);
                }
                catch (Exception ex) { o[key] = "ERR " + ex.Message; T(key + " = " + o[key]); }
            }
            access.Commit();
        }
        return o;
    }

    public static object CopeWhere()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void T(string m) => System.IO.File.AppendAllText(trace, m + Environment.NewLine);
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var endT = typeof(BeamNotch).GetProperty("End").PropertyType;
        var sideT = typeof(BeamNotch).GetProperty("Side").PropertyType;
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        // Count body vertices inside a box (x range, z range) = proxy for "material removed there".
        string Probe(Beam b, string tag)
        {
            var m = b.GetModeler(ctx);
            var vs = m.Vertices;
            if (vs == null) return tag + " vertices=null";
            var pts = vs.Select(v => (x: v.x, y: v.y, z: v.z)).ToArray();
            return $"{tag} n={pts.Length} x[{pts.Min(p => p.x):F1},{pts.Max(p => p.x):F1}] z[{pts.Min(p => p.z):F1},{pts.Max(p => p.z):F1}] " +
                   $"nearStartTop={pts.Count(p => p.x < 100.5 && p.z > 0)} nearStartBot={pts.Count(p => p.x < 100.5 && p.z < 0)} nearEndTop={pts.Count(p => p.x > 2899.5 && p.z > 0)} nearEndBot={pts.Count(p => p.x > 2899.5 && p.z < 0)}";
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (en, sn) in new[] { ("kNoEnd", "kUpper"), ("kStart", "kUpper"), ("kStart", "kLower"), ("kEnd", "kUpper"), ("kEnd", "kLower") })
            {
                string key = $"{en}.{sn}";
                try
                {
                    var b = new StraightBeam(SEC, new Point3d(0, row++ * 1000.0, 0), new Point3d(3000, (row - 1) * 1000.0, 0), new Vector3d(0, 0, 1));
                    b.WriteToDb();
                    o[key + ".before"] = Probe(b, "before");
                    if (en != "kNoEnd")
                    {
                        var nt = new BeamNotch2Ortho((dynamic)Enum.Parse(endT, en), (dynamic)Enum.Parse(sideT, sn), 100.0, 30.0);
                        b.AddFeature(nt); b.WriteToDb();
                    }
                    o[key + ".after"] = Probe(b, "after");
                    T(key + " before: " + o[key + ".before"]); T(key + " after: " + o[key + ".after"]);
                }
                catch (Exception ex) { o[key] = "ERR " + ex.Message; T(key + " ERR " + ex.Message); }
            }
            access.Commit();
        }
        return o;
    }

    public static object CopeTag()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void R(string k, Func<object> f) { System.IO.File.AppendAllText(trace, "try " + k + Environment.NewLine); var v = Try(f); o[k] = v; System.IO.File.AppendAllText(trace, "  " + k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var endT = typeof(BeamNotch).GetProperty("End").PropertyType;
        var sideT = typeof(BeamNotch).GetProperty("Side").PropertyType;
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        string Where(Beam b) { var m = b.GetModeler(ctx); var pts = m.Vertices.ToArray(); return $"startZpos={pts.Count(p => p.x < 100.5 && p.z > 0)} startZneg={pts.Count(p => p.x < 100.5 && p.z < 0)} n={pts.Length}"; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // tag + delete on a normal beam
            var b = new StraightBeam(SEC, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
            R("v0", () => b.Volume);
            BeamNotch2Ortho nt = null;
            R("add", () => { nt = new BeamNotch2Ortho((dynamic)Enum.Parse(endT, "kStart"), (dynamic)Enum.Parse(sideT, "kUpper"), 100.0, 30.0); b.AddFeature(nt); b.WriteToDb(); return b.NumFeatures(); });
            R("v1", () => b.Volume);
            R("tag.set", () => { nt.setXData(Protocol.XDataName, System.Text.Encoding.UTF8.GetBytes("{\"c\":\"x\",\"i\":0}")); nt.markChanged(false); nt.WriteToDb(); return "ok"; });
            R("tag.readback.viaGetFeatures", () => { foreach (var fid in b.GetFeatures(false)) { var f = DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal); var raw = f?.getXData(Protocol.XDataName); return (f?.GetType().Name) + " tag=" + (raw == null ? "null" : System.Text.Encoding.UTF8.GetString(raw)); } return "no features"; });
            R("tag.inModelObjectIds", () => { DatabaseManager.GetModelObjectIds(out var ids); return ids.Length + " ids; features among them=" + ids.Count(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal) is BeamNotch); });
            R("del", () => { var r = b.DelFeature(nt); b.WriteToDb(); return r + " features=" + b.NumFeatures(); });
            R("v2.afterDel", () => b.Volume);
            // side vs beam flip
            string[] sides = { "kUpper", "kLower" };
            double yy = 1000;
            foreach (var zdir in new[] { 1.0, -1.0 })
                foreach (var sn in sides)
                {
                    var bb = new StraightBeam(SEC, new Point3d(0, yy, 0), new Point3d(3000, yy, 0), new Vector3d(0, 0, zdir)); bb.WriteToDb();
                    var n2 = new BeamNotch2Ortho((dynamic)Enum.Parse(endT, "kStart"), (dynamic)Enum.Parse(sideT, sn), 100.0, 30.0);
                    bb.AddFeature(n2); bb.WriteToDb();
                    string key = $"z{zdir:+0;-0}.{sn}";
                    R(key, () => Where(bb));
                    yy += 1000;
                }
            access.Commit();
        }
        return o;
    }

    public static object TaperedProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void R(string k, Func<object> f) { System.IO.File.AppendAllText(trace, "try " + k + Environment.NewLine); var v = Try(f); o[k] = v; System.IO.File.AppendAllText(trace, "  " + k + " = " + v + Environment.NewLine); }
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var b = new BeamTapered(new Point3d(0, 0, 0), new Point3d(6000, 0, 0), new Vector3d(0, 0, 1), 500, 250, 10);
            b.WriteToDb();
            R("sysLength", () => b.SysLength);
            R("volume", () => b.Volume);
            R("weight", () => b.GetWeight(0));
            R("profName", () => b.ProfName);
            R("type", () => b.GetType().FullName);
            R("props", () => string.Join(";", b.GetType().GetProperties().Select(p => p.Name).Where(n => n.IndexOf("Height", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Web", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Flange", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Thick", StringComparison.OrdinalIgnoreCase) >= 0)));
            foreach (var c in new[] { Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext.kNormal })
            {
                R("modeler.null", () => b.GetModeler(ctx) == null);
                R("modeler.volume", () => b.GetModeler(ctx).Volume);
                R("modeler.vertices", () => { var v = b.GetModeler(ctx).Vertices.ToArray(); return v.Length + " x[" + v.Min(p => p.x).ToString("F1") + "," + v.Max(p => p.x).ToString("F1") + "] z[" + v.Min(p => p.z).ToString("F1") + "," + v.Max(p => p.z).ToString("F1") + "]"; });
                R("modeler.zAtStart", () => { var v = b.GetModeler(ctx).Vertices.Where(p => p.x < 1).ToArray(); return v.Length == 0 ? "none" : v.Min(p => p.z).ToString("F1") + ".." + v.Max(p => p.z).ToString("F1"); });
                R("modeler.zAtEnd", () => { var v = b.GetModeler(ctx).Vertices.Where(p => p.x > 5999).ToArray(); return v.Length == 0 ? "none" : v.Min(p => p.z).ToString("F1") + ".." + v.Max(p => p.z).ToString("F1"); });
            }
            access.Commit();
        }
        return o;
    }

    public static object TaperedComponents()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void R(string k, Func<object> f) { System.IO.File.AppendAllText(trace, "try " + k + Environment.NewLine); var v = Try(f); o[k] = v; System.IO.File.AppendAllText(trace, "  " + k + " = " + v + Environment.NewLine); }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var b = new BeamTapered(new Point3d(0, 0, 0), new Point3d(6000, 0, 0), new Vector3d(0, 0, 1), 500, 250, 10);
            b.WriteToDb();
            R("createComponents", () => { var id = b.CreateComponents(); return id == null || id.IsNull() ? "NULL" : "ok " + id.Handle; });
            R("write", () => { b.WriteToDb(); return "ok"; });
            R("elements", () => { b.getCompoundElements(out var els); return els == null ? "null" : els.Length + ": " + string.Join(",", els.Select(e => e.GetType().Name + "@" + e.Handle)); });
            R("volume", () => b.Volume);
            R("weight", () => b.GetWeight(0));
            R("segments", () => { b.GetSegmentsData(out var d, out var h, out var al); return "d=" + string.Join("/", d) + " h=" + string.Join("/", h); });
            R("totalVolumeOfElements", () => { b.getCompoundElements(out var els); return els.OfType<Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement>().Sum(e => e.Volume); });
            access.Commit();
        }
        return o;
    }

    /// <summary>TEST ONLY: start a command that waits for user input (LINE), to see how main-thread dispatch behaves while AS is busy.</summary>
    public static object StartLine()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument.SendStringToExecute("_.LINE ", true, false, false);
        return new { queued = true };
    }

    /// <summary>TEST ONLY: report AutoCAD command state (CMDNAMES, quiescence) without touching the model.</summary>
    public static object CmdState()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        return new { cmdnames = Convert.ToString(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CMDNAMES")), quiescent = doc.Editor.IsQuiescent,
            lastprompt = Convert.ToString(Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("LASTPROMPT")) };
    }

    public static object CopeCorner()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void T(string m) => System.IO.File.AppendAllText(trace, m + Environment.NewLine);
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var endT = typeof(BeamNotch).GetProperty("End").PropertyType;
        var sideT = typeof(BeamNotch).GetProperty("Side").PropertyType;
        var cornerT = typeof(BeamNotch).GetProperty("CornerType").PropertyType;
        o["enum.cornerType"] = string.Join(",", Enum.GetNames(cornerT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(cornerT, n))));
        T("enum " + o["enum.cornerType"]);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            var cases = new List<(string type, double radius)> { ("none", 0) };
            foreach (var n in Enum.GetNames(cornerT)) { cases.Add((n, 0)); cases.Add((n, 20)); }
            foreach (var (type, rad) in cases)
            {
                string key = $"r{row}.{type}.R{rad}";
                try
                {
                    var b = new StraightBeam(SEC, new Point3d(0, row * 1000.0, 0), new Point3d(3000, row * 1000.0, 0), new Vector3d(0, 0, 1)); row++;
                    b.WriteToDb();
                    double v0 = b.Volume;
                    var nt = new BeamNotch2Ortho((dynamic)Enum.Parse(endT, "kStart"), (dynamic)Enum.Parse(sideT, "kUpper"), 100.0, 30.0);
                    T(key + " before SetCorner");
                    if (type != "none") nt.SetCorner((dynamic)Enum.Parse(cornerT, type), rad);
                    T(key + " after SetCorner");
                    b.AddFeature(nt); b.WriteToDb();
                    string rb = "";
                    foreach (var fid in b.GetFeatures(false)) if (DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) is BeamNotch n) rb = $"cornerType={n.CornerType} radius={n.CornerRadius} refDepth={n.ReferenceDepth}";
                    o[key] = $"dVol={v0 - b.Volume:F0} {rb}";
                    T(key + " = " + o[key]);
                }
                catch (Exception ex) { o[key] = "ERR " + ex.Message; T(key + " = " + o[key]); }
            }
            access.Commit();
        }
        return o;
    }

    public static object RefAxisProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void T(string m) => System.IO.File.AppendAllText(trace, m + Environment.NewLine);
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var refT = typeof(Beam).GetProperty("RefAxis").PropertyType;
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        string Box(Beam b) { var v = b.GetModeler(ctx).Vertices.ToArray(); return $"y[{v.Min(p => p.y):F1},{v.Max(p => p.y):F1}] z[{v.Min(p => p.z):F1},{v.Max(p => p.z):F1}]"; }
        o["enum.refAxis"] = string.Join(",", Enum.GetNames(refT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(refT, n))));
        T("enum " + o["enum.refAxis"]);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            var b0 = new StraightBeam(SEC, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1)); b0.WriteToDb();
            o["default"] = $"refAxis={b0.RefAxis} offsets={b0.Offsets.x},{b0.Offsets.y} mirrored={b0.IsCrossSectionMirrored} box={Box(b0)}";
            T("default " + o["default"]);
            foreach (var name in Enum.GetNames(refT))
            {
                string key = "ref." + name;
                try
                {
                    row++;
                    var b = new StraightBeam(SEC, new Point3d(0, row * 1000.0, 0), new Point3d(3000, row * 1000.0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    T(key + " set");
                    b.RefAxis = (dynamic)Enum.Parse(refT, name); b.WriteToDb();
                    o[key] = $"read={b.RefAxis} box(y rel)={Box(b).Replace("y[", "y[")} yCentre={row * 1000.0}";
                    T(key + " = " + o[key]);
                }
                catch (Exception ex) { o[key] = "ERR " + ex.Message; T(key + " = " + o[key]); }
            }
            access.Commit();
        }
        return o;
    }

    public static object ZAxisProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            // beam along X; section is 146.1 wide x 251.4 high (UB254X146X31)
            foreach (var (name, z) in new[] { ("z+Z", new Vector3d(0, 0, 1)), ("z-Z", new Vector3d(0, 0, -1)), ("z+Y", new Vector3d(0, 1, 0)), ("z-Y", new Vector3d(0, -1, 0)), ("z(0,1,1)", new Vector3d(0, 1, 1)), ("z(0,0,2)", new Vector3d(0, 0, 2)) })
            {
                string key = name;
                try
                {
                    double y0 = row++ * 2000.0;
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), z); b.WriteToDb();
                    var v = b.GetModeler(ctx).Vertices.ToArray();
                    o[key] = $"dy[{v.Min(p => p.y) - y0:F1},{v.Max(p => p.y) - y0:F1}] z[{v.Min(p => p.z):F1},{v.Max(p => p.z):F1}] x[{v.Min(p => p.x):F1},{v.Max(p => p.x):F1}]";
                    System.IO.File.AppendAllText(trace, key + " = " + o[key] + Environment.NewLine);
                }
                catch (Exception ex) { o[key] = "ERR " + ex.Message; System.IO.File.AppendAllText(trace, key + " = " + o[key] + Environment.NewLine); }
            }
            access.Commit();
        }
        return o;
    }

    public static object ZAxisBentPoly()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        string Box(Beam b, double y0) { var v = b.GetModeler(ctx).Vertices.ToArray(); return $"dy[{v.Min(p => p.y) - y0:F1},{v.Max(p => p.y) - y0:F1}] z[{v.Min(p => p.z):F1},{v.Max(p => p.z):F1}] n={v.Length} vol={b.Volume:F0}"; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (name, z) in new[] { ("+Z", new Vector3d(0, 0, 1)), ("+Y", new Vector3d(0, 1, 0)), ("(0,1,1)", new Vector3d(0, 1, 1)), ("+X(parallel to chord)", new Vector3d(1, 0, 0)) })
            {
                double y0 = row++ * 3000.0;
                try
                {
                    var bb = new BentBeam(SEC, z, new Point3d(0, y0, 0), new Point3d(1500, y0 + 500, 0), new Point3d(3000, y0, 0)); bb.WriteToDb();
                    Log("bent." + name, Box(bb, y0));
                }
                catch (Exception ex) { Log("bent." + name, "ERR " + ex.Message); }
                try
                {
                    var pts = new[] { new Point3d(0, y0 + 1500, 0), new Point3d(2000, y0 + 1500, 0), new Point3d(2000, y0 + 2500, 0), new Point3d(4000, y0 + 2500, 0) };
                    var line = new Polyline3d(pts, new double[pts.Length], false, z, false, 1e-6, false, false);
                    var pb = new PolyBeam(SEC, line, z); pb.WriteToDb();
                    Log("poly." + name, Box(pb, y0 + 1500));
                }
                catch (Exception ex) { Log("poly." + name, "ERR " + ex.Message); }
            }
            access.Commit();
        }
        return o;
    }

    public static object PolyRefAxis()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var refT = typeof(Beam).GetProperty("RefAxis").PropertyType;
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var name in Enum.GetNames(refT).Where(n => n.StartsWith("kUpperL") || n == "kSysSys" || n == "kLowerRight" || n == "kMidLeft" || n == "kContourCenter"))
            {
                double y0 = row++ * 3000.0;
                try
                {
                    var pts = new[] { new Point3d(0, y0, 0), new Point3d(2000, y0, 0), new Point3d(2000, y0 + 1000, 0), new Point3d(4000, y0 + 1000, 0) };
                    var line = new Polyline3d(pts, new double[pts.Length], false, new Vector3d(0, 0, 1), false, 1e-6, false, false);
                    var pb = new PolyBeam(SEC, line, new Vector3d(0, 0, 1)); pb.WriteToDb();
                    string before = pb.RefAxis.ToString();
                    var v0 = pb.GetModeler(ctx).Vertices.ToArray();
                    string b0 = $"z[{v0.Min(p => p.z):F1},{v0.Max(p => p.z):F1}] dyMin={v0.Min(p => p.y) - y0:F1}";
                    pb.RefAxis = (dynamic)Enum.Parse(refT, name); pb.WriteToDb();
                    var v1 = pb.GetModeler(ctx).Vertices.ToArray();
                    Log("poly." + name, $"before={before} {b0} | read={pb.RefAxis} z[{v1.Min(p => p.z):F1},{v1.Max(p => p.z):F1}] dyMin={v1.Min(p => p.y) - y0:F1} vol={pb.Volume:F0}");
                }
                catch (Exception ex) { Log("poly." + name, "ERR " + ex.Message); }
            }
            access.Commit();
        }
        return o;
    }

    public static object BentRefAxis()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var refT = typeof(Beam).GetProperty("RefAxis").PropertyType;
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var name in new[] { "kSysSys", "kUpperLeft", "kMidLeft", "kLowerRight", "kContourCenter" })
            {
                double y0 = row++ * 3000.0;
                try
                {
                    var bb = new BentBeam(SEC, new Vector3d(0, 0, 1), new Point3d(0, y0, 0), new Point3d(1500, y0 + 500, 0), new Point3d(3000, y0, 0)); bb.WriteToDb();
                    string before = bb.RefAxis.ToString(); double vol0 = bb.Volume;
                    var a = bb.GetModeler(ctx).Vertices.ToArray();
                    bb.RefAxis = (dynamic)Enum.Parse(refT, name); bb.WriteToDb();
                    var v = bb.GetModeler(ctx).Vertices.ToArray();
                    Log("bent." + name, $"before={before} z[{a.Min(p => p.z):F1},{a.Max(p => p.z):F1}] dy[{a.Min(p => p.y) - y0:F1},{a.Max(p => p.y) - y0:F1}] | read={bb.RefAxis} z[{v.Min(p => p.z):F1},{v.Max(p => p.z):F1}] dy[{v.Min(p => p.y) - y0:F1},{v.Max(p => p.y) - y0:F1}] volBefore={vol0:F0} volAfter={bb.Volume:F0} len={bb.SysLength:F1}");
                }
                catch (Exception ex) { Log("bent." + name, "ERR " + ex.Message); }
            }
            access.Commit();
        }
        return o;
    }
    public static object ProfilesList()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var cands = new[] { "Equal Angle", "Unequal Angle", "Angle", "L", "Channel", "UPN", "Parallel Flange Channel", "UB", "Universal Beam", "Universal Beam BS EN10210-2 1990", "Angle BS EN 10056-1 1999", "Equal Angle BS EN10056-1 1999", "L ISO 657-1 1989", "Channel BS EN 10279", "Parallel Flange Channel BS EN 10279 2000", "Channel DIN 1026" };
        foreach (var c in cands)
        {
            try { var r = Autodesk.AdvanceSteel.Profiles.ProfilesManager.GetFirstProfileName(c, ""); Log("first[" + c + "]", r == null ? "null" : Convert.ToString(r) + " | type=" + r.GetType().Name + (r.GetType().GetProperty("Name") != null ? " name=" + r.GetType().GetProperty("Name").GetValue(r) : "")); }
            catch (Exception ex) { Log("first[" + c + "]", "ERR " + ex.GetType().Name + ":" + ex.Message); }
        }
        return o;
    }

    public static object MirrorProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var refT = typeof(Beam).GetProperty("RefAxis").PropertyType;
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        string Box(Beam b, double y0) { var v = b.GetModeler(ctx).Vertices.ToArray(); return $"dy[{v.Min(p => p.y) - y0:F1},{v.Max(p => p.y) - y0:F1}] z[{v.Min(p => p.z):F1},{v.Max(p => p.z):F1}] vol={b.Volume:F0}"; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var name in new[] { "kUpperLeft", "kSysSys" })
            {
                double y0 = row++ * 2000.0;
                try
                {
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    b.RefAxis = (dynamic)Enum.Parse(refT, name); b.WriteToDb();
                    Log(name + ".notMirrored", $"mirrored={b.IsCrossSectionMirrored} {Box(b, y0)}");
                    b.SetCrossSectionMirrored(true, null); b.WriteToDb();
                    Log(name + ".afterMirror(true)", $"mirrored={b.IsCrossSectionMirrored} refAxis={b.RefAxis} {Box(b, y0)}");
                    b.SetCrossSectionMirrored(false, null); b.WriteToDb();
                    Log(name + ".afterMirror(false)", $"mirrored={b.IsCrossSectionMirrored} {Box(b, y0)}");
                }
                catch (Exception ex) { Log(name, "ERR " + ex.GetType().Name + ":" + ex.Message); }
            }
            access.Commit();
        }
        return o;
    }

    public static object StringProps()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var b = new StraightBeam(SEC, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1)); var oid0 = b.WriteToDb();
            var t = typeof(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement);
            foreach (var n in new[] { "Material", "MaterialDescription", "Note", "Coating", "CoatingDescription", "Denotation", "Assembly", "ItemNumber" })
            {
                try
                {
                    var pr = t.GetProperty(n);
                    Log(n + ".default", $"'{pr.GetValue(b)}' canWrite={pr.CanWrite}");
                }
                catch (Exception ex) { Log(n + ".default", "ERR " + ex.GetType().Name + ":" + ex.Message); }
            }
            foreach (var (n, v) in new[] { ("Note", "probe note"), ("Material", "S355JR"), ("Coating", "probe coat"), ("Denotation", "probe denot"), ("Assembly", "probe asm"), ("ItemNumber", "A-1"), ("Material", "NOT_A_MATERIAL_XYZ") })
            {
                try
                {
                    var pr = t.GetProperty(n);
                    string before = Convert.ToString(pr.GetValue(b));
                    pr.SetValue(b, v); b.WriteToDb();
                    Log("set." + n + "=" + v, $"before='{before}' after='{pr.GetValue(b)}'");
                }
                catch (Exception ex) { Log("set." + n + "=" + v, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // reopen from DB and read again
            try
            {
                var re = DatabaseManager.Open(oid0, FilerObject.eOpenMode.kNormal) as Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement;
                Log("reopened", $"Note='{re.Note}' Material='{re.Material}' Coating='{re.Coating}' Denotation='{re.Denotation}' Assembly='{re.Assembly}' ItemNumber='{re.ItemNumber}'");
            }
            catch (Exception ex) { Log("reopened", "ERR " + ex.Message); }
            access.Commit();
        }
        return o;
    }

    public static object ListObjects()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        using var access = new DocumentAccess(null, true);
        Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids;
        DatabaseManager.GetModelObjectIds(out ids);
        Log("count", ids.Length.ToString());
        foreach (var id in ids)
        {
            try
            {
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                var raw = fo?.getXData(Protocol.XDataName);
                string extra = "";
                if (fo is Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement ae) extra += $" holes={ae.NumberOfHoles}";
                if (fo is Beam bm) extra += $" prof={bm.ProfName}";
                Log(id.Handle, $"type={fo?.GetType().FullName ?? "null"} tagged={(raw != null && raw.Length > 0)}{extra}");
            }
            catch (Exception ex) { Log(id.Handle, "ERR " + ex.GetType().Name + ":" + ex.Message); }
        }
        return o;
    }

    /// <summary>Plate holes the Dynamo way: ConnectionHolePlate + Arranger + SetHoleType + Hole, then plate.AddFeature (no WriteToDb on the feature).</summary>
    public static object PlateHole4()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var holeTypeT = typeof(Autodesk.AdvanceSteel.Contours.Hole).GetNestedType("eHoleType");
        Log("eHoleType", string.Join(",", Enum.GetNames(holeTypeT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(holeTypeT, n)))));
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, nx, ny, dx, dy, dia) in new[] { ("1x1_d30", 1, 1, 0.0, 0.0, 30.0), ("2x2_d22", 2, 2, 100.0, 80.0, 22.0) })
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var verts = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
                    var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 10);
                    var pid = plate.WriteToDb();
                    Log(label + ".0.plate", $"handle={plate.Handle} vol={plate.Volume:F1} holes={plate.NumberOfHoles} feats={plate.NumFeatures()} verts={plate.GetModeler(ctx).Vertices.Count()}");
                    var cs = new Matrix3d();
                    cs.SetCoordSystem(new Point3d(200, y0 + 150, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    T("new ConnectionHolePlate");
                    var h = new ConnectionHolePlate(plate, cs);
                    T("Arranger");
                    h.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(new Matrix2d(), dx, dy, nx, ny);
                    T("SetHoleType(1)");
                    h.SetHoleType((dynamic)Enum.ToObject(holeTypeT, 1));
                    T("Hole");
                    h.Hole = new Autodesk.AdvanceSteel.Contours.Hole(dia);
                    T("AddFeature");
                    plate.AddFeature(h);
                    T("after AddFeature");
                    Log(label + ".1.afterAdd", $"featHandle={h.Handle} vol={plate.Volume:F1} holes={plate.NumberOfHoles} feats={plate.NumFeatures()} verts={plate.GetModeler(ctx).Vertices.Count()}");
                    T("plate.WriteToDb");
                    plate.WriteToDb();
                    var re = DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal) as Plate;
                    double expect = 400.0 * 300 * 10 - nx * ny * Math.PI * dia * dia / 4 * 10;
                    Log(label + ".2.reopened", $"vol={re.Volume:F1} expected={expect:F1} holes={re.NumberOfHoles} feats={re.NumFeatures()} verts={re.GetModeler(ctx).Vertices.Count()} holeDia={h.Hole?.GetType().Name} arranger={h.Arranger?.GetType().Name} nx={h.Arranger?.Nx} ny={h.Arranger?.Ny}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Same as PlateHole4 (1 hole d30), then read the body in every eBodyContext (vertex count, bbox) and the hole feature points.</summary>
    public static object PlateHole5()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var holeTypeT = typeof(Autodesk.AdvanceSteel.Contours.Hole).GetNestedType("eHoleType");
        var ctxT = typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext);
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var verts = new[] { new Point3d(0, 0, 0), new Point3d(400, 0, 0), new Point3d(400, 300, 0), new Point3d(0, 300, 0) };
            var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 10);
            var pid = plate.WriteToDb();
            string Bodies(Plate pl)
            {
                var parts = new List<string>();
                foreach (var n in Enum.GetNames(ctxT))
                {
                    try
                    {
                        var c = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(ctxT, n);
                        var m = pl.GetModeler(c);
                        var v = m?.Vertices?.ToArray();
                        if (v == null) { parts.Add(n + ":null"); continue; }
                        // vertices strictly inside the plate footprint (a hole adds such vertices)
                        int inner = v.Count(q => q.x > 1 && q.x < 399 && q.y > 1 && q.y < 299);
                        string vol = "";
                        try { vol = " vol=" + Convert.ToDouble(m.GetType().GetProperty("Volume")?.GetValue(m) ?? double.NaN).ToString("F1"); } catch { }
                        parts.Add($"{n}:v={v.Length} inner={inner}{vol}");
                    }
                    catch (Exception ex) { parts.Add(n + ":ERR " + (ex.InnerException ?? ex).GetType().Name); }
                }
                return string.Join(" | ", parts);
            }
            Log("0.before", Bodies(plate));
            var cs = new Matrix3d();
            cs.SetCoordSystem(new Point3d(200, 150, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
            var h = new ConnectionHolePlate(plate, cs);
            h.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(new Matrix2d(), 0, 0, 1, 1);
            h.SetHoleType((dynamic)Enum.ToObject(holeTypeT, 1));
            h.Hole = new Autodesk.AdvanceSteel.Contours.Hole(30);
            plate.AddFeature(h);
            plate.WriteToDb();
            var re = DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal) as Plate;
            Log("1.after", Bodies(re));
            try { var c = h.GetCenterPoint(); Log("1.holeCenter", $"{c.x:F1},{c.y:F1},{c.z:F1}"); } catch (Exception ex) { Log("1.holeCenter", "ERR " + ex.Message); }
            try { h.GetElementOrigins(out Point3d[] pts); Log("1.holeOrigins", string.Join(" ; ", pts.Select(q => $"{q.x:F1},{q.y:F1},{q.z:F1}"))); } catch (Exception ex) { Log("1.holeOrigins", "ERR " + ex.Message); }
            Log("1.modelerType", re.GetModeler((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(ctxT).GetValue(0))?.GetType().FullName ?? "null");
            access.Commit();
        }
        return o;
    }

    /// <summary>Hole geometry detail: plate z range, inner (hole) vertex z / radius, feature Depth/Angle/CS, for d30 and d22 in kDetailed.</summary>
    public static object PlateHole6()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var holeTypeT = typeof(Autodesk.AdvanceSteel.Contours.Hole).GetNestedType("eHoleType");
        var ctxT = typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext);
        var det = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(ctxT, "kDetailed");
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, dia, thick) in new[] { ("d30_t10", 30.0, 10.0), ("d22_t10", 22.0, 10.0), ("d30_t20", 30.0, 20.0) })
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var verts = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
                    var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, thick);
                    var pid = plate.WriteToDb();
                    var v0 = plate.GetModeler(det).Vertices.ToArray();
                    Log(label + ".plateZ", $"[{v0.Min(q => q.z):F2},{v0.Max(q => q.z):F2}] plate.Volume={plate.Volume:F1}");
                    var cs = new Matrix3d();
                    cs.SetCoordSystem(new Point3d(200, y0 + 150, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    var h = new ConnectionHolePlate(plate, cs);
                    h.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(new Matrix2d(), 0, 0, 1, 1);
                    h.SetHoleType((dynamic)Enum.ToObject(holeTypeT, 1));
                    h.Hole = new Autodesk.AdvanceSteel.Contours.Hole(dia);
                    plate.AddFeature(h);
                    plate.WriteToDb();
                    var re = DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal) as Plate;
                    var m = re.GetModeler(det);
                    var v = m.Vertices.ToArray();
                    var inner = v.Where(q => q.x > 1 && q.x < 399 && q.y > y0 + 1 && q.y < y0 + 299).ToArray();
                    var rad = inner.Select(q => Math.Sqrt((q.x - 200) * (q.x - 200) + (q.y - y0 - 150) * (q.y - y0 - 150))).ToArray();
                    var zs = inner.Select(q => Math.Round(q.z, 2)).Distinct().OrderBy(z => z).ToArray();
                    Log(label + ".hole", $"inner={inner.Length} z={string.Join("/", zs)} r[{rad.DefaultIfEmpty().Min():F2},{rad.DefaultIfEmpty().Max():F2}] bodyVol={Convert.ToDouble(m.GetType().GetProperty("Volume")?.GetValue(m)):F1} plate.Volume={re.Volume:F1} full={400 * 300 * thick:F0} cylinder={Math.PI * dia * dia / 4 * thick:F1}");
                    string depth = "", angle = "";
                    try { depth = h.Depth.ToString("F2"); } catch (Exception ex) { depth = "ERR " + ex.GetType().Name; }
                    try { angle = h.Angle.ToString("F4"); } catch (Exception ex) { angle = "ERR " + ex.GetType().Name; }
                    Log(label + ".feature", $"Depth={depth} Angle={angle} center={h.GetCenterPoint().x:F1},{h.GetCenterPoint().y - y0:F1},{h.GetCenterPoint().z:F2}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>Hole CS variants: origin z (0 / t / t/2) and CS z direction (+Z / -Z). d30 in t10 plate. Measures the kDetailed body.</summary>
    public static object PlateHole7()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var holeTypeT = typeof(Autodesk.AdvanceSteel.Contours.Hole).GetNestedType("eHoleType");
        var ctxT = typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext);
        var det = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(ctxT, "kDetailed");
        const double t = 10, dia = 30;
        try { Log("plate.props", string.Join(",", typeof(Plate).GetProperties().Where(pp => pp.Name.Contains("Portion") || pp.Name.Contains("Thick") || pp.Name.Contains("Normal")).Select(pp => pp.Name + ":" + pp.PropertyType.Name))); } catch { }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, oz, nz) in new[] { ("o0_up", 0.0, 1.0), ("o0_down", 0.0, -1.0), ("oT_up", t, 1.0), ("oT_down", t, -1.0), ("oMid_up", t / 2, 1.0) })
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var verts = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
                    var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, t);
                    var pid = plate.WriteToDb();
                    var v0 = plate.GetModeler(det).Vertices.ToArray();
                    string portion = "";
                    try { portion = " portioning=" + typeof(Plate).GetProperty("Portioning")?.GetValue(plate); } catch { }
                    var cs = new Matrix3d();
                    // keep a right-handed frame: flip Y with Z
                    cs.SetCoordSystem(new Point3d(200, y0 + 150, oz), new Vector3d(1, 0, 0), new Vector3d(0, nz, 0), new Vector3d(0, 0, nz));
                    var h = new ConnectionHolePlate(plate, cs);
                    h.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(new Matrix2d(), 0, 0, 1, 1);
                    h.SetHoleType((dynamic)Enum.ToObject(holeTypeT, 1));
                    h.Hole = new Autodesk.AdvanceSteel.Contours.Hole(dia);
                    plate.AddFeature(h);
                    plate.WriteToDb();
                    var re = DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal) as Plate;
                    var m = re.GetModeler(det);
                    var v = m.Vertices.ToArray();
                    var inner = v.Where(q => q.x > 1 && q.x < 399 && q.y > y0 + 1 && q.y < y0 + 299).ToArray();
                    var zs = inner.Select(q => Math.Round(q.z, 2)).Distinct().OrderBy(z => z).ToArray();
                    double bv = Convert.ToDouble(m.GetType().GetProperty("Volume")?.GetValue(m));
                    Log(label, $"plateZ[{v0.Min(q => q.z):F1},{v0.Max(q => q.z):F1}]{portion} holes={re.NumberOfHoles} innerVerts={inner.Length} holeZ={string.Join("/", zs)} removed={400 * 300 * t - bv:F1} (through={Math.PI * dia * dia / 4 * t:F1}) center={h.GetCenterPoint().z:F2} depth={h.Depth:F1}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            access.Commit();
        }
        return o;
    }

    /// <summary>BeamShortening the Dynamo way: new BeamShortening() -> beam.AddFeature -> Set(point, normal) (2-arg) -> beam.WriteToDb.
    /// Straight variants first, oblique last; every step is traced so a crash shows where it stopped.</summary>
    public static object PlaneCutProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.GetValues(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)).GetValue(0);
        string Box(Beam b, double y0)
        {
            var v = b.GetModeler(ctx).Vertices.ToArray();
            // x extent at the top flange (z max) and bottom flange (z min) separately: an oblique cut makes them differ
            double zt = v.Max(q => q.z), zb = v.Min(q => q.z);
            var top = v.Where(q => Math.Abs(q.z - zt) < 1e-3).ToArray(); var bot = v.Where(q => Math.Abs(q.z - zb) < 1e-3).ToArray();
            return $"x[{v.Min(q => q.x):F1},{v.Max(q => q.x):F1}] top.x[{top.Min(q => q.x):F1},{top.Max(q => q.x):F1}] bot.x[{bot.Min(q => q.x):F1},{bot.Max(q => q.x):F1}] dy[{v.Min(q => q.y) - y0:F1},{v.Max(q => q.y) - y0:F1}] vol={b.Volume:F0} sysLen={b.SysLength:F1}";
        }
        var variants = new (string label, double px, double nx, double ny, double nz)[]
        {
            ("A_start200_n+X", 200, 1, 0, 0),
            ("B_start200_n-X", 200, -1, 0, 0),
            ("C_end2800_n-X", 2800, -1, 0, 0),
            ("D_start200_tiltXZ45", 200, 1, 0, 1),
            ("E_start200_tiltXY30", 200, Math.Cos(Math.PI / 6), Math.Sin(Math.PI / 6), 0),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, px, nx, ny, nz) in variants)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    T(label + " beam");
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    Log(label + ".0", Box(b, y0));
                    T(label + " new BeamShortening()");
                    var f = new BeamShortening();
                    T(label + " AddFeature");
                    var add = b.AddFeature(f);
                    T(label + " Set(p, n) after AddFeature=" + add);
                    var n = new Vector3d(nx, ny, nz).Normalize();
                    f.Set(new Point3d(px, y0, 0), n);
                    T(label + " beam.WriteToDb");
                    b.WriteToDb();
                    T(label + " read");
                    string fe = "";
                    try { fe = $" end={f.End} angleZ={f.AngleOnZ:F4} angleY={f.AngleOnY:F4} insLen={f.InsLength:F2}"; } catch (Exception ex) { fe = " featRead ERR " + ex.GetType().Name; }
                    Log(label + ".1", Box(b, y0) + fe);
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit");
            access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>Reproduce the orphan beam: beam (tagged) + tagged BeamShortening; variants: feature tag removed (Bake) or not;
    /// then DelFromDb the beam (what SyncEngine does on update) and check whether the beam still exists and keeps its tag.</summary>
    public static object OrphanProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        byte[] Tag(string c) => System.Text.Encoding.UTF8.GetBytes("{\"c\":\"" + c + "\",\"i\":0,\"h\":\"x\"}");
        string State(Autodesk.AdvanceSteel.CADLink.Database.ObjectId id) { using (doc.LockDocument()) using (var ra = new DocumentAccess(null, true)) return StateIn(id); }
        string StateIn(Autodesk.AdvanceSteel.CADLink.Database.ObjectId id)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo == null) return "Open=null";
            var raw = fo.getXData(Protocol.XDataName);
            string feats = "";
            if (fo is Beam b) feats = " feats=" + b.GetFeatures(false).Count() + " tags=[" + string.Join(",", b.GetFeatures(false).Select(f => { var x = DatabaseManager.Open(f, FilerObject.eOpenMode.kNormal); var r = x?.getXData(Protocol.XDataName); return (x?.GetType().Name ?? "null") + ":" + (r != null && r.Length > 0 ? System.Text.Encoding.UTF8.GetString(r) : "-"); })) + "]";
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
            bool listed = ids.Any(i => i.Handle == id.Handle);
            return $"{fo.GetType().Name} handle={fo.Handle} beamTag={(raw != null && raw.Length > 0 ? System.Text.Encoding.UTF8.GetString(raw) : "-")} inModelIds={listed}{feats}";
        }
        int row = 0;
        foreach (var (label, bake, featsOnBeam) in new[] { ("A_noBake", false, 1), ("B_bakeFeature", true, 1), ("C_bakeOneOfTwo", true, 2) })
        {
            double y0 = row++ * 1000.0;
            Autodesk.AdvanceSteel.CADLink.Database.ObjectId bid = null;
            // tx1: create (like beams.sync + planecuts.sync)
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1));
                bid = b.WriteToDb();
                b.setXData(Protocol.XDataName, Tag("beamcomp")); b.markChanged(false); b.WriteToDb();
                for (int k = 0; k < featsOnBeam; k++)
                {
                    var f = new BeamShortening(); b.AddFeature(f);
                    double x = k == 0 ? 300 : 2700; f.Set(new Point3d(x, y0, 0), new Vector3d(k == 0 ? -1 : 1, 0, 0));
                    f.setXData(Protocol.XDataName, Tag("cutcomp" + k)); f.markChanged(false);
                    b.WriteToDb(); f.WriteToDb();
                }
                access.Commit();
            }
            Log(label + ".1.created", State(bid));
            // tx2: Bake the first feature (same code as CutSync.BakeAll)
            if (bake)
            {
                using (doc.LockDocument())
                using (var access = new DocumentAccess())
                {
                    var b = (Beam)DatabaseManager.Open(bid, FilerObject.eOpenMode.kNormal);
                    var fid = b.GetFeatures(false).First();
                    var f = (Autodesk.AdvanceSteel.ConstructionTypes.FeatureObject)DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal);
                    f.removeXData(Protocol.XDataName); f.markChanged(false); f.WriteToDb();
                    access.Commit();
                }
                Log(label + ".2.afterBake", State(bid));
            }
            // tx3: update the beam = DelFromDb (same as SyncEngine)
            string del;
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                var fo = DatabaseManager.Open(bid, FilerObject.eOpenMode.kNormal);
                try { if (fo == null) del = "Open=null"; else { fo.DelFromDb(); del = "DelFromDb ok"; } } catch (Exception ex) { del = "DelFromDb threw " + ex.GetType().Name + ": " + ex.Message; }
                access.Commit();
            }
            Log(label + ".3.del", del);
            Log(label + ".4.afterDel", State(bid));
        }
        return o;
    }

    /// <summary>Hypothesis: DiscardAllChanges after modifying a tagged beam (AddFeature + WriteToDb) drops the beam's tag
    /// because the tag was written with markChanged(false). Variants: tag written with / without markChanged(false);
    /// rollback after AddFeature / after only WriteToDb / commit (control).</summary>
    public static object RollbackProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        byte[] Tag(string c) => System.Text.Encoding.UTF8.GetBytes("{\"c\":\"" + c + "\",\"i\":0,\"h\":\"x\"}");
        string State(Autodesk.AdvanceSteel.CADLink.Database.ObjectId id)
        {
            using (doc.LockDocument()) using (var ra = new DocumentAccess(null, true))
            {
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                if (fo == null) return "Open=null";
                var raw = fo.getXData(Protocol.XDataName);
                int feats = fo is Beam b ? b.GetFeatures(false).Count() : -1;
                return $"tag={(raw != null && raw.Length > 0 ? "yes" : "NO")} feats={feats} vol={(fo as Beam)?.Volume:F0}";
            }
        }
        int row = 0;
        foreach (var (label, markFalse, action) in new[] {
            ("A_markFalse_addFeature_discard", true, "addDiscard"),
            ("B_markFalse_writeOnly_discard", true, "writeDiscard"),
            ("C_markFalse_addFeature_commit", true, "addCommit"),
            ("D_markTrue_addFeature_discard", false, "addDiscard") })
        {
            double y0 = row++ * 1000.0;
            Autodesk.AdvanceSteel.CADLink.Database.ObjectId bid;
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1));
                bid = b.WriteToDb();
                b.setXData(Protocol.XDataName, Tag("beamcomp"));
                if (markFalse) b.markChanged(false);
                b.WriteToDb();
                access.Commit();
            }
            Log(label + ".1.created", State(bid));
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                var b = (Beam)DatabaseManager.Open(bid, FilerObject.eOpenMode.kNormal);
                if (action != "writeDiscard")
                {
                    var f = new BeamShortening(); b.AddFeature(f); f.Set(new Point3d(300, y0, 0), new Vector3d(-1, 0, 0));
                    f.setXData(Protocol.XDataName, Tag("cutcomp")); f.markChanged(false);
                }
                b.WriteToDb();
                if (action == "addCommit") access.Commit(); else access.DiscardAllChanges();
            }
            Log(label + ".2.after", State(bid));
        }
        return o;
    }

    /// <summary>Does a discarded transaction that deleted a tagged beam bring it back, and with or without the tag?
    /// Variants: tag written with markChanged(false) (what the server does) vs. normal; delete+discard vs. delete+create+discard.</summary>
    public static object UndeleteProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        byte[] Tag() => System.Text.Encoding.UTF8.GetBytes("{\"c\":\"beamcomp\",\"i\":0,\"h\":\"x\"}");
        string State(Autodesk.AdvanceSteel.CADLink.Database.ObjectId id)
        {
            using (doc.LockDocument()) using (var ra = new DocumentAccess(null, true))
            {
                var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
                int beams = ids.Count(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal) is Beam);
                if (fo == null) return $"Open=null modelBeams={beams}";
                var raw = fo.getXData(Protocol.XDataName);
                return $"exists tag={(raw != null && raw.Length > 0 ? "yes" : "NO")} modelBeams={beams}";
            }
        }
        int row = 0;
        foreach (var (label, markFalse, alsoCreate) in new[] {
            ("A_markFalse_delete_discard", true, false),
            ("B_markFalse_delete+create_discard", true, true),
            ("C_markTrue_delete_discard", false, false) })
        {
            double y0 = row++ * 1000.0;
            Autodesk.AdvanceSteel.CADLink.Database.ObjectId bid;
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1));
                bid = b.WriteToDb();
                b.setXData(Protocol.XDataName, Tag());
                if (markFalse) b.markChanged(false);
                b.WriteToDb();
                access.Commit();
            }
            Log(label + ".1.created", State(bid));
            using (doc.LockDocument())
            using (var access = new DocumentAccess())
            {
                DatabaseManager.Open(bid, FilerObject.eOpenMode.kNormal)?.DelFromDb();
                if (alsoCreate) { var nb = new StraightBeam(SEC, new Point3d(0, y0 + 500, 0), new Point3d(3500, y0 + 500, 0), new Vector3d(0, 0, 1)); nb.WriteToDb(); }
                access.DiscardAllChanges();
            }
            Log(label + ".2.afterDiscard", State(bid));
        }
        return o;
    }

    /// <summary>Delete one feature (cut / hole / cope) by its handle, the way a user would in AS (simulates a manual delete).</summary>
    public static object DeleteFeature(string handle)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
            foreach (var id in ids)
            {
                if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is not Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement host) continue;
                foreach (var fid in host.GetFeatures(false))
                {
                    var f = DatabaseManager.Open(fid, FilerObject.eOpenMode.kNormal) as Autodesk.AdvanceSteel.ConstructionTypes.FeatureObject;
                    if (f == null || !string.Equals(f.Handle, handle, StringComparison.OrdinalIgnoreCase)) continue;
                    host.DelFeature(f); host.WriteToDb();
                    access.Commit();
                    return new Dictionary<string, string> { ["deleted"] = handle, ["host"] = host.Handle, ["type"] = f.GetType().Name };
                }
            }
            return new Dictionary<string, string> { ["deleted"] = "none", ["handle"] = handle };
        }
    }

    /// <summary>PlateFeatVertFillet probe on a 400x300x10 plate (vertices (0,0),(400,0),(400,300),(0,300) in creation order).
    /// Chamfer / convex / concave via the ctors, and the Dynamo order (empty ctor, set props, AddFeature). Every step traced.</summary>
    public static object VertexCutProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var ftT = typeof(FilerObject).GetNestedType("eFilletTypes")!;
        Log("eFilletTypes", string.Join(",", Enum.GetNames(ftT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(ftT, n)))));
        var ctxT = typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext);
        var det = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(ctxT, "kDetailed");
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(ctxT, "kNormal");
        string Body(Plate pl, double y0)
        {
            string one(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext c, string tag)
            {
                var m = pl.GetModeler(c); var v = m.Vertices.ToArray();
                double vol = Convert.ToDouble(m.GetType().GetProperty("Volume")!.GetValue(m));
                // corner occupancy: is any body vertex exactly at each of the 4 original corners (top face z=10)?
                string corners = string.Join("", new[] { (0.0, 0.0), (400.0, 0.0), (400.0, 300.0), (0.0, 300.0) }
                    .Select(c2 => v.Any(q => Math.Abs(q.x - c2.Item1) < 1e-3 && Math.Abs(q.y - y0 - c2.Item2) < 1e-3) ? "1" : "0"));
                return $"{tag}: v={v.Length} vol={vol:F1} removed={400 * 300 * 10 - vol:F1} corners(0,1,2,3)={corners}";
            }
            return one(nrm, "kNormal") + " | " + one(det, "kDetailed") + $" | plate.Volume={pl.Volume:F1}";
        }
        var cases = new (string label, Func<Plate, PlateFeatVertFillet> make)[]
        {
            ("A_chamfer_v0_50x30", pl => new PlateFeatVertFillet(0, 0, 50.0, 30.0)),
            ("B_convex_v1_r40", pl => new PlateFeatVertFillet(0, 1, 40.0, (dynamic)Enum.ToObject(ftT, 0))),
            ("C_concave_v2_r40", pl => new PlateFeatVertFillet(0, 2, 40.0, (dynamic)Enum.ToObject(ftT, 1))),
            ("D_radiusOnly_v3_r40", pl => new PlateFeatVertFillet(0, 3, 40.0)),
            ("E_dynamoOrder_chamfer_v0_50x30", pl => { var f = new PlateFeatVertFillet(); f.FilletType = (dynamic)Enum.ToObject(ftT, 2); f.ContourIndex = 0; f.VertexIndex = 0; f.Length1 = 50; f.Length2 = 30; return f; }),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, make) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var verts = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
                    var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 10);
                    var pid = plate.WriteToDb();
                    Log(label + ".0", Body(plate, y0));
                    T(label + " make");
                    var f = make(plate);
                    T(label + " AddFeature");
                    var add = plate.AddFeature(f);
                    T(label + " plate.WriteToDb (AddFeature=" + add + ")");
                    plate.WriteToDb();
                    var re = (Plate)DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal);
                    string fr;
                    try { fr = $"type={f.FilletType} contour={f.ContourIndex} vertex={f.VertexIndex} r={f.Radius:F2} l1={f.Length1:F2} l2={f.Length2:F2}"; } catch (Exception ex) { fr = "featRead ERR " + ex.GetType().Name; }
                    Log(label + ".1", Body(re, y0) + " | feats=" + re.NumFeatures() + " | " + fr);
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>PlatePolycut probe. Plate 400x300x10; A-E on a plate whose definition plane origin is its corner,
    /// F-G on a plate whose plane origin (0,y0) is NOT a vertex (vertices start at (100,y0+50)) to learn the local CS.
    /// Reports removed volume and the bounding box of NEW body vertices (where the cut landed).</summary>
    public static object PolycutProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var ctT = typeof(FilerObject).GetNestedType("eContourTypes");
        if (ctT != null) Log("eContourTypes", string.Join(",", Enum.GetNames(ctT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(ctT, n)))));
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        Point3d[] Verts(Plate pl) => pl.GetModeler(nrm).Vertices.ToArray();
        string Diff(Point3d[] a, Point3d[] b)
        {
            var nw = b.Where(q => !a.Any(r => Math.Abs(q.x - r.x) < 1e-3 && Math.Abs(q.y - r.y) < 1e-3 && Math.Abs(q.z - r.z) < 1e-3)).ToArray();
            if (nw.Length == 0) return "new=0";
            return $"new={nw.Length} x=[{nw.Min(q => q.x):F2},{nw.Max(q => q.x):F2}] y=[{nw.Min(q => q.y):F2},{nw.Max(q => q.y):F2}] z=[{nw.Min(q => q.z):F2},{nw.Max(q => q.z):F2}]";
        }
        Matrix2d M(double x, double y) { var m = new Matrix2d(); m.SetCoordSystem(new Point2d(x, y), new Vector2d(1, 0), new Vector2d(0, 1)); return m; }
        Polyline3d PL(params (double x, double y)[] pts)
        {
            var p3 = pts.Select(q => new Point3d(q.x, q.y, 0)).ToArray();
            return new Polyline3d(p3, new double[p3.Length], true, new Vector3d(0, 0, 1), false, 1e-6, false, false);
        }
        var cases = new (string label, bool shifted, Func<Plate, double, PlateFeat> make)[]
        {
            ("A_contourRect_100x60_at200_150", false, (pl, y0) => new PlateFeatContour(M(200, 150), 100, 60)),
            ("B_contourCircle_r30_at100_100", false, (pl, y0) => new PlateFeatContour(M(100, 100), 30)),
            ("C_contourRect_offsetTL_at200_150", false, (pl, y0) => { var f = new PlateFeatContour(M(200, 150), 100, 60); f.Offset = new Vector2d(-1, 1); return f; }),
            ("D_notchPoly_triangle_inside", false, (pl, y0) => new PlateContourNotch(pl, 0, PL((150, y0 + 100), (250, y0 + 100), (200, y0 + 200)), new Vector3d(0, 0, 1), new Vector3d(1, 0, 0))),
            ("E_notchPoly_rect_crossing_edge", false, (pl, y0) => new PlateContourNotch(pl, 0, PL((350, y0 + 100), (450, y0 + 100), (450, y0 + 200), (350, y0 + 200)), new Vector3d(0, 0, 1), new Vector3d(1, 0, 0))),
            ("F_shifted_contourRect_100x60_at200_150", true, (pl, y0) => new PlateFeatContour(M(200, 150), 100, 60)),
            ("G_shifted_notchPoly_triangle", true, (pl, y0) => new PlateContourNotch(pl, 0, PL((250, y0 + 150), (350, y0 + 150), (300, y0 + 250)), new Vector3d(0, 0, 1), new Vector3d(1, 0, 0))),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, shifted, make) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    double ox = shifted ? 100 : 0, oy = shifted ? 50 : 0;
                    var verts = new[] { new Point3d(ox, y0 + oy, 0), new Point3d(ox + 400, y0 + oy, 0), new Point3d(ox + 400, y0 + oy + 300, 0), new Point3d(ox, y0 + oy + 300, 0) };
                    var plate = new Plate(new Plane(new Point3d(0, y0, 0), new Vector3d(0, 0, 1)), verts, 10);
                    var pid = plate.WriteToDb();
                    var cs = plate.GetDefinitionPlaneCS();
                    var org = new Point3d(0, 0, 0).TransformBy(cs);
                    var v0 = Verts(plate); double vol0 = plate.Volume;
                    Log(label + ".0", $"vol={vol0:F1} defPlaneOrigin=({org.x:F1},{org.y:F1},{org.z:F1}) bodyZ=[{v0.Min(q => q.z):F2},{v0.Max(q => q.z):F2}]");
                    T(label + " make");
                    var f = make(plate, y0);
                    T(label + " AddFeature");
                    plate.AddFeature(f);
                    T(label + " WriteToDb");
                    plate.WriteToDb();
                    var re = (Plate)DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal);
                    var v1 = Verts(re);
                    string fr = "";
                    try
                    {
                        if (f is PlateFeatContour c) fr = $"contour type={c.ContourType} L={c.Length:F1} W={c.Width:F1} R={c.Radius:F1} offset=({c.Offset.x},{c.Offset.y}) boring={c.BoringOut}";
                        if (f is PlateContourNotch n) fr = $"notch type={n.ContourType} straight={n.IsStraightCut} boring={n.BoringOut} vertex={n.VertexIndex}";
                    }
                    catch (Exception ex) { fr = "featRead ERR " + ex.GetType().Name; }
                    Log(label + ".1", $"vol={re.Volume:F1} removed={vol0 - re.Volume:F1} feats={re.NumFeatures()} {Diff(v0, v1)} | {fr}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>Hole types 2-7 (Dynamo PlateHoles order: SetHoleType -> Hole = ... -> AddFeature) on 400x300x20 plates,
    /// 2x1 rect arranger dx 150, CS on the top face (z=20, z axis up; PHASE-2.3: holes cut from the CS origin towards -Z).
    /// For every case: removed volume and the (radius from nearest hole axis, z) profile of the new body vertices.</summary>
    public static object HoleTypesProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var htT = typeof(Autodesk.AdvanceSteel.Contours.Hole).GetNestedType("eHoleType")!;
        var dirT = typeof(Autodesk.AdvanceSteel.Contours.SlottedHole).GetNestedType("eDirection")!;
        Log("eDirection", string.Join(",", Enum.GetNames(dirT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(dirT, n)))));
        dynamic HT(int v) => Enum.ToObject(htT, v);
        var det = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kDetailed");
        Autodesk.AdvanceSteel.Contours.Hole Ext(int type, double d, double head, double sunk, double alpha, bool tapRight = false)
        {
            var e = new Autodesk.AdvanceSteel.Contours.ExtendedHole(HT(type));
            e.Diameter = d; e.HeadDiameter = head; e.SunkDepth = sunk; e.Alpha_e = alpha; e.IsTappingRight = tapRight; return e;
        }
        var cases = new (string label, int type, Func<Autodesk.AdvanceSteel.Contours.Hole> make, bool setDepth)[]
        {
            ("A1_slot_d18_L40_dir0", 2, () => new Autodesk.AdvanceSteel.Contours.SlottedHole(18, 40, (dynamic)Enum.ToObject(dirT, 0)), true),
            ("A2_slot_d18_L40_dir1", 2, () => new Autodesk.AdvanceSteel.Contours.SlottedHole(18, 40, (dynamic)Enum.ToObject(dirT, 1)), true),
            ("A3_slot_d18_L40_dir2", 2, () => new Autodesk.AdvanceSteel.Contours.SlottedHole(18, 40, (dynamic)Enum.ToObject(dirT, 2)), true),
            ("B1_csunk_d18_sunk6_alpha90deg", 3, () => Ext(3, 18, 0, 6, 90), true),
            ("B2_csunk_d18_sunk6_alphaPi2", 3, () => Ext(3, 18, 0, 6, Math.PI / 2), true),
            ("C1_blind_d18_depth8", 4, () => Ext(4, 18, 0, 8, 0), false),
            ("C2_blind_d18_depth8_Depth21", 4, () => Ext(4, 18, 0, 8, 0), true),
            ("D1_thread_d18_head16_sunk12", 5, () => Ext(5, 18, 16, 12, 0), true),
            ("E1_sunkbolt_dynamoDefaults_d12_head15_sunk6_a45", 6, () => Ext(6, 12, 15, 6, 45), true),
            ("E2_sunkbolt_d18_head30_sunk6_aPi4", 6, () => Ext(6, 18, 30, 6, Math.PI / 4), true),
            ("F1_punch_default", 7, () => new Autodesk.AdvanceSteel.Contours.ExtendedHole(HT(7)), true),
            ("F2_punch_d10", 7, () => Ext(7, 10, 0, 0, 0), true),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, type, make, setDepth) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var verts = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
                    var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 20);
                    var pid = plate.WriteToDb();
                    var m0 = plate.GetModeler(det); var v0 = m0.Vertices.ToArray();
                    double vol0 = Convert.ToDouble(m0.GetType().GetProperty("Volume")!.GetValue(m0));
                    double zTop = v0.Max(q => q.z), zBot = v0.Min(q => q.z);
                    var cs = new Matrix3d();
                    cs.SetCoordSystem(new Point3d(125, y0 + 150, zTop), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    T(label + " ctor");
                    var f = new ConnectionHolePlate(plate, cs);
                    f.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(new Matrix2d(), 150, 0, 2, 1);
                    T(label + " SetHoleType");
                    f.SetHoleType(HT(type));
                    T(label + " Hole=");
                    f.Hole = make();
                    double depth0 = f.Depth;
                    if (setDepth && f.Depth < 21) f.Depth = 21;
                    T(label + " AddFeature");
                    plate.AddFeature(f);
                    T(label + " WriteToDb");
                    plate.WriteToDb();
                    var re = (Plate)DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal);
                    var m1 = re.GetModeler(det); var v1 = m1.Vertices.ToArray();
                    double vol1 = Convert.ToDouble(m1.GetType().GetProperty("Volume")!.GetValue(m1));
                    f.GetElementOrigins(out Point3d[] axes);
                    var nw = v1.Where(q => !v0.Any(r => Math.Abs(q.x - r.x) < 1e-3 && Math.Abs(q.y - r.y) < 1e-3 && Math.Abs(q.z - r.z) < 1e-3)).ToArray();
                    // profile: for each new vertex, distance (in plane) to the nearest axis, and z
                    var prof = nw.Select(q => (r: axes.Min(a => Math.Sqrt((q.x - a.x) * (q.x - a.x) + (q.y - a.y) * (q.y - a.y))), z: q.z))
                                 .Select(t => $"{Math.Round(t.r, 1)}@{Math.Round(t.z, 2)}").Distinct().OrderBy(x => x).Take(24);
                    double ext(Func<Point3d, double> sel) => nw.Length == 0 ? double.NaN : nw.Max(sel) - nw.Min(sel);
                    string read;
                    try
                    {
                        var h = f.Hole;
                        read = $"readType={h.Type} D={h.Diameter:F2}";
                        if (h is Autodesk.AdvanceSteel.Contours.SlottedHole sh) read += $" slotLen={sh.SlotLength:F2} dir={sh.SlotDirection}";
                        if (h is Autodesk.AdvanceSteel.Contours.ExtendedHole eh) read += $" head={eh.HeadDiameter:F2} sunk={eh.SunkDepth:F2} alpha={eh.Alpha_e:F4} tapR={eh.IsTappingRight}";
                    }
                    catch (Exception ex) { read = "read ERR " + ex.GetType().Name; }
                    Log(label, $"plateHoles={re.NumberOfHoles} removed={vol0 - vol1:F1} depth0={depth0:F1} depth={f.Depth:F1} zTop={zTop:F1} zBot={zBot:F1} new={nw.Length} " +
                               $"spanX={ext(q => q.x):F1} spanY={ext(q => q.y):F1} spanZ={ext(q => q.z):F2} | {read} | prof {string.Join(" ", prof)}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>Follow-up of debug.holetypes: kCounterSunk parameter search, invalid combinations, kArcAlong slots on a circle
    /// arranger, and a CS on the bottom face pointing down. Same plates (400x300x20) and read-out as HoleTypesProbe.</summary>
    public static object HoleTypes2Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var htT = typeof(Autodesk.AdvanceSteel.Contours.Hole).GetNestedType("eHoleType")!;
        var dirT = typeof(Autodesk.AdvanceSteel.Contours.SlottedHole).GetNestedType("eDirection")!;
        dynamic HT(int v) => Enum.ToObject(htT, v);
        var det = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kDetailed");
        Autodesk.AdvanceSteel.Contours.Hole Ext(int type, double d, double head, double sunk, double alpha)
        {
            var e = new Autodesk.AdvanceSteel.Contours.ExtendedHole(HT(type));
            e.Diameter = d; e.HeadDiameter = head; e.SunkDepth = sunk; e.Alpha_e = alpha; return e;
        }
        double P4 = Math.PI / 4, P2 = Math.PI / 2;
        // (label, type, hole, circle arranger?, bottom face?)
        var cases = new (string label, int type, Func<Autodesk.AdvanceSteel.Contours.Hole> make, bool circle, bool bottom)[]
        {
            ("K1_csunk_d18_head30_sunk6_aPi4", 3, () => Ext(3, 18, 30, 6, P4), false, false),
            ("K2_csunk_d18_head30_sunk6_aPi2", 3, () => Ext(3, 18, 30, 6, P2), false, false),
            ("K3_csunk_d18_head30_sunk0_aPi4", 3, () => Ext(3, 18, 30, 0, P4), false, false),
            ("K4_csunk_d30_head18_sunk6_aPi4", 3, () => Ext(3, 30, 18, 6, P4), false, false),
            ("K5_csunk_d18_head0_sunk6_aPi4", 3, () => Ext(3, 18, 0, 6, P4), false, false),
            ("K6_csunk_d18_head0_sunk0_a0", 3, () => Ext(3, 18, 0, 0, 0), false, false),
            ("I1_blind_depth25_gt_t20", 4, () => Ext(4, 18, 0, 25, 0), false, false),
            ("I2_blind_depth0", 4, () => Ext(4, 18, 0, 0, 0), false, false),
            ("I3_sunkbolt_head10_lt_d18", 6, () => Ext(6, 18, 10, 6, P4), false, false),
            ("I4_sunkbolt_sunk25_gt_t", 6, () => Ext(6, 18, 30, 25, P4), false, false),
            ("I5_slot_len10_lt_d18", 2, () => new Autodesk.AdvanceSteel.Contours.SlottedHole(18, 10, (dynamic)Enum.ToObject(dirT, 1)), false, false),
            ("I6_thread_head20_gt_d18", 5, () => Ext(5, 18, 20, 12, 0), false, false),
            ("R1_circle_slot_arcAlong", 2, () => new Autodesk.AdvanceSteel.Contours.SlottedHole(18, 40, (dynamic)Enum.ToObject(dirT, 0)), true, false),
            ("R2_circle_slot_xAxis", 2, () => new Autodesk.AdvanceSteel.Contours.SlottedHole(18, 40, (dynamic)Enum.ToObject(dirT, 1)), true, false),
            ("B1_bottom_blind8", 4, () => Ext(4, 18, 0, 8, 0), false, true),
            ("B2_bottom_sunkbolt", 6, () => Ext(6, 18, 30, 6, P4), false, true),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, type, make, circle, bottom) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var verts = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
                    var plate = new Plate(new Plane(verts[0], new Vector3d(0, 0, 1)), verts, 20);
                    var pid = plate.WriteToDb();
                    var m0 = plate.GetModeler(det); var v0 = m0.Vertices.ToArray();
                    double vol0 = Convert.ToDouble(m0.GetType().GetProperty("Volume")!.GetValue(m0));
                    double zTop = v0.Max(q => q.z), zBot = v0.Min(q => q.z);
                    var cs = new Matrix3d();
                    if (bottom) cs.SetCoordSystem(new Point3d(125, y0 + 150, zBot), new Vector3d(1, 0, 0), new Vector3d(0, -1, 0), new Vector3d(0, 0, -1));
                    else cs.SetCoordSystem(circle ? new Point3d(200, y0 + 150, zTop) : new Point3d(125, y0 + 150, zTop), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    var f = new ConnectionHolePlate(plate, cs);
                    f.Arranger = circle ? new Autodesk.AdvanceSteel.Arrangement.CircleArranger(new Matrix2d(), 80, 4)
                                        : new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(new Matrix2d(), 150, 0, 2, 1);
                    f.SetHoleType(HT(type));
                    T(label + " Hole=");
                    f.Hole = make();
                    if (f.Depth < 21) f.Depth = 21;
                    T(label + " AddFeature");
                    plate.AddFeature(f);
                    plate.WriteToDb();
                    var re = (Plate)DatabaseManager.Open(pid, FilerObject.eOpenMode.kNormal);
                    var m1 = re.GetModeler(det); var v1 = m1.Vertices.ToArray();
                    double vol1 = Convert.ToDouble(m1.GetType().GetProperty("Volume")!.GetValue(m1));
                    f.GetElementOrigins(out Point3d[] axes);
                    var nw = v1.Where(q => !v0.Any(r => Math.Abs(q.x - r.x) < 1e-3 && Math.Abs(q.y - r.y) < 1e-3 && Math.Abs(q.z - r.z) < 1e-3)).ToArray();
                    var prof = nw.Select(q => (r: axes.Min(a => Math.Sqrt((q.x - a.x) * (q.x - a.x) + (q.y - a.y) * (q.y - a.y))), z: q.z))
                                 .Select(t => $"{Math.Round(t.r, 1)}@{Math.Round(t.z, 2)}").Distinct().OrderBy(x => x).Take(24);
                    double ext(Func<Point3d, double> sel) => nw.Length == 0 ? double.NaN : nw.Max(sel) - nw.Min(sel);
                    string read;
                    try
                    {
                        var h = f.Hole; read = $"readType={h.Type} D={h.Diameter:F2}";
                        if (h is Autodesk.AdvanceSteel.Contours.SlottedHole sh) read += $" slotLen={sh.SlotLength:F2} dir={sh.SlotDirection}";
                        if (h is Autodesk.AdvanceSteel.Contours.ExtendedHole eh) read += $" head={eh.HeadDiameter:F2} sunk={eh.SunkDepth:F2} alpha={eh.Alpha_e:F4}";
                    }
                    catch (Exception ex) { read = "read ERR " + ex.GetType().Name; }
                    Log(label, $"holes={re.NumberOfHoles} n={axes.Length} removed={vol0 - vol1:F1} new={nw.Length} spanX={ext(q => q.x):F1} spanY={ext(q => q.y):F1} z=[{(nw.Length == 0 ? double.NaN : nw.Min(q => q.z)):F2},{(nw.Length == 0 ? double.NaN : nw.Max(q => q.z)):F2}] | {read} | prof {string.Join(" ", prof)}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>BeamPolycut probe (Dynamo BeamPolycut.cs -> BeamMultiContourNotch, end = (eEnd)1).
    /// Straight UB254x146x31 beams 0..3000 along X; each case reports removed volume and the bbox of new body vertices.</summary>
    public static object BeamPolycutProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var endT = typeof(Beam).GetNestedType("eEnd")!;
        Log("eEnd", string.Join(",", Enum.GetNames(endT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(endT, n)))));
        dynamic End(int v) => Enum.ToObject(endT, v);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string Box(Point3d[] v) => v.Length == 0 ? "none" : $"x[{v.Min(q => q.x):F1},{v.Max(q => q.x):F1}] y[{v.Min(q => q.y):F1},{v.Max(q => q.y):F1}] z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}]";
        Polyline3d PL(Vector3d n, params Point3d[] p) => new Polyline3d(p, new double[p.Length], true, n, false, 1e-6, false, false);
        var X = new Vector3d(1, 0, 0); var Y = new Vector3d(0, 1, 0); var Z = new Vector3d(0, 0, 1);
        // (label, make(beam, y0, zc, zTop))
        var cases = new (string label, Func<Beam, double, double, double, Autodesk.AdvanceSteel.ConstructionTypes.FeatureObject> make)[]
        {
            ("A_rect200x100_web_end1", (b, y0, zc, zt) => new BeamMultiContourNotch(b, End(1), new Point3d(1000, y0, zc), Y, X, 200.0, 100.0)),
            ("B_rect200x100_web_end0", (b, y0, zc, zt) => new BeamMultiContourNotch(b, End(0), new Point3d(1000, y0, zc), Y, X, 200.0, 100.0)),
            ("C_rect200x100_web_end2", (b, y0, zc, zt) => new BeamMultiContourNotch(b, End(2), new Point3d(1000, y0, zc), Y, X, 200.0, 100.0)),
            ("D_circle_r50_web", (b, y0, zc, zt) => new BeamMultiContourNotch(b, End(1), new Point3d(1500, y0, zc), Y, X, 50.0)),
            ("E_poly_triangle_web", (b, y0, zc, zt) => new BeamMultiContourNotch(b, End(1), PL(Y, new Point3d(900, y0, zc - 50), new Point3d(1100, y0, zc - 50), new Point3d(1000, y0, zc + 50)), Y, X)),
            ("F_poly_triangle_web_y500", (b, y0, zc, zt) => new BeamMultiContourNotch(b, End(1), PL(Y, new Point3d(900, y0 + 500, zc - 50), new Point3d(1100, y0 + 500, zc - 50), new Point3d(1000, y0 + 500, zc + 50)), Y, X)),
            ("G_rect_topflange_crossing_end", (b, y0, zc, zt) => new BeamMultiContourNotch(b, End(1), PL(Z, new Point3d(2900, y0 - 100, zt), new Point3d(3100, y0 - 100, zt), new Point3d(3100, y0 + 100, zt), new Point3d(2900, y0 + 100, zt)), Z, X)),
            ("H_rect_web_offsetTL", (b, y0, zc, zt) => { var f = new BeamMultiContourNotch(b, End(1), new Point3d(1000, y0, zc), Y, X, 200.0, 100.0); f.Offset = new Vector2d(-1, 1); return f; }),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, make) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), Z);
                    var bid = b.WriteToDb();
                    var v0 = b.GetModeler(nrm).Vertices.ToArray(); double vol0 = b.Volume;
                    double zc = (v0.Min(q => q.z) + v0.Max(q => q.z)) / 2, zt = v0.Max(q => q.z);
                    Log(label + ".0", $"vol={vol0:F1} {Box(v0)}");
                    T(label + " make");
                    var f = make(b, y0, zc, zt);
                    T(label + " AddFeature");
                    b.AddFeature(f);
                    T(label + " WriteToDb");
                    b.WriteToDb();
                    var re = (Beam)DatabaseManager.Open(bid, FilerObject.eOpenMode.kNormal);
                    var v1 = re.GetModeler(nrm).Vertices.ToArray();
                    var nw = v1.Where(q => !v0.Any(r => Math.Abs(q.x - r.x) < 1e-3 && Math.Abs(q.y - r.y) < 1e-3 && Math.Abs(q.z - r.z) < 1e-3)).ToArray();
                    string fr = "";
                    try { if (f is BeamMultiContourNotch n) fr = $"type={n.ContourType} end={n.End} L={n.Length:F1} W={n.Width:F1} R={n.Radius:F1} off=({n.Offset.x},{n.Offset.y}) clip={n.ClipType}"; }
                    catch (Exception ex) { fr = "read ERR " + ex.GetType().Name; }
                    Log(label + ".1", $"vol={re.Volume:F1} removed={vol0 - re.Volume:F1} new={nw.Length} {Box(nw)} | {fr}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>Connection objects probe: WeldPoint, WeldLine, AnchorPattern, Connector (shear studs), Dynamo order.
    /// Plate 400x300x20 at z 0..20 + a straight beam on top. Every step traced; WriteToDb null ObjectId reported.</summary>
    public static object ConnObjProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var locT = typeof(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement).GetNestedType("eAssemblyLocation")!;
        Log("eAssemblyLocation", string.Join(",", Enum.GetNames(locT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(locT, n)))));
        var shop = (Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation)Enum.Parse(locT, "kInShop");
        string Oid(Autodesk.AdvanceSteel.CADLink.Database.ObjectId id) => id == null || id.IsNull() ? "NULL" : "ok";
        string Conn(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement e)
        {
            try
            {
                e.GetConnectedObjects(out IEnumerable<Autodesk.AdvanceSteel.CADLink.Database.ObjectId> ids, shop);
                var hs = ids?.Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)).Select(f => f == null ? "null" : f.GetType().Name + ":" + f.Handle).ToArray() ?? Array.Empty<string>();
                return "[" + string.Join(",", hs) + "]";
            }
            catch (Exception ex) { return "ERR " + ex.GetType().Name; }
        }
        Plate MkPlate(double y0)
        {
            var v = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
            var p = new Plate(new Plane(v[0], new Vector3d(0, 0, 1)), v, 20); p.WriteToDb(); return p;
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // A) weld point between plate and a beam standing on it
            try
            {
                var pl = MkPlate(0);
                var b = new StraightBeam(SEC, new Point3d(200, 150, 20), new Point3d(200, 150, 1020), new Vector3d(1, 0, 0)); b.WriteToDb();
                T("A ctor");
                var w = new Autodesk.AdvanceSteel.Modelling.WeldPoint(new Point3d(200, 150, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                var id = w.WriteToDb();
                T("A Connect");
                w.Connect(new FilerObject[] { pl, b }, shop);
                w.WriteToDb();
                Log("A_weldpoint", $"oid={Oid(id)} handle={w.Handle} loc={w.AssemblyLocation} thick={w.Thickness:F2} len={w.Length:F2} center={w.GetCenterPoint()} weldConn={Conn(w)} plateConn={Conn(pl)} beamConn={Conn(b)}");
            }
            catch (Exception ex) { Log("A_weldpoint", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            // B) weld line along the plate edge under the beam, open and closed
            foreach (var closed in new[] { false, true })
            {
                string L = closed ? "B2_weldline_closed" : "B1_weldline_open";
                try
                {
                    double y0 = closed ? 2000 : 1000;
                    var pl = MkPlate(y0);
                    var b = new StraightBeam(SEC, new Point3d(0, y0 + 150, 20 + 125.7), new Point3d(400, y0 + 150, 20 + 125.7), new Vector3d(0, 0, 1)); b.WriteToDb();
                    var pts = closed
                        ? new[] { new Point3d(50, y0 + 100, 20), new Point3d(350, y0 + 100, 20), new Point3d(350, y0 + 200, 20), new Point3d(50, y0 + 200, 20), new Point3d(50, y0 + 100, 20) }
                        : new[] { new Point3d(50, y0 + 77, 20), new Point3d(350, y0 + 77, 20) };
                    T(L + " ctor");
                    var w = new Autodesk.AdvanceSteel.Modelling.WeldLine(pts, new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                    w.IsClosed = closed;
                    var id = w.WriteToDb();
                    T(L + " Connect");
                    w.Connect(new FilerObject[] { pl, b }, shop);
                    w.WriteToDb();
                    Log(L, $"oid={Oid(id)} handle={w.Handle} closed={w.IsClosed} len={w.Length:F2} thick={w.Thickness:F2} center={w.GetCenterPoint()} weldConn={Conn(w)} plateConn={Conn(pl)}");
                }
                catch (Exception ex) { Log(L, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // C) anchor pattern 2x2 through a base plate (Dynamo: ctor(pt, vx, vy), Nx/Ny via properties, WriteToDb, Connect)
            try
            {
                var pl = MkPlate(3000);
                T("C ctor");
                var a = new Autodesk.AdvanceSteel.Modelling.AnchorPattern(new Point3d(200, 3150, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                a.Nx = 2; a.Ny = 2; a.Dx = 200; a.Dy = 150;
                var id = a.WriteToDb();
                T("C Connect");
                a.Connect(new FilerObject[] { pl }, shop);
                a.WriteToDb(); pl.WriteToDb();
                a.GetMidpoints(out Point3d[] mids);
                Log("C_anchor", $"oid={Oid(id)} handle={a.Handle} n={a.NumberOfScrews} nx={a.Nx} ny={a.Ny} dx={a.Dx} dy={a.Dy} len={a.Length:F1} dia={a.ScrewDiameter:F1} std={a.Standard} grade={a.Grade} part={a.AnchorPartName} plateHoles={pl.NumberOfHoles} mids={string.Join(" ", mids.Select(m => $"({m.x:F0},{m.y:F0},{m.z:F0})"))} anchorConn={Conn(a)}");
            }
            catch (Exception ex) { Log("C_anchor", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            // D) shear studs 3x2 on a beam top flange (Dynamo: Connector(), Arranger, WriteToDb, Connect(obj, cs) -> WeldPoint)
            try
            {
                var b = new StraightBeam(SEC, new Point3d(0, 4000, 0), new Point3d(3000, 4000, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                var top = b.GetModeler((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal")).Vertices.Max(q => q.z);
                T("D ctor");
                var c = new Autodesk.AdvanceSteel.Modelling.Connector();
                c.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(Matrix2d.kIdentity, 200, 60, 3, 2);
                double len0 = c.Length, dia0 = c.Diameter;
                c.Length = 100; c.Diameter = 19;
                var id = c.WriteToDb();
                var cs = new Matrix3d(); cs.SetCoordSystem(new Point3d(1300, 3970, top), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                T("D Connect");
                var w = c.Connect(b, cs);
                if (w != null) { w.AssemblyLocation = shop; w.WriteToDb(); }
                c.WriteToDb();
                Log("D_studs", $"oid={Oid(id)} handle={c.Handle} defaults len={len0:F1} dia={dia0:F1} -> len={c.Length:F1} dia={c.Diameter:F1} headD={c.HeadDiameter:F1} headH={c.HeadHeight:F1} std={c.Standard} grade={c.Grade} n={c.Arranger?.NumberOfElements} normal=({c.Normal.x:F2},{c.Normal.y:F2},{c.Normal.z:F2}) beamTop={top:F1} weld={(w == null ? "null" : w.Handle)} studConn={Conn(c)} beamConn={Conn(b)}");
            }
            catch (Exception ex) { Log("D_studs", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            T("commit"); access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>Weld follow-up: where does WeldPoint.GetCenterPoint land relative to the input point (before / after Connect,
    /// different z and thickness), and which GetConnectedObjects level returns the parts of an on-site weld.</summary>
    public static object Weld2Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var AE = typeof(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement);
        var locT = AE.GetNestedType("eAssemblyLocation")!;
        dynamic Loc(string n) => Enum.Parse(locT, n);
        string Pt(Point3d c) => $"({c.x:F3},{c.y:F3},{c.z:F3})";
        string ConnAt(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement e, string lv)
        {
            try
            {
                e.GetConnectedObjects(out IEnumerable<Autodesk.AdvanceSteel.CADLink.Database.ObjectId> ids, Loc(lv));
                return lv + "=[" + string.Join(",", (ids ?? Enumerable.Empty<Autodesk.AdvanceSteel.CADLink.Database.ObjectId>()).Select(i => DatabaseManager.Open(i, FilerObject.eOpenMode.kNormal)?.Handle)) + "]";
            }
            catch (Exception ex) { return lv + "=ERR " + ex.GetType().Name; }
        }
        Plate MkPlate(double y0, double t)
        {
            var v = new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) };
            var p = new Plate(new Plane(v[0], new Vector3d(0, 0, 1)), v, t); p.WriteToDb(); return p;
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, z, thick, conn, loc) in new[] {
                ("W1_z20_noconnect", 20.0, 0.0, false, "kInShop"),
                ("W2_z0_noconnect", 0.0, 0.0, false, "kInShop"),
                ("W3_z20_connect_shop", 20.0, 0.0, true, "kInShop"),
                ("W4_z20_connect_site", 20.0, 0.0, true, "kOnSite"),
                ("W5_z20_thick10_noconnect", 20.0, 10.0, false, "kInShop"),
                ("W6_z500_noconnect", 500.0, 0.0, false, "kInShop") })
            {
                try
                {
                    double y0 = row++ * 1000.0;
                    var pl = MkPlate(y0, 20);
                    var b = new StraightBeam(SEC, new Point3d(0, y0 + 150, 145.7), new Point3d(400, y0 + 150, 145.7), new Vector3d(0, 0, 1)); b.WriteToDb();
                    var w = new Autodesk.AdvanceSteel.Modelling.WeldPoint(new Point3d(200, y0 + 150, z), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                    if (thick > 0) w.Thickness = thick;
                    var wid = w.WriteToDb();
                    string c0 = Pt(w.GetCenterPoint());
                    if (conn) { w.Connect(new FilerObject[] { pl, b }, (Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation)Loc(loc)); w.WriteToDb(); }
                    var re = (Autodesk.AdvanceSteel.Modelling.WeldPoint)DatabaseManager.Open(wid, FilerObject.eOpenMode.kNormal);
                    var cs = re.GetType().GetMethod("GetCS")?.Invoke(re, null);
                    string csS = "n/a";
                    if (cs is Matrix3d m) { m.GetCoordSystem(out Point3d org, out Vector3d xv, out Vector3d yv, out Vector3d zv); csS = $"org={Pt(org)} z=({zv.x:F2},{zv.y:F2},{zv.z:F2})"; }
                    Log(label, $"input=(200,{y0 + 150},{z}) thick={re.Thickness} center0={c0} center1={Pt(re.GetCenterPoint())} cs={csS} loc={re.AssemblyLocation} " +
                               string.Join(" ", new[] { "kInShop", "kOnSite", "kSiteDrill", "kUnknown" }.Select(lv => ConnAt(re, lv))));
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Shear stud follow-up: which Standard values take, whether a stud has a body, where the studs land
    /// relative to the CS. Beam UB254 0..3000 along X at y0, CS on the top flange at x 1500; 3x2 grid 200 x 60.</summary>
    public static object StudsProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string Box(Point3d[] v) => v.Length == 0 ? "none" : $"x[{v.Min(q => q.x):F1},{v.Max(q => q.x):F1}] y[{v.Min(q => q.y):F1},{v.Max(q => q.y):F1}] z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}]";
        // (label, standard, setStdBeforeWrite, dia, len)
        var cases = new (string label, string std, bool before, double dia, double len)[]
        {
            ("S0_nostd_d19_L100", null, true, 19, 100),
            ("S1_NelsonS3L_before_d19_L100", "Nelson S3L", true, 19, 100),
            ("S2_NelsonS3L_after_d19_L100", "Nelson S3L", false, 19, 100),
            ("S3_NelsonH4L_before_d19_L100", "Nelson H4L", true, 19, 100),
            ("S4_NelsonS3L_d22_L125", "Nelson S3L", true, 22, 125),
            ("S5_bogusStd", "NOT_A_STANDARD_XYZ", true, 19, 100),
            ("S6_NelsonS3L_d17_odd", "Nelson S3L", true, 17, 100),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, std, before, dia, len) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    double bvol0 = b.Volume;
                    double top = b.GetModeler(nrm).Vertices.Max(q => q.z);
                    var c = new Autodesk.AdvanceSteel.Modelling.Connector();
                    c.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(Matrix2d.kIdentity, 200, 60, 3, 2);
                    c.Length = len; c.Diameter = dia;
                    string err = "";
                    if (std != null && before) { try { c.Standard = std; } catch (Exception ex) { err += " setStdBefore ERR " + (ex.InnerException ?? ex).Message; } }
                    T(label + " WriteToDb");
                    var id = c.WriteToDb();
                    if (std != null && !before) { try { c.Standard = std; c.WriteToDb(); } catch (Exception ex) { err += " setStdAfter ERR " + (ex.InnerException ?? ex).Message; } }
                    var cs = new Matrix3d(); cs.SetCoordSystem(new Point3d(1500, y0, top), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    T(label + " Connect");
                    var w = c.Connect(b, cs);
                    if (w != null) w.WriteToDb();
                    c.WriteToDb();
                    var re = (Autodesk.AdvanceSteel.Modelling.Connector)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    string body;
                    try
                    {
                        var m = re.GetModeler(nrm); var v = m.Vertices.ToArray();
                        double vol = Convert.ToDouble(m.GetType().GetProperty("Volume")!.GetValue(m));
                        body = $"bodyV={v.Length} vol={vol:F1} {Box(v)}";
                    }
                    catch (Exception ex) { body = "body ERR " + (ex.InnerException ?? ex).GetType().Name; }
                    string pts = "";
                    try
                    {
                        re.Arranger.GetPoints(out Point2d[] p2);
                        pts = "arrPts=" + string.Join(" ", p2.Select(q => $"({q.x:F0},{q.y:F0})"));
                    }
                    catch (Exception ex) { pts = "arrPts ERR " + ex.GetType().Name; }
                    string csS = "";
                    try { var mm = re.GetType().GetMethod("GetCS")?.Invoke(re, null); if (mm is Matrix3d m3) { m3.GetCoordSystem(out Point3d org, out _, out _, out _); csS = $"cs.org=({org.x:F1},{org.y:F1},{org.z:F1})"; } } catch { }
                    Log(label, $"oid={(id == null || id.IsNull() ? "NULL" : "ok")} std='{re.Standard}' grade='{re.Grade}' dia={re.Diameter:F1} len={re.Length:F1} headD={re.HeadDiameter:F1} headH={re.HeadHeight:F1} n={re.Arranger?.NumberOfElements} {pts} {csS} | {body} | beamVolChange={bvol0 - b.Volume:F1} beamTop={top:F1} weld={(w == null ? "null" : w.Handle)}{err}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        T("done");
        return o;
    }

    /// <summary>Shear stud round 3: does any Standard / order make the body follow Length / Diameter?
    /// One stud (1x1) per beam; reports body height (z span) and max radius around the stud axis.</summary>
    public static object Studs2Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        // mode: "pre" = std, dia, len before WriteToDb; "stdFirst" = std then WriteToDb then dia/len; "post" = everything after Connect
        var cases = new (string label, string std, string grade, double dia, double len, string mode)[]
        {
            ("T0_none_19x100", null, null, 19, 100, "pre"),
            ("T1_EN13918_19x100", "EN ISO 13918", null, 19, 100, "pre"),
            ("T2_EN13918_22x150", "EN ISO 13918", null, 22, 150, "pre"),
            ("T3_EN13918_13x50", "EN ISO 13918", null, 13, 50, "pre"),
            ("T4_EN13918_22x150_stdFirst", "EN ISO 13918", null, 22, 150, "stdFirst"),
            ("T5_EN13918_22x150_post", "EN ISO 13918", null, 22, 150, "post"),
            ("T6_none_22x150_post", null, null, 22, 150, "post"),
            ("T7_EN13918_SD_22x150", "EN ISO 13918 - SD", null, 22, 150, "pre"),
            ("T8_EN13918_22x150_grade", "EN ISO 13918", "S235J2+C450", 22, 150, "pre"),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, std, grade, dia, len, mode) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    double top = b.GetModeler(nrm).Vertices.Max(q => q.z);
                    var c = new Autodesk.AdvanceSteel.Modelling.Connector();
                    c.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(Matrix2d.kIdentity, 0, 0, 1, 1);
                    string err = "";
                    void SetAll()
                    {
                        try { if (std != null) c.Standard = std; } catch (Exception ex) { err += " std ERR " + (ex.InnerException ?? ex).Message; }
                        try { if (grade != null) c.Grade = grade; } catch (Exception ex) { err += " grade ERR " + (ex.InnerException ?? ex).Message; }
                        c.Diameter = dia; c.Length = len;
                    }
                    if (mode == "pre") SetAll();
                    if (mode == "stdFirst" && std != null) c.Standard = std;
                    var id = c.WriteToDb();
                    if (mode == "stdFirst") { c.Diameter = dia; c.Length = len; c.WriteToDb(); }
                    var cs = new Matrix3d(); cs.SetCoordSystem(new Point3d(1500, y0, top), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    var w = c.Connect(b, cs);
                    if (w != null) w.WriteToDb();
                    if (mode == "post") SetAll();
                    c.WriteToDb();
                    var re = (Autodesk.AdvanceSteel.Modelling.Connector)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    var v = re.GetModeler(nrm).Vertices.ToArray();
                    double h = v.Max(q => q.z) - v.Min(q => q.z);
                    double r = v.Max(q => Math.Sqrt((q.x - 1500) * (q.x - 1500) + (q.y - y0) * (q.y - y0)));
                    double rBot = v.Where(q => q.z < v.Min(z => z.z) + 1).Max(q => Math.Sqrt((q.x - 1500) * (q.x - 1500) + (q.y - y0) * (q.y - y0)));
                    Log(label, $"std='{re.Standard}' grade='{re.Grade}' dia={re.Diameter:F1} len={re.Length:F1} headD={re.HeadDiameter:F1} headH={re.HeadHeight:F1} weight={re.GetWeight():F3} | bodyH={h:F2} rMax={r:F2} rBase={rBot:F2} z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}] vol={re.Volume:F1}{err}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Group A probe: Dynamo's rectangular Plate(plane, pt, length, width) + SetLengthAndWidth + Offset (corner 0..3),
    /// and which X axis AS picks for Plane(pt, normal). Reports each plate's vertices.</summary>
    public static object PlateOffsetProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var cases = new (string label, double[] org, double[] n, double ox, double oy)[]
        {
            ("O_centre", new double[] { 0, 0, 0 }, new double[] { 0, 0, 1 }, 0, 0),
            ("O_c0_TL(-1,1)", new double[] { 0, 1000, 0 }, new double[] { 0, 0, 1 }, -1, 1),
            ("O_c1_TR(1,1)", new double[] { 0, 2000, 0 }, new double[] { 0, 0, 1 }, 1, 1),
            ("O_c2_BR(1,-1)", new double[] { 0, 3000, 0 }, new double[] { 0, 0, 1 }, 1, -1),
            ("O_c3_BL(-1,-1)", new double[] { 0, 4000, 0 }, new double[] { 0, 0, 1 }, -1, -1),
            ("N_y", new double[] { 2000, 0, 0 }, new double[] { 0, 1, 0 }, 0, 0),
            ("N_x", new double[] { 4000, 0, 0 }, new double[] { 1, 0, 0 }, 0, 0),
            ("N_tilt_x0z", new double[] { 6000, 0, 0 }, new double[] { 1, 0, 1 }, 0, 0),
            ("N_tilt_111", new double[] { 8000, 0, 0 }, new double[] { 1, 1, 1 }, 0, 0),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            foreach (var (label, org, n, ox, oy) in cases)
            {
                try
                {
                    var pt = new Point3d(org[0], org[1], org[2]);
                    var pl = new Plane(pt, new Vector3d(n[0], n[1], n[2]));
                    var plate = new Plate(pl, pt, 400, 200);
                    plate.SetLengthAndWidth(400, 200, 1);
                    plate.Offset = new Vector2d(ox, oy);
                    plate.Thickness = 10;
                    var id = plate.WriteToDb();
                    var re = (Plate)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    var cs = re.CS; cs.GetCoordSystem(out Point3d co, out Vector3d cx, out Vector3d cy, out Vector3d cz);
                    re.GetBaseContourPolygon(0, out Point3d[] poly);
                    var vs = string.Join(" ", poly.Select(q => $"({q.x:F1},{q.y:F1},{q.z:F1})"));
                    Log(label, $"oid={(id == null || id.IsNull() ? "NULL" : "ok")} L={re.Length:F1} W={re.Width:F1} cs.org=({co.x:F1},{co.y:F1},{co.z:F1}) X=({cx.x:F3},{cx.y:F3},{cx.z:F3}) Y=({cy.x:F3},{cy.y:F3},{cy.z:F3}) Z=({cz.x:F3},{cz.y:F3},{cz.z:F3}) contour {vs} vol={re.Volume:F0}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Dynamo RectangularBoltPattern.ByRectangle: FinitRectScrewBoltPattern(c0, c2, vx, vy) + Nx/Ny only.
    /// What Dx / Dy and bolt positions does AS use? Rectangle 300 x 200 at origin.</summary>
    public static object BoltRectDefProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        var cases = new (string label, int nx, int ny, double y0)[] { ("R_2x2", 2, 2, 0), ("R_3x2", 3, 2, 1000), ("R_4x3", 4, 3, 2000), ("R_1x1", 1, 1, 3000) };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            foreach (var (label, nx, ny, y0) in cases)
            {
                try
                {
                    var bp = new FinitRectScrewBoltPattern(new Point3d(0, y0, 0), new Point3d(300, y0 + 200, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                    string before = $"defaults Nx={bp.Nx} Ny={bp.Ny} Dx={bp.Dx:F2} Dy={bp.Dy:F2}";
                    bp.Nx = nx; bp.Ny = ny;
                    string after = $"setN Dx={bp.Dx:F2} Dy={bp.Dy:F2}";
                    var id = bp.WriteToDb();
                    var re = (FinitRectScrewBoltPattern)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    re.GetMidpoints(out Point3d[] mids);
                    Log(label, $"{before} | {after} | written Nx={re.Nx} Ny={re.Ny} Dx={re.Dx:F2} Dy={re.Dy:F2} d={re.ScrewDiameter:F1} | mids " + string.Join(" ", mids.Select(m => $"({m.x:F1},{m.y - y0:F1})")));
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Group B probe: CircleScrewBoltPattern (defaults, NumberOfScrews / Radius, positions, Connect to a plate)
    /// and BeamNotchEx with each eXRotation value (volume removed, body box) on UB254 x 3000.</summary>
    public static object CircRotProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string Box(Point3d[] v) => $"x[{v.Min(q => q.x):F1},{v.Max(q => q.x):F1}] y[{v.Min(q => q.y):F1},{v.Max(q => q.y):F1}] z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}]";
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            Log("XRotation names", string.Join(",", Enum.GetNames(typeof(BeamNotchEx.eXRotation)).Select(n => n + "=" + (int)Enum.Parse(typeof(BeamNotchEx.eXRotation), n))));
            // ---- circular bolts
            var circ = new (string label, int n, double r, bool setFirst, bool connect)[]
            {
                ("C0_defaults", 0, 0, false, false),
                ("C1_n6_r100", 6, 100, true, false),
                ("C2_n5_r80_connect", 5, 80, true, true),
                ("C3_n6_r100_afterWrite", 6, 100, false, false),
                ("C4_n8_r300_offplate_connect", 8, 300, true, true),
            };
            int row = 0;
            foreach (var (label, n, r, setFirst, connect) in circ)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    T(label);
                    Plate pl = null;
                    if (connect) { pl = new Plate(new Plane(new Point3d(5000, y0, 0), new Vector3d(0, 0, 1)), new[] { new Point3d(4800, y0 - 200, 0), new Point3d(5200, y0 - 200, 0), new Point3d(5200, y0 + 200, 0), new Point3d(4800, y0 + 200, 0) }, 20); pl.WriteToDb(); }
                    var c = new CircleScrewBoltPattern(new Point3d(5000, y0, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                    string def = $"def n={c.NumberOfScrews} r={c.Radius:F1} d={c.ScrewDiameter:F1}";
                    if (setFirst && n > 0) { c.NumberOfScrews = n; c.Radius = r; }
                    var id = c.WriteToDb();
                    if (!setFirst && n > 0) { c.NumberOfScrews = n; c.Radius = r; c.WriteToDb(); }
                    int h0 = pl?.NumberOfHoles ?? -1;
                    if (connect) c.Connect(new FilerObject[] { pl }, Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation.kInShop);
                    var re = (CircleScrewBoltPattern)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    re.GetMidpoints(out Point3d[] mids);
                    var ang = mids.Select(m => Math.Round(Math.Atan2(m.y - y0, m.x - 5000) * 180 / Math.PI, 1)).OrderBy(a => a);
                    var rad = mids.Select(m => Math.Round(Math.Sqrt((m.x - 5000) * (m.x - 5000) + (m.y - y0) * (m.y - y0)), 2)).Distinct();
                    Log(label, $"{def} | n={re.NumberOfScrews} r={re.Radius:F1} mids={mids.Length} z={string.Join(",", mids.Select(m => m.z.ToString("F1")).Distinct())} radii={string.Join(",", rad)} angles={string.Join(",", ang)} | plate holes {h0}->{pl?.NumberOfHoles}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // ---- rotated copes
            var names = Enum.GetNames(typeof(BeamNotchEx.eXRotation));
            foreach (var nm in names)
            {
                double y0 = row++ * 1000.0;
                foreach (var (side, sl) in new[] { (Beam.eSide.kUpper, "upper"), (Beam.eSide.kLower, "lower") })
                {
                    string label = $"R_{nm}_{sl}";
                    try
                    {
                        T(label);
                        var b = new StraightBeam(SEC, new Point3d(0, y0 + (sl == "lower" ? 500 : 0), 0), new Point3d(3000, y0 + (sl == "lower" ? 500 : 0), 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                        double v0 = b.Volume;
                        var nt = new BeamNotchEx(Beam.eEnd.kEnd, side, 200, 50);
                        nt.XRotation = (BeamNotchEx.eXRotation)Enum.Parse(typeof(BeamNotchEx.eXRotation), nm);
                        b.AddFeature(nt); b.WriteToDb(); nt.WriteToDb();
                        var v = b.GetModeler(nrm).Vertices.ToArray();
                        var cut = v.Where(q => q.x > 2700).ToArray();
                        Log(label, $"removed={v0 - b.Volume:F1} rot={nt.XRotation} xAng={nt.XAngle:F4} zAng={nt.ZAngle:F4} axAng={nt.AxisAngle:F4} len={nt.ReferenceLength:F1} dep={nt.ReferenceDepth:F1} endBox {Box(cut)}");
                    }
                    catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
                }
            }
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Rotated cope round 2: BeamNotch2Ortho vs BeamNotchEx (same 200 x 50) and BeamNotchEx with angles set,
    /// under both XRotation values. Angles in radians (0.3 rad = 17.2 deg). Reports removed volume and the cut body box.</summary>
    public static object RotCope2Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        // (label, kind, rotation, xAng, zAng, axAng)
        var cases = new (string label, string kind, string rot, double xa, double za, double aa)[]
        {
            ("Q0_ortho", "ortho", null, 0, 0, 0),
            ("Q1_ex_notch_0", "ex", "kAroundNotch", 0, 0, 0),
            ("Q2_ex_notch_xAng", "ex", "kAroundNotch", 0.3, 0, 0),
            ("Q3_ex_beam_xAng", "ex", "kAroundBeam", 0.3, 0, 0),
            ("Q4_ex_notch_zAng", "ex", "kAroundNotch", 0, 0.3, 0),
            ("Q5_ex_beam_zAng", "ex", "kAroundBeam", 0, 0.3, 0),
            ("Q6_ex_notch_axAng", "ex", "kAroundNotch", 0, 0, 0.3),
            ("Q7_ex_beam_axAng", "ex", "kAroundBeam", 0, 0, 0.3),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var (label, kind, rot, xa, za, aa) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    T(label);
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    double v0 = b.Volume;
                    var before = b.GetModeler(nrm).Vertices.Select(q => (Math.Round(q.x, 2), Math.Round(q.y, 2), Math.Round(q.z, 2))).ToHashSet();
                    string extra = "";
                    if (kind == "ortho") { var nt = new BeamNotch2Ortho(Beam.eEnd.kEnd, Beam.eSide.kUpper, 200, 50); b.AddFeature(nt); b.WriteToDb(); nt.WriteToDb(); }
                    else
                    {
                        var nt = new BeamNotchEx(Beam.eEnd.kEnd, Beam.eSide.kUpper, 200, 50);
                        nt.XRotation = (BeamNotchEx.eXRotation)Enum.Parse(typeof(BeamNotchEx.eXRotation), rot);
                        b.AddFeature(nt);
                        T(label + " set angles");
                        if (xa != 0) nt.XAngle = xa;
                        if (za != 0) nt.ZAngle = za;
                        if (aa != 0) nt.AxisAngle = aa;
                        b.WriteToDb(); nt.WriteToDb();
                        extra = $" read xAng={nt.XAngle:F4} zAng={nt.ZAngle:F4} axAng={nt.AxisAngle:F4} rot={nt.XRotation}";
                    }
                    var v = b.GetModeler(nrm).Vertices.ToArray();
                    var nw = v.Where(q => !before.Contains((Math.Round(q.x, 2), Math.Round(q.y, 2), Math.Round(q.z, 2)))).ToArray();
                    string box = nw.Length == 0 ? "no new vertices" : $"new verts {nw.Length}: x[{nw.Min(q => q.x):F1},{nw.Max(q => q.x):F1}] y[{nw.Min(q => q.y) - y0:F1},{nw.Max(q => q.y) - y0:F1}] z[{nw.Min(q => q.z):F1},{nw.Max(q => q.z):F1}]";
                    Log(label, $"removed={v0 - b.Volume:F1}{extra} | {box}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Group C probe (steel): UnfoldedStraightBeam (cross-section polyline in world YZ vs local XY), SpecialPart
    /// (block made here: 100 x 50 x 20 box), CompoundStraightBeam.CreateComponents variants. Compound properties are never
    /// READ (CompoundClassName / CompoundTypeName crash AS, known); only volume / body box are read.</summary>
    public static object GroupCProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string Box(Point3d[] v) => v.Length == 0 ? "none" : $"x[{v.Min(q => q.x):F1},{v.Max(q => q.x):F1}] y[{v.Min(q => q.y):F1},{v.Max(q => q.y):F1}] z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}]";
        string Body(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement e)
        {
            try { var v = e.GetModeler(nrm).Vertices.ToArray(); return $"verts={v.Length} {Box(v)}"; }
            catch (Exception ex) { return "body ERR " + (ex.InnerException ?? ex).GetType().Name; }
        }
        // ---- block for SpecialPart (AutoCAD side, own transaction)
        const string BLK = "ASLL_PROBE_BOX";
        try
        {
            T("make block");
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var bt = (Autodesk.AutoCAD.DatabaseServices.BlockTable)tr.GetObject(doc.Database.BlockTableId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForWrite);
                if (!bt.Has(BLK))
                {
                    var rec = new Autodesk.AutoCAD.DatabaseServices.BlockTableRecord { Name = BLK };
                    bt.Add(rec); tr.AddNewlyCreatedDBObject(rec, true);
                    var box = new Autodesk.AutoCAD.DatabaseServices.Solid3d();
                    box.CreateBox(100, 50, 20);
                    box.TransformBy(Autodesk.AutoCAD.Geometry.Matrix3d.Displacement(new Autodesk.AutoCAD.Geometry.Vector3d(50, 25, 10)));
                    rec.AppendEntity(box); tr.AddNewlyCreatedDBObject(box, true);
                }
                tr.Commit();
            }
            Log("block", "ok (box 100x50x20, corner at block origin)");
        }
        catch (Exception ex) { Log("block", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }

        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // ---- unfolded beams: C shape 100 high x 100 wide, t5, beam along X 0..3000
            var ucases = new (string label, Point3d[] pts, double y0)[]
            {
                ("U1_world_YZ_at_start", new[] { new Point3d(0, -50, 100), new Point3d(0, -50, 0), new Point3d(0, 50, 0), new Point3d(0, 50, 100) }, 0),
                ("U2_local_XY", new[] { new Point3d(-50, 100, 0), new Point3d(-50, 0, 0), new Point3d(50, 0, 0), new Point3d(50, 100, 0) }, 1000),
                ("U3_world_YZ_offset_y", new[] { new Point3d(0, 1950, 100), new Point3d(0, 1950, 0), new Point3d(0, 2050, 0), new Point3d(0, 2050, 100) }, 2000),
            };
            foreach (var (label, pts0, y0) in ucases)
            {
                try
                {
                    T(label);
                    var pts = label.StartsWith("U1") ? pts0.Select(q => new Point3d(q.x, q.y + y0, q.z)).ToArray() : pts0;
                    var n = label.StartsWith("U2") ? new Vector3d(0, 0, 1) : new Vector3d(1, 0, 0);
                    var line = new Polyline3d(pts, new double[pts.Length], false, n, false, 1e-6, false, false);
                    var ub = new UnfoldedStraightBeam(line, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1), 5);
                    var id = ub.WriteToDb();
                    var re = (UnfoldedStraightBeam)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    string verts = string.Join(" ", Enumerable.Range(0, re.GetNumberOfVertices()).Select(i => { var q = re.GetVertexAt(i); return $"({q.x:F1},{q.y:F1},{q.z:F1})"; }));
                    Log(label, $"oid={(id == null || id.IsNull() ? "NULL" : "ok")} t={re.Thickness:F1} closed={re.IsClosed()} len={re.SysLength:F1} vol={re.Volume:F1} (C 300x5x3000 = 4500000) xsVerts {verts} | {Body(re)}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // ---- special parts
            var scases = new (string label, double scale, Point3d org)[] { ("S1_scale1", 1, new Point3d(0, 4000, 0)), ("S2_scale2", 2, new Point3d(0, 5000, 0)), ("S3_missing_block", 1, new Point3d(0, 6000, 0)) };
            foreach (var (label, sc, org) in scases)
            {
                try
                {
                    T(label);
                    var m = new Matrix3d(); m.SetCoordSystem(org, new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    var sp = new SpecialPart(m);
                    sp.SetBlock(label == "S3_missing_block" ? "NO_SUCH_BLOCK_XYZ" : BLK, sc);
                    var id = sp.WriteToDb();
                    var re = (SpecialPart)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    Log(label, $"oid={(id == null || id.IsNull() ? "NULL" : "ok")} block='{re.BlockName}' scale={re.Scale} L={re.Length:F1} W={re.Width:F1} D={re.Depth:F1} weight={re.Weight:F3} | {Body(re)}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit 1"); access.Commit();
        }
        // ---- compound beams, own DocumentAccess each, riskiest last
        var ccases = new (string label, string cls, string typ)[]
        {
            ("K1_noargs", null, null),
            ("K2_Compound2W", "Compound2W", null),
            ("K3_Compound2W_UB", "Compound2W", "UB254X146X31"),
        };
        int row = 0;
        foreach (var (label, cls, typ) in ccases)
        {
            double y0 = 8000 + 1000 * row++;
            try
            {
                using (doc.LockDocument())
                using (var access = new DocumentAccess())
                {
                    T(label + " ctor");
                    var cb = new CompoundStraightBeam(new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1));
                    T(label + " CreateComponents");
                    var cid = cls == null ? cb.CreateComponents() : typ == null ? cb.CreateComponents(cls) : cb.CreateComponents(cls, typ);
                    T(label + " WriteToDb");
                    var id = cb.WriteToDb();
                    T(label + " read");
                    string vol = "?"; try { vol = cb.Volume.ToString("F1"); } catch (Exception ex) { vol = "ERR " + ex.GetType().Name; }
                    string prof = "?"; try { prof = cb.ProfName; } catch (Exception ex) { prof = "ERR " + ex.GetType().Name; }
                    int nElem = -1; try { cb.getCompoundElements(out var els); nElem = els?.Length ?? -1; } catch { }
                    Log(label, $"oid={(id == null || id.IsNull() ? "NULL" : "ok")} compId={(cid == null || cid.IsNull() ? "NULL" : "ok")} prof='{prof}' vol={vol} elems={nElem} | {Body(cb)}");
                    T(label + " commit"); access.Commit();
                }
            }
            catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
        }
        Log("done", "");
        return o;
    }

    /// <summary>Unfolded beam round 2: asymmetric L section (local (0,100)->(0,0)->(60,0)) on beams along X / Y / Z and with
    /// vZ = Y; rounded corner via the radius array; arc section via CircArc3d.GetPolyline3d. Reports read-back section
    /// vertices, radii, volume and the body box.</summary>
    public static object Unfold2Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        var L = new[] { new Point3d(0, 100, 0), new Point3d(0, 0, 0), new Point3d(60, 0, 0) };
        var cases = new (string label, Point3d[] pts, double[] radii, Point3d a, Point3d b, Vector3d z)[]
        {
            ("A1_L_alongX_vzZ", L, null, new Point3d(0, 0, 0), new Point3d(1000, 0, 0), new Vector3d(0, 0, 1)),
            ("A2_L_alongY_vzZ", L, null, new Point3d(0, 2000, 0), new Point3d(0, 3000, 0), new Vector3d(0, 0, 1)),
            ("A3_L_alongZ_vzX", L, null, new Point3d(0, 5000, 0), new Point3d(0, 5000, 1000), new Vector3d(1, 0, 0)),
            ("A4_L_alongX_vzY", L, null, new Point3d(0, 7000, 0), new Point3d(1000, 7000, 0), new Vector3d(0, 1, 0)),
            ("A5_L_corner_r20", L, new double[] { 0, 20, 0 }, new Point3d(0, 9000, 0), new Point3d(1000, 9000, 0), new Vector3d(0, 0, 1)),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            foreach (var (label, pts, radii, a, b, z) in cases)
            {
                try
                {
                    T(label);
                    var line = new Polyline3d(pts, radii ?? new double[pts.Length], false, new Vector3d(0, 0, 1), false, 1e-6, false, false);
                    var ub = new UnfoldedStraightBeam(line, a, b, z, 5);
                    var id = ub.WriteToDb();
                    var re = (UnfoldedStraightBeam)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    string verts = string.Join(" ", Enumerable.Range(0, re.GetNumberOfVertices()).Select(i => { var q = re.GetVertexAt(i); return $"({q.x:F1},{q.y:F1},{q.z:F1})r{re.GetRadiusAt(i):F1}"; }));
                    var v = re.GetModeler(nrm).Vertices.ToArray();
                    Log(label, $"oid={(id == null || id.IsNull() ? "NULL" : "ok")} len={re.SysLength:F1} vol={re.Volume:F1} xs {verts} | box x[{v.Min(q => q.x):F1},{v.Max(q => q.x):F1}] y[{v.Min(q => q.y):F1},{v.Max(q => q.y):F1}] z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}]");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            try
            {
                T("A6 arc");
                var arc = new CircArc3d(new Point3d(-50, 0, 0), new Point3d(0, 50, 0), new Point3d(50, 0, 0));
                var line = arc.GetPolyline3d();
                var ub = new UnfoldedStraightBeam(line, new Point3d(0, 11000, 0), new Point3d(1000, 11000, 0), new Vector3d(0, 0, 1), 5);
                var id = ub.WriteToDb();
                var re = (UnfoldedStraightBeam)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                string verts = string.Join(" ", Enumerable.Range(0, re.GetNumberOfVertices()).Select(i => { var q = re.GetVertexAt(i); return $"({q.x:F1},{q.y:F1},{q.z:F1})r{re.GetRadiusAt(i):F1}"; }));
                var v = re.GetModeler(nrm).Vertices.ToArray();
                Log("A6_arc_r50_half", $"oid={(id == null || id.IsNull() ? "NULL" : "ok")} vol={re.Volume:F1} (half ring r50 t5 outer: pi*(55^2-50^2)/2*1000={Math.PI * (55 * 55 - 50 * 50) / 2 * 1000:F1}; inner: {Math.PI * (50 * 50 - 45 * 45) / 2 * 1000:F1}) xs {verts} | verts={v.Length} box y[{v.Min(q => q.y):F1},{v.Max(q => q.y):F1}] z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}]");
            }
            catch (Exception ex) { Log("A6_arc_r50_half", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Two read-back oddities. (1) Weld line Length = 2 x geometry: read per-seam data (weld type, thickness,
    /// weld points) for each eSeamPosition, then switch one seam off and re-read Length. (2) Unfolded half-circle section:
    /// measure the real radii of the body around the arc centre for thickness inside / outside.</summary>
    public static object OdditiesProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        var seamT = typeof(WeldPattern).GetMethod("GetWeldType")!.GetParameters()[0].ParameterType;
        var typeT = typeof(WeldPattern).GetMethod("GetWeldType")!.ReturnType;
        Log("enums", "seam: " + string.Join(",", Enum.GetNames(seamT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(seamT, n)))) + " | weldType: " + string.Join(",", Enum.GetNames(typeT).Select(n => n + "=" + Convert.ToInt32(Enum.Parse(typeT, n)))));
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // ---- weld line 300 long on the edge between two plates
            try
            {
                T("weld");
                var p1 = new Plate(new Plane(new Point3d(0, 0, 0), new Vector3d(0, 0, 1)), new[] { new Point3d(0, 0, 0), new Point3d(400, 0, 0), new Point3d(400, 300, 0), new Point3d(0, 300, 0) }, 10); p1.WriteToDb();
                var p2 = new Plate(new Plane(new Point3d(0, 0, 0), new Vector3d(0, 0, 1)), new[] { new Point3d(0, 300, 0), new Point3d(400, 300, 0), new Point3d(400, 600, 0), new Point3d(0, 600, 0) }, 10); p2.WriteToDb();
                var w = new WeldLine(new[] { new Point3d(50, 300, 10), new Point3d(350, 300, 10) }, new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                w.WriteToDb();
                w.Connect(new FilerObject[] { p1, p2 }, Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation.kInShop);
                w.WriteToDb();
                string Seams()
                {
                    var parts = new List<string>();
                    foreach (var sn in Enum.GetNames(seamT))
                    {
                        var sp = Enum.Parse(seamT, sn);
                        string wt = "?", th = "?", pts = "?";
                        try { wt = typeof(WeldPattern).GetMethod("GetWeldType")!.Invoke(w, new[] { sp })!.ToString(); } catch (Exception ex) { wt = "ERR " + (ex.InnerException ?? ex).GetType().Name; }
                        try { th = Convert.ToDouble(typeof(WeldPattern).GetMethod("GetSeamThickness")!.Invoke(w, new[] { sp })).ToString("F1"); } catch (Exception ex) { th = "ERR " + (ex.InnerException ?? ex).GetType().Name; }
                        try
                        {
                            var args = new object[] { null, sp };
                            typeof(WeldLine).GetMethod("GetWeldPoints")!.Invoke(w, args);
                            var arr = (Point3d[])args[0];
                            double len = 0; for (int i = 0; i + 1 < arr.Length; i++) len += arr[i].DistanceTo(arr[i + 1]);
                            pts = $"{arr.Length} pts len {len:F1} [{string.Join(" ", arr.Select(q => $"({q.x:F0},{q.y:F0},{q.z:F0})"))}]";
                        }
                        catch (Exception ex) { pts = "ERR " + (ex.InnerException ?? ex).GetType().Name; }
                        parts.Add($"{sn}: type={wt} t={th} {pts}");
                    }
                    return string.Join(" || ", parts);
                }
                Log("W1_default", $"Length={w.Length:F1} SingleSeamLength={w.SingleSeamLength:F1} SeamDistance={w.SeamDistance:F1} Pitch={w.Pitch:F1} combi={w.IsCombiWelding()} | {Seams()}");
                // try switching the second seam position off: pick a weld type name that looks like "none"
                var none = Enum.GetNames(typeT).FirstOrDefault(n => n.IndexOf("none", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("NoWeld", StringComparison.OrdinalIgnoreCase) >= 0);
                var names = Enum.GetNames(seamT);
                if (none != null && names.Length >= 2)
                {
                    T("weld lower off");
                    try
                    {
                        typeof(WeldPattern).GetMethod("SetWeldType")!.Invoke(w, new[] { Enum.Parse(seamT, names[1]), Enum.Parse(typeT, none) });
                        w.WriteToDb();
                        Log("W2_" + names[1] + "_off(" + none + ")", $"Length={w.Length:F1} | {Seams()}");
                    }
                    catch (Exception ex) { Log("W2", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
                }
                else Log("W2", "no 'none' weld type found");
            }
            catch (Exception ex) { Log("weld", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }

            // ---- half-circle unfolded beams: centre of the arc at (0, y0, 0)
            foreach (var (label, flip, y0) in new[] { ("U_outside", true, 2000.0), ("U_inside", false, 3000.0) })
            {
                try
                {
                    T(label);
                    // local section: x from -50 to +50 through two r50 corners, same as CircArc3d.GetPolyline3d gave (probe A6)
                    var pts = new[] { new Point3d(-50, 0, 0), new Point3d(-50, 50, 0), new Point3d(50, 50, 0), new Point3d(50, 0, 0) };
                    var rad = new double[] { 0, 50, 50, 0 };
                    if (flip) { pts = pts.Reverse().ToArray(); rad = rad.Reverse().ToArray(); }
                    var line = new Polyline3d(pts, rad, false, new Vector3d(0, 0, 1), false, 1e-6, false, false);
                    var ub = new UnfoldedStraightBeam(line, new Point3d(0, y0, 0), new Point3d(1000, y0, 0), new Vector3d(0, 0, 1), 5);
                    var id = ub.WriteToDb();
                    var re = (UnfoldedStraightBeam)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    var v = re.GetModeler(nrm).Vertices.Where(q => Math.Abs(q.x) < 1e-3).ToArray();
                    var r = v.Select(q => Math.Round(Math.Sqrt((q.y - y0) * (q.y - y0) + q.z * q.z), 2)).OrderBy(x => x).ToArray();
                    var curved = v.Where(q => q.z > 0.5).Select(q => Math.Round(Math.Sqrt((q.y - y0) * (q.y - y0) + q.z * q.z), 2)).Distinct().OrderBy(x => x);
                    Log(label, $"vol={re.Volume:F1} startFaceVerts={v.Length} radii(z>0.5)={string.Join(",", curved)} | all start-face pts {string.Join(" ", v.OrderBy(q => Math.Atan2(q.z, q.y - y0)).Select(q => $"({q.y - y0:F2},{q.z:F2})"))}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Batch 2 probe: circular AnchorPattern (ArrangerType kCircle, Radius, NumberOfScrews / SetNumberOfScrews,
    /// Connect to a plate) and circular shear studs (Connector + CircleArranger, size after Connect).</summary>
    public static object CircACProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string Ang(Point3d[] m, double cx, double cy) => string.Join(",", m.Select(q => Math.Round(Math.Atan2(q.y - cy, q.x - cx) * 180 / Math.PI, 1)).OrderBy(a => a))
            + " radii=" + string.Join(",", m.Select(q => Math.Round(Math.Sqrt((q.x - cx) * (q.x - cx) + (q.y - cy) * (q.y - cy)), 2)).Distinct());
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            Log("arrangerTypes", string.Join(",", Enum.GetNames(typeof(Autodesk.AdvanceSteel.Arrangement.Arranger.eArrangerType))));
            // ---- circular anchors
            var cases = new (string label, string order, int n, double r, bool connect)[]
            {
                ("A0_defaults", "none", 0, 0, false),
                ("A1_props_beforeWrite", "props", 6, 120, true),
                ("A2_setN_beforeWrite", "setN", 5, 100, true),
                ("A3_props_afterWrite", "after", 8, 150, true),
            };
            int row = 0;
            foreach (var (label, order, n, r, connect) in cases)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    T(label);
                    Plate pl = null;
                    if (connect) { pl = new Plate(new Plane(new Point3d(0, y0, 0), new Vector3d(0, 0, 1)), new[] { new Point3d(-200, y0 - 200, 0), new Point3d(200, y0 - 200, 0), new Point3d(200, y0 + 200, 0), new Point3d(-200, y0 + 200, 0) }, 20); pl.WriteToDb(); }
                    var a = new AnchorPattern(new Point3d(0, y0, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                    a.ArrangerType = Autodesk.AdvanceSteel.Arrangement.Arranger.eArrangerType.kCircle;
                    a.BoundedSide = AnchorPattern.eBoundedSide.kAll;
                    a.RefPoint = new Point3d(0, y0, 20);
                    string def = $"def n={a.NumberOfScrews} r={a.Radius:F1} d={a.ScrewDiameter:F1} type={a.ArrangerType}";
                    if (order == "props") { a.NumberOfScrews = n; a.Radius = r; }
                    if (order == "setN") { a.SetNumberOfScrews(n); a.Radius = r; }
                    var id = a.WriteToDb();
                    if (order == "after") { a.NumberOfScrews = n; a.Radius = r; a.WriteToDb(); }
                    int h0 = pl?.NumberOfHoles ?? -1;
                    if (connect) { a.Connect(new FilerObject[] { pl }, Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation.kInShop); a.WriteToDb(); }
                    var re = (AnchorPattern)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    re.GetMidpoints(out Point3d[] mids);
                    Log(label, $"{def} | n={re.NumberOfScrews} r={re.Radius:F1} type={re.ArrangerType} mids={mids.Length} z={string.Join(",", mids.Select(m => m.z.ToString("F1")).Distinct())} ang={Ang(mids, 0, y0)} | holes {h0}->{pl?.NumberOfHoles}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // ---- circular studs on the top flange
            foreach (var (label, sizeAfter) in new[] { ("S1_size_afterConnect", true), ("S2_size_beforeWrite", false) })
            {
                double y0 = row++ * 1000.0;
                try
                {
                    T(label);
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    double top = b.GetModeler(nrm).Vertices.Max(q => q.z);
                    var c = new Connector();
                    c.Arranger = new Autodesk.AdvanceSteel.Arrangement.CircleArranger(Matrix2d.kIdentity, 60, 6);
                    if (!sizeAfter) { c.Diameter = 19; c.Length = 120; }
                    var id = c.WriteToDb();
                    var cs = new Matrix3d(); cs.SetCoordSystem(new Point3d(1500, y0, top), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    var w = c.Connect(b, cs); if (w != null) w.WriteToDb();
                    if (sizeAfter) { c.Diameter = 19; c.Length = 120; }
                    c.WriteToDb();
                    var re = (Connector)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                    var org = re.GetElementOrigins();
                    var v = re.GetModeler(nrm).Vertices.ToArray();
                    Log(label, $"n={org.Length} arrR={re.Arranger.Radius:F1} arrN={re.Arranger.NumberOfElements} ang={Ang(org, 1500, y0)} z={string.Join(",", org.Select(q => q.z.ToString("F1")).Distinct())} | body z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}] vol={re.Volume:F1} weld={(w == null ? "null" : "ok")}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Batch 3 probe: native rectangle / circle cuts. PlateFeatContour(Matrix2d) on plates whose first edge is rotated
    /// 30 deg and whose first vertex is not the min corner (which local frame?), Offset on circles; BeamMultiContourNotch
    /// rect with a rotated lengthVec and circle with Offset. Reports removed volume, the new-vertex box and the
    /// feature's own contour polygon (GetContourPolygon / getContourPolygon).</summary>
    public static object ShapeCutProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        Point3d[] V(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement e) => e.GetModeler(nrm).Vertices.ToArray();
        string NewBox(Point3d[] a, Point3d[] b)
        {
            var nw = b.Where(q => !a.Any(r => Math.Abs(q.x - r.x) < 1e-3 && Math.Abs(q.y - r.y) < 1e-3 && Math.Abs(q.z - r.z) < 1e-3)).ToArray();
            return nw.Length == 0 ? "no new verts" : $"new={nw.Length} x[{nw.Min(q => q.x):F1},{nw.Max(q => q.x):F1}] y[{nw.Min(q => q.y):F1},{nw.Max(q => q.y):F1}] z[{nw.Min(q => q.z):F1},{nw.Max(q => q.z):F1}]";
        }
        string Pts(Point3d[] p) => p == null ? "null" : $"{p.Length}: " + string.Join(" ", p.Take(8).Select(q => $"({q.x:F1},{q.y:F1},{q.z:F1})"));
        Matrix2d M(double x, double y) { var m = new Matrix2d(); m.SetCoordSystem(new Point2d(x, y), new Vector2d(1, 0), new Vector2d(0, 1)); return m; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // ---- plates: 400 x 300, t10
            double c30 = Math.Cos(Math.PI / 6), s30 = Math.Sin(Math.PI / 6);
            Point3d R(double ox, double oy, double x, double y) => new Point3d(ox + x * c30 - y * s30, oy + x * s30 + y * c30, 0);
            var plates = new (string label, Func<double, Point3d[]> verts, Func<PlateFeatContour> feat)[]
            {
                ("P1_rot30_rect100x60_at200_150", y0 => new[] { R(0, y0, 0, 0), R(0, y0, 400, 0), R(0, y0, 400, 300), R(0, y0, 0, 300) }, () => new PlateFeatContour(M(200, 150), 100, 60)),
                ("P2_firstVertexTopRight_rect100x60_at200_150", y0 => new[] { new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0), new Point3d(0, y0, 0), new Point3d(400, y0, 0) }, () => new PlateFeatContour(M(200, 150), 100, 60)),
                ("P3_circle_r40_at200_150", y0 => new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) }, () => new PlateFeatContour(M(200, 150), 40)),
                ("P4_circle_r40_at200_150_offsetTL", y0 => new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) }, () => { var f = new PlateFeatContour(M(200, 150), 40); f.Offset = new Vector2d(-1, 1); return f; }),
                ("P5_rect_offsetBR(1,-1)", y0 => new[] { new Point3d(0, y0, 0), new Point3d(400, y0, 0), new Point3d(400, y0 + 300, 0), new Point3d(0, y0 + 300, 0) }, () => { var f = new PlateFeatContour(M(200, 150), 100, 60); f.Offset = new Vector2d(1, -1); return f; }),
            };
            int row = 0;
            foreach (var (label, verts, feat) in plates)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    T(label);
                    var vs = verts(y0);
                    var n = new Vector3d(0, 0, 1);
                    var pl = new Plate(new Plane(vs[0], n), vs, 10); pl.WriteToDb();
                    var cs = pl.GetDefinitionPlaneCS(); cs.GetCoordSystem(out Point3d co, out Vector3d cx, out Vector3d cy, out _);
                    var a = V(pl); double v0 = pl.Volume;
                    var f = feat(); pl.AddFeature(f); pl.WriteToDb();
                    string fp = "?"; try { fp = Pts(f.GetContourPolygon(0)); } catch (Exception ex) { fp = "ERR " + ex.GetType().Name; }
                    Log(label, $"defCS org=({co.x:F1},{co.y:F1}) X=({cx.x:F3},{cx.y:F3}) Y=({cy.x:F3},{cy.y:F3}) | removed={v0 - pl.Volume:F1} type={f.ContourType} L={f.Length:F1} W={f.Width:F1} R={f.Radius:F1} off=({f.Offset.x},{f.Offset.y}) | {NewBox(a, V(pl))} | featPoly {fp}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // ---- beams along X, web cuts (normal Y), centre (1500, y0, 0)
            var beams = new (string label, Func<Beam, double, BeamMultiContourNotch> make)[]
            {
                ("B1_rect200x100_lengthVec_rot30", (b, y0) => new BeamMultiContourNotch(b, Beam.eEnd.kEnd, new Point3d(1500, y0, 0), new Vector3d(0, 1, 0), new Vector3d(c30, 0, s30), 200, 100)),
                ("B2_circle_r50", (b, y0) => new BeamMultiContourNotch(b, Beam.eEnd.kEnd, new Point3d(1500, y0, 0), new Vector3d(0, 1, 0), new Vector3d(1, 0, 0), 50)),
                ("B3_circle_r50_offsetTL", (b, y0) => { var f = new BeamMultiContourNotch(b, Beam.eEnd.kEnd, new Point3d(1500, y0, 0), new Vector3d(0, 1, 0), new Vector3d(1, 0, 0), 50); f.Offset = new Vector2d(-1, 1); return f; }),
                ("B4_rect_offsetBR(1,-1)", (b, y0) => { var f = new BeamMultiContourNotch(b, Beam.eEnd.kEnd, new Point3d(1500, y0, 0), new Vector3d(0, 1, 0), new Vector3d(1, 0, 0), 200, 100); f.Offset = new Vector2d(1, -1); return f; }),
                ("B5_rect_normalZ_topflange", (b, y0) => new BeamMultiContourNotch(b, Beam.eEnd.kEnd, new Point3d(1500, y0, 125.7), new Vector3d(0, 0, 1), new Vector3d(1, 0, 0), 200, 40)),
            };
            foreach (var (label, make) in beams)
            {
                double y0 = row++ * 1000.0;
                try
                {
                    T(label);
                    var b = new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                    var a = V(b); double v0 = b.Volume;
                    var f = make(b, y0); b.AddFeature(f); b.WriteToDb(); f.WriteToDb();
                    string fp = "?"; try { f.getContourPolygon(out Point3d[] pp); fp = Pts(pp); } catch (Exception ex) { fp = "ERR " + ex.GetType().Name; }
                    Log(label, $"removed={v0 - b.Volume:F1} type={f.ContourType} L={f.Length:F1} W={f.Width:F1} R={f.Radius:F1} off=({f.Offset.x},{f.Offset.y}) | {NewBox(a, V(b))} | featPoly {fp}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Open questions probe: (A) anchor length - which property is the 300 of "M20 x 300", body extent along Z;
    /// (B) a plate rotated 45 deg in plan: anchor inside its bounding box but outside the plate - does AS still cut a hole?
    /// (C) tilted plates (rotated 30 deg about X, and vertical): definition CS axes and where PlateFeatContour(Matrix2d) lands.</summary>
    public static object Oddities2Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var nrm = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        Point3d[] V(Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement e) => e.GetModeler(nrm).Vertices.ToArray();
        string Rng(Point3d[] v) => v.Length == 0 ? "empty" : $"x[{v.Min(q => q.x):F1},{v.Max(q => q.x):F1}] y[{v.Min(q => q.y):F1},{v.Max(q => q.y):F1}] z[{v.Min(q => q.z):F1},{v.Max(q => q.z):F1}]";
        string Pt(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        string Vc(Vector3d q) => $"({q.x:F3},{q.y:F3},{q.z:F3})";
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // (A) anchor length, on a 400x400 t20 plate
            try
            {
                T("A");
                var pl = new Plate(new Plane(new Point3d(0, 0, 0), new Vector3d(0, 0, 1)), new[] { new Point3d(-200, -200, 0), new Point3d(200, -200, 0), new Point3d(200, 200, 0), new Point3d(-200, 200, 0) }, 20); pl.WriteToDb();
                var a = new AnchorPattern(new Point3d(0, 0, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                a.Nx = 1; a.Ny = 1; var id = a.WriteToDb();
                string before = $"before connect: Length={a.Length:F1} ScrewLength={a.ScrewLength:F1} Unfolded={a.AnchorUnfoldedLength:F1} Thread={a.ThreadLength:F1} Height={a.Height:F1} BindingLength={a.BindingLength:F1} part='{a.AnchorPartName}' body {Rng(V(a))}";
                a.Connect(new FilerObject[] { pl }, Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation.kInShop); a.WriteToDb();
                var re = (AnchorPattern)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
                string axis = "?";
                try { re.GetAnchorAxis(out Polyline3d[] ls); axis = $"{ls.Length} axis polylines"; } catch (Exception ex) { axis = "ERR " + ex.GetType().Name; }
                Log("A_anchor", before + $" | after connect: Length={re.Length:F1} ScrewLength={re.ScrewLength:F1} Unfolded={re.AnchorUnfoldedLength:F1} Thread={re.ThreadLength:F1} Height={re.Height:F1} BindingLength={re.BindingLength:F1} SumTop={re.SumTopHeight:F1} SumBottom={re.SumBottomHeight:F1} type={re.AnchorType} orient={re.OrientationType} part='{re.AnchorPartName}' body {Rng(V(re))} axis {axis}");
                try { re.ScrewLength = 300; re.WriteToDb(); var r2 = (AnchorPattern)DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal); Log("A_set_ScrewLength300", $"Length={r2.Length:F1} ScrewLength={r2.ScrewLength:F1} Unfolded={r2.AnchorUnfoldedLength:F1} part='{r2.AnchorPartName}' body {Rng(V(r2))}"); }
                catch (Exception ex) { Log("A_set_ScrewLength300", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            catch (Exception ex) { Log("A_anchor", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            // (B) plate rotated 45 deg in plan, square 400 side centred at (0, 2000): anchor at (170, 2170) is inside the bbox, outside the plate
            try
            {
                T("B");
                double c45 = Math.Sqrt(0.5);
                Point3d R(double x, double y) => new Point3d(x * c45 - y * c45, 2000 + x * c45 + y * c45, 0);
                var pl = new Plate(new Plane(new Point3d(0, 2000, 0), new Vector3d(0, 0, 1)), new[] { R(-200, -200), R(200, -200), R(200, 200), R(-200, 200) }, 20); pl.WriteToDb();
                int h0 = pl.NumberOfHoles;
                var a = new AnchorPattern(new Point3d(170, 2170, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); a.Nx = 1; a.Ny = 1; a.WriteToDb();
                double v0 = pl.Volume;
                a.Connect(new FilerObject[] { pl }, Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation.kInShop); a.WriteToDb();
                Log("B_anchor_in_bbox_outside_rotated_plate", $"plate {Rng(V(pl))} | holes {h0}->{pl.NumberOfHoles} volume {v0:F1}->{pl.Volume:F1}");
            }
            catch (Exception ex) { Log("B_anchor_in_bbox_outside_rotated_plate", "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            // (C) tilted plates + PlateFeatContour(Matrix2d(200,150), 100, 60)
            var tilts = new (string label, Vector3d n, Func<double, double, Point3d> P)[]
            {
                ("C1_tilt30_aboutX", new Vector3d(0, -Math.Sin(Math.PI / 6), Math.Cos(Math.PI / 6)), (u, v) => new Point3d(u, 4000 + v * Math.Cos(Math.PI / 6), v * Math.Sin(Math.PI / 6))),
                ("C2_vertical_XZ", new Vector3d(0, -1, 0), (u, v) => new Point3d(u, 6000, v)),
                ("C3_vertical_YZ", new Vector3d(1, 0, 0), (u, v) => new Point3d(0, 8000 + u, v)),
            };
            foreach (var (label, n, P) in tilts)
            {
                try
                {
                    T(label);
                    var vs = new[] { P(0, 0), P(400, 0), P(400, 300), P(0, 300) };
                    var pl = new Plate(new Plane(vs[0], n), vs, 10); pl.WriteToDb();
                    pl.GetDefinitionPlaneCS().GetCoordSystem(out Point3d co, out Vector3d cx, out Vector3d cy, out Vector3d cz);
                    var m = new Matrix2d(); m.SetCoordSystem(new Point2d(200, 150), new Vector2d(1, 0), new Vector2d(0, 1));
                    var f = new PlateFeatContour(m, 100, 60);
                    double v0 = pl.Volume;
                    pl.AddFeature(f); pl.WriteToDb();
                    var fp = f.GetContourPolygon(0);
                    var loc = fp.Select(q => { var d = new Vector3d(q.x - vs[0].x, q.y - vs[0].y, q.z - vs[0].z); return $"({d.DotProduct(new Vector3d(vs[1].x - vs[0].x, vs[1].y - vs[0].y, vs[1].z - vs[0].z).Normalize()):F1},{d.DotProduct(new Vector3d(vs[3].x - vs[0].x, vs[3].y - vs[0].y, vs[3].z - vs[0].z).Normalize()):F1})"; });
                    Log(label, $"normal in {Vc(n)} | defCS org {Pt(co)} X {Vc(cx)} Y {Vc(cy)} Z {Vc(cz)} | removed {v0 - pl.Volume:F1} (60000 if inside) | featPoly WCS {string.Join(" ", fp.Select(Pt))} | in (edge1, edge3) frame {string.Join(" ", loc)}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Phase 3.6 probe: modify existing beams in place. SetStartEndPoints / SetSysStart / SetSysEnd and ChangeProfile:
    /// handle kept? volume / length follow? plane cut, ortho cope and connected bolts after the move? invalid section?
    /// bent beam? restore to the original exactly?</summary>
    public static object BeamModProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        string P(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        string B(Beam b) => $"h={b.Handle} start={P(b.GetPointAtStart())} end={P(b.GetPointAtEnd())} sys={b.SysLength:F1} vol={b.Volume:F1} prof='{b.ProfName}' holes={b.NumberOfHoles} feats={b.GetFeatures(false).Count()}";
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Case(string label, Action body)
            {
                try { T(label); body(); }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // M1 plain straight beam: SetStartEndPoints, then restore
            Case("M1_setStartEnd", () =>
            {
                var b = new StraightBeam(SEC, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                string a = B(b); double v0 = b.Volume;
                b.SetStartEndPoints(new Point3d(0, 0, 0), new Point3d(4000, 0, 500)); b.WriteToDb();
                string mid = B(b);
                b.SetStartEndPoints(new Point3d(0, 0, 0), new Point3d(3000, 0, 0)); b.WriteToDb();
                Log("M1_setStartEnd", $"before {a} | moved {mid} | restored {B(b)} | dVol after restore {b.Volume - v0:E2}");
            });
            // M2 SetSysEnd only (return value)
            Case("M2_setSysEnd", () =>
            {
                var b = new StraightBeam(SEC, new Point3d(0, 1000, 0), new Point3d(3000, 1000, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                bool r = b.SetSysEnd(new Point3d(2500, 1000, 0)); b.WriteToDb();
                bool r2 = b.SetSysStart(new Point3d(500, 1000, 0)); b.WriteToDb();
                Log("M2_setSysEnd", $"SetSysEnd={r} SetSysStart={r2} | {B(b)}");
            });
            // M3 beam with end plane cut (BeamShortening 300 at end) + ortho cope at start: move end by +1000
            Case("M3_withFeatures", () =>
            {
                var b = new StraightBeam(SEC, new Point3d(0, 2000, 0), new Point3d(3000, 2000, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                // same call order as CutSync / CopeSync (3-arg Set before AddFeature crashes AS)
                var sh = new BeamShortening(); b.AddFeature(sh); sh.Set(new Point3d(2700, 2000, 0), new Vector3d(1, 0, 0)); b.WriteToDb(); sh.WriteToDb();
                var cp = new BeamNotch2Ortho((dynamic)Enum.Parse(typeof(BeamNotch).GetProperty("End")!.PropertyType, "kStart"), (dynamic)Enum.Parse(typeof(BeamNotch).GetProperty("Side")!.PropertyType, "kUpper"), 200, 50); b.AddFeature(cp); b.WriteToDb(); cp.WriteToDb();
                string a = B(b); double v0 = b.Volume;
                b.SetStartEndPoints(new Point3d(0, 2000, 0), new Point3d(4000, 2000, 0)); b.WriteToDb();
                string mid = B(b);
                b.SetStartEndPoints(new Point3d(0, 2000, 0), new Point3d(3000, 2000, 0)); b.WriteToDb();
                Log("M3_withFeatures", $"before {a} | moved end +1000 {mid} | restored {B(b)} dVol {b.Volume - v0:E2}");
            });
            // M4 beam with a connected 2x2 bolt group at x=1500 on the web: move the beam start to x=2000 (bolts now off the beam)
            Case("M4_withBolts", () =>
            {
                var b = new StraightBeam(SEC, new Point3d(0, 3000, 0), new Point3d(3000, 3000, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                var bp = new FinitRectScrewBoltPattern(new Point3d(1500, 3000, 0), new Point3d(1500, 3000, 0), new Vector3d(1, 0, 0), new Vector3d(0, 0, 1));
                bp.Nx = 2; bp.Ny = 2; bp.Dx = 60; bp.Dy = 60; bp.ScrewDiameter = 20; bp.WriteToDb();
                bp.Connect(new FilerObject[] { b }, Autodesk.AdvanceSteel.ConstructionTypes.AtomicElement.eAssemblyLocation.kInShop); bp.WriteToDb();
                string a = B(b);
                b.SetStartEndPoints(new Point3d(2000, 3000, 0), new Point3d(5000, 3000, 0)); b.WriteToDb();
                bp.GetMidpoints(out Point3d[] mids);
                Log("M4_withBolts", $"before {a} | moved start to 2000 {B(b)} | bolt mids {string.Join(" ", mids.Select(P))}");
            });
            // M5 ChangeProfile valid / invalid
            Case("M5_changeProfile", () =>
            {
                var b = new StraightBeam(SEC, new Point3d(0, 4000, 0), new Point3d(3000, 4000, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                int r1 = b.ChangeProfile("Universal Beam BS EN10210-2 1990", "UB305X165X40"); b.WriteToDb();
                string s1 = B(b);
                int r2 = b.ChangeProfile("Universal Beam BS EN10210-2 1990", "NOPE999"); b.WriteToDb();
                string s2 = B(b);
                int r3 = b.ChangeProfile("Nonsense Type", "X1"); b.WriteToDb();
                Log("M5_changeProfile", $"valid r={r1} {s1} | bad size r={r2} {s2} | bad type r={r3} {B(b)}");
            });
            // M6 ProfName setter (alternative)
            Case("M6_profNameSetter", () =>
            {
                var b = new StraightBeam(SEC, new Point3d(0, 5000, 0), new Point3d(3000, 5000, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                var pi = typeof(Beam).GetProperty("ProfName");
                Log("M6_profNameSetter", $"ProfName writable={pi?.CanWrite}");
            });
            // M7 bent beam: SetStartEndPoints
            Case("M7_bent", () =>
            {
                var b = new BentBeam(SEC, new Vector3d(0, 0, 1), new Point3d(0, 6000, 0), new Point3d(1500, 6600, 0), new Point3d(3000, 6000, 0)); b.WriteToDb();
                string a = B(b); b.Get3dSystemlineArc(out CircArc3d a0, true);
                b.SetStartEndPoints(new Point3d(0, 6000, 0), new Point3d(4000, 6000, 0)); b.WriteToDb();
                b.Get3dSystemlineArc(out CircArc3d a1, true);
                Log("M7_bent", $"before {a} r={a0.Radius:F1} mid={P(a0.MidPoint)} | after {B(b)} r={a1.Radius:F1} mid={P(a1.MidPoint)}");
            });
            // M8 zero-length / coincident
            Case("M8_zeroLength", () =>
            {
                var b = new StraightBeam(SEC, new Point3d(0, 7000, 0), new Point3d(3000, 7000, 0), new Vector3d(0, 0, 1)); b.WriteToDb();
                b.SetStartEndPoints(new Point3d(0, 7000, 0), new Point3d(0, 7000, 0)); b.WriteToDb();
                Log("M8_zeroLength", B(b));
            });
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Phase 3.7 probe: can connectors follow a moved beam? TransformBy on bolt / anchor / stud patterns
    /// (translation and rotation about the start), MoveRefPoint, holes / connection kept?</summary>
    public static object ConnMoveProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        string P(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        string Pts(IEnumerable<Point3d> ps) => string.Join(" ", ps.Select(P));
        string Conn(AtomicElement e)
        {
            var hs = new List<string>();
            foreach (AtomicElement.eAssemblyLocation loc in Enum.GetValues(typeof(AtomicElement.eAssemblyLocation)))
            {
                IEnumerable<Autodesk.AdvanceSteel.CADLink.Database.ObjectId> ids = null;
                try { e.GetConnectedObjects(out ids, loc); } catch { }
                foreach (var i in ids ?? Enumerable.Empty<Autodesk.AdvanceSteel.CADLink.Database.ObjectId>()) hs.Add(i.Handle);
            }
            return string.Join(",", hs.Distinct());
        }
        Beam NewBeam(double y) { var b = new StraightBeam(SEC, new Point3d(0, y, 0), new Point3d(3000, y, 0), new Vector3d(0, 0, 1)); b.WriteToDb(); return b; }
        // T = newCS * inv(oldCS)
        Matrix3d Rel(Matrix3d oldCs, Matrix3d newCs) { var t = newCs; t.PostMultBy(oldCs.GetInverse()); return t; }
        BoltPattern NewBolt(Beam b, double y)
        {
            var bp = new FinitRectScrewBoltPattern(new Point3d(1500, y, 0), new Point3d(1500, y, 0), new Vector3d(1, 0, 0), new Vector3d(0, 0, 1));
            bp.Nx = 2; bp.Ny = 2; bp.Dx = 60; bp.Dy = 60; bp.ScrewDiameter = 20; bp.WriteToDb();
            bp.Connect(new FilerObject[] { b }, AtomicElement.eAssemblyLocation.kInShop); bp.WriteToDb(); return bp;
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Case(string label, Action body)
            {
                try { T(label); body(); }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            Case("C0_matrixCheck", () =>
            {
                var b = NewBeam(-1000); var old = b.SysCSStart;
                b.SetSysEnd(new Point3d(0, -1000, 3000)); b.WriteToDb();
                var t = Rel(old, b.SysCSStart);
                Log("C0_matrixCheck", $"(3000,-1000,0)->{P(new Point3d(3000, -1000, 0).TransformBy(t))} expect (0,-1000,3000); (1500,-1000,100)->{P(new Point3d(1500, -1000, 100).TransformBy(t))}");
            });
            Case("C1_boltTranslate", () =>
            {
                var b = NewBeam(0); var bp = NewBolt(b, 0); var old = b.SysCSStart;
                bp.GetMidpoints(out Point3d[] m0); double v0 = b.Volume; int h0 = b.NumberOfHoles;
                b.SetSysStart(new Point3d(500, 0, 0)); b.SetSysEnd(new Point3d(3500, 0, 0)); b.WriteToDb();
                var t = Rel(old, b.SysCSStart); T("transform"); bp.TransformBy(t); bp.WriteToDb();
                bp.GetMidpoints(out Point3d[] m1);
                Log("C1_boltTranslate", $"mids {Pts(m0)} -> {Pts(m1)} | holes {h0}->{b.NumberOfHoles} vol {v0:F0}->{b.Volume:F0} conn {Conn(bp)} beam {b.Handle}");
            });
            Case("C2_boltRotate", () =>
            {
                var b = NewBeam(1000); var bp = NewBolt(b, 1000); var old = b.SysCSStart;
                b.SetSysEnd(new Point3d(0, 1000, 3000)); b.WriteToDb();
                var t = Rel(old, b.SysCSStart); bp.TransformBy(t); bp.WriteToDb();
                bp.GetMidpoints(out Point3d[] m1);
                Log("C2_boltRotate", $"mids {Pts(m1)} holes {b.NumberOfHoles} vol {b.Volume:F0} conn {Conn(bp)}");
            });
            Case("C3_boltMoveRefPoint", () =>
            {
                var b = NewBeam(2000); var bp = NewBolt(b, 2000);
                b.SetSysStart(new Point3d(500, 2000, 0)); b.SetSysEnd(new Point3d(3500, 2000, 0)); b.WriteToDb();
                bp.MoveRefPoint(new Vector3d(500, 0, 0)); bp.WriteToDb(); bp.GetMidpoints(out Point3d[] m1);
                Log("C3_boltMoveRefPoint", $"mids {Pts(m1)} holes {b.NumberOfHoles}");
            });
            Case("C4_anchorTranslate", () =>
            {
                var b = NewBeam(3000); var old = b.SysCSStart;
                var ap = new AnchorPattern(new Point3d(1500, 3000, 0), new Vector3d(1, 0, 0), new Vector3d(0, 0, 1));
                ap.Nx = 2; ap.Ny = 2; ap.Dx = 60; ap.Dy = 60; ap.WriteToDb();
                ap.Connect(new FilerObject[] { b }, AtomicElement.eAssemblyLocation.kInShop); ap.WriteToDb();
                ap.GetMidpoints(out Point3d[] m0); double v0 = b.Volume;
                b.SetSysStart(new Point3d(500, 3000, 0)); b.SetSysEnd(new Point3d(3500, 3000, 0)); b.WriteToDb();
                ap.TransformBy(Rel(old, b.SysCSStart)); ap.WriteToDb(); ap.GetMidpoints(out Point3d[] m1);
                Log("C4_anchorTranslate", $"mids {Pts(m0)} -> {Pts(m1)} holes {b.NumberOfHoles} vol {v0:F0}->{b.Volume:F0} conn {Conn(ap)}");
            });
            Case("C5_studTranslate", () =>
            {
                var b = NewBeam(4000); var old = b.SysCSStart;
                var c = new Connector();
                c.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(Matrix2d.kIdentity, 100, 0, 3, 1);
                c.WriteToDb();
                var cs = new Matrix3d(); cs.SetCoordSystem(new Point3d(1500, 4000, 125.7), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                var w = c.Connect(b, cs); c.Diameter = 19; c.Length = 100; c.WriteToDb();
                var o0 = c.GetElementOrigins(); string wh = w?.Handle ?? "-"; string wc0 = w != null ? P(w.GetCenterPoint()) : "-";
                b.SetSysStart(new Point3d(500, 4000, 0)); b.SetSysEnd(new Point3d(3500, 4000, 0)); b.WriteToDb();
                var t = Rel(old, b.SysCSStart); c.TransformBy(t); c.WriteToDb();
                string wc1 = "-";
                if (w != null) { wc1 = P(w.GetCenterPoint()); }
                Log("C5_studTranslate", $"origins {Pts(o0)} -> {Pts(c.GetElementOrigins())} d={c.Diameter} L={c.Length} weld {wh} {wc0}->{wc1} conn {Conn(c)}");
            });
            Case("C6_studRotate", () =>
            {
                var b = NewBeam(5000); var old = b.SysCSStart;
                var c = new Connector();
                c.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(Matrix2d.kIdentity, 100, 0, 3, 1);
                c.WriteToDb();
                var cs = new Matrix3d(); cs.SetCoordSystem(new Point3d(1500, 5000, 125.7), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                var w = c.Connect(b, cs); c.Diameter = 19; c.Length = 100; c.WriteToDb();
                b.SetSysEnd(new Point3d(0, 5000, 3000)); b.WriteToDb();
                var t = Rel(old, b.SysCSStart); c.TransformBy(t); c.WriteToDb();
                string wc1 = "-";
                if (w != null) { wc1 = P(w.GetCenterPoint()); }
                Log("C6_studRotate", $"origins {Pts(c.GetElementOrigins())} weld {wc1}");
            });
            Case("C7_boltTwoParts", () =>
            {
                var b = NewBeam(6000);
                var pl = new Plate(new Plane(new Point3d(1500, 6000 - 10, 0), new Vector3d(0, 1, 0)), new[] { new Point3d(1400, 6000 - 10, -100), new Point3d(1600, 6000 - 10, -100), new Point3d(1600, 6000 - 10, 100), new Point3d(1400, 6000 - 10, 100) }, 10);
                pl.WriteToDb();
                var bp = new FinitRectScrewBoltPattern(new Point3d(1500, 6000, 0), new Point3d(1500, 6000, 0), new Vector3d(1, 0, 0), new Vector3d(0, 0, 1));
                bp.Nx = 2; bp.Ny = 2; bp.Dx = 60; bp.Dy = 60; bp.ScrewDiameter = 20; bp.WriteToDb();
                bp.Connect(new FilerObject[] { b, pl }, AtomicElement.eAssemblyLocation.kInShop); bp.WriteToDb();
                Log("C7_boltTwoParts", $"conn {Conn(bp)} beam {b.Handle} plate {pl.Handle} plateHoles {pl.NumberOfHoles}");
            });
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Phase 3.8 probe: modify existing plates. SetPolygonContour / Thickness: handle kept, features (vertex cut,
    /// polycut, hole) after the change, bolts, restore exactness, non-planar / off-plane contour, zero / negative thickness.</summary>
    public static object PlateModProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        string P(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        string C(Plate pl) { pl.GetBaseContourPolygon(0, out Point3d[] c); return string.Join(" ", c.Select(P)); }
        string D(Plate pl) => $"h={pl.Handle} t={pl.Thickness:F1} vol={pl.Volume:F1} holes={pl.NumberOfHoles} feats={pl.GetFeatures(false).Count()} contour={C(pl)}";
        Plate NewPlate(double y, double t = 20)
        {
            var pts = new[] { new Point3d(0, y, 0), new Point3d(400, y, 0), new Point3d(400, y + 400, 0), new Point3d(0, y + 400, 0) };
            var pl = new Plate(new Plane(pts[0], new Vector3d(0, 0, 1)), pts, t); pl.WriteToDb(); return pl;
        }
        PlateContourNotch Notch(Plate pl, Point3d[] w)
        {
            var n = new Vector3d(0, 0, 1);
            var line = new Polyline3d(w, new double[w.Length], true, n, false, 1e-6, false, false);
            var f = new PlateContourNotch(pl, 0, line, n, new Vector3d(1, 0, 0));
            pl.AddFeature(f); pl.WriteToDb(); f.WriteToDb(); return f;
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Case(string label, Action body)
            {
                try { T(label); body(); }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            Case("P1_contour", () =>
            {
                var pl = NewPlate(0); string a = D(pl); double v0 = pl.Volume;
                pl.SetPolygonContour(new[] { new Point3d(0, 0, 0), new Point3d(600, 0, 0), new Point3d(600, 300, 0), new Point3d(300, 500, 0), new Point3d(0, 300, 0) }); pl.WriteToDb();
                string mid = D(pl);
                pl.SetPolygonContour(new[] { new Point3d(0, 0, 0), new Point3d(400, 0, 0), new Point3d(400, 400, 0), new Point3d(0, 400, 0) }); pl.WriteToDb();
                Log("P1_contour", $"before {a} | 5-gon {mid} | restored {D(pl)} dVol {pl.Volume - v0:E2}");
            });
            Case("P2_thickness", () =>
            {
                var pl = NewPlate(1000); string a = D(pl);
                pl.Thickness = 35; pl.WriteToDb(); string mid = D(pl);
                Exception e0 = null; try { pl.Thickness = 0; pl.WriteToDb(); } catch (Exception ex) { e0 = ex; }
                string z = D(pl);
                Exception en = null; try { pl.Thickness = -5; pl.WriteToDb(); } catch (Exception ex) { en = ex; }
                Log("P2_thickness", $"before {a} | t35 {mid} | t0 err={e0?.Message ?? "none"} {z} | t-5 err={en?.Message ?? "none"} {D(pl)} | Portioning {pl.Portioning}");
            });
            Case("P3_withFeatures", () =>
            {
                var pl = NewPlate(2000);
                var vc = new PlateFeatVertFillet(0, (short)2, 30.0, 30.0); pl.AddFeature(vc); pl.WriteToDb(); vc.WriteToDb();
                var hl = Notch(pl, new[] { new Point3d(180, 2180, 0), new Point3d(220, 2180, 0), new Point3d(220, 2220, 0), new Point3d(180, 2220, 0) });
                string a = D(pl); double v0 = pl.Volume;
                pl.SetPolygonContour(new[] { new Point3d(0, 2000, 0), new Point3d(600, 2000, 0), new Point3d(600, 2400, 0), new Point3d(0, 2400, 0) }); pl.WriteToDb();
                string mid = D(pl);
                pl.SetPolygonContour(new[] { new Point3d(0, 2000, 0), new Point3d(400, 2000, 0), new Point3d(400, 2400, 0), new Point3d(0, 2400, 0) }); pl.WriteToDb();
                Log("P3_withFeatures", $"before {a} | wider {mid} | restored {D(pl)} dVol {pl.Volume - v0:E2}");
            });
            Case("P4_withBolts", () =>
            {
                var pl = NewPlate(3000);
                var bp = new FinitRectScrewBoltPattern(new Point3d(300, 3200, 0), new Point3d(300, 3200, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                bp.Nx = 2; bp.Ny = 2; bp.Dx = 60; bp.Dy = 60; bp.ScrewDiameter = 20; bp.WriteToDb();
                bp.Connect(new FilerObject[] { pl }, AtomicElement.eAssemblyLocation.kInShop); bp.WriteToDb();
                string a = D(pl);
                pl.SetPolygonContour(new[] { new Point3d(0, 3000, 0), new Point3d(200, 3000, 0), new Point3d(200, 3400, 0), new Point3d(0, 3400, 0) }); pl.WriteToDb();
                bp.GetMidpoints(out Point3d[] m);
                Log("P4_withBolts", $"before {a} | shrunk (bolts now off) {D(pl)} | bolt mids {string.Join(" ", m.Select(P))}");
            });
            Case("P5_offPlane", () =>
            {
                var pl = NewPlate(4000);
                pl.SetPolygonContour(new[] { new Point3d(0, 4000, 100), new Point3d(400, 4000, 100), new Point3d(400, 4400, 100), new Point3d(0, 4400, 100) }); pl.WriteToDb();
                string a = D(pl);
                pl.SetPolygonContour(new[] { new Point3d(0, 4000, 0), new Point3d(400, 4000, 0), new Point3d(400, 4400, 300), new Point3d(0, 4400, 0) }); pl.WriteToDb();
                Log("P5_offPlane", $"parallel z100: {a} | nonplanar: {D(pl)}");
            });
            Case("P6_selfIntersect", () =>
            {
                var pl = NewPlate(5000);
                pl.SetPolygonContour(new[] { new Point3d(0, 5000, 0), new Point3d(400, 5400, 0), new Point3d(400, 5000, 0), new Point3d(0, 5400, 0) }); pl.WriteToDb();
                Log("P6_selfIntersect", D(pl));
            });
            Case("P7_withPolycut", () =>
            {
                var pl = NewPlate(6000);
                Notch(pl, new[] { new Point3d(350, 6350, 0), new Point3d(450, 6350, 0), new Point3d(450, 6450, 0), new Point3d(350, 6450, 0) });
                string a = D(pl);
                pl.SetPolygonContour(new[] { new Point3d(0, 6000, 0), new Point3d(300, 6000, 0), new Point3d(300, 6300, 0), new Point3d(0, 6300, 0) }); pl.WriteToDb();
                Log("P7_withPolycut", $"corner cut before {a} | shrunk away from cut {D(pl)}");
            });
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Range-check probe: does a line along the connector direction hit the part body? kNormal vs kDetailed,
    /// diagonal beam (bounding-box loophole), cope, interior plate opening, flange edge.</summary>
    public static object Footprint2Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        string P(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        var ctxT = typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext);
        Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext Ctx(string n) => (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(ctxT, n);
        string Hit(AtomicElement part, Point3d at, Vector3d dir)
        {
            var res = new List<string>();
            foreach (var cn in new[] { "kNormal", "kDetailed" })
            {
                try
                {
                    var body = part.GetModeler(Ctx(cn));
                    bool ok = body.IntersectWith(new Line3d(at, dir), out Point3d[] hits);
                    bool inside = false; try { inside = body.Contains(at); } catch (Exception ex) { T("contains " + ex.Message); }
                    res.Add($"{cn}: ok={ok} n={hits?.Length ?? -1} [{string.Join(" ", (hits ?? Array.Empty<Point3d>()).Select(P))}] contains={inside}");
                }
                catch (Exception ex) { res.Add($"{cn}: ERR {(ex.InnerException ?? ex).Message}"); }
            }
            return string.Join(" | ", res);
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Case(string label, Action body)
            {
                try { T(label); body(); }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            StraightBeam b0 = null, bd = null, bc = null; Plate pl = null;
            Case("setup", () =>
            {
                b0 = new StraightBeam(SEC, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1)); b0.WriteToDb();
                bd = new StraightBeam(SEC, new Point3d(0, 1000, 0), new Point3d(3000, 4000, 0), new Vector3d(0, 0, 1)); bd.WriteToDb();
                bc = new StraightBeam(SEC, new Point3d(0, 6000, 0), new Point3d(3000, 6000, 0), new Vector3d(0, 0, 1)); bc.WriteToDb();
                var cp = new BeamNotch2Ortho((dynamic)Enum.Parse(typeof(BeamNotch).GetProperty("End")!.PropertyType, "kStart"), (dynamic)Enum.Parse(typeof(BeamNotch).GetProperty("Side")!.PropertyType, "kUpper"), 200, 50);
                bc.AddFeature(cp); bc.WriteToDb(); cp.WriteToDb();
                var pts = new[] { new Point3d(0, 8000, 0), new Point3d(400, 8000, 0), new Point3d(400, 8400, 0), new Point3d(0, 8400, 0) };
                pl = new Plate(new Plane(pts[0], new Vector3d(0, 0, 1)), pts, 20); pl.WriteToDb();
                var w = new[] { new Point3d(150, 8150, 0), new Point3d(250, 8150, 0), new Point3d(250, 8250, 0), new Point3d(150, 8250, 0) };
                var n = new Vector3d(0, 0, 1);
                var f = new PlateContourNotch(pl, 0, new Polyline3d(w, new double[w.Length], true, n, false, 1e-6, false, false), n, new Vector3d(1, 0, 0));
                pl.AddFeature(f); pl.WriteToDb(); f.WriteToDb();
                Log("setup", $"b0 {b0.Handle} bd {bd.Handle} bc {bc.Handle} vol {bc.Volume:F0} plate {pl.Handle} vol {pl.Volume:F0}");
            });
            var Y = new Vector3d(0, 1, 0); var Z = new Vector3d(0, 0, 1);
            Case("A_web_hit", () => Log("A_web_hit", Hit(b0, new Point3d(1500, 0, 0), Y)));
            Case("B_above_beam", () => Log("B_above_beam", Hit(b0, new Point3d(1500, 0, 300), Y)));
            Case("C_flange_y60", () => Log("C_flange_y60", Hit(b0, new Point3d(1500, 60, 0), Z)));
            Case("D_beside_y100", () => Log("D_beside_y100", Hit(b0, new Point3d(1500, 100, 0), Z)));
            Case("E_diag_off_in_bbox", () => Log("E_diag_off_in_bbox", Hit(bd, new Point3d(2500, 1500, 0), Z)));
            Case("F_diag_on", () => Log("F_diag_on", Hit(bd, new Point3d(1500, 2500, 0), Z)));
            Case("G_cope_zone", () => Log("G_cope_zone", Hit(bc, new Point3d(50, 6000, 110), Y)));
            Case("H_cope_below", () => Log("H_cope_below", Hit(bc, new Point3d(50, 6000, -50), Y)));
            Case("I_plate_opening", () => Log("I_plate_opening", Hit(pl, new Point3d(200, 8200, 10), Z)));
            Case("J_plate_solid", () => Log("J_plate_solid", Hit(pl, new Point3d(50, 8050, 10), Z)));
            Case("K_plate_off", () => Log("K_plate_off", Hit(pl, new Point3d(500, 8200, 10), Z)));
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Weld range probe: ModelerBody.ClosestPointTo distance for points on / near / inside / off parts,
    /// diagonal beam bbox, plate opening, cope; also where AS puts weld points that existing tests accept.</summary>
    public static object WeldFootprintProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        string P(Point3d q) => $"({q.x:F1},{q.y:F1},{q.z:F1})";
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string D(AtomicElement part, Point3d q)
        {
            try
            {
                var b = part.GetModeler(ctx); var c = b.ClosestPointTo(q); bool ins = false; try { ins = b.Contains(q); } catch { }
                return $"closest {P(c)} dist {q.DistanceTo(c):F2} contains={ins}";
            }
            catch (Exception ex) { return "ERR " + (ex.InnerException ?? ex).Message; }
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Case(string label, Action body)
            {
                try { T(label); body(); }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            StraightBeam b0 = null, bd = null; Plate pl = null;
            Case("setup", () =>
            {
                b0 = new StraightBeam(SEC, new Point3d(0, 0, 0), new Point3d(3000, 0, 0), new Vector3d(0, 0, 1)); b0.WriteToDb();
                bd = new StraightBeam(SEC, new Point3d(0, 1000, 0), new Point3d(3000, 4000, 0), new Vector3d(0, 0, 1)); bd.WriteToDb();
                var pts = new[] { new Point3d(0, 8000, 0), new Point3d(400, 8000, 0), new Point3d(400, 8400, 0), new Point3d(0, 8400, 0) };
                pl = new Plate(new Plane(pts[0], new Vector3d(0, 0, 1)), pts, 20); pl.WriteToDb();
                var w = new[] { new Point3d(150, 8150, 0), new Point3d(250, 8150, 0), new Point3d(250, 8250, 0), new Point3d(150, 8250, 0) };
                var n = new Vector3d(0, 0, 1);
                var f = new PlateContourNotch(pl, 0, new Polyline3d(w, new double[w.Length], true, n, false, 1e-6, false, false), n, new Vector3d(1, 0, 0));
                pl.AddFeature(f); pl.WriteToDb(); f.WriteToDb();
                Log("setup", $"b0 {b0.Handle} bd {bd.Handle} pl {pl.Handle}");
            });
            Case("A_flange_top", () => Log("A_flange_top", D(b0, new Point3d(1500, 0, 125.7))));
            Case("B_flange_top_+0.5", () => Log("B_flange_top_+0.5", D(b0, new Point3d(1500, 0, 126.2))));
            Case("C_above_5mm", () => Log("C_above_5mm", D(b0, new Point3d(1500, 0, 130.7))));
            Case("D_inside_web", () => Log("D_inside_web", D(b0, new Point3d(1500, 0, 0))));
            Case("E_beside_flange_bbox", () => Log("E_beside_flange_bbox", D(b0, new Point3d(1500, 70, 0))));
            Case("F_end_face", () => Log("F_end_face", D(b0, new Point3d(3000, 0, 0))));
            Case("G_diag_bbox_off", () => Log("G_diag_bbox_off", D(bd, new Point3d(2500, 1500, 0))));
            Case("H_diag_on_top", () => Log("H_diag_on_top", D(bd, new Point3d(1500, 2500, 125.7))));
            Case("I_plate_opening_mid", () => Log("I_plate_opening_mid", D(pl, new Point3d(200, 8200, 20))));
            Case("J_plate_opening_edge", () => Log("J_plate_opening_edge", D(pl, new Point3d(150, 8200, 20))));
            Case("K_plate_top", () => Log("K_plate_top", D(pl, new Point3d(50, 8050, 20))));
            Case("L_plate_edge_side", () => Log("L_plate_edge_side", D(pl, new Point3d(400, 8200, 10))));
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Unexplained readings probe: (A) PlateContourNotch removes a few mm3 more than the polygon area x thickness;
    /// vary vertex count, size, thickness, read all notch properties. (B) BentBeam GetLength vs SysLength: radius,
    /// angle, GetLength per body context, saw info, length deltas, for several radii and orientations.</summary>
    public static object Oddities3Probe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        const string SEC = "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31";
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        string Props(object f)
        {
            var sb = new List<string>();
            foreach (var pi in f.GetType().GetProperties())
            {
                if (!pi.CanRead || pi.GetIndexParameters().Length > 0) continue;
                if (pi.Name is "Handle" or "ObjectId" or "IsKindOf") continue;
                try { var v = pi.GetValue(f); if (v is double or int or bool or Enum or string) sb.Add($"{pi.Name}={v}"); } catch { }
            }
            return string.Join(" ", sb);
        }
        double y = 0;
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Case(string label, Action body)
            {
                try { T(label); body(); }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ":" + (ex.InnerException ?? ex).Message); }
            }
            // ---- A: notch overcut
            void Notch(string label, double t, (double x, double y)[] poly, bool props = false)
            {
                Case(label, () =>
                {
                    y += 1000;
                    var pts = new[] { new Point3d(0, y, 0), new Point3d(600, y, 0), new Point3d(600, y + 600, 0), new Point3d(0, y + 600, 0) };
                    var pl = new Plate(new Plane(pts[0], new Vector3d(0, 0, 1)), pts, t); pl.WriteToDb();
                    double v0 = pl.Volume;
                    var w = poly.Select(q => new Point3d(q.x, y + q.y, 0)).ToArray();
                    double area = 0, per = 0;
                    for (int i = 0; i < poly.Length; i++) { var a = poly[i]; var b = poly[(i + 1) % poly.Length]; area += a.x * b.y - b.x * a.y; per += Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y)); }
                    area = Math.Abs(area) / 2;
                    var n = new Vector3d(0, 0, 1);
                    var f = new PlateContourNotch(pl, 0, new Polyline3d(w, new double[w.Length], true, n, false, 1e-6, false, false), n, new Vector3d(1, 0, 0));
                    pl.AddFeature(f); pl.WriteToDb(); f.WriteToDb();
                    double rem = v0 - pl.Volume, extra = rem - area * t;
                    var dvol = 0.0; try { var b = pl.GetModeler((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kDetailed")); dvol = v0 - b.Volume; } catch { }
                    Log(label, $"t={t} n={poly.Length} area={area} per={per:F1} removed={rem:F3} extra={extra:F3} extra/(per*t)={extra / (per * t):E3} extra/t={extra / t:F4} extra/n={extra / poly.Length:F3} detailedRemoved={dvol:F3}" + (props ? " | " + Props(f) : ""));
                });
            }
            (double, double)[] Sq(double x0, double y0, double a) => new[] { (x0, y0), (x0 + a, y0), (x0 + a, y0 + a), (x0, y0 + a) };
            Notch("A1_sq100_t20", 20, Sq(250, 250, 100), true);
            Notch("A2_sq100_t10", 10, Sq(250, 250, 100));
            Notch("A3_sq100_t40", 40, Sq(250, 250, 100));
            Notch("A4_sq200_t20", 20, Sq(200, 200, 200));
            Notch("A5_sq50_t20", 20, Sq(275, 275, 50));
            Notch("A6_tri_t20", 20, new[] { (250.0, 250.0), (350.0, 250.0), (300.0, 350.0) });
            Notch("A7_L6_t20", 20, new[] { (200.0, 200.0), (400.0, 200.0), (400.0, 260.0), (260.0, 260.0), (260.0, 400.0), (200.0, 400.0) });
            Notch("A8_rect_200x50_t20", 20, new[] { (200.0, 275.0), (400.0, 275.0), (400.0, 325.0), (200.0, 325.0) });
            Notch("A9_edge_cross_t20", 20, new[] { (500.0, 250.0), (700.0, 250.0), (700.0, 350.0), (500.0, 350.0) });
            Notch("A10_oct_t20", 20, Enumerable.Range(0, 8).Select(k => (300 + 100 * Math.Cos(k * Math.PI / 4), 300 + 100 * Math.Sin(k * Math.PI / 4))).ToArray());
            // ---- B: bent beam length
            void Bent(string label, Point3d a, Point3d m, Point3d e, Vector3d vref)
            {
                Case(label, () =>
                {
                    var b = new BentBeam(SEC, vref, a, m, e); b.WriteToDb();
                    b.Get3dSystemlineArc(out CircArc3d arc, true);
                    double R = arc.Radius, sys = b.SysLength, ang = sys / R;
                    var res = new List<string> { $"R={R:F1} sys={sys:F2} angle={ang * 180 / Math.PI:F2}deg GetLength()={b.GetLength():F2} effR={b.GetLength() / ang:F1} effR-R={b.GetLength() / ang - R:F2}" };
                    foreach (var cn in new[] { "kNormal", "kDetailed", "kHull", "kUnNotched", "kExactDetailing" })
                        try { res.Add($"{cn}={b.GetLength((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), cn)):F2}"); } catch (Exception ex) { res.Add(cn + " ERR"); }
                    try { b.GetLengthOffset(out double s0, out double e0); res.Add($"lenOffset {s0:F2}/{e0:F2}"); } catch { }
                    try { b.GetBodyLengthDeltas(out double d0, out double d1); res.Add($"bodyDeltas {d0:F2}/{d1:F2}"); } catch { }
                    try { b.GetSawInformation(out double saw, out double f1, out double w1, out double f2, out double w2); res.Add($"saw {saw:F2}"); } catch (Exception ex) { res.Add("saw ERR " + ex.Message); }
                    try
                    {
                        var v = b.GetModeler((Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal")).Vertices;
                        var c = arc.Center; var nrm = arc.Normal;
                        double rmin = double.MaxValue, rmax = 0;
                        foreach (var q in v) { var d = new Vector3d(q.x - c.x, q.y - c.y, q.z - c.z); var inPlane = d - nrm * d.DotProduct(nrm); var r = inPlane.GetLength(); rmin = Math.Min(rmin, r); rmax = Math.Max(rmax, r); }
                        res.Add($"bodyRadius {rmin:F1}..{rmax:F1} outerArc={rmax * ang:F2} innerArc={rmin * ang:F2}");
                    }
                    catch (Exception ex) { res.Add("body ERR " + ex.Message); }
                    res.Add($"vol={b.Volume:F0} vol/area(3918.12)={b.Volume / 3918.12:F2}");
                    Log(label, string.Join(" | ", res));
                });
            }
            Bent("B1_extract_case", new Point3d(0, 20000, 0), new Point3d(1500, 20600, 0), new Point3d(3000, 20000, 0), new Vector3d(0, 0, 1));
            Bent("B2_flatter", new Point3d(0, 22000, 0), new Point3d(1500, 22200, 0), new Point3d(3000, 22000, 0), new Vector3d(0, 0, 1));
            Bent("B3_tighter", new Point3d(0, 24000, 0), new Point3d(1500, 25200, 0), new Point3d(3000, 24000, 0), new Vector3d(0, 0, 1));
            Bent("B4_vertical_arc", new Point3d(0, 26000, 0), new Point3d(1500, 26000, 600), new Point3d(3000, 26000, 0), new Vector3d(0, 1, 0));
            Bent("B5_semicircle", new Point3d(0, 28000, 0), new Point3d(1500, 29500, 0), new Point3d(3000, 28000, 0), new Vector3d(0, 0, 1));
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>INT template section difference (Phase 0.2): create beams with the template default and with explicit
    /// HEA100 / UB254 strings, read the section back immediately; read mode lists every beam's section (after reopen).</summary>
    public static object IntSectionProbe(bool create)
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new List<string>();
        string Def(string cls) { try { var d = Autodesk.AdvanceSteel.Profiles.ProfilesManager.GetProfTypeAsDefault(cls); return d == null ? "null" : d.Name; } catch (Exception ex) { return "ERR " + ex.Message; } }
        o.Add("doc=" + doc.Name + " default B=" + Def("B") + " | default I=" + Def("I"));
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            if (create)
            {
                var secs = new[] { ("default", Def("B")), ("HEA100", "HEA nach DIN#@\u00a7@#HEA100"), ("UB254", "Universal Beam BS EN10210-2 1990#@\u00a7@#UB254X146X31"), ("bogus", "Nonexistent#@\u00a7@#XYZ1") };
                int k = 0;
                foreach (var (lab, sec) in secs)
                {
                    try
                    {
                        var b = new StraightBeam(sec, new Point3d(0, 50000 + k * 1000, 0), new Point3d(3000, 50000 + k * 1000, 0), new Vector3d(0, 0, 1));
                        var id = b.WriteToDb();
                        o.Add($"CREATE {lab} in='{sec}' handle={b.Handle} idNull={id.IsNull()} type='{b.ProfSectionType}' name='{b.ProfSectionName}' vol={b.Volume:F0}");
                    }
                    catch (Exception ex) { o.Add($"CREATE {lab} ERR {(ex.InnerException ?? ex).Message}"); }
                    k++;
                }
                access.Commit();
            }
            else
            {
                DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
                foreach (var id in ids)
                {
                    var fo = DatabaseManager.Open(id, Autodesk.AdvanceSteel.CADAccess.FilerObject.eOpenMode.kNormal);
                    if (fo is Beam b) o.Add($"READ handle={b.Handle} y={b.GetPointAtStart().y:F0} type='{b.ProfSectionType}' name='{b.ProfSectionName}' vol={b.Volume:F0}");
                }
            }
        }
        System.IO.File.WriteAllLines(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt"), o);
        return o;
    }

    /// <summary>Anchor / shear stud size + standard probe: defaults; ScrewDiameter / ScrewLength / Standard / Grade set
    /// before vs after Connect; bogus standard / diameter; read part name, body extent along the anchor axis, hole diameter.</summary>
    public static object ConnDefProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        var trace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asll_probe_trace.txt");
        System.IO.File.WriteAllText(trace, "start" + Environment.NewLine);
        void Log(string k, string v) { o[k] = v; System.IO.File.AppendAllText(trace, k + " = " + v + Environment.NewLine); }
        void T(string m) => System.IO.File.AppendAllText(trace, "  .. " + m + Environment.NewLine);
        var body = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string Z(AtomicElement e) { try { var v = e.GetModeler(body).Vertices; return $"z {v.Min(q => q.z):F1}..{v.Max(q => q.z):F1}"; } catch (Exception ex) { return "zERR " + ex.Message; } }
        string A(AnchorPattern a) { string pn; try { pn = a.AnchorPartName; } catch { pn = "?"; } return $"d={a.ScrewDiameter} L={a.ScrewLength} std='{a.Standard}' grade='{a.Grade}' part='{pn}' unfolded={a.AnchorUnfoldedLength} {Z(a)}"; }
        string S(Connector c) => $"d={c.Diameter} L={c.Length} std='{c.Standard}' grade='{c.Grade}' n={c.GetElementOrigins().Length} {Z(c)}";
        string Holes(Plate pl) { return "holes=" + pl.NumberOfHoles; }
        double y = 60000;
        Plate NewPlate()
        {
            y += 1000;
            var pts = new[] { new Point3d(0, y, 0), new Point3d(400, y, 0), new Point3d(400, y + 400, 0), new Point3d(0, y + 400, 0) };
            var pl = new Plate(new Plane(pts[0], new Vector3d(0, 0, 1)), pts, 20); pl.WriteToDb(); return pl;
        }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            void Anchor(string label, Action<AnchorPattern> before, Action<AnchorPattern> after)
            {
                try
                {
                    T(label);
                    var pl = NewPlate();
                    var p = new AnchorPattern(new Point3d(200, y + 200, 0), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                    p.Nx = 2; p.Ny = 2; p.Dx = 200; p.Dy = 200;
                    string b0 = "";
                    if (before != null) { try { before(p); b0 = "setBefore ok"; } catch (Exception ex) { b0 = "setBefore ERR " + (ex.InnerException ?? ex).Message; } }
                    if (p.WriteToDb() is not { } oid || oid.IsNull()) { Log(label, "WriteToDb null " + b0); return; }
                    p.Connect(new FilerObject[] { pl }, AtomicElement.eAssemblyLocation.kOnSite);
                    p.WriteToDb(); pl.WriteToDb();
                    string mid = A(p);
                    string a0 = "";
                    if (after != null) { try { after(p); p.WriteToDb(); a0 = "setAfter ok"; } catch (Exception ex) { a0 = "setAfter ERR " + (ex.InnerException ?? ex).Message; } }
                    Log(label, $"{b0} | afterConnect: {mid} | {a0} | final: {A(p)} plate {Holes(pl)}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message); }
            }
            Anchor("A0_default", null, null);
            Anchor("A1_before_d24_L400", p => { p.ScrewDiameter = 24; p.ScrewLength = 400; }, null);
            Anchor("A2_after_d24_L400", null, p => { p.ScrewDiameter = 24; p.ScrewLength = 400; });
            Anchor("A3_after_L500_only", null, p => { p.ScrewLength = 500; });
            Anchor("A4_after_d17_bogus", null, p => { p.ScrewDiameter = 17; });
            Anchor("A5_after_std_bogus", null, p => { p.Standard = "NO SUCH STANDARD"; });
            Anchor("A6_after_grade_bogus", null, p => { p.Grade = "99.9"; });
            Anchor("A7_after_grade_8.8", null, p => { p.Grade = "8.8"; });
            Anchor("A8_after_d30", null, p => { p.ScrewDiameter = 30; });
            void Stud(string label, Action<Connector> after)
            {
                try
                {
                    T(label);
                    var pl = NewPlate();
                    var c = new Connector();
                    c.Arranger = new Autodesk.AdvanceSteel.Arrangement.RectangularArranger(Matrix2d.kIdentity, 100, 100, 2, 2);
                    if (c.WriteToDb() is not { } oid || oid.IsNull()) { Log(label, "WriteToDb null"); return; }
                    var cs = new Matrix3d();
                    cs.SetCoordSystem(new Point3d(200, y + 200, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0), new Vector3d(0, 0, 1));
                    var weld = c.Connect(pl, cs);
                    if (weld != null) weld.WriteToDb();
                    c.Diameter = 19; c.Length = 100;
                    c.WriteToDb();
                    string mid = S(c);
                    string a0 = "";
                    if (after != null) { try { after(c); c.WriteToDb(); a0 = "setAfter ok"; } catch (Exception ex) { a0 = "setAfter ERR " + (ex.InnerException ?? ex).Message; } }
                    Log(label, $"afterConnect: {mid} | {a0} | final: {S(c)}");
                }
                catch (Exception ex) { Log(label, "ERR " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message); }
            }
            Stud("S0_default", null);
            Stud("S1_std_bogus", c => c.Standard = "NO SUCH STANDARD");
            Stud("S2_grade_bogus", c => c.Grade = "99.9");
            Stud("S3_d_bogus_17", c => c.Diameter = 17);
            T("commit"); access.Commit();
        }
        Log("done", "");
        return o;
    }

    /// <summary>Phase 4.10b probe: how to rotate the section of straight / bent / poly beams (Angle setter, SetXRotation).</summary>
    public static object AngleProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        const string SEC = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        string Box(Beam b) { var v = b.GetModeler(ctx).Vertices.ToArray(); return $"x[{v.Min(p => p.x):F1},{v.Max(p => p.x):F1}] y[{v.Min(p => p.y):F1},{v.Max(p => p.y):F1}] z[{v.Min(p => p.z):F1},{v.Max(p => p.z):F1}] vol={b.Volume:F0} Angle={b.Angle:F4}"; }
        Beam Make(string kind, double y0) => kind switch
        {
            "straight" => new StraightBeam(SEC, new Point3d(0, y0, 0), new Point3d(3000, y0, 0), new Vector3d(0, 0, 1)),
            "bent" => new BentBeam(SEC, new Vector3d(0, 0, 1), new Point3d(0, y0, 0), new Point3d(1500, y0 + 500, 0), new Point3d(3000, y0, 0)),
            _ => new PolyBeam(SEC, new Polyline3d(new[] { new Point3d(0, y0, 0), new Point3d(1500, y0, 0), new Point3d(1500, y0 + 1500, 0) }, new double[3], false, new Vector3d(0, 0, 1), false, 1e-6, false, false), new Vector3d(0, 0, 1)),
        };
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var kind in new[] { "straight", "bent", "poly" })
                foreach (var mode in new[] { "none", "angleRad90", "angleDeg90", "setX90", "angleRad45" })
                {
                    double y0 = row++ * 4000.0;
                    try
                    {
                        var b = Make(kind, y0); b.WriteToDb();
                        string before = Box(b), rc = "";
                        switch (mode)
                        {
                            case "angleRad90": b.Angle = Math.PI / 2; break;
                            case "angleDeg90": b.Angle = 90; break;
                            case "setX90": rc = b.SetXRotation(90).ToString(); break;
                            case "angleRad45": b.Angle = Math.PI / 4; break;
                        }
                        b.WriteToDb();
                        o[$"{kind}.{mode}"] = $"before {before} | after {Box(b)} rc={rc}";
                    }
                    catch (Exception ex) { o[$"{kind}.{mode}"] = "ERR " + ex.Message; }
                }
            access.DiscardAllChanges();
        }
        return o;
    }

    /// <summary>Phase 4.12 probe: which setters really change existing bolts / anchors / welds (read back + hole counts + volume).</summary>
    public static object ConnModProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        void T(string k, Func<object> f) { try { o[k] = Convert.ToString(f()); } catch (Exception ex) { o[k] = "ERR " + ex.GetType().Name + ": " + ex.Message; } }
        Plate Pl(double z, double t) { var pl = new Plate(new Plane(new Point3d(0, 0, z), new Vector3d(0, 0, 1)), new[] { new Point3d(0, 0, z), new Point3d(600, 0, z), new Point3d(600, 400, z), new Point3d(0, 400, z) }, t); pl.WriteToDb(); return pl; }
        string Bolt(ScrewBoltPattern b) { b.GetMidpoints(out Point3d[] m); return $"dia={b.ScrewDiameter} len={b.ScrewLength:F1} std={b.Standard} grade={b.Grade} asm={b.BoltAssembly} tol={b.HoleTolerance} n={(m?.Length ?? 0)} mids={string.Join(";", (m ?? Array.Empty<Point3d>()).Take(6).Select(q => $"{q.x:F0},{q.y:F0}"))}"; }
        string Holes(params AtomicElement[] e) => string.Join("/", e.Select(x => x.NumberOfHoles));
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            // rect bolts through two plates
            var a = Pl(0, 20); var b = Pl(20, 20);
            var rb = new FinitRectScrewBoltPattern(new Point3d(200, 150, 40), new Point3d(400, 250, 40), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
            rb.Nx = 3; rb.Ny = 2; rb.Dx = 100; rb.Dy = 100; rb.ScrewDiameter = 20; rb.WriteToDb();
            rb.Connect(new FilerObject[] { a, b }, AtomicElement.eAssemblyLocation.kInShop); rb.WriteToDb(); a.WriteToDb(); b.WriteToDb();
            T("rect.0", () => Bolt(rb) + " holes " + Holes(a, b) + $" Wx={rb.Wx} Wy={rb.Wy} Len={rb.Length} H={rb.Height} Nx={rb.Nx} Ny={rb.Ny} Dx={rb.Dx} Dy={rb.Dy}");
            T("rect.dia24", () => { rb.ScrewDiameter = 24; rb.WriteToDb(); a.WriteToDb(); return Bolt(rb) + " holes " + Holes(a, b); });
            T("rect.dia99", () => { rb.ScrewDiameter = 99; rb.WriteToDb(); return Bolt(rb); });
            T("rect.dia24back", () => { rb.ScrewDiameter = 24; rb.WriteToDb(); return Bolt(rb); });
            T("rect.std_bad", () => { rb.Standard = "NO SUCH STD"; rb.WriteToDb(); return Bolt(rb); });
            T("rect.grade_bad", () => { rb.Grade = "99.9"; rb.WriteToDb(); return Bolt(rb); });
            T("rect.grade10.9", () => { rb.Grade = "10.9"; rb.WriteToDb(); return Bolt(rb); });
            T("rect.asm", () => { var old = rb.BoltAssembly; rb.BoltAssembly = "NoSuchSet"; rb.WriteToDb(); return "was " + old + " -> " + Bolt(rb); });
            T("rect.tol3", () => { rb.HoleTolerance = 3; rb.WriteToDb(); return Bolt(rb); });
            T("rect.Nx4", () => { rb.Nx = 4; rb.WriteToDb(); a.WriteToDb(); b.WriteToDb(); return Bolt(rb) + " holes " + Holes(a, b) + $" Nx={rb.Nx} Len={rb.Length}"; });
            T("rect.Dx50", () => { rb.Dx = 50; rb.WriteToDb(); a.WriteToDb(); return Bolt(rb) + " holes " + Holes(a, b) + $" Dx={rb.Dx} Len={rb.Length}"; });
            T("rect.Wx", () => { rb.Wx = 30; rb.WriteToDb(); return Bolt(rb) + $" Wx={rb.Wx}"; });
            T("rect.Nx40_offplate", () => { rb.Nx = 40; rb.Dx = 100; rb.WriteToDb(); a.WriteToDb(); return Bolt(rb) + " holes " + Holes(a, b); });
            T("rect.std_list", () => { var t = typeof(ScrewBoltPattern).Assembly.GetTypes().Where(x => x.Name.Contains("Bolt") && x.Name.Contains("Utils")).Select(x => x.FullName); return string.Join(",", t); });
            // circle bolts
            var c1 = Pl(200, 20);
            var cb = new CircleScrewBoltPattern(new Point3d(300, 200, 220), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); cb.NumberOfScrews = 6; cb.Radius = 100; cb.ScrewDiameter = 20; cb.WriteToDb();
            cb.Connect(new FilerObject[] { c1 }, AtomicElement.eAssemblyLocation.kInShop); cb.WriteToDb(); c1.WriteToDb();
            T("circ.0", () => Bolt(cb) + " holes " + Holes(c1) + $" N={cb.NumberOfScrews} R={cb.Radius}");
            T("circ.N8R150", () => { cb.NumberOfScrews = 8; cb.Radius = 150; cb.WriteToDb(); c1.WriteToDb(); return Bolt(cb) + " holes " + Holes(c1) + $" N={cb.NumberOfScrews} R={cb.Radius}"; });
            T("circ.N0", () => { cb.NumberOfScrews = 0; cb.WriteToDb(); return $"N={cb.NumberOfScrews} " + Bolt(cb); });
            // anchor
            var bp = Pl(400, 30);
            var an = new AnchorPattern(new Point3d(300, 200, 430), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); an.WriteToDb();
            an.Connect(new FilerObject[] { bp }, AtomicElement.eAssemblyLocation.kOnSite); an.WriteToDb(); bp.WriteToDb();
            T("anch.0", () => Bolt(an) + " holes " + Holes(bp) + $" Nx={an.Nx} Ny={an.Ny} Dx={an.Dx} Dy={an.Dy} Arr={an.ArrangerType}");
            T("anch.dia24", () => { an.ScrewDiameter = 24; an.WriteToDb(); return Bolt(an); });
            T("anch.len400", () => { an.ScrewLength = 400; an.WriteToDb(); return Bolt(an); });
            T("anch.Dx300", () => { an.Dx = 300; an.WriteToDb(); bp.WriteToDb(); return Bolt(an) + " holes " + Holes(bp); });
            // welds
            var w1 = Pl(600, 20); var w2 = Pl(620, 20);
            var wp = new WeldPoint(new Point3d(300, 200, 620), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); wp.WriteToDb(); wp.Connect(new FilerObject[] { w1, w2 }, AtomicElement.eAssemblyLocation.kInShop); wp.WriteToDb();
            var wl = new WeldLine(new[] { new Point3d(0, 0, 620), new Point3d(600, 0, 620) }, new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); wl.WriteToDb(); wl.Connect(new FilerObject[] { w1, w2 }, AtomicElement.eAssemblyLocation.kInShop); wl.WriteToDb();
            string W(WeldPattern w) { string r = $"thick={w.Thickness} prefix='{w.Prefix}' text='{w.MainWeldText}'/'{w.DoubleWeldText}' len={w.Length:F1} loc={w.AssemblyLocation} add='{w.AdditionalData}'"; foreach (var n in new[] { "GetWeldType", "GetSeamThickness" }) { var mi = typeof(WeldPattern).GetMethods().Where(m => m.Name == n).ToArray(); r += $" [{n}:{string.Join("|", mi.Select(m => string.Join(",", m.GetParameters().Select(pp => pp.ParameterType.Name + (pp.IsOut ? "&" : "")))))}]"; } return r; }
            T("weld.enums", () => string.Join(" ; ", typeof(WeldPattern).GetNestedTypes().Where(t => t.IsEnum).Select(t => t.Name + "=" + string.Join(",", Enum.GetNames(t)))));
            T("weld.getters", () => string.Join(",", typeof(WeldPattern).GetMethods().Where(m => m.Name.StartsWith("Get") && m.DeclaringType == typeof(WeldPattern)).Select(m => m.Name + "(" + string.Join(",", m.GetParameters().Select(pp => pp.ParameterType.Name)) + ")")));
            T("wp.0", () => W(wp)); T("wl.0", () => W(wl));
            T("wp.thick8", () => { wp.Thickness = 8; wp.WriteToDb(); return W(wp); });
            T("wp.thick-3", () => { wp.Thickness = -3; wp.WriteToDb(); return W(wp); });
            T("wl.text", () => { wl.MainWeldText = "MAIN"; wl.DoubleWeldText = "DBL"; wl.Prefix = "P1"; wl.WriteToDb(); return W(wl); });
            T("wl.seamthick", () => { var sp = typeof(WeldPattern).GetNestedTypes().First(t => t.Name == "eSeamPosition"); var up = Enum.GetValues(sp).GetValue(0); typeof(WeldPattern).GetMethod("SetSeamThickness").Invoke(wl, new[] { up, (object)6.0 }); wl.WriteToDb(); return up + " -> " + W(wl); });
            T("wl.type", () => { var sp = typeof(WeldPattern).GetNestedTypes().First(t => t.Name == "eSeamPosition"); var wt = typeof(WeldPattern).GetNestedTypes().FirstOrDefault(t => t.Name == "eWeldType"); if (wt == null) return "no eWeldType nested"; var names = Enum.GetNames(wt); var v = Enum.Parse(wt, names.Length > 2 ? names[2] : names[0]); typeof(WeldPattern).GetMethod("SetWeldType").Invoke(wl, new[] { Enum.GetValues(sp).GetValue(0), v }); wl.WriteToDb(); return v + " -> " + W(wl); });
            access.DiscardAllChanges();
        }
        return o;
    }

    /// <summary>Phase 4.12 probe 2: re-open from DB after each change; bad-value detection (GetName, body volume, hole diameters); weld getters.</summary>
    public static object ConnModProbe2()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        void T(string k, Func<object> f) { try { o[k] = Convert.ToString(f()); } catch (Exception ex) { o[k] = "ERR " + ex.GetType().Name + ": " + ex.Message; } }
        var ctx = (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
        Plate Pl(double z, double t) { var pl = new Plate(new Plane(new Point3d(0, 0, z), new Vector3d(0, 0, 1)), new[] { new Point3d(0, 0, z), new Point3d(600, 0, z), new Point3d(600, 400, z), new Point3d(0, 400, z) }, t); pl.WriteToDb(); return pl; }
        T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        string Name(AtomicElement e) { try { int f; var n = e.GetName(out f); return n + "(" + f + ")"; } catch (Exception ex) { return "ERR " + ex.Message; } }
        string HoleDia(AtomicElement part) { try { var fs = part.GetFeatures(true).Where(f => f.GetType().Name.Contains("Hole")).ToArray(); return fs.Length + "x" + string.Join(",", fs.Take(3).Select(f => { try { return Convert.ToString(f.GetType().GetProperty("Hole")?.GetValue(f)?.GetType().GetProperty("Diameter")?.GetValue(f.GetType().GetProperty("Hole").GetValue(f))); } catch { return "?"; } })); } catch (Exception ex) { return "ERR " + ex.Message; } }
        string Bolt(ScrewBoltPattern b) { b.GetMidpoints(out Point3d[] m); double vol = 0; try { vol = b.GetModeler(ctx).Volume; } catch { } return $"dia={b.ScrewDiameter} len={b.ScrewLength:F1} std={b.Standard} grade={b.Grade} asm={b.BoltAssembly} n={(m?.Length ?? 0)} name={Name(b)} vol={vol:F0}"; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            var a = Pl(0, 20); var b = Pl(20, 20);
            var rb = new FinitRectScrewBoltPattern(new Point3d(200, 150, 40), new Point3d(400, 250, 40), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
            rb.Nx = 3; rb.Ny = 2; rb.Dx = 100; rb.Dy = 100; rb.ScrewDiameter = 20; rb.WriteToDb();
            rb.Connect(new FilerObject[] { a, b }, AtomicElement.eAssemblyLocation.kInShop); rb.WriteToDb(); a.WriteToDb(); b.WriteToDb();
            T("r0", () => Bolt(R(rb)) + " holesA " + R(a).NumberOfHoles + " " + HoleDia(R(a)) + " volA " + R(a).Volume.ToString("F0"));
            T("r.dia24", () => { var x = R(rb); x.ScrewDiameter = 24; x.WriteToDb(); return Bolt(R(rb)) + " holesA " + R(a).NumberOfHoles + " volA " + R(a).Volume.ToString("F0"); });
            T("r.dia17", () => { var x = R(rb); x.ScrewDiameter = 17; x.WriteToDb(); return Bolt(R(rb)) + " volA " + R(a).Volume.ToString("F0"); });
            T("r.dia24b", () => { var x = R(rb); x.ScrewDiameter = 24; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.grade10.9", () => { var x = R(rb); x.Grade = "10.9"; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.grade99", () => { var x = R(rb); x.Grade = "99.9"; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.grade8.8", () => { var x = R(rb); x.Grade = "8.8"; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.stdBad", () => { var x = R(rb); x.Standard = "NO SUCH STD"; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.stdXOX", () => { var x = R(rb); x.Standard = "XOX"; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.asmBad", () => { var x = R(rb); x.BoltAssembly = "NoSuchSet"; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.asmStd", () => { var x = R(rb); x.BoltAssembly = "Standard"; x.WriteToDb(); return Bolt(R(rb)); });
            T("r.Nx4", () => { var x = R(rb); x.Nx = 4; x.WriteToDb(); return Bolt(R(rb)) + " holesA " + R(a).NumberOfHoles + " holesB " + R(b).NumberOfHoles + " volA " + R(a).Volume.ToString("F0"); });
            T("r.Nx4.update", () => { var x = R(rb); var ok = x.UpdateYourselfAsConnectionMeans(); x.WriteToDb(); return ok + " holesA " + R(a).NumberOfHoles + " volA " + R(a).Volume.ToString("F0"); });
            T("r.Dx50", () => { var x = R(rb); x.Dx = 50; x.WriteToDb(); return Bolt(R(rb)) + " holesA " + R(a).NumberOfHoles + " volA " + R(a).Volume.ToString("F0"); });
            T("r.Dx50.reconnect", () => { var x = R(rb); x.RemoveConnectedObjects(new FilerObject[] { R(a), R(b) }); x.WriteToDb(); x = R(rb); x.Connect(new FilerObject[] { R(a), R(b) }, AtomicElement.eAssemblyLocation.kInShop); x.WriteToDb(); return Bolt(R(rb)) + " holesA " + R(a).NumberOfHoles + " holesB " + R(b).NumberOfHoles + " volA " + R(a).Volume.ToString("F0"); });
            var c1 = Pl(200, 20);
            var cb = new CircleScrewBoltPattern(new Point3d(300, 200, 220), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); cb.NumberOfScrews = 6; cb.Radius = 100; cb.ScrewDiameter = 20; cb.WriteToDb();
            cb.Connect(new FilerObject[] { c1 }, AtomicElement.eAssemblyLocation.kInShop); cb.WriteToDb(); c1.WriteToDb();
            T("c0", () => Bolt(R(cb)) + " holes " + R(c1).NumberOfHoles + " vol " + R(c1).Volume.ToString("F0"));
            T("c.N8", () => { var x = R(cb); x.NumberOfScrews = 8; x.Radius = 150; x.WriteToDb(); return Bolt(R(cb)) + " holes " + R(c1).NumberOfHoles + " vol " + R(c1).Volume.ToString("F0"); });
            var wa = Pl(600, 20); var wb = Pl(620, 20);
            var wl = new WeldLine(new[] { new Point3d(0, 0, 620), new Point3d(600, 0, 620) }, new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)); wl.WriteToDb(); wl.Connect(new FilerObject[] { wa, wb }, AtomicElement.eAssemblyLocation.kInShop); wl.WriteToDb();
            var spT = typeof(WeldPattern).GetNestedTypes().First(t => t.Name == "eSeamPosition"); var wtT = typeof(WeldPattern).GetNestedTypes().First(t => t.Name == "eWeldType");
            string Seams(WeldPattern w) => string.Join(" ", Enum.GetValues(spT).Cast<object>().Select(sp => { try { return $"{sp}:{typeof(WeldPattern).GetMethod("GetWeldType").Invoke(w, new[] { sp })}/{typeof(WeldPattern).GetMethod("GetSeamThickness").Invoke(w, new[] { sp })}"; } catch (Exception ex) { return sp + ":ERR " + ex.InnerException?.Message; } }));
            string W(WeldPattern w) => $"thick={w.Thickness} len={w.Length:F1} main='{w.MainWeldText}' prefix='{w.Prefix}' {Seams(w)}";
            T("wseampos", () => string.Join(",", Enum.GetNames(spT)));
            T("w0", () => W(R(wl)));
            T("w.thick8", () => { var x = R(wl); x.Thickness = 8; x.WriteToDb(); return W(R(wl)); });
            T("w.upperThick5", () => { var x = R(wl); typeof(WeldPattern).GetMethod("SetSeamThickness").Invoke(x, new[] { Enum.Parse(spT, "kUpper"), (object)5.0 }); x.WriteToDb(); return W(R(wl)); });
            T("w.lowerType", () => { var x = R(wl); typeof(WeldPattern).GetMethod("SetWeldType").Invoke(x, new[] { Enum.Parse(spT, Enum.GetNames(spT).Last()), Enum.Parse(wtT, "kVWeld") }); x.WriteToDb(); return W(R(wl)); });
            T("w.text", () => { var x = R(wl); x.MainWeldText = "A1"; x.Prefix = "P"; x.WriteToDb(); return W(R(wl)); });
            access.DiscardAllChanges();
        }
        return o;
    }

    /// <summary>Phase 4.12 probe 3: how a FinitRect pattern's Nx / Dx / Length interact (each step re-opened from the DB).</summary>
    public static object LayoutProbe()
    {
        if (Environment.GetEnvironmentVariable("ASLL_DEBUG") != "1") throw new RpcException(ErrorCodes.MethodNotFound, "debug methods disabled");
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        var o = new Dictionary<string, string>();
        T R<T>(T x) where T : FilerObject => (T)DatabaseManager.Open(x.GetObjectId(), FilerObject.eOpenMode.kNormal);
        string S(FinitRectScrewBoltPattern b) { b.GetMidpoints(out Point3d[] m); m ??= Array.Empty<Point3d>(); return $"Nx={b.Nx} Ny={b.Ny} Dx={b.Dx:F2} Dy={b.Dy:F2} Len={b.Length:F1} H={b.Height:F1} n={m.Length} x[{(m.Length > 0 ? m.Min(q => q.x) : 0):F1},{(m.Length > 0 ? m.Max(q => q.x) : 0):F1}]"; }
        using (doc.LockDocument())
        using (var access = new DocumentAccess())
        {
            int row = 0;
            foreach (var mode in new[] { "nx_then_dx_one_write", "nx_write_dx_write", "dx_write_nx_write", "len_then_nx", "nx_dx_len_write", "setLength_api", "nx_dx_reconnect" })
            {
                double y0 = row++ * 1000;
                var a = new Plate(new Plane(new Point3d(0, y0, 0), new Vector3d(0, 0, 1)), new[] { new Point3d(0, y0, 0), new Point3d(600, y0, 0), new Point3d(600, y0 + 400, 0), new Point3d(0, y0 + 400, 0) }, 20); a.WriteToDb();
                var b = new FinitRectScrewBoltPattern(new Point3d(200, y0 + 150, 20), new Point3d(400, y0 + 250, 20), new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));
                b.Nx = 3; b.Ny = 2; b.Dx = 100; b.Dy = 100; b.ScrewDiameter = 20; b.WriteToDb(); b.Connect(new FilerObject[] { a }, AtomicElement.eAssemblyLocation.kInShop); b.WriteToDb();
                var log = new List<string> { "0: " + S(R(b)) };
                try
                {
                    var x = R(b);
                    switch (mode)
                    {
                        case "nx_then_dx_one_write": x.Nx = 4; x.Dx = 80; x.WriteToDb(); break;
                        case "nx_write_dx_write": x.Nx = 4; x.WriteToDb(); log.Add("a: " + S(R(b))); x = R(b); x.Dx = 80; x.WriteToDb(); break;
                        case "dx_write_nx_write": x.Dx = 80; x.WriteToDb(); log.Add("a: " + S(R(b))); x = R(b); x.Nx = 4; x.WriteToDb(); break;
                        case "len_then_nx": x.Length = 240; x.WriteToDb(); log.Add("a: " + S(R(b))); x = R(b); x.Nx = 4; x.WriteToDb(); break;
                        case "nx_dx_len_write": x.Nx = 4; x.Dx = 80; x.Length = 240; x.WriteToDb(); break;
                        case "setLength_api": x.Nx = 4; x.WriteToDb(); x = R(b); x.setLength(240, 0); x.WriteToDb(); log.Add("a: " + S(R(b))); x = R(b); x.setLength(240, 1); x.WriteToDb(); break;
                        case "nx_dx_reconnect": x.Nx = 4; x.WriteToDb(); x = R(b); x.Dx = 80; x.WriteToDb(); log.Add("a: " + S(R(b))); x = R(b); x.RemoveConnectedObjects(new FilerObject[] { R(a) }); x.WriteToDb(); x = R(b); x.Connect(new FilerObject[] { R(a) }, AtomicElement.eAssemblyLocation.kInShop); x.WriteToDb(); log.Add("holes " + R(a).NumberOfHoles); break;
                    }
                    log.Add("end: " + S(R(b)));
                }
                catch (Exception ex) { log.Add("ERR " + ex.Message); }
                o[mode] = string.Join(" | ", log);
            }
            access.DiscardAllChanges();
        }
        return o;
    }
}
#endif

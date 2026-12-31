using AsLiveLink.Contracts;
using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;

namespace AsLiveLink.Server;

/// <summary>RectangularBoltPattern.AtCentrePoint: a centred Nx x Ny grid of bolts. Standalone pattern (not yet attached to parts).</summary>
public static class BoltSync
{
    public const int MaxBolts = 1000;           // documented project limit, not an AS value
    public const double PerpTolerance = 1e-6;   // |cos| of the angle between XDir and YDir

    static double Len(double[] v) => Math.Sqrt(v.Sum(x => x * x));
    static double[] Unit(double[] v) { var l = Len(v); return v.Select(x => x / l).ToArray(); }
    static bool Finite(double[] v) => v != null && v.Length == 3 && v.All(x => !double.IsNaN(x) && !double.IsInfinity(x));

    static void Validate(BoltRectSyncRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ComponentId)) throw new RpcException(ErrorCodes.InvalidParams, "ComponentId required");
        if (req.Items == null) throw new RpcException(ErrorCodes.InvalidParams, "Items required");
        var seen = new HashSet<int>();
        foreach (var b in req.Items)
        {
            if (!seen.Add(b.Index)) throw new RpcException(ErrorCodes.Rejected, $"duplicate Index {b.Index}");
            if (!Finite(b.Origin) || !Finite(b.XDir) || !Finite(b.YDir)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Origin/XDir/YDir must be finite x,y,z");
            if (Len(b.XDir) < 1e-9 || Len(b.YDir) < 1e-9) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: XDir and YDir must be non-zero");
            var ux = Unit(b.XDir); var uy = Unit(b.YDir);
            if (Math.Abs(ux[0] * uy[0] + ux[1] * uy[1] + ux[2] * uy[2]) > PerpTolerance) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: XDir and YDir must be perpendicular");
            if (b.Nx < 1 || b.Ny < 1) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Nx and Ny must be >= 1");
            if ((long)b.Nx * b.Ny > MaxBolts) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: {b.Nx}x{b.Ny} exceeds the {MaxBolts}-bolt limit");
            if (b.Nx > 1 && !(b.Dx > 0)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Dx must be > 0 when Nx > 1");
            if (b.Ny > 1 && !(b.Dy > 0)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Dy must be > 0 when Ny > 1");
            if (double.IsNaN(b.Dx) || double.IsInfinity(b.Dx) || double.IsNaN(b.Dy) || double.IsInfinity(b.Dy) || b.Dx < 0 || b.Dy < 0)
                throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Dx and Dy must be finite and >= 0");
            if (!(b.Diameter > 0) || double.IsInfinity(b.Diameter)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Diameter must be > 0");
            if (b.Location != null && !Locations.ContainsKey(b.Location)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: Location must be onSite, siteDrill or inShop");
            if (b.ConnectTo != null)
            {
                if (b.ConnectTo.Any(string.IsNullOrWhiteSpace)) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: ConnectTo contains an empty handle");
                if (b.ConnectTo.Distinct(StringComparer.OrdinalIgnoreCase).Count() != b.ConnectTo.Length) throw new RpcException(ErrorCodes.Rejected, $"item {b.Index}: ConnectTo contains duplicate handles");
            }
        }
    }

    static readonly Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext NormalBody =
        (Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext)Enum.Parse(typeof(Autodesk.AdvanceSteel.Modeler.BodyContext.eBodyContext), "kNormal");
    static readonly Dictionary<string, string> Locations = new() { ["onSite"] = "kOnSite", ["siteDrill"] = "kSiteDrill", ["inShop"] = "kInShop" };

    static AtomicElement FindByHandle(string handle)
    {
        DatabaseManager.GetModelObjectIds(out Autodesk.AdvanceSteel.CADLink.Database.ObjectId[] ids);
        foreach (var id in ids)
        {
            var fo = DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal);
            if (fo != null && string.Equals(fo.Handle, handle, StringComparison.OrdinalIgnoreCase))
                return fo is Beam || fo is PlateBase ? (AtomicElement)fo : throw new Exception($"handle {handle} is a {fo.GetType().Name}; only beams and plates can be connected");
        }
        throw new Exception($"no object with handle {handle} in the model");
    }

    static Point3d P(double[] v) => new Point3d(v[0], v[1], v[2]);

    public static SyncResult Sync(BoltRectSyncRequest req)
    {
        Validate(req);
        var entries = req.Items.Select(b =>
        {
            var ux = Unit(b.XDir); var uy = Unit(b.YDir);
            double sx = b.Dx * (b.Nx - 1), sy = b.Dy * (b.Ny - 1);   // span between first and last bolt
            // Bolts are centred in the reference rectangle (probe, Phase 2.2); use a rectangle at least 1 mm in each direction.
            double bx = Math.Max(sx, 1), by = Math.Max(sy, 1);
            var lowerLeft = new[] { b.Origin[0] - ux[0] * bx / 2 - uy[0] * by / 2, b.Origin[1] - ux[1] * bx / 2 - uy[1] * by / 2, b.Origin[2] - ux[2] * bx / 2 - uy[2] * by / 2 };
            var upperRight = new[] { b.Origin[0] + ux[0] * bx / 2 + uy[0] * by / 2, b.Origin[1] + ux[1] * bx / 2 + uy[1] * by / 2, b.Origin[2] + ux[2] * bx / 2 + uy[2] * by / 2 };
            var loc = b.Location ?? "inShop";
            var targets = (b.ConnectTo ?? Array.Empty<string>()).Select(x => x.ToUpperInvariant()).ToArray();
            var h = SyncCore.HashOf($"boltrect|{SyncCore.F(b.Origin)}|{SyncCore.F(ux)}|{SyncCore.F(uy)}|{b.Nx}|{b.Ny}|{b.Dx:R}|{b.Dy:R}|{b.Diameter:R}|{loc}|{string.Join(",", targets)}");
            return new SyncCore.Entry(b.Index, h,
                () =>
                {
                    var p = new FinitRectScrewBoltPattern(P(lowerLeft), P(upperRight), new Vector3d(ux[0], ux[1], ux[2]), new Vector3d(uy[0], uy[1], uy[2]));
                    p.Nx = b.Nx; p.Ny = b.Ny; p.Dx = b.Dx; p.Dy = b.Dy; p.ScrewDiameter = b.Diameter;
                    if (targets.Length > 0)
                    {
                        var parts = targets.Select(FindByHandle).ToArray();
                        // Measured (bolt_connect_test 4b, same as anchors): a grid half off the plate still adds Nx*Ny holes to it,
                        // so the hole count alone does not prove the bolts are on the part. Require every bolt centre to lie
                        // within the part's extent in the pattern plane (1 mm tolerance).
                        // PHASE-2.24: plates are checked against their contour polygon, not their bounding box.
                        var centres = new List<double[]>();
                        for (int i = 0; i < b.Nx; i++)
                            for (int j = 0; j < b.Ny; j++)
                            {
                                double ox = (i - (b.Nx - 1) / 2.0) * b.Dx, oy = (j - (b.Ny - 1) / 2.0) * b.Dy;
                                centres.Add(new[] { b.Origin[0] + ux[0] * ox + uy[0] * oy, b.Origin[1] + ux[1] * ox + uy[1] * oy, b.Origin[2] + ux[2] * ox + uy[2] * oy });
                            }
                        for (int k = 0; k < parts.Length; k++)
                            if (PartFootprint.FirstOutside(parts[k], centres, ux, uy) is Point3d c)
                                throw new Exception($"bolts do not fall on {targets[k]}: bolt at ({c.x:F1},{c.y:F1},{c.z:F1}) is outside the part");
                        var before = parts.Select(x => x.NumberOfHoles).ToArray();
                        if (p.WriteToDb() is not { } oid || oid.IsNull()) throw new Exception("bolt WriteToDb returned null ObjectId");
                        p.Connect(parts.Cast<FilerObject>().ToArray(), (AtomicElement.eAssemblyLocation)Enum.Parse(typeof(AtomicElement.eAssemblyLocation), Locations[loc]));
                        p.WriteToDb();
                        int want = b.Nx * b.Ny;
                        for (int i = 0; i < parts.Length; i++)
                        {
                            parts[i].WriteToDb();
                            var delta = parts[i].NumberOfHoles - before[i];
                            if (delta != want) throw new Exception($"bolts do not fall on {targets[i]}: got {delta} new holes, expected {want}");
                        }
                    }
                    return p;
                },
                fo =>
                {
                    if (fo is not FinitRectScrewBoltPattern p) throw new Exception("object is not a rectangular bolt pattern");
                    if (p.Nx != b.Nx || p.Ny != b.Ny) throw new Exception($"count read-back mismatch: {p.Nx}x{p.Ny}");
                    // With a single bolt in a direction, spacing is meaningless (AS keeps the 1 mm reference rectangle), so only compare when N > 1.
                    if ((b.Nx > 1 && Math.Abs(p.Dx - b.Dx) > 1e-6) || (b.Ny > 1 && Math.Abs(p.Dy - b.Dy) > 1e-6)) throw new Exception($"spacing read-back mismatch: {p.Dx},{p.Dy}");
                    if (Math.Abs(p.ScrewDiameter - b.Diameter) > 1e-6) throw new Exception($"diameter read-back mismatch: {p.ScrewDiameter}");
                    // first / last bolt positions: upper-left and lower-right of the grid
                    double[] exp(double sgnX, double sgnY) => new[]
                    {
                        b.Origin[0] + ux[0] * sgnX * sx / 2 + uy[0] * sgnY * sy / 2,
                        b.Origin[1] + ux[1] * sgnX * sx / 2 + uy[1] * sgnY * sy / 2,
                        b.Origin[2] + ux[2] * sgnX * sx / 2 + uy[2] * sgnY * sy / 2
                    };
                    var ul = exp(-1, +1); var lr = exp(+1, -1);
                    var a = p.MidpointOnUpperLeft; var z = p.MidpointOnLowerRight;
                    // Error vector projected on the pattern axes; in a direction with a single bolt AS keeps a 1 mm reference
                    // rectangle, so that direction is checked through the rectangle centre instead of the corners.
                    var nrm = new[] { ux[1] * uy[2] - ux[2] * uy[1], ux[2] * uy[0] - ux[0] * uy[2], ux[0] * uy[1] - ux[1] * uy[0] };
                    double Dot(double[] u, double[] v) => u[0] * v[0] + u[1] * v[1] + u[2] * v[2];
                    double Err(double[] got, double[] want)
                    {
                        var dv = new[] { got[0] - want[0], got[1] - want[1], got[2] - want[2] };
                        // After Connect, AS moves the pattern along the plate normal by the thickness of the connected parts (measured: 10 mm for one 10 mm plate, 20 mm for two), so the normal component is not compared when connected.
                        double ex = b.Nx > 1 ? Dot(dv, ux) : 0, ey = b.Ny > 1 ? Dot(dv, uy) : 0, en = targets.Length > 0 ? 0 : Dot(dv, nrm);
                        return Math.Sqrt(ex * ex + ey * ey + en * en);
                    }
                    double d1 = Err(new[] { a.x, a.y, a.z }, ul);
                    double d2 = Err(new[] { z.x, z.y, z.z }, lr);
                    var mid = new[] { (a.x + z.x) / 2, (a.y + z.y) / 2, (a.z + z.z) / 2 };
                    var dm = new[] { mid[0] - b.Origin[0], mid[1] - b.Origin[1], mid[2] - b.Origin[2] };
                    double d3 = targets.Length > 0 ? Math.Sqrt(Math.Pow(Dot(dm, ux), 2) + Math.Pow(Dot(dm, uy), 2)) : Math.Sqrt(dm[0] * dm[0] + dm[1] * dm[1] + dm[2] * dm[2]);
                    if (d1 > 1e-3 || d2 > 1e-3 || d3 > 1e-3) throw new Exception($"position read-back mismatch: first/last/centre off by {d1:F4}/{d2:F4}/{d3:F4} mm");
                });
        }).ToList();
        return SyncCore.Run(req.ComponentId, entries);
    }
}

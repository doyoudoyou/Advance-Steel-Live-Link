using Autodesk.AdvanceSteel.CADAccess;
using Autodesk.AdvanceSteel.ConstructionTypes;
using Autodesk.AdvanceSteel.DocumentManagement;
using Autodesk.AdvanceSteel.Geometry;
using Autodesk.AdvanceSteel.Modelling;
using AsLiveLink.Contracts;
using AsObjectId = Autodesk.AdvanceSteel.CADLink.Database.ObjectId;

namespace AsLiveLink.Server;

/// <summary>Phase 3.3 Extract (read only): geometry and data of existing beams / plates, for Grasshopper to build on.
/// Dynamo equivalents: Beam.GetBeamLine / GetLength / GetPointFromStart / GetPointFromEnd / GetWeightPerMeter,
/// PolyBeam.GetPolyCurve, Plate.GetPhysicalLengthAndWidth / GetCircumference. Per object a status "ok" or an error text,
/// so one unsupported handle does not hide the others.</summary>
public static class ExtractSync
{
    static double[] P(Point3d p) => new[] { p.x, p.y, p.z };
    static double[] V(Vector3d v) => new[] { v.x, v.y, v.z };

    static Dictionary<string, FilerObject> ByHandle()
    {
        DatabaseManager.GetModelObjectIds(out AsObjectId[] ids);
        var d = new Dictionary<string, FilerObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids) if (DatabaseManager.Open(id, FilerObject.eOpenMode.kNormal) is { } fo) d[fo.Handle] = fo;
        return d;
    }

    public static object Beams(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var all = ByHandle();
        return (handles ?? Array.Empty<string>()).Select(h0 =>
        {
            var h = h0?.Trim() ?? "";
            if (!all.TryGetValue(h, out var fo)) return (object)new { handle = h, status = "not in the model" };
            if (fo is not Beam b) return new { handle = h, status = $"not a beam ({fo.GetType().Name})" };
            try
            {
                string kind = b.GetType().Name;
                double[][] poly = null; object arc = null;
                if (b is PolyBeam pb)
                {
                    var pl = pb.GetPolyline(true);
                    // straight segments only: report any arc vertex info so GH can refuse instead of drawing it straight
                    bool arcs = pl.VertexInformation?.Any(vi => vi != null && vi.Radius > 0) ?? false;
                    if (arcs) return new { handle = h, status = "poly beam with arc segments is not supported" };
                    poly = pl.Vertices.Select(P).ToArray();
                }
                else if (b is BentBeamBase bb)
                {
                    bb.Get3dSystemlineArc(out CircArc3d a, true);
                    arc = new { start = P(a.StartPoint), mid = P(a.MidPoint), end = P(a.EndPoint), center = P(a.Center), radius = a.Radius, normal = V(a.Normal) };
                }
                else if (b is not StraightBeam) return new { handle = h, status = $"{kind} is not supported (straight, bent and poly beams only)" };
                b.GetLengthOffset(out double offS, out double offE);
                return new
                {
                    handle = h, status = "ok", kind,
                    start = P(b.GetPointAtStart()), end = P(b.GetPointAtEnd()),
                    sysLength = b.SysLength, length = b.GetLength(),
                    section = b.ProfSectionType + "#@\u00a7@#" + b.ProfSectionName,
                    sectionType = b.ProfSectionType, sectionSize = b.ProfSectionName,
                    weight = b.GetStandardWeight(),
                    poly, arc
                };
            }
            catch (Exception ex) { return new { handle = h, status = "read error: " + ex.Message }; }
        }).ToList();
    }

    public static object Plates(string[] handles)
    {
        if (!SyncEngine.DocumentRegistered()) throw new RpcException(ErrorCodes.NotReady, "Advance Steel document not registered yet");
        using var access = new DocumentAccess(null, true);
        var all = ByHandle();
        return (handles ?? Array.Empty<string>()).Select(h0 =>
        {
            var h = h0?.Trim() ?? "";
            if (!all.TryGetValue(h, out var fo)) return (object)new { handle = h, status = "not in the model" };
            if (fo is not Plate p) return new { handle = h, status = $"not a plate ({fo.GetType().Name})" };
            try
            {
                p.GetBaseContourPolygon(0, out Point3d[] cont);
                p.GetDefinitionPlaneCS().GetCoordSystem(out Point3d o, out Vector3d x, out Vector3d y, out Vector3d z);
                p.GetPhysLengthAndWidth(out double len, out double wid);
                double per = 0;
                for (int i = 0; i < cont.Length; i++) per += cont[i].DistanceTo(cont[(i + 1) % cont.Length]);
                return new
                {
                    handle = h, status = "ok",
                    contour = cont.Select(P).ToArray(), thickness = p.Thickness, portioning = p.Portioning,
                    normal = V(p.PlateNormal), origin = P(o), xAxis = V(x), yAxis = V(y),
                    length = len, width = wid, circumference = per, weight = p.GetStandardWeight()
                };
            }
            catch (Exception ex) { return new { handle = h, status = "read error: " + ex.Message }; }
        }).ToList();
    }
}

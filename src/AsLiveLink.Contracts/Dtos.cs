namespace AsLiveLink.Contracts
{
    public static class Protocol
    {
        public const int Version = 1;
        public const string XDataName = "ASLL_LINK";
    }

    /// <summary>All geometry is millimetres in the AS world coordinate system.</summary>
    public class BeamItem
    {
        public int Index { get; set; }
        public double[] Start { get; set; }   // x,y,z
        public double[] End { get; set; }     // x,y,z
        public double[] ZAxis { get; set; }   // optional, default 0,0,1
        /// <summary>Full section string "Type#@§@#Size". Never relies on template defaults.</summary>
        public string Section { get; set; }
        /// <summary>upperLeft|upperSys|upperRight|midLeft|sysSys|midRight|lowerLeft|lowerSys|lowerRight|contourCenter (Dynamo-AS 0..9). Default sysSys.</summary>
        public string RefAxis { get; set; }
        /// <summary>Mirror the cross section (Dynamo-AS crossSectionMirror). Default false.</summary>
        public bool Mirror { get; set; }
        /// <summary>Phase 4.10: cross-section rotation about the beam axis in degrees (AS beam dialog 'Angle', Beam.SetXRotation). Default 0.</summary>
        public double Angle { get; set; }
        /// <summary>Optional string properties: Material, Note, Coating, Denotation, Assembly, ItemNumber, Role (case-insensitive names). AS does not validate the values.</summary>
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
    }

    public class BeamSyncRequest
    {
        public string ComponentId { get; set; }
        public BeamItem[] Items { get; set; }
    }

    public class ItemResult
    {
        public int Index { get; set; }
        /// <summary>created | updated | unchanged | failed</summary>
        public string Status { get; set; }
        public string Handle { get; set; }
        public string Error { get; set; }
    }

    public class SyncResult
    {
        public string ComponentId { get; set; }
        public ItemResult[] Items { get; set; }
        public int Deleted { get; set; }
    }

    public class BentBeamItem
    {
        public int Index { get; set; }
        public double[] Start { get; set; }
        /// <summary>Any point on the arc between Start and End (not collinear with them).</summary>
        public double[] OnArc { get; set; }
        public double[] End { get; set; }
        /// <summary>Reference vector, default 0,0,1.</summary>
        public double[] ZAxis { get; set; }
        public string Section { get; set; }
        /// <summary>Same names as BeamItem.RefAxis; default sysSys. (ZAxis is deliberately not exposed for bent beams.)</summary>
        public string RefAxis { get; set; }
        /// <summary>Optional string properties (Material, Note, Coating, Denotation, Assembly, ItemNumber, Role). AS does not validate the values.</summary>
        /// <summary>Phase 4.10b: section rotation about the beam axis in degrees (AS dialog 'Angle'). Default 0.</summary>
        public double Angle { get; set; }
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
    }

    public class BentBeamSyncRequest { public string ComponentId { get; set; } public BentBeamItem[] Items { get; set; } }

    public class UnfoldItem
    {
        public int Index { get; set; }
        public double[] Start { get; set; }
        public double[] End { get; set; }
        /// <summary>Dynamo orientation: local section y (made square to the beam). Default 0,0,1.</summary>
        public double[] ZAxis { get; set; }
        /// <summary>Section polyline in the beam's local 2D frame (x = beam dir x orientation, y = orientation), mm.</summary>
        public double[][] Points { get; set; }
        /// <summary>Corner radius per point (0 = sharp); arcs are stored as rounded corners.</summary>
        public double[] Radii { get; set; }
        public double Thickness { get; set; }
        /// <summary>2026-12-07: optional properties (Name=Value, incl. Layer); null = none.</summary>
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
    }

    public class UnfoldSyncRequest { public string ComponentId { get; set; } public UnfoldItem[] Items { get; set; } }

    public class PolyBeamItem
    {
        public int Index { get; set; }
        public double[][] Points { get; set; }   // open polyline vertices, mm
        public double[] ZAxis { get; set; }
        public string Section { get; set; }
        /// <summary>Same names as BeamItem.RefAxis; default sysSys.</summary>
        public string RefAxis { get; set; }
        /// <summary>Optional string properties (Material, Note, Coating, Denotation, Assembly, ItemNumber, Role). AS does not validate the values.</summary>
        /// <summary>Phase 4.10b: section rotation about the beam axis in degrees (AS dialog 'Angle'). Default 0.</summary>
        public double Angle { get; set; }
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
        /// <summary>2026-12-07: mirror the cross section (AS dialog 'Mirrored'). Default false.</summary>
        public bool Mirror { get; set; }
    }

    public class PolyBeamSyncRequest { public string ComponentId { get; set; } public PolyBeamItem[] Items { get; set; } }

    /// <summary>Phase 4.2 Beam.ByCurve: one item of a mixed beam component. Kind = straight (Points = start, end),
    /// bent (Points = start, onArc, end) or poly (Points = open polyline vertices). mm.</summary>
    public class CurveBeamItem
    {
        public int Index { get; set; }
        public string Kind { get; set; }
        public double[][] Points { get; set; }
        public double[] ZAxis { get; set; }
        public string Section { get; set; }
        public string RefAxis { get; set; }
        /// <summary>Phase 4.10b: section rotation about the beam axis in degrees (AS dialog 'Angle'). Default 0.</summary>
        public double Angle { get; set; }
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
    }

    public class CurveBeamSyncRequest { public string ComponentId { get; set; } public CurveBeamItem[] Items { get; set; } }

    public class TaperedBeamItem
    {
        public int Index { get; set; }
        public double[] Start { get; set; }
        public double[] End { get; set; }
        public double[] ZAxis { get; set; }
        public double StartHeight { get; set; }
        public double EndHeight { get; set; }
        public double WebThickness { get; set; }
    }

    public class TaperedBeamSyncRequest { public string ComponentId { get; set; } public TaperedBeamItem[] Items { get; set; } }

    public class BoltRectItem
    {
        public int Index { get; set; }
        /// <summary>Centre of the pattern, mm.</summary>
        public double[] Origin { get; set; }
        /// <summary>Pattern X direction (spacing Dx runs along it); need not be normalised.</summary>
        public double[] XDir { get; set; }
        /// <summary>Pattern Y direction (spacing Dy runs along it); must be perpendicular to XDir.</summary>
        public double[] YDir { get; set; }
        public int Nx { get; set; }
        public int Ny { get; set; }
        public double Dx { get; set; }
        public double Dy { get; set; }
        public double Diameter { get; set; }
        /// <summary>Optional AS handles of beams/plates to connect to (the bolts must fall on every one of them).</summary>
        public string[] ConnectTo { get; set; }
        /// <summary>onSite | siteDrill | inShop (default inShop).</summary>
        public string Location { get; set; }
    }

    public class BoltRectSyncRequest { public string ComponentId { get; set; } public BoltRectItem[] Items { get; set; } }

    public class CircBoltItem
    {
        public int Index { get; set; }
        /// <summary>Circle centre, mm.</summary>
        public double[] Origin { get; set; }
        public double[] XDir { get; set; }
        public double[] YDir { get; set; }
        public int Count { get; set; }
        public double Radius { get; set; }
        public double Diameter { get; set; }
        public string[] ConnectTo { get; set; }
        /// <summary>onSite | siteDrill | inShop (default).</summary>
        public string Location { get; set; }
    }

    public class CircBoltSyncRequest { public string ComponentId { get; set; } public CircBoltItem[] Items { get; set; } }

    public class WeldItem
    {
        public int Index { get; set; }
        /// <summary>point | line</summary>
        public string Kind { get; set; }
        /// <summary>WCS mm. point: exactly 1; line: polyline vertices (no repeated closing point needed).</summary>
        public double[][] Points { get; set; }
        public bool Closed { get; set; }
        /// <summary>AS handles of the beams / plates to weld (at least 2).</summary>
        public string[] ConnectTo { get; set; }
        /// <summary>onSite | inShop (default inShop). Dynamo connectionType 0 / 2.</summary>
        public string Location { get; set; }
    }

    public class WeldSyncRequest { public string ComponentId { get; set; } public WeldItem[] Items { get; set; } }

    public class AnchorItem
    {
        public int Index { get; set; }
        /// <summary>Circular pattern when > 0 (PHASE-2.22): circle radius, mm; Nx/Ny/Dx/Dy are then ignored.</summary>
        public double Radius { get; set; }
        /// <summary>Circular pattern: number of elements on the circle.</summary>
        public int Count { get; set; }
        /// <summary>Centre of the pattern (connectionPoint), mm.</summary>
        public double[] Origin { get; set; }
        public double[] XDir { get; set; }
        public double[] YDir { get; set; }
        public int Nx { get; set; }
        public int Ny { get; set; }
        public double Dx { get; set; }
        public double Dy { get; set; }
        /// <summary>Dynamo boltConnectionType: 0 on site, 1 site drill, 2 in shop.</summary>
        public int Location { get; set; }
        /// <summary>AS handles of the parts the anchors go through (at least 1).</summary>
        public string[] ConnectTo { get; set; }
        /// <summary>Optional (3.13): anchor diameter, mm; 0 = AS default. AS picks the table length for the diameter.</summary>
        public double Diameter { get; set; }
        /// <summary>Optional (3.13): anchor length, mm; 0 = AS table length for the diameter.</summary>
        public double Length { get; set; }
        /// <summary>Optional (3.13): AS anchor standard (e.g. "HOLDING DOWN BOLTS"); null / empty = AS default.</summary>
        public string Standard { get; set; }
        /// <summary>Optional (3.13): AS grade (e.g. "4.6", "8.8"); null / empty = AS default.</summary>
        public string Grade { get; set; }
    }

    public class AnchorSyncRequest { public string ComponentId { get; set; } public AnchorItem[] Items { get; set; } }

    public class StudItem
    {
        public int Index { get; set; }
        /// <summary>Circular pattern when > 0 (PHASE-2.22): circle radius, mm; Nx/Ny/Dx/Dy are then ignored.</summary>
        public double Radius { get; set; }
        /// <summary>Circular pattern: number of elements on the circle.</summary>
        public int Count { get; set; }
        /// <summary>Pattern centre on the part face (connectionPoint), mm.</summary>
        public double[] Origin { get; set; }
        public double[] XDir { get; set; }
        /// <summary>Studs point along XDir x YDir.</summary>
        public double[] YDir { get; set; }
        /// <summary>AS handle of the beam / plate the studs are welded to.</summary>
        public string Part { get; set; }
        public double Length { get; set; }
        public double Diameter { get; set; }
        public int Nx { get; set; }
        public int Ny { get; set; }
        public double Dx { get; set; }
        public double Dy { get; set; }
        /// <summary>Dynamo shearStudConnectionType: 0 on site, 2 in shop.</summary>
        public int Location { get; set; }
    }

    public class StudSyncRequest { public string ComponentId { get; set; } public StudItem[] Items { get; set; } }

    public class CopeItem
    {
        public int Index { get; set; }
        /// <summary>AS handle of the beam to cope.</summary>
        public string Beam { get; set; }
        /// <summary>start | end</summary>
        public string End { get; set; }
        /// <summary>upper | lower (beam-local: upper cuts the half opposite the beam ZAxis, measured Phase 2.5).</summary>
        public string Side { get; set; }
        public double Length { get; set; }
        /// <summary>Distance from the section centre line to the cut edge on the cut side, mm (AS ReferenceDepth = Depth + h/2).</summary>
        public double Depth { get; set; }
        /// <summary>straight (default) | round | boringHole. Dynamo-AS uses 0/1/2.</summary>
        public string CornerType { get; set; }
        /// <summary>Corner radius mm; required (&gt; 0) for round/boringHole, must be 0 for straight.</summary>
        public double CornerRadius { get; set; }
    }

    public class CopeSyncRequest { public string ComponentId { get; set; } public CopeItem[] Items { get; set; } }

    public class VertexCutItem
    {
        public int Index { get; set; }
        /// <summary>AS handle of the plate.</summary>
        public string Plate { get; set; }
        /// <summary>0-based corner of the outer contour, in the order the plate vertices were created.</summary>
        public int Corner { get; set; }
        /// <summary>chamfer | convex | concave</summary>
        public string Type { get; set; }
        public double Length1 { get; set; }
        public double Length2 { get; set; }
        public double Radius { get; set; }
    }

    public class VertexCutSyncRequest { public string ComponentId { get; set; } public VertexCutItem[] Items { get; set; } }

    public class PolycutItem
    {
        public int Index { get; set; }
        /// <summary>AS handle of the plate.</summary>
        public string Plate { get; set; }
        /// <summary>Closed polygon, WCS mm, without the repeated closing point.</summary>
        public double[][] Points { get; set; }
        /// <summary>Optional direction for the feature's length axis; null = first polygon edge.</summary>
        public double[] LengthVec { get; set; }
    }

    public class PolycutSyncRequest { public string ComponentId { get; set; } public PolycutItem[] Items { get; set; } }

    public class BeamPolycutItem
    {
        public int Index { get; set; }
        /// <summary>AS handle of a straight beam.</summary>
        public string Beam { get; set; }
        /// <summary>Closed planar polygon, WCS mm, without the repeated closing point. Its normal is the cut direction.</summary>
        public double[][] Points { get; set; }
        /// <summary>Optional length direction of the feature; null = first polygon edge.</summary>
        public double[] LengthVec { get; set; }
    }

    public class BeamPolycutSyncRequest { public string ComponentId { get; set; } public BeamPolycutItem[] Items { get; set; } }

    public class BeamModItem
    {
        public int Index { get; set; }
        public string Handle { get; set; }
        public double[] Point { get; set; }
        public string Section { get; set; }
    }

    public class BeamModSyncRequest
    {
        public string ComponentId { get; set; }
        /// <summary>start | end | section</summary>
        public string Field { get; set; }
        public BeamModItem[] Items { get; set; }
    }

    /// <summary>Phase 4.12 connmod.sync: Field = bolt | layout | anchor | weld; Values = key -> invariant text (mm).</summary>
    public class ConnModItem
    {
        public int Index { get; set; }
        public string Handle { get; set; }
        public System.Collections.Generic.Dictionary<string, string> Values { get; set; }
    }

    public class ConnModSyncRequest
    {
        public string ComponentId { get; set; }
        public string Field { get; set; }
        public ConnModItem[] Items { get; set; }
    }

    public class PlateModItem
    {
        public int Index { get; set; }
        public string Handle { get; set; }
        public double[][] Points { get; set; }
        public double Thickness { get; set; }
    }

    public class PlateModSyncRequest
    {
        public string ComponentId { get; set; }
        /// <summary>contour | thickness</summary>
        public string Field { get; set; }
        public PlateModItem[] Items { get; set; }
    }

    public class PropsSyncRequest
    {
        public string ComponentId { get; set; }
        public string[] Handles { get; set; }
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
    }

    public class ShapeCutItem
    {
        public int Index { get; set; }
        /// <summary>AS handle of the straight beam or plate.</summary>
        public string Host { get; set; }
        public bool OnPlate { get; set; }
        /// <summary>rect | circle</summary>
        public string Shape { get; set; }
        public double Length { get; set; }
        public double Width { get; set; }
        public double Radius { get; set; }
        /// <summary>Dynamo corner: 0..3 = insert point at a box corner, other = centred.</summary>
        public int Corner { get; set; }
        /// <summary>Beam: insert point, cut normal, length direction (WCS).</summary>
        public double[] Point { get; set; }
        public double[] Normal { get; set; }
        public double[] LengthVec { get; set; }
        /// <summary>Plate: xOffset / yOffset in the plate definition CS (origin = first contour vertex).</summary>
        public double LocalX { get; set; }
        public double LocalY { get; set; }
    }

    public class ShapeCutSyncRequest { public string ComponentId { get; set; } public ShapeCutItem[] Items { get; set; } }

    public class PlaneCutItem
    {
        public int Index { get; set; }
        /// <summary>AS handle of the straight beam.</summary>
        public string Beam { get; set; }
        /// <summary>Point on the cut plane, mm WCS.</summary>
        public double[] Point { get; set; }
        /// <summary>Plane normal; the side it points to is removed.</summary>
        public double[] Normal { get; set; }
        /// <summary>Length mode (Dynamo ByStartValue / ByEndValue): start | end. When set, Point/Normal are ignored and the
        /// server cuts Length mm off that end, square to the beam axis.</summary>
        public string End { get; set; }
        public double Length { get; set; }
        /// <summary>Shorten at UCS (AS astm14crShortUCS): with Point/Normal, remove the side of the plane holding this beam end:
        /// start | end | auto (the end nearer the plane). The normal's own direction is then ignored.</summary>
        public string RemoveEnd { get; set; }
    }

    public class PlaneCutSyncRequest { public string ComponentId { get; set; } public PlaneCutItem[] Items { get; set; } }

    public class HoleRectItem
    {
        public int Index { get; set; }
        /// <summary>AS handle of the plate.</summary>
        public string Plate { get; set; }
        /// <summary>Pattern coordinate system (mm, WCS). Its Z must be parallel to the plate normal; the origin is projected onto the plate.</summary>
        public double[] Origin { get; set; }
        public double[] XAxis { get; set; }
        public double[] Normal { get; set; }
        public int Nx { get; set; }
        public int Ny { get; set; }
        public double Dx { get; set; }
        public double Dy { get; set; }
        public double Diameter { get; set; }
        /// <summary>rect (default) | circle. For circle: Nx = number of holes on the circle, Radius = circle radius; Ny/Dx/Dy unused.</summary>
        public string Pattern { get; set; }
        public double Radius { get; set; }
        /// <summary>hole (default) | slot | blind | thread | sunk | punch (PHASE-2.14). kCounterSunk is not offered: it cuts nothing.</summary>
        public string HoleType { get; set; }
        /// <summary>slot: overall slot length incl. both round ends.</summary>
        public double SlotLength { get; set; }
        /// <summary>slot: 1 = along the CS X axis, 2 = along Y; in a circle pattern slots always run along the circle (0..2 accepted).</summary>
        public int SlotDirection { get; set; }
        /// <summary>blind / thread: hole depth; sunk: depth of the countersink cone (AS SunkDepth).</summary>
        public double Depth { get; set; }
        /// <summary>sunk: countersink diameter at the face (AS HeadDiameter).</summary>
        public double SunkDiameter { get; set; }
        /// <summary>sunk / thread: AS Alpha_e in RADIANS (the GH components take degrees).</summary>
        public double Taper { get; set; }
        public bool TappingRight { get; set; }
        /// <summary>thread: tapping hole size (AS HeadDiameter); not visible in the body.</summary>
        public double TappingSize { get; set; }
    }

    public class HoleRectSyncRequest { public string ComponentId { get; set; } public HoleRectItem[] Items { get; set; } }

    public class PlateItem
    {
        public int Index { get; set; }
        /// <summary>Closed polygon vertices (x,y,z) in mm, WCS. A repeated closing vertex is accepted and dropped.</summary>
        public double[][] Points { get; set; }
        /// <summary>Plate thickness in mm.</summary>
        public double Thickness { get; set; }
        /// <summary>Optional string properties (Material, Note, Coating, Denotation, Assembly, ItemNumber, Role). AS does not validate the values.</summary>
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
    }

    public class PlateSyncRequest
    {
        public string ComponentId { get; set; }
        public PlateItem[] Items { get; set; }
    }

    /// <summary>Folded plate from planar polygons (mm, WCS). Polygons[0] = main plate; each later polygon must have one edge
    /// on an edge of an earlier polygon. RadiusFactor 0 = AS default (bend radius = thickness).</summary>
    public class FoldedPlateItem
    {
        public int Index { get; set; }
        public double[][][] Polygons { get; set; }
        public double Thickness { get; set; }
        public double RadiusFactor { get; set; }
        /// <summary>1 (default) = thickness on the side the main polygon's normal points to (right-hand rule); 0 = other side.</summary>
        public double Justification { get; set; } = 1;
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
    }

    public class FoldedPlateSyncRequest
    {
        public string ComponentId { get; set; }
        public FoldedPlateItem[] Items { get; set; }
    }

    /// <summary>One edge curve of a twisted folded plate (mm, WCS). Kind line (2 points), poly (polyline vertices) or
    /// nurbs (control points + Degree + Knots, optional Weights; AutoCAD knot convention, i.e. with the end knots).</summary>
    public class TwistCurve
    {
        public string Kind { get; set; }
        public double[][] Points { get; set; }
        public int Degree { get; set; }
        public double[] Knots { get; set; }
        public double[] Weights { get; set; }
    }

    /// <summary>Twisted folded plate (native command _AstM4CommCrTwistedFoldedPlate). The plate starts at the first point of
    /// both curves. Divisions / Thickness / Justification / RadiusFactor = the command's dialog fields.</summary>
    public class TwistedPlateItem
    {
        public int Index { get; set; }
        public TwistCurve CurveA { get; set; }
        public TwistCurve CurveB { get; set; }
        public int Divisions { get; set; } = 20;
        public double Thickness { get; set; } = 10;
        public double Justification { get; set; } = 1;
        public double RadiusFactor { get; set; } = 1;
        public System.Collections.Generic.Dictionary<string, string> Properties { get; set; }
        /// <summary>2026-11-27: AutoCAD layer of the plate (created when missing); null = AS default layer (Plates).</summary>
        public string Layer { get; set; }
        /// <summary>2026-12-13: thickness side. The plate normal is fixed by the geometry (curveA start tangent x
        /// (curveB start - curveA start)); Flip = true uses the opposite normal. Independent of the AS UCS.</summary>
        public bool Flip { get; set; }
    }

    public class TwistedPlateSyncRequest
    {
        public string ComponentId { get; set; }
        public TwistedPlateItem[] Items { get; set; }
    }

    public class ComponentRequest
    {
        public string ComponentId { get; set; }
        /// <summary>component.bake only (2026-11-25): colour of the baked objects, [r, g, b] 0..255; null = ByLayer.</summary>
        public int[] Rgb { get; set; }
    }

    /// <summary>J1: one native AS joint (connection box). Rule = palette rule name (Joint.Catalog), Inputs = AS handles in
    /// the palette's selection order, Parameters = name -> value text (names from Joint.Deconstruct).</summary>
    public class JointItem
    {
        public int Index { get; set; }
        public string Rule { get; set; }
        public string[] Inputs { get; set; }
        public System.Collections.Generic.Dictionary<string, string> Parameters { get; set; }
        /// <summary>J2: optional point (mm) choosing the end of a single-input joint (e.g. which end of a column gets the
        /// base plate). Null = lower end of a vertical member, else the start.</summary>
        public double[] Point { get; set; }
    }
    public class JointSyncRequest { public string ComponentId { get; set; } public JointItem[] Items { get; set; } }
    /// <summary>J1: change parameters of EXISTING joints (not created by Live Link).</summary>
    public class JointSetRequest
    {
        public string ComponentId { get; set; }
        public string[] Handles { get; set; }
        public System.Collections.Generic.Dictionary<string, string> Parameters { get; set; }
    }

    public class HelloResult
    {
        /// <summary>Informational version of the Server DLL (Directory.Build.props), e.g. 0.1.0-test.3.</summary>
        public string Version { get; set; }
        public int Protocol { get; set; }
        public int Pid { get; set; }
        public string Document { get; set; }
        public bool DocumentRegistered { get; set; }
    }


    /// <summary>Drawing Link D1: one Advance Steel camera (ConstructionHelper.Camera). All lengths in mm, WCS.</summary>
    public class CameraItem
    {
        public int Index { get; set; }
        public double[] Origin { get; set; }
        public double[] XAxis { get; set; }
        public double[] YAxis { get; set; }
        /// <summary>Camera type (process filter), e.g. Overview, Anchor plan. Null = AS default.</summary>
        public string Type { get; set; }
        public string Description { get; set; }
        /// <summary>Drawing style: palette description (AstDetailsData.xml) or "location style" numbers, e.g. "3 37". Null = none (the camera will not be detailed).</summary>
        public string DrawingStyle { get; set; }
        /// <summary>Scale denominator (50 = 1:50). 0 = AS default.</summary>
        public double Scale { get; set; }
        /// <summary>Fixed XY extents when both &gt; 0, else automatic.</summary>
        public double SizeX { get; set; }
        public double SizeY { get; set; }
        /// <summary>Z clipping distances; a side is clipped when its value &gt; 0.</summary>
        public double ClipUpper { get; set; }
        public double ClipLower { get; set; }
    }

    public class CameraSyncRequest { public string ComponentId { get; set; } public CameraItem[] Items { get; set; } }

    public static class ErrorCodes
    {
        public const int ParseError = -32700;
        public const int MethodNotFound = -32601;
        public const int InvalidParams = -32602;
        public const int Internal = -32603;
        public const int NotReady = -32001;      // AS document not registered yet
        public const int Rejected = -32002;      // validation failed, nothing written
    }
}

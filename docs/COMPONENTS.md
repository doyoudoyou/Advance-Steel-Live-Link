# Components

Generated from the plug-in by `tools/list_components.py`; do not edit by hand.

121 components: 119 on the "AS Live Link" tab, 2 hidden (kept so old files still open).

Optional inputs are in *italics*. Every component that creates objects also ends with the optional inputs `bakeColor` and `bake`; they are left out below.

## Beams (13)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `Beam.ByCurve` | Create Advance Steel beams from any curve: lines become straight beams, arcs bent beams, polylines poly beams; other curves are approximated within the tolerance. | curve, section, *tolerance*, *approximation*, *orientation*, *refAxis*, *properties*, *angle*, *layer* | handle, status, kind, curveIndex, deviation |
| `Beam.RefAxis` | Click to pick the beam reference axis (Offset), section rotation (Angle, 45 degree steps) and Mirrored, like the Advance Steel beam dialog. Connect refAxis / mirror / angle to the beam component inputs of the same name. |  | refAxis, mirror, angle |
| `Beam.Split` | Create Advance Steel beams from curves split at points (like 'Split Beams' in Advance Steel, done in Grasshopper): every piece becomes its own beam. Lines, arcs and polylines only. gap leaves a space at every split point, half on each side. | curve, *splitPoints*, *gap*, section, *orientation*, *refAxis*, *angle*, *properties* | handle, status, pieces, curveIndex |
| `BentBeam.ByArc` | Create Advance Steel bent beams along arcs. (Dynamo's orientation and crossSectionMirror are not supported for bent beams.) | arc, section, *refAxis*, *properties*, *angle*, *layer* | handle, status |
| `BentBeam.ByStartPointEndPoint` | Create Advance Steel bent (arc) beams through start, a point on the arc, and end. | startPoint, pointOnArc, endPoint, section, *refAxis*, *properties*, *angle*, *layer* | handle, status |
| `PolyBeam.ByPolyCurve` | Create Advance Steel poly beams from open polylines. | polyCurve, section, *refAxis*, *zAxis*, *properties*, *angle*, *layer*, *mirror* | handle, status |
| `Section.List` | Drop-down of Advance Steel section sizes. Right-click > Section type to choose the profile table; outputs the full section string for any 'section' input. Loading or changing the list needs Advance Steel connected. |  |  |
| `StraightBeam.ByLine` | Create Advance Steel straight beams along lines. | line, *orientation*, section, *properties*, *angle*, *layer* | handle, status |
| `StraightBeam.ByStartPointDirectionLength` | Create Advance Steel straight beams from a start point, a direction and a length. | start, direction, *orientation*, *length*, section, *refAxis*, *properties*, *angle*, *layer* | handle, status |
| `StraightBeam.ByStartPointEndPoint` | Create Advance Steel straight beams (live). Section format: Type#@§@#Size. | startPoint, endPoint, section, *refAxis*, *zAxis*, *mirror*, *properties*, *angle*, *layer* | handle, status |
| `UnFoldedBeam.ByArc` | Curved-plate beam whose section is an arc (up to 360 deg open) drawn at the start point, square to the beam. | arc, *orientation*, startPoint, endPoint, thickness, *layer* | handle, status |
| `UnFoldedBeam.ByPolyCurve` | Folded-plate beam from an open section curve (lines and tangent arcs) drawn at the start point, square to the beam. Thickness goes on the right of the curve direction. | polyCurve, *orientation*, startPoint, endPoint, thickness, *layer* | handle, status |
| `UnFoldedBeam.ByThreePointArc` | Curved-plate beam whose section is the arc through three points (drawn at the start point, square to the beam). | startPointCurve, pointOnCurve, endPointCurve, *orientation*, startPoint, endPoint, thickness, *layer* | handle, status |

## Plates (9)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `FoldedPlate.ByPolygons` | Advance Steel folded plate from planar closed polylines. One folded plate per branch: the first polyline is the main plate, each later one must share an edge (or part of one) with an earlier one; that edge is the fold line. | polygons, thickness, *radiusFactor*, *justification*, *properties*, *layer* | handle, status |
| `FoldedPlate.Twisted` | Advance Steel twisted folded plate between two curves (AS command Twisted folded plate). Each change rebuilds the plate in AS (new handle), so it is slower than the other plate components. | curveA, curveB, *divisions*, *thickness*, *justification*, *radiusFactor*, *properties*, *layer*, *flip* | handle, status |
| `Plate.ByFace` | Create Advance Steel plates from planar Surface / Brep faces (one plate per face, outer boundary; curved edges approximated). | brep, thickness, *tolerance*, *side*, *properties*, *layer* | handle, status, face, deviation, openings |
| `Plate.ByLengthEdge` | Rectangular plate with one edge on a line and the given width, on the side line x normal (as Dynamo). The normal must be square to the line. | line, normal, width, thickness, *properties*, *layer* | handle, status |
| `Plate.ByPolygon` | Create Advance Steel plates (live) from closed planar polylines. | polygon, thickness, *properties*, *layer* | handle, status |
| `Plate.ByRectanglarByCS` | Rectangular plate on a plane: length along the plane X axis, width along Y. corner: 0..3 puts the plane origin at a plate corner (Dynamo convention, see description of the corner input), anything else centres the plate. Unlike Dynamo, the plane's X axis is used (Dynamo keeps only origin and Z and lets AS pick X). | coordinateSystem, length, width, *corner*, thickness, *properties*, *layer* | handle, status |
| `Plate.ByRectanglarByPointandNormal` | Rectangular plate at a point with a normal. The length runs along the X axis Advance Steel picks for that normal (AutoCAD arbitrary-axis rule; horizontal plates: world X). corner as Plate.ByRectanglarByCS. | origin, normal, length, width, *corner*, thickness, *properties*, *layer* | handle, status |
| `Plate.ByThreePoints` | Rectangular plate from an origin, a point along X (sets the first edge) and a point in the approximate Y direction (only its distance square to the first edge is used). | orginPoint, xDirectionPoint, yDirectionPoint, thickness, *properties*, *layer* | handle, status |
| `Plate.ByTwoDiagonalPointsByCS` | Rectangular plate with edges along the plane X / Y axes and two opposite corners at the given points. Both points must lie in a plane parallel to the CS (within 0.1 mm). | cs, cornerPoint1, cornerPoint2, thickness, *properties*, *layer* | handle, status |

## Features (32)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `BeamCope.ByRectangularOrthoCope` | Cope a beam end (Advance Steel BeamNotch2Ortho). Side is beam-local: upper cuts the half opposite the beam ZAxis. Depth is measured from the section centre line to the cut edge. | beam, end, side, length, depth, *cornerType*, *cornerRadius* | handle, status |
| `BeamCut.AtObject` | Advance Steel 'Cut at object' (joint FitterJoint): cut beamToCut back where it meets cutAgainst (cutAgainst is not changed). Straight or bent beams. | cutAgainst, beamToCut, *cutType*, *gap*, *straightCut*, *switchSide*, *createWeld*, *weldThickness*, *parameters* | joint, status |
| `BeamCut.Mitre` | Advance Steel 'Mitre' (joint FitterJoint2): cut two beams that meet at the bisecting plane. Straight or bent beams. | cutAgainst, beamToCut, *gap*, *bisectingLine*, *createWeld*, *weldThickness*, *parameters* | joint, status |
| `BeamPlaneCut.ByCS` | Cut a straight beam with a plane (Advance Steel BeamShortening). The side the plane Z axis points to is removed. | element, coordinateSystem | handle, status |
| `BeamPlaneCut.ByEndValue` | Cut a length off the end of a straight beam, square to the beam axis (Advance Steel BeamShortening). | element, shorteningLength | handle, status |
| `BeamPlaneCut.ByPointAndNormal` | Cut a straight beam with a plane given by a point and a normal; the side the normal points to is removed. | element, origin, normal | handle, status |
| `BeamPlaneCut.ByStartValue` | Cut a length off the start of a straight beam, square to the beam axis (Advance Steel BeamShortening). | element, shorteningLength | handle, status |
| `BeamPolycut.ByCircle` | Circular cut through a straight beam along the circle normal (Advance Steel draws it as an inscribed polygon). | element, circle, lengthVec, *corner* | handle, status |
| `BeamPolycut.ByLengthWidth` | Rectangular cut through a straight beam: insert point, normal (cut direction, through all material) and lengthVec (rectangle length direction). corner as Plate.ByRectanglarByCS: 0 = rectangle extends +length +width from the point, 1 = -L +W, 2 = -L -W, 3 = +L -W, other = centred. | element, rectangleInsertPoint, normal, lengthVec, length, width, *corner* | handle, status |
| `BeamPolycut.ByRadius` | Circular cut through a straight beam along the normal, through all material (Advance Steel draws it as an inscribed polygon). | element, circularInsertPoint, normal, lengthVec, radius, *corner* | handle, status |
| `BeamPolycut.ByRectangle` | Cut a rectangle through a straight beam along the rectangle normal. Unlike Dynamo there is no corner input: the rectangle is cut where it is drawn. | element, rectangle, *lengthVec* | handle, status |
| `BeamPolycut.FromListCurves` | Cut a closed polygon through a straight beam; the polygon is joined from straight segments (one cut per branch). | element, curves, *lengthVec* | handle, status |
| `BeamPolycut.FromPolyCurve` | Cut a closed polygon through a straight beam (Advance Steel BeamMultiContourNotch). The cut goes through ALL material along the curve's normal (e.g. a curve on the top face cuts flanges and web). | element, polyCurve, *lengthVec* | handle, status |
| `BeamShorten.AtUCS` | Advance Steel 'Shorten at UCS': cut straight or bent beams at the XY plane of a coordinate system and remove the part beyond it on the chosen end. The plane must cross the beam's system line. | element, ucs, *end* | handle, status |
| `PlateHoles.CircularBlindHoleByCS` | Circular pattern of blind holes in a plate. | element, coordinateSystem, *noOfHolesX*, radius, diameterHole, blindHoleDepth | handle, status |
| `PlateHoles.CircularHoleByCS` | Circular pattern of round through-holes in a plate (Advance Steel ConnectionHolePlate + CircleArranger). The plane must be parallel to the plate; its origin (projected onto the plate) is the circle centre. | element, coordinateSystem, *noOfHolesX*, radius, diameterHole | handle, status |
| `PlateHoles.CircularPunchMarkByCS` | Circular pattern of punch marks on a plate (manufacturing marks; they do not cut the body). | element, coordinateSystem, *noOfHolesX*, radius | handle, status |
| `PlateHoles.CircularSlottedHoleByCS` | Circular pattern of slotted through-holes in a plate; the slots run along the circle. | element, coordinateSystem, *noOfHolesX*, radius, diameterHole, slotLength, *slotDirection* | handle, status |
| `PlateHoles.CircularSunkHoleByCS` | Circular pattern of countersunk through-holes in a plate (Advance Steel sunk bolt hole). | element, coordinateSystem, *noOfHolesX*, radius, diameterHole, sunkDiameter, holeDepth, holeTaper | handle, status |
| `PlateHoles.CircularThreadedHoleByCS` | Circular pattern of threaded holes in a plate. | element, coordinateSystem, *noOfHolesX*, radius, diameterHole, *threadTappingRight*, tappingHoleSize, threadHoleDepth, *threadTaper* | handle, status |
| `PlateHoles.RectBlindHoleByCS` | Rectangular pattern of blind holes in a plate. | element, coordinateSystem, *noOfHolesX*, *noOfHolesY*, spacingBoltsX, spacingBoltsY, diameterHole, blindHoleDepth | handle, status |
| `PlateHoles.RectHoleByCS` | Rectangular pattern of round through-holes in a plate (Advance Steel ConnectionHolePlate). The plane must be parallel to the plate; its origin is projected onto the plate and its X axis gives the pattern direction. | element, coordinateSystem, *noOfHolesX*, *noOfHolesY*, spacingBoltsX, spacingBoltsY, diameterHole | handle, status |
| `PlateHoles.RectPunchMarkByCS` | Rectangular pattern of punch marks on a plate (manufacturing marks; they do not cut the body). | element, coordinateSystem, *noOfHolesX*, *noOfHolesY*, spacingBoltsX, spacingBoltsY | handle, status |
| `PlateHoles.RectSlottedHoleByCS` | Rectangular pattern of slotted through-holes in a plate. | element, coordinateSystem, *noOfHolesX*, *noOfHolesY*, spacingBoltsX, spacingBoltsY, diameterHole, slotLength, *slotDirection* | handle, status |
| `PlateHoles.RectSunkHoleByCS` | Rectangular pattern of countersunk through-holes in a plate (Advance Steel sunk bolt hole). | element, coordinateSystem, *noOfHolesX*, *noOfHolesY*, spacingBoltsX, spacingBoltsY, diameterHole, sunkDiameter, holeDepth, holeTaper | handle, status |
| `PlateHoles.RectThreadedHoleByCS` | Rectangular pattern of threaded holes in a plate. | element, coordinateSystem, *noOfHolesX*, *noOfHolesY*, spacingBoltsX, spacingBoltsY, diameterHole, *threadTappingRight*, tappingHoleSize, threadHoleDepth, *threadTaper* | handle, status |
| `PlatePolycut.ByLengthAndWidth` | Rectangular cut inside a plate (Advance Steel PlateFeatContour). The cut must lie fully inside the plate (use PlatePolycut.FromPolyCurve for edge notches). | element, length, width, *xOffset*, *yOffset*, *corner* | handle, status |
| `PlatePolycut.ByRadius` | Circular cut inside a plate (Advance Steel PlateFeatContour, drawn as an inscribed polygon: 16 sides at r40, 32 at r60). The cut must lie fully inside the plate. | element, radius, *xOffset*, *yOffset*, *corner* | handle, status |
| `PlatePolycut.FromListCurves` | Cut a closed polygon out of a plate; the polygon is joined from a list of line segments in sequence (one cut per branch). | element, curves, *lengthVec* | handle, status |
| `PlatePolycut.FromPolyCurve` | Cut a closed polygon out of a plate (Advance Steel PlateContourNotch). The curve is projected onto the plate along its normal and may cross the plate edge (makes a notch). | element, polyCurve, *lengthVec* | handle, status |
| `PlateVertexCut.ByChamfer` | Straight corner cut on a plate (Advance Steel PlateFeatVertFillet, straight). length1 and length2 are measured along the two edges at the corner. | element, length1, length2, *cornerIndex* | handle, status |
| `PlateVertexCut.ByRadius` | Rounded corner on a plate (Advance Steel PlateFeatVertFillet). filletType 0 = convex (rounded outward), 1 = concave (quarter-circle notch). | element, radius, *filletType*, *cornerIndex* | handle, status |

## Bolts (12)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `CircularAnchorPattern.AtCentrePoint` | Anchors evenly spaced on a circle around a point in the plane of anchorCS (AS default M20). | point, *anchorCS*, radius, objectsToConnect, *anchorBoltConnectionType*, *noOfAnchors*, *anchorDiameter*, *anchorLength*, *anchorStandard*, *anchorGrade* | handle, status |
| `CircularAnchorPattern.ByCircle` | Anchors evenly spaced on a circle; referenceVector gives the pattern X direction. | circle, referenceVector, objectsToConnect, *anchorBoltConnectionType*, *noOfAnchors*, *anchorDiameter*, *anchorLength*, *anchorStandard*, *anchorGrade* | handle, status |
| `CircularBoltPattern.AtCentrePoint` | Bolts evenly spaced on a circle around a point, in the plane of boltCS. Advance Steel chooses the start angle (the pattern is symmetric about the CS Y axis). | point, *boltCS*, *radius*, *objectsToConnect*, *boltConnectionType*, *noOfBolts*, *diameter* | handle, status |
| `CircularBoltPattern.ByCircle` | Bolts evenly spaced on a circle. referenceVector gives the pattern X direction (projected onto the circle plane); Y = normal x X, as Dynamo. | circle, referenceVector, *objectsToConnect*, *boltConnectionType*, *noOfBolts*, *diameter* | handle, status |
| `CircularShearStudsPattern.AtCentrePoint` | Shear studs evenly spaced on a circle around a point on the part face; studs point along the CS Z axis. | connectionPoint, *shearStudCS*, patternRadius, objectToConnect, studLength, studDiameter, *noOfShearStudsInCircle*, *shearStudConnectionType* | handle, status |
| `CircularShearStudsPattern.ByCircle` | Shear studs evenly spaced on a circle drawn on the part face; studs point along the circle normal. | circle, referenceVector, objectToConnect, studLength, studDiameter, *noOfShearStudsInCircle*, *shearStudConnectionType* | handle, status |
| `RectangularAnchorPattern.AtCentrePoint` | Rectangular anchor bolt pattern centred on a point, through base plates / beams. Optional anchor diameter / length / standard / grade; empty = Advance Steel defaults (M20 x 300 holding-down bolt in the GBR template). | connectionPoint, *boltCS*, *noOfBoltsX*, *noOfBoltsY*, spacingX, spacingY, objectsToConnect, *boltConnectionType*, *anchorDiameter*, *anchorLength*, *anchorStandard*, *anchorGrade* | handle, status |
| `RectangularAnchorPattern.ByRectangle` | Anchor grid on a rectangle: corner anchors on the rectangle corners, the rest evenly spaced (same rule as RectangularBoltPattern.ByRectangle, measured for bolts). A single anchor in a direction sits at the middle. | rectangle, *noOfBoltsX*, *noOfBoltsY*, objectsToConnect, *boltConnectionType*, *anchorDiameter*, *anchorLength*, *anchorStandard*, *anchorGrade* | handle, status |
| `RectangularBoltPattern.AtCentrePoint` | Create rectangular bolt patterns centred on a plane origin. Standalone patterns (not attached to parts). | plane, nx, ny, dx, dy, diameter, *connectTo*, *location* | handle, status |
| `RectangularBoltPattern.ByRectangle` | Bolt grid on a rectangle: the corner bolts sit on the rectangle corners and the rest are evenly spaced (measured AS behaviour, debug.boltrectdef). A single bolt in a direction sits at the middle. | rectangle, *noOfBoltsX*, *noOfBoltsY*, *objectsToConnect*, *boltConnectionType*, *diameter* | handle, status |
| `RectangularShearStudsPattern.AtCentrePoint` | Rectangular pattern of shear studs welded to a beam or plate face. The pattern is centred on the point; studs point along the plane normal (Z). | connectionPoint, *shearStudCS*, objectToConnect, studLength, studDiameter, *noOfShearStudsX*, *noOfShearStudsY*, studSpacingX, studSpacingY, *shearStudConnectionType* | handle, status |
| `RectangularShearStudsPattern.ByRectangle` | Shear stud grid on a rectangle drawn on the part face: corner studs on the rectangle corners, the rest evenly spaced. Studs point along the rectangle normal (first edge x second edge). | rectangle, objectToConnect, studLength, studDiameter, *noOfShearStudsX*, *noOfShearStudsY*, *shearStudConnectionType* | handle, status |

## Welds (2)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `WeldLine.ByPolyCurve` | Create Advance Steel weld lines along polylines, connecting beams / plates. Closed curves make closed weld lines. Welds have no body. | polyCurve, objectsToConnect, *connectionType* | handle, status |
| `WeldPoint.ByPoint` | Create Advance Steel weld points connecting beams / plates. Welds have no body; check them in AS by their connections. | point, objectsToConnect, *connectionType* | handle, status |

## Joints (5)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `Joint.ByInputs` | Create an Advance Steel joint (connection box) between existing straight beams. One joint per branch of steelObjects, handles in the order Joint.Catalog 'selection' gives. Optional parameters as 'Name value' lines (names from Joint.Deconstruct). Members whose system lines are more than 600 mm apart are refused (Advance Steel itself would still build a joint). | joint, steelObjects, *parameters*, *point* | handle, status |
| `Joint.Catalog` | Advance Steel joints from the Connection Vault palette (ConnectionVaultData.xml). Feed a name into Joint.ByInputs; 'selection' is the input order Advance Steel asks for. Read only. | *filter* | name, description, selection, category |
| `Joint.Deconstruct` | Read Advance Steel joints: name, input objects, created objects and every parameter (name, value, type). Empty input = every joint in the model. Created-object handles change whenever Advance Steel rebuilds the joint. Read only. | *joint* | joint, name, inputs, created, parameters, types, owner |
| `Joint.List` | Drop-down of Advance Steel joint names from the Connection Vault palette. Connect to Joint.ByInputs 'joint'. Right-click > Joint category to narrow the list. Read only; works without Advance Steel. |  |  |
| `Joint.SetParameters` | Change parameters of existing Advance Steel joints (e.g. placed by hand). Advance Steel rebuilds the joint, so its created objects get new handles. Deleting this component restores the original values; Bake keeps them. Joints made by Joint.ByInputs are refused: use its parameters input. | joint, parameters | handle, status |

## Modify (12)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `AS.Move` | Move Advance Steel objects along a vector, like the native Move: one moved object per geometry / motion pair (longest list). The moved objects are new, real Advance Steel objects (with their cuts, holes, bolts) linked to this component; the input objects stay where they are. Changes rebuild them, deleting the component erases them, Bake keeps them. | geometry, *motion* | geometry, status, transform |
| `AS.Rotate` | Rotate Advance Steel objects in a plane, like the native Rotate: one rotated object per geometry / angle / plane set (longest list). The rotated objects are new, real Advance Steel objects (with their cuts, holes, bolts) linked to this component; the input objects stay where they are. Changes rebuild them, deleting the component erases them, Bake keeps them. | geometry, *angle*, *plane* | geometry, status, transform |
| `Anchor.SetSize` | Change diameter, length, standard or grade of existing anchor patterns. Without a length AS picks its table length for the diameter; sizes outside the AS anchor table are refused. Works on existing objects (not on ones created by a Live Link component). Only connected values change. Deleting this component restores the original; Bake keeps the change. | steelObject, *diameter*, *length*, *standard*, *grade* | handle, status |
| `AsObjects.CopyToPoints` | Copy Advance Steel objects (beams, plates, bolts... with their cuts and holes) to every insertion point. The objects' base plane (origin + baseNormal) is moved onto each insertion plane (point + normal, turned by rotation). The copies are real Advance Steel objects, linked: changes rebuild them, deleting the component erases them, Bake keeps them. | objects, *origin*, *baseNormal*, insertionPoint, *normal*, *rotation* | handle, status, copies |
| `Beam.SetSection` | Change the section of existing straight, bent or poly beams. Unknown sections are refused (Advance Steel itself accepts any name and produces a broken beam). Works on existing beams (not on beams created by a Live Link component). Deleting this component restores the original; Bake keeps the change. | beamElement, sectionName | handle, status |
| `Beam.SetSystemLineEndPoint` | Move the system line end point of existing straight beams. Works on existing beams (not on beams created by a Live Link component). Deleting this component restores the original; Bake keeps the change. | steelObject, point | handle, status |
| `Beam.SetSystemLineStartPoint` | Move the system line start point of existing straight beams. Works on existing beams (not on beams created by a Live Link component). Deleting this component restores the original; Bake keeps the change. | steelObject, point | handle, status |
| `Bolt.SetLayout` | Change the arrangement of existing bolt patterns: nx / ny / dx / dy for rectangular, count / radius for circular. The holes follow (bolts are reconnected); every bolt must stay on every connected part. Works on existing objects (not on ones created by a Live Link component). Only connected values change. Deleting this component restores the original; Bake keeps the change. | steelObject, *nx*, *ny*, *dx*, *dy*, *count*, *radius* | handle, status |
| `Bolt.SetSize` | Change diameter, standard, grade, bolt assembly or hole tolerance of existing bolt patterns. The combination must be in the Advance Steel bolt table of the active region. Works on existing objects (not on ones created by a Live Link component). Only connected values change. Deleting this component restores the original; Bake keeps the change. | steelObject, *diameter*, *standard*, *grade*, *assembly*, *holeTolerance* | handle, status |
| `Plate.SetPolygonContour` | Replace the outer contour of existing plates. The polygon must lie on the plate's plane and not cross itself; with vertex cuts it must keep the vertex count; connected bolts / anchors / studs / welds must stay on the plate. Works on existing plates (not on plates created by a Live Link component). Deleting this component restores the original; Bake keeps the change. | steelObject, polygon | handle, status |
| `Plate.SetThickness` | Change the thickness of existing plates (> 0). Works on existing plates (not on plates created by a Live Link component). Deleting this component restores the original; Bake keeps the change. | steelObject, thickness | handle, status |
| `Weld.SetProperties` | Change existing weld points / weld lines: seam thickness and weld type of the upper and lower seam, weld texts and prefix. Weld types: kTWeld (fillet, AS default), kVWeld, kIWeld, kHVWeld, ... Works on existing objects (not on ones created by a Live Link component). Only connected values change. Deleting this component restores the original; Bake keeps the change. | steelObject, *thicknessUpper*, *thicknessLower*, *typeUpper*, *typeLower*, *mainText*, *doubleText*, *prefix* | handle, status |

## Extract (3)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `Beam.GetBeamLine` | System line and data of existing straight, bent and poly beams (poly beams: straight segments only). | steelObject | line, startPoint, endPoint, section, length, systemLength, weight, type, vector |
| `Beam.GetPointFromStart` | Point on the system line at a distance from the start of an existing beam (negative distance = from the end, as Beam.GetPointFromEnd). | steelObject, distance | point |
| `Plate.GetPhysicalLengthAndWidth` | Contour, thickness and sizes of existing plates. | steelObject | contour, thickness, plane, length, width, circumference, weight |

## Properties (6)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `Coating.List` | Drop-down of the Advance Steel coatings (Coating table) (database of the active region). Outputs the value Advance Steel stores; connect it to Property.ByValues. Right-click > Reload from Advance Steel. |  |  |
| `Material.List` | Drop-down of the Advance Steel materials (Material table) (database of the active region). Outputs the value Advance Steel stores; connect it to Property.ByValues. Right-click > Reload from Advance Steel. |  |  |
| `ModelRole.List` | Drop-down of the Advance Steel model roles (ModelRole table) (database of the active region). Outputs the value Advance Steel stores; connect it to Property.ByValues. Right-click > Reload from Advance Steel. |  |  |
| `Property.ByValues` | Advance Steel properties as named inputs (Naming / Material tabs). Connect the output to the 'properties' input of a beam or plate component (or Property.SetObjectProperty). Empty inputs are left as Advance Steel sets them. | *name*, *singlePartPrefix*, *singlePartNumber*, *assemblyPrefix*, *assemblyNumber*, *material*, *coating*, *modelRole*, *lotPhase*, *commodity*, *freeRemark* | properties |
| `Property.GetObjectProperties` | Material, Note, Coating, Denotation, Assembly, ItemNumber, Role and user attributes 1..10 of existing AS objects. Read only. | steelObject | material, note, coating, denotation, assembly, itemNumber, userAttributes, properties, role |
| `Property.SetObjectProperty` | Set string properties of existing AS objects (e.g. from SelectAdvanceSteelObjects). Deleting this component restores the original values; Bake keeps them. Objects created by a Live Link component are refused: use its properties input. | steelObject, properties | handle, status |

## Assembly (2)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `Assembly.Deconstruct` | Read the assemblies of Advance Steel parts: main part, members (beams and plates) and assembly number. Read-only. | steelObjects, *mode* | mainPart, assemblyNumber, members, assemblyIndex |
| `Assembly.SetMainPart` | Make each part the main part of its assembly (AS clears the old one). Changes existing objects; not undone when the component is deleted. | steelObjects | status, previousMain |

## Selection (16)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `AS.BlockList` | Drop-down of the blocks made in the Advance Steel drawing (AutoCAD blocks; note AS 2027 leaves AS plates / beams out of BLOCK). Outputs 'AS:<name>'; connect to Block.ToAS 'block', which inserts that block as it is. The list is re-read from Advance Steel every time it is opened (or right-click > Reload from Advance Steel). |  |  |
| `AS.UCS` | Working plane from the current Advance Steel UCS, captured once: when the component is placed, or right-click > Capture UCS from AS. Later UCS changes in AS do not affect it (capture again to update). Saved with the canvas. |  | plane, name, normal |
| `Arc.FromAS` | Arcs drawn in the Advance Steel drawing (AutoCAD entities in model space). Select them in AS and right-click > Get selection from AS, or give layer names. Read on every solve (Recompute after editing in AS). Read only. | *layers* | arc, handle, layer |
| `BakeToAS` | Bake many Live Link objects at once: connect AS handles from any components, then set bake to true (a button works) or right-click > Bake now. Every component that owns one of the handles is baked as a whole (link cut, objects stay in Advance Steel). | *steelObjects*, *lock* | components, bakedCount, unlinked, missing |
| `Block.ToAS` | Send a Rhino block definition (picked by name) to the Advance Steel drawing as an AutoCAD block of the same name and insert it at every insertion point. The block's own origin is the base point; the block's Z axis follows the matching normal. Only curves inside the block are sent (nested blocks are flattened). Linked: changes update the block and its insertions, editing the Rhino block updates it, deleting the component erases them, Bake keeps them. | block, insertionPoint, *normal*, *rotation*, *layer* | handle, status |
| `Brep.ToAS` | Draw Grasshopper Breps / surfaces in the Advance Steel drawing as AutoCAD 3D solids (closed Breps) or surfaces (open), exact NURBS with trims. Linked like other Live Link components: changes redraw them, deleting the component erases them, Bake (or BakeToAS) keeps them as plain AutoCAD solids / surfaces. | brep, *layer* | handle, status |
| `Circle.FromAS` | Circles drawn in the Advance Steel drawing (AutoCAD entities in model space). Select them in AS and right-click > Get selection from AS, or give layer names. Read on every solve (Recompute after editing in AS). Read only. | *layers* | circle, handle, layer |
| `Curve.FromAS` | Curves (lines, arcs, circles, ellipses, polylines, splines) drawn in the Advance Steel drawing (AutoCAD entities in model space). Select them in AS and right-click > Get selection from AS, or give layer names. Read on every solve (Recompute after editing in AS). Read only. | *layers* | curve, handle, layer |
| `Curve.ToAS` | Draw Rhino / Grasshopper curves in the Advance Steel drawing as AutoCAD entities (Line, Arc, Circle, Polyline, 3D Polyline, Spline) on a layer. Linked like other Live Link components: changes redraw them, deleting the component erases them, Bake (or BakeToAS) keeps them as plain entities. | curve, *layer* | handle, status, kind |
| `FindLinkedComponent` | Select objects in Advance Steel, then set run to true (or right-click > Find from AS selection). Selects and zooms to the Grasshopper components that own them. | *run* | components, componentIds, steelObjects, unlinked, notInThisDocument |
| `GetSteelObjectsByType` | All Advance Steel objects of the given types in the current model. Re-reads the model on every solve (double-click to refresh). | *objectTypes* | steelObjects, type, linked |
| `Point.FromAS` | Points drawn in the Advance Steel drawing (AutoCAD entities in model space). Select them in AS and right-click > Get selection from AS, or give layer names. Read on every solve (Recompute after editing in AS). Read only. | *layers* | point, handle, layer |
| `Point.ToAS` | Draw Grasshopper points in the Advance Steel drawing as AutoCAD POINT entities on a layer. Linked like other Live Link components: changes redraw them, deleting the component erases them, Bake (or BakeToAS) keeps them as plain points. How points look follows the drawing's PDMODE / PDSIZE. | point, *layer* | handle, status |
| `Rhino.BlockList` | Drop-down of the Rhino block definitions in the active document. Connect to Block.ToAS 'block'. Follows blocks added, renamed or deleted in Rhino; right-click > Reload Rhino blocks to refresh by hand. |  |  |
| `SelectAdvanceSteelObjects` | Objects selected in Advance Steel. Select them in AS, then right-click this component > Get selection from AS. The handles are saved with the definition. |  | steelObjects, type, linked |
| `SelectionFilter.FilterSelectionByType` | Keep only the handles whose Advance Steel type is in objectTypeFilters. Handles not in the model are dropped with a warning. | steelObjects, objectTypeFilters | steelObjects, type, linked |

## Drawing (7)

| Component | What it does | Inputs | Outputs |
|---|---|---|---|
| `Camera.ByBoundingBox` | Advance Steel cameras (live) that show exactly the content of world-aligned boxes, looking from one side (Top, Bottom, Front, Back, Left, Right). Size and clipping come from the box. | box, *view*, *drawingStyle*, *scale*, *cameraType*, *description*, *clipUpper*, *clipLower* | handle, status |
| `Camera.ByCS` | Advance Steel cameras (live) from planes. The camera looks against the plane Z axis; the drawing X / Y follow the plane X / Y. | coordinateSystem, *xCameraSize*, *yCameraSize*, *drawingStyle*, *scale*, *cameraType*, *description*, *clipUpper*, *clipLower* | handle, status |
| `Camera.GetCameraProperties` | Read Advance Steel cameras: extents (Dynamo: Camera.GetCameraExtents), clipping (Dynamo: Camera.GetCameraClipping), type, drawing style, scale. Read only. | *steelObject* | handle, coordinateSystem, X_Length, Y_Length, Nearside_Clipping, Farside_Clipping, cameraType, drawingStyle, scale, linked |
| `Drawing.Preflight` | Before running an Advance Steel drawing process: which parts are not numbered or have no Model Role, which cameras have no drawing style (processes skip them silently), and which drawings already exist. Read only. | *steelObject* | ready, issues, notNumbered, noRole, cameraNoStyle, drawings |
| `Drawing.ProcessList` | Drawing processes from the Advance Steel Drawing Processes palette (astprocessesdata_User.xml when present, else AstProcessesData.xml). Feed a description or its number into Drawing.RunProcess. Read only. | *filter* | description, number, category |
| `Drawing.RunProcess` | Run an Advance Steel drawing process on objects / cameras: saves the model, numbers it, runs the process and lists the new drawing files. Runs only when 'run' changes from false to true; every run makes NEW drawings. Drawings are never deleted by this component. | process, *steelObject*, *number*, *mainParts*, *run* | drawings, log, runRecord |
| `DrawingStyle.List` | Drawing styles from the Advance Steel Drawing Styles palette (Standard group). Feed a description or the 'location style' numbers into a camera's drawingStyle. Read only. | *filter* | description, numbers, category |

## Hidden (2)

- `Block.ToAS (curves)`: Create an AutoCAD block in the Advance Steel drawing from Rhino curves and insert it at every insertion point. The block's Z axis follows the matching normal. Linked: changes update the block and its insertions, deleting the component erases them, Bake keeps them.
- `TaperedBeam.ByStartPointEndPointHeights`: Create Advance Steel tapered (welded) beams whose height changes from start to end.

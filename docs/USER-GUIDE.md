# User guide

English | [繁體中文](zh-TW/USER-GUIDE.md)

Install the plug-in and the server first: see [INSTALL](INSTALL.md). Inputs and outputs of every component are in [COMPONENTS](COMPONENTS.md).

## Three kinds of component

| Kind | Effect on the model | When you delete the component |
|---|---|---|
| **Create**: beams, plates, bolts, welds, cuts, holes, joints, cameras, `*.ToAS` | Creates linked objects | Its objects are deleted |
| **Modify**: properties, beam ends, section, plate contour, bolt size | Changes objects that already exist | The original values come back |
| **Read**: selection, extract, lists, `*.FromAS` | None | Nothing happens |

`Assembly.SetMainPart` is an exception: deleting it does not restore the previous main part.

Creating components output a `handle` for each object. Connect it to the `element` or `objectsToConnect` input of cuts, holes, bolts and welds.

## How the link behaves

**Units.** Grasshopper values use the Rhino document units and are converted to millimetres.

**Changing an input** deletes the object and creates it again, so its handle changes. Cuts, holes and bolts connected in Grasshopper are rebuilt on the new object. Unchanged objects are not touched.

**All or nothing.** If one item in a list is not valid, nothing in that list is written. The message names the item, for example `#2: ...`.

**Data trees.** Each branch keeps its own objects. When a branch disappears, its objects are deleted.

**Preview.** Turning off a component's preview also hides its objects in Advance Steel.

**Colour.** Linked objects are shown in orange (colour 30) until they are baked. Selecting a component highlights its objects in Advance Steel.

### What removes objects and what keeps them

| Action | Result |
|---|---|
| Delete or disable the component | Objects are deleted, modifications are undone |
| Clear a required input | Same as deleting the component |
| Enable the component again, or Undo | Objects are created again with new handles |
| Close the definition or Rhino | Everything stays and reconnects when you open the same file |
| Copy an object inside Advance Steel | The copy is yours; Live Link never changes or deletes it |
| **Bake** | The link is removed and the objects stay |

**After reopening a definition**, beams, plates and other steel objects made in an *earlier* session are only unlinked when you delete or disable their component. This protects work you did in Advance Steel in between. If you then enable the component again, it creates a second set on top of the first. Objects that were rebuilt in the current session are deleted as usual, and so are AutoCAD entities from `Curve.ToAS` and `Block.ToAS`.

### Bake

- Right-click a component and choose **Bake to AS**, connect a button to its `bake` input, or use the `BakeToAS` component for several at once.
- `bakeColor` sets the colour after baking. Without it the objects return to ByLayer.
- A baked beam, plate or bolt component makes a new linked copy at the next solution. Cut, hole and property components lock themselves instead.
- `BakeToAS` also bakes the components downstream and locks everything, so no copy is made.
- If you bake a cut but not its beam, the cut disappears when the beam is next rebuilt. Bake both.

## Common workflows

**Model from scratch.** Create beams or plates, then connect their `handle` to cuts, holes, bolts and welds.

**Add to an existing model.** Select objects in Advance Steel, then right-click `SelectAdvanceSteelObjects` and choose **Get selection from AS**. Separate beams and plates with `SelectionFilter.FilterSelectionByType`, then connect cuts or bolts. Deleting those components removes only what they added.

**Follow existing geometry.** Read it with `Beam.GetBeamLine`, `Beam.GetPointFromStart` or `Plate.GetPhysicalLengthAndWidth`, and feed it into the creating components.

**Change existing objects.** Use the components in **Modify**, or `Property.SetObjectProperty`. Bake to keep the change. Two components cannot control the same value of the same object.

**Copy steel objects to many points.** Use the copy component in **Modify**. It creates real Advance Steel parts, with their cuts, holes and bolts. Advance Steel parts cannot be put inside an AutoCAD block, so `Block.ToAS` cannot do this.

## Things to know

### Sections, materials and properties

- `section` needs the full Advance Steel name, for example `Universal Beam BS EN10210-2 1990#@§@#UB254X146X31`. `Section.List` gives you a drop-down.
- Material, coating and model role are checked against the database of the active region. `Material.List`, `Coating.List` and `ModelRole.List` list the valid values.
- `Property.ByValues` builds the text for the `properties` input.
- If you change a linked object's property in Advance Steel, the next rebuild overwrites it.

### Corner numbers

For rectangular plates and cuts, `corner` says where the shape lies from the insertion point. These are measured positions; the labels in Dynamo differ.

| corner | Position |
|---|---|
| 0 | +length, +width |
| 1 | −length, +width |
| 2 | −length, −width |
| 3 | +length, −width |
| −1 (default) | centred |

### Cuts and holes

- Plane cuts remove the side the normal points to.
- `BeamPolycut.*` cuts through the whole beam and works on straight beams only.
- `PlatePolycut.ByLengthAndWidth` and `ByRadius` measure their offsets from the first vertex of the plate contour, and the cut must lie fully inside the plate. To cut across an edge, use `PlatePolycut.FromPolyCurve`.
- Advance Steel turns circular cuts into polygons, so the volume is slightly off.

### Bolts, anchors, studs and welds

- Every bolt, anchor and stud must hit solid material of every connected part. Advance Steel accepts misplaced ones silently, so the component refuses them.
- Circular anchor patterns need a `radius`.
- Empty anchor sizes use the Advance Steel defaults.
- `WeldPoint` must lie within 1 mm of each connected part. `WeldLine` creates a double-sided weld, so its length reads back doubled.

### Beams and plates

- Bent beams have no `zAxis` input, because it would change the geometry.
- For `UnFoldedBeam.*`, draw the section at the start of the beam and perpendicular to it. Arcs must be tangent to the neighbouring segments.
- `FoldedPlate.*` uses native Advance Steel commands. Rebuilding is slower and the view may move for a moment.
- `FoldedPlate.Twisted`: use `flip` to put the thickness on the other side.

### Changing existing beams and plates

- Only straight beams can have their ends moved. Cuts follow. Bolts, anchors and studs follow only when they connect to that beam alone.
- Moving a beam end is refused when a bolt also goes through another part, when there is a weld, or when a connector would end up outside the beam.
- When a plate contour changes, bolts and holes stay where they are and must still be inside the plate.

## Known limits

| Limit | Detail |
|---|---|
| Weld line check | One point every 50 mm; a narrower opening can be missed |
| Plane cuts and copes | Straight beams only |
| Joints | Joints that need two or more points are not supported |
| `TaperedBeam` | Hidden: the heights did not match the input |
| `Curve.ToAS`, `Block.ToAS` | A Rhino block sends its curves only; use `Brep.ToAS` for surfaces and solids |
| Two Advance Steel windows | Only one can be linked at a time |
| Drawing frames | Outside the scope of this plug-in |

# Advance Steel Live Link

English | [繁體中文](README.zh-TW.md)

A live link between **Grasshopper** and **Autodesk Advance Steel 2027**. Build beams, plates, bolts, welds, cuts and native joints from a Grasshopper definition; move a slider and the Advance Steel model follows.

The workflow is modelled on the Grasshopper–Tekla Live Link. Component names follow [Dynamo for Advance Steel](https://github.com/DynamoDS/Dynamo-Advance-Steel) where an equivalent node exists.

![Component icons](docs/icons-sheet.png)

*Some of the component icons. The full list is in [COMPONENTS](docs/COMPONENTS.md).*

## What it does

- **Creates native objects**: straight, bent, poly and unfolded beams, plates, folded and twisted plates, bolts, anchors, shear studs, welds, and Advance Steel joints.
- **Adds features**: copes, plane cuts, mitres, contour cuts, corner cuts, and round, slotted, blind, threaded and countersunk holes.
- **Works on existing models**: pick objects in Advance Steel, read their geometry and properties, and change them. Deleting the component puts the original values back in most cases.
- **Sends geometry as AutoCAD entities**: points, curves, Breps and Rhino blocks.
- **Stays linked**: links are stored in the DWG, so they survive saving and reopening. **Bake** cuts the link and keeps the objects.
- **Checks before writing**: a batch is validated first and read back afterwards. If one item fails, the whole batch is rolled back.
- **Drawings**: cameras, a pre-drawing check, and running drawing processes.

## Requirements

| | |
|---|---|
| Advance Steel | **2027 only** |
| Rhino + Grasshopper | Rhino 8 running on .NET Core, or Rhino 9 |
| Windows | 64-bit |

Rebar is not supported.

## Quick start

1. Download the zip from [Releases](https://github.com/doyoudoyou/Advance-Steel-Live-Link/releases) and extract it.
2. Copy the three files in `grasshopper\` to `%APPDATA%\Grasshopper\Libraries\ASLL.LiveLink\`.
3. Run `launcher\install-launcher.cmd`. It adds a button to Advance Steel; no administrator rights are needed.
4. Open a drawing in Advance Steel and press **HH Tools > Live Link > Live Link Connect**. The first time, select `advance-steel\AsLiveLink.Server.dll`.
5. Wait about 30 seconds, then open Grasshopper. The components are on the **AS Live Link** tab.

[INSTALL](docs/INSTALL.md) has the full steps, a first example and troubleshooting.

> [!IMPORTANT]
> Try it on a copy of your model first. While a definition is open, deleting or disabling a component deletes the Advance Steel objects it made.

## Documentation

- [Installation and first example](docs/INSTALL.md)
- [User guide](docs/USER-GUIDE.md): how linking, deleting and baking behave, common workflows, known limits
- [Component list](docs/COMPONENTS.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Running the tests](tests/README.md)

## Status

Current version: **1.8.8**. It is developed and tested on one PC with the GBR Advance Steel template, using Rhino 8.24 and Rhino 9.2. Not verified yet:

- a first-time installation on a PC that never had Live Link
- very large models and long sessions
- other Advance Steel versions, and most regional settings

Bug reports are welcome in [Issues](https://github.com/doyoudoyou/Advance-Steel-Live-Link/issues). Please include the versions of Advance Steel and Rhino, the component message, and `%TEMP%\asll_gh.log`. Check the log for project names before posting it.

## Building

You need the .NET 10 and .NET 8 SDKs, plus local installations of Advance Steel 2027 and Rhino 8. See [Build from source](docs/INSTALL.md#build-from-source).

## License

[MIT](LICENSE). Copyright (c) 2026 doyoudoyou.

This is an independent project. It is not affiliated with or endorsed by Autodesk, Robert McNeel & Associates or Trimble. Autodesk, Advance Steel, AutoCAD and Dynamo, Rhinoceros and Grasshopper, and Tekla are trademarks of their respective owners. No assemblies, images or data files from those products are included.

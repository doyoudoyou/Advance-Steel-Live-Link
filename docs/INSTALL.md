# Installation and first example

English | [繁體中文](zh-TW/INSTALL.md)

## Requirements

| Item | Version |
|---|---|
| Autodesk Advance Steel | **2027** (the only supported version) |
| Rhino + Grasshopper | Rhino 8 on .NET Core (tested with 8.24) or Rhino 9 (tested with 9.2) |
| .NET SDK | 10 and 8, only for building from source |

**Rhino 8 must run on .NET Core.** Run the Rhino command `SetDotNetRuntime`, choose `NETCore` and restart Rhino. `SystemInfo` shows which runtime is active. On .NET Framework, Grasshopper reports that `System.Runtime, Version=8.0.0.0` could not be loaded.

The Tekla 2024 Grasshopper link failed to load in our test after Rhino was switched to .NET Core.

## 1. Install the Grasshopper plug-in

1. Close Rhino.
2. Create `%APPDATA%\Grasshopper\Libraries\ASLL.LiveLink\`.
3. Copy the three files from the zip's `grasshopper\` folder into it: `ASLL.LiveLink.gha`, `AsLiveLink.Contracts.dll` and `ASLL.LiveLink.deps.json`.
4. If a file's **Properties** window has an **Unblock** checkbox, tick it.
5. Start Rhino and Grasshopper. An **AS Live Link** tab appears.

Keep only one copy under `Libraries`. Two copies make Grasshopper report duplicate component IDs.

## 2. Load the server in Advance Steel

The server is the part that runs inside Advance Steel. Keep `AsLiveLink.Server.dll` and `AsLiveLink.Contracts.dll` in the same folder.

### With the button (recommended)

1. Close Advance Steel and run `launcher\install-launcher.cmd`. It installs for the current user only.
2. Start Advance Steel and open your drawing.
3. Press **HH Tools > Live Link > Live Link Connect**.
4. The first time, select `advance-steel\AsLiveLink.Server.dll`. The path is remembered. To change it, run the command `ASLL_CONNECT_PATH`.
5. If Advance Steel shows **Security - Unsigned Executable File**, choose **Load Once** or **Always Load**. The DLL is not code-signed.

`uninstall-launcher.cmd` removes the button.

### By hand

1. Run `NETLOAD` and select `AsLiveLink.Server.dll`.
2. Run `ASLL_PIPE_START`.

Load the server again each time you start Advance Steel. **After opening a drawing, wait about 30 seconds** before using the components. Until then Advance Steel refuses to write.

## 3. First example

The script `make_canvas_quickstart.py` (`example\` in the zip, `tests/gh/canvas/` in the repository) creates a small definition: a beam, a plate and a bolt group through both.

1. In Rhino, run `-_RunPythonScript` and select the script. It writes `ASLL_quickstart.gh` to your Documents folder.
2. Open that file in Grasshopper.
3. Advance Steel shows one beam, one plate and a 2 x 2 bolt group. The beam and the plate have four holes each.
4. Drag the slider **L**. The beam changes length; the plate and the bolts stay where they are.

The example uses the section `UB254X146X31`, which must exist in your Advance Steel section database.

## Updating

1. Close Rhino and Advance Steel.
2. Replace the three Grasshopper files, the DLLs in `advance-steel\`, and the button (run `install-launcher.cmd` again).
3. Always take the plug-in and the server from the same release. If they differ, components show a **Version mismatch** warning.

Existing definitions open as before. The [release notes](https://github.com/doyoudoyou/Advance-Steel-Live-Link/releases) list any changed behaviour.

## Troubleshooting

| Symptom | What to do |
|---|---|
| Grasshopper: `Could not load ... System.Runtime, Version=8.0.0.0` | Rhino 8 is on .NET Framework. Run `SetDotNetRuntime`, choose `NETCore`, restart. |
| `Advance Steel server not found (no discovery file)` | The server is not running. Press the button or run `ASLL_PIPE_START`, then double-click the component. |
| `Cannot connect to AsLiveLink-...` | `%TEMP%\asll_pipe.json` is left over from an earlier session. Load the server again. |
| `... timed out after ... ms` | Advance Steel is busy or has a dialog open. Close it, then double-click the component. |
| `... its document is not registered yet` | The drawing was only just opened. Wait 30 seconds, then double-click the component. |
| `Version mismatch: ...` | The plug-in and the server come from different releases. Install both from the same zip and restart Advance Steel. |
| Red component, `#0: failed ...` | The input was refused and nothing was written. `#0` is the first item in the list. |
| Two Advance Steel windows are open | Grasshopper uses the one where `ASLL_PIPE_START` ran last. |

Log files: `%TEMP%\asll_gh.log` (Grasshopper), `%TEMP%\asll_spike.log` (server) and `%APPDATA%\AsLiveLink\launcher.log` (button).

## Build from source

Advance Steel 2027 and Rhino 8 must be installed: the projects reference their assemblies in place.

```powershell
dotnet build src/AsLiveLink.Server -c Release
dotnet build src/AsLiveLink.Gh -c Release
dotnet build src/AsLiveLink.Launcher -c Release
```

For other install folders, add `-p:AcadDir="D:\...\AutoCAD 2027"` to the server and launcher builds, or `-p:RhinoDir="D:\...\Rhino 8"` to the Grasshopper build.

To build the release zip from Git Bash (needs Python 3):

```bash
bash tools/package_release.sh 1.8.8 /c/temp/asll
```

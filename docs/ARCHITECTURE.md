# Architecture

Two processes talk over a named pipe on the same PC.

```
Rhino / Grasshopper                          Advance Steel 2027 (acad.exe)
+----------------------------+               +-----------------------------+
| ASLL.LiveLink.gha          |  named pipe   | AsLiveLink.Server.dll       |
| components, icons, AsClient| <-----------> | PipeServer, *Sync, readers  |
+----------------------------+   JSON-RPC    +-----------------------------+
              \______ AsLiveLink.Contracts.dll (DTOs) ______/
```

| Project | Target | Contents |
|---|---|---|
| `src/AsLiveLink.Contracts` | netstandard2.0 | Request and response types. No Autodesk or Rhino types. |
| `src/AsLiveLink.Server` | net10.0-windows, x64 | Runs inside Advance Steel. One `*Sync` class per kind of object. |
| `src/AsLiveLink.Gh` | net8.0-windows | The Grasshopper components. The same `.gha` runs in Rhino 8 and Rhino 9. |
| `src/AsLiveLink.Launcher` | net10.0-windows, x64 | The small auto-loaded plug-in behind the ribbon button. |

The two sides share only JSON, so each can use the .NET version its host needs.

## Communication

- The pipe is named `AsLiveLink-<acad pid>` and only the current Windows user can open it. Nothing listens on the network.
- Messages are JSON-RPC 2.0, one per line, UTF-8.
- The server writes its process ID and pipe name to `%TEMP%\asll_pipe.json`, which is how Grasshopper finds it.
- `status` is answered without the main thread, so clients can poll until the drawing is ready.
- No method runs arbitrary code. `debug.*` methods exist only in Debug builds and also need the environment variable `ASLL_DEBUG=1`.

Advance Steel API calls must run on the AutoCAD main thread. Each job is both posted to the UI synchronization context and queued for `Application.Idle`; whichever comes first runs it, and the other does nothing. This was faster than `Idle` alone and avoided the time-outs seen with posting alone.

Error codes, in addition to the standard JSON-RPC ones: `-32001` drawing not ready, `-32002` input refused and nothing written.

## Links

Each created object carries a JSON tag in XData under `ASLL_LINK`:

| Key | Meaning |
|---|---|
| `c` | component ID |
| `i` | item index |
| `h` | hash of the input |
| `o` | the object's own handle, or its owner's handle for a feature |
| `s` | session of the component that last wrote it |

- **Unchanged input** has the same hash, so nothing is touched. Changed input deletes the object and creates it again, with a new handle.
- **Copies made in Advance Steel** carry the same tag but a different handle from `o`. They are therefore treated as your own objects and left alone.
- **Objects from an earlier session** are only unlinked when a component is deleted or disabled.
- **Bake** removes the tag.

## Writing

1. Validate the whole batch.
2. Write it in one transaction.
3. Read the result back: section, positions, hole counts, volume, depending on the object.
4. Roll everything back if one item does not match.

The read-back matters because the Advance Steel API accepts many invalid values without an error: unknown section names, bolts outside the part, unknown materials.

Some folded-plate operations use native Advance Steel commands instead of the API, because the API gave wrong geometry. For those the server fills in the native dialog, and the view may move for a moment.

## Notes for contributors

- Change the version in `Directory.Build.props`, and in `PackageContents.xml` for the button.
- Component GUIDs must never change. New inputs go last, and `ParamCompat.Read` keeps old files opening cleanly.
- Never commit Autodesk or Rhino assemblies, or DWG files.
- Labels such as `PHASE-2.14` in comments refer to private development notes that are not part of this repository.

### API calls that crash Advance Steel 2027

Found while testing; the components avoid them.

- Reading `CompoundBeam.CompoundClassName` or `CompoundTypeName`.
- Calling `GetNumberOfConnectedHoles` after holes were attached to a plate.
- Calling the three-argument `Set(p, n, end)` of a plane cut before `AddFeature`, or setting `AngleOnZ` directly.

# Tests

The tests drive a real Advance Steel 2027 and a real Rhino. There is no CI, because both programs need a licence and a desktop.

`tests/gh/*_test.py` run inside Rhino. They create components in code, solve them, and read the result back from Advance Steel.

## Running them

Build the Release plug-in and the **Debug** server first. Some tests use `debug.*` methods, which only the Debug server has.

```bash
dotnet build src/AsLiveLink.Gh -c Release
dotnet build src/AsLiveLink.Server -c Debug
TESTS="version_test.py plate_test.py" bash tests/gh/runner/run_tests.sh
```

Use Git Bash. The script starts a new Advance Steel with a throwaway drawing for each test, then writes one line per test to `%LOCALAPPDATA%\asll_tests\run_tests_summary.txt`.

> [!WARNING]
> The script replaces the plug-in installed in `Grasshopper\Libraries\ASLL.LiveLink`, answers the unsigned-DLL prompt with **Load Once**, and closes the Advance Steel and Rhino it used without saving. It refuses to start if either program is already open. Do not open them while it runs.

It uses the GBR template. Set `AS_TEMPLATE` for another drawing; many tests expect GBR sections and materials. `RHINO=9` runs the tests in Rhino 9.

## Special cases

| Test | Needs |
|---|---|
| `props_save_test.py`, `props_reopen_test.py`, `mod_extra_test.py` | Two runs: `x_test.py` and then `x_test.py@B` |
| `connmod_canvas_test.py` | `runner/setup_connmod.sh` and `canvas/make_canvas_connmod.py` first |
| `section_region_test.py` | Another Advance Steel region |
| `two_as_test.py`, `beam_mod_reopen_test.py`, `component_headless_test.py` | Their own set-up; `run_tests.sh` cannot run them |

Known failure: one check in `vertexcut_test.py`.

## Example definitions

`tests/gh/canvas/make_canvas_*.py` create `.gh` files in your Documents folder. Run them in Rhino with `-_RunPythonScript`. Some need objects from a `make_existing_*.py` script first; the comment at the top of each file says so.

## Other test programs

`AsLiveLink.PipeBench`, `AsLiveLink.SyncTest` and `AsLiveLink.CrossSession` are console programs that test the pipe and the sync protocol without Rhino. Start the server in Advance Steel first.

#! python 3
# Opened by open_canvas.ps1 inside Rhino: load Grasshopper, open the canvas named in %ASLL_CANVAS%, show the editor.
import os
ASLL_TMP = os.environ["LOCALAPPDATA"].replace("\\", "/") + "/asll_tests"; os.makedirs(ASLL_TMP, exist_ok=True)
ASLL_LIB = os.environ["APPDATA"].replace("\\", "/") + "/Grasshopper/Libraries/ASLL.LiveLink/"
import os, Rhino, time
path = os.environ.get("ASLL_CANVAS", "")
out = os.path.join(ASLL_TMP, "open_canvas.txt")
try:
    gh = Rhino.RhinoApp.GetPlugInObject("Grasshopper")
    gh.LoadEditor(); gh.ShowEditor()
    ok = gh.OpenDocument(path)
    import Grasshopper
    d = Grasshopper.Instances.ActiveCanvas.Document if Grasshopper.Instances.ActiveCanvas else None
    open(out, "w").write("opened=%s active=%s objects=%s" % (ok, d.FilePath if d else None, d.ObjectCount if d else None))
except Exception as ex:
    open(out, "w").write("EXCEPTION " + repr(ex))

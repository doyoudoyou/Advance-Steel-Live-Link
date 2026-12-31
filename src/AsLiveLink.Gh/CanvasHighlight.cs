using Grasshopper.Kernel;

namespace AsLiveLink.Gh;

/// <summary>2026-11-22 (user: selecting a component on the canvas highlights its objects in AS, like Rhino previews).
/// A UI timer watches the active canvas; when the set of selected Live Link components changes, their objects are sent
/// to highlight.set (AS draws them with the selection glow; the AutoCAD selection itself is not changed). Calls run off
/// the UI thread, at most one at a time, and are skipped while AS is not connected.</summary>
public class CanvasHighlight : GH_AssemblyPriority
{
    static System.Windows.Forms.Timer timer;
    static string last = "";
    static int busy;
    public static bool Enabled = true;

    public override GH_LoadingInstruction PriorityLoad()
    {
        Grasshopper.Instances.CanvasCreated += c =>
        {
            if (timer != null) return;
            timer = new System.Windows.Forms.Timer { Interval = 300 };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        };
        return GH_LoadingInstruction.Proceed;
    }

    /// <summary>Handles of the selected, enabled Live Link components of a document (public for tests).</summary>
    public static List<string> SelectedHandles(GH_Document doc)
    {
        if (doc == null) return new List<string>();
        return doc.SelectedObjects().OfType<LiveLinkComponent>().Where(c => !c.Locked)
            .SelectMany(c => { try { return c.HighlightHandles().ToList(); } catch { return new List<string>(); } })
            .Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(h => h).ToList();
    }

    static void Tick()
    {
        if (!Enabled || Interlocked.CompareExchange(ref busy, 0, 0) != 0) return;
        var doc = Grasshopper.Instances.ActiveCanvas?.Document;
        var hs = SelectedHandles(doc);
        var key = string.Join(",", hs);
        if (key == last) return;
        if (AsClient.Instance.CheckReady() != null) return;
        last = key;
        Interlocked.Exchange(ref busy, 1);
        Task.Run(() =>
        {
            try { AsClient.Instance.CallJson("highlight.set", System.Text.Json.JsonSerializer.Serialize(new { handles = hs }), 5000); }
            catch (Exception ex) { GhLog.Write("highlight.set failed: " + ex.Message); last = ""; }
            finally { Interlocked.Exchange(ref busy, 0); }
        });
    }
}

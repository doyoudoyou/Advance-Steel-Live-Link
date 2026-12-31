using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Windows;
using App = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(AsLiveLink.Launcher.Plugin))]
[assembly: CommandClass(typeof(AsLiveLink.Launcher.Plugin))]

namespace AsLiveLink.Launcher;

/// <summary>2026-11-24 (user: a button on AS "HH Tools" that loads AsLiveLink.Server.dll and runs ASLL_PIPE_START; ask for
/// the DLL path the first time). Button HH Tools > Live Link > Connect runs ASLL_CONNECT:
/// 1. path from %APPDATA%\AsLiveLink\launcher.json; missing / file gone -> file dialog, then saved;
/// 2. server not in this AS yet -> ExtensionLoader.Load (same as NETLOAD; SECURELOAD may still ask Load Once / Always);
/// 3. ASLL_PIPE_START (the server ignores a second start in the same AS, it only refreshes the discovery file).
/// ASLL_CONNECT_PATH forgets the saved path and asks again.</summary>
public sealed class Plugin : IExtensionApplication
{
    const string TabId = "HH_TOOLS", PanelTitle = "Live Link", ButtonId = "ASLL_CONNECT_BTN";
    static DateTime deadline;
    static bool armed, hooked;

    public static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsLiveLink", "launcher.json");

    public void Initialize()
    {
        Log($"loaded {typeof(Plugin).Assembly.GetName().Version} from {typeof(Plugin).Assembly.Location}");
        ComponentManager.ItemInitialized += (_, _) => Arm();
        Arm();
    }

    public void Terminate() => App.Idle -= Idle;

    // ---------------- commands ----------------

    [CommandMethod("ASLL_CONNECT", CommandFlags.Modal | CommandFlags.Session)]
    public static void Connect() => Run(forceAsk: false);

    [CommandMethod("ASLL_CONNECT_PATH", CommandFlags.Modal | CommandFlags.Session)]
    public static void ConnectNewPath() => Run(forceAsk: true);

    static void Say(string s) => App.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n[Live Link] " + s);

    static void Run(bool forceAsk)
    {
        try
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AsLiveLink.Server");
            if (loaded == null)
            {
                var path = forceAsk ? null : SavedPath();
                if (path == null)
                {
                    path = Ask();
                    if (path == null) { Say("Cancelled, nothing loaded."); return; }
                    Save(path);
                    Say("Server path saved: " + path + " (run ASLL_CONNECT_PATH to change it)");
                }
                var ver = FileVersionInfo.GetVersionInfo(path).ProductVersion;
                Say($"Loading {path} (version {ver})...");
                Log("load " + path);
                ExtensionLoader.Load(path);
                loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AsLiveLink.Server");
                if (loaded == null) { Say("The server was not loaded (was \"Do Not Load\" chosen in the security dialog?)."); Log("not loaded after ExtensionLoader.Load"); return; }
            }
            else if (forceAsk)
            {
                var p = Ask();
                if (p != null) { Save(p); Say("New path saved: " + p + ". This Advance Steel already loaded " + loaded.Location + "; restart it to use the new path."); }
            }
            Log("pipe start (server " + loaded.Location + ")");
            App.DocumentManager.MdiActiveDocument?.SendStringToExecute("_ASLL_PIPE_START ", true, false, false);
            Say("Link started. After opening a drawing, wait about 30 seconds before recomputing in Grasshopper.");
        }
        catch (System.Exception ex)
        {
            Say("Connection failed: " + ex.Message);
            Log("connect failed: " + ex);
        }
    }

    sealed record Settings(string ServerPath);

    static string? SavedPath()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return null;
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath));
            if (s?.ServerPath is { } p && File.Exists(p)) return p;
            if (s?.ServerPath is { } gone) Say("File not found at the saved path: " + gone + ". Please select it again.");
        }
        catch (System.Exception ex) { Log("settings read: " + ex.Message); }
        return null;
    }

    static void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(path), new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>File dialog for AsLiveLink.Server.dll; refuses other file names and a folder without AsLiveLink.Contracts.dll.</summary>
    static string? Ask()
    {
        while (true)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select AsLiveLink.Server.dll (Live Link server)",
                Filter = "Live Link Server (AsLiveLink.Server.dll)|AsLiveLink.Server.dll|DLL (*.dll)|*.dll",
                FileName = "AsLiveLink.Server.dll",
                CheckFileExists = true,
            };
            if (dlg.ShowDialog() != true) return null;
            var p = dlg.FileName;
            if (!string.Equals(Path.GetFileName(p), "AsLiveLink.Server.dll", StringComparison.OrdinalIgnoreCase))
            { Say("Please select AsLiveLink.Server.dll (you selected " + Path.GetFileName(p) + ")."); continue; }
            if (!File.Exists(Path.Combine(Path.GetDirectoryName(p)!, "AsLiveLink.Contracts.dll")))
            { Say("AsLiveLink.Contracts.dll is missing from that folder. Select the server in the fully extracted advance-steel folder."); continue; }
            return p;
        }
    }

    // ---------------- ribbon (same pattern as the other HH Tools plugins) ----------------

    static void Arm()
    {
        deadline = DateTime.UtcNow.AddMinutes(10);
        if (armed) return;
        armed = true;
        App.Idle += Idle;
    }

    static void Idle(object? s, EventArgs e)
    {
        bool done = false;
        try
        {
            done = EnsureButton();
            if (done && !hooked && ComponentManager.Ribbon is { } r) { r.Tabs.CollectionChanged += (_, _) => { if (ComponentManager.Ribbon?.Tabs.Any(t => t.Id == TabId) != true) Arm(); }; hooked = true; }
        }
        catch (System.Exception ex) { Log("ribbon: " + ex.Message); }
        if (done || DateTime.UtcNow > deadline)
        {
            App.Idle -= Idle; armed = false;
            if (!done) Log("ribbon not available before deadline");
        }
    }

    public static bool EnsureButton()
    {
        var ribbon = ComponentManager.Ribbon;
        if (ribbon is null) return false;
        var tab = ribbon.Tabs.FirstOrDefault(t => t.Id == TabId);
        if (tab is null) { tab = new RibbonTab { Id = TabId, Title = "HH Tools" }; ribbon.Tabs.Add(tab); }
        tab.IsVisible = true;
        if (tab.Panels.SelectMany(p => p.Source.Items.OfType<RibbonButton>()).Any(b => b.Id == ButtonId)) return true;
        Log("ribbon button added");
        var panel = tab.Panels.FirstOrDefault(p => p.Source.Title == PanelTitle);
        if (panel is null) { panel = new RibbonPanel { Source = new RibbonPanelSource { Title = PanelTitle } }; tab.Panels.Add(panel); }
        var icon = Icon();
        panel.Source.Items.Add(new RibbonButton
        {
            Id = ButtonId, Text = "Live Link\nConnect", ShowText = true, ShowImage = true, Size = RibbonItemSize.Large,
            Orientation = System.Windows.Controls.Orientation.Vertical, Image = icon, LargeImage = icon,
            CommandHandler = new Launch(),
            ToolTip = new RibbonToolTip { Title = "Live Link Connect", Content = "Loads AsLiveLink.Server.dll and starts the Grasshopper link (ASLL_PIPE_START). Asks for the server path the first time; run ASLL_CONNECT_PATH to change it. Command: ASLL_CONNECT" },
        });
        return true;
    }

    static ImageSource Icon()
    {
        // original artwork: two linked rings
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new System.Windows.Rect(0, 0, 32, 32));
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)), 3), new System.Windows.Rect(3, 11, 15, 10), 5, 5);
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0xEF, 0x6C, 0x00)), 3), new System.Windows.Rect(14, 11, 15, 10), 5, 5);
        }
        g.Freeze(); var img = new DrawingImage(g); img.Freeze(); return img;
    }

    internal static void Log(string msg)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "launcher.log"), $"{DateTime.Now:s} [{Environment.ProcessId}] {msg}{Environment.NewLine}");
        }
        catch { /* logging must never break AS */ }
    }

    sealed class Launch : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => App.DocumentManager.MdiActiveDocument?.SendStringToExecute("_ASLL_CONNECT ", true, false, false);
    }
}

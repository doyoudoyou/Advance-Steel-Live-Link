using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;
using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace AsLiveLink.Gh;

/// <summary>Section.List (Phase 4.9): drop-down of section sizes from the Advance Steel profile database (server
/// sections.list, read-only). Right-click > Section type picks the profile table (grouped by shape); the list then holds that
/// table's sizes and outputs the full section string 'Type#@§@#Size' for any 'section' input. Needs a connected AS to load or
/// change the list; a saved list keeps working without AS.</summary>
public class SectionListParam : GH_ValueList
{
    const string TypeKey = "ASLL_SectionType";
    string type = "";
    List<(string name, string run, string shape)> types;   // cached for the menu (per instance)

    public SectionListParam()
    {
        Name = "Section.List"; NickName = "Section";
        Description = "Drop-down of Advance Steel section sizes. Right-click > Section type to choose the profile table; outputs the full section string for any 'section' input. Loading or changing the list needs Advance Steel connected.";
        Category = "AS Live Link"; SubCategory = "Beams";
        ListMode = GH_ValueListMode.DropDown;
        ListItems.Clear();
        ListItems.Add(new GH_ValueListItem("(right-click > Reload from Advance Steel)", "\"\""));
        SelectItem(0);
    }

    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c08a");
    public override GH_Exposure Exposure => GH_Exposure.primary;
    protected override Bitmap Icon => IconPainter.For(nameof(SectionListParam));

    /// <summary>Current profile table (TypeNameText, the part before #@§@#).</summary>
    public string SectionType => type;
    /// <summary>Selected section string ("" when none).</summary>
    public string SelectedSection => Unquote(FirstSelectedItem?.Expression);
    static string Unquote(string e) => string.IsNullOrEmpty(e) ? "" : e.Trim().Trim('"');

    JsonElement? Call(string method, object prms, out string err)
    {
        err = AsClient.Instance.CheckReady();
        if (err != null) return null;
        try { return JsonDocument.Parse(AsClient.Instance.CallJson(method, JsonSerializer.Serialize(prms))).RootElement.Clone(); }
        catch (Exception ex) { err = ex.Message; return null; }
    }

    /// <summary>Load the sizes of a profile table and keep the given section selected when present. Public for tests.</summary>
    public bool SetSectionType(string typeName, string keep = null)
    {
        var r = Call("sections.list", new { type = typeName }, out var err);
        if (r == null) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, err); return false; }
        var list = r.Value.GetProperty("sections").EnumerateArray().Select(x => (s: x.GetProperty("section").GetString(), d: x.GetProperty("display").GetString())).ToList();
        if (list.Count == 0) { AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{typeName} has no sections"); return false; }
        keep ??= SelectedSection;
        type = typeName;
        ListItems.Clear();
        foreach (var (s, d) in list) ListItems.Add(new GH_ValueListItem(d, "\"" + s + "\""));
        int i = string.IsNullOrEmpty(keep) ? -1 : ListItems.FindIndex(x => Unquote(x.Expression) == keep);
        SelectItem(i < 0 ? 0 : i);
        NickName = ShortType(typeName);
        ExpireSolution(true);
        return true;
    }

    /// <summary>Select a section string; false when it is not in the current list. Public for tests.</summary>
    public bool SelectSection(string section)
    {
        int i = ListItems.FindIndex(x => Unquote(x.Expression) == section);
        if (i < 0) return false;
        SelectItem(i); ExpireSolution(true); return true;
    }

    static string ShortType(string t) => t.Length <= 24 ? t : t[..24] + "…";

    bool LoadTypes(out string err)
    {
        var r = Call("sections.list", new { }, out err);
        if (r == null) return false;
        types = r.Value.GetProperty("types").EnumerateArray().Select(x => (x.GetProperty("name").GetString(), x.GetProperty("run").GetString(), x.GetProperty("shape").GetString())).ToList();
        if (type.Length == 0 && r.Value.TryGetProperty("default", out var dv) && dv.GetString() is string def && def.Contains("#@§@#"))
            SetSectionType(def.Split("#@§@#")[0], def);
        return true;
    }

    public override void AddedToDocument(GH_Document document)
    {
        base.AddedToDocument(document);
        // a fresh drop on the canvas: fill from AS when connected (a list read from a file keeps its saved items)
        if (type.Length == 0 && AsClient.Instance.CheckReady() == null) LoadTypes(out _);
    }

    const string RecentKey = "ASLL_RecentSectionTypes";
    const int MaxShown = 40;

    /// <summary>Types matching every word of the filter (name, AS run name or shape), AS order. Public for tests.</summary>
    public List<string> FindTypes(string filter)
    {
        if (types == null && !LoadTypes(out _)) return new List<string>();
        var words = (filter ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return types.Where(t => words.All(w => (t.name + " " + t.run + " " + t.shape).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).Select(t => t.name).ToList();
    }

    static List<string> Recent()
    {
        var v = Grasshopper.Instances.Settings.GetValue(RecentKey, "") ?? "";
        return v.Split('\n').Where(x => x.Length > 0).ToList();
    }
    static void PushRecent(string t)
    {
        var l = Recent(); l.Remove(t); l.Insert(0, t);
        Grasshopper.Instances.Settings.SetValue(RecentKey, string.Join("\n", l.Take(8)));
    }

    /// <summary>Choose a type from the menu: load it and remember it as recent. Public for tests.</summary>
    public bool PickType(string name)
    {
        if (!SetSectionType(name)) return false;
        PushRecent(name); return true;
    }

    ToolStripMenuItem TypeItem(string name, ToolStripDropDown close)
    {
        var t = types.FirstOrDefault(x => x.name == name);
        var label = string.IsNullOrEmpty(t.run) || t.run == name ? name : $"{name}   ({t.run})";
        var it = new ToolStripMenuItem(label) { Checked = name == type };
        it.Click += (s, e) => PickType(name);
        return it;
    }

    public override void AppendAdditionalMenuItems(ToolStripDropDown menu)
    {
        base.AppendAdditionalMenuItems(menu);
        AppendSectionMenu(menu);
    }

    /// <summary>The Section type submenu (search box + recent) and Reload. Public for tests (the GH_ValueList base menu
    /// cannot be built headless).</summary>
    public void AppendSectionMenu(ToolStripDropDown menu)
    {
        Menu_AppendSeparator(menu);
        var root = Menu_AppendItem(menu, type.Length == 0 ? "Section type" : $"Section type ({ShortType(type)})");
        if (types == null && !LoadTypes(out var err)) { root.DropDownItems.Add(new ToolStripMenuItem("(Advance Steel not connected: " + err + ")") { Enabled = false }); }
        else
        {
            var dd = root.DropDown;
            var hint = new ToolStripMenuItem("Type to search, Enter = first hit (e.g. universal beam, HEA, CNS H, RHS):") { Enabled = false };
            dd.Items.Add(hint);
            int fixedCount = 0;
            void Fill(string f)
            {
                while (dd.Items.Count > fixedCount) dd.Items.RemoveAt(fixedCount);
                if (string.IsNullOrWhiteSpace(f))
                {
                    var rec = Recent().Where(r => types.Any(t => t.name == r)).ToList();
                    if (rec.Count > 0) { dd.Items.Add(new ToolStripMenuItem("Recent") { Enabled = false }); foreach (var r in rec) dd.Items.Add(TypeItem(r, menu)); dd.Items.Add(new ToolStripSeparator()); }
                    dd.Items.Add(new ToolStripMenuItem($"({types.Count} types; type above to search)") { Enabled = false });
                    return;
                }
                var hits = FindTypes(f);
                foreach (var h in hits.Take(MaxShown)) dd.Items.Add(TypeItem(h, menu));
                if (hits.Count == 0) dd.Items.Add(new ToolStripMenuItem("(no match)") { Enabled = false });
                else if (hits.Count > MaxShown) dd.Items.Add(new ToolStripMenuItem($"... {hits.Count - MaxShown} more, type more words") { Enabled = false });
            }
            // own text box (GH's Menu_AppendTextItem threw ArgumentOutOfRange when the menu was rebuilt while typing)
            var box = new ToolStripTextBox { AutoSize = false, Width = 260 };
            box.TextChanged += (sender, e) => Fill(box.Text);
            box.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter) { var h = FindTypes(box.Text); if (h.Count > 0) { PickType(h[0]); menu.Close(); } e.SuppressKeyPress = true; }
            };
            dd.Items.Add(box);
            fixedCount = dd.Items.Count;
            Fill("");
            root.DropDownOpened += (sender, e) => box.Focus();
        }
        Menu_AppendItem(menu, "Reload from Advance Steel", (s, e) => { types = null; if (LoadTypes(out var er) && type.Length > 0) SetSectionType(type); else if (er != null) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, er); ExpireSolution(true); });
    }

    public override bool Write(GH_IWriter writer)
    {
        writer.SetString(TypeKey, type);
        return base.Write(writer);
    }

    public override bool Read(GH_IReader reader)
    {
        var ok = base.Read(reader);
        if (reader.ItemExists(TypeKey)) type = reader.GetString(TypeKey) ?? "";
        ListMode = GH_ValueListMode.DropDown;
        return ok;
    }
}

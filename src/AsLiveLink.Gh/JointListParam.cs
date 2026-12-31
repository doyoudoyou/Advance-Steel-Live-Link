using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AsLiveLink.Contracts;
using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace AsLiveLink.Gh;

/// <summary>Drop-down of Advance Steel joint names (Connection Vault palette) for Joint.ByInputs 'joint'.
/// Reads ConnectionVaultData.xml directly (shared Contracts reader), so it fills without Advance Steel running.
/// Right-click > Joint category narrows the list; the category and the chosen joint are saved with the .gh.</summary>
public class JointListParam : GH_ValueList
{
    const string CatKey = "ASLL_JointCategory";
    string category = "";

    public JointListParam()
    {
        Name = "Joint.List"; NickName = "Joint";
        Description = "Drop-down of Advance Steel joint names from the Connection Vault palette. Connect to Joint.ByInputs 'joint'. Right-click > Joint category to narrow the list. Read only; works without Advance Steel.";
        Category = "AS Live Link"; SubCategory = "Joints";
        ListMode = GH_ValueListMode.DropDown;
        Fill(null);
    }

    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c086");
    public override GH_Exposure Exposure => GH_Exposure.primary;
    protected override Bitmap Icon => IconPainter.For(nameof(JointListParam));

    /// <summary>Current category filter ("" = all).</summary>
    public string JointCategory => category;

    /// <summary>Rule name of the selected item ("" when none).</summary>
    public string SelectedRule => Unquote(FirstSelectedItem?.Expression);

    static string Unquote(string e) => string.IsNullOrEmpty(e) ? "" : e.Trim().Trim('"');

    /// <summary>Rebuild the items from the palette for the current category; keep the given (or current) joint selected when it is still listed.</summary>
    void Fill(string keepRule)
    {
        var keep = keepRule ?? (ListItems.Count > 0 ? SelectedRule : null);
        var all = JointCatalogFile.Read();
        ListItems.Clear();
        foreach (var e in all.Where(x => category.Length == 0 || x.Category == category))
            ListItems.Add(new GH_ValueListItem(string.IsNullOrWhiteSpace(e.Description) ? e.Rule : $"{e.Rule} – {e.Description}", "\"" + e.Rule + "\""));
        if (ListItems.Count == 0)
        {
            ListItems.Add(new GH_ValueListItem(all.Count == 0 ? "(Connection Vault palette not found)" : "(no joint in this category)", "\"\""));
            SelectItem(0); return;
        }
        int i = string.IsNullOrEmpty(keep) ? -1 : ListItems.FindIndex(x => Unquote(x.Expression) == keep);
        SelectItem(i < 0 ? 0 : i);
    }

    /// <summary>Narrow to one palette category ("" = all) and recompute. Public for tests and scripts.</summary>
    public void SetJointCategory(string cat)
    {
        category = cat ?? "";
        Fill(null);
        ExpireSolution(true);
    }

    /// <summary>Select a joint by rule name; false when it is not in the current list. Public for tests and scripts.</summary>
    public bool SelectRule(string rule)
    {
        int i = ListItems.FindIndex(x => Unquote(x.Expression) == rule);
        if (i < 0) return false;
        SelectItem(i); ExpireSolution(true); return true;
    }

    public override void AppendAdditionalMenuItems(ToolStripDropDown menu)
    {
        base.AppendAdditionalMenuItems(menu);
        Menu_AppendSeparator(menu);
        var all = JointCatalogFile.Read();
        var root = Menu_AppendItem(menu, "Joint category");
        var a = new ToolStripMenuItem($"All ({all.Count})") { Checked = category.Length == 0 };
        a.Click += (s, e) => SetJointCategory("");
        root.DropDownItems.Add(a);
        foreach (var g in all.GroupBy(x => x.Category))
        {
            var c = g.Key;
            var it = new ToolStripMenuItem($"{c} ({g.Count()})") { Checked = c == category };
            it.Click += (s, e) => SetJointCategory(c);
            root.DropDownItems.Add(it);
        }
        Menu_AppendItem(menu, "Reload palette", (s, e) => { Fill(null); ExpireSolution(true); });
    }

    public override bool Write(GH_IWriter writer)
    {
        writer.SetString(CatKey, category);
        return base.Write(writer);
    }

    public override bool Read(GH_IReader reader)
    {
        var ok = base.Read(reader);
        if (reader.ItemExists(CatKey)) category = reader.GetString(CatKey) ?? "";
        ListMode = GH_ValueListMode.DropDown;
        // refresh from the palette on this machine; keep the saved joint when it is still in the list
        var saved = ListItems.Count > 0 ? SelectedRule : null;
        if (JointCatalogFile.Read().Count > 0) Fill(saved);
        return ok;
    }
}

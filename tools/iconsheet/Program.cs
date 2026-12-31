// Renders every IconPainter icon at 24 px (actual size) and 4x into a labelled contact sheet, plus one PNG per icon.
// usage: dotnet run -- <out dir> [components.json from the Rhino listing: name/sub/cls]
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using AsLiveLink.Gh;

var outDir = args.Length > 0 ? args[0] : "iconsheet_out";
Directory.CreateDirectory(outDir);
var meta = new Dictionary<string, (string name, string sub)>();
if (args.Length > 1)
    foreach (var e in JsonDocument.Parse(File.ReadAllText(args[1])).RootElement.EnumerateArray())
        meta[e.GetProperty("cls").GetString()] = (e.GetProperty("name").GetString(), e.GetProperty("sub").GetString());
var keys = (meta.Count > 0 ? meta.OrderBy(m => m.Value.sub).ThenBy(m => m.Value.name).Select(m => m.Key) : IconPainter.Keys).ToList();
const int S = 4, cell = 24 * S + 150, cols = 6;
int rows = (keys.Count + cols - 1) / cols;
using var sheet = new Bitmap(cols * cell, rows * (24 * S + 50));
using var g = Graphics.FromImage(sheet);
g.Clear(Color.White); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
using var font = new Font("Segoe UI", 8.5f); using var small = new Font("Segoe UI", 7.5f);
int missing = 0;
for (int i = 0; i < keys.Count; i++)
{
    int cx = i % cols * cell, cy = i / cols * (24 * S + 50);
    var st = g.Save(); g.TranslateTransform(cx + 6, cy + 6); g.ScaleTransform(S, S);
    if (!IconPainter.Draw(g, keys[i])) missing++;
    g.Restore(st);
    g.DrawImageUnscaled(IconPainter.For(keys[i]), cx + 24 * S + 14, cy + 6);
    IconPainter.For(keys[i]).Save(Path.Combine(outDir, keys[i] + ".png"));
    var label = meta.TryGetValue(keys[i], out var m) ? m.sub + "\n" + m.name : keys[i];
    g.DrawString(label, small, Brushes.Black, new RectangleF(cx + 24 * S + 14, cy + 34, cell - 24 * S - 18, 60));
}
sheet.Save(Path.Combine(outDir, "_sheet.png"));
Console.WriteLine($"icons {keys.Count} missing-painter {missing} -> {Path.Combine(outDir, "_sheet.png")}");
var noMeta = IconPainter.Keys.Except(keys).ToList(); if (noMeta.Count > 0) Console.WriteLine("painters without component: " + string.Join(", ", noMeta));

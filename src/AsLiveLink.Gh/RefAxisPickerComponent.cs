using System.Drawing;
using System.Drawing.Drawing2D;
using GH_IO.Serialization;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;

namespace AsLiveLink.Gh;

/// <summary>Beam.RefAxis (Phase 4.10): click picker like the Advance Steel beam dialog: Offset (nine dots + contour centre),
/// Angle (eight dots, 45 degree steps) and Mirrored. Outputs refAxis, mirror and angle for the beam components.
/// For other angles connect a number to the beam's angle input directly.</summary>
public class RefAxisPickerComponent : GH_Component
{
    /// <summary>Picker keys = server SyncEngine.RefAxisNames keys.</summary>
    public static readonly string[] Keys = { "upperLeft", "upperSys", "upperRight", "midLeft", "sysSys", "midRight", "lowerLeft", "lowerSys", "lowerRight", "contourCenter" };
    public static readonly double[] Angles = { 0, 45, 90, 135, 180, 225, 270, 315 };
    const string SelKey = "ASLL_RefAxis", AngKey = "ASLL_RefAngle", MirKey = "ASLL_RefMirror";
    string sel = "sysSys"; double angle; bool mirror;

    public RefAxisPickerComponent() : base("Beam.RefAxis", "RefAx",
        "Click to pick the beam reference axis (Offset), section rotation (Angle, 45 degree steps) and Mirrored, like the Advance Steel beam dialog. Connect refAxis / mirror / angle to the beam component inputs of the same name.", "AS Live Link", "Beams") { }
    public override Guid ComponentGuid => new("6b1d3a3e-5f0a-4c53-9a5e-0a5e11b1c08b");
    public override GH_Exposure Exposure => GH_Exposure.primary;
    protected override Bitmap Icon => IconPainter.For(nameof(RefAxisPickerComponent));

    public string Selected => sel;
    public double Angle => angle;
    public bool Mirror => mirror;

    /// <summary>Pick a reference axis by key (also used by the canvas click). Public for tests.</summary>
    public bool Select(string key)
    {
        if (!Keys.Contains(key)) return false;
        if (key != sel) { sel = key; ExpireSolution(true); }
        return true;
    }
    /// <summary>Pick an angle (one of Angles). Public for tests.</summary>
    public bool SelectAngle(double a)
    {
        if (!Angles.Contains(a)) return false;
        if (a != angle) { angle = a; ExpireSolution(true); }
        return true;
    }
    public void SetMirror(bool m) { if (m != mirror) { mirror = m; ExpireSolution(true); } }

    protected override void RegisterInputParams(GH_InputParamManager p) { }
    protected override void RegisterOutputParams(GH_OutputParamManager p)
    {
        p.AddTextParameter("refAxis", "Ref", "Reference axis text for a beam component's refAxis input", GH_ParamAccess.item);
        p.AddBooleanParameter("mirror", "Mir", "Mirror flag for a beam component's mirror input", GH_ParamAccess.item);
        p.AddNumberParameter("angle", "Ang", "Section rotation in degrees for a beam component's angle input", GH_ParamAccess.item);
    }

    protected override void SolveInstance(IGH_DataAccess da)
    {
        Message = $"{sel} {angle:0}°{(mirror ? " M" : "")}";
        da.SetData(0, sel); da.SetData(1, mirror); da.SetData(2, angle);
    }

    public override void CreateAttributes() => m_attributes = new RefAxisPickerAttributes(this);

    public override bool Write(GH_IWriter writer)
    {
        writer.SetString(SelKey, sel); writer.SetDouble(AngKey, angle); writer.SetBoolean(MirKey, mirror);
        return base.Write(writer);
    }
    public override bool Read(GH_IReader reader)
    {
        if (reader.ItemExists(SelKey) && Keys.Contains(reader.GetString(SelKey))) sel = reader.GetString(SelKey);
        if (reader.ItemExists(AngKey) && Angles.Contains(reader.GetDouble(AngKey))) angle = reader.GetDouble(AngKey);
        if (reader.ItemExists(MirKey)) mirror = reader.GetBoolean(MirKey);
        return ParamCompat.Read(this, reader, () => base.Read(reader));
    }
}

public class RefAxisPickerAttributes : GH_ComponentAttributes
{
    const float GridH = 86, AngH = 78, MirH = 20, MinW = 110, DotR = 4.5f;
    RectangleF grid, ang, mir;
    public RefAxisPickerAttributes(RefAxisPickerComponent owner) : base(owner) { }
    RefAxisPickerComponent Picker => (RefAxisPickerComponent)Owner;

    protected override void Layout()
    {
        var box = LayoutComponentBox(Owner);
        box.Width = Math.Max(box.Width, MinW);
        m_innerBounds = box;
        LayoutInputParams(Owner, box);
        LayoutOutputParams(Owner, box);
        var b = LayoutBounds(Owner, box);
        grid = new RectangleF(b.X + 4, b.Bottom + 12, b.Width - 8, GridH);
        ang = new RectangleF(b.X + 4, grid.Bottom + 14, b.Width - 8, AngH);
        mir = new RectangleF(b.X + 4, ang.Bottom + 4, b.Width - 8, MirH);
        Bounds = new RectangleF(b.X, b.Y, b.Width, mir.Bottom - b.Y + 4);
    }

    /// <summary>Offset dot centre in canvas coordinates (layout must be done). Public for tests.</summary>
    public PointF DotCenter(string key)
    {
        int i = Array.IndexOf(RefAxisPickerComponent.Keys, key);
        float fx, fy;
        if (key == "contourCenter") { fx = 0.36f; fy = 0.62f; }   // as in the AS dialog: between mid-left and the centre, a little low
        else { fx = new[] { 0.2f, 0.5f, 0.8f }[i % 3]; fy = new[] { 0.18f, 0.5f, 0.82f }[i / 3]; }
        return new PointF(grid.X + fx * grid.Width, grid.Y + fy * grid.Height);
    }

    /// <summary>Angle dot centre: 0 at the top, then clockwise in 45 degree steps (like the AS dialog). Public for tests.</summary>
    public PointF AngleCenter(double a)
    {
        double r = Math.Min(ang.Width, ang.Height) / 2 - 8, t = a * Math.PI / 180;
        float cx = ang.X + ang.Width / 2, cy = ang.Y + ang.Height / 2;
        return new PointF(cx + (float)(r * Math.Sin(t)), cy - (float)(r * Math.Cos(t)));
    }

    public RectangleF MirrorBox => new(mir.X + 8, mir.Y + 4, 11, 11);

    public string KeyAt(PointF p)
    {
        string best = null; double bd = 8;
        foreach (var k in RefAxisPickerComponent.Keys) { var d = Dist(DotCenter(k), p); if (d < bd) { bd = d; best = k; } }
        return best;
    }
    public double? AngleAt(PointF p)
    {
        double? best = null; double bd = 8;
        foreach (var a in RefAxisPickerComponent.Angles) { var d = Dist(AngleCenter(a), p); if (d < bd) { bd = d; best = a; } }
        return best;
    }
    static double Dist(PointF a, PointF b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static void Radio(Graphics g, PointF c, bool on)
    {
        var rc = new RectangleF(c.X - DotR, c.Y - DotR, 2 * DotR, 2 * DotR);
        using var ring = new Pen(Color.FromArgb(110, 110, 110), 1.2f);
        using var white = new SolidBrush(Color.White);
        using var blue = new SolidBrush(Color.FromArgb(0, 102, 204));
        g.FillEllipse(white, rc); g.DrawEllipse(ring, rc);
        if (on) { g.FillEllipse(blue, rc); g.FillEllipse(white, c.X - 1.8f, c.Y - 1.8f, 3.6f, 3.6f); }
    }

    protected override void Render(GH_Canvas canvas, Graphics g, GH_CanvasChannel channel)
    {
        base.Render(canvas, g, channel);
        if (channel != GH_CanvasChannel.Objects) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var font = new Font("Segoe UI", 6.5f);
        using var txt = new SolidBrush(Color.FromArgb(60, 60, 60));
        g.DrawString("Offset", font, txt, grid.X, grid.Y - 11);
        g.DrawString($"Angle {Picker.Angle:0}°", font, txt, ang.X, ang.Y - 12);
        // faint I-section behind the offset dots
        float l = DotCenter("upperLeft").X, r = DotCenter("upperRight").X, t = DotCenter("upperLeft").Y, bt = DotCenter("lowerLeft").Y, cx = DotCenter("upperSys").X;
        float tf = 5, tw = 4;
        using (var fill = new SolidBrush(Color.FromArgb(40, 47, 74, 99)))
        using (var pen = new Pen(Color.FromArgb(90, 47, 74, 99), 1f))
        {
            var pts = new[] { new PointF(l, t), new PointF(r, t), new PointF(r, t + tf), new PointF(cx + tw / 2, t + tf), new PointF(cx + tw / 2, bt - tf), new PointF(r, bt - tf), new PointF(r, bt), new PointF(l, bt), new PointF(l, bt - tf), new PointF(cx - tw / 2, bt - tf), new PointF(cx - tw / 2, t + tf), new PointF(l, t + tf) };
            g.FillPolygon(fill, pts); g.DrawPolygon(pen, pts);
        }
        foreach (var k in RefAxisPickerComponent.Keys) Radio(g, DotCenter(k), k == Picker.Selected);
        // angle: a small section outline turned to the current angle, dots around it
        float acx = ang.X + ang.Width / 2, acy = ang.Y + ang.Height / 2;
        var st = g.Save();
        g.TranslateTransform(acx, acy); g.RotateTransform((float)Picker.Angle);
        using (var fill = new SolidBrush(Color.FromArgb(40, 47, 74, 99)))
        using (var pen = new Pen(Color.FromArgb(90, 47, 74, 99), 1f))
        {
            var ip = new[] { new PointF(-11, -15), new PointF(11, -15), new PointF(11, -12), new PointF(1.5f, -12), new PointF(1.5f, 12), new PointF(11, 12), new PointF(11, 15), new PointF(-11, 15), new PointF(-11, 12), new PointF(-1.5f, 12), new PointF(-1.5f, -12), new PointF(-11, -12) };
            g.FillPolygon(fill, ip); g.DrawPolygon(pen, ip);
        }
        g.Restore(st);
        foreach (var a in RefAxisPickerComponent.Angles) Radio(g, AngleCenter(a), a == Picker.Angle);
        // mirror check box
        var mb = MirrorBox;
        using (var w = new SolidBrush(Color.White)) g.FillRectangle(w, mb);
        using (var pen = new Pen(Color.FromArgb(110, 110, 110), 1.2f)) g.DrawRectangle(pen, mb.X, mb.Y, mb.Width, mb.Height);
        if (Picker.Mirror) using (var pen = new Pen(Color.FromArgb(0, 102, 204), 1.8f)) g.DrawLines(pen, new[] { new PointF(mb.X + 2, mb.Y + 5.5f), new PointF(mb.X + 4.5f, mb.Y + 8.5f), new PointF(mb.X + 9, mb.Y + 2.5f) });
        g.DrawString("Mirrored", font, txt, mb.Right + 4, mb.Y - 1);
    }

    public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender, GH_CanvasMouseEvent e)
    {
        if (e.Button == System.Windows.Forms.MouseButtons.Left)
        {
            var p = e.CanvasLocation;
            if (grid.Contains(p) && KeyAt(p) is string k)
            { if (k != Picker.Selected) { Owner.RecordUndoEvent("Reference axis"); Picker.Select(k); } return GH_ObjectResponse.Handled; }
            if (ang.Contains(p) && AngleAt(p) is double a)
            { if (a != Picker.Angle) { Owner.RecordUndoEvent("Section angle"); Picker.SelectAngle(a); } return GH_ObjectResponse.Handled; }
            if (mir.Contains(p))
            { Owner.RecordUndoEvent("Mirror"); Picker.SetMirror(!Picker.Mirror); return GH_ObjectResponse.Handled; }
        }
        return base.RespondToMouseDown(sender, e);
    }
}

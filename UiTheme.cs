using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ====================== პალიტრა ======================
public static class Theme
{
    public static readonly Color Bg          = Color.FromArgb(26, 26, 29);
    public static readonly Color BgTop       = Color.FromArgb(38, 38, 43);
    public static readonly Color BgBottom    = Color.FromArgb(20, 20, 23);
    public static readonly Color GlassTop    = Color.FromArgb(58, 58, 64);
    public static readonly Color GlassBottom = Color.FromArgb(42, 42, 47);
    public static readonly Color Hairline    = Color.FromArgb(36, 255, 255, 255);
    public static readonly Color TextPrimary = Color.FromArgb(238, 238, 240);
    public static readonly Color TextSecondary = Color.FromArgb(150, 150, 158);

    public static readonly Color RecordRed      = Color.FromArgb(255, 69, 58);
    public static readonly Color RecordRedLight = Color.FromArgb(255, 110, 102);
    public static readonly Color RecordRedDark  = Color.FromArgb(190, 22, 28);
    public static readonly Color ShotBlueLight  = Color.FromArgb(80, 168, 255);
    public static readonly Color ShotBlueDark   = Color.FromArgb(0, 92, 200);
    public static readonly Color ActiveBlue     = Color.FromArgb(10, 132, 255);
    public static readonly Color DangerRed      = Color.FromArgb(255, 69, 58);
}

// ====================== ფონტები (ქართული) ======================
public static class Fonts
{
    private static readonly string Family = Resolve();

    private static string Resolve()
    {
        string[] prefs = { "Noto Sans Georgian", "FiraGO", "BPG Arial", "Segoe UI Variable", "Segoe UI" };
        try
        {
            using var ifc = new InstalledFontCollection();
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in ifc.Families) installed.Add(f.Name);
            foreach (var p in prefs)
                if (installed.Contains(p)) return p;
        }
        catch { }
        return "Segoe UI";
    }

    public static Font Get(float size, FontStyle style = FontStyle.Regular)
    {
        try { return new Font(Family, size, style); }
        catch { return new Font("Segoe UI", size, style); }
    }
}

// ====================== Icon-ების ჩატვირთვა ======================
public static class Icons
{
    private static readonly string Dir = Path.Combine(AppContext.BaseDirectory, "assets", "icons");
    private static readonly Dictionary<string, Image?> Cache = new();

    public static Image? Get(string name)
    {
        if (Cache.TryGetValue(name, out var img)) return img;
        Image? loaded = null;
        try
        {
            string path = Path.Combine(Dir, name + ".png");
            if (File.Exists(path))
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read);
                using var tmp = Image.FromStream(fs);
                loaded = new Bitmap(tmp);
            }
        }
        catch { loaded = null; }
        Cache[name] = loaded;
        return loaded;
    }

    public static void Draw(Graphics g, string name, Rectangle rect, float opacity = 1f)
    {
        var img = Get(name);
        if (img == null || rect.Width <= 0 || rect.Height <= 0) return;
        float scale = Math.Min((float)rect.Width / img.Width, (float)rect.Height / img.Height);
        int w = Math.Max(1, (int)(img.Width * scale));
        int h = Math.Max(1, (int)(img.Height * scale));
        var dest = new Rectangle(rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h);

        var oldMode = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (opacity >= 0.999f) g.DrawImage(img, dest);
        else
        {
            var cm = new ColorMatrix { Matrix33 = opacity };
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(cm);
            g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
        }
        g.InterpolationMode = oldMode;
    }
}

// ====================== დახმარე ხატვა ======================
public static class Draw
{
    public static GraphicsPath RoundedPath(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0 || r.Width <= 0 || r.Height <= 0) { p.AddRectangle(r); return p; }
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

public static class Native
{
    public const int WM_NCLBUTTONDOWN = 0xA1;
    public const int HT_CAPTION = 0x2;
    [DllImport("user32.dll")] public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    public static void Drag(IntPtr handle) { ReleaseCapture(); SendMessage(handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0); }
}

// ====================== აუდიო მრიცხველი ======================
public class AudioMeterBar : Control
{
    private float _level;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Level
    {
        get => _level;
        set
        {
            float v = value < 0f ? 0f : (value > 1f ? 1f : value);
            if (Math.Abs(v - _level) > 0.0015f) { _level = v; Invalidate(); }
        }
    }

    public AudioMeterBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
               | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Width <= 0 || Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int radius = Height / 2;
        var full = new Rectangle(0, 0, Width, Height);

        using (var track = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
        using (var path = Draw.RoundedPath(full, radius))
            g.FillPath(track, path);

        int w = (int)Math.Round(Width * _level);
        if (w > 2)
        {
            using var grad = new LinearGradientBrush(full, Theme.ActiveBlue, Theme.RecordRed, LinearGradientMode.Horizontal);
            grad.InterpolationColors = new ColorBlend(3)
            {
                Colors = new[] { Color.FromArgb(48, 209, 88), Color.FromArgb(255, 214, 10), Theme.RecordRed },
                Positions = new[] { 0f, 0.6f, 1f }
            };
            Region oldClip = g.Clip;
            g.SetClip(new Rectangle(0, 0, w, Height));
            using (var path = Draw.RoundedPath(full, radius)) g.FillPath(grad, path);
            g.SetClip(oldClip, CombineMode.Replace);
            oldClip.Dispose();
        }
    }
}

// ====================== მრგვალი action ღილაკი (ანიმაციით) ======================
public class CircleActionButton : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color CoreLight { get; set; } = Theme.RecordRedLight;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color CoreDark { get; set; } = Theme.RecordRedDark;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color GlowColor { get; set; } = Theme.RecordRed;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DrawCamera { get; set; } = false;

    private float _hoverAmt;
    private bool _hover, _down;
    private readonly System.Windows.Forms.Timer _anim;

    public CircleActionButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
               | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        _anim = new System.Windows.Forms.Timer { Interval = 15 };
        _anim.Tick += (s, e) =>
        {
            float target = _hover ? 1f : 0f;
            float prev = _hoverAmt;
            _hoverAmt += (target - _hoverAmt) * 0.14f;   // ნელი, გლუვი
            if (Math.Abs(target - _hoverAmt) < 0.004f) { _hoverAmt = target; _anim.Stop(); }
            if (Math.Abs(prev - _hoverAmt) > 0.0005f) Invalidate();
        };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        using var p = new GraphicsPath();
        p.AddEllipse(0, 0, Width, Height);
        Region = new Region(p);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; _anim.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; _anim.Start(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int pad = 14;
        var ring = new Rectangle(pad, pad, Width - 2 * pad, Height - 2 * pad);

        int glowR = 6 + (int)(12 * _hoverAmt);
        for (int i = glowR; i > 0; i--)
        {
            int a = 4 + (int)(7 * _hoverAmt);
            using var gb = new SolidBrush(Color.FromArgb(a, GlowColor));
            g.FillEllipse(gb, ring.X - i * 2, ring.Y - i * 2, ring.Width + i * 4, ring.Height + i * 4);
        }

        using (var rp = new Pen(Color.FromArgb(70 + (int)(40 * _hoverAmt), 255, 255, 255), 3f))
            g.DrawEllipse(rp, ring);

        int inset = _down ? 18 : 14 - (int)(2 * _hoverAmt);
        var core = new Rectangle(ring.X + inset, ring.Y + inset, ring.Width - 2 * inset, ring.Height - 2 * inset);
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(core);
            using var pgb = new PathGradientBrush(gp)
            {
                CenterColor = ControlPaint.Light(CoreLight, 0.12f * _hoverAmt),
                SurroundColors = new[] { CoreDark }
            };
            pgb.CenterPoint = new PointF(core.X + core.Width * 0.5f, core.Y + core.Height * 0.32f);
            g.FillEllipse(pgb, core);
        }

        if (DrawCamera) DrawCameraGlyph(g, core);

        using (var hi = new SolidBrush(Color.FromArgb(45 + (int)(20 * _hoverAmt), 255, 255, 255)))
        {
            var hr = new Rectangle(core.X + core.Width / 5, core.Y + core.Height / 7, core.Width * 3 / 5, core.Height / 3);
            g.FillEllipse(hi, hr);
        }
    }

    private void DrawCameraGlyph(Graphics g, Rectangle core)
    {
        int s = (int)(core.Width * 0.52f);
        int cx = core.X + core.Width / 2, cy = core.Y + core.Height / 2;
        using var white = new SolidBrush(Color.White);

        var body = new Rectangle(cx - s / 2, cy - (int)(s * 0.28f), s, (int)(s * 0.62f));
        using (var bp = Draw.RoundedPath(body, 3)) g.FillPath(white, bp);

        var bump = new Rectangle(cx - (int)(s * 0.18f), cy - (int)(s * 0.44f), (int)(s * 0.36f), (int)(s * 0.18f));
        using (var bp2 = Draw.RoundedPath(bump, 2)) g.FillPath(white, bp2);

        int lr = (int)(s * 0.22f);
        var lens = new Rectangle(cx - lr, cy - (int)(lr * 0.55f), lr * 2, lr * 2);
        using (var lb = new SolidBrush(CoreDark)) g.FillEllipse(lb, lens);
        using (var lp = new Pen(Color.White, 2f)) g.DrawEllipse(lp, lens);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim?.Dispose();
        base.Dispose(disposing);
    }
}

// ====================== ცოცხალი მონიტორის გადახედვა ======================
public class MonitorPreview : Control
{
    private Rectangle _src;
    private Bitmap? _capture;
    private readonly System.Windows.Forms.Timer _t;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Rectangle SourceBounds
    {
        get => _src;
        set { if (_src != value) { _src = value; AllocCapture(); } }
    }

    public MonitorPreview()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(12, 12, 14);
        _t = new System.Windows.Forms.Timer { Interval = 300 };
        _t.Tick += (s, e) => CaptureFrame();
    }

    public void Start() { if (_src.Width > 0) _t.Start(); }
    public void Stop() { _t.Stop(); }

    private void AllocCapture()
    {
        _capture?.Dispose();
        _capture = null;
        if (_src.Width > 0 && _src.Height > 0)
        {
            try { _capture = new Bitmap(_src.Width, _src.Height); } catch { _capture = null; }
        }
        CaptureFrame();
    }

    private void CaptureFrame()
    {
        if (_capture == null || _src.Width <= 0 || _src.Height <= 0) return;
        try
        {
            using var g = Graphics.FromImage(_capture);
            g.CopyFromScreen(_src.X, _src.Y, 0, 0, _src.Size);
        }
        catch { }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Width <= 0 || Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var clip = Draw.RoundedPath(r, 12);
        Region old = g.Clip;
        g.SetClip(clip);

        using (var bg = new SolidBrush(Color.FromArgb(12, 12, 14)))
            g.FillRectangle(bg, ClientRectangle);

        if (_capture != null)
        {
            float scale = Math.Min((float)Width / _capture.Width, (float)Height / _capture.Height);
            int w = Math.Max(1, (int)(_capture.Width * scale));
            int h = Math.Max(1, (int)(_capture.Height * scale));
            var dest = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_capture, dest);
        }
        else
        {
            TextRenderer.DrawText(g, "გადახედვა მიუწვდომელია", Fonts.Get(9f), ClientRectangle,
                Theme.TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        g.SetClip(old, CombineMode.Replace);
        old.Dispose();

        using (var pen = new Pen(Theme.Hairline, 1f))
            g.DrawPath(pen, clip);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _t?.Dispose(); _capture?.Dispose(); }
        base.Dispose(disposing);
    }
}

// ====================== Toggle ჩიფი ======================
public class ToggleChip : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconOn { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconOff { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption { get; set; } = "";
    public event EventHandler? ActiveChanged;

    private bool _active;
    private bool _hover;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => _active;
        set { if (_active != value) { _active = value; Invalidate(); ActiveChanged?.Invoke(this, EventArgs.Empty); } }
    }

    public ToggleChip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
               | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { Active = !Active; base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Draw.RoundedPath(r, 14);

        Color top = _active ? Color.FromArgb(38, 92, 168) : Theme.GlassTop;
        Color bot = _active ? Color.FromArgb(20, 64, 130) : Theme.GlassBottom;
        if (_hover) { top = ControlPaint.Light(top, 0.08f); bot = ControlPaint.Light(bot, 0.08f); }

        using (var fill = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), top, bot, LinearGradientMode.Vertical))
            g.FillPath(fill, path);
        using (var pen = new Pen(_active ? Theme.ActiveBlue : Theme.Hairline, _active ? 1.5f : 1f))
            g.DrawPath(pen, path);

        int iconBox = Height - 22;
        var iconRect = new Rectangle(14, (Height - iconBox) / 2, iconBox, iconBox);
        Icons.Draw(g, _active ? IconOn : IconOff, iconRect, _active ? 1f : 0.55f);

        var textRect = new Rectangle(iconRect.Right + 10, 0, Width - iconRect.Right - 16, Height);
        TextRenderer.DrawText(g, Caption, Fonts.Get(10.5f), textRect,
            _active ? Theme.TextPrimary : Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// ====================== Glass ღილაკი ======================
public class GlassButton : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Icon { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 14;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? Accent { get; set; } = null;

    private bool _hover, _down;

    public GlassButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
               | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Draw.RoundedPath(r, CornerRadius);

        Color top = Theme.GlassTop, bot = Theme.GlassBottom;
        if (Accent.HasValue) { top = ControlPaint.Light(Accent.Value, 0.12f); bot = Accent.Value; }
        if (_hover) { top = ControlPaint.Light(top, 0.10f); bot = ControlPaint.Light(bot, 0.10f); }
        if (_down) { top = ControlPaint.Dark(top, 0.04f); bot = ControlPaint.Dark(bot, 0.04f); }

        using (var fill = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), top, bot, LinearGradientMode.Vertical))
            g.FillPath(fill, path);
        using (var pen = new Pen(Theme.Hairline, 1f))
            g.DrawPath(pen, path);

        if (string.IsNullOrEmpty(Caption))
        {
            int box = Math.Min(Width, Height) - 18;
            Icons.Draw(g, Icon, new Rectangle((Width - box) / 2, (Height - box) / 2, box, box));
        }
        else
        {
            int iconBox = Height - 22;
            var iconRect = new Rectangle(16, (Height - iconBox) / 2, iconBox, iconBox);
            Icons.Draw(g, Icon, iconRect);
            var textRect = new Rectangle(iconRect.Right + 10, 0, Width - iconRect.Right - 18, Height);
            TextRenderer.DrawText(g, Caption, Fonts.Get(10.5f), textRect, Theme.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

// ============================================================
// უკუთვლა ჩაწერამდე (3 · 2 · 1). დაჭერა ან F10 აუქმებს.
// ============================================================
public class CountdownOverlay : Form
{
    private readonly int _total;
    private readonly bool _sound;
    private readonly TaskCompletionSource<bool> _tcs = new();
    private readonly System.Windows.Forms.Timer _t;
    private readonly System.Diagnostics.Stopwatch _sw = new();
    private int _shown;          // ამჟამად ნაჩვენები ციფრი
    private float _frac = 1f;    // მიმდინარე წამის დარჩენილი ნაწილი 1..0
    private const int S = 168;

    public CountdownOverlay(Rectangle target, int seconds, bool sound)
    {
        _total = Math.Max(1, seconds);
        _shown = _total;
        _sound = sound;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ShowInTaskbar   = false;
        TopMost         = true;
        DoubleBuffered  = true;
        BackColor       = Theme.BgTop;
        ClientSize      = Dpi.Sz(S, S);
        Cursor          = Cursors.Hand;
        Location        = new Point(target.X + (target.Width - Dpi.S(S)) / 2, target.Y + (target.Height - Dpi.S(S)) / 2);

        _t = new System.Windows.Forms.Timer { Interval = 16 };
        _t.Tick += (_, _) => Step();
        MouseDown += (_, _) => Cancel();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = new GraphicsPath();
        p.AddEllipse(0, 0, Width, Height);          // მრგვალი ფანჯარა
        Region = new Region(p);
        Native.ExcludeFromCapture(Handle);
    }

    public Task<bool> RunAsync()
    {
        Show();
        if (_sound) Sfx.Tick();
        _sw.Start();
        _t.Start();
        return _tcs.Task;
    }

    public void Cancel() => Finish(false);

    private void Step()
    {
        double remaining = _total - _sw.Elapsed.TotalSeconds;
        if (remaining <= 0) { Finish(true); return; }

        int shown = (int)Math.Ceiling(remaining);
        if (shown != _shown)
        {
            _shown = shown;
            if (_sound) Sfx.Tick();
        }
        _frac = (float)(remaining - (shown - 1));     // 1 → 0 ყოველ წამში
        Invalidate();
    }

    private void Finish(bool ok)
    {
        if (_tcs.Task.IsCompleted) return;
        _t.Stop();
        _tcs.TrySetResult(ok);
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Dpi.Begin(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // რგოლი: ფონური ბილიკი + წითელი რკალი, რომელიც წამის განმავლობაში იკლებს
        const float w = 5f;
        var ring = new RectangleF(w + 10, w + 10, S - (w + 10) * 2, S - (w + 10) * 2);
        using (var track = new Pen(Theme.Ink(34), w))
            g.DrawEllipse(track, ring);
        if (_frac > 0.002f)
        {
            using var arc = new Pen(Theme.RecordRed, w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arc, ring, -90f, 360f * _frac);
        }

        // ციფრი: ზუსტად გეომეტრიული ცენტრი (ტექსტის ბლოკის ზომის გარეშე)
        using var path = new GraphicsPath();
        using (var ff = new FontFamily("Segoe UI"))
            path.AddString(_shown.ToString(), ff, (int)FontStyle.Bold, 62f, PointF.Empty, StringFormat.GenericTypographic);
        var b = path.GetBounds();
        using (var m = new Matrix())
        {
            m.Translate(S / 2f - (b.X + b.Width / 2f), S / 2f - (b.Y + b.Height / 2f));
            path.Transform(m);
        }
        using (var br = new SolidBrush(Theme.TextPrimary))
            g.FillPath(br, path);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _t?.Dispose();
        base.Dispose(disposing);
    }
}

// ============================================================
// ჩასაწერი არის არჩევა — ეკრანზე მართკუთხედის გავლება
// სწრაფი რენდერი: წინასწარ გამზადებული (PArgb) ორი სურათი — ბნელი და ნათელი;
// ყოველ მოძრაობაზე მხოლოდ შეცვლილი ზოლი იხატება და არა მთელი ეკრანი.
// ============================================================
public class RegionPickerForm : Form
{
    private readonly Bitmap _bright;   // ორიგინალი ეკრანი
    private readonly Bitmap _dim;      // დაბნელებული ვარიანტი
    private Point _start;
    private Rectangle _cur;
    private bool _drawing;

    /// <summary>არჩეული არე ვირტუალური ეკრანის კოორდინატებში, ან null (გაუქმება).</summary>
    public Rectangle? Selected { get; private set; }

    public RegionPickerForm(Bitmap screenShot)
    {
        int w = screenShot.Width, h = screenShot.Height;
        _bright = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(_bright))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(screenShot, 0, 0);
        }
        _dim = new Bitmap(_bright);
        using (var g = Graphics.FromImage(_dim))
        using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            g.FillRectangle(b, 0, 0, w, h);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        Bounds          = SystemInformation.VirtualScreen;
        TopMost         = true;
        Cursor          = Cursors.Cross;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }   // ფონს ჩვენ თვითონ ვხატავთ

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var clip = e.ClipRectangle;

        // მხოლოდ დაზიანებული ზოლი: დაბნელებული ფონი + (თუ არის) არჩეული არე ნათლად
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(_dim, clip, clip, GraphicsUnit.Pixel);
        if (_drawing && _cur.Width > 0 && _cur.Height > 0)
        {
            var vis = Rectangle.Intersect(_cur, clip);
            if (!vis.IsEmpty) g.DrawImage(_bright, vis, vis, GraphicsUnit.Pixel);
        }
        g.CompositingMode = CompositingMode.SourceOver;

        if (_drawing && _cur.Width > 0 && _cur.Height > 0)
        {
            using var pen = new Pen(Theme.RecordRed, 2f);
            g.DrawRectangle(pen, _cur);

            string label = $"{_cur.Width} × {_cur.Height}";
            var f = Fonts.Get(9f);
            var sz = TextRenderer.MeasureText(label, f);
            var tag = new Rectangle(_cur.X, Math.Max(0, _cur.Y - sz.Height - 10), sz.Width + 14, sz.Height + 6);
            using (var b = new SolidBrush(Theme.RecordRed)) g.FillRectangle(b, tag);
            TextRenderer.DrawText(g, label, f, tag, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        else if (!_drawing)
        {
            var hint = HintRect();
            if (hint.IntersectsWith(clip))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = Draw.RoundedPath(hint, Dpi.S(20));
                using (var b = new SolidBrush(Color.FromArgb(235, 24, 26, 33))) g.FillPath(b, path);
                TextRenderer.DrawText(g, "გაავლე მართკუთხედი ჩასაწერ არეზე  ·  Esc — გაუქმება",
                    Fonts.Get(9.5f), hint, Theme.TextPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    private Rectangle HintRect()
    {
        var wa = Screen.FromPoint(Cursor.Position).Bounds;
        var vs = SystemInformation.VirtualScreen;
        return new Rectangle(wa.X - vs.X + wa.Width / 2 - Dpi.S(200), wa.Y - vs.Y + Dpi.S(48), Dpi.S(400), Dpi.S(40));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _drawing = true; _start = e.Location; _cur = new Rectangle(_start, Size.Empty);
        Invalidate(HintRect());      // მინიშნება ქრება
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_drawing) return;
        var old = _cur;
        // მონიშვნა იმ მონიტორს არ სცდება, სადაც დაიწყო — ჩაიწერება ზუსტად ის, რაც ჩანს
        var vs = SystemInformation.VirtualScreen;
        var scr = Screen.FromPoint(new Point(_start.X + vs.X, _start.Y + vs.Y)).Bounds;
        scr.Offset(-vs.X, -vs.Y);
        int ex = Math.Clamp(e.X, scr.Left, scr.Right), ey = Math.Clamp(e.Y, scr.Top, scr.Bottom);
        int x = Math.Min(_start.X, ex), y = Math.Min(_start.Y, ey);
        _cur = new Rectangle(x, y, Math.Abs(_start.X - ex), Math.Abs(_start.Y - ey));

        InvalidateSelection(old, _cur);
    }

    // მხოლოდ რაც შეიცვალა: ძველსა და ახალ მართკუთხედს შორის სხვაობა + ორივეს ჩარჩო + წარწერა.
    // (ადრე მთელი მართკუთხედი ხელახლა იხატებოდა ყოველ მოძრაობაზე — აქედან იყო "ჭედვა")
    private void InvalidateSelection(Rectangle oldR, Rectangle newR)
    {
        using var reg = new Region(oldR);
        reg.Xor(newR);
        const int f = 6;
        foreach (var r in new[] { oldR, newR })
        {
            reg.Union(new Rectangle(r.X - f, r.Y - f, r.Width + 2 * f, f * 2));
            reg.Union(new Rectangle(r.X - f, r.Bottom - f, r.Width + 2 * f, f * 2));
            reg.Union(new Rectangle(r.X - f, r.Y - f, f * 2, r.Height + 2 * f));
            reg.Union(new Rectangle(r.Right - f, r.Y - f, f * 2, r.Height + 2 * f));
            reg.Union(new Rectangle(r.X, Math.Max(0, r.Y - Dpi.S(44)), Dpi.S(260), Dpi.S(48)));
        }
        Invalidate(reg);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !_drawing) return;
        _drawing = false;
        if (_cur.Width >= 48 && _cur.Height >= 48)
        {
            var vs = SystemInformation.VirtualScreen;
            // ენკოდერს ლუწი ზომები სჭირდება
            Selected = new Rectangle(_cur.X + vs.X, _cur.Y + vs.Y, _cur.Width & ~1, _cur.Height & ~1);
        }
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _bright?.Dispose(); _dim?.Dispose(); }
        base.Dispose(disposing);
    }
}

// ============================================================
// არჩეული არის წითელი ჩარჩო ჩაწერამდე — გადასაადგილებელი და ზომის შესაცვლელი.
// ფანჯრის ფორმა (Region) მხოლოდ ჩარჩოს, სახელურებისა და ზომის ბეჯისგან შედგება,
// ამიტომ ჩარჩოს შიგნით მაუსი ქვემოთ მდებარე აპებს ჩვეულებრივ აღწევს.
// ============================================================
public class RegionAdjustOverlay : Form
{
    private static readonly int M = Dpi.S(14);        // ფანჯრის დამატებითი ველი არის გარშემო (სახელურებისთვის)
    private static readonly int T = Dpi.S(4);         // ჩარჩოს სისქე
    private static readonly int HS = Dpi.S(12);       // სახელურის ზომა
    private const int MinSize = 64;
    private static readonly int ChipH = Dpi.S(26);

    private enum Hit { None, Move, N, S, E, W, NE, NW, SE, SW }

    private Rectangle _area;         // არე ეკრანის კოორდინატებში
    private Hit _drag = Hit.None;
    private Point _dragCursor;
    private Rectangle _dragArea;

    /// <summary>მომხმარებელმა არე შეცვალა (გადაწია ან ზომა შეცვალა).</summary>
    public event Action<Rectangle>? AreaChanged;

    public Rectangle Area => _area;

    public RegionAdjustOverlay(Rectangle area)
    {
        _area = area;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ShowInTaskbar   = false;
        TopMost         = true;
        BackColor       = Theme.RecordRed;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer, true);
        Apply();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; }  // NOACTIVATE | TOOLWINDOW
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.ExcludeFromCapture(Handle);     // ჩანაწერში არასდროს მოხვდეს
        ApplyShape();
    }

    /// <summary>არის გარედან შეცვლა (ივენტის გარეშე).</summary>
    public void SetArea(Rectangle area)
    {
        if (_area == area) return;
        _area = area;
        Apply();
    }

    private void Apply()
    {
        Bounds = new Rectangle(_area.X - M, _area.Y - M, _area.Width + M * 2, _area.Height + M * 2);
        if (IsHandleCreated) ApplyShape();
        Invalidate();
    }

    // ---- გეომეტრია (ფანჯრის ლოკალური კოორდინატები) ----
    private Rectangle Inner => new(M, M, _area.Width, _area.Height);

    private Rectangle[] Bands()
    {
        var r = Inner;
        return new[]
        {
            new Rectangle(r.X - T, r.Y - T, r.Width + T * 2, T),          // ზედა
            new Rectangle(r.X - T, r.Bottom, r.Width + T * 2, T),         // ქვედა
            new Rectangle(r.X - T, r.Y, T, r.Height),                     // მარცხენა
            new Rectangle(r.Right, r.Y, T, r.Height),                     // მარჯვენა
        };
    }

    private (Rectangle R, Hit H)[] Handles()
    {
        var r = Inner;
        int l = r.X - T / 2, rt = r.Right + T / 2, t = r.Y - T / 2, b = r.Bottom + T / 2;
        int mx = r.X + r.Width / 2, my = r.Y + r.Height / 2;
        Rectangle H(int cx, int cy) => new(cx - HS / 2, cy - HS / 2, HS, HS);
        return new[]
        {
            (H(l, t), Hit.NW), (H(mx, t), Hit.N), (H(rt, t), Hit.NE),
            (H(l, my), Hit.W),                     (H(rt, my), Hit.E),
            (H(l, b), Hit.SW), (H(mx, b), Hit.S), (H(rt, b), Hit.SE),
        };
    }

    private string ChipText => $"{_area.Width} × {_area.Height}";

    private Rectangle Chip()
    {
        var sz = TextRenderer.MeasureText(ChipText, Fonts.Get(9f, FontStyle.Bold));
        int w = Math.Min(sz.Width + Dpi.S(44), Math.Max(Dpi.S(60), Inner.Width - Dpi.S(24)));
        var r = Inner;
        return new Rectangle(r.X + (r.Width - w) / 2, r.Y + Dpi.S(10), w, ChipH);
    }

    private void ApplyShape()
    {
        using var path = new GraphicsPath(FillMode.Winding);
        foreach (var b in Bands()) path.AddRectangle(b);
        foreach (var h in Handles()) path.AddRectangle(h.R);
        if (Inner.Width > 90 && Inner.Height > 70) path.AddRectangle(Chip());
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    private Hit HitTest(Point p)
    {
        foreach (var h in Handles()) if (h.R.Contains(p)) return h.H;
        if (Inner.Width > 90 && Inner.Height > 70 && Chip().Contains(p)) return Hit.Move;
        var r = Inner;
        var bands = Bands();
        if (bands[0].Contains(p)) return Hit.N;
        if (bands[1].Contains(p)) return Hit.S;
        if (bands[2].Contains(p)) return Hit.W;
        if (bands[3].Contains(p)) return Hit.E;
        return Hit.None;
    }

    private static Cursor CursorFor(Hit h) => h switch
    {
        Hit.Move => Cursors.SizeAll,
        Hit.N or Hit.S => Cursors.SizeNS,
        Hit.E or Hit.W => Cursors.SizeWE,
        Hit.NW or Hit.SE => Cursors.SizeNWSE,
        Hit.NE or Hit.SW => Cursors.SizeNESW,
        _ => Cursors.Default
    };

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _drag = HitTest(e.Location);
        if (_drag == Hit.None) return;
        _dragCursor = Cursor.Position;
        _dragArea = _area;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag == Hit.None)
        {
            Cursor = CursorFor(HitTest(e.Location));
            return;
        }

        // საზღვარი — ერთი მონიტორი: გადაადგილებისას კურსორის ქვეშ მყოფი, ზომის ცვლისას საწყისი
        var vs = (_drag == Hit.Move ? Screen.FromPoint(Cursor.Position)
                                    : Screen.FromRectangle(_dragArea)).Bounds;
        int dx = Cursor.Position.X - _dragCursor.X, dy = Cursor.Position.Y - _dragCursor.Y;
        int l = _dragArea.Left, t = _dragArea.Top, r = _dragArea.Right, b = _dragArea.Bottom;

        if (_drag == Hit.Move)
        {
            int w = Math.Min(_dragArea.Width, vs.Width) & ~1, h = Math.Min(_dragArea.Height, vs.Height) & ~1;
            l = Math.Clamp(l + dx, vs.Left, vs.Right - w);
            t = Math.Clamp(t + dy, vs.Top, vs.Bottom - h);
            r = l + w; b = t + h;
        }
        else
        {
            if (_drag is Hit.W or Hit.NW or Hit.SW) l = Math.Clamp(l + dx, vs.Left, r - MinSize);
            if (_drag is Hit.E or Hit.NE or Hit.SE) r = Math.Clamp(r + dx, l + MinSize, vs.Right);
            if (_drag is Hit.N or Hit.NW or Hit.NE) t = Math.Clamp(t + dy, vs.Top, b - MinSize);
            if (_drag is Hit.S or Hit.SW or Hit.SE) b = Math.Clamp(b + dy, t + MinSize, vs.Bottom);
            r = l + ((r - l) & ~1);        // ენკოდერს ლუწი ზომები სჭირდება
            b = t + ((b - t) & ~1);
        }

        var na = new Rectangle(l, t, r - l, b - t);
        if (na == _area) return;
        _area = na;
        Apply();
        AreaChanged?.Invoke(_area);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _drag = Hit.None;
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.RecordRed);

        // ზომის ბეჯი (ჩარჩოს ზედა-ცენტრში, ბეჯი ახლა გადაადგილების სახელურიცაა)
        if (Inner.Width > 90 && Inner.Height > 70)
        {
            var chip = Chip();
            using (var b = new SolidBrush(Color.FromArgb(24, 26, 33))) g.FillRectangle(b, chip);
            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                g.DrawRectangle(pen, chip.X, chip.Y, chip.Width - 1, chip.Height - 1);
            TextRenderer.DrawText(g, ChipText, Fonts.Get(9f, FontStyle.Bold),
                new Rectangle(chip.X + Dpi.S(26), chip.Y, chip.Width - Dpi.S(30), chip.Height), Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            // ⤧ — გადაადგილების ნიშანი
            using var ip = new Pen(Color.FromArgb(200, 255, 255, 255), 1.5f);
            int cx = chip.X + Dpi.S(13), cy = chip.Y + ChipH / 2;
            g.DrawLine(ip, cx - 5, cy, cx + 5, cy);
            g.DrawLine(ip, cx, cy - 5, cx, cy + 5);
        }

        // სახელურები: თეთრი კვადრატი წითელი კონტურით
        foreach (var h in Handles())
        {
            using var wb = new SolidBrush(Color.White);
            g.FillRectangle(wb, h.R);
            using var pen = new Pen(Theme.RecordRed, 2f);
            g.DrawRectangle(pen, h.R.X + 1, h.R.Y + 1, h.R.Width - 2, h.R.Height - 2);
        }
    }
}

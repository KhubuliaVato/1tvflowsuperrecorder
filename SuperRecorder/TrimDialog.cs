using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// ============================================================
// დროის ზოლი ორი სახელურით: მოსაჭრელი ნაწილი დაბნელებულია
// ============================================================
public class TrimBar : Control
{
    private const int HandleW = 12;
    private double _start, _end = 1, _cursor;
    private int _drag;          // 0 არაფერი · 1 დასაწყისი · 2 დასასრული · 3 კურსორი
    private int _active = 1;    // კლავიატურით რომელი სახელური იძვრის

    public readonly List<Bitmap> Strip = new();

    /// <summary>ვიდეოს ხანგრძლივობა წამებში.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public double Length { get; set; } = 1;
    public double Start => _start;
    public double End => _end;

    /// <summary>პრევიუ ამ წამზე უნდა გადავიდეს.</summary>
    public event Action<double>? Seek;
    public event Action? RangeChanged;

    public TrimBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        TabStop = true;
    }

    private double MinGap => Math.Min(0.5, Length);
    private int Track => Math.Max(1, Dpi.Logical(Width) - HandleW * 2);
    private float X(double seconds) => HandleW + (float)(seconds / Length * Track);
    private double At(int x) => Math.Clamp((x - HandleW) * Length / Track, 0, Length);

    public void SetRange(double start, double end)
    {
        _start = Math.Clamp(start, 0, Math.Max(0, Length - MinGap));
        _end = Math.Clamp(end, _start + MinGap, Length);
        Invalidate();
        RangeChanged?.Invoke();
    }

    private void Move(int what, double to)
    {
        if (what == 1) { SetRange(Math.Min(to, _end - MinGap), _end); _cursor = _start; }
        else if (what == 2) { SetRange(_start, Math.Max(to, _start + MinGap)); _cursor = _end; }
        else _cursor = to;
        Invalidate();
        Seek?.Invoke(_cursor);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        int x = Dpi.Logical(e.Location).X;
        float toStart = Math.Abs(x - (X(_start) - HandleW / 2f)), toEnd = Math.Abs(x - (X(_end) + HandleW / 2f));
        _drag = Math.Min(toStart, toEnd) <= HandleW ? (toStart <= toEnd ? 1 : 2) : 3;
        if (_drag != 3) _active = _drag;
        Move(_drag, _drag == 3 ? At(x) : _drag == 1 ? At(x + HandleW / 2) : At(x - HandleW / 2));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int x = Dpi.Logical(e.Location).X;
        if (_drag == 0)
        {
            bool onHandle = Math.Abs(x - (X(_start) - HandleW / 2f)) <= HandleW ||
                            Math.Abs(x - (X(_end) + HandleW / 2f)) <= HandleW;
            Cursor = onHandle ? Cursors.SizeWE : Cursors.Hand;
            return;
        }
        Move(_drag, _drag == 3 ? At(x) : _drag == 1 ? At(x + HandleW / 2) : At(x - HandleW / 2));
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = 0; }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    // ისრები: ზუსტი მორგება (Shift — 1 წამით)
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is not (Keys.Left or Keys.Right)) return;
        double step = (e.Shift ? 1.0 : 0.1) * (e.KeyCode == Keys.Left ? -1 : 1);
        Move(_active, (_active == 1 ? _start : _end) + step);
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var film = new Rectangle(HandleW, 4, Track, uh - 8);

        using (var back = new SolidBrush(Theme.Well)) g.FillRectangle(back, film);
        if (Strip.Count > 0)
        {
            var state = g.Save();
            g.SetClip(film);
            float cell = film.Width / (float)Math.Max(1, Strip.Capacity);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            for (int i = 0; i < Strip.Count; i++)
            {
                var bmp = Strip[i];
                float scale = Math.Max(cell / bmp.Width, film.Height / (float)bmp.Height);
                var slot = new RectangleF(film.X + i * cell, film.Y, cell, film.Height);
                g.SetClip(slot);
                g.DrawImage(bmp, slot.X + (cell - bmp.Width * scale) / 2f, slot.Y + (film.Height - bmp.Height * scale) / 2f,
                            bmp.Width * scale, bmp.Height * scale);
                g.SetClip(film);
            }
            g.Restore(state);
        }

        float x1 = X(_start), x2 = X(_end);
        using (var shade = new SolidBrush(Color.FromArgb(165, 12, 14, 20)))
        {
            g.FillRectangle(shade, film.Left, film.Top, x1 - film.Left, film.Height);
            g.FillRectangle(shade, x2, film.Top, film.Right - x2, film.Height);
        }
        using (var frame = new Pen(Theme.ActiveBlue, 3f)) g.DrawRectangle(frame, x1, film.Y, x2 - x1, film.Height);

        void Handle(float left, bool focused)
        {
            using var path = Draw.RoundedPathF(new RectangleF(left, 2, HandleW, uh - 4), 4);
            using var fill = new SolidBrush(focused && Focused ? ControlPaint.Light(Theme.ActiveBlue, 0.4f) : Theme.ActiveBlue);
            g.FillPath(fill, path);
            using var grip = new Pen(Color.White, 1.6f);
            g.DrawLine(grip, left + HandleW / 2f, uh / 2f - 8, left + HandleW / 2f, uh / 2f + 8);
        }
        Handle(x1 - HandleW, _active == 1);
        Handle(x2, _active == 2);

        using var playhead = new Pen(Color.FromArgb(240, 255, 204, 0), 2f);
        g.DrawLine(playhead, X(_cursor), 1, X(_cursor), uh - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { foreach (var b in Strip) b.Dispose(); Strip.Clear(); }
        base.Dispose(disposing);
    }
}

// ============================================================
// ვიდეოს მოჭრა: დასაწყისიდან და ბოლოდან ზედმეტის მოშორება
// ============================================================
public class TrimDialog : Form
{
    private const int DW = 760, DH = 628, DR = 20, StripCount = 10;

    private readonly string _path;
    private readonly PictureBox _preview;
    private readonly TrimBar _bar;
    private readonly Label _lblInfo, _lblStatus;
    private readonly GlassButton _btnSave, _btnCancel;
    private VideoSource? _video;
    private double _wanted = -1;
    private bool _loadingFrame, _closed;
    private CancellationTokenSource? _rendering;

    /// <summary>შექმნილი ფაილი, ან null თუ არაფერი შენახულა.</summary>
    public string? SavedPath { get; private set; }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; }
    }

    public TrimDialog(string path)
    {
        _path = path;
        Text = "ვიდეოს მოჭრა";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.CenterScreen;
        ClientSize      = new Size(DW, DH);
        BackColor       = Theme.Bg;
        DoubleBuffered  = true;
        KeyPreview      = true;
        ShowInTaskbar   = false;
        MouseDown      += DragWindow;

        var title = MakeLabel("ვიდეოს მოჭრა", 14f, FontStyle.Bold, Theme.TextPrimary, new Rectangle(24, 16, 400, 30));
        var file = MakeLabel(Path.GetFileName(path), 8.5f, FontStyle.Regular, Theme.TextSecondary, new Rectangle(24, 46, DW - 48, 20));

        _preview = new PictureBox
        {
            Bounds = new Rectangle(24, 72, DW - 48, 372), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Well
        };

        _bar = new TrimBar { Bounds = new Rectangle(24, 456, DW - 48, 58), Enabled = false };
        _bar.Seek += seconds => { _wanted = seconds; LoadFrame(); };
        _bar.RangeChanged += UpdateInfo;

        _lblInfo = MakeLabel("ვიდეო იტვირთება…", 9.5f, FontStyle.Regular, Theme.TextPrimary, new Rectangle(24, 522, DW - 48, 22));
        _lblStatus = MakeLabel("ლურჯი სახელურები გადაათრიე · ← → ზუსტი მორგება · ორიგინალი არ შეიცვლება", 8.5f,
                               FontStyle.Regular, Theme.TextSecondary, new Rectangle(24, 546, DW - 48, 20));

        _btnCancel = new GlassButton { Caption = "დახურვა", CornerRadius = 14, Location = new Point(24, DH - 52), Size = new Size(140, 38) };
        _btnCancel.Click += (_, _) => CancelOrClose();
        _btnSave = new GlassButton
        {
            Caption = "ახალ ფაილად შენახვა", CornerRadius = 14, Accent = Theme.ActiveBlue,
            Location = new Point(DW - 24 - 210, DH - 52), Size = new Size(210, 38), Enabled = false
        };
        _btnSave.Click += (_, _) => Save();

        Controls.AddRange(new Control[] { title, file, _preview, _bar, _lblInfo, _lblStatus, _btnCancel, _btnSave });
        Dpi.ScaleTree(this);

        Shown += (_, _) => Load_();
    }

    private Label MakeLabel(string text, float size, FontStyle style, Color color, Rectangle bounds)
    {
        var label = new Label
        {
            Text = text, Font = Fonts.Get(size, style), ForeColor = color, BackColor = Color.Transparent,
            Bounds = bounds, AutoEllipsis = true, UseMnemonic = false
        };
        label.MouseDown += DragWindow;
        return label;
    }

    private void DragWindow(object? s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.Drag(Handle); }

    private async void Load_()
    {
        try
        {
            var video = await VideoSource.OpenAsync(_path);
            if (_closed) return;
            _video = video;
            _bar.Length = Math.Max(0.1, video.Duration.TotalSeconds);
            _bar.Strip.Capacity = StripCount;
            _bar.SetRange(0, _bar.Length);
            _bar.Enabled = true;
            _wanted = 0;
            LoadFrame();
            _bar.Focus();

            // ზოლის კადრი თუ ვერ ამოვიდა, ვიდეო მაინც გახსნილია და მოჭრა შესაძლებელია
            try
            {
                for (int i = 0; i < StripCount; i++)
                {
                    var frame = await video.FrameAsync(TimeSpan.FromSeconds(_bar.Length * (i + 0.5) / StripCount), 160, 0);
                    if (_closed) { frame.Dispose(); return; }
                    _bar.Strip.Add(frame);
                    _bar.Invalidate();
                }
            }
            catch (Exception ex) { NoFrame(ex); }
        }
        catch (Exception ex)
        {
            AppLog.Write("TrimDialog.Load", ex);
            if (_closed) return;
            _lblInfo.Text = "ვიდეო ვერ გაიხსნა";
            _lblStatus.Text = ex.Message;
        }
    }

    private void NoFrame(Exception ex)
    {
        AppLog.Write("TrimDialog.Frame", ex);
        if (!_closed) _lblStatus.Text = "ზოგ ადგილას კადრი არ ჩანს — შედეგი გადაამოწმე";
    }

    // ერთდროულად ერთი კადრი იტვირთება; გადათრევისას მხოლოდ ბოლო მოთხოვნა სრულდება
    private async void LoadFrame()
    {
        if (_loadingFrame || _video == null) return;
        _loadingFrame = true;
        try
        {
            while (_wanted >= 0 && !_closed)
            {
                double at = _wanted; _wanted = -1;
                var frame = await _video.FrameAsync(TimeSpan.FromSeconds(at), _preview.Width, 0);
                if (_closed) { frame.Dispose(); return; }
                var old = _preview.Image;
                _preview.Image = frame;
                old?.Dispose();
            }
        }
        catch (Exception ex) { NoFrame(ex); }
        finally { _loadingFrame = false; }
    }

    private static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds, 1));
        return $"{(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds / 100}";
    }

    private bool HasChange => _bar.Start > 0.05 || _bar.End < _bar.Length - 0.05;

    private void UpdateInfo()
    {
        _lblInfo.Text = $"დასაწყისი {Clock(_bar.Start)}   ·   დასასრული {Clock(_bar.End)}   ·   " +
                        $"დარჩება {Clock(_bar.End - _bar.Start)}  (იყო {Clock(_bar.Length)})";
        _btnSave.Enabled = _video != null && _rendering == null && HasChange;
        _btnSave.Invalidate();
    }

    private async void Save()
    {
        if (_video == null || _rendering != null || !HasChange) return;
        string output = FileNaming.Unique(Path.Combine(Path.GetDirectoryName(_path)!,
            Path.GetFileNameWithoutExtension(_path) + "_trim.mp4"));

        _rendering = new CancellationTokenSource();
        _bar.Enabled = false; _btnSave.Enabled = false; _btnSave.Invalidate();
        _btnCancel.Caption = "გაუქმება"; _btnCancel.Invalidate();
        var progress = new Progress<double>(p =>
        {
            if (_rendering != null && !_closed) _lblStatus.Text = $"ინახება… {Math.Clamp(p, 0, 100):0}%";
        });
        _lblStatus.Text = "ინახება…";
        try
        {
            await _video.TrimAsync(TimeSpan.FromSeconds(_bar.Start), TimeSpan.FromSeconds(_bar.End),
                                   output, progress, _rendering.Token);
            SavedPath = output;
            _rendering.Dispose(); _rendering = null;
            if (!_closed) { DialogResult = DialogResult.OK; Close(); }
        }
        catch (Exception ex)
        {
            bool cancelled = ex is OperationCanceledException;
            if (!cancelled) AppLog.Write("TrimDialog.Save", ex);
            _rendering?.Dispose(); _rendering = null;
            if (_closed) return;
            _bar.Enabled = true;
            _btnCancel.Caption = "დახურვა"; _btnCancel.Invalidate();
            UpdateInfo();
            _lblStatus.Text = cancelled ? "შენახვა გაუქმდა" : "ვერ შეინახა: " + ex.Message;
        }
    }

    private void CancelOrClose()
    {
        if (_rendering != null) _rendering.Cancel();
        else Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // შენახვის დროს ფანჯარა არ იხურება — ჯერ გაუქმება სრულდება
        if (_rendering != null && e.CloseReason == CloseReason.UserClosing) { _rendering.Cancel(); e.Cancel = true; }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closed = true;
        _rendering?.Cancel();
        base.OnFormClosed(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { CancelOrClose(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), Dpi.S(DR));
        Region = new Region(p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var (uw, uh) = Dpi.Begin(e.Graphics, this);
        Glass.Surface(e.Graphics, new Rectangle(0, 0, uw, uh), DR);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _preview?.Image?.Dispose();
        base.Dispose(disposing);
    }
}

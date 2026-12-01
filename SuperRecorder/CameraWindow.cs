using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ScreenRecorderLib;

// ============================================================
// კამერის ცოცხალი კადრები. ბიბლიოთეკას preview-ს მხოლოდ ჩაწერისას აძლევს,
// ამიტომ კამერა "იწერება" ნაკადში, რომელიც ყველაფერს აგდებს — დისკზე არაფერი იწერება.
// (ბიბლიოთეკის საკუთარი კამერის overlay ვიდეოში არ ჩანდა, ამიტომ ვიყენებთ მცურავ ფანჯარას.)
// ============================================================
public sealed class CameraFeed : IDisposable
{
    private sealed class DiscardStream : Stream
    {
        private long _pos, _len;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => true;
        public override long Length => _len;
        public override long Position { get => _pos; set => _pos = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) =>
            _pos = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? _pos + offset : _len + offset;
        public override void SetLength(long value) => _len = value;
        public override void Write(byte[] buffer, int offset, int count) { _pos += count; _len = Math.Max(_len, _pos); }
    }

    private Recorder? _recorder;
    private readonly ManualResetEventSlim _finished = new(false);
    private volatile bool _stopping;

    /// <summary>ახალი კადრი (ფონური thread-იდან). მიმღები ხდება Bitmap-ის მფლობელი.</summary>
    public event Action<Bitmap>? Frame;
    /// <summary>კამერა ვერ ჩაირთო ან გაითიშა (ფონური thread-იდან).</summary>
    public event Action<string>? Failed;

    public static List<(string Name, string Id)> Devices()
    {
        var list = new List<(string, string)>();
        try
        {
            foreach (var d in Recorder.GetSystemVideoCaptureDevices())
                list.Add((d.FriendlyName, d.DeviceName));
        }
        catch (Exception ex) { AppLog.Write("CameraFeed.Devices", ex); }
        return list;
    }

    public void Start(string deviceId)
    {
        var source = new VideoCaptureRecordingSource(deviceId)
        {
            IsVideoFramePreviewEnabled = true,
            VideoFramePreviewSize = new ScreenSize(640, 0)
        };
        source.OnFrameRecorded += (_, e) =>
        {
            if (_stopping) return;
            try
            {
                var d = e.BitmapData;
                // მონაცემები მხოლოდ ამ გამოძახების განმავლობაშია ვალიდური — ვაკოპირებთ
                using var view = new Bitmap(d.Width, d.Height, d.Stride, PixelFormat.Format32bppRgb, d.Data);
                Frame?.Invoke(new Bitmap(view));
            }
            catch (Exception ex) { AppLog.Write("CameraFeed.Frame", ex); }
        };

        _recorder = Recorder.CreateRecorder(new RecorderOptions
        {
            SourceOptions = new SourceOptions { RecordingSources = new List<RecordingSourceBase> { source } },
            AudioOptions = new AudioOptions { IsAudioEnabled = false },
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Framerate = 30, Bitrate = 500_000, IsHardwareEncodingEnabled = false,
                IsFragmentedMp4Enabled = true, IsMp4FastStartEnabled = false
            }
        });
        _recorder.OnRecordingComplete += (_, _) => _finished.Set();
        _recorder.OnRecordingFailed += (_, e) =>
        {
            _finished.Set();
            if (!_stopping) Failed?.Invoke(e.Error ?? "Unknown camera error");
        };
        _recorder.Record(new DiscardStream());
    }

    public void Dispose()
    {
        if (_stopping) return;
        _stopping = true;
        var rec = _recorder; _recorder = null;
        if (rec == null) return;
        try { rec.Stop(); } catch { }
        // გაჩერებას ცოტა დრო სჭირდება — UI-ს არ ვაყოვნებთ
        System.Threading.Tasks.Task.Run(() =>
        {
            _finished.Wait(3000);
            try { rec.Dispose(); } catch { }
        });
    }
}

// ============================================================
// მცურავი კამერის ფანჯარა. ⚠ განზრახ არ არის გამორიცხული ჩაწერიდან —
// ეკრანის / არეს ჩაწერისას ვიდეოში ზუსტად ისე ჩანს, როგორც ეკრანზე.
// გადათრევა — გადაადგილება · კუთხე ან მაუსის რგოლი — ზომა · მარჯვენა კლიკი — მენიუ
// ============================================================
public class CameraWindow : Form
{
    private const int MinW = 160, MaxW = 960;
    private static readonly int Grip = Dpi.S(22), Corner = Dpi.S(18);

    private readonly AppSettings _cfg;
    private CameraFeed? _feed;
    private Bitmap? _frame;
    private int _pending;               // UI-ს რიგში უკვე დევს კადრი
    private float _aspect = 4f / 3f;    // კამერის კადრის სიგანე / სიმაღლე
    private bool _hover, _resizing;
    private Point _resizeFrom;
    private int _resizeWidth;
    private readonly ThemedMenu _menu = new();

    /// <summary>კამერა ვერ ჩაირთო (UI thread-ზე).</summary>
    public event Action<string>? CameraFailed;

    public CameraWindow(AppSettings cfg, Rectangle area)
    {
        _cfg = cfg;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ShowInTaskbar   = false;
        TopMost         = true;
        BackColor       = Color.FromArgb(22, 24, 30);
        Cursor          = Cursors.SizeAll;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer, true);
        ClientSize = SizeFor(_cfg.CameraWidth);
        MoveInto(area);
        BuildMenu();
        ContextMenuStrip = _menu;
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; }  // NOACTIVATE | TOOLWINDOW
    }

    public void BringToTop() => Native.KeepOnTop(Handle);

    /// <summary>ფანჯარას ჩასაწერი არის ქვედა-მარჯვენა კუთხეში სვამს.</summary>
    public void MoveInto(Rectangle area)
    {
        const int margin = 24;
        Location = new Point(Math.Max(area.Left, area.Right - Width - margin),
                             Math.Max(area.Top, area.Bottom - Height - margin));
    }

    private Size SizeFor(int width)
    {
        int w = Math.Clamp(width, MinW, MaxW);
        int h = _cfg.CameraCircle ? w : (int)Math.Round(w / _aspect);
        return new Size(w, h);
    }

    // ზომის შეცვლისას ცენტრი ადგილზე რჩება (fromCorner — ზედა-მარცხენა კუთხე)
    private void SetWidth(int width, bool fromCorner = false)
    {
        var size = SizeFor(width);
        var center = new Point(Left + Width / 2, Top + Height / 2);
        var location = fromCorner ? Location : new Point(center.X - size.Width / 2, center.Y - size.Height / 2);
        Bounds = new Rectangle(location, size);
        _cfg.CameraWidth = size.Width;
        ApplyShape();
        Invalidate();
    }

    private void ApplyShape()
    {
        using var path = new GraphicsPath();
        if (_cfg.CameraCircle) path.AddEllipse(0, 0, Width, Height);
        else
        {
            using var rounded = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), Corner);
            path.AddPath(rounded, false);
        }
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyShape(); }

    protected override void OnShown(EventArgs e) { base.OnShown(e); StartCamera(); }

    private void StartCamera()
    {
        _feed?.Dispose(); _feed = null;
        _frame?.Dispose(); _frame = null;
        Invalidate();

        var cams = CameraFeed.Devices();
        if (cams.Count == 0) { Fail("კამერა ვერ მოიძებნა."); return; }
        int i = cams.FindIndex(c => c.Id == _cfg.CameraDeviceId);
        var id = cams[i < 0 ? 0 : i].Id;

        var feed = new CameraFeed();
        feed.Frame += OnFrame;
        feed.Failed += error => Post(() => { if (ReferenceEquals(feed, _feed)) Fail(error); });
        _feed = feed;
        try { feed.Start(id); }
        catch (Exception ex) { Fail(ex.Message); }
    }

    private void Fail(string error)
    {
        AppLog.Write("CameraWindow", new InvalidOperationException(error));
        _feed?.Dispose(); _feed = null;
        CameraFailed?.Invoke(error);
    }

    private bool Post(Action action)
    {
        try
        {
            if (IsDisposed || !IsHandleCreated) return false;
            BeginInvoke(action);
            return true;
        }
        catch (InvalidOperationException) { return false; }   // ფანჯარა ამ დროს იხურება
    }

    private void OnFrame(Bitmap frame)
    {
        // UI ვერ ასწრებს — ზედმეტ კადრს ვაგდებთ, რიგი არ გროვდება
        if (Interlocked.Exchange(ref _pending, 1) == 1) { frame.Dispose(); return; }
        bool posted = Post(() =>
        {
            Interlocked.Exchange(ref _pending, 0);
            _frame?.Dispose(); _frame = frame;
            float aspect = frame.Width / (float)frame.Height;
            if (Math.Abs(aspect - _aspect) > 0.01f) { _aspect = aspect; SetWidth(Width, true); }
            Invalidate();
        });
        if (!posted) { frame.Dispose(); Interlocked.Exchange(ref _pending, 0); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_frame == null)
        {
            TextRenderer.DrawText(g, "კამერა ირთვება...", Fonts.Get(9f), ClientRectangle, Theme.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
        else
        {
            // კადრი ავსებს ფანჯარას (ზედმეტი კიდეები იჭრება)
            float scale = Math.Max(Width / (float)_frame.Width, Height / (float)_frame.Height);
            float w = _frame.Width * scale, h = _frame.Height * scale;
            g.InterpolationMode = InterpolationMode.Bilinear;
            if (_cfg.CameraMirror) { g.TranslateTransform(Width, 0); g.ScaleTransform(-1, 1); }
            g.DrawImage(_frame, (Width - w) / 2f, (Height - h) / 2f, w, h);
            g.ResetTransform();
        }

        // ზომის სახელური — მხოლოდ მაუსის მიტანისას (ჩანაწერს ზედმეტად არ ფარავს)
        if (_hover || _resizing)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var c = GripCenter();
            using var back = new SolidBrush(Color.FromArgb(170, 10, 11, 15));
            g.FillEllipse(back, c.X - Grip / 2, c.Y - Grip / 2, Grip, Grip);
            using var pen = new Pen(Color.White, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, c.X - 4, c.Y + 4, c.X + 4, c.Y - 4);
            g.DrawLine(pen, c.X + 1, c.Y + 5, c.X + 5, c.Y + 1);
        }
    }

    // მრგვალ ფანჯარაში კუთხე მოჭრილია — სახელური წრის შიგნით უნდა იყოს
    private Point GripCenter()
    {
        int inset = _cfg.CameraCircle ? (int)(Width * 0.17f) + 4 : Grip / 2 + 6;
        return new Point(Width - inset, Height - inset);
    }

    private bool OnGrip(Point p)
    {
        var c = GripCenter();
        return Math.Abs(p.X - c.X) <= Grip && Math.Abs(p.Y - c.Y) <= Grip;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (OnGrip(e.Location)) { _resizing = true; _resizeFrom = Cursor.Position; _resizeWidth = Width; }
        else Native.Drag(Handle);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_resizing)
        {
            int dx = Cursor.Position.X - _resizeFrom.X, dy = Cursor.Position.Y - _resizeFrom.Y;
            SetWidth(_resizeWidth + (Math.Abs(dx) > Math.Abs(dy) ? dx : dy), true);
        }
        else Cursor = OnGrip(e.Location) ? Cursors.SizeNWSE : Cursors.SizeAll;
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _resizing = false; }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        SetWidth(Width + Math.Sign(e.Delta) * 32);
    }

    private void BuildMenu()
    {
        var circle = ThemedMenu.Item("მრგვალი ფორმა");
        circle.Checked = _cfg.CameraCircle;
        circle.Click += (_, _) =>
        {
            _cfg.CameraCircle = circle.Checked = !_cfg.CameraCircle;
            SetWidth(Width);
        };
        var mirror = ThemedMenu.Item("სარკისებურად");
        mirror.Checked = _cfg.CameraMirror;
        mirror.Click += (_, _) => { _cfg.CameraMirror = mirror.Checked = !_cfg.CameraMirror; Invalidate(); };
        var devices = ThemedMenu.Item("კამერა", "video");
        devices.DropDownItems.Add("—");   // ქვემენიუს ისარი გაჩნდეს; სია გახსნისას ივსება
        devices.DropDownOpening += (_, _) =>
        {
            devices.DropDownItems.Clear();
            foreach (var (name, id) in CameraFeed.Devices())
            {
                var item = ThemedMenu.Item(name);
                item.Checked = id == _cfg.CameraDeviceId;
                item.Click += (_, _) => { _cfg.CameraDeviceId = id; StartCamera(); };
                devices.DropDownItems.Add(item);
            }
        };
        ThemedMenu.StyleSubmenu(devices);
        _menu.Items.AddRange(new ToolStripItem[] { circle, mirror, devices });
        _menu.AddSeparator();
        _menu.AddItem("კამერის გამორთვა", "videooff", (_, _) => BeginInvoke(new Action(Close)), danger: true);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _feed?.Dispose(); _feed = null;
        _cfg.Save();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _feed?.Dispose(); _frame?.Dispose(); _frame = null; _menu.Dispose(); }
        base.Dispose(disposing);
    }
}

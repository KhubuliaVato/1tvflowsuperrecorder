using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

// წითელი ჩარჩო — ჩაწერიდან დამალული (მომხმარებელი ხედავს, ვიდეოში არ ჩანს)
public class BorderOverlay : Form
{
    private double _alpha = 1.0;
    private bool _blinkDir = false;
    private readonly System.Windows.Forms.Timer _blinkTimer;

    // ⚠ CS_DROPSHADOW-ს ვერ ვიყენებთ: ჩრდილს DWM ხატავს ფანჯრის *გარეთ* და
    //   WDA_EXCLUDEFROMCAPTURE მას ვერ ფარავს — ჩანაწერში ჩრდილი დარჩებოდა.

    public BorderOverlay(Rectangle targetBounds)
    {
        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition   = FormStartPosition.Manual;
        this.Bounds          = targetBounds;
        this.TopMost         = true;
        this.ShowInTaskbar   = false;
        this.BackColor       = Color.Lime;
        this.TransparencyKey = Color.Lime;
        this.DoubleBuffered  = true;

        // ნელი ციმციმი — Form.Opacity-ით (და არა ფერის alpha-თი).
        // ფერის alpha-ს TransparencyKey-ის ფონთან შერევა იძლეოდა მომწვანო ჩარჩოს.
        _blinkTimer = new System.Windows.Forms.Timer { Interval = 35 };
        _blinkTimer.Tick += (s, e) =>
        {
            if (_blinkDir) { _alpha += 0.025; if (_alpha >= 1.0)  { _alpha = 1.0;  _blinkDir = false; } }
            else           { _alpha -= 0.025; if (_alpha <= 0.35) { _alpha = 0.35; _blinkDir = true;  } }
            this.Opacity = _alpha;
        };
        _blinkTimer.Start();
    }

    // ჩარჩო ფოკუსს არ იპარავს (ჩაწერილ აპს აქტიურობა არ უქრება) და alt-tab-ში არ ჩანს
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; } // NOACTIVATE | TOOLWINDOW
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.ExcludeFromCapture(Handle);   // ← ვიდეოში არ ჩანს
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;

        // AA გამორთულია: ანტი-ალიასინგი კიდეებს Lime ფონს ურევდა → მწვანე შარავანდი.
        // ფერი 100%-ით გაუმჭვირვალეა; ციმციმს Form.Opacity აკეთებს.
        g.SmoothingMode = SmoothingMode.None;

        const int bw = 4;
        using var pen = new Pen(Theme.RecordRed, bw) { Alignment = PenAlignment.Inset };
        g.DrawRectangle(pen, bw / 2, bw / 2, this.Width - bw, this.Height - bw);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _blinkTimer?.Dispose();
        base.Dispose(disposing);
    }
}

// მცურავი კონტროლერი — ჩაწერიდანაც დამალული
public class MiniController : Form
{
    private GlassButton btnPause;
    private GlassButton btnStop;
    private AudioMeterBar meterSpeaker;
    private AudioMeterBar meterMic;
    private System.Windows.Forms.Timer audioTimer;
    private System.Windows.Forms.Timer clockTimer;

    private RecorderService _service;
    private bool _stopRequested;

    private DateTime _startTime = DateTime.Now;
    private TimeSpan _accumulated = TimeSpan.Zero;
    private bool _blinkOn = true;
    private string _timeText = "00:00";
    private float _spkDisplay, _micDisplay;

    private const int MW = 352, MH = 66, MRadius = 20;

    // ⚠ CS_DROPSHADOW განზრახ არ გვაქვს: ჩრდილი DWM-ის მიერ ფანჯრის გარეთ იხატება
    //   და WDA_EXCLUDEFROMCAPTURE-ს არ ემორჩილება → ჩანაწერში ჩრდილი რჩებოდა.

    public MiniController(RecorderService service, Rectangle targetBounds, bool recordMic, bool recordSpeaker)
    {
        _service = service;

        this.FormBorderStyle = FormBorderStyle.None;
        this.ClientSize      = new Size(MW, MH);
        this.TopMost         = true;
        this.ShowInTaskbar   = false;
        this.BackColor       = Color.FromArgb(24, 26, 33);
        this.DoubleBuffered  = true;
        this.StartPosition   = FormStartPosition.Manual;

        int centerX = targetBounds.X + (targetBounds.Width  - MW) / 2;
        int centerY = targetBounds.Y + 15;
        this.Location = new Point(centerX, centerY);
        this.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Native.Drag(Handle); };

        meterSpeaker = new AudioMeterBar { Location = new Point(100, 22), Size = new Size(120, 6) };
        meterMic     = new AudioMeterBar { Location = new Point(100, 38), Size = new Size(120, 6) };

        btnPause = new GlassButton { Icon="pause", Caption="", CornerRadius=14, Location=new Point(240, 13), Size=new Size(44, 40) };
        btnPause.Click += (s, e) => TriggerPause();

        btnStop  = new GlassButton { Icon="stop", Caption="", CornerRadius=14, Accent=Theme.DangerRed, Location=new Point(290, 13), Size=new Size(44, 40) };
        btnStop.Click += (s, e) => TriggerStop();

        this.Controls.AddRange(new Control[] { meterSpeaker, meterMic, btnPause, btnStop });

        audioTimer = new System.Windows.Forms.Timer { Interval = 60 };
        audioTimer.Tick += (s, e) =>
        {
            // ზოლი მხოლოდ იმას აჩვენებს, რასაც რეალურად ვწერთ (გამორთული მიკი სხვა აპის ხმაზე აღარ რეაგირებს)
            float spk = recordSpeaker ? AudioMeter.GetSpeakerPeak() : 0f;
            float mic = recordMic     ? AudioMeter.GetMicPeak()     : 0f;
            _spkDisplay = spk > _spkDisplay ? spk : _spkDisplay * 0.78f + spk * 0.22f;
            _micDisplay = mic > _micDisplay ? mic : _micDisplay * 0.78f + mic * 0.22f;
            meterSpeaker.Level = _spkDisplay;
            meterMic.Level     = _micDisplay;
        };
        audioTimer.Start();

        clockTimer = new System.Windows.Forms.Timer { Interval = 500 };
        clockTimer.Tick += (s, e) =>
        {
            if (!_service.IsPaused)
            {
                var total = _accumulated + (DateTime.Now - _startTime);
                _timeText = $"{(int)total.TotalMinutes:00}:{total.Seconds:00}";
            }
            _blinkOn = _service.IsPaused ? true : !_blinkOn;
            Invalidate(new Rectangle(0, 0, 100, MH));
        };
        clockTimer.Start();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), MRadius);
        this.Region = new Region(p);
        Native.ExcludeFromCapture(Handle);   // ← ვიდეოში არ ჩანს
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width, Height);
        using (var bg = new SolidBrush(Color.FromArgb(24, 26, 33)))
            g.FillRectangle(bg, rect);
        using (var path = Draw.RoundedPath(new Rectangle(0,0,Width-1,Height-1), MRadius))
        using (var pen  = new Pen(Theme.Hairline, 1f))
            g.DrawPath(pen, path);

        if (_blinkOn)
        {
            using var dot = new SolidBrush(Theme.RecordRed);
            g.FillEllipse(dot, 18, MH/2-6, 12, 12);
        }

        TextRenderer.DrawText(g, _timeText, Fonts.Get(13f, FontStyle.Bold),
            new Rectangle(34, 0, 62, MH), Theme.TextPrimary, TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
    }

    // --- Public hotkey entry points ---
    public void TriggerPause()
    {
        if (!IsHandleCreated || IsDisposed || _stopRequested) return;
        if (InvokeRequired) { Invoke(TriggerPause); return; }
        if (_service.IsPaused)
        {
            _service.Resume(); _startTime = DateTime.Now;
            btnPause.Icon = "pause"; btnPause.Invalidate();
        }
        else
        {
            _service.Pause(); _accumulated += DateTime.Now - _startTime;
            btnPause.Icon = "start"; btnPause.Invalidate();
        }
    }

    /// <summary>ჩაწერას აჩერებს. ფანჯარას MainWindow დახურავს, როცა ფაილი სრულად დაიწერება.</summary>
    public void TriggerStop()
    {
        if (!IsHandleCreated || IsDisposed || _stopRequested) return;
        if (InvokeRequired) { Invoke(TriggerStop); return; }
        _stopRequested = true;
        audioTimer.Stop(); clockTimer.Stop();
        btnPause.Enabled = false; btnStop.Enabled = false;
        try { _service.Stop(); }
        catch { CloseSilently(); throw; }
    }

    /// <summary>დახურვა რეკორდერზე ზემოქმედების გარეშე.</summary>
    public void CloseSilently()
    {
        if (IsDisposed) return;
        if (IsHandleCreated && InvokeRequired) { Invoke(CloseSilently); return; }
        audioTimer.Stop(); clockTimer.Stop();
        Close();
    }
}

// სქრინშოტის ამოჭრა
public class SnippingForm : Form
{
    private Point _startPos;
    private Rectangle _currentRect, _oldRect;
    private bool _isDrawing = false;
    private Bitmap _screenShot;
    private string _savePath;

    /// <summary>შენახული ფაილის გზა, ან null თუ მომხმარებელმა გააუქმა.
    /// წაიკითხე FormClosed-ის შემდეგ.</summary>
    public string? SavedPath { get; private set; }

    public SnippingForm(Bitmap screenShot, string savePath)
    {
        _screenShot = screenShot; _savePath = savePath;
        this.FormBorderStyle    = FormBorderStyle.None;
        this.Bounds             = SystemInformation.VirtualScreen;
        this.StartPosition      = FormStartPosition.Manual;
        this.DoubleBuffered     = true;
        this.Cursor             = Cursors.Cross;
        this.TopMost            = true;
        this.BackgroundImage    = _screenShot;
        this.BackgroundImageLayout = ImageLayout.None;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var dim = new SolidBrush(Color.FromArgb(110, Color.Black));
        if (_isDrawing && _currentRect.Width > 0 && _currentRect.Height > 0)
        {
            e.Graphics.FillRectangle(dim, 0, 0, _currentRect.X, this.Height);
            e.Graphics.FillRectangle(dim, _currentRect.Right, 0, this.Width - _currentRect.Right, this.Height);
            e.Graphics.FillRectangle(dim, _currentRect.X, 0, _currentRect.Width, _currentRect.Y);
            e.Graphics.FillRectangle(dim, _currentRect.X, _currentRect.Bottom, _currentRect.Width, this.Height - _currentRect.Bottom);
            using var pen = new Pen(Theme.RecordRed, 2);
            e.Graphics.DrawRectangle(pen, _currentRect);
        }
        else if (!_isDrawing) e.Graphics.FillRectangle(dim, this.ClientRectangle);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _isDrawing = true; _startPos = e.Location;
        _currentRect = _oldRect = new Rectangle(_startPos, Size.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_isDrawing) return;
        _oldRect = _currentRect;
        int x = Math.Min(_startPos.X, e.X), y = Math.Min(_startPos.Y, e.Y);
        _currentRect = new Rectangle(x, y, Math.Abs(_startPos.X - e.X), Math.Abs(_startPos.Y - e.Y));
        Rectangle combined = Rectangle.Union(_oldRect, _currentRect); combined.Inflate(10, 10);
        this.Invalidate(combined); this.Update();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !_isDrawing) return;
        _isDrawing = false;
        if (_currentRect.Width > 5 && _currentRect.Height > 5) { this.Hide(); SaveCrop(); }

        // ⚠ აქ აღარაფერს ვაკეთებთ — გადარქმევა/Reveal MainWindow-ს გადაეცემა
        //   FormClosed-ის შემდეგ. ამ ფორმის შიგნით ShowDialog() არ იხსნება,
        //   რადგან ფორმა ამ მომენტში იშლება.
        this.Close();
    }

    private void SaveCrop()
    {
        try
        {
            using Bitmap cropped = new Bitmap(_currentRect.Width, _currentRect.Height);
            using (Graphics g = Graphics.FromImage(cropped))
                g.DrawImage(_screenShot, new Rectangle(0,0,cropped.Width,cropped.Height), _currentRect, GraphicsUnit.Pixel);

            Directory.CreateDirectory(_savePath);
            string fullPath = Path.Combine(_savePath, $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png");
            cropped.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
            SavedPath = fullPath;
        }
        catch (Exception ex) { MessageBox.Show($"შეცდომა: {ex.Message}"); }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { this.Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
// ============================================================
// ფაილის სახელის დიალოგი
// ============================================================
public class NamePromptDialog : Form
{
    private TextBox _box;
    public string EnteredName => _box.Text.Trim();

    private const int DW = 400, DH = 168, DR = 20;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; }
    }

    public NamePromptDialog(string title, string defaultName)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.CenterScreen;
        ClientSize      = new Size(DW, DH);
        BackColor       = Theme.Bg;
        TopMost         = true;
        ShowInTaskbar   = true;   // ← ჰოტკეიდან გამოძახებისას მისაწვდომი უნდა იყოს
        DoubleBuffered  = true;
        KeyPreview      = true;
        MouseDown      += (s, e) => { if (e.Button == MouseButtons.Left) Native.Drag(Handle); };

        var lbl = new Label
        {
            Text = title, Font = Fonts.Get(12f, FontStyle.Bold),
            ForeColor = Theme.TextPrimary, BackColor = Color.Transparent,
            Location = new Point(24, 22), Size = new Size(DW - 48, 26)
        };
        lbl.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Native.Drag(Handle); };

        // TextBox-ს ჩარჩო არ აქვს — ფონად ვსვამთ Panel-ს
        // ⚠ GlassBottom გამჭვირვალეა (alpha 14) — TextBox ამას არ იღებს → მყარი ფერი
        var solidDark = Color.FromArgb(30, 32, 39);
        var frame = new Panel
        {
            BackColor = solidDark,
            Location  = new Point(24, 60), Size = new Size(DW - 48, 36)
        };
        frame.Paint += (s2, e2) =>
        {
            using var p = Draw.RoundedPath(new Rectangle(0, 0, frame.Width - 1, frame.Height - 1), 10);
            using var pen = new Pen(Theme.Hairline, 1f);
            e2.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e2.Graphics.DrawPath(pen, p);
        };
        _box = new TextBox
        {
            Text        = defaultName,
            Font        = Fonts.Get(10.5f),
            BorderStyle = BorderStyle.None,
            BackColor   = solidDark,
            ForeColor   = Theme.TextPrimary,
            Location    = new Point(12, 10),
            Size        = new Size(frame.Width - 24, 22)
        };
        frame.Controls.Add(_box);

        var btnCancel = new GlassButton
        {
            Caption = "გაუქმება", Icon = "", CornerRadius = 14,
            Location = new Point(24, DH - 58), Size = new Size(120, 38)
        };
        btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

        var btnOk = new GlassButton
        {
            Caption = "შენახვა", Icon = "save", CornerRadius = 14, Accent = Theme.ActiveBlue,
            Location = new Point(DW - 24 - 120, DH - 58), Size = new Size(120, 38)
        };
        btnOk.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };

        Controls.AddRange(new Control[] { lbl, frame, btnCancel, btnOk });

        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)  { DialogResult = DialogResult.OK;     Close(); }
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        };

        // ⚠ ჰოტკეიდან (F9) გამოძახებისას ფოკუსი სხვა აპლიკაციაზეა — ფანჯარა
        //   ძალით უნდა გამოვიტანოთ წინ, თორემ იქმნება, მაგრამ არ ჩანს.
        Shown += (s, e) =>
        {
            BringToFront();
            Activate();
            Native.ForceForeground(Handle);
            _box.Focus();
            _box.SelectAll();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), DR);
        Region = new Region(p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Glass.Surface(e.Graphics, new Rectangle(0, 0, Width, Height), DR);
    }
}

// ============================================================
// ფაილის სახელის დარქმევა
// ============================================================
public static class FileNaming
{
    /// <summary>ელოდება, სანამ ფაილი დაიწერება და გათავისუფლდება (encoder-ს დრო სჭირდება).</summary>
    public static bool WaitReady(string path, int timeoutMs = 8000)
    {
        var until = DateTime.Now.AddMilliseconds(timeoutMs);
        while (DateTime.Now < until)
        {
            try
            {
                if (File.Exists(path))
                {
                    using var fs = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    return fs.Length > 0;
                }
            }
            catch { /* ჯერ დაბლოკილია */ }

            Application.DoEvents();
            System.Threading.Thread.Sleep(150);
        }
        return File.Exists(path);
    }

    /// <summary>კითხულობს სახელს და გადაარქმევს. აბრუნებს საბოლოო გზას.</summary>
    public static string PromptRename(IWin32Window? owner, string path, string title)
    {
        if (!File.Exists(path)) return path;

        string dir = Path.GetDirectoryName(path) ?? "";
        string ext = Path.GetExtension(path);

        // owner-ს განზრახ არ ვაძლევთ: თუ MainWindow ჩაკეცილია (ჰოტკეის სცენარი),
        // ჩაკეცილი owner-ის მოდალურ ფანჯარას Windows-იც მალავს.
        using var dlg = new NamePromptDialog(title, Path.GetFileNameWithoutExtension(path));
        if (dlg.ShowDialog() != DialogResult.OK) return path;

        string name = Sanitize(dlg.EnteredName);
        if (string.IsNullOrWhiteSpace(name)) return path;

        string target = Unique(Path.Combine(dir, name + ext));
        if (string.Equals(target, path, StringComparison.OrdinalIgnoreCase)) return path;

        try { File.Move(path, target); return target; }
        catch (Exception ex)
        {
            MessageBox.Show($"სახელის შეცვლა ვერ მოხერხდა:\n{ex.Message}", "შეცდომა",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return path;
        }
    }

    private static string Sanitize(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Trim().TrimEnd('.');
    }

    /// <summary>თუ ასეთი სახელი უკვე არსებობს — ამატებს (1), (2)...</summary>
    private static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        string dir  = Path.GetDirectoryName(path) ?? "";
        string name = Path.GetFileNameWithoutExtension(path);
        string ext  = Path.GetExtension(path);
        for (int i = 1; i < 1000; i++)
        {
            string p = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(p)) return p;
        }
        return path;
    }
}

// ============================================================
// Double-buffered canvas — Panel-ის ნაცვლად, ციმციმის გარეშე
// ============================================================
class SmoothCanvas : Panel
{
    public SmoothCanvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint            |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
    }
}

// ============================================================
// Screenshot Viewer — preview, pen annotation, copy
// ============================================================
public class ScreenshotViewer : Form
{
    private readonly string _filePath;
    private Bitmap _base, _ink;
    private bool _penMode, _drawing, _loadFailed;
    private Point _lastImg;
    private Color _penColor = Color.FromArgb(255, 70, 80);
    private int _displayPenW = 4;              // display-pixels; scaled to image on draw
    private SmoothCanvas _canvas;
    private GlassButton _btnCopy, _btnSave, _btnPen, _btnClear;
    private Panel _btnClose;
    private ToolTip _tips = new ToolTip { InitialDelay = 400 };

    private static readonly Color[] Palette =
    {
        Color.FromArgb(255, 75, 80),   // წითელი
        Color.FromArgb(74, 158, 255),  // ლურჯი
        Color.FromArgb(52, 210, 100),  // მწვანე
        Color.FromArgb(255, 210, 40),  // ყვითელი
    };
    private Panel[] _dots = Array.Empty<Panel>();
    private Rectangle _grpButtons, _grpDots;
    private int _sepX;

    // ---- ზუმი / პანორამა ----
    private float _zoom = 1f, _fitZoom = 1f, _zoomMin = 0.1f, _zoomMax = 8f;
    private float _panX, _panY, _panOriginX, _panOriginY;
    private bool _panning;
    private Point _panStart;

    private const int TB = 54, PAD = 12, CR = 20;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; }
    }

    public ScreenshotViewer(string filePath)
    {
        _filePath = filePath;
        try
        {
            // ⚠ new Bitmap(filePath) ფაილზე lock-ს ტოვებს → Save() ვერ ახვდება.
            // Image.FromFile + new Bitmap(tmp) copy-ს ქმნის და ფაილს ათავისუფლებს.
            using var tmp = Image.FromFile(filePath);
            _base = new Bitmap(tmp);
        }
        catch
        {
            // ფაილი ვერ ჩაიტვირთა — ცარიელ ფონს ვაჩვენებთ და შენახვას ვბლოკავთ,
            // რომ ორიგინალი ფაილი ცარიელი სურათით არ გადაიწეროს
            _loadFailed = true;
            _base = new Bitmap(400, 300);
            using var g = Graphics.FromImage(_base); g.Clear(Color.FromArgb(26,28,34));
        }
        _ink = new Bitmap(_base.Width, _base.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

        // --- ფიქსირებული ფანჯრის ზომა — აღარ იცვლება სქრინშოტის რეზოლუციის მიხედვით ---
        var wa = (Screen.FromPoint(Cursor.Position) ?? Screen.PrimaryScreen)?.WorkingArea
                 ?? new Rectangle(0, 0, 1920, 1080);
        const int TargetW = 960, TargetH = 640;   // ← ერთი, მუდმივი ზომა ყველა სქრინშოტისთვის
        int dw = Math.Min(TargetW, (int)(wa.Width  * 0.82));
        int dh = Math.Min(TargetH, (int)(wa.Height * 0.82) - TB - PAD);

        // საწყისი "fit" ზუმი — სურათი მთლიანად ეტევა კანვასში, პატარა სურათს არ ვზრდით 100%-ზე მეტად
        _fitZoom = Math.Min((float)dw / _base.Width, (float)dh / _base.Height);
        _fitZoom = Math.Min(_fitZoom, 1f);
        _zoom    = _fitZoom;
        _zoomMin = Math.Min(_fitZoom, 0.15f);
        _zoomMax = Math.Max(_fitZoom * 6f, 4f);
        _panX = (dw - _base.Width  * _zoom) / 2f;
        _panY = (dh - _base.Height * _zoom) / 2f;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.CenterScreen;
        ClientSize      = new Size(dw + PAD * 2, dh + PAD + TB);
        BackColor       = Theme.LightBgBottom;
        DoubleBuffered  = true;
        ShowInTaskbar   = true;
        KeyPreview      = true;

        // drag only from toolbar strip
        MouseDown += (s, e) => { if (e.Button == MouseButtons.Left && e.Y < TB) Native.Drag(Handle); };

        // --- canvas ---
        _canvas = new SmoothCanvas
        {
            Location = new Point(PAD, TB),
            Size = new Size(dw, dh),
            BackColor = Color.Black,
            Cursor = Cursors.Hand
        };
        _canvas.BackColor = Color.FromArgb(12, 13, 17);
        _canvas.Resize += (s2, e2) =>
        {
            using var cp = Draw.RoundedPath(new Rectangle(0, 0, _canvas.Width, _canvas.Height), 12);
            _canvas.Region = new Region(cp);
        };
        _canvas.Paint      += CanvasPaint;
        _canvas.MouseDown  += CanvasMouseDown;
        _canvas.MouseMove  += CanvasMouseMove;
        _canvas.MouseUp    += CanvasMouseUp;
        _canvas.MouseDoubleClick += (s, e) => ZoomAt(new Point(_canvas.Width/2, _canvas.Height/2), _fitZoom / Math.Max(_zoom, 0.0001f));

        // --- toolbar left: Copy · Save · Pen · Clear (მხოლოდ იკონკა, კომპაქტური) ---
        int bh = 36, by = (TB - bh) / 2, bx = PAD;
        int bs = 34;                              // კვადრატული ღილაკის გვერდი
        int bsY = by + (bh - bs) / 2;
        const int BtnR = 12;
        const int Gap  = 8;

        _btnCopy = new GlassButton { Icon = "copy", Caption = "", CornerRadius = BtnR, Flat = true,
            Location = new Point(bx, bsY), Size = new Size(bs, bs) };
        _btnCopy.Click += (s, e) => CopyToClipboard();
        _tips.SetToolTip(_btnCopy, "კოპირება  ·  Ctrl+C");
        bx += bs + Gap;

        _btnSave = new GlassButton { Icon = "save", Caption = "", CornerRadius = BtnR, Flat = true,
            Location = new Point(bx, bsY), Size = new Size(bs, bs) };
        _btnSave.Click += (s, e) => SaveToFile();
        _tips.SetToolTip(_btnSave, "ფაილში შენახვა (ანოტაციებით)");
        bx += bs + Gap;

        _btnPen = new GlassButton { Icon = "pen", Caption = "", CornerRadius = BtnR, Flat = true,
            Location = new Point(bx, bsY), Size = new Size(bs, bs) };
        _btnPen.Click += TogglePen;
        _tips.SetToolTip(_btnPen, "ფანქარი — ხაზის გასავლებად");
        bx += bs + Gap;

        _btnClear = new GlassButton { Icon = "trash", Caption = "", CornerRadius = BtnR, Flat = true,
            Location = new Point(bx, bsY), Size = new Size(bs, bs) };
        _btnClear.Click += (s, e) =>
        {
            _ink?.Dispose();
            _ink = new Bitmap(_base.Width, _base.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            _canvas.Invalidate();
        };
        _tips.SetToolTip(_btnClear, "ანოტაციების გასუფთავება");
        bx += bs;

        // ღილაკების ჯგუფის ერთიანი "ჩიფსი" — ვხატავთ OnPaint-ში, ბუტონების უკან
        _grpButtons = new Rectangle(PAD - 7, bsY - 5, bx - PAD + 14, bs + 10);
        bx += 18;
        _sepX = bx - 9;

        // --- color palette ---
        _dots = new Panel[Palette.Length];
        int dot = 22, dotY = (TB - dot) / 2;
        int dotsStartX = bx;
        for (int i = 0; i < Palette.Length; i++)
        {
            int idx = i;
            bool hover = false;
            var dp = new Panel { Size = new Size(dot, dot), Location = new Point(bx, dotY), Cursor = Cursors.Hand,
                BackColor = Color.Transparent };
            dp.Paint += (s, e) =>
            {
                bool sel = Palette[idx] == _penColor && _penMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int grow = (hover && !sel) ? 1 : 0;
                using (var fill = new SolidBrush(Palette[idx]))
                    e.Graphics.FillEllipse(fill, 2 - grow, 2 - grow, dot - 4 + grow * 2, dot - 4 + grow * 2);
                using var ring = new Pen(Color.FromArgb(sel ? 235 : hover ? 130 : 55, 255, 255, 255), sel ? 2.2f : hover ? 1.4f : 1f);
                e.Graphics.DrawEllipse(ring, sel ? 1 : 0.5f, sel ? 1 : 0.5f, dot - (sel ? 3 : 1), dot - (sel ? 3 : 1));
            };
            dp.MouseEnter += (s, e) => { hover = true;  dp.Invalidate(); };
            dp.MouseLeave += (s, e) => { hover = false; dp.Invalidate(); };
            dp.Click += (s, e) =>
            {
                _penColor = Palette[idx];
                _penMode  = true;
                UpdatePenUI();
                foreach (var d2 in _dots) d2.Invalidate();
            };
            _dots[i] = dp;
            bx += dot + 6;
        }
        _grpDots = new Rectangle(dotsStartX - 8, (TB - 38) / 2, bx - 6 - dotsStartX + 16, 38);

        // --- toolbar right: Explorer + Close — გადიდებული, ცენტრირებული, ვექტორული ---
        bool revealHover = false;
        var btnReveal = new Panel
        {
            Size = new Size(36, 36), Cursor = Cursors.Hand, BackColor = Color.Transparent,
            Location = new Point(ClientSize.Width - 12 - 36 - 40, (TB - 36) / 2)
        };
        btnReveal.Paint += (s, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (revealHover)
                using (var hb = new SolidBrush(Color.FromArgb(20, 255, 255, 255)))
                    e.Graphics.FillEllipse(hb, 0, 0, btnReveal.Width, btnReveal.Height);
            Icons.DrawOrGlyph(e.Graphics, "folder",
                new Rectangle(7, 7, btnReveal.Width - 14, btnReveal.Height - 14),
                revealHover ? Theme.TextPrimary : Color.FromArgb(190, 196, 209));
        };
        btnReveal.MouseEnter += (s, e) => { revealHover = true;  btnReveal.Invalidate(); };
        btnReveal.MouseLeave += (s, e) => { revealHover = false; btnReveal.Invalidate(); };
        btnReveal.Click      += (s, e) => Shell.Reveal(_filePath);
        _tips.SetToolTip(btnReveal, "Explorer-ში გახსნა");

        bool closeHover = false;
        _btnClose = new Panel
        {
            Size = new Size(32, 32), Cursor = Cursors.Hand, BackColor = Color.Transparent,
            Location = new Point(ClientSize.Width - 12 - 32, (TB - 32) / 2)
        };
        _btnClose.Paint += (s, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (closeHover)
                using (var hb = new SolidBrush(Color.FromArgb(26, 255, 70, 80)))
                    e.Graphics.FillEllipse(hb, 0, 0, _btnClose.Width, _btnClose.Height);
            Icons.DrawOrGlyph(e.Graphics, "closex",
                new Rectangle(8, 8, _btnClose.Width - 16, _btnClose.Height - 16),
                closeHover ? Theme.RecordRed : Color.FromArgb(190, 196, 209));
        };
        _btnClose.MouseEnter += (s, e) => { closeHover = true;  _btnClose.Invalidate(); };
        _btnClose.MouseLeave += (s, e) => { closeHover = false; _btnClose.Invalidate(); };
        _btnClose.Click      += (s, e) => Close();

        var ctrls = new List<Control> { _canvas, _btnCopy, _btnSave, _btnPen, _btnClear, btnReveal, _btnClose };
        ctrls.AddRange(_dots);
        Controls.AddRange(ctrls.ToArray());

        KeyDown += (s, e) =>
        {
            if (e.Control && e.KeyCode == Keys.C) CopyToClipboard();
            if (e.KeyCode == Keys.Escape) Close();
            if (e.KeyCode == Keys.P) TogglePen(null, EventArgs.Empty);
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), CR);
        Region = new Region(p);
        Native.ForceForeground(Handle);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var formPt   = PointToClient(Cursor.Position);
        var canvasPt = new Point(formPt.X - _canvas.Left, formPt.Y - _canvas.Top);
        if (_canvas.ClientRectangle.Contains(canvasPt))
            ZoomAt(canvasPt, e.Delta > 0 ? 1.15f : 1f / 1.15f);
        base.OnMouseWheel(e);
    }

    // ← კურსორზე ორიენტირებული ზუმი: image-ის ის წერტილი, სადაც კურსორია, ადგილზე რჩება
    private void ZoomAt(Point canvasPt, float factor)
    {
        float newZoom = Math.Clamp(_zoom * factor, _zoomMin, _zoomMax);
        if (Math.Abs(newZoom - _zoom) < 0.0001f) return;
        float ix = (canvasPt.X - _panX) / _zoom;
        float iy = (canvasPt.Y - _panY) / _zoom;
        _zoom = newZoom;
        _panX = canvasPt.X - ix * _zoom;
        _panY = canvasPt.Y - iy * _zoom;
        ClampPan();
        _canvas.Invalidate();
        Invalidate(new Rectangle(0, 0, Width, TB));
    }

    private void ClampPan()
    {
        float dispW = _base.Width  * _zoom;
        float dispH = _base.Height * _zoom;
        _panX = dispW <= _canvas.Width  ? (_canvas.Width  - dispW) / 2f : Math.Clamp(_panX, _canvas.Width  - dispW, 0);
        _panY = dispH <= _canvas.Height ? (_canvas.Height - dispH) / 2f : Math.Clamp(_panY, _canvas.Height - dispH, 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // ← ღია ვარიანტი: ბნელ სქრინშოტზეც მკვეთრად უნდა ჩანდეს ინსტრუმენტების ზოლი
        Glass.Surface(e.Graphics, new Rectangle(0, 0, Width, Height), CR, Theme.LightBgTop, Theme.LightBgBottom);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // ჯგუფებს შორის გამყოფი
        using (var sep = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
            g.DrawLine(sep, _sepX, (TB - 22) / 2, _sepX, (TB + 22) / 2);

        // ზომა და ზუმი — ინსტრუმენტების ზოლის მარჯვენა მხარეს
        string info = $"{_base.Width} × {_base.Height}  ·  {Math.Round(_zoom * 100)}%";
        var infoRect = new Rectangle(_sepX + 60, 0, ClientSize.Width - (_sepX + 60) - 12 - 36 - 40 - 12, TB);
        TextRenderer.DrawText(g, info, Fonts.Get(9f), infoRect, Theme.TextSecondary,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // ინსტრუმენტების ზოლისა და ტილოს გამყოფი ხაზი
        using var pen = new Pen(Color.FromArgb(26, 255, 255, 255), 1f);
        g.DrawLine(pen, PAD, TB - 1, Width - PAD, TB - 1);
    }

    private static void DrawGroupChip(Graphics g, Rectangle r)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Draw.RoundedPath(r, r.Height / 2);
        using (var fill = new SolidBrush(Color.FromArgb(16, 0, 0, 0)))
            g.FillPath(fill, path);
        using var edge = new Pen(Color.FromArgb(20, 255, 255, 255), 1f);
        g.DrawPath(edge, path);
    }

    // ---- canvas ----
    private void CanvasPaint(object? s, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        float dw = _base.Width * _zoom, dh = _base.Height * _zoom;
        g.DrawImage(_base, _panX, _panY, dw, dh);
        g.DrawImage(_ink,  _panX, _panY, dw, dh);
    }

    private void CanvasMouseDown(object? s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (_penMode)
        {
            _drawing  = true;
            _lastImg  = ToImg(e.Location);
            // dot on click (single click)
            DrawSegment(_lastImg, _lastImg);
        }
        else
        {
            _panning     = true;
            _panStart    = e.Location;
            _panOriginX  = _panX;
            _panOriginY  = _panY;
            _canvas.Cursor = Cursors.SizeAll;
        }
    }

    private void CanvasMouseMove(object? s, MouseEventArgs e)
    {
        if (_penMode && _drawing)
        {
            var cur = ToImg(e.Location);
            DrawSegment(_lastImg, cur);
            _lastImg = cur;
        }
        else if (_panning)
        {
            _panX = _panOriginX + (e.X - _panStart.X);
            _panY = _panOriginY + (e.Y - _panStart.Y);
            ClampPan();
            _canvas.Invalidate();
        }
    }

    private void CanvasMouseUp(object? s, MouseEventArgs e)
    {
        _drawing = false;
        _panning = false;
        _canvas.Cursor = _penMode ? Cursors.Cross : Cursors.Hand;
    }

    private void DrawSegment(Point a, Point b)
    {
        float imgW = Math.Max(2f, _displayPenW / Math.Max(_zoom, 0.0001f));

        using var g   = Graphics.FromImage(_ink);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(_penColor, imgW) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, a, b);
        _canvas.Invalidate();
    }

    private Point ToImg(Point p) => new Point(
        Math.Clamp((int)((p.X - _panX) / _zoom), 0, _base.Width  - 1),
        Math.Clamp((int)((p.Y - _panY) / _zoom), 0, _base.Height - 1));

    // ---- save to file ----
    private void SaveToFile()
    {
        if (_loadFailed) return;
        try
        {
            using (var merged = new Bitmap(_base.Width, _base.Height))
            {
                using (var g = Graphics.FromImage(merged))
                { g.DrawImage(_base, 0, 0); g.DrawImage(_ink, 0, 0); }
                merged.Save(_filePath, System.Drawing.Imaging.ImageFormat.Png);
            }

            // reload — lock-ის გარეშე; ახალი bitmap ჯერ იქმნება და მერე ცვლის ძველს
            Bitmap reloaded;
            using (var tmp = Image.FromFile(_filePath)) reloaded = new Bitmap(tmp);
            var oldBase = _base; _base = reloaded; oldBase.Dispose();
            _ink.Dispose();
            _ink = new Bitmap(_base.Width, _base.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            _canvas.Invalidate();

            FlashButton(_btnSave, Color.FromArgb(52, 210, 100));
            Shell.Reveal(_filePath);   // ფოლდერი ამოდის წინ (ან იხსნება თუ დახურულია)
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    private void FlashButton(GlassButton btn, Color color)
    {
        btn.Accent = color; btn.Invalidate();
        var t = new System.Windows.Forms.Timer { Interval = 750 };
        t.Tick += (s2, e2) => { btn.Accent = null; btn.Invalidate(); t.Stop(); t.Dispose(); };
        t.Start();
    }

    // ---- pen toggle ----
    private void TogglePen(object? s, EventArgs e)
    {
        _penMode = !_penMode;
        UpdatePenUI();
    }

    private void UpdatePenUI()
    {
        _btnPen.Accent = _penMode ? (Color?)Theme.ActiveBlue : null;
        _canvas.Cursor = _penMode ? Cursors.Cross : Cursors.Hand;
        _btnPen.Invalidate();
        foreach (var d in _dots) d.Invalidate();
    }

    // ---- copy ----
    private void CopyToClipboard()
    {
        try
        {
            using var merged = new Bitmap(_base.Width, _base.Height);
            using (var g = Graphics.FromImage(merged))
            { g.DrawImage(_base, 0, 0); g.DrawImage(_ink, 0, 0); }
            Clipboard.SetImage(merged);
            FlashButton(_btnCopy, Color.FromArgb(52, 210, 100));
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _base?.Dispose(); _ink?.Dispose(); _tips?.Dispose(); }
        base.Dispose(disposing);
    }
}
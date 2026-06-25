using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

public class MainWindow : Form
{
    private RecorderService _recorderService = new RecorderService();
    private BorderOverlay? _overlay;
    private MiniController? _miniController;

    private ComboBox cmbSources;
    private MonitorPreview preview;
    private CircleActionButton recordBtn;
    private CircleActionButton screenshotBtn;
    private ToggleChip chipSpeaker;
    private ToggleChip chipMic;
    private AudioMeterBar meterSpeaker;
    private AudioMeterBar meterMic;
    private GlassButton btnSettings;
    private Label lblTitle, lblInfo, btnClose, lblRecord, lblShot;

    private System.Windows.Forms.Timer mainAudioTimer;
    private float _spkDisplay, _micDisplay;
    private string _savePath;

    private const int W = 620;
    private const int H = 372;
    private const int Radius = 26;
    private const int RX = 384; // მარჯვენა სვეტი

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; }
    }

    public MainWindow()
    {
        _savePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        this.Text = "Super Recorder Pro";
        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition = FormStartPosition.CenterScreen;
        this.ClientSize = new Size(W, H);
        this.BackColor = Theme.Bg;
        this.ForeColor = Theme.TextPrimary;
        this.DoubleBuffered = true;
        this.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Native.Drag(Handle); };

        lblTitle = new Label
        {
            Text = "ეკრანის ჩაწერა",
            Font = Fonts.Get(16f, FontStyle.Bold),
            ForeColor = Theme.TextPrimary, BackColor = Color.Transparent,
            Location = new Point(24, 20), Size = new Size(330, 30)
        };
        lblTitle.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Native.Drag(Handle); };

        btnClose = new Label
        {
            Text = "✕", Font = new Font("Segoe UI", 11f), ForeColor = Theme.TextSecondary,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(W - 42, 16), Size = new Size(26, 26), Cursor = Cursors.Hand
        };
        btnClose.Click += (s, e) => this.Close();
        btnClose.MouseEnter += (s, e) => btnClose.ForeColor = Theme.RecordRed;
        btnClose.MouseLeave += (s, e) => btnClose.ForeColor = Theme.TextSecondary;

        // --- მარცხენა სვეტი: წყარო + ცოცხალი გადახედვა ---
        cmbSources = new ComboBox
        {
            Location = new Point(24, 62), Size = new Size(336, 28),
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            DrawMode = DrawMode.OwnerDrawFixed, BackColor = Theme.GlassBottom,
            ForeColor = Theme.TextPrimary, Font = Fonts.Get(9.5f), ItemHeight = 22
        };
        cmbSources.DrawItem += CmbSources_DrawItem;
        cmbSources.SelectedIndexChanged += (s, e) => UpdateSelection();

        preview = new MonitorPreview { Location = new Point(24, 100), Size = new Size(336, 189) };

        lblInfo = new Label
        {
            Text = "—", Font = Fonts.Get(9.5f), ForeColor = Theme.TextSecondary,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(24, 296), Size = new Size(336, 22)
        };

        // --- მარჯვენა სვეტი: ჩაწერა / სქრინშოტი ---
        int d = 92;
        recordBtn = new CircleActionButton
        {
            Size = new Size(d, d), Location = new Point(RX, 34),
            CoreLight = Theme.RecordRedLight, CoreDark = Theme.RecordRedDark, GlowColor = Theme.RecordRed
        };
        recordBtn.Click += BtnStart_Click;

        screenshotBtn = new CircleActionButton
        {
            Size = new Size(d, d), Location = new Point(RX + d + 28, 34),
            CoreLight = Theme.ShotBlueLight, CoreDark = Theme.ShotBlueDark, GlowColor = Theme.ActiveBlue,
            DrawCamera = true
        };
        screenshotBtn.Click += BtnScreenshot_Click;

        lblRecord = new Label { Text = "ჩაწერა", Font = Fonts.Get(9.5f), ForeColor = Theme.TextSecondary, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter, Location = new Point(RX, 130), Size = new Size(d, 18) };
        lblShot = new Label { Text = "სქრინშოტი", Font = Fonts.Get(9.5f), ForeColor = Theme.TextSecondary, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter, Location = new Point(RX + d + 28, 130), Size = new Size(d, 18) };

        int rcw = W - 24 - RX; // მარჯვენა სვეტის სიგანე
        chipSpeaker = new ToggleChip { Caption = "სისტემის ხმა", IconOn = "csound", IconOff = "cmutesound", Active = true, Location = new Point(RX, 168), Size = new Size(rcw, 42) };
        meterSpeaker = new AudioMeterBar { Location = new Point(RX + 6, 214), Size = new Size(rcw - 12, 6) };

        chipMic = new ToggleChip { Caption = "მიკროფონი", IconOn = "mic", IconOff = "mic", Active = false, Location = new Point(RX, 230), Size = new Size(rcw, 42) };
        meterMic = new AudioMeterBar { Location = new Point(RX + 6, 276), Size = new Size(rcw - 12, 6) };

        btnSettings = new GlassButton { Caption = "სეთინგები", Icon = "settings", Location = new Point(RX, 292), Size = new Size(rcw, 46) };
        btnSettings.Click += BtnSettings_Click;

        this.Controls.AddRange(new Control[]
        {
            lblTitle, btnClose, cmbSources, preview, lblInfo,
            recordBtn, screenshotBtn, lblRecord, lblShot,
            chipSpeaker, meterSpeaker, chipMic, meterMic, btnSettings
        });

        LoadSources();
        UpdateSelection();

        this.VisibleChanged += (s, e) => { if (Visible) preview.Start(); else preview.Stop(); };

        mainAudioTimer = new System.Windows.Forms.Timer { Interval = 60 };
        mainAudioTimer.Tick += (s, e) =>
        {
            float spk = chipSpeaker.Active ? AudioMeter.GetSpeakerPeak() : 0f;
            float mic = chipMic.Active ? AudioMeter.GetMicPeak() : 0f;
            _spkDisplay = spk > _spkDisplay ? spk : _spkDisplay * 0.78f + spk * 0.22f;
            _micDisplay = mic > _micDisplay ? mic : _micDisplay * 0.78f + mic * 0.22f;
            meterSpeaker.Level = _spkDisplay;
            meterMic.Level = _micDisplay;
        };
        mainAudioTimer.Start();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), Radius);
        this.Region = new Region(p);
        preview.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width, Height);
        using (var bg = new LinearGradientBrush(rect, Theme.BgTop, Theme.BgBottom, LinearGradientMode.Vertical))
            g.FillRectangle(bg, rect);
        using var path = Draw.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Radius);
        using var pen = new Pen(Color.FromArgb(28, 255, 255, 255), 1f);
        g.DrawPath(pen, path);
    }

    private Rectangle SelectedBounds()
    {
        if (cmbSources.SelectedItem is CaptureSourceItem item)
        {
            if (item.IsWindow)
            {
                var rc = WindowHelper.GetWindowRectangle(item.Handle);
                if (rc.Width > 0 && rc.Height > 0) return rc;
            }
            else
            {
                var screen = System.Linq.Enumerable.FirstOrDefault(Screen.AllScreens, s => s.DeviceName == item.DeviceName);
                if (screen != null) return screen.Bounds;
            }
        }
        return Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
    }

    private void UpdateSelection()
    {
        var b = SelectedBounds();
        preview.SourceBounds = b;
        string quality = b.Height >= 2160 ? "4K" : b.Height >= 1440 ? "2K" : b.Height >= 1080 ? "1080p" : b.Height >= 720 ? "720p" : "";
        string q = string.IsNullOrEmpty(quality) ? "" : quality + "  ·  ";
        lblInfo.Text = $"{q}{b.Width} × {b.Height}  ·  30 FPS";
    }

    private void CmbSources_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        using var bg = new SolidBrush(selected ? Theme.ActiveBlue : Theme.GlassBottom);
        e.Graphics.FillRectangle(bg, e.Bounds);
        string text = cmbSources.Items[e.Index]?.ToString() ?? "";
        TextRenderer.DrawText(e.Graphics, text, e.Font ?? cmbSources.Font, e.Bounds,
            Theme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void LoadSources()
    {
        cmbSources.Items.Clear();
        foreach (var source in WindowHelper.GetSources())
            cmbSources.Items.Add(source);
        if (cmbSources.Items.Count > 0) cmbSources.SelectedIndex = 0;
    }

    private void BtnStart_Click(object? sender, EventArgs e)
    {
        if (cmbSources.SelectedItem == null) return;
        var selectedSource = (CaptureSourceItem)cmbSources.SelectedItem;
        Rectangle targetBounds = SelectedBounds();

        this.Hide();

        _overlay = new BorderOverlay(targetBounds);
        _overlay.Show();

        string fileName = $"Record_{DateTime.Now:yyyyMMdd_HHmmss}.mp4";
        string fullPath = Path.Combine(_savePath, fileName);
        _recorderService.Start(fullPath, chipMic.Active, chipSpeaker.Active, selectedSource);

        _miniController = new MiniController(_recorderService, targetBounds, () =>
        {
            _overlay?.Close();
            this.Show();
            MessageBox.Show($"ვიდეო შეინახა ფოლდერში:\n{fullPath}", "ჩაწერა დასრულდა", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
        _miniController.Show();
    }

    private void BtnScreenshot_Click(object? sender, EventArgs e)
    {
        this.Hide();
        System.Threading.Thread.Sleep(250);

        Rectangle bounds = SystemInformation.VirtualScreen;
        Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
            g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size);

        var snipForm = new SnippingForm(bitmap, _savePath, () => this.Show());
        snipForm.Show();
    }

    private void BtnSettings_Click(object? sender, EventArgs e)
    {
        using var fbd = new FolderBrowserDialog();
        fbd.Description = "აირჩიე სად გინდა ფაილების შეინახვა:";
        if (fbd.ShowDialog() == DialogResult.OK)
        {
            _savePath = fbd.SelectedPath;
            MessageBox.Show($"მასალები ჩავარდება აქ:\n{_savePath}", "სეთინგები შეიცვალა", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
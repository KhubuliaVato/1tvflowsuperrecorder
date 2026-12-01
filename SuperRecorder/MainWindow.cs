using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

public class MainWindow : Form
{
    // ── services ─────────────────────────────────────────────
    private RecorderService _rs  = new();
    private BorderOverlay?  _ov;
    private MiniController? _mc;
    private HotkeyManager   _hk  = new();
    private AppSettings     _cfg = AppSettings.Load();

    // ── controls ─────────────────────────────────────────────
    private MonitorPreview _preview;
    private SourceSelector _srcSel;
    private Label          _lblCur, _lblRes;

    // section 2
    private ProButton _btnMic, _btnRec, _btnShot;

    // section 3
    private ProButton _btnSpk, _btnFolder, _btnSettings;
    private ProButton _btnMin, _btnClose, _btnSize;
    private ProButton _btnCam;
    private CameraWindow? _camera;      // მცურავი კამერის ფანჯარა (null = გამორთული)
    private AnnotationOverlay? _draw;   // ნახატები ჩასაწერ არეზე
    private AnnotationToolbar? _drawBar;
    private ZoomController? _zoom;      // გადიდება ჩაწერისას (მონიტორი / არე)

    // ბოლო ჩანაწერები (მხოლოდ დიდ ფანჯარაში)
    private readonly RecentList _recent = new();
    private RecordingHistory _history = null!;
    private string? _recordingPath;     // მიმდინარე ჩანაწერი — სიაში ჯერ არ ჩანს

    private ToolTip   _tips = new() { InitialDelay = 500 };
    private NotifyIcon? _tray;
    private ToolStripMenuItem? _trayRecItem;

    // ── audio ─────────────────────────────────────────────────
    private float  _spkD, _micD;
    private bool   _resumeMin;      // ჩაწერამდე ფანჯარა ჩაკეცილი / tray-ში ჩამალული იყო
    private bool   _shotBusy;       // სქრინშოტის / არეს არჩევის რეჟიმი უკვე გახსნილია
    private bool   _recBusy;        // ჩაწერის დაწყების პროცესი (უკუთვლა და ა.შ.)
    private bool   _finishBusy;     // ფაილის დასრულება / სახელის დიალოგი
    private bool   _settingsOpen;
    private string _hotkeyWarning = "";
    private Rectangle _region;      // ხელით არჩეული ჩასაწერი არე (ვირტუალური ეკრანის კოორდინატებით)
    private CountdownOverlay? _countdown;
    private RegionAdjustOverlay? _adj;   // არჩეული არის წითელი ჩარჩო (ჩაწერამდე)
    private System.Windows.Forms.Timer _audioTmr;

    // ── layout constants ─────────────────────────────────────
    // კომპაქტური: [S1: info 0-318] | [S2: controls 330-642] | [S3: utils 654-870] [min/close 880-940]
    private const int BarW = 980, BarH = 104, R = 18;
    private static readonly int[] Divs = { 320, 644 };
    // დიდი: სათაური 0-52 | პრევიუ 56-456 | წყარო 468-522 | ღილაკები 546-648 || მარჯვნივ ბოლო ჩანაწერები
    private const int BigMainW = 760, BigW = 1044, BigH = 664, BigHeaderH = 52, BigCtrlY = 584, BigCtrlLineY = 536;
    private bool _large;
    private Size LayoutSize => _large ? new Size(BigW, BigH) : new Size(BarW, BarH);

    protected override CreateParams CreateParams
    { get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; } }

    // ══════════════════════════════════════════════════════════
    public MainWindow()
    {
        _hk.Load();
        Theme.Light = _cfg.LightTheme;
        AudioMeter.PreferredMicId     = _cfg.MicDeviceId;
        AudioMeter.PreferredSpeakerId = _cfg.SpeakerDeviceId;
        AudioMeter.RefreshDevices();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        BackColor       = Theme.ChromeBottom;
        DoubleBuffered  = true;
        ShowInTaskbar   = true;
        Text            = "Super Recorder";   // taskbar-ის წარწერა
        MouseDown += Drag;
        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch {}

        // ── სექცია 1: thumbnail + info ───────────────────────
        // rectangular preview (16:9 ratio)
        _preview = new MonitorPreview
        {
            Circular = false
        };
        _preview.MouseDown += Drag;

        // "Current source" small label
        _lblCur = new Label
        {
            Text = "ჩასაწერი წყარო",
            Font = Fonts.Get(8f), ForeColor = Theme.TextSecondary,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft,
        };
        _lblCur.MouseDown += Drag;

        // source name + dropdown
        _srcSel = new SourceSelector
        {
        };
        _srcSel.SelectedChanged += async (_,_) =>
        {
            if (_srcSel.Selected?.IsRegion == true)
            {
                // არჩევისთანავე ვთხოვთ არეს; გაუქმებისას რჩება ძველი არე, თუ არა — პირველი მონიტორი
                if (!await PickRegionAsync() && _region.IsEmpty) _srcSel.SelectIndex(0);
            }
            UpdateSel();
            UpdateRegionOverlay();
            if (_srcSel.Selected != null)
            { _cfg.LastSourceName = _srcSel.Selected.Name; _cfg.Save(); }
        };
        // ფანჯრების სია ყოველ გახსნაზე ახლდება (ადრე მხოლოდ გაშვებისას იტვირთებოდა)
        _srcSel.DropDownOpening += (_,_) => _srcSel.ReplaceItems(WindowHelper.GetSources());

        // resolution info
        _lblRes = new Label
        {
            Text = "—",
            Font = Fonts.Get(8.5f), ForeColor = Theme.TextFaint,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft,
        };
        _lblRes.MouseDown += Drag;

        // ── სექცია 2: mic | record | speaker ─────────────────
        _btnMic = new ProButton
        {
            Style  = ProButtonStyle.Circle,
            Glyph  = "mic",
            Active = _cfg.MicEnabled,
            Size   = Dpi.Sz(52, 52)
        };
        _btnMic.ActiveChanged += (_,_) =>
        {
            _cfg.MicEnabled = _btnMic.Active; _cfg.Save();
            if (_btnMic.Active) AudioMeter.StartMicMonitoring();
            else                AudioMeter.StopMicMonitoring();
        };
        _tips.SetToolTip(_btnMic, "მიკროფონი  (toggle)");

        _btnRec = new ProButton
        {
            Style  = ProButtonStyle.Record,
            Glyph  = "",
            Active = true,
            Size   = Dpi.Sz(66, 66)
        };
        _btnRec.Click += BtnRec_Click;
        _tips.SetToolTip(_btnRec, "ჩაწერის დაწყება / გაჩერება  (F10)");

        _btnSpk = new ProButton
        {
            Style  = ProButtonStyle.Circle,
            Glyph  = _cfg.SpeakerEnabled ? "csound" : "cmutesound",
            Active = _cfg.SpeakerEnabled,
            Size   = Dpi.Sz(52, 52)
        };
        _btnSpk.ActiveChanged += (_,_) =>
        {
            _cfg.SpeakerEnabled = _btnSpk.Active; _cfg.Save();
            _btnSpk.Glyph = _btnSpk.Active ? "csound" : "cmutesound";
            _btnSpk.Invalidate();
        };
        _tips.SetToolTip(_btnSpk, "სისტემის ხმა  (toggle)");

        _btnCam = new ProButton
        {
            Style  = ProButtonStyle.Circle,
            Glyph  = "videooff",
            Active = false,
            Size   = Dpi.Sz(52, 52)
        };
        _btnCam.ActiveChanged += (_,_) => SetCamera(_btnCam.Active);
        _tips.SetToolTip(_btnCam, "კამერა  (toggle)");

        // ── სექცია 3: screenshot | folder | settings ──────────
        _btnShot = new ProButton
        {
            Style  = ProButtonStyle.Square,
            Glyph  = "camera",
            Active = true,
            Accent = Theme.ActiveBlue,
            Size   = Dpi.Sz(48, 48)
        };
        _btnShot.Click += BtnShot_Click;
        _tips.SetToolTip(_btnShot, "სქრინშოტი  (F9)");

        _btnFolder = new ProButton
        {
            Style  = ProButtonStyle.Square,
            Glyph  = "folder",
            Active = true,
            Size   = Dpi.Sz(48, 48)
        };
        _btnFolder.Click += (_,_) => Shell.Reveal(_cfg.ResolveSaveDir() + Path.DirectorySeparatorChar + ".");
        _tips.SetToolTip(_btnFolder, "შენახვის ფოლდერი");

        _btnSettings = new ProButton
        {
            Style  = ProButtonStyle.Square,
            Glyph  = "settings",
            Active = true,
            Size   = Dpi.Sz(48, 48)
        };
        _btnSettings.Click += (_,_) => OpenSettings();
        _tips.SetToolTip(_btnSettings, "სეთინგები");

        // ── min / close ───────────────────────────────────────
        _btnMin = new ProButton { Style=ProButtonStyle.Square, Glyph="minimize",
            Active=true, Size=Dpi.Sz(32,32) };
        _btnMin.Click += (_,_) => { _btnMin.Active=true; WindowState=FormWindowState.Minimized; };
        _tips.SetToolTip(_btnMin, "ჩაკეცვა");

        _btnClose = new ProButton { Style=ProButtonStyle.Square, Glyph="closex",
            Active=true, Size=Dpi.Sz(32,32) };
        _btnClose.Click += (_,_) => { _btnClose.Active=true; HideToTray(); };
        _tips.SetToolTip(_btnClose, "დახურვა (Tray-ში ჩაიმალება)");

        // დიდი ფანჯარა ⇄ კომპაქტური ზოლი
        _btnSize = new ProButton { Style=ProButtonStyle.Square, Glyph="shrink",
            Active=true, Size=Dpi.Sz(32,32) };
        _btnSize.Click += (_,_) =>
        {
            _btnSize.Active = true;
            _cfg.LargeWindow = !_large; _cfg.Save();
            SwitchLayout(_cfg.LargeWindow);
        };

        SetupTray();

        _history = new RecordingHistory(RecordingHistory.DefaultFile, _cfg.SavePath);
        _recent.OpenRequested   += p => RecordingActions.Open(this, p);
        _recent.RevealRequested += Shell.Reveal;
        _recent.TrimRequested   += p =>
        {
            if (!File.Exists(p)) { RefreshRecent(); return; }
            using var dialog = new TrimDialog(p);
            dialog.ShowDialog(this);
            if (dialog.SavedPath != null) { _history.Add(dialog.SavedPath); RefreshRecent(); }
        };
        _recent.RenameRequested += p =>
        {
            string renamed = FileNaming.PromptRename(this, p, "ვიდეოს სახელი");
            if (renamed != p) { _history.Replace(p, renamed); RefreshRecent(); }
        };
        _recent.DeleteRequested += p =>
        {
            if (RecordingActions.Recycle(this, p)) { _history.Remove(p); RefreshRecent(); }
        };

        Controls.AddRange(new Control[]{
            _preview, _lblCur, _srcSel, _lblRes,
            _btnMic, _btnRec, _btnShot,
            _btnSpk, _btnFolder, _btnSettings,
            _btnMin, _btnClose, _recent, _btnCam, _btnSize });

        Activated += (_,_) => RefreshRecent();
        LoadSources();
        _large = _cfg.LargeWindow;
        ApplyLayout();
        PlaceInitial();
        UpdateSel();
        VisibleChanged += (_,_) => { if (Visible) _preview.Start(); else _preview.Stop(); UpdateRegionOverlay(); };

        _audioTmr = new System.Windows.Forms.Timer { Interval = 55 };
        _audioTmr.Tick += AudioTick;
        _audioTmr.Start();
    }

    // ── helpers ───────────────────────────────────────────────
    private Label MkLabel(string t, int x, int y, int w, int h)
    {
        var l = new Label
        {
            Text = t, Font = new Font("Segoe UI", 9.5f),
            ForeColor = Color.FromArgb(145,164,184),
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(x,y), Size = new Size(w,h), Cursor = Cursors.Hand
        };
        bool hov = false;
        l.Paint += (s2,e2) => {
            if (hov) using (var b = new SolidBrush(Color.FromArgb(20,255,255,255)))
                e2.Graphics.FillEllipse(b, 1, 1, w-3, h-3);
            TextRenderer.DrawText(e2.Graphics, t, l.Font,
                new Rectangle(0,0,w,h), l.ForeColor,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        };
        l.MouseEnter += (_,_) => { hov=true;  l.ForeColor=Color.FromArgb(242,246,250); l.Invalidate(); };
        l.MouseLeave += (_,_) => { hov=false; l.ForeColor=Color.FromArgb(145,164,184); l.Invalidate(); };
        return l;
    }

    // ── lifecycle ─────────────────────────────────────────────
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyShape();
        // handle თავიდან იქმნება ShowInTaskbar-ის შეცვლისას (tray) — დამალულზე პრევიუ არ ჩავრთოთ
        if (Visible) _preview.Start();
        RegisterHotkeys();
        if (_cfg.MicEnabled) AudioMeter.StartMicMonitoring();
    }

    // დაკავებული / არასწორი კომბინაციები ადრე ჩუმად იკარგებოდა — ახლა მომხმარებელს ვატყობინებთ
    private void RegisterHotkeys()
    {
        if (_settingsOpen) return;
        var failed = _hk.Register(Handle);
        string warning = string.Join("\n", failed);
        bool repeated = warning == _hotkeyWarning;   // handle-ის ხელახლა შექმნისას იგივეს აღარ ვაჩვენებთ
        _hotkeyWarning = warning;
        if (failed.Count == 0 || repeated) return;
        BeginInvoke(new Action(() => MessageBox.Show(this,
            "ამ კლავიშების დარეგისტრირება ვერ მოხერხდა (სხვა პროგრამას უკავია ან ორჯერ არის მითითებული):\n\n• "
            + string.Join("\n• ", failed) + "\n\nშეცვალე სეთინგებში.",
            "Super Recorder", MessageBoxButtons.OK, MessageBoxIcon.Warning)));
    }

    // ჩაკეცვისას VisibleChanged არ იძახება — პრევიუ და არის ჩარჩო აქედან იმართება
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!IsHandleCreated || _preview == null || _audioTmr == null) return;
        if (WindowState == FormWindowState.Minimized) _preview.Stop();
        else if (Visible) _preview.Start();
        UpdateRegionOverlay();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _audioTmr.Stop();
        _countdown?.Cancel();
        // თუ ჩაწერა მიმდინარეობდა — ფაილი სწორად დაიხუროს
        _unhook?.Invoke(); _unhook = null;   // დახურულ ფანჯარაზე callback აღარ მოვიდეს
        if (_rs.IsRecording)
        {
            try { _rs.Stop(); } catch { }
            // ფაილის დახურვას ვაცლით (მაქს. 4 წმ), რომ ჩანაწერი არ დაზიანდეს;
            // გადაწყობა თუ დაიწყო, ველოდებით (მაქს. 90 წმ)
            for (int i = 0; _rs.IsRecording && i < (_rs.IsSaving ? 900 : 40); i++) System.Threading.Thread.Sleep(100);
            if (_rs.IsRecording)
            {
                _rs.SkipSaving();
                for (int i = 0; i < 20 && _rs.IsSaving; i++) System.Threading.Thread.Sleep(100);
            }
            else { _cfg.UnfinishedRecording = ""; _recordingPath = null; }
        }
        _mc?.CloseSilently(); _mc = null;
        _ov?.Close(); _ov = null;
        _adj?.Close(); _adj = null;
        _camera?.Close();
        CloseDrawingTools();
        _zoom?.Dispose(); _zoom = null;
        _cfg.Save();
        AudioMeter.StopMicMonitoring();
        _hk.UnregisterAll();
        _tray?.Dispose();
        base.OnFormClosed(e);
    }

    // ── წინა, გათიშვით შეწყვეტილი ჩანაწერი ───────────────────
    private async void RecoverUnfinished()
    {
        string path = _cfg.UnfinishedRecording;
        if (path.Length == 0) return;
        try
        {
            bool recovered = File.Exists(path) &&
                await System.Threading.Tasks.Task.Run(() => Mp4Finalizer.Finalize(path, recover: true));
            // ვერ აღდგა — ფაილი უცვლელი რჩება; ყოველ გაშვებაზე თავიდან აღარ ვცდით
            if (_cfg.UnfinishedRecording == path) { _cfg.UnfinishedRecording = ""; _cfg.Save(); }
            if (!recovered || IsDisposed) return;
            RefreshRecent();
            MessageBox.Show(this,
                "წინა ჩაწერა მოულოდნელად შეწყდა. ჩაწერილი ნაწილი აღდგენილია:\n\n" + Path.GetFileName(path),
                "Super Recorder", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { AppLog.Write("RecoverUnfinished", ex); }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RecoverUnfinished();
    }

    // ── System Tray ───────────────────────────────────────────
    private void SetupTray()
    {
        var menu = new ThemedMenu();
        menu.AddItem("გახსნა", "monitor", (_,_) => ShowFromTray());
        _trayRecItem = ThemedMenu.Item("ჩაწერის დაწყება", "start");
        _trayRecItem.Click += (_,_) => BtnRec_Click(null, EventArgs.Empty);
        menu.Items.Add(_trayRecItem);
        menu.Opening += (_,_) =>
            _trayRecItem.Text = _rs.IsRecording ? "ჩაწერის გაჩერება" : "ჩაწერის დაწყება";
        menu.AddItem("სქრინშოტი", "camera", (_,_) => BtnShot_Click(null, EventArgs.Empty));
        menu.AddSeparator();
        menu.AddItem("გამოსვლა", "closex", (_,_) => { _tray!.Visible=false; Application.Exit(); });

        _tray = new NotifyIcon
        {
            Icon = Icon ?? SystemIcons.Application,
            Text = "SuperRecorder",
            Visible = false,
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_,_) => ShowFromTray();
    }

    private void HideToTray()
    {
        Hide();
        ShowInTaskbar = false;
        if (_tray != null) _tray.Visible = true;
    }

    private void ShowFromTray()
    {
        if (_tray != null) _tray.Visible = false;
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    // ── paint ─────────────────────────────────────────────────
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode   = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var (uw, uh) = Dpi.Begin(g, this);
        var rc = new Rectangle(0, 0, uw, uh);

        // flat dark surface + hairline border
        using (var bg = new LinearGradientBrush(rc,
            Theme.ChromeTop, Theme.ChromeBottom,
            LinearGradientMode.Vertical))
        using (var path = Draw.RoundedPath(rc, R))
        {
            g.FillPath(bg, path);
            Glass.Aurora(g, rc, path);
        }

        using (var border = Draw.RoundedPath(new Rectangle(0,0,uw-1,uh-1), R))
        using (var pen = new Pen(Theme.Hairline, 1f))
            g.DrawPath(pen, border);

        if (_large) PaintLargeChrome(g);
        else foreach (int x in Divs)   // section dividers (fade at the ends)
            Glass.Divider(g, x, BarH/6, BarH - BarH/6);

        // recording indicator: top-edge pulse
        if (_rs.IsRecording)
        {
            double p2 = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 / 400.0);
            using var rp = new Pen(Color.FromArgb((int)(60+100*p2), 255,77,85), 1.5f);
            g.DrawLine(rp, R+4, 1, uw-R-4, 1);
        }
    }

    // ── hotkeys ───────────────────────────────────────────────
    protected override void WndProc(ref Message m)
    {
        // ფანჯრის გადათრევისას პრევიუ და ხმის ინდიკატორები ჩერდება, რომ მოძრაობა გლუვი იყოს
        const int WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;
        if (m.Msg == WM_ENTERSIZEMOVE) { _preview.Stop(); _audioTmr.Stop(); }
        else if (m.Msg == WM_EXITSIZEMOVE)
        {
            _audioTmr.Start();
            if (Visible && WindowState != FormWindowState.Minimized) _preview.Start();
        }

        if (m.Msg == Native.WM_HOTKEY)
        {
            string? a = _hk.ActionFor(m.WParam.ToInt32());
            switch (a)
            {
                case HotkeyManager.ACT_SCREENSHOT:
                    BeginInvoke(new Action(() => BtnShot_Click(null,EventArgs.Empty))); break;
                case HotkeyManager.ACT_RECORD:
                    BeginInvoke(new Action(() => BtnRec_Click(null,EventArgs.Empty)));  break;
                case HotkeyManager.ACT_PAUSE: _mc?.TriggerPause(); break;
                case HotkeyManager.ACT_STOP:  _mc?.TriggerStop();  break;
            }
        }
        base.WndProc(ref m);
    }

    // ── audio ─────────────────────────────────────────────────
    private void AudioTick(object? s, EventArgs e)
    {
        float spk = _btnSpk.Active ? AudioMeter.GetSpeakerPeak() : 0f;
        float mic = _btnMic.Active ? AudioMeter.GetMicPeak()     : 0f;
        _spkD = spk > _spkD ? spk : _spkD*0.80f + spk*0.20f;
        _micD = mic > _micD ? mic : _micD*0.80f + mic*0.20f;
        _btnSpk.Level = _spkD; _btnSpk.Invalidate();
        _btnMic.Level = _micD; _btnMic.Invalidate();
        if (_rs.IsRecording) Invalidate();
    }

    // ── sources ───────────────────────────────────────────────
    private void LoadSources()
    {
        var items = WindowHelper.GetSources();
        // ⚠ SetItems ისვრის SelectedChanged-ს, რომელიც პირველ მონიტორს ინახავს —
        //   შენახული არჩევანი მანამდე უნდა წავიკითხოთ
        string last = _cfg.LastSourceName;
        _srcSel.SetItems(items);

        // ბოლოს არჩეული წყაროს აღდგენა (თუ ისევ ხელმისაწვდომია)
        if (!string.IsNullOrEmpty(last))
        {
            int idx = items.FindIndex(i => i.Name == last);
            if (idx >= 0)
            {
                _srcSel.SelectIndex(idx);
                _cfg.LastSourceName = last;
                _cfg.Save();
            }
        }
    }

    // არჩეული არის წითელი ჩარჩო: ჩანს, როცა წყარო „არეა", ფანჯარა ხილულია და არაფერი იწერება/იღება
    private void UpdateRegionOverlay()
    {
        bool want = _srcSel.Selected?.IsRegion == true && !_region.IsEmpty
                    && Visible && WindowState != FormWindowState.Minimized
                    && !_rs.IsRecording && !_shotBusy && !_recBusy && _countdown == null;
        if (!want)
        {
            if (_adj != null) { _adj.Close(); _adj.Dispose(); _adj = null; }
            return;
        }
        if (_adj == null)
        {
            _adj = new RegionAdjustOverlay(_region);
            _adj.AreaChanged += r => { _region = r; UpdateSel(); };
            _adj.Show();
        }
        else _adj.SetArea(_region);
    }

    private Rectangle SelBounds()
    {
        var it = _srcSel.Selected;
        if (it == null) return Screen.PrimaryScreen?.Bounds ?? new Rectangle(0,0,1920,1080);
        if (it.IsRegion && !_region.IsEmpty) return _region;
        if (it.IsWindow) { var rc=WindowHelper.GetVisibleRectangle(it.Handle); if(rc.Width>0) return rc; }
        else { var sc=System.Linq.Enumerable.FirstOrDefault(Screen.AllScreens,s=>s.DeviceName==it.DeviceName); if(sc!=null) return sc.Bounds; }
        return Screen.PrimaryScreen?.Bounds ?? new Rectangle(0,0,1920,1080);
    }

    private void UpdateSel()
    {
        var b = SelBounds();
        _preview.SourceWindow = _srcSel.Selected?.IsWindow == true ? _srcSel.Selected.Handle : IntPtr.Zero;
        _preview.SourceBounds = b;
        string q = b.Height>=2160?"4K":b.Height>=1440?"2K":b.Height>=1080?"FHD":b.Height>=720?"HD":"";
        _preview.Badge = q;
        _lblRes.Text = $"{b.Width} × {b.Height}  •  {_cfg.Fps} FPS";
    }

    // ── window ────────────────────────────────────────────────
    // კომპაქტური ზოლი — ეკრანის ქვედა ცენტრში, დიდი ფანჯარა — შუაში
    private void PlaceInitial()
    {
        int M = Dpi.S(24);
        var wa = (Screen.FromPoint(Cursor.Position)??Screen.PrimaryScreen)?.WorkingArea
                 ?? new Rectangle(0,0,1920,1080);
        int y = _large ? wa.Y + (wa.Height - Height) / 2 : wa.Bottom - Height - M;
        Location = new Point(wa.X + (wa.Width - Width) / 2, Math.Max(wa.Top, y));
    }

    // ── layout: კომპაქტური ზოლი / დიდი ფანჯარა ───────────────
    private void ApplyLayout()
    {
        SuspendLayout();
        ClientSize = Dpi.Sz(LayoutSize);

        if (_large)
        {
            Place(_preview, 24, 56, 712, 400);
            Place(_lblCur,  24, 468, 300, 16);
            Place(_srcSel,  24, 488, 420, 34);
            Place(_lblRes,  460, 488, 276, 34);

            PlaceCentered(_btnShot,      92, BigCtrlY);
            PlaceCentered(_btnFolder,   180, BigCtrlY);
            PlaceCentered(_btnMic,      284, BigCtrlY);
            PlaceCentered(_btnRec,      BigMainW / 2, BigCtrlY);
            PlaceCentered(_btnSpk,      476, BigCtrlY);
            PlaceCentered(_btnCam,      572, BigCtrlY);
            PlaceCentered(_btnSettings, 668, BigCtrlY);

            Place(_recent, BigMainW + 4, 84, BigW - BigMainW - 16, BigH - 100);

            Place(_btnSize,  BigW - 128, 10, 32, 32);
            Place(_btnMin,   BigW - 88, 10, 32, 32);
            Place(_btnClose, BigW - 48, 10, 32, 32);
        }
        else
        {
            Place(_preview, 14, (BarH-68)/2, 120, 68);
            Place(_lblCur,  150, 20, 162, 16);
            Place(_srcSel,  150, 38, 162, 30);
            Place(_lblRes,  150, 74, 162, 18);

            const int mid = BarH / 2;
            PlaceCentered(_btnMic,      383, mid);
            PlaceCentered(_btnRec,      456, mid);
            PlaceCentered(_btnSpk,      529, mid);
            PlaceCentered(_btnCam,      596, mid);
            PlaceCentered(_btnShot,     702, mid);
            PlaceCentered(_btnFolder,   762, mid);
            PlaceCentered(_btnSettings, 822, mid);

            Place(_btnSize,  BarW - 124, (BarH-32)/2, 32, 32);
            Place(_btnMin,   BarW - 84, (BarH-32)/2, 32, 32);
            Place(_btnClose, BarW - 44, (BarH-32)/2, 32, 32);
        }
        _btnSize.Glyph = _large ? "shrink" : "expand";
        _tips.SetToolTip(_btnSize, _large ? "დაპატარავება" : "გადიდება");
        _recent.Visible = _large;
        RefreshRecent();
        _lblRes.TextAlign = _large ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
        // დიდ პრევიუზე მოძრაობა უფრო შესამჩნევია — ცოტა ხშირად ვაახლებთ
        _preview.RefreshMs = _large ? 200 : 300;

        ResumeLayout();
        if (IsHandleCreated) ApplyShape();
        Invalidate(true);
    }

    private static void Place(Control c, int x, int y, int w, int h) => c.Bounds = Dpi.R(x, y, w, h);

    private static void PlaceCentered(Control c, int cx, int cy) =>
        c.Location = new Point(Dpi.S(cx) - c.Width / 2, Dpi.S(cy) - c.Height / 2);

    private void ApplyShape()
    {
        using var p = Draw.RoundedPath(new Rectangle(Point.Empty, Dpi.Sz(LayoutSize)), Dpi.S(R));
        var old = Region;
        Region = new Region(p);
        old?.Dispose();
    }

    // სეთინგებიდან ზომის შეცვლისას: ქვედა-ცენტრი ადგილზე რჩება, ფანჯარა ეკრანს არ სცდება
    private void SwitchLayout(bool large)
    {
        if (large == _large) return;
        var wa = Screen.FromControl(this).WorkingArea;
        int cx = Left + Width / 2, bottom = Bottom;
        _large = large;
        ApplyLayout();
        Location = new Point(
            Math.Clamp(cx - Width / 2, wa.Left, Math.Max(wa.Left, wa.Right - Width)),
            Math.Clamp(bottom - Height, wa.Top, Math.Max(wa.Top, wa.Bottom - Height)));
    }

    // ── drawing tools ─────────────────────────────────────────
    private void OpenDrawingTools(Rectangle area)
    {
        try
        {
            _draw = new AnnotationOverlay(area, _hk.Tools);
            _draw.Show();
            _drawBar = new AnnotationToolbar(_draw, area, _zoom);
            // ⚠ სახატავმა შრემ პანელები ვერასდროს უნდა დაფაროს (თორემ ხატვიდან ვეღარ გამოხვალ):
            //   "მფლობელის" ზემოთ მისი ფანჯრები Windows-ში ყოველთვის რჩება
            _drawBar.Show(_draw);
            if (_mc != null) _mc.Owner = _draw;
            if (_camera != null) _camera.Owner = _draw;
        }
        catch (Exception ex)
        {
            AppLog.Write("OpenDrawingTools", ex);
            CloseDrawingTools();     // ჩაწერა გრძელდება ხელსაწყოების გარეშე
        }
    }

    private void CloseDrawingTools()
    {
        // მფლობელის დახურვა მის ფანჯრებსაც ხურავს — ჯერ ვათავისუფლებთ
        if (_mc != null && !_mc.IsDisposed) _mc.Owner = null;
        if (_camera != null && !_camera.IsDisposed) _camera.Owner = null;
        _drawBar?.Close(); _drawBar?.Dispose(); _drawBar = null;
        _draw?.Close(); _draw?.Dispose(); _draw = null;
    }

    // ── camera ────────────────────────────────────────────────
    private void SetCamera(bool on)
    {
        _btnCam.Glyph = on ? "video" : "videooff";
        _btnCam.Invalidate();
        if (!on) { _camera?.Close(); return; }
        if (_camera != null) return;

        var camera = new CameraWindow(_cfg, SelBounds());
        camera.FormClosed += (_,_) =>
        {
            _camera = null;
            camera.Dispose();
            _btnCam.Active = false; _btnCam.Glyph = "videooff"; _btnCam.Invalidate();
        };
        camera.CameraFailed += error => BeginInvoke(new Action(() =>
        {
            if (_camera == camera) camera.Close();
            MessageBox.Show(
                "კამერა ვერ ჩაირთო. შეამოწმე, სხვა პროგრამა ხომ არ იყენებს.\n\n" + error,
                "Super Recorder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }));
        _camera = camera;
        camera.Show();
        if (_draw != null) camera.Owner = _draw;
    }

    private void RefreshRecent()
    {
        if (!_large) return;
        _recent.SetFiles(_history.Existing().FindAll(p => p != _recordingPath));
    }

    // დიდი ფანჯრის სათაური, გამყოფი ხაზი და ღილაკების წარწერები
    private void PaintLargeChrome(Graphics g)
    {
        using (var dot = new SolidBrush(Theme.RecordRed))
            g.FillEllipse(dot, 26, BigHeaderH / 2 - 5, 10, 10);
        Dpi.Text(g, "Super Recorder", Fonts.Get(12f, FontStyle.Bold),
            new Rectangle(44, 0, 300, BigHeaderH), Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        using (var line = new Pen(Theme.Hairline, 1f))
        {
            g.DrawLine(line, 24, BigCtrlLineY, BigMainW - 24, BigCtrlLineY);
            g.DrawLine(line, BigMainW - 8, 56, BigMainW - 8, BigH - 20);
        }
        Dpi.Text(g, "ბოლო ჩანაწერები", Fonts.Get(9.5f, FontStyle.Bold),
            new Rectangle(BigMainW + 10, 56, BigW - BigMainW - 20, 22), Theme.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        void Caption(Control c, string text) =>
            Dpi.Text(g, text, Fonts.Get(8.5f),
                new Rectangle(Dpi.Logical(c.Left + c.Width / 2) - 48, BigCtrlY + 42, 96, 20),
                Theme.TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        Caption(_btnShot, "სქრინშოტი");
        Caption(_btnFolder, "ფოლდერი");
        Caption(_btnMic, "მიკროფონი");
        Caption(_btnRec, _rs.IsRecording ? "გაჩერება" : "ჩაწერა");
        Caption(_btnSpk, "სისტემის ხმა");
        Caption(_btnCam, "კამერა");
        Caption(_btnSettings, "სეთინგები");
    }

    private void Drag(object? s, MouseEventArgs e)
    { if (e.Button==MouseButtons.Left) Native.Drag(Handle); }

    private void HideForCapture()
    {
        _resumeMin = !Visible || WindowState == FormWindowState.Minimized;
        if (!_resumeMin) Hide();
    }

    // თუ ფანჯარა tray-ში/ჩაკეცილი იყო — ისევ ისე ვტოვებთ და არ ამოვაგდებთ
    private void RestoreAfterCapture()
    {
        if (_resumeMin) return;
        Show(); WindowState = FormWindowState.Normal; Activate();
    }

    private void FinishCapture(string path, string title, bool isVideo)
    {
        _finishBusy = true;
        BeginInvoke(new Action(async () =>
        {
            try
            {
                string final = path;
                if (_cfg.AskFileName &&
                    (!isVideo || await System.Threading.Tasks.Task.Run(() => FileNaming.WaitReady(path))))
                    final = FileNaming.PromptRename(this, path, title);
                if (isVideo)
                {
                    if (final != path) _history.Replace(path, final);
                    RefreshRecent();
                }
                if (isVideo)              Shell.Reveal(final);
                else if (_cfg.ShowViewer) new ScreenshotViewer(final).Show();
                else                      Shell.Reveal(final);
            }
            finally { _finishBusy = false; }
        }));
    }

    // ── record ────────────────────────────────────────────────
    private async void BtnRec_Click(object? s, EventArgs e)
    {
        if (_rs.IsRecording) { _mc?.TriggerStop(); return; }
        if (_countdown != null) { _countdown.Cancel(); return; }       // უკუთვლისას F10 აუქმებს
        if (_mc != null || _shotBusy || _recBusy || _finishBusy || _settingsOpen) return;
        var it = _srcSel.Selected; if (it == null) return;

        if (it.IsWindow && !WindowHelper.IsCapturable(it.Handle))
        {
            MessageBox.Show(this, "არჩეული პროგრამის ფანჯარა დახურულია ან ჩაკეცილია.",
                "Super Recorder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (it.IsWindow && _camera != null && MessageBox.Show(this,
                "პროგრამის ფანჯრის ჩაწერისას კამერა ვიდეოში არ გამოჩნდება.\n" +
                "კამერისთვის აირჩიე მონიტორი ან არე.\n\nმაინც გავაგრძელო?",
                "Super Recorder", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        _recBusy = true;
        try
        {
            UpdateControlsLock();
            if (it.IsRegion && _region.IsEmpty)
            {
                if (!await PickRegionAsync()) return;
                UpdateSel();
            }
            // მონიტორების კონფიგურაცია შეიძლება შეცვლილიყო არჩევის შემდეგ
            if (it.IsRegion) _region = WindowHelper.FitToScreen(_region);
            var bounds = SelBounds();
            // კამერა ჩასაწერ არეს გარეთაა — შიგნით გადმოგვაქვს, თორემ ვიდეოში არ მოხვდება
            if (!it.IsWindow && _camera != null && !bounds.Contains(_camera.Bounds)) _camera.MoveInto(bounds);

            HideForCapture();

            // უკუთვლა 3-2-1
            if (_cfg.CountdownSeconds > 0)
            {
                _countdown = new CountdownOverlay(bounds, _cfg.CountdownSeconds, _cfg.PlaySounds);
                bool go = await _countdown.RunAsync();
                _countdown = null;
                if (!go) { RestoreAfterCapture(); return; }
            }
            if (_cfg.PlaySounds)
            {
                Sfx.Go();
                await System.Threading.Tasks.Task.Delay(260);   // სიგნალი ჩანაწერში არ მოხვდეს
            }

            try
            {
                string path = FileNaming.Unique(Path.Combine(_cfg.ResolveSaveDir(),
                    $"Record_{DateTime.Now:yyyyMMdd_HHmmss}.mp4"));

                void OnDone(string file)  { UnhookRecorder(); BeginInvoke(new Action(() => EndRecording(file, null))); }
                void OnFail(string error) { UnhookRecorder(); BeginInvoke(new Action(() => EndRecording(null, error))); }
                // ფაილის გადაწყობისას ჩაწერა უკვე დასრულებულია — ეკრანზე მხოლოდ მცირე პანელი რჩება
                void OnSaving() => BeginInvoke(new Action(() =>
                {
                    if (!_rs.IsSaving) return;
                    _ov?.Close(); _ov = null;
                    CloseDrawingTools();
                    _zoom?.Dispose(); _zoom = null;
                }));
                void UnhookRecorder() { _rs.Completed -= OnDone; _rs.Failed -= OnFail; _rs.Saving -= OnSaving; }
                _unhook = UnhookRecorder;
                _rs.Completed += OnDone;
                _rs.Failed    += OnFail;
                _rs.Saving    += OnSaving;

                _rs.Start(path, _btnMic.Active, _btnSpk.Active, it, _cfg, it.IsRegion ? bounds : null);
                if (_cfg.CrashProtection) { _cfg.UnfinishedRecording = path; _cfg.Save(); }
                // ისტორიაში თავიდანვე ვწერთ — გათიშვის შემდეგაც სიაში გამოჩნდეს
                _recordingPath = path;
                _history.Add(path);
            }
            catch (Exception ex)
            {
                _unhook?.Invoke(); _unhook = null;
                RestoreAfterCapture();
                MessageBox.Show(this,
                    "ჩაწერის დაწყება ვერ მოხერხდა:\n\n" + ex,
                    "შეცდომა", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // პროგრამის ფანჯრის ჩაწერისას ჩარჩო ფანჯარას მიჰყვება
            Func<Rectangle>? follow = null;
            if (it.IsWindow)
                follow = () => WindowHelper.IsCapturable(it.Handle)
                    ? WindowHelper.GetVisibleRectangle(it.Handle) : Rectangle.Empty;
            _ov = new BorderOverlay(bounds, follow); _ov.Show();
            _mc = new MiniController(_rs, _cfg, bounds);
            _mc.Show();
            // პროგრამის ფანჯრის ჩაწერაში ზემოდან დახატული არ მოხვდება — ამიტომ მხოლოდ ეკრანი / არე
            if (!_rs.CaptureArea.IsEmpty) _zoom = new ZoomController(_rs.CaptureArea, _rs.SetView, keys: _hk.Tools);
            if (_cfg.DrawingTools && !it.IsWindow) OpenDrawingTools(bounds);
            UpdateTrayRecState();
        }
        finally { _recBusy = false; UpdateControlsLock(); UpdateRegionOverlay(); }
    }

    // ჩაწერის (და უკუთვლის) დროს ამ პარამეტრების შეცვლა ვიდეოზე აღარ იმოქმედებდა — ვბლოკავთ
    private void UpdateControlsLock()
    {
        bool free = !_recBusy && !_rs.IsRecording && _mc == null;
        foreach (var c in new Control[] { _btnMic, _btnSpk, _btnShot, _btnSettings, _srcSel })
        { c.Enabled = free; c.Invalidate(); }
    }

    // ჩასაწერი არის არჩევა: ფანჯრის დამალვა → ეკრანის ფოტო → მართკუთხედის გავლება
    private async System.Threading.Tasks.Task<bool> PickRegionAsync()
    {
        if (_shotBusy) return false;
        _shotBusy = true;
        try
        {
            HideForCapture();
            await System.Threading.Tasks.Task.Delay(220);
            var vb = SystemInformation.VirtualScreen;
            using var bmp = new Bitmap(vb.Width, vb.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(vb.X, vb.Y, 0, 0, vb.Size);

            Rectangle? picked;
            try { using var f = new RegionPickerForm(bmp); f.ShowDialog(); picked = f.Selected; }
            finally { RestoreAfterCapture(); }
            if (picked == null) return false;
            _region = picked.Value;
            return true;
        }
        finally { _shotBusy = false; UpdateRegionOverlay(); }
    }

    private Action? _unhook;

    // ჩაწერა დასრულდა (ფაილი დახურულია) ან შეცდომით შეწყდა — UI thread-ზე
    private void EndRecording(string? file, string? error)
    {
        _unhook = null;
        _recordingPath = null;
        // შეცდომით შეწყვეტილს ნიშანი რჩება — შემდეგ გაშვებაზე აღდგება
        if (error == null && _cfg.UnfinishedRecording.Length > 0) { _cfg.UnfinishedRecording = ""; _cfg.Save(); }
        RefreshRecent();
        _mc?.CloseSilently(); _mc = null;
        _ov?.Close(); _ov = null;
        CloseDrawingTools();
        _zoom?.Dispose(); _zoom = null;
        // ჩაწერისას ჩართული მიკის მონიტორინგი — მთავარი ღილაკის მდგომარეობას ვუბრუნებთ
        if (!_btnMic.Active) AudioMeter.StopMicMonitoring();
        RestoreAfterCapture();
        UpdateTrayRecState();
        UpdateControlsLock();
        UpdateRegionOverlay();

        if (error != null)
        {
            MessageBox.Show(this, "ჩაწერა შეწყდა შეცდომის გამო:\n\n" + error,
                "შეცდომა", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (_cfg.PlaySounds) Sfx.Stop();
        if (file != null) FinishCapture(file, "ვიდეოს სახელი", true);
    }

    private void UpdateTrayRecState()
    {
        if (_trayRecItem != null)
            _trayRecItem.Text = _rs.IsRecording ? "ჩაწერის გაჩერება" : "ჩაწერის დაწყება";
    }

    // ── screenshot ────────────────────────────────────────────
    private async void BtnShot_Click(object? s, EventArgs e)
    {
        // ორმაგი F9 / ჩაწერისას აღარ იხსნება მეორე snip
        if (_shotBusy || _recBusy || _finishBusy || _settingsOpen || _rs.IsRecording) return;
        _shotBusy = true;
        try
        {
            HideForCapture();
            await System.Threading.Tasks.Task.Delay(220);   // UI thread აღარ იყინება
            var b = SystemInformation.VirtualScreen;
            using var bmp = new Bitmap(b.Width, b.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.X, b.Y, 0, 0, b.Size);

            string? path;
            using (var snip = new SnippingForm(bmp, _cfg.ResolveSaveDir()))
            {
                snip.ShowDialog();
                path = snip.SavedPath;
            }
            RestoreAfterCapture();
            if (path != null) FinishCapture(path, "სქრინშოტის სახელი", false);
        }
        catch (Exception ex)
        {
            RestoreAfterCapture();
            MessageBox.Show(this, "სქრინშოტი ვერ მოხერხდა:\n\n" + ex.Message,
                "შეცდომა", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { _shotBusy = false; UpdateRegionOverlay(); }
    }

    // ── settings ──────────────────────────────────────────────
    private void OpenSettings()
    {
        if (_settingsOpen || _recBusy || _shotBusy || _rs.IsRecording) return;

        // სეთინგებში გლობალური კლავიშები უნდა გაითიშოს — თორემ ახალი კომბინაციის აკრეფისას
        // Windows მათ "ყლაპავს" და სქრინშოტი / ჩაწერა იწყება
        _settingsOpen = true;
        _hk.UnregisterAll();
        try
        {
            using var sw = new SettingsWindow(_hk, _cfg);
            sw.HotkeysChanged += () => _hotkeyWarning = "";   // შენახვის შემდეგ გაფრთხილება ისევ გამოჩნდეს
            sw.ShowDialog();
        }
        finally
        {
            _settingsOpen = false;
            RegisterHotkeys();
        }

        // აუდიო მოწყობილობების არჩევანი / FPS ეტიკეტი
        AudioMeter.PreferredMicId     = _cfg.MicDeviceId;
        AudioMeter.PreferredSpeakerId = _cfg.SpeakerDeviceId;
        AudioMeter.RefreshDevices();
        if (_btnMic.Active) AudioMeter.StartMicMonitoring();
        ApplyTheme();
        SwitchLayout(_cfg.LargeWindow);
        UpdateSel();
    }

    // კონტროლები ფერებს დახატვისას კითხულობს — აქ მხოლოდ ერთხელ მინიჭებულები ახლდება
    private void ApplyTheme()
    {
        Theme.Light = _cfg.LightTheme;
        BackColor = Theme.ChromeBottom;
        _lblCur.ForeColor = Theme.TextSecondary;
        _lblRes.ForeColor = Theme.TextFaint;
        Invalidate(true);
    }
}
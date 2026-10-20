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
    private ProButton _btnMin, _btnClose;

    private ToolTip   _tips = new() { InitialDelay = 500 };
    private NotifyIcon? _tray;
    private ToolStripMenuItem? _trayRecItem;

    // ── audio ─────────────────────────────────────────────────
    private float  _spkD, _micD;
    private bool   _resumeMin;      // ჩაწერამდე ფანჯარა ჩაკეცილი / tray-ში ჩამალული იყო
    private bool   _shotBusy;       // სქრინშოტის / არეს არჩევის რეჟიმი უკვე გახსნილია
    private bool   _recBusy;        // ჩაწერის დაწყების პროცესი (უკუთვლა და ა.შ.)
    private Rectangle _region;      // ხელით არჩეული ჩასაწერი არე (ვირტუალური ეკრანის კოორდინატებით)
    private CountdownOverlay? _countdown;
    private RegionAdjustOverlay? _adj;   // არჩეული არის წითელი ჩარჩო (ჩაწერამდე)
    private System.Windows.Forms.Timer _audioTmr;

    // ── layout constants ─────────────────────────────────────
    // [S1: info 0-318] | [S2: controls 330-582] | [S3: utils 594-810] [min/close 820-880]
    private const int W = 880, H = 104, R = 18;
    private static readonly int[] Divs = { 320, 584 };

    protected override CreateParams CreateParams
    { get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; } }

    // ══════════════════════════════════════════════════════════
    public MainWindow()
    {
        _hk.Load();
        AudioMeter.PreferredMicId     = _cfg.MicDeviceId;
        AudioMeter.PreferredSpeakerId = _cfg.SpeakerDeviceId;
        AudioMeter.RefreshDevices();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ClientSize      = new Size(W, H);
        BackColor       = Color.FromArgb(17, 18, 23);
        DoubleBuffered  = true;
        ShowInTaskbar   = true;
        PlaceBottomCenter();
        MouseDown += Drag;
        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch {}

        // ── სექცია 1: thumbnail + info ───────────────────────
        // rectangular preview (16:9 ratio)
        _preview = new MonitorPreview
        {
            Location = new Point(14, (H-68)/2),
            Size     = new Size(120, 68),
            Circular = false
        };
        _preview.MouseDown += Drag;

        // "Current source" small label
        _lblCur = new Label
        {
            Text = "ჩასაწერი წყარო",
            Font = Fonts.Get(8f), ForeColor = Theme.TextSecondary,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft,
            Location = new Point(150, 20), Size = new Size(162, 16)
        };
        _lblCur.MouseDown += Drag;

        // source name + dropdown
        _srcSel = new SourceSelector
        {
            Location = new Point(150, 38),
            Size     = new Size(162, 30)
        };
        _srcSel.SelectedChanged += async (_,_) =>
        {
            if (_srcSel.Selected?.IsRegion == true)
            {
                // არჩევისთანავე ვთხოვთ არეს; გაუქმებისას ვუბრუნდებით პირველ მონიტორს
                if (!await PickRegionAsync()) _srcSel.SelectIndex(0);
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
            Location = new Point(150, 74), Size = new Size(162, 18)
        };
        _lblRes.MouseDown += Drag;

        // ── სექცია 2: mic | record | speaker ─────────────────
        // mic(52)+gap(14)+rec(66)+gap(14)+spk(52)=198 → startX=357
        const int s2x = 357;

        _btnMic = new ProButton
        {
            Style  = ProButtonStyle.Circle,
            Glyph  = "mic",
            Active = _cfg.MicEnabled,
            Size   = new Size(52, 52),
            Location = new Point(s2x, (H-52)/2)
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
            Size   = new Size(66, 66),
            Location = new Point(s2x + 52 + 14, (H-66)/2)
        };
        _btnRec.Click += BtnRec_Click;
        _tips.SetToolTip(_btnRec, "ჩაწერის დაწყება / გაჩერება  (F10)");

        _btnSpk = new ProButton
        {
            Style  = ProButtonStyle.Circle,
            Glyph  = _cfg.SpeakerEnabled ? "csound" : "cmutesound",
            Active = _cfg.SpeakerEnabled,
            Size   = new Size(52, 52),
            Location = new Point(s2x + 52 + 14 + 66 + 14, (H-52)/2)
        };
        _btnSpk.ActiveChanged += (_,_) =>
        {
            _cfg.SpeakerEnabled = _btnSpk.Active; _cfg.Save();
            _btnSpk.Glyph = _btnSpk.Active ? "csound" : "cmutesound";
            _btnSpk.Invalidate();
        };
        _tips.SetToolTip(_btnSpk, "სისტემის ხმა  (toggle)");

        // ── სექცია 3: screenshot | folder | settings ──────────
        // shot(48)+gap(12)+folder(48)+gap(12)+settings(48)=168 → startX=618
        const int s3L = 618, s3gap = 12, s3sz = 48;

        _btnShot = new ProButton
        {
            Style  = ProButtonStyle.Square,
            Glyph  = "camera",
            Active = true,
            Accent = Theme.ActiveBlue,
            Size   = new Size(s3sz, s3sz),
            Location = new Point(s3L, (H-s3sz)/2)
        };
        _btnShot.Click += BtnShot_Click;
        _tips.SetToolTip(_btnShot, "სქრინშოტი  (F9)");

        _btnFolder = new ProButton
        {
            Style  = ProButtonStyle.Square,
            Glyph  = "folder",
            Active = true,
            Size   = new Size(s3sz, s3sz),
            Location = new Point(s3L + s3sz + s3gap, (H-s3sz)/2)
        };
        _btnFolder.Click += (_,_) => Shell.Reveal(_cfg.SavePath + Path.DirectorySeparatorChar + ".");
        _tips.SetToolTip(_btnFolder, "შენახვის ფოლდერი");

        _btnSettings = new ProButton
        {
            Style  = ProButtonStyle.Square,
            Glyph  = "settings",
            Active = true,
            Size   = new Size(s3sz, s3sz),
            Location = new Point(s3L + (s3sz+s3gap)*2, (H-s3sz)/2)
        };
        _btnSettings.Click += (_,_) => OpenSettings();
        _tips.SetToolTip(_btnSettings, "სეთინგები");

        // ── min / close ───────────────────────────────────────
        _btnMin = new ProButton { Style=ProButtonStyle.Square, Glyph="minimize",
            Active=true, Size=new Size(32,32), Location=new Point(W-84,(H-32)/2) };
        _btnMin.Click += (_,_) => { _btnMin.Active=true; WindowState=FormWindowState.Minimized; };
        _tips.SetToolTip(_btnMin, "ჩაკეცვა");

        _btnClose = new ProButton { Style=ProButtonStyle.Square, Glyph="closex",
            Active=true, Size=new Size(32,32), Location=new Point(W-44,(H-32)/2) };
        _btnClose.Click += (_,_) => { _btnClose.Active=true; HideToTray(); };
        _tips.SetToolTip(_btnClose, "დახურვა (Tray-ში ჩაიმალება)");

        SetupTray();

        Controls.AddRange(new Control[]{
            _preview, _lblCur, _srcSel, _lblRes,
            _btnMic, _btnRec, _btnShot,
            _btnSpk, _btnFolder, _btnSettings,
            _btnMin, _btnClose });

        LoadSources();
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
        using var p = Draw.RoundedPath(new Rectangle(0,0,Width,Height), R);
        Region = new Region(p);
        _preview.Start();
        RegisterHotkeys();
        if (_cfg.MicEnabled) AudioMeter.StartMicMonitoring();
    }

    // დაკავებული / არასწორი კომბინაციები ადრე ჩუმად იკარგებოდა — ახლა მომხმარებელს ვატყობინებთ
    private void RegisterHotkeys()
    {
        var failed = _hk.Register(Handle);
        if (failed.Count == 0) return;
        BeginInvoke(new Action(() => MessageBox.Show(this,
            "ამ კლავიშების დარეგისტრირება ვერ მოხერხდა (სხვა პროგრამას უკავია ან ორჯერ არის მითითებული):\n\n• "
            + string.Join("\n• ", failed) + "\n\nშეცვალე სეთინგებში.",
            "Super Recorder", MessageBoxButtons.OK, MessageBoxIcon.Warning)));
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _audioTmr.Stop();
        // თუ ჩაწერა მიმდინარეობდა — ფაილი სწორად დაიხუროს
        if (_rs.IsRecording)
        {
            try { _rs.Stop(); } catch { }
            // ფაილის დახურვას ვაცლით (მაქს. 4 წმ), რომ ჩანაწერი არ დაზიანდეს
            for (int i = 0; i < 40 && _rs.IsRecording; i++) System.Threading.Thread.Sleep(100);
        }
        _mc?.CloseSilently(); _mc = null;
        _ov?.Close(); _ov = null;
        _adj?.Close(); _adj = null;
        _cfg.Save();
        AudioMeter.StopMicMonitoring();
        _hk.UnregisterAll();
        _tray?.Dispose();
        base.OnFormClosed(e);
    }

    // ── System Tray ───────────────────────────────────────────
    private void SetupTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("გახსნა", null, (_,_) => ShowFromTray());
        _trayRecItem = new ToolStripMenuItem("ჩაწერის დაწყება");
        _trayRecItem.Click += (_,_) => BtnRec_Click(null, EventArgs.Empty);
        menu.Items.Add(_trayRecItem);
        menu.Opening += (_,_) =>
            _trayRecItem.Text = _rs.IsRecording ? "ჩაწერის გაჩერება" : "ჩაწერის დაწყება";
        menu.Items.Add("სქრინშოტი", null, (_,_) => BtnShot_Click(null, EventArgs.Empty));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("გამოსვლა", null, (_,_) => { _tray!.Visible=false; Application.Exit(); });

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

        var rc = new Rectangle(0, 0, Width, Height);

        // flat dark surface + hairline border
        using (var bg = new LinearGradientBrush(rc,
            Color.FromArgb(24, 26, 33), Color.FromArgb(17, 18, 23),
            LinearGradientMode.Vertical))
        using (var path = Draw.RoundedPath(rc, R))
            g.FillPath(bg, path);

        using (var border = Draw.RoundedPath(new Rectangle(0,0,Width-1,Height-1), R))
        using (var pen = new Pen(Theme.Hairline, 1f))
            g.DrawPath(pen, border);

        // section dividers (fade at the ends)
        foreach (int x in Divs)
            Glass.Divider(g, x, H/6, H - H/6);

        // recording indicator: top-edge pulse
        if (_rs.IsRecording)
        {
            double p2 = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 / 400.0);
            using var rp = new Pen(Color.FromArgb((int)(60+100*p2), 255,77,85), 1.5f);
            g.DrawLine(rp, R+4, 1, Width-R-4, 1);
        }
    }

    // ── hotkeys ───────────────────────────────────────────────
    protected override void WndProc(ref Message m)
    {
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
        _srcSel.SetItems(items);

        // ბოლოს არჩეული წყაროს აღდგენა (თუ ისევ ხელმისაწვდომია)
        if (!string.IsNullOrEmpty(_cfg.LastSourceName))
        {
            int idx = items.FindIndex(i => i.Name == _cfg.LastSourceName);
            if (idx >= 0) _srcSel.SelectIndex(idx);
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
        if (it.IsWindow) { var rc=WindowHelper.GetWindowRectangle(it.Handle); if(rc.Width>0) return rc; }
        else { var sc=System.Linq.Enumerable.FirstOrDefault(Screen.AllScreens,s=>s.DeviceName==it.DeviceName); if(sc!=null) return sc.Bounds; }
        return Screen.PrimaryScreen?.Bounds ?? new Rectangle(0,0,1920,1080);
    }

    private void UpdateSel()
    {
        var b = SelBounds();
        _preview.SourceBounds = b;
        string q = b.Height>=2160?"4K":b.Height>=1440?"2K":b.Height>=1080?"FHD":b.Height>=720?"HD":"";
        _preview.Badge = q;
        _lblRes.Text = $"{b.Width} × {b.Height}  •  {_cfg.Fps} FPS";
    }

    // ── window ────────────────────────────────────────────────
    private void PlaceBottomCenter()
    {
        const int M = 24;
        var wa = (Screen.FromPoint(Cursor.Position)??Screen.PrimaryScreen)?.WorkingArea
                 ?? new Rectangle(0,0,1920,1080);
        Location = new Point(wa.X + (wa.Width - W) / 2, wa.Bottom - H - M);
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
        BeginInvoke(new Action(() =>
        {
            string final = path;
            if (_cfg.AskFileName && (!isVideo || FileNaming.WaitReady(path)))
                final = FileNaming.PromptRename(this, path, title);
            if (isVideo)              Shell.Reveal(final);
            else if (_cfg.ShowViewer) new ScreenshotViewer(final).Show();
            else                      Shell.Reveal(final);
        }));
    }

    // ── record ────────────────────────────────────────────────
    private async void BtnRec_Click(object? s, EventArgs e)
    {
        if (_rs.IsRecording) { _mc?.TriggerStop(); return; }
        if (_countdown != null) { _countdown.Cancel(); return; }       // უკუთვლისას F10 აუქმებს
        if (_mc != null || _shotBusy || _recBusy) return;
        var it = _srcSel.Selected; if (it == null) return;

        _recBusy = true;
        try
        {
            if (it.IsRegion && _region.IsEmpty)
            {
                if (!await PickRegionAsync()) return;
                UpdateSel();
            }
            var bounds = SelBounds();
            string path = Path.Combine(_cfg.SavePath, $"Record_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");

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
                Directory.CreateDirectory(_cfg.SavePath);

                void OnDone(string file)  { UnhookRecorder(); BeginInvoke(new Action(() => EndRecording(file, null))); }
                void OnFail(string error) { UnhookRecorder(); BeginInvoke(new Action(() => EndRecording(null, error))); }
                void UnhookRecorder() { _rs.Completed -= OnDone; _rs.Failed -= OnFail; }
                _unhook = UnhookRecorder;
                _rs.Completed += OnDone;
                _rs.Failed    += OnFail;

                _rs.Start(path, _btnMic.Active, _btnSpk.Active, it, _cfg, it.IsRegion ? bounds : null);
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

            _ov = new BorderOverlay(bounds); _ov.Show();
            _mc = new MiniController(_rs, bounds, _btnMic.Active, _btnSpk.Active);
            _mc.Show();
            UpdateTrayRecState();
        }
        finally { _recBusy = false; UpdateRegionOverlay(); }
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
            using (var f = new RegionPickerForm(bmp)) { f.ShowDialog(); picked = f.Selected; }
            RestoreAfterCapture();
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
        _mc?.CloseSilently(); _mc = null;
        _ov?.Close(); _ov = null;
        RestoreAfterCapture();
        UpdateTrayRecState();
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
        if (_shotBusy || _recBusy || _rs.IsRecording) return;   // ორმაგი F9 / ჩაწერისას აღარ იხსნება მეორე snip
        _shotBusy = true;
        try
        {
            HideForCapture();
            await System.Threading.Tasks.Task.Delay(220);   // UI thread აღარ იყინება
            var b = SystemInformation.VirtualScreen;
            using var bmp = new Bitmap(b.Width, b.Height);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.X, b.Y, 0, 0, b.Size);

            string? path;
            using (var snip = new SnippingForm(bmp, _cfg.SavePath))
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
        var sw = new SettingsWindow(_hk, _cfg);
        sw.HotkeysChanged += RegisterHotkeys;
        sw.ShowDialog();

        // აუდიო მოწყობილობების არჩევანი / FPS ეტიკეტი
        AudioMeter.PreferredMicId     = _cfg.MicDeviceId;
        AudioMeter.PreferredSpeakerId = _cfg.SpeakerDeviceId;
        AudioMeter.RefreshDevices();
        if (_btnMic.Active) AudioMeter.StartMicMonitoring();
        UpdateSel();
    }
}
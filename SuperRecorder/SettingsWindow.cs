using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// ============================================================
// Key capture popup — appears briefly, waits for one keypress
// ============================================================
class KeyCapturePopup : Form
{
    public uint CapturedMods;
    public int  CapturedVKey;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; }
    }

    public KeyCapturePopup(Control anchor)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar   = false;
        TopMost         = true;
        BackColor       = Color.FromArgb(30, 32, 39);
        ClientSize      = new Size(220, 44);
        StartPosition   = FormStartPosition.Manual;
        KeyPreview      = true;

        var pt = anchor.PointToScreen(new Point(0, anchor.Height + 4));
        Location = pt;

        var lbl = new Label
        {
            Text = "⌨  კლავიში დააჭირე...",
            Font = Fonts.Get(10f), ForeColor = Theme.TextSecondary,
            BackColor = Color.Transparent, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        };
        Controls.Add(lbl);
        KeyDown += OnKey;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), 14);
        Region = new Region(p);
    }

    private void OnKey(object? s, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return; }

        Keys actual = e.KeyCode & ~Keys.Modifiers;
        if (actual == Keys.None || actual == Keys.ControlKey || actual == Keys.ShiftKey || actual == Keys.Menu)
            return;

        CapturedMods = 0;
        if (e.Control) CapturedMods |= Native.MOD_CONTROL;
        if (e.Alt)     CapturedMods |= Native.MOD_ALT;
        if (e.Shift)   CapturedMods |= Native.MOD_SHIFT;
        CapturedVKey = (int)actual;
        DialogResult = DialogResult.OK;
        Close();
    }
}

// ============================================================
// Hotkey row — label + key button + clear
// ============================================================
class HotkeyRow : Control
{
    public HotkeyBinding Binding { get; }
    private GlassButton _btnKey;
    private GlassButton _btnClear;

    private const int BtnH = 32, KeyW = 140, ClearW = 32;

    public HotkeyRow(HotkeyBinding binding)
    {
        Binding = binding;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
               | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
               | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;

        _btnKey = new GlassButton { Caption = KeyLabel(), Icon = "", CornerRadius = 10, Size = new Size(KeyW, BtnH) };
        _btnKey.Click += (s, e) =>
        {
            using var pop = new KeyCapturePopup(_btnKey);
            if (pop.ShowDialog() == DialogResult.OK)
            {
                Binding.Modifiers = pop.CapturedMods;
                Binding.VKey = pop.CapturedVKey;
                RefreshLabel();
            }
        };

        _btnClear = new GlassButton { Caption = "", Icon = "closex", CornerRadius = 10, Size = new Size(ClearW, BtnH) };
        _btnClear.Click += (s, e) =>
        {
            Binding.Modifiers = 0;
            Binding.VKey = 0;
            RefreshLabel();
        };

        Controls.Add(_btnKey);
        Controls.Add(_btnClear);
    }

    /// <summary>განაახლებს ღილაკის წარწერას Binding-იდან (Reset-ის შემდეგაც მუშაობს).</summary>
    public void RefreshLabel()
    {
        _btnKey.Caption = KeyLabel();
        _btnKey.Invalidate();
    }

    private string KeyLabel() => HotkeyManager.FormatKey(Binding.Modifiers, Binding.VKey);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        int y = (Height - BtnH) / 2;
        _btnClear.Location = new Point(Width - ClearW, y);
        _btnKey.Location   = new Point(Width - ClearW - 8 - KeyW, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Fonts.ApplyHint(g);
        TextRenderer.DrawText(g, Binding.ActionName, Fonts.Get(10f),
            new Rectangle(0, 0, Width - KeyW - ClearW - 20, Height),
            Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// ============================================================
// Settings Window — ჩანართები: ზოგადი · ვიდეო · აუდიო · კლავიშები
// ============================================================
public class SettingsWindow : Form
{
    private readonly HotkeyManager _hm;
    private readonly AppSettings   _settings;
    private readonly List<HotkeyBinding> _workingCopy;
    private readonly List<HotkeyRow> _rows = new();
    private string _savePath;

    // მნიშვნელობები ჩანართებიდან
    private Label _lblPath = null!;
    private SwitchRow _swAsk = null!, _swViewer = null!, _swSounds = null!;
    private SegmentedControl _segCountdown = null!, _segFps = null!, _segQuality = null!;
    private SwitchRow _swCursor = null!, _swClicks = null!, _swHw = null!;
    private SourceSelector _selMic = null!, _selSpk = null!;

    private SegmentedControl _tabs = null!;
    private GlassButton _btnReset = null!;
    private const int TabCount = 4;
    private readonly List<Control>[] _tabCtrls = new List<Control>[TabCount];
    private readonly List<Rectangle>[] _tabCards = new List<Rectangle>[TabCount];
    private readonly List<int>[] _tabSeps = new List<int>[TabCount];
    private int _tab;

    public event Action? HotkeysChanged;

    private static readonly int[] CountdownValues = { 0, 3, 5 };
    private static readonly int[] FpsValues = { 30, 60 };

    // ---- ლეიაუტი ----
    private const int W        = 520;
    private const int R        = 22;
    private const int Pad      = 24;
    private const int InPad    = 16;
    private const int RowH     = 40;    // hotkey რიგი
    private const int RowGap   = 4;
    private const int Row      = 48;    // ჩვეულებრივი რიგი
    private const int FooterH  = 42;
    private const int TabsY    = 62;
    private const int ContentY = 118;
    private const int ContentH = 300;

    private readonly int H = ContentY + ContentH + 16 + FooterH + 22;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; }
    }

    public SettingsWindow(HotkeyManager hm, AppSettings settings)
    {
        _hm = hm;
        _settings = settings;
        _savePath = settings.SavePath;
        _workingCopy = new List<HotkeyBinding>();
        foreach (var b in hm.Bindings)
            _workingCopy.Add(new HotkeyBinding { ActionId = b.ActionId, ActionName = b.ActionName, Modifiers = b.Modifiers, VKey = b.VKey });

        for (int i = 0; i < TabCount; i++)
        { _tabCtrls[i] = new(); _tabCards[i] = new(); _tabSeps[i] = new(); }

        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.CenterScreen;
        ClientSize      = new Size(W, H);
        BackColor       = Theme.Bg;
        ForeColor       = Theme.TextPrimary;
        DoubleBuffered  = true;
        TopMost         = true;
        MouseDown      += Drag;

        // ---- სათაური ----
        var lblTitle = new Label
        {
            Text = "სეთინგები", Font = Fonts.Get(14f, FontStyle.Bold),
            ForeColor = Theme.TextPrimary, BackColor = Color.Transparent,
            Location = new Point(Pad, 20), Size = new Size(300, 28)
        };
        lblTitle.MouseDown += Drag;

        var btnClose = new ProButton
        {
            Style = ProButtonStyle.Square, Glyph = "closex", Active = true,
            Size = new Size(30, 30), Location = new Point(W - Pad - 30, 16)
        };
        btnClose.Click += (s, e) => Close();

        _tabs = new SegmentedControl
        {
            Items = new[] { "ზოგადი", "ვიდეო", "აუდიო", "კლავიშები" },
            Location = new Point(Pad, TabsY), Size = new Size(W - Pad * 2, 36)
        };
        _tabs.Changed += (s, e) => SetTab(_tabs.SelectedIndex);

        int cardW  = W - Pad * 2;
        int innerW = cardW - InPad * 2;
        int ix     = Pad + InPad;

        // ===================== ჩანართი 0: ზოგადი =====================
        {
            int y = ContentY;
            AddCard(0, y, 64);
            var lblSave = Caption("შენახვის ფოლდერი", ix, y + 6, 200);
            _lblPath = new Label
            {
                Text = TrimPath(_savePath), Font = Fonts.Get(9f),
                ForeColor = Theme.TextSecondary, BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(ix, y + 30), Size = new Size(innerW - 124, 24),
                AutoEllipsis = true
            };
            _lblPath.MouseDown += Drag;
            var btnPath = new GlassButton
            {
                Caption = "შეცვლა", Icon = "folder", CornerRadius = 12,
                Location = new Point(W - Pad - InPad - 112, y + 15), Size = new Size(112, 34)
            };
            btnPath.Click += (s, e) =>
            {
                using var fbd = new FolderBrowserDialog { Description = "შენახვის ფოლდერი" };
                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    _savePath = fbd.SelectedPath;
                    _lblPath.Text = TrimPath(_savePath);
                }
            };
            Add(0, lblSave); Add(0, _lblPath); Add(0, btnPath);

            y += 64 + 12;
            AddCard(0, y, Row * 4 + 16);
            int ry = y + 8;
            _swAsk = Switch(0, "შენახვისას სახელი მკითხოს", "დასრულებისას გამოჩნდება სახელის ველი",
                _settings.AskFileName, ix, ry, innerW);
            ry += Row; Sep(0, ry - 2);
            _swViewer = Switch(0, "Viewer ფანჯარა სქრინშოტის შემდეგ", "გამორთვისას სქრინი ჩუმად ინახება ფოლდერში",
                _settings.ShowViewer, ix, ry, innerW);
            ry += Row; Sep(0, ry - 2);
            _swSounds = Switch(0, "ხმოვანი სიგნალები", "უკუთვლა, ჩაწერის დაწყება და გაჩერება",
                _settings.PlaySounds, ix, ry, innerW);
            ry += Row; Sep(0, ry - 2);
            _segCountdown = SegRow(0, "უკუთვლა ჩაწერამდე", new[] { "გამორთ.", "3 წმ", "5 წმ" },
                Math.Max(0, Array.IndexOf(CountdownValues, _settings.CountdownSeconds)), ix, ry, innerW, 210);
        }

        // ===================== ჩანართი 1: ვიდეო =====================
        {
            int y = ContentY;
            AddCard(1, y, Row * 5 + 16);
            int ry = y + 8;
            _segFps = SegRow(1, "კადრები წამში", new[] { "30", "60" },
                Math.Max(0, Array.IndexOf(FpsValues, _settings.Fps)), ix, ry, innerW, 140);
            ry += Row; Sep(1, ry - 2);
            _segQuality = SegRow(1, "ხარისხი", new[] { "დაბალი", "საშუალო", "მაღალი" },
                Math.Clamp(_settings.Quality, 0, 2), ix, ry, innerW, 250);
            ry += Row; Sep(1, ry - 2);
            _swCursor = Switch(1, "მაუსის კურსორი", "კურსორი ჩანაწერში გამოჩნდება", _settings.ShowCursor, ix, ry, innerW);
            ry += Row; Sep(1, ry - 2);
            _swClicks = Switch(1, "დაჭერის ხაზგასმა", "მაუსის დაჭერისას ფერადი წრე გამოჩნდება", _settings.ClickHighlight, ix, ry, innerW);
            ry += Row; Sep(1, ry - 2);
            _swHw = Switch(1, "ჰარდვერული encoding", "GPU-ს იყენებს (თუ მხარდაჭერილია)", _settings.HardwareEncoding, ix, ry, innerW);
        }

        // ===================== ჩანართი 2: აუდიო =====================
        {
            int y = ContentY;
            AddCard(2, y, 56 * 2 + 16);
            int ry = y + 8;
            _selMic = DeviceRow(2, "მიკროფონი", true,  _settings.MicDeviceId,     ix, ry, innerW);
            ry += 56; Sep(2, ry - 2);
            _selSpk = DeviceRow(2, "დინამიკი",  false, _settings.SpeakerDeviceId, ix, ry, innerW);

            var hint = new Label
            {
                Text = "„სისტემის ნაგულისხმევი“ — Windows-ში არჩეული მოწყობილობა გამოიყენება",
                Font = Fonts.Get(8.5f), ForeColor = Theme.TextSecondary, BackColor = Color.Transparent,
                Location = new Point(Pad, y + 56 * 2 + 16 + 12), Size = new Size(cardW, 18)
            };
            Add(2, hint);
        }

        // ===================== ჩანართი 3: კლავიშები =====================
        {
            var hint = new Label
            {
                Text = "დააწკაპე ღილაკს და აკრიფე ახალი კომბინაცია  ·  Esc = გაუქმება",
                Font = Fonts.Get(8.5f), ForeColor = Theme.TextSecondary, BackColor = Color.Transparent,
                Location = new Point(Pad, ContentY), Size = new Size(cardW, 18)
            };
            hint.MouseDown += Drag;
            Add(3, hint);

            int n = _workingCopy.Count;
            int cardY = ContentY + 26;
            int cardH = n * RowH + Math.Max(0, n - 1) * RowGap + 16;
            AddCard(3, cardY, cardH);
            int rowY = cardY + 8;
            foreach (var b in _workingCopy)
            {
                var row = new HotkeyRow(b) { Location = new Point(ix, rowY), Size = new Size(innerW, RowH) };
                _rows.Add(row);
                Add(3, row);
                rowY += RowH + RowGap;
            }
        }

        // ---- ქვედა ღილაკები ----
        int footerY = ContentY + ContentH + 16;
        _btnReset = new GlassButton
        {
            Caption = "ნაგულისხმები", Icon = "", CornerRadius = 14,
            Location = new Point(Pad, footerY), Size = new Size(148, FooterH)
        };
        _btnReset.Click += (s, e) =>
        {
            var defs = HotkeyManager.Default();
            for (int i = 0; i < _workingCopy.Count && i < defs.Count; i++)
            {
                _workingCopy[i].Modifiers = defs[i].Modifiers;
                _workingCopy[i].VKey      = defs[i].VKey;
            }
            foreach (var r in _rows) r.RefreshLabel();
        };

        var btnSave = new GlassButton
        {
            Caption = "შენახვა", Icon = "save", CornerRadius = 14, Accent = Theme.ActiveBlue,
            Location = new Point(W - Pad - 128, footerY), Size = new Size(128, FooterH)
        };
        btnSave.Click += (s, e) => SaveAndClose();

        Controls.AddRange(new Control[] { lblTitle, btnClose, _tabs, _btnReset, btnSave });
        SetTab(0);
    }

    // ---- ჩანართის გადართვა ----
    private void SetTab(int idx)
    {
        _tab = idx;
        for (int i = 0; i < TabCount; i++)
            foreach (var c in _tabCtrls[i]) c.Visible = (i == idx);
        _btnReset.Visible = idx == 3;
        Invalidate();
    }

    // ---- შენახვა ----
    private void SaveAndClose()
    {
        if (HotkeyManager.HasDuplicates(_workingCopy))
        {
            MessageBox.Show(this, "ერთი და იგივე კლავიში ორ ქმედებას აქვს მიბმული. შეცვალე ერთ-ერთი.",
                "Super Recorder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _tabs.SelectedIndex = 3;
            return;
        }
        for (int i = 0; i < _hm.Bindings.Count && i < _workingCopy.Count; i++)
        {
            _hm.Bindings[i].Modifiers = _workingCopy[i].Modifiers;
            _hm.Bindings[i].VKey      = _workingCopy[i].VKey;
        }
        _hm.Save();

        _settings.SavePath         = _savePath;
        _settings.AskFileName      = _swAsk.Active;
        _settings.ShowViewer       = _swViewer.Active;
        _settings.PlaySounds       = _swSounds.Active;
        _settings.CountdownSeconds = CountdownValues[Math.Clamp(_segCountdown.SelectedIndex, 0, CountdownValues.Length - 1)];
        _settings.Fps              = FpsValues[Math.Clamp(_segFps.SelectedIndex, 0, FpsValues.Length - 1)];
        _settings.Quality          = _segQuality.SelectedIndex;
        _settings.ShowCursor       = _swCursor.Active;
        _settings.ClickHighlight   = _swClicks.Active;
        _settings.HardwareEncoding = _swHw.Active;
        _settings.MicDeviceId      = _selMic.Selected?.DeviceName ?? "";
        _settings.SpeakerDeviceId  = _selSpk.Selected?.DeviceName ?? "";
        _settings.Save();

        HotkeysChanged?.Invoke();
        Close();
    }

    // ---- UI helper-ები ----
    private void Add(int tab, Control c)
    {
        _tabCtrls[tab].Add(c);
        Controls.Add(c);
        c.Visible = false;
    }

    private void AddCard(int tab, int y, int h) =>
        _tabCards[tab].Add(new Rectangle(Pad, y, W - Pad * 2, h));

    private void Sep(int tab, int y) => _tabSeps[tab].Add(y);

    private Label Caption(string text, int x, int y, int w)
    {
        var l = new Label
        {
            Text = text, Font = Fonts.Get(9.5f, FontStyle.Bold),
            ForeColor = Theme.TextSecondary, BackColor = Color.Transparent,
            Location = new Point(x, y), Size = new Size(w, 22)
        };
        l.MouseDown += Drag;
        return l;
    }

    private SwitchRow Switch(int tab, string caption, string hint, bool value, int x, int y, int w)
    {
        var sw = new SwitchRow
        {
            Caption = caption, Hint = hint, Active = value,
            Location = new Point(x, y), Size = new Size(w, Row - 4)
        };
        Add(tab, sw);
        return sw;
    }

    private SegmentedControl SegRow(int tab, string caption, string[] items, int selected,
                                    int x, int y, int w, int segW)
    {
        var lbl = new Label
        {
            Text = caption, Font = Fonts.Get(10f), ForeColor = Theme.TextPrimary,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft,
            Location = new Point(x, y), Size = new Size(w - segW - 12, Row - 4)
        };
        lbl.MouseDown += Drag;
        var seg = new SegmentedControl
        {
            Items = items, Location = new Point(x + w - segW, y + (Row - 4 - 34) / 2), Size = new Size(segW, 34)
        };
        seg.SelectedIndex = selected;
        Add(tab, lbl); Add(tab, seg);
        return seg;
    }

    private SourceSelector DeviceRow(int tab, string caption, bool input, string currentId, int x, int y, int w)
    {
        const int SelW = 262;
        var lbl = new Label
        {
            Text = caption, Font = Fonts.Get(10f), ForeColor = Theme.TextPrimary,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft,
            Location = new Point(x, y), Size = new Size(w - SelW - 12, 52)
        };
        lbl.MouseDown += Drag;

        var items = new List<CaptureSourceItem>
        {
            new() { Name = "სისტემის ნაგულისხმევი", DeviceName = "", NoIcon = true }
        };
        foreach (var (name, id) in RecorderService.GetAudioDevices(input))
            items.Add(new CaptureSourceItem { Name = name, DeviceName = id, NoIcon = true });

        var sel = new SourceSelector { Location = new Point(x + w - SelW, y + 10), Size = new Size(SelW, 32) };
        sel.SetItems(items);
        int idx = string.IsNullOrEmpty(currentId) ? 0 : items.FindIndex(i => i.DeviceName == currentId);
        sel.SelectIndex(idx < 0 ? 0 : idx);

        Add(tab, lbl); Add(tab, sel);
        return sel;
    }

    private void Drag(object? s, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Native.Drag(Handle);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), R);
        Region = new Region(p);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Glass.Surface(e.Graphics, new Rectangle(0, 0, Width, Height), R);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var c in _tabCards[_tab])
        {
            using var path = Draw.RoundedPath(c, 14);
            using (var fill = new SolidBrush(Color.FromArgb(12, 255, 255, 255))) g.FillPath(fill, path);
            using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
        }
        using var sep = new Pen(Theme.Hairline, 1f);
        foreach (int y in _tabSeps[_tab])
            g.DrawLine(sep, Pad + InPad, y, Width - Pad - InPad, y);
    }

    private static string TrimPath(string p) =>
        p.Length > 46 ? "..." + p.Substring(p.Length - 43) : p;
}

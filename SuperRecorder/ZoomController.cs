using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// ============================================================
// გადიდება ჩაწერისას. ვიდეოში ეკრანის ნაწილი მთელ კადრს ივსებს; მასწავლებლის ეკრანი
// არ იცვლება — ის ლურჯი ჩარჩოთი ხედავს, რა მოხვდება ვიდეოში. ჩარჩო მაუსს მიჰყვება.
// რესეტით: Alt+Z ჩართვა / გამორთვა · Alt+= და Alt+- გადიდების დონე (იცვლება სეთინგებში)
// ============================================================
public sealed class ZoomController : NativeWindow, IDisposable
{
    private const int IdToggle = 0x5E80, IdIn = 0x5E81, IdOut = 0x5E82, IdInPad = 0x5E83, IdOutPad = 0x5E84;
    private const float Border = 3, Margin = 3;
    private static readonly float[] Levels = { 1.5f, 2f, 2.5f, 3f, 4f };

    private readonly Func<Rectangle, bool> _apply;
    private readonly Func<Point> _cursor;
    private readonly Rectangle _area;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly List<int> _hotkeys = new();
    private readonly Form[] _frame = new Form[4];

    private int _level = 1;                  // Levels[1] = 2x
    private bool _on, _disposed;
    private RectangleF _view;                // რაც ახლა ჩანს ვიდეოში (გლუვად მოძრაობს)
    private PointF _center;                  // საითკენ მიდის ხედი
    private Rectangle _applied;

    public bool Active => _on;
    public float Level => Levels[_level];
    public Rectangle View => _applied;
    public event Action? Changed;

    /// <summary>წარწერა პანელისთვის; ცარიელი, თუ კლავიში მინიჭებული არ აქვს.</summary>
    public string ToggleKey { get; private set; } = "";
    public string LevelKeys { get; private set; } = "";

    public ZoomController(Rectangle area, Func<Rectangle, bool> apply, Func<Point>? cursor = null,
                          List<HotkeyBinding>? keys = null)
    {
        keys ??= HotkeyManager.DefaultTools();
        _area = area;
        _apply = apply;
        _cursor = cursor ?? (() => Cursor.Position);
        _view = area;
        _applied = area;
        _timer.Tick += (_, _) => Step();

        CreateHandle(new CreateParams());
        string Register(int id, int padId, string actionId)
        {
            var b = keys.Find(k => k.ActionId == actionId);
            if (b == null || b.VKey == 0) return "";
            Add(id, b.Modifiers, (Keys)b.VKey);
            // "=" და "-" ციფრების ბლოკზეც იმუშავებს
            if (padId != 0 && b.VKey == (int)Keys.Oemplus) Add(padId, b.Modifiers, Keys.Add);
            if (padId != 0 && b.VKey == (int)Keys.OemMinus) Add(padId, b.Modifiers, Keys.Subtract);
            return HotkeyManager.FormatKey(b.Modifiers, b.VKey);
        }
        void Add(int id, uint mods, Keys key)
        {
            if (Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, (uint)key)) _hotkeys.Add(id);
            else AppLog.Write("ZoomController",
                              new InvalidOperationException($"{HotkeyManager.FormatKey(mods, (int)key)} დაკავებულია"));
        }
        ToggleKey = Register(IdToggle, 0, HotkeyManager.ZOOM_TOGGLE);
        string more = Register(IdIn, IdInPad, HotkeyManager.ZOOM_IN);
        string less = Register(IdOut, IdOutPad, HotkeyManager.ZOOM_OUT);
        LevelKeys = string.Join("   ", new[] { more, less }.Where(s => s.Length > 0));
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY)
        {
            switch (m.WParam.ToInt32())
            {
                case IdToggle: Toggle(); return;
                case IdIn: case IdInPad: ChangeLevel(+1); return;
                case IdOut: case IdOutPad: ChangeLevel(-1); return;
            }
        }
        base.WndProc(ref m);
    }

    public void Toggle()
    {
        if (_disposed) return;
        _on = !_on;
        if (_on) _center = Clamp(_cursor());
        _timer.Start();
        Changed?.Invoke();
    }

    public void ChangeLevel(int step)
    {
        if (!_on) { if (step > 0) Toggle(); return; }
        int next = Math.Clamp(_level + step, 0, Levels.Length - 1);
        if (next == _level) return;
        _level = next;
        _timer.Start();
        Changed?.Invoke();
    }

    private PointF Clamp(PointF p) => new(Math.Clamp(p.X, _area.Left, _area.Right), Math.Clamp(p.Y, _area.Top, _area.Bottom));

    // მითითებული ცენტრის გარშემო ხედი, არის საზღვრებში
    private RectangleF ViewAround(PointF center, float zoom)
    {
        float w = _area.Width / zoom, h = _area.Height / zoom;
        return new RectangleF(Math.Clamp(center.X - w / 2, _area.Left, _area.Right - w),
                              Math.Clamp(center.Y - h / 2, _area.Top, _area.Bottom - h), w, h);
    }

    private void Step()
    {
        if (_disposed) return;
        if (_on)
        {
            // ხედი იძვრის მხოლოდ მაშინ, როცა მაუსი კიდეს უახლოვდება — ვიდეო აღარ "ირწევა"
            var target = ViewAround(_center, Level);
            var mouse = _cursor();
            if (_area.Contains(mouse))
            {
                float freeW = target.Width * 0.28f, freeH = target.Height * 0.28f;
                float cx = target.X + target.Width / 2, cy = target.Y + target.Height / 2;
                if (mouse.X > cx + freeW) cx = mouse.X - freeW;
                else if (mouse.X < cx - freeW) cx = mouse.X + freeW;
                if (mouse.Y > cy + freeH) cy = mouse.Y - freeH;
                else if (mouse.Y < cy - freeH) cy = mouse.Y + freeH;
                _center = new PointF(cx, cy);
            }
        }

        RectangleF goal = _on ? ViewAround(_center, Level) : _area;
        static float Ease(float from, float to) => Math.Abs(to - from) < 1.2f ? to : from + (to - from) * 0.22f;
        _view = RectangleF.FromLTRB(Ease(_view.Left, goal.Left), Ease(_view.Top, goal.Top),
                                    Ease(_view.Right, goal.Right), Ease(_view.Bottom, goal.Bottom));

        var next = Rectangle.Round(_view);
        next.Width &= ~1; next.Height &= ~1;
        next.Intersect(_area);
        if (next != _applied && _apply(next)) { _applied = next; ShowFrame(); }

        if (!_on && _view == (RectangleF)_area) { _timer.Stop(); HideFrame(); }
    }

    // ---- ჩარჩო: ოთხი თხელი ზოლი ნაჩვენები არის გარეთ ----
    private void ShowFrame()
    {
        if (_applied.Width >= _area.Width - 4) { HideFrame(); return; }
        var r = _applied;
        int b = Dpi.S((int)Border), g = Dpi.S((int)Margin), o = b + g;
        var sides = new[]
        {
            new Rectangle(r.Left - o, r.Top - o, r.Width + o * 2, b),
            new Rectangle(r.Left - o, r.Bottom + g, r.Width + o * 2, b),
            new Rectangle(r.Left - o, r.Top - g, b, r.Height + g * 2),
            new Rectangle(r.Right + g, r.Top - g, b, r.Height + g * 2),
        };
        for (int i = 0; i < 4; i++)
        {
            _frame[i] ??= new FrameStrip();
            _frame[i].Bounds = sides[i];
            if (!_frame[i].Visible) _frame[i].Show();
        }
    }

    private void HideFrame()
    {
        foreach (var f in _frame) f?.Hide();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Dispose();
        foreach (int id in _hotkeys) Native.UnregisterHotKey(Handle, id);
        _hotkeys.Clear();
        for (int i = 0; i < 4; i++) { _frame[i]?.Dispose(); _frame[i] = null!; }
        DestroyHandle();
    }

    private sealed class FrameStrip : Form
    {
        public FrameStrip()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.ActiveBlue;
            MinimumSize = Size.Empty;
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            // NOACTIVATE | TOOLWINDOW | LAYERED | TRANSPARENT (მაუსი გაივლის)
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000 | 0x20; return cp; }
        }
        // Windows ვიწრო ფანჯარას სიგანეს უზრდის — ზუსტ ზომას ვაიძულებთ
        protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
        {
            base.SetBoundsCore(x, y, width, height, specified);
            if (IsHandleCreated) SetWindowPos(Handle, IntPtr.Zero, x, y, width, height, 0x0004 | 0x0010);
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle, 0, 255, 2);
            Native.ExcludeFromCapture(Handle);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}

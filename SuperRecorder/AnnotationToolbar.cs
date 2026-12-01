using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// ============================================================
// ხელსაწყოების ვერტიკალური პანელი ჩაწერისას.
// ჩაწერიდან გამორიცხულია: მასწავლებელი ხედავს, ვიდეოში არ ჩანს.
// ============================================================
public class AnnotationToolbar : Form
{
    private const int PanelW = 96, Pad = 8, Cell = 40, Dot = 26, HeadH = 26, LabelH = 24, HintH = 46, Gap = 10;
    private const int TopH = HeadH + LabelH;   // გადასათრევი ზოლი + "Esc" წარწერა

    private sealed class Item
    {
        public Rectangle R;
        public string Hint = "";
        public Action Click = () => { };
        public Action<Graphics, Rectangle, bool> Paint = (_, _, _) => { };
    }

    private static readonly (Color Color, string Name)[] Colors =
    {
        (Color.FromArgb(242, 69, 77), "წითელი"),  (Color.FromArgb(255, 204, 0), "ყვითელი"),
        (Color.FromArgb(52, 199, 89), "მწვანე"),   (Color.FromArgb(59, 130, 246), "ლურჯი"),
        (Color.White, "თეთრი"),                     (Color.FromArgb(20, 20, 24), "შავი"),
    };

    private readonly AnnotationOverlay _overlay;
    private readonly ZoomController? _zoom;
    private readonly List<Item> _items = new();
    private Item? _hover;
    private bool _collapsed;

    public AnnotationToolbar(AnnotationOverlay overlay, Rectangle area, ZoomController? zoom = null)
    {
        _overlay = overlay;
        _zoom = zoom;
        if (_zoom != null) _zoom.Changed += Invalidate;
        _overlay.StateChanged += Invalidate;     // Esc-ით შეცვლაც პანელზე აისახოს
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ShowInTaskbar   = false;
        TopMost         = true;
        BackColor       = Theme.ChromeTop;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer, true);
        BuildItems();

        // არის მარცხენა კიდე, ვერტიკალურად შუაში — ეკრანის საზღვრებში
        var wa = Screen.FromRectangle(area).WorkingArea;
        Location = new Point(Math.Clamp(area.Left + 12, wa.Left, Math.Max(wa.Left, wa.Right - Width)),
                             Math.Clamp(area.Top + (area.Height - Height) / 2, wa.Top, Math.Max(wa.Top, wa.Bottom - Height)));
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080; return cp; }  // NOACTIVATE | TOOLWINDOW
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyShape();
        Native.ExcludeFromCapture(Handle);
    }

    private void ApplyShape()
    {
        using var path = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), Dpi.S(16));
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    private void BuildItems()
    {
        _items.Clear();
        int y = TopH;

        // ხელსაწყოები — 2 სვეტად; ჩაკეცილ მდგომარეობაში მხოლოდ კურსორი და ფანქარი
        // მინიშნება: სახელი, სეთინგებში მინიჭებული კლავიში და (თუ აქვს) დამატებითი ხერხი
        string Tip(string name, string actionId, string extra = "")
        {
            string key = _overlay.KeyText(actionId), wrapped = WrapKey(key);
            if (wrapped != key) extra = "";            // ორსტრიქონიან კლავიშთან მესამე აღარ ეტევა
            return string.Join("\n", new[] { name, wrapped, extra }.Where(s => s.Length > 0));
        }

        var tools = new (DrawTool Tool, string Icon, string Hint)[]
        {
            (DrawTool.Pointer, "cursor",  "კურსორი\n(Esc)"),
            (DrawTool.Pen,     "pen",     Tip("ფანქარი",    HotkeyManager.TOOL_PEN)),
            (DrawTool.Marker,  "marker",  Tip("მარკერი",    HotkeyManager.TOOL_MARKER)),
            (DrawTool.Laser,   "laser",   Tip("ლაზერი",     HotkeyManager.TOOL_LASER)),
            (DrawTool.Line,    "line",    Tip("ხაზი",       HotkeyManager.TOOL_LINE,    "Shift: სწორი")),
            (DrawTool.Arrow,   "arrow",   Tip("ისარი",      HotkeyManager.TOOL_ARROW,   "Shift: სწორი")),
            (DrawTool.Rect,    "rect",    Tip("ოთხკუთხედი", HotkeyManager.TOOL_RECT,    "Shift: კვადრატი")),
            (DrawTool.Ellipse, "ellipse", Tip("ოვალი",      HotkeyManager.TOOL_ELLIPSE, "Shift: წრე")),
            (DrawTool.Text,    "text",    Tip("ტექსტი",     HotkeyManager.TOOL_TEXT,    "Enter: ჩასმა")),
            (DrawTool.Number,  "number",  Tip("ნომერი",     HotkeyManager.TOOL_NUMBER)),
            (DrawTool.Eraser,  "eraser",  Tip("საშლელი",    HotkeyManager.TOOL_ERASER)),
        };
        int toolCount = _collapsed ? 2 : tools.Length;
        for (int i = 0; i < toolCount; i++)
        {
            var t = tools[i];
            _items.Add(new Item
            {
                R = new Rectangle(Pad + (i % 2) * Cell, y + (i / 2) * Cell, Cell, Cell),
                Hint = t.Hint,
                Click = () => _overlay.Tool = t.Tool,
                Paint = (g, r, hover) => PaintButton(g, r, hover, _overlay.Tool == t.Tool, t.Icon)
            });
        }
        y += (toolCount + 1) / 2 * Cell;

        if (!_collapsed)
        {
            y += Gap;
            for (int i = 0; i < Colors.Length; i++)
            {
                var c = Colors[i];
                _items.Add(new Item
                {
                    R = new Rectangle(Pad + (i % 3) * Dot + 1, y + (i / 3) * Dot, Dot, Dot),
                    Hint = c.Name,
                    Click = () => _overlay.PenColor = c.Color,
                    Paint = (g, r, hover) =>
                    {
                        using var fill = new SolidBrush(c.Color);
                        var dot = Rectangle.Inflate(r, hover ? -4 : -5, hover ? -4 : -5);
                        g.FillEllipse(fill, dot);
                        using var edge = new Pen(Theme.Ink(80), 1f);
                        g.DrawEllipse(edge, dot);
                        if (_overlay.PenColor == c.Color)
                        {
                            using var ring = new Pen(Theme.Light ? Theme.TextPrimary : Color.White, 2f);
                            g.DrawEllipse(ring, Rectangle.Inflate(r, -2, -2));
                        }
                    }
                });
            }
            y += 2 * Dot + Gap;

            string[] sizes = { "თხელი", "საშუალო", "სქელი" };
            for (int i = 0; i < 3; i++)
            {
                int level = i;
                _items.Add(new Item
                {
                    R = new Rectangle(Pad + i * Dot + 1, y, Dot, Dot),
                    Hint = sizes[i],
                    Click = () => _overlay.Thickness = level,
                    Paint = (g, r, hover) =>
                    {
                        if (_overlay.Thickness == level || hover)
                        {
                            using var back = new SolidBrush(Color.FromArgb(_overlay.Thickness == level ? 60 : 24, Theme.ActiveBlue));
                            g.FillEllipse(back, r);
                        }
                        int d = 5 + level * 5;
                        using var fill = new SolidBrush(Theme.TextPrimary);
                        g.FillEllipse(fill, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
                    }
                });
            }
            y += Dot + Gap;

            AddAction(0, y, "undo",  Tip("უკან დაბრუნება", HotkeyManager.TOOL_UNDO), () => _overlay.Undo());
            AddAction(1, y, "trash", Tip("ყველას წაშლა", HotkeyManager.TOOL_CLEAR), () => _overlay.ClearAll());
            y += Cell;
            _items.Add(new Item
            {
                R = new Rectangle(Pad, y, Cell * 2, Cell),
                Hint = "ეკრანი → თეთრი → შავი",
                Click = CycleBoard,
                Paint = (g, r, hover) =>
                {
                    PaintBack(g, r, hover, _overlay.Background != BoardMode.None);
                    var fore = _overlay.Background != BoardMode.None ? Color.White : Theme.TextPrimary;
                    ToolIcons.Paint(g, "board", new Rectangle(r.X + 8, r.Y + 10, 20, 20), fore);
                    Dpi.Text(g, "დაფა", Fonts.Get(8.5f), new Rectangle(r.X + 30, r.Y, r.Width - 32, r.Height),
                        fore, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                }
            });
            y += Cell;

            if (_zoom != null)
            {
                _items.Add(new Item
                {
                    R = new Rectangle(Pad, y, Cell * 2, Cell),
                    Hint = ZoomTip(_zoom),
                    Click = () => _zoom.Toggle(),
                    Paint = (g, r, hover) =>
                    {
                        PaintBack(g, r, hover, _zoom.Active);
                        var fore = _zoom.Active ? Color.White : Theme.TextPrimary;
                        ToolIcons.Paint(g, "zoom", new Rectangle(r.X + 8, r.Y + 10, 20, 20), fore);
                        string label = _zoom.Active ? $"{_zoom.Level:0.#}×" : "ლუპა";
                        Dpi.Text(g, label, Fonts.Get(8.5f), new Rectangle(r.X + 30, r.Y, r.Width - 32, r.Height),
                            fore, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                    }
                });
                y += Cell;
            }
        }

        // ქვედა ზოლი მინიშნებისთვის — ზომა hover-ზე არ იცვლება
        ClientSize = Dpi.Sz(PanelW, y + HintH);
        if (IsHandleCreated) ApplyShape();
        Invalidate();
    }

    // ვიწრო პანელზე გრძელი კომბინაცია ორ სტრიქონად იყოფა
    private const int KeyLine = 18;

    private static string WrapKey(string key) =>
        key.Length > KeyLine && key.LastIndexOf('+', key.Length - 2) is var cut and > 0
            ? key[..(cut + 1)] + "\n" + key[(cut + 1)..] : key;

    private static string ZoomTip(ZoomController zoom)
    {
        string key = WrapKey(zoom.ToggleKey);
        // დონის კლავიშები ერთ სტრიქონში; თუ არ ეტევა, სეთინგებში ჩანს
        string levels = key == zoom.ToggleKey && zoom.LevelKeys.Length <= KeyLine ? zoom.LevelKeys : "";
        return string.Join("\n", new[] { "ლუპა", key, levels }.Where(s => s.Length > 0));
    }

    private void AddAction(int column, int y, string icon, string hint, Action click) =>
        _items.Add(new Item
        {
            R = new Rectangle(Pad + column * Cell, y, Cell, Cell), Hint = hint, Click = click,
            Paint = (g, r, hover) => PaintButton(g, r, hover, false, icon)
        });

    private void CycleBoard()
    {
        _overlay.Background = (BoardMode)(((int)_overlay.Background + 1) % 3);
        if (_overlay.Background == BoardMode.None) return;
        // დაფაზე წერა იწყება ფანქრით; ფერი, რომელიც ფონზე არ ჩანს, იცვლება
        if (_overlay.Tool == DrawTool.Pointer) _overlay.Tool = DrawTool.Pen;
        if (_overlay.Background == BoardMode.White && _overlay.PenColor == Color.White)
            _overlay.PenColor = Colors[5].Color;
        if (_overlay.Background == BoardMode.Black && _overlay.PenColor == Colors[5].Color)
            _overlay.PenColor = Color.White;
    }

    private static void PaintBack(Graphics g, Rectangle r, bool hover, bool active)
    {
        if (!hover && !active) return;
        using var path = Draw.RoundedPath(Rectangle.Inflate(r, -2, -2), 10);
        using var fill = new SolidBrush(active ? Theme.ActiveBlue : Theme.Ink(26));
        g.FillPath(fill, path);
    }

    private static void PaintButton(Graphics g, Rectangle r, bool hover, bool active, string icon)
    {
        PaintBack(g, r, hover, active);
        ToolIcons.Paint(g, icon, Rectangle.Inflate(r, -10, -10), active ? Color.White : Theme.TextPrimary);
    }

    private Rectangle CollapseRect => new(PanelW - Pad - 20, 4, 20, 20);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        // სათაური — გადასათრევი ზოლი + ჩაკეცვა
        using (var grip = new SolidBrush(Theme.Ink(90)))
            for (int i = 0; i < 4; i++) g.FillEllipse(grip, 22 + i * 8, 12, 3, 3);
        var c = CollapseRect;
        using (var pen = new Pen(Theme.TextSecondary, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            int cx = c.X + c.Width / 2, cy = c.Y + c.Height / 2, dir = _collapsed ? 1 : -1;
            g.DrawLines(pen, new[] { new Point(cx - 5, cy - 3 * dir), new Point(cx, cy + 3 * dir), new Point(cx + 5, cy - 3 * dir) });
        }

        // "Esc = კურსორი" — ხატვის დროს გამოკვეთილი, რომ გამოსავალი მაშინვე ჩანდეს
        bool drawing = _overlay.Tool != DrawTool.Pointer || _overlay.Background != BoardMode.None;
        var label = new Rectangle(4, HeadH - 1, uw - 8, LabelH - 4);
        using (var path = Draw.RoundedPath(label, 8))
        using (var fill = new SolidBrush(drawing ? Color.FromArgb(255, 204, 0) : Theme.Ink(18)))
            g.FillPath(fill, path);
        Dpi.Text(g, "Esc = კურსორი", Fonts.Get(7.5f, FontStyle.Bold), label,
            drawing ? Color.FromArgb(20, 20, 24) : Theme.TextSecondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        foreach (var item in _items) item.Paint(g, item.R, item == _hover);

        // ⚠ მინიშნება პანელის შიგნით იხატება: ცალკე ფანჯარა (ჩაწერიდან დამალულიც)
        //   ვიდეოში შავ მართკუთხედად იწერებოდა
        var hintArea = new Rectangle(4, uh - HintH + 2, uw - 8, HintH - 8);
        using (var line = new Pen(Theme.Hairline, 1f))
            g.DrawLine(line, Pad, hintArea.Top - 1, uw - Pad, hintArea.Top - 1);
        if (_hover != null)
            Dpi.Text(g, _hover.Hint, Fonts.Get(7f), hintArea, Theme.TextPrimary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        using var border = Draw.RoundedPath(new Rectangle(0, 0, uw - 1, uh - 1), 16);
        using var hairline = new Pen(Theme.HairlineHi, 1f);
        g.DrawPath(hairline, border);
    }

    private Item? ItemAt(Point p) => _items.Find(i => i.R.Contains(p));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = Dpi.Logical(e.Location);
        var item = ItemAt(at);
        Cursor = item != null || CollapseRect.Contains(at) ? Cursors.Hand
               : at.Y < TopH ? Cursors.SizeAll : Cursors.Default;
        if (item == _hover) return;
        _hover = item;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null; Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var at = Dpi.Logical(e.Location);
        if (CollapseRect.Contains(at))
        {
            _collapsed = !_collapsed;
            _hover = null;
            BuildItems();
            return;
        }
        var item = ItemAt(at);
        if (item != null) { item.Click(); Invalidate(); }
        else if (at.Y < TopH) Native.Drag(Handle);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _overlay.StateChanged -= Invalidate;
            if (_zoom != null) _zoom.Changed -= Invalidate;
        }
        base.Dispose(disposing);
    }
}

// ============================================================
// ხატვის ხელსაწყოების ხატულები (24×24 ბადე)
// ============================================================
static class ToolIcons
{
    public static void Paint(Graphics g, string name, Rectangle r, Color color)
    {
        if (name is "pen" or "trash") { Draw.Glyph(g, name, r, color); return; }

        float u = Math.Min(r.Width, r.Height) / 24f;
        PointF P(float x, float y) => new(r.X + x * u, r.Y + y * u);
        using var pen = new Pen(color, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        void Lines(params float[] xy)
        {
            var points = new PointF[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = P(xy[i * 2], xy[i * 2 + 1]);
            g.DrawLines(pen, points);
        }

        switch (name)
        {
            case "cursor":
                Lines(5, 3, 19, 12, 13, 13.5f, 16.5f, 20, 13.5f, 21.5f, 10, 15, 5, 19, 5, 3);
                break;
            case "marker":
                Lines(8, 15, 15, 3, 21, 7, 14, 18, 8, 15);
                Lines(8, 15, 6, 19, 12, 19, 14, 18);
                Lines(3, 22.5f, 17, 22.5f);
                break;
            case "laser":
                g.FillEllipse(fill, r.X + 9 * u, r.Y + 9 * u, 6 * u, 6 * u);
                Lines(12, 2, 12, 5.5f); Lines(12, 18.5f, 12, 22); Lines(2, 12, 5.5f, 12); Lines(18.5f, 12, 22, 12);
                Lines(5, 5, 7.3f, 7.3f); Lines(16.7f, 16.7f, 19, 19); Lines(5, 19, 7.3f, 16.7f); Lines(16.7f, 7.3f, 19, 5);
                break;
            case "line":
                Lines(4, 20, 20, 4);
                break;
            case "arrow":
                Lines(4, 20, 20, 4);
                Lines(10, 4, 20, 4, 20, 14);
                break;
            case "rect":
                g.DrawRectangle(pen, r.X + 3 * u, r.Y + 5 * u, 18 * u, 14 * u);
                break;
            case "ellipse":
                g.DrawEllipse(pen, r.X + 2 * u, r.Y + 4 * u, 20 * u, 16 * u);
                break;
            case "text":
                Lines(4, 7, 4, 4, 20, 4, 20, 7); Lines(12, 4, 12, 20); Lines(8.5f, 20, 15.5f, 20);
                break;
            case "number":
            {
                g.DrawEllipse(pen, r.X + 2.5f * u, r.Y + 2.5f * u, 19 * u, 19 * u);
                Lines(9.5f, 9.5f, 12.5f, 7.5f, 12.5f, 16.5f);
                break;
            }
            case "eraser":
                Lines(9, 20, 3, 14, 14, 3, 21, 10, 11, 20, 9, 20);
                Lines(8, 9, 15, 16); Lines(11, 20, 21, 20);
                break;
            case "undo":
                Lines(9, 4, 4, 9, 9, 14);
                g.DrawBezier(pen, P(4, 9), P(18, 9), P(21, 12), P(19, 20));
                break;
            case "zoom":
                g.DrawEllipse(pen, r.X + 3 * u, r.Y + 3 * u, 13 * u, 13 * u);
                Lines(14.5f, 14.5f, 21, 21); Lines(6.5f, 9.5f, 12.5f, 9.5f); Lines(9.5f, 6.5f, 9.5f, 12.5f);
                break;
            case "board":
                g.DrawRectangle(pen, r.X + 2 * u, r.Y + 3 * u, 20 * u, 13 * u);
                Lines(12, 16, 7, 21.5f); Lines(12, 16, 17, 21.5f);
                break;
        }
    }
}

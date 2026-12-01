using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public enum DrawTool { Pointer, Pen, Marker, Laser, Line, Arrow, Rect, Ellipse, Text, Number, Eraser }
public enum BoardMode { None, White, Black }

// ============================================================
// ნახატის ელემენტები
// ============================================================
public abstract class Shape
{
    public Color Color;
    public float Width;
    public abstract void Draw(Graphics g);
    public abstract Rectangle Bounds { get; }
    public abstract bool Hit(Point p, float tolerance);

    protected Pen MakePen(float width) =>
        new(Color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    protected static Rectangle Around(RectangleF r, float pad)
    {
        r.Inflate(pad, pad);
        return Rectangle.FromLTRB((int)Math.Floor(r.Left), (int)Math.Floor(r.Top),
                                  (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom));
    }

    protected bool HitOutline(GraphicsPath path, Point p, float tolerance)
    {
        using var pen = new Pen(Color.Black, Width + tolerance * 2);
        return path.IsOutlineVisible(p, pen);
    }
}

/// <summary>ფანქარი და მარკერი (მარკერი — ნახევრად გამჭვირვალე ფერით).</summary>
public sealed class StrokeShape : Shape
{
    public readonly List<Point> Points = new();
    private int _l = int.MaxValue, _t = int.MaxValue, _r = int.MinValue, _b = int.MinValue;

    public void Add(Point p)
    {
        Points.Add(p);
        _l = Math.Min(_l, p.X); _t = Math.Min(_t, p.Y); _r = Math.Max(_r, p.X); _b = Math.Max(_b, p.Y);
    }

    private GraphicsPath Path()
    {
        var path = new GraphicsPath();
        if (Points.Count == 1) path.AddLine(Points[0], new Point(Points[0].X + 1, Points[0].Y));
        else path.AddLines(Points.ToArray());
        return path;
    }

    // მთლიანი ხაზი ერთ path-ად იხატება — გამჭვირვალე მარკერი თავის თავზე არ მუქდება
    public override void Draw(Graphics g)
    {
        if (Points.Count == 0) return;
        using var path = Path();
        using var pen = MakePen(Width);
        g.DrawPath(pen, path);
    }

    public override Rectangle Bounds => Points.Count == 0
        ? Rectangle.Empty : Around(RectangleF.FromLTRB(_l, _t, _r, _b), Width + 2);

    public override bool Hit(Point p, float tolerance)
    {
        if (Points.Count == 0) return false;
        using var path = Path();
        return HitOutline(path, p, tolerance);
    }
}

/// <summary>ხაზი, ისარი, მართკუთხედი, ოვალი — ორი წერტილით.</summary>
public sealed class FigureShape : Shape
{
    public DrawTool Kind;
    public Point A, B;

    private Rectangle Box => Rectangle.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y),
                                                Math.Max(A.X, B.X), Math.Max(A.Y, B.Y));
    private float HeadLength => 12 + Width * 2.6f;

    public override void Draw(Graphics g)
    {
        using var pen = MakePen(Width);
        switch (Kind)
        {
            case DrawTool.Rect:    g.DrawRectangle(pen, Box); break;
            case DrawTool.Ellipse: g.DrawEllipse(pen, Box); break;
            case DrawTool.Line:    g.DrawLine(pen, A, B); break;
            case DrawTool.Arrow:
            {
                float dx = B.X - A.X, dy = B.Y - A.Y;
                float len = MathF.Sqrt(dx * dx + dy * dy);
                if (len < 1) break;
                float ux = dx / len, uy = dy / len;
                float head = Math.Min(HeadLength, len), half = head * 0.55f;
                var baseCenter = new PointF(B.X - ux * head, B.Y - uy * head);
                g.DrawLine(pen, A, new PointF(B.X - ux * head * 0.8f, B.Y - uy * head * 0.8f));
                using var fill = new SolidBrush(Color);
                g.FillPolygon(fill, new[]
                {
                    new PointF(B.X, B.Y),
                    new PointF(baseCenter.X - uy * half, baseCenter.Y + ux * half),
                    new PointF(baseCenter.X + uy * half, baseCenter.Y - ux * half)
                });
                break;
            }
        }
    }

    public override Rectangle Bounds => Around(Box, Width + (Kind == DrawTool.Arrow ? HeadLength : 2));

    public override bool Hit(Point p, float tolerance)
    {
        using var path = new GraphicsPath();
        if (Kind == DrawTool.Rect) path.AddRectangle(Box);
        else if (Kind == DrawTool.Ellipse) path.AddEllipse(Box);
        else path.AddLine(A, B);
        return HitOutline(path, p, tolerance);
    }
}

public sealed class TextShape : Shape
{
    public Point At;
    public string Text = "";
    private SizeF _size;

    // Width აქ შრიფტის ზომაა პიქსელებში
    private Font MakeFont() => new("Segoe UI", Width, FontStyle.Bold, GraphicsUnit.Pixel);

    public override void Draw(Graphics g)
    {
        using var font = MakeFont();
        _size = g.MeasureString(Text, font);
        var old = g.TextRenderingHint;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        // თხელი კონტრასტული ჩრდილი — ტექსტი ნებისმიერ ფონზე იკითხება
        using (var shadow = new SolidBrush(Color.GetBrightness() > 0.35f
                   ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255)))
            g.DrawString(Text, font, shadow, At.X + 2, At.Y + 2);
        using (var brush = new SolidBrush(Color)) g.DrawString(Text, font, brush, At);
        g.TextRenderingHint = old;
    }

    public override Rectangle Bounds => Around(new RectangleF(At, _size), 6);
    public override bool Hit(Point p, float tolerance) => Bounds.Contains(p);
}

/// <summary>დანომრილი ნიშანი — ნაბიჯების საჩვენებლად (1, 2, 3…).</summary>
public sealed class NumberShape : Shape
{
    public Point At;          // წრის ცენტრი
    public int Number;

    // Width აქ წრის დიამეტრია პიქსელებში
    private RectangleF Circle => new(At.X - Width / 2f, At.Y - Width / 2f, Width, Width);

    public override void Draw(Graphics g)
    {
        var circle = Circle;
        var shadowAt = circle; shadowAt.Offset(2, 3);
        using (var shadow = new SolidBrush(Color.FromArgb(80, 0, 0, 0))) g.FillEllipse(shadow, shadowAt);
        using (var fill = new SolidBrush(Color)) g.FillEllipse(fill, circle);
        Color fore = Color.GetBrightness() > 0.55f && Color.G > 150 ? Color.FromArgb(20, 20, 24) : Color.White;
        using (var edge = new Pen(fore, Math.Max(2f, Width * 0.06f))) g.DrawEllipse(edge, circle);

        var old = g.TextRenderingHint;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float size = Width * (Number > 99 ? 0.38f : Number > 9 ? 0.48f : 0.58f);
        using (var font = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(fore))
        using (var format = new StringFormat(StringFormat.GenericTypographic)
               { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(Number.ToString(), font, brush, circle, format);
        g.TextRenderingHint = old;
    }

    public override Rectangle Bounds => Around(Circle, 7);
    public override bool Hit(Point p, float tolerance) => Bounds.Contains(p);
}

// ============================================================
// ნახატის მოდელი: ელემენტები + "უკან დაბრუნება"
// ============================================================
public class DrawingBoard
{
    private readonly List<Shape> _shapes = new();
    private readonly Stack<Action> _undo = new();

    public IReadOnlyList<Shape> Shapes => _shapes;

    /// <summary>შემდეგი ნომერი: ეკრანზე დარჩენილთაგან უდიდესს მიმატებული ერთი — გასუფთავების შემდეგ ისევ 1.</summary>
    public int NextNumber => _shapes.OfType<NumberShape>().Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;

    public void Add(Shape shape)
    {
        _shapes.Add(shape);
        _undo.Push(() => _shapes.Remove(shape));
    }

    /// <summary>შლის წერტილზე მყოფ ზედა ელემენტს.</summary>
    public Shape? EraseAt(Point p, float tolerance)
    {
        for (int i = _shapes.Count - 1; i >= 0; i--)
        {
            if (!_shapes[i].Hit(p, tolerance)) continue;
            var shape = _shapes[i]; int index = i;
            _shapes.RemoveAt(i);
            _undo.Push(() => _shapes.Insert(Math.Min(index, _shapes.Count), shape));
            return shape;
        }
        return null;
    }

    public void Clear()
    {
        if (_shapes.Count == 0) return;
        var copy = _shapes.ToArray();
        _shapes.Clear();
        _undo.Push(() => _shapes.InsertRange(0, copy));
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        _undo.Pop()();
        return true;
    }
}

// ============================================================
// გამჭვირვალე ფანჯარა ჩასაწერ არეზე (per-pixel alpha).
// ⚠ განზრახ არ არის გამორიცხული ჩაწერიდან — ნახატები ვიდეოში ჩანს.
// "კურსორის" რეჟიმში მაუსი გაჰყვება ქვემოთ მდებარე აპებს.
// ============================================================
public class AnnotationOverlay : Form
{
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80,
                      WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000, GWL_EXSTYLE = -20;
    private const int LaserLifeMs = 450;

    private readonly Rectangle _area;
    private readonly DrawingBoard _board = new();

    // _base — ფონი + დასრულებული ელემენტები; _frame — რაც ეკრანზე ჩანს (DIB)
    private Bitmap _base = null!, _frame = null!;
    private IntPtr _memDc, _dib, _oldBitmap;

    private DrawTool _tool = DrawTool.Pointer;
    private BoardMode _boardMode = BoardMode.None;
    private Shape? _active;
    private Rectangle _activeBounds;
    private readonly List<(Point P, long T)> _laser = new();
    private Rectangle _laserBounds;
    private readonly System.Windows.Forms.Timer _laserTimer = new() { Interval = 25 };
    private TextEntry? _entry;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color PenColor { get; set; } = Color.FromArgb(242, 69, 77);
    /// <summary>0 თხელი · 1 საშუალო · 2 სქელი</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Thickness { get; set; } = 1;

    public DrawingBoard Board => _board;

    /// <summary>ხელსაწყო ან დაფა შეიცვალა (პანელმა თავი უნდა გადახატოს).</summary>
    public event Action? StateChanged;

    // Esc გლობალურ კლავიშად მხოლოდ ხატვის რეჟიმში რეგისტრირდება — კურსორის რეჟიმში
    // ის ისევ ჩვეულებრივ მუშაობს სხვა პროგრამებში. (ფანჯარა ფოკუსს არ იღებს,
    // ამიტომ ჩვეულებრივი KeyDown აქ არ მოვა.)
    private const int EscHotkeyId = 0x5E5C;
    private bool _escRegistered;

    // ხელსაწყოების კლავიშები მუშაობს, სანამ ხელსაწყოები გახსნილია (ნებისმიერი პროგრამიდან).
    // კომბინაციები იცვლება სეთინგებში (HotkeyManager.Tools).
    private const int ToolHotkeyId = 0x5E60;
    private static readonly Dictionary<string, Action<AnnotationOverlay>> ToolActions = new()
    {
        [HotkeyManager.TOOL_PEN]     = o => o.Tool = DrawTool.Pen,
        [HotkeyManager.TOOL_MARKER]  = o => o.Tool = DrawTool.Marker,
        [HotkeyManager.TOOL_LASER]   = o => o.Tool = DrawTool.Laser,
        [HotkeyManager.TOOL_LINE]    = o => o.Tool = DrawTool.Line,
        [HotkeyManager.TOOL_ARROW]   = o => o.Tool = DrawTool.Arrow,
        [HotkeyManager.TOOL_RECT]    = o => o.Tool = DrawTool.Rect,
        [HotkeyManager.TOOL_ELLIPSE] = o => o.Tool = DrawTool.Ellipse,
        [HotkeyManager.TOOL_TEXT]    = o => o.Tool = DrawTool.Text,
        [HotkeyManager.TOOL_NUMBER]  = o => o.Tool = DrawTool.Number,
        [HotkeyManager.TOOL_ERASER]  = o => o.Tool = DrawTool.Eraser,
        [HotkeyManager.TOOL_UNDO]    = o => o.Undo(),
        [HotkeyManager.TOOL_CLEAR]   = o => o.ClearAll(),
    };
    private readonly List<HotkeyBinding> _keys;
    private readonly Dictionary<int, Action<AnnotationOverlay>> _toolHotkeys = new();

    /// <summary>კლავიშები, რომლებიც სხვა პროგრამას ჰქონდა დაკავებული.</summary>
    public int FailedShortcuts { get; private set; }

    /// <summary>ქმედების კლავიში წარწერისთვის; ცარიელი, თუ მინიჭებული არ აქვს.</summary>
    public string KeyText(string actionId)
    {
        var b = _keys.Find(k => k.ActionId == actionId);
        return b == null || b.VKey == 0 ? "" : HotkeyManager.FormatKey(b.Modifiers, b.VKey);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FailedShortcuts = 0;
        int id = ToolHotkeyId;
        foreach (var b in _keys)
        {
            if (b.VKey == 0 || !ToolActions.TryGetValue(b.ActionId, out var run)) continue;
            if (Native.RegisterHotKey(Handle, id, b.Modifiers | Native.MOD_NOREPEAT, (uint)b.VKey))
                _toolHotkeys[id] = run;
            else FailedShortcuts++;
            id++;
        }
        if (FailedShortcuts > 0)
            AppLog.Write("AnnotationOverlay", new InvalidOperationException($"{FailedShortcuts} ხელსაწყოს კლავიში დაკავებულია"));
    }

    private void UpdateEscHotkey()
    {
        bool want = IsHandleCreated && (_tool != DrawTool.Pointer || _boardMode != BoardMode.None);
        if (want == _escRegistered) return;
        if (!want)
        {
            Native.UnregisterHotKey(Handle, EscHotkeyId);
            _escRegistered = false;
            return;
        }
        _escRegistered = Native.RegisterHotKey(Handle, EscHotkeyId, Native.MOD_NOREPEAT, (uint)Keys.Escape);
        if (!_escRegistered)
            AppLog.Write("AnnotationOverlay", new InvalidOperationException("Esc კლავიში დაკავებულია"));
    }

    /// <summary>Esc: ჯერ ტექსტის აკრეფას აუქმებს, სხვა შემთხვევაში აბრუნებს ჩვეულებრივ მაუსს.</summary>
    public void Escape()
    {
        if (_entry != null) { _entry.Cancel(); return; }
        _active = null;                       // დაუსრულებელი ხაზი იშლება
        Background = BoardMode.None;
        Tool = DrawTool.Pointer;
        Rebuild();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == EscHotkeyId) { Escape(); return; }
            if (_toolHotkeys.TryGetValue(id, out var run)) { run(this); return; }
        }
        base.WndProc(ref m);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_escRegistered) { Native.UnregisterHotKey(Handle, EscHotkeyId); _escRegistered = false; }
        foreach (int id in _toolHotkeys.Keys) Native.UnregisterHotKey(Handle, id);
        _toolHotkeys.Clear();
        base.OnHandleDestroyed(e);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DrawTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == value) return;
            _entry?.Commit();
            FinishActive();
            _tool = value;
            if (value != DrawTool.Laser) { _laser.Clear(); _laserTimer.Stop(); }
            ApplyInputMode();
            Rebuild();
            UpdateEscHotkey();
            StateChanged?.Invoke();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public BoardMode Background
    {
        get => _boardMode;
        set { _boardMode = value; Rebuild(); UpdateEscHotkey(); StateChanged?.Invoke(); }
    }

    public AnnotationOverlay(Rectangle area, List<HotkeyBinding>? keys = null)
    {
        _area = area;
        _keys = keys ?? HotkeyManager.DefaultTools();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ShowInTaskbar   = false;
        TopMost         = true;
        Bounds          = area;
        _laserTimer.Tick += (_, _) => PaintLaser();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = _area;
        CreateSurface();
        ApplyInputMode();
        Rebuild();
    }

    private void ApplyInputMode()
    {
        if (!IsHandleCreated) return;
        int style = GetWindowLong(Handle, GWL_EXSTYLE);
        style = _tool == DrawTool.Pointer ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
        SetWindowLong(Handle, GWL_EXSTYLE, style);
        Cursor = _tool == DrawTool.Text ? Cursors.IBeam : Cursors.Cross;
    }

    // alpha=0 პიქსელი მაუსს ატარებს — ხატვის რეჟიმში ფონი თითქმის უხილავია (alpha=1)
    private Color BaseColor => _boardMode switch
    {
        BoardMode.White => Color.FromArgb(255, 250, 250, 247),
        BoardMode.Black => Color.FromArgb(255, 24, 32, 30),
        _ => _tool == DrawTool.Pointer ? Color.Transparent : Color.FromArgb(1, 0, 0, 0)
    };

    private float StrokeWidth => Dpi.K * _tool switch
    {
        DrawTool.Marker => new[] { 16f, 28f, 44f }[Thickness],
        DrawTool.Text   => new[] { 24f, 36f, 56f }[Thickness],
        DrawTool.Number => new[] { 34f, 48f, 66f }[Thickness],
        _               => new[] { 3f, 6f, 11f }[Thickness]
    };

    private static void Quality(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    /// <summary>ყველაფერს თავიდან ხატავს (წაშლა, undo, ფონის შეცვლა).</summary>
    public void Rebuild()
    {
        if (_base == null) return;
        using (var g = Graphics.FromImage(_base))
        {
            g.Clear(BaseColor);
            Quality(g);
            foreach (var s in _board.Shapes) s.Draw(g);
        }
        Compose(new Rectangle(Point.Empty, _area.Size));
    }

    // მხოლოდ შეცვლილი ნაწილი: ფონი + მიმდინარე ელემენტი + ლაზერი
    private void Compose(Rectangle dirty)
    {
        if (_frame == null) return;
        dirty.Intersect(new Rectangle(Point.Empty, _area.Size));
        if (dirty.Width <= 0 || dirty.Height <= 0) return;

        using (var g = Graphics.FromImage(_frame))
        {
            g.SetClip(dirty);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(_base, dirty, dirty, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            Quality(g);
            _active?.Draw(g);
            DrawLaserTrail(g);
        }
        Push(dirty);
    }

    private void DrawLaserTrail(Graphics g)
    {
        if (_laser.Count == 0) return;
        long now = Environment.TickCount64;
        for (int i = 1; i < _laser.Count; i++)
        {
            float life = 1f - (now - _laser[i].T) / (float)LaserLifeMs;
            if (life <= 0) continue;
            using var pen = new Pen(Color.FromArgb((int)(200 * life), 255, 40, 50), 2 + 7 * life)
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, _laser[i - 1].P, _laser[i].P);
        }
        var head = _laser[^1].P;
        using var glow = new SolidBrush(Color.FromArgb(80, 255, 40, 50));
        g.FillEllipse(glow, head.X - 15, head.Y - 15, 30, 30);
        using var dot = new SolidBrush(Color.FromArgb(240, 255, 40, 50));
        g.FillEllipse(dot, head.X - 7, head.Y - 7, 14, 14);
    }

    private void PaintLaser()
    {
        long now = Environment.TickCount64;
        // ბოლო წერტილი რჩება — წერტილი ჩანს, სანამ კურსორი არეშია
        while (_laser.Count > 1 && now - _laser[0].T > LaserLifeMs) _laser.RemoveAt(0);

        var bounds = Rectangle.Empty;
        foreach (var (p, _) in _laser)
        {
            var r = new Rectangle(p.X - 20, p.Y - 20, 40, 40);
            bounds = bounds.IsEmpty ? r : Rectangle.Union(bounds, r);
        }
        var dirty = Join(bounds, _laserBounds);
        _laserBounds = bounds;
        Compose(dirty);
    }

    private static Rectangle Join(Rectangle a, Rectangle b) =>
        a.IsEmpty ? b : b.IsEmpty ? a : Rectangle.Union(a, b);

    // ---- მაუსი ----
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        switch (_tool)
        {
            case DrawTool.Pen:
            case DrawTool.Marker:
            {
                var stroke = new StrokeShape
                {
                    Color = _tool == DrawTool.Marker ? Color.FromArgb(105, PenColor) : PenColor,
                    Width = StrokeWidth
                };
                stroke.Add(e.Location);
                Begin(stroke);
                break;
            }
            case DrawTool.Line:
            case DrawTool.Arrow:
            case DrawTool.Rect:
            case DrawTool.Ellipse:
                Begin(new FigureShape { Kind = _tool, A = e.Location, B = e.Location, Color = PenColor, Width = StrokeWidth });
                break;
            case DrawTool.Eraser:
                Erase(e.Location);
                break;
            case DrawTool.Number:
                Commit(new NumberShape { At = e.Location, Number = _board.NextNumber, Color = PenColor, Width = StrokeWidth });
                break;
            case DrawTool.Text:
                if (_entry != null) _entry.Commit();
                else OpenTextEntry(e.Location);
                break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_tool == DrawTool.Laser)
        {
            _laser.Add((e.Location, Environment.TickCount64));
            if (_laser.Count > 60) _laser.RemoveAt(0);
            _laserTimer.Start();
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        if (_tool == DrawTool.Eraser) { Erase(e.Location); return; }

        switch (_active)
        {
            case StrokeShape stroke:
            {
                var last = stroke.Points[^1];
                if (last == e.Location) return;
                stroke.Add(e.Location);
                int pad = (int)stroke.Width + 4;
                Compose(Rectangle.FromLTRB(Math.Min(last.X, e.X) - pad, Math.Min(last.Y, e.Y) - pad,
                                           Math.Max(last.X, e.X) + pad, Math.Max(last.Y, e.Y) + pad));
                break;
            }
            case FigureShape figure:
            {
                figure.B = (ModifierKeys & Keys.Shift) != 0 ? Constrain(figure, e.Location) : e.Location;
                var dirty = Join(_activeBounds, figure.Bounds);
                _activeBounds = figure.Bounds;
                Compose(dirty);
                break;
            }
        }
    }

    // Shift: კვადრატი / წრე; ხაზი და ისარი — 45°-ის ბიჯით
    private static Point Constrain(FigureShape f, Point p)
    {
        int dx = p.X - f.A.X, dy = p.Y - f.A.Y;
        if (f.Kind is DrawTool.Rect or DrawTool.Ellipse)
        {
            int side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return new Point(f.A.X + side * (dx < 0 ? -1 : 1), f.A.Y + side * (dy < 0 ? -1 : 1));
        }
        double step = Math.PI / 4, angle = Math.Round(Math.Atan2(dy, dx) / step) * step;
        double len = Math.Sqrt(dx * dx + dy * dy);
        return new Point(f.A.X + (int)Math.Round(len * Math.Cos(angle)), f.A.Y + (int)Math.Round(len * Math.Sin(angle)));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) FinishActive();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_laser.Count == 0) return;
        _laser.Clear(); _laserTimer.Stop();
        Compose(_laserBounds);
        _laserBounds = Rectangle.Empty;
    }

    private void Begin(Shape shape)
    {
        _active = shape;
        _activeBounds = shape.Bounds;
        Compose(_activeBounds);
    }

    private void FinishActive()
    {
        var shape = _active;
        if (shape == null) return;
        _active = null;
        // უბრალო დაწკაპება ფიგურას არ ქმნის
        if (shape is FigureShape f && Math.Abs(f.A.X - f.B.X) < 4 && Math.Abs(f.A.Y - f.B.Y) < 4)
        {
            Compose(shape.Bounds);
            return;
        }
        Commit(shape);
    }

    /// <summary>დასრულებულ ელემენტს ამატებს ნახატზე.</summary>
    public void Commit(Shape shape)
    {
        _board.Add(shape);
        if (_base == null) return;
        using (var g = Graphics.FromImage(_base)) { Quality(g); shape.Draw(g); }
        Compose(shape.Bounds);
    }

    private void Erase(Point p)
    {
        if (_board.EraseAt(p, 8) != null) Rebuild();
    }

    public void Undo()
    {
        _entry?.Cancel();
        if (_board.Undo()) Rebuild();
    }

    public void ClearAll()
    {
        _entry?.Cancel();
        _board.Clear();
        Rebuild();
    }

    private void OpenTextEntry(Point at)
    {
        float size = StrokeWidth;
        var color = PenColor;
        var entry = new TextEntry(PointToScreen(at), size, color);
        entry.Done += text =>
        {
            _entry = null;
            if (text.Length > 0) Commit(new TextShape { At = at, Text = text, Color = color, Width = size });
        };
        _entry = entry;
        entry.Show(this);
        entry.Activate();
        Native.ForceForeground(entry.Handle);
    }

    // ---- layered window ----
    private void CreateSurface()
    {
        if (_frame != null) return;
        var header = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = _area.Width,
            biHeight = -_area.Height, biPlanes = 1, biBitCount = 32
        };
        _memDc = CreateCompatibleDC(IntPtr.Zero);
        _dib = CreateDIBSection(_memDc, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (_dib == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed");
        _oldBitmap = SelectObject(_memDc, _dib);
        _frame = new Bitmap(_area.Width, _area.Height, _area.Width * 4, PixelFormat.Format32bppPArgb, bits);
        _base = new Bitmap(_area.Width, _area.Height, PixelFormat.Format32bppPArgb);
    }

    private void Push(Rectangle dirty)
    {
        if (!IsHandleCreated) return;
        GdiFlush();
        var position = new POINT { X = _area.X, Y = _area.Y };
        var size = new POINT { X = _area.Width, Y = _area.Height };
        var source = new POINT();
        var blend = new BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
        var rect = new WinRect { Left = dirty.Left, Top = dirty.Top, Right = dirty.Right, Bottom = dirty.Bottom };

        var hPos = GCHandle.Alloc(position, GCHandleType.Pinned);
        var hSize = GCHandle.Alloc(size, GCHandleType.Pinned);
        var hSrc = GCHandle.Alloc(source, GCHandleType.Pinned);
        var hBlend = GCHandle.Alloc(blend, GCHandleType.Pinned);
        var hRect = GCHandle.Alloc(rect, GCHandleType.Pinned);
        try
        {
            var info = new UPDATELAYEREDWINDOWINFO
            {
                cbSize = Marshal.SizeOf<UPDATELAYEREDWINDOWINFO>(),
                pptDst = hPos.AddrOfPinnedObject(), psize = hSize.AddrOfPinnedObject(),
                hdcSrc = _memDc, pptSrc = hSrc.AddrOfPinnedObject(),
                pblend = hBlend.AddrOfPinnedObject(), dwFlags = 2 /* ULW_ALPHA */,
                prcDirty = hRect.AddrOfPinnedObject()
            };
            LastPushOk = UpdateLayeredWindowIndirect(Handle, ref info);
        }
        finally { hPos.Free(); hSize.Free(); hSrc.Free(); hBlend.Free(); hRect.Free(); }
    }

    public bool LastPushOk { get; private set; }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _laserTimer.Dispose();
            _entry?.Cancel();
            _frame?.Dispose(); _frame = null!;
            _base?.Dispose(); _base = null!;
        }
        if (_memDc != IntPtr.Zero)
        {
            SelectObject(_memDc, _oldBitmap);
            DeleteObject(_dib);
            DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct WinRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct UPDATELAYEREDWINDOWINFO
    {
        public int cbSize; public IntPtr hdcDst, pptDst, psize, hdcSrc, pptSrc;
        public int crKey; public IntPtr pblend; public int dwFlags; public IntPtr prcDirty;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindowIndirect(IntPtr h, ref UPDATELAYEREDWINDOWINFO info);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}

// ============================================================
// ტექსტის აკრეფის ველი — Enter ადასტურებს, Esc აუქმებს
// ============================================================
class TextEntry : Form
{
    private readonly TextBox _box;
    private bool _closed;

    public event Action<string>? Done;

    public TextEntry(Point screenAt, float fontPx, Color color)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ShowInTaskbar   = false;
        TopMost         = true;
        BackColor       = Theme.ActiveBlue;
        Padding         = new Padding(2);

        _box = new TextBox
        {
            BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel),
            ForeColor = color,
            BackColor = color.GetBrightness() > 0.6f ? Color.FromArgb(30, 32, 39) : Color.White
        };
        Controls.Add(_box);
        ClientSize = new Size(Math.Max(Dpi.S(320), (int)fontPx * 10), _box.PreferredHeight + 4);

        var screen = Screen.FromPoint(screenAt).Bounds;
        Location = new Point(Math.Min(screenAt.X, screen.Right - Width),
                             Math.Min(screenAt.Y, screen.Bottom - Height));

        _box.TextChanged += (_, _) =>
        {
            int need = TextRenderer.MeasureText(_box.Text, _box.Font).Width + 40;
            if (need > ClientSize.Width) ClientSize = new Size(need, ClientSize.Height);
        };
        _box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(); }
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Cancel(); }
        };
        Shown += (_, _) => _box.Focus();
        Deactivate += (_, _) => Commit();
    }

    public void Commit() => Finish(_box.Text.Trim());
    public void Cancel() => Finish("");

    private void Finish(string text)
    {
        if (_closed) return;
        _closed = true;
        Hide();
        Done?.Invoke(text);
        // Deactivate-ის შიგნიდან დახურვა გამონაკლისს ისვრის — ვდებთ რიგში
        if (IsHandleCreated) BeginInvoke(new Action(Dispose));
        else Dispose();
    }
}

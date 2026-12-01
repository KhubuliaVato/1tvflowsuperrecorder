using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ====================== პალიტრა ======================
public static class Theme
{
    // ორი თემა: "Obsidian Glass" (მუქი) და "Pearl" (ნათელი — სადაფისფერი თეთრი, ნაზი ცისფერ-იასამნისფერი ციალით).
    // ფერები ყოველ დახატვაზე იკითხება, ამიტომ თემის შეცვლას გადატვირთვა არ სჭირდება.
    public static bool Light { get; set; }

    private static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);
    private static Color Pick(Color dark, Color light) => Light ? light : dark;

    /// <summary>ზედაპირზე დადებული ნახევრად გამჭვირვალე ფერი: მუქში თეთრი, ნათელში ლურჯი-მელნისფერი.</summary>
    public static Color Ink(int alpha) => Light
        ? Color.FromArgb(Math.Clamp((int)(alpha * 0.9f), 0, 255), 52, 66, 120)
        : Color.FromArgb(Math.Clamp(alpha, 0, 255), 255, 255, 255);

    public static Color Bg           => Pick(C(17, 18, 23), C(242, 244, 251));
    public static Color BgTop        => Pick(C(22, 24, 30), C(254, 253, 255));
    public static Color BgBottom     => Pick(C(17, 18, 23), C(235, 238, 249));
    // მთავარი ფანჯარა, ჩაწერის პანელი და ხელსაწყოები
    public static Color ChromeTop    => Pick(C(24, 26, 33), C(254, 253, 255));
    public static Color ChromeBottom => Pick(C(17, 18, 23), C(235, 238, 249));
    // ⚠ GlassTop/GlassBottom — alpha-ს შეიცავს! მხოლოდ custom OnPaint-ში გამოიყენე
    //   (GlassButton, ToggleChip, g.FillPath). ჩვეულებრივ BackColor-ად არ ვარგა.
    public static Color GlassTop     => Ink(30);
    public static Color GlassBottom  => Ink(14);
    // მყარი ფერი — TextBox/Panel/Form BackColor-ისთვის
    public static Color SolidPanel   => Pick(C(28, 30, 37), C(255, 255, 255));
    public static Color InputBg      => Pick(C(30, 32, 39), C(255, 255, 255));
    // ღია ვარიანტი — ფანჯრებისთვის, რომლებსაც ბნელ ფონზეც (მაგ. სქრინშოტი) მკვეთრად უნდა გამოირჩეოდეს
    public static Color LightBgTop   => Pick(C(38, 41, 50), C(255, 255, 255));
    public static Color LightBgBottom=> Pick(C(32, 34, 42), C(244, 246, 253));
    // ღილაკებისა და ველების ზედაპირი
    public static Color Control      => Pick(C(34, 37, 44), C(255, 255, 255));
    public static Color ControlHover => Pick(C(46, 50, 58), C(244, 246, 255));
    public static Color ControlDown  => Pick(C(28, 30, 36), C(231, 235, 249));
    public static Color Field        => Pick(C(33, 36, 44), C(255, 255, 255));
    public static Color FieldHover   => Pick(C(44, 48, 57), C(247, 248, 255));
    public static Color CardFill     => Pick(Color.FromArgb(12, 255, 255, 255), Color.FromArgb(185, 255, 255, 255));
    public static Color Well         => Pick(C(14, 14, 17), C(225, 229, 243));   // პრევიუს / ტილოს ფონი
    public static Color Thumb        => Pick(C(34, 37, 44), C(226, 230, 244));
    public static Color SwitchOff    => Pick(C(70, 70, 78), C(199, 205, 224));

    public static Color Hairline     => Ink(Light ? 40 : 30);
    public static Color HairlineHi   => Ink(Light ? 62 : 42);   // ზედა კიდის ბზინვარება
    public static Color TextPrimary  => Pick(C(240, 242, 247), C(31, 37, 61));
    public static Color TextSecondary=> Pick(C(142, 148, 163), C(94, 104, 136));
    public static Color TextFaint    => Pick(C(96, 101, 113), C(138, 147, 175));
    public static Color IconMuted    => Pick(C(190, 196, 209), C(94, 104, 136));

    // Record — თბილი მარჯან-წითელი
    public static readonly Color RecordRed      = Color.FromArgb(242, 69, 77);
    public static readonly Color RecordRedLight = Color.FromArgb(255, 118, 120);
    public static readonly Color RecordRedDark  = Color.FromArgb(196, 40, 52);
    // Screenshot — გრილი ცისფერი
    public static readonly Color ShotBlueLight  = Color.FromArgb(110, 176, 255);
    public static readonly Color ShotBlueDark   = Color.FromArgb(30, 108, 235);
    // აქცენტი — დახვეწილი ელექტრო-ლურჯი
    public static readonly Color ActiveBlue     = Color.FromArgb(59, 130, 246);
    public static readonly Color DangerRed      = Color.FromArgb(242, 69, 77);
}

// ====================== ფონტები ======================
public static class Fonts
{
    private static readonly System.Drawing.Text.PrivateFontCollection _pfc = LoadPrivate();
    private static readonly string Family = Resolve();

    private static System.Drawing.Text.PrivateFontCollection LoadPrivate()
    {
        var pfc = new System.Drawing.Text.PrivateFontCollection();
        try
        {
            // assets/fonts/NotoSansGeorgian.ttf — csproj-ში CopyToOutputDirectory
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                       "assets", "fonts", "NotoSansGeorgian.ttf");
            if (File.Exists(path)) pfc.AddFontFile(path);
        }
        catch { }
        return pfc;
    }

    private static string Resolve()
    {
        // ჯერ embedded font-ი
        if (_pfc.Families.Length > 0) return _pfc.Families[0].Name;
        // სისტემური fallback-ები
        string[] prefs = { "Noto Sans Georgian", "Segoe UI Variable", "Segoe UI" };
        try
        {
            using var ifc = new InstalledFontCollection();
            var inst = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in ifc.Families) inst.Add(f.Name);
            foreach (var p in prefs) if (inst.Contains(p)) return p;
        }
        catch { }
        return "Segoe UI";
    }

    // ყოველ დახატვაზე ახალი Font იქმნებოდა და არ თავისუფლდებოდა — ახლა ქეშიდან.
    // ⚠ დაბრუნებული ფონტი საერთოა: Dispose() არ გამოიძახო.
    private static readonly Dictionary<(float, FontStyle), Font> _cache = new();

    public static Font Get(float size, FontStyle style = FontStyle.Regular)
    {
        if (_cache.TryGetValue((size, style), out var font)) return font;
        float points = size * Dpi.K / Dpi.Screen;     // 1-ის ტოლია, თუ მასშტაბი იძულებით არ არის შეცვლილი
        try   { font = new Font(Family, points, style); }
        catch { font = new Font("Segoe UI", points, style); }
        _cache[(size, style)] = font;
        return font;
    }

    /// <summary>ClearType rendering — ქართული შრიფტი გამოიყენეთ ამ hint-ით.</summary>
    public static void ApplyHint(Graphics g)
        => g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
}

// ====================== Icons ======================
public static class Icons
{
    private static readonly string Dir = Path.Combine(AppContext.BaseDirectory, "assets", "icons");
    private static readonly Dictionary<string, Image?> Cache = new();
    public static Image? Get(string name)
    {
        if (Cache.TryGetValue(name, out var img)) return img;
        Image? loaded = null;
        try
        {
            string path = Path.Combine(Dir, name + ".png");
            if (File.Exists(path))
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read);
                using var tmp = Image.FromStream(fs);
                loaded = new Bitmap(tmp);
            }
        }
        catch { }
        Cache[name] = loaded;
        return loaded;
    }
    public static void Draw(Graphics g, string name, Rectangle rect, float opacity = 1f)
    {
        var img = Get(name);
        if (img == null || rect.Width <= 0 || rect.Height <= 0) return;
        float s = Math.Min((float)rect.Width / img.Width, (float)rect.Height / img.Height);
        int w = Math.Max(1,(int)(img.Width*s)), h = Math.Max(1,(int)(img.Height*s));
        var dest = new Rectangle(rect.X+(rect.Width-w)/2, rect.Y+(rect.Height-h)/2, w, h);
        var old = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (opacity >= 0.999f) g.DrawImage(img, dest);
        else
        {
            var cm = new ColorMatrix { Matrix33 = opacity };
            using var ia = new ImageAttributes(); ia.SetColorMatrix(cm);
            g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
        }
        g.InterpolationMode = old;
    }

    // PNG თუ არსებობს — PNG; თუ არა — ვექტორული glyph
    public static void DrawOrGlyph(Graphics g, string name, Rectangle rect, Color fallback, float opacity = 1f)
    {
        // ვექტორული ხატულები პრიორიტეტულია — ერთიანი სტილისთვის; PNG მხოლოდ უცნობ სახელებზე
        if (global::Draw.HasGlyph(name)) { global::Draw.Glyph(g, name, rect, fallback, opacity); return; }
        if (Get(name) != null) { Draw(g, name, rect, opacity); return; }
        global::Draw.Glyph(g, name, rect, fallback, opacity);
    }
}

// ====================== Glass — პრემიუმ ზედაპირის დახატვა ======================
public static class Glass
{
    /// <summary>ხატავს "Obsidian Glass" ზედაპირს: ვერტიკალური გრადიენტი, ზედა კიდის
    /// მინისებრი ბზინვარება და hairline ჩარჩო. საერთოა ბარისთვის, პანელისთვის, დიალოგისთვის.</summary>
    public static void Surface(Graphics g, Rectangle rect, int radius)
        => Surface(g, rect, radius, Theme.BgTop, Theme.BgBottom);

    /// <summary>იგივე ზედაპირი, მაგრამ საკუთარი გრადიენტის ფერებით —
    /// გამოსადეგია, როცა კონკრეტულ ფანჯარას სჭირდება სტანდარტულზე ღია ტონი
    /// (მაგ. ScreenshotViewer-ის ინსტრუმენტების ზოლი, რომელიც ბნელ სქრინშოტებზეც უნდა ჩანდეს).</summary>
    public static void Surface(Graphics g, Rectangle rect, int radius, Color top, Color bottom)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var bg = new LinearGradientBrush(rect, top, bottom, LinearGradientMode.Vertical))
        using (var fillPath = Draw.RoundedPath(rect, radius))
        {
            g.FillPath(bg, fillPath);
            Aurora(g, rect, fillPath);
        }

        var outline = new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

        // სრული hairline ჩარჩო
        using (var edge = Draw.RoundedPath(outline, radius))
        using (var pen = new Pen(Theme.Hairline, 1f))
            g.DrawPath(pen, edge);
    }

    /// <summary>ნათელი თემის ნაზი ფერადი ციალი (ცისფერი, იასამნისფერი, ატმისფერი), რომ ფონი უბრალო თეთრი არ იყოს.</summary>
    public static void Aurora(Graphics g, Rectangle rect, GraphicsPath clip)
    {
        if (!Theme.Light || rect.Width <= 0 || rect.Height <= 0) return;
        var state = g.Save();
        g.SetClip(clip, CombineMode.Intersect);
        float size = Math.Max(rect.Width, rect.Height);
        void Glow(float fx, float fy, float radius, Color color)
        {
            float cx = rect.X + rect.Width * fx, cy = rect.Y + rect.Height * fy, r = size * radius;
            using var path = new GraphicsPath();
            path.AddEllipse(cx - r, cy - r, r * 2, r * 2);
            using var brush = new PathGradientBrush(path)
            { CenterColor = color, SurroundColors = new[] { Color.FromArgb(0, color) } };
            g.FillPath(brush, path);
        }
        Glow(0.02f, 0.00f, 0.55f, Color.FromArgb(58, 96, 156, 255));
        Glow(1.00f, 0.10f, 0.50f, Color.FromArgb(48, 170, 126, 255));
        Glow(0.20f, 1.08f, 0.46f, Color.FromArgb(40, 255, 150, 160));
        Glow(0.86f, 1.05f, 0.42f, Color.FromArgb(34, 90, 210, 220));
        g.Restore(state);
    }

    /// <summary>სექციის გამყოფი ვერტიკალური hairline, რომელიც ბოლოებში ქრება.</summary>
    public static void Divider(Graphics g, int x, int top, int bottom)
    {
        int h = bottom - top;
        using var grad = new LinearGradientBrush(
            new Point(x, top), new Point(x, bottom),
            Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        grad.InterpolationColors = new ColorBlend(3)
        {
            Colors    = new[] { Theme.Ink(0), Theme.Ink(34), Theme.Ink(0) },
            Positions = new[] { 0f, 0.5f, 1f }
        };
        using var pen = new Pen(grad, 1f);
        g.DrawLine(pen, x, top, x, bottom);
    }
}

// ====================== Drawing helpers ======================
public static class Draw
{
    public static GraphicsPath RoundedPath(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0 || r.Width <= 0 || r.Height <= 0) { p.AddRectangle(r); return p; }
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right-d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right-d, r.Bottom-d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom-d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    /// <summary>ნაზი ჩრდილი ნათელი თემის "ამოწეული" ღილაკებისთვის (ზედაპირის დახატვამდე).</summary>
    public static void SoftShadow(Graphics g, RectangleF body, float radius)
    {
        for (int i = 3; i >= 1; i--)
        {
            var r = RectangleF.Inflate(body, i * 0.6f, i * 0.6f);
            r.Offset(0, 1.4f);
            using var path = RoundedPathF(r, radius + i * 0.6f);
            using var brush = new SolidBrush(Color.FromArgb(10, 52, 66, 130));
            g.FillPath(brush, path);
        }
    }
    public static GraphicsPath RoundedPathF(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right-d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right-d, r.Bottom-d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom-d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ---- ვექტორული ხატულები: ერთიანი 24×24 ბადე, ერთნაირი ხაზის სისქე, მომრგვალებული ბოლოები ----
    public static bool HasGlyph(string name) =>
        name is "settings" or "pause" or "stop" or "start" or "mic" or "csound" or "cmutesound" or "camera"
             or "folder" or "minimize" or "closex" or "copy" or "save" or "pen" or "trash" or "monitor" or "region" or "micoff" or "video" or "videooff" or "shrink" or "expand"
             or "scissors" or "check" or "rename";

    public static void Glyph(Graphics g, string name, Rectangle r, Color c, float opacity = 1f)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        var oldSm = g.SmoothingMode;
        var oldPo = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        Color col = Color.FromArgb((int)(255 * Math.Clamp(opacity, 0f, 1f)), c);
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        float u  = Math.Min(r.Width, r.Height) / 24f;          // 1 ერთეული = 1/24 ხატულის ზომა
        float sw = Math.Max(1.5f, 1.9f * u);                    // ხაზის სისქე — ყველა ხატულაზე ერთნაირი

        using var br = new SolidBrush(col);
        using var pk = new Pen(col, sw) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

        PointF P(float x, float y) => new(cx + (x - 12f) * u, cy + (y - 12f) * u);
        RectangleF Rc(float x, float y, float w, float h) => new(cx + (x - 12f) * u, cy + (y - 12f) * u, w * u, h * u);
        void Line(float x1, float y1, float x2, float y2) => g.DrawLine(pk, P(x1, y1), P(x2, y2));
        void Poly(bool close, params float[] xy)
        {
            var pts = new PointF[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            if (close) g.DrawPolygon(pk, pts); else g.DrawLines(pk, pts);
        }
        void Arc(float x, float y, float w, float h, float a0, float sweep) { var q = Rc(x, y, w, h); g.DrawArc(pk, q.X, q.Y, q.Width, q.Height, a0, sweep); }

        switch (name)
        {
            case "settings":   // sliders
                Line(21, 4, 14, 4);  Line(10, 4, 3, 4);   Line(14, 2, 14, 6);
                Line(21, 12, 12, 12); Line(8, 12, 3, 12); Line(8, 10, 8, 14);
                Line(21, 20, 16, 20); Line(12, 20, 3, 20); Line(16, 18, 16, 22);
                break;

            case "pause":
            {
                using var p1 = RoundedPathF(Rc(6, 4, 4, 16), 1.4f * u);
                using var p2 = RoundedPathF(Rc(14, 4, 4, 16), 1.4f * u);
                g.FillPath(br, p1); g.FillPath(br, p2);
                break;
            }
            case "stop":
            {
                using var p = RoundedPathF(Rc(5, 5, 14, 14), 2.6f * u);
                g.FillPath(br, p);
                break;
            }
            case "start":
            {
                var tri = new[] { P(7, 4.5f), P(19.5f, 12), P(7, 19.5f) };
                g.FillPolygon(br, tri);
                g.DrawPolygon(pk, tri);
                break;
            }
            case "videooff":
            case "video":
            {
                if (name == "videooff") Line(3, 3, 21, 21);
                using (var body = RoundedPathF(Rc(2, 6, 13.5f, 12), 2.4f * u)) g.DrawPath(pk, body);
                Poly(true, 15.5f, 10.5f, 22, 7, 22, 17, 15.5f, 13.5f);
                break;
            }
            case "micoff":
            case "mic":
            {
                if (name == "micoff") Line(3, 3, 21, 21);
                using (var cap = RoundedPathF(Rc(9, 2, 6, 12), 3f * u)) g.DrawPath(pk, cap);
                Line(19, 10, 19, 12);
                Arc(5, 5, 14, 14, 0, 180);
                Line(5, 12, 5, 10);
                Line(12, 19, 12, 22);
                break;
            }
            case "csound":
            case "cmutesound":
            {
                Poly(true, 11, 5, 6, 9, 2, 9, 2, 15, 6, 15, 11, 19);
                if (name == "csound")
                {
                    Arc(7, 7, 10, 10, -45, 90);
                    Arc(2, 2, 20, 20, -45, 90);
                }
                else
                {
                    Line(22, 9, 16, 15);
                    Line(16, 9, 22, 15);
                }
                break;
            }
            case "camera":
            {
                using (var body = new GraphicsPath())
                {
                    var q = Rc(0, 0, 0, 0);
                    body.AddLine(P(14.5f, 4), P(9.5f, 4));
                    body.AddLine(P(9.5f, 4), P(7, 7));
                    body.AddLine(P(7, 7), P(4, 7));
                    var a1 = Rc(2, 7, 4, 4);   body.AddArc(a1, 270, -90);
                    body.AddLine(P(2, 9), P(2, 18));
                    var a2 = Rc(2, 16, 4, 4);  body.AddArc(a2, 180, -90);
                    body.AddLine(P(4, 20), P(20, 20));
                    var a3 = Rc(18, 16, 4, 4); body.AddArc(a3, 90, -90);
                    body.AddLine(P(22, 18), P(22, 9));
                    var a4 = Rc(18, 7, 4, 4);  body.AddArc(a4, 0, -90);
                    body.AddLine(P(20, 7), P(17, 7));
                    body.CloseFigure();
                    g.DrawPath(pk, body);
                }
                var lens = Rc(9, 10, 6, 6);
                g.DrawEllipse(pk, lens);
                break;
            }
            case "folder":
            {
                using var body = new GraphicsPath();
                body.AddArc(Rc(2, 3, 4, 4), 180, 90);
                body.AddLine(P(4, 3), P(7.9f, 3));
                body.AddLine(P(7.9f, 3), P(9.6f, 3.9f));
                body.AddLine(P(9.6f, 3.9f), P(10.4f, 5.1f));
                body.AddLine(P(10.4f, 5.1f), P(12.1f, 6));
                body.AddLine(P(12.1f, 6), P(20, 6));
                body.AddArc(Rc(18, 6, 4, 4), 270, 90);
                body.AddLine(P(22, 8), P(22, 18));
                body.AddArc(Rc(18, 16, 4, 4), 0, 90);
                body.AddLine(P(20, 20), P(4, 20));
                body.AddArc(Rc(2, 16, 4, 4), 90, 90);
                body.CloseFigure();
                g.DrawPath(pk, body);
                break;
            }
            case "monitor":
            {
                using (var scr = RoundedPathF(Rc(3, 4, 18, 12), 2.2f * u)) g.DrawPath(pk, scr);
                Line(12, 16, 12, 20);
                Line(8, 20, 16, 20);
                break;
            }
            case "region":
                Poly(false, 4, 9, 4, 4, 9, 4);
                Poly(false, 15, 4, 20, 4, 20, 9);
                Poly(false, 20, 15, 20, 20, 15, 20);
                Poly(false, 9, 20, 4, 20, 4, 15);
                break;
            case "minimize":
                Line(5, 12, 19, 12);
                break;
            case "shrink":     // ორი ისარი შიგნით
                Poly(false, 14, 5, 14, 10, 19, 10);  Line(14, 10, 20, 4);
                Poly(false, 5, 14, 10, 14, 10, 19);  Line(10, 14, 4, 20);
                break;
            case "expand":     // ორი ისარი გარეთ
                Poly(false, 14, 4, 20, 4, 20, 10);   Line(20, 4, 14, 10);
                Poly(false, 4, 14, 4, 20, 10, 20);   Line(4, 20, 10, 14);
                break;
            case "closex":
                Line(6, 6, 18, 18); Line(18, 6, 6, 18);
                break;
            case "copy":
            {
                using (var front = RoundedPathF(Rc(8, 8, 14, 14), 2.4f * u)) g.DrawPath(pk, front);
                using var back = new GraphicsPath();
                back.AddArc(Rc(2, 12, 4, 4), 90, 90);
                back.AddLine(P(2, 14), P(2, 4));
                back.AddArc(Rc(2, 2, 4, 4), 180, 90);
                back.AddLine(P(4, 2), P(14, 2));
                back.AddArc(Rc(12, 2, 4, 4), 270, 90);
                g.DrawPath(pk, back);
                break;
            }
            case "save":
            {
                Poly(true, 5, 3, 15.5f, 3, 21, 8.5f, 21, 19, 19, 21, 5, 21, 3, 19, 3, 5);
                Poly(false, 17, 21, 17, 14, 7, 14, 7, 21);
                Poly(false, 7, 3, 7, 8, 15, 8);
                break;
            }
            case "pen":
            {
                Poly(true, 16.5f, 3.5f, 20.5f, 7.5f, 8, 20, 3, 21, 4, 16);
                Line(13.5f, 6.5f, 17.5f, 10.5f);
                break;
            }
            case "scissors":
                g.DrawEllipse(pk, Rc(3, 3, 6, 6)); g.DrawEllipse(pk, Rc(3, 15, 6, 6));
                Line(8.1f, 8.1f, 20, 19.5f); Line(8.1f, 15.9f, 20, 4.5f);
                break;
            case "check":
                Poly(false, 4, 12.5f, 9.5f, 18, 20, 6.5f);
                break;
            case "rename":     // ტექსტის კურსორი ველში
                Poly(false, 11, 7, 3, 7, 3, 17, 11, 17); Poly(false, 18, 7, 21, 7, 21, 17, 18, 17);
                Line(14.5f, 4, 14.5f, 20); Line(12, 4, 17, 4); Line(12, 20, 17, 20);
                break;
            case "trash":
            {
                Line(3, 6, 21, 6);
                Poly(false, 5, 6, 5, 20, 7, 22, 17, 22, 19, 20, 19, 6);
                Poly(false, 8, 6, 8, 4, 10, 2, 14, 2, 16, 4, 16, 6);
                Line(10, 11, 10, 17); Line(14, 11, 14, 17);
                break;
            }
        }

        g.SmoothingMode = oldSm;
        g.PixelOffsetMode = oldPo;
    }
}

// ====================== Native / Win32 ======================
public static class Native
{
    public const int  WM_NCLBUTTONDOWN      = 0xA1;
    public const int  HT_CAPTION            = 0x2;
    public const int  WM_HOTKEY             = 0x0312;
    public const uint MOD_ALT               = 0x1;
    public const uint MOD_CONTROL           = 0x2;
    public const uint MOD_SHIFT             = 0x4;
    public const uint MOD_WIN               = 0x8;
    public const uint MOD_NOREPEAT          = 0x4000;
    public const uint WDA_EXCLUDEFROMCAPTURE= 0x11;

    [DllImport("user32.dll")] public static extern int  SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    private const int SW_RESTORE = 9;

    public static void Drag(IntPtr handle) { ReleaseCapture(); SendMessage(handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0); }

    /// <summary>ფანჯარას ძალით გამოაქვს წინ, მაშინაც კი, როცა სხვა აპლიკაციაა აქტიური.</summary>
    public static void ForceForeground(IntPtr handle)
    {
        try { ShowWindow(handle, SW_RESTORE); SetForegroundWindow(handle); } catch { }
    }
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>სხვა TopMost ფანჯრების ზემოთ, ფოკუსის წართმევის გარეშე.</summary>
    public static void KeepOnTop(IntPtr handle) =>
        SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // NOSIZE | NOMOVE | NOACTIVATE

    public static void ExcludeFromCapture(IntPtr handle)
    {
        try { SetWindowDisplayAffinity(handle, WDA_EXCLUDEFROMCAPTURE); } catch { }
    }
}

// ====================== AudioMeterBar ======================
public class AudioMeterBar : Control
{
    private float _level;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Level
    {
        get => _level;
        set { float v = Math.Clamp(value, 0f, 1f); if (MathF.Abs(v-_level) > 0.0015f) { _level=v; Invalidate(); } }
    }

    public AudioMeterBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                 ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor|
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        int radius = Height / 2;
        var full = new Rectangle(0, 0, Width, Height);

        using (var track = new SolidBrush(Theme.Ink(20)))
        using (var path = Draw.RoundedPath(full, radius))
            g.FillPath(track, path);

        int w = (int)Math.Round(Width * _level);
        if (w > 2)
        {
            using var grad = new LinearGradientBrush(full, Color.Empty, Color.Empty, LinearGradientMode.Horizontal);
            grad.InterpolationColors = new ColorBlend(3)
            {
                Colors    = new[] { Color.FromArgb(48,209,88), Color.FromArgb(255,214,10), Theme.RecordRed },
                Positions = new[] { 0f, 0.6f, 1f }
            };
            Region oldClip = g.Clip;
            g.SetClip(new Rectangle(0, 0, w, Height));
            using (var path = Draw.RoundedPath(full, radius)) g.FillPath(grad, path);
            g.SetClip(oldClip, CombineMode.Replace);
            oldClip.Dispose();
        }
    }
}

// ====================== CircleActionButton — premium smooth ======================
public class CircleActionButton : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color CoreLight  { get; set; } = Theme.RecordRedLight;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color CoreDark   { get; set; } = Theme.RecordRedDark;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color GlowColor  { get; set; } = Theme.RecordRed;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DrawCamera  { get; set; } = false;

    private float _anim;    // 0..1 hover progress
    private bool _hover, _down;
    private readonly System.Windows.Forms.Timer _t;

    public CircleActionButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                 ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor|
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor    = Cursors.Hand;

        _t = new System.Windows.Forms.Timer { Interval = 12 };
        _t.Tick += (s, e) =>
        {
            float target = _hover ? 1f : 0f;
            float speed  = _hover ? 0.16f : 0.09f;   // ჩქარი შესვლა, ნელი გამოსვლა
            float prev   = _anim;
            _anim += (target - _anim) * speed;
            if (MathF.Abs(target - _anim) < 0.002f) { _anim = target; _t.Stop(); }
            if (MathF.Abs(prev - _anim) > 0.001f) Invalidate();
        };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        using var p = new GraphicsPath();
        p.AddEllipse(0, 0, Width-1, Height-1);
        Region = new Region(p);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true;  _t.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; _t.Start(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true;  Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp  (MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode      = SmoothingMode.AntiAlias;
        g.InterpolationMode  = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode    = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;

        float cx = Width / 2f, cy = Height / 2f;
        float a  = _anim;

        // ── 1. Ambient glow — slightly below center ("lit from above") ──
        float glowR = cx * (0.96f + 0.16f * a);
        float glowDY = cx * 0.12f;   // downward bias
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(cx - glowR, cy - glowR + glowDY, glowR * 2, glowR * 2);
            using var pgb = new PathGradientBrush(gp);
            pgb.CenterColor    = Color.FromArgb((int)(55 + 30 * a), GlowColor);
            pgb.SurroundColors = new[] { Color.FromArgb(0, GlowColor) };
            pgb.CenterPoint    = new PointF(cx, cy + glowDY);
            g.FillPath(pgb, gp);
        }

        // ── 2. Dark halo — depth separator just outside button ──
        float haloR = cx * 0.76f;
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(cx - haloR, cy - haloR, haloR * 2, haloR * 2);
            using var pgb = new PathGradientBrush(gp);
            pgb.CenterColor    = Color.FromArgb(0, 0, 0, 0);
            pgb.SurroundColors = new[] { Color.FromArgb(70, 0, 0, 0) };
            pgb.CenterPoint    = new PointF(cx, cy);
            g.FillPath(pgb, gp);
        }

        // ── 3. Precision outer ring ──
        float ringR = cx * 0.70f + a;
        var ringRect = new RectangleF(cx - ringR, cy - ringR, ringR * 2, ringR * 2);
        using (var pen = new Pen(Color.FromArgb((int)(50 + 55 * a), 255, 255, 255), 1.4f))
            g.DrawEllipse(pen, ringRect);

        // ── 4. Button body — 3-stop vertical gradient (hi→mid→dark) ──
        float coreR = _down ? ringR * 0.72f : ringR * (0.76f + 0.05f * a);
        var coreRect = new RectangleF(cx - coreR, cy - coreR, coreR * 2, coreR * 2);

        Color coreMid = Color.FromArgb(
            (CoreLight.R + CoreDark.R * 2) / 3,
            (CoreLight.G + CoreDark.G * 2) / 3,
            (CoreLight.B + CoreDark.B * 2) / 3);

        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(coreRect);
            var clip = g.Clip; g.SetClip(gp);
            using var fill = new LinearGradientBrush(
                new PointF(cx, coreRect.Top), new PointF(cx, coreRect.Bottom),
                CoreLight, CoreDark);
            fill.InterpolationColors = new ColorBlend(3)
            {
                Colors    = new[] { CoreLight, coreMid, CoreDark },
                Positions = new[] { 0f, 0.42f, 1f }
            };
            g.FillPath(fill, gp);
            g.Clip = clip;
        }

        // ── 5. Inner rim — bright arc at very top (glass edge) ──
        using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1.2f))
            g.DrawArc(pen,
                cx - coreR + 2, cy - coreR + 2, (coreR - 2) * 2, (coreR - 2) * 2,
                200, 140);   // top arc only

        // ── 6. Diffuse specular — soft wide ellipse upper half ──
        float hiW = coreR * 1.1f, hiH = coreR * 0.70f;
        float hiX = cx - hiW * 0.5f + coreR * 0.02f;
        float hiY = coreRect.Top + coreR * 0.06f;
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(hiX, hiY, hiW, hiH);
            var clipCore = new GraphicsPath(); clipCore.AddEllipse(coreRect);
            var clip = g.Clip;
            g.SetClip(clipCore);
            using var pgb = new PathGradientBrush(gp);
            pgb.CenterColor    = Color.FromArgb((int)(58 + 20 * a), 255, 255, 255);
            pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
            pgb.CenterPoint    = new PointF(hiX + hiW * 0.5f, hiY + hiH * 0.35f);
            g.FillPath(pgb, gp);
            g.Clip = clip;
            clipCore.Dispose();
        }

        // ── 7. Hot-spot — tiny bright point top-center ──
        float hsR = coreR * 0.14f;
        float hsX = cx - hsR, hsY = coreRect.Top + coreR * 0.12f;
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(hsX, hsY, hsR * 2, hsR * 1.5f);
            using var pgb = new PathGradientBrush(gp);
            pgb.CenterColor    = Color.FromArgb((int)(130 + 50 * a), 255, 255, 255);
            pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
            g.FillPath(pgb, gp);
        }

        // ── 8. Icon ──
        if (DrawCamera) DrawCameraIcon(g, cx, cy, coreR);
        else            DrawRecordIcon(g, cx, cy, coreR);
    }

    private static int Lerp(int a, int b, float t) => (int)(a + (b - a) * t);

    private void DrawRecordIcon(Graphics g, float cx, float cy, float r)
    {
        // ring + filled center dot (more refined than flat disc)
        float outerR = r * 0.34f;
        float innerR = r * 0.14f;
        using (var pen = new Pen(Color.FromArgb(215, 255, 255, 255), r * 0.10f))
            g.DrawEllipse(pen, cx - outerR, cy - outerR, outerR * 2, outerR * 2);
        using var b = new SolidBrush(Color.FromArgb(238, 255, 255, 255));
        g.FillEllipse(b, cx - innerR, cy - innerR, innerR * 2, innerR * 2);
    }

    private void DrawCameraIcon(Graphics g, float cx, float cy, float r)
    {
        float s  = r * 0.54f;
        float bx = cx - s / 2, by = cy - s * 0.22f, bw = s, bh = s * 0.58f;
        using var wb = new SolidBrush(Color.FromArgb(228, 255, 255, 255));
        // body
        using (var bp = Draw.RoundedPathF(new RectangleF(bx, by, bw, bh), 2.5f))
            g.FillPath(wb, bp);
        // bump
        float bumW = s * 0.28f, bumH = s * 0.14f;
        using (var bp = Draw.RoundedPathF(new RectangleF(cx - bumW / 2, by - bumH, bumW, bumH + 1.5f), 2f))
            g.FillPath(wb, bp);
        // lens — hollow ring (outer dark circle + white inner)
        float lr = s * 0.21f;
        var lc = new RectangleF(cx - lr, by + (bh - lr * 2) / 2f, lr * 2, lr * 2);
        using (var lb = new SolidBrush(CoreDark)) g.FillEllipse(lb, lc);
        using (var lp = new Pen(Color.FromArgb(210, 255, 255, 255), r * 0.09f)) g.DrawEllipse(lp, lc);
        // lens inner reflection dot
        float ldr = lr * 0.30f;
        float ldx = lc.X + lr * 0.55f, ldy = lc.Y + lr * 0.30f;
        using var ld = new SolidBrush(Color.FromArgb(140, 255, 255, 255));
        g.FillEllipse(ld, ldx, ldy, ldr * 2, ldr * 2);
    }

    protected override void Dispose(bool disposing) { if (disposing) _t?.Dispose(); base.Dispose(disposing); }
}

// ====================== MonitorPreview ======================
public class MonitorPreview : Control
{
    private Rectangle _src;
    private Bitmap? _capture;
    private readonly System.Windows.Forms.Timer _t;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Circular { get; set; } = false;

    private string _badge = "";
    /// <summary>პრევიუს ქვედა კუთხეში პატარა წარწერა (მაგ. 2K, FHD).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Badge { get => _badge; set { if (_badge != value) { _badge = value ?? ""; Invalidate(); } } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Rectangle SourceBounds
    {
        get => _src;
        set { if (_src != value) { _src = value; AllocCapture(); } }
    }

    private IntPtr _window;
    /// <summary>პროგრამის ფანჯარა — მისი საკუთარი შიგთავსი იხატება (ზემოდან დაფარული აპების გარეშე).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IntPtr SourceWindow
    {
        get => _window;
        set { if (_window != value) { _window = value; AllocCapture(); } }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int  ReleaseDC(IntPtr hWnd, IntPtr hdc);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr hWnd);
    [DllImport("gdi32.dll")]  private static extern int  SetStretchBltMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")]  private static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h,
        IntPtr src, int sx, int sy, int sw, int sh, int rop);
    private const int  HALFTONE = 4, SRCCOPY = 0x00CC0020;
    private const uint PW_RENDERFULLCONTENT = 2;

    public MonitorPreview()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                 ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(12, 12, 14);
        _t = new System.Windows.Forms.Timer { Interval = 300 };
        _t.Tick += (s, e) => CaptureFrame();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int RefreshMs { get => _t.Interval; set => _t.Interval = value; }

    // კადრის ზომა კონტროლის ზომაზეა დამოკიდებული
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (_t != null) AllocCapture(); }

    public void Start() { if (_src.Width > 0) _t.Start(); }
    public void Stop()  { _t.Stop(); }

    private Size _frameSize;     // პრევიუს ზომის კადრი — ეკრანის სრული (4K) სურათი საჭირო არ არის
    private bool _busy;          // ფონზე კადრი უკვე იღება

    private void AllocCapture()
    {
        if (_src.Width > 0 && _src.Height > 0 && Width > 0 && Height > 0)
        {
            float scale = Math.Min(1f, Math.Min((float)Width / _src.Width, (float)Height / _src.Height));
            _frameSize = new Size(Math.Max(1, (int)(_src.Width * scale)), Math.Max(1, (int)(_src.Height * scale)));
            CaptureFrame();
        }
        else
        {
            _frameSize = Size.Empty;
            _capture?.Dispose(); _capture = null;
            Invalidate();
        }
    }

    // კადრი ფონურ thread-ზე იღება: ეკრანის დაპატარავებას ათობით მილიწამი სჭირდება და
    // UI thread-ზე ფანჯრის გადათრევა "ჭედავდა"
    private async void CaptureFrame()
    {
        if (_busy || _frameSize.IsEmpty) return;
        _busy = true;
        var src = _src; var window = _window; var size = _frameSize;
        Bitmap? frame = null;
        try { frame = await System.Threading.Tasks.Task.Run(() => Grab(src, window, size)); }
        catch { }
        _busy = false;

        if (IsDisposed) { frame?.Dispose(); return; }
        if (src != _src || window != _window || size != _frameSize)   // სანამ ვიღებდით, წყარო შეიცვალა
        {
            frame?.Dispose();
            CaptureFrame();
            return;
        }
        if (frame == null) return;   // ბოლო კადრი რჩება
        _capture?.Dispose(); _capture = frame;
        Invalidate();
    }

    private static Bitmap? Grab(Rectangle src, IntPtr window, Size size)
    {
        if (window != IntPtr.Zero) return GrabWindow(window, size);

        var bmp = new Bitmap(size.Width, size.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            try
            {
                IntPtr dst = g.GetHdc();
                try
                {
                    SetStretchBltMode(dst, HALFTONE);
                    StretchBlt(dst, 0, 0, size.Width, size.Height,
                               screen, src.X, src.Y, src.Width, src.Height, SRCCOPY);
                }
                finally { g.ReleaseHdc(dst); }
            }
            finally { ReleaseDC(IntPtr.Zero, screen); }
        }
        return bmp;
    }

    private static Bitmap? GrabWindow(IntPtr window, Size size)
    {
        // ჩაკეცილი ან გაჭედილი ფანჯარა — ბოლო კადრი რჩება
        if (!WindowHelper.IsCapturable(window) || IsHungAppWindow(window)) return null;
        var outer = WindowHelper.GetWindowRectangle(window);
        var visible = WindowHelper.GetVisibleRectangle(window);
        if (outer.Width <= 0 || outer.Height <= 0) return null;

        using var full = new Bitmap(outer.Width, outer.Height);
        using (var g = Graphics.FromImage(full))
        {
            IntPtr hdc = g.GetHdc();
            try { PrintWindow(window, hdc, PW_RENDERFULLCONTENT); }
            finally { g.ReleaseHdc(hdc); }
        }
        var crop = new Rectangle(visible.X - outer.X, visible.Y - outer.Y, visible.Width, visible.Height);
        var bmp = new Bitmap(size.Width, size.Height);
        using var pg = Graphics.FromImage(bmp);
        pg.InterpolationMode = InterpolationMode.HighQualityBilinear;
        pg.DrawImage(full, new Rectangle(Point.Empty, size), crop, GraphicsUnit.Pixel);
        return bmp;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Width <= 0 || Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var r = new Rectangle(0, 0, Width-1, Height-1);
        using var clip = Draw.RoundedPath(r, Dpi.S(12));
        Region old = g.Clip;
        g.SetClip(clip);

        using (var bg = new SolidBrush(Theme.Well))
            g.FillRectangle(bg, ClientRectangle);

        if (_capture != null)
        {
            float scale = Math.Min((float)Width/_capture.Width, (float)Height/_capture.Height);
            int w = Math.Max(1,(int)(_capture.Width*scale)), h = Math.Max(1,(int)(_capture.Height*scale));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_capture, (Width-w)/2, (Height-h)/2, w, h);
        }
        else
        {
            TextRenderer.DrawText(g, "გადახედვა მიუწვდომელია", Fonts.Get(9f), ClientRectangle,
                Theme.TextSecondary, TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }

        // ქვედა-მარცხენა ბეჯი (ხარისხი)
        if (_badge.Length > 0)
        {
            var f = Fonts.Get(7.5f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(_badge, f);
            var pill = new Rectangle(Dpi.S(7), Height - Dpi.S(25), sz.Width + Dpi.S(6), Dpi.S(18));
            using (var pp = Draw.RoundedPath(pill, Dpi.S(6)))
            using (var pb = new SolidBrush(Color.FromArgb(170, 10, 11, 15)))
                g.FillPath(pb, pp);
            TextRenderer.DrawText(g, _badge, f, pill, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        g.SetClip(old, CombineMode.Replace); old.Dispose();
        using (var pen = new Pen(Theme.Ink(46), 1f)) g.DrawPath(pen, clip);
    }

    protected override void Dispose(bool disposing) { if (disposing) { _t?.Dispose(); _capture?.Dispose(); } base.Dispose(disposing); }
}

// ====================== ToggleChip ======================
public class ToggleChip : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconOn  { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconOff { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption { get; set; } = "";
    public event EventHandler? ActiveChanged;

    private bool _active, _hover;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => _active;
        set { if (_active!=value) { _active=value; Invalidate(); ActiveChanged?.Invoke(this, EventArgs.Empty); } }
    }

    public ToggleChip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                 ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor|
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent; Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover=true;  Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover=false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e)      { Active=!Active; base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var r = new Rectangle(0, 0, Width-1, Height-1);
        int rad = 0;
        using var path = Draw.RoundedPath(r, rad);

        if (_active)
        {
            Color top = Color.FromArgb(40, 100, 178), bot = Color.FromArgb(24, 66, 134);
            if (_hover) { top=ControlPaint.Light(top,0.08f); bot=ControlPaint.Light(bot,0.08f); }
            using var fill = new LinearGradientBrush(new Rectangle(0,0,Width,Height), top, bot, LinearGradientMode.Vertical);
            g.FillPath(fill, path);
        }
        else
        {
            Color c = _hover ? Color.FromArgb(46,50,58) : Color.FromArgb(34,37,44);
            using var fill = new LinearGradientBrush(new Rectangle(0,0,Width,Height),
                ControlPaint.Light(c,0.06f), c, LinearGradientMode.Vertical);
            g.FillPath(fill, path);
        }
        using (var pen = new Pen(_active ? Theme.ActiveBlue : Theme.Hairline, _active ? 1.5f : 1f))
            g.DrawPath(pen, path);

        int ib = 16;
        var ir = new Rectangle(12, (Height - ib) / 2, ib, ib);
        Color ic = _active ? Theme.TextPrimary : Theme.TextSecondary;
        Icons.DrawOrGlyph(g, _active ? IconOn : IconOff, ir, ic, _active ? 1f : 0.55f);

        var tr = new Rectangle(ir.Right + 7, 0, Width - ir.Right - 10, Height);
        TextRenderer.DrawText(g, Caption, Fonts.Get(10.5f), tr,
            _active ? Theme.TextPrimary : Theme.TextSecondary,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
}

// ====================== GlassButton ======================
public class GlassButton : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Icon        { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption     { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius   { get; set; } = 14;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? Accent      { get; set; } = null;
    /// <summary>ჩარჩოსა და ფონის გარეშე (ghost) — ფონი მხოლოდ hover/press-ზე ჩნდება.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Flat          { get; set; } = false;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float TextSize     { get; set; } = 10.5f;

    private bool _hover, _down;
    private float _ha, _pa;   // hover / press ანიმაციის პროგრესი 0..1
    private readonly System.Windows.Forms.Timer _animTmr;

    public GlassButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                 ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor|
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent; Cursor = Cursors.Hand;

        _animTmr = new System.Windows.Forms.Timer { Interval = 14 };
        _animTmr.Tick += (_, _) =>
        {
            float ht = _hover ? 1f : 0f, pt = _down ? 1f : 0f;
            _ha += (ht - _ha) * 0.35f;
            _pa += (pt - _pa) * 0.45f;
            if (Math.Abs(ht - _ha) < 0.01f) _ha = ht;
            if (Math.Abs(pt - _pa) < 0.01f) _pa = pt;
            Invalidate();
            if (_ha == ht && _pa == pt) _animTmr.Stop();
        };
    }

    protected override void OnMouseEnter(EventArgs e) { _hover=true;  _animTmr.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover=false; _down=false; _animTmr.Start(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down=true;  _animTmr.Start(); base.OnMouseDown(e); }
    protected override void OnMouseUp  (MouseEventArgs e) { _down=false; _animTmr.Start(); base.OnMouseUp(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTmr?.Dispose();
        base.Dispose(disposing);
    }

    private static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var r = new Rectangle(0, 0, uw-1, uh-1);
        int inset = (int)Math.Round(_pa * 1.4f);   // ← დაჭერისას ოდნავ იკუმშება
        r.Inflate(-inset, -inset);
        using var path = Draw.RoundedPath(r, CornerRadius);

        // ყველა მდგომარეობა — მყარი (opaque) ფერი, გლუვად ინტერპოლირებული hover/press-ს შორის.
        Color fillTop, fillBot, border;
        if (Accent.HasValue)
        {
            var baseTop = ControlPaint.Light(Accent.Value, 0.16f);
            var baseBot = Accent.Value;
            fillTop = Lerp(baseTop, ControlPaint.Light(baseTop, 0.10f), _ha);
            fillBot = Lerp(baseBot, ControlPaint.Light(baseBot, 0.10f), _ha);
            fillTop = Lerp(fillTop, ControlPaint.Dark(fillTop, 0.06f), _pa);
            fillBot = Lerp(fillBot, ControlPaint.Dark(fillBot, 0.06f), _pa);
            border = Color.FromArgb(120, 255, 255, 255);
        }
        else
        {
            Color c = Lerp(Lerp(Theme.Control, Theme.ControlHover, _ha), Theme.ControlDown, _pa);
            fillTop = ControlPaint.Light(c, 0.06f);
            fillBot = c;
            border = Lerp(Theme.Hairline, Theme.Ink(Theme.Light ? 80 : 48), _ha);
        }

        if (Flat)
        {
            fillBot = Accent.HasValue
                ? Color.FromArgb((int)(70 + 40 * _ha), Accent.Value)
                : Theme.Ink((int)(_ha * 26 + _pa * 16));
            border = Color.Transparent;
        }

        // ლურჯ / წითელ ღილაკზე ტექსტი ორივე თემაში თეთრია
        Color fore = Accent.HasValue && !Flat ? Color.FromArgb(244, 246, 250) : Theme.TextPrimary;

        using (var fill = new SolidBrush(fillBot))
            g.FillPath(fill, path);

        using (var pen = new Pen(border, 1f))
            g.DrawPath(pen, path);

        if (string.IsNullOrEmpty(Caption))
        {
            int box = (int)(Math.Min(uw, uh) * 0.56f);
            Icons.DrawOrGlyph(g, Icon, new Rectangle((uw-box)/2, (uh-box)/2, box, box), fore);
        }
        else
        {
            Fonts.ApplyHint(g);   // ← ClearType — ქართული შრიფტი აღარ გამოიყურება "კუთხოვნად"
            using var textBrush = new SolidBrush(fore);
            if (!string.IsNullOrEmpty(Icon))
            {
                int ib = Math.Max(16, (int)(uh * 0.5f));
                var ir = new Rectangle(12, (uh-ib)/2, ib, ib);
                Icons.DrawOrGlyph(g, Icon, ir, fore);
                var tr = new RectangleF(ir.Right+8, 0, uw-ir.Right-16, uh);
                using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                Dpi.DrawString(g, Caption, Fonts.Get(TextSize), textBrush, tr, sf);
            }
            else
            {
                var tr = new RectangleF(0, 0, uw, uh);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                Dpi.DrawString(g, Caption, Fonts.Get(TextSize), textBrush, tr, sf);
            }
        }
    }
}

// ====================== SourceSelector (ლამაზი ჩამოსაშლელი) ======================
public class SourceSelector : Control
{
    private readonly List<CaptureSourceItem> _items = new();
    private int _selectedIndex = -1;
    private bool _hover;
    private DropPopup? _popup;
    private DateTime _popupClosedAt = DateTime.MinValue;

    public event EventHandler? SelectedChanged;
    /// <summary>იძახება სიის გახსნამდე — სიის განახლებისთვის.</summary>
    public event EventHandler? DropDownOpening;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CaptureSourceItem? Selected =>
        (_selectedIndex >= 0 && _selectedIndex < _items.Count) ? _items[_selectedIndex] : null;

    public SourceSelector()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|
                 ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor|
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent; Cursor = Cursors.Hand;
    }

    public void SetItems(List<CaptureSourceItem> items)
    {
        _items.Clear(); _items.AddRange(items);
        _selectedIndex = _items.Count > 0 ? 0 : -1;
        Invalidate();
        SelectedChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>სიის ჩანაცვლება არჩეული წყაროს შენარჩუნებით (სახელით). SelectedChanged მხოლოდ მაშინ,
    /// თუ ძველი არჩევანი აღარ არსებობს.</summary>
    public void ReplaceItems(List<CaptureSourceItem> items)
    {
        var old = Selected;
        string? cur = old?.Name;
        _items.Clear(); _items.AddRange(items);
        // ფანჯარას ჯერ handle-ით ვეძებთ: სათაური იცვლება და ერთნაირიც შეიძლება იყოს
        int idx = old?.IsWindow == true ? _items.FindIndex(i => i.IsWindow && i.Handle == old.Handle) : -1;
        if (idx < 0 && cur != null) idx = _items.FindIndex(i => i.Name == cur);
        _selectedIndex = idx >= 0 ? idx : (_items.Count > 0 ? 0 : -1);
        Invalidate();
        if (idx < 0) SelectedChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>ინდექსის დაყენება UI-ს განახლების გარეშე ორმაგი SelectedChanged-ის თავიდან ასაცილებლად.</summary>
    public void SelectIndex(int idx)
    {
        if (idx < 0 || idx >= _items.Count || idx == _selectedIndex) return;
        _selectedIndex = idx;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover=true;  Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover=false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (_popup != null) { _popup.Close(); return; }
        if ((DateTime.Now - _popupClosedAt).TotalMilliseconds < 260) return;
        DropDownOpening?.Invoke(this, EventArgs.Empty);
        if (_items.Count == 0) return;

        _popup = new DropPopup(new List<CaptureSourceItem>(_items), Math.Max(Dpi.Logical(Width), 320), 380, _selectedIndex);

        // ჭკვიანი პოზიციონირება — ქვევით თუ ადგილი არ არის, ზევით იხსნება
        var screenPt  = PointToScreen(new Point(0, 0));
        var wa        = Screen.FromPoint(screenPt).WorkingArea;
        int popH      = _popup.Height > 0 ? _popup.Height : 200;
        bool goDown   = (screenPt.Y + Height + Dpi.S(5) + popH) <= wa.Bottom;
        var loc = goDown
            ? PointToScreen(new Point(0, Height + Dpi.S(5)))
            : PointToScreen(new Point(0, -popH - Dpi.S(5)));
        loc.X = Math.Max(wa.Left + 8, Math.Min(loc.X, wa.Right - _popup.Width - 8));   // ეკრანიდან არ გავიდეს
        _popup.Location = loc;

        _popup.Picked += idx =>
        {
            _selectedIndex = idx;
            Invalidate();
            SelectedChanged?.Invoke(this, EventArgs.Empty);
        };
        _popup.FormClosed += (s, ev) => { _popup = null; _popupClosedAt = DateTime.Now; };
        _popup.Show(FindForm()); _popup.Activate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode   = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var r = new Rectangle(0, 0, uw-1, uh-1);
        using var path = Draw.RoundedPath(r, 10);

        Color c = _hover ? Theme.FieldHover : Theme.Field;
        using (var fill = new SolidBrush(c))
            g.FillPath(fill, path);
        using (var pen = new Pen(_hover ? Theme.Ink(Theme.Light ? 80 : 48) : Theme.Hairline, 1f))
            g.DrawPath(pen, path);

        string text = Selected == null ? "—" : (Selected.IsWindow && Selected.Title.Length > 0 ? Selected.Title : Selected.Name);

        // icon pill-ში
        int iconSize = 20, iconX = 8, iconY = (uh - iconSize) / 2;
        var sel = Selected;
        Bitmap pillIcon = sel?.Icon ?? (sel != null
            ? AppIconGen.ForItem(sel, Dpi.S(iconSize))
            : AppIconGen.Get("monitor", "M", Dpi.S(iconSize)));
        bool noIcon = sel?.NoIcon == true;
        if (!noIcon)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(pillIcon, iconX, iconY, iconSize, iconSize);
            g.InterpolationMode = InterpolationMode.Default;
        }

        var tr = noIcon ? new Rectangle(12, 0, uw - 36, uh) : new Rectangle(34, 0, uw - 54, uh);
        Dpi.Text(g, text, Fonts.Get(9.5f), tr, Theme.TextPrimary,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);

        // Chevron
        int cx = uw-22, cy2 = uh/2;
        using var cp = new Pen(Theme.TextSecondary, 1.8f) { StartCap=LineCap.Round, EndCap=LineCap.Round };
        g.DrawLines(cp, new PointF[]{ new(cx-5, cy2-2), new(cx, cy2+3), new(cx+5, cy2-2) });

        if (!Enabled)
        {
            using var shade = new SolidBrush(Color.FromArgb(140, Theme.Bg));
            g.FillPath(shade, path);
        }
    }
}

// ====================== DropPopup ======================
public class DropPopup : Form
{
    private readonly List<CaptureSourceItem> _items;
    private readonly List<(string? Header, int Index)> _rows = new();
    private int _hoverRow = -1, _scroll = 0, _selected;
    private const int ItemH = 38, HeadH = 30, Pad = 6, Radius = 14;

    public event Action<int>? Picked;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; }
    }

    public DropPopup(List<CaptureSourceItem> items, int width, int maxHeight, int selected)
    {
        _items = items; _selected = selected;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar   = false;
        StartPosition   = FormStartPosition.Manual;
        TopMost         = true;
        DoubleBuffered  = true;
        BackColor       = Theme.SolidPanel;

        // ჯგუფების სათაურები მხოლოდ წყაროების სიაში (ეკრანი / ღია ფანჯრები)
        bool grouped = items.Count > 0 && !items.Exists(i => i.NoIcon);
        int lastKind = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (grouped)
            {
                int kind = items[i].IsWindow ? 1 : 0;
                if (kind != lastKind)
                {
                    _rows.Add((kind == 0 ? "ეკრანი" : "ღია ფანჯრები", -1));
                    lastKind = kind;
                }
            }
            _rows.Add((null, i));
        }

        int contentH = Pad * 2;
        foreach (var r in _rows) contentH += r.Header != null ? HeadH : ItemH;
        ClientSize = Dpi.Sz(width, Math.Min(contentH, maxHeight));

        // გახსნისას არჩეული ელემენტი ჩანდეს
        int selRow = _rows.FindIndex(r => r.Header == null && r.Index == selected);
        while (selRow >= 0 && _scroll < MaxScroll() && HeightOfRows(_scroll, selRow) > Dpi.Logical(ClientSize.Height) - Pad * 2)
            _scroll++;
    }

    private int HeightOfRows(int from, int to)
    {
        int h = 0;
        for (int r = from; r <= to; r++) h += RowHeight(r);
        return h;
    }

    // ბოლო პოზიცია, რომლის შემდეგაც სია ბოლომდე ჩანს (ცარიელ ადგილამდე აღარ გადაიხვევა)
    private int MaxScroll()
    {
        int s = 0;
        while (s < _rows.Count - 1 && HeightOfRows(s, _rows.Count - 1) > Dpi.Logical(ClientSize.Height) - Pad * 2) s++;
        return s;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), Dpi.S(Radius));
        Region = new Region(p);
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Close(); }

    private int RowHeight(int row) => _rows[row].Header != null ? HeadH : ItemH;

    // მაუსის Y → მწკრივის ინდექსი (გადახვევის გათვალისწინებით)
    private int RowAt(int y)
    {
        int top = Pad;
        for (int r = _scroll; r < _rows.Count; r++)
        {
            int h = RowHeight(r);
            if (y >= top && y < top + h) return r;
            top += h;
            if (top > Dpi.Logical(Height)) break;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int row = RowAt(Dpi.Logical(e.Location).Y);
        if (row >= 0 && _rows[row].Header != null) row = -1;
        if (row != _hoverRow) { _hoverRow = row; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverRow = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int row = RowAt(Dpi.Logical(e.Location).Y);
        if (row >= 0 && _rows[row].Header == null)
        {
            Picked?.Invoke(_rows[row].Index);
            Close();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _scroll = Math.Clamp(_scroll - Math.Sign(e.Delta) * 2, 0, MaxScroll());
        _hoverRow = -1;
        Invalidate(); base.OnMouseWheel(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode   = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using (var bg = new SolidBrush(Theme.SolidPanel))
            g.FillRectangle(bg, new Rectangle(0, 0, uw, uh));

        int y = Pad;
        for (int r = _scroll; r < _rows.Count && y < uh; r++)
        {
            var row = _rows[r];
            int h = RowHeight(r);

            if (row.Header != null)
            {
                Dpi.Text(g, row.Header, Fonts.Get(8.5f, FontStyle.Bold),
                    new Rectangle(16, y + 6, uw - 32, h - 6), Theme.TextFaint,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                y += h; continue;
            }

            int i = row.Index;
            var rect = new Rectangle(Pad, y + 1, uw - Pad * 2, h - 2);
            bool selected = i == _selected, hover = r == _hoverRow;

            if (hover || selected)
            {
                using var path = Draw.RoundedPath(rect, 10);
                using var fill = new SolidBrush(selected
                    ? Color.FromArgb(hover ? 62 : 46, Theme.ActiveBlue)
                    : Theme.Ink(22));
                g.FillPath(fill, path);
            }

            var item = _items[i];
            int textX = rect.X + 12;
            if (!item.NoIcon)
            {
                const int ic = 26;
                var ico = item.Icon ?? AppIconGen.ForItem(item, Dpi.S(ic));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(ico, rect.X + 8, rect.Y + (rect.Height - ic) / 2, ic, ic);
                g.InterpolationMode = InterpolationMode.Default;
                textX = rect.X + 8 + ic + 10;
            }

            int rightPad = selected ? 34 : 12;
            Dpi.Text(g, item.IsWindow && item.Title.Length > 0 ? item.Title : item.Name, Fonts.Get(9.5f),
                new Rectangle(textX, rect.Y, rect.Right - textX - rightPad, rect.Height),
                Theme.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (selected)
            {
                // ✓ — არჩეული ელემენტის ნიშანი
                using var pen = new Pen(Theme.ActiveBlue, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                int cx = rect.Right - 20, cy = rect.Y + rect.Height / 2;
                g.DrawLines(pen, new[] { new Point(cx - 5, cy), new Point(cx - 1, cy + 4), new Point(cx + 6, cy - 4) });
            }
            y += h;
        }

        // თხელი scroll-ინდიკატორი, როცა სია გრძელია
        if (_rows.Count > 1 && (_scroll > 0 || y >= uh))
        {
            float frac = _scroll / (float)Math.Max(1, MaxScroll());
            int barH = 36, barY = Pad + (int)((uh - Pad * 2 - barH) * frac);
            using var sb = new SolidBrush(Theme.Ink(46));
            using var bp = Draw.RoundedPath(new Rectangle(uw - 6, barY, 3, barH), 1);
            g.FillPath(sb, bp);
        }

        using var border = Draw.RoundedPath(new Rectangle(0, 0, uw - 1, uh - 1), Radius);
        using var pen2 = new Pen(Theme.Ink(46), 1f);
        g.DrawPath(pen2, border);
    }
}

// ====================== SegmentedControl (2-4 ვარიანტი) ======================
public class SegmentedControl : Control
{
    private string[] _items = Array.Empty<string>();
    private int _sel;
    public event EventHandler? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] Items { get => _items; set { _items = value ?? Array.Empty<string>(); Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _sel;
        set
        {
            if (value < 0 || value >= _items.Length || value == _sel) return;
            _sel = value; Invalidate(); Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public SegmentedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent; Cursor = Cursors.Hand;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_items.Length == 0 || e.Button != MouseButtons.Left) return;
        int idx = (int)((Dpi.Logical(e.Location).X - 3) / ((Dpi.Logical(Width) - 6f) / _items.Length));
        SelectedIndex = Math.Clamp(idx, 0, _items.Length - 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_items.Length == 0 || uw < 10 || uh < 10) return;

        var track = new Rectangle(0, 0, uw - 1, uh - 1);
        using (var tp = Draw.RoundedPath(track, 10))
        {
            using (var f = new SolidBrush(Theme.Ink(18))) g.FillPath(f, tp);
            using (var p = new Pen(Theme.Hairline, 1f)) g.DrawPath(p, tp);
        }

        float segW = (uw - 6f) / _items.Length;
        var sel = new RectangleF(3 + segW * _sel, 3, segW, uh - 7);
        using (var sp = Draw.RoundedPathF(sel, 8))
        using (var sb = new SolidBrush(Theme.ActiveBlue))
            g.FillPath(sb, sp);

        for (int i = 0; i < _items.Length; i++)
        {
            var r = new Rectangle((int)(3 + segW * i), 0, (int)segW, uh);
            Dpi.Text(g, _items[i], Fonts.Get(9.5f), r,
                i == _sel ? Color.White : Theme.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

// ====================== SwitchRow (წარწერა + ჩამრთველი) ======================
public class SwitchRow : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Hint    { get; set; } = "";

    public event EventHandler? ActiveChanged;

    private bool _active, _hover;
    private float _anim;                 // 0..1 — knob-ის პოზიცია
    private readonly System.Windows.Forms.Timer _t;

    private const int TrackW = 44, TrackH = 24;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            _t.Start();
            ActiveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public SwitchRow()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor    = Cursors.Hand;

        _t = new System.Windows.Forms.Timer { Interval = 12 };
        _t.Tick += (s, e) =>
        {
            float target = _active ? 1f : 0f;
            _anim += (target - _anim) * 0.22f;
            if (MathF.Abs(target - _anim) < 0.004f) { _anim = target; _t.Stop(); }
            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true;  Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e)      { Active = !Active; base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode   = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        bool twoLine = !string.IsNullOrEmpty(Hint);
        int textW = uw - TrackW - 16;

        if (twoLine)
        {
            Dpi.Text(g, Caption, Fonts.Get(10f), new Rectangle(0, 2, textW, uh / 2),
                Theme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis);
            Dpi.Text(g, Hint, Fonts.Get(8.5f), new Rectangle(0, uh / 2, textW, uh / 2 - 2),
                Theme.TextSecondary, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis);
        }
        else
        {
            Dpi.Text(g, Caption, Fonts.Get(10f), new Rectangle(0, 0, textW, uh),
                Theme.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        // ---- switch ----
        var track = new Rectangle(uw - TrackW, (uh - TrackH) / 2, TrackW, TrackH);

        Color off = Theme.SwitchOff;
        Color on  = Theme.ActiveBlue;
        Color tc  = Blend(off, on, _anim);
        if (_hover) tc = ControlPaint.Light(tc, 0.10f);

        using (var br = new SolidBrush(tc))
        using (var tp = Draw.RoundedPath(track, TrackH / 2))
            g.FillPath(br, tp);

        int knob = TrackH - 6;
        float kx = track.X + 3 + (_anim * (TrackW - knob - 6));
        using (var sh = new SolidBrush(Color.FromArgb(60, 0, 0, 0)))
            g.FillEllipse(sh, kx, track.Y + 4, knob, knob);
        using (var kb = new SolidBrush(Color.White))
            g.FillEllipse(kb, kx, track.Y + 3, knob, knob);
    }

    private static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));

    protected override void Dispose(bool disposing) { if (disposing) _t?.Dispose(); base.Dispose(disposing); }
}

// ====================== AppIconGen — iOS-სტილის app icons ======================
public static class AppIconGen
{
    private static readonly Dictionary<string,(Color Top,Color Bot)> Map =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"]   = (Color.FromArgb(66,133,244), Color.FromArgb(24,80,210)),
        ["msedge"]   = (Color.FromArgb(0,166,214),  Color.FromArgb(0,80,168)),
        ["firefox"]  = (Color.FromArgb(255,142,0),   Color.FromArgb(210,50,30)),
        ["opera"]    = (Color.FromArgb(255,80,80),   Color.FromArgb(200,0,40)),
        ["brave"]    = (Color.FromArgb(255,130,50),  Color.FromArgb(200,70,0)),
        ["code"]     = (Color.FromArgb(0,126,219),   Color.FromArgb(0,60,160)),
        ["devenv"]   = (Color.FromArgb(120,70,210),  Color.FromArgb(70,10,150)),
        ["notepad"]  = (Color.FromArgb(85,95,115),   Color.FromArgb(40,48,68)),
        ["explorer"] = (Color.FromArgb(255,180,30),  Color.FromArgb(200,120,0)),
        ["slack"]    = (Color.FromArgb(74,21,75),    Color.FromArgb(40,0,50)),
        ["discord"]  = (Color.FromArgb(88,101,242),  Color.FromArgb(60,70,200)),
        ["spotify"]  = (Color.FromArgb(30,215,96),   Color.FromArgb(0,150,60)),
        ["telegram"] = (Color.FromArgb(0,136,204),   Color.FromArgb(0,90,160)),
        ["obs64"]    = (Color.FromArgb(100,80,200),  Color.FromArgb(60,40,160)),
        ["obs"]      = (Color.FromArgb(100,80,200),  Color.FromArgb(60,40,160)),
        ["zoom"]     = (Color.FromArgb(45,140,255),  Color.FromArgb(0,80,200)),
        ["vlc"]      = (Color.FromArgb(255,140,0),   Color.FromArgb(200,80,0)),
        ["winword"]  = (Color.FromArgb(40,100,200),  Color.FromArgb(0,50,140)),
        ["excel"]    = (Color.FromArgb(0,160,80),    Color.FromArgb(0,100,40)),
        ["powerpnt"] = (Color.FromArgb(210,80,30),   Color.FromArgb(160,40,0)),
        ["mpv"]      = (Color.FromArgb(60,60,82),    Color.FromArgb(28,28,48)),
        ["vlc"]      = (Color.FromArgb(255,140,0),   Color.FromArgb(200,80,0)),
        ["monitor"]  = (Color.FromArgb(46,110,220),  Color.FromArgb(22,66,170)),
        ["region"]   = (Color.FromArgb(0,168,150),   Color.FromArgb(0,110,100)),
    };

    // App name → display letter (smarter than just [0])
    private static readonly Dictionary<string,string> Labels =
        new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"]="G",["msedge"]="E",["firefox"]="Fx",["brave"]="B",["opera"]="O",
        ["code"]="⟨⟩",["devenv"]="VS",["notepad"]="N",["explorer"]="F",
        ["discord"]="D",["slack"]="S",["telegram"]="Tg",["zoom"]="Z",
        ["spotify"]="S",["vlc"]="V",["obs64"]="⏺",["obs"]="⏺",
        ["winword"]="W",["excel"]="X",["powerpnt"]="P",["monitor"]="⊡",["region"]="▭",
    };

    // OnPaint ყოველ ჯერზე ახალ Bitmap-ს ქმნიდა და არასდროს ათავისუფლებდა (GDI ლიკი) — ქეში
    private static readonly Dictionary<(string, string, int), Bitmap> _cache = new();

    public static Bitmap Get(string procName, string title, int size = 22)
    {
        var key = (procName ?? "", title ?? "", size);
        if (!_cache.TryGetValue(key, out var bmp))
        {
            if (_cache.Count > 200) { foreach (var b in _cache.Values) b.Dispose(); _cache.Clear(); }
            bmp = Create(key.Item1, key.Item2, size);
            _cache[key] = bmp;
        }
        return bmp;
    }

    /// <summary>წყაროს ხატულა: მონიტორი/არე — ვექტორული ფილა; ფანჯარა — აპის ფერადი ასო-ფილა.</summary>
    public static Bitmap ForItem(CaptureSourceItem it, int size)
    {
        if (it.IsWindow) return Get(it.ProcName, it.Title, size);

        string kind = it.IsRegion ? "region" : "monitor";
        var key = ("@" + kind, Theme.Light ? "light" : "", size);
        if (_cache.TryGetValue(key, out var cached)) return cached;

        Color accent = it.IsRegion ? Color.FromArgb(20, 184, 166) : Color.FromArgb(66, 133, 244);
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var tile = new RectangleF(0.5f, 0.5f, size - 2f, size - 2f);
            float r = size * 0.28f;
            using (var path = Draw.RoundedPathF(tile, r))
            {
                using (var fill = new SolidBrush(Color.FromArgb(48, accent))) g.FillPath(fill, path);
                using (var pen = new Pen(Color.FromArgb(110, accent), 1f)) g.DrawPath(pen, path);
            }
            int pad = (int)(size * 0.24f);
            Draw.Glyph(g, kind, new Rectangle(pad, pad, size - pad * 2, size - pad * 2),
                Theme.Light ? accent : ControlPaint.Light(accent, 0.45f));
        }
        _cache[key] = bmp;
        return bmp;
    }

    public static Bitmap Create(string procName, string title, int size = 22)
    {
        Color top, bot;
        if (!Map.TryGetValue(procName, out var cv))
            (top, bot) = HashColors(string.IsNullOrEmpty(procName) ? title : procName);
        else (top, bot) = (cv.Top, cv.Bot);

        string lbl = Labels.TryGetValue(procName, out var l) ? l :
                     (procName.Length > 0
                         ? char.ToUpper(procName[0]).ToString()
                         : title.Length > 0 ? char.ToUpper(title[0]).ToString() : "?");

        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode      = SmoothingMode.AntiAlias;
        g.PixelOffsetMode    = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.TextRenderingHint  = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        // ── rounded square — iOS proportion radius ≈ 27% ──
        float r = size * 0.27f;
        using (var path = Draw.RoundedPathF(new RectangleF(0, 0, size-1f, size-1f), r))
        using (var grad = new LinearGradientBrush(new Rectangle(0, 0, size, size), top, bot, LinearGradientMode.Vertical))
            g.FillPath(grad, path);

        // ── ზედა subtle highlight ──
        using (var path = Draw.RoundedPathF(new RectangleF(0, 0, size-1f, size*0.52f), r))
        using (var hi = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
            g.FillPath(hi, path);

        // ── ჩარჩო: ნახევრად-გამჭ. თეთრი ───
        using (var path = Draw.RoundedPathF(new RectangleF(0.5f, 0.5f, size-2f, size-2f), r))
        using (var pen = new Pen(Color.FromArgb(30, 255, 255, 255), 0.8f))
            g.DrawPath(pen, path);

        // ── white label — Graphics.DrawString for precise float centering ──
        bool isEmoji = lbl.Length > 1 || (lbl.Length == 1 && lbl[0] > 127);
        float fontSize = isEmoji ? size * 0.46f : lbl.Length == 1 ? size * 0.46f : size * 0.34f;
        using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sf   = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var wb   = new SolidBrush(Color.FromArgb(242, 255, 255, 255));
        g.DrawString(lbl, font, wb, new RectangleF(0, 0, size, size + 1), sf);

        return bmp;
    }

    // პროცესის სახელიდან consistent ფერი
    private static (Color, Color) HashColors(string name)
    {
        // ჯერ % და მერე Abs — Math.Abs(int.MinValue) გამონაკლისს ისვრის
        int h = Math.Abs((string.IsNullOrEmpty(name) ? 200 :
                          name.ToLower().Aggregate(0, (a,c) => a * 31 + c)) % 360);
        return (HslRgb(h, 0.75f, 0.58f), HslRgb(h, 0.82f, 0.36f));
    }

    private static Color HslRgb(float h, float s, float l)
    {
        float c = (1 - MathF.Abs(2*l-1)) * s;
        float x = c * (1 - MathF.Abs((h/60f) % 2 - 1));
        float m = l - c/2;
        float r2,g2,b2;
        int hi = (int)(h/60) % 6;
        (r2,g2,b2) = hi switch
        { 0=>(c,x,0f),1=>(x,c,0f),2=>(0f,c,x),3=>(0f,x,c),4=>(x,0f,c),_=>(c,0f,x) };
        return Color.FromArgb((int)((r2+m)*255),(int)((g2+m)*255),(int)((b2+m)*255));
    }
}

// ====================== ProButton ======================
public enum ProButtonStyle { Circle, Record, Square }

public class ProButton : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ProButtonStyle Style { get; set; } = ProButtonStyle.Circle;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Glyph { get; set; } = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Active { get; set; } = true;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float Level  { get; set; } = 0f;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color? Accent { get; set; } = null;
    public event EventHandler? ActiveChanged;

    private bool _hover, _down;
    private float _ha;
    private readonly System.Windows.Forms.Timer _hTmr;

    public ProButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent; Cursor = Cursors.Hand;
        _hTmr = new System.Windows.Forms.Timer { Interval = 14 };
        _hTmr.Tick += (_,_) =>
        {
            _ha = Math.Clamp(_ha + (_hover ? 0.14f : -0.14f), 0f, 1f);
            if ((_hover && _ha >= 1f) || (!_hover && _ha <= 0f)) _hTmr.Stop();
            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e) { _hover=true;  _hTmr.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover=false; _down=false; _hTmr.Start(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left){_down=true;Invalidate();} base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e)   { _down=false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnClick(EventArgs e)
    {
        // მარჯვენა / შუა ღილაკი მიკროფონს აღარ თიშავს
        if (e is MouseEventArgs m && m.Button != MouseButtons.Left) return;
        if (Style != ProButtonStyle.Record) { Active=!Active; ActiveChanged?.Invoke(this,e); }
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode   = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var (uw, uh) = Dpi.Begin(g, this);
        var rc = new Rectangle(0, 0, uw-1, uh-1);
        switch (Style)
        {
            case ProButtonStyle.Record: PaintRecord(g, rc); break;
            case ProButtonStyle.Square: PaintSquare(g, rc); break;
            default:                    PaintCircle(g, rc); break;
        }

        if (!Enabled)
        {
            using var shade = new SolidBrush(Color.FromArgb(140, Theme.Bg));
            if (Style == ProButtonStyle.Square)
            {
                using var path = Draw.RoundedPath(rc, Math.Max(8, (int)(uw * 0.28f)));
                g.FillPath(shade, path);
            }
            else g.FillEllipse(shade, rc);
        }
    }

    private Color RaisedFill()
    {
        if (!Active) return Color.FromArgb(150, 229, 233, 247);
        if (_down) return Theme.ControlDown;
        Color a = Theme.Control, b = Theme.ControlHover;
        return Color.FromArgb((int)(a.R + (b.R - a.R) * _ha), (int)(a.G + (b.G - a.G) * _ha), (int)(a.B + (b.B - a.B) * _ha));
    }

    private void PaintCircle(Graphics g, Rectangle rc)
    {
        int uw = rc.Width + 1, uh = rc.Height + 1;   // ლოგიკური ზომა
        if (Theme.Light)
        {
            var body = new RectangleF(2.5f, 1.5f, uw - 6, uh - 6);
            if (Active && !_down) Draw.SoftShadow(g, body, body.Width / 2f);
            using (var b = new SolidBrush(RaisedFill())) g.FillEllipse(b, body);
            using (var p = new Pen(Theme.Ink(Active ? 30 + (int)(26 * _ha) : 22), 1f)) g.DrawEllipse(p, body);
        }
        else
        {
            int a = Active ? (_down ? 30 : (int)(20 + 18*_ha)) : 8;
            using (var b = new SolidBrush(Color.FromArgb(a, 255,255,255))) g.FillEllipse(b, rc);
            using (var p = new Pen(Color.FromArgb(Active ? 40 : 18, 255,255,255), 1f)) g.DrawEllipse(p, rc);
        }

        // green audio level ring
        if (Level > 0.04f)
        {
            float sweep = Math.Min(359.9f, 360f * Level);
            int ga = (int)(120 + 135 * Level);
            float lw = Math.Max(2f, uw * 0.055f);
            using var lp = new Pen(Color.FromArgb(ga, 52, 210, 100), lw)
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(lp, new Rectangle(2, 2, uw-5, uh-5), -90f, sweep);
        }

        int pad = uw/4;
        Draw.Glyph(g, Glyph, new Rectangle(pad, pad, uw-pad*2, uh-pad*2),
            Active ? Theme.TextPrimary : Theme.TextSecondary, Active ? (_hover?0.92f:0.72f) : (_hover?0.75f:0.5f));
    }

    private void PaintSquare(Graphics g, Rectangle rc)
    {
        int uw = rc.Width + 1, uh = rc.Height + 1;   // ლოგიკური ზომა
        int rad = Math.Max(8, (int)(uw * 0.28f));
        Color tint = Accent ?? Color.FromArgb(255, 255, 255);

        int a = Accent.HasValue ? (_down ? 70 : (int)(46 + 30 * _ha))
                                : (_down ? 30 : (int)(14 + 18 * _ha));
        if (Theme.Light)
        {
            var body = new RectangleF(2.5f, 1.5f, uw - 6, uh - 6);
            if (!_down) Draw.SoftShadow(g, body, rad - 2);
            using var path = Draw.RoundedPathF(body, rad - 2);
            using (var b = new SolidBrush(RaisedFill())) g.FillPath(b, path);
            if (Accent.HasValue)
                using (var b = new SolidBrush(Color.FromArgb(a / 2, tint))) g.FillPath(b, path);
            using (var p = new Pen(Accent.HasValue ? Color.FromArgb(105, tint) : Theme.Ink(30 + (int)(26 * _ha)), 1f))
                g.DrawPath(p, path);
        }
        else
        {
            using var path = Draw.RoundedPath(rc, rad);
            using (var b = new SolidBrush(Color.FromArgb(a, tint.R, tint.G, tint.B)))
                g.FillPath(b, path);
            using (var p = new Pen(Color.FromArgb(Accent.HasValue ? 110 : 34, tint.R, tint.G, tint.B), 1f))
                g.DrawPath(p, path);
        }
        int pad = (int)(uw * 0.25f);
        Color icon = !Accent.HasValue ? Theme.TextPrimary
                   : Theme.Light ? tint : ControlPaint.Light(tint, 0.35f);
        Draw.Glyph(g, Glyph, new Rectangle(pad, pad, uw-pad*2, uh-pad*2), icon, _hover ? 1f : 0.80f);
    }

    private void PaintRecord(Graphics g, Rectangle rc)
    {
        int uw = rc.Width + 1, uh = rc.Height + 1;   // ლოგიკური ზომა
        // მკვრივი წითელი წრე თეთრი ცენტრალური წერტილით — გლოსის გარეშე
        float k = _down ? 0.94f : 1f + 0.03f * _ha;
        using (var ring = new Pen(Color.FromArgb((int)(70 + 70 * _ha), 242, 69, 77), 1.5f))
            g.DrawEllipse(ring, rc);
        float pad = uw * 0.12f;
        float cw = (uw - 1 - pad * 2) * k, ch = (uh - 1 - pad * 2) * k;
        var inner = new RectangleF((uw - cw) / 2f, (uh - ch) / 2f, cw, ch);
        Color fill = _down ? Color.FromArgb(214, 52, 60)
                   : Color.FromArgb(242, 69, 77);
        if (_hover && !_down) fill = Color.FromArgb(250, 88, 96);
        using (var b = new SolidBrush(fill)) g.FillEllipse(b, inner);
        float d = inner.Width * 0.30f;
        using (var wb = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
            g.FillEllipse(wb, inner.X + (inner.Width - d) / 2f, inner.Y + (inner.Height - d) / 2f, d, d);
    }

    protected override void Dispose(bool d) { if(d) _hTmr?.Dispose(); base.Dispose(d); }
}

// ====================== VolumeSlider — ხმის სიმაღლე + ცოცხალი დონე ======================
public class VolumeSlider : Control
{
    private int _value = 100;
    private float _level;
    private bool _dragging;

    public event EventHandler? ValueChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, 0, 100);
            if (v == _value) return;
            _value = v; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>შემომავალი ხმის დონე (0..1) — ზოლში მწვანედ ჩანს.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Level
    {
        get => _level;
        set { float v = Math.Clamp(value, 0f, 1f); if (MathF.Abs(v - _level) > 0.004f) { _level = v; Invalidate(); } }
    }

    private const int Knob = 12;
    private const int TextW = 40;
    private int TrackW => Math.Max(1, Dpi.Logical(Width) - TextW - Knob);

    public VolumeSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.Transparent; Cursor = Cursors.Hand;
    }

    private void SetFromX(int x) => Value = (int)Math.Round((x - Knob / 2f) * 100f / TrackW);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus(); _dragging = true; SetFromX(Dpi.Logical(e.Location).X);
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_dragging) SetFromX(Dpi.Logical(e.Location).X); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragging = false; }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Value += Math.Sign(e.Delta) * 5; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        int cy = uh / 2;
        var track = new Rectangle(Knob / 2, cy - 3, TrackW, 6);
        float filled = TrackW * _value / 100f;

        void Bar(float w, Color c)
        {
            if (w < 1f) return;
            using var path = Draw.RoundedPathF(new RectangleF(track.X, track.Y, Math.Max(6f, w), track.Height), 3);
            using var br = new SolidBrush(c);
            g.FillPath(br, path);
        }

        Bar(TrackW, Theme.Ink(28));
        Bar(filled, Color.FromArgb(110, Theme.ActiveBlue));
        Bar(filled * _level, Color.FromArgb(52, 210, 100));

        using (var kb = new SolidBrush(Color.White))
            g.FillEllipse(kb, track.X + filled - Knob / 2f, cy - Knob / 2f, Knob, Knob);
        if (Theme.Light)   // თეთრი სახელური ნათელ ფონზე რომ ჩანდეს
            using (var edge = new Pen(Color.FromArgb(170, Theme.ActiveBlue), 1.4f))
                g.DrawEllipse(edge, track.X + filled - Knob / 2f, cy - Knob / 2f, Knob - 0.5f, Knob - 0.5f);

        Dpi.Text(g, _value + "%", Fonts.Get(8.5f), new Rectangle(uw - TextW, 0, TextW, uh),
            Theme.TextSecondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}

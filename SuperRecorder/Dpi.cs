using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

// ============================================================
// ეკრანის მასშტაბი (100% / 125% / 150% …).
// ინტერფეისი "ლოგიკურ" ერთეულებშია აწყობილი (როგორც 100%-ზე); აქ გადაიყვანება პიქსელებში:
//  · ფანჯრები და კონტროლები — ScaleTree / S / R / Sz
//  · ხელით დახატვა — Begin (Graphics იჭიმება) და Text (ტექსტი პიქსელებში იხატება)
//  · მაუსი — Logical
// ============================================================
public static class Dpi
{
    /// <summary>Windows-ის რეალური მასშტაბი (1.0 = 100%).</summary>
    public static float Screen { get; } = Detect();

    /// <summary>ინტერფეისის მასშტაბი. შესამოწმებლად შეიძლება იძულებით დაყენდეს: SR_UI_SCALE=1.5</summary>
    public static float K { get; } = Forced() ?? Screen;

    private static float Detect()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96f; }
        catch { return 1f; }
    }

    private static float? Forced() =>
        float.TryParse(Environment.GetEnvironmentVariable("SR_UI_SCALE"), NumberStyles.Float,
                       CultureInfo.InvariantCulture, out float k) && k is >= 1f and <= 4f ? k : null;

    public static int S(int value) => (int)MathF.Round(value * K);
    public static float S(float value) => value * K;
    public static Size Sz(int w, int h) => new(S(w), S(h));
    public static Size Sz(Size s) => Sz(s.Width, s.Height);
    // კიდეები ცალ-ცალკე მრგვალდება, რომ მეზობელ ელემენტებს შორის ნაპრალი არ გაჩნდეს
    public static Rectangle R(int x, int y, int w, int h) => Rectangle.FromLTRB(S(x), S(y), S(x + w), S(y + h));
    public static Rectangle R(Rectangle r) => R(r.X, r.Y, r.Width, r.Height);

    public static int Logical(int pixels) => (int)MathF.Round(pixels / K);
    public static Point Logical(Point p) => new((int)MathF.Floor(p.X / K), (int)MathF.Floor(p.Y / K));
    public static Size Logical(Size s) => new(Logical(s.Width), Logical(s.Height));

    /// <summary>ხელით დახატვის დასაწყისი: აბრუნებს კონტროლის ზომას ლოგიკურ ერთეულებში.</summary>
    public static (int Width, int Height) Begin(Graphics g, Control control)
    {
        g.ScaleTransform(K, K);
        return (Logical(control.Width), Logical(control.Height));
    }

    /// <summary>TextRenderer გარდაქმნას არ ითვალისწინებს — არე პიქსელებში გადაგვყავს (შრიფტი თავად იზრდება).</summary>
    public static void Text(Graphics g, string? text, Font font, Rectangle area, Color color, TextFormatFlags flags) =>
        TextRenderer.DrawText(g, text, font, R(area), color, flags);

    public static void DrawString(Graphics g, string text, Font font, Brush brush, RectangleF area, StringFormat format)
    {
        var state = g.Save();
        g.ScaleTransform(1f / K, 1f / K);
        g.DrawString(text, font, brush, new RectangleF(area.X * K, area.Y * K, area.Width * K, area.Height * K), format);
        g.Restore(state);
    }

    /// <summary>ლოგიკურ ერთეულებში აწყობილი ფანჯარა (შვილებიანად) რეალურ ზომაზე გადაჰყავს.</summary>
    public static void ScaleTree(Form form)
    {
        if (K == 1f) return;
        var size = form.ClientSize;
        ScaleChildren(form);
        form.ClientSize = Sz(size);
    }

    private static void ScaleChildren(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            child.Bounds = R(child.Bounds);
            if (child is not ISelfScaled) ScaleChildren(child);
        }
    }
}

/// <summary>კონტროლი, რომელიც შვილებს თვითონ განათავსებს რეალურ ზომებში.</summary>
public interface ISelfScaled { }

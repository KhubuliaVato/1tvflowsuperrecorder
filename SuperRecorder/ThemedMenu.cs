using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// ============================================================
// აპის სტილის მენიუ (მარჯვენა კლიკი, ტრეი, კამერა) — Windows-ის სტანდარტულის ნაცვლად.
// მენიუს ფანჯრები რეალურ პიქსელებში იხატება, ამიტომ ზომები Dpi.S-ით გადადის.
// ============================================================
public sealed class ThemedMenu : ContextMenuStrip
{
    private const int RowH = 36, SepH = 11, IconX = 16, IconSize = 17, TextX = 44, RightSpace = 30,
                      MinW = 190, Edge = 6, Corner = 12;

    private sealed record Look(string Icon, bool Danger);

    public ThemedMenu() => Style(this);

    /// <param name="icon">Draw.Glyph-ის სახელი; ცარიელი — ხატულის გარეშე.</param>
    /// <param name="danger">წითელი (წაშლა, გამორთვა).</param>
    public ToolStripMenuItem AddItem(string text, string icon, EventHandler? click = null, bool danger = false)
    {
        var item = Item(text, icon, danger);
        if (click != null) item.Click += click;
        Items.Add(item);
        return item;
    }

    public static ToolStripMenuItem Item(string text, string icon = "", bool danger = false) =>
        new(text) { Tag = new Look(icon, danger) };

    public void AddSeparator() => Items.Add(new ToolStripSeparator());

    /// <summary>ქვემენიუსაც იგივე იერი; გამოიძახება პუნქტების დამატების შემდეგ.</summary>
    public static void StyleSubmenu(ToolStripMenuItem parent)
    {
        var drop = (ToolStripDropDownMenu)parent.DropDown;
        Style(drop);
        drop.Opening += (_, _) => Arrange(drop);
        drop.SizeChanged += (_, _) => Round(drop);
    }

    private static void Style(ToolStripDropDownMenu menu)
    {
        menu.Renderer = new MenuRenderer();
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = false;
        menu.Font = Fonts.Get(9.5f);
    }

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        base.OnOpening(e);
        Arrange(this);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Round(this);
    }

    // ყველა პუნქტი ერთი სიგანისაა — ყველაზე გრძელი წარწერის მიხედვით
    private static void Arrange(ToolStripDropDownMenu menu)
    {
        menu.BackColor = Theme.SolidPanel;
        int width = Dpi.S(MinW);
        foreach (ToolStripItem item in menu.Items)
            if (item is ToolStripMenuItem)
                width = Math.Max(width, TextRenderer.MeasureText(item.Text, menu.Font).Width + Dpi.S(TextX + RightSpace));
        // Windows პუნქტებს 2 px-დან აწყობს და მენიუს ზომას თვითონ ითვლის (ჩვენს სიგანეს არ ითვალისწინებს),
        // ამიტომ ზომასაც და ზედა-ქვედა შუალედსაც ხელით ვაყენებთ
        const int Top = 2;
        int gap = Math.Max(0, Dpi.S(Edge) - Top), height = Top + gap * 2;
        for (int i = 0; i < menu.Items.Count; i++)
        {
            var item = menu.Items[i];
            item.AutoSize = false;
            item.Margin = new Padding(0, i == 0 ? gap : 0, 0, 0);
            item.Size = new Size(width, Dpi.S(item is ToolStripSeparator ? SepH : RowH));
            height += item.Height;
        }
        menu.AutoSize = false;
        menu.Size = new Size(width, height);
        menu.PerformLayout();
    }

    private static void Round(Control menu)
    {
        if (menu.Width <= 0 || menu.Height <= 0) return;
        using var path = Draw.RoundedPath(new Rectangle(0, 0, menu.Width, menu.Height), Dpi.S(Corner));
        var old = menu.Region;
        menu.Region = new Region(path);
        old?.Dispose();
    }

    private sealed class MenuRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) =>
            e.Graphics.Clear(Theme.SolidPanel);

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Draw.RoundedPath(new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), Dpi.S(Corner));
            using var pen = new Pen(Theme.HairlineHi, 1f);
            g.DrawPath(pen, path);
        }

        // პუნქტის მონაკვეთი მთელ მენიუზე (Graphics-ის ათვლა პუნქტის კუთხიდანაა)
        private static Rectangle Row(ToolStripItem item) =>
            new(-item.Bounds.X, 0, item.Owner!.Width, item.Height);

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || !(e.Item.Selected || e.Item.Pressed)) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var row = Row(e.Item);
            var back = new Rectangle(row.X + Dpi.S(Edge), 1, row.Width - Dpi.S(Edge * 2), row.Height - 2);
            bool danger = e.Item.Tag is Look { Danger: true };
            using var path = Draw.RoundedPath(back, Dpi.S(8));
            using var fill = new SolidBrush(Color.FromArgb(Theme.Light ? 30 : 52,
                                                           danger ? Theme.DangerRed : Theme.ActiveBlue));
            g.FillPath(fill, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var g = e.Graphics;
            var row = Row(e.Item);
            var look = e.Item.Tag as Look;
            Color text = !e.Item.Enabled ? Theme.TextFaint : look?.Danger == true ? Theme.DangerRed : Theme.TextPrimary;

            var slot = new Rectangle(row.X + Dpi.S(IconX), (row.Height - Dpi.S(IconSize)) / 2, Dpi.S(IconSize), Dpi.S(IconSize));
            bool isChecked = e.Item is ToolStripMenuItem { Checked: true };
            string icon = isChecked ? "check" : look?.Icon ?? "";
            if (icon.Length > 0)
                Draw.Glyph(g, icon, slot, isChecked ? Theme.ActiveBlue : look?.Danger == true ? Theme.DangerRed : Theme.IconMuted);

            Fonts.ApplyHint(g);
            TextRenderer.DrawText(g, e.Item.Text, e.TextFont,
                new Rectangle(row.X + Dpi.S(TextX), 0, row.Width - Dpi.S(TextX + 14), row.Height), text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (e.Item == null) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var row = Row(e.Item);
            int x = row.Right - Dpi.S(20), y = row.Height / 2, a = Dpi.S(4);
            using var pen = new Pen(Theme.TextSecondary, Dpi.S(1.7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(pen, new[] { new Point(x - a / 2, y - a), new Point(x + a / 2, y), new Point(x - a / 2, y + a) });
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var row = Row(e.Item);
            using var pen = new Pen(Theme.Hairline, 1f);
            e.Graphics.DrawLine(pen, row.X + Dpi.S(14), row.Height / 2, row.Right - Dpi.S(14), row.Height / 2);
        }
    }
}

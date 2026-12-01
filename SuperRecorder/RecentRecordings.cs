using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

// ============================================================
// აპის მიერ შექმნილი ჩანაწერების ისტორია — %AppData%\SuperRecorder\recordings.json
// ⚠ ფოლდერს განზრახ არ ვასკანერებთ: იქ შეიძლება სხვა ვიდეოებიც იყოს,
//   სიიდან კი წაშლა შესაძლებელია.
// ============================================================
public class RecordingHistory
{
    private const int Max = 100;
    private readonly string _file;
    private readonly List<string> _paths = new();

    public static string DefaultFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SuperRecorder", "recordings.json");

    /// <param name="seedDir">პირველ გაშვებაზე აქედან ემატება აპის ადრინდელი Record_*.mp4 ფაილები.</param>
    public RecordingHistory(string file, string seedDir)
    {
        _file = file;
        try
        {
            if (File.Exists(file))
                _paths.AddRange(JsonSerializer.Deserialize<List<string>>(File.ReadAllText(file)) ?? new());
            else if (Directory.Exists(seedDir))
            {
                _paths.AddRange(new DirectoryInfo(seedDir).GetFiles("Record_*.mp4")
                    .OrderByDescending(f => f.LastWriteTime).Take(Max).Select(f => f.FullName));
                Save();
            }
        }
        catch (Exception ex) { AppLog.Write("RecordingHistory.Load", ex); }
    }

    /// <summary>არსებული ფაილები, ახალი — თავში.</summary>
    public List<string> Existing() => _paths.Where(File.Exists).ToList();

    public void Add(string path)
    {
        Forget(path);
        _paths.Insert(0, path);
        if (_paths.Count > Max) _paths.RemoveRange(Max, _paths.Count - Max);
        Save();
    }

    public void Replace(string oldPath, string newPath)
    {
        int i = _paths.FindIndex(p => Same(p, oldPath));
        if (i < 0) { Add(newPath); return; }
        _paths[i] = newPath;
        Save();
    }

    public void Remove(string path) { Forget(path); Save(); }

    private void Forget(string path) => _paths.RemoveAll(p => Same(p, path));
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_paths));
        }
        catch (Exception ex) { AppLog.Write("RecordingHistory.Save", ex); }
    }
}

// ============================================================
// ესკიზები — Windows-ის shell-იდან (იგივე, რაც Explorer-ში ჩანს)
// ============================================================
static class ShellThumbnail
{
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, [In] ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);

    public static Bitmap? Get(string path, int width, int height)
    {
        IShellItemImageFactory? factory = null;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory) != 0) return null;
            if (factory.GetImage(new SIZE { cx = width, cy = height }, 0, out IntPtr h) != 0) return null;
            try { return Image.FromHbitmap(h); }
            finally { DeleteObject(h); }
        }
        catch { return null; }
        finally { if (factory != null) Marshal.ReleaseComObject(factory); }
    }
}

// ============================================================
// ბოლო ჩანაწერების სია: ორმაგი კლიკი — გახსნა, მარჯვენა კლიკი / ⋯ — მენიუ
// ============================================================
public class RecentList : Control
{
    private const int RowH = 62, ThumbW = 80, ThumbH = 45;

    private sealed record Item(string Path, string Name, string Info);

    private readonly List<Item> _items = new();
    private readonly Dictionary<string, Bitmap?> _thumbs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ThemedMenu _menu = new();
    private readonly ToolTip _tips = new() { InitialDelay = 600 };
    private int _scroll, _hover = -1, _menuRow = -1;

    public event Action<string>? OpenRequested;
    public event Action<string>? RevealRequested;
    public event Action<string>? RenameRequested;
    public event Action<string>? TrimRequested;
    public event Action<string>? DeleteRequested;

    public int Count => _items.Count;

    public RecentList()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;

        void Entry(string text, string icon, Func<Action<string>?> handler, bool danger = false) =>
            _menu.AddItem(text, icon, (_, _) =>
            {
                if (_menuRow >= 0 && _menuRow < _items.Count) handler()?.Invoke(_items[_menuRow].Path);
            }, danger);
        Entry("გახსნა", "start", () => OpenRequested);
        Entry("ფოლდერში ჩვენება", "folder", () => RevealRequested);
        Entry("მოჭრა…", "scissors", () => TrimRequested);
        Entry("გადარქმევა", "rename", () => RenameRequested);
        _menu.AddSeparator();
        Entry("წაშლა (ურნაში)", "trash", () => DeleteRequested, danger: true);
        _menu.Closed += (_, _) => Invalidate();
    }

    public void SetFiles(IEnumerable<string> paths)
    {
        _items.Clear();
        foreach (var p in paths)
        {
            try
            {
                var f = new FileInfo(p);
                string size = f.Length >= 1L << 30 ? $"{f.Length / (double)(1L << 30):0.0} GB"
                            : $"{Math.Max(0.1, f.Length / (double)(1 << 20)):0.0} MB";
                _items.Add(new Item(p, System.IO.Path.GetFileNameWithoutExtension(p),
                    $"{f.LastWriteTime:dd.MM HH:mm}  ·  {size}"));
            }
            catch { }
        }
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        _hover = -1;
        Invalidate();
        LoadThumbnails();
    }

    private int VisibleRows => Math.Max(1, Dpi.Logical(Height) / RowH);
    private int MaxScroll => Math.Max(0, _items.Count - VisibleRows);

    // ესკიზების გენერაციას დრო სჭირდება — ცალკე STA thread-ზე (shell COM-ის მოთხოვნა)
    private void LoadThumbnails()
    {
        var missing = _items.Select(i => i.Path).Where(p => !_thumbs.ContainsKey(p)).ToList();
        if (missing.Count == 0) return;
        foreach (var p in missing) _thumbs[p] = null;

        if (!IsHandleCreated) { foreach (var p in missing) _thumbs.Remove(p); return; }
        var worker = new Thread(() =>
        {
            foreach (var path in missing)
            {
                var bmp = ShellThumbnail.Get(path, Dpi.S(ThumbW * 2), Dpi.S(ThumbH * 2));
                if (bmp == null) continue;
                try
                {
                    BeginInvoke(new Action(() => { _thumbs[path] = bmp; Invalidate(); }));
                }
                catch { bmp.Dispose(); return; }   // ფანჯარა უკვე დაიხურა
            }
        }) { IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        BeginInvoke(new Action(LoadThumbnails));
    }

    private int RowAt(int y)
    {
        int row = _scroll + y / RowH;
        return y >= 0 && row < _items.Count ? row : -1;
    }

    private Rectangle MoreRect(int row) =>
        new(Dpi.Logical(Width) - 30, (row - _scroll) * RowH + (RowH - 24) / 2, 22, 24);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int row = RowAt(Dpi.Logical(e.Location).Y);
        Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
        if (row == _hover) return;
        _hover = row;
        _tips.SetToolTip(this, row >= 0 ? _items[row].Name + "\nორმაგი კლიკი — გახსნა" : "");
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        int row = RowAt(Dpi.Logical(e.Location).Y);
        if (row < 0) return;
        if (e.Button == MouseButtons.Right || (e.Button == MouseButtons.Left && MoreRect(row).Contains(Dpi.Logical(e.Location))))
        {
            _menuRow = row;
            _menu.Show(this, e.Location);
            Invalidate();
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        int row = RowAt(Dpi.Logical(e.Location).Y);
        if (e.Button == MouseButtons.Left && row >= 0 && !MoreRect(row).Contains(Dpi.Logical(e.Location)))
            OpenRequested?.Invoke(_items[row].Path);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _scroll = Math.Clamp(_scroll - Math.Sign(e.Delta), 0, MaxScroll);
        _hover = -1;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var (uw, uh) = Dpi.Begin(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                     TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

        if (_items.Count == 0)
        {
            Dpi.Text(g, "ჩანაწერები ჯერ არ არის", Fonts.Get(9f),
                new Rectangle(0, 0, uw, 60), Theme.TextFaint,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        for (int row = _scroll; row < _items.Count && (row - _scroll + 1) * RowH <= uh; row++)
        {
            int y = (row - _scroll) * RowH;
            if (row == _hover || (_menu.Visible && row == _menuRow))
            {
                using var path = Draw.RoundedPath(new Rectangle(0, y + 2, uw - 6, RowH - 4), 10);
                using var fill = new SolidBrush(Theme.Light ? Color.FromArgb(215, 255, 255, 255) : Theme.Ink(20));
                g.FillPath(fill, path);
            }

            var thumb = new Rectangle(6, y + (RowH - ThumbH) / 2, ThumbW, ThumbH);
            using (var back = new SolidBrush(Theme.Thumb)) g.FillRectangle(back, thumb);
            if (_thumbs.TryGetValue(_items[row].Path, out var bmp) && bmp != null)
            {
                float scale = Math.Min((float)thumb.Width / bmp.Width, (float)thumb.Height / bmp.Height);
                int w = (int)(bmp.Width * scale), h = (int)(bmp.Height * scale);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(bmp, thumb.X + (thumb.Width - w) / 2, thumb.Y + (thumb.Height - h) / 2, w, h);
            }

            int tx = thumb.Right + 10, tw = uw - tx - 34;
            Dpi.Text(g, _items[row].Name, Fonts.Get(9f),
                new Rectangle(tx, thumb.Y + 2, tw, 20), Theme.TextPrimary, Line);
            Dpi.Text(g, _items[row].Info, Fonts.Get(7.5f),
                new Rectangle(tx, thumb.Y + 24, tw + 24, 18), Theme.TextSecondary, Line);

            if (row == _hover)
                Dpi.Text(g, "⋯", Fonts.Get(12f, FontStyle.Bold), MoreRect(row), Theme.TextPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        if (MaxScroll > 0)
        {
            const int barH = 36;
            int barY = (int)((uh - barH) * (_scroll / (float)MaxScroll));
            using var sb = new SolidBrush(Theme.Ink(46));
            g.FillRectangle(sb, uw - 3, barY, 3, barH);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var b in _thumbs.Values) b?.Dispose();
            _thumbs.Clear();
            _menu.Dispose();
            _tips.Dispose();
        }
        base.Dispose(disposing);
    }
}

// ============================================================
// ჩანაწერთან მოქმედებები
// ============================================================
public static class RecordingActions
{
    public static void Open(IWin32Window owner, string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "ფაილის გახსნა ვერ მოხერხდა:\n" + ex.Message, "Super Recorder",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>დადასტურების შემდეგ ფაილი ურნაში გადადის. true — წაიშალა.</summary>
    public static bool Recycle(IWin32Window owner, string path)
    {
        if (MessageBox.Show(owner, $"გადავიტანო ურნაში?\n\n{Path.GetFileName(path)}", "Super Recorder",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return false;
        try
        {
            // AllDialogs: თუ ურნაში გადატანა შეუძლებელია, Windows სამუდამო წაშლამდე ცალკე იკითხავს
            FileSystem.DeleteFile(path, UIOption.AllDialogs, RecycleOption.SendToRecycleBin,
                UICancelOption.DoNothing);
            return !File.Exists(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "წაშლა ვერ მოხერხდა:\n" + ex.Message, "Super Recorder",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }
}

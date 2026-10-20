using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Drawing;

public class CaptureSourceItem
{
    public string Name { get; set; } = "";
    public IntPtr Handle { get; set; }
    public string DeviceName { get; set; } = "";
    public bool IsWindow { get; set; }
    /// <summary>ხელით არჩეული არე (region).</summary>
    public bool IsRegion { get; set; }
    /// <summary>სიაში ხატულის გარეშე (მაგ. აუდიო მოწყობილობები).</summary>
    public bool NoIcon { get; set; }
    public Bitmap? Icon  { get; set; }
    /// <summary>ფანჯრის სათაური პრეფიქსის გარეშე (აიკონის ასოსთვის).</summary>
    public string Title { get; set; } = "";
    /// <summary>პროცესის სახელი (chrome, code...) — აიკონის ფერისთვის.</summary>
    public string ProcName { get; set; } = "";

    public override string ToString() => Name;
}

public static class WindowHelper
{
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc enumFunc, int lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int value, int size);

    private const int GWL_EXSTYLE        = -20;
    private const int WS_EX_TOOLWINDOW   = 0x00000080;
    private const int DWMWA_CLOAKED      = 14;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, int lParam);

    private static string GetProcName(IntPtr hWnd)
    {
        try
        {
            GetWindowThreadProcessId(hWnd, out uint pid);
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return ""; }
    }

    // Windows 10/11-ზე "ჩუმი" UWP ფანჯრები (Settings, Calculator...) visible-ად ჩანს, მაგრამ cloaked-ია
    private static bool IsCloaked(IntPtr hWnd) =>
        DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int v, sizeof(int)) == 0 && v != 0;

    public static Rectangle GetWindowRectangle(IntPtr hWnd)
    {
        if (GetWindowRect(hWnd, out RECT rect))
        {
            return new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        }
        return Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
    }

    public static List<CaptureSourceItem> GetSources()
    {
        var sources = new List<CaptureSourceItem>();

        int screenIndex = 1;
        foreach (var screen in Screen.AllScreens)
        {
            sources.Add(new CaptureSourceItem
            {
                Name = $"მონიტორი {screenIndex++}",
                DeviceName = screen.DeviceName,
                Title = "M",
                IsWindow = false
            });
        }

        sources.Add(new CaptureSourceItem
        {
            Name = "არე — ხელით არჩევა",
            Title = "R",
            IsRegion = true
        });

        EnumWindows((hWnd, lParam) =>
        {
            if (!IsWindowVisible(hWnd) || IsIconic(hWnd) || IsCloaked(hWnd)) return true;
            if ((GetWindowLong(hWnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;

            int length = GetWindowTextLength(hWnd);
            if (length <= 0) return true;

            var builder = new StringBuilder(length + 1);
            GetWindowText(hWnd, builder, builder.Capacity);
            string title = builder.ToString();

            if (title != "Program Manager" && title != "Start" && !title.Contains("Super Recorder"))
            {
                sources.Add(new CaptureSourceItem
                {
                    Name = $"პროგრამა: {title}",
                    Title = title,
                    ProcName = GetProcName(hWnd),
                    Handle = hWnd,
                    IsWindow = true
                });
            }
            return true;
        }, 0);

        return sources;
    }
}

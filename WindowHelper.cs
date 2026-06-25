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

    public override string ToString() => Name;
}

public static class WindowHelper
{
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc enumFunc, int lParam);

    [DllImport("user32.dll")]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, int lParam);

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
                Name = $"🖥️ მონიტორი {screenIndex++} ({(screen.Primary ? "მთავარი" : "დამხმარე")})",
                DeviceName = screen.DeviceName,
                IsWindow = false
            });
        }

        EnumWindows((hWnd, lParam) =>
        {
            if (IsWindowVisible(hWnd))
            {
                int length = GetWindowTextLength(hWnd);
                if (length > 0)
                {
                    var builder = new StringBuilder(length + 1);
                    GetWindowText(hWnd, builder, builder.Capacity);
                    string title = builder.ToString();

                    if (title != "Program Manager" && title != "Start" && !title.Contains("Super Recorder"))
                    {
                        sources.Add(new CaptureSourceItem
                        {
                            Name = $"📄 პროგრამა: {title}",
                            Handle = hWnd,
                            IsWindow = true
                        });
                    }
                }
            }
            return true;
        }, 0);

        return sources;
    }
}
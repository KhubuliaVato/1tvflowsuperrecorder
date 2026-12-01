using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

// ჩუმი catch-ების ნაცვლად — შეცდომები იწერება %AppData%\SuperRecorder\log.txt-ში
public static class AppLog
{
    public static void Write(string where, Exception ex)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SuperRecorder");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "log.txt"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}: {ex.Message}\n");
        }
        catch { }
    }
}

// ============================================================
// მუდმივი პარამეტრები — %AppData%\SuperRecorder\settings.json
// ============================================================
public class AppSettings
{
    private static readonly string Dir  = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SuperRecorder");
    private static readonly string File_ = Path.Combine(Dir, "settings.json");

    [JsonInclude] public string SavePath       { get; set; } = DefaultSavePath();
    [JsonInclude] public bool   MicEnabled     { get; set; } = true;   // ← მიკროფონი ნაგულისხმევად ჩართული
    [JsonInclude] public bool   SpeakerEnabled { get; set; } = true;
    [JsonInclude] public bool   AskFileName    { get; set; } = false;
    [JsonInclude] public bool   ShowViewer     { get; set; } = true;   // სქრინშოტის viewer ფანჯარა
    [JsonInclude] public string LastSourceName { get; set; } = "";     // ბოლოს არჩეული წყარო (მონიტ./ფანჯარა)
    [JsonInclude] public int    Fps             { get; set; } = 30;    // 30 / 60
    [JsonInclude] public int    Quality         { get; set; } = 1;     // 0 დაბალი · 1 საშუალო · 2 მაღალი
    [JsonInclude] public bool   HardwareEncoding{ get; set; } = false;
    [JsonInclude] public bool   ShowCursor      { get; set; } = true;
    [JsonInclude] public bool   ClickHighlight  { get; set; } = true;
    [JsonInclude] public int    CountdownSeconds{ get; set; } = 3;     // 0 = გამორთული
    [JsonInclude] public bool   PlaySounds      { get; set; } = true;
    [JsonInclude] public string MicDeviceId     { get; set; } = "";    // ცარიელი = სისტემის default
    [JsonInclude] public string SpeakerDeviceId { get; set; } = "";
    [JsonInclude] public bool   LargeWindow     { get; set; } = true;  // false = კომპაქტური ზოლი
    [JsonInclude] public bool   LightTheme      { get; set; } = false; // false = Dark, true = Light
    [JsonInclude] public bool   CrashProtection { get; set; } = true;  // fragmented MP4
    // მიმდინარე ჩაწერის ფაილი; გაშვებისას შევსებული ნიშნავს, რომ წინა ჩაწერა გათიშვით შეწყდა
    [JsonInclude] public string UnfinishedRecording { get; set; } = "";
    [JsonInclude] public bool   DrawingTools    { get; set; } = true;  // ხატვის პანელი ჩაწერისას
    [JsonInclude] public int    MicVolume       { get; set; } = 100;   // 0..100
    [JsonInclude] public int    SpeakerVolume   { get; set; } = 100;
    // კამერის ფანჯარა (ჩართულობა განზრახ არ ინახება — კამერა თავისით არ უნდა ჩაირთოს)
    [JsonInclude] public string CameraDeviceId  { get; set; } = "";    // ცარიელი = პირველი კამერა
    [JsonInclude] public int    CameraWidth     { get; set; } = 360;
    [JsonInclude] public bool   CameraCircle    { get; set; } = false;
    [JsonInclude] public bool   CameraMirror    { get; set; } = false;

    public static string DefaultSavePath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>ფოლდერი, რომელშიც რეალურად შეიძლება ჩაწერა. თუ არჩეული დროებით მიუწვდომელია
    /// (მაგ. გამოერთებული დისკი) — ნაგულისხმევს აბრუნებს, არჩევანს კი არ ცვლის.</summary>
    public string ResolveSaveDir()
    {
        try { Directory.CreateDirectory(SavePath); return SavePath; }
        catch (Exception ex)
        {
            AppLog.Write("AppSettings.ResolveSaveDir", ex);
            string def = DefaultSavePath();
            Directory.CreateDirectory(def);
            return def;
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (System.IO.File.Exists(File_))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(System.IO.File.ReadAllText(File_));
                if (s != null)
                {
                    if (string.IsNullOrWhiteSpace(s.SavePath)) s.SavePath = DefaultSavePath();
                    return s;
                }
            }
        }
        catch (Exception ex) { AppLog.Write("AppSettings.Load", ex); }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            System.IO.File.WriteAllText(File_,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { AppLog.Write("AppSettings.Save", ex); }
    }
}

// ============================================================
// Explorer-ის გახსნა და ფაილის მონიშვნა
// ============================================================
public static class Shell
{
    // SHOpenFolderAndSelectItems — არსებული Explorer-ის ფანჯარას იყენებს,
    // ახლის გახსნის ნაცვლად. /select, explorer.exe ყოველთვის ახალს ხსნიდა.
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ILCreateFromPathW(string pszPath);

    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(
        IntPtr pidlFolder, uint cidl,
        [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[]? apidl,
        uint dwFlags);

    [DllImport("shell32.dll")]
    private static extern void ILFree(IntPtr pidl);

    public static void Reveal(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                IntPtr pidl = ILCreateFromPathW(filePath);
                if (pidl != IntPtr.Zero)
                {
                    try   { SHOpenFolderAndSelectItems(pidl, 0, null, 0); }
                    finally { ILFree(pidl); }
                    return;
                }
            }
            // fallback — ფოლდერი მაინც გავხსნათ
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"")
                    { UseShellExecute = true });
        }
        catch { }
    }
}
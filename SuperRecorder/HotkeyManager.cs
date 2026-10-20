using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;

public class HotkeyBinding
{
    [JsonInclude] public string ActionId   { get; set; } = "";
    [JsonInclude] public string ActionName { get; set; } = "";
    [JsonInclude] public uint   Modifiers  { get; set; }
    [JsonInclude] public int    VKey       { get; set; }
}

public class HotkeyManager
{
    public const string ACT_SCREENSHOT = "screenshot";
    public const string ACT_RECORD     = "record";
    public const string ACT_PAUSE      = "pause";
    public const string ACT_STOP       = "stop";

    private static readonly string SettingsDir  = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SuperRecorder");
    private static readonly string SettingsPath = Path.Combine(SettingsDir, "hotkeys.json");

    public List<HotkeyBinding> Bindings { get; private set; } = Default();

    public static List<HotkeyBinding> Default() => new()
    {
        new() { ActionId = ACT_SCREENSHOT, ActionName = "სქრინშოტი",        Modifiers = 0, VKey = (int)Keys.F9  },
        new() { ActionId = ACT_RECORD,     ActionName = "ჩაწერის დაწყება",   Modifiers = 0, VKey = (int)Keys.F10 },
        new() { ActionId = ACT_PAUSE,      ActionName = "პაუზა / გაგრძელება", Modifiers = 0, VKey = (int)Keys.F11 },
        new() { ActionId = ACT_STOP,       ActionName = "ჩაწერის გაჩერება",   Modifiers = 0, VKey = (int)Keys.F8  },
    };

    public void Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var loaded = JsonSerializer.Deserialize<List<HotkeyBinding>>(File.ReadAllText(SettingsPath));
            if (loaded != null && loaded.Count == 4)
            {
                // F12 Windows-ში debugger-ისთვისაა დარეზერვებული და RegisterHotKey-ით არ რეგისტრირდება
                foreach (var b in loaded)
                    if (b.Modifiers == 0 && b.VKey == (int)Keys.F12) b.VKey = (int)Keys.F8;
                Bindings = loaded;
            }
        }
        catch (Exception ex) { AppLog.Write("HotkeyManager.Load", ex); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            File.WriteAllText(SettingsPath,
                JsonSerializer.Serialize(Bindings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { AppLog.Write("HotkeyManager.Save", ex); }
    }

    private IntPtr _hwnd;
    private int _baseId = 200;
    private readonly Dictionary<int, string> _ids = new();

    /// <summary>აბრუნებს იმ ქმედებების სიას, რომელთა კლავიშის რეგისტრაცია ვერ მოხერხდა
    /// (სხვა პროგრამას უკავია ან ორჯერ არის მითითებული).</summary>
    public List<string> Register(IntPtr hwnd)
    {
        var failed = new List<string>();
        _hwnd = hwnd;
        UnregisterAll();
        int id = _baseId;
        foreach (var b in Bindings)
        {
            if (b.VKey == 0) { id++; continue; }
            if (Native.RegisterHotKey(hwnd, id, b.Modifiers | Native.MOD_NOREPEAT, (uint)b.VKey))
                _ids[id] = b.ActionId;
            else
                failed.Add($"{b.ActionName} — {FormatKey(b.Modifiers, b.VKey)}");
            id++;
        }
        return failed;
    }

    /// <summary>ორი ქმედება ერთსა და იმავე კლავიშზე ხომ არ არის.</summary>
    public static bool HasDuplicates(IEnumerable<HotkeyBinding> bindings)
    {
        var seen = new HashSet<(uint, int)>();
        foreach (var b in bindings)
            if (b.VKey != 0 && !seen.Add((b.Modifiers, b.VKey))) return true;
        return false;
    }

    public void UnregisterAll()
    {
        foreach (var id in _ids.Keys) Native.UnregisterHotKey(_hwnd, id);
        _ids.Clear();
    }

    public string? ActionFor(int id) => _ids.TryGetValue(id, out var a) ? a : null;

    public static string FormatKey(uint mods, int vkey)
    {
        if (vkey == 0) return "—";
        var p = new List<string>();
        if ((mods & Native.MOD_CONTROL) != 0) p.Add("Ctrl");
        if ((mods & Native.MOD_ALT)     != 0) p.Add("Alt");
        if ((mods & Native.MOD_SHIFT)   != 0) p.Add("Shift");
        if ((mods & Native.MOD_WIN)     != 0) p.Add("Win");
        p.Add(KeyName((Keys)vkey));
        return string.Join("+", p);
    }

    private static string KeyName(Keys k)
    {
        switch (k)
        {
            case Keys.Oemplus:     return "=";
            case Keys.OemMinus:    return "-";
            case Keys.Oemcomma:    return ",";
            case Keys.OemPeriod:   return ".";
            case Keys.OemSemicolon:return ";";
            case Keys.OemQuestion: return "/";
            case Keys.Oemtilde:    return "`";
            case Keys.OemOpenBrackets:  return "[";
            case Keys.OemCloseBrackets: return "]";
            case Keys.OemPipe:     return "\\";
            case Keys.OemQuotes:   return "'";
            case Keys.Return:      return "Enter";
            case Keys.Next:        return "PageDown";
            case Keys.Prior:       return "PageUp";
            case Keys.Back:        return "Backspace";
            case Keys.Capital:     return "CapsLock";
        }
        if (k >= Keys.D0 && k <= Keys.D9) return ((int)k - (int)Keys.D0).ToString();
        return k.ToString();
    }
}
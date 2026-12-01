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

    // ხატვის ხელსაწყოები და გადიდება — მუშაობს მხოლოდ ჩაწერისას; რეგისტრაციას თვითონ
    // AnnotationOverlay და ZoomController აკეთებენ
    public const string TOOL_PEN     = "tool.pen";
    public const string TOOL_MARKER  = "tool.marker";
    public const string TOOL_LASER   = "tool.laser";
    public const string TOOL_LINE    = "tool.line";
    public const string TOOL_ARROW   = "tool.arrow";
    public const string TOOL_RECT    = "tool.rect";
    public const string TOOL_ELLIPSE = "tool.ellipse";
    public const string TOOL_TEXT    = "tool.text";
    public const string TOOL_NUMBER  = "tool.number";
    public const string TOOL_ERASER  = "tool.eraser";
    public const string TOOL_UNDO    = "tool.undo";
    public const string TOOL_CLEAR   = "tool.clear";
    public const string ZOOM_TOGGLE  = "zoom.toggle";
    public const string ZOOM_IN      = "zoom.in";
    public const string ZOOM_OUT     = "zoom.out";

    private static readonly string SettingsDir  = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SuperRecorder");
    private static readonly string SettingsPath = Path.Combine(SettingsDir, "hotkeys.json");
    private static readonly string ToolsPath    = Path.Combine(SettingsDir, "toolkeys.json");

    public List<HotkeyBinding> Bindings { get; private set; } = Default();

    public static List<HotkeyBinding> Default() => new()
    {
        new() { ActionId = ACT_SCREENSHOT, ActionName = "სქრინშოტი",        Modifiers = 0, VKey = (int)Keys.F9  },
        new() { ActionId = ACT_RECORD,     ActionName = "ჩაწერის დაწყება",   Modifiers = 0, VKey = (int)Keys.F10 },
        new() { ActionId = ACT_PAUSE,      ActionName = "პაუზა / გაგრძელება", Modifiers = 0, VKey = (int)Keys.F11 },
        new() { ActionId = ACT_STOP,       ActionName = "ჩაწერის გაჩერება",   Modifiers = 0, VKey = (int)Keys.F8  },
    };

    public List<HotkeyBinding> Tools { get; private set; } = DefaultTools();

    // Alt განზრახაა: უბრალო ციფრი სხვა პროგრამაში აკრეფას "შეჭამდა"
    public static List<HotkeyBinding> DefaultTools()
    {
        static HotkeyBinding Alt(string id, string name, Keys key) =>
            new() { ActionId = id, ActionName = name, Modifiers = 1 /* MOD_ALT */, VKey = (int)key };
        return new()
        {
            Alt(TOOL_PEN,     "ფანქარი",      Keys.D1),
            Alt(TOOL_MARKER,  "მარკერი",      Keys.D2),
            Alt(TOOL_LASER,   "ლაზერი",       Keys.D3),
            Alt(TOOL_LINE,    "ხაზი",         Keys.D4),
            Alt(TOOL_ARROW,   "ისარი",        Keys.D5),
            Alt(TOOL_RECT,    "ოთხკუთხედი",   Keys.D6),
            Alt(TOOL_ELLIPSE, "ოვალი",        Keys.D7),
            Alt(TOOL_TEXT,    "ტექსტი",       Keys.D8),
            Alt(TOOL_NUMBER,  "ნომერი",       Keys.D9),
            Alt(TOOL_ERASER,  "საშლელი",      Keys.D0),
            Alt(TOOL_UNDO,    "გაუქმება",     Keys.Back),
            Alt(TOOL_CLEAR,   "ყველას წაშლა", Keys.Delete),
            Alt(ZOOM_TOGGLE,  "ლუპა",         Keys.Z),
            Alt(ZOOM_IN,      "ლუპა +",       Keys.Oemplus),
            Alt(ZOOM_OUT,     "ლუპა −",       Keys.OemMinus),
        };
    }

    public void Load()
    {
        LoadTools();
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

    // შენახულიდან მხოლოდ კლავიშები აიღება ActionId-ით — ახალი ხელსაწყო რესეტის კლავიშს მიიღებს
    private void LoadTools()
    {
        try
        {
            if (!File.Exists(ToolsPath)) return;
            var loaded = JsonSerializer.Deserialize<List<HotkeyBinding>>(File.ReadAllText(ToolsPath));
            if (loaded == null) return;
            foreach (var tool in Tools)
            {
                var saved = loaded.Find(b => b.ActionId == tool.ActionId);
                if (saved == null) continue;
                tool.Modifiers = saved.Modifiers;
                tool.VKey      = saved.VKey;
            }
        }
        catch (Exception ex) { AppLog.Write("HotkeyManager.LoadTools", ex); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Bindings, options));
            File.WriteAllText(ToolsPath, JsonSerializer.Serialize(Tools, options));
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
        UnregisterAll();      // ძველი handle-ით, სანამ ახალს ჩავწერთ
        _hwnd = hwnd;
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

    /// <summary>პირველი წყვილი, რომელსაც ერთი და იგივე კლავიში აქვს (ან null).</summary>
    public static (HotkeyBinding First, HotkeyBinding Second)? FindDuplicate(IEnumerable<HotkeyBinding> bindings)
    {
        var seen = new Dictionary<(uint, int), HotkeyBinding>();
        foreach (var b in bindings)
            if (b.VKey != 0 && !seen.TryAdd((b.Modifiers, b.VKey), b)) return (seen[(b.Modifiers, b.VKey)], b);
        return null;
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
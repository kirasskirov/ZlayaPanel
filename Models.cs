using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace ZlayaPanel;

public enum PanelMode { Normal, Clear, Blur, Acrylic, Solid }

/// <summary>Стиль: форма дока, режим системной панели и цвет по умолчанию.</summary>
public sealed record StylePreset(
    string Id, string Name, string Category, string Tagline,
    PanelMode Mode, string DefaultAccent, bool Light,
    double DockRadius, double DockAlpha, bool Glow, bool NoBackground,
    string WallA, string WallB)
{
    public static readonly StylePreset[] All =
    {
        new StylePreset("night",    "Ночь",    "Тёмные",  "Тёмный",     PanelMode.Acrylic, "#FF5A4E", false, 22, 0.92, false, false, "#1B1030", "#4A1020"),
        new StylePreset("graphite", "Графит",  "Тёмные",  "Плоский",    PanelMode.Solid,   "#8AB4FF", false, 10, 0.94, false, false, "#1E2A38", "#0E1520"),
        new StylePreset("neon",     "Неон",    "Цветные", "Свечение",   PanelMode.Blur,    "#00E5FF", false, 16, 0.92, true,  false, "#06101E", "#1A0040"),
        new StylePreset("glass",    "Стекло",  "Цветные", "Прозрачный", PanelMode.Acrylic, "#9ED0FF", false, 24, 0.45, false, false, "#2A6FA8", "#C27A9A"),
        new StylePreset("agate",    "Агат",    "Цветные", "Бирюзовый",  PanelMode.Blur,    "#34D3BF", false, 14, 0.92, false, false, "#06201F", "#0B3A36"),
        new StylePreset("sunset",   "Закат",   "Цветные", "Тёплый",     PanelMode.Acrylic, "#FF8A4C", false, 20, 0.80, false, false, "#3B1050", "#E0573A"),
        new StylePreset("minimal",  "Минимал", "Тёмные",  "Без фона",   PanelMode.Clear,   "#EDEDF2", false, 0,  0.0,  false, true,  "#15151A", "#2A2A33"),
        new StylePreset("paper",    "Бумага",  "Светлые", "Светлый",    PanelMode.Solid,   "#3B6EF5", true,  12, 0.90, false, false, "#D9DDE6", "#AAB4C6"),
    };

    public static StylePreset ById(string? id) => All.FirstOrDefault(p => p.Id == id) ?? All[0];
}

public sealed class AppConfig
{
    public string StyleId { get; set; } = "night";
    public string? CustomAccent { get; set; }
    public bool PaintPanel { get; set; } = true;
    public bool PaintDock { get; set; } = true;
    public bool PaintUi { get; set; } = true;
    public List<string> SavedColors { get; set; } = new() { "#FF5A4E", "#00E5FF", "#7BE0A0", "#C9A0FF", "#FFD166" };

    public bool Active { get; set; }
    public bool DockEnabled { get; set; } = true;
    public bool HideSystemPanel { get; set; } = true;
    public List<int> DisabledMonitors { get; set; } = new();

    public bool SyncStart { get; set; } = true;
    public bool StartAlignLeft { get; set; }
    public bool StartButton { get; set; } = true;

    public List<string> StartPinned { get; set; } = new();
    public bool SoundButton { get; set; } = true;
    public bool WinKeyStart { get; set; } = true;
    public bool HoverPreview { get; set; } = true;

    public int IconSize { get; set; } = 48;
    public double Magnification { get; set; } = 1.6;
    public List<string> DockItems { get; set; } = new();

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ZlayaPanel", "config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new AppConfig();
        }
        catch { }
        return new AppConfig();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public AppConfig Clone() =>
        JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(this)) ?? new AppConfig();
}

/// <summary>Автозапуск вместе с Windows (раздел реестра текущего пользователя).</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ZlayaPanel";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
                key.SetValue(ValueName, "\"" + exe + "\" --minimized");
        }
        else
        {
            key.DeleteValue(ValueName, false);
        }
    }
}

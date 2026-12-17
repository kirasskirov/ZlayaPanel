using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace ZlayaPanel;

/// <summary>Где стоит док: от этого зависит, где появятся «Пуск», звук и предпросмотр.</summary>
public sealed record DockAnchor(
    double MonLeft, double MonTop, double MonW, double MonH,
    double WindowTop, double BarTop, double BarLeft, bool AlignLeft, double CenterX);

/// <summary>Иконки загружаются в фоне и кэшируются, чтобы интерфейс не подвисал.</summary>
internal static class IconCache
{
    private static readonly ConcurrentDictionary<string, Task<BitmapSource?>> Map = new(StringComparer.OrdinalIgnoreCase);

    public static Task<BitmapSource?> GetAsync(string path) =>
        Map.GetOrAdd(path, p => Task.Run(() => Native.LoadIconForDock(p)));
}

public sealed record StartApp(string Name, string Path, string Glyph = "\uE7C3");

public static class Builtins
{
    private static List<StartApp>? _cache;

    public static List<StartApp> All() => _cache ??= Build();

    private static List<StartApp> Build()
    {
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string sys = Environment.SystemDirectory;
        return new List<StartApp>
        {
            new("Параметры", "ms-settings:", "\uE713"),
            new("Microsoft Store", "ms-windows-store:", "\uE719"),
            new("Проводник", System.IO.Path.Combine(win, "explorer.exe"), "\uE8B7"),
            new("Блокнот", System.IO.Path.Combine(sys, "notepad.exe"), "\uE70B"),
            new("Калькулятор", System.IO.Path.Combine(sys, "calc.exe"), "\uE8EF"),
            new("Paint", System.IO.Path.Combine(sys, "mspaint.exe"), "\uE790"),
            new("Командная строка", System.IO.Path.Combine(sys, "cmd.exe"), "\uE756"),
        };
    }
}

/// <summary>Список программ из меню «Пуск» (ярлыки .lnk).</summary>
public static class AppIndex
{
    private static List<StartApp>? _all;

    public static async Task<List<StartApp>> GetAllAsync()
    {
        _all ??= await Task.Run(Scan);
        return _all;
    }

    private static List<StartApp> Scan()
    {
        var roots = new[]
        {
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
        };

        var map = new Dictionary<string, StartApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(file);
                    if (IsJunk(name)) continue;
                    map.TryAdd(name, new StartApp(name, file));
                }
            }
            catch { }
        }
        return map.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static bool IsJunk(string name) =>
        name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)
        || name.Contains("удалить", StringComparison.OrdinalIgnoreCase)
        || name.Contains("readme", StringComparison.OrdinalIgnoreCase);

    /// <summary>Имя и значок-замена для пути из списка закреплённых.</summary>
    public static StartApp Describe(string path)
    {
        var builtin = Builtins.All().FirstOrDefault(b => string.Equals(b.Path, path, StringComparison.OrdinalIgnoreCase));
        if (builtin != null) return builtin;
        return new StartApp(System.IO.Path.GetFileNameWithoutExtension(path), path);
    }
}

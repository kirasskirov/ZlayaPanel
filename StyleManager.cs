using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ZlayaPanel;

/// <summary>
/// Config — то, что редактируется в окне; Applied — то, что реально применено к системе.
/// Система меняется только по кнопке «Применить стиль».
/// </summary>
public sealed class StyleManager
{
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<int, DockWindow> _docks = new();
    private string _monSig = "";
    private bool _panelStyled;
    private bool _hidden;
    private bool? _origAlignLeft;
    private bool? _alignApplied;
    private StartWindow? _start;
    private SoundWindow? _sound;
    private PreviewWindow? _preview;
    private WinKeyHook? _hook;

    public AppConfig Config { get; }
    public AppConfig? Applied { get; private set; }
    public StylePreset AppliedPreset => StylePreset.ById(Applied?.StyleId);
    public Theme AppliedDockTheme => ThemeService.DockTheme(Applied ?? Config, AppliedPreset);

    public event Action? SettingsRequested;
    public event Action? ExitRequested;
    public event Action? DockItemsChanged;

    public StyleManager(AppConfig config)
    {
        Config = config;

        // Если прошлый запуск закрылся аварийно и панель осталась скрытой — вернуть её.
        Native.SetTaskbarVisible(true);

        if (Config.DockItems.Count == 0)
            Config.DockItems.AddRange(DefaultItems());

        // Раз в секунду: Explorer мог сбросить эффект, мониторы могли поменяться.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();

        if (Config.Active) ApplyCurrent();
    }

    public void ApplyCurrent()
    {
        Config.Active = true;
        Applied = Config.Clone();
        Reconcile();
        Config.Save();
    }

    public void Revert()
    {
        Applied = null;
        Config.Active = false;
        Reconcile();
        Config.Save();
    }

    private void Reconcile()
    {
        SyncDocks();
        ApplyTaskbar();
        ApplyStartSync();
        UpdateHook();
    }

    private static string MonitorSignature(List<MonitorRect> monitors) =>
        string.Join("|", monitors.Select(m => $"{m.Left},{m.Top},{m.Right},{m.Bottom}"));

    private int _tick;

    private void Tick()
    {
        if (MonitorSignature(Native.GetMonitors()) != _monSig) SyncDocks();
        // Системную панель переприменяем раз в 5 секунд: Explorer сбрасывает её редко.
        if (++_tick % 5 == 0) ApplyTaskbar();
    }

    /// <summary>По одному доку на каждый включённый монитор.</summary>
    private void SyncDocks()
    {
        var monitors = Native.GetMonitors();
        _monSig = MonitorSignature(monitors);

        var keep = new HashSet<int>();
        if (Applied != null && Applied.DockEnabled)
        {
            for (int i = 0; i < monitors.Count; i++)
            {
                if (Applied.DisabledMonitors.Contains(i)) continue;
                keep.Add(i);

                if (_docks.TryGetValue(i, out var existing))
                {
                    existing.Rebuild(monitors[i]);
                }
                else
                {
                    var dock = new DockWindow(this, monitors[i]);
                    dock.SettingsRequested += () => SettingsRequested?.Invoke();
                    dock.ExitRequested += () => ExitRequested?.Invoke();
                    _docks[i] = dock;
                    dock.Show();
                }
            }
        }

        foreach (int i in _docks.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            try { _docks[i].Close(); } catch { }
            _docks.Remove(i);
        }
    }

    private void ApplyTaskbar()
    {
        var taskbars = Native.GetTaskbars();

        bool hide = Applied != null && Applied.DockEnabled && Applied.HideSystemPanel;
        if (hide)
        {
            foreach (var h in taskbars) Native.SetVisible(h, false);
            _hidden = true;
        }
        else if (_hidden)
        {
            foreach (var h in taskbars) Native.SetVisible(h, true);
            _hidden = false;
        }

        var mode = Applied == null ? PanelMode.Normal : AppliedPreset.Mode;
        if (mode == PanelMode.Normal)
        {
            if (_panelStyled)
            {
                foreach (var h in taskbars) Native.SetAccent(h, AccentState.Normal, 0);
                _panelStyled = false;
            }
            return;
        }

        var theme = ThemeService.PanelTheme(Applied!, AppliedPreset);
        AccentState state;
        byte alpha;
        switch (mode)
        {
            case PanelMode.Clear: state = AccentState.Transparent; alpha = 0; break;
            case PanelMode.Blur: state = AccentState.Blur; alpha = 0x99; break;
            case PanelMode.Acrylic: state = AccentState.Acrylic; alpha = 0xB4; break;
            default: state = AccentState.Gradient; alpha = 0xFF; break;
        }

        uint abgr = ToAbgr(theme.Bg, alpha);
        foreach (var h in taskbars) Native.SetAccent(h, state, abgr);
        _panelStyled = true;
    }

    /// <summary>Выравнивание «Пуска» и дока по одной стороне (центр или слева).</summary>
    private void ApplyStartSync()
    {
        if (Applied != null && Applied.SyncStart)
        {
            _origAlignLeft ??= Native.GetTaskbarAlignLeft();
            if (_alignApplied != Applied.StartAlignLeft)
            {
                Native.SetTaskbarAlignLeft(Applied.StartAlignLeft);
                _alignApplied = Applied.StartAlignLeft;
            }
        }
        else
        {
            RestoreAlign();
        }
    }

    private void RestoreAlign()
    {
        if (_origAlignLeft is bool original && _alignApplied != null)
            Native.SetTaskbarAlignLeft(original);
        _origAlignLeft = null;
        _alignApplied = null;
    }

    // ---------- «Пуск», звук, предпросмотр ----------

    public PreviewWindow Preview => _preview ??= new PreviewWindow();
    public PreviewWindow? PreviewIfAny => _preview;

    public void ToggleStart(DockAnchor anchor)
    {
        _sound?.HidePanel();
        Preview.HideNow();
        _start ??= new StartWindow(this);
        _start.Toggle(anchor);
    }

    public void ToggleSound(DockAnchor anchor)
    {
        _start?.HidePanel();
        Preview.HideNow();
        _sound ??= new SoundWindow(this);
        _sound.Toggle(anchor);
    }

    /// <summary>Звук из значка в трее: у дока, а если дока нет — у правого нижнего угла.</summary>
    public void ShowSoundFromTray()
    {
        var dock = _docks.Values.FirstOrDefault();
        if (dock != null)
        {
            ToggleSound(dock.GetAnchor());
            return;
        }

        var monitors = Native.GetMonitors();
        if (monitors.Count == 0) return;
        double sc = Native.SystemScale;
        var m = monitors[0];
        double left = m.Left / sc, top = m.Top / sc, w = m.Width / sc, h = m.Height / sc;
        ToggleSound(new DockAnchor(left, top, w, h, top + h - 90, top + h - 60, left, false, left + w - 260));
    }

    private void ToggleStartAtCursor()
    {
        if (_docks.Count == 0) return;

        var (x, y) = Native.CursorPos();
        var dock = _docks.Values.FirstOrDefault(d => x >= d.Monitor.Left && x < d.Monitor.Right && y >= d.Monitor.Top && y < d.Monitor.Bottom)
                   ?? _docks.Values.First();
        ToggleStart(dock.GetAnchor());
    }

    private void UpdateHook()
    {
        bool want = Applied != null && Applied.DockEnabled && Applied.StartButton && Applied.WinKeyStart;
        if (want && _hook == null)
        {
            _hook = new WinKeyHook(
                () => Applied != null && Applied.DockEnabled && Applied.StartButton && Applied.WinKeyStart && _docks.Count > 0,
                ToggleStartAtCursor);
        }
        else if (!want && _hook != null)
        {
            _hook.Dispose();
            _hook = null;
        }
    }

    /// <summary>Размер иконок и увеличение применяются сразу, без кнопки «Применить».</summary>
    public void SetDockSizes(int iconSize, double magnification)
    {
        Config.IconSize = iconSize;
        Config.Magnification = magnification;
        if (Applied != null)
        {
            Applied.IconSize = iconSize;
            Applied.Magnification = magnification;
            foreach (var dock in _docks.Values) dock.RefreshNow();
        }
        Config.Save();
    }

    public void SetStartPinned(List<string> paths)
    {
        Config.StartPinned = paths.ToList();
        if (Applied != null) Applied.StartPinned = paths.ToList();
        Config.Save();
    }

    public void PinStart(string path)
    {
        if (!Config.StartPinned.Any(p => Same(p, path))) Config.StartPinned.Add(path);
        if (Applied != null && !Applied.StartPinned.Any(p => Same(p, path))) Applied.StartPinned.Add(path);
        Config.Save();
    }

    public void UnpinStart(string path)
    {
        Config.StartPinned.RemoveAll(p => Same(p, path));
        Applied?.StartPinned.RemoveAll(p => Same(p, path));
        Config.Save();
    }

    public void PinItem(string path)
    {
        if (!Config.DockItems.Any(p => Same(p, path))) Config.DockItems.Add(path);
        if (Applied != null && !Applied.DockItems.Any(p => Same(p, path))) Applied.DockItems.Add(path);
        Config.Save();
        DockItemsChanged?.Invoke();
    }

    public void UnpinItem(string path)
    {
        Config.DockItems.RemoveAll(p => Same(p, path));
        Applied?.DockItems.RemoveAll(p => Same(p, path));
        Config.Save();
        DockItemsChanged?.Invoke();
    }

    /// <summary>Вернуть системную панель, закрыть доки, восстановить выравнивание.</summary>
    public void Shutdown()
    {
        _timer.Stop();

        _hook?.Dispose();
        _hook = null;
        foreach (var w in new Window?[] { _start, _sound, _preview })
        {
            try { w?.Close(); } catch { }
        }
        _start = null;
        _sound = null;
        _preview = null;

        foreach (var dock in _docks.Values)
        {
            try { dock.Close(); } catch { }
        }
        _docks.Clear();

        foreach (var h in Native.GetTaskbars())
        {
            Native.SetVisible(h, true);
            if (_panelStyled) Native.SetAccent(h, AccentState.Normal, 0);
        }

        RestoreAlign();
        _panelStyled = false;
        _hidden = false;
        Config.Save();
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static uint ToAbgr(Color c, byte alpha) =>
        ((uint)alpha << 24) | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;

    private static List<string> DefaultItems()
    {
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string sys = Environment.SystemDirectory;
        var candidates = new[]
        {
            Path.Combine(win, "explorer.exe"),
            Path.Combine(sys, "notepad.exe"),
            Path.Combine(sys, "calc.exe"),
            Path.Combine(sys, "mspaint.exe"),
            Path.Combine(sys, "cmd.exe"),
        };
        return candidates.Where(p => File.Exists(p)).ToList();
    }
}

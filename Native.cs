using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ZlayaPanel;

public enum AccentState
{
    Normal = 0,
    Gradient = 1,
    Transparent = 2,
    Blur = 3,
    Acrylic = 4
}

public sealed record RunningApp(IntPtr Hwnd, string Title, string ExePath);

/// <summary>Монитор в пикселях (как его видит система).</summary>
public sealed record MonitorRect(int Left, int Top, int Right, int Bottom, bool IsPrimary)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    private static readonly Dictionary<uint, string?> PathCache = new();

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint GW_OWNER = 4;
    private const int SW_RESTORE = 9;
    private const uint WM_CLOSE = 0x0010;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int DWMWA_CLOAKED = 14;

    [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? windowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int count);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[]? ids, uint count, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx, cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWM_THUMBNAIL_PROPERTIES
    {
        public uint dwFlags;
        public RECT rcDestination;
        public RECT rcSource;
        public byte opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
        [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);

    // ---------- Мониторы ----------

    /// <summary>Все мониторы; основной — первый.</summary>
    public static List<MonitorRect> GetMonitors()
    {
        var list = new List<MonitorRect>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref RECT rect, IntPtr data) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (GetMonitorInfo(hMon, ref info))
            {
                var r = info.rcMonitor;
                list.Add(new MonitorRect(r.Left, r.Top, r.Right, r.Bottom, (info.dwFlags & 1) != 0));
            }
            return true;
        }, IntPtr.Zero);

        return list.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.Left).ToList();
    }

    /// <summary>Масштаб системы (1.0 = 96 dpi): пиксели делим на него и получаем единицы WPF.</summary>
    public static double SystemScale
    {
        get
        {
            try { return Math.Max(1.0, GetDpiForSystem() / 96.0); }
            catch { return 1.0; }
        }
    }

    // ---------- Системная панель задач ----------

    public static List<IntPtr> GetTaskbars()
    {
        var list = new List<IntPtr>();
        var main = FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) list.Add(main);

        var secondary = IntPtr.Zero;
        while ((secondary = FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            list.Add(secondary);

        return list;
    }

    public static void SetAccent(IntPtr hwnd, AccentState state, uint abgrColor)
    {
        var accent = new AccentPolicy { AccentState = state, AccentFlags = 2, GradientColor = abgrColor };
        int size = Marshal.SizeOf(accent);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = 19, Data = ptr, SizeOfData = size };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static void SetVisible(IntPtr hwnd, bool visible) => ShowWindow(hwnd, visible ? 5 : 0);

    public static void SetTaskbarVisible(bool visible)
    {
        foreach (var h in GetTaskbars()) SetVisible(h, visible);
    }

    /// <summary>Док не попадает в Alt+Tab и не забирает фокус.</summary>
    public static void MakeToolWindow(IntPtr hwnd)
    {
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    /// <summary>Нажать и отпустить клавишу Win — открывается меню «Пуск».</summary>
    public static void PressStart()
    {
        const byte VK_LWIN = 0x5B;
        const uint KEYEVENTF_KEYUP = 0x0002;
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    // ---------- Открытые окна ----------

    public static List<RunningApp> GetRunningApps()
    {
        if (PathCache.Count > 512) PathCache.Clear();
        var result = new List<RunningApp>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        uint self = (uint)Environment.ProcessId;
        string[] skipClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsCloaked(hwnd)) return true;

            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            bool isToolWindow = (ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0;
            if (isToolWindow) return true;
            if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (ex & WS_EX_APPWINDOW) == 0) return true;

            if (skipClasses.Contains(GetClass(hwnd))) return true;

            string title = GetTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title)) return true;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == self) return true;

            if (!PathCache.TryGetValue(pid, out string? path))
            {
                path = GetExePath(pid);
                PathCache[pid] = path;
            }
            if (path == null || !seen.Add(path)) return true;

            result.Add(new RunningApp(hwnd, title, path));
            return true;
        }, IntPtr.Zero);

        return result;
    }

    public static void Activate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        SetForegroundWindow(hwnd);
    }

    public static void CloseWindow(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    private static bool IsCloaked(IntPtr hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    private static string GetTitle(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string GetClass(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string? GetExePath(uint pid)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            return QueryFullProcessImageName(handle, 0, sb, ref size) ? sb.ToString(0, (int)size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    // ---------- Выравнивание «Пуска» и значков (Windows 11) ----------

    private const string AdvancedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    public static bool GetTaskbarAlignLeft()
    {
        using var key = Registry.CurrentUser.OpenSubKey(AdvancedKey);
        return key?.GetValue("TaskbarAl") is int v && v == 0;
    }

    public static void SetTaskbarAlignLeft(bool left)
    {
        using var key = Registry.CurrentUser.OpenSubKey(AdvancedKey, true);
        key?.SetValue("TaskbarAl", left ? 0 : 1, RegistryValueKind.DWord);
    }

    // ---------- Иконки приложений ----------

    private static BitmapSource? FromHIcon(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero) return null;
        try
        {
            var bmp = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    // ---------- Окна дока: «Пуск», звук, предпросмотр ----------

    /// <summary>Убрать окно из Alt+Tab (фокус оно забирать может).</summary>
    public static void HideFromAltTab(IntPtr hwnd)
    {
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW);
    }

    /// <summary>Скруглённые углы окна в Windows 11 (в Windows 10 просто не действует).</summary>
    public static void RoundCorners(IntPtr hwnd)
    {
        int value = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref value, sizeof(int));
    }

    public static (int x, int y) CursorPos()
    {
        GetCursorPos(out POINT p);
        return (p.X, p.Y);
    }

    public static string? GetProcessPath(uint pid) => GetExePath(pid);

    /// <summary>Живая миниатюра чужого окна внутри нашего. Возвращает 0, если окно не поддерживает показ.</summary>
    public static IntPtr ThumbRegister(IntPtr dest, IntPtr src, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (DwmRegisterThumbnail(dest, src, out IntPtr thumb) != 0 || thumb == IntPtr.Zero) return IntPtr.Zero;
        if (DwmQueryThumbnailSourceSize(thumb, out SIZE size) == 0)
        {
            width = size.cx;
            height = size.cy;
        }
        return thumb;
    }

    public static void ThumbUpdate(IntPtr thumb, int left, int top, int right, int bottom)
    {
        var props = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = 0x1 | 0x4 | 0x8 | 0x10,   // область, прозрачность, видимость, только клиентская часть
            rcDestination = new RECT { Left = left, Top = top, Right = right, Bottom = bottom },
            opacity = 255,
            fVisible = true,
            fSourceClientAreaOnly = true
        };
        DwmUpdateThumbnailProperties(thumb, ref props);
    }

    public static void ThumbUnregister(IntPtr thumb)
    {
        if (thumb != IntPtr.Zero) DwmUnregisterThumbnail(thumb);
    }

    /// <summary>Уменьшаем крупную иконку заранее: масштабирование при каждом кадре становится дешевле.</summary>
    public static BitmapSource Downscale(BitmapSource src, int max = 128)
    {
        if (src.PixelWidth <= max) return src;
        double scale = (double)max / src.PixelWidth;
        var small = new TransformedBitmap(src, new System.Windows.Media.ScaleTransform(scale, scale));
        small.Freeze();
        return small;
    }

    public static BitmapSource? LoadIconForDock(string path)
    {
        var icon = LoadIcon(path);
        return icon == null ? null : Downscale(icon);
    }

    private static BitmapSource? ExtractIcon(string file, int index)
    {
        try
        {
            var handles = new IntPtr[1];
            if (PrivateExtractIcons(file, index, 256, 256, handles, null, 1, 0) == 1)
                return FromHIcon(handles[0]);
        }
        catch { }
        return null;
    }

    private static BitmapSource? ShellIcon(string path)
    {
        try
        {
            const uint SHGFI_ICON = 0x100;
            var info = new SHFILEINFO();
            SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON);
            return FromHIcon(info.hIcon);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Ярлык .lnk → (файл со значком, номер значка).</summary>
    private static (string file, int index)? ResolveShortcut(string lnk)
    {
        try
        {
            Type? type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;

            dynamic shell = Activator.CreateInstance(type)!;
            dynamic shortcut = shell.CreateShortcut(lnk);
            string location = Environment.ExpandEnvironmentVariables(((string?)shortcut.IconLocation ?? "").Trim());
            string target = (string?)shortcut.TargetPath ?? "";

            if (location.Length > 0 && !location.StartsWith(","))
            {
                int comma = location.LastIndexOf(',');
                string file = (comma > 0 ? location.Substring(0, comma) : location).Trim('"', ' ');
                int index = 0;
                if (comma > 0) int.TryParse(location.Substring(comma + 1), out index);
                if (File.Exists(file)) return (file, index);
            }
            if (File.Exists(target)) return (target, 0);
        }
        catch { }
        return null;
    }

    /// <summary>Иконка файла или ярлыка: сначала крупная (256 px), потом обычная системная.</summary>
    public static BitmapSource? LoadIcon(string path)
    {
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var resolved = ResolveShortcut(path);
            if (resolved != null)
            {
                var (file, index) = resolved.Value;
                return ExtractIcon(file, index) ?? ShellIcon(file) ?? ShellIcon(path);
            }
            return ShellIcon(path);
        }

        return ExtractIcon(path, 0) ?? ShellIcon(path);
    }
}

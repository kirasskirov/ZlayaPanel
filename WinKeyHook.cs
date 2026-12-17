using System.Runtime.InteropServices;
using System.Windows;

namespace ZlayaPanel;

/// <summary>
/// Перехват одиночного нажатия клавиши Win: вместо системного «Пуска» открывается наш.
/// Сочетания (Win+E, Win+D и т.п.) работают как обычно.
/// </summary>
internal sealed class WinKeyHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const uint VK_LWIN = 0x5B;
    private const uint VK_RWIN = 0x5C;
    private const uint LLKHF_INJECTED = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    private readonly HookProc _proc;          // держим ссылку, чтобы сборщик мусора не удалил делегат
    private readonly Func<bool> _enabled;
    private readonly Action _onWin;
    private IntPtr _hook;
    private bool _winDown;
    private bool _combo;

    public WinKeyHook(Func<bool> enabled, Action onWin)
    {
        _enabled = enabled;
        _onWin = onWin;
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
    }

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0)
            {
                var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if ((k.flags & LLKHF_INJECTED) == 0)
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                    bool isWin = k.vkCode == VK_LWIN || k.vkCode == VK_RWIN;

                    if (isWin)
                    {
                        if (down)
                        {
                            if (!_winDown)
                            {
                                _winDown = true;
                                _combo = false;
                            }
                        }
                        else if (up)
                        {
                            bool alone = _winDown && !_combo;
                            _winDown = false;
                            if (alone && _enabled())
                            {
                                // Фиктивная клавиша превращает нажатие в «сочетание», и Windows не открывает свой «Пуск».
                                keybd_event(0xE8, 0, 0, UIntPtr.Zero);
                                keybd_event(0xE8, 0, 2, UIntPtr.Zero);
                                Application.Current?.Dispatcher.BeginInvoke(_onWin);
                            }
                        }
                    }
                    else if (down && _winDown)
                    {
                        _combo = true;
                    }
                }
            }
        }
        catch { }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}

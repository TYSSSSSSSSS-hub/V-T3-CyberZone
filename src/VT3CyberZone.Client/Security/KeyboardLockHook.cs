using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VT3CyberZone.Client.Security;

internal enum KeyboardGuardMode
{
    Off = 0,
    /// <summary>Khi đang ở màn hình khóa: chặn Win, Alt+Tab, Alt+Esc, Alt+F4, Ctrl+Esc, Ctrl+Shift+Esc.</summary>
    FullLockScreen = 1,
    /// <summary>Khi hội viên đã đăng nhập: dùng máy bình thường nhưng chặn Ctrl+Shift+Esc (Task Manager) và Win+X (Menu Admin).</summary>
    SessionAdminBlock = 2
}

internal static class KeyboardLockHook
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;

    private const int VK_TAB = 0x09;
    private const int VK_ESCAPE = 0x1B;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    private const int VK_F4 = 0x73;
    private const int VK_X = 0x58;
    private const int LLKHF_ALTDOWN = 0x20;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    private static LowLevelKeyboardProc? _proc;
    private static IntPtr _hookId = IntPtr.Zero;
    private static KeyboardGuardMode _mode = KeyboardGuardMode.Off;

    public static void SetMode(KeyboardGuardMode mode)
    {
        _mode = mode;
        if (mode == KeyboardGuardMode.Off)
        {
            Disable();
            return;
        }

        if (_hookId == IntPtr.Zero)
        {
            _proc = HookCallback;
            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            var moduleHandle = curModule is not null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
            _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, moduleHandle, 0);
        }
    }

    public static void Enable() => SetMode(KeyboardGuardMode.FullLockScreen);

    public static void Disable()
    {
        _mode = KeyboardGuardMode.Off;
        if (_hookId == IntPtr.Zero)
            return;

        UnhookWindowsHookEx(_hookId);
        _hookId = IntPtr.Zero;
        _proc = null;
    }

    private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (_mode != KeyboardGuardMode.Off
            && nCode >= 0
            && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
        {
            int vkCode = Marshal.ReadInt32(lParam);
            int flags = Marshal.ReadInt32(lParam, 8);
            bool altDown = (flags & LLKHF_ALTDOWN) != 0;
            bool ctrlDown = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            bool shiftDown = (GetAsyncKeyState(0x10) & 0x8000) != 0;
            bool winDown = (GetAsyncKeyState(VK_LWIN) & 0x8000) != 0 || (GetAsyncKeyState(VK_RWIN) & 0x8000) != 0;

            // Luôn chặn Ctrl + Shift + Esc (mở nhanh Task Manager) ở cả 2 chế độ
            if (ctrlDown && shiftDown && vkCode == VK_ESCAPE)
                return (IntPtr)1;

            // Chặn Win + X (Menu Admin của Windows: Device Manager, Disk Management, Terminal Admin...)
            if (winDown && vkCode == VK_X)
                return (IntPtr)1;

            if (_mode == KeyboardGuardMode.FullLockScreen)
            {
                if (vkCode is VK_LWIN or VK_RWIN)
                    return (IntPtr)1;

                if (altDown && vkCode is VK_TAB or VK_ESCAPE or VK_F4)
                    return (IntPtr)1;

                if (ctrlDown && vkCode == VK_ESCAPE)
                    return (IntPtr)1;
            }
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
}

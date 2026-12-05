using VT3CyberZone.Client.Forms;
using VT3CyberZone.Client.Security;

namespace VT3CyberZone.Client;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "VT3CyberZone.Client.LockAgent.SingleInstance", out bool isNewInstance);
        if (!isNewInstance)
        {
            return;
        }

        ApplicationConfiguration.Initialize();

        AppDomain.CurrentDomain.ProcessExit += (_, _) => ReleaseGuards();
        Application.ApplicationExit += (_, _) => ReleaseGuards();

        // Kích hoạt chặn Task Manager & các công cụ Admin ngay khi khởi chạy App Máy Khách
        SystemRestrictionGuard.Enable();

        string? relockAlert = null;

        try
        {
            while (true)
            {
                KeyboardLockHook.SetMode(KeyboardGuardMode.FullLockScreen);
                using var lockForm = new LockScreenForm(relockAlert);
                var lockResult = lockForm.ShowDialog();

                // Chỉ thoát hẳn ứng dụng khi Quản trị viên xác thực qua Ctrl + Shift + Q
                if (lockResult == DialogResult.Abort)
                {
                    break;
                }

                if (lockResult == DialogResult.OK && lockForm.LoggedInSession is { } session)
                {
                    // Mở khóa màn hình để khách sử dụng máy bình thường,
                    // nhưng VẪN giữ chế độ chặn Task Manager & phím tắt Admin (Ctrl+Shift+Esc, Win+X)
                    KeyboardLockHook.SetMode(KeyboardGuardMode.SessionAdminBlock);

                    using var sessionBar = new SessionBarForm(session);
                    sessionBar.ShowDialog();
                    relockAlert = sessionBar.RelockMessage;
                }
            }
        }
        finally
        {
            ReleaseGuards();
        }
    }

    private static void ReleaseGuards()
    {
        KeyboardLockHook.Disable();
        SystemRestrictionGuard.Disable();
    }
}

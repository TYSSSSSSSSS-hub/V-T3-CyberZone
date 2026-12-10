using System.Text;
using VT3CyberZone.Client.Forms;
using VT3CyberZone.Client.Security;

namespace VT3CyberZone.Client;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Chế độ tiến trình canh gác kép (--guardian <mainPid>)
        if (args.Length >= 2
            && args[0].Equals("--guardian", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(args[1], out int watchedPid))
        {
            AntiCheatGuard.RunGuardianModeAsync(watchedPid).GetAwaiter().GetResult();
            return;
        }

        string? initialBanAlert = null;
        if (args.Length >= 2 && args[0].Equals("--ban-alert", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                initialBanAlert = Encoding.UTF8.GetString(Convert.FromBase64String(args[1]));
            }
            catch
            {
                initialBanAlert = "⛔ Phát hiện phần mềm can thiệp trái phép! Tài khoản đã bị xóa khỏi hệ thống.";
            }
        }

        using var mutex = new Mutex(true, "VT3CyberZone.Client.LockAgent.SingleInstance", out bool isNewInstance);
        if (!isNewInstance)
        {
            return;
        }

        ApplicationConfiguration.Initialize();

        AppDomain.CurrentDomain.ProcessExit += (_, _) => ReleaseGuards(authorized: false);
        Application.ApplicationExit += (_, _) => ReleaseGuards(authorized: false);

        // Kích hoạt chặn Task Manager/công cụ Admin + Hệ thống Anti-Ban đa tầng
        SystemRestrictionGuard.Enable();
        AntiCheatGuard.Start();

        string? relockAlert = initialBanAlert;
        bool adminAuthorizedExit = false;

        try
        {
            while (true)
            {
                AntiCheatGuard.UpdateActiveSessionInGuardState();
                KeyboardLockHook.SetMode(KeyboardGuardMode.FullLockScreen);
                using var lockForm = new LockScreenForm(relockAlert);
                var lockResult = lockForm.ShowDialog();

                // Chỉ thoát hẳn ứng dụng khi Quản trị viên xác thực qua Ctrl + Shift + Q
                if (lockResult == DialogResult.Abort)
                {
                    adminAuthorizedExit = true;
                    AntiCheatGuard.MarkAuthorizedExit();
                    break;
                }

                if (lockResult == DialogResult.OK && lockForm.LoggedInSession is { } session)
                {
                    AntiCheatGuard.UpdateActiveSessionInGuardState();
                    KeyboardLockHook.SetMode(KeyboardGuardMode.SessionAdminBlock);

                    using var sessionBar = new SessionBarForm(session);
                    sessionBar.ShowDialog();
                    relockAlert = sessionBar.RelockMessage;
                }
            }
        }
        finally
        {
            ReleaseGuards(adminAuthorizedExit);
        }
    }

    private static void ReleaseGuards(bool authorized)
    {
        KeyboardLockHook.Disable();
        if (authorized)
        {
            AntiCheatGuard.MarkAuthorizedExit();
            SystemRestrictionGuard.Disable();
        }
        else
        {
            AntiCheatGuard.Stop();
        }
    }
}

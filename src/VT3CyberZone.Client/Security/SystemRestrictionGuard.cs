using System.Diagnostics;
using Microsoft.Win32;

namespace VT3CyberZone.Client.Security;

/// <summary>
/// Khóa Task Manager, Registry Editor và các công cụ quản trị Windows (MMC, Computer Management, Services,
/// Device Manager, Resource Monitor...) trong suốt thời gian máy trạm hoạt động.
/// Tự động mở khóa hoàn toàn khi Quản trị viên thoát ứng dụng qua Ctrl + Shift + Q.
/// </summary>
internal static class SystemRestrictionGuard
{
    private const string SystemPoliciesSubKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";

    private static readonly HashSet<string> BlockedAdminProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Taskmgr",
        "regedit",
        "mmc",
        "resmon",
        "perfmon",
        "lusrmgr",
        "secpol",
        "gpedit",
        "ProcessHacker",
        "procexp",
        "procexp64",
        "SystemSettingsAdminFlows",
        "ComputerDefaults"
    };

    private static readonly string[] BlockedAdminWindowTitles =
    [
        "Task Manager",
        "Trình quản lý tác vụ",
        "Registry Editor",
        "Computer Management",
        "Device Manager",
        "Disk Management",
        "Local Group Policy",
        "Event Viewer",
        "Resource Monitor"
    ];

    private static System.Windows.Forms.Timer? _watchdogTimer;
    private static bool _enabled;

    public static void Enable()
    {
        _enabled = true;
        ApplyRegistryRestrictions();

        if (_watchdogTimer is null)
        {
            _watchdogTimer = new System.Windows.Forms.Timer { Interval = 600 };
            _watchdogTimer.Tick += (_, _) => EnforceAdminToolBlock();
        }
        _watchdogTimer.Start();
    }

    public static void Disable()
    {
        _enabled = false;
        if (_watchdogTimer is not null)
        {
            _watchdogTimer.Stop();
            _watchdogTimer.Dispose();
            _watchdogTimer = null;
        }

        RemoveRegistryRestrictions();
    }

    private static void ApplyRegistryRestrictions()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(SystemPoliciesSubKey, writable: true);
            key?.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
            key?.SetValue("DisableRegistryTools", 1, RegistryValueKind.DWord);
        }
        catch
        {
            // Bỏ qua nếu hệ thống hạn chế quyền ghi HKCU
        }
    }

    public static void RemoveRegistryRestrictions()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SystemPoliciesSubKey, writable: true);
            if (key is not null)
            {
                key.DeleteValue("DisableTaskMgr", throwOnMissingValue: false);
                key.DeleteValue("DisableRegistryTools", throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore
        }
    }

    private static void EnforceAdminToolBlock()
    {
        if (!_enabled)
            return;

        ApplyRegistryRestrictions();

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return;
        }

        foreach (var proc in processes)
        {
            try
            {
                if (BlockedAdminProcesses.Contains(proc.ProcessName))
                {
                    TryCloseOrKill(proc);
                    continue;
                }

                var title = proc.MainWindowTitle;
                if (!string.IsNullOrWhiteSpace(title)
                    && BlockedAdminWindowTitles.Any(b => title.Contains(b, StringComparison.OrdinalIgnoreCase)))
                {
                    TryCloseOrKill(proc);
                }
            }
            catch
            {
                // Ignore processes owned by SYSTEM or already exited
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private static void TryCloseOrKill(Process proc)
    {
        try
        {
            if (!proc.CloseMainWindow())
            {
                proc.Kill();
            }
            else
            {
                proc.Kill();
            }
        }
        catch
        {
            // Ignore access denied for elevated system processes
        }
    }
}

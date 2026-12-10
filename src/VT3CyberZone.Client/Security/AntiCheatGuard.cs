using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VT3CyberZone.Client.Api;

namespace VT3CyberZone.Client.Security;

internal sealed record SecurityViolationEvent(string DetectedTool, string Reason, string ServerMessage, bool AccountDeleted);

/// <summary>
/// Hệ thống Anti-Ban đa tầng bảo vệ tuyệt đối App Máy Khách:
/// 1. Quét mã băm SHA-256 tốc độ cao (150ms) chặn đứng file Sieu_Toi_Uu_RAM.exe kể cả khi đổi tên.
/// 2. Quét chữ ký giải nén PyInstaller (%TEMP%\_MEI* chứa _psutil_windows.pyd) chặn cả biến thể biên dịch lại.
/// 3. Quét cửa sổ TkTopLevel / công cụ can thiệp bộ nhớ & tiến trình (CheatEngine, ProcessHacker, x64dbg...).
/// 4. Tiến trình canh gác kép (--guardian) tự động xóa tài khoản & khóa lại máy nếu tiến trình chính bị tắt cưỡng bức.
/// </summary>
internal static class AntiCheatGuard
{
    // Mã băm SHA-256 chính xác của công cụ can thiệp Sieu_Toi_Uu_RAM.exe
    private static readonly HashSet<string> BlockedSha256Hashes = new(StringComparer.OrdinalIgnoreCase)
    {
        "BF19EFD95964342F76F5E9A9E7A9F26DF288DBD28E47B322B1B2846ECB686703"
    };

    private static readonly string[] BlockedProcessNameKeywords =
    [
        "sieu_toi_uu_ram",
        "sieutoiuuram",
        "toi_uu_ram",
        "toiuuram",
        "cheatengine",
        "processhacker",
        "x64dbg",
        "x32dbg",
        "dnspy",
        "artmoney",
        "pchunter",
        "killcsm",
        "hacknet",
        "bypassnet"
    ];

    private static readonly string[] BlockedWindowTitleKeywords =
    [
        "Siêu Tối Ưu RAM",
        "Sieu Toi Uu RAM",
        "Sieu_Toi_Uu_RAM",
        "Tối Ưu RAM",
        "Cheat Engine",
        "Process Hacker",
        "Bypass CyberZone",
        "Hack Net"
    ];

    private static readonly HashSet<string> TrustedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "VT3CyberZone.Client",
        "VT3CyberZone.Desktop",
        "VT3CyberZone.Server",
        "explorer",
        "svchost",
        "csrss",
        "wininit",
        "winlogon",
        "services",
        "lsass",
        "dwm",
        "sihost",
        "taskhostw",
        "RuntimeBroker",
        "SearchHost",
        "StartMenuExperienceHost",
        "ShellExperienceHost",
        "TextInputHost",
        "ApplicationFrameHost",
        "System",
        "Idle",
        "Registry",
        "smss",
        "fontdrvhost",
        "spoolsv",
        "mysqld",
        "dotnet",
        "Code",
        "Antigravity",
        "devenv"
    };

    private static readonly ConcurrentDictionary<string, (long Size, DateTime LastWriteUtc, string Hash)> FileHashCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> HandledMeiDirectories = new(StringComparer.OrdinalIgnoreCase);

    private static CancellationTokenSource? _cts;
    private static DateTime _guardStartUtc;
    private static int _handlingViolation;
    private static Process? _guardianProcess;

    public static event Action<SecurityViolationEvent>? ViolationDetected;

    public static string GuardStateFilePath
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VT3CyberZone");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "guard_state.json");
        }
    }

    public sealed record GuardStateData(
        int MainPid,
        string ServerUrl,
        string MachineCode,
        int? ActiveSessionId,
        string? ActiveUsername,
        bool AuthorizedExit);

    public static void Start()
    {
        if (_cts is not null)
            return;

        _guardStartUtc = DateTime.UtcNow;
        _cts = new CancellationTokenSource();
        UpdateGuardState(authorizedExit: false);
        EnsureGuardianRunning();

        var token = _cts.Token;
        _ = Task.Run(() => FastScanLoopAsync(token), token);
    }

    public static void MarkAuthorizedExit()
    {
        UpdateGuardState(authorizedExit: true);
        Stop();
    }

    public static void UpdateActiveSessionInGuardState()
    {
        UpdateGuardState(authorizedExit: false);
    }

    public static void Stop()
    {
        try
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }
        catch
        {
            // Ignore
        }
        finally
        {
            _cts = null;
        }

        try
        {
            if (_guardianProcess is { HasExited: false })
            {
                _guardianProcess.Kill();
            }
        }
        catch
        {
            // Ignore
        }
    }

    private static void UpdateGuardState(bool authorizedExit)
    {
        try
        {
            var session = ClientApiService.Instance.CurrentSession;
            var state = new GuardStateData(
                Environment.ProcessId,
                ClientApiService.Instance.ServerUrl,
                ClientApiService.Instance.MachineCode,
                session?.SessionId,
                session?.Username,
                authorizedExit);

            var json = JsonSerializer.Serialize(state);
            File.WriteAllText(GuardStateFilePath, json, Encoding.UTF8);
        }
        catch
        {
            // Ignore IO race
        }
    }

    private static void EnsureGuardianRunning()
    {
        try
        {
            if (_guardianProcess is { HasExited: false })
                return;

            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return;

            // Khi chạy qua `dotnet run`, ProcessPath có thể là dotnet.exe -> chỉ bật guardian khi chạy trực tiếp VT3CyberZone.Client.exe
            if (!Path.GetFileName(exePath).Equals("VT3CyberZone.Client.exe", StringComparison.OrdinalIgnoreCase))
                return;

            _guardianProcess = Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--guardian {Environment.ProcessId}",
                WorkingDirectory = AppContext.BaseDirectory,
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch
        {
            // Ignore
        }
    }

    private static async Task FastScanLoopAsync(CancellationToken token)
    {
        int tick = 0;
        while (!token.IsCancellationRequested)
        {
            try
            {
                ScanRunningProcesses();
                ScanSuspiciousWindows();

                if (tick % 3 == 0)
                {
                    ScanPyInstallerMeiTamperFolders();
                    EnsureGuardianRunning();
                }

                tick++;
            }
            catch
            {
                // Keep guard loop alive unconditionally
            }

            try
            {
                await Task.Delay(150, token);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private static void ScanRunningProcesses()
    {
        int selfPid = Environment.ProcessId;
        int guardianPid = _guardianProcess is { HasExited: false } gp ? gp.Id : -1;

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return;
        }

        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        foreach (var proc in processes)
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid || proc.Id == guardianPid)
                    continue;

                var pName = proc.ProcessName;
                if (TrustedProcessNames.Contains(pName))
                    continue;

                // 1. Kiểm tra tên tiến trình nằm trong danh sách cấm
                if (MatchesBlockedKeyword(pName))
                {
                    TerminateProcessTreeSafe(proc);
                    _ = TriggerSecurityBanAsync(pName, "Khởi chạy tiến trình can thiệp bị cấm");
                    return;
                }

                // 2. Kiểm tra đường dẫn file thực thi & mã băm SHA-256
                string? exePath = null;
                try
                {
                    exePath = proc.MainModule?.FileName;
                }
                catch
                {
                    // Tiến trình hệ thống đặc quyền cao -> bỏ qua
                }

                if (string.IsNullOrWhiteSpace(exePath))
                    continue;

                // Bỏ qua các tiến trình hệ thống chuẩn nằm trong C:\Windows\System32 hoặc SysWOW64
                if (exePath.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                    continue;

                var fileNameNoExt = Path.GetFileNameWithoutExtension(exePath);
                if (MatchesBlockedKeyword(fileNameNoExt))
                {
                    TerminateProcessTreeSafe(proc);
                    _ = TriggerSecurityBanAsync(Path.GetFileName(exePath), "Khởi chạy file thực thi gian lận bị cấm");
                    return;
                }

                var sha256 = GetCachedSha256(exePath);
                if (sha256 is not null && BlockedSha256Hashes.Contains(sha256))
                {
                    var detectedName = Path.GetFileName(exePath);
                    TerminateProcessTreeSafe(proc);
                    _ = TriggerSecurityBanAsync(detectedName, $"Phát hiện mã băm SHA-256 phần mềm hack ({sha256[..12]}...)");
                    return;
                }
            }
            catch
            {
                // Ignore exited processes
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private static void ScanSuspiciousWindows()
    {
        int selfPid = Environment.ProcessId;

        EnumWindows((hWnd, lParam) =>
        {
            if (!IsWindowVisible(hWnd))
                return true;

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == 0 || pid == selfPid)
                return true;

            var titleSb = new StringBuilder(256);
            GetWindowText(hWnd, titleSb, titleSb.Capacity);
            var title = titleSb.ToString();

            var classSb = new StringBuilder(128);
            GetClassName(hWnd, classSb, classSb.Capacity);
            var className = classSb.ToString();

            // Kiểm tra tiêu đề cửa sổ gian lận
            if (!string.IsNullOrWhiteSpace(title)
                && BlockedWindowTitleKeywords.Any(k => title.Contains(k, StringComparison.OrdinalIgnoreCase)))
            {
                KillByPid((int)pid);
                _ = TriggerSecurityBanAsync(title, "Phát hiện giao diện công cụ can thiệp trái phép");
                return false;
            }

            // Kiểm tra cửa sổ Tkinter (TkTopLevel) đi kèm psutil giải nén trong %TEMP%\_MEI*
            if (className.Equals("TkTopLevel", StringComparison.OrdinalIgnoreCase))
            {
                if (HasActivePyInstallerPsutilPayload())
                {
                    KillByPid((int)pid);
                    _ = TriggerSecurityBanAsync(string.IsNullOrWhiteSpace(title) ? "PyInstaller-TkHack" : title,
                        "Phát hiện công cụ Python Tkinter + psutil can thiệp tiến trình");
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);
    }

    private static void ScanPyInstallerMeiTamperFolders()
    {
        try
        {
            var tempDir = Path.GetTempPath();
            foreach (var dir in Directory.EnumerateDirectories(tempDir, "_MEI*"))
            {
                if (HandledMeiDirectories.Contains(dir))
                    continue;

                var info = new DirectoryInfo(dir);
                // Chỉ xét các thư mục _MEI* vừa được giải nén trong phiên chạy hiện tại
                if (info.CreationTimeUtc < _guardStartUtc.AddSeconds(-5)
                    && info.LastWriteTimeUtc < _guardStartUtc.AddSeconds(-5))
                {
                    continue;
                }

                bool hasPsutil = File.Exists(Path.Combine(dir, "_psutil_windows.pyd"))
                    || File.Exists(Path.Combine(dir, "psutil", "_psutil_windows.pyd"));
                bool hasTkOrWin32 = File.Exists(Path.Combine(dir, "_tkinter.pyd"))
                    || Directory.EnumerateFiles(dir, "pywintypes*.dll", SearchOption.AllDirectories).Any();

                if (hasPsutil && hasTkOrWin32)
                {
                    HandledMeiDirectories.Add(dir);
                    KillProcessesUsingDirectory(dir);
                    _ = TriggerSecurityBanAsync("PyInstaller-RamBypass", "Phát hiện gói giải nén _MEI chứa module can thiệp hệ thống (_psutil + pywin32)");
                    return;
                }
            }
        }
        catch
        {
            // Ignore temp enumeration errors
        }
    }

    private static bool HasActivePyInstallerPsutilPayload()
    {
        try
        {
            var tempDir = Path.GetTempPath();
            foreach (var dir in Directory.EnumerateDirectories(tempDir, "_MEI*"))
            {
                var info = new DirectoryInfo(dir);
                if (info.CreationTimeUtc < _guardStartUtc.AddMinutes(-2))
                    continue;

                if (File.Exists(Path.Combine(dir, "_psutil_windows.pyd"))
                    || File.Exists(Path.Combine(dir, "psutil", "_psutil_windows.pyd")))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Ignore
        }
        return false;
    }

    private static void KillProcessesUsingDirectory(string meiDir)
    {
        int selfPid = Environment.ProcessId;
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id <= 4 || proc.Id == selfPid || TrustedProcessNames.Contains(proc.ProcessName))
                    continue;

                foreach (ProcessModule mod in proc.Modules)
                {
                    var fn = mod.FileName;
                    if (!string.IsNullOrEmpty(fn) && fn.StartsWith(meiDir, StringComparison.OrdinalIgnoreCase))
                    {
                        TerminateProcessTreeSafe(proc);
                        break;
                    }
                }
            }
            catch
            {
                // Ignore inaccessible processes
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    public static async Task TriggerSecurityBanAsync(string detectedTool, string reason)
    {
        if (Interlocked.Exchange(ref _handlingViolation, 1) == 1)
            return;

        try
        {
            string serverMsg = $"⛔ PHÁT HIỆN PHẦN MỀM GIAN LẬN ({detectedTool})! Tài khoản hội viên đã bị xóa vĩnh viễn khỏi hệ thống.";
            bool deleted = false;

            try
            {
                var result = await ClientApiService.Instance.ReportSecurityViolationAndBanAsync(detectedTool, reason);
                serverMsg = result.Message;
                deleted = result.AccountDeleted;
            }
            catch
            {
                ClientApiService.Instance.ClearSession();
            }

            UpdateActiveSessionInGuardState();
            ViolationDetected?.Invoke(new SecurityViolationEvent(detectedTool, reason, serverMsg, deleted));
        }
        finally
        {
            await Task.Delay(1500);
            Interlocked.Exchange(ref _handlingViolation, 0);
        }
    }

    private static bool MatchesBlockedKeyword(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var normalized = name.Replace(" ", "").Replace("-", "_");
        return BlockedProcessNameKeywords.Any(k => normalized.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    private static string? GetCachedSha256(string filePath)
    {
        try
        {
            var fi = new FileInfo(filePath);
            if (!fi.Exists || fi.Length > 80 * 1024 * 1024) // Bỏ qua các game lớn > 80MB để không tốn I/O
                return null;

            if (FileHashCache.TryGetValue(filePath, out var cached)
                && cached.Size == fi.Length
                && cached.LastWriteUtc == fi.LastWriteTimeUtc)
            {
                return cached.Hash;
            }

            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var hashBytes = SHA256.HashData(stream);
            var hex = Convert.ToHexString(hashBytes);
            FileHashCache[filePath] = (fi.Length, fi.LastWriteTimeUtc, hex);
            return hex;
        }
        catch
        {
            return null;
        }
    }

    private static void TerminateProcessTreeSafe(Process proc)
    {
        try
        {
            proc.Kill(entireProcessTree: true);
        }
        catch
        {
            try { proc.Kill(); } catch { /* Ignore */ }
        }
    }

    private static void KillByPid(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            TerminateProcessTreeSafe(p);
        }
        catch
        {
            // Ignore
        }
    }

    /// <summary>
    /// Chế độ tiến trình canh gác kép (--guardian &lt;mainPid&gt;):
    /// Nếu tiến trình khóa máy chính bị bất kỳ công cụ nào tắt cưỡng bức (không qua xác thực Admin),
    /// lập tức gửi yêu cầu xóa tài khoản đang ngồi trên máy đó lên Server và bật lại màn hình khóa ngay lập tức.
    /// </summary>
    public static async Task RunGuardianModeAsync(int watchedMainPid)
    {
        try
        {
            using var mainProc = Process.GetProcessById(watchedMainPid);
            await mainProc.WaitForExitAsync();
        }
        catch
        {
            // Tiến trình chính đã thoát
        }

        GuardStateData? state = null;
        try
        {
            if (File.Exists(GuardStateFilePath))
            {
                var json = await File.ReadAllTextAsync(GuardStateFilePath, Encoding.UTF8);
                state = JsonSerializer.Deserialize<GuardStateData>(json);
            }
        }
        catch
        {
            // Ignore
        }

        // Nếu Admin thoát hợp lệ qua Ctrl + Shift + Q -> Guardian tự thoát sạch sẽ
        if (state?.AuthorizedExit == true)
            return;

        string alertArg = "⛔ Phát hiện hành vi tắt cưỡng bức phần mềm phòng máy!";

        if (state is not null && !string.IsNullOrWhiteSpace(state.ServerUrl))
        {
            try
            {
                using var http = new HttpClient
                {
                    BaseAddress = new Uri(state.ServerUrl.TrimEnd('/') + "/"),
                    Timeout = TimeSpan.FromSeconds(6)
                };
                var payload = JsonSerializer.Serialize(new
                {
                    MachineCode = state.MachineCode,
                    SessionId = state.ActiveSessionId,
                    DetectedTool = "ForceKillBypass",
                    Reason = "Tắt cưỡng bức tiến trình bảo vệ V-T3 CyberZone"
                });
                using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var resp = await http.PostAsync("api/client/security-ban", content);
                if (resp.IsSuccessStatusCode)
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String)
                    {
                        alertArg = msgEl.GetString() ?? alertArg;
                    }
                }
            }
            catch
            {
                // Ignore network failure and still lock screen immediately
            }
        }

        // Khởi chạy lại ngay lập tức màn hình khóa máy khách
        var exePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            var encodedMsg = Convert.ToBase64String(Encoding.UTF8.GetBytes(alertArg));
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--ban-alert {encodedMsg}",
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false
            });
        }
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}

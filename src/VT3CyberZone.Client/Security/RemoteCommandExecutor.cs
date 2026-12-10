using System.Diagnostics;
using System.Drawing.Imaging;
using VT3CyberZone.Client.Api;

namespace VT3CyberZone.Client.Security;

/// <summary>
/// Thực thi các lệnh điều khiển từ xa do Máy Chủ Quản Lý gửi xuống máy khách.
/// </summary>
internal static class RemoteCommandExecutor
{
    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "VT3CyberZone.Client",
        "VT3CyberZone.Desktop",
        "VT3CyberZone.Server",
        "explorer",
        "mysqld",
        "dotnet",
        "cmd",
        "powershell",
        "pwsh",
        "conhost",
        "WindowsTerminal",
        "Code",
        "Antigravity",
        "devenv",
        "TextInputHost",
        "ApplicationFrameHost",
        "ShellExperienceHost",
        "SearchHost",
        "StartMenuExperienceHost"
    };

    public static async Task ExecuteCommonCommandsAsync(IEnumerable<RemoteClientCommandDto>? commands, Form? owner = null)
    {
        if (commands is null)
            return;

        foreach (var cmd in commands)
        {
            switch (cmd.Command)
            {
                case "CAPTURE_SCREEN":
                    await CaptureAndUploadScreenAsync();
                    break;

                case "CLOSE_ALL_APPS":
                    CloseUserGuiApplications();
                    break;

                case "POPUP_MESSAGE":
                case "STAFF_CHAT":
                    if (!string.IsNullOrWhiteSpace(cmd.Payload))
                    {
                        ShowNonBlockingToast(
                            cmd.Command == "STAFF_CHAT" ? "💬 Tin nhắn từ Quầy Thu Ngân" : "🔔 Thông báo từ Máy Chủ",
                            cmd.Payload!,
                            owner);
                    }
                    break;

                case "RESTART_WINDOWS":
                    TryRunSystemPowerCommand("/r /t 8 /c \"Máy chủ V-T3 CyberZone yêu cầu khởi động lại máy trạm.\"");
                    break;

                case "SHUTDOWN_WINDOWS":
                    TryRunSystemPowerCommand("/s /t 8 /c \"Máy chủ V-T3 CyberZone yêu cầu tắt máy trạm.\"");
                    break;
            }
        }
    }

    private static async Task CaptureAndUploadScreenAsync()
    {
        try
        {
            var bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            using var fullBmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(fullBmp))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }

            // Thu nhỏ ảnh về chiều ngang tối đa 1280px để truyền cực nhanh qua mạng LAN
            int targetW = Math.Min(1280, bounds.Width);
            int targetH = (int)Math.Round(bounds.Height * (targetW / (double)bounds.Width));

            using var resized = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
            using (var gr = Graphics.FromImage(resized))
            {
                gr.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                gr.DrawImage(fullBmp, 0, 0, targetW, targetH);
            }

            using var ms = new MemoryStream();
            var jpegEncoder = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
            if (jpegEncoder is not null)
            {
                using var encParams = new EncoderParameters(1);
                encParams.Param[0] = new EncoderParameter(Encoder.Quality, 65L);
                resized.Save(ms, jpegEncoder, encParams);
            }
            else
            {
                resized.Save(ms, ImageFormat.Jpeg);
            }

            var base64 = Convert.ToBase64String(ms.ToArray());
            await ClientApiService.Instance.UploadScreenshotAsync(base64);
        }
        catch
        {
            // Ignore capture errors on locked desktop secure desktop
        }
    }

    public static int CloseUserGuiApplications()
    {
        int closedCount = 0;
        int currentPid = Environment.ProcessId;

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return 0;
        }

        foreach (var p in processes)
        {
            try
            {
                if (p.Id == currentPid || p.MainWindowHandle == IntPtr.Zero)
                    continue;

                if (ProtectedProcesses.Contains(p.ProcessName))
                    continue;

                if (p.CloseMainWindow())
                {
                    closedCount++;
                }
            }
            catch
            {
                // Ignore system processes
            }
            finally
            {
                p.Dispose();
            }
        }

        return closedCount;
    }

    private static void ShowNonBlockingToast(string title, string message, Form? owner)
    {
        var toast = new Form
        {
            Text = title,
            Size = new Size(380, 175),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            MaximizeBox = false,
            MinimizeBox = false,
            TopMost = true,
            BackColor = Color.FromArgb(18, 28, 48),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f)
        };

        var lbl = new Label
        {
            Text = message,
            Bounds = new Rectangle(18, 16, 330, 72),
            ForeColor = Color.FromArgb(235, 242, 255),
            Font = new Font("Segoe UI Semibold", 10f)
        };

        var btnOk = new Button
        {
            Text = "Đã hiểu",
            Bounds = new Rectangle(248, 96, 100, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(24, 132, 240),
            ForeColor = Color.White
        };
        btnOk.FlatAppearance.BorderSize = 0;
        btnOk.Click += (_, _) => toast.Close();

        toast.Controls.AddRange([lbl, btnOk]);
        if (owner is not null && !owner.IsDisposed)
            toast.Show(owner);
        else
            toast.Show();
    }

    private static void TryRunSystemPowerCommand(string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch
        {
            // Ignore
        }
    }
}

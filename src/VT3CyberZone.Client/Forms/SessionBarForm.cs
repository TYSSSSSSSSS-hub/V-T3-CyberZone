using System.Drawing.Drawing2D;
using System.Drawing.Text;
using VT3CyberZone.Client.Api;
using VT3CyberZone.Client.Security;

namespace VT3CyberZone.Client.Forms;

/// <summary>
/// Bảng điều khiển Hội viên bên góc phải màn hình — Thiết kế chuẩn theo 2 mẫu Sáng / Tối V-T3 CyberZone,
/// tích hợp bộ đếm ngược thời gian thực từ số giờ/tiền nạp trên App Quản Lý và tự động khóa máy khi về 0.
/// </summary>
internal sealed class SessionBarForm : Form
{
    private readonly ClientSessionState _initialSession;
    private readonly System.Windows.Forms.Timer _tickTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _heartbeatTimer = new() { Interval = 4000 };

    private Bitmap? _shieldIcon;

    private bool _isDarkMode = true;
    private bool _isEnglish;
    private bool _hideBalance;
    private bool _isClosingSession;
    private bool _allowClose;
    private bool _inTempLock;

    private int _elapsedSeconds;
    private int _remainingSeconds;
    private decimal _mainBalance;
    private decimal _subBalance;
    private decimal _hourlyRate;
    private string _groupShortName;
    private string _machineShortNo;

    // Hit-test regions for custom owner-drawn interactive buttons
    private Rectangle _rectLangBtn;
    private Rectangle _rectThemeBtn;
    private Rectangle _rectMinimizeBtn;
    private Rectangle _rectInfoBtn;
    private Rectangle _rectLockBtn;
    private Rectangle _rectLogoutBtn;
    private Rectangle _rectEyeBtn;
    private Rectangle _rectTopUpBtn;
    private Rectangle _rectChatBtn;

    private readonly Point _pinnedLocation;
    private string? _hoveredZone;

    public string? RelockMessage { get; private set; }

    public SessionBarForm(ClientSessionState session)
    {
        _initialSession = session;
        _elapsedSeconds = Math.Max(0, session.ElapsedSeconds);
        _remainingSeconds = Math.Max(0, session.RemainingSeconds);
        _mainBalance = Math.Max(0m, session.RemainingBalance);
        _subBalance = 0m;
        _hourlyRate = session.HourlyRate > 0 ? session.HourlyRate : 10_000m;
        _groupShortName = ExtractShortGroupName(session.GroupName);
        _machineShortNo = ExtractMachineNumber(session.MachineCode);

        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(364, 690);
        StartPosition = FormStartPosition.Manual;

        var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1040);
        _pinnedLocation = new Point(workArea.Right - Width - 8, workArea.Top + 8);
        Location = _pinnedLocation;

        TopMost = true;
        ShowInTaskbar = true;
        Text = $"V-T3 CyberZone — {session.Username}";

        LoadShieldLogo();
        ComputeHitRegions();

        _tickTimer.Tick += TickTimer_Tick;
        _heartbeatTimer.Tick += HeartbeatTimer_Tick;
    }

    private void LoadShieldLogo()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "vt3-header-brand.png");
            if (File.Exists(path))
            {
                using var full = new Bitmap(path);
                // Cắt phần khiên V-T3 ở bên trái ảnh banner để hiển thị sắc nét trên cả nền Sáng và Tối
                int cropX = (int)(full.Width * 0.06);
                int cropY = (int)(full.Height * 0.11);
                int cropW = (int)(full.Width * 0.28);
                int cropH = (int)(full.Height * 0.78);
                var srcRect = new Rectangle(cropX, cropY, cropW, cropH);
                _shieldIcon = new Bitmap(cropW, cropH);
                using var g = Graphics.FromImage(_shieldIcon);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(full, new Rectangle(0, 0, cropW, cropH), srcRect, GraphicsUnit.Pixel);
            }
        }
        catch
        {
            _shieldIcon = null;
        }
    }

    private static string ExtractShortGroupName(string groupName)
    {
        if (string.IsNullOrWhiteSpace(groupName)) return "Standard";
        if (groupName.Contains("VIP", StringComparison.OrdinalIgnoreCase)) return "VIP";
        if (groupName.Contains("Pro", StringComparison.OrdinalIgnoreCase) || groupName.Contains("Thi Đấu", StringComparison.OrdinalIgnoreCase)) return "Pro Arena";
        if (groupName.Contains("Standard", StringComparison.OrdinalIgnoreCase)) return "Standard";
        return groupName.Length > 12 ? groupName[..12] : groupName;
    }

    private static string ExtractMachineNumber(string machineCode)
    {
        if (string.IsNullOrWhiteSpace(machineCode))
            return "--";
        var trimmed = machineCode.Trim();
        return trimmed.Length <= 12 ? trimmed : trimmed[..11] + "…";
    }

    private void ComputeHitRegions()
    {
        _rectLangBtn = new Rectangle(222, 8, 66, 46);
        _rectThemeBtn = new Rectangle(292, 8, 54, 46);
        _rectMinimizeBtn = new Rectangle(Width - 18, 2, 16, 16);

        // Card 1: (12, 68, 340, 166)
        _rectInfoBtn = new Rectangle(22, 164, 100, 60);
        _rectLockBtn = new Rectangle(132, 164, 100, 60);
        _rectLogoutBtn = new Rectangle(242, 164, 100, 60);

        // Card 2: (12, 248, 340, 168)

        // Card 3: (12, 430, 340, 134)
        _rectEyeBtn = new Rectangle(26, 506, 36, 36);
        _rectTopUpBtn = new Rectangle(206, 504, 132, 42);

        // Bottom Bar: (0, Height - 68, Width, 68) — Chỉ giữ nút Giao tiếp căn giữa
        int bottomY = Height - 66;
        _rectChatBtn = new Rectangle((Width - 96) / 2, bottomY + 4, 96, 58);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyRoundedFormRegion(14);
        AntiCheatGuard.ViolationDetected += OnSecurityViolationDetected;
        _tickTimer.Start();
        _heartbeatTimer.Start();
    }

    private void ApplyRoundedFormRegion(int radius)
    {
        using var path = CreateRoundedPath(new Rectangle(0, 0, Width, Height), radius);
        Region = new Region(path);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            ConfirmAndLogoutAsync();
            return;
        }

        AntiCheatGuard.ViolationDetected -= OnSecurityViolationDetected;
        _tickTimer.Stop();
        _heartbeatTimer.Stop();
        _shieldIcon?.Dispose();
        base.OnFormClosing(e);
    }

    private void OnSecurityViolationDetected(SecurityViolationEvent ev)
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                if (!IsDisposed)
                {
                    TriggerRelock(ev.ServerMessage);
                }
            });
        }
        catch
        {
            // Ignore invoke during disposal
        }
    }

    // ── BỘ ĐẾM NGƯỢC THỜI GIAN THỰC & TỰ KHÓA KHI VỀ 0 ──────────────────────
    private async void TickTimer_Tick(object? sender, EventArgs e)
    {
        if (_isClosingSession)
            return;

        // Chống các công cụ pywin32 can thiệp ẩn cửa sổ (SW_HIDE) trái phép
        if (!Visible && !_inTempLock)
        {
            Show();
            TopMost = true;
            _ = AntiCheatGuard.TriggerSecurityBanAsync("Win32HideTamper", "Can thiệp ẩn trái phép bảng quản lý phiên");
            return;
        }

        _elapsedSeconds++;
        if (_remainingSeconds > 0)
            _remainingSeconds--;

        var perSec = _hourlyRate / 3600m;
        _mainBalance = Math.Max(0m, _mainBalance - perSec);

        Invalidate();

        if (_remainingSeconds <= 0)
        {
            await SyncServerHeartbeatAsync(forceCheckZero: true);
        }
    }

    private async void HeartbeatTimer_Tick(object? sender, EventArgs e)
    {
        await SyncServerHeartbeatAsync(forceCheckZero: false);
    }

    public async Task SyncServerHeartbeatAsync(bool forceCheckZero = false)
    {
        if (_isClosingSession)
            return;

        try
        {
            var hb = await ClientApiService.Instance.HeartbeatAsync();

            if (hb.Commands is { Count: > 0 })
            {
                await RemoteCommandExecutor.ExecuteCommonCommandsAsync(hb.Commands, this);

                if (hb.Commands.Any(c => c.Command is "CLOSE_SESSION_LOCK" or "RESTART_CLIENT"))
                {
                    var lockCmd = hb.Commands.First(c => c.Command is "CLOSE_SESSION_LOCK" or "RESTART_CLIENT");
                    await ClientApiService.Instance.LogoutMemberAsync();
                    TriggerRelock(lockCmd.Payload ?? "Phiên chơi đã kết thúc bởi quản trị viên.");
                    return;
                }

                if (hb.Commands.Any(c => c.Command == "REMOTE_TEMP_LOCK"))
                {
                    OpenTempLockScreen();
                }
            }

            if (!hb.Active)
            {
                TriggerRelock(hb.Message ?? "Không đủ tiền, vui lòng nạp thêm");
                return;
            }

            _elapsedSeconds = hb.ElapsedSeconds;
            _remainingSeconds = hb.RemainingSeconds;
            _mainBalance = hb.RemainingBalance;
            if (hb.HourlyRate > 0)
                _hourlyRate = hb.HourlyRate;

            if (forceCheckZero && _remainingSeconds <= 0)
            {
                await ClientApiService.Instance.LogoutMemberAsync();
                TriggerRelock("Không đủ tiền, vui lòng nạp thêm");
                return;
            }

            Invalidate();
        }
        catch
        {
            if (forceCheckZero && _remainingSeconds <= 0)
            {
                TriggerRelock("Không đủ tiền, vui lòng nạp thêm");
            }
        }
    }

    // ── VẼ GIAO DIỆN CHUẨN SÁNG / TỐI THEO 2 ẢNH MẪU ───────────────────────
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Bảng màu theo chế độ Tối / Sáng
        Color bgForm = _isDarkMode ? Color.FromArgb(18, 19, 22) : Color.FromArgb(242, 244, 248);
        Color bgHeader = _isDarkMode ? Color.FromArgb(22, 24, 28) : Color.White;
        Color bgCard = _isDarkMode ? Color.FromArgb(27, 28, 33) : Color.White;
        Color bdrCard = _isDarkMode ? Color.FromArgb(43, 46, 54) : Color.FromArgb(224, 228, 236);
        Color bgSubtle = _isDarkMode ? Color.FromArgb(37, 39, 46) : Color.FromArgb(238, 241, 246);
        Color fgPrimary = _isDarkMode ? Color.FromArgb(244, 246, 250) : Color.FromArgb(24, 28, 36);
        Color fgMuted = _isDarkMode ? Color.FromArgb(142, 147, 158) : Color.FromArgb(106, 114, 128);
        Color bdrOuter = _isDarkMode ? Color.FromArgb(52, 58, 70) : Color.FromArgb(208, 214, 224);

        g.Clear(bgForm);

        // ── 1. HEADER BAR ────────────────────────────────────────────────────
        using (var headerBrush = new SolidBrush(bgHeader))
            g.FillRectangle(headerBrush, 0, 0, Width, 60);
        using (var headerLine = new Pen(bdrCard, 1f))
            g.DrawLine(headerLine, 0, 60, Width, 60);

        DrawBrandLogo(g, 12, 9);

        // Tên máy / User Windows ở giữa header
        using (var fontNo = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            TextRenderer.DrawText(g, _machineShortNo, fontNo, new Rectangle(134, 12, 86, 34), fgMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        // Nút Ngôn ngữ (Globe icon + text)
        DrawHeaderOptionButton(g, _rectLangBtn, _hoveredZone == "lang", bgSubtle, fgPrimary, fgMuted,
            iconDrawer: (gr, r) => DrawGlobeIcon(gr, r, fgMuted),
            label: _isEnglish ? "VI / EN" : "Ngôn ngữ");

        // Nút Sáng / Tối (Sun / Moon icon + text)
        DrawHeaderOptionButton(g, _rectThemeBtn, _hoveredZone == "theme", bgSubtle, fgPrimary, fgMuted,
            iconDrawer: (gr, r) =>
            {
                if (_isDarkMode) DrawSunIcon(gr, r, fgMuted);
                else DrawMoonIcon(gr, r, Color.FromArgb(72, 80, 96));
            },
            label: _isDarkMode
                ? (_isEnglish ? "Light" : "Sáng")
                : (_isEnglish ? "Dark" : "Tối"));

        // Nút thu nhỏ tinh tế góc trên phải
        using (var minFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            TextRenderer.DrawText(g, "–", minFont, _rectMinimizeBtn, fgMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        // ── 2. CARD 1: THÔNG TIN HỘI VIÊN & 3 NÚT CHỨC NĂNG ──────────────────
        var card1 = new Rectangle(12, 70, Width - 24, 162);
        DrawCard(g, card1, bgCard, bdrCard, 14);

        // Avatar tròn màu xanh
        var avatarRect = new Rectangle(28, 86, 54, 54);
        DrawUserAvatar(g, avatarRect, _isDarkMode);

        // Username + Badge Hội viên
        using (var fontUser = new Font("Segoe UI", 12f, FontStyle.Bold))
            TextRenderer.DrawText(g, _initialSession.Username.ToUpperInvariant(), fontUser,
                new Rectangle(96, 86, 236, 26), fgPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        var roleBadgeRect = new Rectangle(96, 115, 68, 24);
        using (var badgePath = CreateRoundedPath(roleBadgeRect, 6))
        using (var badgeBrush = new SolidBrush(Color.FromArgb(29, 92, 178)))
        {
            g.FillPath(badgeBrush, badgePath);
            using var fontBadge = new Font("Segoe UI Semibold", 8.75f, FontStyle.Bold);
            TextRenderer.DrawText(g, _isEnglish ? "Member" : "Hội viên", fontBadge, roleBadgeRect, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        Color actionBlue = _isDarkMode ? Color.FromArgb(78, 148, 236) : Color.FromArgb(30, 108, 210);
        Color logoutRed = _isDarkMode ? Color.FromArgb(228, 72, 72) : Color.FromArgb(204, 52, 52);

        DrawCard1Action(g, _rectInfoBtn, _hoveredZone == "info", bgSubtle, fgPrimary,
            r => DrawUserShieldIcon(g, r, actionBlue), _isEnglish ? "Profile" : "Thông tin");

        DrawCard1Action(g, _rectLockBtn, _hoveredZone == "lock", bgSubtle, fgPrimary,
            r => DrawPadlockIcon(g, r, actionBlue), _isEnglish ? "Lock PC" : "Khóa máy");

        DrawCard1Action(g, _rectLogoutBtn, _hoveredZone == "logout", bgSubtle, logoutRed,
            r => DrawLogoutIcon(g, r, logoutRed), _isEnglish ? "Logout" : "Đăng xuất");

        // ── 3. CARD 2: BỘ ĐẾM NGƯỢC THỜI GIAN CÒN LẠI ───────────────────────
        var card2 = new Rectangle(12, 244, Width - 24, 168);
        DrawCard(g, card2, bgCard, bdrCard, 14);

        var clockBox = new Rectangle(28, 262, 40, 40);
        DrawRoundedBox(g, clockBox, bgSubtle, 10);
        DrawClockIcon(g, new Rectangle(clockBox.X + 9, clockBox.Y + 9, 22, 22), fgMuted);

        using (var fontSmall = new Font("Segoe UI", 9.5f))
            TextRenderer.DrawText(g, _isEnglish ? "Remaining" : "Còn lại", fontSmall,
                new Rectangle(82, 260, 220, 20), fgMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        // Hiển thị giờ:phút lớn chuẩn mẫu + giây nhỏ đếm ngược trực tiếp
        var remainSpan = TimeSpan.FromSeconds(Math.Max(0, _remainingSeconds));
        string hhmm = $"{(int)remainSpan.TotalHours:D2}:{remainSpan.Minutes:D2}";
        string ss = $":{remainSpan.Seconds:D2}";
        Color timeColor = _remainingSeconds <= 300 ? Color.FromArgb(235, 75, 75) : fgPrimary;

        using (var fontBigTime = new Font("Segoe UI", 21f, FontStyle.Bold))
        {
            var hhmmSize = TextRenderer.MeasureText(g, hhmm, fontBigTime, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, hhmm, fontBigTime, new Point(82, 282), timeColor, TextFormatFlags.NoPadding);

            using var fontSec = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
            TextRenderer.DrawText(g, ss, fontSec, new Point(82 + hhmmSize.Width + 2, 296), fgMuted, TextFormatFlags.NoPadding);
        }

        string elapsedText = FormatElapsedAgo(_elapsedSeconds, _isEnglish);
        using (var fontAgo = new Font("Segoe UI", 9.5f))
            TextRenderer.DrawText(g, elapsedText, fontAgo,
                new Rectangle(82, 326, 240, 22), fgMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        // Hai pill: [ Standard ] [ 10.000 đ/h ]
        var pillGroup = new Rectangle(28, 360, 92, 34);
        var pillRate = new Rectangle(124, 360, 108, 34);
        DrawRoundedBox(g, pillGroup, bgSubtle, 8);
        DrawRoundedBox(g, pillRate, bgSubtle, 8);

        string rateFormatted = $"{_hourlyRate:N0}".Replace(',', '.') + " đ/h";
        using (var fontPill = new Font("Segoe UI", 9.5f))
        {
            TextRenderer.DrawText(g, _groupShortName, fontPill, pillGroup, fgPrimary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, rateFormatted, fontPill, pillRate, fgPrimary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        // ── 4. CARD 3: TÀI KHOẢN CHÍNH / PHỤ & NÚT NẠP TIỀN ─────────────────
        var card3 = new Rectangle(12, 424, Width - 24, 138);
        DrawCard(g, card3, bgCard, bdrCard, 14);

        var walletBox = new Rectangle(28, 442, 40, 40);
        DrawRoundedBox(g, walletBox, bgSubtle, 10);
        DrawWalletIcon(g, new Rectangle(walletBox.X + 9, walletBox.Y + 9, 22, 22), fgMuted);

        using (var fontLabel = new Font("Segoe UI", 9.5f))
        using (var fontMoney = new Font("Segoe UI", 12f, FontStyle.Bold))
        {
            TextRenderer.DrawText(g, _isEnglish ? "Main Balance" : "Tài khoản chính", fontLabel,
                new Rectangle(82, 438, 180, 20), fgMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            string mainBalText = _hideBalance ? "******" : $"{Math.Round(_mainBalance, 0):N0}";
            TextRenderer.DrawText(g, mainBalText, fontMoney,
                new Rectangle(82, 460, 140, 26), fgPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            TextRenderer.DrawText(g, _isEnglish ? "Bonus Balance" : "Tài khoản phụ", fontLabel,
                new Rectangle(82, 494, 140, 20), fgMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            string subBalText = _hideBalance ? "******" : $"{Math.Round(_subBalance, 0):N0}";
            TextRenderer.DrawText(g, subBalText, fontMoney,
                new Rectangle(82, 516, 120, 26), fgPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        // Nút con mắt ẩn/hiện số dư
        if (_hoveredZone == "eye")
            DrawRoundedBox(g, _rectEyeBtn, bgSubtle, 8);
        DrawEyeIcon(g, new Rectangle(_rectEyeBtn.X + 7, _rectEyeBtn.Y + 9, 22, 18), fgMuted, _hideBalance);

        // Nút NẠP TIỀN gradient tím-xanh kèm icon QR
        DrawTopUpGradientButton(g, _rectTopUpBtn, _hoveredZone == "topup", _isEnglish ? "TOP UP" : "NẠP TIỀN");

        // ── 5. BOTTOM BAR: GIAO TIẾP ─────────────────────────────────────────
        int bottomY = Height - 66;
        using (var bottomBrush = new SolidBrush(bgHeader))
            g.FillRectangle(bottomBrush, 0, bottomY, Width, 66);
        using (var bottomLine = new Pen(bdrCard, 1f))
            g.DrawLine(bottomLine, 0, bottomY, Width, bottomY);

        DrawBottomNavItem(g, _rectChatBtn, _hoveredZone == "chat", bgSubtle, fgPrimary,
            isChat: true, label: _isEnglish ? "Chat" : "Giao tiếp");

        // Viền ngoài form
        using var outerPen = new Pen(bdrOuter, 1f);
        using var outerPath = CreateRoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 14);
        g.DrawPath(outerPen, outerPath);
    }

    private void DrawBrandLogo(Graphics g, int x, int y)
    {
        if (_shieldIcon is not null)
        {
            g.DrawImage(_shieldIcon, new Rectangle(x, y, 38, 42));
        }
        else
        {
            var shieldPts = new Point[]
            {
                new(x + 19, y + 2),
                new(x + 36, y + 8),
                new(x + 34, y + 26),
                new(x + 19, y + 40),
                new(x + 4, y + 26),
                new(x + 2, y + 8)
            };
            using var shieldBg = new SolidBrush(Color.FromArgb(14, 42, 82));
            using var shieldBorder = new Pen(Color.FromArgb(65, 195, 255), 2f);
            g.FillPolygon(shieldBg, shieldPts);
            g.DrawPolygon(shieldBorder, shieldPts);
            using var fShield = new Font("Segoe UI Black", 8f, FontStyle.Bold);
            TextRenderer.DrawText(g, "VT3", fShield, new Rectangle(x + 2, y + 10, 34, 20),
                Color.FromArgb(110, 215, 255), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        Color vColor = _isDarkMode ? Color.FromArgb(228, 240, 255) : Color.FromArgb(30, 62, 110);
        Color subColor = _isDarkMode ? Color.FromArgb(148, 185, 230) : Color.FromArgb(52, 95, 155);

        using var fMain = new Font("Segoe UI Black", 13.5f, FontStyle.Bold);
        using var fSub = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold);
        TextRenderer.DrawText(g, "V-T3", fMain, new Point(x + 41, y + 1), vColor, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "CYBERZONE", fSub, new Point(x + 42, y + 25), subColor, TextFormatFlags.NoPadding);
    }

    private static void DrawHeaderOptionButton(
        Graphics g,
        Rectangle rect,
        bool hovered,
        Color hoverBg,
        Color fgPrimary,
        Color fgMuted,
        Action<Graphics, Rectangle> iconDrawer,
        string label)
    {
        if (hovered)
            DrawRoundedBox(g, rect, hoverBg, 8);

        var iconRect = new Rectangle(rect.X + (rect.Width - 20) / 2, rect.Y + 4, 20, 20);
        iconDrawer(g, iconRect);

        using var font = new Font("Segoe UI", 8.25f);
        TextRenderer.DrawText(g, label, font,
            new Rectangle(rect.X - 4, rect.Y + 26, rect.Width + 8, 20),
            hovered ? fgPrimary : fgMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private static void DrawCard1Action(
        Graphics g,
        Rectangle rect,
        bool hovered,
        Color hoverBg,
        Color textColor,
        Action<Rectangle> iconDrawer,
        string label)
    {
        if (hovered)
            DrawRoundedBox(g, rect, hoverBg, 10);

        var iconRect = new Rectangle(rect.X + (rect.Width - 22) / 2, rect.Y + 8, 22, 22);
        iconDrawer(iconRect);

        using var font = new Font("Segoe UI", 9f);
        TextRenderer.DrawText(g, label, font,
            new Rectangle(rect.X, rect.Y + 33, rect.Width, 22),
            textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private static void DrawTopUpGradientButton(Graphics g, Rectangle rect, bool hovered, string text)
    {
        Color c1 = hovered ? Color.FromArgb(172, 30, 185) : Color.FromArgb(154, 20, 168);
        Color c2 = hovered ? Color.FromArgb(72, 68, 228) : Color.FromArgb(58, 55, 212);

        using var path = CreateRoundedPath(rect, 9);
        using var grad = new LinearGradientBrush(rect, c1, c2, LinearGradientMode.Horizontal);
        g.FillPath(grad, path);

        // Vẽ icon QR nhỏ bên trái chữ NẠP TIỀN
        var qrRect = new Rectangle(rect.X + 16, rect.Y + 12, 18, 18);
        using var qrPen = new Pen(Color.White, 1.6f);
        g.DrawRectangle(qrPen, qrRect.X, qrRect.Y, 6, 6);
        g.DrawRectangle(qrPen, qrRect.X + 11, qrRect.Y, 6, 6);
        g.DrawRectangle(qrPen, qrRect.X, qrRect.Y + 11, 6, 6);
        g.FillRectangle(Brushes.White, qrRect.X + 11, qrRect.Y + 11, 3, 3);
        g.FillRectangle(Brushes.White, qrRect.X + 15, qrRect.Y + 15, 3, 3);

        using var font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
        TextRenderer.DrawText(g, text, font,
            new Rectangle(rect.X + 36, rect.Y, rect.Width - 42, rect.Height),
            Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private static void DrawBottomNavItem(
        Graphics g,
        Rectangle rect,
        bool hovered,
        Color hoverBg,
        Color labelColor,
        bool isChat,
        string label)
    {
        if (hovered)
            DrawRoundedBox(g, rect, hoverBg, 10);

        var badgeRect = new Rectangle(rect.X + (rect.Width - 30) / 2, rect.Y + 4, 30, 26);
        Color badgeColor = isChat ? Color.FromArgb(34, 156, 242) : Color.FromArgb(26, 128, 214);
        DrawRoundedBox(g, badgeRect, badgeColor, 6);

        if (isChat)
        {
            for (int i = 0; i < 3; i++)
                g.FillEllipse(Brushes.White, badgeRect.X + 7 + i * 6, badgeRect.Y + 11, 4, 4);
        }
        else
        {
            using var pen = new Pen(Color.FromArgb(190, 228, 255), 1.5f);
            g.DrawLine(pen, badgeRect.X + 15, badgeRect.Y + 5, badgeRect.X + 15, badgeRect.Bottom - 5);
            g.FillRectangle(Brushes.White, badgeRect.X + 6, badgeRect.Y + 7, 6, 5);
            g.DrawLine(pen, badgeRect.X + 18, badgeRect.Y + 8, badgeRect.Right - 5, badgeRect.Y + 8);
            g.DrawLine(pen, badgeRect.X + 18, badgeRect.Y + 13, badgeRect.Right - 5, badgeRect.Y + 13);
            g.DrawLine(pen, badgeRect.X + 18, badgeRect.Y + 18, badgeRect.Right - 5, badgeRect.Y + 18);
        }

        using var font = new Font("Segoe UI", 9f);
        TextRenderer.DrawText(g, label, font,
            new Rectangle(rect.X - 6, rect.Y + 34, rect.Width + 12, 22),
            labelColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // ── CÁC HÀM VẼ VECTOR ICON SẮC NÉT ──────────────────────────────────────
    private static void DrawCard(Graphics g, Rectangle rect, Color bg, Color border, int radius)
    {
        using var path = CreateRoundedPath(rect, radius);
        using var brush = new SolidBrush(bg);
        using var pen = new Pen(border, 1f);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
    }

    private static void DrawRoundedBox(Graphics g, Rectangle rect, Color bg, int radius)
    {
        using var path = CreateRoundedPath(rect, radius);
        using var brush = new SolidBrush(bg);
        g.FillPath(brush, path);
    }

    private static void DrawUserAvatar(Graphics g, Rectangle rect, bool dark)
    {
        Color ringBg = dark ? Color.FromArgb(24, 58, 98) : Color.FromArgb(215, 232, 252);
        Color innerBg = dark ? Color.FromArgb(32, 82, 138) : Color.FromArgb(48, 128, 216);
        Color silColor = dark ? Color.FromArgb(115, 178, 240) : Color.FromArgb(218, 236, 255);

        using (var b1 = new SolidBrush(ringBg))
            g.FillEllipse(b1, rect);
        var inner = Rectangle.Inflate(rect, -4, -4);
        using (var b2 = new SolidBrush(innerBg))
            g.FillEllipse(b2, inner);

        using var silBrush = new SolidBrush(silColor);
        g.FillEllipse(silBrush, rect.X + 19, rect.Y + 12, 16, 16);
        using var clipPath = new GraphicsPath();
        clipPath.AddEllipse(inner);
        var oldClip = g.Clip;
        g.SetClip(clipPath);
        g.FillEllipse(silBrush, rect.X + 10, rect.Y + 31, 34, 28);
        g.Clip = oldClip;
    }

    private static void DrawGlobeIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.5f);
        g.DrawEllipse(pen, r);
        g.DrawLine(pen, r.Left, r.Top + r.Height / 2, r.Right, r.Top + r.Height / 2);
        g.DrawEllipse(pen, r.X + 5, r.Y, r.Width - 10, r.Height);
    }

    private static void DrawSunIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.6f);
        var core = Rectangle.Inflate(r, -5, -5);
        g.DrawEllipse(pen, core);
        int cx = r.X + r.Width / 2;
        int cy = r.Y + r.Height / 2;
        for (int i = 0; i < 8; i++)
        {
            double ang = i * Math.PI / 4;
            int x1 = cx + (int)(Math.Cos(ang) * 7);
            int y1 = cy + (int)(Math.Sin(ang) * 7);
            int x2 = cx + (int)(Math.Cos(ang) * 10);
            int y2 = cy + (int)(Math.Sin(ang) * 10);
            g.DrawLine(pen, x1, y1, x2, y2);
        }
    }

    private static void DrawMoonIcon(Graphics g, Rectangle r, Color color)
    {
        using var brush = new SolidBrush(color);
        using var path = new GraphicsPath();
        path.AddEllipse(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
        using var cutPath = new GraphicsPath();
        cutPath.AddEllipse(r.X + 7, r.Y - 1, r.Width - 4, r.Height - 4);
        using var reg = new Region(path);
        reg.Exclude(cutPath);
        g.FillRegion(brush, reg);
    }

    private static void DrawUserShieldIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.7f);
        g.DrawEllipse(pen, r.X + 4, r.Y + 1, 9, 9);
        g.DrawArc(pen, r.X + 1, r.Y + 11, 15, 11, 180, 180);
        var shield = new Point[]
        {
            new(r.Right - 6, r.Y + 9),
            new(r.Right - 1, r.Y + 11),
            new(r.Right - 1, r.Y + 16),
            new(r.Right - 6, r.Bottom - 1),
            new(r.Right - 11, r.Y + 16),
            new(r.Right - 11, r.Y + 11)
        };
        g.DrawPolygon(pen, shield);
    }

    private static void DrawPadlockIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.7f);
        var body = new Rectangle(r.X + 3, r.Y + 9, r.Width - 6, r.Height - 10);
        using var bodyPath = CreateRoundedPath(body, 3);
        g.DrawPath(pen, bodyPath);
        g.DrawArc(pen, r.X + 6, r.Y + 2, r.Width - 12, 12, 180, 180);
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, r.X + r.Width / 2 - 2, r.Y + 13, 4, 4);
    }

    private static void DrawLogoutIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.7f);
        g.DrawLines(pen,
        [
            new Point(r.X + 11, r.Y + 2),
            new Point(r.X + 3, r.Y + 2),
            new Point(r.X + 3, r.Bottom - 2),
            new Point(r.X + 11, r.Bottom - 2)
        ]);
        int midY = r.Y + r.Height / 2;
        g.DrawLine(pen, r.X + 8, midY, r.Right - 2, midY);
        g.DrawLines(pen,
        [
            new Point(r.Right - 7, midY - 5),
            new Point(r.Right - 2, midY),
            new Point(r.Right - 7, midY + 5)
        ]);
    }

    private static void DrawClockIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.7f);
        g.DrawEllipse(pen, r);
        int cx = r.X + r.Width / 2;
        int cy = r.Y + r.Height / 2;
        g.DrawLine(pen, cx, cy - 6, cx, cy);
        g.DrawLine(pen, cx, cy, cx + 5, cy + 3);
    }

    private static void DrawWalletIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.6f);
        var body = new Rectangle(r.X + 1, r.Y + 3, r.Width - 2, r.Height - 5);
        using var path = CreateRoundedPath(body, 3);
        g.DrawPath(pen, path);
        g.DrawRectangle(pen, r.Right - 8, r.Y + 8, 7, 6);
    }

    private static void DrawEyeIcon(Graphics g, Rectangle r, Color color, bool hidden)
    {
        using var pen = new Pen(color, 1.6f);
        int midY = r.Y + r.Height / 2;
        using var path = new GraphicsPath();
        path.AddBezier(
            new Point(r.Left, midY),
            new Point(r.Left + r.Width / 3, r.Top),
            new Point(r.Right - r.Width / 3, r.Top),
            new Point(r.Right, midY));
        path.AddBezier(
            new Point(r.Right, midY),
            new Point(r.Right - r.Width / 3, r.Bottom),
            new Point(r.Left + r.Width / 3, r.Bottom),
            new Point(r.Left, midY));
        g.DrawPath(pen, path);
        g.DrawEllipse(pen, r.X + r.Width / 2 - 3, midY - 3, 6, 6);
        if (hidden)
        {
            g.DrawLine(pen, r.X + 3, r.Bottom - 1, r.Right - 3, r.Y + 1);
        }
    }

    private static string FormatElapsedAgo(int seconds, bool english)
    {
        int mins = seconds / 60;
        if (mins < 1)
            return english ? "Just started" : "Vừa bắt đầu";
        if (mins < 60)
            return english ? $"{mins} mins ago" : $"{mins} phút trước";
        int hrs = mins / 60;
        int rem = mins % 60;
        return english
            ? (rem > 0 ? $"{hrs}h {rem}m ago" : $"{hrs} hours ago")
            : (rem > 0 ? $"{hrs} giờ {rem} phút trước" : $"{hrs} giờ trước");
    }

    private static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // ── TƯƠNG TÁC CHUỘT & XỬ LÝ SỰ KIỆN NÚT BẤM ─────────────────────────────
    private string? HitTestZone(Point pt)
    {
        if (_rectMinimizeBtn.Contains(pt)) return "min";
        if (_rectLangBtn.Contains(pt)) return "lang";
        if (_rectThemeBtn.Contains(pt)) return "theme";
        if (_rectInfoBtn.Contains(pt)) return "info";
        if (_rectLockBtn.Contains(pt)) return "lock";
        if (_rectLogoutBtn.Contains(pt)) return "logout";
        if (_rectEyeBtn.Contains(pt)) return "eye";
        if (_rectTopUpBtn.Contains(pt)) return "topup";
        if (_rectChatBtn.Contains(pt)) return "chat";
        return null;
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_SYSCOMMAND = 0x0112;
        const int SC_MOVE = 0xF010;
        const int WM_MOVING = 0x0216;

        // Chặn hoàn toàn mọi thao tác di chuyển cửa sổ (kể cả phím tắt Windows)
        if (m.Msg == WM_SYSCOMMAND && ((int)m.WParam & 0xFFF0) == SC_MOVE)
        {
            return;
        }
        if (m.Msg == WM_MOVING)
        {
            return;
        }

        base.WndProc(ref m);
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (WindowState == FormWindowState.Normal && Location != _pinnedLocation)
        {
            Location = _pinnedLocation;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var zone = HitTestZone(e.Location);
        Cursor = zone is not null ? Cursors.Hand : Cursors.Default;
        if (zone != _hoveredZone)
        {
            _hoveredZone = zone;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredZone is not null)
        {
            _hoveredZone = null;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;

        switch (HitTestZone(e.Location))
        {
            case "min":
                WindowState = FormWindowState.Minimized;
                break;
            case "lang":
                _isEnglish = !_isEnglish;
                Invalidate();
                break;
            case "theme":
                _isDarkMode = !_isDarkMode;
                Invalidate();
                break;
            case "eye":
                _hideBalance = !_hideBalance;
                Invalidate();
                break;
            case "info":
                using (var dlg = new MemberInfoDialog(_initialSession, _elapsedSeconds, _remainingSeconds, _mainBalance, _isDarkMode))
                {
                    dlg.ShowDialog(this);
                }
                break;
            case "lock":
                OpenTempLockScreen();
                break;
            case "logout":
                ConfirmAndLogoutAsync();
                break;
            case "topup":
                using (var dlg = new ClientTopUpDialog(_initialSession.Username, _initialSession.MachineCode, _isDarkMode))
                {
                    dlg.ShowDialog(this);
                    _ = SyncServerHeartbeatAsync();
                }
                break;
            case "chat":
                using (var dlg = new ClientChatDialog(_isDarkMode))
                {
                    dlg.ShowDialog(this);
                }
                break;
        }
    }

    private void OpenTempLockScreen()
    {
        _inTempLock = true;
        Hide();
        KeyboardLockHook.SetMode(KeyboardGuardMode.FullLockScreen);
        try
        {
            using var tempLock = new TempLockForm(_initialSession.Username, _isDarkMode);
            tempLock.ShowDialog();
        }
        finally
        {
            _inTempLock = false;
            if (!IsDisposed && !_isClosingSession)
            {
                KeyboardLockHook.SetMode(KeyboardGuardMode.SessionAdminBlock);
                Show();
                Activate();
            }
        }
    }

    private async void ConfirmAndLogoutAsync()
    {
        if (_isClosingSession)
            return;

        var confirm = MessageBox.Show(
            this,
            _isEnglish
                ? "Do you want to log out and lock this workstation?"
                : "Bạn có chắc chắn muốn đăng xuất tài khoản và khóa máy?",
            _isEnglish ? "Confirm Logout" : "Đăng xuất",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes)
            return;

        _isClosingSession = true;
        try
        {
            await ClientApiService.Instance.LogoutMemberAsync();
        }
        catch
        {
            ClientApiService.Instance.ClearSession();
        }

        TriggerRelock(null);
    }

    private void TriggerRelock(string? message)
    {
        if (IsDisposed)
            return;

        _isClosingSession = true;
        RelockMessage = message;
        _allowClose = true;
        DialogResult = DialogResult.Retry;
        Close();
    }
}

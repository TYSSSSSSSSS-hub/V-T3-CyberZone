using System.Drawing.Drawing2D;
using VT3CyberZone.Client.Api;
using VT3CyberZone.Client.Security;

namespace VT3CyberZone.Client.Forms;

internal sealed class LockScreenForm : Form
{
    private static readonly Color BgTop = Color.FromArgb(6, 13, 28);
    private static readonly Color BgBottom = Color.FromArgb(14, 29, 62);
    private static readonly Color CardBg = Color.FromArgb(16, 28, 52);
    private static readonly Color CardBorder = Color.FromArgb(44, 82, 140);
    private static readonly Color AccentBlue = Color.FromArgb(23, 136, 255);
    private static readonly Color InputBg = Color.FromArgb(9, 17, 34);

    private readonly Panel _card = new();
    private readonly TextBox _txtUsername = new();
    private readonly TextBox _txtPassword = new();
    private readonly Button _btnLogin = new();
    private readonly Panel _pnlAlert = new();
    private readonly Label _lblAlert = new();
    private readonly Label _lblMachineInfo = new();
    private readonly Label _lblServerStatus = new();
    private readonly Label _lblClock = new();

    private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _pingTimer = new() { Interval = 8000 };

    private bool _allowClose;
    private bool _adminDialogOpen;

    public ClientSessionState? LoggedInSession { get; private set; }

    public LockScreenForm(string? initialAlertMessage = null)
    {
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Maximized;
        StartPosition = FormStartPosition.Manual;
        Bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = BgTop;
        Font = new Font("Segoe UI", 10f);
        Text = "V-T3 CyberZone — Khóa Máy Trạm";

        BuildUi();

        if (!string.IsNullOrWhiteSpace(initialAlertMessage))
        {
            ShowAlert(initialAlertMessage, isWarning: initialAlertMessage.Contains("nạp thêm", StringComparison.OrdinalIgnoreCase));
        }

        _clockTimer.Tick += (_, _) =>
        {
            _lblClock.Text = DateTime.Now.ToString("HH:mm:ss   |   dd/MM/yyyy");
            if (!_adminDialogOpen && Visible)
            {
                TopMost = true;
            }
        };

        _pingTimer.Tick += async (_, _) => await RegisterMachineQuietlyAsync();
    }

    private void BuildUi()
    {
        // Thanh thông tin góc trên trái (Mã máy + Trạng thái kết nối)
        _lblMachineInfo.AutoSize = true;
        _lblMachineInfo.Location = new Point(32, 26);
        _lblMachineInfo.Font = new Font("Segoe UI Semibold", 12f, FontStyle.Bold);
        _lblMachineInfo.ForeColor = Color.FromArgb(130, 185, 255);
        _lblMachineInfo.BackColor = Color.Transparent;
        _lblMachineInfo.Text = $"🖥️ MÁY TRẠM: {ClientApiService.Instance.MachineCode}";

        _lblServerStatus.AutoSize = true;
        _lblServerStatus.Location = new Point(34, 54);
        _lblServerStatus.Font = new Font("Segoe UI", 9.5f);
        _lblServerStatus.ForeColor = Color.FromArgb(150, 175, 210);
        _lblServerStatus.BackColor = Color.Transparent;
        _lblServerStatus.Text = "⏳ Đang kết nối máy chủ...";

        // Đồng hồ góc trên phải
        _lblClock.AutoSize = false;
        _lblClock.Size = new Size(320, 34);
        _lblClock.TextAlign = ContentAlignment.MiddleRight;
        _lblClock.Font = new Font("Consolas", 13f, FontStyle.Bold);
        _lblClock.ForeColor = Color.FromArgb(200, 220, 248);
        _lblClock.BackColor = Color.Transparent;
        _lblClock.Text = DateTime.Now.ToString("HH:mm:ss   |   dd/MM/yyyy");

        // Card đăng nhập hội viên ở chính giữa màn hình (CHỈ ĐĂNG NHẬP)
        _card.Size = new Size(440, 450);
        _card.BackColor = CardBg;
        _card.Paint += Card_Paint;

        var lblBrand = new Label
        {
            Text = "⚡ V-T3 CYBERZONE",
            Font = new Font("Segoe UI Black", 22f, FontStyle.Bold),
            ForeColor = Color.White,
            Bounds = new Rectangle(24, 28, 392, 44),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var lblSub = new Label
        {
            Text = "ĐĂNG NHẬP TÀI KHOẢN HỘI VIÊN",
            Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(95, 170, 255),
            Bounds = new Rectangle(24, 74, 392, 24),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var divider = new Panel
        {
            Bounds = new Rectangle(70, 108, 300, 2),
            BackColor = Color.FromArgb(35, 95, 180)
        };

        var lblUser = new Label
        {
            Text = "Tài khoản hội viên",
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(195, 212, 238),
            Bounds = new Rectangle(42, 128, 356, 22)
        };

        var pnlUserWrap = CreateInputWrapper(new Rectangle(42, 154, 356, 42), _txtUsername, "Nhập tên đăng nhập...");

        var lblPass = new Label
        {
            Text = "Mật khẩu",
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(195, 212, 238),
            Bounds = new Rectangle(42, 210, 356, 22)
        };

        _txtPassword.UseSystemPasswordChar = true;
        var pnlPassWrap = CreateInputWrapper(new Rectangle(42, 236, 356, 42), _txtPassword, "Nhập mật khẩu...");

        _btnLogin.Text = "ĐĂNG NHẬP MỞ MÁY";
        _btnLogin.Bounds = new Rectangle(42, 298, 356, 48);
        _btnLogin.Font = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold);
        _btnLogin.BackColor = AccentBlue;
        _btnLogin.ForeColor = Color.White;
        _btnLogin.FlatStyle = FlatStyle.Flat;
        _btnLogin.FlatAppearance.BorderSize = 0;
        _btnLogin.Cursor = Cursors.Hand;
        _btnLogin.Click += BtnLogin_Click;
        _btnLogin.MouseEnter += (_, _) => _btnLogin.BackColor = Color.FromArgb(10, 112, 225);
        _btnLogin.MouseLeave += (_, _) => _btnLogin.BackColor = AccentBlue;

        _pnlAlert.Bounds = new Rectangle(32, 354, 376, 62);
        _pnlAlert.BackColor = Color.FromArgb(65, 22, 30);
        _pnlAlert.Visible = false;
        _pnlAlert.Paint += (s, e) =>
        {
            using var pen = new Pen(_pnlAlert.Tag is true ? Color.FromArgb(235, 165, 45) : Color.FromArgb(225, 75, 85), 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, _pnlAlert.Width - 1, _pnlAlert.Height - 1);
        };

        _lblAlert.Dock = DockStyle.Fill;
        _lblAlert.Font = new Font("Segoe UI Semibold", 9.75f, FontStyle.Bold);
        _lblAlert.ForeColor = Color.FromArgb(255, 150, 155);
        _lblAlert.TextAlign = ContentAlignment.MiddleCenter;
        _pnlAlert.Controls.Add(_lblAlert);

        var lblNote = new Label
        {
            Text = "Vui lòng liên hệ quầy thu ngân để mở tài khoản hoặc nạp giờ chơi",
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Color.FromArgb(125, 148, 185),
            Bounds = new Rectangle(20, 420, 400, 20),
            TextAlign = ContentAlignment.MiddleCenter
        };

        _card.Controls.AddRange([
            lblBrand,
            lblSub,
            divider,
            lblUser,
            pnlUserWrap,
            lblPass,
            pnlPassWrap,
            _btnLogin,
            _pnlAlert,
            lblNote
        ]);

        Controls.AddRange([_lblMachineInfo, _lblServerStatus, _lblClock, _card]);

        _txtUsername.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _txtPassword.Focus();
            }
        };

        _txtPassword.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BtnLogin_Click(_btnLogin, EventArgs.Empty);
            }
        };
    }

    private static Panel CreateInputWrapper(Rectangle bounds, TextBox textBox, string placeholder)
    {
        var wrapper = new Panel
        {
            Bounds = bounds,
            BackColor = InputBg,
            Padding = new Padding(12, 9, 12, 6)
        };
        wrapper.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(50, 82, 130), 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, wrapper.Width - 1, wrapper.Height - 1);
        };

        textBox.BorderStyle = BorderStyle.None;
        textBox.BackColor = InputBg;
        textBox.ForeColor = Color.White;
        textBox.Font = new Font("Segoe UI", 11.5f);
        textBox.Dock = DockStyle.Fill;
        textBox.PlaceholderText = placeholder;

        wrapper.Controls.Add(textBox);
        return wrapper;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LayoutControls();
        KeyboardLockHook.Enable();
        AntiCheatGuard.ViolationDetected += OnSecurityViolationDetected;
        _clockTimer.Start();
        _pingTimer.Start();
        Activate();
        _txtUsername.Focus();
        await RegisterMachineQuietlyAsync();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    private void LayoutControls()
    {
        _card.Location = new Point((ClientSize.Width - _card.Width) / 2, (ClientSize.Height - _card.Height) / 2);
        _lblClock.Location = new Point(ClientSize.Width - _lblClock.Width - 32, 26);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new LinearGradientBrush(ClientRectangle, BgTop, BgBottom, LinearGradientMode.ForwardDiagonal);
        e.Graphics.FillRectangle(brush, ClientRectangle);

        // Vẽ hiệu ứng lưới cyber mờ
        using var gridPen = new Pen(Color.FromArgb(12, 90, 160, 255), 1f);
        const int step = 64;
        for (int x = 0; x < ClientSize.Width; x += step)
            e.Graphics.DrawLine(gridPen, x, 0, x, ClientSize.Height);
        for (int y = 0; y < ClientSize.Height; y += step)
            e.Graphics.DrawLine(gridPen, 0, y, ClientSize.Width, y);
    }

    private void Card_Paint(object? sender, PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(CardBorder, 1.5f);
        e.Graphics.DrawRectangle(pen, 0, 0, _card.Width - 1, _card.Height - 1);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Chặn Alt+F4, Esc trên màn hình khóa
        if ((e.Alt && e.KeyCode == Keys.F4) || e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }

        // Tổ hợp kỹ thuật viên cho Chủ quán / Admin thoát khóa hoặc đổi cấu hình IP: Ctrl + Shift + Q
        if (e.Control && e.Shift && e.KeyCode == Keys.Q)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            OpenAdminExitDialog();
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }

        AntiCheatGuard.ViolationDetected -= OnSecurityViolationDetected;
        _clockTimer.Stop();
        _pingTimer.Stop();
        KeyboardLockHook.Disable();
        base.OnFormClosing(e);
    }

    private void OnSecurityViolationDetected(SecurityViolationEvent ev)
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                if (IsDisposed) return;
                if (!Visible) Show();
                TopMost = true;
                Activate();
                ShowAlert(ev.ServerMessage, isWarning: false);
            });
        }
        catch
        {
            // Ignore invoke errors during shutdown
        }
    }

    private async Task RegisterMachineQuietlyAsync()
    {
        try
        {
            var info = await ClientApiService.Instance.RegisterMachineAsync();
            if (info is not null && !IsDisposed)
            {
                _lblMachineInfo.Text = $"🖥️ MÁY TRẠM: {info.MachineCode}  ({info.GroupName} — {info.HourlyRate:N0} đ/giờ)";
                _lblServerStatus.ForeColor = Color.FromArgb(115, 230, 160);
                _lblServerStatus.Text = $"● Đã kết nối máy chủ ({ClientApiService.Instance.ServerUrl})";

                if (info.Commands is { Count: > 0 })
                {
                    await RemoteCommandExecutor.ExecuteCommonCommandsAsync(info.Commands, this);
                }
            }
        }
        catch
        {
            if (!IsDisposed)
            {
                _lblMachineInfo.Text = $"🖥️ MÁY TRẠM: {ClientApiService.Instance.MachineCode}";
                _lblServerStatus.ForeColor = Color.FromArgb(255, 130, 130);
                _lblServerStatus.Text = $"● Không kết nối được máy chủ ({ClientApiService.Instance.ServerUrl})";
            }
        }
    }

    private async void BtnLogin_Click(object? sender, EventArgs e)
    {
        var username = _txtUsername.Text.Trim();
        var password = _txtPassword.Text;

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ShowAlert("Tài khoản hoặc Mật khẩu không hợp lệ", isWarning: false);
            return;
        }

        _btnLogin.Enabled = false;
        _btnLogin.Text = "⏳ ĐANG KIỂM TRA...";
        _pnlAlert.Visible = false;

        try
        {
            var session = await ClientApiService.Instance.LoginMemberAsync(username, password);
            LoggedInSession = session;
            _allowClose = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (ClientApiException ex)
        {
            bool isBalanceWarning = ex.Message.Contains("Không đủ tiền", StringComparison.OrdinalIgnoreCase);
            ShowAlert(ex.Message, isWarning: isBalanceWarning);
            _txtPassword.SelectAll();
            _txtPassword.Focus();
        }
        catch (HttpRequestException)
        {
            ShowAlert("Không kết nối được máy chủ phòng máy. Vui lòng báo nhân viên.", isWarning: true);
        }
        catch (TaskCanceledException)
        {
            ShowAlert("Máy chủ không phản hồi kịp thời. Vui lòng thử lại.", isWarning: true);
        }
        catch (Exception ex)
        {
            ShowAlert(ex.Message, isWarning: false);
        }
        finally
        {
            if (!IsDisposed)
            {
                _btnLogin.Enabled = true;
                _btnLogin.Text = "ĐĂNG NHẬP MỞ MÁY";
            }
        }
    }

    private void ShowAlert(string message, bool isWarning)
    {
        _pnlAlert.Tag = isWarning;
        _pnlAlert.BackColor = isWarning ? Color.FromArgb(62, 46, 16) : Color.FromArgb(65, 20, 28);
        _lblAlert.ForeColor = isWarning ? Color.FromArgb(255, 214, 110) : Color.FromArgb(255, 145, 150);
        _lblAlert.Text = message;
        _pnlAlert.Visible = true;
        _pnlAlert.Invalidate();
    }

    private void OpenAdminExitDialog()
    {
        _adminDialogOpen = true;
        try
        {
            using var dialog = new AdminExitDialog();
            var result = dialog.ShowDialog(this);
            _lblMachineInfo.Text = $"🖥️ MÁY TRẠM: {ClientApiService.Instance.MachineCode}";
            _ = RegisterMachineQuietlyAsync();

            if (result == DialogResult.Abort)
            {
                _allowClose = true;
                DialogResult = DialogResult.Abort;
                Close();
            }
        }
        finally
        {
            _adminDialogOpen = false;
            if (!IsDisposed && Visible)
            {
                TopMost = true;
                Activate();
                _txtUsername.Focus();
            }
        }
    }
}

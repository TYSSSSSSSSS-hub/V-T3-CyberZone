using VT3CyberZone.Client.Api;

namespace VT3CyberZone.Client.Forms;

internal sealed class MemberInfoDialog : Form
{
    public MemberInfoDialog(ClientSessionState session, int elapsedSec, int remainSec, decimal balance, bool dark)
    {
        Color bg = dark ? Color.FromArgb(24, 26, 32) : Color.White;
        Color fg = dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 28, 36);
        Color muted = dark ? Color.FromArgb(150, 156, 170) : Color.FromArgb(100, 108, 122);

        Text = "Thông tin hội viên";
        ClientSize = new Size(370, 310);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = bg;
        ForeColor = fg;
        Font = new Font("Segoe UI", 9.5f);

        var title = new Label
        {
            Text = $"👤 Tài khoản: {session.Username}",
            Font = new Font("Segoe UI Semibold", 12f, FontStyle.Bold),
            Bounds = new Rectangle(20, 16, 330, 28)
        };
        Controls.Add(title);

        int top = 54;
        AddInfoRow("Họ và tên:", string.IsNullOrWhiteSpace(session.FullName) ? "Hội viên V-T3" : session.FullName!, ref top, muted, fg);
        AddInfoRow("Máy trạm:", $"{session.MachineCode} ({session.GroupName})", ref top, muted, fg);
        AddInfoRow("Giờ bắt đầu:", session.StartTime.ToString("HH:mm:ss dd/MM/yyyy"), ref top, muted, fg);
        AddInfoRow("Đã sử dụng:", TimeSpan.FromSeconds(elapsedSec).ToString(@"hh\:mm\:ss"), ref top, muted, fg);
        AddInfoRow("Thời gian còn lại:", TimeSpan.FromSeconds(remainSec).ToString(@"hh\:mm\:ss"), ref top, muted, fg);
        AddInfoRow("Số dư khả dụng:", $"{balance:N0} đ", ref top, muted, fg);

        var btnChangePass = new Button
        {
            Text = "🔑 Đổi mật khẩu",
            Bounds = new Rectangle(20, 250, 155, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(30, 108, 210),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        btnChangePass.FlatAppearance.BorderSize = 0;
        btnChangePass.Click += (_, _) =>
        {
            using var passDlg = new MemberChangePasswordForm();
            passDlg.ShowDialog(this);
        };

        var btnClose = new Button
        {
            Text = "Đóng",
            Bounds = new Rectangle(250, 250, 100, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = dark ? Color.FromArgb(42, 46, 56) : Color.FromArgb(228, 232, 240),
            ForeColor = fg,
            DialogResult = DialogResult.Cancel
        };
        btnClose.FlatAppearance.BorderSize = 0;

        Controls.AddRange([btnChangePass, btnClose]);
        CancelButton = btnClose;
    }

    private void AddInfoRow(string label, string val, ref int top, Color muted, Color fg)
    {
        Controls.Add(new Label { Text = label, ForeColor = muted, Bounds = new Rectangle(20, top, 130, 24) });
        Controls.Add(new Label
        {
            Text = val,
            ForeColor = fg,
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
            Bounds = new Rectangle(152, top, 198, 24),
            TextAlign = ContentAlignment.TopRight
        });
        top += 30;
    }
}

/// <summary>
/// Khóa máy tạm thời khi hội viên rời chỗ hoặc khi Thu ngân khóa màn hình từ xa.
/// </summary>
internal sealed class TempLockForm : Form
{
    private readonly TextBox _txtPassword = new() { UseSystemPasswordChar = true };
    private readonly Label _lblError = new();
    private readonly Button _btnUnlock = new();
    private bool _unlocked;

    public TempLockForm(string username, bool dark)
    {
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Maximized;
        Bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Color.FromArgb(10, 16, 30);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10f);

        var card = new Panel
        {
            Size = new Size(400, 270),
            BackColor = dark ? Color.FromArgb(24, 28, 38) : Color.White,
            ForeColor = dark ? Color.White : Color.FromArgb(24, 28, 36)
        };

        var lblTitle = new Label
        {
            Text = "🔒 MÁY ĐANG TẠM KHÓA",
            Font = new Font("Segoe UI Semibold", 14f, FontStyle.Bold),
            Bounds = new Rectangle(24, 24, 352, 32),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var lblSub = new Label
        {
            Text = $"Hội viên: {username}\nNhập mật khẩu tài khoản để tiếp tục sử dụng",
            Bounds = new Rectangle(24, 62, 352, 44),
            ForeColor = dark ? Color.FromArgb(165, 178, 200) : Color.FromArgb(95, 105, 120),
            TextAlign = ContentAlignment.MiddleCenter
        };

        _txtPassword.Bounds = new Rectangle(40, 120, 320, 32);
        _txtPassword.Font = new Font("Segoe UI", 11.5f);
        _txtPassword.PlaceholderText = "Nhập mật khẩu hội viên...";
        _txtPassword.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BtnUnlock_Click(_btnUnlock, EventArgs.Empty);
            }
        };

        _btnUnlock.Text = "MỞ KHÓA TIẾP TỤC";
        _btnUnlock.Bounds = new Rectangle(40, 166, 320, 42);
        _btnUnlock.FlatStyle = FlatStyle.Flat;
        _btnUnlock.BackColor = Color.FromArgb(25, 128, 235);
        _btnUnlock.ForeColor = Color.White;
        _btnUnlock.Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
        _btnUnlock.FlatAppearance.BorderSize = 0;
        _btnUnlock.Click += BtnUnlock_Click;

        _lblError.Bounds = new Rectangle(24, 218, 352, 26);
        _lblError.ForeColor = Color.FromArgb(240, 95, 95);
        _lblError.TextAlign = ContentAlignment.MiddleCenter;

        card.Controls.AddRange([lblTitle, lblSub, _txtPassword, _btnUnlock, _lblError]);
        Controls.Add(card);

        Resize += (_, _) =>
        {
            card.Location = new Point((ClientSize.Width - card.Width) / 2, (ClientSize.Height - card.Height) / 2);
        };
        Shown += (_, _) =>
        {
            card.Location = new Point((ClientSize.Width - card.Width) / 2, (ClientSize.Height - card.Height) / 2);
            _txtPassword.Focus();
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if ((e.Alt && e.KeyCode == Keys.F4) || e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_unlocked && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
    }

    private async void BtnUnlock_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_txtPassword.Text))
        {
            _lblError.Text = "Vui lòng nhập mật khẩu để mở khóa.";
            return;
        }

        _btnUnlock.Enabled = false;
        try
        {
            await ClientApiService.Instance.VerifyCurrentPasswordAsync(_txtPassword.Text);
            _unlocked = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _lblError.Text = ex.Message;
            _txtPassword.SelectAll();
            _txtPassword.Focus();
        }
        finally
        {
            if (!IsDisposed)
                _btnUnlock.Enabled = true;
        }
    }
}

internal sealed class ClientTopUpDialog : Form
{
    private readonly TextBox _txtPin = new();
    private readonly Button _btnRedeem = new();

    public ClientTopUpDialog(string username, string machineCode, bool dark)
    {
        Color bg = dark ? Color.FromArgb(24, 26, 32) : Color.White;
        Color fg = dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 28, 36);

        Text = "Nạp tiền giờ chơi";
        ClientSize = new Size(390, 295);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = bg;
        ForeColor = fg;
        Font = new Font("Segoe UI", 9.5f);

        var lbl = new Label
        {
            Text = $"💳 NẠP TIỀN TÀI KHOẢN [{username.ToUpperInvariant()}] — {machineCode}\n\n" +
                   "Cách 1: Nhập mã PIN thẻ nạp V-T3 mua tại quầy:",
            Bounds = new Rectangle(20, 16, 350, 62)
        };

        _txtPin.Bounds = new Rectangle(20, 82, 230, 30);
        _txtPin.Font = new Font("Consolas", 11f, FontStyle.Bold);
        _txtPin.PlaceholderText = "XXXX-XXXX-XXXX";

        _btnRedeem.Text = "Nạp thẻ PIN";
        _btnRedeem.Bounds = new Rectangle(258, 80, 112, 32);
        _btnRedeem.FlatStyle = FlatStyle.Flat;
        _btnRedeem.BackColor = Color.FromArgb(22, 152, 85);
        _btnRedeem.ForeColor = Color.White;
        _btnRedeem.FlatAppearance.BorderSize = 0;
        _btnRedeem.Click += BtnRedeem_Click;

        var lblHint2 = new Label
        {
            Text = "Cách 2: Báo Thu ngân nạp trực tiếp tại quầy (hoặc nhắn qua mục Giao tiếp), thời gian chơi sẽ tự động cộng thêm ngay!",
            Bounds = new Rectangle(20, 128, 350, 72),
            ForeColor = dark ? Color.FromArgb(160, 170, 190) : Color.FromArgb(90, 100, 115)
        };

        var btnSync = new Button
        {
            Text = "🔄 Cập nhật số dư ngay",
            Bounds = new Rectangle(20, 232, 220, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(132, 30, 180),
            ForeColor = Color.White,
            DialogResult = DialogResult.OK
        };
        btnSync.FlatAppearance.BorderSize = 0;

        var btnClose = new Button
        {
            Text = "Đóng",
            Bounds = new Rectangle(252, 232, 118, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = dark ? Color.FromArgb(44, 48, 58) : Color.FromArgb(228, 232, 240),
            ForeColor = fg,
            DialogResult = DialogResult.Cancel
        };
        btnClose.FlatAppearance.BorderSize = 0;

        Controls.AddRange([lbl, _txtPin, _btnRedeem, lblHint2, btnSync, btnClose]);
    }

    private async void BtnRedeem_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_txtPin.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập mã PIN trên thẻ nạp.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _btnRedeem.Enabled = false;
        try
        {
            var res = await ClientApiService.Instance.RedeemPrepaidCardAsync(_txtPin.Text.Trim());
            MessageBox.Show(this, $"{res.Message}\nSố dư mới: {res.NewBalance:N0} đ", "Nạp thẻ thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không nạp được thẻ", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) _btnRedeem.Enabled = true;
        }
    }
}

internal sealed class ClientChatDialog : Form
{
    private readonly ListBox _lstMessages = new();
    private readonly TextBox _txtInput = new();
    private readonly Button _btnSend = new();
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 3000 };
    private int _lastCount = -1;

    public ClientChatDialog(bool dark)
    {
        Color bg = dark ? Color.FromArgb(24, 26, 32) : Color.White;
        Color fg = dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 28, 36);

        Text = "Giao tiếp với Quầy Thu Ngân";
        ClientSize = new Size(410, 370);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = bg;
        ForeColor = fg;
        Font = new Font("Segoe UI", 9.5f);

        _lstMessages.Bounds = new Rectangle(16, 16, 378, 286);
        _lstMessages.BackColor = dark ? Color.FromArgb(16, 18, 22) : Color.FromArgb(246, 248, 252);
        _lstMessages.ForeColor = fg;
        _lstMessages.BorderStyle = BorderStyle.FixedSingle;

        _txtInput.Bounds = new Rectangle(16, 316, 286, 32);
        _txtInput.PlaceholderText = "Nhập tin nhắn gửi thu ngân (VD: Cho nạp thêm 20k)...";
        _txtInput.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BtnSend_Click(_btnSend, EventArgs.Empty);
            }
        };

        _btnSend.Text = "Gửi";
        _btnSend.Bounds = new Rectangle(310, 314, 84, 34);
        _btnSend.FlatStyle = FlatStyle.Flat;
        _btnSend.BackColor = Color.FromArgb(34, 156, 242);
        _btnSend.ForeColor = Color.White;
        _btnSend.FlatAppearance.BorderSize = 0;
        _btnSend.Click += BtnSend_Click;

        Controls.AddRange([_lstMessages, _txtInput, _btnSend]);

        _pollTimer.Tick += async (_, _) => await LoadHistoryAsync();
        Shown += async (_, _) =>
        {
            await LoadHistoryAsync();
            _pollTimer.Start();
            _txtInput.Focus();
        };
        FormClosing += (_, _) => _pollTimer.Stop();
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            var items = await ClientApiService.Instance.GetChatMessagesAsync();
            if (items.Count == _lastCount)
                return;

            _lastCount = items.Count;
            _lstMessages.Items.Clear();
            if (items.Count == 0)
            {
                _lstMessages.Items.Add("[Hệ thống] Xin chào! Bạn cần hỗ trợ gì hãy nhắn tại đây.");
                return;
            }
            foreach (var m in items)
            {
                _lstMessages.Items.Add($"[{m.SentAt:HH:mm:ss}] {m.Sender}: {m.Text}");
            }
            _lstMessages.TopIndex = _lstMessages.Items.Count - 1;
        }
        catch
        {
            if (_lastCount < 0)
                _lstMessages.Items.Add("[Hệ thống] Không tải được lịch sử trò chuyện.");
        }
    }

    private async void BtnSend_Click(object? sender, EventArgs e)
    {
        var text = _txtInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;

        _btnSend.Enabled = false;
        try
        {
            await ClientApiService.Instance.SendChatMessageAsync(text);
            _txtInput.Clear();
            _lastCount = -1;
            await LoadHistoryAsync();
            _txtInput.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi gửi tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed) _btnSend.Enabled = true;
        }
    }
}

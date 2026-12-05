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
/// Khóa máy tạm thời khi hội viên rời chỗ (phiên vẫn giữ, mở lại bằng đúng mật khẩu tài khoản hội viên).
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
    public ClientTopUpDialog(string username, string machineCode, bool dark)
    {
        Color bg = dark ? Color.FromArgb(24, 26, 32) : Color.White;
        Color fg = dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 28, 36);

        Text = "Nạp tiền giờ chơi";
        ClientSize = new Size(380, 250);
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
            Text = $"💳 NẠP TIỀN TÀI KHOẢN [{username.ToUpperInvariant()}]\n\n" +
                   $"• Máy đang ngồi: {machineCode}\n" +
                   "• Vui lòng báo Thu ngân hoặc dùng mục 'Giao tiếp' để yêu cầu nạp thêm giờ chơi.\n" +
                   "• Ngay khi Thu ngân nạp trên App Quản Lý, thời gian còn lại sẽ tự động cộng thêm vào bảng đếm giờ!",
            Bounds = new Rectangle(20, 18, 340, 155)
        };

        var btnSync = new Button
        {
            Text = "🔄 Cập nhật số dư ngay",
            Bounds = new Rectangle(20, 190, 210, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(132, 30, 180),
            ForeColor = Color.White,
            DialogResult = DialogResult.OK
        };
        btnSync.FlatAppearance.BorderSize = 0;

        var btnClose = new Button
        {
            Text = "Đóng",
            Bounds = new Rectangle(245, 190, 115, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = dark ? Color.FromArgb(44, 48, 58) : Color.FromArgb(228, 232, 240),
            ForeColor = fg,
            DialogResult = DialogResult.Cancel
        };
        btnClose.FlatAppearance.BorderSize = 0;

        Controls.AddRange([lbl, btnSync, btnClose]);
    }
}

internal sealed class ClientChatDialog : Form
{
    private readonly ListBox _lstMessages = new();
    private readonly TextBox _txtInput = new();
    private readonly Button _btnSend = new();

    public ClientChatDialog(bool dark)
    {
        Color bg = dark ? Color.FromArgb(24, 26, 32) : Color.White;
        Color fg = dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 28, 36);

        Text = "Giao tiếp với Quầy Thu Ngân";
        ClientSize = new Size(400, 360);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = bg;
        ForeColor = fg;
        Font = new Font("Segoe UI", 9.5f);

        _lstMessages.Bounds = new Rectangle(16, 16, 368, 276);
        _lstMessages.BackColor = dark ? Color.FromArgb(16, 18, 22) : Color.FromArgb(246, 248, 252);
        _lstMessages.ForeColor = fg;
        _lstMessages.BorderStyle = BorderStyle.FixedSingle;

        _txtInput.Bounds = new Rectangle(16, 306, 276, 32);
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
        _btnSend.Bounds = new Rectangle(300, 304, 84, 34);
        _btnSend.FlatStyle = FlatStyle.Flat;
        _btnSend.BackColor = Color.FromArgb(34, 156, 242);
        _btnSend.ForeColor = Color.White;
        _btnSend.FlatAppearance.BorderSize = 0;
        _btnSend.Click += BtnSend_Click;

        Controls.AddRange([_lstMessages, _txtInput, _btnSend]);
        Shown += async (_, _) => await LoadHistoryAsync();
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            var items = await ClientApiService.Instance.GetChatMessagesAsync();
            _lstMessages.Items.Clear();
            if (items.Count == 0)
            {
                _lstMessages.Items.Add("[Hệ thống] Xin chào! Bạn cần hỗ trợ gì hãy nhắn tại đây.");
                return;
            }
            foreach (var m in items)
            {
                _lstMessages.Items.Add($"[{m.SentAt:HH:mm}] {m.Sender}: {m.Text}");
            }
            _lstMessages.TopIndex = _lstMessages.Items.Count - 1;
        }
        catch
        {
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
            var sent = await ClientApiService.Instance.SendChatMessageAsync(text);
            _lstMessages.Items.Add($"[{sent.SentAt:HH:mm}] {sent.Sender}: {sent.Text}");
            _lstMessages.TopIndex = _lstMessages.Items.Count - 1;
            _txtInput.Clear();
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

internal sealed class ClientFoodOrderDialog : Form
{
    private readonly ListView _lvMenu = new();
    private readonly ComboBox _cboPayMethod = new();
    private readonly TextBox _txtNote = new();
    private readonly Label _lblTotal = new();
    private readonly Button _btnOrder = new();
    private readonly Dictionary<int, (string Name, decimal Price, int Qty)> _cart = new();

    public ClientFoodOrderDialog(bool dark)
    {
        Color bg = dark ? Color.FromArgb(24, 26, 32) : Color.White;
        Color fg = dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 28, 36);

        Text = "Thực đơn V-T3 Food — Gọi món tại máy";
        ClientSize = new Size(480, 440);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = bg;
        ForeColor = fg;
        Font = new Font("Segoe UI", 9.5f);

        var lblHint = new Label
        {
            Text = "Nhấp đúp vào món để thêm (+1) vào giỏ hàng:",
            Bounds = new Rectangle(16, 12, 448, 22)
        };

        _lvMenu.Bounds = new Rectangle(16, 38, 448, 240);
        _lvMenu.View = View.Details;
        _lvMenu.FullRowSelect = true;
        _lvMenu.GridLines = true;
        _lvMenu.Columns.Add("Tên món / Dịch vụ", 230);
        _lvMenu.Columns.Add("Đơn giá", 105);
        _lvMenu.Columns.Add("Số lượng chọn", 95);
        _lvMenu.DoubleClick += LvMenu_DoubleClick;

        Controls.Add(new Label { Text = "Thanh toán:", Bounds = new Rectangle(16, 292, 90, 24) });
        _cboPayMethod.Bounds = new Rectangle(110, 289, 210, 28);
        _cboPayMethod.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboPayMethod.Items.AddRange(["Tiền mặt tại máy", "Trừ tài khoản chính"]);
        _cboPayMethod.SelectedIndex = 0;

        var btnReset = new Button
        {
            Text = "Xóa chọn",
            Bounds = new Rectangle(332, 288, 132, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = dark ? Color.FromArgb(44, 48, 58) : Color.FromArgb(228, 232, 240),
            ForeColor = fg
        };
        btnReset.FlatAppearance.BorderSize = 0;
        btnReset.Click += (_, _) =>
        {
            _cart.Clear();
            foreach (ListViewItem item in _lvMenu.Items)
                item.SubItems[2].Text = "0";
            UpdateTotal();
        };

        Controls.Add(new Label { Text = "Ghi chú:", Bounds = new Rectangle(16, 330, 90, 24) });
        _txtNote.Bounds = new Rectangle(110, 328, 354, 26);
        _txtNote.PlaceholderText = "VD: Ít đá, không hành...";

        _lblTotal.Text = "Tổng cộng: 0 đ";
        _lblTotal.Font = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold);
        _lblTotal.Bounds = new Rectangle(16, 376, 260, 38);
        _lblTotal.TextAlign = ContentAlignment.MiddleLeft;

        _btnOrder.Text = "🛎️ Đặt món ngay";
        _btnOrder.Bounds = new Rectangle(304, 376, 160, 40);
        _btnOrder.FlatStyle = FlatStyle.Flat;
        _btnOrder.BackColor = Color.FromArgb(26, 128, 214);
        _btnOrder.ForeColor = Color.White;
        _btnOrder.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
        _btnOrder.FlatAppearance.BorderSize = 0;
        _btnOrder.Click += BtnOrder_Click;

        Controls.AddRange([lblHint, _lvMenu, _cboPayMethod, btnReset, _txtNote, _lblTotal, _btnOrder]);
        Shown += async (_, _) => await LoadMenuAsync();
    }

    private async Task LoadMenuAsync()
    {
        try
        {
            var cats = await ClientApiService.Instance.GetFoodMenuAsync();
            _lvMenu.Items.Clear();
            foreach (var c in cats)
            {
                var grp = new ListViewGroup(c.Name);
                _lvMenu.Groups.Add(grp);
                foreach (var p in c.Products)
                {
                    var item = new ListViewItem([p.Name, $"{p.Price:N0} đ", "0"]) { Group = grp, Tag = p };
                    _lvMenu.Items.Add(item);
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không tải được thực đơn: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void LvMenu_DoubleClick(object? sender, EventArgs e)
    {
        if (_lvMenu.SelectedItems.Count == 0) return;
        var item = _lvMenu.SelectedItems[0];
        if (item.Tag is not ClientProductItemDto p) return;

        int nextQty = _cart.TryGetValue(p.Id, out var cur) ? cur.Qty + 1 : 1;
        _cart[p.Id] = (p.Name, p.Price, nextQty);
        item.SubItems[2].Text = nextQty.ToString();
        UpdateTotal();
    }

    private void UpdateTotal()
    {
        decimal sum = _cart.Values.Sum(x => x.Price * x.Qty);
        _lblTotal.Text = $"Tổng cộng: {sum:N0} đ";
    }

    private async void BtnOrder_Click(object? sender, EventArgs e)
    {
        var items = _cart.Where(kv => kv.Value.Qty > 0)
            .Select(kv => new ClientOrderItemDto(kv.Key, kv.Value.Qty))
            .ToList();

        if (items.Count == 0)
        {
            MessageBox.Show(this, "Hãy nhấp đúp vào món muốn gọi để chọn số lượng.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _btnOrder.Enabled = false;
        try
        {
            string method = _cboPayMethod.SelectedIndex == 1 ? "ACCOUNT_BALANCE" : "CASH";
            var res = await ClientApiService.Instance.PlaceFoodOrderAsync(method, _txtNote.Text, items);
            MessageBox.Show(this, res.Message, "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không đặt được món", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) _btnOrder.Enabled = true;
        }
    }
}

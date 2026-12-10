using System.Drawing.Drawing2D;
using VT3CyberZone.Desktop.Api;

namespace VT3CyberZone.Desktop.Forms;

internal static class WorkstationContextIcons
{
    public static Bitmap CreateChatBubbleIcon()
    {
        var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(Color.FromArgb(42, 152, 238));
        g.FillRectangle(brush, 1, 2, 14, 10);
        g.FillPolygon(brush, [new Point(4, 12), new Point(8, 12), new Point(4, 15)]);
        for (int i = 0; i < 3; i++)
            g.FillEllipse(Brushes.White, 4 + i * 3, 6, 2, 2);
        return bmp;
    }

    public static Bitmap CreateNoteIcon()
    {
        var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(42, 140, 225), 1.4f);
        g.FillRectangle(Brushes.White, 2, 2, 12, 12);
        g.DrawRectangle(pen, 2, 2, 11, 11);
        g.DrawLine(pen, 5, 6, 11, 6);
        g.DrawLine(pen, 5, 9, 10, 9);
        return bmp;
    }

    public static Bitmap CreateMonitorLockIcon()
    {
        var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(30, 160, 210), 1.4f);
        g.DrawRectangle(pen, 1, 2, 13, 9);
        g.DrawLine(pen, 5, 13, 10, 13);
        g.DrawLine(pen, 7, 11, 7, 13);
        using var lockBrush = new SolidBrush(Color.FromArgb(30, 160, 210));
        g.FillRectangle(lockBrush, 5, 5, 5, 4);
        g.DrawArc(pen, 6, 3, 3, 4, 180, 180);
        return bmp;
    }
}

/// <summary>
/// Hộp thoại Giao tiếp (Chat 2 chiều) giữa Quầy Thu Ngân và Máy Khách.
/// </summary>
internal sealed class WorkstationChatForm : Form
{
    private readonly int _workstationId;
    private readonly ListBox _lstChat = new();
    private readonly TextBox _txtMessage = new();
    private readonly Button _btnSend = new();
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 3000 };
    private int _lastCount = -1;

    public WorkstationChatForm(int workstationId, string machineCode, string? memberName)
    {
        _workstationId = workstationId;
        var userInfo = string.IsNullOrWhiteSpace(memberName) ? "Chưa đăng nhập" : memberName;

        Text = $"Giao tiếp — Máy {machineCode} ({userInfo})";
        ClientSize = new Size(450, 380);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(245, 248, 252);
        Font = new Font("Segoe UI", 9.25f);

        _lstChat.Bounds = new Rectangle(14, 14, 422, 304);
        _lstChat.Font = new Font("Segoe UI", 9.5f);
        _lstChat.BorderStyle = BorderStyle.FixedSingle;

        _txtMessage.Bounds = new Rectangle(14, 330, 326, 32);
        _txtMessage.PlaceholderText = $"Nhập tin nhắn gửi tới máy {machineCode}...";
        _txtMessage.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BtnSend_Click(_btnSend, EventArgs.Empty);
            }
        };

        _btnSend.Text = "Gửi tin";
        _btnSend.Bounds = new Rectangle(348, 328, 88, 34);
        _btnSend.BackColor = Color.FromArgb(0, 120, 215);
        _btnSend.ForeColor = Color.White;
        _btnSend.FlatStyle = FlatStyle.Flat;
        _btnSend.FlatAppearance.BorderSize = 0;
        _btnSend.Click += BtnSend_Click;

        Controls.AddRange([_lstChat, _txtMessage, _btnSend]);

        _pollTimer.Tick += async (_, _) => await RefreshMessagesAsync();
        Shown += async (_, _) =>
        {
            await RefreshMessagesAsync();
            _pollTimer.Start();
            _txtMessage.Focus();
        };
        FormClosing += (_, _) => _pollTimer.Stop();
    }

    private async Task RefreshMessagesAsync()
    {
        try
        {
            var list = await ApiClient.Instance.GetWorkstationChatAsync(_workstationId);
            if (list.Count == _lastCount) return;

            _lastCount = list.Count;
            _lstChat.Items.Clear();
            if (list.Count == 0)
            {
                _lstChat.Items.Add("[Hệ thống] Chưa có tin nhắn nào với máy trạm này.");
                return;
            }

            foreach (var msg in list)
            {
                _lstChat.Items.Add($"[{msg.SentAt:HH:mm:ss}] {msg.Sender}: {msg.Text}");
            }
            _lstChat.TopIndex = _lstChat.Items.Count - 1;
        }
        catch
        {
            // Ignore temporary polling error
        }
    }

    private async void BtnSend_Click(object? sender, EventArgs e)
    {
        var text = _txtMessage.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;

        _btnSend.Enabled = false;
        try
        {
            await ApiClient.Instance.SendWorkstationChatAsync(_workstationId, text);
            _txtMessage.Clear();
            _lastCount = -1;
            await RefreshMessagesAsync();
            _txtMessage.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không gửi được tin nhắn: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) _btnSend.Enabled = true;
        }
    }
}

/// <summary>
/// Hộp thoại Ghi chú máy trạm — lưu trực tiếp vào Database.
/// </summary>
internal sealed class WorkstationNoteForm : Form
{
    private readonly int _workstationId;
    private readonly TextBox _txtNote = new();
    private readonly Button _btnSave = new();

    public string SavedNote { get; private set; } = string.Empty;

    public WorkstationNoteForm(int workstationId, string machineCode, string? currentNote)
    {
        _workstationId = workstationId;
        SavedNote = currentNote ?? string.Empty;

        Text = $"Ghi chú máy trạm — {machineCode}";
        ClientSize = new Size(400, 210);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(245, 248, 252);
        Font = new Font("Segoe UI", 9.25f);

        var lbl = new Label
        {
            Text = $"Nội dung ghi chú cho máy [{machineCode}]:",
            Bounds = new Rectangle(16, 14, 368, 22),
            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)
        };

        _txtNote.Bounds = new Rectangle(16, 40, 368, 96);
        _txtNote.Multiline = true;
        _txtNote.MaxLength = 250;
        _txtNote.Text = currentNote ?? string.Empty;

        var btnClear = new Button
        {
            Text = "Xóa trắng",
            Bounds = new Rectangle(16, 152, 95, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(228, 233, 240)
        };
        btnClear.FlatAppearance.BorderSize = 0;
        btnClear.Click += (_, _) => _txtNote.Clear();

        var btnCancel = new Button
        {
            Text = "Hủy",
            Bounds = new Rectangle(196, 152, 85, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(228, 233, 240),
            DialogResult = DialogResult.Cancel
        };
        btnCancel.FlatAppearance.BorderSize = 0;

        _btnSave.Text = "Lưu ghi chú";
        _btnSave.Bounds = new Rectangle(289, 152, 95, 36);
        _btnSave.FlatStyle = FlatStyle.Flat;
        _btnSave.BackColor = Color.FromArgb(0, 120, 215);
        _btnSave.ForeColor = Color.White;
        _btnSave.FlatAppearance.BorderSize = 0;
        _btnSave.Click += BtnSave_Click;

        Controls.AddRange([lbl, _txtNote, btnClear, btnCancel, _btnSave]);
        CancelButton = btnCancel;
    }

    private async void BtnSave_Click(object? sender, EventArgs e)
    {
        _btnSave.Enabled = false;
        try
        {
            var res = await ApiClient.Instance.UpdateWorkstationNoteAsync(_workstationId, _txtNote.Text.Trim());
            SavedNote = res.Note;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không lưu được ghi chú: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) _btnSave.Enabled = true;
        }
    }
}

/// <summary>
/// Hộp thoại Xem màn hình máy trạm trực tiếp từ xa (Hiển thị máy trạm).
/// </summary>
internal sealed class WorkstationScreenViewerForm : Form
{
    private readonly int _workstationId;
    private readonly string _machineCode;
    private readonly PictureBox _pictureBox = new();
    private readonly Label _lblInfo = new();
    private readonly Button _btnCapture = new();
    private readonly CheckBox _chkAuto = new();
    private readonly System.Windows.Forms.Timer _autoTimer = new() { Interval = 5000 };

    public WorkstationScreenViewerForm(int workstationId, string machineCode)
    {
        _workstationId = workstationId;
        _machineCode = machineCode;

        Text = $"Hiển thị màn hình máy trạm — {machineCode}";
        Size = new Size(920, 580);
        MinimumSize = new Size(680, 440);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(20, 24, 32);
        Font = new Font("Segoe UI", 9f);

        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.FromArgb(242, 245, 250),
            Padding = new Padding(10, 6, 10, 6)
        };

        _btnCapture.Text = "📸 Chụp / Làm mới ngay";
        _btnCapture.Bounds = new Rectangle(10, 7, 170, 30);
        _btnCapture.FlatStyle = FlatStyle.Flat;
        _btnCapture.BackColor = Color.FromArgb(0, 120, 215);
        _btnCapture.ForeColor = Color.White;
        _btnCapture.FlatAppearance.BorderSize = 0;
        _btnCapture.Click += async (_, _) => await RequestAndLoadScreenAsync();

        _chkAuto.Text = "Tự động cập nhật (5 giây)";
        _chkAuto.Bounds = new Rectangle(194, 11, 185, 24);
        _chkAuto.CheckedChanged += (_, _) =>
        {
            if (_chkAuto.Checked) _autoTimer.Start();
            else _autoTimer.Stop();
        };

        _lblInfo.Text = "Đang gửi yêu cầu chụp màn hình tới máy trạm...";
        _lblInfo.Bounds = new Rectangle(390, 12, 500, 22);
        _lblInfo.ForeColor = Color.FromArgb(60, 70, 85);

        topBar.Controls.AddRange([_btnCapture, _chkAuto, _lblInfo]);

        _pictureBox.Dock = DockStyle.Fill;
        _pictureBox.SizeMode = PictureBoxSizeMode.Zoom;
        _pictureBox.BackColor = Color.FromArgb(16, 20, 26);

        Controls.Add(_pictureBox);
        Controls.Add(topBar);

        _autoTimer.Tick += async (_, _) => await RequestAndLoadScreenAsync();
        Shown += async (_, _) => await RequestAndLoadScreenAsync();
        FormClosing += (_, _) =>
        {
            _autoTimer.Stop();
            _pictureBox.Image?.Dispose();
        };
    }

    private async Task RequestAndLoadScreenAsync()
    {
        if (IsDisposed) return;
        _btnCapture.Enabled = false;
        try
        {
            var cmdRes = await ApiClient.Instance.SendWorkstationCommandAsync(_workstationId, "CAPTURE_SCREEN");
            if (!cmdRes.IsClientOnline)
            {
                _lblInfo.Text = $"Máy {_machineCode} hiện chưa bật App Client nên chưa thể lấy hình ảnh trực tiếp.";
            }
            else
            {
                _lblInfo.Text = "Đang đợi máy khách phản hồi hình ảnh...";
                await Task.Delay(2500);
            }

            var shot = await ApiClient.Instance.GetWorkstationScreenshotAsync(_workstationId);
            var bytes = Convert.FromBase64String(shot.Base64Jpeg);
            using var ms = new MemoryStream(bytes);
            var old = _pictureBox.Image;
            _pictureBox.Image = new Bitmap(ms);
            old?.Dispose();
            _lblInfo.Text = $"Ảnh chụp từ [{shot.MachineCode}] lúc {shot.CapturedAt:HH:mm:ss dd/MM/yyyy}";
        }
        catch
        {
            if (_pictureBox.Image is null)
            {
                _lblInfo.Text = $"Chưa nhận được ảnh màn hình từ {_machineCode} (đảm bảo máy khách đang mở App Client).";
            }
        }
        finally
        {
            if (!IsDisposed) _btnCapture.Enabled = true;
        }
    }
}

/// <summary>
/// Hộp thoại Chuyển phiên máy trạm sang một máy trống khác.
/// </summary>
internal sealed class TransferWorkstationForm : Form
{
    private readonly int _sessionId;
    private readonly ComboBox _cboTarget = new();
    private readonly Button _btnTransfer = new();
    private readonly List<WorkstationDto> _available;

    public TransferWorkstationForm(int sessionId, string currentMachineCode, List<WorkstationDto> availableMachines)
    {
        _sessionId = sessionId;
        _available = availableMachines;

        Text = $"Chuyển máy trạm — Từ {currentMachineCode}";
        ClientSize = new Size(390, 185);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(245, 248, 252);
        Font = new Font("Segoe UI", 9.25f);

        var lbl = new Label
        {
            Text = $"Chọn máy trạm trống để chuyển phiên từ [{currentMachineCode}]:",
            Bounds = new Rectangle(18, 18, 354, 24)
        };

        _cboTarget.Bounds = new Rectangle(18, 48, 354, 30);
        _cboTarget.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var w in _available)
        {
            _cboTarget.Items.Add($"{w.MachineCode}  —  {w.GroupName} ({w.HourlyRate:N0} đ/h)");
        }
        if (_cboTarget.Items.Count > 0)
            _cboTarget.SelectedIndex = 0;

        var btnCancel = new Button
        {
            Text = "Hủy",
            Bounds = new Rectangle(182, 124, 85, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(228, 233, 240),
            DialogResult = DialogResult.Cancel
        };
        btnCancel.FlatAppearance.BorderSize = 0;

        _btnTransfer.Text = "🔄 Chuyển máy";
        _btnTransfer.Bounds = new Rectangle(275, 124, 97, 36);
        _btnTransfer.FlatStyle = FlatStyle.Flat;
        _btnTransfer.BackColor = Color.FromArgb(0, 120, 215);
        _btnTransfer.ForeColor = Color.White;
        _btnTransfer.FlatAppearance.BorderSize = 0;
        _btnTransfer.Enabled = _available.Count > 0;
        _btnTransfer.Click += BtnTransfer_Click;

        Controls.AddRange([lbl, _cboTarget, btnCancel, _btnTransfer]);
        CancelButton = btnCancel;
    }

    private async void BtnTransfer_Click(object? sender, EventArgs e)
    {
        if (_cboTarget.SelectedIndex < 0) return;
        var target = _available[_cboTarget.SelectedIndex];

        _btnTransfer.Enabled = false;
        try
        {
            var res = await ApiClient.Instance.TransferSessionAsync(_sessionId, target.Id);
            MessageBox.Show(this, res.Message, "Chuyển máy thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không thể chuyển máy: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) _btnTransfer.Enabled = true;
        }
    }
}

/// <summary>
/// Hộp thoại Gửi thông báo nổi trực tiếp lên màn hình máy trạm.
/// </summary>
internal sealed class SendPopupMessageForm : Form
{
    public string MessageText => _txtMessage.Text.Trim();
    private readonly TextBox _txtMessage = new();

    public SendPopupMessageForm(string targetLabel)
    {
        Text = $"Gửi thông báo tới {targetLabel}";
        ClientSize = new Size(400, 190);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(245, 248, 252);
        Font = new Font("Segoe UI", 9.25f);

        var lbl = new Label
        {
            Text = $"Nội dung thông báo hiển thị trên màn hình [{targetLabel}]:",
            Bounds = new Rectangle(16, 14, 368, 22)
        };

        _txtMessage.Bounds = new Rectangle(16, 40, 368, 82);
        _txtMessage.Multiline = true;
        _txtMessage.Text = "V-T3 CyberZone thông báo: Quý khách vui lòng kiểm tra thời gian chơi còn lại.";

        var btnCancel = new Button
        {
            Text = "Hủy",
            Bounds = new Rectangle(196, 138, 85, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(228, 233, 240),
            DialogResult = DialogResult.Cancel
        };
        btnCancel.FlatAppearance.BorderSize = 0;

        var btnSend = new Button
        {
            Text = "🔔 Gửi ngay",
            Bounds = new Rectangle(289, 138, 95, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0, 120, 215),
            ForeColor = Color.White
        };
        btnSend.FlatAppearance.BorderSize = 0;
        btnSend.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtMessage.Text))
            {
                MessageBox.Show(this, "Vui lòng nhập nội dung thông báo.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };

        Controls.AddRange([lbl, _txtMessage, btnCancel, btnSend]);
        CancelButton = btnCancel;
    }
}

/// <summary>
/// Hộp thoại Xuất lô thẻ nạp mới lưu lên MySQL.
/// </summary>
internal sealed class CreatePrepaidCardsForm : Form
{
    private readonly ComboBox _cboAmount = new();
    private readonly NumericUpDown _numQty = new();
    private readonly Button _btnCreate = new();

    public CreatePrepaidCardsForm()
    {
        Text = "Xuất thẻ nạp trả trước V-T3";
        ClientSize = new Size(360, 215);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(245, 248, 252);
        Font = new Font("Segoe UI", 9.25f);

        Controls.Add(new Label { Text = "Mệnh giá thẻ nạp (VNĐ):", Bounds = new Rectangle(18, 18, 180, 22) });
        _cboAmount.Bounds = new Rectangle(18, 42, 324, 28);
        _cboAmount.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboAmount.Items.AddRange(["10,000", "20,000", "50,000", "100,000", "200,000", "500,000"]);
        _cboAmount.SelectedIndex = 2;

        Controls.Add(new Label { Text = "Số lượng thẻ cần xuất:", Bounds = new Rectangle(18, 84, 180, 22) });
        _numQty.Bounds = new Rectangle(18, 108, 140, 28);
        _numQty.Minimum = 1;
        _numQty.Maximum = 50;
        _numQty.Value = 5;

        var btnCancel = new Button
        {
            Text = "Hủy",
            Bounds = new Rectangle(154, 160, 85, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(228, 233, 240),
            DialogResult = DialogResult.Cancel
        };
        btnCancel.FlatAppearance.BorderSize = 0;

        _btnCreate.Text = "＋ Xuất thẻ";
        _btnCreate.Bounds = new Rectangle(247, 160, 95, 36);
        _btnCreate.FlatStyle = FlatStyle.Flat;
        _btnCreate.BackColor = Color.FromArgb(0, 120, 215);
        _btnCreate.ForeColor = Color.White;
        _btnCreate.FlatAppearance.BorderSize = 0;
        _btnCreate.Click += BtnCreate_Click;

        Controls.AddRange([_cboAmount, _numQty, btnCancel, _btnCreate]);
        CancelButton = btnCancel;
    }

    private async void BtnCreate_Click(object? sender, EventArgs e)
    {
        var clean = (_cboAmount.SelectedItem?.ToString() ?? "50000").Replace(",", "");
        if (!decimal.TryParse(clean, out var amount)) return;

        _btnCreate.Enabled = false;
        try
        {
            var cards = await ApiClient.Instance.CreatePrepaidCardsAsync(amount, (int)_numQty.Value);
            MessageBox.Show(this, $"Đã xuất thành công {cards.Count} thẻ nạp mệnh giá {amount:N0} đ!", "Xuất thẻ thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không thể xuất thẻ: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed) _btnCreate.Enabled = true;
        }
    }
}

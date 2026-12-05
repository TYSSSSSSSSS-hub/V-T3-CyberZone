using VT3CyberZone.Client.Api;

namespace VT3CyberZone.Client.Forms;

internal sealed class MemberChangePasswordForm : Form
{
    private readonly TextBox _oldPassword = new() { UseSystemPasswordChar = true };
    private readonly TextBox _newPassword = new() { UseSystemPasswordChar = true };
    private readonly TextBox _confirmPassword = new() { UseSystemPasswordChar = true };
    private readonly Button _btnSave = new();

    public MemberChangePasswordForm()
    {
        Text = "Đổi mật khẩu hội viên";
        ClientSize = new Size(360, 260);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = Color.FromArgb(16, 28, 52);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9.5f);

        AddField("Mật khẩu hiện tại", _oldPassword, 18);
        AddField("Mật khẩu mới (tối thiểu 6 ký tự)", _newPassword, 78);
        AddField("Nhập lại mật khẩu mới", _confirmPassword, 138);

        var btnCancel = new Button
        {
            Text = "Hủy",
            Bounds = new Rectangle(162, 206, 82, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(40, 58, 90),
            ForeColor = Color.White,
            DialogResult = DialogResult.Cancel
        };
        btnCancel.FlatAppearance.BorderSize = 0;

        _btnSave.Text = "Lưu thay đổi";
        _btnSave.Bounds = new Rectangle(252, 206, 90, 36);
        _btnSave.FlatStyle = FlatStyle.Flat;
        _btnSave.BackColor = Color.FromArgb(23, 136, 255);
        _btnSave.ForeColor = Color.White;
        _btnSave.FlatAppearance.BorderSize = 0;
        _btnSave.Click += BtnSave_Click;

        Controls.AddRange([btnCancel, _btnSave]);
        AcceptButton = _btnSave;
        CancelButton = btnCancel;
    }

    private void AddField(string label, TextBox box, int top)
    {
        Controls.Add(new Label
        {
            Text = label,
            Bounds = new Rectangle(18, top, 324, 20),
            ForeColor = Color.FromArgb(190, 210, 240)
        });
        box.Bounds = new Rectangle(18, top + 22, 324, 28);
        box.BackColor = Color.FromArgb(9, 17, 34);
        box.ForeColor = Color.White;
        box.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(box);
    }

    private async void BtnSave_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_oldPassword.Text) || string.IsNullOrWhiteSpace(_newPassword.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập đầy đủ thông tin.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_newPassword.Text.Length < 6)
        {
            MessageBox.Show(this, "Mật khẩu mới phải có ít nhất 6 ký tự.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_newPassword.Text != _confirmPassword.Text)
        {
            MessageBox.Show(this, "Mật khẩu xác nhận không khớp.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _btnSave.Enabled = false;
        try
        {
            await ClientApiService.Instance.ChangePasswordAsync(_oldPassword.Text, _newPassword.Text);
            MessageBox.Show(this, "Đổi mật khẩu thành công!", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể đổi mật khẩu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed)
                _btnSave.Enabled = true;
        }
    }
}

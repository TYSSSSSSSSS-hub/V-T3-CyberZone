namespace VT3CyberZone.Desktop.Forms;

/// <summary>Form nạp tiền vào tài khoản hội viên</summary>
public class TopUpForm : Form
{
    // ── Colors ────────────────────────────────────────────────────────────────
    static readonly Color NavyBlue  = Color.FromArgb(10, 25, 60);
    static readonly Color AccentGreen = Color.FromArgb(0, 155, 60);

    // ── Controls ──────────────────────────────────────────────────────────────
    private TextBox txtSearch = null!;
    private Button  btnSearch = null!;
    private Panel   pnlMemberInfo = null!;
    private Label   lblMemberName = null!;
    private Label   lblMemberBalance = null!;
    private Label   lblMemberPhone = null!;
    private Label   lblMemberStatus = null!;
    private Panel   pnlAmount = null!;
    private Button[] btnPresets = null!;
    private TextBox txtAmount = null!;
    private TextBox txtNote = null!;
    private Button  btnConfirm = null!;
    private Button  btnCancel = null!;

    // ── State ─────────────────────────────────────────────────────────────────
    private int?    _foundMemberId;
    private decimal _currentBalance;

    public TopUpForm()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        Text = "V-T3 CyberZone — Nạp tiền tài khoản";
        Size = new Size(500, 620);
        MinimumSize = Size;
        MaximumSize = Size;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(240, 242, 248);
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;

        // ── Header ────────────────────────────────────────────────────────────
        var pnlHeader = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = NavyBlue };
        var lblTitle  = new Label
        {
            Text = "💰  Nạp tiền tài khoản hội viên",
            Font = new Font("Segoe UI Semibold", 12f, FontStyle.Bold),
            ForeColor = Color.White,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(16, 0, 0, 0)
        };
        pnlHeader.Controls.Add(lblTitle);

        // ── Tìm hội viên ─────────────────────────────────────────────────────
        var pnlSearch = new Panel { Location = new Point(20, 70), Size = new Size(460, 60) };
        var lblSearch = MakeLabel("Tìm hội viên (tên đăng nhập / số điện thoại):", 0, 0);
        txtSearch = new TextBox
        {
            Bounds = new Rectangle(0, 22, 370, 32),
            Font = new Font("Segoe UI", 10.5f),
            PlaceholderText = "Nhập username hoặc số điện thoại...",
            BorderStyle = BorderStyle.FixedSingle
        };
        btnSearch = new Button
        {
            Text = "🔍 Tìm",
            Bounds = new Rectangle(378, 22, 82, 32),
            BackColor = Color.FromArgb(0, 100, 200),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI Semibold", 9f),
            Cursor = Cursors.Hand
        };
        btnSearch.FlatAppearance.BorderSize = 0;
        btnSearch.Click += BtnSearch_Click;
        txtSearch.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) BtnSearch_Click(s!, e); };
        pnlSearch.Controls.AddRange([lblSearch, txtSearch, btnSearch]);

        // ── Thông tin hội viên ────────────────────────────────────────────────
        pnlMemberInfo = new Panel
        {
            Bounds = new Rectangle(20, 145, 460, 110),
            BackColor = Color.FromArgb(235, 240, 255),
            Visible = false
        };
        pnlMemberInfo.Paint += (s, e) =>
        {
            ControlPaint.DrawBorder(e.Graphics, pnlMemberInfo.ClientRectangle,
                Color.FromArgb(150, 170, 220), 1, ButtonBorderStyle.Solid,
                Color.FromArgb(150, 170, 220), 1, ButtonBorderStyle.Solid,
                Color.FromArgb(150, 170, 220), 1, ButtonBorderStyle.Solid,
                Color.FromArgb(150, 170, 220), 1, ButtonBorderStyle.Solid);
        };

        lblMemberName    = MakeLabel("", 14, 12, bold: true, size: 12f);
        lblMemberBalance = MakeLabel("", 14, 38, color: Color.FromArgb(0, 130, 50));
        lblMemberPhone   = MakeLabel("", 14, 62);
        lblMemberStatus  = MakeLabel("", 350, 12, bold: true);
        pnlMemberInfo.Controls.AddRange([lblMemberName, lblMemberBalance, lblMemberPhone, lblMemberStatus]);

        // ── Chọn số tiền preset ───────────────────────────────────────────────
        var lblAmountTitle = MakeLabel("Chọn mệnh giá nạp:", 20, 270, bold: true);
        pnlAmount = new Panel { Bounds = new Rectangle(20, 295, 460, 44) };
        int[] presets = [20000, 50000, 100000, 200000, 500000];
        btnPresets = new Button[presets.Length];
        int px = 0;
        for (int i = 0; i < presets.Length; i++)
        {
            int amt = presets[i];
            var btn = new Button
            {
                Text = amt >= 1000 ? $"{amt / 1000}K" : amt.ToString(),
                Bounds = new Rectangle(px, 0, 80, 40),
                BackColor = Color.White,
                ForeColor = NavyBlue,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 10f),
                Tag = amt,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(180, 200, 230);
            btn.Click += PresetBtn_Click;
            btnPresets[i] = btn;
            px += 86;
        }
        pnlAmount.Controls.AddRange(btnPresets);

        // ── Nhập số tiền tùy chỉnh ────────────────────────────────────────────
        var lblCustom = MakeLabel("Hoặc nhập số tiền khác (đồng):", 20, 348, bold: true);
        txtAmount = new TextBox
        {
            Bounds = new Rectangle(20, 370, 460, 36),
            Font = new Font("Segoe UI", 12f),
            PlaceholderText = "Ví dụ: 150000",
            BorderStyle = BorderStyle.FixedSingle,
            TextAlign = HorizontalAlignment.Right
        };
        txtAmount.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && e.KeyChar != '\b') e.Handled = true; };

        // ── Ghi chú ───────────────────────────────────────────────────────────
        var lblNote = MakeLabel("Ghi chú (tùy chọn):", 20, 418, bold: true);
        txtNote = new TextBox
        {
            Bounds = new Rectangle(20, 440, 460, 32),
            Font = new Font("Segoe UI", 9.5f),
            PlaceholderText = "Ví dụ: Nạp tiền mặt ca sáng",
            BorderStyle = BorderStyle.FixedSingle
        };

        // ── Nút xác nhận ─────────────────────────────────────────────────────
        btnConfirm = new Button
        {
            Text = "✅  XÁC NHẬN NẠP TIỀN",
            Bounds = new Rectangle(20, 494, 320, 48),
            BackColor = AccentGreen,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold),
            Enabled = false,
            Cursor = Cursors.Hand
        };
        btnConfirm.FlatAppearance.BorderSize = 0;
        btnConfirm.Click += BtnConfirm_Click;
        btnConfirm.MouseEnter += (s, e) => btnConfirm.BackColor = Color.FromArgb(0, 130, 50);
        btnConfirm.MouseLeave += (s, e) => btnConfirm.BackColor = AccentGreen;

        btnCancel = new Button
        {
            Text = "Hủy",
            Bounds = new Rectangle(350, 494, 130, 48),
            BackColor = Color.FromArgb(180, 185, 195),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI Semibold", 10f),
            Cursor = Cursors.Hand
        };
        btnCancel.FlatAppearance.BorderSize = 0;
        btnCancel.Click += (s, e) => Close();

        Controls.AddRange([
            pnlHeader, pnlSearch, pnlMemberInfo,
            lblAmountTitle, pnlAmount,
            lblCustom, txtAmount,
            lblNote, txtNote,
            btnConfirm, btnCancel
        ]);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // EVENTS
    // ─────────────────────────────────────────────────────────────────────────
    private void BtnSearch_Click(object? sender, EventArgs e)
    {
        var keyword = txtSearch.Text.Trim();
        if (string.IsNullOrEmpty(keyword)) return;

        // TODO: Gọi API GET /api/members?search=keyword
        // Demo: giả lập tìm thấy
        if (keyword is "gamer_pro" or "0912000111")
        {
            _foundMemberId = 3;
            _currentBalance = 45000m;
            ShowMemberInfo("Nguyễn Văn A", "gamer_pro", "0912000111", 45000m, "ACTIVE");
        }
        else if (keyword is "khach_vip01" or "0912000222")
        {
            _foundMemberId = 4;
            _currentBalance = 120000m;
            ShowMemberInfo("Trần Thị B", "khach_vip01", "0912000222", 120000m, "ACTIVE");
        }
        else
        {
            _foundMemberId = null;
            pnlMemberInfo.Visible = false;
            btnConfirm.Enabled = false;
            MessageBox.Show("Không tìm thấy tài khoản hội viên!", "Thông báo",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowMemberInfo(string name, string username, string phone, decimal balance, string status)
    {
        lblMemberName.Text    = $"👤  {name}  (@{username})";
        lblMemberBalance.Text = $"💰  Số dư hiện tại: {balance:N0} đ";
        lblMemberPhone.Text   = $"📞  {phone}";
        lblMemberStatus.Text  = status == "ACTIVE" ? "✅ Hoạt động" : "🔴 Bị khóa";
        lblMemberStatus.ForeColor = status == "ACTIVE" ? Color.FromArgb(0, 130, 50) : Color.Crimson;
        pnlMemberInfo.Visible = true;
        btnConfirm.Enabled = status == "ACTIVE";
    }

    private void PresetBtn_Click(object? sender, EventArgs e)
    {
        if (sender is not Button btn) return;
        // Reset tất cả preset về màu trắng
        foreach (var b in btnPresets) { b.BackColor = Color.White; b.ForeColor = Color.FromArgb(10, 25, 60); }
        // Highlight preset được chọn
        btn.BackColor = Color.FromArgb(0, 100, 200);
        btn.ForeColor = Color.White;
        txtAmount.Text = btn.Tag?.ToString() ?? "";
    }

    private void BtnConfirm_Click(object? sender, EventArgs e)
    {
        if (!decimal.TryParse(txtAmount.Text, out decimal amount) || amount <= 0)
        {
            MessageBox.Show("Vui lòng nhập số tiền hợp lệ!", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (amount > 10_000_000)
        {
            MessageBox.Show("Số tiền nạp không được vượt quá 10,000,000đ!", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var confirm = MessageBox.Show(
            $"Xác nhận nạp {amount:N0}đ vào tài khoản?\n\nSố dư sau nạp: {_currentBalance + amount:N0}đ",
            "Xác nhận nạp tiền", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes) return;

        // TODO: Gọi API POST /api/members/{id}/topup
        MessageBox.Show(
            $"✅  Nạp tiền thành công!\n\nSố tiền: {amount:N0}đ\nSố dư mới: {_currentBalance + amount:N0}đ\nMã GD: VT3C-{DateTime.Now:mmss}",
            "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);

        DialogResult = DialogResult.OK;
        Close();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // HELPER
    // ─────────────────────────────────────────────────────────────────────────
    private static Label MakeLabel(string text, int x, int y, bool bold = false, float size = 9.5f, Color color = default)
    {
        return new Label
        {
            Text = text,
            Location = new Point(x, y),
            AutoSize = true,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color == default ? Color.FromArgb(40, 50, 70) : color
        };
    }
}


namespace VT3CyberZone.Desktop.Forms;

/// <summary>Form chính — Dashboard quản lý máy trạm (tương tự giao diện Fnet)</summary>
public class MainForm : Form
{
    // ── Dữ liệu demo ──────────────────────────────────────────────────────────
    private readonly string _currentUser;
    private readonly string _currentRole;

    // ── Controls ──────────────────────────────────────────────────────────────
    private Panel pnlHeader = null!;
    private Panel pnlNavbar = null!;
    private Panel pnlContent = null!;
    private Panel pnlStatusBar = null!;
    private DataGridView dgvMachines = null!;
    private Button btnLock = null!;
    private Button[] navButtons = null!;
    private Label lblStatusLeft = null!;
    private Label lblStatusRight = null!;
    private System.Windows.Forms.Timer timerRefresh = null!;
    private System.Windows.Forms.Timer timerClock = null!;

    // ── Colors ────────────────────────────────────────────────────────────────
    static readonly Color NavyBlue     = Color.FromArgb(10, 25, 60);
    static readonly Color NavbarBg     = Color.FromArgb(30, 50, 100);
    static readonly Color NavSelected  = Color.FromArgb(0, 120, 215);
    static readonly Color StatusGreen  = Color.FromArgb(0, 160, 50);
    static readonly Color StatusRed    = Color.FromArgb(200, 30, 30);
    static readonly Color StatusYellow = Color.FromArgb(220, 160, 0);
    static readonly Color StatusGray   = Color.FromArgb(120, 120, 130);
    static readonly Color RowInUse     = Color.FromArgb(220, 245, 220);
    static readonly Color RowOffline   = Color.FromArgb(245, 220, 220);
    static readonly Color RowMaint     = Color.FromArgb(255, 245, 210);
    static readonly Color GridHeader   = Color.FromArgb(40, 60, 110);

    public MainForm(string username, string role)
    {
        _currentUser = username;
        _currentRole = role;
        InitializeComponent();
        LoadMachineData();
        SetupTimers();
    }

    private void InitializeComponent()
    {
        // ── Form ──────────────────────────────────────────────────────────────
        Text = "V-T3 CyberZone — Quản lý phòng máy";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1200, 700);
        BackColor = Color.FromArgb(240, 242, 248);
        Font = new Font("Segoe UI", 9f);
        Icon = SystemIcons.Shield;

        BuildHeader();
        BuildNavbar();
        BuildContent();
        BuildStatusBar();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // HEADER
    // ─────────────────────────────────────────────────────────────────────────
    private void BuildHeader()
    {
        pnlHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = NavyBlue,
            Padding = new Padding(8, 0, 8, 0)
        };

        // Logo
        var lblLogo = new Label
        {
            Text = "⚡ V-T3  CYBERZONE",
            Font = new Font("Segoe UI Black", 16f, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(16, 12)
        };

        // Nút khóa chương trình
        btnLock = new Button
        {
            Text = "🔒  Khóa chương trình",
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.White,
            BackColor = Color.FromArgb(60, 80, 130),
            FlatStyle = FlatStyle.Flat,
            AutoSize = true,
            Location = new Point(300, 13),
            Cursor = Cursors.Hand,
            Height = 30
        };
        btnLock.FlatAppearance.BorderColor = Color.FromArgb(100, 130, 200);
        btnLock.Click += (s, e) => { Hide(); new LoginForm().Show(); };

        // Thông tin user bên phải
        var lblUser = new Label
        {
            Text = $"👤  {_currentUser}  [{_currentRole}]",
            Font = new Font("Segoe UI Semibold", 9.5f),
            ForeColor = Color.FromArgb(180, 210, 255),
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        lblUser.Location = new Point(ClientSize.Width - lblUser.PreferredWidth - 120, 18);

        pnlHeader.Controls.AddRange([lblLogo, btnLock, lblUser]);
        Controls.Add(pnlHeader);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // NAVBAR
    // ─────────────────────────────────────────────────────────────────────────
    private void BuildNavbar()
    {
        pnlNavbar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = NavbarBg
        };

        string[] tabs = ["🖥️  Máy", "👥  Tài khoản", "📋  Nhật ký GD", "🖱️  Nhóm máy", "👤  Nhóm người dùng", "🎫  Bán thẻ", "⚙️  Cài đặt"];
        navButtons = new Button[tabs.Length];
        int x = 0;

        for (int i = 0; i < tabs.Length; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Text = tabs[i],
                Font = new Font("Segoe UI", 9f, i == 0 ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = i == 0 ? Color.White : Color.FromArgb(180, 200, 240),
                BackColor = i == 0 ? NavSelected : Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Height = 44,
                Width = 148,
                Location = new Point(x, 0),
                Cursor = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleCenter
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (s, e) => NavClick(idx);
            navButtons[i] = btn;
            x += 148;
        }

        pnlNavbar.Controls.AddRange(navButtons);
        Controls.Add(pnlNavbar);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // CONTENT — DataGridView danh sách máy
    // ─────────────────────────────────────────────────────────────────────────
    private void BuildContent()
    {
        pnlContent = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(240, 242, 248),
            Padding = new Padding(8)
        };

        // Toolbar trên bảng
        var toolbar = BuildContentToolbar();
        toolbar.Dock = DockStyle.Top;
        toolbar.Height = 46;

        // DataGridView
        dgvMachines = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            ReadOnly = true,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(210, 215, 230),
            BackgroundColor = Color.White,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            Font = new Font("Segoe UI", 9f),
            ColumnHeadersHeight = 36,
            RowTemplate = { Height = 30 }
        };

        // Header style
        dgvMachines.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = GridHeader,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            Padding = new Padding(4, 0, 0, 0)
        };
        dgvMachines.EnableHeadersVisualStyles = false;

        // Alternating row
        dgvMachines.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(248, 250, 255)
        };

        BuildColumns();
        dgvMachines.CellFormatting += DgvMachines_CellFormatting;
        dgvMachines.RowPrePaint += DgvMachines_RowPrePaint;
        dgvMachines.CellDoubleClick += DgvMachines_CellDoubleClick;

        pnlContent.Controls.Add(dgvMachines);
        pnlContent.Controls.Add(toolbar);
        Controls.Add(pnlContent);
    }

    private Panel BuildContentToolbar()
    {
        var panel = new Panel { BackColor = Color.White, Padding = new Padding(8, 6, 8, 6) };

        var btnMoMay = MakeToolButton("▶  Mở máy", Color.FromArgb(0, 150, 60));
        btnMoMay.Location = new Point(8, 8);
        btnMoMay.Click += (s, e) => OpenMachine();

        var btnDongMay = MakeToolButton("⏹  Đóng phiên", Color.FromArgb(200, 50, 50));
        btnDongMay.Location = new Point(130, 8);
        btnDongMay.Click += (s, e) => CloseSession();

        var btnNapTien = MakeToolButton("💰  Nạp tiền", Color.FromArgb(0, 120, 215));
        btnNapTien.Location = new Point(260, 8);
        btnNapTien.Click += (s, e) => OpenTopUpDialog();

        var btnTatMay = MakeToolButton("⚡  Tắt máy", Color.FromArgb(100, 50, 150));
        btnTatMay.Location = new Point(390, 8);

        var btnRefresh = MakeToolButton("🔄  Làm mới", Color.FromArgb(80, 100, 130));
        btnRefresh.Location = new Point(520, 8);
        btnRefresh.Click += (s, e) => LoadMachineData();

        // Search box
        var lblSearch = new Label { Text = "🔍", Font = new Font("Segoe UI", 10f), Location = new Point(680, 12), AutoSize = true, ForeColor = Color.Gray };
        var txtSearch = new TextBox
        {
            PlaceholderText = "Tìm tên máy / người dùng...",
            Location = new Point(700, 10),
            Width = 220,
            Font = new Font("Segoe UI", 9.5f),
            BorderStyle = BorderStyle.FixedSingle
        };
        txtSearch.TextChanged += (s, e) => FilterGrid(txtSearch.Text);

        panel.Controls.AddRange([btnMoMay, btnDongMay, btnNapTien, btnTatMay, btnRefresh, lblSearch, txtSearch]);
        return panel;
    }

    private static Button MakeToolButton(string text, Color color)
    {
        var btn = new Button
        {
            Text = text,
            Font = new Font("Segoe UI Semibold", 9f),
            ForeColor = Color.White,
            BackColor = color,
            FlatStyle = FlatStyle.Flat,
            Width = 118,
            Height = 30,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    private void BuildColumns()
    {
        (string header, int width, string name)[] cols =
        [
            ("Tên máy",       110, "colName"),
            ("Tình trạng",    140, "colStatus"),
            ("Người dùng",    130, "colUser"),
            ("Nhóm máy",       95, "colGroup"),
            ("Bắt đầu",        85, "colStart"),
            ("Thời gian",      75, "colTime"),
            ("Số tiền (đ)",   100, "colAmount"),
            ("Địa chỉ IP",    110, "colIp"),
            ("Ghi chú",       200, "colNote"),
        ];

        foreach (var (header, width, name) in cols)
        {
            dgvMachines.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                Name = name,
                Width = width,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                DefaultCellStyle = new DataGridViewCellStyle { Padding = new Padding(4, 0, 0, 0) }
            });
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // STATUS BAR
    // ─────────────────────────────────────────────────────────────────────────
    private void BuildStatusBar()
    {
        pnlStatusBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            BackColor = NavyBlue,
            Padding = new Padding(8, 4, 8, 0)
        };

        lblStatusLeft = new Label
        {
            Text = $"V-T3 CyberZone  |  {DateTime.Now:dd/MM/yyyy}  |  HQ: 0905111222",
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Color.FromArgb(170, 200, 255),
            AutoSize = true,
            Location = new Point(8, 6)
        };

        lblStatusRight = new Label
        {
            Text = "Đang tải...",
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Color.FromArgb(170, 200, 255),
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(800, 6)
        };

        pnlStatusBar.Controls.AddRange([lblStatusLeft, lblStatusRight]);
        Controls.Add(pnlStatusBar);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // DATA LOADING
    // ─────────────────────────────────────────────────────────────────────────
    private void LoadMachineData()
    {
        dgvMachines.Rows.Clear();

        // ── Dữ liệu demo (sau thay bằng API call) ─────────────────────────
        object[][] sampleData =
        [
            ["VT3-MAY01", "IN_USE",      "gamer_pro",   "Standard",  "21:00:00", "00:45", "7,500",  "192.168.1.11", ""],
            ["VT3-MAY02", "IDLE",        "",            "VIP",       "",         "",      "",       "192.168.1.12", ""],
            ["VT3-MAY03", "OFFLINE",     "",            "Standard",  "",         "",      "",       "192.168.1.13", "Chưa bật"],
            ["VT3-VIP01", "IN_USE",      "khach_vip01", "VIP",       "21:15:00", "00:30", "7,500",  "192.168.1.21", ""],
            ["VT3-VIP02", "MAINTENANCE", "",            "VIP",       "",         "",      "",       "192.168.1.22", "Đang sửa màn hình"],
            ["VT3-PRO01", "IDLE",        "",            "Pro Arena", "",         "",      "",       "192.168.1.31", ""],
        ];

        foreach (var row in sampleData)
            dgvMachines.Rows.Add(row);

        UpdateStatusBar();
    }

    private void UpdateStatusBar()
    {
        int total = dgvMachines.Rows.Count;
        int inUse = dgvMachines.Rows.Cast<DataGridViewRow>()
            .Count(r => r.Cells["colStatus"].Value?.ToString() == "IN_USE");
        int idle = dgvMachines.Rows.Cast<DataGridViewRow>()
            .Count(r => r.Cells["colStatus"].Value?.ToString() == "IDLE");
        int offline = dgvMachines.Rows.Cast<DataGridViewRow>()
            .Count(r => r.Cells["colStatus"].Value?.ToString() == "OFFLINE");
        int maint = dgvMachines.Rows.Cast<DataGridViewRow>()
            .Count(r => r.Cells["colStatus"].Value?.ToString() == "MAINTENANCE");

        lblStatusRight.Text =
            $"🖥️ Tổng: {total}   " +
            $"🟢 Đang dùng: {inUse}   " +
            $"⚪ Trống: {idle}   " +
            $"🔴 Offline: {offline}   " +
            $"🟡 Bảo trì: {maint}   " +
            $"| {DateTime.Now:HH:mm:ss}";
    }

    // ─────────────────────────────────────────────────────────────────────────
    // CELL FORMATTING — Màu sắc theo trạng thái
    // ─────────────────────────────────────────────────────────────────────────
    private void DgvMachines_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (dgvMachines.Columns[e.ColumnIndex].Name != "colStatus") return;
        var status = e.Value?.ToString();
        (e.Value, e.CellStyle.ForeColor, e.CellStyle.BackColor, e.CellStyle.Font) = status switch
        {
            "IN_USE"      => ("● Đang sử dụng", Color.White, StatusGreen,  new Font("Segoe UI Semibold", 9f)),
            "IDLE"        => ("● Trống",         Color.White, StatusGray,   new Font("Segoe UI", 9f)),
            "MAINTENANCE" => ("● Bảo trì",       Color.White, StatusYellow, new Font("Segoe UI Semibold", 9f)),
            "OFFLINE"     => ("● Mất kết nối",   Color.White, StatusRed,    new Font("Segoe UI Semibold", 9f)),
            _             => (status,             Color.Black, Color.White,  dgvMachines.Font)
        };
        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        e.FormattingApplied = true;
    }

    private void DgvMachines_RowPrePaint(object? sender, DataGridViewRowPrePaintEventArgs e)
    {
        var row = dgvMachines.Rows[e.RowIndex];
        var status = row.Cells["colStatus"].Value?.ToString();
        row.DefaultCellStyle.BackColor = status switch
        {
            "IN_USE"      => RowInUse,
            "OFFLINE"     => RowOffline,
            "MAINTENANCE" => RowMaint,
            _             => Color.White
        };
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ACTIONS
    // ─────────────────────────────────────────────────────────────────────────
    private void OpenMachine()
    {
        if (dgvMachines.SelectedRows.Count == 0)
        {
            MessageBox.Show("Vui lòng chọn máy trạm cần mở!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var row = dgvMachines.SelectedRows[0];
        var status = row.Cells["colStatus"].Value?.ToString();
        if (status is "IN_USE" or "MAINTENANCE")
        {
            MessageBox.Show("Máy này không thể mở — đang sử dụng hoặc bảo trì!", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var machineCode  = row.Cells["colName"].Value?.ToString() ?? "";
        var group        = row.Cells["colGroup"].Value?.ToString() ?? "";
        // TODO: Lấy hourlyRate từ API thay vì hardcode
        decimal hourlyRate = group.Contains("VIP") ? 15000m : group.Contains("Pro") ? 20000m : 10000m;
        using var form = new OpenMachineForm(machineCode, group, hourlyRate);
        if (form.ShowDialog(this) == DialogResult.OK)
            LoadMachineData(); // Refresh lại danh sách
    }

    private void CloseSession()
    {
        if (dgvMachines.SelectedRows.Count == 0) return;
        var row = dgvMachines.SelectedRows[0];
        if (row.Cells["colStatus"].Value?.ToString() != "IN_USE")
        {
            MessageBox.Show("Máy này không có phiên đang hoạt động!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var confirm = MessageBox.Show($"Đóng phiên máy {row.Cells["colName"].Value}?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm == DialogResult.Yes)
            MessageBox.Show("Đã đóng phiên! (Demo)", "Thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OpenTopUpDialog()
    {
        using var form = new TopUpForm();
        form.ShowDialog(this);
    }

    private void FilterGrid(string keyword)
    {
        // TODO: Filter DataGridView theo từ khóa
        // Sẽ implement khi kết nối dữ liệu thực từ API
    }

    private void DgvMachines_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var row = dgvMachines.Rows[e.RowIndex];
        var name = row.Cells["colName"].Value;
        var status = row.Cells["colStatus"].Value;
        var user = row.Cells["colUser"].Value;
        MessageBox.Show(
            $"Máy: {name}\nTrạng thái: {status}\nNgười dùng: {user}\n\n(Double-click sẽ mở form chi tiết)",
            "Chi tiết máy trạm", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void NavClick(int idx)
    {
        for (int i = 0; i < navButtons.Length; i++)
        {
            navButtons[i].BackColor = i == idx ? NavSelected : Color.Transparent;
            navButtons[i].ForeColor = i == idx ? Color.White : Color.FromArgb(180, 200, 240);
            navButtons[i].Font = new Font("Segoe UI", 9f, i == idx ? FontStyle.Bold : FontStyle.Regular);
        }
        // TODO: Chuyển panel nội dung theo tab
    }

    // ─────────────────────────────────────────────────────────────────────────
    // TIMERS
    // ─────────────────────────────────────────────────────────────────────────
    private void SetupTimers()
    {
        // Refresh dữ liệu mỗi 30 giây
        timerRefresh = new System.Windows.Forms.Timer { Interval = 30_000 };
        timerRefresh.Tick += (s, e) => LoadMachineData();
        timerRefresh.Start();

        // Cập nhật đồng hồ trạng thái mỗi giây
        timerClock = new System.Windows.Forms.Timer { Interval = 1_000 };
        timerClock.Tick += (s, e) => UpdateStatusBar();
        timerClock.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timerRefresh?.Dispose();
        timerClock?.Dispose();
        base.OnFormClosed(e);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // HELPER — DoubleBuffered cho DataGridView (hết lag khi scroll)
    // ─────────────────────────────────────────────────────────────────────────
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        typeof(DataGridView)
            .GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(dgvMachines, true);
    }
}

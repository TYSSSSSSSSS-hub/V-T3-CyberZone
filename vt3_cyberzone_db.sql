-- =========================================================================
-- KHỞI TẠO CƠ SỞ DỮ LIỆU: V-T3 CYBERZONE & V-T3 FOOD
-- =========================================================================
DROP DATABASE IF EXISTS vt3_cyberzone_db;
CREATE DATABASE vt3_cyberzone_db CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE vt3_cyberzone_db;

-- =========================================================================
-- PHÂN HỆ 1: QUẢN TRỊ & V-T3 CYBERZONE (QUẢN LÝ PHÒNG MÁY)
-- =========================================================================

-- 1. Bảng Tài khoản (Admin, Thu ngân, Hội viên)
CREATE TABLE users (
    id INT AUTO_INCREMENT PRIMARY KEY,
    username VARCHAR(50) NOT NULL UNIQUE,
    password_hash VARCHAR(255) NOT NULL,
    full_name VARCHAR(100),
    phone VARCHAR(15),
    role ENUM('ADMIN', 'STAFF', 'MEMBER') NOT NULL DEFAULT 'MEMBER',
    balance DECIMAL(12, 2) NOT NULL DEFAULT 0.00,
    status ENUM('ACTIVE', 'LOCKED') NOT NULL DEFAULT 'ACTIVE',
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
);

-- 2. Bảng Nhóm máy (Thường, VIP, Thi đấu)
CREATE TABLE machine_groups (
    id INT AUTO_INCREMENT PRIMARY KEY,
    group_name VARCHAR(50) NOT NULL UNIQUE,
    hourly_rate DECIMAL(10, 2) NOT NULL,
    specs TEXT
);

-- 3. Bảng Máy trạm (Workstations)
CREATE TABLE workstations (
    id INT AUTO_INCREMENT PRIMARY KEY,
    machine_code VARCHAR(20) NOT NULL UNIQUE,
    group_id INT NOT NULL,
    ip_address VARCHAR(45),
    status ENUM('OFFLINE', 'IDLE', 'IN_USE', 'MAINTENANCE') NOT NULL DEFAULT 'OFFLINE',
    FOREIGN KEY (group_id) REFERENCES machine_groups(id) ON DELETE RESTRICT
);

-- 4. Bảng Phiên chơi (Usage Sessions)
CREATE TABLE usage_sessions (
    id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NULL, -- NULL nếu là khách vãng lai mở máy trả sau
    workstation_id INT NOT NULL,
    start_time DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    end_time DATETIME NULL,
    total_cost DECIMAL(12, 2) DEFAULT 0.00,
    status ENUM('ACTIVE', 'CLOSED') NOT NULL DEFAULT 'ACTIVE',
    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE SET NULL,
    FOREIGN KEY (workstation_id) REFERENCES workstations(id) ON DELETE RESTRICT
);

-- =========================================================================
-- PHÂN HỆ 2: V-T3 FOOD & QUẢN LÝ KHO ĐỊNH LƯỢNG (F&B)
-- =========================================================================

-- 5. Bảng Danh mục thực đơn
CREATE TABLE categories (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    display_order INT DEFAULT 1
);

-- 6. Bảng Món ăn / Sản phẩm
CREATE TABLE products (
    id INT AUTO_INCREMENT PRIMARY KEY,
    category_id INT NOT NULL,
    name VARCHAR(150) NOT NULL,
    price DECIMAL(10, 2) NOT NULL,
    image_url VARCHAR(255),
    is_available BOOLEAN NOT NULL DEFAULT TRUE,
    FOREIGN KEY (category_id) REFERENCES categories(id) ON DELETE RESTRICT
);

-- 7. Bảng Nguyên vật liệu tồn kho (Ingredients)
CREATE TABLE ingredients (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(150) NOT NULL,
    unit VARCHAR(30) NOT NULL, -- gói, quả, gram, lon, chai
    stock_quantity DECIMAL(10, 2) NOT NULL DEFAULT 0.00,
    min_threshold DECIMAL(10, 2) NOT NULL DEFAULT 5.00 -- Mức cảnh báo sắp hết hàng
);

-- 8. Bảng Định lượng công thức món (Product Recipes / BOM)
CREATE TABLE product_recipes (
    id INT AUTO_INCREMENT PRIMARY KEY,
    product_id INT NOT NULL,
    ingredient_id INT NOT NULL,
    quantity_required DECIMAL(10, 2) NOT NULL, -- Số lượng nguyên liệu cần cho 1 phần
    FOREIGN KEY (product_id) REFERENCES products(id) ON DELETE CASCADE,
    FOREIGN KEY (ingredient_id) REFERENCES ingredients(id) ON DELETE RESTRICT
);

-- 9. Bảng Đơn đặt đồ ăn (Orders)
CREATE TABLE orders (
    id INT AUTO_INCREMENT PRIMARY KEY,
    order_code VARCHAR(20) NOT NULL UNIQUE, -- VD: VT3F-0001
    user_id INT NULL,
    workstation_id INT NOT NULL, -- Đặt từ máy trạm nào để nhân viên bưng ra
    total_amount DECIMAL(12, 2) NOT NULL,
    payment_method ENUM('CASH', 'ACCOUNT_BALANCE') NOT NULL,
    order_status ENUM('PENDING', 'PREPARING', 'COMPLETED', 'CANCELLED') NOT NULL DEFAULT 'PENDING',
    note VARCHAR(255),
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE SET NULL,
    FOREIGN KEY (workstation_id) REFERENCES workstations(id) ON DELETE RESTRICT
);

-- 10. Bảng Chi tiết đơn đồ ăn (Order Items)
CREATE TABLE order_items (
    id INT AUTO_INCREMENT PRIMARY KEY,
    order_id INT NOT NULL,
    product_id INT NOT NULL,
    quantity INT NOT NULL,
    unit_price DECIMAL(10, 2) NOT NULL,
    FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE,
    FOREIGN KEY (product_id) REFERENCES products(id) ON DELETE RESTRICT
);

-- =========================================================================
-- PHÂN HỆ 3: TÀI CHÍNH & LỊCH SỬ DÒNG TIỀN CHUNG
-- =========================================================================

-- 11. Bảng Lịch sử giao dịch (Transactions)
CREATE TABLE transactions (
    id INT AUTO_INCREMENT PRIMARY KEY,
    trans_code VARCHAR(25) NOT NULL UNIQUE, -- VD: VT3C-0001
    user_id INT NULL,
    staff_id INT NULL, -- Thu ngân thực hiện giao dịch
    order_id INT NULL, -- Liên kết với đơn V-T3 Food nếu là giao dịch mua đồ ăn
    type ENUM('TOP_UP', 'GAME_FEE', 'FOOD_ORDER', 'REFUND') NOT NULL,
    amount DECIMAL(12, 2) NOT NULL,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE SET NULL,
    FOREIGN KEY (staff_id) REFERENCES users(id) ON DELETE SET NULL,
    FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE SET NULL
);

-- =========================================================================
-- KHỞI TẠO DỮ LIỆU MẶC ĐỊNH HỆ THỐNG (KHÔNG CHỨA MÁY ẢO HAY DỮ LIỆU GIẢ)
-- =========================================================================

-- 1. Tài khoản Quản trị mặc định (Mật khẩu: '123456' mã hóa BCrypt)
INSERT INTO users (username, password_hash, full_name, phone, role, balance, status) VALUES
('admin_vt3', '$2a$11$Bmv3SGBuC21OVbIj9uyPR.z3oL0d1lzrlWRYcQDmtQXVShyZjvBnS', 'Quản Trị Viên V-T3', '0905111222', 'ADMIN', 0, 'ACTIVE');

-- 2. Nhóm máy mặc định (Machine Groups) — Máy trạm thật sẽ tự động thêm khi kết nối Server
INSERT INTO machine_groups (group_name, hourly_rate, specs) VALUES
('Standard Zone', 10000.00, 'Core i5-12400F | RAM 16GB | RTX 3060 | Màn 180Hz'),
('VIP CyberZone', 15000.00, 'Core i5-13400F | RAM 32GB | RTX 4060 Ti | Màn 240Hz | Gear Cơ'),
('Pro Arena (Thi Đấu)', 20000.00, 'Core i7-14700K | RAM 32GB | RTX 4070 | Màn Zowie 360Hz');

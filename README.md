# ⚡ V-T3 CyberZone — Hệ thống Quản lý Phòng Net

> Đồ án môn học — Hệ thống quản lý phòng máy tích hợp F&B

## 🚀 Công nghệ

| Layer | Công nghệ |
|---|---|
| Desktop App | C# WinForms .NET 10 |
| Backend API | ASP.NET Core 10 + SignalR |
| Database | MySQL 8 + Entity Framework Core |
| Web nhúng | HTML/CSS/JS + WebView2 |

## 📁 Cấu trúc

```
V-T3 CyberZone/
├── src/
│   ├── VT3CyberZone.Server/    ← Backend API + SignalR Hub
│   └── VT3CyberZone.Desktop/   ← WinForms Client App
├── vt3_cyberzone_db.sql         ← Database schema + seed data
└── VT3CyberZone.sln
```

## ⚙️ Cài đặt

### 1. Database
```bash
mysql -u root -p < vt3_cyberzone_db.sql
```

### 2. Chạy Backend
```bash
cd src/VT3CyberZone.Server
dotnet run
```

### 3. Chạy Desktop App
```bash
cd src/VT3CyberZone.Desktop
dotnet run
```

## 🔑 Tài khoản demo

| Username | Password | Role |
|---|---|---|
| admin_vt3 | 123456 | ADMIN |
| thungan_ca1 | 123456 | STAFF |
| gamer_pro | 123456 | MEMBER |

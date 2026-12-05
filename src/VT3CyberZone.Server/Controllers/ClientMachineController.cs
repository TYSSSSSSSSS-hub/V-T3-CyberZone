using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using VT3CyberZone.Server.Data;
using VT3CyberZone.Server.DTOs;
using VT3CyberZone.Server.Models;
using VT3CyberZone.Server.Security;

namespace VT3CyberZone.Server.Controllers;

[ApiController]
[Route("api/client")]
public class ClientMachineController(
    AppDbContext db,
    IConfiguration config,
    IWebHostEnvironment environment) : ControllerBase
{
    private static readonly ConcurrentDictionary<int, DateTime> WorkstationLastSeenUtc = new();

    public static bool IsWorkstationLive(int workstationId)
        => WorkstationLastSeenUtc.TryGetValue(workstationId, out var seen)
           && (DateTime.UtcNow - seen).TotalSeconds <= 30;

    [AllowAnonymous]
    [HttpGet("server-info")]
    public IActionResult GetServerInfo()
    {
        var lanIp = DetectLanIpv4();
        var port = Request.Host.Port ?? 5121;
        var suggestedUrl = !string.IsNullOrWhiteSpace(lanIp)
            ? $"{Request.Scheme}://{lanIp}:{port}"
            : $"{Request.Scheme}://{Request.Host}";

        return Ok(new
        {
            suggestedServerUrl = suggestedUrl,
            lanIp
        });
    }

    [AllowAnonymous]
    [HttpPost("register-machine")]
    public async Task<IActionResult> RegisterMachine([FromBody] ClientRegisterMachineRequest request)
    {
        var ipAddress = ResolveIpAddress(request.IpAddress);
        var machineCode = NormalizeMachineCode(request.MachineCode, ipAddress);

        var workstation = await db.Workstations
            .Include(w => w.Group)
            .FirstOrDefaultAsync(w => w.MachineCode == machineCode);

        if (workstation is null)
        {
            var shop = await db.CafeShops
                .Where(s => s.Status == CafeShopStatus.ACTIVE)
                .OrderBy(s => s.Id)
                .FirstOrDefaultAsync();

            if (shop is null)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "Chưa có phòng máy nào ở trạng thái hoạt động." });
            }

            var group = await EnsureDefaultGroupAsync(shop.Id);
            workstation = new Workstation
            {
                MachineCode = machineCode,
                GroupId = group.Id,
                Group = group,
                IpAddress = ipAddress,
                Status = WorkstationStatus.IDLE
            };
            db.Workstations.Add(workstation);
            await db.SaveChangesAsync();
        }
        else
        {
            var hasActiveSession = await db.UsageSessions
                .AnyAsync(s => s.WorkstationId == workstation.Id && s.Status == SessionStatus.ACTIVE);

            workstation.IpAddress = ipAddress;
            if (!hasActiveSession && workstation.Status == WorkstationStatus.OFFLINE)
            {
                workstation.Status = WorkstationStatus.IDLE;
            }
            await db.SaveChangesAsync();
        }

        WorkstationLastSeenUtc[workstation.Id] = DateTime.UtcNow;

        return Ok(new ClientMachineInfoResponse(
            workstation.Id,
            workstation.MachineCode,
            workstation.Group.GroupName,
            workstation.Group.HourlyRate,
            workstation.Status.ToString()));
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] ClientLoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new
            {
                error = "MISSING_FIELDS",
                message = "Tài khoản hoặc Mật khẩu không hợp lệ"
            });
        }

        var username = request.Username.Trim();
        var user = await db.Users
            .Include(u => u.CafeShop)
            .FirstOrDefaultAsync(u => u.Username == username);

        // Chỉ chấp nhận tài khoản HỘI VIÊN (MEMBER) đã được tạo trên App Quản Lý
        if (user is null
            || user.Role != UserRole.MEMBER
            || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Unauthorized(new
            {
                error = "INVALID_CREDENTIALS",
                message = "Tài khoản hoặc Mật khẩu không hợp lệ"
            });
        }

        if (user.Status == UserStatus.LOCKED)
        {
            return Unauthorized(new
            {
                error = "ACCOUNT_LOCKED",
                message = "Tài khoản hội viên đang bị khóa, vui lòng liên hệ thu ngân"
            });
        }

        if (user.CafeShop.Status != CafeShopStatus.ACTIVE)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                error = "SHOP_INACTIVE",
                message = "Phòng máy hiện chưa được kích hoạt"
            });
        }

        var ipAddress = ResolveIpAddress(request.IpAddress);
        var machineCode = NormalizeMachineCode(request.MachineCode, ipAddress);

        var workstation = await EnsureWorkstationForShopAsync(machineCode, ipAddress, user.CafeShopId);
        if (workstation.Status == WorkstationStatus.MAINTENANCE)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                error = "MACHINE_LOCKED",
                message = "Máy trạm đang bảo trì hoặc bị khóa bởi quản trị viên"
            });
        }

        // Kiểm tra phiên đang mở của tài khoản ở máy khác
        var otherSessions = await db.UsageSessions
            .Include(s => s.Workstation)
            .Where(s => s.UserId == user.Id && s.Status == SessionStatus.ACTIVE && s.WorkstationId != workstation.Id)
            .ToListAsync();

        foreach (var other in otherSessions)
        {
            if (IsWorkstationLive(other.WorkstationId))
            {
                return Conflict(new
                {
                    error = "ALREADY_IN_USE",
                    message = $"Tài khoản đang được đăng nhập tại máy {other.Workstation.MachineCode}"
                });
            }

            // Đóng phiên cũ bị treo (ví dụ mất điện hoặc dữ liệu mẫu) không trừ lố tiền
            other.Status = SessionStatus.CLOSED;
            other.EndTime = DateTime.Now;
            if (other.Workstation.Status == WorkstationStatus.IN_USE)
            {
                other.Workstation.Status = WorkstationStatus.IDLE;
            }
        }

        // Kiểm tra phiên hiện có ngay trên máy trạm này
        var existingMachineSession = await db.UsageSessions
            .FirstOrDefaultAsync(s => s.WorkstationId == workstation.Id && s.Status == SessionStatus.ACTIVE);

        if (existingMachineSession is not null && existingMachineSession.UserId != user.Id)
        {
            if (IsWorkstationLive(workstation.Id) && existingMachineSession.UserId.HasValue)
            {
                return Conflict(new
                {
                    error = "MACHINE_BUSY",
                    message = "Máy trạm này đang có hội viên khác sử dụng"
                });
            }

            existingMachineSession.Status = SessionStatus.CLOSED;
            existingMachineSession.EndTime = DateTime.Now;
            existingMachineSession = null;
        }

        var hourlyRate = workstation.Group.HourlyRate > 0 ? workstation.Group.HourlyRate : 10_000m;
        var now = DateTime.Now;

        // Nếu thu ngân vừa mở sẵn phiên cho đúng hội viên này trên máy này trong vòng 30 phút thì nối tiếp phiên
        UsageSession activeSession;
        int elapsedSeconds = 0;
        decimal costSoFar = 0m;

        if (existingMachineSession is not null && existingMachineSession.UserId == user.Id)
        {
            if ((now - existingMachineSession.StartTime).TotalHours > 12 && !IsWorkstationLive(workstation.Id))
            {
                // Phiên mẫu cũ bị treo nhiều ngày -> làm mới giờ bắt đầu
                existingMachineSession.StartTime = now;
                existingMachineSession.TotalCost = 0m;
            }

            activeSession = existingMachineSession;
            elapsedSeconds = Math.Max(0, (int)(now - activeSession.StartTime).TotalSeconds);
            costSoFar = Math.Round(((decimal)elapsedSeconds / 3600m) * hourlyRate, 0, MidpointRounding.AwayFromZero);
        }
        else
        {
            activeSession = new UsageSession
            {
                UserId = user.Id,
                WorkstationId = workstation.Id,
                StartTime = now,
                Status = SessionStatus.ACTIVE,
                TotalCost = 0m
            };
        }

        var remainingBalance = user.Balance - costSoFar;
        var remainingSeconds = (int)Math.Floor((double)(remainingBalance / hourlyRate) * 3600.0);

        // Kiểm tra số dư > 0 và đủ thời gian chơi (tối thiểu 60 giây = 1 phút)
        if (user.Balance <= 0m || remainingBalance <= 0m || remainingSeconds < 60)
        {
            if (existingMachineSession is not null)
            {
                existingMachineSession.Status = SessionStatus.CLOSED;
                existingMachineSession.EndTime = now;
                workstation.Status = WorkstationStatus.IDLE;
                await db.SaveChangesAsync();
            }

            return BadRequest(new
            {
                error = "INSUFFICIENT_BALANCE",
                message = "Không đủ tiền, vui lòng nạp thêm"
            });
        }

        if (activeSession.Id == 0)
        {
            db.UsageSessions.Add(activeSession);
        }

        workstation.Status = WorkstationStatus.IN_USE;
        workstation.IpAddress = ipAddress;
        await db.SaveChangesAsync();

        WorkstationLastSeenUtc[workstation.Id] = DateTime.UtcNow;

        var token = GenerateMemberJwt(user, activeSession.Id, workstation.Id);

        return Ok(new ClientSessionStateDto(
            token,
            activeSession.Id,
            workstation.Id,
            workstation.MachineCode,
            workstation.Group.GroupName,
            hourlyRate,
            user.Id,
            user.Username,
            user.FullName,
            user.Balance,
            costSoFar,
            remainingBalance,
            activeSession.StartTime,
            elapsedSeconds,
            remainingSeconds));
    }

    [Authorize(Roles = "MEMBER")]
    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat([FromBody] ClientHeartbeatRequest request)
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
            return Unauthorized();

        WorkstationLastSeenUtc[request.WorkstationId] = DateTime.UtcNow;

        var session = await db.UsageSessions
            .Include(s => s.User)
            .Include(s => s.Workstation)
            .ThenInclude(w => w.Group)
            .FirstOrDefaultAsync(s => s.Id == request.SessionId && s.UserId == userId);

        if (session is null || session.Status != SessionStatus.ACTIVE || session.User is null)
        {
            return Ok(new ClientHeartbeatResponse(
                Active: false,
                Reason: "SESSION_CLOSED",
                Message: "Phiên chơi đã kết thúc. Vui lòng đăng nhập lại.",
                InitialBalance: 0m,
                CostSoFar: 0m,
                RemainingBalance: 0m,
                ElapsedSeconds: 0,
                RemainingSeconds: 0,
                HourlyRate: 0m));
        }

        if (session.User.Status == UserStatus.LOCKED || session.Workstation.Status == WorkstationStatus.MAINTENANCE)
        {
            await SettleAndCloseSessionAsync(session, DateTime.Now);
            return Ok(new ClientHeartbeatResponse(
                Active: false,
                Reason: "LOCKED_BY_ADMIN",
                Message: "Máy trạm hoặc tài khoản đã bị khóa bởi quản trị viên.",
                InitialBalance: session.User.Balance,
                CostSoFar: session.TotalCost,
                RemainingBalance: session.User.Balance,
                ElapsedSeconds: 0,
                RemainingSeconds: 0,
                HourlyRate: session.Workstation.Group.HourlyRate));
        }

        var now = DateTime.Now;
        var hourlyRate = session.Workstation.Group.HourlyRate > 0 ? session.Workstation.Group.HourlyRate : 10_000m;
        var elapsedSeconds = Math.Max(0, (int)(now - session.StartTime).TotalSeconds);
        var costSoFar = Math.Round(((decimal)elapsedSeconds / 3600m) * hourlyRate, 0, MidpointRounding.AwayFromZero);
        var remainingBalance = session.User.Balance - costSoFar;
        var remainingSeconds = (int)Math.Floor((double)(remainingBalance / hourlyRate) * 3600.0);

        if (remainingBalance <= 0m || remainingSeconds <= 0)
        {
            await SettleAndCloseSessionAsync(session, now, forceExhaustBalance: true);
            return Ok(new ClientHeartbeatResponse(
                Active: false,
                Reason: "OUT_OF_BALANCE",
                Message: "Không đủ tiền, vui lòng nạp thêm",
                InitialBalance: 0m,
                CostSoFar: session.TotalCost,
                RemainingBalance: 0m,
                ElapsedSeconds: elapsedSeconds,
                RemainingSeconds: 0,
                HourlyRate: hourlyRate));
        }

        session.TotalCost = costSoFar;
        if (session.Workstation.Status != WorkstationStatus.IN_USE)
        {
            session.Workstation.Status = WorkstationStatus.IN_USE;
        }
        await db.SaveChangesAsync();

        return Ok(new ClientHeartbeatResponse(
            Active: true,
            Reason: null,
            Message: null,
            InitialBalance: session.User.Balance,
            CostSoFar: costSoFar,
            RemainingBalance: remainingBalance,
            ElapsedSeconds: elapsedSeconds,
            RemainingSeconds: remainingSeconds,
            HourlyRate: hourlyRate));
    }

    [Authorize(Roles = "MEMBER")]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] ClientLogoutRequest request)
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
            return Unauthorized();

        var session = await db.UsageSessions
            .Include(s => s.User)
            .Include(s => s.Workstation)
            .ThenInclude(w => w.Group)
            .FirstOrDefaultAsync(s => s.Id == request.SessionId && s.UserId == userId);

        if (session is null || session.Status != SessionStatus.ACTIVE)
        {
            return Ok(new { message = "Đã đăng xuất" });
        }

        await SettleAndCloseSessionAsync(session, DateTime.Now);
        return Ok(new
        {
            message = "Đã đăng xuất và khóa máy",
            totalCost = session.TotalCost,
            remainingBalance = session.User?.Balance ?? 0m
        });
    }

    [Authorize(Roles = "MEMBER")]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(request.OldPassword))
            return BadRequest(new { message = "Vui lòng nhập mật khẩu hiện tại." });

        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
            return BadRequest(new { message = "Mật khẩu mới phải có ít nhất 6 ký tự." });

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.Role == UserRole.MEMBER);
        if (user is null)
            return NotFound(new { message = "Không tìm thấy tài khoản hội viên." });

        if (!BCrypt.Net.BCrypt.Verify(request.OldPassword, user.PasswordHash))
            return BadRequest(new { message = "Mật khẩu hiện tại không đúng." });

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await db.SaveChangesAsync();

        return Ok(new { message = "Đổi mật khẩu thành công!" });
    }

    [AllowAnonymous]
    [HttpPost("admin-exit")]
    public async Task<IActionResult> VerifyAdminExit([FromBody] ClientAdminExitRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
            return Unauthorized(new { message = "Tài khoản quản trị không hợp lệ." });

        var staff = await db.Users.FirstOrDefaultAsync(
            u => u.Username == request.Username.Trim()
                 && (u.Role == UserRole.ADMIN || u.Role == UserRole.STAFF)
                 && u.Status == UserStatus.ACTIVE);

        if (staff is null || !BCrypt.Net.BCrypt.Verify(request.Password, staff.PasswordHash))
            return Unauthorized(new { message = "Tài khoản quản trị không hợp lệ." });

        if (!string.IsNullOrWhiteSpace(request.MachineCode))
        {
            var code = NormalizeMachineCode(request.MachineCode, null);
            var ws = await db.Workstations.FirstOrDefaultAsync(w => w.MachineCode == code);
            if (ws is not null)
            {
                var hasActive = await db.UsageSessions.AnyAsync(s => s.WorkstationId == ws.Id && s.Status == SessionStatus.ACTIVE);
                if (!hasActive)
                {
                    ws.Status = WorkstationStatus.OFFLINE;
                    await db.SaveChangesAsync();
                }
                WorkstationLastSeenUtc.TryRemove(ws.Id, out _);
            }
        }

        return Ok(new { allowed = true });
    }

    [AllowAnonymous]
    [HttpGet("download")]
    public IActionResult DownloadClientPackage([FromQuery] string? serverUrl, [FromQuery] string? machineCode)
    {
        var clientBuildDir = ResolveClientBuildDirectory();
        if (clientBuildDir is null || !Directory.Exists(clientBuildDir))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "Bộ cài App Máy Khách chưa được build trên Server. Vui lòng build VT3CyberZone.Client trước."
            });
        }

        var effectiveServerUrl = ResolveDownloadServerUrl(serverUrl);
        var normalizedMachine = string.IsNullOrWhiteSpace(machineCode)
            ? string.Empty
            : NormalizeMachineCode(machineCode, null);

        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            const string rootFolder = "VT3CyberZone-Client/";

            foreach (var filePath in Directory.EnumerateFiles(clientBuildDir, "*", SearchOption.AllDirectories))
            {
                var relativePath = Path.GetRelativePath(clientBuildDir, filePath).Replace('\\', '/');
                if (string.Equals(relativePath, "ServerAddress.txt", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(relativePath, "MachineCode.txt", StringComparison.OrdinalIgnoreCase)
                    || relativePath.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                archive.CreateEntryFromFile(filePath, rootFolder + relativePath, CompressionLevel.Fastest);
            }

            WriteTextEntry(archive, rootFolder + "ServerAddress.txt", effectiveServerUrl);

            if (!string.IsNullOrWhiteSpace(normalizedMachine))
            {
                WriteTextEntry(archive, rootFolder + "MachineCode.txt", normalizedMachine);
            }

            var launcherBat =
                """
                @echo off
                chcp 65001 >nul
                cd /d "%~dp0"
                start "" "%~dp0VT3CyberZone.Client.exe"
                """;
            WriteTextEntry(archive, rootFolder + "Chay-May-Khach.bat", launcherBat);
        }

        memoryStream.Position = 0;
        return File(memoryStream, "application/zip", "VT3CyberZone-MayKhach.zip");
    }

    private async Task SettleAndCloseSessionAsync(UsageSession session, DateTime now, bool forceExhaustBalance = false)
    {
        var closed = await db.UsageSessions
            .Where(s => s.Id == session.Id && s.Status == SessionStatus.ACTIVE)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SessionStatus.CLOSED));

        if (closed == 0)
            return;

        var hourlyRate = session.Workstation.Group.HourlyRate > 0 ? session.Workstation.Group.HourlyRate : 10_000m;
        var elapsedSeconds = Math.Max(60, (int)(now - session.StartTime).TotalSeconds);
        var calculatedCost = Math.Round(((decimal)elapsedSeconds / 3600m) * hourlyRate, 0, MidpointRounding.AwayFromZero);

        decimal finalCost = calculatedCost;
        if (session.User is not null)
        {
            finalCost = forceExhaustBalance
                ? session.User.Balance
                : Math.Min(session.User.Balance, Math.Max(0m, calculatedCost));

            session.User.Balance = Math.Max(0m, session.User.Balance - finalCost);

            if (finalCost > 0m)
            {
                db.Transactions.Add(new Transaction
                {
                    TransCode = $"VT3C-{Guid.NewGuid():N}"[..25],
                    CafeShopId = session.User.CafeShopId,
                    UserId = session.User.Id,
                    StaffId = null,
                    Type = TransactionType.GAME_FEE,
                    Amount = finalCost,
                    CreatedAt = now
                });
            }
        }

        session.Status = SessionStatus.CLOSED;
        session.EndTime = now;
        session.TotalCost = finalCost;
        if (session.Workstation.Status == WorkstationStatus.IN_USE)
        {
            session.Workstation.Status = WorkstationStatus.IDLE;
        }

        await db.SaveChangesAsync();
    }

    private async Task<Workstation> EnsureWorkstationForShopAsync(string machineCode, string? ipAddress, int cafeShopId)
    {
        var workstation = await db.Workstations
            .Include(w => w.Group)
            .FirstOrDefaultAsync(w => w.MachineCode == machineCode);

        if (workstation is null)
        {
            var group = await EnsureDefaultGroupAsync(cafeShopId);
            workstation = new Workstation
            {
                MachineCode = machineCode,
                GroupId = group.Id,
                Group = group,
                IpAddress = ipAddress,
                Status = WorkstationStatus.IDLE
            };
            db.Workstations.Add(workstation);
            await db.SaveChangesAsync();
            return workstation;
        }

        if (workstation.Group.CafeShopId != cafeShopId)
        {
            var hasActive = await db.UsageSessions.AnyAsync(s => s.WorkstationId == workstation.Id && s.Status == SessionStatus.ACTIVE);
            if (!hasActive)
            {
                var targetGroup = await EnsureDefaultGroupAsync(cafeShopId);
                workstation.GroupId = targetGroup.Id;
                workstation.Group = targetGroup;
                await db.SaveChangesAsync();
            }
        }

        return workstation;
    }

    private async Task<MachineGroup> EnsureDefaultGroupAsync(int cafeShopId)
    {
        var group = await db.MachineGroups
            .Where(g => g.CafeShopId == cafeShopId)
            .OrderBy(g => g.HourlyRate)
            .FirstOrDefaultAsync();

        if (group is not null)
            return group;

        var groupName = cafeShopId == 1 ? "Standard Zone" : $"Standard Zone #{cafeShopId}";
        group = new MachineGroup
        {
            CafeShopId = cafeShopId,
            GroupName = groupName,
            HourlyRate = 10_000m,
            Specs = "Cấu hình tiêu chuẩn V-T3 CyberZone"
        };
        db.MachineGroups.Add(group);
        await db.SaveChangesAsync();
        return group;
    }

    private string GenerateMemberJwt(User user, int sessionId, int workstationId)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(CafeShopClaims.ShopId, user.CafeShopId.ToString()),
            new Claim("session_id", sessionId.ToString()),
            new Claim("workstation_id", workstationId.ToString())
        };
        var token = new JwtSecurityToken(
            issuer: config["Jwt:Issuer"],
            audience: config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.Now.AddHours(24),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string? ResolveIpAddress(string? clientReportedIp)
    {
        if (!string.IsNullOrWhiteSpace(clientReportedIp))
            return clientReportedIp.Trim();

        var remote = HttpContext.Connection.RemoteIpAddress;
        if (remote is null)
            return null;

        if (remote.IsIPv4MappedToIPv6)
            remote = remote.MapToIPv4();

        return remote.ToString();
    }

    private static string NormalizeMachineCode(string? rawCode, string? fallbackIp)
    {
        var cleaned = new string((rawCode ?? string.Empty)
            .Trim()
            .ToUpperInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_')
            .ToArray());

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            var suffix = !string.IsNullOrWhiteSpace(fallbackIp)
                ? fallbackIp.Split('.').LastOrDefault() ?? "01"
                : "01";
            cleaned = $"VT3-PC{suffix}";
        }

        return cleaned.Length <= 20 ? cleaned : cleaned[..20];
    }

    private string? ResolveClientBuildDirectory()
    {
        var configured = config["ClientApp:BuildDir"];
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
            return configured;

        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "VT3CyberZone.Client", "bin", "Release", "net10.0-windows", "publish")),
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "VT3CyberZone.Client", "bin", "Debug", "net10.0-windows"))
        };

        return candidates.FirstOrDefault(dir =>
            Directory.Exists(dir) && System.IO.File.Exists(Path.Combine(dir, "VT3CyberZone.Client.exe")));
    }

    private string ResolveDownloadServerUrl(string? requestedUrl)
    {
        if (!string.IsNullOrWhiteSpace(requestedUrl)
            && Uri.TryCreate(requestedUrl.Trim(), UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
        {
            return parsed.ToString().TrimEnd('/');
        }

        var host = Request.Host.Host;
        var port = Request.Host.Port ?? 5121;
        if (host is "localhost" or "127.0.0.1" or "::1")
        {
            var lanIp = DetectLanIpv4();
            if (!string.IsNullOrWhiteSpace(lanIp))
            {
                return $"{Request.Scheme}://{lanIp}:{port}";
            }
        }

        return $"{Request.Scheme}://{Request.Host}".TrimEnd('/');
    }

    private static string? DetectLanIpv4()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up
                    || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (var addr in ni.GetIPProperties().UnicastAddresses)
                {
                    if (addr.Address.AddressFamily != AddressFamily.InterNetwork
                        || IPAddress.IsLoopback(addr.Address))
                    {
                        continue;
                    }

                    var ip = addr.Address.ToString();
                    if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172."))
                    {
                        return ip;
                    }
                }
            }
        }
        catch
        {
            // Ignore network enumeration errors
        }

        return null;
    }

    private static void WriteTextEntry(ZipArchive archive, string entryPath, string content)
    {
        var entry = archive.CreateEntry(entryPath, CompressionLevel.Fastest);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VT3CyberZone.Server.Data;
using VT3CyberZone.Server.DTOs;
using VT3CyberZone.Server.Models;
using VT3CyberZone.Server.Security;
using VT3CyberZone.Server.Services;

namespace VT3CyberZone.Server.Controllers;

[ApiController]
[Route("api/system-logs")]
[Authorize(Roles = "ADMIN,STAFF")]
public class SystemLogsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetLogs()
    {
        var shopId = User.GetCafeShopId();
        var entries = new List<SystemLogEntryDto>();

        // 1. Nhật ký điều khiển thời gian thực
        foreach (var rt in WorkstationCommandCenter.GetRuntimeLogs())
        {
            entries.Add(new SystemLogEntryDto(rt.Time, rt.Source, rt.Message, rt.Level, rt.Operator));
        }

        // 2. Nhật ký phiên máy từ Database
        var sessions = await db.UsageSessions
            .AsNoTracking()
            .Include(s => s.Workstation)
            .Include(s => s.User)
            .Where(s => s.Workstation.Group.CafeShopId == shopId)
            .OrderByDescending(s => s.StartTime)
            .Take(40)
            .ToListAsync();

        foreach (var s in sessions)
        {
            var who = s.User?.Username ?? "Khách vãng lai";
            entries.Add(new SystemLogEntryDto(
                s.StartTime,
                s.Workstation.MachineCode,
                $"Đăng nhập / Mở phiên chơi hội viên [{who}]",
                "INFO",
                who));

            if (s.Status == SessionStatus.CLOSED && s.EndTime.HasValue)
            {
                entries.Add(new SystemLogEntryDto(
                    s.EndTime.Value,
                    s.Workstation.MachineCode,
                    $"Kết thúc phiên chơi [{who}] — Thanh toán {s.TotalCost:N0} đ",
                    "INFO",
                    "System"));
            }
        }

        // 3. Nhật ký giao dịch nạp tiền gần đây
        var topups = await db.Transactions
            .AsNoTracking()
            .Include(t => t.User)
            .Include(t => t.Staff)
            .Where(t => t.CafeShopId == shopId && t.Type == TransactionType.TOP_UP)
            .OrderByDescending(t => t.CreatedAt)
            .Take(30)
            .ToListAsync();

        foreach (var t in topups)
        {
            entries.Add(new SystemLogEntryDto(
                t.CreatedAt,
                "CASHIER",
                $"Nạp {t.Amount:N0} đ vào tài khoản [{t.User?.Username ?? "Hội viên"}] ({t.TransCode})",
                "INFO",
                t.Staff?.Username ?? "System"));
        }

        var ordered = entries
            .OrderByDescending(e => e.Timestamp)
            .Take(100)
            .ToList();

        return Ok(ordered);
    }
}

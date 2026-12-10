using System.Security.Cryptography;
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
[Route("api/prepaid-cards")]
[Authorize]
public class PrepaidCardsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> GetAll()
    {
        var shopId = User.GetCafeShopId();
        var cards = await db.PrepaidCards
            .AsNoTracking()
            .Include(c => c.UsedByUser)
            .Where(c => c.CafeShopId == shopId)
            .OrderByDescending(c => c.Id)
            .Take(200)
            .Select(c => new PrepaidCardDto(
                c.Id,
                c.SerialCode,
                c.PinCode,
                c.Amount,
                c.Status.ToString(),
                c.UsedByUser != null ? c.UsedByUser.Username : null,
                c.CreatedAt,
                c.UsedAt))
            .ToListAsync();

        return Ok(cards);
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> CreateBatch([FromBody] CreatePrepaidCardsRequest request)
    {
        if (request.Amount < 5_000m || request.Amount > 5_000_000m)
            return BadRequest(new { message = "Mệnh giá thẻ phải từ 5.000 đến 5.000.000 đồng." });

        if (request.Quantity is < 1 or > 50)
            return BadRequest(new { message = "Số lượng thẻ xuất mỗi lần từ 1 đến 50 thẻ." });

        var shopId = User.GetCafeShopId();
        var created = new List<PrepaidCard>();
        var now = DateTime.Now;

        for (int i = 0; i < request.Quantity; i++)
        {
            var card = new PrepaidCard
            {
                CafeShopId = shopId,
                SerialCode = GenerateSerial(),
                PinCode = GeneratePin(),
                Amount = request.Amount,
                Status = PrepaidCardStatus.UNUSED,
                CreatedAt = now
            };
            created.Add(card);
        }

        db.PrepaidCards.AddRange(created);
        await db.SaveChangesAsync();

        WorkstationCommandCenter.AddLog(
            "PREPAID-CARD",
            $"Xuất {created.Count} thẻ nạp mới mệnh giá {request.Amount:N0} đ",
            "INFO",
            User.Identity?.Name ?? "Staff");

        return Ok(created.Select(c => new PrepaidCardDto(
            c.Id,
            c.SerialCode,
            c.PinCode,
            c.Amount,
            c.Status.ToString(),
            null,
            c.CreatedAt,
            null)).ToList());
    }

    [HttpPost("redeem")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> RedeemForMember([FromBody] RedeemPrepaidCardRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PinCode) || string.IsNullOrWhiteSpace(request.Username))
            return BadRequest(new { message = "Vui lòng nhập mã PIN và tài khoản hội viên." });

        var shopId = User.GetCafeShopId();
        var pin = NormalizePin(request.PinCode);
        var card = await db.PrepaidCards.FirstOrDefaultAsync(
            c => c.CafeShopId == shopId && c.PinCode == pin);

        if (card is null)
            return NotFound(new { message = "Mã PIN thẻ nạp không tồn tại." });
        if (card.Status == PrepaidCardStatus.USED)
            return BadRequest(new { message = "Thẻ nạp này đã được sử dụng trước đó." });

        var member = await db.Users.FirstOrDefaultAsync(
            u => u.CafeShopId == shopId && u.Username == request.Username.Trim());
        if (member is null)
            return NotFound(new { message = "Không tìm thấy tài khoản hội viên." });

        card.Status = PrepaidCardStatus.USED;
        card.UsedByUserId = member.Id;
        card.UsedAt = DateTime.Now;
        member.Balance += card.Amount;

        var transCode = $"VT3C-{Guid.NewGuid():N}"[..25];
        int? staffId = int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var sId) ? sId : null;
        db.Transactions.Add(new Transaction
        {
            TransCode = transCode,
            CafeShopId = shopId,
            UserId = member.Id,
            StaffId = staffId,
            Type = TransactionType.TOP_UP,
            Amount = card.Amount,
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync();

        WorkstationCommandCenter.AddLog("PREPAID-CARD", $"Nạp thẻ {card.SerialCode} ({card.Amount:N0} đ) cho {member.Username}", "INFO", User.Identity?.Name ?? "Staff");

        return Ok(new TopUpResponse(member.Balance, transCode, $"Nạp thẻ mệnh giá {card.Amount:N0} đ thành công!"));
    }

    private async Task SeedDefaultCardsAsync(int shopId)
    {
        var defaults = new[]
        {
            new PrepaidCard { CafeShopId = shopId, SerialCode = GenerateSerial(), PinCode = GeneratePin(), Amount = 20_000m },
            new PrepaidCard { CafeShopId = shopId, SerialCode = GenerateSerial(), PinCode = GeneratePin(), Amount = 50_000m },
            new PrepaidCard { CafeShopId = shopId, SerialCode = GenerateSerial(), PinCode = GeneratePin(), Amount = 100_000m },
            new PrepaidCard { CafeShopId = shopId, SerialCode = GenerateSerial(), PinCode = GeneratePin(), Amount = 200_000m }
        };
        db.PrepaidCards.AddRange(defaults);
        await db.SaveChangesAsync();
    }

    private static string GenerateSerial()
        => $"VT3-CARD-{RandomNumberGenerator.GetInt32(100000, 999999)}";

    private static string GeneratePin()
        => $"{RandomNumberGenerator.GetInt32(1000, 9999)}-{RandomNumberGenerator.GetInt32(1000, 9999)}-{RandomNumberGenerator.GetInt32(1000, 9999)}";

    public static string NormalizePin(string raw)
    {
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        return digits.Length == 12
            ? $"{digits[..4]}-{digits[4..8]}-{digits[8..12]}"
            : raw.Trim().ToUpperInvariant();
    }
}

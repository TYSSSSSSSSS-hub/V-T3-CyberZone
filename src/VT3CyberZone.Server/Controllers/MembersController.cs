using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VT3CyberZone.Server.Data;
using VT3CyberZone.Server.DTOs;
using VT3CyberZone.Server.Models;

namespace VT3CyberZone.Server.Controllers;

[ApiController]
[Route("api/members")]
[Authorize]
public class MembersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var query = db.Users.Where(u => u.Role == UserRole.MEMBER).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(u => u.Username.Contains(search) || (u.FullName != null && u.FullName.Contains(search)));

        var total = await query.CountAsync();
        var data = await query.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserDto(u.Id, u.Username, u.FullName, u.Role.ToString(), u.Balance, u.Status.ToString()))
            .ToListAsync();

        return Ok(new { total, data });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var u = await db.Users.FindAsync(id);
        if (u == null) return NotFound(new { message = "Không tìm thấy tài khoản" });
        return Ok(new UserDto(u.Id, u.Username, u.FullName, u.Role.ToString(), u.Balance, u.Status.ToString()));
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> Create([FromBody] CreateMemberRequest req)
    {
        if (await db.Users.AnyAsync(u => u.Username == req.Username))
            return Conflict(new { error = "USERNAME_EXISTS", message = "Tên đăng nhập đã tồn tại" });

        var user = new User
        {
            Username = req.Username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            FullName = req.FullName,
            Phone = req.Phone,
            Role = UserRole.MEMBER
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Created($"/api/members/{user.Id}", new { user.Id, message = "Tạo tài khoản thành công" });
    }

    [HttpPost("{id:int}/topup")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> TopUp(int id, [FromBody] TopUpRequest req)
    {
        if (req.Amount <= 0)
            return BadRequest(new { error = "INVALID_AMOUNT", message = "Số tiền nạp phải lớn hơn 0" });

        var user = await db.Users.FindAsync(id);
        if (user == null) return NotFound(new { message = "Không tìm thấy tài khoản" });

        user.Balance += req.Amount;

        // Tạo mã giao dịch tự động
        var count = await db.Transactions.CountAsync() + 1;
        var trans = new Transaction
        {
            TransCode = $"VT3C-{count:D4}",
            UserId = user.Id,
            StaffId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value),
            Type = TransactionType.TOP_UP,
            Amount = req.Amount
        };
        db.Transactions.Add(trans);
        await db.SaveChangesAsync();

        return Ok(new TopUpResponse(user.Balance, trans.TransCode, "Nạp tiền thành công"));
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] dynamic body)
    {
        var user = await db.Users.FindAsync(id);
        if (user == null) return NotFound();
        user.Status = Enum.Parse<UserStatus>((string)body.status);
        await db.SaveChangesAsync();
        return Ok(new { message = "Cập nhật trạng thái thành công" });
    }

    [HttpPatch("{id:int}/password")]
    public async Task<IActionResult> ChangePassword(int id, [FromBody] dynamic body)
    {
        var user = await db.Users.FindAsync(id);
        if (user == null) return NotFound();
        if (!BCrypt.Net.BCrypt.Verify((string)body.oldPassword, user.PasswordHash))
            return BadRequest(new { error = "WRONG_PASSWORD", message = "Mật khẩu cũ không đúng" });
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword((string)body.newPassword);
        await db.SaveChangesAsync();
        return Ok(new { message = "Đổi mật khẩu thành công" });
    }
}


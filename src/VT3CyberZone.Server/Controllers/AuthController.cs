using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using VT3CyberZone.Server.Data;
using VT3CyberZone.Server.DTOs;

namespace VT3CyberZone.Server.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AppDbContext db, IConfiguration config) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
        if (user == null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            return Unauthorized(new { error = "INVALID_CREDENTIALS", message = "Sai tên đăng nhập hoặc mật khẩu" });

        if (user.Status == Models.UserStatus.LOCKED)
            return Unauthorized(new { error = "ACCOUNT_LOCKED", message = "Tài khoản đã bị khóa" });

        var token = GenerateJwt(user);
        return Ok(new LoginResponse(token, new UserDto(
            user.Id, user.Username, user.FullName,
            user.Role.ToString(), user.Balance, user.Status.ToString()
        )));
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.Users.FindAsync(userId);
        if (user == null) return Unauthorized();
        return Ok(new UserDto(user.Id, user.Username, user.FullName,
            user.Role.ToString(), user.Balance, user.Status.ToString()));
    }

    private string GenerateJwt(Models.User user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role.ToString())
        };
        var token = new JwtSecurityToken(
            issuer: config["Jwt:Issuer"],
            audience: config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.Now.AddHours(12),
            signingCredentials: creds
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}


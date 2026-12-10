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
[Route("api/machine-groups")]
[Authorize(Roles = "ADMIN,STAFF")]
public class MachineGroupsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var shopId = User.GetCafeShopId();
        var groups = await db.MachineGroups
            .AsNoTracking()
            .Where(g => g.CafeShopId == shopId)
            .OrderByDescending(g => g.HourlyRate)
            .Select(g => new MachineGroupSummaryDto(
                g.Id,
                g.GroupName,
                g.HourlyRate,
                g.Workstations.Count,
                g.Specs))
            .ToListAsync();

        return Ok(groups);
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> Create([FromBody] UpsertMachineGroupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.GroupName) || request.HourlyRate <= 0)
            return BadRequest(new { message = "Tên nhóm máy và đơn giá giờ (> 0) là bắt buộc." });

        var shopId = User.GetCafeShopId();
        var name = request.GroupName.Trim();
        if (await db.MachineGroups.AnyAsync(g => g.CafeShopId == shopId && g.GroupName == name))
            return Conflict(new { message = "Tên nhóm máy đã tồn tại." });

        var group = new MachineGroup
        {
            CafeShopId = shopId,
            GroupName = name,
            HourlyRate = request.HourlyRate,
            Specs = string.IsNullOrWhiteSpace(request.Specs) ? null : request.Specs.Trim()
        };
        db.MachineGroups.Add(group);
        await db.SaveChangesAsync();

        WorkstationCommandCenter.AddLog("MACHINE-GROUP", $"Thêm nhóm máy {group.GroupName} ({group.HourlyRate:N0} đ/h)", "INFO", User.Identity?.Name ?? "Admin");

        return Ok(new MachineGroupSummaryDto(group.Id, group.GroupName, group.HourlyRate, 0, group.Specs));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> Update(int id, [FromBody] UpsertMachineGroupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.GroupName) || request.HourlyRate <= 0)
            return BadRequest(new { message = "Tên nhóm máy và đơn giá giờ (> 0) là bắt buộc." });

        var shopId = User.GetCafeShopId();
        var group = await db.MachineGroups
            .Include(g => g.Workstations)
            .FirstOrDefaultAsync(g => g.Id == id && g.CafeShopId == shopId);
        if (group is null)
            return NotFound(new { message = "Không tìm thấy nhóm máy." });

        group.GroupName = request.GroupName.Trim();
        group.HourlyRate = request.HourlyRate;
        group.Specs = string.IsNullOrWhiteSpace(request.Specs) ? null : request.Specs.Trim();
        await db.SaveChangesAsync();

        WorkstationCommandCenter.AddLog("MACHINE-GROUP", $"Cập nhật giá nhóm {group.GroupName} -> {group.HourlyRate:N0} đ/h", "INFO", User.Identity?.Name ?? "Admin");

        return Ok(new MachineGroupSummaryDto(group.Id, group.GroupName, group.HourlyRate, group.Workstations.Count, group.Specs));
    }
}

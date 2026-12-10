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
[Route("api/workstations")]
[Authorize]
public class WorkstationsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] string? status)
    {
        var shopId = User.GetCafeShopId();
        var query = db.Workstations
            .Where(w => w.Group.CafeShopId == shopId)
            .Include(w => w.Group)
            .Include(w => w.Sessions.Where(s => s.Status == SessionStatus.ACTIVE))
            .ThenInclude(s => s.User)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim();
            query = query.Where(w =>
                w.MachineCode.Contains(keyword)
                || (w.IpAddress != null && w.IpAddress.Contains(keyword))
                || (w.Note != null && w.Note.Contains(keyword))
                || w.Group.GroupName.Contains(keyword));
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<WorkstationStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(w => w.Status == parsedStatus);
        }

        var workstations = await query.OrderBy(w => w.MachineCode).ToListAsync();
        var payload = workstations.Select(MapToDto).ToList();
        return Ok(payload);
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> GetById(int id)
    {
        var shopId = User.GetCafeShopId();
        var workstation = await db.Workstations
            .Where(w => w.Id == id && w.Group.CafeShopId == shopId)
            .Include(w => w.Group)
            .Include(w => w.Sessions.Where(s => s.Status == SessionStatus.ACTIVE))
            .ThenInclude(s => s.User)
            .AsNoTracking()
            .FirstOrDefaultAsync();

        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        return Ok(MapToDto(workstation));
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> Create([FromBody] CreateWorkstationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.MachineCode))
            return BadRequest(new { message = "Mã máy không được để trống" });

        var shopId = User.GetCafeShopId();
        var group = await db.MachineGroups.FirstOrDefaultAsync(
            g => g.Id == request.GroupId && g.CafeShopId == shopId);
        if (group == null)
            return NotFound(new { message = "Nhóm máy không tồn tại" });

        if (await db.Workstations.AnyAsync(w => w.MachineCode == request.MachineCode.Trim()))
            return Conflict(new { message = "Mã máy đã tồn tại" });

        var parsedStatus = Enum.TryParse<WorkstationStatus>(request.Status, true, out var status)
            ? status
            : WorkstationStatus.OFFLINE;

        var workstation = new Workstation
        {
            MachineCode = request.MachineCode.Trim().ToUpperInvariant(),
            GroupId = request.GroupId,
            IpAddress = string.IsNullOrWhiteSpace(request.IpAddress) ? null : request.IpAddress.Trim(),
            Status = parsedStatus
        };

        db.Workstations.Add(workstation);
        await db.SaveChangesAsync();

        WorkstationCommandCenter.AddLog(workstation.MachineCode, $"Tạo mới máy trạm thuộc nhóm {group.GroupName}", "INFO", CurrentOperator());

        return CreatedAtAction(nameof(GetById), new { id = workstation.Id }, new
        {
            workstation.Id,
            workstation.MachineCode,
            message = "Tạo máy trạm thành công"
        });
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateWorkstationStatusRequest request)
    {
        if (!Enum.TryParse<WorkstationStatus>(request.Status, true, out var nextStatus))
            return BadRequest(new { message = "Trạng thái máy không hợp lệ" });

        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        workstation.Status = nextStatus;
        await db.SaveChangesAsync();

        WorkstationCommandCenter.AddLog(workstation.MachineCode, $"Đổi trạng thái máy sang {nextStatus}", "INFO", CurrentOperator());
        return Ok(new { message = "Cập nhật trạng thái máy thành công", status = workstation.Status.ToString() });
    }

    [HttpPatch("{id:int}/note")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> UpdateNote(int id, [FromBody] UpdateWorkstationNoteRequest request)
    {
        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        workstation.Note = string.IsNullOrWhiteSpace(request.Note)
            ? null
            : (request.Note.Trim().Length <= 250 ? request.Note.Trim() : request.Note.Trim()[..250]);
        await db.SaveChangesAsync();

        WorkstationCommandCenter.AddLog(
            workstation.MachineCode,
            string.IsNullOrEmpty(workstation.Note) ? "Đã xóa ghi chú máy trạm" : $"Cập nhật ghi chú: {workstation.Note}",
            "INFO",
            CurrentOperator());

        return Ok(new { message = "Đã lưu ghi chú cho máy trạm", note = workstation.Note ?? string.Empty });
    }

    [HttpPost("{id:int}/command")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> SendCommand(int id, [FromBody] SendWorkstationCommandRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Command))
            return BadRequest(new { message = "Lệnh điều khiển không được để trống" });

        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        var cmdType = request.Command.Trim().ToUpperInvariant();
        var cmd = WorkstationCommandCenter.EnqueueCommand(workstation.MachineCode, cmdType, request.Payload);

        // Nếu lệnh tắt máy hoặc khởi động lại Windows, cập nhật trạng thái máy tương ứng
        if (cmdType is "SHUTDOWN_WINDOWS" or "RESTART_WINDOWS")
        {
            workstation.Status = WorkstationStatus.OFFLINE;
            await db.SaveChangesAsync();
        }

        WorkstationCommandCenter.AddLog(
            workstation.MachineCode,
            $"Gửi lệnh điều khiển [{cmdType}] tới máy trạm",
            cmdType is "SHUTDOWN_WINDOWS" or "RESTART_WINDOWS" ? "WARNING" : "INFO",
            CurrentOperator());

        return Ok(new
        {
            commandId = cmd.Id,
            machineCode = workstation.MachineCode,
            isClientOnline = WorkstationCommandCenter.IsLive(workstation.Id),
            message = WorkstationCommandCenter.IsLive(workstation.Id)
                ? $"Đã gửi lệnh [{cmdType}] tới máy {workstation.MachineCode}."
                : $"Đã xếp hàng lệnh [{cmdType}] cho máy {workstation.MachineCode} (máy trạm hiện chưa bật App Client)."
        });
    }

    [HttpPost("command-all")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> SendCommandToAll([FromBody] SendWorkstationCommandRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Command))
            return BadRequest(new { message = "Lệnh điều khiển không được để trống" });

        var shopId = User.GetCafeShopId();
        var workstations = await db.Workstations
            .AsNoTracking()
            .Where(w => w.Group.CafeShopId == shopId)
            .ToListAsync();

        var cmdType = request.Command.Trim().ToUpperInvariant();
        int sentCount = 0;
        foreach (var ws in workstations)
        {
            WorkstationCommandCenter.EnqueueCommand(ws.MachineCode, cmdType, request.Payload);
            sentCount++;
        }

        WorkstationCommandCenter.AddLog("ALL-MACHINES", $"Gửi lệnh [{cmdType}] tới toàn bộ {sentCount} máy trạm", "WARNING", CurrentOperator());

        return Ok(new
        {
            count = sentCount,
            message = $"Đã gửi lệnh [{cmdType}] tới {sentCount} máy trạm."
        });
    }

    [HttpGet("{id:int}/chat")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> GetChat(int id)
    {
        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        return Ok(WorkstationCommandCenter.GetChatMessages(workstation.MachineCode));
    }

    [HttpPost("{id:int}/chat")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> SendChat(int id, [FromBody] WorkstationChatSendRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { message = "Nội dung tin nhắn không được để trống" });

        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        var sender = $"Thu ngân ({CurrentOperator()})";
        var msg = WorkstationCommandCenter.AddChatMessage(workstation.MachineCode, sender, isFromStaff: true, request.Message);
        return Ok(msg);
    }

    [HttpGet("{id:int}/screenshot")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> GetScreenshot(int id)
    {
        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        var shot = WorkstationCommandCenter.GetScreenshot(workstation.MachineCode);
        if (shot is null)
        {
            return NotFound(new { message = "Chưa có ảnh chụp màn hình từ máy trạm này." });
        }

        return Ok(shot);
    }

    [HttpPost("{id:int}/lock")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> Lock(int id)
    {
        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        WorkstationCommandCenter.EnqueueCommand(workstation.MachineCode, "REMOTE_TEMP_LOCK", "Máy trạm đã bị khóa tạm thời bởi Thu ngân.");
        WorkstationCommandCenter.AddLog(workstation.MachineCode, "Khóa màn hình máy trạm từ xa", "WARNING", CurrentOperator());

        return Ok(new { message = "Đã gửi lệnh khóa màn hình máy trạm", status = workstation.Status.ToString() });
    }

    [HttpPost("{id:int}/unlock")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> Unlock(int id)
    {
        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        workstation.Status = WorkstationStatus.IDLE;
        await db.SaveChangesAsync();
        WorkstationCommandCenter.EnqueueCommand(workstation.MachineCode, "REMOTE_UNLOCK");
        WorkstationCommandCenter.AddLog(workstation.MachineCode, "Mở khóa bảo trì máy trạm", "INFO", CurrentOperator());

        return Ok(new { message = "Đã mở khóa máy trạm", status = workstation.Status.ToString() });
    }

    [HttpPost("{id:int}/restart")]
    [Authorize(Roles = "ADMIN,STAFF")]
    public async Task<IActionResult> Restart(int id)
    {
        var workstation = await FindShopWorkstationAsync(id);
        if (workstation == null)
            return NotFound(new { message = "Không tìm thấy máy trạm" });

        workstation.Status = WorkstationStatus.OFFLINE;
        await db.SaveChangesAsync();

        WorkstationCommandCenter.EnqueueCommand(workstation.MachineCode, "RESTART_WINDOWS");
        WorkstationCommandCenter.AddLog(workstation.MachineCode, "Gửi lệnh khởi động lại máy trạm", "WARNING", CurrentOperator());

        return Ok(new { message = "Đã gửi lệnh khởi động lại tới máy trạm", status = workstation.Status.ToString() });
    }

    private static WorkstationDto MapToDto(Workstation workstation)
    {
        var activeSession = workstation.Sessions
            .OrderByDescending(s => s.StartTime)
            .FirstOrDefault();

        ActiveSessionDto? sessionDto = null;
        if (activeSession is not null)
        {
            var elapsedMinutes = Math.Max(0, (int)Math.Ceiling((DateTime.Now - activeSession.StartTime).TotalMinutes));
            sessionDto = new ActiveSessionDto(
                activeSession.Id,
                activeSession.User?.Username ?? "Khách vãng lai",
                activeSession.StartTime,
                elapsedMinutes,
                activeSession.TotalCost,
                activeSession.User?.Balance ?? 0m);
        }

        return new WorkstationDto(
            workstation.Id,
            workstation.MachineCode,
            workstation.Group.GroupName,
            workstation.Group.HourlyRate,
            workstation.IpAddress ?? string.Empty,
            workstation.Status.ToString(),
            sessionDto,
            workstation.Note,
            WorkstationCommandCenter.IsLive(workstation.Id));
    }

    private Task<Workstation?> FindShopWorkstationAsync(int id)
    {
        var shopId = User.GetCafeShopId();
        return db.Workstations
            .Include(w => w.Group)
            .FirstOrDefaultAsync(w => w.Id == id && w.Group.CafeShopId == shopId);
    }

    private string CurrentOperator()
        => User.Identity?.Name ?? "Staff";
}

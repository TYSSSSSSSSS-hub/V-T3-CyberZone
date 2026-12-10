using System.Collections.Concurrent;
using VT3CyberZone.Server.DTOs;

namespace VT3CyberZone.Server.Services;

/// <summary>
/// Trung tâm điều phối lệnh điều khiển từ xa, chat 2 chiều và ảnh chụp màn hình giữa Máy Chủ Quản Lý và Máy Khách.
/// </summary>
public static class WorkstationCommandCenter
{
    private static int _nextCommandId;
    private static int _nextChatId;

    private static readonly ConcurrentDictionary<int, DateTime> WorkstationLastSeenUtc = new();
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<RemoteClientCommandDto>> CommandQueues = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentQueue<WorkstationChatMessageDto> ChatHistory = new();
    private static readonly ConcurrentDictionary<string, WorkstationScreenshotRecord> Screenshots = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentQueue<RuntimeSystemLogDto> RuntimeLogs = new();

    public record WorkstationScreenshotRecord(string MachineCode, string Base64Jpeg, DateTime CapturedAt);
    public record RuntimeSystemLogDto(DateTime Time, string Source, string Message, string Level, string Operator);

    public static void MarkSeen(int workstationId)
        => WorkstationLastSeenUtc[workstationId] = DateTime.UtcNow;

    public static void RemoveSeen(int workstationId)
        => WorkstationLastSeenUtc.TryRemove(workstationId, out _);

    public static bool IsLive(int workstationId)
        => WorkstationLastSeenUtc.TryGetValue(workstationId, out var seen)
           && (DateTime.UtcNow - seen).TotalSeconds <= 30;

    public static RemoteClientCommandDto EnqueueCommand(string machineCode, string commandType, string? payload = null)
    {
        var normalized = NormalizeCode(machineCode);
        var cmd = new RemoteClientCommandDto(
            Interlocked.Increment(ref _nextCommandId),
            commandType.Trim().ToUpperInvariant(),
            payload,
            DateTime.Now);

        var queue = CommandQueues.GetOrAdd(normalized, _ => new ConcurrentQueue<RemoteClientCommandDto>());
        queue.Enqueue(cmd);
        while (queue.Count > 30)
            queue.TryDequeue(out _);

        return cmd;
    }

    public static List<RemoteClientCommandDto> DequeuePendingCommands(string machineCode)
    {
        var normalized = NormalizeCode(machineCode);
        var list = new List<RemoteClientCommandDto>();
        if (CommandQueues.TryGetValue(normalized, out var queue))
        {
            while (queue.TryDequeue(out var cmd))
            {
                // Bỏ qua các lệnh quá cũ (> 2 phút) khi máy trạm offline lâu mới bật lại
                if ((DateTime.Now - cmd.CreatedAt).TotalMinutes <= 2)
                {
                    list.Add(cmd);
                }
            }
        }
        return list;
    }

    public static WorkstationChatMessageDto AddChatMessage(string machineCode, string sender, bool isFromStaff, string text)
    {
        var normalized = NormalizeCode(machineCode);
        var entry = new WorkstationChatMessageDto(
            Interlocked.Increment(ref _nextChatId),
            normalized,
            sender,
            isFromStaff,
            text.Trim(),
            DateTime.Now);

        ChatHistory.Enqueue(entry);
        while (ChatHistory.Count > 400)
            ChatHistory.TryDequeue(out _);

        if (isFromStaff)
        {
            EnqueueCommand(normalized, "STAFF_CHAT", $"{sender}: {text.Trim()}");
        }

        return entry;
    }

    public static List<WorkstationChatMessageDto> GetChatMessages(string machineCode)
    {
        var normalized = NormalizeCode(machineCode);
        return ChatHistory
            .Where(m => string.Equals(m.MachineCode, normalized, StringComparison.OrdinalIgnoreCase))
            .TakeLast(60)
            .ToList();
    }

    public static void SaveScreenshot(string machineCode, string base64Jpeg)
    {
        var normalized = NormalizeCode(machineCode);
        Screenshots[normalized] = new WorkstationScreenshotRecord(normalized, base64Jpeg, DateTime.Now);
    }

    public static WorkstationScreenshotRecord? GetScreenshot(string machineCode)
    {
        var normalized = NormalizeCode(machineCode);
        return Screenshots.TryGetValue(normalized, out var rec) ? rec : null;
    }

    public static void AddLog(string source, string message, string level = "INFO", string operatorName = "System")
    {
        RuntimeLogs.Enqueue(new RuntimeSystemLogDto(DateTime.Now, source, message, level, operatorName));
        while (RuntimeLogs.Count > 200)
            RuntimeLogs.TryDequeue(out _);
    }

    public static List<RuntimeSystemLogDto> GetRuntimeLogs()
        => RuntimeLogs.Reverse().ToList();

    private static string NormalizeCode(string raw)
        => (raw ?? string.Empty).Trim().ToUpperInvariant();
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace VT3CyberZone.Client.Api;

internal sealed class ClientApiService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private HttpClient _httpClient;
    private string? _token;

    private ClientApiService()
    {
        ServerUrl = LoadServerAddress();
        MachineCode = LoadMachineCode();
        LocalIp = DetectLocalIpv4();
        _httpClient = CreateHttpClient(ServerUrl);
    }

    public static ClientApiService Instance { get; } = new();

    public string ServerUrl { get; private set; }
    public string MachineCode { get; private set; }
    public string? LocalIp { get; private set; }
    public ClientSessionState? CurrentSession { get; private set; }

    public void UpdateConfig(string newServerUrl, string newMachineCode)
    {
        if (!Uri.TryCreate(newServerUrl.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Địa chỉ Server không hợp lệ (ví dụ: http://192.168.1.10:5121).");
        }

        var normalizedUrl = uri.ToString().TrimEnd('/');
        var cleanedMachine = NormalizeMachineCode(newMachineCode);

        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "ServerAddress.txt"), normalizedUrl);
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "MachineCode.txt"), cleanedMachine);

        ServerUrl = normalizedUrl;
        MachineCode = cleanedMachine;
        _httpClient.Dispose();
        _httpClient = CreateHttpClient(ServerUrl);
    }

    public async Task<ClientMachineInfo?> RegisterMachineAsync()
    {
        LocalIp = DetectLocalIpv4();
        return await SendAsync<ClientMachineInfo>(
            HttpMethod.Post,
            "api/client/register-machine",
            new { MachineCode, IpAddress = LocalIp },
            authenticated: false);
    }

    public async Task<ClientSessionState> LoginMemberAsync(string username, string password)
    {
        LocalIp = DetectLocalIpv4();
        var session = await SendAsync<ClientSessionState>(
            HttpMethod.Post,
            "api/client/login",
            new
            {
                Username = username,
                Password = password,
                MachineCode,
                IpAddress = LocalIp
            },
            authenticated: false);

        _token = session.Token;
        CurrentSession = session;
        return session;
    }

    public async Task<ClientHeartbeatResult> HeartbeatAsync()
    {
        if (CurrentSession is null)
        {
            return new ClientHeartbeatResult(false, "NO_SESSION", "Phiên đăng nhập đã kết thúc.", 0, 0, 0, 0, 0, 0);
        }

        var result = await SendAsync<ClientHeartbeatResult>(
            HttpMethod.Post,
            "api/client/heartbeat",
            new
            {
                CurrentSession.SessionId,
                CurrentSession.WorkstationId
            },
            authenticated: true);

        if (!result.Active)
        {
            ClearSession();
        }

        return result;
    }

    public async Task LogoutMemberAsync()
    {
        if (CurrentSession is null)
            return;

        try
        {
            await SendAsync<JsonElement>(
                HttpMethod.Post,
                "api/client/logout",
                new { CurrentSession.SessionId },
                authenticated: true);
        }
        finally
        {
            ClearSession();
        }
    }

    public async Task ChangePasswordAsync(string oldPassword, string newPassword)
    {
        await SendAsync<JsonElement>(
            HttpMethod.Post,
            "api/client/change-password",
            new { OldPassword = oldPassword, NewPassword = newPassword },
            authenticated: true);
    }

    public async Task VerifyCurrentPasswordAsync(string password)
    {
        await SendAsync<JsonElement>(
            HttpMethod.Post,
            "api/client/verify-password",
            new { Username = CurrentSession?.Username ?? "", Password = password },
            authenticated: true);
    }

    public Task<ClientRedeemCardResult> RedeemPrepaidCardAsync(string pinCode)
        => SendAsync<ClientRedeemCardResult>(
            HttpMethod.Post,
            "api/client/redeem-card",
            new { PinCode = pinCode },
            authenticated: true);

    public Task<List<ClientChatMessageDto>> GetChatMessagesAsync()
        => SendAsync<List<ClientChatMessageDto>>(
            HttpMethod.Get,
            $"api/client/chat?machineCode={Uri.EscapeDataString(MachineCode)}",
            authenticated: true);

    public Task<ClientChatMessageDto> SendChatMessageAsync(string message)
        => SendAsync<ClientChatMessageDto>(
            HttpMethod.Post,
            $"api/client/chat?machineCode={Uri.EscapeDataString(MachineCode)}",
            new { Message = message },
            authenticated: true);

    public async Task UploadScreenshotAsync(string base64Jpeg)
    {
        await SendAsync<JsonElement>(
            HttpMethod.Post,
            "api/client/screenshot",
            new { MachineCode, Base64Jpeg = base64Jpeg },
            authenticated: false);
    }

    public async Task<ClientSecurityBanResult> ReportSecurityViolationAndBanAsync(
        string detectedTool,
        string reason,
        int? overrideSessionId = null)
    {
        var sessionId = overrideSessionId ?? CurrentSession?.SessionId;
        bool useAuth = !string.IsNullOrWhiteSpace(_token);
        try
        {
            var res = await SendAsync<ClientSecurityBanResult>(
                HttpMethod.Post,
                "api/client/security-ban",
                new
                {
                    MachineCode,
                    SessionId = sessionId,
                    DetectedTool = detectedTool,
                    Reason = reason
                },
                authenticated: useAuth);
            ClearSession();
            return res;
        }
        catch
        {
            // Fallback anonymous report nếu JWT đã hết hạn
            var res = await SendAsync<ClientSecurityBanResult>(
                HttpMethod.Post,
                "api/client/security-ban",
                new
                {
                    MachineCode,
                    SessionId = sessionId,
                    DetectedTool = detectedTool,
                    Reason = reason
                },
                authenticated: false);
            ClearSession();
            return res;
        }
    }

    public async Task<bool> VerifyAdminExitAsync(string username, string password)
    {
        var res = await SendAsync<AdminExitResult>(
            HttpMethod.Post,
            "api/client/admin-exit",
            new { Username = username, Password = password, MachineCode },
            authenticated: false);
        return res.Allowed;
    }

    public void ClearSession()
    {
        _token = null;
        CurrentSession = null;
    }

    private async Task<TResponse> SendAsync<TResponse>(
        HttpMethod method,
        string path,
        object? body = null,
        bool authenticated = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        if (authenticated)
        {
            if (string.IsNullOrWhiteSpace(_token))
                throw new ClientApiException(HttpStatusCode.Unauthorized, "Phiên đăng nhập đã kết thúc.");

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        }

        using var response = await _httpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var errMsg = await ReadErrorMessageAsync(response);
            if (string.IsNullOrWhiteSpace(errMsg))
            {
                errMsg = response.StatusCode == HttpStatusCode.Unauthorized
                    ? "Tài khoản hoặc Mật khẩu không hợp lệ"
                    : $"Lỗi kết nối máy chủ (HTTP {(int)response.StatusCode})";
            }
            throw new ClientApiException(response.StatusCode, errMsg);
        }

        var data = await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions);
        return data ?? throw new InvalidOperationException("Dữ liệu phản hồi từ máy chủ không hợp lệ.");
    }

    private static async Task<string?> ReadErrorMessageAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(content))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(content);
            if (doc.RootElement.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
                return msg.GetString();
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    private static HttpClient CreateHttpClient(string baseUrl)
        => new()
        {
            BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(10)
        };

    private static string LoadServerAddress()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "ServerAddress.txt");
        if (File.Exists(file))
        {
            var raw = File.ReadAllText(file).Trim();
            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                return uri.ToString().TrimEnd('/');
            }
        }

        return "http://127.0.0.1:5121";
    }

    private static string LoadMachineCode()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "MachineCode.txt");
        if (File.Exists(file))
        {
            var raw = File.ReadAllText(file).Trim();
            if (!string.IsNullOrWhiteSpace(raw))
                return NormalizeMachineCode(raw);
        }

        // Mặc định lấy tên User Windows của người dùng trên máy khách
        var winUser = Environment.UserName;
        return NormalizeMachineCode(!string.IsNullOrWhiteSpace(winUser) ? winUser : Environment.MachineName);
    }

    private static string NormalizeMachineCode(string raw)
    {
        var cleaned = new string((raw ?? string.Empty)
            .Trim()
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ')
            .ToArray())
            .Trim();

        if (string.IsNullOrWhiteSpace(cleaned))
            cleaned = "WindowsUser";

        return cleaned.Length <= 50 ? cleaned : cleaned[..50];
    }

    private static string? DetectLocalIpv4()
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
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(addr.Address))
                    {
                        return addr.Address.ToString();
                    }
                }
            }
        }
        catch
        {
            // Ignore
        }

        return null;
    }
}

internal sealed class ClientApiException(HttpStatusCode statusCode, string message) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

internal sealed record RemoteClientCommandDto(int Id, string Command, string? Payload, DateTime CreatedAt);

internal sealed record ClientMachineInfo(
    int WorkstationId,
    string MachineCode,
    string GroupName,
    decimal HourlyRate,
    string Status,
    List<RemoteClientCommandDto>? Commands = null);

internal sealed record ClientSessionState(
    string Token,
    int SessionId,
    int WorkstationId,
    string MachineCode,
    string GroupName,
    decimal HourlyRate,
    int UserId,
    string Username,
    string? FullName,
    decimal InitialBalance,
    decimal CostSoFar,
    decimal RemainingBalance,
    DateTime StartTime,
    int ElapsedSeconds,
    int RemainingSeconds);

internal sealed record ClientHeartbeatResult(
    bool Active,
    string? Reason,
    string? Message,
    decimal InitialBalance,
    decimal CostSoFar,
    decimal RemainingBalance,
    int ElapsedSeconds,
    int RemainingSeconds,
    decimal HourlyRate,
    List<RemoteClientCommandDto>? Commands = null);

internal sealed record AdminExitResult(bool Allowed);
internal sealed record ClientRedeemCardResult(decimal NewBalance, string TransCode, string Message);
internal sealed record ClientChatMessageDto(int Id, string MachineCode, string Sender, bool IsFromStaff, string Text, DateTime SentAt);
internal sealed record ClientSecurityBanResult(bool AccountDeleted, string? DeletedUsername, string Message);

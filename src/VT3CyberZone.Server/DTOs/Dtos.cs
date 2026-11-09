// DTOs dùng chung cho request/response — tránh expose trực tiếp Entity

namespace VT3CyberZone.Server.DTOs;

// ─── Auth ─────────────────────────────────────────────────────────────────────
public record LoginRequest(string Username, string Password);

public record LoginResponse(string Token, UserDto User);

public record UserDto(int Id, string Username, string? FullName, string Role, decimal Balance, string Status);

// ─── Member ───────────────────────────────────────────────────────────────────
public record CreateMemberRequest(string Username, string Password, string? FullName, string? Phone);

public record TopUpRequest(decimal Amount, string? Note);

public record TopUpResponse(decimal NewBalance, string TransCode, string Message);

// ─── Workstation ──────────────────────────────────────────────────────────────
public record WorkstationDto(
    int Id,
    string MachineCode,
    string GroupName,
    decimal HourlyRate,
    string? IpAddress,
    string Status,
    ActiveSessionDto? CurrentSession
);

public record ActiveSessionDto(
    int SessionId,
    string? MemberName,
    DateTime StartTime,
    int MinutesElapsed,
    decimal CostSoFar,
    decimal MemberBalance
);

// ─── Session ──────────────────────────────────────────────────────────────────
public record OpenSessionRequest(int WorkstationId, int? MemberId);

public record OpenSessionResponse(
    int SessionId,
    string MachineCode,
    string? MemberName,
    decimal Balance,
    int EstimatedMinutes,
    string Message
);

public record CloseSessionResponse(
    int SessionId,
    int TotalMinutes,
    decimal TotalCost,
    decimal RemainingBalance,
    string TransCode
);

// ─── Food ─────────────────────────────────────────────────────────────────────
public record PlaceOrderRequest(
    int WorkstationId,
    int? UserId,
    string PaymentMethod,
    string? Note,
    List<OrderItemRequest> Items
);

public record OrderItemRequest(int ProductId, int Quantity);

public record PlaceOrderResponse(
    string OrderCode,
    decimal TotalAmount,
    string PaymentMethod,
    decimal? RemainingBalance,
    string Status,
    string Message
);

public record ProductDto(int Id, string Name, decimal Price, string? ImageUrl, bool IsAvailable);

public record CategoryMenuDto(int CategoryId, string CategoryName, List<ProductDto> Products);

// ─── Inventory ────────────────────────────────────────────────────────────────
public record IngredientDto(int Id, string Name, string Unit, decimal StockQuantity, decimal MinThreshold, bool IsLow);

public record RestockRequest(decimal Quantity, string? Note);

// ─── Reports ──────────────────────────────────────────────────────────────────
public record RevenueResponse(
    decimal TotalRevenue,
    decimal GameFeeRevenue,
    decimal FoodRevenue,
    List<DailyRevenueDto> ByDay
);

public record DailyRevenueDto(string Date, decimal GameFee, decimal Food, decimal Total);


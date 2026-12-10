namespace VT3CyberZone.Server.Models;

public class PrepaidCard
{
    public int Id { get; set; }
    public int CafeShopId { get; set; }
    public string SerialCode { get; set; } = null!;
    public string PinCode { get; set; } = null!;
    public decimal Amount { get; set; }
    public PrepaidCardStatus Status { get; set; } = PrepaidCardStatus.UNUSED;
    public int? UsedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? UsedAt { get; set; }

    public CafeShop CafeShop { get; set; } = null!;
    public User? UsedByUser { get; set; }
}

public enum PrepaidCardStatus
{
    UNUSED,
    USED
}

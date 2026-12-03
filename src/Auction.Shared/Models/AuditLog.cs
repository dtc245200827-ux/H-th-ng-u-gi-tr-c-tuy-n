using System.ComponentModel.DataAnnotations;

namespace Auction.Shared.Models;

public class AuditLog
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..16];

    [Required]
    public string AuctionId { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string EventType { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string Details { get; set; } = string.Empty;

    [MaxLength(50)]
    public string ClientIp { get; set; } = "127.0.0.1";

    [MaxLength(50)]
    public string TraceId { get; set; } = string.Empty;

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

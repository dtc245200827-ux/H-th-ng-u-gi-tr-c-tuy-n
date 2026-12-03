using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Auction.Shared.Models;

public enum DepositStatus
{
    Pending = 0,
    Approved = 1,
    Refunded = 2
}

public class BidderRegistration
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..16];

    [Required]
    public string AuctionId { get; set; } = string.Empty;

    [ForeignKey(nameof(AuctionId))]
    public AuctionItem? Auction { get; set; }

    [Required]
    [MaxLength(100)]
    public string BidderName { get; set; } = string.Empty;

    [MaxLength(50)]
    public string IdCardNumber { get; set; } = string.Empty;

    public decimal DepositAmount { get; set; }

    public DepositStatus Status { get; set; } = DepositStatus.Approved;

    [MaxLength(100)]
    public string TransactionCode { get; set; } = string.Empty;

    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
}

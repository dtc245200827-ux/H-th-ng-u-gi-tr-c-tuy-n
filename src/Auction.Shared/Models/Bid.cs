using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Auction.Shared.Models;

public class Bid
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

    public decimal Amount { get; set; }

    public DateTime BidTime { get; set; } = DateTime.UtcNow;

    public bool IsAccepted { get; set; } = true;

    [MaxLength(255)]
    public string? Note { get; set; }
}

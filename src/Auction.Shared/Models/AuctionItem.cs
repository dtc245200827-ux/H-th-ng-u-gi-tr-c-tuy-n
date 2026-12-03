using System.ComponentModel.DataAnnotations;

namespace Auction.Shared.Models;

public class AuctionItem
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];

    [Required]
    [MaxLength(200)]
    public string ItemName { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;

    public decimal StartingPrice { get; set; }

    public decimal StepPrice { get; set; }

    public decimal CurrentPrice { get; set; }

    [MaxLength(100)]
    public string? HighestBidder { get; set; }

    public DateTime StartTime { get; set; }

    public DateTime EndTime { get; set; }

    public AuctionStatus Status { get; set; } = AuctionStatus.Active;

    [MaxLength(100)]
    public string? WinnerName { get; set; }

    public decimal? WinningBid { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<Bid> Bids { get; set; } = new();
}

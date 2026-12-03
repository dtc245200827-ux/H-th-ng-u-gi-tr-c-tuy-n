namespace Auction.Shared.Events;

public class AuctionEndedEvent
{
    public string EventId { get; set; } = Guid.NewGuid().ToString("N");
    public string AuctionId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string? WinnerName { get; set; }
    public decimal? WinningBid { get; set; }
    public int TotalBids { get; set; }
    public DateTime EndedAt { get; set; } = DateTime.UtcNow;
}

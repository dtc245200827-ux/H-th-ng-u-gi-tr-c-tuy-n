namespace Auction.Shared.Events;

public class BidAcceptedEvent
{
    public string EventId { get; set; } = Guid.NewGuid().ToString("N");
    public string AuctionId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string BidderName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal PreviousPrice { get; set; }
    public decimal NewCurrentPrice { get; set; }
    public DateTime BidTime { get; set; } = DateTime.UtcNow;
}

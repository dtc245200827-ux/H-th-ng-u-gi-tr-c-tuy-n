namespace Auction.Shared.Events;

public class AuctionStatusChangedEvent
{
    public string EventId { get; set; } = Guid.NewGuid().ToString("N");
    public string AuctionId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

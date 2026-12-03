namespace Auction.Shared.Events;

public class AuctionExtendedEvent
{
    public string EventId { get; set; } = Guid.NewGuid().ToString("N");
    public string AuctionId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public DateTime OldEndTime { get; set; }
    public DateTime NewEndTime { get; set; }
    public int ExtensionSeconds { get; set; } = 60;
    public string TriggeredByBidder { get; set; } = string.Empty;
    public decimal BidAmount { get; set; }
}

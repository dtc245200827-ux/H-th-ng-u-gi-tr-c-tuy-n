using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace Auction.Hub.Hubs;

public class AuctionHub : Microsoft.AspNetCore.SignalR.Hub
{
    private readonly ILogger<AuctionHub> _logger;

    public AuctionHub(ILogger<AuctionHub> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Tham gia theo dõi một phiên đấu giá đang mở (Chức năng 2).
    /// </summary>
    public async Task JoinAuction(string auctionId)
    {
        if (string.IsNullOrWhiteSpace(auctionId)) return;

        await Groups.AddToGroupAsync(Context.ConnectionId, auctionId);
        _logger.LogInformation("[SignalR] Client '{ConnectionId}' joined group for auction '{AuctionId}'", Context.ConnectionId, auctionId);
        await Clients.Caller.SendAsync("JoinedAuction", auctionId);
    }

    /// <summary>
    /// Rời phòng theo dõi phiên đấu giá.
    /// </summary>
    public async Task LeaveAuction(string auctionId)
    {
        if (string.IsNullOrWhiteSpace(auctionId)) return;

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, auctionId);
        _logger.LogInformation("[SignalR] Client '{ConnectionId}' left group for auction '{AuctionId}'", Context.ConnectionId, auctionId);
        await Clients.Caller.SendAsync("LeftAuction", auctionId);
    }

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation("[SignalR] Client connected: '{ConnectionId}'", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("[SignalR] Client disconnected: '{ConnectionId}'", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}

using Auction.Hub.Hubs;
using Auction.Shared.Events;
using Auction.Shared.Messaging;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Auction.Hub.Services;

public class AuctionHubRabbitMqConsumer : BackgroundService
{
    private readonly IEventBus _eventBus;
    private readonly IHubContext<AuctionHub> _hubContext;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<AuctionHubRabbitMqConsumer> _logger;

    public AuctionHubRabbitMqConsumer(
        IEventBus eventBus,
        IHubContext<AuctionHub> hubContext,
        IOptions<RabbitMqOptions> options,
        ILogger<AuctionHubRabbitMqConsumer> logger)
    {
        _eventBus = eventBus;
        _hubContext = hubContext;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("[AuctionHub Consumer] Starting subscription for queue '{Queue}'...", _options.HubQueueName);

        // 1. Subscribe to BidAcceptedEvent
        await _eventBus.SubscribeAsync<BidAcceptedEvent>(_options.HubQueueName, async (e) =>
        {
            _logger.LogInformation("[AuctionHub Consumer] Received BidAcceptedEvent for Auction '{AuctionId}': Bidder='{Bidder}', Amount={Amount:N0} đ",
                e.AuctionId, e.BidderName, e.Amount);

            // Gửi sự kiện đến tất cả client đang theo dõi phiên đấu giá cụ thể (SignalR Group)
            await _hubContext.Clients.Group(e.AuctionId).SendAsync("ReceiveNewBid", e, cancellationToken: stoppingToken);

            // Gửi sự kiện tổng thể đến toàn bộ client đang mở trang chủ (để cập nhật bảng giá phiên)
            await _hubContext.Clients.All.SendAsync("ReceiveBidUpdate", e, cancellationToken: stoppingToken);
        }, stoppingToken);

        // 2. Subscribe to AuctionEndedEvent
        await _eventBus.SubscribeAsync<AuctionEndedEvent>(_options.HubQueueName, async (e) =>
        {
            _logger.LogInformation("[AuctionHub Consumer] Received AuctionEndedEvent for Auction '{AuctionId}': Winner='{Winner}', FinalPrice={Price:N0} đ",
                e.AuctionId, e.WinnerName ?? "None", e.WinningBid ?? 0);

            await _hubContext.Clients.Group(e.AuctionId).SendAsync("ReceiveAuctionEnded", e, cancellationToken: stoppingToken);
            await _hubContext.Clients.All.SendAsync("ReceiveAuctionEnded", e, cancellationToken: stoppingToken);
        }, stoppingToken);

        // 3. Subscribe to AuctionExtendedEvent (Anti-sniping auto-extension)
        await _eventBus.SubscribeAsync<AuctionExtendedEvent>(_options.HubQueueName, async (e) =>
        {
            _logger.LogInformation("[AuctionHub Consumer] Received AuctionExtendedEvent for Auction '{AuctionId}': NewEndTime={EndTime:HH:mm:ss}, Extension={Secs}s",
                e.AuctionId, e.NewEndTime, e.ExtensionSeconds);

            await _hubContext.Clients.Group(e.AuctionId).SendAsync("ReceiveAuctionExtended", e, cancellationToken: stoppingToken);
            await _hubContext.Clients.All.SendAsync("ReceiveAuctionExtended", e, cancellationToken: stoppingToken);
        }, stoppingToken);

        // 4. Subscribe to AuctionStatusChangedEvent (Pause / Resume / Cancel)
        await _eventBus.SubscribeAsync<AuctionStatusChangedEvent>(_options.HubQueueName, async (e) =>
        {
            _logger.LogInformation("[AuctionHub Consumer] Received AuctionStatusChangedEvent for Auction '{AuctionId}': Status={Status}",
                e.AuctionId, e.NewStatus);

            await _hubContext.Clients.Group(e.AuctionId).SendAsync("ReceiveStatusChanged", e, cancellationToken: stoppingToken);
            await _hubContext.Clients.All.SendAsync("ReceiveStatusChanged", e, cancellationToken: stoppingToken);
        }, stoppingToken);

        // Giữ background worker sống
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(5000, stoppingToken);
        }
    }
}

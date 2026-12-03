using Auction.Shared.Data;
using Auction.Shared.Events;
using Auction.Shared.Messaging;
using Auction.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Auction.Api.Services;

public class AuctionExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventBus _eventBus;
    private readonly ILogger<AuctionExpirationWorker> _logger;

    public AuctionExpirationWorker(
        IServiceScopeFactory scopeFactory,
        IEventBus eventBus,
        ILogger<AuctionExpirationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _eventBus = eventBus;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("[AuctionExpirationWorker] Background auto-expiration worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();

                var now = DateTime.UtcNow;

                // 1. Kích hoạt các phiên Upcoming đã đến giờ mở
                var pendingStarts = await db.Auctions
                    .Where(a => a.Status == AuctionStatus.Upcoming && a.StartTime <= now && a.EndTime > now)
                    .ToListAsync(stoppingToken);

                foreach (var auc in pendingStarts)
                {
                    auc.Status = AuctionStatus.Active;
                    _logger.LogInformation("[AutoStart] Phiên '{ItemName}' ({Id}) đã chính thức bắt đầu!", auc.ItemName, auc.Id);
                }

                // 2. Kết thúc các phiên Active đã hết hạn
                var expiredAuctions = await db.Auctions
                    .Include(a => a.Bids)
                    .Where(a => a.Status == AuctionStatus.Active && a.EndTime <= now)
                    .ToListAsync(stoppingToken);

                foreach (var auction in expiredAuctions)
                {
                    auction.Status = AuctionStatus.Ended;

                    var highestBid = auction.Bids
                        .Where(b => b.IsAccepted)
                        .OrderByDescending(b => b.Amount)
                        .FirstOrDefault();

                    if (highestBid != null)
                    {
                        auction.WinnerName = highestBid.BidderName;
                        auction.WinningBid = highestBid.Amount;
                    }

                    _logger.LogInformation("[AutoEnd] Phiên '{ItemName}' ({Id}) đã kết thúc. Người thắng: '{Winner}', Giá: {Price:N0} đ",
                        auction.ItemName, auction.Id, auction.WinnerName ?? "Không có", auction.WinningBid ?? 0);

                    // Phát sự kiện AuctionEnded qua RabbitMQ
                    await _eventBus.PublishAsync(new AuctionEndedEvent
                    {
                        AuctionId = auction.Id,
                        ItemName = auction.ItemName,
                        WinnerName = auction.WinnerName,
                        WinningBid = auction.WinningBid,
                        TotalBids = auction.Bids.Count(b => b.IsAccepted),
                        EndedAt = auction.EndTime
                    }, cancellationToken: stoppingToken);
                }

                if (pendingStarts.Count > 0 || expiredAuctions.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[AuctionExpirationWorker] Lỗi khi kiểm tra phiên hết hạn.");
            }

            await Task.Delay(2000, stoppingToken);
        }
    }
}

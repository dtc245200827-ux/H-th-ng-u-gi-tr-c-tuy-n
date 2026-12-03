using Auction.Shared.Data;
using Auction.Shared.Events;
using Auction.Shared.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Auction.AuditWorker;

public class Worker : BackgroundService
{
    private readonly IEventBus _eventBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<Worker> _logger;

    public Worker(
        IEventBus eventBus,
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqOptions> options,
        ILogger<Worker> logger)
    {
        _eventBus = eventBus;
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("=========================================================");
        _logger.LogInformation("[AuditWorker] Starting Audit Worker on queue '{Queue}'...", _options.AuditQueueName);
        _logger.LogInformation("[AuditWorker] Subscribing to RabbitMQ exchange '{Exchange}'...", _options.ExchangeName);
        _logger.LogInformation("=========================================================");

        // Đảm bảo Database SQLite đã được tạo
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();
            await db.Database.EnsureCreatedAsync(stoppingToken);
        }

        // 1. Subscribe sự kiện BidAccepted
        await _eventBus.SubscribeAsync<BidAcceptedEvent>(_options.AuditQueueName, async (e) =>
        {
            var logMessage = $"[BidAccepted] Phiên: '{e.ItemName}' ({e.AuctionId}) | Người đặt: '{e.BidderName}' | Mức giá: {e.Amount:N0} đ (Cũ: {e.PreviousPrice:N0} đ -> Mới: {e.NewCurrentPrice:N0} đ)";
            
            _logger.LogInformation("---------------------------------------------------------");
            _logger.LogInformation("[AUDIT RECORD] LƯỢT TRẢ GIÁ MỚI ĐƯỢC CHẤP NHẬN:");
            _logger.LogInformation("  - Mã phiên   : {AuctionId}", e.AuctionId);
            _logger.LogInformation("  - Sản phẩm   : {ItemName}", e.ItemName);
            _logger.LogInformation("  - Người trả  : {BidderName}", e.BidderName);
            _logger.LogInformation("  - Mức giá    : {Amount:N0} đ", e.Amount);
            _logger.LogInformation("  - Thời gian  : {Time:yyyy-MM-dd HH:mm:ss} UTC", e.BidTime);
            _logger.LogInformation("---------------------------------------------------------");

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();

                var auditRecord = new Shared.Models.AuditLog
                {
                    Id = Guid.NewGuid().ToString("N")[..16],
                    AuctionId = e.AuctionId,
                    EventType = "BidAccepted",
                    Details = logMessage,
                    Timestamp = e.BidTime
                };

                db.AuditLogs.Add(auditRecord);
                await db.SaveChangesAsync(stoppingToken);
                _logger.LogInformation("[AuditWorker] Đã lưu AuditLog thành công vào SQLite.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[AuditWorker] Lỗi khi lưu AuditLog vào Database.");
            }
        }, stoppingToken);

        // 2. Subscribe sự kiện AuctionEnded
        await _eventBus.SubscribeAsync<AuctionEndedEvent>(_options.AuditQueueName, async (e) =>
        {
            var logMessage = $"[AuctionEnded] Phiên: '{e.ItemName}' ({e.AuctionId}) đã kết thúc | Người chiến thắng: '{e.WinnerName ?? "Không có ai đấu giá"}' | Giá thắng: {e.WinningBid?.ToString("N0") ?? "0"} đ | Tổng lượt đấu giá: {e.TotalBids}";

            _logger.LogInformation("*********************************************************");
            _logger.LogInformation("[AUDIT RECORD] KẾT THÚC PHIÊN ĐẤU GIÁ:");
            _logger.LogInformation("  - Mã phiên     : {AuctionId}", e.AuctionId);
            _logger.LogInformation("  - Sản phẩm     : {ItemName}", e.ItemName);
            _logger.LogInformation("  - Người thắng  : {Winner}", e.WinnerName ?? "(Không có người trả giá)");
            _logger.LogInformation("  - Giá thắng    : {Price:N0} đ", e.WinningBid ?? 0);
            _logger.LogInformation("  - Tổng số bids : {Total}", e.TotalBids);
            _logger.LogInformation("  - Kết thúc lúc : {Time:yyyy-MM-dd HH:mm:ss} UTC", e.EndedAt);
            _logger.LogInformation("*********************************************************");

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();

                var auditRecord = new Shared.Models.AuditLog
                {
                    Id = Guid.NewGuid().ToString("N")[..16],
                    AuctionId = e.AuctionId,
                    EventType = "AuctionEnded",
                    Details = logMessage,
                    Timestamp = e.EndedAt
                };

                db.AuditLogs.Add(auditRecord);
                await db.SaveChangesAsync(stoppingToken);
                _logger.LogInformation("[AuditWorker] Đã lưu kết quả kết thúc phiên vào SQLite.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[AuditWorker] Lỗi khi lưu AuditLog kết thúc phiên vào Database.");
            }
        }, stoppingToken);

        // 3. Subscribe sự kiện AuctionExtended (Anti-sniping)
        await _eventBus.SubscribeAsync<AuctionExtendedEvent>(_options.AuditQueueName, async (e) =>
        {
            var logMessage = $"[Anti-sniping] Phiên: '{e.ItemName}' ({e.AuctionId}) được tự động gia hạn thêm {e.ExtensionSeconds} giây do '{e.TriggeredByBidder}' trả giá vào phút chót. Thời gian kết thúc mới: {e.NewEndTime:HH:mm:ss} UTC.";
            _logger.LogWarning("⚡⚡⚡ {Message}", logMessage);

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();

                var auditRecord = new Shared.Models.AuditLog
                {
                    Id = Guid.NewGuid().ToString("N")[..16],
                    AuctionId = e.AuctionId,
                    EventType = "AntiSnipingExtended",
                    Details = logMessage,
                    Timestamp = DateTime.UtcNow
                };

                db.AuditLogs.Add(auditRecord);
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[AuditWorker] Lỗi khi lưu AuditLog gia hạn phiên.");
            }
        }, stoppingToken);

        // 4. Subscribe sự kiện AuctionStatusChanged (Pause / Resume / Cancel)
        await _eventBus.SubscribeAsync<AuctionStatusChangedEvent>(_options.AuditQueueName, async (e) =>
        {
            var logMessage = $"[StatusChanged] Phiên: '{e.ItemName}' ({e.AuctionId}) thay đổi trạng thái sang '{e.NewStatus}'. Lý do: {e.Reason}";
            _logger.LogInformation("📢 {Message}", logMessage);

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();

                var auditRecord = new Shared.Models.AuditLog
                {
                    Id = Guid.NewGuid().ToString("N")[..16],
                    AuctionId = e.AuctionId,
                    EventType = $"Auction_{e.NewStatus}",
                    Details = logMessage,
                    Timestamp = e.Timestamp
                };

                db.AuditLogs.Add(auditRecord);
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[AuditWorker] Lỗi khi lưu AuditLog đổi trạng thái phiên.");
            }
        }, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(5000, stoppingToken);
        }
    }
}

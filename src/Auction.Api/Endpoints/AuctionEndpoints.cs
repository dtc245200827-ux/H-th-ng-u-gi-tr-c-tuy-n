using Auction.Api.DTOs;
using Auction.BidValidation.Grpc;
using Auction.Shared.Data;
using Auction.Shared.Events;
using Auction.Shared.Messaging;
using Auction.Shared.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auction.Api.Endpoints;

public static class AuctionEndpoints
{
    public static void MapAuctionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/auctions")
                       .WithTags("Auctions");

        // 1. POST /auctions - Tạo phiên đấu giá
        group.MapPost("/", async (
            [FromBody] CreateAuctionDto dto,
            [FromServices] AuctionDbContext db,
            [FromServices] ILogger<Program> logger) =>
        {
            if (string.IsNullOrWhiteSpace(dto.ItemName))
                return Results.BadRequest(new { message = "Tên sản phẩm không được để trống." });

            if (dto.StartingPrice <= 0 || dto.StepPrice <= 0)
                return Results.BadRequest(new { message = "Giá khởi điểm và bước giá phải lớn hơn 0." });

            var nowUtc = DateTime.UtcNow;
            var startTime = dto.StartTime.HasValue ? dto.StartTime.Value.ToUniversalTime() : nowUtc;
            var endTime = dto.EndTime.ToUniversalTime();
            if (endTime <= startTime)
                return Results.BadRequest(new { message = "Thời gian kết thúc phải lớn hơn thời gian bắt đầu." });

            var initialStatus = startTime > nowUtc.AddSeconds(5) ? AuctionStatus.Upcoming : AuctionStatus.Active;

            var auction = new AuctionItem
            {
                ItemName = dto.ItemName.Trim(),
                Description = dto.Description?.Trim() ?? string.Empty,
                StartingPrice = dto.StartingPrice,
                StepPrice = dto.StepPrice,
                CurrentPrice = dto.StartingPrice,
                HighestBidder = null,
                StartTime = startTime,
                EndTime = endTime,
                Status = initialStatus,
                CreatedAt = nowUtc
            };

            db.Auctions.Add(auction);

            // Ghi audit log tạo phiên
            db.AuditLogs.Add(new AuditLog
            {
                AuctionId = auction.Id,
                EventType = "AuctionCreated",
                Details = $"Tạo phiên đấu giá '{auction.ItemName}' với giá khởi điểm {auction.StartingPrice:N0} đ, bước giá {auction.StepPrice:N0} đ.",
                Timestamp = DateTime.UtcNow
            });

            await db.SaveChangesAsync();
            logger.LogInformation("[API] Created new auction '{ItemName}' with ID '{Id}'", auction.ItemName, auction.Id);

            return Results.Created($"/auctions/{auction.Id}", MapToResponse(auction, 0));
        })
        .WithName("CreateAuction")
        .WithSummary("Tạo phiên đấu giá mới");

        // 2. GET /auctions - Danh sách phiên đấu giá
        group.MapGet("/", async (
            [FromQuery] string? status,
            [FromServices] AuctionDbContext db) =>
        {
            var query = db.Auctions.AsNoTracking().Include(a => a.Bids).AsQueryable();

            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<AuctionStatus>(status, true, out var parsedStatus))
            {
                query = query.Where(a => a.Status == parsedStatus);
            }

            var list = await query.OrderByDescending(a => a.CreatedAt).ToListAsync();
            var response = list.Select(a => MapToResponse(a, a.Bids.Count(b => b.IsAccepted))).ToList();

            return Results.Ok(response);
        })
        .WithName("GetAuctions")
        .WithSummary("Lấy danh sách các phiên đấu giá");

        // 3. GET /auctions/{id} - Chi tiết một phiên đấu giá
        group.MapGet("/{id}", async (
            string id,
            [FromServices] AuctionDbContext db) =>
        {
            var auction = await db.Auctions
                .AsNoTracking()
                .Include(a => a.Bids)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (auction == null)
                return Results.NotFound(new { message = $"Không tìm thấy phiên đấu giá có mã '{id}'." });

            return Results.Ok(MapToResponse(auction, auction.Bids.Count(b => b.IsAccepted)));
        })
        .WithName("GetAuctionById")
        .WithSummary("Tra cứu chi tiết phiên đấu giá");

        // 4. POST /auctions/{id}/bids - Gửi mức giá mới (Gọi gRPC validation -> RabbitMQ)
        group.MapPost("/{id}/bids", async (
            string id,
            [FromBody] CreateBidDto dto,
            [FromServices] AuctionDbContext db,
            [FromServices] BidValidationService.BidValidationServiceClient grpcClient,
            [FromServices] IEventBus eventBus,
            [FromServices] ILogger<Program> logger) =>
        {
            if (string.IsNullOrWhiteSpace(dto.BidderName))
                return Results.BadRequest(new { success = false, message = "Tên người trả giá không được để trống." });

            if (dto.Amount <= 0)
                return Results.BadRequest(new { success = false, message = "Mức giá trả phải lớn hơn 0." });

            var auction = await db.Auctions
                .Include(a => a.Bids)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (auction == null)
                return Results.NotFound(new { success = false, message = $"Không tìm thấy phiên đấu giá có mã '{id}'." });

            // GỌI DỊCH VỤ KIỂM TRA GIÁ QUA gRPC
            logger.LogInformation("[API] Calling gRPC BidValidationService for auction '{Id}', bidder '{Bidder}', amount {Amount:N0} đ",
                auction.Id, dto.BidderName, dto.Amount);

            var startUtc = DateTime.SpecifyKind(auction.StartTime, DateTimeKind.Utc);
            var endUtc = DateTime.SpecifyKind(auction.EndTime, DateTimeKind.Utc);

            var grpcRequest = new ValidateBidRequest
            {
                AuctionId = auction.Id,
                BidderName = dto.BidderName.Trim(),
                BidAmount = (double)dto.Amount,
                CurrentPrice = (double)auction.CurrentPrice,
                StartingPrice = (double)auction.StartingPrice,
                StepPrice = (double)auction.StepPrice,
                StartTimeUnix = new DateTimeOffset(startUtc).ToUnixTimeSeconds(),
                EndTimeUnix = new DateTimeOffset(endUtc).ToUnixTimeSeconds(),
                CurrentHighestBidder = auction.HighestBidder ?? string.Empty,
                Status = auction.Status.ToString()
            };

            ValidateBidResponse validationResponse;
            try
            {
                validationResponse = await grpcClient.ValidateBidAsync(grpcRequest);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "[API] Error contacting gRPC BidValidationService.");
                return Results.Problem(
                    detail: $"Không thể kết nối đến dịch vụ gRPC kiểm tra giá: {ex.Message}",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            // Nếu gRPC trả về không hợp lệ -> Trả về lỗi 400 kèm lý do
            if (!validationResponse.IsValid)
            {
                logger.LogWarning("[API] gRPC rejected bid for '{Id}': {Reason} (ErrorCode: {Code})",
                    id, validationResponse.Message, validationResponse.ErrorCode);

                return Results.BadRequest(new
                {
                    success = false,
                    message = validationResponse.Message,
                    errorCode = validationResponse.ErrorCode,
                    minimumRequiredBid = validationResponse.MinimumRequiredBid
                });
            }

            // Mức giá hợp lệ -> Lưu vào DB
            var prevPrice = auction.CurrentPrice;
            auction.CurrentPrice = dto.Amount;
            auction.HighestBidder = dto.BidderName.Trim();

            var bid = new Bid
            {
                AuctionId = auction.Id,
                BidderName = dto.BidderName.Trim(),
                Amount = dto.Amount,
                BidTime = DateTime.UtcNow,
                IsAccepted = true,
                Note = "Chấp nhận bởi gRPC Validation Service"
            };

            db.Bids.Add(bid);
            await db.SaveChangesAsync();

            logger.LogInformation("[API] Bid accepted for '{Id}'. New highest: {Amount:N0} đ by '{Bidder}'",
                id, auction.CurrentPrice, auction.HighestBidder);

            // PHÁT SỰ KIỆN BidAccepted QUA RABBITMQ
            var acceptedEvent = new BidAcceptedEvent
            {
                AuctionId = auction.Id,
                ItemName = auction.ItemName,
                BidderName = bid.BidderName,
                Amount = bid.Amount,
                PreviousPrice = prevPrice,
                NewCurrentPrice = auction.CurrentPrice,
                BidTime = bid.BidTime
            };

            await eventBus.PublishAsync(acceptedEvent);

            return Results.Ok(new
            {
                success = true,
                message = "Lượt trả giá hợp lệ và đã được hệ thống chấp nhận!",
                data = new
                {
                    bidId = bid.Id,
                    auctionId = auction.Id,
                    bidderName = bid.BidderName,
                    amount = bid.Amount,
                    currentPrice = auction.CurrentPrice,
                    highestBidder = auction.HighestBidder,
                    bidTime = bid.BidTime
                }
            });
        })
        .WithName("PlaceBid")
        .WithSummary("Gửi mức giá mới (kiểm tra qua gRPC và phát RabbitMQ)");

        // 5. GET /auctions/{id}/bids - Danh sách lịch sử các lượt trả giá
        group.MapGet("/{id}/bids", async (
            string id,
            [FromServices] AuctionDbContext db) =>
        {
            var bids = await db.Bids
                .AsNoTracking()
                .Where(b => b.AuctionId == id)
                .OrderByDescending(b => b.BidTime)
                .Select(b => new BidResponseDto
                {
                    Id = b.Id,
                    AuctionId = b.AuctionId,
                    BidderName = b.BidderName,
                    Amount = b.Amount,
                    BidTime = b.BidTime,
                    IsAccepted = b.IsAccepted,
                    Note = b.Note
                })
                .ToListAsync();

            return Results.Ok(bids);
        })
        .WithName("GetAuctionBids")
        .WithSummary("Lấy lịch sử trả giá của phiên đấu giá");

        // 6. POST /auctions/{id}/end - Kết thúc phiên đấu giá và xác định người thắng
        group.MapPost("/{id}/end", async (
            string id,
            [FromServices] AuctionDbContext db,
            [FromServices] IEventBus eventBus,
            [FromServices] ILogger<Program> logger) =>
        {
            var auction = await db.Auctions
                .Include(a => a.Bids)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (auction == null)
                return Results.NotFound(new { message = $"Không tìm thấy phiên đấu giá có mã '{id}'." });

            if (auction.Status == AuctionStatus.Ended)
            {
                return Results.Ok(new
                {
                    message = "Phiên đấu giá đã kết thúc trước đó.",
                    winner = auction.WinnerName,
                    winningBid = auction.WinningBid,
                    status = auction.Status.ToString()
                });
            }

            auction.Status = AuctionStatus.Ended;
            auction.EndTime = DateTime.UtcNow;

            var highestBid = auction.Bids
                .Where(b => b.IsAccepted)
                .OrderByDescending(b => b.Amount)
                .FirstOrDefault();

            if (highestBid != null)
            {
                auction.WinnerName = highestBid.BidderName;
                auction.WinningBid = highestBid.Amount;
            }

            await db.SaveChangesAsync();
            logger.LogInformation("[API] Manually ended auction '{Id}'. Winner: '{Winner}'", id, auction.WinnerName ?? "None");

            // Phát sự kiện AuctionEnded qua RabbitMQ
            await eventBus.PublishAsync(new AuctionEndedEvent
            {
                AuctionId = auction.Id,
                ItemName = auction.ItemName,
                WinnerName = auction.WinnerName,
                WinningBid = auction.WinningBid,
                TotalBids = auction.Bids.Count(b => b.IsAccepted),
                EndedAt = auction.EndTime
            });

            return Results.Ok(new
            {
                success = true,
                message = "Kết thúc phiên đấu giá thành công!",
                auctionId = auction.Id,
                itemName = auction.ItemName,
                winner = auction.WinnerName ?? "Không có người tham gia trả giá",
                currentWinner = auction.WinnerName,
                winningBid = auction.WinningBid ?? 0,
                currentPrice = auction.CurrentPrice,
                status = auction.Status.ToString(),
                endTime = auction.EndTime
            });
        })
        .WithName("EndAuction")
        .WithSummary("Kết thúc phiên đấu giá và chốt người chiến thắng");

        // 7. GET /auctions/{id}/audit - Tra cứu lịch sử kiểm toán của phiên đấu giá
        group.MapGet("/{id}/audit", async (
            string id,
            [FromServices] AuctionDbContext db) =>
        {
            var logs = await db.AuditLogs
                .AsNoTracking()
                .Where(l => l.AuctionId == id)
                .OrderByDescending(l => l.Timestamp)
                .ToListAsync();

            return Results.Ok(logs);
        })
        .WithName("GetAuctionAuditLogs")
        .WithSummary("Tra cứu lịch sử kiểm toán của phiên đấu giá");

        // 8. GET /audit-logs - Lấy danh sách kiểm toán toàn hệ thống (hỗ trợ lọc theo auctionId)
        app.MapGet("/audit-logs", async (
            [FromQuery] string? auctionId,
            [FromQuery] int? limit,
            [FromServices] AuctionDbContext db) =>
        {
            var query = db.AuditLogs.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(auctionId))
            {
                query = query.Where(l => l.AuctionId == auctionId);
            }

            var logs = await query
                .OrderByDescending(l => l.Timestamp)
                .Take(limit ?? 100)
                .ToListAsync();

            return Results.Ok(logs);
        })
        .WithTags("Audit")
        .WithName("GetAllAuditLogs")
        .WithSummary("Lấy danh sách các bản ghi kiểm toán từ Audit Worker (có thể lọc theo auctionId)");
    }

    private static AuctionResponseDto MapToResponse(AuctionItem a, int totalBids)
    {
        var now = DateTime.UtcNow;
        var remaining = (a.EndTime - now).TotalSeconds;
        if (remaining < 0) remaining = 0;

        return new AuctionResponseDto
        {
            Id = a.Id,
            ItemName = a.ItemName,
            Description = a.Description,
            StartingPrice = a.StartingPrice,
            StepPrice = a.StepPrice,
            CurrentPrice = a.CurrentPrice,
            HighestBidder = a.HighestBidder,
            StartTime = a.StartTime,
            EndTime = a.EndTime,
            Status = a.Status.ToString(),
            WinnerName = a.WinnerName,
            WinningBid = a.WinningBid,
            TotalBids = totalBids,
            RemainingSeconds = Math.Round(remaining, 1),
            CreatedAt = a.CreatedAt
        };
    }
}

using Grpc.Core;
using Microsoft.Extensions.Logging;

namespace Auction.BidValidation.Grpc.Services;

public class BidValidationServiceImpl : BidValidationService.BidValidationServiceBase
{
    private readonly ILogger<BidValidationServiceImpl> _logger;

    public BidValidationServiceImpl(ILogger<BidValidationServiceImpl> logger)
    {
        _logger = logger;
    }

    public override Task<ValidateBidResponse> ValidateBid(ValidateBidRequest request, ServerCallContext context)
    {
        _logger.LogInformation("[gRPC ValidateBid] Validating bid for Auction '{AuctionId}' from '{Bidder}': Amount={Amount:N0}, Current={Current:N0}, Step={Step:N0}, Status={Status}",
            request.AuctionId, request.BidderName, request.BidAmount, request.CurrentPrice, request.StepPrice, request.Status);

        // 1. Kiểm tra tên người trả giá
        if (string.IsNullOrWhiteSpace(request.BidderName))
        {
            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Message = "Tên người trả giá không được để trống.",
                ErrorCode = "INVALID_BIDDER_NAME"
            });
        }

        // 2. Kiểm tra trạng thái phiên đấu giá
        if (!string.Equals(request.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            var msg = request.Status switch
            {
                "Upcoming" => "Phiên đấu giá chưa bắt đầu (Trạng thái: Sắp diễn ra).",
                "Ended" => "Phiên đấu giá đã kết thúc.",
                "Cancelled" => "Phiên đấu giá đã bị hủy bỏ.",
                "Paused" => "Phiên đấu giá đang tạm dừng bởi Đấu giá viên.",
                _ => $"Phiên đấu giá không ở trạng thái hợp lệ để trả giá (Trạng thái: {request.Status})."
            };

            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Message = msg,
                ErrorCode = request.Status == "Paused" ? "AUCTION_PAUSED" : "AUCTION_NOT_ACTIVE"
            });
        }

        // 3. Kiểm tra điều kiện tiền đặt trước (Deposit requirement)
        if (!request.HasDeposited)
        {
            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Message = "Bạn chưa nộp tiền đặt trước cho phiên đấu giá này (Yêu cầu nộp tiền cọc để đủ điều kiện trả giá).",
                ErrorCode = "DEPOSIT_REQUIRED"
            });
        }

        // 3. Kiểm tra thời gian bắt đầu & kết thúc
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (request.StartTimeUnix > 0 && nowUnix < request.StartTimeUnix)
        {
            var startDt = DateTimeOffset.FromUnixTimeSeconds(request.StartTimeUnix).ToLocalTime();
            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Message = $"Phiên đấu giá chưa đến giờ mở (Bắt đầu lúc: {startDt:dd/MM/yyyy HH:mm:ss}).",
                ErrorCode = "AUCTION_NOT_STARTED"
            });
        }

        if (request.EndTimeUnix > 0 && nowUnix > request.EndTimeUnix)
        {
            var endDt = DateTimeOffset.FromUnixTimeSeconds(request.EndTimeUnix).ToLocalTime();
            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Message = $"Phiên đấu giá đã kết thúc (Hạn chót lúc: {endDt:dd/MM/yyyy HH:mm:ss}).",
                ErrorCode = "AUCTION_EXPIRED"
            });
        }

        // 4. Kiểm tra người đang giữ giá cao nhất (không được tự đấu giá đè lên chính mình)
        if (!string.IsNullOrWhiteSpace(request.CurrentHighestBidder) &&
            string.Equals(request.BidderName.Trim(), request.CurrentHighestBidder.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Message = "Bạn hiện đang là người trả giá cao nhất cho phiên này, không cần trả giá đè lên chính mình.",
                ErrorCode = "ALREADY_HIGHEST_BIDDER",
                MinimumRequiredBid = request.CurrentPrice + request.StepPrice
            });
        }

        // 5. Tính toán mức giá tối thiểu hợp lệ
        double minimumRequiredBid;
        if (string.IsNullOrEmpty(request.CurrentHighestBidder) || request.CurrentPrice <= 0)
        {
            // Lượt trả giá đầu tiên
            minimumRequiredBid = request.StartingPrice;
        }
        else
        {
            // Các lượt trả giá tiếp theo: Giá hiện tại + Bước giá
            minimumRequiredBid = request.CurrentPrice + request.StepPrice;
        }

        if (request.BidAmount < minimumRequiredBid)
        {
            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Message = $"Mức giá đặt ({request.BidAmount:N0} đ) không hợp lệ. Mức giá tối thiểu cần đặt là {minimumRequiredBid:N0} đ (Giá hiện tại: {request.CurrentPrice:N0} đ + Bước giá: {request.StepPrice:N0} đ).",
                ErrorCode = "BID_AMOUNT_TOO_LOW",
                MinimumRequiredBid = minimumRequiredBid
            });
        }

        // 6. Hợp lệ
        _logger.LogInformation("[gRPC ValidateBid] Bid approved for Auction '{AuctionId}' from '{Bidder}'!", request.AuctionId, request.BidderName);

        return Task.FromResult(new ValidateBidResponse
        {
            IsValid = true,
            Message = "Lượt trả giá hợp lệ và được chấp nhận.",
            ErrorCode = string.Empty,
            MinimumRequiredBid = minimumRequiredBid
        });
    }
}

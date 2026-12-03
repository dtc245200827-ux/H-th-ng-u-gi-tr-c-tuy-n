using System.ComponentModel.DataAnnotations;
using Auction.Shared.Models;

namespace Auction.Api.DTOs;

public class CreateAuctionDto
{
    [Required(ErrorMessage = "Tên sản phẩm không được để trống")]
    [MaxLength(200)]
    public string ItemName { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string Description { get; set; } = string.Empty;

    [Range(1000, double.MaxValue, ErrorMessage = "Giá khởi điểm phải từ 1.000 đ trở lên")]
    public decimal StartingPrice { get; set; }

    [Range(1000, double.MaxValue, ErrorMessage = "Bước giá tối thiểu phải từ 1.000 đ trở lên")]
    public decimal StepPrice { get; set; }

    public DateTime? StartTime { get; set; }

    [Required(ErrorMessage = "Thời gian kết thúc là bắt buộc")]
    public DateTime EndTime { get; set; }
}

public class CreateBidDto
{
    [Required(ErrorMessage = "Tên người trả giá không được để trống")]
    [MaxLength(100)]
    public string BidderName { get; set; } = string.Empty;

    [Range(1, double.MaxValue, ErrorMessage = "Mức giá phải lớn hơn 0")]
    public decimal Amount { get; set; }
}

public class AuctionResponseDto
{
    public string Id { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal StartingPrice { get; set; }
    public decimal StepPrice { get; set; }
    public decimal CurrentPrice { get; set; }
    public string? HighestBidder { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? WinnerName { get; set; }
    public decimal? WinningBid { get; set; }
    public int TotalBids { get; set; }
    public double RemainingSeconds { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class BidResponseDto
{
    public string Id { get; set; } = string.Empty;
    public string AuctionId { get; set; } = string.Empty;
    public string BidderName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime BidTime { get; set; }
    public bool IsAccepted { get; set; }
    public string? Note { get; set; }
}

public class RegisterBidderDto
{
    [Required(ErrorMessage = "Tên người tham gia là bắt buộc")]
    [MaxLength(100)]
    public string BidderName { get; set; } = string.Empty;

    [MaxLength(50)]
    public string IdCardNumber { get; set; } = string.Empty;

    public decimal DepositAmount { get; set; }
}

public class RegistrationResponseDto
{
    public string Id { get; set; } = string.Empty;
    public string AuctionId { get; set; } = string.Empty;
    public string BidderName { get; set; } = string.Empty;
    public string IdCardNumber { get; set; } = string.Empty;
    public decimal DepositAmount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string TransactionCode { get; set; } = string.Empty;
    public DateTime RegisteredAt { get; set; }
}

public class AuctionReportDto
{
    public string ReportCode { get; set; } = string.Empty;
    public string AuctionId { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal StartingPrice { get; set; }
    public decimal StepPrice { get; set; }
    public decimal FinalPrice { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? WinnerName { get; set; }
    public decimal? WinningBid { get; set; }
    public int TotalBids { get; set; }
    public int TotalRegistered { get; set; }
    public string VerificationHash { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    public List<BidResponseDto> Bids { get; set; } = new();
}

public class AdminStatsDto
{
    public int TotalAuctions { get; set; }
    public int ActiveAuctions { get; set; }
    public int EndedAuctions { get; set; }
    public int PausedAuctions { get; set; }
    public int TotalBids { get; set; }
    public decimal TotalDeposits { get; set; }
    public decimal TotalWinningRevenue { get; set; }
}

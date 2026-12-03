using Auction.Api.Endpoints;
using Auction.Api.Services;
using Auction.BidValidation.Grpc;
using Auction.Shared.Data;
using Auction.Shared.Extensions;
using Auction.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

// Kích hoạt HTTP/2 cleartext (không TLS) cho gRPC client gọi tới localhost:50051
AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

var builder = WebApplication.CreateBuilder(args);

// Cấu hình OpenAPI
builder.Services.AddOpenApi();

// Cấu hình CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// Đăng ký Auction.Shared (SQLite DbContext, RabbitMQ EventBus)
builder.Services.AddAuctionShared(builder.Configuration);

// Đăng ký gRPC Client kết nối tới BidValidationService
builder.Services.AddGrpcClient<BidValidationService.BidValidationServiceClient>(options =>
{
    var grpcUrl = builder.Configuration["GrpcSettings:ValidationServiceUrl"] ?? "http://localhost:50051";
    options.Address = new Uri(grpcUrl);
});

// Đăng ký Background Worker tự động kết thúc phiên hết hạn
builder.Services.AddHostedService<AuctionExpirationWorker>();

var app = builder.Build();

// Khởi tạo Database và Seed dữ liệu mẫu nếu chưa có
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();
    await db.Database.EnsureCreatedAsync();

    // 1. Seed phiên mẫu đã kết thúc "Honda SH 150i ABS 2024" với 2 lượt bids và audit logs đầy đủ
    if (!await db.Auctions.AnyAsync(a => a.Id == "auc-sh-150i"))
    {
        var now = DateTime.UtcNow;
        var shAuction = new AuctionItem
        {
            Id = "auc-sh-150i",
            ItemName = "Honda SH 150i ABS 2024",
            Description = "Xe mới 100%, bảo hành chính hãng 3 năm, màu xám xi măng thể thao.",
            StartingPrice = 80000000,
            StepPrice = 2000000,
            CurrentPrice = 84000000,
            HighestBidder = "Tran Thi B",
            StartTime = now.AddHours(-3),
            EndTime = now.AddMinutes(-30),
            Status = AuctionStatus.Ended,
            WinnerName = "Tran Thi B",
            WinningBid = 84000000,
            CreatedAt = now.AddHours(-3)
        };

        var bid1 = new Bid
        {
            Id = "bid-sh-01",
            AuctionId = "auc-sh-150i",
            BidderName = "Nguyen Van A",
            Amount = 82000000,
            BidTime = now.AddHours(-2),
            IsAccepted = true,
            Note = "Chấp nhận bởi gRPC Validation Service"
        };

        var bid2 = new Bid
        {
            Id = "bid-sh-02",
            AuctionId = "auc-sh-150i",
            BidderName = "Tran Thi B",
            Amount = 84000000,
            BidTime = now.AddHours(-1),
            IsAccepted = true,
            Note = "Chấp nhận bởi gRPC Validation Service"
        };

        var log1 = new AuditLog
        {
            Id = "log-sh-01",
            AuctionId = "auc-sh-150i",
            EventType = "AuctionCreated",
            Details = "Tạo phiên đấu giá 'Honda SH 150i ABS 2024' với giá khởi điểm 80.000.000 đ, bước giá 2.000.000 đ.",
            Timestamp = now.AddHours(-3)
        };

        var log2 = new AuditLog
        {
            Id = "log-sh-02",
            AuctionId = "auc-sh-150i",
            EventType = "BidAccepted",
            Details = "[BidAccepted] Phiên: 'Honda SH 150i ABS 2024' (auc-sh-150i) | Người đặt: 'Nguyen Van A' | Mức giá: 82.000.000 đ (Cũ: 80.000.000 đ -> Mới: 82.000.000 đ)",
            Timestamp = now.AddHours(-2)
        };

        var log3 = new AuditLog
        {
            Id = "log-sh-03",
            AuctionId = "auc-sh-150i",
            EventType = "BidAccepted",
            Details = "[BidAccepted] Phiên: 'Honda SH 150i ABS 2024' (auc-sh-150i) | Người đặt: 'Tran Thi B' | Mức giá: 84.000.000 đ (Cũ: 82.000.000 đ -> Mới: 84.000.000 đ)",
            Timestamp = now.AddHours(-1)
        };

        var log4 = new AuditLog
        {
            Id = "log-sh-04",
            AuctionId = "auc-sh-150i",
            EventType = "AuctionEnded",
            Details = "[AuctionEnded] Phiên: 'Honda SH 150i ABS 2024' (auc-sh-150i) đã kết thúc | Người chiến thắng: 'Tran Thi B' | Giá thắng: 84.000.000 đ | Tổng lượt đấu giá: 2",
            Timestamp = now.AddMinutes(-30)
        };

        db.Auctions.Add(shAuction);
        db.Bids.AddRange(bid1, bid2);
        db.AuditLogs.AddRange(log1, log2, log3, log4);
    }

    // 2. Seed các phiên đang mở (Active) để người dùng thử nghiệm đấu giá ngay
    if (!await db.Auctions.AnyAsync(a => a.Id == "auc-macbook-m3"))
    {
        var now = DateTime.UtcNow;
        var macbook = new AuctionItem
        {
            Id = "auc-macbook-m3",
            ItemName = "MacBook Pro M3 Max 36GB RAM 1TB SSD",
            Description = "Máy mới 99% nguyên hộp, bảo hành chính hãng Apple đến 2027.",
            StartingPrice = 45000000,
            StepPrice = 1000000,
            CurrentPrice = 45000000,
            HighestBidder = null,
            StartTime = now.AddMinutes(-10),
            EndTime = now.AddHours(2),
            Status = AuctionStatus.Active,
            CreatedAt = now.AddMinutes(-10)
        };

        var macLog = new AuditLog
        {
            Id = "log-mac-01",
            AuctionId = "auc-macbook-m3",
            EventType = "AuctionCreated",
            Details = "Tạo phiên đấu giá 'MacBook Pro M3 Max 36GB RAM 1TB SSD' với giá khởi điểm 45.000.000 đ, bước giá 1.000.000 đ.",
            Timestamp = now.AddMinutes(-10)
        };

        db.Auctions.Add(macbook);
        db.AuditLogs.Add(macLog);
    }

    if (!await db.Auctions.AnyAsync(a => a.Id == "auc-iphone-16"))
    {
        var now = DateTime.UtcNow;
        var iphone = new AuctionItem
        {
            Id = "auc-iphone-16",
            ItemName = "iPhone 16 Pro Max 256GB Desert Titanium",
            Description = "Hàng VN/A mới kích hoạt 1 tuần, fullbox nguyên phụ kiện.",
            StartingPrice = 28000000,
            StepPrice = 500000,
            CurrentPrice = 28000000,
            HighestBidder = null,
            StartTime = now.AddMinutes(-5),
            EndTime = now.AddHours(1),
            Status = AuctionStatus.Active,
            CreatedAt = now.AddMinutes(-5)
        };

        var iphoneLog = new AuditLog
        {
            Id = "log-iphone-01",
            AuctionId = "auc-iphone-16",
            EventType = "AuctionCreated",
            Details = "Tạo phiên đấu giá 'iPhone 16 Pro Max 256GB Desert Titanium' với giá khởi điểm 28.000.000 đ, bước giá 500.000 đ.",
            Timestamp = now.AddMinutes(-5)
        };

        db.Auctions.Add(iphone);
        db.AuditLogs.Add(iphoneLog);
    }

    await db.SaveChangesAsync();
}

app.UseCors();

// Hỗ trợ Static Files cho Web Dashboard Bidding UI
app.UseDefaultFiles();
app.UseStaticFiles();

// OpenAPI & Scalar Documentation UI
app.MapOpenApi();
app.MapScalarApiReference(options =>
{
    options.WithTitle("Hệ thống Đấu giá Trực tuyến - Auction API");
    options.WithTheme(ScalarTheme.Moon);
});

// Mapped Auction Endpoints
app.MapAuctionEndpoints();

app.Run();

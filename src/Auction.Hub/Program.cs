using Auction.Hub.Hubs;
using Auction.Hub.Services;
using Auction.Shared.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Cấu hình SignalR
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = true;
});

// Cấu hình CORS để các client web/SPA kết nối SignalR thuận tiện
builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// Đăng ký Auction.Shared (RabbitMQ, SQLite DbContext)
builder.Services.AddAuctionShared(builder.Configuration);

// Đăng ký Background Worker lắng nghe RabbitMQ và phát qua SignalR
builder.Services.AddHostedService<AuctionHubRabbitMqConsumer>();

var app = builder.Build();

app.UseCors("CorsPolicy");

app.MapHub<AuctionHub>("/hubs/auction");

app.MapGet("/", () => Results.Json(new
{
    service = "Auction Hub (SignalR & RabbitMQ Consumer)",
    status = "Running",
    hubEndpoint = "/hubs/auction",
    timestamp = DateTime.UtcNow
}));

app.Run();

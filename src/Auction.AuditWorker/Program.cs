using Auction.AuditWorker;
using Auction.Shared.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

// Đăng ký Auction.Shared (RabbitMQ, SQLite DbContext)
builder.Services.AddAuctionShared(builder.Configuration);

// Đăng ký Worker
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();

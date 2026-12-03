using Auction.BidValidation.Grpc.Services;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);

// Cấu hình Kestrel để hỗ trợ HTTP/2 unencrypted (cleartext) cho gRPC
builder.WebHost.ConfigureKestrel(options =>
{
    // Cổng gRPC chuẩn 50051 hỗ trợ HTTP/2
    options.ListenAnyIP(50051, listenOptions =>
    {
        listenOptions.Protocols = HttpProtocols.Http2;
    });

    // Cổng phụ HTTP/1.1 & HTTP/2
    options.ListenAnyIP(5220, listenOptions =>
    {
        listenOptions.Protocols = HttpProtocols.Http1AndHttp2;
    });
});

builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<BidValidationServiceImpl>();
app.MapGet("/", () => "Auction Bid Validation gRPC Service is running on port 50051 (HTTP/2) and 5220.");

app.Run();

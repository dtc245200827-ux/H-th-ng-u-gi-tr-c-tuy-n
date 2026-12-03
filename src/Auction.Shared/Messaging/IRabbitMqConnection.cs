using RabbitMQ.Client;

namespace Auction.Shared.Messaging;

public interface IRabbitMqConnection : IAsyncDisposable
{
    bool IsConnected { get; }
    Task<bool> TryConnectAsync(CancellationToken cancellationToken = default);
    Task<IChannel?> CreateChannelAsync(CancellationToken cancellationToken = default);
    RabbitMqOptions Options { get; }
}

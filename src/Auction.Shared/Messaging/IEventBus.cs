namespace Auction.Shared.Messaging;

public interface IEventBus
{
    Task PublishAsync<T>(T @event, string routingKey = "", CancellationToken cancellationToken = default) where T : class;
    Task SubscribeAsync<T>(string queueName, Func<T, Task> handler, CancellationToken cancellationToken = default) where T : class;
}

using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Auction.Shared.Messaging;

public class RabbitMqEventBus : IEventBus
{
    private readonly IRabbitMqConnection _connection;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqEventBus> _logger;

    public RabbitMqEventBus(
        IRabbitMqConnection connection,
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqEventBus> logger)
    {
        _connection = connection;
        _options = options.Value;
        _logger = logger;
    }

    public async Task PublishAsync<T>(T @event, string routingKey = "", CancellationToken cancellationToken = default) where T : class
    {
        var eventType = typeof(T).Name;
        var json = JsonSerializer.Serialize(@event);
        var body = Encoding.UTF8.GetBytes(json);

        var connected = await _connection.TryConnectAsync(cancellationToken);
        if (connected)
        {
            try
            {
                using var channel = await _connection.CreateChannelAsync(cancellationToken);
                if (channel != null)
                {
                    await channel.ExchangeDeclareAsync(
                        exchange: _options.ExchangeName,
                        type: ExchangeType.Fanout,
                        durable: true,
                        autoDelete: false,
                        cancellationToken: cancellationToken);

                    var properties = new BasicProperties
                    {
                        ContentType = "application/json",
                        DeliveryMode = DeliveryModes.Persistent,
                        Type = eventType
                    };

                    await channel.BasicPublishAsync(
                        exchange: _options.ExchangeName,
                        routingKey: routingKey,
                        body: body,
                        basicProperties: properties,
                        mandatory: false,
                        cancellationToken: cancellationToken);

                    _logger.LogInformation("[RabbitMQ] Published {EventType} to exchange '{Exchange}'", eventType, _options.ExchangeName);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[RabbitMQ] Failed to publish {EventType} to RabbitMQ. Dispathing to local fallback.", eventType);
            }
        }

        // Always also dispatch to local fallback so services in the same or linked process receive it
        await LocalEventDispatcher.DispatchAsync(@event);
    }

    public async Task SubscribeAsync<T>(string queueName, Func<T, Task> handler, CancellationToken cancellationToken = default) where T : class
    {
        var targetType = typeof(T).Name;

        // Register local in-memory fallback
        LocalEventDispatcher.Subscribe(async (type, json) =>
        {
            if (type == targetType)
            {
                try
                {
                    var item = JsonSerializer.Deserialize<T>(json);
                    if (item != null)
                    {
                        await handler(item);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[LocalBus] Error handling {EventType}", targetType);
                }
            }
        });

        // Try connecting to RabbitMQ
        var connected = await _connection.TryConnectAsync(cancellationToken);
        if (!connected)
        {
            _logger.LogWarning("[RabbitMQ] Queue '{Queue}' listening in resilient fallback mode.", queueName);
            return;
        }

        try
        {
            var channel = await _connection.CreateChannelAsync(cancellationToken);
            if (channel == null) return;

            await channel.ExchangeDeclareAsync(
                exchange: _options.ExchangeName,
                type: ExchangeType.Fanout,
                durable: true,
                autoDelete: false,
                cancellationToken: cancellationToken);

            await channel.QueueDeclareAsync(
                queue: queueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: cancellationToken);

            await channel.QueueBindAsync(
                queue: queueName,
                exchange: _options.ExchangeName,
                routingKey: "",
                cancellationToken: cancellationToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (sender, ea) =>
            {
                try
                {
                    var msgBody = ea.Body.ToArray();
                    var msgJson = Encoding.UTF8.GetString(msgBody);
                    var msg = JsonSerializer.Deserialize<T>(msgJson);
                    if (msg != null)
                    {
                        await handler(msg);
                    }
                    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[RabbitMQ] Error handling message in queue '{Queue}'", queueName);
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                }
            };

            await channel.BasicConsumeAsync(
                queue: queueName,
                autoAck: false,
                consumer: consumer,
                cancellationToken: cancellationToken);

            _logger.LogInformation("[RabbitMQ] Successfully subscribed to queue '{Queue}' on exchange '{Exchange}'",
                queueName, _options.ExchangeName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[RabbitMQ] Exception while subscribing to queue '{Queue}'", queueName);
        }
    }
}

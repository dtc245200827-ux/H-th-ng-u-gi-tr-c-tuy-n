using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Auction.Shared.Messaging;

public class RabbitMqConnection : IRabbitMqConnection
{
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqConnection> _logger;
    private IConnection? _connection;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private bool _hasLoggedOfflineWarning = false;

    public RabbitMqConnection(IOptions<RabbitMqOptions> options, ILogger<RabbitMqConnection> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public RabbitMqOptions Options => _options;
    public bool IsConnected => _connection is { IsOpen: true };

    public async Task<bool> TryConnectAsync(CancellationToken cancellationToken = default)
    {
        if (IsConnected) return true;
        if (!_options.Enabled) return false;

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (IsConnected) return true;

            var factory = new ConnectionFactory
            {
                HostName = _options.HostName,
                Port = _options.Port,
                UserName = _options.UserName,
                Password = _options.Password,
                VirtualHost = _options.VirtualHost,
                RequestedHeartbeat = TimeSpan.FromSeconds(30),
                AutomaticRecoveryEnabled = true
            };

            _logger.LogInformation("[RabbitMQ] Attempting to connect to {Host}:{Port}...", _options.HostName, _options.Port);
            _connection = await factory.CreateConnectionAsync(cancellationToken);
            _logger.LogInformation("[RabbitMQ] Successfully connected to RabbitMQ at {Host}:{Port}!", _options.HostName, _options.Port);
            _hasLoggedOfflineWarning = false;
            return true;
        }
        catch (Exception ex) when (ex is BrokerUnreachableException or System.Net.Sockets.SocketException or TimeoutException)
        {
            if (!_hasLoggedOfflineWarning)
            {
                _logger.LogWarning("[RabbitMQ] Cannot connect to RabbitMQ at {Host}:{Port}. " +
                                   "Running in standalone mode with resilient local bus. " +
                                   "(To use real RabbitMQ: run 'docker run -d -p 5672:5672 -p 15672:15672 rabbitmq:3-management')",
                                   _options.HostName, _options.Port);
                _hasLoggedOfflineWarning = true;
            }
            return false;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<IChannel?> CreateChannelAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
        {
            var connected = await TryConnectAsync(cancellationToken);
            if (!connected) return null;
        }

        try
        {
            return await _connection!.CreateChannelAsync(cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[RabbitMQ] Failed to create channel.");
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection != null)
        {
            try
            {
                await _connection.CloseAsync();
                await _connection.DisposeAsync();
            }
            catch { }
        }
        _lock.Dispose();
    }
}

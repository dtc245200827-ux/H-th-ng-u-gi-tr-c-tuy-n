using System.Collections.Concurrent;
using System.Text.Json;

namespace Auction.Shared.Messaging;

/// <summary>
/// Thread-safe in-process event dispatcher used for local fallback when RabbitMQ is offline.
/// </summary>
public static class LocalEventDispatcher
{
    private static readonly ConcurrentBag<Func<string, string, Task>> _subscribers = new();

    public static void Subscribe(Func<string, string, Task> handler)
    {
        _subscribers.Add(handler);
    }

    public static async Task DispatchAsync<T>(T @event) where T : class
    {
        var typeName = typeof(T).Name;
        var json = JsonSerializer.Serialize(@event);

        foreach (var sub in _subscribers)
        {
            try
            {
                await sub(typeName, json);
            }
            catch { }
        }
    }
}

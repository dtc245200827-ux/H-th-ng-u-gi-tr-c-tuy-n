namespace Auction.Shared.Messaging;

public class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string ExchangeName { get; set; } = "auction.events";
    public string HubQueueName { get; set; } = "auction.hub.queue";
    public string AuditQueueName { get; set; } = "auction.audit.queue";
    public bool Enabled { get; set; } = true;
}

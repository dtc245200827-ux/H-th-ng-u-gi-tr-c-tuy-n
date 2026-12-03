using Auction.Shared.Data;
using Auction.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Auction.Shared.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAuctionShared(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.AddSingleton<IRabbitMqConnection, RabbitMqConnection>();
        services.AddSingleton<IEventBus, RabbitMqEventBus>();

        var connectionString = DbPathHelper.GetSqliteConnectionString();
        services.AddDbContext<AuctionDbContext>(options =>
        {
            options.UseSqlite(connectionString);
        });

        return services;
    }
}

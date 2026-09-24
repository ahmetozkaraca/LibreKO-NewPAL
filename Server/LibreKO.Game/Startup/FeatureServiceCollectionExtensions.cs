using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Startup;

public static class FeatureServiceCollectionExtensions
{
    public static IServiceCollection AddFeatureHostedService<TService>(this IServiceCollection services, GameFeature feature)
        where TService : class, IHostedService
    {
        services.AddSingleton<TService>();
        return services.AddSingleton<IHostedService>(provider => new FeatureHostedService(
            provider.GetRequiredService<TService>(),
            feature,
            provider.GetRequiredService<IOptions<GameServerSettings>>()));
    }

    public static IServiceCollection AddFeatureGatedEventServices(this IServiceCollection services)
    {
        services.AddSingleton<CollectionRaceService>();
        services.AddSingleton<ICollectionRaceService, FeatureGatedCollectionRaceService>();
        services.AddSingleton<LotteryService>();
        return services.AddSingleton<ILotteryService, FeatureGatedLotteryService>();
    }
}

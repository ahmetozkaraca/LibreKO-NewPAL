using LibreKO.Game.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public sealed class FeatureHostedService(
    IHostedService inner,
    GameFeature feature,
    IOptions<GameServerSettings> settings) : IHostedService
{
    private bool Enabled => settings.Value.Features.IsEnabled(feature);

    public Task StartAsync(CancellationToken cancellationToken) =>
        Enabled ? inner.StartAsync(cancellationToken) : Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) =>
        Enabled ? inner.StopAsync(cancellationToken) : Task.CompletedTask;
}

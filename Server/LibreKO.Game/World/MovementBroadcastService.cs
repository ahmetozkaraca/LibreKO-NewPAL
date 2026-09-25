using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public class MovementBroadcastService(
    SessionManager sessionManager,
    IWorldMovementService worldMovementService,
    IWorldVisibilityService worldVisibilityService,
    IZoneTransitionService zoneTransitionService,
    MovementFanout movementFanout,
    WorldEventFanout worldEvents,
    InterestPolicy interestPolicy,
    IOptions<GameServerSettings> settings,
    ILogger<MovementBroadcastService> logger) : BackgroundService
{
    private const int FallbackHz = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hz = settings.Value.Global.MovementBroadcastHz;
        if (hz <= 0) hz = FallbackHz;
        var interval = TimeSpan.FromMilliseconds(1000.0 / hz);

        logger.LogInformation("Movement broadcast service started ({Hz} Hz)", hz);

        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                FlushMovers();
                RefreshVisiblePlayers();
                await SettleAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error in movement broadcast tick");
            }
        }
    }

    public void FlushMovers()
    {
        movementFanout.FlushPlayers();
        worldEvents.Flush();
    }

    public void RefreshVisiblePlayers()
    {
        if (!interestPolicy.TracksVisibility)
            return;

        var now = interestPolicy.Now;
        Parallel.ForEach(sessionManager.Snapshot(), viewer =>
        {
            if (RegionManager.IsInWorld(viewer) && !viewer.IsWarping && viewer.Interest.Visible.RefreshDue(now))
                worldVisibilityService.RefreshVisiblePlayers(viewer, now);
        });
    }

    public async Task SettleAsync()
    {
        foreach (var session in sessionManager.GetAll())
        {
            if (session.RegionX != session.NewRegionX || session.RegionZ != session.NewRegionZ)
                await worldMovementService.RefreshRegionAsync(session);
        }

        await zoneTransitionService.CompleteOverdueArrivalsAsync();
    }
}

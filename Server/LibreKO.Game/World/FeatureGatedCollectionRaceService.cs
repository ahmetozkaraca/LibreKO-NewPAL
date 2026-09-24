using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public sealed class FeatureGatedCollectionRaceService(
    CollectionRaceService inner,
    IOptions<GameServerSettings> settings) : ICollectionRaceService
{
    private bool Enabled => settings.Value.Features.IsEnabled(GameFeature.CollectionRace);

    public IReadOnlyCollection<ActiveCollectionRace> ActiveRaces => inner.ActiveRaces;

    public ActiveCollectionRace? GetActive(byte zoneId) => inner.GetActive(zoneId);

    public async Task StartRaceAsync(int raceId, UserSession? gm = null)
    {
        if (Enabled)
            await inner.StartRaceAsync(raceId, gm);
        else if (gm != null)
            await gm.Client.SendPacket(FeatureGate.DisabledNotice(gm, GameFeature.CollectionRace));
    }

    public Task EndRaceAsync(int raceId, bool forced = false, UserSession? gm = null) =>
        inner.EndRaceAsync(raceId, forced, gm);

    public Task EndAllAsync(UserSession? gm = null) => inner.EndAllAsync(gm);

    public Task HandleNpcKillAsync(NpcInstance npc, UserSession killer) =>
        Enabled ? inner.HandleNpcKillAsync(npc, killer) : Task.CompletedTask;

    public Task HandlePlayerKillAsync(UserSession victim, UserSession killer) =>
        Enabled ? inner.HandlePlayerKillAsync(victim, killer) : Task.CompletedTask;

    public Task HandleItemGainAsync(UserSession player, int itemId) =>
        Enabled ? inner.HandleItemGainAsync(player, itemId) : Task.CompletedTask;

    public Task SyncPlayerAsync(UserSession player) =>
        Enabled ? inner.SyncPlayerAsync(player) : Task.CompletedTask;

    public Task TickAsync() => Enabled ? inner.TickAsync() : Task.CompletedTask;
}

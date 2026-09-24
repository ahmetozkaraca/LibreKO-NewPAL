using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Game.Configuration;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public sealed class FeatureGatedLotteryService(
    LotteryService inner,
    IOptions<GameServerSettings> settings) : ILotteryService
{
    private bool Enabled => settings.Value.Features.IsEnabled(GameFeature.Lottery);

    public ActiveLottery? ActiveEvent => inner.ActiveEvent;

    public IReadOnlyCollection<LotteryEventData> AvailableEvents => inner.AvailableEvents;

    public Task StartAsync(int lotteryId, int? durationMinutes = null) =>
        Enabled ? inner.StartAsync(lotteryId, durationMinutes) : Task.CompletedTask;

    public Task CloseAsync(bool cancelWithoutWinners = false) => inner.CloseAsync(cancelWithoutWinners);

    public Task<(bool Success, string Message, int MyTickets, int TotalTickets)> BuyTicketAsync(UserSession player) =>
        inner.BuyTicketAsync(player);

    public Task SyncPlayerAsync(UserSession player) => inner.SyncPlayerAsync(player);

    public Task TickAsync() => Enabled ? inner.TickAsync() : Task.CompletedTask;
}

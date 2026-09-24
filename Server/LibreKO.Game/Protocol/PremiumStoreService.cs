using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public interface IPremiumStoreService
{
    bool Enabled { get; }
    IReadOnlyCollection<ShoppingMallPacketWriter.Category> Categories { get; }
    IReadOnlyCollection<ShoppingMallPacketWriter.CatalogEntry> Catalog { get; }
    Task<bool> BuyAsync(UserSession session, int catalogEntryId, byte count);
}

public class PremiumStoreService(
    IOptions<GameServerSettings> settings,
    ICharacterStatePersister characterStatePersister,
    TimeProvider time,
    ILogger<PremiumStoreService> logger) : IPremiumStoreService
{
    private static readonly TimeSpan MaxRemainingPremium = TimeSpan.FromHours(short.MaxValue);

    private StoreSettings Store => settings.Value.Store;

    public bool Enabled => Store.SinglePremium;

    public IReadOnlyCollection<ShoppingMallPacketWriter.Category> Categories =>
        [new(StoreSettings.PremiumCategoryId, Store.PremiumName, Store.PremiumDescription)];

    public IReadOnlyCollection<ShoppingMallPacketWriter.CatalogEntry> Catalog =>
    [
        new(StoreSettings.PremiumEntryId, Store.PremiumIconItemId, Store.PremiumName,
            Store.PremiumDescription, StoreSettings.PremiumCategoryId, Store.PremiumPrice),
    ];

    public async Task<bool> BuyAsync(UserSession session, int catalogEntryId, byte count)
    {
        if (catalogEntryId != StoreSettings.PremiumEntryId || count == 0)
            return false;

        var cost = (long)Store.PremiumPrice * count;
        var duration = TimeSpan.FromDays((double)Store.PremiumDays * count);
        var bought = await characterStatePersister.RunAsync(session, false, async unit =>
        {
            var now = time.GetUtcNow().UtcDateTime;
            var previous = session.WithLock(s => TryCharge(s, cost, duration, now));
            if (previous == null)
                return false;

            try
            {
                await unit.CommitAsync();
                return true;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Premium purchase by {Name} could not be stored", session.Name);
                session.WithLock(s => previous.Restore(s));
                return false;
            }
        });

        if (bought)
            await session.Client.SendPacket(MiscPacketWriter.Premium(
                session.AccountStatus, session.PremiumType, session.PremiumTime));
        return bought;
    }

    private static PremiumSnapshot? TryCharge(UserSession session, long cost, TimeSpan duration, DateTime now)
    {
        if (session.KnightCash < cost)
            return null;

        var snapshot = new PremiumSnapshot(session.KnightCash, session.PremiumService, session.PremiumExpiry, session.AccountStatus);
        session.ExtendPremium(StoreSettings.PremiumType, duration, now);
        if (session.PremiumExpiry - now > MaxRemainingPremium)
        {
            snapshot.Restore(session);
            return null;
        }

        session.KnightCash -= (int)cost;
        return snapshot;
    }

    private sealed record PremiumSnapshot(int KnightCash, byte PremiumService, DateTime? PremiumExpiry, byte AccountStatus)
    {
        public void Restore(UserSession session)
        {
            session.KnightCash = KnightCash;
            session.PremiumService = PremiumService;
            session.PremiumExpiry = PremiumExpiry;
            session.AccountStatus = AccountStatus;
        }
    }
}

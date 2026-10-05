namespace LibreKO.Plugins;

public sealed partial class PluginGame
{
    public IGameStatus Status => _status;
    public IGameParty Party => _party;
    public IGameTrade Trade => _trade;
    public IGameShop Shop => _shop;
    public IGameWarehouse Warehouse => _warehouse;
    public IGameUpgrade Upgrade => _upgrade;
    public IGameNpc Npc => _npc;
    public IGameClans Clans => _clans;

    private readonly StatusProxy _status = new();
    private readonly PartyProxy _party = new();
    private readonly TradeProxy _trade = new();
    private readonly ShopProxy _shop = new();
    private readonly WarehouseProxy _warehouse = new();
    private readonly UpgradeProxy _upgrade = new();
    private readonly NpcProxy _npc = new();
    private readonly ClansProxy _clans = new();

    internal void AttachServices(IGameStatus status, IGameParty party, IGameTrade trade, IGameShop shop,
        IGameWarehouse warehouse, IGameUpgrade upgrade, IGameNpc npc, IGameClans clans)
    {
        _status.Source = status;
        _party.Source = party;
        _trade.Source = trade;
        _shop.Source = shop;
        _warehouse.Source = warehouse;
        _upgrade.Source = upgrade;
        _npc.Source = npc;
        _clans.Source = clans;
    }

    internal void Raise(GameFeed feed)
    {
        switch (feed)
        {
            case GameFeed.Character: RaiseCharacter(); break;
            case GameFeed.Status: _status.Raise(); break;
            case GameFeed.Clock: _status.RaiseClock(); break;
            case GameFeed.War: RaiseWar(); break;
            case GameFeed.Party: _party.Raise(); break;
            case GameFeed.Trade: _trade.Raise(); break;
            case GameFeed.Shop: _shop.Raise(); break;
            case GameFeed.Warehouse: _warehouse.Raise(); break;
            case GameFeed.Upgrade: _upgrade.Raise(); break;
            case GameFeed.Npc: _npc.Raise(); break;
            case GameFeed.QuestNotifications: _npc.RaiseNotifications(); break;
            case GameFeed.Clans: _clans.Raise(); break;
        }
    }

    internal void RaiseStatus(GameFeed feed, string text, bool bad)
    {
        switch (feed)
        {
            case GameFeed.Shop: _shop.RaiseStatus(text, bad); break;
            case GameFeed.Warehouse: _warehouse.RaiseStatus(text, bad); break;
            case GameFeed.Upgrade: _upgrade.RaiseStatus(text, bad); break;
        }
    }

    private void RaiseServices()
    {
        _status.RaiseClock();
        _status.Raise();
        RaiseWar();
        RaiseChatChannel();
        _party.Raise();
        _trade.Raise();
        _shop.Raise();
        _warehouse.Raise();
        _upgrade.Raise();
        _npc.Raise();
        _npc.RaiseNotifications();
        _clans.Raise();
    }

    private void DetachServices()
    {
        _status.Source = null;
        _party.Source = null;
        _trade.Source = null;
        _shop.Source = null;
        _warehouse.Source = null;
        _upgrade.Source = null;
        _npc.Source = null;
        _clans.Source = null;
    }

    private sealed class StatusProxy : IGameStatus
    {
        public IGameStatus? Source;
        public event Action? ClockChanged;
        public event Action? Changed;
        internal void Raise() => Changed?.Invoke();
        internal void RaiseClock() => ClockChanged?.Invoke();

        public int MinuteOfDay => Source?.MinuteOfDay ?? 0;
        public string ClockText => Source?.ClockText ?? "";
        public string WeatherText => Source?.WeatherText ?? "";
        public bool IsDay => Source?.IsDay ?? true;
        public bool PremiumActive => Source?.PremiumActive ?? false;
        public bool PcRoom => Source?.PcRoom ?? false;
        public int PremiumType => Source?.PremiumType ?? 0;
        public int PremiumHours => Source?.PremiumHours ?? 0;
        public bool ClanPremiumActive => Source?.ClanPremiumActive ?? false;
        public int UnreadMail => Source?.UnreadMail ?? 0;
        public int AttendanceClaimable => Source?.AttendanceClaimable ?? 0;
        public int AchievementsClaimable => Source?.AchievementsClaimable ?? 0;
        public bool LotteryActive => Source?.LotteryActive ?? false;
        public void ToggleMail() => Source?.ToggleMail();
        public void OpenAttendance() => Source?.OpenAttendance();
        public void ToggleAchievements() => Source?.ToggleAchievements();
        public void OpenPowerUpStore() => Source?.OpenPowerUpStore();
        public void ToggleLottery() => Source?.ToggleLottery();
    }

    private sealed class PartyProxy : IGameParty
    {
        public IGameParty? Source;
        public event Action? Changed;
        internal void Raise() => Changed?.Invoke();

        public bool InParty => Source?.InParty ?? false;
        public bool IsLeader => Source?.IsLeader ?? false;
        public int MaxMembers => Source?.MaxMembers ?? 0;
        public IReadOnlyList<GamePartyMember> Members => Source?.Members ?? Array.Empty<GamePartyMember>();
        public string PendingInviter => Source?.PendingInviter ?? "";
        public void Invite(string name) => Source?.Invite(name);
        public void Kick(int charId) => Source?.Kick(charId);
        public void Promote(int charId) => Source?.Promote(charId);
        public void Leave() => Source?.Leave();
        public void Disband() => Source?.Disband();
        public void AnswerInvite(bool accept) => Source?.AnswerInvite(accept);
    }

    private sealed class TradeProxy : IGameTrade
    {
        public IGameTrade? Source;
        public event Action? Changed;
        internal void Raise() => Changed?.Invoke();

        public GameTradeState State => Source?.State ?? GameTradeState.None;
        public int PartnerId => Source?.PartnerId ?? IGameTrade.NoPartner;
        public string PartnerName => Source?.PartnerName ?? "";
        public IReadOnlyList<GameTradeItem> MyItems => Source?.MyItems ?? Array.Empty<GameTradeItem>();
        public IReadOnlyList<GameTradeItem> TheirItems => Source?.TheirItems ?? Array.Empty<GameTradeItem>();
        public int MyGold => Source?.MyGold ?? 0;
        public int TheirGold => Source?.TheirGold ?? 0;
        public int MaxItems => Source?.MaxItems ?? 0;
        public bool Confirmed => Source?.Confirmed ?? false;
        public bool PartnerConfirmed => Source?.PartnerConfirmed ?? false;
        public bool Busy => Source?.Busy ?? false;
        public string StatusText => Source?.StatusText ?? "";
        public void Request(int charId) => Source?.Request(charId);
        public void Answer(bool accept) => Source?.Answer(accept);
        public void OfferItem(int slot, int count) => Source?.OfferItem(slot, count);
        public void OfferGold(int amount) => Source?.OfferGold(amount);
        public void Confirm() => Source?.Confirm();
        public void Cancel() => Source?.Cancel();
    }

    private sealed class ShopProxy : IGameShop
    {
        public IGameShop? Source;
        public event Action? Changed;
        public event Action<string, bool>? Status;
        internal void Raise() => Changed?.Invoke();
        internal void RaiseStatus(string text, bool bad) => Status?.Invoke(text, bad);

        public bool Open => Source?.Open ?? false;
        public int SellingGroup => Source?.SellingGroup ?? 0;
        public string MerchantName => Source?.MerchantName ?? "";
        public GameShopCurrency Currency => Source?.Currency ?? GameShopCurrency.Gold;
        public long Wallet => Source?.Wallet ?? 0;
        public bool BuysBack => Source?.BuysBack ?? false;
        public int PageSize => Source?.PageSize ?? ShopCatalogue.PageSize;
        public int PageCount => Source?.PageCount ?? 0;
        public bool Busy => Source?.Busy ?? false;
        public IReadOnlyList<GameShopItem> Page(int page) => Source?.Page(page) ?? Array.Empty<GameShopItem>();
        public IReadOnlyList<GameShopItem> Search(string query) => Source?.Search(query) ?? Array.Empty<GameShopItem>();
        public int SellPrice(int slot) => Source?.SellPrice(slot) ?? 0;
        public void Buy(int itemId, int count) => Source?.Buy(itemId, count);
        public void Sell(int slot, int count) => Source?.Sell(slot, count);
        public void Close() => Source?.Close();
        public bool RepairOpen => Source?.RepairOpen ?? false;
        public bool RepairBusy => Source?.RepairBusy ?? false;
        public IReadOnlyList<GameRepairItem> Repairable => Source?.Repairable ?? Array.Empty<GameRepairItem>();
        public void Repair(int slot) => Source?.Repair(slot);
        public void RepairAll() => Source?.RepairAll();
        public void CloseRepair() => Source?.CloseRepair();
    }

    private sealed class WarehouseProxy : IGameWarehouse
    {
        public IGameWarehouse? Source;
        public event Action? Changed;
        public event Action<string, bool>? Status;
        internal void Raise() => Changed?.Invoke();
        internal void RaiseStatus(string text, bool bad) => Status?.Invoke(text, bad);

        public bool Open => Source?.Open ?? false;
        public int Slots => Source?.Slots ?? WarehouseView.Slots;
        public int PageSize => Source?.PageSize ?? WarehouseView.UiPageSize;
        public int Pages => Source?.Pages ?? WarehouseView.UiPages;
        public int Gold => Source?.Gold ?? 0;
        public bool Busy => Source?.Busy ?? false;
        public GameItem At(int index) => Source?.At(index) ?? GameItem.Empty(index);
        public bool Storable(int slot) => Source?.Storable(slot) ?? false;
        public void Deposit(int slot, int count, int target) => Source?.Deposit(slot, count, target);
        public void Withdraw(int index, int count, int target) => Source?.Withdraw(index, count, target);
        public void Move(int from, int to) => Source?.Move(from, to);
        public void DepositGold(int amount) => Source?.DepositGold(amount);
        public void WithdrawGold(int amount) => Source?.WithdrawGold(amount);
        public void Close() => Source?.Close();
    }

    private sealed class UpgradeProxy : IGameUpgrade
    {
        public IGameUpgrade? Source;
        public event Action? Changed;
        public event Action<string, bool>? Status;
        internal void Raise() => Changed?.Invoke();
        internal void RaiseStatus(string text, bool bad) => Status?.Invoke(text, bad);

        public bool Open => Source?.Open ?? false;
        public GameAnvilBench Bench => Source?.Bench ?? GameAnvilBench.Item;
        public IReadOnlyList<GameUpgradeSocket> Sockets => Source?.Sockets ?? Array.Empty<GameUpgradeSocket>();
        public GameItem Result => Source?.Result ?? GameItem.Empty(GameItem.NoSlot);
        public bool ResultIsPreview => Source?.ResultIsPreview ?? false;
        public bool CanStart => Source?.CanStart ?? false;
        public bool Busy => Source?.Busy ?? false;
        public string Headline => Source?.Headline ?? "";
        public string Detail => Source?.Detail ?? "";
        public void SetBench(GameAnvilBench bench) => Source?.SetBench(bench);
        public void Place(int slot) => Source?.Place(slot);
        public void ClearSocket(int index) => Source?.ClearSocket(index);
        public void Start() => Source?.Start();
        public void Close() => Source?.Close();
        public bool OpenNearestAnvil() => Source?.OpenNearestAnvil() ?? false;
    }

    private sealed class NpcProxy : IGameNpc
    {
        public IGameNpc? Source;
        public event Action? Changed;
        public event Action? NotificationsChanged;
        internal void Raise() => Changed?.Invoke();
        internal void RaiseNotifications() => NotificationsChanged?.Invoke();

        public bool Open => Source?.Open ?? false;
        public string Title => Source?.Title ?? "";
        public string Body => Source?.Body ?? "";
        public IReadOnlyList<GameNpcOption> Options => Source?.Options ?? Array.Empty<GameNpcOption>();
        public GameNpcQuest? Quest => Source?.Quest;
        public IReadOnlyList<GameQuestNotification> Notifications =>
            Source?.Notifications ?? Array.Empty<GameQuestNotification>();
        public int NotificationIndex => Source?.NotificationIndex ?? 0;
        public void Select(int index) => Source?.Select(index);
        public void AcceptQuest() => Source?.AcceptQuest();
        public void ClaimQuest(int rewardOption) => Source?.ClaimQuest(rewardOption);
        public void AbandonQuest() => Source?.AbandonQuest();
        public void Close() => Source?.Close();
        public bool TalkToNearest(string? nameFilter = null) => Source?.TalkToNearest(nameFilter) ?? false;
        public void AnswerNotification(int questId, int choice) => Source?.AnswerNotification(questId, choice);
        public void StepNotification(int delta) => Source?.StepNotification(delta);
        public void DismissNotifications() => Source?.DismissNotifications();
    }

    private sealed class ClansProxy : IGameClans
    {
        public IGameClans? Source;
        public event Action? Changed;
        internal void Raise() => Changed?.Invoke();

        public int MyClanId => Source?.MyClanId ?? 0;
        public GameClanEmblem Emblem(int clanId) => Source?.Emblem(clanId) ?? GameClanEmblem.None(clanId);
    }
}

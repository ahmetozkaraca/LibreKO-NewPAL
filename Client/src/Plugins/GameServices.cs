using Godot;

namespace LibreKO.Plugins;

public enum GamePartyStatus : byte { None, Dot, Poison, Disease, Blind, LowHp }

public readonly record struct GamePartyMember(
    int CharId,
    string Name,
    int Level,
    int Class,
    string ClassName,
    int Hp,
    int MaxHp,
    int Mp,
    int MaxMp,
    bool IsLeader,
    bool IsSelf,
    IReadOnlyList<GamePartyStatus> Statuses);

public interface IGameParty
{
    bool InParty { get; }
    bool IsLeader { get; }
    int MaxMembers { get; }
    IReadOnlyList<GamePartyMember> Members { get; }
    string PendingInviter { get; }

    void Invite(string name);
    void Kick(int charId);
    void Promote(int charId);
    void Leave();
    void Disband();
    void AnswerInvite(bool accept);

    event Action? Changed;
}

public enum GameTradeState { None, Requesting, Incoming, Open }

public readonly record struct GameTradeItem(int ItemId, string Name, int Count, int Durability, Texture2D? Icon);

public interface IGameTrade
{
    const int NoPartner = -1;

    GameTradeState State { get; }
    int PartnerId { get; }
    string PartnerName { get; }
    IReadOnlyList<GameTradeItem> MyItems { get; }
    IReadOnlyList<GameTradeItem> TheirItems { get; }
    int MyGold { get; }
    int TheirGold { get; }
    int MaxItems { get; }
    bool Confirmed { get; }
    bool PartnerConfirmed { get; }
    bool Busy { get; }
    string StatusText { get; }

    void Request(int charId);
    void Answer(bool accept);
    void OfferItem(int slot, int count);
    void OfferGold(int amount);
    void Confirm();
    void Cancel();

    event Action? Changed;
}

public enum GameShopCurrency { Gold, NationalPoints }

public readonly record struct GameShopItem(
    int Cell,
    int ItemId,
    string Name,
    Texture2D? Icon,
    int Price,
    int Weight,
    bool Stackable)
{
    public bool IsEmpty => ItemId <= 0;
}

public readonly record struct GameRepairItem(int Slot, GameItem Item, int MaxDurability, int Cost);

public interface IGameShop
{
    bool Open { get; }
    int SellingGroup { get; }
    string MerchantName { get; }
    GameShopCurrency Currency { get; }
    long Wallet { get; }
    bool BuysBack { get; }
    int PageSize { get; }
    int PageCount { get; }
    bool Busy { get; }

    IReadOnlyList<GameShopItem> Page(int page);
    IReadOnlyList<GameShopItem> Search(string query);
    int SellPrice(int slot);
    void Buy(int itemId, int count);
    void Sell(int slot, int count);
    void Close();

    bool RepairOpen { get; }
    bool RepairBusy { get; }
    IReadOnlyList<GameRepairItem> Repairable { get; }

    void Repair(int slot);
    void RepairAll();
    void CloseRepair();

    event Action? Changed;
    event Action<string, bool>? Status;
}

public interface IGameWarehouse
{
    const int AnySlot = -1;

    bool Open { get; }
    int Slots { get; }
    int PageSize { get; }
    int Pages { get; }
    int Gold { get; }
    bool Busy { get; }

    GameItem At(int index);
    bool Storable(int slot);
    void Deposit(int slot, int count, int target);
    void Withdraw(int index, int count, int target);
    void Move(int from, int to);
    void DepositGold(int amount);
    void WithdrawGold(int amount);
    void Close();

    event Action? Changed;
    event Action<string, bool>? Status;
}

public enum GameAnvilBench { Item, Accessory }

public readonly record struct GameUpgradeSocket(int Index, int Slot, GameItem Item, bool IsMaterial);

public interface IGameUpgrade
{
    bool Open { get; }
    GameAnvilBench Bench { get; }
    IReadOnlyList<GameUpgradeSocket> Sockets { get; }
    GameItem Result { get; }
    bool ResultIsPreview { get; }
    bool CanStart { get; }
    bool Busy { get; }
    string Headline { get; }
    string Detail { get; }

    void SetBench(GameAnvilBench bench);
    void Place(int slot);
    void ClearSocket(int index);
    void Start();
    void Close();
    bool OpenNearestAnvil();

    event Action? Changed;
    event Action<string, bool>? Status;
}

public readonly record struct GameNpcOption(int Index, string Label);

public readonly record struct GameQuestGoal(string Name, int ItemId, Texture2D? Icon, int Have, int Need)
{
    public const int UnknownHave = -1;
}

public readonly record struct GameQuestReward(int ItemId, Texture2D? Icon, string Name, int Count);

public sealed record GameNpcQuest(
    int QuestId,
    string Title,
    string Text,
    string State,
    bool AnyGoalWillDo,
    IReadOnlyList<GameQuestGoal> Goals,
    IReadOnlyList<GameQuestReward> Rewards,
    IReadOnlyList<GameQuestReward> RewardOptions,
    bool CanAccept,
    bool CanClaim,
    bool CanAbandon)
{
    public const int NoRewardOption = -1;
}

public sealed record GameQuestNotification(
    int QuestId,
    string Title,
    string Caption,
    string State,
    string TextBbCode,
    IReadOnlyList<string> Topics);

public interface IGameNpc
{
    bool Open { get; }
    string Title { get; }
    string Body { get; }
    IReadOnlyList<GameNpcOption> Options { get; }
    GameNpcQuest? Quest { get; }
    IReadOnlyList<GameQuestNotification> Notifications { get; }
    int NotificationIndex { get; }

    void Select(int index);
    void AcceptQuest();
    void ClaimQuest(int rewardOption);
    void AbandonQuest();
    void Close();
    bool TalkToNearest(string? nameFilter = null);
    void AnswerNotification(int questId, int choice);
    void StepNotification(int delta);
    void DismissNotifications();

    event Action? Changed;
    event Action? NotificationsChanged;
}

public readonly record struct GameClanEmblem(
    int ClanId,
    int CapeId,
    Texture2D? Cloth,
    Texture2D? Mark,
    Color Dye,
    int Grade,
    int Ranking)
{
    public bool HasCape => CapeId > 0;

    public static GameClanEmblem None(int clanId) => new(clanId, 0, null, null, Colors.White, 0, 0);
}

public interface IGameClans
{
    int MyClanId { get; }

    GameClanEmblem Emblem(int clanId);

    event Action? Changed;
}

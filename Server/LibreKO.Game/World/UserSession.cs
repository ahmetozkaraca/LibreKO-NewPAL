using System.Collections.Concurrent;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.World;

public class UserSession
{
    public const int SelectMessageEventCount = 12;

    private readonly Lock _sync = new();
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _closing;

    public bool IsClosing => Volatile.Read(ref _closing) != 0;

    public Task Closed => _closed.Task;

    public bool TryBeginClosing() => Interlocked.Exchange(ref _closing, 1) == 0;

    public void MarkClosed() => _closed.TrySetResult();

    public void WithLock(Action<UserSession> mutator)
    {
        using var scope = _sync.EnterScope();
        mutator(this);
    }

    public T WithLock<T>(Func<UserSession, T> reader)
    {
        using var scope = _sync.EnterScope();
        return reader(this);
    }

    public T WithLock<TState, T>(TState state, Func<UserSession, TState, T> reader)
    {
        using var scope = _sync.EnterScope();
        return reader(this, state);
    }

    public static void WithBoth(UserSession a, UserSession b, Action<UserSession, UserSession> mutator)
    {
        if (ReferenceEquals(a, b))
        {
            a.WithLock(s => mutator(s, s));
            return;
        }

        var (first, second) = a.CharacterId < b.CharacterId ? (a, b) : (b, a);
        using var s1 = first._sync.EnterScope();
        using var s2 = second._sync.EnterScope();
        mutator(a, b);
    }

    public IClient Client { get; }
    public int CharacterId { get; }
    public int AccountId { get; }
    public string Name { get; set; } = string.Empty;
    public AccountNation Nation { get; set; }
    public byte Race { get; set; }
    public short Class { get; set; }
    public byte Level { get; set; }
    public byte Face { get; set; }
    public int Hair { get; set; }
    public short StatPoints { get; set; }
    public int Money { get; set; }
    public long Experience { get; set; }
    public int Loyalty { get; set; }
    public int MonthlyLoyalty { get; set; }
    public int PlayMinutes { get; set; }
    public int MonstersDefeated { get; set; }
    public int PlayersDefeated { get; set; }
    public int Deaths { get; set; }
    public DateTime SessionStartedAt { get; set; } = DateTime.UtcNow;

    public int AccumulatedPlayMinutes() =>
        PlayMinutes + (int)Math.Max(0, (DateTime.UtcNow - SessionStartedAt).TotalMinutes);
    public int DailyLoyalty { get; set; }
    public bool IsGM { get; set; }
    public bool GmModeEnabled { get; set; } = true;

    // Knight Cash (account-scoped premium currency).
    public int KnightCash { get; set; }
    public GameLanguage Language { get; set; } = GameLanguage.English;

    public string LanguageCode => Language switch
    {
        GameLanguage.Spanish => "es",
        _ => LibreKO.Quests.Localization.QuestTranslations.SourceLanguage,
    };

    // Last NPC the player killed; quest scripts read it.
    public int LastKilledNpcId { get; set; }

    // Item ID the client has subscribed to upgrade-notice broadcasts for (WIZ_UPGRADE_NOTICE 0xB8).
    public int WatchedUpgradeItem { get; set; }

    // Position (stored as game coords * 10)
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public byte ZoneId { get; set; }
    public ushort Room { get; set; }
    public (byte ZoneId, float X, float Z)? InstanceReturn { get; set; }
    public short Direction { get; set; }

    // ArenaZones.NoArena unless standing inside a free-for-all arena region of the current zone.
    public byte ArenaId { get; set; }
    public bool IsInArena => ArenaId != ArenaZones.NoArena;
    public ZoneSafeArea? SafeArea { get; set; }

    public long DeathExpLoss { get; set; }

    public ushort MoveOldWillX { get; set; }
    public ushort MoveOldWillZ { get; set; }
    public ushort MoveOldWillY { get; set; }
    public short MoveOldSpeed { get; set; }
    public byte MoveOldEcho { get; set; }

    public InterestState Interest { get; }

    public MovementCheckState MoveCheck { get; } = new();

    public TravelState Travel { get; } = new();

    private short _hp;
    private bool _manaDrawn;
    private bool _deathHandled;
    private bool _revivalPending;

    // Derived stats
    public short MaxHp { get; set; }

    public short Hp
    {
        get => _hp;
        set
        {
            using var scope = _sync.EnterScope();
            _hp = value;
            if (value <= 0)
                return;

            _deathHandled = false;
            _revivalPending = false;
        }
    }

    public bool TryBeginDeath()
    {
        using var scope = _sync.EnterScope();
        if (_hp > 0 || _deathHandled)
            return false;

        _deathHandled = true;
        return true;
    }

    public bool TryClaimRevival()
    {
        using var scope = _sync.EnterScope();
        if (_hp > 0 || _revivalPending)
            return false;

        _revivalPending = true;
        return true;
    }

    public void ReleaseRevival()
    {
        using var scope = _sync.EnterScope();
        _revivalPending = false;
    }

    public DamageOutcome ApplyDamage(int amount)
    {
        using var scope = _sync.EnterScope();
        if (_hp <= 0 || amount <= 0 || Encased)
            return DamageOutcome.None;

        var scaled = amount * Math.Max(0, CombatOpenings.WholePercent + DamageTakenBonus - DamageTakenCut)
            / CombatOpenings.WholePercent;
        var dealt = Math.Min(DrawMana(Absorb(scaled)), (int)_hp);
        if (dealt >= _hp && TrySpendDeathWard() is { } kept)
        {
            var before = _hp;
            _hp = kept;
            return new DamageOutcome(Math.Max(0, before - kept), false);
        }

        _hp = (short)(_hp - dealt);
        return new DamageOutcome(dealt, _hp <= 0);
    }

    private int Absorb(int damage)
    {
        if (!Shielded || damage <= 0)
            return damage;

        foreach (var buff in ActiveBuffs.Values)
        {
            if (buff.BuffType != BuffType.AbsorbShield || buff.IsExpired)
                continue;

            var taken = Math.Min(buff.SpecialAmount, damage);
            buff.SpecialAmount -= taken;
            damage -= taken;
            if (buff.SpecialAmount <= 0)
            {
                buff.ExpireTicks = ActiveBuff.SpentTicks;
                Shielded = false;
            }

            break;
        }

        return damage;
    }

    private int DrawMana(int damage)
    {
        if (ManaAbsorbPct == 0 || damage <= 0 || Mp <= 0)
            return damage;

        var drawn = Math.Min(Mp, damage * ManaAbsorbPct / CombatOpenings.WholePercent);
        Mp = (short)(Mp - drawn);
        _manaDrawn = true;
        return damage - drawn;
    }

    public bool TakeManaDrawn()
    {
        using var scope = _sync.EnterScope();
        var drawn = _manaDrawn;
        _manaDrawn = false;
        return drawn;
    }

    private short? TrySpendDeathWard()
    {
        if (DeathWardPct == 0)
            return null;

        foreach (var buff in ActiveBuffs.Values)
        {
            if (buff.BuffType != BuffType.DeathWard || buff.IsExpired)
                continue;

            buff.ExpireTicks = ActiveBuff.SpentTicks;
            var kept = (short)Math.Max(1, MaxHp * DeathWardPct / CombatOpenings.WholePercent);
            DeathWardPct = 0;
            return kept;
        }

        return null;
    }

    public int Mended(int amount) => amount * Math.Max(0, (int)HealingTakenPct) / CombatOpenings.WholePercent;

    public void ClampHpToMax()
    {
        using var scope = _sync.EnterScope();
        if (_hp > MaxHp)
            _hp = MaxHp;
    }

    public int Heal(int amount)
    {
        using var scope = _sync.EnterScope();
        if (_hp <= 0 || amount <= 0)
            return 0;

        var healed = Math.Min(amount, MaxHp - _hp);
        if (healed <= 0)
            return 0;

        _hp = (short)(_hp + healed);
        return healed;
    }

    public short MaxMp { get; set; }
    public short Mp { get; set; }

    // Combat stats (recalculated by SetUserAbility)
    public DerivedStats Stats { get; set; } = new();

    // Base stats (needed for recalculation)
    public byte Strength { get; set; }
    public byte Stamina { get; set; }
    public byte Dexterity { get; set; }
    public byte Intelligence { get; set; }
    public byte Magic { get; set; }

    // Visual
    public bool IsHidingHelmet { get; set; }
    public InvisibilityType Invisibility { get; set; }
    public bool IsInvisible => Invisibility != InvisibilityType.None;
    public short SightRadius { get; set; }
    public bool IsInfiltrating => Invisibility == InvisibilityType.Infiltration;
    public short TransformId { get; set; } // 0=none, NPC model ID when transformed
    public bool IsTransformed => TransformId > 0;

    // Clan/Knights
    public short KnightsId { get; set; }
    public int KnightsPoints { get; set; }
    public byte KnightsFame { get; set; } // 1=chief, 2=vicechief, 5=trainee
    public string KnightsName { get; set; } = string.Empty;
    public byte Fame { get; set; } // authority/fame level (captain, etc.)

    // Premium
    public const byte AccountStatusNone = 0;
    public const byte AccountStatusPremium = 1;

    public byte AccountStatus { get; set; } // 0=none, 1=premium, 2=PC room
    public DateTime? PremiumExpiry { get; set; }
    public byte PremiumService { get; set; }

    public short PremiumTime => Account.RemainingHoursUntil(PremiumExpiry);
    public byte PremiumType => PremiumTime > 0 ? PremiumService : (byte)0;

    public void ExtendPremium(byte premiumType, TimeSpan duration, DateTime now)
    {
        var standing = PremiumService == premiumType && PremiumExpiry > now ? PremiumExpiry!.Value : now;
        PremiumService = premiumType;
        PremiumExpiry = standing + duration;
        AccountStatus = AccountStatusPremium;
    }

    public const byte DrakiStageMin = 1;
    public const byte DrakiStageMax = 5;
    public const byte DrakiSubStageMin = 1;
    public const byte DrakiSubStageMax = 8;

    public DateTime? GenieExpiry { get; set; }

    public short GenieHours => Character.RemainingGenieHours(GenieExpiry);

    public ushort GenieMinutes => Character.RemainingGenieMinutes(GenieExpiry);

    public bool GenieActive { get; set; }

    public byte[] GenieOptions { get; set; } = [];

    public byte DrakiStage { get; set; }
    public byte DrakiSubStage { get; set; }

    // Party BBS
    public bool SeekingParty { get; set; }
    public string PartyBbsMessage { get; set; } = string.Empty;
    public short WantedClass { get; set; }

    public bool IsMining { get; set; }
    public bool IsFishing { get; set; }
    public DateTime LastGatherAttempt { get; set; }
    public DateTime LastPieceExchangeTime { get; set; } = DateTime.MinValue;
    public bool IsGathering => IsMining || IsFishing;

    // Pet companion
    public PetState? Pet { get; set; }
    public DateTime LastPetSatisfactionDecay { get; set; }

    public int[] DailyOps { get; } = new int[UserDailyOp.Count];

    public int AttendanceDays { get; set; }
    public int AttendanceClaimedDays { get; set; }
    public byte AttendanceClaimedBonus { get; set; }
    public DateTime? AttendanceCheckedOn { get; set; }

    // Rebirth (WIZ_REBIRTH 0xD3). Snapshot stats stored at rebirth time.
    public short RebirthLevel { get; set; }
    public byte RebStr { get; set; }
    public byte RebSta { get; set; }
    public byte RebDex { get; set; }
    public byte RebIntel { get; set; }
    public byte RebMagic { get; set; }

    // Party
    public int PartyIndex { get; set; } = -1;
    public bool IsInParty => PartyIndex >= 0;
    public bool IsPartyLeader { get; set; }

    // 850ms cooldown shared by PARTY_TARGET_NUMBER (0x1F) and PARTY_ALERT (0x20).
    public DateTime LastPartySignalTime { get; set; } = DateTime.MinValue;

    // Private chat
    public int PrivateChatUser { get; set; } = -1;
    public bool BlockPrivateChat { get; set; }
    public bool IsMuted { get; set; }
    public long LastChatTicks { get; set; }

    // Trade state (exchange, merchant, challenge)
    public TradeState Trade { get; } = new();

    // PvP Rival system
    public const int NoRival = -1;
    public int RivalId { get; set; } = NoRival;  // CharacterId of rival (-1 if none)
    public DateTime RivalExpiryTime { get; set; }
    public byte AngerGauge { get; set; } // 0-5 (5 = max)
    public bool HasRival => RivalId != NoRival;
    public bool HasFullAngerGauge => AngerGauge >= 5;

    // Active buffs: magicId -> ActiveBuff
    public ConcurrentDictionary<int, ActiveBuff> ActiveBuffs { get; } = new();
    public ConcurrentDictionary<int, ActiveOverTimeEffect> ActiveOverTimeEffects { get; } = new();
    public CombatActionState CombatActions { get; } = new();

    public ConcurrentDictionary<int, long> SkillCooldowns { get; } = new();
    public int CastingSkillId { get; set; }
    public DateTimeOffset ShieldToggledAt { get; set; }
    public bool ShieldRaised { get; set; }
    public HandSlots Hands { get; private set; } = HandSlots.Retail;
    public StyleReport ReportedStyle { get; set; }
    public long CastReadyTicks { get; set; }
    public long CastCommitTicks { get; set; }
    public long CastExpireTicks { get; set; }
    public ConcurrentDictionary<int, long> AcceptedCasts { get; } = new();
    public ConcurrentDictionary<int, PendingVolley> PendingArrowHits { get; } = new();
    public long SkillBurstTicks { get; set; }
    public long LastPotionTicks { get; set; }

    // Buff type-specific state flags (recalculated from ActiveBuffs)
    public bool IsBlinded { get; set; }
    public bool BlockCurses { get; set; }
    public bool ReflectCurses { get; set; }
    public bool InstantCast { get; set; }
    public bool CanUseSkills { get; set; } = true;
    public bool IsStunned { get; set; }
    public Dictionary<BuffType, long> CrowdControlImmuneUntil { get; } = new();
    public bool CanUsePotions { get; set; } = true;
    public bool CanTeleport { get; set; } = true;
    public bool StealthProhibited { get; set; }
    public bool WeaponsDisabled { get; set; }
    public bool IsUndead { get; set; }
    public bool IsKaul { get; set; }
    public bool BlockPhysical { get; set; }
    public bool BlockMagic { get; set; }
    public bool MirrorDamage { get; set; }
    public byte MirrorDamageAmount { get; set; }
    public byte SpeedAmount { get; set; } = 100;
    public byte ManaAbsorbPct { get; set; }
    public bool Encased { get; set; }
    public byte MagicDamageReduction { get; set; } = 100;
    public byte ExpGainAmount { get; set; } = 100;
    public byte LoyaltyGainAmount { get; set; } = 100;
    public byte NoahGainAmount { get; set; } = 100;
    public byte PlayerAttackAmount { get; set; } = 100;
    public byte AttackAmount { get; set; } = 100;
    public short AttackSpeedAmount { get; set; } = 100;
    public short MagicAttackAmount { get; set; }
    public byte ReflectArmorType { get; set; }
    public byte MissChance { get; set; }
    public byte DamageTakenBonus { get; set; }
    public byte DamageTakenCut { get; set; }
    public short HealingTakenPct { get; set; } = CombatOpenings.WholePercent;
    public bool Shielded { get; set; }
    public byte DeathWardPct { get; set; }
    public CombatOpenings Openings { get; } = new();

    // Quest & NPC interaction state
    public QuestState Quest { get; } = new();
    public bool IsWarping { get; set; }          // True during zone change, prevents re-entry
    public byte KillerNpcType { get; set; }      // NpcType of NPC that killed this player (0 = PvP/alive)
    public bool IsSitting { get; set; }           // True when player is sitting (affects HP/MP regen rate)
    public bool InCombatStance { get; set; }

    // Skill point allocation: [0]=free, [1-4]=unused, [5]=cat1, [6]=cat2, [7]=cat3, [8]=master
    public byte[] SkillPoints { get; } = new byte[9];

    // Skill bar data (saved/loaded as binary blob)
    public byte[] SkillData { get; set; } = [];

    // Inventory: 73 slots (14 equipped + 28 inventory + 5 cospre + 2 bag slots + 24 bag items)
    public ItemSlot[] Inventory { get; } = new ItemSlot[InventoryConstants.InventoryTotal];

    // Warehouse: 192 slots
    public const int WarehouseMax = 192;
    public ItemSlot[] Warehouse { get; } = new ItemSlot[WarehouseMax];
    public int WarehouseMoney { get; set; }

    // VIP warehouse: 48 slots (account-scoped premium vault).
    public const int VipWarehouseMax = 48;
    public ItemSlot[] VipWarehouse { get; } = new ItemSlot[VipWarehouseMax];
    public DateTime VipVaultExpiry { get; set; }

    public string VipPassword { get; set; } = string.Empty;

    public DateTimeOffset VipUnlockedUntil { get; set; }

    public int VipPinFailures { get; set; }

    public string SealCode { get; set; } = string.Empty;

    // Region tracking
    public int RegionX { get; set; } = -1;
    public int RegionZ { get; set; } = -1;
    public long RegisteredRegionKey { get; set; } = RegionManager.NoRegionKey;

    public short GetPosX => (short)(X * 10);
    public short GetPosZ => (short)(Z * 10);
    public short GetPosY => (short)(Y * 10);

    public int NewRegionX => (int)(X / RegionManager.RegionSize);
    public int NewRegionZ => (int)(Z / RegionManager.RegionSize);

    public UserSession(IClient client, int characterId, int accountId)
    {
        Client = client;
        CharacterId = characterId;
        AccountId = accountId;
        Interest = new InterestState(this);

        for (int i = 0; i < Inventory.Length; i++)
            Inventory[i] = new ItemSlot();
        for (int i = 0; i < Warehouse.Length; i++)
            Warehouse[i] = new ItemSlot();
        for (int i = 0; i < VipWarehouse.Length; i++)
            VipWarehouse[i] = new ItemSlot();
    }

    public void RecalculateStats(CoefficientData coefficient, IGameDataService gameData)
    {
        Hands = HandLayout.Resolve(Inventory, ShieldRaised, gameData);
        Stats = AbilityCalculator.Calculate(
            Level, Strength, Stamina, Dexterity, Intelligence,
            Class, coefficient, HandLayout.ForStats(Inventory, Hands), gameData, SkillPoints, TitleBonuses(gameData),
            new RebirthBonus(RebStr, RebSta, RebDex, RebIntel, RebMagic),
            UserSessionMagicState.BuffStats(this),
            Magic);
        UserSessionMagicState.ApplyBuffBonuses(this, gameData, coefficient);
        MaxHp = Stats.MaxHp;
        MaxMp = Stats.MaxMp;
    }

    public byte GetStat(StatType stat) => stat switch
    {
        StatType.Strength => Strength,
        StatType.Stamina => Stamina,
        StatType.Dexterity => Dexterity,
        StatType.Intelligence => Intelligence,
        StatType.Magic => Magic,
        _ => 0,
    };

    public void ApplyBaseStats()
    {
        var baseStats = ProgressionTable.BaseStatsForClass(Class);
        Strength = baseStats.Strength;
        Stamina = baseStats.Stamina;
        Dexterity = baseStats.Dexterity;
        Intelligence = baseStats.Intelligence;
        Magic = baseStats.Magic;
    }

    public void ResetMasteryPoints()
    {
        SkillPoints[ProgressionTable.MasteryPoolSlot] = ProgressionTable.MasteryPointsForLevel(Level);
        for (var index = ProgressionTable.MasteryPoolSlot + 1; index < ProgressionTable.MasterySlotCount; index++)
            SkillPoints[index] = 0;
    }

    public void RecalculateStatsWithBuffs(IGameDataService gameData)
    {
        var coefficient = gameData.GetCoefficient(Class);
        if (coefficient == null) return;
        RecalculateStats(coefficient, gameData);
    }

    public void LoadItems(byte[] data)
        => UserSessionBinaryState.LoadItems(Inventory, data);

    public byte[] SerializeItems() => UserSessionBinaryState.SerializeItems(Inventory);

    public void LoadWarehouse(byte[] data)
        => UserSessionBinaryState.LoadWarehouse(Warehouse, data);

    public byte[] SerializeWarehouse() => UserSessionBinaryState.SerializeWarehouse(Warehouse);

    public void LoadVipWarehouse(byte[] data)
        => UserSessionBinaryState.LoadWarehouse(VipWarehouse, data);

    public byte[] SerializeVipWarehouse() => UserSessionBinaryState.SerializeWarehouse(VipWarehouse);

    public AchievementState Achievements { get; } = new();

    public RewardState Rewards { get; } = new();

    public short DisplayTitleId { get; set; }

    private AchievementTitleData? _titleBonuses;

    public void InvalidateTitleBonuses() => _titleBonuses = null;

    public AchievementTitleData TitleBonuses(IGameDataService gameData)
    {
        if (_titleBonuses != null) return _titleBonuses;

        var totals = new AchievementTitleData();
        foreach (var (achievementId, entry) in Achievements.Entries)
        {
            if (entry.State != AchievementProgressState.Claimed) continue;
            if (!gameData.AchievementTable.TryGetValue(achievementId, out var definition)) continue;
            if (definition.TitleId == 0) continue;
            if (!gameData.AchievementTitleTable.TryGetValue(definition.TitleId, out var title)) continue;
            totals.Add(title);
        }

        return _titleBonuses = totals;
    }

    public byte[] SerializeQuestData() => UserSessionBinaryState.SerializeQuestData(
        Quest.QuestMap, Quest.QuestKillCountsMap, Quest.DailyCompletionDays);

    public void LoadQuestData(byte[] data)
    {
        UserSessionBinaryState.LoadQuestData(Quest.QuestMap, Quest.QuestKillCountsMap, data, Quest.DailyCompletionDays);
        Quest.SyncActiveQuestKillCounts();
    }

    public byte[] SerializeSavedMagic() => UserSessionMagicState.SerializeSavedMagic(this);

    public int DropVolatileMagic(IGameDataService gameData)
        => UserSessionMagicState.DropVolatileMagic(this, gameData);

    public void RebuildSpecialStates(IGameDataService gameData)
        => UserSessionMagicState.RebuildSpecialStates(this, gameData);

    public void LoadSavedMagic(byte[] data, IGameDataService gameData)
        => UserSessionMagicState.LoadSavedMagic(this, data, gameData);

    public ItemSlot GetEquippedItem(int slot)
    {
        if (slot < 0 || slot >= Inventory.Length)
            return new ItemSlot();
        return slot switch
        {
            InventoryConstants.RightHand => HandLayout.ItemAt(Inventory, Hands.Right),
            InventoryConstants.LeftHand => HandLayout.ItemAt(Inventory, Hands.Left),
            _ => Inventory[slot],
        };
    }

    public int FindSlotForItem(int itemId, IGameDataService gameData, ushort count = 1)
    {
        var itemData = gameData.GetItem(itemId);
        if (itemData == null) return -1;

        // Check for stackable items first
        if (itemData.Countable != 0)
        {
            for (int i = InventoryConstants.SlotMax; i < InventoryConstants.SlotMax + InventoryConstants.HaveMax; i++)
            {
                if (Inventory[i].ItemId == itemId && Inventory[i].Count + count <= 9999)
                    return i;
            }
        }

        // Find empty slot
        for (int i = InventoryConstants.SlotMax; i < InventoryConstants.SlotMax + InventoryConstants.HaveMax; i++)
        {
            if (Inventory[i].IsEmpty)
                return i;
        }

        return -1;
    }

    public IReadOnlyList<ExchangeItem> InitExchange(bool start)
    {
        var unreturned = new List<ExchangeItem>();
        foreach (var item in Trade.ExchangeItemList)
        {
            if (item.IsGold)
                Money = Coins.Credit(Money, item.Count);
            else if (!TryReturnEscrow(item))
                unreturned.Add(item);
        }
        Trade.ExchangeItemList.Clear();
        Trade.ExchangeOk = false;

        if (!start)
        {
            Trade.ExchangeUser = -1;
            Trade.AskedForExchange = false;
            Trade.ExchangeStarted = false;
        }

        return unreturned;
    }

    private bool TryReturnEscrow(ExchangeItem item)
    {
        var stack = item.Stack;
        var index = ItemTransfer.IsBagIndex(item.SrcPos) && ItemTransfer.CanPut(Inventory[item.SrcPos], stack, item.Stackable)
            ? item.SrcPos
            : ItemTransfer.FindBagSlot(Inventory, stack, item.Stackable);
        if (index != ItemTransfer.NoSlot)
        {
            ItemTransfer.Put(Inventory[index], stack);
            return true;
        }

        var vault = Array.FindIndex(Warehouse, slot => slot.IsEmpty);
        if (vault == ItemTransfer.NoSlot)
            return false;

        stack.WriteTo(Warehouse[vault]);
        return true;
    }

    public void CompleteExchange()
    {
        Trade.ExchangeItemList.Clear();
        Trade.ExchangeUser = -1;
        Trade.ExchangeOk = false;
        Trade.AskedForExchange = false;
        Trade.ExchangeStarted = false;
    }
}

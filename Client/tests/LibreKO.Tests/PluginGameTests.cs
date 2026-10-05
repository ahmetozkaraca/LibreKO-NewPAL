using System.Reflection;
using LibreKO.Domain;
using LibreKO.Network;
using LibreKO.Plugins;
using Xunit;

namespace LibreKO.Tests;

public class PluginGameTests
{
    public class Recorder : DispatchProxy
    {
        public readonly List<(string Name, object?[] Args)> Calls = new();
        public readonly Dictionary<string, object?> Returns = new();

        public static T Create<T>(out Recorder recorder) where T : class
        {
            var proxy = DispatchProxy.Create<T, Recorder>();
            recorder = (Recorder)(object)proxy;
            return proxy;
        }

        public bool Called(string name, params object?[] args) =>
            Calls.Any(c => c.Name == name && c.Args.SequenceEqual(args));

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            Calls.Add((method!.Name, args ?? Array.Empty<object?>()));
            if (Returns.TryGetValue(method.Name, out var value)) return value;
            return method.ReturnType.IsValueType && method.ReturnType != typeof(void)
                ? Activator.CreateInstance(method.ReturnType)
                : null;
        }
    }

    private sealed class Sources
    {
        public readonly Dictionary<Type, Recorder> Recorders = new();

        public T Make<T>() where T : class
        {
            var fake = Recorder.Create<T>(out var recorder);
            Recorders[typeof(T)] = recorder;
            return fake;
        }

        public Recorder Of<T>() => Recorders[typeof(T)];
    }

    private static (PluginGame Game, Sources Sources) Attached()
    {
        var game = new PluginGame();
        var s = new Sources();
        game.AttachServices(s.Make<IGameStatus>(), s.Make<IGameParty>(), s.Make<IGameTrade>(), s.Make<IGameShop>(),
            s.Make<IGameWarehouse>(), s.Make<IGameUpgrade>(), s.Make<IGameNpc>(), s.Make<IGameClans>());
        game.Attach(s.Make<IGameCharacter>(), s.Make<IGameInventory>(), s.Make<IGameTarget>(), s.Make<IGameWindows>(),
            s.Make<IGameChat>(), s.Make<IGameHotbar>(), s.Make<IGameMap>(), s.Make<IGameCommands>(), s.Make<IGameLog>(),
            s.Make<IGameQuests>(), s.Make<IGameSkills>());
        return (game, s);
    }

    [Fact]
    public void FeedsQueuedInOneFrameFlushOnceEach()
    {
        var deferred = new List<Action>();
        var raised = new List<GameFeed>();
        var queue = new FeedQueue(deferred.Add, raised.Add);

        queue.Queue(GameFeed.War);
        queue.Queue(GameFeed.War);
        queue.Queue(GameFeed.Character);
        Assert.Single(deferred);
        Assert.Empty(raised);

        deferred[0]();
        Assert.Equal(new[] { GameFeed.War, GameFeed.Character }, raised);
    }

    [Fact]
    public void AFlushedFeedCanBeQueuedAgain()
    {
        var deferred = new List<Action>();
        var raised = new List<GameFeed>();
        var queue = new FeedQueue(deferred.Add, raised.Add);

        queue.Queue(GameFeed.War);
        deferred[0]();
        queue.Queue(GameFeed.War);
        Assert.Equal(2, deferred.Count);
        deferred[1]();
        Assert.Equal(new[] { GameFeed.War, GameFeed.War }, raised);
    }

    [Fact]
    public void HpStateFollowsTheStrongestEffect()
    {
        var poison = (MagicType.DotHeal, 0, -10);
        var regen = (MagicType.DotHeal, 0, 10);
        var undead = (MagicType.Buff, BuffKind.Undead, 0);
        var plainBuff = (MagicType.Buff, BuffKind.Speed, -10);

        Assert.Equal(GameHpState.Normal, GameRules.HpState(Array.Empty<(int, int, int)>()));
        Assert.Equal(GameHpState.Normal, GameRules.HpState(new[] { plainBuff }));
        Assert.Equal(GameHpState.Lasting, GameRules.HpState(new[] { regen }));
        Assert.Equal(GameHpState.Poisoned, GameRules.HpState(new[] { regen, poison }));
        Assert.Equal(GameHpState.Undead, GameRules.HpState(new[] { poison, undead, regen }));
    }

    [Fact]
    public void EntityKindSeparatesPlayersNpcsMonstersAndBosses()
    {
        Assert.Equal(GameEntityKind.Player, GameRules.EntityKind(false, true, NpcTypes.Boss));
        Assert.Equal(GameEntityKind.Npc, GameRules.EntityKind(true, false, NpcTypes.Merchant));
        Assert.Equal(GameEntityKind.Monster, GameRules.EntityKind(true, true, NpcTypes.Monster));
        Assert.Equal(GameEntityKind.Boss, GameRules.EntityKind(true, true, NpcTypes.Boss));
    }

    [Fact]
    public void MapTrackerReportsOnlyRealChanges()
    {
        var tracker = new MapChangeTracker();
        Assert.True(tracker.PositionChanged(21, 100f, 200f, 90f));
        Assert.False(tracker.PositionChanged(21, 100f, 200f, 90f));
        Assert.True(tracker.PositionChanged(21, 100f, 200f, 91f));
        Assert.True(tracker.PositionChanged(22, 100f, 200f, 91f));

        var blip = new MiniMap.Blip(1f, 2f, Godot.Colors.Red, 3f, false);
        var moved = blip with { X = 5f };
        Assert.False(tracker.BlipsChanged(Array.Empty<MiniMap.Blip>()));
        Assert.True(tracker.BlipsChanged(new[] { blip }));
        Assert.False(tracker.BlipsChanged(new[] { blip }));
        Assert.True(tracker.BlipsChanged(new[] { moved }));
        Assert.True(tracker.BlipsChanged(new[] { moved, blip }));
        Assert.True(tracker.BlipsChanged(Array.Empty<MiniMap.Blip>()));
    }

    [Fact]
    public void EveryProxyFallsBackToDefaultsWithoutAGame()
    {
        var game = new PluginGame();
        Assert.False(game.Character.Sitting);
        Assert.Equal(GameHpState.Normal, game.Character.HpState);
        Assert.Equal(GameEntityKind.None, game.Target.Kind);
        Assert.Equal("", game.Target.ClanName);
        Assert.Empty(game.Chat.Lines);
        Assert.Equal(ChatChannel.General, game.Chat.Channel);
        Assert.Equal("", game.Chat.WhisperTarget);
        Assert.Equal(HotbarLayout.MaxBars, game.Hotbar.MaxBars);
        Assert.Empty(game.Map.Entities);
        Assert.Equal(GameWarState.None, game.Map.War);
        Assert.Equal("", game.Status.ClockText);
        Assert.False(game.Party.InParty);
        Assert.Empty(game.Party.Members);
        Assert.Equal(GameTradeState.None, game.Trade.State);
        Assert.Equal(IGameTrade.NoPartner, game.Trade.PartnerId);
        Assert.Equal(ShopCatalogue.PageSize, game.Shop.PageSize);
        Assert.Empty(game.Shop.Page(0));
        Assert.Equal(WarehouseView.Slots, game.Warehouse.Slots);
        Assert.True(game.Warehouse.At(3).IsEmpty);
        Assert.True(game.Upgrade.Result.IsEmpty);
        Assert.Empty(game.Upgrade.Sockets);
        Assert.Null(game.Npc.Quest);
        Assert.Empty(game.Npc.Options);

        game.Party.Invite("Someone");
        game.Trade.Cancel();
        game.Shop.Buy(1, 1);
        game.Warehouse.Deposit(14, 1, IGameWarehouse.AnySlot);
        game.Upgrade.Start();
        game.Npc.Select(0);
        game.Commands.Logout();
    }

    [Fact]
    public void ServicesForwardToTheGameUntilDetached()
    {
        var (game, sources) = Attached();
        sources.Of<IGameParty>().Returns["get_InParty"] = true;
        sources.Of<IGameTrade>().Returns["get_State"] = GameTradeState.Open;
        sources.Of<IGameShop>().Returns["get_Wallet"] = 1234L;

        Assert.True(game.Party.InParty);
        Assert.Equal(GameTradeState.Open, game.Trade.State);
        Assert.Equal(1234L, game.Shop.Wallet);

        game.Party.Kick(7);
        game.Trade.OfferItem(14, 3);
        game.Shop.Sell(15, 2);
        game.Warehouse.Withdraw(40, 5, IGameWarehouse.AnySlot);
        game.Upgrade.SetBench(GameAnvilBench.Accessory);
        game.Npc.ClaimQuest(GameNpcQuest.NoRewardOption);
        game.Status.ToggleMail();
        Assert.True(sources.Of<IGameParty>().Called("Kick", 7));
        Assert.True(sources.Of<IGameTrade>().Called("OfferItem", 14, 3));
        Assert.True(sources.Of<IGameShop>().Called("Sell", 15, 2));
        Assert.True(sources.Of<IGameWarehouse>().Called("Withdraw", 40, 5, IGameWarehouse.AnySlot));
        Assert.True(sources.Of<IGameUpgrade>().Called("SetBench", GameAnvilBench.Accessory));
        Assert.True(sources.Of<IGameNpc>().Called("ClaimQuest", GameNpcQuest.NoRewardOption));
        Assert.True(sources.Of<IGameStatus>().Called("ToggleMail"));

        game.Detach();
        Assert.False(game.Party.InParty);
        Assert.Equal(0L, game.Shop.Wallet);
        game.Party.Kick(8);
        Assert.False(sources.Of<IGameParty>().Called("Kick", 8));
    }

    [Fact]
    public void ExtendedMembersOfTheOriginalSourcesForward()
    {
        var (game, sources) = Attached();
        sources.Of<IGameCharacter>().Returns["get_Sitting"] = true;
        sources.Of<IGameCharacter>().Returns["get_HpState"] = GameHpState.Poisoned;
        sources.Of<IGameTarget>().Returns["get_Kind"] = GameEntityKind.Boss;
        sources.Of<IGameHotbar>().Returns["get_ExtraBars"] = 2;
        sources.Of<IGameChat>().Returns["get_WhisperTarget"] = "Friend";

        Assert.True(game.Character.Sitting);
        Assert.Equal(GameHpState.Poisoned, game.Character.HpState);
        Assert.Equal(GameEntityKind.Boss, game.Target.Kind);
        Assert.Equal(2, game.Hotbar.ExtraBars);
        Assert.Equal("Friend", game.Chat.WhisperTarget);

        game.Chat.SetChannel(ChatChannel.Party);
        game.Hotbar.SetLayout(true, 1);
        game.Hotbar.SetExtraBarPage(0, 3);
        game.Commands.OpenSettings();
        game.Commands.ShowExitMenu();
        game.Commands.Logout();
        game.Commands.ExitGame();
        Assert.True(sources.Of<IGameChat>().Called("SetChannel", ChatChannel.Party));
        Assert.True(sources.Of<IGameHotbar>().Called("SetLayout", true, 1));
        Assert.True(sources.Of<IGameHotbar>().Called("SetExtraBarPage", 0, 3));
        foreach (var command in new[] { "OpenSettings", "ShowExitMenu", "Logout", "ExitGame" })
            Assert.True(sources.Of<IGameCommands>().Called(command));
    }

    [Fact]
    public void EachFeedRaisesItsOwnEvent()
    {
        var (game, _) = Attached();
        var fired = new List<string>();
        game.Character.Changed += () => fired.Add("character");
        game.Status.Changed += () => fired.Add("status");
        game.Status.ClockChanged += () => fired.Add("clock");
        game.Map.WarChanged += () => fired.Add("war");
        game.Party.Changed += () => fired.Add("party");
        game.Trade.Changed += () => fired.Add("trade");
        game.Shop.Changed += () => fired.Add("shop");
        game.Warehouse.Changed += () => fired.Add("warehouse");
        game.Upgrade.Changed += () => fired.Add("upgrade");
        game.Npc.Changed += () => fired.Add("npc");
        game.Npc.NotificationsChanged += () => fired.Add("notifications");
        game.Clans.Changed += () => fired.Add("clans");

        foreach (var feed in Enum.GetValues<GameFeed>()) game.Raise(feed);

        Assert.Equal(new[]
        {
            "character", "status", "clock", "war", "party", "trade", "shop", "warehouse", "upgrade", "npc",
            "notifications", "clans",
        }, fired);
    }

    [Fact]
    public void AttachAnnouncesTheServicesOnce()
    {
        var game = new PluginGame();
        int clock = 0, npc = 0, channel = 0, notifications = 0, clans = 0;
        game.Status.ClockChanged += () => clock++;
        game.Npc.Changed += () => npc++;
        game.Chat.ChannelChanged += () => channel++;
        game.Npc.NotificationsChanged += () => notifications++;
        game.Clans.Changed += () => clans++;
        var s = new Sources();
        game.AttachServices(s.Make<IGameStatus>(), s.Make<IGameParty>(), s.Make<IGameTrade>(), s.Make<IGameShop>(),
            s.Make<IGameWarehouse>(), s.Make<IGameUpgrade>(), s.Make<IGameNpc>(), s.Make<IGameClans>());
        Assert.Equal(0, npc);
        game.Attach(s.Make<IGameCharacter>(), s.Make<IGameInventory>(), s.Make<IGameTarget>(), s.Make<IGameWindows>(),
            s.Make<IGameChat>(), s.Make<IGameHotbar>(), s.Make<IGameMap>(), s.Make<IGameCommands>(), s.Make<IGameLog>(),
            s.Make<IGameQuests>(), s.Make<IGameSkills>());
        Assert.Equal((1, 1, 1, 1, 1), (clock, npc, channel, notifications, clans));
    }

    [Fact]
    public void MapEventsSeparatePositionFromBlips()
    {
        var game = new PluginGame();
        int position = 0, blips = 0, changed = 0;
        game.Map.PositionChanged += () => position++;
        game.Map.BlipsChanged += () => blips++;
        game.Map.Changed += () => changed++;

        game.RaiseMap(false, false);
        Assert.Equal((0, 0, 0), (position, blips, changed));
        game.RaiseMap(true, false);
        Assert.Equal((1, 0, 1), (position, blips, changed));
        game.RaiseMap(false, true);
        Assert.Equal((1, 1, 2), (position, blips, changed));
        game.RaiseMap();
        Assert.Equal((2, 2, 3), (position, blips, changed));
    }

    [Fact]
    public void ChatLinesKeepTheirChannelAndTheOldTextEvent()
    {
        var game = new PluginGame();
        var text = new List<string>();
        var lines = new List<GameChatLine>();
        game.Chat.LineAdded += text.Add;
        game.Chat.ChatLineAdded += lines.Add;

        var line = new GameChatLine(ChatChannel.Party, "Ally", "[color=#5fd95f]Ally: hi[/color]");
        game.RaiseChatLine(line);

        Assert.Equal(new[] { line.BbCode }, text);
        Assert.Equal(new[] { line }, lines);
    }

    [Fact]
    public void StatusMessagesReachOnlyTheirService()
    {
        var game = new PluginGame();
        var shop = new List<(string, bool)>();
        var warehouse = new List<(string, bool)>();
        var upgrade = new List<(string, bool)>();
        game.Shop.Status += (t, b) => shop.Add((t, b));
        game.Warehouse.Status += (t, b) => warehouse.Add((t, b));
        game.Upgrade.Status += (t, b) => upgrade.Add((t, b));

        game.RaiseStatus(GameFeed.Warehouse, "Warehouse is full.", true);
        game.RaiseStatus(GameFeed.Upgrade, "All material sockets are full.", true);

        Assert.Empty(shop);
        Assert.Equal(new[] { ("Warehouse is full.", true) }, warehouse);
        Assert.Equal(new[] { ("All material sockets are full.", true) }, upgrade);
    }

    [Fact]
    public void SecondRoundMembersFallBackWithoutAGame()
    {
        var game = new PluginGame();
        Assert.Empty(game.Npc.Notifications);
        Assert.Equal(0, game.Npc.NotificationIndex);
        Assert.False(game.Npc.TalkToNearest());
        Assert.False(game.Upgrade.OpenNearestAnvil());
        Assert.Equal(0, game.Clans.MyClanId);
        var emblem = game.Clans.Emblem(42);
        Assert.Equal(GameClanEmblem.None(42), emblem);
        Assert.False(emblem.HasCape);

        game.Npc.AnswerNotification(1, 0);
        game.Npc.StepNotification(1);
        game.Npc.DismissNotifications();
        game.Inventory.ShowItemTooltip(110110001);
    }

    [Fact]
    public void SecondRoundMembersForwardToTheGame()
    {
        var (game, sources) = Attached();
        var notice = new GameQuestNotification(7, "Wolves", "Quest available", "Available", "Hunt [b]wolves[/b]",
            new[] { "Accept", "Decline" });
        sources.Of<IGameNpc>().Returns["get_Notifications"] = new[] { notice };
        sources.Of<IGameNpc>().Returns["TalkToNearest"] = true;
        sources.Of<IGameUpgrade>().Returns["OpenNearestAnvil"] = true;
        var emblem = new GameClanEmblem(15, 3, null, null, Godot.Colors.Red, 2, 4);
        sources.Of<IGameClans>().Returns["Emblem"] = emblem;
        sources.Of<IGameClans>().Returns["get_MyClanId"] = 15;

        Assert.Equal(new[] { notice }, game.Npc.Notifications);
        Assert.True(game.Npc.TalkToNearest("Smith"));
        Assert.True(game.Upgrade.OpenNearestAnvil());
        Assert.Equal(emblem, game.Clans.Emblem(15));
        Assert.Equal(15, game.Clans.MyClanId);

        game.Npc.AnswerNotification(7, 1);
        game.Npc.StepNotification(-1);
        game.Npc.DismissNotifications();
        game.Inventory.ShowItemTooltip(110110001, 3, 50);
        game.Inventory.ShowItemTooltip(389010000);
        Assert.True(sources.Of<IGameNpc>().Called("TalkToNearest", "Smith"));
        Assert.True(sources.Of<IGameNpc>().Called("AnswerNotification", 7, 1));
        Assert.True(sources.Of<IGameNpc>().Called("StepNotification", -1));
        Assert.True(sources.Of<IGameNpc>().Called("DismissNotifications"));
        Assert.True(sources.Of<IGameInventory>().Called("ShowItemTooltip", 110110001, 3, 50));
        Assert.True(sources.Of<IGameInventory>().Called("ShowItemTooltip", 389010000, 1,
            IGameInventory.DefaultDurability));
        Assert.True(sources.Of<IGameClans>().Called("Emblem", 15));
    }

    [Fact]
    public void NotificationStepsWrapAroundThePages()
    {
        Assert.Equal(0, GameRules.WrapStep(1, 0));
        Assert.Equal(1, GameRules.WrapStep(1, 3));
        Assert.Equal(2, GameRules.WrapStep(-1, 3));
        Assert.Equal(1, GameRules.WrapStep(-5, 3));
        Assert.Equal(0, GameRules.WrapStep(6, 3));
    }

    [Fact]
    public void TooltipValuesStayInsideTheSlotRange()
    {
        Assert.Equal((short)1, GameRules.TooltipCount(0));
        Assert.Equal((short)1, GameRules.TooltipCount(-4));
        Assert.Equal((short)25, GameRules.TooltipCount(25));
        Assert.Equal(short.MaxValue, GameRules.TooltipCount(int.MaxValue));
        Assert.Equal((short)0, GameRules.TooltipDurability(-9));
        Assert.Equal((short)800, GameRules.TooltipDurability(800));
        Assert.Equal(short.MaxValue, GameRules.TooltipDurability(100_000));
    }

    [Fact]
    public void TheCapeBookKeepsTheLatestCapePerClan()
    {
        var book = new ClanCapeBook();
        Assert.Null(book.Find(15));

        book.Record(15, new ClanCape(3, 10, 20, 30));
        book.Record(15, new ClanCape(4, 40, 50, 60));
        book.Record(0, new ClanCape(5, 1, 1, 1));

        Assert.Equal(new ClanCape(4, 40, 50, 60), book.Find(15));
        Assert.Null(book.Find(0));
        Assert.Null(book.Find(16));
    }
}

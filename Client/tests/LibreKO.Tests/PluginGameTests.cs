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

        game.Commands.Logout();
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
        game.Map.WarChanged += () => fired.Add("war");

        foreach (var feed in Enum.GetValues<GameFeed>()) game.Raise(feed);

        Assert.Equal(new[] { "character", "war" }, fired);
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
}

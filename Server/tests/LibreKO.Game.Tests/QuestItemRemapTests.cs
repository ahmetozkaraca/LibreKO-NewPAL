using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Scripting;
using LibreKO.Game.World;
using LibreKO.Quests;
using LibreKO.Quests.Localization;
using LibreKO.Quests.Runtime;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class QuestItemRemapTests
{
    private const int Sword = 120010000;
    private const int Ore = 399210000;
    private const int RetailSword = 120050000;
    private const int RetailOre = 399211000;
    private const int RetailTrinket = 390001000;
    private const int CollectCount = 3;

    private readonly IGameDataService _data = Substitute.For<IGameDataService>();
    private readonly TestItemRemap _remap = new(new Dictionary<int, int>
    {
        [RetailSword] = Sword,
        [RetailOre] = Ore,
        [RetailTrinket] = 0,
    });
    private readonly UserSession _session;
    private readonly QuestScriptContext _context;
    private readonly QuestScriptHost _host;

    public QuestItemRemapTests()
    {
        var sword = new ItemData { Num = Sword, Name = "Sword", Countable = 0 };
        var ore = new ItemData { Num = Ore, Name = "Ore", Countable = 1 };
        _data.ItemTable.Returns(new Dictionary<int, ItemData> { [Sword] = sword, [Ore] = ore });
        _data.GetItem(Sword).Returns(sword);
        _data.GetItem(Ore).Returns(ore);

        var sessions = new SessionManager();
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        _session = sessions.CreateSession(client, 1, 1);
        _session.Hp = 100;
        var logger = Substitute.For<ILogger<QuestScriptHost>>();
        _context = new QuestScriptContext(_session, null, _data, sessions, logger, 1);
        _host = new QuestScriptHost(_session, _context, QuestTranslations.Empty, logger, "remap.quest",
            itemRemap: _remap);
    }

    [Fact]
    public void AQuestNamingRemovedItemsStillCompiles()
    {
        var catalog = new GameDataQuestCatalog(_data, _remap);

        Compile($"Give 1 of {RetailSword}\n    Give 1 of {RetailTrinket}", catalog);

        catalog.ItemName(RetailSword).Should().Be("Sword");
        catalog.ItemName(RetailTrinket).Should().NotBeNull();
        catalog.ItemName(RetailOre + 1).Should().BeNull();
        catalog.ItemStacks(RetailOre).Should().BeTrue();
    }

    [Fact]
    public void AScriptCollectsAndGivesTheReplacements()
    {
        Hold(Ore, CollectCount);
        var program = Compile(
            $"If player has >= {CollectCount} of {RetailOre}\n"
            + $"        Take {CollectCount} of {RetailOre}\n"
            + $"        Give 1 of {RetailSword}\n"
            + $"        Give 1 of {RetailTrinket}\n"
            + "        Give 1 coins",
            new GameDataQuestCatalog(_data, _remap));

        program.TryGetEntry(QuestProgram.GreetingEvent, 0, out var entry).Should().BeTrue();
        new QuestInterpreter(program, _host).Run(entry).Failure.Should().BeNull();

        Held(Ore).Should().Be(0);
        Held(Sword).Should().Be(1);
        Held(RetailSword).Should().Be(0);
        _session.Money.Should().Be(1);
        _context.ActionFailed.Should().BeFalse();
    }

    [Fact]
    public void AQuestRewardTakesAndGivesTheReplacements()
    {
        Hold(Ore, CollectCount);
        var rewards = Rewards($"Take {CollectCount} of {RetailOre}\n    Give 1 of {RetailSword}\n    Give 1 of {RetailTrinket}");

        _host.ApplyReward(rewards.Transfers);

        _context.ActionFailed.Should().BeFalse();
        Held(Ore).Should().Be(0);
        Held(Sword).Should().Be(1);
    }

    [Fact]
    public void ARetiredItemCannotPayForAReward()
    {
        Hold(RetailTrinket, 1);
        var rewards = Rewards($"Take 1 of {RetailTrinket}\n    Give 1 of {RetailSword}");

        _host.ApplyReward(rewards.Transfers);

        _context.ActionFailed.Should().BeTrue();
        Held(Sword).Should().Be(0);
    }

    [Fact]
    public void TheQuestWindowShowsTheReplacementAndHidesRetiredRewards()
    {
        var rewards = Rewards($"Give 1 of {RetailSword}\n    Give 1 of {RetailTrinket}");
        var view = new QuestView(new QuestText(1, "Title", "Journal"), 0, QuestViewState.Available, null, [],
            rewards, DialogLine.None, []);

        _host.ShowQuestView(view);

        var sent = _context.QueuedPackets.Single().GetData();
        PacketBytes.ContainsInt(sent, Sword).Should().BeTrue();
        PacketBytes.ContainsInt(sent, RetailSword).Should().BeFalse();
        PacketBytes.ContainsInt(sent, RetailTrinket).Should().BeFalse();
    }

    private QuestProgram Compile(string body, GameDataQuestCatalog catalog)
    {
        var compilation = QuestCompilation.Create($"Bind Npc 100\nOn greeting\n    {body}\n", "remap.quest", catalog);
        compilation.Succeeded.Should().BeTrue(compilation.RenderDiagnostics());
        return compilation.Program;
    }

    private QuestRewards Rewards(string body)
    {
        var compilation = QuestCompilation.Create(
            $"Bind Npc 100\nQuest 1\nRewards\n    {body}\n", "remap.quest", new GameDataQuestCatalog(_data, _remap));
        compilation.Succeeded.Should().BeTrue(compilation.RenderDiagnostics());
        return compilation.Program.QuestRewards.Single();
    }

    private void Hold(int itemId, ushort count)
    {
        var slot = _session.Inventory[InventoryConstants.InventoryStart];
        slot.ItemId = itemId;
        slot.Count = count;
    }

    private int Held(int itemId) =>
        _session.Inventory.Where(slot => slot.ItemId == itemId).Sum(slot => slot.Count);
}

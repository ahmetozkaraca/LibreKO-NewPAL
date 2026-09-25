using FluentAssertions;
using LibreKO.Game.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Tests;

public class GameServerSettingsTests
{
    [Fact]
    public void TheDefaultSettingsPassValidation()
    {
        var read = () => Resolve(_ => { });

        read.Should().NotThrow();
    }

    [Fact]
    public void AnOutOfRangeAntiCheatValueIsRefusedAtStartup()
    {
        var read = () => Resolve(settings => settings.AntiCheat.KickScore = 0);

        read.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain(nameof(AntiCheatSettings.KickScore));
    }

    [Fact]
    public void AnOutOfRangeMovementValueIsRefusedAtStartup()
    {
        var read = () => Resolve(settings => settings.AntiCheat.Movement.SpeedTolerance = 0);

        read.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain(nameof(MovementCheckSettings.SpeedTolerance));
    }

    [Fact]
    public void AnOutOfRangeHandoverTimeoutIsRefusedAtStartup()
    {
        var read = () => Resolve(settings =>
            settings.Player.SessionHandoverTimeoutSeconds = PlayerSettings.MaxSessionHandoverTimeoutSeconds + 1);

        read.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain(nameof(PlayerSettings.SessionHandoverTimeoutSeconds));
    }

    [Fact]
    public void TheInterestDefaultsKeepRetailBroadcasting()
    {
        var interest = Resolve(_ => { }).Interest;

        interest.TieredMovement.Should().BeFalse();
        interest.BatchMovement.Should().BeFalse();
        interest.VisiblePlayerCap.Should().Be(InterestSettings.NoVisiblePlayerCap);
        interest.AnnouncedCapLimit.Should().Be(InterestSettings.NoVisiblePlayerCap);
        interest.BatchEffects.Should().BeFalse();
        interest.CastingDistance.Should().Be(0f);
        interest.NearRateHz.Should().Be(InterestSettings.EveryUpdateRate);
        interest.ClanRankBoost.Should().Be(1f);
        interest.EffectBytesPerSecond.Should().Be(InterestSettings.NoByteBudget);
        interest.DroppableQueueLimit.Should().Be(InterestSettings.NeverDrop);
        interest.ZoneDeathNoticesPerSecond.Should().Be(InterestSettings.UnlimitedNotices);
    }

    [Fact]
    public void AVisiblePlayerCapOfTwoThousandIsAccepted()
    {
        var interest = Resolve(settings =>
        {
            settings.Interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap;
            settings.Interest.AnnouncedCapLimit = InterestSettings.MaxVisiblePlayerCap;
        }).Interest;

        interest.VisiblePlayerCap.Should().Be(InterestSettings.MaxVisiblePlayerCap);
    }

    [Fact]
    public void AVisiblePlayerCapBeyondTheMaximumIsRefusedAtStartup()
    {
        var read = () => Resolve(settings => settings.Interest.VisiblePlayerCap = InterestSettings.MaxVisiblePlayerCap + 1);

        read.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain(nameof(InterestSettings.VisiblePlayerCap));
    }

    private static GameServerSettings Resolve(Action<GameServerSettings> configure)
    {
        var services = new ServiceCollection();
        services.AddOptions<GameServerSettings>()
            .Configure(settings =>
            {
                settings.BindPort = 1;
                configure(settings);
            })
            .ValidateDataAnnotations();

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<GameServerSettings>>().Value;
    }
}

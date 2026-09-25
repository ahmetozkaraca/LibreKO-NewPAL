using System.Globalization;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public sealed class PhantomCrowdCommands(
    PhantomCrowd crowd,
    IGameDataService gameData,
    IContentCatalogSource catalog,
    IOptions<GameServerSettings> settings)
{
    private const string Off = "off";
    private const string On = "on";
    private const string Skills = "skills";
    private const string Cast = "cast";
    private const string Rate = "rate";
    private const string Sync = "sync";
    private const string Hold = "hold";
    private const string Go = "go";
    private const string War = "war";
    private const string Status = "status";
    private const int ListedSkills = 8;

    private static readonly char[] IdSeparators = [',', ' '];

    private sealed record SkillChoice(string Name, IReadOnlyList<MagicData> Skills, string? Error);

    public async Task<IReadOnlyList<string>> RunAsync(UserSession session, string arg)
    {
        var words = arg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var verb = words.Length == 0 ? string.Empty : words[0].ToLowerInvariant();
        var rest = words.Length > 1 ? words[1] : string.Empty;
        switch (verb)
        {
            case Off:
                return [$"Dismissed {await crowd.DismissAllAsync()} phantom players."];
            case Skills:
                return rest.Length == 0 ? Describe(session) : ChooseSkills(session, rest);
            case Cast:
                return [QueueWave(session, rest)];
            case Rate:
                return [SetRate(rest)];
            case Sync when TryParseSwitch(rest, out var sync):
                crowd.SetSync(sync);
                return [sync
                    ? $"Synchronised casting on: every phantom casts together every {crowd.CastSeconds:0.##} s."
                    : "Synchronised casting off: phantoms cast at their own jittered times."];
            case Hold:
                crowd.Holding = true;
                return ["Automatic casting paused; phantoms keep walking. +crowd go resumes it."];
            case Go:
                crowd.Holding = false;
                return ["Automatic casting resumed."];
            case War when TryParseSwitch(rest, out var war):
                return [await SetWarAsync(session, war)];
            case Status:
                return [DescribeStatus()];
        }

        if (!int.TryParse(verb, out var count) || count <= 0)
            return [Usage()];

        var made = await crowd.SummonAsync(session, count);
        return [$"Summoned {made} phantom players ({crowd.Count} active)."];
    }

    private string Usage() =>
        $"Usage: +crowd <count> | off | skills [preset|ids] | cast <preset|ids> | rate <seconds> | sync on|off | hold | go"
        + $" | war on|off | status ({crowd.Count} active, {crowd.PacketsDelivered} packets delivered to them).";

    private IReadOnlyList<string> Describe(UserSession session)
    {
        var rotation = crowd.Rotation;
        var presets = Enum.GetValues<PhantomPreset>()
            .Select(preset => $"{PhantomSkills.NameOf(preset)} {crowd.PresetSkills(preset, session).Count}");
        return
        [
            $"Crowd skills: {rotation.Name}, {rotation.Skills.Count} skills: {List(rotation.Skills)}",
            $"Cast every {crowd.CastSeconds:0.##} s, sync {Switch(crowd.Synced)}, war {Switch(crowd.AtWar)}, "
                + $"{(crowd.Holding ? "holding" : "casting")}, {crowd.Count} phantoms.",
            $"Presets ({PhantomSkills.ProjectileAlias} = bolt): {string.Join(", ", presets)}.",
        ];
    }

    private IReadOnlyList<string> ChooseSkills(UserSession session, string spec)
    {
        var choice = Resolve(session, spec);
        if (choice.Error != null)
            return [choice.Error];

        var rotation = crowd.Use(choice.Name, choice.Skills);
        List<string> lines = [$"Crowd skills set to {rotation.Name}, {rotation.Skills.Count} skills{WeaponNote(rotation.Skills, session)}: {List(rotation.Skills)}"];
        if (HostileNote(rotation.Skills, session) is { } note)
            lines.Add(note);
        return lines;
    }

    private string QueueWave(UserSession session, string spec)
    {
        var choice = Resolve(session, spec);
        if (choice.Error != null)
            return choice.Error;

        var casters = crowd.QueueWave(choice.Skills);
        return casters == 0
            ? "No phantoms to cast; summon some with +crowd <count>."
            : $"Wave: {casters} phantoms cast {(choice.Name == PhantomCrowd.CustomRotation ? List(choice.Skills) : choice.Name)} together on the next tick{WeaponNote(choice.Skills, session)}.";
    }

    private string SetRate(string value)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || !double.IsFinite(seconds))
            return $"Usage: +crowd rate <seconds> ({PhantomSettings.MinCastSeconds}-{PhantomSettings.MaxCastSeconds}).";

        var applied = crowd.SetCastSeconds(seconds);
        return applied == seconds
            ? $"Phantoms cast every {applied:0.##} s."
            : $"Phantoms cast every {applied:0.##} s (the rate stays within {PhantomSettings.MinCastSeconds}-{PhantomSettings.MaxCastSeconds} s).";
    }

    private async Task<string> SetWarAsync(UserSession session, bool on)
    {
        var turned = await crowd.SetWarAsync(on);
        if (!on)
            return $"War off: {turned} phantoms returned to their own nation.";

        return BattleZoneManager.AllowsNationCombat(session.ZoneId)
            ? $"War on: {turned} phantoms joined the other nation; hostile skills now pick enemy phantoms."
            : $"War on: {turned} phantoms joined the other nation, but this zone has no nation combat, so single-target hostile skills are skipped.";
    }

    private string DescribeStatus()
    {
        var head = $"Crowd: {crowd.Count} active, {crowd.CastsSent} casts, {crowd.EffectsSeen} effects and {crowd.FailsSeen} refusals seen";
        return crowd.Status is { } status
            ? $"{head}; last {StatusWindow()}: {status.CastsPerSecond:F1} casts/s, per phantom {status.PacketsPerPhantom:F0} packets/s "
                + $"{status.KilobytesPerPhantom:F1} KB/s, server CPU {status.CpuPercent:F0}% of {status.Cores} cores, {status.Overflows} overflows."
            : $"{head}; rates appear after the first {StatusWindow()}.";
    }

    private SkillChoice Resolve(UserSession session, string spec)
    {
        if (PhantomSkills.TryParse(spec, out var preset))
        {
            var skills = crowd.PresetSkills(preset, session);
            return skills.Count == 0
                ? new SkillChoice(PhantomSkills.NameOf(preset), skills, $"The {PhantomSkills.NameOf(preset)} preset has no skills for this crowd.")
                : new SkillChoice(PhantomSkills.NameOf(preset), skills, null);
        }

        var tokens = spec.Split(IdSeparators, StringSplitOptions.RemoveEmptyEntries);
        List<MagicData> chosen = [];
        List<string> unknown = [];
        List<string> unusable = [];
        foreach (var token in tokens)
        {
            if (!int.TryParse(token, out var id) || gameData.GetMagic(id) is not { } skill)
                unknown.Add(token);
            else if (!PhantomSkills.IsShowable(skill, settings.Value.Player.AllowsClass))
                unusable.Add(token);
            else
                chosen.Add(skill);
        }

        if (unknown.Count == 0 && unusable.Count == 0 && chosen.Count > 0)
            return new SkillChoice(PhantomCrowd.CustomRotation, chosen, null);

        List<string> problems = [];
        if (unknown.Count > 0)
            problems.Add($"unknown preset or skill {string.Join(", ", unknown)}");
        if (unusable.Count > 0)
            problems.Add($"not castable by phantoms (needs an item, shows no effect or has no player target) {string.Join(", ", unusable)}");
        if (problems.Count == 0)
            problems.Add("no skill given");
        var presets = string.Join(", ", Enum.GetValues<PhantomPreset>().Select(PhantomSkills.NameOf));
        return new SkillChoice(PhantomCrowd.CustomRotation, [], $"Crowd skills unchanged: {string.Join("; ", problems)}. Presets: {presets}, or skill ids like 109560,109660.");
    }

    private string WeaponNote(IReadOnlyList<MagicData> skills, UserSession session)
    {
        var missing = skills.Count - crowd.Wieldable(skills, session);
        return missing == 0 ? string.Empty : $" ({missing} need a weapon the crowd does not hold and are skipped)";
    }

    private string? HostileNote(IReadOnlyList<MagicData> skills, UserSession session) =>
        skills.Any(skill => PhantomSkills.Aim(skill) == PhantomAim.Enemy)
        && (!crowd.AtWar || !BattleZoneManager.AllowsNationCombat(session.ZoneId))
            ? "Single-target hostile skills need +crowd war on in a zone with nation combat; until then phantoms skip them."
            : null;

    private string List(IReadOnlyList<MagicData> skills)
    {
        var listed = string.Join(", ", skills.Take(ListedSkills).Select(Label));
        return skills.Count > ListedSkills ? $"{listed} and {skills.Count - ListedSkills} more" : listed;
    }

    private string Label(MagicData skill)
    {
        var name = catalog.Current?.Skills.TryGetValue(skill.Id, out var entry) == true
            ? entry.Title ?? entry.Name
            : skill.EnName;
        return string.IsNullOrEmpty(name) ? skill.Id.ToString(CultureInfo.InvariantCulture) : $"{skill.Id} {name}";
    }

    private static bool TryParseSwitch(string value, out bool on)
    {
        on = value.Equals(On, StringComparison.OrdinalIgnoreCase);
        return on || value.Equals(Off, StringComparison.OrdinalIgnoreCase);
    }

    private static string Switch(bool on) => on ? On : Off;

    private static string StatusWindow() => $"{PhantomCrowd.StatusSeconds:0} s";
}

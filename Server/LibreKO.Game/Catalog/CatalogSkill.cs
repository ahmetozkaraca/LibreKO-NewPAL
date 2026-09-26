using LibreKO.Game.World;

namespace LibreKO.Game.Catalog;

public enum CatalogClass : byte
{
    All = 0,
    Warrior = 1,
    Rogue = 2,
    Mage = 3,
    Priest = 4,
}

public enum CatalogSkillPage : byte
{
    Basic = 0,
    Style = 1,
    Mastery = 2,
}

public enum CatalogCurseKind : byte
{
    Slow = 0,
    Stun = 1,
    Silence = 2,
    ArmorBreak = 3,
    Weaken = 4,
    Cripple = 5,
    Poison = 6,
    Mark = 7,
    Root = 8,
    Blind = 9,
}

public enum CatalogStance : byte
{
    Any = 0,
    Dagger = 1,
    Bow = 2,
    Shield = 3,
}

public enum CatalogSide : byte
{
    Any = 0,
    Left = 1,
    Right = 2,
}

public enum CatalogResist : byte
{
    None = 0,
    Cold = 1,
    Lightning = 2,
    Magic = 3,
}

public sealed record CatalogStrike(
    short Hit,
    short TrueDamage = 0);

public sealed record CatalogCurse(
    CatalogCurseKind Kind,
    short Duration,
    short Amount = 0,
    CatalogResist Resist = CatalogResist.None);

public sealed record CatalogBuff(
    byte BuffType,
    short Duration,
    short? Ac = null,
    short? AcPct = null,
    short? Attack = null,
    short? Str = null,
    short? Resist = null,
    short? Speed = null,
    short? AttackSpeed = null,
    bool Party = false,
    short? Dex = null,
    short? Evasion = null,
    short? Lifesteal = null,
    bool Parry = false,
    bool Riposte = false,
    string? Resets = null,
    bool Exposes = false);

public sealed record CatalogStealth(
    short Duration,
    bool Party = false,
    bool Vanish = false);

public sealed record CatalogSkill(
    int Id,
    CatalogClass Class,
    CatalogSkillPage Page,
    WeaponStyle Style,
    byte Requirement,
    string? Chain = null,
    string? Title = null,
    string? Description = null,
    short? Msp = null,
    short? Cooldown = null,
    CatalogBuff? Buff = null,
    CatalogStrike? Strike = null,
    CatalogCurse? Curse = null,
    int? Icon = null,
    CatalogSide Side = CatalogSide.Any,
    string? CooldownGroup = null,
    short? Dash = null,
    bool Cleanse = false,
    CatalogStance Stance = CatalogStance.Any,
    bool Finisher = false,
    short? Leap = null,
    CatalogStealth? Stealth = null,
    string? Name = null)
{
    public bool IsOpenTo(short classId) => Class switch
    {
        CatalogClass.All => true,
        CatalogClass.Warrior => ClassIdHelper.IsWarrior(classId),
        CatalogClass.Rogue => ClassIdHelper.IsRogue(classId),
        CatalogClass.Mage => ClassIdHelper.IsMage(classId),
        CatalogClass.Priest => ClassIdHelper.IsPriest(classId),
        _ => false,
    };

    public bool IsTuned =>
        Msp != null || Cooldown != null || Buff != null || Strike != null || Curse != null || Dash != null
        || Leap != null || Stealth != null;

    public bool Shoots => Strike != null && Stance == CatalogStance.Bow;

    public bool Steps => Dash != null && Curse == null;
}

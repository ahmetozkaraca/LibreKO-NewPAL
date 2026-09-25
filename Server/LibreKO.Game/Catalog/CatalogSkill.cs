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
    bool Party = false);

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
        Msp != null || Cooldown != null || Buff != null || Strike != null || Curse != null || Dash != null;
}

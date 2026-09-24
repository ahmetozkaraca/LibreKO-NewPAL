﻿using LibreKO.Game.World;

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

public sealed record CatalogBuff(
    byte BuffType,
    short Duration,
    short? Ac = null,
    short? AcPct = null,
    short? Attack = null,
    short? Str = null,
    short? Resist = null,
    short? Speed = null);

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
    CatalogBuff? Buff = null)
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

    public bool IsTuned => Msp != null || Cooldown != null || Buff != null;
}

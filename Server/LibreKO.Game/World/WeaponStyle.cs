namespace LibreKO.Game.World;

public enum WeaponStyle : byte
{
    None = 0,
    WarriorDefence = 1,
    WarriorAttack = 2,
    RogueAssassin = 3,
    RogueArcher = 4,
    MageFire = 5,
    MageIce = 6,
    PriestHealer = 7,
    PriestBattle = 8,
}

public static class WeaponStyles
{
    public static bool BelongsTo(this WeaponStyle style, short classId) => style switch
    {
        WeaponStyle.WarriorDefence or WeaponStyle.WarriorAttack => ClassIdHelper.IsWarrior(classId),
        WeaponStyle.RogueAssassin or WeaponStyle.RogueArcher => ClassIdHelper.IsRogue(classId),
        WeaponStyle.MageFire or WeaponStyle.MageIce => ClassIdHelper.IsMage(classId),
        WeaponStyle.PriestHealer or WeaponStyle.PriestBattle => ClassIdHelper.IsPriest(classId),
        _ => false,
    };
}

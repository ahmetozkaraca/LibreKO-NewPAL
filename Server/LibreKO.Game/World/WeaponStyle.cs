namespace LibreKO.Game.World;

public enum WeaponStyle : byte
{
    None = 0,
    WarriorDefence = 1,
    WarriorAttack = 2,
    RogueAssassin = 3,
    RogueUtility = 4,
    MageFire = 5,
    MageArcane = 6,
    PriestHealer = 7,
    PriestBattle = 8,
}

public enum StyleGate : byte
{
    Wielded = 0,
    Armed = 1,
    ShieldRaised = 2,
    Open = 3,
}

public readonly record struct StyleReport(WeaponStyle Active, byte Usable, CombatStance Stance);

public static class WeaponStyles
{
    public const int PerClass = 2;

    public static int SlotOf(this WeaponStyle style) =>
        style == WeaponStyle.None ? -1 : ((byte)style - 1) % PerClass;

    public static Catalog.CatalogClass ClassOf(this WeaponStyle style) => style switch
    {
        WeaponStyle.WarriorDefence or WeaponStyle.WarriorAttack => Catalog.CatalogClass.Warrior,
        WeaponStyle.RogueAssassin or WeaponStyle.RogueUtility => Catalog.CatalogClass.Rogue,
        WeaponStyle.MageFire or WeaponStyle.MageArcane => Catalog.CatalogClass.Mage,
        WeaponStyle.PriestHealer or WeaponStyle.PriestBattle => Catalog.CatalogClass.Priest,
        _ => Catalog.CatalogClass.All,
    };

    public static WeaponStyle StyleAt(short classId, int slot)
    {
        var first = ClassIdHelper.IsWarrior(classId) ? WeaponStyle.WarriorDefence
            : ClassIdHelper.IsRogue(classId) ? WeaponStyle.RogueAssassin
            : ClassIdHelper.IsMage(classId) ? WeaponStyle.MageFire
            : ClassIdHelper.IsPriest(classId) ? WeaponStyle.PriestHealer
            : WeaponStyle.None;
        return first == WeaponStyle.None || slot is < 0 or >= PerClass ? WeaponStyle.None : (WeaponStyle)((byte)first + slot);
    }

    public static StyleGate GateOf(this WeaponStyle style) => style switch
    {
        WeaponStyle.WarriorAttack or WeaponStyle.RogueAssassin or WeaponStyle.RogueUtility => StyleGate.Armed,
        WeaponStyle.WarriorDefence => StyleGate.ShieldRaised,
        WeaponStyle.MageFire or WeaponStyle.MageArcane or WeaponStyle.PriestHealer or WeaponStyle.PriestBattle
            => StyleGate.Open,
        _ => StyleGate.Wielded,
    };

    public static bool BelongsTo(this WeaponStyle style, short classId) => style switch
    {
        WeaponStyle.WarriorDefence or WeaponStyle.WarriorAttack => ClassIdHelper.IsWarrior(classId),
        WeaponStyle.RogueAssassin or WeaponStyle.RogueUtility => ClassIdHelper.IsRogue(classId),
        WeaponStyle.MageFire or WeaponStyle.MageArcane => ClassIdHelper.IsMage(classId),
        WeaponStyle.PriestHealer or WeaponStyle.PriestBattle => ClassIdHelper.IsPriest(classId),
        _ => false,
    };
}

namespace LibreKO.Domain;

public static class ItemMove
{
    public const byte InventoryToSlot = 1;
    public const byte SlotToInventory = 2;
    public const byte InventoryToInventory = 3;
    public const byte SlotToSlot = 4;
    public const byte InventoryToZone = 5;
    public const byte ZoneToInventory = 6;
    public const byte InventoryToCospre = 7;
    public const byte CospreToInventory = 8;
    public const byte InventoryToMagicBag = 9;
    public const byte MagicBagToInventory = 10;
    public const byte MagicBagToMagicBag = 11;
    public const byte InventoryToBagSlot = 12;
    public const byte BagSlotToInventory = 13;
    public const byte InventoryToShieldSlot = 14;
    public const byte ShieldSlotToInventory = 15;

    public const byte MoveRequest = 1;
    public const byte ArrangeRequest = 2;
    public const byte ToggleShieldRequest = 4;

    public const byte MoveCommand = 1;
    public const byte ArrangeCommand = 2;
    public const byte ShieldStanceCommand = 3;

    public const byte ShieldRaisedFlag = 1;
    public const int HandEntryBytes = 9;

    public static readonly int[] HandSlotOrder =
    {
        InventoryConstants.RightHand, InventoryConstants.LeftHand, InventoryConstants.ShieldSlot,
    };

    public enum ShieldStanceResult : byte
    {
        Refused = 0,
        Changed = 1,
        State = 2,
        CoolingDown = 3,
        Busy = 4,
        Disabled = 5,
    }

    public static string? ShieldStanceRefusal(ShieldStanceResult result) => result switch
    {
        ShieldStanceResult.Refused => "Put a shield in the shield slot first.",
        ShieldStanceResult.CoolingDown => "You cannot switch your shield again so soon.",
        ShieldStanceResult.Busy => "You cannot switch your shield right now.",
        ShieldStanceResult.Disabled => "Shields cannot be switched on this server.",
        _ => null,
    };

    public const byte None = 0;

    public enum Region { Equip, Grid, Cospre, BagSlot, MagicBag, Shield }

    public static Region RegionOf(int abs)
    {
        if (abs < InventoryConstants.InventoryStart) return Region.Equip;
        if (abs < InventoryConstants.CospreStart) return Region.Grid;
        if (InventoryConstants.IsShieldSlot(abs)) return Region.Shield;
        if (abs < InventoryConstants.BagSlotStart) return Region.Cospre;
        if (abs < InventoryConstants.MagicBagStart) return Region.BagSlot;
        return Region.MagicBag;
    }

    public static int PositionIn(Region region, int abs) => region switch
    {
        Region.Equip => abs,
        Region.Grid => abs - InventoryConstants.InventoryStart,
        Region.Cospre => abs - InventoryConstants.CospreStart,
        Region.BagSlot => abs - InventoryConstants.BagSlotStart,
        Region.Shield => abs - InventoryConstants.ShieldSlot,
        _ => abs - InventoryConstants.MagicBagStart,
    };

    public static byte DirectionFor(Region from, Region to) => (from, to) switch
    {
        (Region.Grid, Region.Equip) => InventoryToSlot,
        (Region.Equip, Region.Grid) => SlotToInventory,
        (Region.Grid, Region.Grid) => InventoryToInventory,
        (Region.Equip, Region.Equip) => SlotToSlot,
        (Region.Grid, Region.Cospre) => InventoryToCospre,
        (Region.Cospre, Region.Grid) => CospreToInventory,
        (Region.Grid, Region.BagSlot) => InventoryToBagSlot,
        (Region.BagSlot, Region.Grid) => BagSlotToInventory,
        (Region.Grid, Region.MagicBag) => InventoryToMagicBag,
        (Region.MagicBag, Region.Grid) => MagicBagToInventory,
        (Region.MagicBag, Region.MagicBag) => MagicBagToMagicBag,
        (Region.Grid, Region.Shield) => InventoryToShieldSlot,
        (Region.Shield, Region.Grid) => ShieldSlotToInventory,
        _ => None,
    };
}

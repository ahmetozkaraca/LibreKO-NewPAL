﻿using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol;

namespace LibreKO.Game.World;

public static class HandRules
{
    public static bool IsHandItem(ItemData item) => item.Slot <= ItemInventoryRuleService.ItemSlot2HLeftHand;

    public static bool FitsMain(ItemData item, ContentCatalog? catalog, short classId) =>
        IsHandItem(item) && !item.IsShield() && FitsClass(item, catalog, classId);

    public static bool FitsOffHand(ItemData item, ContentCatalog? catalog, short classId) =>
        item.Slot <= ItemInventoryRuleService.ItemSlot1HLeftHand
        && !item.IsShield()
        && catalog != null
        && catalog.StyleFor(item.Num, classId) != WeaponStyle.None;

    public static bool FitsShield(ItemData item) => item.IsShield();

    public static bool FitsClass(ItemData item, ContentCatalog? catalog, short classId) =>
        catalog == null
        || catalog.StyleOf(item.Num) == WeaponStyle.None
        || catalog.StyleFor(item.Num, classId) != WeaponStyle.None;
}

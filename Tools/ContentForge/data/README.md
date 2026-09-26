# Item and skill data

Every item and every skill in the game comes from sources in this folder. No retail row is used as a base, and
the server does not need a retail item or magic table at runtime. Run from the repo root:

    python Tools/ContentForge/data/build.py

The build is deterministic. It rewrites the files listed under Outputs. Commit them with the source change.

## What reads item and skill data

Server
- Seed: `JsonEntitySeed` reads `Seed/Data/*.json` into the database. `DataSeeder` keeps a keyed diff and
  `SeedFingerprint` skips files that have not changed. `Items.json`, `Magic.json` and `MagicType1..9.json` are snapshot
  seeds, so rows that are no longer in the file are deleted from an existing database.
- `GameDataService` loads the tables into memory. It passes items and magic through `IGameContentFilter` and item
  references in shops, drops, exchanges and rewards through `IItemRemap`.
- `CatalogContentFilter`
  - Loads the catalog (`Seed/Catalog`).
  - Keeps only catalog items.
  - Reshapes the magic rows of catalog skills from `Skills.json`.
  - Its load-time job is unchanged. With our tables it finds every row it reshapes and changes nothing, and
    `OriginalItemSkillSeedTests` proves this.
- Item fields the server uses:
  - Equip rules (`ItemInventoryRuleService`, `HandRules`): `Kind`, `Slot`, `Class`, `ReqLevel`, `ReqLevelMax`,
    `Req*`.
  - Stats (`AbilityCalculator`): `Damage`, `Ac`, `Weight`, the `*B` bonuses, the resistances, `Hitrate`,
    `Evasionrate`, and `Race` (100 or more marks a set).
  - Elemental staff damage (`MagicCombatHelper`): `FireDamage`, `IceDamage`.
  - Trade and repair (`ItemTradeService`): `BuyPrice`, `SellPrice` (the sale type), `Duration`.
  - Stacking: `Countable`.
  - Upgrades (`ItemUpgradeService`): `ItemType`, `ItemClass`, `Grade`, `UpgradeNotice`.
  - Reach (`CombatReach`): `Range`. Gathering tools (`MiningPacketCoordinator`): `Kind`.
- Magic fields the server uses:
  - `Type1`, `Type2`, `Moral`, `Range`, `Msp`, `CastTime`, `ReCastTime`, `ItemGroup`, `UseItem`, `SuccessRate`.
  - The type rows: MagicType1 strikes, 2 shots, 3 over time, heals and spells, 4 buffs and curses, 5 revive and
    cleanse, 7 provoke, 8 warps, 9 stealth and sight.
  - NPCs cast `NpcData.Magic1` (attack) and `Magic3` (heal) through `NpcAiMagicService`.
- Other item tables:
  - Upgrades: `ItemUpgradeRecipes` and `ItemUpgradeSettings`.
  - Sets: `SetItems`, keyed by race times 10000 plus the slot mask.
  - Shops: `SellingGroupItems`, keyed by `NpcData.SellingGroup`.
  - Drop pools: `MakeItemGroups`, used for `NpcItems` values below 100000000.
  - Gathering: `MiningFishingItems` and `MiningExchanges`.
  - Also `AttendanceRewards` and `PremiumItems`.

Client
- `ItemData` and `SkillData` load `Client/assets/original/data/items.json` and `skills.json` at runtime with
  `FileAccess`. The paths are in `GameDataFiles`.
- Presentation fields stay with the art pipeline. They are read from the old bake (`assets/items/items.json`,
  `assets/skills/skills.json`) when it is present:
  - item `icon`;
  - skill self, flying and target effects, animations and parts (`GameDataFiles.LegacySkillKeys`);
  - the UI text sections `_texts` and `_help`.
- The FX and icon agents replace these with their own override indexes. Our files never carry these keys, and a
  client test checks this.
- Every upgrade grade is its own item id with final stats. The name carries the `(+N)` suffix that the inventory
  parses. The tooltip shows the item's own stat and resistance bonuses.

## Sources

| File | Holds |
|---|---|
| `items_src.json` | every item id and its original name. Families list a base id or explicit ids for +0..+10. Also class, style, tier, slot, kind and role |
| `Server/LibreKO.Game/Seed/Catalog/Skills.json` | player skills: titles, descriptions and tuning. It is the runtime catalog and the source for the magic rows |
| `monster_skills.py` | the monster skill archetypes and tier curves |
| `build_items.py`, `build_skills.py` | the formulas below |
| `renames.json` | the rename table: old catalog name, which came from retail, and the original name. Kept for review |

The item ids stay as they were, so inventories in existing databases, the client meshes (keyed by id) and the
code constants keep working. `Seed/Catalog/Remap.json` still maps retired retail ids to catalog ids for old
inventories and for the retail tables that remain. It holds numbers only.

## Id ranges

| Range | Use |
|---|---|
| 101001-112826, 491353 | catalog player skills (unchanged ids) |
| 490000-490999 | item skills: potions 4900xx, buff scrolls 4901xx, travel 4902xx (the client treats 490000 and up as usable items) |
| 800000-800999 | monster skills, id = 800000 + tier * 100 + slot (`monster_skills.json`) |
| 1010-1066 | drop pools, group = 1000 + tier * 10 + category (`drop_groups.json`) |
| 1901xx | town selling groups (`shops.json`) |

## Formulas

Tiers and their levels: 1 (level 1), 2 (10), 3 (25), 4 (40), 5 (55), 6 (65). Tier also decides the upgrade class:
tiers 1-2 are common, 3-4 fine and 5-6 superior. The level gate is `ReqLevel`, the same as `CatalogTier`. There are
no stat requirements.

Weapons
- Damage = base[tier] × kind factor × (1 + 0.06 × plus) + plus. The base is 14, 24, 38, 56, 78, 104.

  | Kind | Damage factor | Delay | Reach (dm) |
  |---|---|---|---|
  | one-handed sword | 1.00 | 110 | 30 |
  | greatsword | 1.40 | 140 | 35 |
  | pike | 1.38 | 140 | 45 |
  | maul | 1.45 | 150 | 35 |
  | dagger | 0.80 | 95 | 25 |
  | bow | 1.25 | 130 | 200 + 10 × tier |
  | staff | 0.85 | 150 | 30 |
  | mace | 0.95 | 120 | 30 |

- Hands: swords and daggers fit either hand (slot 0), maces the main hand (1), two-handed weapons slot 3, bows the
  bow slot (4).
- The class attack stat is 0, 0, 2, 4, 6 or 10 by tier: strength for warriors, dexterity for rogues, magic power for
  mages, intelligence for priests. Mauls, which both warriors and priests use, give strength and intelligence.
- Staffs add element damage 6, 12 or 20 from tier 4. Fire staffs give fire, arcane staffs give ice.
- Bows add accuracy equal to tier - 1.
- Price = 1000, 8000, 40000, 160000, 550000 or 1600000 by tier, × the kind price factor, × (1 + 0.6 × plus).
- Durability = 2500 + 900 × tier.

Armour
- The total armour of a set is 20, 45, 80, 125, 175 or 240 by tier.
  - × the class factor: warrior 1.0, priest 0.85, rogue 0.75, mage 0.55.
  - × the piece share: chest 0.30, legs 0.25, head 0.17, hands 0.13, feet 0.15.
  - Plus gives +5% per step plus plus/2.
- Every element resistance is 0, 0, 1, 2, 4 or 6 per piece. Mages and priests have double magic resistance.
- Chest and legs from tier 4 give the class stat: stamina for warriors, dexterity for rogues, magic power and
  mana for mages, intelligence and mana for priests.
- Rogue pieces add evasion.
- Weight = class weight × piece weight × (1 + 0.12 × (tier - 1)).
- Price = 1500, 12000, 60000, 240000, 800000 or 2400000 by tier, × the piece share.
- Sets:
  - The pieces of tiers 2-6 share a race of 100 + class × 10 + tier.
  - Any 3 pieces give HP 40 × tier and resistances 2 × tier.
  - 4 pieces give HP 70 × tier, resistances 3 × tier and the class stat + tier.
  - All 5 give HP 110 × tier, resistances 5 × tier, the class stat + 2 × tier, armour 4 × tier and carry weight
    50 × tier.
  - Mages and priests also get MP of half the HP.
- Shields give armour 8, 14, 22, 32, 44 or 58 by tier and resistances from tier 3, for every class.

Accessories come in three grades (tiers 2, 4 and 5, power 1, 2 and 3), each in an attack role and a defence role:

| Slot | Attack role | Defence role |
|---|---|---|
| Earring | +2 × power to every attack stat | stamina and HP |
| Necklace | +2 × power to every attack stat, plus accuracy | resistance 10 × power |
| Ring | +2 × power to every attack stat | armour and HP |
| Belt | +2 × power to every attack stat, plus MP | stamina and MP |

Upgrades
- Recipes: every step +N to +N+1 of every family, for each tempering scroll allowed on its upgrade class. Common
  scrolls work on common gear, fine scrolls on common and fine gear, superior and blessed scrolls on all gear.
- The superior scroll only reaches +5.
- Success out of 10000 is 10000, 9000, 8000, 7000, 6000, 5000, 3500, 2500, 1500 or 800 by current grade.
  - Scroll bonus: fine +800, superior +1500, blessed +1000.
  - The Warding Charm adds another 1000.
- Coins are 1000, 2000, 4000, 8000, 15000, 30000, 60000, 120000, 250000 or 500000 by current grade, × 1, 3, 10
  or 20 by scroll.
- A failure destroys the item, as the server always did.
- The grade comes from the item's `Grade` field, so ids that do not end in their plus upgrade correctly.

Consumables
- Healing Draughts restore 120, 360, 900 or 1800 HP, and Mana Tonics 100, 300, 750 or 1500 MP (item skills
  4900xx, type 3).
- Stoneskin gives +60 armour, Keen Edge +10% attack and Vigor +800 max HP, each for 30 minutes (4901xx, type 4).
- The Homeward Scroll warps to the bind point after 3 seconds (490201, type 8).

The Premium store sells premium days, not an item. The Premium Pass (300080930) is the store icon item.
`PremiumItems.json` keeps only the store premium type (14): 5% more coins, 25% repair discount, 10% better sale
prices and 2% of lost experience restored.

## Skills

- Player skills are the catalog skills.
  - Every one has an original title and name, and the descriptions name the new titles.
  - The basic page gained texts: Quick Strike, Fleet Step, First Aid, Homeward Path.
  - The rows use the catalog's tuning, shaped exactly as `CatalogContentFilter` shapes them.
  - Fields the catalog does not tune have fixed values:

    | Field | Value |
    |---|---|
    | Range | melee 0, close spell 5, far spell 25, field 20, support 20, revive 10; curses by class: warrior 5, mage and priest 20, rogue arrows use the bow |
    | Msp | 5 + required level when the catalog gives none |
    | SuccessRate | 100 |
    | Casting | instant unless the catalog sets a cast |

  - A few untuned skills get their values from `EXTRA` in `build_skills.py`: Quick Strike, Fleet Step, First Aid,
    Homeward Path, Iron Challenge (provoke), Keen Sight and Pack Sight.
- `TargetEffect` and `FlyingEffect` on the server are per-skill presentation keys (1..N). The client does not use
  them as effect ids. They let the phantom crowd tell skills apart.
- Monster skills (`monster_skills.json`): 23 archetypes × 6 tiers.

  | Archetypes | Type |
  |---|---|
  | melee strikes | type 1 |
  | thrown and shot missiles | type 2 |
  | fire, cold, lightning, poison and magic bolts | type 3, flat damage |
  | curses: slow, weaken, armour break, stun, silence, root | type 4 |
  | a heal for `Magic3` | type 3 |
  | seven boss abilities | |

  Bolt damage is 45, 120, 260, 480, 800 or 1250 by tier, and heals 160-5200. Curses land 60-85% of the time.

## Outputs

- `Server/LibreKO.Game/Seed/Data/`:
  - item tables: `Items.json`, `ItemUpgradeRecipes.json`, `ItemUpgradeSettings.json`, `ItemUpgrades.json` (empty),
    `ItemOps.json` (empty), `SetItems.json`;
  - shops and drops: `SellingGroupItems.json`, `MakeItemGroups.json`;
  - gathering, rewards and premium: `MiningFishingItems.json`, `MiningExchanges.json`, `AttendanceRewards.json`,
    `PremiumItems.json`, `PremiumItemExps.json` (empty);
  - magic: `Magic.json`, `MagicType1.json` to `MagicType9.json`.
- `Server/LibreKO.Game/Seed/Catalog/Items/*.json` (ids, styles, tiers, names) and the names in `Skills.json`.
- `Client/assets/original/data/items.json`, `skills.json`.
- `shops.json`, `drop_groups.json`, `monster_skills.json` in this folder.

## Retail tables that remain

| Table | Used by | Why it stays |
|---|---|---|
| `ItemExchanges.json`, `ItemExchangeExps.json` | the retail quest scripts (`ScriptItemService`), the Chaotic Generator, `JsonQuestCatalog` | quest reward glue. Items resolve through `Remap.json` at load. They go when the quests are replaced |
| `Achievements.json`, `CollectionRace*.json`, `Lottery*.json`, `RewardPrizes.json`, `PusItems.json` | events, rewards, the old store list | event and reward content, not item data. Item ids resolve through the remap or drop out at load |
| `Npcs.json`, `NpcPositions.json`, `NpcItems.json`, `RewardQuest*.json`, `ZoneInfos.json`, `StartPositions.json`, `Homes.json` | NPC and world data | replaced on the NPC data branch |
| `Coefficients.json`, `LevelUp.json`, `ItemUpgradeProbabilities.json`, `KnightsCapes.json`, `KingSystem.json`, `SiegeWarfare.json`, `ServerResources.json`, `EventTriggers.json`, `GameEvents.json`, `MonsterSummons.json`, `QuestTitles.json`, `QuestLocations.json`, `AchievementTitles.json` | class math, progression, clan, king and war systems, texts | not item or skill data |

Removed: `Items.slot*.json` (the 440 MB item table) and `ItemExtensions.json`. The server never read
`ItemExtensions.json`.

# Third-party UI icons

The files in this directory are a deliberately curated subset. Do not copy additional icons into the
game without adding their source, author and license here.

## Game-icons.net equipment silhouettes

License: [Creative Commons Attribution 3.0](https://creativecommons.org/licenses/by/3.0/)

Source collection: [game-icons/icons](https://github.com/game-icons/icons)

The original black background path was removed from each SVG so the silhouette can be tinted over the
game UI. The white foreground path was otherwise retained.

| Local file | Original icon | Author |
|---|---|---|
| `game/helmet.svg` | `lorc/visored-helm.svg` | Lorc |
| `game/chest.svg` | `delapouite/chest-armor.svg` | Delapouite |
| `game/shoulder.svg` | `delapouite/shoulder-armor.svg` | Delapouite |
| `game/gloves.svg` | `delapouite/winter-gloves.svg` | Delapouite |
| `game/boots.svg` | `delapouite/metal-boot.svg` | Delapouite |
| `game/legs.svg` | `lucasms/trousers.svg` | Lucas M. S. |
| `game/belt.svg` | `lucasms/belt.svg` | Lucas M. S. |
| `game/necklace.svg` | `delapouite/emerald-necklace.svg` | Delapouite |
| `game/earrings.svg` | `delapouite/crystal-earrings.svg` | Delapouite |
| `game/ring.svg` | `delapouite/ring.svg` | Delapouite |
| `game/main-hand.svg` | `lorc/broadsword.svg` | Lorc |
| `game/off-hand.svg` | `sbed/shield.svg` | sbed |
| `game/off-hand-weapon.svg` | `lorc/plain-dagger.svg` | Lorc |

Icons made by Delapouite, Lorc, Lucas M. S. and sbed. Available on
[game-icons.net](https://game-icons.net/).

## Phosphor interface icons

Files: the `system/*.svg` files listed below, except `system/home.svg` and `system/bag.svg`

Source: [phosphor-icons/core](https://github.com/phosphor-icons/core), `assets`

License: MIT. Copyright © Phosphor Icons. The SVG `currentColor` fill was changed to white so Godot can
tint the imported texture consistently.

See `licenses/PHOSPHOR-MIT.txt` for the license text.

## Project-original icons

`system/home.svg` is an original house silhouette drawn for GKO on the Phosphor 256-unit grid and is
not derived from a third-party asset.

`system/bag.svg` is an original bag silhouette drawn for GKO on the same grid. It replaced Phosphor's
`backpack`, whose straps, buckle and pockets read as noise at HUD icon sizes.

`system/search.svg` is an original magnifier drawn for GKO on the Phosphor 256-unit grid so it sits
with the rest of the `system/` set; it is not copied from a third-party asset.

`system/gift.svg` is an original present silhouette drawn for GKO on the same grid -- lid, box and two
bow loops only. The ribbon channel every stock gift icon draws through the box vanishes at HUD icon
size, so it is left out.

`system/trophy.svg` is an original cup silhouette drawn for GKO on the same grid, for the achievement
window and its HUD button.

`system/envelope.svg` is an original envelope silhouette drawn for GKO on the same grid, for the mail
HUD button: a rounded body with the flap cut as a single V so it still reads at HUD icon size.

The character-sheet icon set is original, drawn for GKO on the same grid and tinted per stat at
runtime: `system/stat-str` (fist), `stat-hp` (heart), `stat-dex` (reticle), `stat-mp` (droplet),
`stat-int` (open book), `combat-attack` (upright sword), `combat-defence` (shield), and the six
resistances `res-fire`, `res-ice`, `res-lightning`, `res-magic`, `res-curse`, `res-poison`. Each is
drawn as a single filled silhouette so it survives being tinted and scaled to 20-22 px.

## Original skill icons

`skills/` is not third-party art: its icons were drawn for LibreKO and share the project license. The client falls back to this folder for a skill icon the baked assets do not have.

| Local file | Skill |
|---|---|
| `skills/900001.png` | Stroke |
| `skills/900002.png` | Sprint |
| `skills/900003.png` | Minor Healing |
| `skills/900004.png` | Gate |
| `skills/900005.png` | Cure |
| `skills/900101.png` | Ward |
| `skills/900102.png` | Ward+ |
| `skills/900201.png` | Leg Cutting |
| `skills/900202.png` | Exceed Break |
| `skills/900203.png` | Weaken |
| `skills/900204.png` | Shock Stun |
| `skills/900205.png` | Cripple |
| `skills/900206.png` | Scream |
| `skills/900207.png` | Binding |
| `skills/900208.png` | Charge |
| `skills/900301.png` | Slash |
| `skills/900302.png` | Slash+ |
| `skills/900303.png` | Shear |
| `skills/900304.png` | Shear+ |
| `skills/900305.png` | Sever |
| `skills/900306.png` | Sever+ |
| `skills/900307.png` | Hell Blade |
| `skills/900308.png` | Hell Blade+ |
| `skills/900401.png` | Might |
| `skills/900402.png` | Battle Cry |
| `skills/900403.png` | Berserker |
| `skills/900404.png` | Might+ |
| `skills/900405.png` | Wall Of Iron |
| `skills/900501.png` | Stab |
| `skills/900502.png` | Jab |
| `skills/900503.png` | Jab+ |
| `skills/900504.png` | Pierce |
| `skills/900505.png` | Thrust |
| `skills/900506.png` | Thrust+ |
| `skills/900507.png` | Cut |
| `skills/900508.png` | Spike |
| `skills/900509.png` | Bloody Beast |
| `skills/900510.png` | Critical Point |
| `skills/900601.png` | Shadow Step |
| `skills/900602.png` | Crippling Arrow |
| `skills/900603.png` | Poison Arrow |
| `skills/900604.png` | Shock Arrow |
| `skills/900605.png` | Hunter's Mark |
| `skills/900606.png` | Silencing Arrow |
| `skills/900607.png` | Pinning Shot |
| `skills/900608.png` | Blinding Strafe |
| `skills/900701.png` | Hide |
| `skills/900702.png` | Light Feet |
| `skills/900703.png` | Evade |
| `skills/900704.png` | Cat's Eyes |
| `skills/900705.png` | Parry |
| `skills/900706.png` | Blood Drain |
| `skills/900707.png` | Tumble |
| `skills/900708.png` | Light Feet+ |
| `skills/900709.png` | Stealth |
| `skills/900710.png` | Evade+ |
| `skills/900711.png` | Lupine Eyes |
| `skills/900712.png` | Parry+ |
| `skills/900713.png` | Vampiric Touch |
| `skills/900801.png` | Precision |
| `skills/900802.png` | Hunter's Instinct |
| `skills/900803.png` | Killing Intent |
| `skills/900804.png` | Precision+ |
| `skills/900805.png` | Vanish |
| `skills/901101.png` | Smite |
| `skills/901102.png` | Smite+ |
| `skills/901103.png` | Judgement |
| `skills/901104.png` | Judgement+ |
| `skills/901105.png` | Holy Strike |
| `skills/901106.png` | Holy Strike+ |
| `skills/901107.png` | Wrath |
| `skills/901108.png` | Wrath+ |
| `skills/901201.png` | Renew |
| `skills/901202.png` | Renew+ |
| `skills/901203.png` | Greater Renew |
| `skills/901204.png` | Greater Renew+ |
| `skills/901205.png` | Sanctuary |
| `skills/901206.png` | Sanctuary+ |
| `skills/901207.png` | Holy Ground |
| `skills/901208.png` | Prayer |
| `skills/901209.png` | Prayer+ |
| `skills/901210.png` | Resurrection |
| `skills/901211.png` | Resurrection+ |
| `skills/901301.png` | Vitality |
| `skills/901302.png` | Vitality+ |
| `skills/901303.png` | Group Vitality |
| `skills/901304.png` | Stone Skin |
| `skills/901305.png` | Stone Skin+ |
| `skills/901306.png` | Group Stone Skin |
| `skills/901307.png` | Ward of Faith |
| `skills/901308.png` | Ward of Faith+ |
| `skills/901309.png` | Group Ward |
| `skills/901401.png` | Frailty |
| `skills/901402.png` | Frailty+ |
| `skills/901403.png` | Sunder |
| `skills/901404.png` | Sunder+ |
| `skills/901405.png` | Hex |
| `skills/901406.png` | Hex+ |
| `skills/901407.png` | Weight of Sin |
| `skills/901408.png` | Vow of Silence |
| `skills/901501.png` | Divine Shield |
| `skills/901502.png` | Guardian Angel |
| `skills/901503.png` | Devotion |
| `skills/901504.png` | Salvation |
| `skills/901601.png` | Burn |
| `skills/901602.png` | Burn+ |
| `skills/901603.png` | Scorch |
| `skills/901604.png` | Spark |
| `skills/901605.png` | Spark+ |
| `skills/901606.png` | Thunderclap |
| `skills/901607.png` | Fire Blast |
| `skills/901608.png` | Fire Blast+ |
| `skills/901609.png` | Hellfire |
| `skills/901701.png` | Flame Bolt |
| `skills/901702.png` | Flame Bolt+ |
| `skills/901703.png` | Blazing Bolt |
| `skills/901704.png` | Fire Ball |
| `skills/901705.png` | Fire Spear |
| `skills/901706.png` | Fire Lance |
| `skills/901707.png` | Burning Ground |
| `skills/901708.png` | Inferno |
| `skills/901709.png` | Meteor Fall |
| `skills/901801.png` | Chill |
| `skills/901802.png` | Freeze |
| `skills/901803.png` | Dazzle |
| `skills/901804.png` | Counter Spell |
| `skills/901805.png` | Frost Field |
| `skills/901806.png` | Blizzard |
| `skills/901807.png` | Mind Fog |
| `skills/901808.png` | Frost Ring |
| `skills/901809.png` | Blink |
| `skills/901810.png` | Frozen Armor |
| `skills/901901.png` | Arcane Focus |
| `skills/901902.png` | Arcane Focus+ |
| `skills/901903.png` | Elemental Ward |
| `skills/901904.png` | Mana Shield |
| `skills/901905.png` | Instantly Magic |
| `skills/901906.png` | Ice Block |

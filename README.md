# GawdAwful's Attributes

[Vintage Story Mod DB](https://mods.vintagestory.at/gaattributes) · [GitHub release](https://github.com/Homie-Hills/Attributes/releases/tag/v0.1.2)

At full Strength, mining, chopping wood, digging, repeated building-block placement, and hand-grinding are 20% faster by default. Set `Bonuses.StrengthWorkSpeed` in `ModConfig/gaattributes.json` to adjust all five together. Tool durability loss per use is unchanged.

Vintage Story 1.22.8. Install the ZIP in the game's Mods directory. For multiplayer, install the same version on the server and on each client. Existing characters receive the configured starting points when they first enter the world with this mod installed.

Press **Ctrl+P** or run **/attributes** to view your points. **/attributes recipes** lists optional Intelligence requirements. An administrator with the `controlserver` privilege can use **/attributes set <attribute> <points>** to adjust their own character.

| Attribute | Training actions | Effects |
| --- | --- | --- |
| Strength | Land melee hits, mine, chop wood, dig, build, or grind at a hand-powered quern | More melee damage and faster mining, chopping, digging, repeat placement, and hand-grinding |
| Dexterity | Land projectile hits or travel on foot | More projectile damage, faster movement, and faster melee weapon repeat attacks |
| Constitution | Sprint on foot or survive an injury | More maximum health, slower hunger drain, more healing from medicine and recovery, and less environmental damage |
| Intelligence | Complete grid crafts, finish smithing, collect castings, place mechanical components, or run a quern you built | Higher powered quern throughput and optional grid recipe access |
| Survival | Hunt and butcher animals, forage, plant and harvest crops, fill troughs, milk animals, or travel on exposed natural terrain | More animal loot, forage, crops, and milk, faster travel on exposed natural ground, and slower thirst drain with Hydrate or Diedrate |

Tool durability is controlled by the game and any installed durability mods. The melee repeat bonus applies while holding attack on an entity with a dedicated melee weapon.

Strength boosts pickaxes and drills on stone, ore, and metal, axes on wood, and shovels on soil, gravel, sand, and snow. Hold right-click to place ordinary building blocks in succession. Hand-powered querns use the average work-speed bonus of the players currently turning the quern.

Powered querns use the builder's Intelligence at placement. A completed powered batch trains that builder when they are alive, nearby, and in Survival mode. Replacing the quern records the builder's current skill. Ordinary progress comes from actions performed in Survival mode. Hydrate or Diedrate integration uses its documented [thirst rate stat](https://github.com/Chronolegionnaire/HydrateOrDiedrate/wiki/Entity-Stats-%5BUnder-Rework!%5D).

## Configuration

The server creates `ModConfig/gaattributes.json` at first start. Single-player uses its local game configuration. Restart the world after editing the file.

Version 0.1.1 and later ignore the old precise toolwork XP and tool wear settings in existing configs. Saved attribute points carry over when you replace the old ZIP.

| Setting | Meaning |
| --- | --- |
| `MaximumPoints` | Cap for each attribute. Defaults to 100. |
| `StartingPoints` | Initial points for a character without saved attributes. Defaults to 0. |
| `GainRate` | Global experience multiplier. Defaults to 1. Set to 0 to freeze training. |
| `ExponentialCurve` | Experience cost per point scales as `exp(ExponentialCurve × points / MaximumPoints)`. Defaults to 2. Set to 0 for a constant cost. |
| `HungryBelowSatietyPercent` | Training is penalized below this percentage of maximum satiety. Defaults to 25. |
| `HungryGainLossPercent` | Percent of training experience lost below the hunger threshold. Defaults to 50. Set to 0 to disable the penalty. |
| `DeathPenalty` | A value below 1 takes that fraction of each attribute's current points. A value from 1 through 100 takes that percentage of the cap from each independently. Defaults to 0.10. |
| `EnableIntelligenceRecipeGates` | Enables the configured Intelligence requirements. Defaults to false. |
| `IntelligenceRecipes` | Maps grid recipe output codes or wildcard patterns to required points. If patterns overlap, the highest applicable requirement wins. Creative mode bypasses these gates. |
| `Experience` | Experience for each action before hunger and the gain rate. Movement entries are per block travelled. Set any entry to 0 to disable it. |
| `Bonuses` | Effects at the cap. A value of 0.25 means 25%. `MaxHealthPoints` is a flat health bonus. The effect scales linearly with points. |

In an existing config, add `"StrengthWorkSpeed": 0.20` inside the `"Bonuses"` object. If the setting is omitted, the default still applies. At half Strength, the default speeds up these actions by 10%. At full Strength, 12 seconds of work takes about 10 seconds. Each use costs the durability set by the game or your durability mod.

At 80 Strength out of 100, `DeathPenalty: 0.6` takes 48 points and leaves 32. `DeathPenalty: 60` takes 60 points and leaves 20. Points are floored at zero and fractions are retained.

### Bonus settings

Each key below goes inside `Bonuses`. Set a value to `0` to disable its effect. For slower hunger and thirst drain, use a positive reduction value.

| Attribute | Key | Default at cap | Effect |
| --- | --- | --- | --- |
| Strength | `MeleeDamage` | `0.25` | Damage dealt by melee hits |
| Strength | `StrengthWorkSpeed` | `0.20` | One work-rate bonus for mining, chopping wood, digging, repeated placement of building blocks, and hand-grinding |
| Dexterity | `RangedDamage` | `0.25` | Damage dealt by player-fired projectiles |
| Dexterity | `MovementSpeed` | `0.15` | Movement speed on foot |
| Dexterity | `WeaponAttackSpeed` | `0.25` | Held attack repeat rate while aiming a supported melee weapon at a living target |
| Constitution | `MaxHealthPoints` | `8` | Flat HP added to maximum health |
| Constitution | `HungerReduction` | `0.25` | Reduction in normal satiety drain |
| Constitution | `Healing` | `0.30` | Extra HP restored by healing items and natural regeneration |
| Constitution | `EnvironmentalDamageReduction` | `0.30` | Damage reduction against weather, falling, drowning, and damaging blocks |
| Intelligence | `PoweredQuernSpeed` | `0.35` | Powered grinding rate based on the builder's Intelligence at placement |
| Survival | `AnimalLoot` | `0.30` | Drop rate when harvesting eligible carcasses |
| Survival | `ForageYield` | `0.30` | Yield from forage that uses the vanilla forage drop stat |
| Survival | `CropYield` | `0.25` | Drop quantity from fully grown crops |
| Survival | `MilkYield` | `0.25` | Milk collected per milking |
| Survival | `WildernessMovementSpeed` | `0.08` | Extra movement speed on exposed soil, gravel, sand, snow, or ice |
| Survival | `ThirstReduction` | `0.25` | Reduction in thirst drain with Hydrate or Diedrate installed |

## Build from source

Run `.\BuildAttributes.ps1` in PowerShell 7 with the .NET SDK and the runtime required by Vintage Story installed. Use `-Game` to point to a different game installation. The ZIP is written to `dist`.

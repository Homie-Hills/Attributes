# GawdAwful's Attributes

[Vintage Story Mod DB](https://mods.vintagestory.at/gaattributes) · [GitHub release](https://github.com/Homie-Hills/Attributes/releases/tag/v0.1.1)

Install the ZIP in the game's Mods directory. For multiplayer, install the same version on the server and on each client. Existing characters receive the configured starting points when they first enter the world with this mod installed.

Press **Ctrl+P** or run **/attributes** to view your points. **/attributes recipes** lists optional Intelligence requirements. An administrator with the `controlserver` privilege can use **/attributes set <attribute> <points>** to adjust their own character.

| Attribute | Training actions | Effects |
| --- | --- | --- |
| Strength | Land melee hits, mine, chop wood, dig, build, or grind at a hand-powered quern | More melee damage |
| Dexterity | Land projectile hits or travel on foot | More projectile damage, faster movement, and faster melee weapon repeat attacks |
| Constitution | Sprint on foot or survive an injury | More maximum health, slower hunger drain, more healing from medicine and recovery, and less environmental damage |
| Intelligence | Complete grid crafts, finish smithing, collect castings, place mechanical components, or run a quern you built | Higher powered quern throughput and optional grid recipe access |
| Survival | Hunt and butcher animals, forage, plant and harvest crops, fill troughs, milk animals, or travel on exposed natural terrain | More animal loot, forage, crops, and milk, faster travel on exposed natural ground, and slower thirst drain with Hydrate or Diedrate |

Tool durability is controlled by the game and any installed durability mods. The melee repeat bonus applies while holding attack on an entity with a dedicated melee weapon.

Powered querns use the builder's Intelligence at placement. A completed powered batch trains that builder when they are alive, nearby, and in Survival mode. Replacing the quern records the builder's current skill. Ordinary progress comes from actions performed in Survival mode. Hydrate or Diedrate integration uses its documented [thirst rate stat](https://github.com/Chronolegionnaire/HydrateOrDiedrate/wiki/Entity-Stats-%5BUnder-Rework!%5D).

## Configuration

The server creates `ModConfig/gaattributes.json` at first start. Single-player uses its local game configuration. Restart the world after editing the file.

Version 0.1.1 ignores the old precise toolwork XP and tool wear settings in existing configs. Saved attribute points carry over when you replace the old ZIP.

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

At 80 Strength out of 100, `DeathPenalty: 0.6` takes 48 points and leaves 32. `DeathPenalty: 60` takes 60 points and leaves 20. Points are floored at zero and fractions are retained.

## Build from source

Run `.\BuildAttributes.ps1` in PowerShell 7 with the .NET SDK and the runtime required by Vintage Story installed. Use `-Game` to point to a different game installation. The ZIP is written to `dist`.

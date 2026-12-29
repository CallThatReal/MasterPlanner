# MasterPlanner

Master Planner is a read-only addon for Melvor Idle 2 that helps you plan mastery objectives, work out material requirements and estimate completion times using your character's current progress, inventory and bonuses.

Open the Mastery Guild and select **Plan** beside a supported objective.

## Mastery Support

MasterPlanner V0.4.10 directly supports 1,617 of 3,253 assigned mastery objectives in its verified Melvor Idle 2 0.11.8-alpha.1 baseline (49.71%). The Astrology next-minor-slot timer indirectly supports another 96, bringing combined support to 1,713 (52.66%).

- **Artisan skills:** Cooking, Crafting, Fletching, Smithing, Runecrafting, Beastcrafting and Herblore production objectives, plus Cooking, Smithing, Fletching, Crafting, Runecrafting, Beastcrafting and Herblore skill-level objectives.
- **Gathering skills:** Woodcutting, Mining, Fishing and Hunting activity objectives. Also supports Woodcutting, Mining and Fishing skill-level objectives, Mining Geode objectives and Woodcutting Stick objectives.
- **Firemaking:** 62 of 63 objectives, including completed burns, item rewards and all six skill-level objectives.
- **Gold-value objectives:** Supported artisan, gathering and Thieving activities, including automatic Mining, Smithing, Fishing and Cooking recommendations.
- **Thieving:** Ordinary targets, heists, rare-item acquisition and all six skill-level objectives. The clock beside Loot History opens Thieving Session for eligible NPCs, stalls and chests.
- **Astrology:** All six skill-level objectives and an estimate for the next minor slot in the native constellation panel.
- **Agility:** Course completions, Arena tokens, Marks, individual techniques and overall skill levels.
- **Equipment and toolbelt:** Exact-item acquisition, crafting, purchases, native upgrades, enemy drops and dungeon reward chest contents.

## Planning Features

- Native Plan buttons and completed-objective indicators in the Mastery Guild.
- Inventory-aware recursive production plans with shared resource and surplus accounting.
- Estimated completion times, preparation requirements, material shortages and applicable modifier calculations.
- Four material-budget options: Expected (95%), Conservative (99%), No Preservation, and No Preservation or Doubling.
- Recipe and acquisition source selection where supported. Automatic recommendations compare eligible ways to obtain missing materials, including recursive use of banked ingredients before acquiring the remaining shortage. Shop routes can show GP funding shortages alongside materials.
- Future planning for locked activities, with unmet prerequisites clearly displayed.
- Progression-aware Hunting, Agility, Woodcutting, Firemaking, Fishing, Cooking, Mining and Smithing forecasts. Firemaking, Cooking and Smithing level plans can show how far banked materials will take you. Hunting, Beastcrafting and Herblore level plans also show how far banked supplies can take you. Herblore can estimate Farming preparation for eight ordinary herbs using owned patches, watering and selected compost. Skill-level plans show expandable training stages and a consolidated Total Materials list. Hunting plans cover rare-species and collectable discoveries and can include preparation for traps and bait.
- Material availability indicators show whether stock covers the displayed requirement without relying on color. Expandable preparation branches show requirements and availability. Firemaking, Cooking and Smithing level plans show actual owned quantities when banked materials are excluded.
- Verified acquisition sources and drop probabilities for supported rare-item and equipment objectives.
- Independent planner selections for applicable recipes, activities, traps and bait.
- SMART Window Management provides automatically sized, draggable and resizable planner windows, with retained minimized planners and calculation status feedback. Restoring a minimized planner preserves its previous layout, selections and forecast.
- Manual refresh and conditional 30-second checks for changes affecting the active plan.
- Automatic consumable optimization across supported skills, comparing eligible potions, bait, tools, food and other consumables using equipped, banked and obtainable supplies.
- Preparation-inclusive recommendations account for partial consumable coverage, depletion, compatible combinations and shared supplies across supported acquisition routes.
- Skill-level forecasts account for qualifying preparation XP and can recommend activity changes as consumables run out.
- Agility level plans show expandable training stages. Arena Token plans recommend eligible Arenas and show whole-plan ticket budgets.
- Eligible Hunting dependencies compare trap preparation and hunting time. Complex forecasts reuse calculations to reduce repeated work and memory allocations.

## Estimate Limitations

Master Planner estimates completion times. Production material budgets target 95% or 99% completion confidence where supported. No Preservation budgets full input costs. No Preservation or Doubling also excludes output doubling for material budgeting. Random outcomes, changing modifiers and progression can affect actual results. Material confidence describes the estimated supplies needed and does not give a completion-time probability.

Combat acquisition, fixed upgrade transactions, manual shop transactions and Ranching are untimed. Farming timing applies to supported Herblore herb preparation. Preparation for shop item costs can still be included. Partial estimates identify known preparation and production time.

Thieving and Agility plans can estimate food consumption and identify applicable lethal-damage risks, but do not guarantee survival.

Consumable and route recommendations compare a bounded selection of supported alternatives. Recommendations are not guaranteed to be globally optimal. Finite consumable coverage, random rewards and preservation can affect actual results. Particularly complex forecasts may take longer to calculate.

Auroras are excluded from automatic consumable optimization. Consumable equipping and replenishment remain manual.

Some modifier interactions and acquisition routes remain unavailable where the necessary mechanics or effective statistics cannot be verified.

Unsupported mastery objectives do not receive Plan buttons. See [Estimation](docs/ESTIMATION.md) for calculation methods and skill-specific limitations.

## Gameplay Integrity

MasterPlanner reads game data and performs its own calculations. It does not modify saves, inventory, progression, gameplay selections or probabilities, and does not automate gameplay.

## Compatibility

| Component | Verified version |
|---|---|
| Melvor Idle 2 | 0.11.9-alpha.6 |
| Godot | 4.8 |
| Melvor Mod Loader | 0.3.2 or later for the current game version |
| Platform | Windows x64 |

MasterPlanner requires no other addon. Game or loader updates may require compatibility changes.

## Installation and Updates

MasterPlanner is packaged separately from the mod loader. Download the latest release from [GitHub Releases](https://github.com/CallThatReal/MasterPlanner/releases) or [Nexus Mods](https://www.nexusmods.com/melvoridle2/mods/88).

1. Install [Melvor Mod Loader](https://falorfrozen-cmd.github.io/MelvorModLoader/players/install) following its installation instructions.
2. Close the game.
3. Extract the MasterPlanner release ZIP into the game installation directory, preserving its folder structure.
4. Launch the game through Steam.

The package contains `mods/MasterPlanner/MasterPlanner.dll`, `mods/MasterPlanner/MasterPlanner.Core.dll` and both license files.

### Updating

1. Close Melvor Idle 2.
2. Download and extract the latest MasterPlanner ZIP.
3. Open the extracted MasterPlanner folder and copy the `mods` folder inside it.
4. In your Steam Library, right-click Melvor Idle 2 and select **Manage > Browse local files**.
5. Paste the `mods` folder into this directory.
6. If prompted, select **Replace the files in the destination**.
7. Launch the game.

Ensure no legacy Master Planner installation remains in the loader's mod directories. Do not remove the mod loader or any unrelated addons.

## Building from Source

Requires the .NET 10 SDK, a local Melvor Idle 2 installation and the compatible Melvor Mod Loader. Game and loader assemblies are resolved locally and are not included in the repository or release package. The reference paths can be configured through the MSBuild properties `GameDir`, `GameData` and `LoaderDir`.

Run these commands from the repository root in PowerShell:

| Command | Description |
|---|---|
| `.\scripts\build.cmd` | Build the solution in Release configuration. |
| `.\scripts\test.cmd` | Run automated tests; supports focused filters. |
| `.\scripts\package.cmd` | Create and verify the addon ZIP. |

See [Development](docs/DEVELOPMENT.md) for dependency paths and versioned builds.

## Acknowledgements

Master Planner was inspired by Ziboune's [MI2 Calculator](https://mi2.ziboune.com/#home), particularly its mastery planning tools. Thanks to Ziboune for the inspiration, mechanical references and encouragement during development.

Thanks to the [Melvor Mod Loader](https://github.com/falorfrozen-cmd/MelvorModLoader) project for enabling unofficial mod support.

## Licensing and Distribution

MasterPlanner is developed openly for the benefit of the Melvor Idle 2 community. Players and developers are encouraged to explore its source code, contribute improvements and build upon its foundations. Its open-source licensing is intended to preserve those freedoms for future maintainers and users.

MasterPlanner is an unofficial project and is not affiliated with the developers of Melvor Idle 2. Proprietary game assemblies and third-party loader binaries are not distributed with the addon.

Developed with AI-assisted implementation, human-directed requirements and architecture, and human acceptance testing. MasterPlanner is licensed under the GNU General Public License, version 3 or later (GPL-3.0-or-later). The game-facing addon includes a narrow linking exception for independently obtained Melvor Idle 2 and Melvor Mod Loader. MasterPlanner.Core remains under GPL-3.0-or-later without that exception. See [LICENSE](LICENSE) and [LICENSE-EXCEPTION](LICENSE-EXCEPTION) for the full licensing terms.

Copyright (C) 2026 MasterPlanner contributors.

Source code, build instructions and applicable license notices are available through the public MasterPlanner repository. Use the Git tag corresponding to your downloaded release to access its source version. The game and loader must be obtained separately under their own terms.

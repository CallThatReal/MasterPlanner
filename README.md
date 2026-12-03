# MasterPlanner

Master Planner is a read-only addon for Melvor Idle 2 that helps you plan mastery objectives, work out material requirements and estimate completion times using your character's current progress, inventory and bonuses.

Open the Mastery Guild and select **Plan** beside a supported objective.

## Mastery Support

V0.4 supports 1,512 of the game's 3,253 assigned mastery objectives.

- **Artisan skills:** Cooking, Crafting, Fletching, Smithing, Runecrafting, Beastcrafting and Herblore production objectives.
- **Gathering skills:** Woodcutting, Mining, Fishing and Hunting activity objectives.
- **Firemaking:** Completed burns and supported item rewards.
- **Gold-value objectives:** Supported artisan, gathering and Thieving activities.
- **Thieving:** Ordinary targets, heists and rare-item acquisition.
- **Agility:** Course completions, Arena tokens, Marks, individual techniques and overall skill levels.
- **Equipment and toolbelt:** Exact-item acquisition, crafting, purchases, native upgrades, enemy drops and dungeon reward chest contents.

## Planning Features

- Native Plan buttons and completed-objective indicators in the Mastery Guild.
- Inventory-aware recursive production plans with shared resource and surplus accounting.
- Estimated completion times, preparation requirements, material shortages and applicable modifier calculations.
- Optional No Preservation calculations throughout applicable production chains.
- Recipe and acquisition source selection, with automatic initial recommendations for supported objective families.
- Future planning for locked activities, with unmet prerequisites clearly displayed.
- Progression-aware Hunting and Agility forecasts.
- Verified acquisition sources and drop probabilities for supported rare-item and equipment objectives.
- Independent planner selections for applicable recipes, activities, traps and bait.
- Native-styled, draggable, resizable and minimizable planner windows.
- Manual refresh and conditional 30-second checks for changes affecting the active plan.

## Estimate Limitations

Master Planner provides expected estimates rather than guaranteed completion times or material requirements. Random outcomes, changing modifiers and progression can affect actual results.

Combat acquisition, fixed upgrade transactions, shop purchases and passive Farming and Ranching acquisition remain untimed. Partial duration estimates identify known preparation and production time.

Food consumption, survival and AFK safety are not estimated. Some modifier interactions and acquisition routes remain unavailable where the necessary mechanics or effective statistics cannot be verified.

Unsupported mastery objectives do not receive Plan buttons. Detailed calculation assumptions and skill-specific limitations are documented in `docs/`.

## Gameplay Integrity

MasterPlanner reads game data and performs its own calculations. It does not modify saves, inventory, progression, gameplay selections or probabilities, and does not automate gameplay.

## Compatibility

| Component | Verified version |
|---|---|
| Melvor Idle 2 | 0.11.8-alpha.1 (0.11.8.0 executable) |
| Melvor Mod Loader | 0.3.0, unmodified public release |
| Platform | Windows x64 |

MasterPlanner requires no other addon. Game or loader updates may require compatibility changes.

## Installation and Updates

MasterPlanner is packaged separately from the mod loader. Public downloads are not yet available.

1. Install [Melvor Mod Loader](https://falorfrozen-cmd.github.io/MelvorModLoader/players/install) following its installation instructions.
2. Close the game.
3. Extract the MasterPlanner release ZIP into the game installation directory, preserving its folder structure.
4. Launch the game through Steam.

The package contains `mods/MasterPlanner/MasterPlanner.dll`, `mods/MasterPlanner/MasterPlanner.Core.dll` and both license files.

When updating, close the game and replace both DLLs. Remove obsolete MasterPlanner DLLs and ensure no legacy Master Planner installation remains in the loader's mod directories. Preserve unrelated mods and applicable user settings.

## Building from Source

Requires the .NET 10 SDK, a local Melvor Idle 2 installation and the compatible Melvor Mod Loader. Game and loader assemblies are resolved locally and are not included in the repository or release package. The reference paths can be configured through the MSBuild properties `GameDir`, `GameData` and `LoaderDir`.

Run these commands from the repository root in PowerShell:

| Command | Description |
|---|---|
| `.\build.cmd` | Build the solution in Release configuration. |
| `.\test.cmd` | Run automated tests; supports focused filters. |
| `.\package.cmd` | Create and verify the addon ZIP. |

The V0.4 standalone migration passed all 225 automated tests. Release builds and representative in-game checks passed with the public loader, within the documented estimate limitations.

## Acknowledgements

Master Planner was inspired by Ziboune's [MI2 Calculator](https://mi2.ziboune.com/#home), particularly its mastery planning tools. Thanks to Ziboune for the inspiration, mechanical references and encouragement during development.

Thanks to the [Melvor Mod Loader](https://github.com/falorfrozen-cmd/MelvorModLoader) project for enabling unofficial mod support.

## Licensing and Distribution

MasterPlanner is developed openly for the benefit of the Melvor Idle 2 community. Players and developers are encouraged to explore its source code, contribute improvements and build upon its foundations. Its open-source licensing is intended to preserve those freedoms for future maintainers and users.

MasterPlanner is an unofficial project and is not affiliated with the developers of Melvor Idle 2. Proprietary game assemblies and third-party loader binaries are not distributed with the addon.

Developed with AI-assisted implementation, human-directed requirements and architecture, and human acceptance testing. MasterPlanner is licensed under the GNU General Public License, version 3 or later (GPL-3.0-or-later). The game-facing addon includes a narrow linking exception for independently obtained Melvor Idle 2 and Melvor Mod Loader. MasterPlanner.Core remains under GPL-3.0-or-later without that exception. See [LICENSE](LICENSE) and [LICENSE-EXCEPTION](LICENSE-EXCEPTION) for the full licensing terms.

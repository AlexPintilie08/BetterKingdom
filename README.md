# Better Kingdom 1.9.63

Standalone BepInEx 6 IL2CPP plugin for Kingdom Two Crowns. The Windows assembly targets .NET 6 and references BepInEx, Harmony, Unity and the game's generated IL2CPP interop assemblies. It has no compile-time dependency on another mod's DLL.

This repository contains source, tests and mod-owned artwork. It does not contain the game, BepInEx, generated interop assemblies, saves, active user configuration or third-party mod binaries.

## Feature status

| System | Current status |
|---|---|
| VillageHUD | Included in the Windows DLL. Pixel-text renderer, grouped currency, population, tools, workers, farms, army, wall and cliff information use bounded refreshes. Runtime layout is still subject to gameplay review. |
| DayClock | Guarded integrated clock renderer is included and config-gated. It waits for a playable kingdom and suppresses itself when the inspected original DayClock plugin is present. |
| AutoBanker | Included. Serial purchases use native Scythe/Hammer/Bow shops, with bank reserve and daily spending controls, outstanding-tool accounting, transaction IDs and wallet reconciliation. Source defaults are safe-off: Enabled=false, EnableAutomaticPurchases=false, OnePurchaseTestMode=true, BankReserve=200, DailySpendingCap=100. Current machine configuration differs from those defaults. |
| AutoBanker runtime evidence | The 2026-11-28 BepInEx log identifies v1.9.63 and contains 102 PURCHASE_CONFIRMED entries: 18 Scythes, 44 Hammers and 40 Bows. Every logged bank delta equals the listed price, every before/after player-wallet snapshot is unchanged, and transaction IDs are unique. Maximum logged same-day spending was 81 coins, under the configured 100-coin cap; no logged purchase violated the 200-coin reserve. This is evidence from the available session log, not a guarantee for every save or configuration. The final SmokeTest snapshot has one SMOKE-014 failure because no unassigned Peasants were available; purchases are correctly blocked in that state. |
| Compact Archer wall defense | Included and enabled by the current installation. The Harmony integration normalizes independent defensive Archer guard depth at the native assignment source and uses cached solid-wall geometry. Knight escorts, towers and other roles are filtered. Native shooting and projectile collision remain in control. Runtime summaries exist; convergence and combat quality are gameplay-dependent. |
| Smart Archer target selection | Source is included, but the feature defaults to disabled pending controlled gameplay validation. |
| SmartWorkers | Geographic distribution and commanded-job dispatch are included. Dispatch is experimental and respects native job state; do not treat planner presence as proof of optimal construction or repair in every situation. |
| Army / Knights | Native Army tuning hooks are included. Native Knight formation and commands are retained. The separate SmartKnightFormationPlanner source is not compiled into this DLL. |
| Enhanced Statues | Included behind a master gate and native campaign blessing checks. Archer precision, Farmer work time, Builder wall maximum HP and Builder repair time are configurable. The Archer values are native perfect-shot probability settings, not guaranteed hit rates. No custom Knight-statue tactical bonus is claimed. |
| Wall integrity/history | Included. The HUD reads native wall state and destruction history hooks; repair behavior remains native. Validate values and repair visibility in the target game. |
| Wallet and coin-bag visual | Included. Native wallet capacity can be set to 10,000; coin-bag scaling is applied only after distinct coin/gem prefab checks. Currency and save data are not rewritten. |
| Larger Camps | Included with configurable native camp capacity and interval. |
| FPS cap | Not included. Better Kingdom does not set Application.targetFrameRate or QualitySettings.vSyncCount and does not install an F10 cap handler. The opt-in profiler is diagnostic only. |
| Collector system | Collector AI, shop, bag, economy, NPC, graphics and persistence files remain in the source tree, but are excluded from the main project's explicit Compile list. The integrated shop and standalone prototype are not active features of this DLL. Collector recruitment, purchases, collection and Banker deposits are not provided by v1.9.63. |
| macOS | Experimental `macos-port` branch targets BepInEx 5 on the local Mono backend and builds against the installed game's managed assemblies. Runtime loading and gameplay are not yet validated. |

## Build requirements

For the in-progress macOS port and its verified local target, see [MACOS_PORT.md](MACOS_PORT.md). The Mac build references the local game's managed assemblies and staged BepInEx 5 files; it does not generate IL2CPP interop assemblies.

Use a Windows machine with the .NET SDK and a licensed Kingdom Two Crowns installation with BepInEx 6 IL2CPP installed. The game and BepInEx files are build references only and are intentionally not redistributed.

From this directory, set GameRoot to the local game installation and run:

    dotnet build .\BetterKingdom.Collectors.csproj -c Release -p:GameRoot="$GameRoot"
    dotnet run --project .\tests\BetterKingdom.Collectors.Rules.Tests.csproj -c Release -p:GameRoot="$GameRoot"

The rules test project is offline and does not launch the game. It cannot validate IL2CPP injection, Harmony behavior, visual layout or gameplay.

## Source and release artifact correspondence

The published source tree is version-labelled 1.9.63.0 and includes uncommitted changes that were present on local branch work/v1.9.56-npc-ai-repair. The installed and staged DLLs are byte-identical at SHA-256 2D03A94E98489C3FA4D29C8D22E07B2B64D5CDBB730DC30ED3EDAF9118122B24. An isolated Release build of the published source with .NET SDK 10.0.401 succeeds, but produces SHA-256 7B674DF881CE92AD4B7EA33A76BA099A46009E43D10E132CBE199EC52349B20C. Therefore the release DLL is not bit-for-bit reproducible from this source snapshot/toolchain run. The available files do not establish whether the difference is only build metadata or a code change; no source-to-binary equivalence claim is made.

## Installation and safety

Copy only BetterKingdom.dll into BepInEx/plugins for an existing compatible BepInEx 6 IL2CPP installation. Back up the current plugin and configuration first. Do not copy game assemblies or interop files from another installation. Remove the DLL to uninstall; user saves are untouched.

The repository does not currently include a LICENSE file. No separate open-source license is stated.

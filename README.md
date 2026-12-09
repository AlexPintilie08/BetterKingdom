# Better Kingdom 2.0.0-alpha.1

This alpha continues the v1.9.63 source baseline on the `macos-port` branch. Its release name remains `2.0.0-alpha.1`; BepInEx 5 metadata uses the valid `System.Version` value `2.0.0`. The local Steam installation has since updated to build `27257709` (game log version `2.5.2`, revision `25953`); see [MACOS_PORT.md](MACOS_PORT.md) for the current target and validation state.

Standalone BepInEx plugin for Kingdom Two Crowns. The Windows build targets BepInEx 6 IL2CPP and .NET 6; the experimental macOS alpha targets BepInEx 5 Mono and .NET Standard 2.1. Both use Harmony and have no compile-time dependency on another mod's DLL.

This repository contains source, tests and mod-owned artwork. It does not contain the game, BepInEx, generated interop assemblies, saves, active user configuration or third-party mod binaries.

## Feature status

| System | Current status |
|---|---|
| VillageHUD | Pixel-art text renderer shows coins, gems, bank balance, available villagers and tools, Farmers / plots, Builders / 100, Archers and Knight followers, plus AutoBuy and AutoDeposit states. Scene scans share a per-frame cache. Layout still needs in-game review. |
| DayClock | Guarded integrated clock renderer is included and config-gated. It waits for a playable kingdom and suppresses itself when the inspected original DayClock plugin is present. |
| AutoBanker | AutoBuy rotates among eligible Scythe, Hammer and Bow shops, skipping shops that are full, busy, unavailable or unaffordable. Farmers follow usable plots, Builders target 100, and Archer purchases use remaining unreserved Peasants without a numeric target. Each outstanding tool reserves one Peasant. Routine checks run every 0.5 seconds by default with a minimum of 0.1 seconds. Fully confirmed purchases schedule the next evaluation after 0.05 seconds. Native payments run serially and preserve the configurable 200-coin bank reserve. AutoBanker and automatic purchases default to disabled. |
| AutoBanker baseline runtime evidence | The 2026-11-28 v1.9.63 BepInEx log contains 102 confirmed purchases and exact bank/wallet reconciliation. It predates this alpha's no-ceiling rules and is historical baseline evidence only; it does not validate the current code. |
| Compact Archer wall defense | Included and enabled by the current installation. The Harmony integration normalizes independent defensive Archer guard depth at the native assignment source and uses cached solid-wall geometry. Knight escorts, towers and other roles are filtered. Native shooting and projectile collision remain in control. Runtime summaries exist; convergence and combat quality are gameplay-dependent. |
| Smart Archer target selection | Source is included, but the feature defaults to disabled pending controlled gameplay validation. |
| SmartWorkers | Geographic distribution and commanded-job dispatch are included. Dispatch is experimental and respects native job state; do not treat planner presence as proof of optimal construction or repair in every situation. |
| Army / Knights | Native Army tuning hooks are included. Native Knight formation and commands are retained. The separate SmartKnightFormationPlanner source is not compiled into this DLL. |
| Enhanced Statues | Included behind a master gate and native campaign blessing checks. Archer precision, Farmer work time, Builder wall maximum HP and Builder repair time are configurable. The Archer values are native perfect-shot probability settings, not guaranteed hit rates. No custom Knight-statue tactical bonus is claimed. |
| Wall integrity/history | Included. The HUD reads native wall state and destruction history hooks; repair behavior remains native. Validate values and repair visibility in the target game. |
| Wallet and coin-bag visual | AutoDeposit keeps up to 200 player coins by transferring only exact surplus into the live native Banker. Gems are untouched; no automatic withdrawal occurs; an unresolved bank leaves the wallet unchanged. Technical wallet capacity remains 10000. Coin size uses its fixed 500-coin visual calibration, independent of the economic threshold. |
| Larger Camps | Included with configurable native camp capacity and interval. |
| FPS cap | Not included. Better Kingdom does not set Application.targetFrameRate or QualitySettings.vSyncCount and does not install an F10 cap handler. The opt-in profiler is diagnostic only. |
| Collector system | Collector AI, shop, bag, economy, NPC, graphics and persistence files remain in the source tree, but are excluded from the main project's explicit Compile list. The integrated shop and standalone prototype are not active features of this DLL. Collector recruitment, purchases, collection and Banker deposits are not provided by v1.9.63. |
| macOS | `macos-port` targets BepInEx 5.4.23.6 and the installed Mono assemblies. The last session confirmed plugin startup, the runtime drivers and live bank reads. The current build uses the game's Newtonsoft.Json for the AutoBuy campaign ledger. Deposit and purchase confirmation await manual play. |

## Build requirements

For the in-progress macOS port and its verified local target, see [MACOS_PORT.md](MACOS_PORT.md). The Mac build references the local game's managed assemblies and staged BepInEx 5 files; it does not generate IL2CPP interop assemblies. See [CHANGELOG.md](CHANGELOG.md) for alpha changes.

Use a Windows machine with the .NET SDK and a licensed Kingdom Two Crowns installation with BepInEx 6 IL2CPP installed. The game and BepInEx files are build references only and are intentionally not redistributed.

From this directory, set GameRoot to the local game installation and run:

    dotnet build .\BetterKingdom.Collectors.csproj -c Release -p:GameRoot="$GameRoot"
    dotnet run --project .\tests\BetterKingdom.Collectors.Rules.Tests.csproj -c Release -p:GameRoot="$GameRoot"

The rules test project is offline and does not launch the game. It cannot validate IL2CPP injection, Harmony behavior, visual layout or gameplay.

## Historical v1.9.63 source and release artifact correspondence

The published source tree is version-labelled 1.9.63.0 and includes uncommitted changes that were present on local branch work/v1.9.56-npc-ai-repair. The installed and staged DLLs are byte-identical at SHA-256 2D03A94E98489C3FA4D29C8D22E07B2B64D5CDBB730DC30ED3EDAF9118122B24. An isolated Release build of the published source with .NET SDK 10.0.401 succeeds, but produces SHA-256 7B674DF881CE92AD4B7EA33A76BA099A46009E43D10E132CBE199EC52349B20C. Therefore the release DLL is not bit-for-bit reproducible from this source snapshot/toolchain run. The available files do not establish whether the difference is only build metadata or a code change; no source-to-binary equivalence claim is made.

## Installation and safety

For Windows IL2CPP, copy only BetterKingdom.dll into BepInEx/plugins for an existing compatible BepInEx 6 installation. Back up the current plugin and configuration first. The macOS installation uses BepInEx 5.4.23.6 on Mono, with Steam launching through `run_bepinex.sh`; the active plugin is `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`. Do not copy game assemblies or interop files from another installation. Saves remain untouched.

The repository does not currently include a LICENSE file. No separate open-source license is stated.

# Better Kingdom 2.0.0-alpha.1 architecture

## Runtime structure

`Plugin.cs` binds configuration, installs Harmony patches and creates persistent Unity drivers. `BetterKingdomRuntime` runs HUD, clock and gameplay updates on bounded intervals. `PlayerBagCapacityRuntime` polls wallet capacity and AutoDeposit once per second. `RuntimePerformanceDiagnostics` is optional and disabled by default; it records main-thread distributions and allocations, but not GPU time.

The main project has an explicit `Compile` list. A source file that is not listed is not part of the plugin DLL.

## Economy and population

- AutoDeposit separates the economic 200-coin player limit from the technical `Wallet.TotalCapacity` of 10000. Wallet coin mutation hooks trigger a guarded transfer; a one-second reconciliation pass catches interrupted or delayed updates. It resolves the live Banker, credits that native balance, debits the exact surplus, verifies coin/gem/total deltas, and updates native Castle/Stats values. It never withdraws money, and a missing or ambiguous Banker leaves the wallet alone. AutoDeposit is suspended around each AutoBanker transaction. Coin visuals keep a separate fixed calibration at 500 coins, preserving the existing scale.
- AutoBanker uses the native Scythe, Hammer and Bow shops, reserves the configured bank balance, and processes one confirmed native `Pay()` transaction at a time. Transaction identity, purchase callback, tool creation, wallet reconciliation and sidecar persistence are checked before a transaction commits. The ledger keeps island-day spend and purchase counts for diagnostics only; neither value gates later purchases.
- Recruitment priority is strict: usable farm plots determine the Farmer target, Builders follow up to the configured default of 100, and Bow recruitment uses the actual remaining unassigned Peasants. Active NPC roles, all unclaimed native tools and pending transactions reserve population before another purchase. An unavailable higher-priority shop blocks lower-priority recruitment until it is usable. Existing NPCs are never removed when a target falls.
- Native shops, native wallet operations and the game's own NPC AI remain authoritative. AutoBanker and automatic purchases default off; serial purchasing has no one-purchase latch by default. The 200-coin reserve remains configurable.

## Shared scene scans and HUD

`UnityObjectScanCache` shares unsorted `FindObjectsByType` results among modules for the current Unity frame. It drops references at the next frame and invalidates after a native purchase before tool counts are reconciled. This keeps the cache from carrying stale population or stock into later frames while avoiding duplicate scans by AutoBanker, Banker resolution and HUD sampling in the same frame. The older `FindObjectsOfType` API is not used in the active AutoBanker, bank resolver or VillageHUD paths.

VillageHUD retains the pixel-text renderer and bounded sampling cadence. Its money block shows coins, gems, native bank balance, AutoBuy and AutoDeposit states. Population rows show available villagers, tool stock, Farmers against usable plots, Builders against 100, Archers with Knight followers, plus the existing combat, wall and cliff information. The automatic status row stays in the existing money block; gameplay layout still requires visual review.

## Preserved gameplay modules and exclusions

The existing Larger Camps, Better Knights, Compact Archer Defense, Worker Distribution, Enhanced Statues, Wall Integrity & History and DayClock implementations remain in the explicit build list. Native Army tuning values are retained. Collector AI/economy/recruitment modules and `SmartKnightFormationPlanner` remain excluded; neither is activated by this alpha.

## macOS and Windows targets

The Windows/IL2CPP build remains on its original target. The `macos-port` conditional build uses BepInEx 5.4.23.6, targets `netstandard2.1`, and references the local game's Mono assemblies. `BepInExMonoCompatibility.cs` maps the shared plugin lifecycle and generated-member access to Mono. `UnityObjectScanCache` uses the corresponding Mono generic Unity API while the Windows build keeps the IL2CPP type-based overload.

Local target: Kingdom Two Crowns 2.5.1, Steam build 27203942, Unity 6000.3.8f1, Mono backend, Apple Silicon. Interop generation is not needed for this install.

## Configuration and validation limits

AutoBanker planning and purchases, AutoDeposit, and wallet capacity retain separate configuration gates. AutoBanker itself and automatic purchases default off; the default reserve is 200; Builder target defaults to 100. Smart Archer target selection defaults off, the performance profiler defaults off, and Worker job dispatch remains independently gated. Collector systems and the separate Knight formation planner remain out of the assembly.

The macOS alpha has a successful local Release build and offline rules coverage. The DLL is staged outside the active game. BepInEx has not been installed, the plugin has not been loaded in Unity, and no gameplay, HUD layout, save/reload, or campaign transition behavior is claimed as runtime-verified. The game session and saves remain untouched; runtime work waits until the game is closed.

The preserved v1.9.63 baseline output is separate from the alpha build. Its historical runtime log is not evidence that the new macOS build works.

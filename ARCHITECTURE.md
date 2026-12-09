# Better Kingdom 2.0.0-alpha.1 architecture

## Runtime structure

`Plugin.cs` binds configuration, installs Harmony patches and creates persistent Unity drivers. `BetterKingdomRuntime` runs HUD, clock and gameplay updates on bounded intervals. `PlayerBagCapacityRuntime` polls wallet capacity and AutoDeposit once per second. `RuntimePerformanceDiagnostics` is optional and disabled by default; it records main-thread distributions and allocations, but not GPU time.

The main project has an explicit `Compile` list. A source file that is not listed is not part of the plugin DLL.

## Economy and population

- AutoDeposit separates the 200-coin deposit threshold from the technical `Wallet.TotalCapacity` of 10000. Wallet coin mutation hooks and a periodic check trigger the transfer. The periodic check handles errors independently from the capacity update. It credits the live Banker, debits the exact coin surplus, and verifies the totals and each other wallet currency before refreshing Castle and Stats. A missing or ambiguous Banker defers the transfer. AutoDeposit is suspended around each AutoBanker transaction. Coin visuals use the separate 500-coin calibration.
- AutoBanker uses the native Scythe, Hammer and Bow shops, reserves the configured bank balance, and processes one confirmed native `Pay()` transaction at a time. Transaction identity, purchase callback, tool creation, wallet reconciliation and sidecar persistence are checked before a transaction commits. The ledger keeps island-day spend and purchase counts for diagnostics only; neither value gates later purchases.
- AutoBuy evaluates all three professions in a round-robin order. Usable farm plots determine the Farmer target, the configured Builder target defaults to 100, and Archer demand uses the remaining unassigned Peasants. An outstanding native tool or pending purchase reserves one Peasant. A full, busy, unavailable or unaffordable shop is skipped within the same evaluation.
- Routine checks use `AutoBanker.CheckIntervalSeconds`, which defaults to 0.5 seconds and is clamped to at least 0.1 seconds. A fully confirmed transaction schedules the next evaluation after 0.05 seconds. Candidate selection shares its population and native stock data across professions, while payment rechecks the live shop, balances and reserve.
- Native shops, native wallet operations and the game's own NPC AI remain authoritative. AutoBanker and automatic purchases default off; serial purchasing has no one-purchase latch by default. The 200-coin reserve remains configurable.

## Shared scene scans and HUD

`UnityObjectScanCache` shares unsorted `FindObjectsByType` results among modules for the current Unity frame. One planning scan supplies stock for all candidate shops in each evaluation. The selected shop's stock is refreshed after `Pay()` for confirmation.

VillageHUD retains the pixel-text renderer and bounded sampling cadence. Its money block shows coins, gems, native bank balance, AutoBuy and AutoDeposit states. Population rows show available villagers, tool stock, Farmers against usable plots, Builders against 100, Archers with Knight followers, plus the existing combat, wall and cliff information. The automatic status row stays in the existing money block; gameplay layout still requires visual review.

## Preserved gameplay modules and exclusions

The existing Larger Camps, Better Knights, Compact Archer Defense, Worker Distribution, Enhanced Statues, Wall Integrity & History and DayClock implementations remain in the explicit build list. Native Army tuning values are retained. Collector AI/economy/recruitment modules and `SmartKnightFormationPlanner` remain excluded; neither is activated by this alpha.

## macOS and Windows targets

The Windows/IL2CPP build remains on its original target. The `macos-port` conditional build uses BepInEx 5.4.23.6, targets `netstandard2.1`, and references the local game's Mono assemblies. `BepInExMonoCompatibility.cs` maps the shared plugin lifecycle and generated-member access to Mono. `UnityObjectScanCache` uses the corresponding Mono generic Unity API while the Windows build keeps the IL2CPP type-based overload.

The local target is Kingdom Two Crowns 2.5.2, Steam build 27257709, Unity 6000.3.8f1, Mono on Apple Silicon. The macOS ledger serializer references the game's Newtonsoft.Json. Both build targets use the same sidecar schema and verify persistence before issuing payment.

## Configuration and validation limits

AutoBanker planning and purchases, AutoDeposit, and wallet capacity retain separate configuration gates. AutoBanker itself and automatic purchases default off; the default reserve is 200; Builder target defaults to 100. Smart Archer target selection defaults off, the performance profiler defaults off, and Worker job dispatch remains independently gated. Collector systems and the separate Knight formation planner remain out of the assembly.

Prior macOS logs confirm BepInEx and plugin startup, Harmony execution for gameplay hooks, AutoBanker evaluation, and live Banker reads. Economy transactions and persistence after this correction await manual validation.

The preserved v1.9.63 baseline output is separate from the alpha build. Its historical runtime log is not evidence that the new macOS build works.

# Better Kingdom 2.1.0-alpha.1 architecture

## Runtime structure

`Plugin.cs` binds configuration, installs Harmony patches and creates persistent Unity drivers. `BetterKingdomRuntime` runs HUD, clock and gameplay updates on bounded intervals. `PlayerBagCapacityRuntime` polls wallet capacity and AutoDeposit once per second. `RuntimePerformanceDiagnostics` is optional and disabled by default; it records main-thread distributions and allocations, but not GPU time.

The main project has an explicit `Compile` list. A source file that is not listed is not part of the plugin DLL.

## Economy and population

- AutoDeposit separates a persisted 200/1000-coin threshold from the technical `Wallet.TotalCapacity` of 10000. Q changes the threshold; wallet coin mutation hooks and a periodic check trigger exact transfers to the uniquely resolved live Banker. Other currencies are snapshotted, conserved and verified. A missing or ambiguous Banker leaves surplus in the wallet. AutoDeposit is suspended around each AutoBanker transaction.
- Quick Withdraw uses a configurable E key-down shortcut to transfer only the amount available under the active threshold, the native bank balance, and aggregate Wallet capacity after all currencies. It resolves only active, locally authoritative Player objects; inactive single-player P2 is ignored despite its default authority flag. It updates the same Banker display/stat state as deposits, conserves the wallet/bank snapshot, and rolls both sides back on a failed verification. Requests wait behind an AutoBanker transaction and fail closed while its persisted reservation remains unresolved. The shared AutoDeposit suspension pauses AutoDeposit and NPC Banking during native bank transactions; no AutoBuy reserve is applied to player withdrawals.
- Coin visuals use an independent fixed uniform runtime scale of 0.14 on the native Coins `BagPrefab` and active biome swap. The code checks that the Coins and Gems prefabs are distinct, snapshots the original transform scale, avoids cumulative multiplication, and restores the snapshot on plugin unload. Local `resources.assets` inspection found `BagCoin_Norseland` and `BagCoin_greece` roots at scale 1 with a child non-trigger `PolygonCollider2D`; the root scale therefore applies to the collider hierarchy as well as the renderer. No asset file is changed and no in-game physical measurement is claimed.
- AutoBanker uses native Scythe, Hammer, Bow and Baker shops, reserves the configured bank balance, and processes one confirmed native `Pay()` transaction at a time. Transaction identity, product callback, product stock delta, wallet reconciliation and sidecar persistence are checked before commit. The ledger keeps island-day spend and purchase counts for diagnostics only; neither value gates later purchases.
- AutoBuy evaluates Farmer, Builder, free-Archer and Bakery demand round-robin. Usable farm plots determine the Farmer target, the configured Builder target defaults to 100, and free Archer demand is the configured independent cap plus real active Knight escort vacancies. Reciprocal `Archer._knight` / `Knight._archers` links are shared with the HUD; unresolved links withhold Archer purchases. Existing bows count toward demand, and outstanding tools reserve Peasants. Bakeries are filled to native capacity for one coin per bread and do not reserve Peasants. A full, busy, unavailable or unaffordable shop is skipped within the same evaluation.
- Routine checks use `AutoBanker.CheckIntervalSeconds`, which defaults to 0.5 seconds and is clamped to at least 0.1 seconds. A fully confirmed transaction schedules the next evaluation after 0.05 seconds. Candidate selection shares its population and native stock data across professions, while payment rechecks the live shop, balances and reserve.
- Native shops, native wallet operations and the game's own NPC AI remain authoritative. AutoBanker and automatic purchases default off; serial purchasing has no one-purchase latch by default. The 200-coin reserve remains configurable.
- NPC Banking samples active Wallets no more than once per second and only accepts a unique Farmer, Worker or independent Archer owner. Player, Knight, escort, Ninja, Pikeman, warrior and special shield wallets are excluded. It retains `ceil(TotalCapacity / 2)` coins, transfers only the measured excess through a unique live Banker, verifies non-coin currencies and exact conservation, and leaves uncertain cases unchanged. Rollback restores the Wallet only after the bank snapshot is confirmed restored. Other possible multi-role wallet owners remain excluded until their income source can be identified without ambiguity.
- Larger Camps changes only native `BeggarCamp.maxBeggars` and `spawnInterval`. A dynamically resolved Harmony transpiler adjusts the native `SlowUpdate` iterator's hardcoded five-second scan, so the configured interval is the total scan-to-spawn cadence (default one second). `BeggarCamp.SpawnBeggar` remains native and gets a final live `Kingdom.Beggars` radius count before creation; if the count cannot be verified, the mod withholds that spawn. The setting is reapplied to `Kingdom.BeggarCamps` every playable runtime tick, including after loading or changing islands. Native `IsBeggarSpawnAllowed`, five-unit horizontal camp grouping, and recruitment logic still apply.
- Audio trace: `Wallet.AddCurrency` / `RemoveCurrency` do not invoke pickup, drop or payment emitters. AutoBuy invokes `PayableShop.Pay()` directly, which sets the native `OnBuy` animator and plays the shop item particle; it bypasses `Payable.PerformPay()` where the explicit `soundOnPay.Play()` lives. No audio calls were found in AutoDeposit, NPC Banking or Quick Withdraw. Animator clips may still contain events and require manual inspection; no sound was suppressed without that evidence.

## Shared scene scans and HUD

`UnityObjectScanCache` shares unsorted `FindObjectsByType` results among modules for the current Unity frame. One planning scan supplies stock for all candidate shops in each evaluation. The selected shop's stock is refreshed after `Pay()` for confirmation.

VillageHUD retains the pixel-text renderer and bounded sampling cadence. Its money block shows coins against the active threshold, gems, native bank balance, AutoBuy and AutoDeposit states, and a concise important AutoBuy blocker. Population rows show available villagers, tool stock, Bakery stock/capacity when an active Baker exists, Farmers against usable plots, Builders against 100, independent Archers against the cap, and Knight Archers / free escort slots. Existing combat, wall, cliff and DayClock layouts remain. Gameplay layout still requires visual review.

## Preserved gameplay modules and exclusions

The existing Larger Camps, Better Knights, Compact Archer Defense, Worker Distribution, Enhanced Statues, Wall Integrity & History and DayClock implementations remain in the explicit build list. Native Army tuning values are retained. Collector AI/economy/recruitment modules and `SmartKnightFormationPlanner` remain excluded; neither is activated by this alpha.

## Explicit scope limits

- The requested Builder time-to-threat, retreat-time and re-evaluation gate was not added. The existing player-commanded `Worker.AssignJob` planner is not threat-aware and is not represented as a safe exterior-construction system.
- The existing opt-in Archer `FireArrow` selector remains disabled by default. It does not have a shared per-flank threat snapshot, enemy health/damage-based allocation or reliable in-flight projectile reservations; no such coordinator is claimed.
- Max Upgrade was not added. The native upgrade flow replaces the current `PayableUpgrade` with its next prefab. A save-safe, resumable pre-paid chain was not found in the local assemblies, so payment/queue behavior was not changed speculatively.

## macOS and Windows targets

The Windows/IL2CPP build remains on its original target. The `macos-port` conditional build uses BepInEx 5.4.23.6, targets `netstandard2.1`, and references the local game's Mono assemblies. `BepInExMonoCompatibility.cs` maps the shared plugin lifecycle and generated-member access to Mono. `UnityObjectScanCache` uses the corresponding Mono generic Unity API while the Windows build keeps the IL2CPP type-based overload.

The local target is Kingdom Two Crowns 2.5.2, Steam build 27257709, Unity 6000.3.8f1, Mono on Apple Silicon. The macOS ledger serializer references the game's Newtonsoft.Json. Both build targets use the same sidecar schema and verify persistence before issuing payment.

## Configuration and validation limits

AutoBanker planning and purchases, AutoDeposit, and wallet capacity retain separate configuration gates. AutoBanker itself and automatic purchases default off; the default reserve is 200; Builder target defaults to 100. Smart Archer target selection defaults off, the performance profiler defaults off, and Worker job dispatch remains independently gated. Collector systems and the separate Knight formation planner remain out of the assembly.

The 2.1.0-alpha.1 macOS Release build compiled against the local game with zero warnings and errors. No game launch, tests or gameplay verification was run for this update. Bakery pricing, NPC transfers, HUD layout, and all active runtime Harmony hooks require manual validation.

The preserved v1.9.63 baseline output is separate from the alpha build. Its historical runtime log is not evidence that the new macOS build works.

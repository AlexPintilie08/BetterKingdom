# Changelog

## 2.6.0-alpha.1 — 2026-12-14

### Performance and economy

- Shared specialist counts with the existing island-local `Kingdom.characters` population snapshot, eliminating a second full character-registry traversal from AutoBuy and the HUD.
- Kept Unity native time/bytes/count profiler sampling dynamic and opt-in: the profiler enumerates actual handles at runtime and records at most 12 available numeric markers from relevant engine categories. No hardcoded marker name is used; this path was not enabled in the closed game.
- Preserved event-driven O(1) shop product and Archer owner paths with their 30-second bounded repair scans; phased initial product repair to avoid stacking it with shop discovery.
- Reduced routine AutoBanker summary sampling and file flush cadence to 15 seconds. Durable financial reservations and transaction errors remain synchronous/immediate.
- Removed HUD economy-only triggers from the body text snapshot and replaced temporary wrapped-line/width allocations with reusable range layouts and fixed-argument width checks.

### Population, army and HUD

- Reduced default Builder target from 100 to 50. Excess Builders are never despawned or demoted; outstanding Hammers continue to count against target demand.
- AutoBuy now prioritizes Farmers → Archers → side-specific Pikemen/Ninja → Builders, skips unavailable shops per pass, and retains serial native payments. Bakery recruitment fills population demand after tool demand.
- Added default-enabled automatic recruitment targets for 10 supported Pikemen/Ninja per side, counting unclaimed sided tools and using native promotion and side assignment.
- Restricted native Knight side rebalance to safe, all-stationary/uncommitted armies with both regular portal sides; independent Archers use native redistribution only after a stable, meaningful side imbalance in a safe context.
- HUD now retains confirmed Cliff side after portal destruction, labels Pike/Ninja culture separately, aligns side counts, separates fast currency sampling from population statistics, and debounces normal AutoBuy activity.

### Evidence and limits

- Historical Unity logs show four unused-asset unload stalls between 26.70 and 38.14 ms; most time is in Unity `MarkObjects`. This confirms those specific Unity main-thread stalls, not the cause of all user-reported stutter. No CPU/GC/FPS improvement is claimed.
- No game launch, automated test, harness, smoke run, save modification or asset modification was performed. Army behavior, HUD placement, AutoBuy and specialist population remain for manual gameplay validation.
- BepInEx metadata version is `2.6.0`; distribution label is `2.6.0-alpha.1`.

## 2.5.1-alpha.1 follow-up — 2026-12-14

### Performance maintenance

- AutoBanker summaries now sample every 15 seconds rather than every second. Routine diagnostics are buffered with a 15-second flush interval; critical failures and purchase-ledger writes remain synchronous.
- Repair scans for native Droppable products, shop references, Archer membership and NPC Wallets now run every 30 seconds. Existing lifecycle and currency hooks continue to update normal state immediately.
- Wall-health informational logs are rate-limited to 30 seconds. Army defense reports reuse their per-side accumulators.
- Static IL inspection confirmed the native Scanner uses Physics2D overlap queries with a reusable results array. TargetCacher list traversal was retained because a moving-target index could change native ordering and filtering.
- No live performance metrics or game validation were available; no FPS/P95/P99/CPU/GPU gain is claimed.

## 2.5.1-alpha.1 — 2026-12-12

### Hot-path changes

- `NativeShopProductRegistry.TryGetCounts`: replaced per-evaluation traversal of each shop's tracked product dictionary (`O(T)` per eligible shop) with aggregate counts updated on add, pickup, disable and removal (`O(1)` lookup/update). A full active-`Droppable` reconciliation remains `O(D)` at startup and once per 8 seconds; after the initial seed its first repair is offset by 4 seconds from the 8-second native shop scan. Native shop capacity, product identity, payments and confirmation are still read live.
- `ArmyTuning.PrepareArrowDamage`: removed per-arrow `GetComponent<Archer>()` from the cached path with O(1) GameObject-owner lookup. The O(1) Archer membership cache originated in 2.5.0; native `Kingdom.AddArcher`/`RemoveArcher` update both indexes and the authoritative collection is refreshed O(A) every 8 seconds. Duplicate Archer components on one GameObject fail over to the original component/list check.
- `BakeryIntegration`: reduced native `PayableShop.GetItemCount()` calls from up to one per assignment to one per batch, removing repeated native slot scans while preserving live reservation counts and native Beggar eligibility checks.
- The opt-in 15-second profiler report includes current island and Player 1/2 coin counts alongside population and Fast Time context.

### Static audit and limits

- Audited the requested AutoBanker, NPC Banking, Smart Recruitment, Bakery, Mono compatibility, runtime driver, Archer wall correction and performance diagnostics hot paths. Existing caches and bounded scans were retained where caching could hide native spawn/despawn, campaign, authority or transaction changes. Urgent payment, input and defensive updates were not put behind a shared scheduler.
- Unity 6 CoreModule exposes `ProfilerRecorder` and handle enumeration APIs. The installed player was closed and no live marker inventory was available, so no native marker names were guessed or subscribed to.
- No changes were made to native AI/pathfinding, Physics2D, CurrencyBag bodies, coins, gems, scale `0.14`, capacity `10000`, economy, saves or assets. Their semantics could not be optimized safely from the available evidence.
- No runtime performance session was available: historical logs contain no current 2.5.0 profiling aggregate. No CPU/GPU bottleneck or FPS/P95/P99 improvement is claimed; targets remain targets pending a manual comparison session.

### Delivery

- BepInEx metadata version: `2.5.1`; package label: `2.5.1-alpha.1`.
- Release target: installed Kingdom Two Crowns 2.5.3 / Steam build 27314101 / Unity 6000.3.8f1 Mono / Apple Silicon. Build hash, backup and install details are recorded in [MACOS_PORT.md](MACOS_PORT.md).
- No test, harness, smoke run or game launch was performed.

## 2.5.0-alpha.1 — 2026-12-12

### Native hot-path corrections

- Confirmed from the installed Mono `Assembly-CSharp.dll` that `PayableShop.GetItemCount()` is not equivalent to the previous live `Droppable.parentShopRef` inventory. With world authority it clears native slots for picked-up/inactive products and for products more than 3 units away on X; the product can still be active, unpicked and linked to its shop. AutoBanker now tracks outstanding shop-linked products through native `AddItem`, `OnEnable`/`OnDisable` and pickup hooks, with an eight-second repair scan. Native `GetItemCount()` remains authoritative for shop capacity; product reservations remain separate.
- Replaced the per-impact `Kingdom.Archers.Contains(owner)` walk in arrow-damage tuning with a native Archer-membership registry fed by `Kingdom.AddArcher`/`RemoveArcher` and refreshed from `Kingdom.Archers` every eight seconds. Damage is still changed only for an owner in the native Archer collection; the original list check remains the fallback if the cache cannot initialize.
- Added independent `NativePerformance.EnableShopProductRegistry` and `NativePerformance.EnableArcherMembershipCache` switches. Disabling them selects the compatibility scans.

### Native systems audited without speculative changes

- `CurrencyBag` already pools `BagCurrency` in native per-currency stacks, and its base currency component has no Update/FixedUpdate/LateUpdate. No coin body, collider, sleeping, count, visual, scale, gem, audio or capacity behavior was changed.
- `Mover.Update`, `Mover.SetGoal`, `Archer.Update`, `Knight.Update`, `Arrow.TryDamage`, `Arrow.LateUpdate`, `ArrowAttack.BestShot`, `StateMachine.Update`, and the Baker/Beggar assignment coroutine were inspected. Native path checks, state transitions, collision, shooting, animation, rendering and audio were left intact where equivalence could not be established statically.
- Profiling records were unavailable: no active game session was observed and no Xcode, game launch, tests, harness, smoke run or gameplay was used. No FPS, P95/P99, CPU, GC or energy improvement is claimed.

### Delivery

- BepInEx metadata version: `2.5.0`; package label: `2.5.0-alpha.1`.
- Release is compiled against the installed 2.5.3/build 27314101 Unity Mono assemblies. The DLL hash, install backup and manual validation limits are recorded in [MACOS_PORT.md](MACOS_PORT.md).

## 2.4.0-alpha.1 — 2026-12-12

### Static performance changes

- Removed the per-frame `Knight.Update` Harmony prefix that rechecked `_maxArchers`. The installed native Knight source reads that field but does not rewrite it after initialization; new Knights keep the `Awake` tuning, while current Knights are reconciled only when the capacity or Army enable setting changes.
- Added cached typed delegates for zero-argument `GameAccess.Invoke` calls on Mono. Reflection lookup and delegate generation happen once per type/method; the Windows IL2CPP fallback remains reflection based.
- Cached each active wall's stable `Wall` component by side and Unity object identity. Live wall integrity, authority, geometry revisions and collider bounds still gate every correction.
- Replaced AutoBanker's scene-wide `Droppable` scans with the incremental native `PayableShop` registry and `PayableShop.GetItemCount()` over bounded native shop slots. The registry repairs itself with an eight-second scan. Final payment, product callback, post-payment stock, currency reconciliation and persistence checks remain live.
- Removed AutoBanker's global `Baker` and fallback `Peasant` object searches. Bakery and ShopTag components are held in the existing shop registry; the rare no-smart-recruitment population fallback reads native `Kingdom.characters`.
- Bakery assignment now snapshots eligible Beggars once, sorts nearest-first, and revalidates each candidate before native `ComeToBaker`. The selection work changes from repeated `O(B × R)` searches to `O(B log B + R)` per assignment pass, where B is active Beggars and R is assignments in that pass.
- Reused non-coin currency snapshot buffers in NPC Banking and the destroyed-wallet ID list in player capacity cleanup. Currency conservation and rollback comparisons are unchanged.
- Reduced verbose native shop discovery from every five seconds to every thirty seconds; the summary uses the incremental registry.

### Preserved and deferred

- Preserved native shop limits and payment flow, population reservations, transaction serialization and rollback, NPC Banking, all Army defense checks, wallet/gem handling, Q/E/T shortcuts, Fast Time limits, coin scale `0.14`, and all configured population/economy values.
- No native AI, pathfinding, Physics2D settings, projectile cadence, CurrencyBag physics, audio, animation, rendering quality, HUD cadence or save schema was modified.
- Runtime CPU/GC/frame-time profiling was not possible on this Mac because Xcode `xctrace` is unavailable and no trace capture exists. Performance gains here are structural/static; no FPS, P95/P99 or power improvement is claimed.
- Deep ledger-clone and JSON write changes were deferred: the existing deep copies protect pending reservations and rollback, and the reusable Newtonsoft serializer already keeps its contract cache. Removing copies without profiling could weaken the transaction boundary.

### Validation limits

- Release macOS compilation against the installed game's Mono assemblies succeeded. No game launch, automated tests, harness, smoke test or gameplay session was run. Harmony activation and the in-game performance impact remain for manual validation.

## 2.3.2-alpha.1 — 2026-12-11

### Critical army defense fix

- Root cause confirmed from the installed 2.5.3 source and BepInEx diagnostics: `Archer.GetWallTargetPos` correction had a disabled Harmony `Prepare`, so the active assignment hook flattened independent defenders onto one X coordinate. The latest logs showed a zero-width assigned target span (`Left=-15.25..-15.25`, `Right=262.61..262.61`), only 14 converged positions out of 1,915 unfiltered samples, and up to 1,327 mover-goal mismatches. Those counts mixed defensive and legitimate native AI states; the old monitor also used them to request unnecessary redistributions.
- Enabled the existing geometry and projectile-range-aware Archer target postfix. It now applies only while the native `ShouldGoToWall` predicate requests a return or the Archer is in `GoToWall`; tower, Knight escort, hunting, fleeing, embark, manual control and other native states keep their own targets. A reentrancy guard keeps the native return predicate from recursively invoking its own target correction.
- Added a collider-derived correction to native `Knight.GetTargetPos`, limited to the native `GoToWall` state read from the installed private state type and FSM; it is absent when a native formation/override, multiplayer or authority gate applies. Knight escorts keep their native inward-facing follow offset and formation; they receive no separate AI or direct movement.
- Shared wall collider bounds are cached per side for one second and invalidated by native border changes, intact-wall recalculation, wall destruction, upgrade, repair completion, island/scene changes, plus periodic refresh. Targets reconcile against the current intact wall so defenders use the next surviving wall.
- Fixed diagnostic feedback that treated legitimate Archer hunting/command states as failed wall convergence and could request repeated native free-Archer redistribution. Sampling now checks native defensive ownership and compares against the corrected target.
- The interior margin is derived from the verified solid wall/body colliders, Physics2D contact offset, and the installed Mover arrival tolerance. Unity 6 Mover expands that tolerance from 0.0625 at 1×/2× to 0.15625 at 5×; the position margin now accounts for that native threshold. No teleportation, collision changes, damage/range/speed changes, or wall asset edits were added.

### Validation limits

- Native 2.5.3 static inspection confirms `Kingdom.GetGuardPosition`, `Archer.GetWallTargetPos`, `Knight.GetTargetPos`, wall recalculation, and Mover time-scale behavior. Existing session logs provide direct Archer mismatch evidence; they do not capture Knight-specific positions, so the new low-frequency per-side diagnostic reports these during the player's next manual session.
- No game launch, tests, harness, smoke run or gameplay session was performed. Runtime Harmony activation, physical retreat after wall destruction, and escort positioning remain for manual validation.

## 2.3.1-alpha.1 — 2026-12-11

### Performance and gameplay changes

- Fixed the HUD cache collision: Currency, Bank, Gems, Automation, Recruitment, Bakery, and each section title have distinct text/texture cache entries. Unchanged text reuses the texture; same-size updates reuse the texture and pixel buffer. Text wrapping, line layout, panel/style creation, and integrated clock text/layout preparation happen in the runtime tick, not in `OnGUI`. Scene cleanup destroys scene-specific text and panel textures; unload clears every texture.
- Reorganized the HUD into KINGDOM (top-left), ECONOMY (bottom-left), and the native day/time/season clock with the Fast Time label (bottom-right). The compact kingdom list is seven rows; detailed tool, worker-side, job, wall and cliff information remains in DetailedMode. Text and panel placement scales at 1.2× before the configured HUD scale; saved config values are unchanged.
- Added parallel native Bakery assignments. The native `Baker.CallBeggars` coroutine assigned one Beggar after each 20-second wait. Better Kingdom now polls at 0.5 seconds and reserves multiple eligible Beggars in the same pass, bounded by `min(Baker.maxBeggars, PayableShop.GetItemCount()) - Baker._beggars.Count` and the shared Smart Recruitment deficit. It uses `Beggar.ComeToBaker`, `Baker.AddBeggar`, native Beggar movement, native bread bookkeeping and consumption. It does not create NPCs or bread or alter native capacity/price.
- Replaced the one-second global NPC Wallet scan with a deduplicated event queue from `Wallet.SetCurrency` and `Wallet.FastSetCurrency`, a per-wallet profession cache, 16-wallet-per-frame queue draining, and a 15-second full reconciliation. Cache invalidation runs on Wallet enable/disable and Character promote/demote. Banker identity remains cached by the resolver, while `_stashedCoins` is reread immediately before each transfer; exact coin/non-coin reconciliation and rollback are unchanged.
- Added an event-fed registry for stable `PayableShop` references with an eight-second repair scan. AutoBanker still validates active scene, native bindings, construction, shop occupancy, live prices and stock at selection; transaction preflight and payment continue using fresh data. Existing round-robin professions, 0.5-second planning cadence, 0.05-second confirmed-transaction cooldown, reservation-before-pay and reconciliation-after-pay remain.
- Avoided cloning the entire in-memory campaign ledger on every unchanged 0.5-second plan evaluation; clone/save occurs only when an island/day entry needs to change. Reused the single-threaded Newtonsoft serializer. Pending reservation, completed purchase and rollback writes remain synchronous and durable.
- Extended the existing opt-in profiler with HUD texture regeneration, NPC wallets processed and Bakery assignment/en-route/reservation counters. Collection remains disabled by default; existing AutoBanker and persistence scopes provide planning and I/O timing.

### Static audit limits

- Local ILSpy decompilation of the currently installed game confirms `Baker.CallBeggars` still polls with native `callBeggarInterval=20`, assigns one Beggar, and gates assignments by `maxBeggars` and current shop item count. `Baker._beggars` maps reservations to native breads; `Beggar.ComeToBaker` starts native movement, `Baker.TryEatBread` consumes one bread and updates reservations, and no native one-walker-at-a-time service mutex was found. Multiple Bakery assignments remain bounded by each Bakery's own native bread stock and the shared population deficit.
- Builder threat-time/retreat estimation remains PARTIAL: native data does not expose a reliable per-work duration and wave-arrival/retreat estimate suitable for suppressing assignments without changing native job semantics. The existing worker planner remains unchanged.
- Archer health and current target claims exist, but reliable in-flight arrow damage/impact time is not exposed as a stable group-level reservation. Damage-based overkill distribution remains PARTIAL; native shooting is unchanged.
- Cross-frame reuse is limited to event-invalidated stable shop references and wallet role entries. General Unity object snapshots remain frame-scoped because spawn/despawn and profession changes cannot be globally invalidated safely; defensive payment and stock checks are always fresh.

### Build and verification

- Built Release macOS against the currently installed Kingdom Two Crowns 2.5.3 / Steam build 27314101, Unity 6000.3.8f1, Mono, Apple Silicon. Static local decompilation confirms the Harmony targets used by parallel Bakery (`Baker.CallBeggars`), wallet invalidation (`Wallet.OnEnable`/`OnDisable`) and role invalidation (`Character.Promote`/`Demote`) exist in this build. This static check does not prove runtime Harmony activation.
- No game launch, tests, harness, smoke tests, saves or Unity asset changes were performed. HUD layout, multi-Bakery travel/serving behavior, event-driven banking and live module initialization require manual gameplay validation.

## 2.3.0-alpha.1 — 2026-12-11

### Added

- Added configurable VillageHUD `Scale` (0.75–1.5) and `Opacity` (0.25–1.0), with a cached one-pixel dark panel behind the compact pixel-art statistics and economy blocks. Textures remain cached by content and font size; the pixel backing texture is created once and released on unload.
- Added the optional performance overlay on configurable `PerformanceOverlayKey = P`. With profiling disabled in config, showing the overlay temporarily starts a 15-second sampling window; hiding it stops that temporary collection. The existing profiler now reports frame FPS and P50/P95/P99, managed heap, GC collections, measured module CPU, scan-cache hit rate, scene scans, last validated NPC count, confirmed economic transactions, persistence cost, and Fast Time speed.
- Added explicit profiling counters for frame-scan cache hits/misses, confirmed economic transfers, successful native population snapshots, and AutoBanker ledger I/O. Counters do no work when profiling is inactive.
- Corrected the configuration help to state the compact view's actual eight rows.

### Changed

- Reduced verbose Smart Archers diagnostic summary/trace logging from every 5 seconds to every 30 seconds. Sampling, collision checks, goal planning, native movement, aiming and combat behavior are unchanged.
- Bound BepInEx metadata to valid numeric version `2.3.0`; distribution metadata remains `2.3.0-alpha.1`.

### Audit and validation

- Decompiled the installed Kingdom `Assembly-CSharp.dll` locally. Native `DebugTools.Update` binds P to `OnButtonTogglePause`, which changes Unity time scale; the overlay therefore declines P while the native DebugTools component is active and asks the player to choose another key. It also rejects conflicts with Better Kingdom's Q, E and T keys.
- The main project explicitly compiles 48 source files; 28 other tracked C# files are tests, collectors or prototypes excluded from the active DLL. They were kept intact. Shared frame-scoped Unity scans and the population, HUD, wall and worker caches were retained because extending scene snapshots across frames without reliable spawn/despawn invalidation could make shops, NPC counts or transactions stale.
- No repeated audio call was found in the economy modules, and the latest Unity/BepInEx logs contain no audio subsystem error. No audio was suppressed. Animation-embedded events and live `AudioSource` concurrency need an in-game session to measure.
- No native physics, culling, AI tick rate, wallet scale, economy, AutoBuy cadence, recruitment target, save or Unity asset was changed. A travel-aware exterior Builder safety gate and a threat/health-aware Archer coordinator were not introduced because the available static evidence cannot validate their native retreat, target, or projectile consequences.
- Release macOS compilation succeeded with zero warnings and zero errors. The game was not started; no tests, harness, smoke run or gameplay session ran. HUD placement, hotkey dispatch, profiler sampling and gameplay impact await manual validation.

## 2.2.0-alpha.1 — 2026-12-11

### Fixed

- Smart Recruitment now defaults `ReservePeasants` to `0`. Tool demand still reserves one Peasant for each already purchased, unclaimed tool, so setting the idle population buffer to zero does not create excess tool purchases. The bank reserve remains 200.
- Fixed a persistence-validation regression that rejected Bakery reservations before payment. The previous validator hardcoded `PendingShopType < 15`, while the installed game's `ShopArtisan` value is 15. Validation now uses the installed `PayableShop.ShopType` enum and allows only AutoBanker's supported Scythe, Hammer, Bow and Bakery shop types.
- AutoBuy now reports campaign identity, ledger validation/deserialization, read, serialization and write failures separately. Repeated persistence diagnostics are throttled. Reversible pre-Pay cleanup and fully confirmed transaction commits retry their ledger write in memory while the durable reservation remains intact; AutoBuy resumes only after that write succeeds. Existing or ambiguous pending transactions are never cleared automatically.
- Campaign identity resolution reports the specific missing slot, campaign object, start identifier or storage configuration. Newtonsoft.Json and the existing atomic temporary-file + `File.Replace`/`File.Move` flow are unchanged.

- AutoBuy now resolves a native Bakery through the active `Baker._shop` reference. The prior check required `ShopTag.type == ShopArtisan`, which the local Baker object does not expose; SmartRecruitment therefore marked Bakery demand unknown. With six free Peasants and a reserve of ten, tool purchases were correctly gated, but the missing Bakery demand left no plan and the HUD incorrectly collapsed the result to `SHOP_UNAVAILABLE`.
- Bakery stock, capacity, busy state, price and the exact native binding are reported independently. The one-coin bread policy now runs after native `Baker.Start` initializes `_shop`, instead of logging a null reference from `Awake`.
- AutoBuy's HUD distinguishes store absence, full stock, busy transactions, bank balance below the price, lack of free Peasants and `TARGETS MET`. The native reserve, shop stock limits, population checks, transaction ledger and serialized native payment remain intact. Day/night and winter farm-plot behavior remain native.

### Added

- Fast Time binds `EnableFastTime = true` and `FastTimeKey = T`. Offline single-player gameplay cycles 1× → 2× → 5× → 1× using `Time.timeScale`; the rate resets at 1× for startup, pause/menu, transitions, island changes, gameplay exit, multiplayer and plugin unload. No Director fields, campaign day or save data are changed.
- The active multiplier is appended to the integrated DayClock. AutoBuy, AutoDeposit and NPC Banking retain their unscaled cadence; native world time, Baker timers, BeggarCamp waits, movement and physics continue on scaled Unity time.
- The maximum is 5×. At 10×, Unity's fixed-step physics work would rise in proportion to simulation speed; the local target's active world can include a substantial NPC population, and there is no gameplay performance measurement to justify that load.

### Validation

- Static inspection of the local Assembly-CSharp found no native `KeyCode.T` binding; it found only debug keys P/O/numbers and Ctrl+F12. Shipped Unity assets did not expose a serialized Rewired keyboard map, so a user-customized Rewired binding can still conflict; `FastTimeKey` remains configurable.
- Latest BepInEx/Unity logs showed the old `Invalid campaign key or AutoBanker ledger.` warning during Bakery reservation, followed by confirmed Hammer and Bow purchases with exact Bank debits (282→279→277) and unchanged 200-coin player wallet. Both campaign sidecars were valid schema 1 with cleared pending fields. No Unity persistence exception, JSON error, or permission denial was recorded.
- Release macOS compilation succeeded with zero warnings and zero errors. The installed DLL matches `/tmp/betterkingdom-persistence-regression-release/BetterKingdom.dll` at SHA-256 `eb18257b6a212090a208b0a4dfa0f52df75c78465fe8a2d67d37e3c64986b388`.
- The closed game received only the new Better Kingdom DLL. The active config and dependency manifest were preserved; exactly one plugin DLL is active. Persistent pre-install backup and [restore script](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-before-persistence-regression-fix-20261211/restore.sh>) are available.
- No game launch, automated tests, harness, smoke run or gameplay was performed; saves and Unity assets were not changed. The new runtime recovery behavior awaits manual in-game validation.

## Unreleased — 2026-12-11

### Smart recruitment and population

- Added `SmartRecruitmentEnabled = true` and `ReservePeasants = 10`. Population target is usable farm plots + configured Builder target + independent Archer cap + native Knight escort capacity + current Knights + idle Peasant reserve. The count reads the island's native `Kingdom.characters` registry, counts each resident once, and excludes Beggars.
- AutoBuy now reserves the configured free Peasant count in addition to one Peasant per unclaimed tool. Farmers, Builders and Archers keep their existing role targets and native shop flow.
- Bakery demand is shared across active Bakeries: remaining population deficit minus island-wide bread stock and Beggars already eating, capped by aggregate native shop slots. Beggars assigned to a Bakery remain represented by their bread stock and are not subtracted twice. Bread still costs one coin and transactions preserve the 200-coin AutoBuy reserve.
- `AutoRecruitment` now gates Bakery-based native recruitment. A Harmony guard rechecks the fresh population target immediately before each native `Beggar.ComeToBaker` assignment, counting both Beggars en route and Beggars eating. Already-assigned Beggars finish the native promotion flow; direct coin recruitment is unchanged.
- Bakeries are selected round-robin. The native Baker call interval and capacity remain unchanged. The natural BeggarCamp spawn routine, `MaxBeggars = 20` and one-second camp cadence are not tied to population demand.
- VillageHUD shows current/target population, available Peasants, deficit and recruitment state; Bakery stock remains visible in detailed mode and is appended to the compact population row.
- Limitation: the native Bakery attempts Beggar assignment on its own call interval (20 seconds by default); this feature does not accelerate that native cadence. Beggars already assigned when the target is met are allowed to finish rather than being cancelled or demoted.

### Changed

- Faster Beggar Camps now default to 20 beggars per camp and a one-second native spawn cadence. The old five-second scan is adjusted dynamically; the native tutorial gate, population scan, `SpawnBeggar` flow and recruitment behavior remain in control. A fresh live population check immediately before native spawn withholds creation at the configured cap.
- Existing camps are refreshed from the live Kingdom during the runtime tick, covering save loads and island changes. The interval is configurable from 0.1 to 600 seconds and is interpreted as the total cadence, rather than being added after the native scan.

### Audio investigation

- BepInEx and Unity logs contained no audio errors. AutoDeposit, NPC Banking and Quick Withdraw mutate currency through `Wallet.AddCurrency` / `RemoveCurrency`, which do not call the native pickup, drop or payment sound methods. AutoBuy calls `PayableShop.Pay()` directly; it triggers the native `OnBuy` animator and item particle but bypasses `Payable.PerformPay()` and its `soundOnPay` call. No audio was muted because the inspected code does not establish a repeated sound source; audio events embedded in the shop animation remain a manual-inspection possibility.
- The closed session provides no live `AudioSource` count or frame-time sample, and the existing logs do not record either; source count and audio-related performance impact therefore remain unmeasured.
- No game launch, test, harness, smoke session, gameplay, or save modification was performed for this update.

## 2.1.0-alpha.1 — 2026-12-10

### Added

- AutoBanker now targets a configurable cap of 100 independent Archers plus the available native escort slots of active Knights. Archer/Knight links use one shared reciprocal-link resolver for AutoBuy and the HUD; unclaimed bows and the shared unreserved Peasant pool remain part of the demand calculation.
- Q toggles a persisted Normal (200 coins) / Travel (1000 coins) AutoDeposit threshold. The active threshold is shown with the wallet balance; returning to Normal immediately reconciles surplus only when a unique live Banker is available.
- E performs one exact native Banker-to-player-wallet withdrawal up to the active threshold, limited by available aggregate wallet capacity. The operation preserves every other currency and does not apply AutoBuy's reserve.
- Quick Withdraw now resolves the active locally authoritative player (ignoring the inactive single-player P2 object), records E key-down and block diagnostics, and defers requests while AutoBuy's native transaction is active. Unresolved purchase reservations keep withdrawals fail-closed.
- Coins use a fixed, configurable 0.14 runtime scale on the native Coins bag prefab and active biome swap. Gems remain isolated and Wallet.TotalCapacity remains 10000.
- Native Bakeries are included in round-robin AutoBuy. Bread price is set to one coin, native `Pay()` creates the bread, and stock is reconciled against each shop's own capacity without reserving Peasants. The HUD shows aggregate Bakery stock/capacity when active bakeries are present.
- NPC Banking reconciles active Farmer, Worker and independent Archer wallets at most once per second. It keeps the ceiling of half each wallet's live native capacity, requires a uniquely resolved live Banker, conserves coins, and leaves uncertain or special-unit wallets unchanged.
- The existing money HUD can display important AutoBuy blocking codes alongside AutoBuy and AutoDeposit state.

### Changed

- Bakery products now use product-typed validation in the native transaction callback and before/after stock reconciliation. A malformed or full Bakery is skipped while eligible shops in other categories remain available.
- NPC Banking rollback does not credit the wallet unless the native Banker snapshot is confirmed restored, preventing a speculative refund after a diverged bank balance.
- Documentation records the scope limits for safe exterior Builder dispatch, the full Archer threat coordinator, and resumable Max Upgrade.

### Not implemented in this alpha

- The time-to-threat/retreat safety gate for exterior construction is not implemented. Existing commanded native job dispatch remains unchanged.
- Health/damage-aware Archer target coordination and reliable in-flight projectile reservations are not implemented. Existing opt-in shot-time selection remains disabled by default.
- Max Upgrade is not implemented because no safe native resumable prepayment/queue mechanism was identified for interruptions, destruction, island changes and save reloads.

### Validation

- Release compilation against the locally installed Kingdom Two Crowns Mono assemblies completed with zero warnings and zero errors.
- No game was launched and no automated tests, harness, smoke session, gameplay, or save modification was performed. The installed build still needs the user's manual in-game validation.

## 2.0.0-alpha.1 — 2026-12-09

### Fixed

- BepInEx 5 plugin metadata now uses the valid `System.Version` value `2.0.0`; the package, assembly informational version, and release remain `2.0.0-alpha.1`.
- AutoDeposit reconciles the complete native wallet, including currencies other than coins and gems. Its periodic check runs independently of the capacity update and reports blocked transfers.
- AutoBuy on macOS uses the game's Newtonsoft.Json for the existing campaign ledger. Failed persistence leaves the transaction blocked and reports the operation and exception details.

### Changed

- AutoDeposit now leaves up to 200 coins in the player's wallet; the coin visual scale remains calibrated against 500 coins, so the economic threshold change does not resize coins.
- AutoBuy schedules all three professions in round-robin order and continues within the same evaluation when a shop is full, busy, unavailable or unaffordable. The default check interval is 0.5 seconds, the minimum is 0.1 seconds, and a fully confirmed purchase schedules reevaluation after 0.05 seconds. Planning reuses scene data and native payments remain serial.

### Added

- AutoDeposit transfers only the exact player-coin surplus above 200 into the native Banker. Gems and player progress are preserved; bank resolution failure leaves the wallet untouched.
- AutoBanker derives Farmer demand from usable plots, targets 100 Builders by default, and uses the remaining unreserved Peasants for Archers. Each outstanding tool or pending purchase reserves one Peasant.
- AutoBanker retains island-day spending totals for diagnostics, with no daily spend gate. Native reserve, stock capacity, serial transaction confirmation and persistence checks remain active.
- VillageHUD shows available villagers, Farmers / plots, Builders / 100, Archers with Knight followers, shop tools, wallet/bank totals and automation states in its pixel-text layout.
- Frame-scoped shared Unity scene scans reduce repeated queries and use unsorted Unity 6 APIs on the macOS Mono build.

### Preserved

- Existing Larger Camps, Better Knights, Compact Archer Defense, Worker Distribution, Enhanced Statues, Wall Integrity & History, DayClock, and established tuning values.
- Collector gameplay and SmartKnightFormationPlanner remain excluded.

### Validation

- The corrected macOS Apple Silicon Release build is recorded in `MACOS_PORT.md`.
- The last gameplay logs confirmed plugin initialization, a live Banker balance, and world authority. The economy fixes are compiled against Steam build `27257709`. Deposit, purchase and ledger write confirmation await manual play.

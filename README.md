# Better Kingdom 2.6.0-alpha.1

This alpha continues the v1.9.63 source baseline on `macos-port`. BepInEx metadata uses the valid numeric version `2.6.0`; the package label is `2.6.0-alpha.1`. The installed target is Kingdom Two Crowns 2.5.3, Steam build `27314101`, Unity `6000.3.8f1`, Mono on Apple Silicon. The 2.6 structural changes, evidence and manual validation limits are recorded in [MACOS_PORT.md](MACOS_PORT.md). The game was not started for this build.

Standalone BepInEx plugin for Kingdom Two Crowns. The Windows build targets BepInEx 6 IL2CPP and .NET 6; the experimental macOS alpha targets BepInEx 5 Mono and .NET Standard 2.1. Both use Harmony and have no compile-time dependency on another mod's DLL.

This repository contains source, tests and mod-owned artwork. It does not contain the game, BepInEx, generated interop assemblies, saves, active user configuration or third-party mod binaries.

## Feature status

| System | Current status |
|---|---|
| VillageHUD | Cached pixel-art renderer shows population, Cliff side and left/right army counts at top left, with bank/coins/gems and stable automation activity at bottom left. Currency sampling is independent of slower population sampling; unchanged text does not regenerate its texture. `HUD.Scale`, `HUD.Opacity` and `HUD.DetailedMode` remain configurable. Placement and Retina readability still need manual in-game review. |
| DayClock and Fast Time | Guarded integrated clock suppresses itself when the original DayClock plugin is present and shows the active simulation multiplier. Configurable T cycles native offline time through 1×, 2× and 5×; it resets on pause/menu, transition, island change, multiplayer or gameplay exit, and never saves the speed. 10× is capped because the Unity fixed-step physics load rises with simulation scale. |
| AutoBanker | Native serial purchases prioritize Farmers → Archers → per-side Pikemen/Ninja → Builders (50). If a priority shop is unavailable, full, occupied or unaffordable, the planner can continue to another eligible shop in the same pass; payment remains serialized and ledger-backed. Per-shop product counts update from lifecycle hooks in O(1); native `PayableShop.GetItemCount()` still controls capacity. Full `Droppable`, shop and Archer-repair scans run every 30 seconds. Smart recruitment counts usable plots, builders, independent Archers, Knight escorts, Knights and supported specialists; it reserves no extra Peasants. Bakery recruitment remains native and fills population demand after tool demands. A shared native `Kingdom.characters` snapshot now supplies both population and specialist side counts. AutoBanker purchases default to disabled. |
| Specialist recruitment | When native sided Pike or Ninja shops identify one unambiguous culture, AutoBuy maintains 10 specialists per supported side, counting both living units and unclaimed tools. Recruitment, promotion, side assignment and equipment remain native. Ambiguous or invalid native identity fails closed and does not block other professions. |
| AutoBanker baseline runtime evidence | The 2026-11-28 v1.9.63 BepInEx log contains 102 confirmed purchases and exact bank/wallet reconciliation. It predates this alpha's no-ceiling rules and is historical baseline evidence only; it does not validate the current code. |
| Army wall defense | Corrects independent Archer wall targets through the native target method and clamps only native Knight `GoToWall` destinations to collider-safe wall geometry. Shared wall bounds are cached per side and invalidated by native wall changes. Native archer distribution can rebalance only in safe contexts; native Knight distribution is requested only when every Knight is stationary, uncommitted and both normal portal sides are active. Knight escorts stay linked. Hunting, towers, fleeing, embark, manual commands and combat remain native. Gameplay behavior still needs manual validation. |
| Smart Archer target selection | Existing shot-time selector remains opt-in and disabled by default. It does not provide the requested health/damage-aware threat coordinator or projectile-in-flight accounting. |
| SmartWorkers | Geographic distribution and the existing player-commanded native job dispatcher remain. A travel/retreat/wave-aware exterior construction safety gate was not implemented; the existing dispatcher is not claimed to be safe under all night and Blood Moon conditions. |
| Max Upgrade | Not implemented. No resumable, pre-paid native upgrade queue was identified that could safely reconcile interruptions, destruction, island changes and save reloads. |
| Army / Knights | Native Army tuning hooks are included. Native Knight formation and commands are retained. The separate SmartKnightFormationPlanner source is not compiled into this DLL. |
| Enhanced Statues | Included behind a master gate and native campaign blessing checks. Archer precision, Farmer work time, Builder wall maximum HP and Builder repair time are configurable. The Archer values are native perfect-shot probability settings, not guaranteed hit rates. No custom Knight-statue tactical bonus is claimed. |
| Wall integrity/history | Included. The HUD reads native wall state and destruction history hooks; repair behavior remains native. Validate values and repair visibility in the target game. |
| Wallet and coin-bag visual | Q toggles a persisted AutoDeposit threshold between 200 and 1000 coins. E withdraws available native Banker coins up to that threshold, bounded by total technical wallet capacity; it does not use AutoBuy's bank reserve. The shortcut targets the active local player, queues behind a live AutoBuy transaction, and logs block reasons. AutoDeposit still deposits surplus only when a live bank is available. Wallet capacity remains 10000 and coin visuals use a separate fixed runtime scale of 0.14; gems are isolated from scaling. |
| NPC Banking | Reconciles Farmer, Worker and independent Archer coin wallets at most once per second; each retains the ceiling of half its actual native capacity. Only an unambiguous active Banker is used. Knight/escort, player, special-unit and ambiguous wallets are excluded. Transfers are verified and rollback is conservative; these paths need manual gameplay validation. |
| Performance diagnostics | Optional profiler overlay toggles with `Diagnostics.PerformanceOverlayKey = P`. It reports frame percentiles, managed heap/GC counts, measured module CPU, scene scan/cache statistics, validated NPC count, island/wallet context and Fast Time. When enabled, it enumerates this Unity player's actual native profiler handles and records up to 12 numeric time/bytes/count markers from relevant engine categories; no exact marker names are assumed. Profiling is off by default. The key is left to native DebugTools when its P pause handler is active. |
| Larger Camps | Native camps default to 20 beggars and one spawn per second. Existing camps are refreshed after playable world loads and island changes. The native tutorial gate and beggar recruitment remain active; a live pre-spawn guard prevents exceeding configured capacity. |
| Economy audio | Currency transfers do not call native pickup/drop/payment audio. AutoBuy uses native `PayableShop.Pay()` and its `OnBuy` animator but bypasses `Payable.PerformPay()` / `soundOnPay`. No audio suppression is installed without a demonstrated repeated source; animation-embedded events and live `AudioSource` count still need in-game inspection. |
| FPS cap | Not included. Better Kingdom does not set Application.targetFrameRate or QualitySettings.vSyncCount and does not install an F10 cap handler. The opt-in profiler is diagnostic only. |
| Collector system | Collector AI, shop, bag, economy, NPC, graphics and persistence files remain in the source tree, but are excluded from the main project's explicit Compile list. The integrated shop and standalone prototype are not active features of this DLL. Collector recruitment, purchases, collection and Banker deposits are not provided by v1.9.63. |
| macOS | `macos-port` targets BepInEx 5.4.23.6 and the installed Mono assemblies. The 2.6.0-alpha.1 Release DLL is built against the local game and installed with persistent plugin/config/Git backups and a restore script. The game was not launched and no automated tests were run. |

## 2.6.0-alpha.1 implementation

- Builder target is 50. Existing excess Builders are untouched; Hammer demand is zero while existing Builders and outstanding Hammers meet or exceed 50.
- AutoBuy priority is Farmers, Archers, per-side Specialists, then Builders; each unavailable profession is skipped while other eligible native shops continue. Bakeries remain the population-recruitment fallback. Native transaction serialization, confirmation, persistence, reserve and rollback are unchanged.
- Pike/Ninja population counts reuse the already scheduled `Kingdom.characters` population snapshot rather than independently enumerating the full character registry. Sided shops are discovered from the current native shop registry.
- HUD population/army/Cliff state is sampled separately from currency. Fit/wrap calculations use reusable/static data and unchanged cached text avoids texture replacement. Currency changes still rebuild only the economy display.
- Army-side rebalance requests are conservative native calls with safe-state, threat/portal, cooldown, Knight commitment and stationarity gates. Unit AI, movement, attack and escort links remain native.
- Runtime logs show four Unity unused-asset unloads of 26.70–38.14 ms, with 22.63–27.83 ms inside `MarkObjects`. They confirm main-thread Unity asset-unload stalls in that historical session; they do not prove that Unity unloading is the cause of the frequent stutter the user reported. Better Kingdom CPU/GC contribution remains unmeasured.
- Registry repair cadence is bounded at 30 seconds and product discovery is phase-offset. Routine AutoBanker diagnostic serialization/flush occurs at most every 15 seconds; transaction ledger durability remains synchronous before payment.
- Experimental profiler handles are discovered and recorded only when the optional profiler is enabled. No game session, tests, harness, smoke run or live performance capture was performed.

## 2.5.1 performance bottleneck elimination

### 2026-12-14 performance follow-up

- AutoBanker diagnostic summaries now sample every 15 seconds instead of every second. Routine block/summary records stay in the bounded buffer; ordinary file flushes are limited to once per 15 seconds. Transaction-ledger persistence and immediate exception/failure diagnostics remain synchronous.
- Scene repair scans for native shop products, shop components, Archer membership, and NPC wallets now run every 30 seconds. Add/remove, pickup, wallet currency, enable/disable, promotion and demotion hooks still update normal runtime state immediately.
- Wall-health diagnostic logging is throttled from 5 to 30 seconds while HUD sampling/drawing remains unchanged. Army defense summaries reuse their two side accumulators instead of allocating two objects per report.
- Registry safety scans are still linear in scene/entity count. Normal reads and native event hooks keep their existing complexity; missed lifecycle callbacks may remain unreconciled for up to 30 seconds. No profiler data was available to claim FPS or P95/P99 gains.

- AutoBanker no longer iterates every tracked product for each eligible shop on each evaluation. The product lifecycle registry keeps O(1) tool/bread counts per shop; add/remove/pickup events are O(1). A full O(D) `Droppable` reconciliation runs every 30 seconds. The first repair pass remains phased 4 seconds after startup seeding.
- Arrow damage ownership now resolves `arrow.archer`'s GameObject directly through an O(1) cache, removing one per-hit `GetComponent<Archer>()`. The O(1) membership cache itself was introduced in 2.5.0; its O(A) authoritative repair refresh runs every 30 seconds, and ambiguous owners use the exact prior lookup as a safe fallback.
- Bakery assignment reads the native shop stock once per synchronous batch instead of once for each assignment. It still rechecks each Beggar's eligibility and uses native `ComeToBaker` / `AddBeggar`; the installed method bodies show those calls do not mutate shop slots inside the batch.
- Performance reports now include active island and Player 1/2 coin counts with the existing population and Fast Time context. The profiler remains disabled by default.
- Unity 6's installed `UnityEngine.CoreModule.dll` exposes `Unity.Profiling.ProfilerRecorder` and runtime handle enumeration APIs. No game session was available to confirm which native marker handles are exposed in this player, so no guessed marker names or recorder were enabled.
- `IndependentArcherWallCorrection`, native AI, Physics2D, CurrencyBag, rendering and audio were left behaviorally unchanged: available static inspection did not establish equivalent optimizations for those paths. No runtime FPS, P95/P99, CPU, GPU or GC improvement is claimed.

## 2.5.0 native hot-path pass (baseline)

- AutoBanker now separates active shop-linked product reservations from the native slot count, fixing the native `GetItemCount()` radius-pruning mismatch while reducing full-scene inventory scans to one repair pass every eight seconds.
- Arrow damage tuning uses an O(1) membership cache updated by native `Kingdom.AddArcher`/`RemoveArcher` callbacks and refreshed from `Kingdom.Archers` every eight seconds. Both changes have independent fallback toggles under `NativePerformance`.
- Prior optimizations for Bakery candidate selection, Mono no-argument reflection, wall component lookup, NPC Banking buffers and wallet cleanup remain.
- Physics sleeping, base NPC AI, pathfinding, rendering/audio, and wallet coin rigidbodies were inspected but left unchanged where static equivalence was not demonstrated. No game profiling or gameplay validation has been performed for this alpha.

New settings: `NativePerformance.EnableShopProductRegistry = true` and `NativePerformance.EnableArcherMembershipCache = true`. Disable either while the game is closed to use its compatibility path.

## 2.3 configuration additions

- `HUD.Scale = 1.0` and `HUD.Opacity = 0.9`
- `Diagnostics.EnablePerformanceDiagnostics = false`
- `Diagnostics.PerformanceOverlayKey = P`; the overlay can start temporary collection when profiling is otherwise disabled. The native DebugTools pause handler owns P whenever that component is active; set another key in that case.

## Earlier 2.2 configuration additions

- `FastTime.EnableFastTime = true`
- `FastTime.FastTimeKey = T`
- Fast Time cycles 1×, 2×, 5×, then 1×; active speed is not persisted.

## 2.1 configuration additions

- `AutoBanker.IndependentArcherCap = 100`
- `AutoBanker.SmartRecruitmentEnabled = true`
- `AutoBanker.ReservePeasants = 0`
- `AutoBanker.AutoRecruitment = true` enables native Bakery-based automatic Beggar recruitment; direct player recruitment with coins remains native.
- `Economy.TravelMode = false` selects Normal (200 coins); `true` selects Travel (1000 coins).
- `Economy.WalletModeToggle = Q`
- `Economy.QuickWithdrawKey = E`
- `Economy.CoinBagScale = 0.14`
- Existing player capacity remains `10000`; the active bank reserve remains `200`. The active local configuration keeps the previously enabled AutoBanker, AutoRecruitment, automatic purchases, persistence and AutoDeposit settings.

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

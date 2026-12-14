# macOS Apple Silicon port status

# macOS port delivery — Better Kingdom 2.6.0-alpha.1

## Better Kingdom 2.6.0-alpha.1 — 2026-12-14

### Target and evidence

- Installed target: Kingdom Two Crowns `2.5.3`, Steam build `27314101`, Unity `6000.3.8f1`, Mono. The executable is a universal Mach-O with `arm64` and `x86_64` slices. The active macOS process check was empty before build/install.
- Source branch: `macos-port`; source baseline HEAD at task start: `e9d776263d1236c8e894ca5328d71dbd0bc12b07`. No changes were made to `main` and no force-push was used.
- Historical `Player.log` contains four Unity unused-asset unloads taking `38.137542`, `26.700792`, `34.095167`, and `35.115333` ms. `MarkObjects` accounts for `27.827416`, `22.630375`, `26.889959`, and `25.160834` ms respectively. These are confirmed main-thread Unity asset-unload stalls in that session. They do not prove Unity cleanup caused every reported stutter, and the log predates 2.6.
- No profiler aggregates are present in the existing logs. We cannot confirm GC, Better Kingdom CPU, physics, audio, projectiles, CurrencyBag or native AI as the cause of the recurring stutter. No FPS, CPU, GPU, GC or energy improvement is claimed.
- Local Unity `UnityEngine.CoreModule.dll` metadata confirms `ProfilerRecorderHandle.GetAvailable(List<...>)`, recorder construction from a handle, `GetDescription`, numeric units and sample access. 2.6 now enumerates markers dynamically only when its optional profiler starts; available names and values were not observed because the game was not started.

### Implemented changes

- Builder target defaults to 50. AutoBanker computes Hammer deficit against living Builders and unclaimed Hammers; excess Builders are untouched.
- Purchase priority is Farmers → Archers → sided Pike/Ninja specialists → Builders, with current unavailable/full/busy/too-expensive shops skipped so another eligible category can proceed. Native payments remain serialized and persistently reserved/confirmed before the next transaction. Bakery recruitment remains native and follows the tool categories in purchase selection.
- `SpecialistPopulationResolver` now consumes specialist counts from the existing cached `Kingdom.characters` snapshot. This removes its second island-wide character enumeration (previous cadence up to every 0.75 seconds); the shared resident scan runs on its existing 0.45-second cache. Sided shop resolution and culture disambiguation remain dynamic.
- Native Pike/Ninja targets default to 10 on each supported side; unclaimed tools count against the deficit. Native shops, promotion, side assignment, equipment use and death remain game-owned. Ambiguous culture or invalid side/component identity fails closed.
- Free Archer redistribution is requested only in safe gameplay with both ordinary portal sides active and a meaningful native-available side imbalance; native distributor, AI and movement remain authoritative. Knight redistribution is further gated on every Knight being native-stationary and not committed to combat, control, a formation, a target, or embarking. `Knight.IsStationary` is private in the installed Mono assembly and is invoked through the compatibility accessor; inability to resolve it withholds redistribution.
- Compact HUD text now includes stable left/right army labels and retained Cliff side after destruction. Currency and population refresh independently; range-based text wrapping reuses a static layout list, and economy panel width uses fixed arguments instead of allocating a `params` array per change.
- Routine AutoBanker summary writes are sampled and flushed at most every 15 seconds. The durable ledger reservation before native payment, confirmation, reconciliation, rollback and immediate error records remain synchronous.
- Native shop/product/Archer repair scans remain 30 seconds; initial product reconciliation is offset from shop seeding. No generic task queue or per-frame budget was added because urgent transaction, player input and defensive behavior must remain prompt and the logs provide no runtime costs for scheduling them.

### Build, install, backup and validation

- BepInEx metadata version: `2.6.0`; distribution version: `2.6.0-alpha.1`. Release target: `netstandard2.1`, compiled against installed BepInEx 5.4.23.6 and the local Unity 6 / `Assembly-CSharp.dll` Mono assemblies.
- Build output: `/tmp/betterkingdom-2.6.0-alpha.1-release/BetterKingdom.dll`. The Release build completed with zero warnings and zero errors after fixing the string-range width overload and using the cached Mono private-method accessor for Knight stationarity.
- Release DLL SHA-256: `2f7bed60d578aab21eef794ff26c2bd546424493bde791f290e2d27f6fc45ba1`; matching `.deps.json`: `07293df69eb8f07ca1339a14e3222ab362b883722c5607fd7a020b358ae04616`. The installed files hash-identically to the Release output.
- Installed plugin directory: `~/Library/Application Support/Steam/steamapps/common/Kingdom Two Crowns/BepInEx/plugins/BetterKingdom/`. Recursive plugin discovery found exactly one `BetterKingdom.dll`; its installed SHA-256 is `2f7bed60d578aab21eef794ff26c2bd546424493bde791f290e2d27f6fc45ba1`.
- Active config contains `WorkerTarget=50`, `EnableSpecialistAutoRecruitment=true`, `SpecialistTargetPerSide=10`, and preserves `BankReserve=200`, `ReservePeasants=0`, `IndependentArcherCap=100`, `PlayerBagCapacity=10000`, camps `20/1s`, `CoinBagScale=0.14`, and the Q/E/T shortcuts. Config SHA-256 after update: `1d78134c8af8da0fba42620c9e6be0065d6275265711e83346e3d5081c762f9e`. The config diff contains only the version comment, WorkerTarget and the two specialist entries.
- Persistent backup: [`BetterKingdom-2.6.0-alpha.1-before-install-20261214-214750`](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.6.0-alpha.1-before-install-20261214-214750>). It contains the pre-install plugin directory (`BetterKingdom.dll` SHA-256 `c1689218150f44e67e7ae234e386fa4e8c647c700cdc90fd8b589b96d6992ba7`; `.deps.json` `8509801bb4d92791c5b3ec87540f945e8f036ebfe837af50f5362f52f5a7ed97`), original config (SHA-256 `34f1ae4bbe680ed4406cb61a73a3f35429649c5484287fd75fc598bf73697ccd`), and the complete Git bundle for baseline `e9d776263d1236c8e894ca5328d71dbd0bc12b07` (SHA-256 `4bccfd0e0c04ec24ac2ea3801c1bab220766e33f9f9d20c63b9f7129958b4ce4`). `restore.sh` restores plugin+config only after the game is closed and refuses to run while `KingdomTwoCrowns` is active.
- The active config changes only `WorkerTarget=50`, adds `EnableSpecialistAutoRecruitment=true` and `SpecialistTargetPerSide=10`, and updates its plugin/version comments. All other preferences are preserved.
- No game launch, automated tests, harness, smoke run or live profiler collection was performed. No saves or Unity assets were modified. Manual validation remains necessary for AutoBuy priority under live shop states, actual Pike/Ninja culture/side recruitment and replenishment, army retreat/escort behavior, HUD clipping/Retina placement, and subjective frame-time impact.

## Historical delivery: Better Kingdom 2.5.1-alpha.1

## Runtime evidence

- Baseline: `1888b9db08e98cb588a30c3671c6ca1bb86aa385`, branch `macos-port`. Installed game: Kingdom Two Crowns 2.5.3, Steam build `27314101`, Unity `6000.3.8f1`, Mono, Apple Silicon. The originally requested 2.5.1/build 27203942 is no longer installed.
- Implementation source commit: `0378b0984ca6bd5fa84a759d5c6cdb5c344e27bc` (`perf: eliminate Better Kingdom hot-path traversals`).
- The game process was closed during analysis and remained closed for installation. The available BepInEx `LogOutput.log` is dated 2026-12-11 22:22:31 (89,829 bytes). It has no `Better Kingdom performance` aggregates or ProfilerRecorder marker inventory for the installed 2.5.0 plugin. Existing evidence therefore cannot identify CPU, GPU, Physics2D, AI or GC as the live bottleneck. No FPS, frame-percentile, energy or memory improvement is claimed.
- The installed `UnityEngine.CoreModule.dll` exposes public `Unity.Profiling.ProfilerRecorder`, `ProfilerCategory`, and `ProfilerRecorderHandle.GetAvailable` APIs. API presence is verified from local assembly metadata; actual marker handles are only enumerable in a running player. With the no-launch constraint, no marker strings were guessed and no native recorder was added.

## Changes and acceptance characteristics

| Method / path | Concrete repeated work before | After and frequency | Complexity and allocations | Behavioral risk and fallback |
|---|---|---|---|---|
| `NativeShopProductRegistry.TryGetCounts` → AutoBanker shop evaluation | For each eligible shop in a routine AutoBuy evaluation (normally every 0.5 s), walked and revalidated every product linked to that shop. | Reads precomputed per-shop tool/bread counts in O(1). Add, pickup, disable and removal callbacks update in O(1). Full scene reconciliation remains O(D) at startup and once per 30 s; its first repair is 4 s after initial seed. The separate native shop repair is every 30 s. | Removes repeated per-product Unity/native property and identity checks. The old dictionary enumerator did not allocate a per-call heap object, so no managed allocation reduction is claimed. | Lifecycle/cache drift could change reservation counts. The code fails closed on identity/type ambiguity. `NativePerformance.EnableShopProductRegistry=false` selects the old compatibility scene scan. Native shop capacity, price, payment and transaction confirmation remain live. |
| `ArmyTuning.PrepareArrowDamage` owner resolution | Every arrow damage hook called `arrow.archer.GetComponent<Archer>()`; membership then used the 2.5.0 O(1) cache when ready. | Looks up the owner GameObject ID in a second O(1) map per hit. `Kingdom.AddArcher`/`RemoveArcher` maintain both indexes; authoritative `Kingdom.Archers` refresh stays O(A) every 30 s/context change. | Removes one per-hit component lookup; no per-hit collection or managed allocation was added. Refresh remains O(A) and allocates only on the existing bounded refresh path. | Stale or duplicate-component ownership could misclassify damage. Pointer and GameObject identity are verified; duplicate Archer components use the previous GetComponent plus membership/native-list fallback. `NativePerformance.EnableArcherMembershipCache=false` selects the compatibility path. |
| `BakeryIntegration` synchronous assignment batch | Read `PayableShop.GetItemCount()` once before the batch and again at the start of each assignment: up to R+1 native slot scans for R assignments. | Reads native stock once per batch; live Baker reservation count and Beggar eligibility are still checked per assignment. | Native slot scan count changes from O(R) calls (each inspecting C slots) to one call: O((R+1)C) becomes O(C+R) for stock plus assignment bookkeeping. No managed allocation reduction is claimed. | A concurrent slot mutation mid-batch could stale the initial count. Unity executes this synchronous loop on its main thread; local Mono IL confirms `ComeToBaker` and `AddBeggar` only update BeggarCamp/Baker reservations. Next batch reads stock again. |

No shared global budget scheduler or generic AI throttling was added. Input is checked per frame; AutoBuy transactions, Quick Withdraw, NPC Banking, and defensive reactions retain their existing prompt/authority checks. Shop/product maintenance is phase-offset, while population and wallet snapshots retain their existing bounded invalidation intervals. The rest of the requested hot paths were audited: no behavior-equivalent change was justified for native AI, Physics2D, CurrencyBag, Unity object lookup lifetime, or Mono reflection caches.

## Build, install, and recovery

- BepInEx metadata version `2.5.1`; package/informational version `2.5.1-alpha.1`.
- Release build targeted `netstandard2.1` and used the installed BepInEx 5.4.23.6 and local Unity/Assembly-CSharp Mono assemblies. Build output: `/tmp/betterkingdom-2.5.1-alpha.1-release/BetterKingdom.dll`; compiler result: 0 warnings, 0 errors. DLL SHA-256: `ff94a842815dc52b7636241f0665fceeed947526cd765bf40069bf15d8feac07`. Dependency manifest SHA-256: `8509801bb4d92791c5b3ec87540f945e8f036ebfe837af50f5362f52f5a7ed97`.
- Installed only `BetterKingdom.dll` and its matching `.deps.json` to `BepInEx/plugins/BetterKingdom/`. A recursive plugin scan found exactly one `BetterKingdom.dll`. The active config stayed byte-identical (SHA-256 `de8039e0d48411b32b21a20802d2c4535e092f09be5e9a14f4e64be8de83349e`); all gameplay settings were preserved.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.5.0-alpha.1-before-2.5.1-alpha.1-20261212`. It contains the prior plugin directory, active config, `SHA256SUMS`, and [`restore.sh`](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.5.0-alpha.1-before-2.5.1-alpha.1-20261212/restore.sh>), which refuses to restore while the game is open. Original DLL/deps/config hashes are recorded in that manifest.
- No saves or Unity assets were modified. No game launch, automated tests, harness, smoke run or gameplay session occurred. Manual validation remains for Harmony/lifecycle behavior, product reservation reconciliation, arrow owner mapping, Bakery batch stock, and the new profiler context line.

## Better Kingdom 2.5.1-alpha.1 performance follow-up — 2026-12-14

### Runtime evidence

- The Kingdom process was closed (`pgrep -x KingdomTwoCrowns` returned no game process). Existing BepInEx/Unity logs show no performance aggregates; `EnablePerformanceDiagnostics=false`. CPU/GPU/Physics2D/AI/GC bottleneck attribution, live `sample`/`vmmap`, active Rigidbody counts and ProfilerRecorder markers therefore remain unknown.
- Local Unity 6 managed metadata exposes ProfilerRecorder and runtime handle enumeration, but available marker names/functionality could not be enumerated without a running player. No names were guessed. Static `Assembly-CSharp.dll` IL shows `Scanner.ScanClosest` uses `Physics2D.OverlapArea` with a reusable `Collider2D[]`; native `TargetCacher` nearest-target methods still walk registered lists. Replacing those scans would need live-position ordering and native filter parity, so they remain native.
- The existing `SectorManager`/`WorkerDistribution.FindSector` uses ordered X intervals with binary lookup. No additional N×N plugin scan was found in the audited paths.

### Optimizations and acceptance characteristics

| Method | Before → after | Frequency / complexity | Allocation change | Risk / disable behavior |
|---|---|---|---|---|
| `AutoBankerSmokeLog.BeginCycle`, `WriteSummary`, `Blocked`, `FlushIfDue` | 38-field summary and routine blocker flushes forced synchronous file writes on the main thread; summaries sampled at ~1-second intervals. Now summaries sample every 15 seconds; routine state is buffered and flushed no more often than every 15 seconds. | Per tick: constant sampling check, no routine file write. Summary remains O(K) per 15 seconds; K is 38 keys. | About 15× fewer summary constructions/flush opportunities; routine blocker file-string/append work removed. | Routine diagnostic tail may be lost on crash (up to 15 seconds). Error/failure diagnostics and financial ledger reservation/commit writes remain immediate. No gameplay setting toggle; existing optional profiler remains off. |
| `NativeShopProductRegistry.Maintain` | Broad global `Droppable` scan repair every 8 seconds → every 30 seconds. | O(D) scan count drops from 450 to 120 per hour (about 73% fewer). Immediate AddItem/pickup/enable/disable events remain O(1). | Fewer Unity result arrays and scan-loop work; lifecycle event allocations unchanged. | Missed lifecycle callback can remain stale until 30-second repair. Existing `NativePerformance.EnableShopProductRegistry=false` selects compatibility path. |
| `NativeShopRegistry.TryGetShops` | Scene-wide shop repair every 8 → every 30 seconds. | O(S), 450 → 120 repairs/hour. Awake/OnDestroy update normal membership. | Fewer Unity result arrays, component checks and list-prune passes. | Missed callback repair can be delayed by 22 extra seconds. No separate toggle. |
| `NativeArcherMembershipRegistry.Refresh` / `ArmyTuning.PrepareArrowDamage` | Authoritative O(A) repair every 8 → every 30 seconds; event-updated O(1) hit lookup remains. | 450 → 120 repair walks/hour; ordinary hit check is still O(1). | Fewer native list copies and backing-array allocations on refresh; none added to arrow hits. | Missed membership event can remain stale until repair. `EnableArcherMembershipCache=false` retains native `Contains` fallback. |
| `NpcBanking.Tick` | Scene-wide Wallet reconciliation every 15 → 30 seconds; per-frame queue processing remains capped at 16. | O(W), 240 → 120 repair walks/hour. Currency, Wallet lifecycle and role-change hooks enqueue immediately. | Fewer global Wallet result arrays and scans. | A missed event on an already-existing wallet can delay reconciliation by at most 30 seconds. No change to transfer amount, reserve, conservation, rollback or transaction checks. |
| `VillageHUDRenderer.ReportWallHealthDiagnostic` | Informational log every 5 → 30 seconds during changes. HUD sample/draw cadence unchanged. | O(1) throttle check; at most 0.2 → 0.033 records/sec. | About 83% fewer changed-state diagnostic strings/log writes under continuous damage. | Slower wall-health log detail only; HUD remains current. |
| `IndependentArcherWallCorrection.LogArmyDefenseDiagnostics` | Two new side-summary objects per report → reused static accumulators. | Same O(A+K) scan and report cadence. | Two managed objects per army summary removed. | No behavioral change; summary is Unity-main-thread only; no toggle. |

These are structural frequency/allocation changes, not runtime benchmark results. Targets of 500–1000 NPCs, 170+ Archers, 60 FPS and lower P95/P99 remain unverified. Unity AI, physics, currency bodies, rendering, movement, combat and economy were not throttled or modified.

### Build, install, and recovery

- Source remains distribution `2.5.1-alpha.1`, BepInEx metadata version `2.5.1`; Release was built against the currently installed Kingdom Two Crowns 2.5.3/build 27314101 Unity 6000.3.8f1 Mono assemblies. The game was not started; automated tests, harnesses and smoke runs were not run.
- Backup, artifact hashes, install result, commit and push are recorded in the delivery note added after installation.

## Native Engine Performance Overhaul — 2.5.0-alpha.1 — 2026-12-12

### Target and baseline

- Installed target: Kingdom Two Crowns 2.5.3, Steam build `27314101` / revision `25987`, Unity `6000.3.8f1`, Mono on Apple Silicon. BepInEx is 5.4.23.6.
- Source baseline: v1.9.63, commit `97b44ade93cb075121041aeadeeb6856eabdb780`, branch `macos-port`. The recovery bundle for Better Kingdom 2.4.0-alpha.1 is `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.4.0-alpha.1-baseline-before-2.5.0-20261212/betterkingdom-macos-port-97b44ad.bundle`, SHA-256 `9dffe5733fea4155f9726ae0c7a9459cccb70a443f5f6c2345c9e040d3dc1cf8`.
- Native analysis reads the installed `Assembly-CSharp.dll` with the Mono.Cecil copy already present in BepInEx. This is static IL inspection; the game code was not executed.
- The game process was closed during build and install. The game was not started, no automated tests/harness/smoke run was performed, no saves or Unity assets were modified, and no new app/tool was installed.

### Implemented Better Kingdom hot-path changes

| Area | Status | Before → after | Frequency / bound | Native behavior retained |
|---|---|---|---|---|
| AutoBanker shop products | **IMPLEMENTED** | `Droppable` scene-wide discovery on every AutoBuy stock evaluation → lifecycle-maintained shop-linked product registry with repair reconciliation. | Per evaluation work is proportional to products attached to the active target shops, `O(T)`; O(1) updates on AddItem, pickup and enable/disable. Full `Droppable` scene scan is bounded to every 8 seconds, plus scene/island context changes. | Native `PayableShop.GetItemCount()` still provides current slot capacity and performs its native >3-unit X-distance pruning. Product reservations separately count active, unpicked products whose `parentShopRef` still points at the shop, including drifted products. Native payment, product callback, price, bank/wallet reconciliation, persistence and rollback remain live. |
| Arrow owner membership | **IMPLEMENTED** | `Kingdom.Archers.Contains(owner)` list walk for every damage multiplier adjustment, `O(A)` per eligible impact → dictionary membership lookup, `O(1)`. | Native collection seed / repair refresh is `O(A)` once on use or context change and every 8 seconds; native AddArcher/RemoveArcher hooks maintain changes between refreshes. If disabled/unavailable, it falls back to native `Contains`. | The actual `Kingdom.Archers` collection is still the source. Damage formula, eligibility, trajectory, fire rate, hit filtering and damage timing are unchanged. |
| Toggle gates | **IMPLEMENTED** | No independent controls for these two changes → per-setting `NativePerformance` switches. | `EnableShopProductRegistry=true`; `EnableArcherMembershipCache=true`; both can be disabled while the game is closed and use compatibility paths. | No global Harmony hook removal or broad performance mode was added. |
| Native CurrencyBag | **NOT IMPLEMENTED** | No modification. | — | Native per-currency `Stack<BagCurrency>` pooling is already present; no `BagCoin` type exists in this build's assembly. Coin count, object scale `0.14`, gems, Rigidbody2D, colliders and bag visuals remain unchanged. |
| Native AI, movement, physics, rendering/audio | **NOT IMPLEMENTED** | Inspected, no behavior-equivalent structural change established from static source alone. | — | Native `Update`/state machine, path blocker, collision, animator, sound and quality behavior are untouched. |

| Subsystem | Status | What 2.5 changes | Remaining validation / risk |
|---|---|---|---|
| Physics2D | **NOT IMPLEMENTED** | No queries, contact filtering, body sleeping, collision layers, fixed timestep or solver settings changed. | Physics profiling and collision/wake behavior need a live gameplay capture before changes. |
| Currency simulation | **PARTIAL** | Native pooling was inspected; Better Kingdom now fixes only the AutoBanker product inventory semantic mismatch. | No wallet coin rigidbody, collision, sleep, visual spawn/despawn or bulk transfer changes. |
| NPC AI | **PARTIAL** | The per-arrow native Archer membership lookup is cached; other existing Better Kingdom population/recruitment optimizations remain. | No native NPC scan throttling, shared threat snapshots, spatial index or reaction-delay change. |
| Movement/pathfinding | **NOT IMPLEMENTED** | Duplicate-looking `SetGoal` calls were kept because they update native goal/Haglet/wait state. | No pathfinding cache, arrival shortcut, movement throttling or 5×-specific adjustment. |
| Combat/projectiles | **PARTIAL** | Owner-membership check is O(1) with lifecycle updates and bounded native refresh. | Projectile pooling, flight checks, target selection, collision, damage timing and cadence remain native; 100+ Archer gameplay still needs manual profiling. |
| Rendering/animation | **NOT IMPLEMENTED** | No culling, animator, batching, sorting, quality or HUD sampling changes. | Need a frame/GPU capture before changing off-screen work. |
| Managed/native memory | **PARTIAL** | Product and archer identity registries reuse bounded dictionaries/lists; previous 2.4 buffer/allocation improvements remain. | No claim of lower native memory or total allocations; verify cache sizes and GC in live profiler. |
| Audio | **NOT IMPLEMENTED** | No source suppression, sound rate limit or native audio modification. | The requested static assembly/logs did not prove repeated automated transfer sounds or live source contention. |
| Fast Time | **PARTIAL** | Existing guarded 1×/2×/5× controls and unscaled automation schedules remain unchanged. | No change to native systems that scale with time or to physics-step scheduling; validate 5× behavior manually. |
| AutoBanker/NPC Banking | **PARTIAL** | AutoBanker now distinguishes outstanding products from native shop slots; payment, reserve, reconciliation and rollback remain. | NPC Banking was not changed; verify AutoBuy after drifted/unpicked products and island transitions in a manual save copy. |
| Adaptive budget/profiling | **PARTIAL** | Existing opt-in profiler and bounded module schedules remain; no new shared scheduler or profiling claim. | No P50/P95/P99, CPU, allocations, GPU or power measurements were available. |

### Static findings and deferred subsystems

- `PayableShop.GetItemCount()` is a native slot count, not a count of every live shop-linked product. Its 69-instruction body checks the local world-authority flag and, with authority, clears `_items[i]` for picked-up/inactive objects or when `abs(item.x - shop.x) > 3`; otherwise it increments the slot count. `Droppable.set_pickedUp(true)` calls `NotifyDroppableCollected` before clearing `parentShopRef`. That supports tracking product reservations independently from shop slots.
- `Archer.Update` is 63 IL instructions and `Knight.Update` is 69. `Mover.Update` is 319 and reads movement-block/path-block state, velocity, arrival/rubber-band state, facing and animation. `Mover.SetGoal(position)` is 26 instructions and also changes `goalMode`, moving-to-goal Haglet state and the returned wait condition. Duplicate-looking goal calls can therefore have native side effects; no generic AI throttle or SetGoal suppression was added.
- `Arrow.TryDamage` is 58 instructions and delegates filtering and delivery to `Damageable`; `Arrow.LateUpdate` is 61 and reads Rigidbody2D velocity, ground collider state and splash/despawn logic. `ArrowAttack.BestShot` queries the target collider and Rigidbody2D velocity. Apart from the owner-membership lookup, combat logic was unchanged.
- `CurrencyBag` already pools `BagCurrency`. `DespawnCurrency` removes a coin from `_currencyObjects`, deactivates it, and pushes it onto its currency stack. `SpawnCurrency` instantiates only if that stack is empty, then resets visuals and reuses the object. Base `BagCurrency` has no Update/FixedUpdate/LateUpdate method, but it does have two colliders and a Rigidbody2D. Sleeping or disabling these bodies without seeing live wake/reset behavior is not justified, so no physics or coin visual patch was applied.
- Native `Baker.CallBeggars` waits `callBeggarInterval`, checks `_beggars.Count` against `maxBeggars` and `PayableShop.GetItemCount()`, selects the nearest Beggar and calls `ComeToBaker`. Existing Better Kingdom assignment logic retains those native capacity, bread and NPC paths.
- No gameplay trace existed. `xctrace` was unavailable because Xcode is absent; the game was not running, so process sampling was not used. Existing profiler settings remain opt-in. There are no measured FPS, frame-time percentiles, CPU/GC, memory or energy gains in this report.

### Build, installation, backup and delivery

- Release command: `dotnet build BetterKingdom.Collectors.csproj -c Release -p:BetterKingdomPlatform=macOS -p:ManagedPath='<installed game>/KingdomTwoCrowns.app/Contents/Resources/Data/Managed' -p:BepInExRoot='<installed game>' -o /tmp/betterkingdom-2.5.0-alpha.1-release`. Result and SHA-256 are recorded after final build.
- Result: **0 warnings, 0 errors**. `BetterKingdom.dll` SHA-256 `2ebac9c9bdd69b7703dc93be064fa8f78dbae7a3d873f04f07f2e33fe83fd0e9`; `BetterKingdom.deps.json` SHA-256 `485ce9f822676e0cd2678b6445cb99232823e883d282a41fe2872e3eee8dfdea`. The BepInEx metadata is `2.5.0`; package version is `2.5.0-alpha.1`.
- After a process check found only the check shell/rg and no game executable, installed the Release DLL and matching `.deps.json` to `BepInEx/plugins/BetterKingdom`. Both installed hashes match the artifact. A recursive plugin search finds exactly one `BetterKingdom.dll`.
- Before installation, preserved the previous plugin directory and active config at `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.4.0-alpha.1-before-2.5.0-alpha.1-20261212`. `SHA256SUMS` verifies the previous 2.4 DLL, dependency manifest and config. [`restore.sh`](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.4.0-alpha.1-before-2.5.0-alpha.1-20261212/restore.sh>) restores them only when `KingdomTwoCrowns` is closed.
- The active config changed only its generated plugin-version comment and added `[NativePerformance]` with both new options enabled. Previous setting values were retained. Active config SHA-256 is `de8039e0d48411b32b21a20802d2c4535e092f09be5e9a14f4e64be8de83349e`.
- No saves, Unity assets, Steam launch arguments, or unrelated plugins were changed. The game was not started. Tests, harnesses and smoke sessions were not run.
- Final git commit and push result are recorded after delivery. No force-push was used.

## Deep Engine Optimization — 2.4.0-alpha.1 — 2026-12-12

## Target and baseline

- Installed target: Kingdom Two Crowns 2.5.3, Steam build `27314101` / revision `25987`, Unity `6000.3.8f1`, Mono on Apple Silicon. Release uses BepInEx 5.4.23.6 and the installed Managed assemblies.
- Branch began at `b3cee933b19fae6ead9073215b08978f9f4d7b27` (`b3cee93`, Army defense fix), clean and equal to its remote tracking branch. A verified baseline Git bundle is `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.2-baseline-before-2.4.0-alpha.1-20261212/betterkingdom-macos-port-b3cee93.bundle`, SHA-256 `e94f34bf1de93cc5b73f6b262c5c2d2155a88e98db6463056b9cf4832284134c`.
- The 2.4 work is a static, source-backed optimization pass. It is not a measured gameplay performance overhaul: the game was not started and no automated tests, harness, smoke run or gameplay session were performed.

## Implemented structural optimizations

| Subsystem | Status | Before → after | Complexity/frequency evidence and limit |
|---|---|---|---|
| AutoBanker stock | **IMPLEMENTED** | Scene-wide `Droppable` discovery plus repeated traversal → incremental native shop registry and `PayableShop.GetItemCount()` over bounded shop slots. | Planning changes from traversing all scene Droppables, `O(D)`, to bounded shop work `O(S × C)` per evaluation, where S is active shops and C is each shop's native slot count. Post-payment verification is `O(C)` for the selected shop. A repair scan of native shops remains every 8 seconds; payment callbacks, stock delta, wallet/bank reconciliation and persistence are still live. |
| AutoBanker component discovery | **IMPLEMENTED** | Repeated `GetComponent<Baker/ShopTag>` and scene-wide Baker scan → cached stable component references on the existing registry. | Component discovery is refreshed with the eight-second registry interval. Price, prefab, busy state, scene and authority are still read live. Verbose shop discovery now runs every 30 seconds instead of every 5. |
| Population fallback | **IMPLEMENTED** | Global `Peasant` object search on the no-smart-recruitment fallback → native `Kingdom.characters` traversal. | `O(N)` only when the shared 0.45-second population snapshot is unavailable and SmartRecruitment is off; no Unity scene search. |
| Bakery recruitment | **IMPLEMENTED** | Call native closest-Beggar search for every assignment, `O(B × R)` → one eligible candidate snapshot and sort, then live revalidation, `O(B log B + R)`. | B is active Beggars and R is assignments in one synchronous pass. The native `ComeToBaker`, reservation list, movement and recruitment remain authoritative. Multiple-Bakery gameplay behavior still needs manual validation. |
| Knight escort cap | **IMPLEMENTED** | A Harmony prefix checked every active `Knight.Update` → cap set at native Awake and existing Knights reconciled only on `ArchersPerKnight`/Army-enable config changes. | Removes one Better Kingdom hook per active Knight per frame; setting change walks current Knights once, `O(K)`. The installed native Knight source reads `_maxArchers` in Update and has no later write. Other mods that mutate it without changing config are not polled. |
| Mono no-argument reflection | **IMPLEMENTED** | `MethodInfo.Invoke` and repeated method-key creation on each no-arg call → cached `Func`/`Action` delegates generated once per method on Mono. | One resolution/delegate build per runtime type and method; subsequent calls are direct delegate invokes. Argument-taking and Windows IL2CPP calls retain existing reflection behavior. |
| Army wall components | **IMPLEMENTED** | `GetComponent<Wall>` on each defensive target/check → component reference cached by side, GameObject identity and scene. | Component discovery is one-time per wall identity and invalidated with existing wall/context geometry invalidations. Wall integrity, current scene, authority, bounds and collider safety still get checked; no target or physics result is cached beyond existing rules. |
| NPC Banking snapshots | **IMPLEMENTED** | Two managed non-coin arrays per confirmed transfer, plus one for rollback → three reusable fixed buffers. | Removes steady snapshot array allocations while keeping all currency-by-currency verification and conservative rollback. Transfers remain serialized on Unity's main thread. |
| Player wallet cleanup | **IMPLEMENTED** | New destroyed-wallet ID `List` each one-second pass → one reusable list. | Removes one small list allocation per cleanup pass; tracked-wallet pruning still walks the tracked records. |
| Persistence clones and JSON | **PARTIAL** | Deep clones and atomic sidecar writes are unchanged. Newtonsoft serializer/settings were already reused. | Ledger is capped at 32 island entries; deep copy still isolates pending reservations and rollback. No serialization or atomic-write optimization was made without runtime timing evidence. |

## Audited, unchanged engine systems

| Subsystem | Status | Finding / reason |
|---|---|---|
| Native NPC state machines, Mover and pathfinding | **NOT IMPLEMENTED** | Static source review found no behavior-equivalent shared cache or safe generic throttle. Native responses and state transitions were left intact. |
| Physics2D and wallet coin rigidbodies | **NOT IMPLEMENTED** | No runtime physics profile was available. Solver settings, collision matrix, fixed step, coin sleeping, colliders and pooling were not changed. `CoinBagScale=0.14`, gems, physical coin count, wallet rules and Q/E remain unchanged. |
| Combat and projectiles | **PARTIAL** | Existing opt-in shot-time Archer selector remains disabled by default; its native `BestShot`/obstacle screening is unchanged. No projectile scans, damage, trajectories or attack cadence were altered. |
| Rendering/GPU/HUD and audio | **NOT IMPLEMENTED** | No frame/GPU/audio trace was available. No NPC culling, render batching, animation, HUD cadence, sound suppression or quality setting was changed. |
| Fast Time | **PARTIAL** | Existing 1×/2×/5× controls and safeguards are preserved. No scaled/unscaled time scheduling was changed without gameplay validation. |
| Runtime performance metrics | **PARTIAL** | Existing opt-in `RuntimePerformanceDiagnostics` remains available, but session logs supplied no frame percentiles or module timings. No new diagnostic-only subsystem was added. |

## Profiling limitation

No `.trace`/`.atrc` capture was present. `xctrace` could not run because active developer tools are Command Line Tools rather than Xcode (`xcode-select: error: tool 'xctrace' requires Xcode`). Existing BepInEx/Unity logs had no P95/P99, module CPU or managed allocation aggregates. Therefore there are no before/after FPS, frame-time, GC, power or 300–500 NPC measurements in this report. Those require a normal gameplay session and manual/runtime profiling later.

## Build and installation

- Command: `dotnet build BetterKingdom.Collectors.csproj -c Release -p:BetterKingdomPlatform=macOS -p:ManagedPath='<installed game>/KingdomTwoCrowns.app/Contents/Resources/Data/Managed' -p:BepInExRoot='<installed game>' -p:OutputPath=/tmp/betterkingdom-2.4.0-alpha.1-release/`
- Result: **0 warnings, 0 errors**. Artifact: `/tmp/betterkingdom-2.4.0-alpha.1-release/BetterKingdom.dll`; SHA-256 `f4613fc7c4a0077159bf05c772eb3abb7834d748d0002c71f8c70553ac1584a7`. The installed DLL hash matches exactly.
- Only one `BetterKingdom*.dll` was present under BepInEx/plugins before installation and after. Active config SHA-256 remained `91620a33713a6313b5a8e339ad1eeda475df80f20d01ba35bcd2b2a2cbe58154`.
- A fresh process check found the game closed immediately before installation. Only the plugin DLL and matching `.deps.json` were replaced. No saves, Unity assets, Steam launch settings, or other gameplay mods were changed.
- Persistent rollback directory: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.2-before-2.4.0-alpha.1-20261212`. It contains the previous plugin directory, exact active config, `SHA256SUMS`, and [`restore.sh`](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.2-before-2.4.0-alpha.1-20261212/restore.sh>); the script checks hashes and refuses to restore while the game process is open.


# Army defense positioning fix — 2.3.2-alpha.1 — 2026-12-11

### Cause and implementation

- The installed game is Kingdom Two Crowns 2.5.3, Steam build `27314101` / revision `25987`, Unity `6000.3.8f1`, Mono. The last session's BepInEx diagnostics showed independent Archer targets collapsed to one X coordinate per side and repeated mover-goal mismatches. Static review found that `IndependentArcherWallTargetPatch.Prepare()` returned `false`, leaving the existing collider-aware shared target planner inactive while the guard assignment hook still normalized Archer guard depth. The old monitor also counted hunting and commanded states as failed defense convergence and could trigger unnecessary redistributions. The logs do not include Knight-specific positions.
- Enabled the Archer native `GetWallTargetPos` postfix. It uses cached wall/body collider bounds and the existing shared shot-range-aware anchors only when the native `ShouldGoToWall` predicate requests defense or the Archer is already in `GoToWall`. The reentrancy guard keeps that predicate native and avoids recursion. Tower occupants, Knight escorts, hunting, fleeing, embark, manual control and other non-defensive states keep native behavior.
- Added a Knight `GetTargetPos` postfix limited to the installed private `Knight.State.GoToWall` FSM value. The value is read from the installed assembly rather than assumed. It clamps only an unsafe native destination against the real `Obstacles` wall bounds and the Knight's solid `CollideWithGround` collider. Existing Mover paths and speed remain in use; Knight escorts keep their native inward-facing formation offset. Native formations, charge/attack, portal commands, embark and all other states are untouched.
- Wall bounds are shared per side, refreshed once per unscaled second and invalidated by native border/intact-wall recalculation, wall destruction, upgrade or repair completion, plus kingdom/island context changes. Existing periodic reconciliation handles missed invalidation events and directs the next defensive target query to the current intact wall. The physical margin uses Unity contact offset and the installed Mover arrival tolerance, which increases at Fast Time 5×.
- Static inspection of the local `Archer`, `Knight`, `Kingdom`, `Wall`, `GuardSlot`, `Mover` and formation code confirmed the native methods/state transitions described above. No AI, teleportation, collision, damage, attack range or speed behavior was added. No saves or Unity assets were changed.

### Build, install and limits

- Release build command: `dotnet build BetterKingdom.Collectors.csproj -c Release -p:BetterKingdomPlatform=macOS -p:ManagedPath='<installed game>/KingdomTwoCrowns.app/Contents/Resources/Data/Managed' -p:BepInExRoot='<installed game>' -o /tmp/betterkingdom-2.3.2-alpha.1-release`. Result: 0 warnings, 0 errors. Installed DLL SHA-256: `5a8c73df567dd0c047d7387934c10c7c8da3dd237dfeb2a62d8352c2a14d29ec`.
- Decompiled the artifact after build: it contains the compatibility `BepInEx.Unity.IL2CPP.BasePlugin` shim, and that shim's base type resolves to `BepInEx.BaseUnityPlugin`; the installed build therefore uses the BepInEx 5 Mono lifecycle. The Archer target postfix is present in the compiled assembly. This is static verification only, not a loader/runtime test.
- Installed to `.../Kingdom Two Crowns/BepInEx/plugins/BetterKingdom/BetterKingdom.dll` with the matching `.deps.json`. The active config SHA-256 remained `07567a92529d6efbf8169d29df5565fec0c9a910a5c4f9ce2de09de4f13157ae`; only one BetterKingdom DLL is active.
- Persistent pre-install plugin/config backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.1-before-2.3.2-alpha.1-20261211-191426`. Its `SHA256SUMS` verifies the backed-up plugin files and config. Run its `restore.sh` with the game closed to restore the previous plugin directory and config.
- The game was closed before installation and was not launched. No tests, harness, smoke run or gameplay session was run. Harmony patch activation, actual wall-destruction retreat, Knight positions and escort positions still require the user's manual in-game validation. Knight placement was inferred from the local native assembly; there was no live Knight-position log to validate against.

## Actual Performance Overhaul & Parallel Recruitment — 2.3.1-alpha.1 — 2026-12-11

### Baseline and local version

- Started clean on `macos-port` at baseline commit `d40b768`; this commit remains in history and was not rewritten. Steam updated the installed game while the work was in progress: its app bundle now reports version 2.5.3, manifest build `27314101`, Unity `6000.3.8f1`, Mono, and a universal x86_64/arm64 executable. The requested 2.5.2/build `27257709` and older 2.5.1/build `27203942` are not currently installed.
- Compiled against the managed assemblies and BepInEx 5.4.23.6 in the current local installation. Used temporary ILSpy 8.2 for read-only decompilation of the installed Assembly-CSharp. It confirms the Baker coroutine/stock/reservation structure and current Harmony method names used by Wallet and Character hooks. No gameplay or runtime Harmony execution was attempted.

### Verified stages

1. **HUD cache and drawing — IMPLEMENTED.** The original aliasing bug is fixed with independent per-text caches. Identical content/scale/width returns the existing texture; same-size changes reuse its Texture2D; the common pixel buffer is reused. OnGUI now draws prepared textures/panels only; HUD strings, wrapped lines, dimensions, clock text/bounds, GUIStyle and the panel pixel are prepared outside OnGUI. Scene transition cleanup frees HUD and clock textures; plugin unload frees all renderer resources. Compact layout is KINGDOM top-left and ECONOMY bottom-left; clock/Fast Time remains bottom-right. Manual Retina/overlap review remains.
2. **Parallel Bakery recruitment — IMPLEMENTED in source.** The old native coroutine waited 20 seconds and assigned one Beggar. A 0.5-second coroutine now reserves as many eligible Beggars as live native bread stock, native Baker capacity and shared population deficit allow. It uses the native `ComeToBaker`, `AddBeggar`, movement, bread indexing/consumption and recruitment transitions. No new bread, NPCs, price changes or capacity overrides are introduced. Multiple-Bakery gameplay validation remains.
3. **NPC Banking — IMPLEMENTED in source.** Currency events enqueue wallets instead of synchronously rescanning components. Wallet IDs are deduplicated; profession resolution is cached; up to 16 queued wallets are processed per frame; a full safety reconciliation runs every 15 seconds. Enable/disable and promote/demote events invalidate the registry. Live banker balance is still verified before each exact transfer and rollback path.
4. **AutoBanker — IMPLEMENTED optimization.** Stable shop references are registered on native Awake, removed on OnDestroy and repaired by an eight-second full scan. Current scene, construction, busy status, price and inventory remain live checks; final transaction preflight and currency reconciliation are unchanged. Existing round-robin, 0.5-second cadence and 0.05-second post-confirmation delay are retained.
5. **Persistence — IMPLEMENTED safe allocation reductions.** Unchanged planning cycles no longer deep-clone the island ledger; cloning and writing happen only when island/day data changes. Newtonsoft.Json's serializer instance is reused on the Unity main thread. Durable reservation-before-pay, post-payment commit, pending recovery and rollback writes remain synchronous and unchanged.
6. **Shared cache/profiling — PARTIAL.** Event-driven wallet and shop caches cross frames; general volatile Unity object arrays remain frame-scoped. The existing opt-in profiler now counts HUD texture regenerations, NPC wallets processed and Bakery assignments/en-route reservations; existing scope timers cover AutoBanker planning and persistence. No benchmark or FPS gain is claimed.
7. **Smart Builders — PARTIAL.** Existing worker planning is retained. Static assembly review did not yield reliable per-work completion time, wave arrival time and retreat ETA to safely veto/re-evaluate exterior jobs, so no threat gate was added.
8. **Smart Archers — PARTIAL.** Existing opt-in target claims remain unchanged. Current health alone cannot predict projectile impact/damage reliably, and in-flight arrow reservations are not exposed as a stable group snapshot. No overkill coordinator or changes to native shooting/army movement were made.

### Build, installation, and rollback

- Final Release build succeeded with 0 warnings and 0 errors against the installed 2.5.3/build `27314101` Mono assemblies. DLL SHA-256: `574293f17ad3be2bbd27b64ecdd54ba5a8db49aeb399b460a98fe59505035862`; matching dependency manifest SHA-256: `5bc1ec31951f9d9fa8408aa51e3303dfa746757c45eb2635a859e00206f46e0e`. The requested 2.5.2 is no longer installed; current Unity 6 Harmony targets were inspected statically and compilation succeeded against the current local references.
- After a fresh process check found the game closed, the active plugin directory was snapshotted at `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.0-before-2.3.1-alpha.1-20261211-175220`. The backup includes the full prior plugin folder, exact active config, an SHA-256 manifest, and an executable [restore.sh](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.0-before-2.3.1-alpha.1-20261211-175220/restore.sh>). The prior plugin directory was retained separately in the backup after deployment.
- Installed the final Release DLL and matching `.deps.json` to `BepInEx/plugins/BetterKingdom/`. The active config SHA-256 is `57381d0c100a3c2dbc09fc83943c9c84258460572f34a5afd6b654de45396c40`, identical to the pre-install copy. Exactly one `BetterKingdom.dll` is active. The verified values include `ReservePeasants=0`, `BankReserve=200`, `WorkerTarget=100`, `IndependentArcherCap=100`, `PlayerBagCapacity=10000`, `MaxBeggars=20`, `SpawnIntervalSeconds=1`, `CoinBagScale=0.14`, and the existing Q/E/T shortcuts. No config, save, Unity asset, Steam launch option or macOS security setting was changed.
- A later static review moved the remaining HUD draw rectangles, status tints and opacity calculation out of `OnGUI`; the rebuilt DLL was installed after creating another verified rollback snapshot at `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.1-alpha.1-before-hud-draw-cache-20261211-175934`, with its own [restore.sh](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.3.1-alpha.1-before-hud-draw-cache-20261211-175934/restore.sh>). It restores the immediately prior 2.3.1 build; the first backup above restores the pre-update 2.3.0 plugin.
- No tests, harness, smoke test or game launch were run. No saves or Unity assets were modified. Manual validation is required for HUD placement/Retina size, Bakery allocation across multiple shops, banking cadence, and runtime patch/module initialization.

## Performance and refinement overhaul — 2.3.0-alpha.1 — 2026-12-11

### Audit findings

- The repository was clean on `macos-port` at `b769ddc` before this change. A verified git bundle of that baseline is at `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-performance-baseline-20261211/betterkingdom-macos-port-b769ddc.bundle` (SHA-256 `684b0448dbd35d1d6a5001cc5731fb6b9af93caac135592513a0c417f5e43580`). The active config had `ReservePeasants=0`, bank reserve 200, Builders 100, independent Archers 100, technical wallet 10000 and coin scale 0.14.
- The installed app's `Info.plist` says `2.5.1`, but the game's local `BuildInfo`, decompiled Assembly-CSharp and Player.log say Kingdom Two Crowns `2.5.2`, revision `25953`; Steam's manifest says build `27257709`, not requested baseline build `27203942`. The Unity player log identifies Unity `6000.3.8f1`; BepInEx runs the Mono CLR on 64-bit ARM. The Release build used the installed game's managed assemblies and BepInEx 5.4.23.6 references.
- The project explicitly compiles 48 source files. Another 28 tracked C# files are collector code, standalone/integrated shop prototypes, or test sources and are excluded from the BetterKingdom DLL; they remain untouched. Existing scene scans share one unsorted result per component type per Unity frame. The population registry already has a 0.45-second cache; HUD data, wall collider geometry, workers, bank lookup and shop planning have bounded local caches. I retained these freshness boundaries rather than extending scene membership without complete native spawn/despawn invalidation.
- The existing profiler already sampled frame percentiles, spikes, exclusive module CPU, per-module allocations and Unity scans, but it had no overlay, managed heap/GC counts, cache hit rate, population count, transaction frequency or isolated persistence cost. Existing pixel text textures were already cached by content/font; the HUD lacked a backing panel and scale/opacity controls.
- Local Assembly-CSharp decompilation found `DebugTools.Update` reads `KeyCode.P` and calls `OnButtonTogglePause`, which changes Unity time scale. Better Kingdom therefore leaves P to the game whenever native DebugTools is active. The overlay also rejects collisions with its Q, E and T shortcuts; `PerformanceOverlayKey` remains configurable.
- The latest BepInEx warnings are expected `WORLD_NOT_READY`, native night/pause `OUTSIDE_WORKING_HOURS`, and `INSUFFICIENT_BANK_FUNDS` states. Those logs contain no exception, persistence error, Unity audio error or FMOD error. Static tracing found no repeated audio call in automatic wallet transfers; native shop animation events and live `AudioSource` concurrency cannot be assessed without gameplay.

### Changes

- Added `HUD.Scale` (default 1.0, bounded 0.75–1.5) and `HUD.Opacity` (default 0.9, bounded 0.25–1.0). The compact pixel-art statistics and economy groups now sit on a shared dark pixel texture, created once and destroyed on unload. Existing data sampling and content-based text texture caches remain.
- Extended the existing `RuntimePerformanceDiagnostics` instead of adding a second profiler. `Diagnostics.PerformanceOverlayKey=P` toggles a cached overlay; if config profiling is off, showing the overlay starts temporary 15-second sampling and hiding it stops that temporary run. The report includes FPS and frame P50/P95/P99, managed heap, GC counts, measured module CPU, scan/cache hits, the latest validated NPC count, confirmed economic transactions, persistence cost and Fast Time speed. It reports only measured Better Kingdom work and does not assign remaining frame time to native Unity.
- Added counters at existing successful transaction, population snapshot, frame-scan cache and ledger read/write boundaries. Counter methods return immediately while the profiler is inactive. AutoBuy, AutoDeposit, NPC Banking, Quick Withdraw, persistence integrity and payment sequencing were not otherwise changed.
- Reduced verbose Smart Archers summary and trace log intervals from 5 to 30 seconds. Sampling, movement, collision checks, native assignments, targets and combat are unchanged.
- BepInEx metadata is numeric `2.3.0`; assembly/package informational metadata is `2.3.0-alpha.1`. Fast Time remains 1×/2×/5×, starting/resetting at 1×. No game asset, save, coin scale, economy, physics, culling, native AI cadence, recruitment target or gameplay feature was changed.
- Kept Collector/prototype files excluded rather than deleting them. Did not add a travel-aware Builder threat/retreat patch or a health/threat/projectile-aware Archer coordinator: static assembly inspection does not prove those new policies preserve all native wave and retreat consequences. No gameplay-safe native physics/audio optimization can be justified without measurements.

### Build, installation and validation

- Release macOS build succeeded with zero warnings and zero errors. Artifact: `/tmp/betterkingdom-2.3.0-alpha.1-release/BetterKingdom.dll`; final SHA-256 `bdf61f3d50fab681b7fa8b5d3f4d353b8d76cc57298c084ee4765345cd4eb534`. The built metadata decompiles to `BepInPlugin(..., "2.3.0")`.
- After a fresh process check found the game closed, a persistent pre-install copy of the complete BetterKingdom plugin directory and active config was created at `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-before-2.3.0-performance-20261211`. Its `SHA256SUMS` verifies the prior DLL, dependency manifest and config; [restore.sh](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-before-2.3.0-performance-20261211/restore.sh>) restores them with the game closed.
- Installed the Release DLL at `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`; the installed file is byte-identical to the build. The old `.deps.json` advertised `2.1.0-alpha.1`, so it was replaced with the matching Release manifest for `2.3.0-alpha.1`; this adds no runtime dependency. A recursive plugin search found exactly one `BetterKingdom.dll`. The active config diff adds only `Diagnostics.PerformanceOverlayKey=P`, `HUD.Scale=1.0` and `HUD.Opacity=0.9`, plus corrected help text from nine to eight compact rows; setting values were preserved.
- No game launch, automated tests, harness, smoke run or gameplay session was started. Saves and Unity assets were not accessed for modification. No FPS or runtime CPU/GC gain is claimed. HUD layout/Retina readability, P-key behavior with the live DebugTools object, profiler metrics and economy/AI behavior still need manual play validation.

## Smart Recruitment Peasant reserve — 2026-12-11

- The implicit and active `AutoBanker.ReservePeasants` value is now `0`, removing the idle-population buffer from both the population target and AutoBuy eligibility. With at least one available Peasant, an uncovered tool profession can be selected as long as its native shop, bank reserve, payment window and other existing checks pass.
- AutoBuy continues subtracting unclaimed purchased tools from available Peasants before planning another purchase. `BankReserve` remains `200`; all other automation and recruitment behavior is unchanged.
- Release macOS build succeeded with zero warnings and zero errors. Artifact: `/tmp/betterkingdom-reservepeasants-zero-release/BetterKingdom.dll`; SHA-256 `e1d4b31a1e093e8c599b6e58e7ba83e816937f3445061306af6e9dda993eadcf`.
- With the game closed, installed the Release DLL and changed only `ReservePeasants = 10` to `ReservePeasants = 0` in the active config. A byte-level comparison confirmed the config had no other changes; `BankReserve = 200`, the dependency manifest, and the single active plugin DLL were verified.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-before-reservepeasants-zero-20261211`, with plugin directory, prior config, SHA-256 manifest and [restore script](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-before-reservepeasants-zero-20261211/restore.sh>).
- The game was not started and no tests were run. Saves and Unity assets were not changed.

## AutoBuy persistence regression — 2026-12-11

### Cause found in the logs and source

- The latest BepInEx and Unity `Player.log` contain repeated `PERSISTENCE_NOT_READY` blocks with the underlying error `Invalid campaign key or AutoBanker ledger.` The actual readiness state was `YES`: the campaign key `local-campaign-slot2-start344-id0` resolved, and the ledger file was readable.
- `AutoBankerLedger.IsValid()` hardcoded `PendingShopType < 15`. The installed `PayableShop.ShopType` enum assigns 15 to `ShopArtisan`, the Bakery used by Better Kingdom. The reservation failed validation before JSON serialization and before any temp-file write, so this was neither a macOS permission problem nor a `File.Replace`/`File.Move` failure. The operation also failed before any native payment or currency mutation.
- The log then records confirmed native Hammer and Bow purchases: Bank 282→279→277, player wallet 200→200, one real shop product per purchase. That demonstrates that campaign identification, the local Newtonsoft.Json ledger path, Native Pay and exact currency reconciliation were functioning for the tool shops. The current campaign sidecar remains schema 1 with `PendingAmount=0`, blank token and all pending transaction fields cleared. There is no unresolved transaction to reconcile or delete.
- Unity's player log contains no persistence exception, JSON error or macOS access-denied message. It does contain `Fast Time` transitions to X2/X5. AutoBanker schedules from `Time.unscaledTime`, and campaign identity/ledger writes do not use scaled Unity time; Fast Time can advance native days faster but does not gate persistence. `OUTSIDE_WORKING_HOURS` remains an intentional native purchase-window condition.

### Repair and safe recovery

- Ledger validation now resolves values against the installed enum rather than old numeric boundaries and accepts only Better Kingdom's supported `Scythe`, `Hammer`, `Bow` and `ShopArtisan` purchase types. Invalid enum values, non-purchasable types, malformed schema and transaction-field mismatches still fail closed with the exact field in the diagnostic.
- Campaign identity failures now name the unavailable native field/state. Sidecar read, JSON deserialization, ledger validation, serialization and atomic write failures receive distinct HUD/log codes; repeated persistence warnings are limited to one per cause per 15 seconds.
- A transient pre-payment reservation write failure is retried by the next unscaled AutoBuy evaluation (normally 0.5 seconds); no payment starts before the reservation is durable. If a native purchase is fully confirmed but its completed ledger write fails, AutoBuy retains the on-disk pending reservation, queues the already reconciled completed ledger in memory, and retries before any further purchase. A pre-Pay rollback cleanup is retried only after the Bank and all Wallet currencies have been verified restored. Ambiguous or restart-loaded pending transactions remain locked and are never cleared automatically.
- Newtonsoft.Json, the existing temp-sidecar write and `File.Replace`/`File.Move` commit flow, transaction integrity checks, currency reconciliation and all unrelated gameplay modules remain unchanged. No ledger, save or Unity asset was edited during diagnosis.

### Build and installation

- Release macOS assembly compiled against the local Mono/Unity/BepInEx references with zero warnings and zero errors. Artifact: `/tmp/betterkingdom-persistence-regression-release/BetterKingdom.dll`; SHA-256 `eb18257b6a212090a208b0a4dfa0f52df75c78465fe8a2d67d37e3c64986b388`.
- The game process was checked closed before installation. The active DLL now matches the Release artifact byte-for-byte; the config and dependency manifest are unchanged, and a plugin scan found exactly one `BetterKingdom.dll`. Saves and Unity assets were not touched.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-before-persistence-regression-fix-20261211`, with the previous plugin directory, active config, SHA-256 manifest and executable [restore.sh](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-before-persistence-regression-fix-20261211/restore.sh>).
- No game launch, automated tests, harness, smoke test or gameplay session was started. Runtime recovery behavior awaits manual play.

## Earlier AutoBuy shop-discovery diagnosis and Fast Time — 2026-12-11

### AutoBuy diagnosis

- The latest BepInEx/AutoBanker diagnostics report bank balance `223`, reserve `200`, and `23` spendable coins. `ShopScythe`, `ShopHammer` and `ShopBow` are active, correctly typed and not busy, with native prices of 4, 3 and 2 coins and `maxItems=4`. The old shop summary did not record live occupied stock slots, and the planner did not reach its stock check because no tool-eligible Peasant remained. The population snapshot has 6 free Peasants against a reserve of 10, so tool purchases are correctly withheld until a recruit is available. It is winter and `FarmPlots=0`, so Farmer demand is zero; Builder demand remains.
- The direct regression is Bakery discovery: `TryCountBakeryRecruitmentSnapshot` required `ShopTag.type == ShopArtisan`, but the live native Baker does not have that tag. It set Bakery recruitment to `UNKNOWN`, suppressed Bakery demand, and left no selectable plan once round-robin correctly gated all tool professions on the Peasant reserve. The no-plan branch then misreported generic `SHOP_UNAVAILABLE`. This is not a missing tool shop, stuck transaction, stale scan cache, network authority or bank lookup: the persisted `PendingToken` is empty and the last transaction is confirmed.
- A separate earlier cycle had bank `201` with only `1` coin above reserve while the cheapest eligible tool cost 2; other native tool prices were 3 and 4. Those cycles were genuinely unaffordable, but the final summary also labeled them `SHOP_UNAVAILABLE`. Existing `OUTSIDE_WORKING_HOURS` messages are the intentional native daytime purchase gate, not the current regression.
- The fix identifies Bakery shops through the live Baker component's `_shop` field and verifies that it resolves to the same attached `PayableShop`. Tool-shop `ShopBow`/`ShopHammer`/`ShopScythe` tag and `ShopTag.type` checks are unchanged. Bakery snapshots and 5-second diagnostics now include its native binding, stock/capacity, busy state and price. Bread pricing is retried at native `Baker.Start`, after `_shop` is initialized. Shop-skip and no-plan HUD states distinguish missing, full, busy, unaffordable, no-free-Peasant, unknown Bakery and covered demand states.

### Fast Time design

- The installed Mono `Director.Update` advances its native clock from `Time.deltaTime * ClockSpeedModifier`; `IsTimePaused`, `Director.playing`, `Game.InPlayableState`, menu state, active island, network state and world authority are checked before input is accepted. `Time.timeScale` is used so Unity's scaled coroutines, Baker waits, native BeggarCamp waits, movement, AI and physics advance together. The controller does not change `ClockSpeedModifier`, the day, season or saved Director data.
- The cycle is 1× → 2× → 5× → 1×. It starts at normal speed and resets on pause/menu, native transition, island change, gameplay exit, disable or plugin unload. It is disabled for local two-player and online multiplayer. Better Kingdom's AutoBuy, AutoDeposit and NPC Banking use unscaled intervals, so accelerated game time does not multiply their polling or transaction rate; native payments remain serial and verified. BeggarCamp's native wait is scaled, so its normal in-game spawn cadence advances with the world.
- 10× is capped: Unity runs more fixed-step physics work as scaled simulation time increases, and there is no local gameplay performance data demonstrating that 10× is safe on the MacBook Air. `Time.fixedDeltaTime` is not changed, so native collision precision and step size are retained. The integrated DayClock displays `X1`, `X2` or `X5`.
- The game assembly has no native `KeyCode.T` binding; the decompiled direct keyboard reads are debug keys P/O/numbers and Ctrl+F12. `InputHelper` reads touches. The shipped asset scan did not expose a serialized Rewired keyboard map, so a custom user Rewired mapping may still overlap; `FastTimeKey` is configurable and defaults to T. It also refuses collisions with Better Kingdom's Q and E shortcuts.

### Build and installation

- Release build succeeded with 0 warnings and 0 errors against the installed Mono assemblies. Artifact: `/tmp/betterkingdom-autobuy-fasttime-release/BetterKingdom.dll`; SHA-256 `55d19a6bcc09d7d316394cf1be37bc5bad1fac6623054b40e621617c753001e7`.
- After a process check found the game closed, installed that DLL at `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`. The existing dependency manifest is unchanged (`ac3265e8d028c761037d867dfabe6b5d1dc03680c5c164687c5cb9b218e7d872`); the active config was only appended with `FastTime.EnableFastTime = true` and `FastTime.FastTimeKey = T`. A plugin-tree scan finds exactly one active `BetterKingdom.dll`.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-before-autobuy-fasttime-20261211`. It contains the original plugin directory, original config, SHA-256 manifest and executable [restore.sh](</Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.2.0-alpha.1-before-autobuy-fasttime-20261211/restore.sh>).
- The game was not started. No tests, harness or smoke session ran; saves and Unity assets were not changed. Bakery identity/price behavior, Fast Time in gameplay, key input and HUD placement need the user's manual validation.

## Smart recruitment and population — 2026-12-11

- The island target is `usableFarmlandPlots + BuilderTarget + IndependentArcherCap + (KnightAttached + AvailableKnightSlots) + currentKnights + ReservePeasants`. Population comes from the live `Kingdom.characters` registry, excluding Beggars. Tool purchases reserve `max(0, availablePeasants - outstandingTools - ReservePeasants)`.
- AutoBanker now computes one Bakery demand for the whole island: `min(max(0, populationDeficit - breadStock - beggarsEating), aggregateNativeBakerySlots)`. Beggars still en route are validated against the stocked loaves; their bread is counted once. The native Beggar `_isEating` state is counted separately because the Bakery consumes bread before the Beggar's four-second promotion routine finishes.
- Local Mono assembly inspection showed `Baker.CallBeggars` respects its native `maxBeggars`, available shop item count, and `callBeggarInterval` (20 seconds by default). The SmartRecruitment Harmony guard checks the fresh population target immediately before native `Beggar.ComeToBaker`; already assigned Beggars finish, direct coin recruitment is untouched, and natural `BeggarCamp` spawn cadence/capacity is not adjusted by population demand.
- Read-only pre-install logs recorded 51 Farmers for 46 usable plots and 102 independent Archers for the 100 cap. The existing DLL's diagnostics showed role-based purchases while role deficits were present. The Unity log tail had no relevant error; these logs predate the new DLL and are not post-install runtime evidence.
- Release macOS build against local Kingdom Two Crowns 2.5.2 / Steam build `27257709`, Unity `6000.3.8f1`, Mono / Apple Silicon succeeded with zero warnings and zero errors. Output: `/tmp/betterkingdom-smart-recruitment-release/BetterKingdom.dll`; SHA-256 `70cee3bef45aeb7cb1bb5839f384d208b3fc80363902dab42c53da5a39dac133`.
- After confirming the game process had exited, installed that DLL to `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`. The dependency manifest was byte-identical and left in place. The active config now has `AutoRecruitment = true`, `SmartRecruitmentEnabled = true`, and `ReservePeasants = 10`; other config values were preserved. Exactly one active `BetterKingdom.dll` was found.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-before-smart-recruitment-20261211`. It contains the original DLL, dependency manifest, config, SHA-256 manifest and executable `restore.sh`.
- The game was not relaunched. No automated tests, harness, smoke run or gameplay session was started; saves and Unity assets were not changed. Harmony initialization, population behavior and HUD layout await the user's manual play.

## Faster Beggar Camps and audio review — 2026-12-11

- Source defaults are 20 beggars per native camp and one second between spawns. The integration dynamically resolves `BeggarCamp`'s compiler-generated `SlowUpdate` iterator and adjusts its hardcoded five-second scan so the configured interval is total elapsed spawn cadence. It preserves native `SpawnBeggar`, tutorial gating, recruitment and the native five-unit horizontal population grouping. A Harmony prefix checks the live nearby Beggar count immediately before spawn and withholds creation at capacity or when the count cannot be verified.
- Existing `Kingdom.BeggarCamps` are refreshed during playable runtime ticks so settings cover camps present during save-load/island transitions. Active configuration is set to `MaxBeggars = 20` and `SpawnIntervalSeconds = 1` after persistent backup.
- Audio logs showed no Unity/BepInEx audio errors. Static tracing found no sound calls in economic Wallet transfers. AutoBuy directly invokes `PayableShop.Pay()`, which triggers its animator and item particle but skips the native `Payable.PerformPay()` `soundOnPay` call. There is no demonstrated repeating sound call to suppress; a sound event inside the shop's `OnBuy` animation remains unverified.
- The closed session provides no live `AudioSource` count or frame-time sample, and current logs do not record either. Audio-source concurrency and its performance impact remain unmeasured.
- Release build against the installed Kingdom Two Crowns 2.5.2 / Steam build `27257709`, Unity `6000.3.8f1`, Mono / Apple Silicon succeeded with zero warnings and zero errors. No tests, harness, smoke test, gameplay or save modification was performed, and the game was not launched.
- Installed while a fresh process check found no Kingdom/Unity process. The active config now has `Camps.MaxBeggars = 20` and `Camps.SpawnIntervalSeconds = 1`; only those settings and the camp help text were changed.
- The installed DLL matches the Release output SHA-256 `54655c9aaa24f7d2a8d22ee724fbdc7a8c05e57d71be3387b65f9870ce9d7751`. A plugin-directory search found exactly one active `BetterKingdom.dll`.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.1.0-alpha.1-before-faster-camps-20261211`; `restore.sh` restores the previous DLL and configuration. Saves and game assets were not touched.
- Source and documentation were committed and pushed on `macos-port` as `75c50a0` (`feat: speed up native beggar camps`).

## 2.1.0-alpha.1 update — 2026-12-10

- BepInEx metadata is `2.1.0`; package/informational version is `2.1.0-alpha.1`.
- Added dynamic free-Archer/ Knight-escort demand, persistent Q wallet threshold mode, fixed runtime Coins bag scale `0.14`, one-coin native Bakery transactions and once-per-second NPC Banking for unambiguous Farmer/Worker/free-Archer wallets.
- Added configurable E Quick Withdraw from the native Banker up to the active 200/1000-coin wallet threshold, with aggregate capacity checks, exact currency conservation, rollback and immediate HUD refresh.
- Fixed Quick Withdraw's single-player resolver: the native inactive Player 2 object retains `hasLocalAuthority=true`, so it is excluded by active hierarchy now. Added E-input/block logs and deferral behind an active AutoBuy transaction; unresolved purchase reservations remain fail-closed.
- Updated the HUD with active wallet threshold, Bakery stock/capacity and important AutoBuy blocking codes. Gems and original Unity asset files remain untouched; technical wallet capacity remains 10000.
- Local Release compilation against Kingdom Two Crowns 2.5.2 / build `27257709`, Unity `6000.3.8f1`, Mono / Apple Silicon succeeded with zero warnings and zero errors.
- No game was launched. No tests, smoke session, harness, gameplay, or save modification was performed. Runtime integration, transaction behavior, Bakery price display, coin collision scale and HUD layout await manual validation.
- Safe exterior Builder risk estimation, a health/damage-aware Archer threat coordinator with in-flight projectile reservations, and Max Upgrade's resumable pre-paid queue remain unimplemented; see [ARCHITECTURE.md](ARCHITECTURE.md#explicit-scope-limits).
- A persistent pre-install backup of the Better Kingdom plugin directory and config was created while the game was closed at `~/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.1.0-alpha.1-before-install-20261210`; it includes `restore.sh` and a SHA-256 manifest. Saves and game assets were not included or modified.
- The active `BepInEx/plugins/BetterKingdom/BetterKingdom.dll` and `.deps.json` were replaced from the successful Release output and verified byte-for-byte by SHA-256. A recursive plugin-directory search found exactly one active `BetterKingdom.dll`.
- Steam launch options, Doorstop files, BepInEx loader files and macOS security settings were left unchanged. The game remains closed.

Status as of 2026-12-09 for baseline details. This is an experimental port of the v1.9.63 baseline, commit `cfe46bccad5305a50d39178205fb0b82dca482c2`, on branch `macos-port`.

## Detected local target

- The requested target was Kingdom Two Crowns 2.5.1 / Steam build `27203942`. The current local Steam manifest and Unity log now identify build `27257709` / version `2.5.2`, revision `25953`.
- Unity `6000.3.8f1`, Mono backend, 64-bit ARM. `Assembly-CSharp.dll` and Unity managed assemblies are present; IL2CPP metadata and `GameAssembly` are absent, so interop generation is not applicable.
- The game executable and `UnityPlayer.dylib` are universal binaries containing `arm64` and `x86_64` slices.
- BepInEx `5.4.23.6` is installed in the game root. Steam's `LaunchOptions` points to `run_bepinex.sh`.
- The latest BepInEx log confirms successful startup of Better Kingdom with plugin metadata `2.0.0` and the package label `2.0.0-alpha.1`.

## Port and static audit

The Windows/IL2CPP target remains `net6.0`. The macOS build targets `netstandard2.1`, references installed BepInEx 5.4.23.6, its bundled Harmony assembly, and the local game's Mono managed assemblies. `BepInExMonoCompatibility.cs` maps the shared plugin base to BepInEx 5 `BaseUnityPlugin` and adapts CLR arrays and object identity. The active plugin uses the inherited Mono `Awake`/`OnDestroy` lifecycle. Its config is bound before `Harmony.PatchAll`.

The active runtime components (`AutoBankerRuntime`, `PlayerBagCapacityRuntime`, and `BetterKingdomRuntime`) derive from Unity `MonoBehaviour`; their IL2CPP `IntPtr` constructors are excluded on macOS, leaving the parameterless constructors required by Unity Mono. Mono's ClassInjector shim is a no-op, as expected for this non-IL2CPP backend. Harmony references `BepInEx/core/0Harmony.dll`; the active project compiles against the installed game's assembly metadata. Static review and compilation cannot prove Harmony target resolution or patch execution in-game.

## Economy diagnosis and fix

The session logged 277 coins, zero gems, and 278 total currency. The local Mono assembly shows `Wallet.TotalCurrency` sums every native currency. AutoDeposit now verifies each other currency alongside the exact coin and bank deltas.

AutoBuy had single player world authority, resolved campaign identity, and read 246 coins from the live Banker. The Scythe cost 4 with a reserve of 200. Both ledger initialization and transaction reservation failed with `TypeLoadException` before payment. The old diagnostic retained only the exception class. Another cycle deferred while the Scythe shop was handling a manual interaction.

The macOS build now references the game's Newtonsoft.Json for the existing ledger schema. The old System.Text.Json dependency files are no longer part of the macOS package. AutoBuy still requires verified campaign identity and a successful ledger write before payment.

## Build command

```sh
dotnet build BetterKingdom.Collectors.csproj -c Release \
  -p:BetterKingdomPlatform=macOS \
  -p:GameRoot="$GameRoot" \
  -p:ManagedPath="$GameRoot/KingdomTwoCrowns.app/Contents/Resources/Data/Managed" \
  -p:BepInExRoot="$GameRoot" \
  -p:OutputPath="$BUILD_OUTPUT/"
```

## Installation and next validation

The active plugin is `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`. The plugin directory, configuration and existing diagnostic logs were backed up before installation.

The Release build succeeded with zero warnings and zero errors. AutoDeposit startup diagnostics report both wallet hooks and the periodic runtime. The first manual launch can confirm the transfer to the live Banker, the ledger write, and a purchase above the configured reserve.

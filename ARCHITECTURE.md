# Better Kingdom architecture — v1.9.63

## Runtime structure

Plugin.cs binds the BepInEx configuration, installs Harmony patches once, and creates the persistent runtime driver. BetterKingdomRuntime updates gated modules on bounded intervals. RuntimePerformanceDiagnostics is optional and disabled by default; when enabled it reports frame-time distributions and measured Better Kingdom scopes, but does not measure GPU time.

The main .csproj uses an explicit Compile list. Files present in the repository are not necessarily part of the assembly; the status below distinguishes compiled code from experiments.

## Compiled systems

- VillageHUDRenderer, PixelTextRenderer, HudLayoutRules and related pure rules provide cached, interval-sampled native statistics and pixel text rendering.
- DayClockRenderer is guarded by playable-world checks and a configuration gate.
- BankBalanceResolver reads native Banker state through a bounded discovery interval.
- AutoBanker plans Farmers, Workers and Archers in priority order, uses native vanilla tool shops, and serializes transactions. It reserves spending against the native bank, validates the purchase callback and tool outcome, reconciles the player wallet, and observes reserve, daily-cap, population and world-state gates. Persistence behavior depends on the configured sidecar identity and persistence option.
- IndependentArcherWallCorrection patches native guard-depth assignment for eligible independent defensive Archers. ArcherDefensePositionRules derive safe defensive targets from native anchors and cached solid collider geometry. Legacy movement-goal correction hooks are not the active ownership mechanism in v1.9.63; target selection remains separately disabled by default.
- WorkerDistribution plans idle-worker geographic positions from native wall intervals. SmartWorkerJobPlanner handles player-commanded job dispatch behind a separate experimental gate. Native work and repair state remains authoritative.
- StatueEnhancements reads campaign blessing state before applying bounded effects. It avoids changing current wall HP when applying a maximum-HP effect.
- ArmyTuning, LargerCampsIntegration, PlayerBagCapacity and CoinBagVisualScale provide the configured native adjustments.
- WallDestructionHistory and WallIntegrityRules observe native wall state and history without free repair.

## Present in source but not compiled in v1.9.63

CollectorAI, CollectorBag, CollectorEconomy, CollectorGameplayHooks, CollectorGraphics, CollectorHUD, CollectorLifecycle, CollectorNPC, CollectorPersistence, CollectorShop, SectorManager, IntegratedShop and Prototypes/IndependentShop remain source-only or test-only. They are excluded from the main project's explicit Compile list. They must not be described or configured as working gameplay features of this DLL. SmartKnightFormationPlanner is likewise not included; Knights retain native formation behavior.

## Gates and configuration

Configuration defaults are deliberately conservative for AutoBanker: planning and purchases are disabled, and one-purchase test mode is enabled. Runtime configuration may override defaults. Smart Archer target selection defaults off. The performance profiler defaults off. Worker job dispatch and the Archer correction have independent switches. Statue effects require both their feature gates and a successfully read active campaign blessing.

The installed v1.9.63 configuration used for the November 28 log had AutoBanker and serial automatic purchases enabled, OnePurchaseTestMode=false, BankReserve=200 and DailySpendingCap=100. This personal configuration is not included in the repository.

## Verification limits

The source compiles on the available machine and the offline rules suite passes. Runtime logs contain native purchase confirmations, but no complete assertion of all scenes, save states or player configurations is made. Compact Archer behavior, wall HUD values and worker job dispatch require continued gameplay validation. The FPS profiler must be explicitly enabled to produce timing data; Better Kingdom contains no FPS limiter in this release.

The v1.9.63 installed/staged DLL hash is 2D03A94E98489C3FA4D29C8D22E07B2B64D5CDBB730DC30ED3EDAF9118122B24. A clean Release build of this source tree using SDK 10.0.401 produced 7B674DF881CE92AD4B7EA33A76BA099A46009E43D10E132CBE199EC52349B20C. Exact binary reproducibility and semantic equivalence were not established.
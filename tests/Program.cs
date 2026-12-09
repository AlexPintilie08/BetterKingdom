using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BetterKingdom.Collectors;
using BetterKingdom.Collectors.IndependentShop;

internal static class Program
{
    private static int Main()
    {
        try
        {
            BudgetRules();
            AutoDepositTransferRules();
            AutoDepositIntegrationSafety();
            AutoBankerPlanningRules();
            AutoBankerIl2CppSourceSafety();
            LowOverheadRefactorSourceSafety();
            AutoBankerIslandLedgerRules();
            AutoBankerSmokeLogRules();
            PerformanceDiagnosticsRules();
            FpsLimiterRemovalSourceSafety();
            GreedWaveDiagnosticsSourceSafety();
            HudSnapshotRules();
            IntegratedFeatureRules();
            SmartOverhaulRulesTests();
            ArcherNativeWallOwnershipRulesTests();
            ArcherWallTargetRulesTests();
            WorkerSectorGeometryRulesTests();
            SmartOverhaulSourceSafety();
            SmartKnightStartupLifecycleSafety();
            BankerLedgerRules();
            AutoBankerLedgerPersistenceRoundTrip();
            BankBalanceResolutionRules();
            PlacementRules();
            PlacementGeometryRules();
            IndependentShopPlacementRules();
            IntegratedShopPlacementRules();
            CollectorShopPurchaseRules();
            CollectorShopNativeProxySafetyRules();
            BankerDepositSafetyRules();
            CollectorPersistenceReadinessRules();
            ShopArtAndIsolationRules();
            CollectorPickupSafetyRules();
            SplitHudAndBagRules();
            ExpandedHudRules();
            CompactHudLayout();
            WallHistoryAccounting();
            UniqueAssignments();
            CollectorCoinTargetRules();
            CollectorNativePaymentTransactionRules();
            TransactionConservation();
            WallIntegritySelectionRules();
            GameplayStabilizationSourceSafety();
            Console.WriteLine("Better Kingdom offline rules tests passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void PerformanceDiagnosticsRules()
    {
        Equal(FrameSpikeThreshold.None, FrameSpikeRules.Classify(33f), "frame exactly at 33 ms is not an over-33-ms spike");
        Equal(FrameSpikeThreshold.Above33Ms, FrameSpikeRules.Classify(34f), "34 ms frame crosses only the 33 ms threshold");
        Equal(FrameSpikeThreshold.Above33Ms, FrameSpikeRules.Classify(50f), "50 ms frame does not cross the strict over-50-ms threshold");
        Equal(FrameSpikeThreshold.Above33Ms | FrameSpikeThreshold.Above50Ms, FrameSpikeRules.Classify(51f), "51 ms frame crosses 33 and 50 ms thresholds");
        Equal(FrameSpikeThreshold.Above33Ms | FrameSpikeThreshold.Above50Ms, FrameSpikeRules.Classify(100f), "100 ms frame does not cross the strict over-100-ms threshold");
        Equal(FrameSpikeThreshold.Above33Ms | FrameSpikeThreshold.Above50Ms | FrameSpikeThreshold.Above100Ms,
            FrameSpikeRules.Classify(250f), "250 ms frame does not cross the strict over-250-ms threshold");
        Equal(FrameSpikeThreshold.Above33Ms | FrameSpikeThreshold.Above50Ms | FrameSpikeThreshold.Above100Ms |
            FrameSpikeThreshold.Above250Ms, FrameSpikeRules.Classify(251f), "251 ms frame crosses all spike thresholds");
        Equal(FrameSpikeThreshold.None, FrameSpikeRules.Classify(float.NaN), "NaN frametime is ignored");
        Equal(FrameSpikeThreshold.None, FrameSpikeRules.Classify(float.PositiveInfinity), "infinite frametime is ignored");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        string diagnostics = File.ReadAllText(Path.Combine(projectRoot, "RuntimePerformanceDiagnostics.cs"));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdomRuntime.cs"));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string scanCache = File.ReadAllText(Path.Combine(projectRoot, "UnityObjectScanCache.cs"));
        string banker = File.ReadAllText(Path.Combine(projectRoot, "AutoBanker.cs"));
        string bankResolver = File.ReadAllText(Path.Combine(projectRoot, "BankBalanceResolver.cs"));
        string hud = File.ReadAllText(Path.Combine(projectRoot, "VillageHUDRenderer.cs"));
        string workers = File.ReadAllText(Path.Combine(projectRoot, "WorkerDistribution.cs"));
        string wallHistory = File.ReadAllText(Path.Combine(projectRoot, "WallDestructionHistory.cs"));
        True(plugin.Contains("Config.Bind(\"Diagnostics\", \"EnablePerformanceDiagnostics\", false", StringComparison.Ordinal),
            "detailed profiler remains opt-in by default");
        True(plugin.Contains("Config.Bind(\"Diagnostics\", \"RunSmartArchers\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"RunSmartWorkersGeo\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"RunSmartWorkersDispatch\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"RunEnhancedStatues\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"RunAutoBanker\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"RunVillageHUD\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"RunWallIntegrity\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"RunDayClock\", true", StringComparison.Ordinal),
            "A/B isolation switches preserve the retained subsystem defaults");
        True(diagnostics.Contains("Stopwatch.GetTimestamp()", StringComparison.Ordinal) &&
            diagnostics.Contains("Array.Sort", StringComparison.Ordinal) &&
            diagnostics.Contains("33/50/100/250ms", StringComparison.Ordinal) &&
            diagnostics.Contains("GetAllocatedBytesForCurrentThread", StringComparison.Ordinal) &&
            diagnostics.Contains("non-overlapping", StringComparison.Ordinal) &&
            diagnostics.Contains("p50/p95/p99/max-ms", StringComparison.Ordinal) &&
            diagnostics.Contains("; snapshots ", StringComparison.Ordinal) &&
            diagnostics.Contains("near ", StringComparison.Ordinal),
            "profiler aggregates subsystem distributions, spike bands, allocations, and non-overlapping work");
        True(runtime.Contains("RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.RuntimeDriver)", StringComparison.Ordinal),
            "runtime driver work is included in profiler accounting");
        True(workers.Contains("var nativeWorkers = kingdom.Workers", StringComparison.Ordinal) &&
            !workers.Contains("FindObjectsOfType<Worker>", StringComparison.Ordinal),
            "geographic SmartWorkers uses the authoritative Kingdom worker list instead of a global Unity scan");
        True(runtime.Contains("_nextHudPoll = Time.unscaledTime + HudPollInterval", StringComparison.Ordinal) &&
            runtime.Contains("if (!enabled)", StringComparison.Ordinal) &&
            !project.Contains("Compile Include=\"SectorManager.cs\"", StringComparison.Ordinal),
            "HUD manager resolution is bounded to ten polls per second and Collector runtime is excluded from the assembly");
        True(hud.Contains("current.type != EventType.Repaint", StringComparison.Ordinal) &&
            hud.Contains("PerformanceSubsystem.VillageHudRendering", StringComparison.Ordinal) &&
            hud.Contains("PerformanceSubsystem.VillageHudSampling", StringComparison.Ordinal),
            "VillageHUD skips non-Repaint IMGUI events and profiles sampling separately");
        True(project.Contains("Compile Include=\"UnityObjectScanCache.cs\"", StringComparison.Ordinal) &&
            scanCache.Contains("Time.frameCount", StringComparison.Ordinal) &&
            scanCache.Contains("FindObjectsSortMode.None", StringComparison.Ordinal) &&
            scanCache.Contains("FrameSnapshots.TryGetValue", StringComparison.Ordinal) &&
            banker.Contains("UnityObjectScanCache.FindObjects<Droppable>", StringComparison.Ordinal) &&
            banker.Contains("UnityObjectScanCache.Invalidate<Droppable>();", StringComparison.Ordinal) &&
            bankResolver.Contains("UnityObjectScanCache.FindObjects<Banker>", StringComparison.Ordinal) &&
            hud.Contains("UnityObjectScanCache.FindObjects<Peasant>", StringComparison.Ordinal) &&
            !banker.Contains("Object.FindObjectsOfType", StringComparison.Ordinal) &&
            !bankResolver.Contains("Object.FindObjectsOfType", StringComparison.Ordinal) &&
            !hud.Contains("Object.FindObjectsOfType", StringComparison.Ordinal),
            "active scene scans share a per-frame snapshot and refresh only native Droppable stock after payment");
        True(wallHistory.Contains("_targetResolutionAttempted", StringComparison.Ordinal) &&
            wallHistory.Contains("Plugin.DiagnosticsRunWallIntegrity", StringComparison.Ordinal),
            "wall-integrity reflection target is cached and its Harmony path is isolated");
        True(plugin.Contains("bool needsAutoBankerRuntime = autoBankerRequested", StringComparison.Ordinal),
            "AutoBanker runtime is not attached when its A/B gate is disabled at startup");
    }

    private static void LowOverheadRefactorSourceSafety()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdomRuntime.cs"));
        string clock = File.ReadAllText(Path.Combine(projectRoot, "DayClockRenderer.cs"));
        string banker = File.ReadAllText(Path.Combine(projectRoot, "AutoBanker.cs"));
        string workers = File.ReadAllText(Path.Combine(projectRoot, "WorkerDistribution.cs"));
        string hud = File.ReadAllText(Path.Combine(projectRoot, "VillageHUDRenderer.cs"));

        Equal(0.1f, DayClockRules.DriverPollIntervalSeconds,
            "DayClock driver poll stays at ten hertz while the native readiness and text cadences remain slower");
        True(runtime.Contains("now >= _nextDayClockPoll", StringComparison.Ordinal) &&
            runtime.Contains("now + DayClockRules.DriverPollIntervalSeconds", StringComparison.Ordinal) &&
            clock.Contains("NativeCheckSeconds = 0.25f", StringComparison.Ordinal) &&
            clock.Contains("RefreshSeconds = 0.5f", StringComparison.Ordinal),
            "DayClock callback polling is bounded without changing native or display refresh cadences");
        True(banker.Contains("_nativeToolInstanceIds", StringComparison.Ordinal) &&
            banker.Contains("_shopDroppableInstanceIds", StringComparison.Ordinal) &&
            banker.Contains("finally { seenInstanceIds.Clear(); }", StringComparison.Ordinal) &&
            !banker.Contains("var seenInstanceIds = new System.Collections.Generic.HashSet<int>()", StringComparison.Ordinal) &&
            banker.Contains("private bool TryCountUnclaimedNativeTools", StringComparison.Ordinal) &&
            banker.Contains("private bool TryCountUnclaimedToolsForShop", StringComparison.Ordinal),
            "AutoBanker reuses and clears per-instance native identity sets while retaining duplicate detection");
        True(workers.Contains("ResetForInactiveState(); return;", StringComparison.Ordinal) &&
            workers.Contains("if (_inactiveStateReset) return;", StringComparison.Ordinal) &&
            workers.Contains("_inactiveStateReset = true;", StringComparison.Ordinal) &&
            workers.Contains("_lastLoggedOrderCount != ordersIssued", StringComparison.Ordinal) &&
            workers.Contains("PendingMovements", StringComparison.Ordinal) &&
            workers.Contains("arrivedSincePreviousPlan=", StringComparison.Ordinal) &&
            !workers.Contains("string summary = \"sectors=\"", StringComparison.Ordinal),
            "disabled SmartWorkers clear cached snapshots once and enabled movement tracks assignment and arrival separately");
        int updateStart = banker.IndexOf("private void Update()", StringComparison.Ordinal);
        int updateEnd = banker.IndexOf("private void Tick()", updateStart, StringComparison.Ordinal);
        True(updateStart >= 0 && updateEnd > updateStart &&
            !banker.Substring(updateStart, updateEnd - updateStart).Contains("File.", StringComparison.Ordinal) &&
            !banker.Substring(updateStart, updateEnd - updateStart).Contains("WriteAll", StringComparison.Ordinal),
            "AutoBanker frame callback does not perform synchronous file I/O");
        True(!hud.Contains("_ready = false;\r\n            _ready = false;", StringComparison.Ordinal) &&
            !hud.Contains("_ready = false;\n            _ready = false;", StringComparison.Ordinal) &&
            hud.Contains("drew && !string.Equals(_lastDiagnosticState, \"render-call-complete\"", StringComparison.Ordinal),
            "HUD cleanup is non-duplicated and successful-render logging allocates only when its state changes");
    }

    private static void FpsLimiterRemovalSourceSafety()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdomRuntime.cs"));
        string diagnostics = File.ReadAllText(Path.Combine(projectRoot, "RuntimePerformanceDiagnostics.cs"));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string renderer = File.ReadAllText(Path.Combine(projectRoot, "VillageHUDRenderer.cs"));
        string runtimeProfiler = File.ReadAllText(Path.Combine(projectRoot, "RuntimePerformanceDiagnostics.cs"));
        string collectorHud = File.ReadAllText(Path.Combine(projectRoot, "CollectorHUD.cs"));
        string gameRoot = Environment.GetEnvironmentVariable("KTC_GAME_ROOT");
        if (string.IsNullOrEmpty(gameRoot)) gameRoot = @"C:\Program Files (x86)\Steam\steamapps\common\Kingdom Two Crowns";
        string installedConfig = File.ReadAllText(Path.Combine(gameRoot, "BepInEx", "config", "betterkingdom.collectors.cfg"));

        True(!File.Exists(Path.Combine(projectRoot, "FpsCapController.cs")) &&
            !File.Exists(Path.Combine(projectRoot, "FpsCapRules.cs")) &&
            !project.Contains("FpsCapController.cs", StringComparison.Ordinal) &&
            !project.Contains("FpsCapRules.cs", StringComparison.Ordinal),
            "FPS limiter implementation and build items are removed");
        True(!plugin.Contains("FPSCap", StringComparison.Ordinal) &&
            !plugin.Contains("F10", StringComparison.Ordinal) &&
            !plugin.Contains("FpsCapRuntime", StringComparison.Ordinal) &&
            !runtime.Contains("F10", StringComparison.Ordinal) &&
            !runtime.Contains("Application.targetFrameRate", StringComparison.Ordinal) &&
            !runtime.Contains("QualitySettings.vSyncCount", StringComparison.Ordinal) &&
            !diagnostics.Contains("Application.targetFrameRate", StringComparison.Ordinal) &&
            !diagnostics.Contains("QualitySettings.vSyncCount", StringComparison.Ordinal),
            "no Better Kingdom runtime path polls F10 or reads/writes Unity frame-cap settings");
        True(runtime.Contains("DayClockRenderer.Tick()", StringComparison.Ordinal) &&
            runtime.Contains("DayClockRenderer.OnGUI()", StringComparison.Ordinal) &&
            plugin.Contains("RegisterInjectedType<BetterKingdomRuntime>", StringComparison.Ordinal),
            "the replacement persistent driver preserves integrated DayClock lifecycle");
        True(!File.Exists(Path.Combine(projectRoot, "HudFrameRate.cs")) &&
            !File.Exists(Path.Combine(projectRoot, "FrameTimeWindow.cs")) &&
            !project.Contains("HudFrameRate.cs", StringComparison.Ordinal) &&
            !project.Contains("FrameTimeWindow.cs", StringComparison.Ordinal) &&
            !runtime.Contains("HudFrameRate", StringComparison.Ordinal) &&
            !renderer.Contains("_fpsLine", StringComparison.Ordinal) &&
            !renderer.Contains("FPS", StringComparison.Ordinal) &&
            !collectorHud.Contains("HudFrameRate", StringComparison.Ordinal) &&
            !collectorHud.Contains("_performanceLine", StringComparison.Ordinal) &&
            runtimeProfiler.Contains("SampleFrame", StringComparison.Ordinal),
            "the VillageHUD FPS-only sampler is removed while the opt-in runtime profiler remains");
        True(plugin.Contains("Config.Bind(\"AutoBanker\", \"BankReserve\", 200", StringComparison.Ordinal),
            "AutoBanker keeps its configurable Banker reserve");
        True(installedConfig.Contains("BankReserve = 200", StringComparison.Ordinal) &&
            installedConfig.Contains("OnePurchaseTestMode = false", StringComparison.Ordinal) &&
            !installedConfig.Contains("FPSCap", StringComparison.Ordinal) &&
            !installedConfig.Contains("[Performance]", StringComparison.Ordinal),
            "installed test fixture preserves the bank reserve and has no Better Kingdom FPS-cap setting");
        True(diagnostics.Contains("EnablePerformanceDiagnostics", StringComparison.Ordinal) &&
            diagnostics.Contains("p50/p95/p99", StringComparison.Ordinal) &&
            diagnostics.Contains("GetAllocatedBytesForCurrentThread", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"EnablePerformanceDiagnostics\", false", StringComparison.Ordinal),
            "runtime profiling is opt-in and reports frame percentiles and supported managed allocations");
    }

    private static void GreedWaveDiagnosticsSourceSafety()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        string diagnostics = File.ReadAllText(Path.Combine(projectRoot, "GreedWaveDiagnostics.cs"));
        True(plugin.Contains("Config.Bind(\"Diagnostics\", \"EnableGreedDiagnostics\", false", StringComparison.Ordinal) &&
            diagnostics.Contains("ScheduleWaveToday", StringComparison.Ordinal) &&
            diagnostics.Contains("Plugin.EnableGreedDiagnostics.Value &&", StringComparison.Ordinal) &&
            diagnostics.Contains("MaxScheduleReportsPerIslandDay", StringComparison.Ordinal) &&
            diagnostics.Contains("kingdom.AllPortals", StringComparison.Ordinal) &&
            diagnostics.Contains("activeInHierarchy", StringComparison.Ordinal),
            "Greed observation is opt-in, event-based, bounded per island/day, and snapshots current native portals");
        True(!diagnostics.Contains("SpawnGreed", StringComparison.Ordinal) &&
            !diagnostics.Contains("Instantiate(", StringComparison.Ordinal) &&
            !diagnostics.Contains("SetActive(", StringComparison.Ordinal) &&
            !diagnostics.Contains("ShopPlanner", StringComparison.Ordinal),
            "Greed diagnostics never modify wave or building state");
    }

    private static void HudSnapshotRules()
    {
        string[] current = { "Peasants 8", "Coins 12 · Gems 0" };
        string[] previous = { "Peasants 8", "Coins 12 · Gems 0" };
        True(VillageHudTextRules.SnapshotChanged(current, previous, false, false, false),
            "first HUD sample requires a rendered snapshot");
        True(!VillageHudTextRules.SnapshotChanged(current, previous, true, false, false),
            "unchanged HUD data reuses the existing text and texture");
        current[1] = "Coins 13 · Gems 0";
        True(VillageHudTextRules.SnapshotChanged(current, previous, true, false, false),
            "changed currency invalidates the rendered HUD snapshot");
        True(VillageHudTextRules.SnapshotChanged(previous, previous, true, true, false),
            "changing compact/detailed mode rebuilds the HUD text");
        True(VillageHudTextRules.SnapshotChanged(current, new[] { "Peasants 8" }, true, false, false),
            "snapshot shape mismatch fails closed and requests a rebuild");
    }

    private static void IntegratedFeatureRules()
    {
        True(DayClockRules.TryFormat(16, 12.5f, "Spring", 16, out string clock), "valid native clock sample formats");
        Equal("Day 16  12:30\nSpring · Day 16", clock, "clock preserves hour and minute from native currentTime");
        True(DayClockRules.TryFormat(1, 24f, "Winter", 1, out _), "24:00 transition value remains renderable");
        True(!DayClockRules.TryFormat(0, 12f, "Spring", 1, out _), "nonpositive native day is rejected");
        True(!DayClockRules.TryFormat(1, float.NaN, "Spring", 1, out _), "nonfinite native time is rejected");
        True(!DayClockRules.TryFormat(1, 25f, "Spring", 1, out _), "out-of-range native time is rejected");

        True(WorkerIntegrationRules.TryScale(10f, 1.4f, 0.25f, 4f, out float run) && Math.Abs(run - 14f) < 0.001f,
            "Worker run multiplier applies to the verified native baseline");
        True(WorkerIntegrationRules.TryScale(2f, 0.5f, 0.1f, 2f, out float work) && Math.Abs(work - 1f) < 0.001f,
            "Worker workTime multiplier shortens the native work duration");
        True(!WorkerIntegrationRules.TryScale(0f, 1.4f, 0.25f, 4f, out _), "invalid native Worker baseline is left unchanged");
        Equal(0, WorkerIntegrationRules.SelectLeastOccupiedSector(new[] { 0, 0, 1 }, -1), "idle worker distribution selects first least-loaded actual sector");
        Equal(1, WorkerIntegrationRules.SelectLeastOccupiedSector(new[] { 2, 1, 1 }, 1), "balanced sector preference avoids an unnecessary relocation");
        True(WorkerIntegrationRules.IsRelocationNeeded(0f, 12f, 12f), "minimum relocation threshold is inclusive");
        True(!WorkerIntegrationRules.IsRelocationNeeded(0f, 11.9f, 12f), "short idle-worker movement is suppressed");

        True(ArmyIntegrationRules.TryScaleDamage(3, 2f, out int damage) && damage == 6,
            "army tuning scales a positive native damage value once");
        True(!ArmyIntegrationRules.TryScaleDamage(int.MaxValue, 2f, out _), "army damage overflow is rejected");
        True(!ArmyIntegrationRules.TryScaleDamage(-1, 2f, out _), "invalid native damage is not amplified");
        Equal(1f, ArmyIntegrationRules.ClampChance(2f), "perfect shot probability is clamped");
        Equal(0.5f, ArmyIntegrationRules.ClampChance(float.NaN), "invalid shot probability falls back safely");
        Equal(1f, ArmyIntegrationRules.ClampArcherFormationMultiplier(0.55f), "sub-native wall spacing multiplier cannot crowd archers");
        Equal(1.25f, ArmyIntegrationRules.ClampArcherFormationMultiplier(1.25f), "larger Archer formation spacing remains configurable");
        Equal(2f, ArmyIntegrationRules.ClampArcherFormationMultiplier(4f), "Archer formation scaling remains bounded");
        Equal(1f, ArmyIntegrationRules.ClampArcherFormationMultiplier(float.NaN), "invalid Archer formation multiplier restores native spacing");
    }

    private static void SmartOverhaulRulesTests()
    {
        var archerTargets = new List<SmartArcherTargetCandidate>
        {
            new SmartArcherTargetCandidate { InstanceId = -17, ActiveThreat = true, IsAttacking = false, DistanceSquared = 4f },
            new SmartArcherTargetCandidate { InstanceId = 8, ActiveThreat = true, IsAttacking = true, DistanceSquared = 100f },
            new SmartArcherTargetCandidate { InstanceId = 9, ActiveThreat = false, IsAttacking = true, DistanceSquared = 1f },
            new SmartArcherTargetCandidate { InstanceId = 10, ActiveThreat = true, IsAttacking = true, DistanceSquared = 0.5f, ClaimedByOther = true }
        };
        True(SmartOverhaulRules.TryChooseArcherTarget(archerTargets, 0, out int targetIndex),
            "active unclaimed Archer target can be selected");
        Equal(1, targetIndex, "attacking active threat outranks a closer passive threat and claimed targets");
        True(SmartOverhaulRules.TryChooseArcherTarget(archerTargets, -17, out targetIndex),
            "negative Unity instance IDs remain valid native target identities");
        Equal(1, targetIndex, "an active attacker can supersede a passive current target");
        archerTargets[1] = new SmartArcherTargetCandidate { InstanceId = 8, ActiveThreat = true, IsAttacking = false, DistanceSquared = 100f };
        True(SmartOverhaulRules.TryChooseArcherTarget(archerTargets, -17, out targetIndex),
            "a valid passive current target remains available when no attacker is present");
        Equal(0, targetIndex, "passive native target is retained when no higher-priority threat exists");
        archerTargets[1] = new SmartArcherTargetCandidate { InstanceId = 8, ActiveThreat = true, IsAttacking = true, DistanceSquared = 100f };
        archerTargets[0] = new SmartArcherTargetCandidate { InstanceId = -17, ActiveThreat = true, ClaimedByOther = true };
        True(SmartOverhaulRules.TryChooseArcherTarget(archerTargets, -17, out targetIndex),
            "a target claimed by another Archer can be reassigned to an unclaimed threat");
        Equal(1, targetIndex, "exclusive target claim avoids duplicate Archer focus");
        True(!SmartOverhaulRules.TryChooseArcherTarget(new[] {
            new SmartArcherTargetCandidate { InstanceId = 0, ActiveThreat = true, IsAttacking = true, DistanceSquared = 1f }
        }, 0, out _), "zero/invalid Unity target IDs are rejected without rejecting negative IDs");

        True(SmartOverhaulRules.TryBuildArcherWallSlots(0f, true, 20f, 4, 1f, 2f, 3f, out float[] left),
            "left Archer lane fits in actual interior bounds");
        Equal(3f, left[0], "left wall slot clears collider and native distance");
        Equal(12f, left[3], "left wall slots preserve native spacing");
        True(SmartOverhaulRules.TryBuildArcherWallSlots(20f, false, 0f, 4, 1f, 2f, 3f, out float[] right),
            "right Archer lane mirrors the left lane");
        Equal(17f, right[0], "right wall slot is on the protected interior side");
        Equal(8f, right[3], "right wall slots preserve native spacing");
        True(!SmartOverhaulRules.TryBuildArcherWallSlots(0f, true, 10f, 5, 1f, 2f, 3f, out _),
            "insufficient wall interval is rejected instead of overlapping slots");
        True(SmartOverhaulRules.TryBuildArcherWallSlots(-20f, true, 400f, 200, 0.5f, 1f, 1.5f, out float[] large) && large.Length == 200,
            "planner supports 200 slots when real interval capacity is sufficient");
        True(!SmartOverhaulRules.TryBuildArcherWallSlots(-20f, true, 80f, 50, 1f, 2f, 3f, out _),
            "large formations do not exceed the supplied wall geometry");
        foreach (int count in new[] { 10, 50, 100, 200 })
        {
            float first = 1.5f + 2.5f;
            float span = first + (count - 1) * 3f;
            float[] leftFormation;
            float[] rightFormation;
            bool leftFits = SmartOverhaulRules.TryBuildArcherWallSlots(0f, true, span, count, 1.5f, 2.5f, 3f, out leftFormation);
            bool rightFits = SmartOverhaulRules.TryBuildArcherWallSlots(span, false, 0f, count, 1.5f, 2.5f, 3f, out rightFormation);
            True(leftFits && rightFits,
                "symmetric left/right wall formations fit exact available geometry for " + count + " Archers");
            Equal(first, leftFormation[0], "left formation respects collider and native clearance for " + count);
            Equal(span - first, rightFormation[0], "right formation respects mirrored collider clearance for " + count);
            for (int i = 1; i < count; i++)
                Equal(3f, Math.Abs(leftFormation[i] - leftFormation[i - 1]), "left native slot spacing for " + count);
        }
        True(!SmartOverhaulRules.TryBuildArcherWallSlots(0f, true, 3.99f, 1, 1.5f, 2.5f, 3f, out _) &&
            !SmartOverhaulRules.TryBuildArcherWallSlots(float.NaN, true, 20f, 2, 1f, 2f, 3f, out _),
            "insufficient clearance and non-finite geometry are rejected");

        True(SmartOverhaulRules.TryBuildKnightEscortSlots(20f, true, 3, 2f, 2f, 0f, 30f, out float[] rightAttack),
            "rightward Knight escort plan stays behind the Knight");
        Equal(18f, rightAttack[0], "rightward escort remains to the Knight's rear");
        Equal(14f, rightAttack[2], "rightward escort keeps native-derived spacing");
        True(SmartOverhaulRules.TryBuildKnightEscortSlots(10f, false, 2, 1f, 2f, 0f, 20f, out float[] leftAttack),
            "leftward Knight escort plan mirrors direction");
        Equal(11f, leftAttack[0], "leftward escort remains to the Knight's rear");
        True(!SmartOverhaulRules.TryBuildKnightEscortSlots(1f, true, 4, 3f, 2f, 0f, 10f, out _),
            "escort slots outside safe bounds are rejected");
        True(SmartOverhaulRules.TryExpandKnightEscortRange(2f, 6f, 1.25f, out float escortMin, out float escortMax),
            "native Knight escort range can be expanded from verified native bounds");
        Equal(2f, escortMin, "native minimum distance from Knight is retained");
        Equal(7f, escortMax, "only the trailing range span is increased for formation spacing");
        True(!SmartOverhaulRules.TryExpandKnightEscortRange(2f, 2f, 1.25f, out _, out _) &&
            !SmartOverhaulRules.TryExpandKnightEscortRange(-1f, 4f, 1.25f, out _, out _) &&
            !SmartOverhaulRules.TryExpandKnightEscortRange(2f, 4f, 3f, out _, out _),
            "invalid or excessive native Knight spacing is rejected");

        var work = new List<SmartWorkCandidate>
        {
            new SmartWorkCandidate { Kind = SmartWorkKind.Construction, X = 2f, Capacity = 2, Assigned = 0, Available = true },
            new SmartWorkCandidate { Kind = SmartWorkKind.WallRepair, X = 20f, DamageRatio = 0.2f, Capacity = 2, Assigned = 0, Available = true },
            new SmartWorkCandidate { Kind = SmartWorkKind.WallRepair, X = 8f, DamageRatio = 0.8f, Capacity = 1, Assigned = 0, Available = true },
            new SmartWorkCandidate { Kind = SmartWorkKind.WallRepair, X = 1f, DamageRatio = 1f, Capacity = 1, Assigned = 1, Available = true }
        };
        True(SmartOverhaulRules.TryChooseWork(work, 7f, 30f, out int selected), "available commanded work is selectable");
        Equal(2, selected, "most damaged eligible wall is prioritized over construction");
        var balancedRepairs = new List<SmartWorkCandidate>
        {
            new SmartWorkCandidate { Kind = SmartWorkKind.WallRepair, X = 7f, DamageRatio = 0.75f, Capacity = 4, Assigned = 3, Available = true },
            new SmartWorkCandidate { Kind = SmartWorkKind.WallRepair, X = 16f, DamageRatio = 0.75f, Capacity = 4, Assigned = 0, Available = true }
        };
        True(SmartOverhaulRules.TryChooseWork(balancedRepairs, 7f, 30f, out selected),
            "multiple equivalent repair jobs can be balanced between idle Workers");
        Equal(1, selected, "equal-severity repairs prefer the lower-occupancy job over the nearest crowded job");
        work[2] = new SmartWorkCandidate { Kind = SmartWorkKind.WallRepair, X = 8f, DamageRatio = 0.8f, Capacity = 1, Assigned = 1, Available = true };
        True(SmartOverhaulRules.TryChooseWork(work, 7f, 30f, out selected), "full repair site is skipped");
        Equal(1, selected, "next eligible repair is selected before building");
        True(SmartOverhaulRules.TryChooseWork(new[] { work[0] }, 1.5f, 5f, out selected), "construction remains assignable when no repairs are eligible");
        Equal(0, selected, "nearest commanded construction is selected");
        True(!SmartOverhaulRules.TryChooseWork(new[] { work[0] }, 100f, 5f, out _), "distant workers are not pulled across the kingdom");
        Equal(8f, SmartOverhaulRules.WorkerNoCandidateBackoff(4f), "idle worker scan backs off to eight seconds");
        Equal(30f, SmartOverhaulRules.WorkerNoCandidateBackoff(20f), "idle worker scan backoff is capped at thirty seconds");
        Equal(8f, SmartOverhaulRules.WorkerNoCandidateBackoff(float.NaN), "invalid worker interval fails to a safe bounded backoff");

        True(StatueEnhancementRules.IsActivated(2, 2), "only the native Activated deity status enables a blessing");
        True(!StatueEnhancementRules.IsActivated(1, 2), "locked deity status does not enable an enhancement");
        True(StatueEnhancementRules.TryApplyWorkTimeBonus(2f, 0.8f, out float workTime) && Math.Abs(workTime - 1.6f) < 0.001f,
            "20-percent work interval bonus is derived from the captured baseline");
        True(StatueEnhancementRules.TryApplyWorkTimeBonus(2f, 0.8f, out float repeatedWorkTime) &&
            Math.Abs(repeatedWorkTime - workTime) < 0.001f,
            "reconciliation always computes from the same native baseline and cannot stack the work bonus");
        True(!StatueEnhancementRules.TryApplyWorkTimeBonus(2f, 4f, out _), "unsafe work-time multiplier is rejected");
        True(StatueEnhancementRules.TryApplyWallHitPointBonus(100, 1.25f, out int hp) && hp == 125,
            "builder statue wall maximum is scaled from a native maximum");
        True(!StatueEnhancementRules.TryApplyWallHitPointBonus(int.MaxValue, 3f, out _), "wall maximum overflow is rejected");
        Equal(0.99f, StatueEnhancementRules.ClampAccuracy(0.99f), "statue Archer accuracy target is bounded without guaranteeing hits");
    }

    private static void ArcherNativeWallOwnershipRulesTests()
    {
        const int stand = 1, wall = 8;
        True(ArcherDefensePositionRules.IsWallDefenseOwner(wall, wall, stand, false, true),
            "native wall ownership survives arrival when ShouldGoToWall no longer requests a return");
        True(ArcherDefensePositionRules.IsWallDefenseOwner(stand, wall, stand, true, true) &&
            ArcherDefensePositionRules.IsWallDefenseOwner(stand, wall, stand, false, false),
            "idle independent Archers may return to the wall when native timing requests it or the kingdom is unsafe");
        True(!ArcherDefensePositionRules.IsWallDefenseOwner(stand, wall, stand, false, true),
            "safe native idle ownership does not become wall defense merely because a target was cached");
        foreach (int otherNativeOwner in new[] { 2, 4, 16, 32, 64, 128, 256, 512, 1024, 32768, 65536 })
            True(!ArcherDefensePositionRules.IsWallDefenseOwner(otherNativeOwner, wall, stand, true, false),
                "wall correction preserves native Knight, tower, hunt, flee and other movement owner " + otherNativeOwner);

        // Serialized resources.assets geometry: the Archer ground circle has radius .15625
        // at local X zero; Wall3/Bamboo and Wall4/Bamboo/Horn use asymmetric polygons.
        const float bodyRadius = 0.15625f, contact = 0.01f;
        string[] nativeWallNames = { "Wall3/Bamboo", "Wall4/Bamboo/Horn" };
        float[] wallMinOffsets = { -0.34f, -0.25f };
        float[] wallMaxOffsets = { 0.38f, 0.35f };
        float[] expectedRightBoundaries = { 9.49375f, 9.58375f };
        float[] expectedUnmirroredLeftBoundaries = { -9.45375f, -9.48375f };
        for (int wallIndex = 0; wallIndex < nativeWallNames.Length; wallIndex++)
        {
            string wallName = nativeWallNames[wallIndex];
            True(ArcherDefensePositionRules.TryComputePhysicalBoundary(
                    10f + wallMinOffsets[wallIndex], 10f + wallMaxOffsets[wallIndex],
                    -bodyRadius, bodyRadius, contact, 0f, 1, out float rightBoundary, out float bodyPitch),
                "serialized " + wallName + " obstacle and Archer ground body produce a right boundary");
            True(Math.Abs(rightBoundary - expectedRightBoundaries[wallIndex]) < 0.00001f &&
                Math.Abs(bodyPitch - 0.3325f) < 0.00001f,
                "serialized " + wallName + " clearance uses the physical body radius and contact margin");
            True(ArcherDefensePositionRules.TryComputePhysicalBoundary(
                    -10f - wallMaxOffsets[wallIndex], -10f - wallMinOffsets[wallIndex],
                    -bodyRadius, bodyRadius, contact, 0f, -1, out float mirroredLeftBoundary, out float leftPitch) &&
                Math.Abs(rightBoundary + mirroredLeftBoundary) < 0.00001f &&
                Math.Abs(bodyPitch - leftPitch) < 0.00001f,
                "serialized " + wallName + " bounds and body clearance mirror when the wall transform is mirrored");
            True(ArcherDefensePositionRules.TryComputePhysicalBoundary(
                    -10f + wallMinOffsets[wallIndex], -10f + wallMaxOffsets[wallIndex],
                    -bodyRadius, bodyRadius, contact, 0f, -1, out float unmirroredLeftBoundary, out _) &&
                Math.Abs(unmirroredLeftBoundary - expectedUnmirroredLeftBoundaries[wallIndex]) < 0.00001f,
                "serialized " + wallName + " keeps its actual asymmetric inner edge when the left wall is not mirrored");
            True(ArcherDefensePositionRules.TryResolveSharedNearBoundary(10f, 1f, rightBoundary, 0f, 1,
                    out float rightNear) && Math.Abs(rightNear - 9f) < 0.00001f &&
                ArcherDefensePositionRules.TryResolveSharedNearBoundary(-10f, 1f, mirroredLeftBoundary, 0f, -1,
                    out float leftNear) && Math.Abs(leftNear + 9f) < 0.00001f,
                "serialized " + wallName + " preserves native one-unit front-row standoff beyond minimum collider clearance");
            True(ArcherDefensePositionRules.TryResolveSharedNearBoundary(10f, 0.1f, rightBoundary, 0f, 1,
                    out float physicalRightNear) && Math.Abs(physicalRightNear - rightBoundary) < 0.00001f &&
                ArcherDefensePositionRules.TryResolveSharedNearBoundary(-10f, 0.1f, mirroredLeftBoundary, 0f, -1,
                    out float physicalLeftNear) && Math.Abs(physicalLeftNear - mirroredLeftBoundary) < 0.00001f,
                "serialized " + wallName + " requires deeper physical clearance if the native standoff is too small");
        }
        True(ArcherDefensePositionRules.TryComputePhysicalBoundary(9.66f, 10.38f,
                0.25f - bodyRadius, 0.25f + bodyRadius, contact, 0f, 1, out float offsetRight, out float offsetPitch) &&
            Math.Abs(offsetRight - 9.24375f) < 0.00001f && Math.Abs(offsetPitch - 0.3325f) < 0.00001f &&
            ArcherDefensePositionRules.TryComputePhysicalBoundary(-10.38f, -9.66f,
                -0.25f - bodyRadius, -0.25f + bodyRadius, contact, 0f, -1, out float offsetLeft, out _) &&
            Math.Abs(offsetRight + offsetLeft) < 0.00001f,
            "physical root targets account for body offsets and mirrored actor scale without changing collider pitch");
        True(ArcherDefensePositionRules.TryResolveSharedNearBoundary(110f, 1f, 109.49375f, 100f, 1,
                out float translatedNear) && Math.Abs(translatedNear - 109f) < 0.00001f,
            "native guard standoff is relative to its real anchor rather than a world-origin assumption");
        True(!ArcherDefensePositionRules.TryComputePhysicalBoundary(10f, 10f, -bodyRadius, bodyRadius,
                contact, 0f, 1, out _, out _) &&
            !ArcherDefensePositionRules.TryComputePhysicalBoundary(9f, 10f, bodyRadius, -bodyRadius,
                contact, 0f, 1, out _, out _) &&
            !ArcherDefensePositionRules.TryComputePhysicalBoundary(9f, 10f, -bodyRadius, bodyRadius,
                -contact, 0f, 1, out _, out _) &&
            !ArcherDefensePositionRules.TryComputePhysicalBoundary(9f, 10f, -bodyRadius, bodyRadius,
                contact, 0f, 0, out _, out _) &&
            !ArcherDefensePositionRules.TryComputePhysicalBoundary(0.1f, 0.2f, -bodyRadius, bodyRadius,
                contact, 0f, 1, out _, out _) &&
            !ArcherDefensePositionRules.TryComputePhysicalBoundary(float.NaN, 10f, -bodyRadius, bodyRadius,
                contact, 0f, 1, out _, out _),
            "invalid, degenerate or center-crossing physical geometry cannot create a defensive boundary");
        True(!ArcherDefensePositionRules.TryResolveSharedNearBoundary(10f, 0f, 9.4f, 0f, 1, out _) &&
            !ArcherDefensePositionRules.TryResolveSharedNearBoundary(10f, -1f, 9.4f, 0f, 1, out _) &&
            !ArcherDefensePositionRules.TryResolveSharedNearBoundary(10f, 1f, float.NaN, 0f, 1, out _) &&
            !ArcherDefensePositionRules.TryResolveSharedNearBoundary(10f, 1f, 9.4f, 0f, 0, out _) &&
            !ArcherDefensePositionRules.TryResolveSharedNearBoundary(0.5f, 1f, 0.3f, 0f, 1, out _),
            "invalid standoff and targets crossing the kingdom center fail closed");

        const float normalMagnitude = 11f, boostedMagnitude = 12f, signedGravity = -15f;
        True(ArcherDefensePositionRules.TrySelectNormalShotRange(
                boostedMagnitude * boostedMagnitude / -signedGravity, normalMagnitude, signedGravity,
                out float normalRange) && Math.Abs(normalRange - 121f / 15f) < 0.00001f,
            "serialized Norselands negative gravity produces the ordinary shot range rather than the boosted maximum");
        True(normalRange < boostedMagnitude * boostedMagnitude / -signedGravity,
            "an ordinary defender cannot acquire extra planning range from the boosted native Range getter");
        True(ArcherDefensePositionRules.TrySelectNormalShotRange(5f, normalMagnitude, signedGravity,
                out float boundedRange) && boundedRange == 5f,
            "a smaller native configured range still bounds the ordinary shot range");
        True(ArcherDefensePositionRules.TrySelectNormalShotRange(169f / 22.5f, 12f, -22.5f,
                out float greeceRange) && Math.Abs(greeceRange - 6.4f) < 0.00001f &&
            ArcherDefensePositionRules.TrySelectNormalShotRange(121f / 15f, 10f, -15f,
                out float oakRange) && Math.Abs(oakRange - 100f / 15f) < 0.00001f,
            "serialized Greece and OakAndBirch attacks preserve their distinct normal magnitudes and negative gravity");
        True(!ArcherDefensePositionRules.TrySelectNormalShotRange(9f, 11f, 15f, out _) &&
            !ArcherDefensePositionRules.TrySelectNormalShotRange(9f, 11f, 0f, out _) &&
            !ArcherDefensePositionRules.TrySelectNormalShotRange(9f, float.NaN, -15f, out _) &&
            !ArcherDefensePositionRules.TrySelectNormalShotRange(float.PositiveInfinity, 11f, -15f, out _) &&
            !ArcherDefensePositionRules.TrySelectNormalShotRange(9f, float.MaxValue, -15f, out _),
            "invalid signed gravity, non-finite data and magnitude overflow fail closed");

        const float nativeEpsilon = 0.0625f;
        True(ArcherDefensePositionRules.HasArrived(8f, 8f, nativeEpsilon) &&
            ArcherDefensePositionRules.HasArrived(8f - nativeEpsilon, 8f, nativeEpsilon) &&
            ArcherDefensePositionRules.HasArrived(-8f + nativeEpsilon, -8f, nativeEpsilon),
            "native Mover arrival tolerance is inclusive and mirrored on either wall");
        True(!ArcherDefensePositionRules.HasArrived(8f - nativeEpsilon - 0.001f, 8f, nativeEpsilon) &&
            !ArcherDefensePositionRules.HasArrived(-8f + nativeEpsilon + 0.001f, -8f, nativeEpsilon),
            "defenders outside native arrival tolerance must converge even if a shot is eligible");
        True(!ArcherDefensePositionRules.HasArrived(float.NaN, 8f, nativeEpsilon) &&
            !ArcherDefensePositionRules.HasArrived(8f, float.PositiveInfinity, nativeEpsilon) &&
            !ArcherDefensePositionRules.HasArrived(8f, 8f, 0f) &&
            !ArcherDefensePositionRules.HasArrived(8f, 8f, -nativeEpsilon),
            "arrival requires finite positions and a positive native tolerance");
    }

    private static void ArcherWallTargetRulesTests()
    {
        True(ArcherDefensePositionRules.TryPlanNativeGuardSlot(9.2f, 10f, 8.7f, 0f,
                1f, 0.45f, 0, 0.2f, true, out int rightDepth, out float rightOffset, out float rightTarget),
            "native guard assignment accepts a safe front-row position on the right");
        Equal(0, rightDepth, "right-side native guard depth is normalized");
        True(Math.Abs(rightTarget - 8.2f) < 0.001f && rightOffset >= 0f,
            "right-side random offset is replaced to preserve minimum wall standoff");
        True(ArcherDefensePositionRules.IsColliderClear(rightTarget, 8.7f, true) &&
            ArcherDefensePositionRules.IsBetweenCenterAndWall(0f, rightTarget, 10f, true),
            "right shared target clears the solid wall and remains on the kingdom side");
        True(Math.Abs(ArcherDefensePositionRules.ComputeNativeGuardTargetX(9.2f, 1, rightDepth,
                0.45f, 1f, rightOffset) - rightTarget) < 0.001f,
            "right native target formula reconstructs the corrected depth and offset");

        True(ArcherDefensePositionRules.TryPlanNativeGuardSlot(-9.2f, -10f, -7.8f, 0f,
                1f, 0.45f, 12, 0.65f, false, out int leftDepth, out float leftOffset, out float leftTarget),
            "native guard assignment accepts a safe front-row position on the left");
        Equal(0, leftDepth, "left-side native guard depth is normalized");
        True(Math.Abs(leftTarget + 7.8f) < 0.001f && leftOffset >= 0f,
            "left-side random offset is replaced symmetrically for measured wall clearance");
        True(ArcherDefensePositionRules.IsColliderClear(leftTarget, -7.8f, false) &&
            ArcherDefensePositionRules.IsBetweenCenterAndWall(0f, leftTarget, -10f, false),
            "left shared target clears the solid wall and remains on the kingdom side");
        True(Math.Abs(ArcherDefensePositionRules.ComputeNativeGuardTargetX(-9.2f, -1, leftDepth,
                0.45f, 1f, leftOffset) - leftTarget) < 0.001f,
            "left native target formula reconstructs the corrected depth and offset");

        foreach (int population in new[] { 50, 100, 250, 500, 1000 })
        {
            float rightMin = float.PositiveInfinity, rightMax = float.NegativeInfinity;
            float leftMin = float.PositiveInfinity, leftMax = float.NegativeInfinity;
            for (int index = 0; index < population; index++)
            {
                int depth = index;
                float randomOffset = (index % 9) * 0.11f;
                bool rightValid = ArcherDefensePositionRules.TryPlanNativeGuardSlot(9.2f, 10f, 8.7f, 0f,
                    1f, 0.45f, depth, randomOffset, true,
                    out int normalizedRightDepth, out float normalizedRightOffset, out float targetRight);
                bool leftValid = ArcherDefensePositionRules.TryPlanNativeGuardSlot(-9.2f, -10f, -7.8f, 0f,
                    1f, 0.45f, depth, randomOffset, false,
                    out int normalizedLeftDepth, out float normalizedLeftOffset, out float targetLeft);
                True(rightValid && leftValid,
                    "population assignment remains valid on both walls: " + population);
                Equal(0, normalizedRightDepth, "all right guard depths normalize for population " + population);
                Equal(0, normalizedLeftDepth, "all left guard depths normalize for population " + population);
                True(Math.Abs(targetRight - rightTarget) < 0.001f && Math.Abs(targetLeft - leftTarget) < 0.001f,
                    "depth and random offset do not spread the native target for population " + population);
                True(normalizedRightOffset >= 0f && normalizedLeftOffset >= 0f,
                    "normalized native offsets preserve positive clearance for population " + population);
                rightMin = Math.Min(rightMin, targetRight); rightMax = Math.Max(rightMax, targetRight);
                leftMin = Math.Min(leftMin, targetLeft); leftMax = Math.Max(leftMax, targetLeft);
            }
            True(Math.Abs(rightMax - rightMin) < 0.001f && Math.Abs(leftMax - leftMin) < 0.001f,
                "no population-dependent defensive target spread at N=" + population);
        }

        True(!ArcherDefensePositionRules.TryPlanNativeGuardSlot(9.2f, 10f, -1f, 0f,
                1f, 0.45f, 4, 0.3f, true, out _, out _, out _),
            "unsafe physical boundary fails closed on the right");
        True(!ArcherDefensePositionRules.TryPlanNativeGuardSlot(-9.2f, -10f, 1f, 0f,
                1f, 0.45f, 4, 0.3f, false, out _, out _, out _),
            "unsafe physical boundary fails closed on the left");
        True(!ArcherDefensePositionRules.TryPlanNativeGuardSlot(9.2f, 10f, 8.7f, 0f,
                1f, 0f, 4, 0.3f, true, out _, out _, out _) &&
            !ArcherDefensePositionRules.TryPlanNativeGuardSlot(9.2f, 10f, 8.7f, 0f,
                1f, 0.45f, -1, 0.3f, true, out _, out _, out _),
            "invalid spacing and negative native depth fail closed");

        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string correction = File.ReadAllText(Path.Combine(root, "IndependentArcherWallCorrection.cs"));
        string defensePlanner = File.ReadAllText(Path.Combine(root, "ArcherDefensePositionRules.cs"));
        string runtime = File.ReadAllText(Path.Combine(root, "BetterKingdomRuntime.cs"));
        string army = File.ReadAllText(Path.Combine(root, "ArmyTuning.cs"));
        string plugin = File.ReadAllText(Path.Combine(root, "Plugin.cs"));
        True(correction.Contains("[HarmonyPatch(typeof(Archer), nameof(Archer.SetGuardSide), typeof(Side), typeof(int))]") &&
            correction.Contains("BeginNativeGuardDepthAssignment") &&
            correction.Contains("CompleteNativeGuardDepthAssignment") &&
            correction.Contains("Side __0, ref int __1") &&
            correction.Contains("depth = 0") && correction.Contains("GameAccess.Write<float>(archer, \"_guardRandomOffset\", state.NormalizedRandomOffset)") &&
            correction.Contains("kingdom.DistributeFreeArchers()"),
            "source contract: native guard assignment owns compact depth and reconciles through native distribution");
        True(correction.Contains("archer.isKnightSoldier || GameAccess.Read<Knight>(archer, \"_knight\") != null") &&
            correction.Contains("archer.inGuardSlot ||") && correction.Contains("GameAccess.Read<bool>(kingdom, \"_hasOverrideGuardPosition\")") &&
            correction.Contains("GameAccess.Read<GuardSlot>(archer, \"_guardSlot\") != null") &&
            correction.Contains("GameAccess.Invoke<bool>(archer, \"ShouldPlayerControl\")") && correction.Contains("TryGetColliderClearBoundary") &&
            correction.Contains("collider.isTrigger") && correction.Contains("!collider.enabled"),
            "source contract: only independent free Archers with verified solid collider geometry can be normalized");
        True(correction.Contains("private static bool Prepare() => false;") &&
            correction.Contains("TickLegacyCompactFormationDisabled") &&
            !runtime.Contains("TickLegacyCompactFormationDisabled") &&
            !correction.Contains("IndependentArcherWallCorrection.PreserveSharedWallDefenseGoal(__instance") &&
            !correction.Contains("IndependentArcherWallCorrection.CorrectNativeWallArrival(__instance") &&
            !runtime.Contains("IndependentArcherWallCorrection.TickDiagnostics();"),
            "source contract: target, arrival and movement-goal overrides are inactive and no legacy planner runs");
        True(correction.Contains("NotifyWallGeometryChanged") &&
            correction.Contains("HandleOnDeath") && correction.Contains("HandleOnPayableUpgrade") &&
            correction.Contains("Wall.OnJobFinish") && correction.Contains("ResetNativeGuardContext") &&
            correction.Contains("NativeGuardSampleBatch = 32") && correction.Contains("NativeGuardSampleInterval = 0.5f") &&
            correction.Contains("actualXSpan(sampled") && correction.Contains("nativeGoalMismatch") &&
            correction.Contains("wallColliderOverlap") && correction.Contains("nativeFireArrowCalls"),
            "source contract: cached geometry invalidation and bounded passive convergence diagnostics cover both walls");
        True(correction.Contains("ArcherWallTargetProfilerPatch") &&
            correction.Contains("ArcherShouldGoToWallProfilerPatch") &&
            correction.Contains("ArcherMoverSetGoalProfilerPatch") &&
            correction.Contains("ArcherShouldShootProfilerPatch") &&
            correction.Contains("MeasureSampled(PerformanceSubsystem.ArcherWallTarget, 8)") &&
            correction.Contains("MeasureSampled(PerformanceSubsystem.ArcherMoverHooks, 64)") &&
            correction.Contains("MeasureSampled(PerformanceSubsystem.ArcherShouldShoot, 16)"),
            "source contract: profiler samples hot Archer hooks at bounded rates");
        True(!correction.Contains("FindObjectsByType", StringComparison.Ordinal) &&
            !correction.Contains("FindObjectsOfType", StringComparison.Ordinal) &&
            !correction.Contains("transform.position =", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Army\", \"EnableIndependentArcherWallCorrection\", true") &&
            plugin.Contains("Config.Bind(\"Diagnostics\", \"EnablePerformanceDiagnostics\", false"),
            "source contract: no scene-wide scans or teleportation; feature and profiling gates remain explicit");
    }
    private static void WorkerSectorGeometryRulesTests()
    {
        True(WorkerIntegrationRules.TryCreateSafeSectorInterval(-20f, true, 20f, true, 8f, 10f,
            out float left, out float right, out WorkerSectorRejection rejection),
            "protected wall pair yields an interior worker interval");
        Equal(-12f, left, "worker interval applies the configured interior margin on the left");
        Equal(12f, right, "worker interval applies the configured interior margin on the right");
        Equal(WorkerSectorRejection.None, rejection, "valid worker interval has no rejection reason");
        True(WorkerIntegrationRules.TryCreateSafeSectorInterval(0f, true, 20f, true, 8f, 1f,
            out left, out right, out rejection), "right kingdom sector accepts the same protected interior geometry");
        Equal(8f, left, "right kingdom sector starts beyond its inner wall margin");
        Equal(12f, right, "right kingdom sector ends before its outer wall margin");
        True(!WorkerIntegrationRules.TryCreateSafeSectorInterval(-20f, false, 20f, true, 8f, 10f,
            out _, out _, out rejection) && rejection == WorkerSectorRejection.UnprotectedBoundary,
            "destroyed wall boundary prevents a worker sector");
        True(!WorkerIntegrationRules.TryCreateSafeSectorInterval(20f, true, -20f, true, 0f, 1f,
            out _, out _, out rejection) && rejection == WorkerSectorRejection.ReversedBounds,
            "reversed wall coordinates fail closed instead of creating an outside sector");
        True(!WorkerIntegrationRules.TryCreateSafeSectorInterval(-10f, true, 10f, true, 8f, 10f,
            out _, out _, out rejection) && rejection == WorkerSectorRejection.TooShort,
            "short protected segment is rejected");
        True(!WorkerIntegrationRules.TryCreateSafeSectorInterval(float.NaN, true, 20f, true, 8f, 10f,
            out _, out _, out rejection) && rejection == WorkerSectorRejection.InvalidGeometry,
            "non-finite wall coordinate fails closed");
        True(!WorkerIntegrationRules.TryCreateSafeSectorInterval(-float.MaxValue, true, float.MaxValue, true, 0f, 1f,
            out _, out _, out rejection) && rejection == WorkerSectorRejection.InvalidGeometry,
            "overflowing world-space interval fails closed");

        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string worker = File.ReadAllText(Path.Combine(root, "WorkerDistribution.cs"));
        True(worker.Contains("outsideKingdomProtection=", StringComparison.Ordinal) &&
            worker.Contains("native wall geometry read failed", StringComparison.Ordinal) &&
            worker.Contains("if (!TryBuildSectors(kingdom, Sectors, out string geometryFailure))", StringComparison.Ordinal),
            "worker geometry failure logs distinguish missing safe intervals and keep the native fallback");
        True(WorkerIntegrationRules.TrySelectMoverSpeed(1.75f, 0.5f, out float moverSpeed) &&
            moverSpeed == 1.75f, "Worker movement prefers the current native Mover speed");
        True(WorkerIntegrationRules.TrySelectMoverSpeed(0f, 0.5f, out moverSpeed) &&
            moverSpeed == 0.5f, "Worker movement can reuse a valid native goal speed when current speed is zero");
        True(!WorkerIntegrationRules.TrySelectMoverSpeed(0f, float.NaN, out _),
            "Worker movement fails closed when native speeds are invalid");
        True(WorkerIntegrationRules.IsAlreadyMovingToward(true, 19f, 20f, 1f) &&
            !WorkerIntegrationRules.IsAlreadyMovingToward(false, 20f, 20f, 1f) &&
            !WorkerIntegrationRules.IsAlreadyMovingToward(true, float.NaN, 20f, 1f),
            "a moving Worker already headed to its chosen sector is not assigned a duplicate goal");
        True(WorkerIntegrationRules.IsPendingTargetStillValid(1, 3, 20f, 20.5f, 1f) &&
            !WorkerIntegrationRules.IsPendingTargetStillValid(1, 3, 20f, 23f, 1f) &&
            !WorkerIntegrationRules.IsPendingTargetStillValid(3, 3, 20f, 20f, 1f),
            "pending Worker movement is reconciled only against a still-matching sector after wall geometry changes");
        True(WorkerIntegrationRules.ShouldPrioritizeCliffWorkers(-1, true, false, true, 1) &&
            !WorkerIntegrationRules.ShouldPrioritizeCliffWorkers(-1, false, false, true, 1) &&
            !WorkerIntegrationRules.ShouldPrioritizeCliffWorkers(-1, true, true, true, 1) &&
            !WorkerIntegrationRules.ShouldPrioritizeCliffWorkers(1, true, false, true, 1),
            "port-to-Cliff priority requires destroyed Dock portals, no non-destroyed portal on Dock side, and an opposite-side Cliff threat");
        Equal(6, WorkerIntegrationRules.CliffWorkerQuota(10, 0.6f),
            "Cliff prioritization targets a 60 percent protected worker share while retaining port-side workers");
        Equal(1, WorkerIntegrationRules.CliffWorkerQuota(2, 0.6f),
            "a protected kingdom with two workers keeps one on each side");
        Equal(2, WorkerIntegrationRules.SelectLeastOccupiedSectorOnSide(new[] { 5, 2, 0 }, new[] { -1, 1, 1 }, true, 0),
            "Cliff-priority selection chooses the least occupied sector on the preferred world side");
        True(worker.Contains("SetGoalNoHaglet(targetX, speed)", StringComparison.Ordinal) &&
            !worker.Contains("SetGoalNoHaglet(targetX, worker.transform.position.y)", StringComparison.Ordinal) &&
            !worker.Contains("mover.movingToGoal || !worker.IsStationary()", StringComparison.Ordinal),
            "SmartWorkers passes speed to the native Mover API and permits eligible moving Workers to be redirected");
        True(worker.Contains("Portal.Type.Dock", StringComparison.Ordinal) &&
            worker.Contains("Portal.Type.Cliff", StringComparison.Ordinal) &&
            worker.Contains("Portal.State.Destroyed", StringComparison.Ordinal) &&
            worker.Contains("portal.canSpawnWave", StringComparison.Ordinal) &&
            worker.Contains("kingdom.AllPortals", StringComparison.Ordinal),
            "port-to-Cliff mode reads Dock/Cliff identity and native spawn eligibility from Kingdom.AllPortals");
    }

    private static void SmartOverhaulSourceSafety()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        string worker = File.ReadAllText(Path.Combine(projectRoot, "SmartWorkerJobPlanner.cs"));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdomRuntime.cs"));
        string archerTargeting = File.ReadAllText(Path.Combine(projectRoot, "SmartArcherTargeting.cs"));
        string statues = File.ReadAllText(Path.Combine(projectRoot, "StatueEnhancements.cs"));
        string army = File.ReadAllText(Path.Combine(projectRoot, "ArmyTuning.cs"));

        True(!plugin.Contains("EnableSmartArcherWallFormation", StringComparison.Ordinal) &&
            !plugin.Contains("EnableSmartKnightFormationPlanning", StringComparison.Ordinal) &&
            !plugin.Contains("EnableSmartKnightNativeSpacing", StringComparison.Ordinal) &&
            !plugin.Contains("EnableKnightEscortCoordination", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Workers\", \"EnableCommandedJobDispatch\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Statues\", \"Enabled\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Statues\", \"EnableArcherPrecision\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Statues\", \"EnableFarmerHarvestBonus\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Statues\", \"EnableBuilderWallIntegrityBonus\", true", StringComparison.Ordinal) &&
            plugin.Contains("Config.Bind(\"Statues\", \"EnableBuilderRepairSpeed\", true", StringComparison.Ordinal) &&
            runtime.Contains("StatueEnhancements.Tick(kingdom)", StringComparison.Ordinal) &&
            project.Contains("ArmyTuning.cs", StringComparison.Ordinal) &&
            !project.Contains("SmartKnightFormationPlanner.cs", StringComparison.Ordinal),
            "custom defensive spacing planners are excluded while native Army behavior, Worker dispatch, and gated blessings remain");
        int reconcilePosition = worker.IndexOf("private static bool ReconcilePendingAndCheckAvailability", StringComparison.Ordinal);
        int snapshotPosition = worker.IndexOf("nativeWorkers.CopyTo(_workerSnapshot, 0)", StringComparison.Ordinal);
        int availabilityPosition = worker.IndexOf("GameAccess.Read<Workable>(worker, \"_currentWork\") == null && GameAccess.Read<Workable>(worker, \"_queuedWork\") == null && worker.IsAvailable()", StringComparison.Ordinal);
        True(worker.Contains("kingdom.GetTotalWork()", StringComparison.Ordinal) &&
            worker.Contains("chosenWorker.AssignJob(chosenWork.Work)", StringComparison.Ordinal) &&
            worker.Contains("WorkerNoCandidateBackoff(interval)", StringComparison.Ordinal) &&
            worker.Contains("!NetworkBigBoss.HasWorldAuth", StringComparison.Ordinal) &&
            worker.Contains("12 seconds", StringComparison.Ordinal) &&
            worker.Contains("if (current != null || queued != null)", StringComparison.Ordinal) &&
            reconcilePosition >= 0 && snapshotPosition > reconcilePosition && availabilityPosition > snapshotPosition &&
            worker.Contains("if (Time.unscaledTime - _pendingSince < 12f) return false;", StringComparison.Ordinal),
            "SmartWorkers dispatch reuses one native Worker snapshot, excludes queued workers, and blocks dispatch while a pending assignment is unresolved");
        string hudRenderer = File.ReadAllText(Path.Combine(projectRoot, "VillageHUDRenderer.cs"));
        string workerDistribution = File.ReadAllText(Path.Combine(projectRoot, "WorkerDistribution.cs"));
        True(!hudRenderer.Contains("FindObjectsOfType<Worker>", StringComparison.Ordinal) &&
            !hudRenderer.Contains("FindObjectsOfType<Archer>", StringComparison.Ordinal) &&
            !hudRenderer.Contains("FindObjectsOfType<Pikeman>", StringComparison.Ordinal) &&
            hudRenderer.Contains("workers.CopyTo(_workerSnapshot, 0)", StringComparison.Ordinal) &&
            hudRenderer.Contains("ClearSceneObjectCache()", StringComparison.Ordinal) &&
            workerDistribution.Contains("EnsureWorkerSnapshot(workerCount)", StringComparison.Ordinal) &&
            workerDistribution.Contains("walls.CopyTo(_wallSnapshot, 0)", StringComparison.Ordinal) &&
            workerDistribution.Contains("ClearNativeSnapshots();", StringComparison.Ordinal) &&
            worker.Contains("_workerSnapshot = null;", StringComparison.Ordinal) &&
            runtime.Contains("SmartArcherTargeting.Reset();", StringComparison.Ordinal),
            "retained native snapshots are reused and scene-scoped Archer claims are invalidated");
        True(!worker.Contains("FindObjectsOfType", StringComparison.Ordinal) &&
            worker.Contains("EnableSmartWorkerJobDispatch.Value", StringComparison.Ordinal) &&
            runtime.Contains("SmartWorkerJobPlanner.Tick(kingdom, game)", StringComparison.Ordinal),
            "disabled SmartWorkers dispatcher performs no planner tick or global scene scan");
        True(archerTargeting.Contains("[HarmonyPatch(typeof(Archer), \"FireArrow\", typeof(int), typeof(bool))]", StringComparison.Ordinal) &&
            archerTargeting.Contains("GameAccess.Invoke(scanner, \"Refresh\", false)", StringComparison.Ordinal) &&
            archerTargeting.Contains("scanner.GetAll(out scannerResults)", StringComparison.Ordinal) &&
            archerTargeting.Contains("Enemy.IsActiveThreat(enemy)", StringComparison.Ordinal) &&
            archerTargeting.Contains("archer.isKnightSoldier ||", StringComparison.Ordinal) &&
            archerTargeting.Contains("archer.inGuardSlot", StringComparison.Ordinal) &&
            archerTargeting.Contains("kingdom.isDaytime", StringComparison.Ordinal) &&
            archerTargeting.Contains("GameAccess.Write<GameObject>(archer, \"_shootingTarget\", chosen)", StringComparison.Ordinal) &&
            archerTargeting.Contains("private static bool Prepare() { return SmartArcherTargeting.Enabled; }", StringComparison.Ordinal) &&
            archerTargeting.Contains("scannerResults = null", StringComparison.Ordinal),
            "optional Archer targeting uses native Scanner only, is night/field scoped, preserves native firing, and releases IL2CPP references");
        True(statues.Contains("CampaignSaveData.GetDeityStatus(deity, campaign)", StringComparison.Ordinal) &&
            statues.Contains("Statue.DeityStatus.Activated", StringComparison.Ordinal) &&
            statues.Contains("[HarmonyPatch(typeof(Wall), \"GetTotalMaxHitPoints\")]", StringComparison.Ordinal) &&
            statues.Contains("internal static void MarkDirty()", StringComparison.Ordinal) &&
            statues.Contains("_pendingReconcile = true;", StringComparison.Ordinal) &&
            statues.Contains("StatueBlessingResolver.MarkDirty();", StringComparison.Ordinal) &&
            statues.Contains("StatueBlessingResolver.Reset()", StringComparison.Ordinal) &&
            statues.Contains("ReferenceEquals(campaign, _cachedCampaign)", StringComparison.Ordinal) &&
            statues.Contains("_loggedInitialSnapshot = false;", StringComparison.Ordinal) &&
            statues.Contains("ConsumePendingReconcile()", StringComparison.Ordinal) &&
            statues.Contains("_refreshAt = now + 1f", StringComparison.Ordinal) &&
            runtime.Contains("StatueEnhancements.Tick(kingdom)", StringComparison.Ordinal),
            "statue status comes from campaign data and reconciles changes with a one-second poll fallback");
        True(statues.Contains("private static bool Prepare()", StringComparison.Ordinal) &&
            statues.Contains("private static bool ArcherEnabled", StringComparison.Ordinal) &&
            statues.Contains("private static bool FarmerEnabled", StringComparison.Ordinal) &&
            statues.Contains("private static bool BuilderWallEnabled", StringComparison.Ordinal) &&
            statues.Contains("Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value;", StringComparison.Ordinal) &&
            statues.Contains("Plugin.EnableBuilderRepairSpeed != null && Plugin.EnableBuilderRepairSpeed.Value;", StringComparison.Ordinal),
            "statue Harmony hooks are omitted at patch time while their feature gates are disabled");
        True(!statues.Contains("damageable.hitPoints =", StringComparison.Ordinal) &&
            statues.Contains("GameAccess.Write<float>(farmer, \"_farmTime\", result)", StringComparison.Ordinal) &&
            statues.Contains("worker.workTime = result", StringComparison.Ordinal) &&
            statues.Contains("baseline.NativePointer == NativeObjectIdentity.Get(farmer)", StringComparison.Ordinal) &&
            statues.Contains("baseline.NativePointer == NativeObjectIdentity.Get(worker)", StringComparison.Ordinal),
            "statue effects change bounded native work intervals, do not heal current wall HP, and validate native identity before restoring baselines");
        True(!army.Contains("WallSpacingMultiplier", StringComparison.Ordinal) &&
            !army.Contains("MinWallDistanceMultiplier", StringComparison.Ordinal) &&
            !army.Contains("GetWallTargetPos", StringComparison.Ordinal) &&
            army.Contains("_maxArchers", StringComparison.Ordinal) &&
            army.Contains("_attackDamage", StringComparison.Ordinal),
            "Army tuning leaves vanilla defensive positioning and escort ranges untouched while retaining approved cap/damage adjustments");
        True(statues.Contains("Native statue blessing state changed", StringComparison.Ordinal) &&
            statues.Contains("Native statue blessing state read from campaign data", StringComparison.Ordinal),
            "native blessing diagnostics are emitted only for initial state and state changes");
        int statueCallbackStart = statues.IndexOf("internal static void ReconcileAfterBlessingChange()", StringComparison.Ordinal);
        int statueCallbackEnd = statues.IndexOf("internal static void Tick(Kingdom kingdom)", statueCallbackStart, StringComparison.Ordinal);
        string statueCallback = statueCallbackStart >= 0 && statueCallbackEnd > statueCallbackStart
            ? statues.Substring(statueCallbackStart, statueCallbackEnd - statueCallbackStart)
            : string.Empty;
        True(statueCallback.Contains("StatueBlessingResolver.MarkDirty();", StringComparison.Ordinal) &&
            !statueCallback.Contains("ReconcileExistingUnits", StringComparison.Ordinal) &&
            !statueCallback.Contains("RefreshCurrent", StringComparison.Ordinal),
            "native statue callback defers campaign reads and unit enumeration to the regular kingdom tick");
    }

    private static void SmartKnightStartupLifecycleSafety()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string army = File.ReadAllText(Path.Combine(projectRoot, "ArmyTuning.cs"));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdomRuntime.cs"));
        True(!project.Contains("SmartKnightFormationPlanner.cs", StringComparison.Ordinal) &&
            !army.Contains("OnFormationUpdate", StringComparison.Ordinal) &&
            !army.Contains("distanceFromKnight", StringComparison.Ordinal),
            "the custom Knight formation/range planner and its native formation hook are absent from the final assembly");
        True(runtime.Contains("if (_kingdomId != kingdomId || _island != island)", StringComparison.Ordinal) &&
            runtime.Contains("SmartArcherTargeting.Reset();", StringComparison.Ordinal) &&
            runtime.Contains("WorkerDistribution.Reset();", StringComparison.Ordinal),
            "retained scene-scoped planners clear native references when kingdom or island identity changes");
    }

    private static void BudgetRules()
    {
        Equal(50, CollectorRules.BankBudgetQuote(250, 200, 50), "surplus is capped");
        Equal(25, CollectorRules.BankBudgetQuote(225, 200, 50), "surplus below cap");
        Equal(0, CollectorRules.BankBudgetQuote(200, 200, 50), "reserve is protected");
        Equal(0, CollectorRules.BankBudgetQuote(10, 200, 50), "bank below reserve");
        Equal(0, CollectorRules.BankBudgetQuote(500, -1, -1), "invalid caps fail closed");
        Equal(0, CollectorRules.BankBudgetAvailable(199, 200, 50, 0, 0, 6), "bank below reserve cannot fund purchases");
        Equal(0, CollectorRules.BankBudgetAvailable(200, 200, 50, 0, 0, 6), "bank at reserve cannot fund purchases");
        Equal(5, CollectorRules.BankBudgetAvailable(205, 200, 50, 0, 0, 6), "only five surplus coins are eligible");
        Equal(50, CollectorRules.BankBudgetAvailable(300, 200, 50, 0, 0, 6), "daily limit caps surplus");
        Equal(5, CollectorRules.BankBudgetAvailable(300, 200, 50, 45, 5, 6), "remaining daily budget is five coins");
        Equal(0, CollectorRules.BankBudgetAvailable(300, 200, 50, 0, 6, 6), "six purchases exhaust the daily count");
    }

    private static void AutoDepositTransferRules()
    {
        True(AutoDepositRules.TryPlan(725, 23, 748, 200, true, true, false, 200,
            out int amount, out int bankAfter), "surplus over the wallet limit produces a valid deposit plan");
        Equal(525, amount, "AutoDeposit moves only coins above 200");
        Equal(725, bankAfter, "AutoDeposit credits the native bank by the exact surplus");
        True(AutoDepositRules.IsExactConservedTransfer(725, 23, 748, 200,
            200, 23, 223, 725, amount), "wallet plus bank coins are conserved and gems remain unchanged");
        True(!AutoDepositRules.IsExactConservedTransfer(725, 23, 748, 200,
            200, 22, 222, 725, amount), "the transfer rejects any change to the gem balance");

        True(AutoDepositRules.TryPlan(725, 23, 748, -1, false, true, false, 200,
            out int unavailableAmount, out _), "missing Banker is a safe no-op");
        Equal(0, unavailableAmount, "missing Banker leaves the wallet surplus in place");
        True(AutoDepositRules.TryPlan(725, 23, 748, 200, true, true, true, 200,
            out int suspendedAmount, out _), "AutoDeposit is suspended during a native purchase");
        Equal(0, suspendedAmount, "a suspended deposit does not consume player coins");
        True(AutoDepositRules.TryPlan(200, 23, 223, 200, true, true, false, 200,
            out int atLimitAmount, out _), "exactly 200 wallet coins is not over the limit");
        Equal(0, atLimitAmount, "wallet remains at the requested 200 coin limit");
        True(!AutoDepositRules.TryPlan(260, 23, 283, int.MaxValue - 50, true, true, false, 200,
            out _, out _), "bank overflow rejects the transfer before balances are changed");
    }

    private static void AutoDepositIntegrationSafety()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string deposit = File.ReadAllText(Path.Combine(projectRoot, "AutoDeposit.cs"));
        string banker = File.ReadAllText(Path.Combine(projectRoot, "AutoBanker.cs"));
        True(deposit.Contains("nameof(Wallet.SetCurrency)", StringComparison.Ordinal) &&
            deposit.Contains("nameof(Wallet.FastSetCurrency)", StringComparison.Ordinal),
            "AutoDeposit observes both native Wallet currency mutation paths");
        True(deposit.Contains("BankBalanceResolver.TryResolveLiveBanker", StringComparison.Ordinal) &&
            deposit.Contains("GameAccess.Write<int>(banker, \"_stashedCoins\", bankAfter)", StringComparison.Ordinal) &&
            deposit.Contains("castle.SetStash(balance)", StringComparison.Ordinal) &&
            deposit.Contains("Stat.CoinsInBank", StringComparison.Ordinal),
            "AutoDeposit writes only to the uniquely resolved native Banker and refreshes native bank state");
        True(deposit.Contains("IsExactConservedTransfer", StringComparison.Ordinal) &&
            deposit.Contains("RestoreBalances(wallet, banker", StringComparison.Ordinal),
            "AutoDeposit verifies the exact wallet/bank delta and attempts an exact rollback");
        True(banker.Contains("using (AutoDeposit.Suspend())", StringComparison.Ordinal),
            "AutoDeposit is suspended around every serial AutoBanker native payment transaction");
    }

    private static void AutoBankerPlanningRules()
    {
        AutoBankerPurchaseKind farmer = AutoBankerPurchaseKind.Farmer;
        AutoBankerPurchaseKind worker = AutoBankerPurchaseKind.Worker;
        AutoBankerPurchaseKind archer = AutoBankerPurchaseKind.Archer;
        int farmerUnavailable = 1 << (int)farmer;
        int workerUnavailable = 1 << (int)worker;
        int archerUnavailable = 1 << (int)archer;

        int farmerDeficit = AutoBankerRules.Deficit(3, 0, 0);
        int workerDeficit = AutoBankerRules.Deficit(100, 20, 0);
        AutoBankerPurchasePlan plan = AutoBankerRules.SelectNextRoundRobin(farmer, farmerDeficit, workerDeficit, 100, 0);
        Equal(farmer, plan.Kind, "the rotation starts at the requested profession");
        Equal(3, plan.Deficit, "Farmer deficit uses usable plots");

        plan = AutoBankerRules.SelectNextRoundRobin(AutoBankerRules.NextProfession(plan.Kind), farmerDeficit, workerDeficit, 99, 0);
        Equal(worker, plan.Kind, "Workers take the next turn with Farmer demand still outstanding");
        Equal(80, plan.Deficit, "Worker target deficit is exact");

        int unreservedPeasants = AutoBankerRules.GetUnreservedPeasants(20, 3);
        plan = AutoBankerRules.SelectNextRoundRobin(AutoBankerRules.NextProfession(plan.Kind), farmerDeficit, workerDeficit, unreservedPeasants, 0);
        Equal(archer, plan.Kind, "Archers take their turn while the other professions still have demand");
        Equal(17, plan.Deficit, "unlimited Archer demand is the available Peasant count after outstanding tools");
        Equal(farmer, AutoBankerRules.NextProfession(archer), "the rotation wraps from Archer to Farmer");

        int coveredFarmDeficit = AutoBankerRules.Deficit(3, 2, 1);
        plan = AutoBankerRules.SelectNextRoundRobin(farmer, coveredFarmDeficit, workerDeficit, 100, 0);
        Equal(worker, plan.Kind, "an unclaimed Scythe covers the remaining Farmer slot");
        plan = AutoBankerRules.SelectNextRoundRobin(farmer, farmerDeficit, workerDeficit, 0, 0);
        Equal(AutoBankerPurchaseKind.None, plan.Kind, "no purchase is planned without an unreserved Peasant");
        plan = AutoBankerRules.SelectNextRoundRobin(archer, 0, 0, 1000000, 0);
        Equal(1000000, plan.Deficit, "Archer recruitment is explicitly unlimited and follows the actual available population");
        plan = AutoBankerRules.SelectNextRoundRobin(farmer, farmerDeficit, workerDeficit, 100, farmerUnavailable | workerUnavailable);
        Equal(archer, plan.Kind, "the scheduler continues past two unavailable professions");
        plan = AutoBankerRules.SelectNextRoundRobin(farmer, farmerDeficit, workerDeficit, 100, farmerUnavailable | workerUnavailable | archerUnavailable);
        Equal(AutoBankerPurchaseKind.None, plan.Kind, "three unavailable shops leave no eligible purchase");
        Equal(0, AutoBankerRules.Deficit(100, int.MaxValue, 0), "excess NPCs do not overflow deficit math");
        Equal(int.MaxValue, AutoBankerRules.TotalDeficit(int.MaxValue, int.MaxValue, 1),
            "aggregated target deficit saturates instead of overflowing");

        Equal(9800, AutoBankerRules.GetSpendableBankCoins(10000, 200), "all Banker coins above the reserve are spendable");
        Equal(0, AutoBankerRules.GetSpendableBankCoins(249, 250), "Banker reserve cannot be crossed");
        Equal(100, AutoBankerRules.GetSpendableBankCoins(300, 200), "bank availability is independent of diagnostic daily spending");
        True(AutoBankerRules.IsWithinWorkingHours(5f, true), "native daytime window opens at 05:00");
        True(AutoBankerRules.IsWithinWorkingHours(17.99f, true), "native daytime remains eligible before the evening transition");
        True(!AutoBankerRules.IsWithinWorkingHours(4.99f, true), "purchases are blocked before 05:00");
        True(!AutoBankerRules.IsWithinWorkingHours(12f, false), "native nighttime blocks purchases even at daytime clock hours");
        True(!AutoBankerRules.IsWithinWorkingHours(24f, true), "end-of-day transition blocks purchases");
        True(!AutoBankerRules.IsWithinWorkingHours(float.NaN, true), "invalid native time fails closed");

        True(AutoBankerRules.IsOnePurchaseTestBlocked(true, true), "one-purchase test mode honors the persisted completion latch");
        True(!AutoBankerRules.IsOnePurchaseTestBlocked(true, false), "one-purchase test mode permits its first confirmed purchase");
        True(!AutoBankerRules.IsOnePurchaseTestBlocked(false, true), "disabling one-purchase test mode removes the old campaign-wide latch block without clearing it");
        True(AutoBankerRules.CanStartBatchToolPurchase(5, 2, 1), "one free shop slot and an unreserved Peasant permit a serialized batch step");
        True(!AutoBankerRules.CanStartBatchToolPurchase(5, 2, 0), "a full native shop blocks another batch step");
        True(!AutoBankerRules.CanStartBatchToolPurchase(5, 0, 2), "no unreserved Peasant prevents assigning the same person to multiple tools");
        True(!AutoBankerRules.CanStartBatchToolPurchase(0, 2, 2), "no remaining deficit prevents excess purchases");
        Equal(2, AutoBankerRules.GetUnreservedPeasants(3, 1), "one existing unclaimed tool reserves one of three Peasants");
        Equal(0, AutoBankerRules.GetUnreservedPeasants(2, 2), "all Peasants covered by pending tools are reserved");
        Equal(2, AutoBankerRules.GetAvailableShopSlots(4, 2), "actual linked stock is subtracted from maxItems");
        Equal(1, AutoBankerRules.GetAvailableShopSlots(4, 3), "nearly full shop exposes one actual slot");
        Equal(0, AutoBankerRules.GetAvailableShopSlots(4, 4), "full shop exposes no available slots");
        Equal(-1, AutoBankerRules.GetAvailableShopSlots(0, 0), "invalid native stock capacity fails closed");

        Equal(3, AutoBankerRules.GetMaximumBatchPurchaseCount(3, 3, 0, 4, 0, 250, 200, 4),
            "three plot deficit, three unassigned Peasants, four shop slots and Bank 250 plan three Scythes");
        Equal(2, AutoBankerRules.GetMaximumBatchPurchaseCount(2, 3, 1, 4, 1, 250, 200, 4),
            "one outstanding Scythe limits the remaining farmer deficit to two additional purchases");
        Equal(1, AutoBankerRules.GetMaximumBatchPurchaseCount(1, 4, 2, 4, 2, 250, 200, 4),
            "existing Scythes reserve their Peasants and reduce farmer purchases to the true deficit");
        Equal(1, AutoBankerRules.GetMaximumBatchPurchaseCount(10, 4, 3, 4, 3, 250, 200, 3),
            "after three Scythes reserve three Peasants, only one Worker tool can be planned");
        Equal(1, AutoBankerRules.GetMaximumBatchPurchaseCount(3, 3, 0, 4, 3, 250, 200, 4),
            "one remaining native shop slot limits the batch to one tool");
        Equal(0, AutoBankerRules.GetMaximumBatchPurchaseCount(3, 3, 0, 4, 4, 250, 200, 4),
            "a full native shop cannot accept another tool");
        Equal(0, AutoBankerRules.GetMaximumBatchPurchaseCount(3, 3, 0, 4, 0, 200, 200, 4),
            "Bank 200 at reserve cannot fund a tool");
        Equal(1, AutoBankerRules.GetMaximumBatchPurchaseCount(3, 3, 0, 4, 0, 204, 200, 4),
            "Bank 204 funds exactly one four-coin tool above reserve");
        Equal(3, AutoBankerRules.GetMaximumBatchPurchaseCount(8, 3, 0, 4, 0, 215, 200, 4),
            "Bank 215 limits a four-coin batch to three tools above reserve");
        Equal(3, AutoBankerRules.GetMaximumBatchPurchaseCount(8, 3, 0, 4, 0, 250, 200, 4),
            "Bank 250 remains limited by three available Peasants and not the Bank balance");
        Equal(3, AutoBankerRules.GetMaximumBatchPurchaseCount(3, 3, 0, 4, 0, 300, 200, 4),
            "purchases remain eligible after any previously recorded same-day spend");

        const int idlePeasants = 4;
        int mixedBank = 250;
        int[] mixedOutstanding = new int[4];
        AutoBankerPurchaseKind nextProfession = farmer;
        foreach (AutoBankerPurchaseKind expectedProfession in new[] { farmer, worker, archer, farmer })
        {
            int outstanding = mixedOutstanding[(int)farmer] + mixedOutstanding[(int)worker] + mixedOutstanding[(int)archer];
            AutoBankerPurchasePlan mixedProfessionPlan = AutoBankerRules.SelectNextRoundRobin(nextProfession,
                AutoBankerRules.Deficit(3, 0, mixedOutstanding[(int)farmer]),
                AutoBankerRules.Deficit(100, 0, mixedOutstanding[(int)worker]),
                AutoBankerRules.GetUnreservedPeasants(idlePeasants, outstanding), 0);
            Equal(expectedProfession, mixedProfessionPlan.Kind, "confirmed tools advance the rotation before any NPC picks up a tool");
            int price = expectedProfession == farmer ? 4 : expectedProfession == worker ? 3 : 2;
            True(AutoBankerRules.TryCalculateBankDebit(mixedBank, 200, price, out int bankAfter),
                "each mixed-profession tool fits above the bank reserve");
            mixedBank = bankAfter;
            mixedOutstanding[(int)expectedProfession]++;
            nextProfession = AutoBankerRules.NextProfession(expectedProfession);
        }
        Equal(237, mixedBank, "mixed purchases debit the actual costs");
        Equal(0, AutoBankerRules.GetUnreservedPeasants(idlePeasants,
            mixedOutstanding[(int)farmer] + mixedOutstanding[(int)worker] + mixedOutstanding[(int)archer]),
            "four pending tools reserve the four available Peasants");

        int simulatedBank = 250;
        int simulatedOutstanding = 0;
        int simulatedShopStock = 0;
        for (int purchase = 0; purchase < 3; purchase++)
        {
            int currentDeficit = AutoBankerRules.Deficit(3, 0, simulatedOutstanding);
            int remainingPlan = AutoBankerRules.GetMaximumBatchPurchaseCount(currentDeficit,
                3, simulatedOutstanding, 4, simulatedShopStock, simulatedBank, 200, 4);
            True(remainingPlan > 0, "each serialized Scythe transaction remains eligible after the previous confirmation");
            simulatedBank -= 4;
            simulatedOutstanding++;
            simulatedShopStock++;
        }
        Equal(238, simulatedBank, "three confirmed Scythes reduce Bank 250 to 238");
        Equal(12, 250 - simulatedBank, "three confirmed Scythes ledger exactly twelve coins");
        Equal(3, simulatedOutstanding, "three confirmed purchases reserve three Peasants until pickup");

        AutoBankerPurchasePlan skippedFullFarmerShop = AutoBankerRules.SelectNextRoundRobin(
            farmer, 3, 100, 4, farmerUnavailable);
        Equal(worker, skippedFullFarmerShop.Kind, "a full Farmer shop leaves Workers eligible in the same scan");

        True(!AutoBankerRules.CanStartPurchase(false, false, true, true, 300, 200, 4),
            "missing payment bridge blocks spending even when all balances permit it");
        True(!AutoBankerRules.CanStartPurchase(true, true, true, true, 300, 200, 4),
            "pending transaction blocks duplicate execution");
        True(AutoBankerRules.CanStartPurchase(true, false, true, true, 300, 200, 4),
            "transaction gate accepts only a unique, persistent, authoritative, funded transaction");

        True(AutoBankerRules.CanTemporarilyCreditWallet(15, 10000, 4),
            "temporary native wallet bridge fits within capacity");
        True(AutoBankerRules.CanTemporarilyCreditWallet(0, 4, 4),
            "temporary bridge accepts exact remaining capacity");
        True(!AutoBankerRules.CanTemporarilyCreditWallet(10000, 10000, 1),
            "temporary bridge refuses wallet overflow");
        True(!AutoBankerRules.CanTemporarilyCreditWallet(5, 10000, 0),
            "temporary bridge rejects invalid price");
        True(AutoBankerRules.IsExactWalletSnapshot(15, 0, 15, 15, 0, 15),
            "wallet conservation requires exact Coins, Gems, and total snapshot");
        True(!AutoBankerRules.IsExactWalletSnapshot(14, 0, 14, 15, 0, 15),
            "a remaining wallet delta prevents transaction commit");
        True(AutoBankerRules.IsConfirmedSingleToolPurchase(1, true, 1, 2, 1, 2, -1234, true, true),
            "one callback, one new shop-linked tool and one new associated Droppable confirm a paid tool");
        True(!AutoBankerRules.IsConfirmedSingleToolPurchase(1, true, 1, 1, 1, 1, 42, true, true),
            "a callback without a newly added shop-linked tool cannot confirm purchase");
        True(!AutoBankerRules.IsConfirmedSingleToolPurchase(1, true, 1, 3, 1, 3, 42, true, true),
            "more than one new shop-linked object cannot confirm a single transaction");
        True(!AutoBankerRules.IsConfirmedSingleToolPurchase(0, true, 1, 2, 1, 2, 42, true, true),
            "no callback cannot confirm item generation");
        True(!AutoBankerRules.IsConfirmedSingleToolPurchase(2, true, 1, 2, 1, 2, 42, true, true),
            "duplicate callbacks cannot confirm a single purchase");
        True(!AutoBankerRules.IsConfirmedSingleToolPurchase(1, false, 1, 2, 1, 2, 42, true, true),
            "non-tool callback cannot be charged as a successful tool purchase");
        True(!AutoBankerRules.IsSingleStockItemDelta(1, 1, 1, 2),
            "simultaneous pickup that hides the newly created stock delta fails closed");
        True(!AutoBankerRules.IsSingleStockItemDelta(1, 2, 1, 3),
            "multiple new associated stock objects fail closed");
        True(AutoBankerRules.IsSameNativeShopIdentity(-32354, -32354, 12, 12),
            "negative Unity instance IDs remain valid for the selected shop");
        True(!AutoBankerRules.IsSameNativeShopIdentity(-32354, 0, 12, 12),
            "a destroyed or invalid shop reference cannot pass the identity recheck");
        True(!AutoBankerRules.IsSameNativeShopIdentity(-32354, -32354, 12, 13),
            "a shop from a previous scene cannot pass the identity recheck");
        True(!AutoBankerRules.IsSameNativeShopIdentity(0, 0, 12, 12),
            "zero is not accepted as a native shop identity");
        True(AutoBankerRules.IsSameBatchContext(-123, -123, 2, 2, 31, 31),
            "a serialized batch remains bound to its kingdom, island and Unity scene");
        True(!AutoBankerRules.IsSameBatchContext(-123, -123, 2, 3, 31, 31),
            "an island transition terminates the active batch");
        True(!AutoBankerRules.IsSameBatchContext(-123, -123, 2, 2, 31, 32),
            "a scene transition terminates the active batch");
        Equal("SHOP_NOT_FOUND", AutoBankerRules.ClassifyShopSelectionFailure(
            "NO_ELIGIBLE_NATIVE_SHOP: no active ShopScythe"), "only a genuine empty selection is SHOP_NOT_FOUND");
        Equal("NATIVE_TYPE_UNREGISTERED", AutoBankerRules.ClassifyShopSelectionFailure(
            "NATIVE_TYPE_UNREGISTERED: component=ShopTag; no corresponding IL2CPP class pointer"),
            "an IL2CPP class pointer error is not mislabeled SHOP_NOT_FOUND");
        Equal("SHOP_COMPONENT_INTEROP_FAILURE", AutoBankerRules.ClassifyShopSelectionFailure(
            "SHOP_COMPONENT_INTEROP_FAILURE: component=ShopTag; method=GetComponent<ShopTag>"),
            "component lookup failures retain their own classification");
        Equal("SHOP_AMBIGUOUS", AutoBankerRules.ClassifyShopSelectionFailure(
            "SHOP_AMBIGUOUS: multiple native Scythe shops"), "duplicate vanilla candidates fail as ambiguous");
        True(AutoBankerRules.TryCalculateBankDebit(300, 200, 4, out int afterDebit) && afterDebit == 296,
            "bank debit preserves the reserve and uses the real price");
        True(!AutoBankerRules.TryCalculateBankDebit(203, 200, 4, out _),
            "bank debit cannot cross the protected reserve");
    }

    private static void AutoBankerIl2CppSourceSafety()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string sourcePath = Path.Combine(projectRoot, "AutoBanker.cs");
        True(File.Exists(sourcePath), "AutoBanker source is available for static IL2CPP regression checks");
        string source = File.ReadAllText(sourcePath);

        True(!source.Contains("GetComponentInParent<", StringComparison.Ordinal),
            "the v1.9.28 incompatible generic parent lookup is absent from AutoBanker");
        True(!source.Contains("CollectorShopRuntime", StringComparison.Ordinal),
            "the v1.9.29 unregistered CollectorShopRuntime lookup is absent from AutoBanker");
        True(!source.Contains("ShopPlanner.", StringComparison.Ordinal),
            "AutoBanker does not register or overwrite native ShopPlanner entries");
        True(source.Contains("case PayableShop.ShopType.Scythe: return \"ShopScythe\";", StringComparison.Ordinal) &&
            source.Contains("case PayableShop.ShopType.Hammer: return \"ShopHammer\";", StringComparison.Ordinal) &&
            source.Contains("case PayableShop.ShopType.Bow: return \"ShopBow\";", StringComparison.Ordinal) &&
            source.Contains("default: return null;", StringComparison.Ordinal),
            "native shop selection explicitly whitelists Scythe, Hammer, and Bow");
        True(source.Contains("UnityObjectScanCache.FindObjects<PayableShop>", StringComparison.Ordinal) &&
            source.Contains("UnityObjectScanCache.FindObjects<Droppable>", StringComparison.Ordinal),
            "AutoBanker uses shared type-based Unity snapshots for native game component scans");
        True(!source.Contains("CollectorNPC", StringComparison.Ordinal) &&
            !source.Contains("CollectorRecruitmentMarker", StringComparison.Ordinal),
            "AutoBanker population and tool checks have no Collector type dependency");
        True(CountOccurrences(source, "AutoBankerRules.IsSameNativeShopIdentity(") == 2,
            "the selected native shop is revalidated before transaction start and immediately before Pay");
        True(source.Contains("item.parentShopRef != shop", StringComparison.Ordinal) &&
            source.Contains("item.pickedUp || !item.gameObject.activeInHierarchy", StringComparison.Ordinal) &&
            source.Contains("observation.CallbackCount == 1", StringComparison.Ordinal),
            "purchase confirmation requires a unique active native shop-linked tool");
        int stockMethod = source.IndexOf("private bool TryCountUnclaimedToolsForShop(", StringComparison.Ordinal);
        int stockMethodEnd = source.IndexOf("[HideFromIl2Cpp]", stockMethod + 1, StringComparison.Ordinal);
        True(stockMethod >= 0 && stockMethodEnd > stockMethod &&
            source.Substring(stockMethod, stockMethodEnd - stockMethod).Contains("item.parentShopRef != shop", StringComparison.Ordinal) &&
            source.Substring(stockMethod, stockMethodEnd - stockMethod).Contains("item.TryCast<DroppableTool>() != null", StringComparison.Ordinal) &&
            source.Substring(stockMethod, stockMethodEnd - stockMethod).Contains("PENDING_TOOLS_UNKNOWN", StringComparison.Ordinal),
            "pending-tool reconciliation matches the selected native shop and fails closed on scan errors");
        True(source.Contains("IsOnePurchaseTestBlocked(onePurchaseTestMode, _ledger.TestPurchaseCompleted)", StringComparison.Ordinal) &&
            !source.Contains("TEST_MODE_DISABLED", StringComparison.Ordinal) &&
            !source.Contains("multi-purchase automation is withheld", StringComparison.Ordinal),
            "the persisted one-purchase latch blocks only while test mode is enabled");
        True(source.Contains("completed.TestPurchaseCompleted = onePurchaseTestMode || pendingLedger.TestPurchaseCompleted", StringComparison.Ordinal),
            "multi-purchase mode preserves prior latch history without relatching each purchase");
        True(!source.Contains("CanStartSequentialToolPurchase", StringComparison.Ordinal) &&
            source.Contains("GetUnreservedPeasants(", StringComparison.Ordinal) &&
            source.Contains("GetMaximumBatchPurchaseCount", StringComparison.Ordinal),
            "batch planning subtracts outstanding tools from idle Peasants without waiting for pickup");
        True(source.Contains("SelectNextRoundRobin(", StringComparison.Ordinal) &&
            source.Contains("NextProfession(", StringComparison.Ordinal) &&
            source.Contains("TryCountUnclaimedNativeTools(", StringComparison.Ordinal) &&
            source.Contains("TryGetPlanningShopStock(", StringComparison.Ordinal) &&
            !source.Contains("ArcherTarget", StringComparison.Ordinal),
            "round-robin planning uses shared native stock and places no numeric target on Archers");
        True(source.Contains("shop.CanPay(player)", StringComparison.Ordinal) &&
            source.Contains("shop.Pay();", StringComparison.Ordinal) &&
            source.Contains("shop.add_OnItemBought(nativeHandler)", StringComparison.Ordinal),
            "native CanPay, Pay, and item callback remain the only purchase-generation path");
        int transactionStart = source.IndexOf("private void ExecutePurchaseTransaction(", StringComparison.Ordinal);
        int transactionEnd = source.IndexOf("private void OnNativePurchaseItemBought(", transactionStart, StringComparison.Ordinal);
        string transaction = source.Substring(transactionStart, transactionEnd - transactionStart);
        int interactingPlayer = transaction.IndexOf("shop.interactingPlayer = player", StringComparison.Ordinal);
        int canPay = transaction.IndexOf("shop.CanPay(player)", StringComparison.Ordinal);
        int walletDebit = transaction.IndexOf("wallet.RemoveCurrency(CurrencyType.Coins, price)", StringComparison.Ordinal);
        int nativePay = transaction.IndexOf("shop.Pay();", StringComparison.Ordinal);
        True(interactingPlayer >= 0 && canPay > interactingPlayer && walletDebit > canPay && nativePay > walletDebit,
            "native transaction call order preserves interacting player, CanPay, exact wallet debit, then Pay");
        True(source.Contains("CAN_PAY_FAILED", StringComparison.Ordinal) &&
            source.Contains("PENDING_TOOLS_UNKNOWN", StringComparison.Ordinal) &&
            source.Contains("NATIVE_TYPE_UNREGISTERED", StringComparison.Ordinal) &&
            source.Contains("INVALID_NATIVE_REFERENCE", StringComparison.Ordinal),
            "transaction and selection blockers retain distinct actionable diagnostic codes");
        True(source.Contains("AUTOBANKER PURCHASE Campaign=", StringComparison.Ordinal) &&
            source.Contains("Result=PURCHASE_CONFIRMED", StringComparison.Ordinal) &&
            source.Contains("SetSummary(\"Bank\", GameAccess.Read<int>(banker, \"_stashedCoins\"))", StringComparison.Ordinal),
            "confirmed purchase diagnostics use post-transaction balance readbacks");
        True(source.Contains("_nextCheck = Time.unscaledTime + BatchTransactionCooldownSeconds", StringComparison.Ordinal) &&
            source.Contains("private const float BatchTransactionCooldownSeconds = 0.05f", StringComparison.Ordinal) &&
            source.Contains("AUTOBANKER BATCH START", StringComparison.Ordinal) &&
            source.Contains("AUTOBANKER BATCH PURCHASE", StringComparison.Ordinal) &&
            source.Contains("AUTOBANKER BATCH COMPLETE", StringComparison.Ordinal),
            "confirmed transactions run serially in a logged batch with a short inter-transaction frame delay");
        True(source.Contains("GetAvailableShopSlots(shopMaxItems, associatedDroppables)", StringComparison.Ordinal) &&
            source.Contains("shopSlotsAvailable == 0", StringComparison.Ordinal),
            "native shop capacity uses active linked stock rather than maxItems as free slots");
        True(source.Contains("_activeTransactionId != null", StringComparison.Ordinal) &&
            source.Contains("TryCountAvailablePeasants(", StringComparison.Ordinal),
            "serial transactions guard active payment state and track the available Peasant population");
        True(CountOccurrences(source, "shop.Pay();") == 1 &&
            source.Contains("if (_batchActive && !_purchaseConfirmedThisTick)\n                    CompleteBatch", StringComparison.Ordinal),
            "each update issues at most one native Pay and closes a batch when the next serialized step cannot proceed");
        True(source.Contains("TryGetPlanningShopStock(", StringComparison.Ordinal) &&
            transaction.Contains("TryCountUnclaimedToolsForShop(", StringComparison.Ordinal),
            "candidate selection reuses stock and native payment checks fresh selected-shop counts");
        True(transaction.Contains("tryAnotherShop", StringComparison.Ordinal) &&
            transaction.Contains("RollbackBeforePay(", StringComparison.Ordinal),
            "a rejected CanPay can continue only after handling the temporary wallet and bank reservation");
        True(source.Contains("if (HasHumanTransaction(shop))", StringComparison.Ordinal),
            "automatic purchase revalidates shop idleness immediately before starting its transaction");
    }

    private static int CountOccurrences(string source, string value)
    {
        int count = 0;
        int offset = 0;
        while ((offset = source.IndexOf(value, offset, StringComparison.Ordinal)) >= 0)
        {
            count++;
            offset += value.Length;
        }
        return count;
    }

    private static void AutoBankerIslandLedgerRules()
    {
        var ledger = new AutoBankerLedger { IslandDays = new List<AutoBankerIslandDayLedger>() };
        True(ledger.TryRecordIslandSpend(1, 8, 35), "a valid pre-upgrade daily spend is recorded for the current island and day");
        True(ledger.TryGetIslandDay(1, 8, out AutoBankerIslandDayLedger islandOne, out bool unchanged, out string firstError),
            "same island/day ledger can be reread: " + firstError);
        Equal(35, islandOne.DailySpent, "same-island spend persists within the game day");
        True(!unchanged, "reading the current island ledger does not reset it");
        True(ledger.TryGetIslandDay(2, 8, out AutoBankerIslandDayLedger islandTwo, out bool initialized, out string secondError),
            "another island gets a distinct daily ledger: " + secondError);
        Equal(0, islandTwo.DailySpent, "spending on one island does not spend another island's daily allowance");
        True(initialized, "a new island ledger is initialized explicitly");
        True(ledger.TryRecordIslandSpend(1, 8, 65), "same-day spend above 35 is retained as a diagnostic total");
        True(ledger.TryRecordIslandSpend(1, 8, 1000), "diagnostic spend above the former 100-coin ceiling is accepted");
        True(ledger.TryGetIslandDay(1, 8, out islandOne, out _, out _), "same-day diagnostic ledger can be reread");
        Equal(1100, islandOne.DailySpent, "diagnostic spend is recorded without limiting purchases");

        var repeated = new AutoBankerLedger { DayIndex = 8, IslandDays = new List<AutoBankerIslandDayLedger>() };
        for (int i = 0; i < 30; i++)
            True(repeated.TryRecordIslandSpend(1, 8, 4), "serialized four-coin purchase " + (i + 1) + " is counted diagnostically");
        True(repeated.TryRecordIslandSpend(1, 8, 4), "a confirmed purchase after 120 same-day coins is accepted");
        True(repeated.TryGetIslandDay(1, 8, out AutoBankerIslandDayLedger repeatedDay, out _, out _), "repeated purchase ledger can be reread");
        Equal(124, repeatedDay.DailySpent, "daily spend above the former ceiling remains diagnostic");
        Equal(31, repeatedDay.PurchasesToday, "purchase count remains diagnostic above the former ceiling");
        True(repeated.TryGetIslandDay(1, 9, out repeatedDay, out _, out _), "repeated purchase ledger advances with native island day");
        Equal(0, repeatedDay.DailySpent, "new day resets without carrying unused spending forward");
        True(ledger.TryGetIslandDay(1, 9, out islandOne, out bool reset, out string nextDayError),
            "next island day can be opened: " + nextDayError);
        Equal(0, islandOne.DailySpent, "daily spend diagnostics reset for a new island day");
        True(reset, "new island day resets and is marked for persistence");
        True(!ledger.TryGetIslandDay(1, 7, out _, out _, out _), "backwards island day fails closed");
    }

    private static void AutoBankerSmokeLogRules()
    {
        string directory = Path.Combine(Path.GetTempPath(), "BetterKingdom-SmokeLog-Test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string config = Path.Combine(directory, "betterkingdom.collectors.cfg");
        try
        {
            File.WriteAllText(config,
                "[HUD]\nEnabled = true\n[AutoBanker]\nEnabled = true\nEnableAutomaticPurchases = true\n" +
                "OnePurchaseTestMode = true\nBankReserve = 200\n[Workers]\nEnabled = false\n");
            True(AutoBankerSmokeLog.TryReadAutoBankerConfig(config, out Dictionary<string, string> values, out string configError),
                "smoke logger reads only the AutoBanker section: " + configError);
            Equal("MATCH", AutoBankerSmokeLog.CompareConfigValue(values, "Enabled", "true"),
                "effective AutoBanker config can be compared with the file");
            Equal("MATCH", AutoBankerSmokeLog.CompareConfigValue(values, "BankReserve", "200"),
                "the configurable Banker reserve is verified");
            Equal("MISMATCH(file=true, effective=false)", AutoBankerSmokeLog.CompareConfigValue(values, "Enabled", "false"),
                "configuration mismatch is reported rather than normalized silently");
            Equal("MISSING", AutoBankerSmokeLog.CompareConfigValue(values, "AutoRecruitment", "true"),
                "a missing optional AutoBanker setting remains missing rather than being inferred");
            Equal("INSUFFICIENT_BANK_RESERVE", AutoBankerSmokeLog.ClassifyBlockReason("Bank=11; Reserve=200; Cost=4; RequiredBankBalance=204"),
                "bank reserve failure receives a stable diagnostic code");
            Equal("NO_AVAILABLE_PEASANTS", AutoBankerSmokeLog.ClassifyBlockReason("no eligible native Peasant is available"),
                "population blocker receives a stable diagnostic code");
            Equal("SHOP_NOT_FOUND", AutoBankerSmokeLog.ClassifyBlockReason("no eligible native Scythe shop is active"),
                "missing native shop receives a stable diagnostic code");
            Equal("BANK_BALANCE_UNAVAILABLE", AutoBankerSmokeLog.ClassifyBlockReason("BANK_BALANCE_UNAVAILABLE; no active live Banker"),
                "unavailable live bank is distinguished from a missing Kingdom.banker link");
            Equal("OUTSIDE_WORKING_HOURS", AutoBankerSmokeLog.ClassifyBlockReason("OUTSIDE_WORKING_HOURS: native night"),
                "nighttime purchase block is classified explicitly");
            Equal("TRANSACTION_PENDING", AutoBankerSmokeLog.ClassifyBlockReason("TRANSACTION_PENDING: reservation exists"),
                "an unresolved purchase reservation is classified explicitly");
            Equal("PAYMENT_FAILED", AutoBankerSmokeLog.ClassifyBlockReason("PAYMENT_FAILED: CanPay rejected"),
                "failed native payment receives an explicit result code");
            Equal("NATIVE_PAYMENT_EXCEPTION", AutoBankerSmokeLog.ClassifyBlockReason("NATIVE_PAYMENT_EXCEPTION: Wallet callback threw"),
                "native payment exceptions retain their specific classification even when Wallet is mentioned");
            Equal("PERSISTENCE_NOT_READY", AutoBankerSmokeLog.ClassifyBlockReason("campaign sidecar identity is not available"),
                "campaign sidecar blockers receive a stable diagnostic code");
            Equal("AUTOMATION_BLOCKED", AutoBankerSmokeLog.ClassifyBlockReason("unclassified condition"),
                "unmapped blockers remain explicit instead of being reported as success");

            var log = new AutoBankerSmokeLog(directory, null, 4096);
            log.StartSession("1.9.29");
            log.Point("SMOKE-001", "PASS", "Plugin loaded.", flush: true);
            log.BeginCycle();
            log.Point("SMOKE-019", "PASS", "Transaction started.", "tx-smoke-42", true);
            log.Point("SMOKE-019", "PASS", "Transaction started.", "tx-smoke-42", true);
            log.Point("SMOKE-022", "PASS", "Pay invoked.", "tx-smoke-42", true);
            log.Error("native payment exception", new InvalidOperationException("offline exception probe"), "tx-smoke-42");
            log.SetSummary("Bank", "296");
            log.SetSummary("LastTransaction", "tx-smoke-42 (PENDING)");
            log.WriteSummary();
            for (int i = 0; i < 120; i++) log.Info("bounded diagnostic payload " + new string('x', 160));
            log.Flush();

            string outputPath = Path.Combine(directory, "BetterKingdom-SmokeTest.txt");
            True(File.Exists(outputPath), "logger creates the requested diagnostic file");
            string output = File.ReadAllText(outputPath);
            True(output.Contains("SessionId=", StringComparison.Ordinal) && output.Contains("Plugin=BetterKingdom 1.9.29", StringComparison.Ordinal),
                "logger separates sessions and records the plugin version");
            True(output.Contains("TX=tx-smoke-42", StringComparison.Ordinal), "transaction ID is correlated across emitted records");
            Equal(1, output.Split(new[] { "[SMOKE-019]" }, StringSplitOptions.None).Length - 1,
                "identical smoke-point records are idempotently deduplicated");
            True(output.Contains("offline exception probe", StringComparison.Ordinal), "logger preserves exception details");
            True(output.Contains("AUTOBANKER DIAGNOSTIC", StringComparison.Ordinal), "logger emits the structured summary");
            True(new FileInfo(outputPath).Length <= 4096, "diagnostic log remains within its configured size limit");

            string fileInsteadOfDirectory = Path.Combine(directory, "not-a-directory");
            File.WriteAllText(fileInsteadOfDirectory, "occupied");
            bool failureReported = false;
            var failingLogger = new AutoBankerSmokeLog(fileInsteadOfDirectory, _ => failureReported = true);
            failingLogger.StartSession("1.9.29");
            failingLogger.Point("SMOKE-001", "PASS", "must not throw after file error");
            True(failingLogger.IsDisabled && failureReported, "diagnostic write failure disables logging safely without throwing");
        }
        finally
        {
            try { Directory.Delete(directory, true); }
            catch { }
        }
    }

    private static void AutoBankerLedgerPersistenceRoundTrip()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "autobanker-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AutoBankerLedgerStore(directory);
            var saved = new AutoBankerLedger
            {
                DayIndex = 27,
                DailySpent = 35,
                PurchasesToday = 9,
                TestPurchaseCompleted = true,
                IslandDays = new List<AutoBankerIslandDayLedger>
                {
                    new AutoBankerIslandDayLedger { IslandIndex = 1, DayIndex = 27, DailySpent = 35, PurchasesToday = 9 },
                    new AutoBankerIslandDayLedger { IslandIndex = 2, DayIndex = 12, DailySpent = 9, PurchasesToday = 1 }
                }
            };
            True(store.TrySave("offline-test-campaign", saved, out string saveError),
                "daily spend ledger saves atomically: " + saveError);
            True(store.TryLoad("offline-test-campaign", out AutoBankerLedger loaded, out string loadError),
                "daily spend ledger reloads: " + loadError);
            Equal(27, loaded.DayIndex, "ledger day survives save/load");
            Equal(35, loaded.DailySpent, "diagnostic spend survives save/load");
            Equal(9, loaded.PurchasesToday, "purchase count survives save/load");
            Equal(2, loaded.IslandDays.Count, "per-island records survive save/load");
            Equal(35, loaded.IslandDays[0].DailySpent, "current island daily spend survives save/load");
            Equal(9800, AutoBankerRules.GetSpendableBankCoins(10000, 200),
                "recorded diagnostic spend does not reduce Bank funds available above reserve");
            Equal(9, loaded.IslandDays[1].DailySpent, "another island's daily spend remains distinct after save/load");
            True(loaded.TestPurchaseCompleted, "one-purchase test latch survives save/load");

            var batchLedger = new AutoBankerLedger
            {
                DayIndex = 27,
                IslandDays = new List<AutoBankerIslandDayLedger>
                {
                    new AutoBankerIslandDayLedger { IslandIndex = 1, DayIndex = 27, DailySpent = 0, PurchasesToday = 0 }
                }
            };
            True(store.TrySave("offline-batch-campaign", batchLedger, out saveError),
                "a new serialized batch ledger saves before its first transaction");
            True(store.TryLoad("offline-batch-campaign", out batchLedger, out loadError),
                "batch ledger reloads before transaction one");
            True(batchLedger.TryRecordIslandSpend(1, 27, 4) &&
                store.TrySave("offline-batch-campaign", batchLedger, out saveError),
                "the first individually confirmed four-coin transaction is committed and saved");
            True(store.TryLoad("offline-batch-campaign", out batchLedger, out loadError),
                "the committed first transaction reloads before transaction two");
            True(batchLedger.TryRecordIslandSpend(1, 27, 4) &&
                store.TrySave("offline-batch-campaign", batchLedger, out saveError),
                "the second serialized transaction commits against the reloaded ledger");
            True(store.TryLoad("offline-batch-campaign", out batchLedger, out loadError),
                "the two-transaction batch ledger reloads after both commits");
            Equal(8, batchLedger.IslandDays[0].DailySpent, "two transactions persist exactly eight coins spent");
            Equal(2, batchLedger.IslandDays[0].PurchasesToday, "two serial transactions persist as two purchases");
            for (int i = 2; i < 31; i++)
                True(batchLedger.TryRecordIslandSpend(1, 27, 4), "reloaded ledger records serialized purchase " + (i + 1));
            True(store.TrySave("offline-batch-campaign", batchLedger, out saveError),
                "diagnostic ledger saves after more than 100 same-day coins");
            True(store.TryLoad("offline-batch-campaign", out batchLedger, out loadError),
                "diagnostic ledger reloads after more than 100 same-day coins");
            Equal(124, batchLedger.IslandDays[0].DailySpent, "124 same-day coins survive the existing sidecar format without a spend gate");
            Equal(31, batchLedger.IslandDays[0].PurchasesToday, "all 31 serial purchases remain diagnostic after reload");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private static void BankerLedgerRules()
    {
        var ledger = new AutoBankerLedger { DayIndex = 12, DailySpent = 10, PurchasesToday = 2 };
        True(ledger.IsValid(), "empty daily ledger is valid");
        ledger.PendingToken = Guid.NewGuid().ToString("N");
        ledger.PendingDay = 12;
        ledger.PendingAmount = 4;
        ledger.PendingStartingBalance = 220;
        ledger.PendingStartingStock = 0;
        ledger.PendingShopType = 2;
        ledger.PendingShopPositionX = 18f;
        ledger.PendingIslandIndex = 1;
        True(ledger.IsValid(), "reserved native purchase is valid");
        ledger.PendingToken = "not-a-guid";
        True(!ledger.IsValid(), "malformed transaction identifiers cannot be restored as pending purchases");
        ledger.PendingToken = Guid.Empty.ToString("N");
        True(!ledger.IsValid(), "an empty transaction identifier cannot be restored as a pending purchase");
        ledger.PendingToken = Guid.NewGuid().ToString("N");
        ledger.PendingStartingBalance = 3;
        True(!ledger.IsValid(), "purchase exceeding reserved balance is rejected");
    }

    private static void BankBalanceResolutionRules()
    {
        int balance;
        BankBalanceSource source;
        int unchangedLiveValue = 247;
        int savedSnapshotBalance = 11;

        True(!BankBalanceRules.TryResolveLiveBalance(false, 1, false, -1, 1, 247, out balance, out source),
            "startup or scene transition cannot expose a cached balance");
        True(!BankBalanceRules.TryResolveLiveBalance(true, 1, false, -1, 0, -1, out balance, out source),
            "null Banker and no active scene instance remain unavailable");
        True(BankBalanceRules.TryResolveLiveBalance(true, 1, true, 0, 0, -1, out balance, out source),
            "live zero balance is available");
        Equal(0, balance, "zero is not confused with unavailable");
        Equal(BankBalanceSource.KingdomBanker, source, "Kingdom banker is preferred");
        True(BankBalanceRules.TryResolveLiveBalance(true, 1, false, -1, 1, unchangedLiveValue, out balance, out source),
            "a unique live Banker can resolve when Kingdom.banker is null");
        Equal(unchangedLiveValue, balance, "live balance is returned without mutation");
        True(balance != savedSnapshotBalance, "saved BankerData is never substituted for a different live balance");
        Equal(BankBalanceSource.ActiveBanker, source, "scene scan source is explicit");
        True(!BankBalanceRules.TryResolveLiveBalance(true, 1, false, -1, 2, 247, out balance, out source),
            "ambiguous active Banker instances fail closed");
        True(!BankBalanceRules.TryResolveLiveBalance(true, -1, true, 247, 0, -1, out balance, out source),
            "invalid island state cannot expose a balance");
        True(!BankBalanceRules.TryResolveLiveBalance(true, 1, true, -1, 0, -1, out balance, out source),
            "invalid negative live balance is rejected");

        True(BankBalanceRules.IsSameContext(342316, 1, 342316, 1), "same kingdom and island preserve cache context");
        True(!BankBalanceRules.IsSameContext(342316, 1, 342316, 2), "island changes invalidate cache context");
        True(!BankBalanceRules.IsSameContext(342316, 1, 123, 1), "kingdom changes invalidate cache context");
    }

    private static void PlacementRules()
    {
        True(CollectorRules.IsProtectedPlacementEligible(6f, 2f, 10f, 0f, 1f, true, true, true, true, true), "clear right segment");
        True(!CollectorRules.IsProtectedPlacementEligible(6f, 2f, 10f, 0f, 1f, true, false, true, true, true), "occupied segment");
        True(!CollectorRules.IsProtectedPlacementEligible(6f, 2f, 10f, 0f, 1f, false, true, true, true, true), "missing ground");
        True(!CollectorRules.IsProtectedPlacementEligible(6f, 2f, 10f, 0f, 1f, true, true, true, false, true), "unprotected wall edge");
        True(!CollectorRules.IsProtectedPlacementEligible(2.5f, 2f, 10f, 0f, 1f, true, true, true, true, true), "footprint outside segment");
        True(!CollectorRules.IsProtectedPlacementEligible(0f, -4f, 4f, 0f, 1f, true, true, true, true, true), "central segment");
    }

    private static void PlacementGeometryRules()
    {
        var fragmentedGround = new List<PlacementGeometrySpan>
        {
            new PlacementGeometrySpan(0f, 4f, 0f, false),
            new PlacementGeometrySpan(4f, 8f, 0f, false),
            new PlacementGeometrySpan(2f, 7f, 0f, true)
        };
        float groundY;
        True(CollectorRules.TryFindContinuousGroundLevel(1f, 7f, fragmentedGround, 0.01f, out groundY),
            "adjacent solid ground spans support one footprint; trigger is ignored");
        Equal(0f, groundY, "shared ground level is used");
        True(!CollectorRules.TryFindContinuousGroundLevel(1f, 7f,
            new List<PlacementGeometrySpan>
            {
                new PlacementGeometrySpan(0f, 3.9f, 0f, false),
                new PlacementGeometrySpan(4.1f, 8f, 0f, false)
            }, 0.01f, out groundY), "a real ground gap is rejected");
        True(!CollectorRules.TryFindContinuousGroundLevel(1f, 7f,
            new List<PlacementGeometrySpan>
            {
                new PlacementGeometrySpan(0f, 4f, 0f, false),
                new PlacementGeometrySpan(4f, 8f, 0.1f, false)
            }, 0.01f, out groundY), "uneven ground levels are rejected");

        List<float> fragmentedCandidates = CollectorRules.BuildPlacementCandidates(0f, 10f, 8f, 1f,
            new List<PlacementGeometrySpan>
            {
                new PlacementGeometrySpan(0f, 1.5f, 0f, false),
                new PlacementGeometrySpan(1.5f, 3f, 0f, false)
            }, null, 0.01f);
        True(ContainsNear(fragmentedCandidates, 1.5f), "merged fragmented ground contributes an adaptive center candidate");

        True(CollectorRules.BuildPlacementCandidates(0f, 1.9f, 0.95f, 1f,
            fragmentedGround, null, 0.01f).Count == 0, "narrow wall interval cannot fit footprint");

        var blockerAndTrigger = new List<PlacementGeometrySpan>
        {
            new PlacementGeometrySpan(4f, 6f, 2f, false),
            new PlacementGeometrySpan(4f, 6f, 3f, true)
        };
        True(CollectorRules.IsBlockedByGeometry(5f, 1f, blockerAndTrigger, 0.01f), "solid building geometry blocks placement");
        True(!CollectorRules.IsBlockedByGeometry(5f, 1f,
            new List<PlacementGeometrySpan> { new PlacementGeometrySpan(4f, 6f, 3f, true) }, 0.01f),
            "unowned trigger geometry alone does not block placement");
        List<float> obstacleCandidates = CollectorRules.BuildPlacementCandidates(0f, 10f, 5f, 1f,
            fragmentedGround, blockerAndTrigger, 0.01f);
        True(ContainsNear(obstacleCandidates, 3f - 0.01f), "candidate is generated at solid obstacle's left clearance edge");
        True(ContainsNear(obstacleCandidates, 7f + 0.01f), "candidate is generated at solid obstacle's right clearance edge");

        List<float> rightWallCandidates = CollectorRules.BuildPlacementCandidates(2f, 8f, 5f, 1f,
            new List<PlacementGeometrySpan> { new PlacementGeometrySpan(2f, 8f, 0f, false) }, null, 0.01f);
        List<float> leftWallCandidates = CollectorRules.BuildPlacementCandidates(-8f, -2f, -5f, 1f,
            new List<PlacementGeometrySpan> { new PlacementGeometrySpan(-8f, -2f, 0f, false) }, null, 0.01f);
        True(rightWallCandidates.Count > 0 && rightWallCandidates[0] > 0f, "candidate search supports a right-side wall segment");
        True(leftWallCandidates.Count > 0 && leftWallCandidates[0] < 0f, "candidate search supports a left-side wall segment");
        True(ContainsNear(rightWallCandidates, 3f) && ContainsNear(rightWallCandidates, 7f),
            "multiple wall boundaries provide footprint-safe endpoints");
    }

    private static bool ContainsNear(List<float> values, float expected)
    {
        for (int i = 0; i < values.Count; i++)
            if (Math.Abs(values[i] - expected) <= 0.011f) return true;
        return false;
    }

    private static void IndependentShopPlacementRules()
    {
        var segments = new List<CandidateSegment>
        {
            new CandidateSegment(-12f, -4f, true, true, 2, 2),
            new CandidateSegment(4f, 12f, true, true, 2, 2)
        };
        var blockers = new List<PlacementBlocker>
        {
            new PlacementBlocker(-4f, -2f),
            new PlacementBlocker(2f, 4f)
        };
        List<float> first = PrototypeRules.CandidateXs(segments, 0f, 1f, blockers);
        List<float> second = PrototypeRules.CandidateXs(segments, 0f, 1f, blockers);
        True(first.Count > 0, "a protected wall segment remains placeable outside native shop clearance");
        Equal(first.Count, second.Count, "spaced placement candidates are deterministic");
        for (int i = 0; i < first.Count; i++)
        {
            Equal(first[i], second[i], "candidate order is stable");
            True(Math.Abs(first[i]) > 1f, "candidate remains outside the kingdom center footprint");
            for (int b = 0; b < blockers.Count; b++)
                True(PrototypeRules.HasMeasuredShopClearance(first[i], 1f, blockers[b]),
                    "candidate leaves a footprint-derived clearance from native shop geometry");
        }
        True(first[0] > 0f || first[0] < 0f, "placement is allowed on either kingdom side");
        True(!PrototypeRules.IsEligible(segments[0], -4.5f, 0f, 1f, true, true, 2),
            "wall boundary crossing is rejected");
        Equal("campaign:land:3", PrototypeRules.IslandIdentity("campaign", 3), "island identity is stable per island");
        True(PrototypeRules.CompareIdentity("campaign:land:3", 8, "campaign:land:3", 8) == PrototypeRules.IdentityTransition.None,
            "same island scene retains one shop identity");
        True(PrototypeRules.CompareIdentity("campaign:land:3", 8, "campaign:land:4", 9) ==
            PrototypeRules.IdentityTransition.CampaignOrIslandChanged, "island transition cleans the previous shop identity");
    }

    private static void IntegratedShopPlacementRules()
    {
        var segments = new List<BetterKingdom.Collectors.IntegratedShop.CandidateSegment>
        {
            new BetterKingdom.Collectors.IntegratedShop.CandidateSegment(-12f, -4f, true, true, 2, 2),
            new BetterKingdom.Collectors.IntegratedShop.CandidateSegment(4f, 12f, true, true, 2, 2)
        };
        var blockers = new List<BetterKingdom.Collectors.IntegratedShop.PlacementBlocker>
        {
            new BetterKingdom.Collectors.IntegratedShop.PlacementBlocker(-4f, -2f),
            new BetterKingdom.Collectors.IntegratedShop.PlacementBlocker(2f, 4f)
        };
        List<float> candidates = BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.CandidateXs(segments, 0f, 1f, blockers);
        True(candidates.Count > 0, "integrated kiosk finds Stone-protected wall candidates with native shop clearance");
        True(candidates[0] > 0f, "integrated kiosk prefers the right side before left-side fallback");
        Equal(6f, candidates[0], "integrated kiosk tries the nearest eligible right-side candidate first");
        True(!BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.IsEligible(segments[0], -4.5f, 0f, 1f, true, true, 2),
            "integrated kiosk rejects a footprint crossing a wall boundary");
        Equal("campaign:land:3", BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.IslandIdentity("campaign", 3),
            "integrated kiosk identity is campaign and island scoped");
        True(BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.CompareIdentity(
            "campaign:land:3", 8, "campaign:land:3", 9) == BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.IdentityTransition.SceneInstanceChanged,
            "integrated kiosk distinguishes scene replacement from island change");
        var oldRecord = new BetterKingdom.Collectors.IntegratedShop.ShopRecord
        { CampaignKey = "campaign", Island = 3, X = 17.18f, Y = 0f, HasPosition = true, PlacementPolicyVersion = 4 };
        True(BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.UpgradeSavedPlacementPolicy(oldRecord, 5),
            "integrated kiosk advances placement policy metadata");
        True(!oldRecord.HasPosition && oldRecord.X == 0f && oldRecord.Y == 0f && oldRecord.PlacementPolicyVersion == 5,
            "placement policy migration discards stale coordinates and forces geometry-based candidate ranking");
        True(!BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.UpgradeSavedPlacementPolicy(oldRecord, 5),
            "saved placement migration is idempotent");
        var distantProtectedSegment = new BetterKingdom.Collectors.IntegratedShop.CandidateSegment(
            14f, 20f, true, true, 2, 2);
        List<float> distantCandidates = BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.CandidateXs(
            new[] { distantProtectedSegment }, -10f, 1f, null);
        True(distantCandidates.Contains(17f),
            "a distant protected wall remains a candidate when live geometry permits it");
        True(BetterKingdom.Collectors.IntegratedShop.IntegratedShopRules.IsEligible(
            distantProtectedSegment, 17f, -10f, 1f, true, true, 2),
            "distance from center alone does not reject Stone-protected placement");
        string shopRuntime = File.ReadAllText(Path.Combine(
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..")),
            "IntegratedShop", "IntegratedShopRuntime.cs"));
        True(!shopRuntime.Contains("candidates.Insert(0, _record.X)", StringComparison.Ordinal),
            "stored kiosk coordinates cannot override nearest live-geometry candidates");
        True(!shopRuntime.Contains("IsWithinPlacementProximity", StringComparison.Ordinal) &&
            !shopRuntime.Contains("maximum center offset", StringComparison.OrdinalIgnoreCase),
            "placement does not impose a distance cap beyond wall, ground, and collision checks");
        True(shopRuntime.Contains("CurrentPlacementPolicyVersion = 5", StringComparison.Ordinal),
            "one-time sidecar migration reruns placement under the distance-free policy");
    }

    private static void CollectorPersistenceReadinessRules()
    {
        True(!BetterKingdom.Collectors.CollectorPersistenceRules.IsRestoreReady(false, false, 0),
            "unreadable sidecar keeps collector persistence fail-closed");
        True(!BetterKingdom.Collectors.CollectorPersistenceRules.IsRestoreReady(true, true, 0),
            "pending collector restore keeps persistence disabled");
        True(!BetterKingdom.Collectors.CollectorPersistenceRules.IsRestoreReady(true, false, 1),
            "unmatched saved collectors keep persistence disabled");
        True(BetterKingdom.Collectors.CollectorPersistenceRules.IsRestoreReady(true, false, 0),
            "readable empty or fully restored sidecar enables persistence");
    }

    private static void CollectorShopPurchaseRules()
    {
        Equal(4, BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.Price,
            "native Collector bag price is four coins");
        Equal(4, BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.RemainingStock(0),
            "shop begins with four purchasable bags");
        Equal(0, BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.RemainingStock(4),
            "four completed purchases exhaust stock");
        Equal(0, BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.RemainingStock(5),
            "invalid persisted stock fails closed");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.CanAfford(3, 4),
            "native price rejects fewer than four coins");
        True(BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.CanAfford(4, 4),
            "four coins can pay while stock remains");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.CanAfford(20, 0),
            "empty stock cannot be purchased");

        True(BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.CanEnable(
            true, true, true, true, true, true, true, true, 0),
            "purchases require all single-player, persistence, recruitment, and native-template gates");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.CanEnable(
            true, true, false, true, true, true, true, true, 0),
            "purchases fail closed when the sidecar is unavailable");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.CanEnable(
            true, false, true, true, true, true, true, true, 0),
            "purchases are withheld in multiplayer");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.CanEnable(
            true, true, true, true, true, true, true, false, 0),
            "purchases are withheld while the external prototype is active");

        var seen = new HashSet<int>();
        True(BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.TryRecordPurchase(0, -77594, seen, out int count),
            "one native purchase callback accepts a signed IL2CPP runtime item ID");
        Equal(1, count, "first purchase decrements remaining stock exactly once");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.TryRecordPurchase(count, -77594, seen, out int duplicateCount),
            "duplicate callback for the same Droppable is idempotent");
        Equal(1, duplicateCount, "duplicate callback does not consume additional stock");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.TryRecordPurchase(count, 0, seen, out int invalidIdCount),
            "zero remains invalid while negative runtime instance IDs are accepted");
        Equal(1, invalidIdCount, "invalid item identity does not change stock");
        True(BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.TryRecordPurchase(3, 104, seen, out int fourthCount),
            "fourth distinct purchase is allowed");
        Equal(4, fourthCount, "fourth purchase exhausts stock");
        True(!BetterKingdom.Collectors.IntegratedShop.CollectorShopPurchaseRules.TryRecordPurchase(4, 105, seen, out int fifthCount),
            "fifth purchase is rejected");
        Equal(4, fifthCount, "rejected purchase does not change persisted count");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        True(!project.Contains("IntegratedShop/", StringComparison.Ordinal) &&
            !project.Contains("IndependentShop/", StringComparison.Ordinal) &&
            !plugin.Contains("NativePayableProxyLifecycleValidated", StringComparison.Ordinal) &&
            !plugin.Contains("Config.Bind(\"IndependentShop\"", StringComparison.Ordinal),
            "Collector shop purchase policy is absent from the shipped assembly and plugin configuration");
    }

    private static void CollectorShopNativeProxySafetyRules()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        True(!project.Contains("IntegratedShop", StringComparison.Ordinal) &&
            !project.Contains("IndependentShop", StringComparison.Ordinal) &&
            !plugin.Contains("NativePayableProxyLifecycleValidated", StringComparison.Ordinal),
            "Collector native payment proxy and shop runtime are not shipped or registered");
    }

    private static string MethodBody(string source, string startMarker, string endMarker)
    {
        int start = source.IndexOf(startMarker, StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException("FAILED: method not found: " + startMarker);
        int end = source.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
        if (end < 0) throw new InvalidOperationException("FAILED: method end not found: " + endMarker);
        return source.Substring(start, end - start);
    }

    private static int ReadPngDimension(byte[] png, int offset)
    {
        if (png == null || offset < 0 || offset + 3 >= png.Length) return -1;
        return (png[offset] << 24) | (png[offset + 1] << 16) | (png[offset + 2] << 8) | png[offset + 3];
    }

    private static void BankerDepositSafetyRules()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        True(!project.Contains("CollectorNPC.cs", StringComparison.Ordinal) &&
            !project.Contains("CollectorEconomy.cs", StringComparison.Ordinal) &&
            !plugin.Contains("EnableDeposits", StringComparison.Ordinal) &&
            !plugin.Contains("DepositsReady", StringComparison.Ordinal),
            "Collector deposit logic and its configuration are absent from the shipped assembly");
    }

    private static void ShopArtAndIsolationRules()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdomRuntime.cs"));
        True(!project.Contains("IntegratedShop", StringComparison.Ordinal) &&
            !project.Contains("IndependentShop", StringComparison.Ordinal) &&
            !project.Contains("Compile Include=\"Collector", StringComparison.Ordinal) &&
            !project.Contains("Compile Include=\"SectorManager.cs\"", StringComparison.Ordinal) &&
            !project.Contains("EmbeddedResource", StringComparison.Ordinal),
            "no Collector runtime, shop code, or embedded art is compiled into BetterKingdom.dll");
        True(!plugin.Contains("CollectorShopRuntime", StringComparison.Ordinal) &&
            !plugin.Contains("CollectorLifecycle", StringComparison.Ordinal) &&
            !runtime.Contains("CollectorPlayerInteraction", StringComparison.Ordinal) &&
            !runtime.Contains("CollectorLifecycle", StringComparison.Ordinal) &&
            !runtime.Contains("CollectorNPC", StringComparison.Ordinal),
            "plugin and persistent runtime have no Collector attachment, polling, or cleanup path");
    }

    private static void CollectorPickupSafetyRules()
    {
        True(CollectorPickupRules.CanRecruitAfterPickup(true, true),
            "an authenticated Collector bag with native pickup confirmation may recruit a Collector");
        True(!CollectorPickupRules.CanRecruitAfterPickup(true, false),
            "an authenticated but unpicked bag cannot convert a Peasant");
        True(!CollectorPickupRules.CanRecruitAfterPickup(false, true),
            "a native pickup event without Collector identity cannot convert a Peasant");
        True(CollectorPickupRules.ShouldWaitForPickupConfirmation(true, true, false),
            "a live authenticated bag keeps a bounded recruitment marker while pickup resolves");
        True(!CollectorPickupRules.ShouldWaitForPickupConfirmation(true, true, true) &&
            !CollectorPickupRules.ShouldWaitForPickupConfirmation(true, false, false),
            "expired or vanished bags release the temporary recruitment marker");
        True(CollectorPickupRules.AllowNativePickupAfterInspectionFailure(false),
            "collector marker inspection failure does not block a native bow or other untagged tool");
        True(!CollectorPickupRules.AllowNativePickupAfterInspectionFailure(true),
            "an identified Collector bag is not passed to the native Farmer profession on failed conversion");
        True(CollectorPickupRules.AttachmentBlockReason(true, true, true, true) == null,
            "Collector attachment requires and accepts a ready native Farmer, Wallet, PersistentId, and Mover");
        True(CollectorPickupRules.AttachmentBlockReason(true, true, false, true) == "native Farmer PersistentId is unavailable",
            "Collector attachment waits rather than registering an NPC without stable identity");
        True(CollectorPickupRules.AttachmentBlockReason(true, true, true, false) == "native Farmer Mover is unavailable",
            "Collector attachment waits rather than suppressing a Farmer with no navigation component");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string source = File.ReadAllText(Path.Combine(projectRoot, "CollectorBag.cs"));
        True(source.Contains("Peasant.HandleToolPickup", StringComparison.Ordinal) &&
            source.Contains("if (component == null && Plugin.CollectorBagSalesReady)", StringComparison.Ordinal),
            "native pickup is inspected only for explicitly tagged Collector stock or enabled Collector sales");
        True(source.Contains("BeginPickupWatch(__0)", StringComparison.Ordinal) &&
            source.Contains("bag.pickedUp", StringComparison.Ordinal) &&
            source.Contains("add_OnPickedUp", StringComparison.Ordinal) &&
            source.Contains("pickupConfirmed && marker.TryAttachCollector", StringComparison.Ordinal),
            "Collector recruitment waits for the exact native Droppable pickup confirmation");
        True(source.Contains("collector.Identity != nativeIdentity", StringComparison.Ordinal) &&
            source.Contains("Collector initialized=", StringComparison.Ordinal),
            "Collector pickup is not reported complete unless native identity and initialization reconcile");
        True(source.Contains("if (attached) return;", StringComparison.Ordinal) &&
            source.Contains("temporary marker was released and vanilla Farmer behavior resumed", StringComparison.Ordinal),
            "failed Collector attachment expires instead of leaving a Farmer permanently unavailable");
        True(source.Contains("return allowNative", StringComparison.Ordinal),
            "the exception fallback preserves ordinary native profession recruitment");
    }

    private static void SplitHudAndBagRules()
    {
        True(HudParityRules.ShouldRenderVillageHud(true, true, true), "split VillageHUD renders when its native snapshot is ready");
        True(!HudParityRules.ShouldRenderVillageHud(true, true, false), "VillageHUD stays hidden while native state is unavailable");
        Equal(HudSceneBlockReason.MainMenuOrLoading, HudParityRules.EvaluateGameScene(false, true, false, false), "main menu and loading hide the HUD");
        Equal(HudSceneBlockReason.IslandTransition, HudParityRules.EvaluateGameScene(true, false, false, false), "island transition hides the HUD");
        Equal(HudSceneBlockReason.MenuOrOptions, HudParityRules.EvaluateGameScene(true, true, true, false), "in-game menus and options hide the HUD");
        Equal(HudSceneBlockReason.Paused, HudParityRules.EvaluateGameScene(true, true, false, true), "paused gameplay hides the HUD");
        Equal(HudSceneBlockReason.None, HudParityRules.EvaluateGameScene(true, true, false, false), "HUD becomes eligible again after gameplay resumes");
        Equal(HudSceneBlockReason.NativeManagersUnavailable, HudParityRules.EvaluateManagers(false, true), "unavailable native managers hide the HUD");
        Equal(HudSceneBlockReason.NativeContextMismatch, HudParityRules.EvaluateManagers(true, false), "stale manager context hides the HUD");
        Equal(HudSceneBlockReason.DirectorUnavailable, HudParityRules.EvaluateGameplayObjects(false, true), "missing Director hides the HUD");
        Equal(HudSceneBlockReason.PlayerUnavailable, HudParityRules.EvaluateGameplayObjects(true, false), "missing player hides the HUD");
        True(HudParityRules.ShouldInvalidateSnapshot(true, 1, 2, 10, 11), "island and kingdom changes invalidate cached HUD state");
        True(!HudParityRules.ShouldInvalidateSnapshot(true, 1, 1, 10, 10), "stable island and kingdom preserve the current snapshot");
        True(!HudParityRules.ShouldReplaceDayClockStatus(false, true, true), "DayClock integration is suppressed when Better Kingdom HUD is disabled");
        True(!HudParityRules.ShouldReplaceDayClockStatus(true, false, true), "DayClock integration is suppressed when VillageHUD visibility is off");

        HudPanelBounds clock = HudLayoutRules.DayClock(1920, 1080);
        Equal(1510f, clock.X, "native DayClock x anchor preserved");
        Equal(1010f, clock.Y, "native DayClock y anchor preserved");
        Equal(400f, clock.Width, "native DayClock width preserved");
        Equal(60f, clock.Height, "native DayClock height preserved");
        HudPanelBounds village = HudLayoutRules.VillageHud(12, 12,
            HudLayoutRules.VillageHudWidth, HudLayoutRules.VillageHudOriginalHeight);
        True(!HudLayoutRules.Overlaps(village, clock), "original top-left and lower-right anchors do not overlap at 1080p");
        int clampedX, clampedY;
        HudLayoutRules.ClampVillageHudOrigin(-50, -5, 720, 200, 1920, 1080, out clampedX, out clampedY);
        Equal(0, clampedX, "HUD x position is clamped to the screen");
        Equal(HudLayoutRules.SteamCounterClearance, clampedY, "HUD top position clears the Steam FPS counter");
        HudLayoutRules.ClampVillageHudOrigin(9000, 9000, 720, 200, 1920, 1080, out clampedX, out clampedY);
        True(clampedX + 720 <= 1920 && clampedY + 200 <= 1080, "HUD right and bottom edges remain on screen");
        Equal(720, HudLayoutRules.VillageHudWidth, "statistics block has a wider readable layout");
        Equal(135, HudLayoutRules.VillageHudOriginalHeight, "original VillageHUD bounds retained as the sizing target");
        Equal(2, HudLayoutRules.PixelScale(18), "legacy 18-pixel VillageHUD size uses nearest-neighbor scale 2");
        Equal(3, HudLayoutRules.CurrencyPixelScale(18), "Coins and Gems use a larger pixel scale than the secondary statistics");
        True(HudLayoutRules.CurrencyPixelScale(18) > HudLayoutRules.PixelScale(18), "resource line is visually emphasized");
        int freeWorkers;
        True(HudLayoutRules.TryValidateWorkerCounts(9, 9, 4, out freeWorkers), "complete worker scan permits a consistent busy/free split");
        Equal(5, freeWorkers, "free worker count reconciles to the native registered total");
        True(!HudLayoutRules.TryValidateWorkerCounts(9, 8, 4, out freeWorkers), "partial worker scans do not show misleading counts");
        True(!HudLayoutRules.TryValidateWorkerCounts(9, 9, 10, out freeWorkers), "invalid busy count is rejected");
        True(HudLayoutRules.TryValidateSideCounts(20, 20, 13, 7), "uneven live left/right distribution is accepted");
        True(!HudLayoutRules.TryValidateSideCounts(20, 19, 10, 9), "incomplete side scan is displayed as unavailable");
        Equal(2, HudLayoutRules.PixelScale(20), "native DayClock size uses nearest-neighbor scale 2");
        Equal(12, HudLayoutRules.MeasureWidth("A", 2), "5x7 glyph plus one-pixel spacing measures correctly");
        Equal(114, HudLayoutRules.MeasureHeight(6, 2), "six-line VillageHUD fits its historical vertical region");
        True(HudLayoutRules.TryGetGlyph('A', out string[] glyph) && glyph.Length == 7 && glyph[0].Length == 5,
            "shared font uses 5x7 pixel glyphs");
        True(HudLayoutRules.TryGetGlyph('a', out string[] lowercase) && lowercase.Length == 7 && lowercase[2] != glyph[2],
            "mixed-case HUD uses distinct lowercase pixel glyphs");
        foreach (char value in "Coins 10 · BANK 9 · Workers L/R · Collectors FPS cap")
            True(value == ' ' || HudLayoutRules.TryGetGlyph(value, out _), "pixel atlas contains mixed-case HUD character: " + value);
        True(HudLayoutRules.SteamCounterClearance >= 40, "VillageHUD clears the Steam FPS counter corner");
        foreach (char punctuation in new[] { '|', '/', '?', '(', ')', ':', '·', ',', '—' })
            True(HudLayoutRules.TryGetGlyph(punctuation, out _), "required HUD punctuation has a glyph: " + punctuation);
        foreach (string line in HudLayoutRules.WrapLines("Workers L 100 / R 50 | Busy 70 | Free 80", 720, 2))
            True(HudLayoutRules.MeasureWidth(line, 2) <= 720, "wrapped VillageHUD text does not exceed its statistics width");

        Equal(10000, PlayerBagCapacityRules.NormalizeTarget(10000), "configured target is a real ten-thousand wallet capacity");
        Equal(1, PlayerBagCapacityRules.NormalizeTarget(0), "invalid nonpositive capacity is clamped safely");
        Equal(1000000, PlayerBagCapacityRules.NormalizeTarget(int.MaxValue), "extreme capacity is bounded");
        True(PlayerBagCapacityRules.ShouldIncrease(1000, 10000), "smaller native wallets receive the target capacity");
        True(!PlayerBagCapacityRules.ShouldIncrease(10000, 10000), "already sufficient wallets are left alone");
        True(!PlayerBagCapacityRules.ShouldIncrease(10001, 10000), "larger existing capacity is never destructively reduced");
        True(PlayerBagCapacityRules.MayRestoreOriginal(10000, 10000), "unchanged mod-applied capacity can be restored on unload");
        True(!PlayerBagCapacityRules.MayRestoreOriginal(10001, 10000), "external capacity changes are not overwritten on unload");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string clockSource = File.ReadAllText(Path.Combine(projectRoot, "DayClockRenderer.cs"));
        string clockRules = File.ReadAllText(Path.Combine(projectRoot, "DayClockRules.cs"));
        string workerTuning = File.ReadAllText(Path.Combine(projectRoot, "WorkerTuning.cs"));
        string workerDistribution = File.ReadAllText(Path.Combine(projectRoot, "WorkerDistribution.cs"));
        string armyTuning = File.ReadAllText(Path.Combine(projectRoot, "ArmyTuning.cs"));
        string camps = File.ReadAllText(Path.Combine(projectRoot, "LargerCampsIntegration.cs"));
        string renderer = File.ReadAllText(Path.Combine(projectRoot, "VillageHUDRenderer.cs"));
        string pickup = File.ReadAllText(Path.Combine(projectRoot, "CollectorBag.cs"));
        string pickupRules = File.ReadAllText(Path.Combine(projectRoot, "CollectorPickupRules.cs"));
        string pixel = File.ReadAllText(Path.Combine(projectRoot, "PixelTextRenderer.cs"));
        string capacity = File.ReadAllText(Path.Combine(projectRoot, "PlayerBagCapacity.cs"));
        string hudRules = File.ReadAllText(Path.Combine(projectRoot, "HudParityRules.cs"));
        string runtimeDriver = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdomRuntime.cs"));
        string coinScale = File.ReadAllText(Path.Combine(projectRoot, "CoinBagScaleRules.cs"));
        string coinVisual = File.ReadAllText(Path.Combine(projectRoot, "CoinBagVisualScale.cs"));
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        string pluginSource = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "SectorManager.cs"));
        string gameRoot = Environment.GetEnvironmentVariable("KTC_GAME_ROOT");
        if (string.IsNullOrEmpty(gameRoot)) gameRoot = @"C:\Program Files (x86)\Steam\steamapps\common\Kingdom Two Crowns";
        string config = File.ReadAllText(Path.Combine(gameRoot, "BepInEx", "config", "betterkingdom.collectors.cfg"));
        True(!project.Contains("DayClockHUDBridge.cs", StringComparison.Ordinal) &&
            !project.Contains("KingdomMod.DayClock", StringComparison.Ordinal), "the external DayClock Harmony bridge is excluded from the build");
        True(project.Contains("<AssemblyName>BetterKingdom</AssemblyName>", StringComparison.Ordinal) &&
            pluginSource.Contains("[BepInPlugin(\"betterkingdom.collectors\"", StringComparison.Ordinal),
            "single-DLL rename preserves the existing plugin GUID");
        True(!project.Contains("DewMods.", StringComparison.Ordinal) &&
            !project.Contains("KTC.ArmyOverhaul", StringComparison.Ordinal) &&
            !project.Contains("FasterWorker.dll", StringComparison.Ordinal),
            "the canonical assembly has no third-party mod DLL reference");
        True(!clockSource.Contains("DayClockHolder", StringComparison.Ordinal) &&
            clockSource.Contains("Managers.InstExists", StringComparison.Ordinal) &&
            clockSource.Contains("catch (Exception ex)", StringComparison.Ordinal) &&
            !clockSource.Contains("KeyCode.B", StringComparison.Ordinal), "integrated DayClock has no unrequested B hotkey and guards native state");
        True(clockRules.Contains("TryFormat", StringComparison.Ordinal) &&
            !clockRules.Contains("KingdomMod.DayClock", StringComparison.Ordinal), "clock formatting is independent of the DayClock plugin");
        True(workerTuning.Contains("typeof(Worker), \"Awake\"", StringComparison.Ordinal) &&
            workerTuning.Contains("LegacyModSettings.IsAssemblyLoaded(\"FasterWorker\")", StringComparison.Ordinal),
            "Worker speed tuning is scoped to Worker.Awake and suppresses duplicate legacy tuning");
        True(workerDistribution.Contains("kingdom.Walls", StringComparison.Ordinal) &&
            workerDistribution.Contains("kingdom.IsWithinIntactWalls", StringComparison.Ordinal) &&
            workerDistribution.Contains("GameAccess.Read<Workable>(worker, \"_currentWork\") == null", StringComparison.Ordinal) &&
            workerDistribution.Contains("GameAccess.Read<Workable>(worker, \"_queuedWork\") == null", StringComparison.Ordinal) &&
            workerDistribution.Contains("SetGoalNoHaglet", StringComparison.Ordinal),
            "worker distribution uses live wall geometry and avoids workers with native work assignments");
        True(workerDistribution.Contains("SetGoalNoHaglet(targetX, speed)", StringComparison.Ordinal) &&
            workerDistribution.Contains("PendingMovements[workerId]", StringComparison.Ordinal) &&
            workerDistribution.Contains("arrivedSincePreviousPlan=", StringComparison.Ordinal),
            "Worker commands use verified speed and later samples distinguish arrival from command issuance");
        True(armyTuning.Contains("kingdom.Archers.Contains(owner)", StringComparison.Ordinal) &&
            armyTuning.Contains("HarmonyFinalizer", StringComparison.Ordinal),
            "temporary arrow tuning is limited to registered player-side Archers and restores hit damage");
        True(camps.Contains("typeof(BeggarCamp), \"Awake\"", StringComparison.Ordinal) &&
            camps.Contains("DewMods.LargerCamps.IL2CPP", StringComparison.Ordinal),
            "camp integration is scoped to new native camp initialization and suppresses duplicate plugin behavior");
        True(renderer.Contains("liveIsland == islandIndex", StringComparison.Ordinal) &&
            renderer.Contains("Menu.IsMenuShown", StringComparison.Ordinal) &&
            renderer.Contains("BankBalanceResolver.Reset()", StringComparison.Ordinal) &&
            renderer.Contains("ReportDiagnostic(\"scene-blocked:", StringComparison.Ordinal), "scene gates log their suppression cause and invalidate snapshots");
        True(!renderer.Contains("ReportDiagnostic(\"render-blocked:", StringComparison.Ordinal),
            "per-frame OnGUI suppression no longer alternates diagnostics and floods logs");
        True(!File.Exists(Path.Combine(projectRoot, "FpsCapController.cs")) &&
            !pluginSource.Contains("FPSCap", StringComparison.Ordinal) &&
            !runtimeDriver.Contains("F10", StringComparison.Ordinal),
            "Better Kingdom no longer implements or registers an FPS hotkey/limiter");
        True(renderer.Contains("var lines = new List<string>", StringComparison.Ordinal) &&
            renderer.Contains("_currencyLine", StringComparison.Ordinal) &&
            renderer.Contains("_farmerLine", StringComparison.Ordinal) &&
            renderer.Contains("_workerAvailabilityLine", StringComparison.Ordinal) &&
            renderer.Contains("_toolLineOne", StringComparison.Ordinal) &&
            renderer.Contains("_archerKnightLine", StringComparison.Ordinal) &&
            renderer.Contains("_cliffSideLine", StringComparison.Ordinal), "HUD statistics are grouped beneath each profession");
        True(renderer.Contains("archer.transform.position.x < center", StringComparison.Ordinal) &&
            renderer.Contains("TryResolveArcherDistribution", StringComparison.Ordinal) &&
            renderer.Contains("GameAccess.Read<System.Collections.Generic.HashSet<Archer>>(owner, \"_archers\").Contains(archer)", StringComparison.Ordinal),
            "archer sides use live positions only after excluding reciprocal Knight assignments");
        True(!renderer.Contains("_fpsLine", StringComparison.Ordinal) &&
            !runtimeDriver.Contains("HudFrameRate", StringComparison.Ordinal) &&
            pixel.Contains("_villageText", StringComparison.Ordinal) &&
            pixel.Contains("Matches(_villageText", StringComparison.Ordinal) &&
            pixel.Contains("CurrencyPixelScale(fontSize)", StringComparison.Ordinal),
            "mixed-size pixel text uses cached textures without a visual FPS sampling path");
        True(pickup.Contains("if (component == null && Plugin.CollectorBagSalesReady)", StringComparison.Ordinal) &&
            pickup.Contains("GetComponent<CollectorBagTag>()", StringComparison.Ordinal) &&
            pickup.Contains("AllowNativePickupAfterInspectionFailure(collectorBagIdentified)", StringComparison.Ordinal) &&
            pickupRules.Contains("return !collectorBagIdentified", StringComparison.Ordinal),
            "unidentified bows and native tools retain the vanilla Peasant pickup path after collector inspection errors");
        True(hudRules.Contains("EvaluateGameScene", StringComparison.Ordinal) &&
            hudRules.Contains("ShouldInvalidateSnapshot", StringComparison.Ordinal), "HUD lifecycle rules are separately testable without Unity");
        True(pixel.Contains("FilterMode.Point", StringComparison.Ordinal) &&
            pixel.Contains("TextureWrapMode.Clamp", StringComparison.Ordinal) &&
            pixel.Contains("TextureFormat.RGBA32, false", StringComparison.Ordinal) &&
            pixel.Contains("GUI.Label(destination, GUIContent.none, _textureStyle)", StringComparison.Ordinal) &&
            !pixel.Contains("GUI.DrawTexture", StringComparison.Ordinal) && !pixel.Contains("GUI.color", StringComparison.Ordinal),
            "pixel font keeps point filtering and renders through the supported GUI.Label image-style path");
        True(pixel.Contains("exception)", StringComparison.Ordinal) && pixel.Contains("+ exception);", StringComparison.Ordinal),
            "HUD drawing failures retain exception details and stack traces");
        True(capacity.Contains("wallet.TotalCapacity = target", StringComparison.Ordinal) &&
            capacity.Contains("wallet.TotalCapacity == target", StringComparison.Ordinal) &&
            !capacity.Contains("AddCurrency(", StringComparison.Ordinal) && !capacity.Contains("RemoveCurrency(", StringComparison.Ordinal),
            "10K change only uses the native Wallet capacity API and leaves coin arithmetic untouched");
        True(!project.Contains("Compile Include=\"CollectorHUD.cs\"", StringComparison.Ordinal) &&
            runtime.Contains("VillageHUDRenderer.Tick(", StringComparison.Ordinal) &&
            runtime.Contains("VillageHUDRenderer.OnGUI()", StringComparison.Ordinal), "unified renderer is excluded; one split VillageHUD render path is active");

        string archivedDayClockSource = Path.GetFullPath(Path.Combine(projectRoot, "..", "..", "Reference-Mods",
            "LegacyProjects", "KTC_DayClock_NullGuard", "DayClockNullGuard.cs"));
        True(File.Exists(Path.Combine(gameRoot, "KTC_DayClock_NullGuard", "DayClockNullGuard.cs")) ||
            File.Exists(archivedDayClockSource),
            "the existing DayClock null guard source remains available in place or in the workspace archive");
        True(config.Contains("EnableExtendedPlayerBag = true", StringComparison.Ordinal) &&
            config.Contains("PlayerBagCapacity = 10000", StringComparison.Ordinal), "installed configuration enables the 10K native wallet target");
        True(Directory.GetFiles(Path.Combine(gameRoot, "BepInEx", "plugins"), "KingdomMod.BetterPayableUpgrade.dll", SearchOption.AllDirectories).Length == 0,
            "no BetterPayableUpgrade DLL is active to duplicate the native coin scale patch");
        float tenKScale;
        True(CoinBagScaleRules.TryGetScale(10000, out tenKScale), "10K coin-bag visual scale is supported");
        True(Math.Abs(tenKScale - 0.0668f) < 0.00001f, "10K scale follows the square-root area ratio from the verified 100K scale");
        True(CoinBagScaleRules.TryGetScale(500, out float fiveHundredScale), "fixed 500-coin visual calibration is supported independently of the economy limit");
        True(Math.Abs(fiveHundredScale / tenKScale - Math.Sqrt(20d)) < 0.0001d && fiveHundredScale < 1f,
            "500-coin scale preserves the existing area model while keeping coins physically reduced");
        True(!CoinBagScaleRules.TryGetScale(9999, out _), "unverified capacity targets keep native coin visuals unchanged");
        True(coinVisual.Contains("[HarmonyPatch(typeof(CurrencyBag), nameof(CurrencyBag.Init))]", StringComparison.Ordinal) &&
            coinVisual.Contains("TryGetData(CurrencyType.Coins", StringComparison.Ordinal) &&
            coinVisual.Contains("coinConfig.BagPrefab", StringComparison.Ordinal) &&
            coinVisual.Contains("BiomeData.GetPrefabSwap<BagCurrency>", StringComparison.Ordinal),
            "coin scale uses the verified native CurrencyBag initialization and coin prefab APIs");
        True(coinVisual.Contains("TryGetData(CurrencyType.Gems", StringComparison.Ordinal) &&
            coinVisual.Contains("SharesPrefab(basePrefab, gemBasePrefab)", StringComparison.Ordinal) &&
            !coinVisual.Contains("ApplyScale(gem", StringComparison.Ordinal),
            "coin and Gems prefab identities are checked before applying coin-only scale");
        True(
            !coinVisual.Contains("AddCurrency(", StringComparison.Ordinal) && !coinVisual.Contains("RemoveCurrency(", StringComparison.Ordinal) &&
            !coinVisual.Contains("Instantiate(", StringComparison.Ordinal),
            "coin scaling never touches gems, currency balances, or spawned coin counts");
        True(coinVisual.Contains("internal static void Restore()", StringComparison.Ordinal) &&
            coinVisual.Contains("Approximately(snapshot.Target.localScale, snapshot.Applied)", StringComparison.Ordinal),
            "coin prefab visual changes can be conditionally restored on unload");
    }

    private static void ExpandedHudRules()
    {
        Equal(0.2f, HudLayoutRules.CurrencyRefreshSeconds, "player currency target refresh cadence");
        Equal(0.5f, HudLayoutRules.BankRefreshSeconds, "Bank target refresh cadence");
        Equal(0.5f, HudLayoutRules.PopulationRefreshSeconds, "population target refresh cadence");
        Equal(1f, HudLayoutRules.FarmRefreshSeconds, "farm refresh cadence");
        True(HudLayoutRules.SceneObjectDiscoverySeconds > HudLayoutRules.PopulationRefreshSeconds,
            "full Unity object discovery is slower than ordinary HUD statistics sampling");
        True(HudLayoutRules.TryClassifyCollectorState("Collecting", out bool active, out bool returning) && active && !returning,
            "a working Collector is Active");
        True(HudLayoutRules.TryClassifyCollectorState("Depositing", out active, out returning) && !active && returning,
            "a Collector depositing is Returning");
        True(HudLayoutRules.TryClassifyCollectorState("Waiting", out active, out returning) && !active && !returning,
            "a waiting Collector is neither Active nor Returning");
        True(!HudLayoutRules.TryClassifyCollectorState("Unexpected", out active, out returning),
            "unknown Collector states do not fabricate status counts");

        int unresolved;
        True(HudLayoutRules.TryResolveArcherDistribution(30, 8, 12, 10, out unresolved),
            "archer split accepts confirmed independent and knight-attached values");
        Equal(0, unresolved, "all 30 archers reconcile across independent and Knight._archers groups");
        True(HudLayoutRules.TryResolveArcherDistribution(30, 8, 11, 10, out unresolved),
            "partial archer scan retains confirmed values");
        Equal(1, unresolved, "unobserved archer remains explicitly unresolved");
        True(!HudLayoutRules.TryResolveArcherDistribution(29, 8, 12, 10, out unresolved),
            "confirmed archer counts cannot exceed the native total");

        Equal(7, HudLayoutRules.CountUniqueUnitIds(new[] { 1, 2, 3 }, new[] { 4, 5, 6, 7 }),
            "three Pikemen plus four distinct Ninjas produce seven Pikes");
        Equal(6, HudLayoutRules.CountUniqueUnitIds(new[] { 1, 2, 3 }, new[] { 3, 4, 5, 6 }),
            "a Character present as both Pikeman and Ninja is counted once");

        True(HudLayoutRules.TryResolveCliffSide(1, -24f, 0f, out string side) && side == "Left",
            "cliff side derives from its live coordinate left of campfire");
        True(HudLayoutRules.TryResolveCliffSide(1, 24f, 0f, out side) && side == "Right",
            "cliff side derives from its live coordinate right of campfire");
        True(!HudLayoutRules.TryResolveCliffSide(0, 24f, 0f, out side) && side == "—",
            "missing cliff does not invent a direction");
        True(!HudLayoutRules.TryResolveCliffSide(2, -24f, 0f, out side),
            "ambiguous multiple cliff portals remain unresolved");
        True(!HudLayoutRules.TryResolveCliffSide(1, float.NaN, 0f, out side),
            "invalid cliff coordinates remain unresolved");

        True(WallIntegrityRules.TryGetHealthPercentage(84, 200, out int wallHealth),
            "wall health percentage derives from authoritative current/max HP");
        Equal(42, wallHealth, "current/max wall HP displays 42 percent");
        True(WallIntegrityRules.TryGetHealthPercentage(187, 200, out wallHealth),
            "upgraded and statue-modified walls use the effective maximum as denominator");
        Equal(94, wallHealth, "wall with increased maximum displays an accurate percentage");
        True(!WallIntegrityRules.TryGetHealthPercentage(187, 100, out _) &&
            WallIntegrityRules.TryFormatHealth(187, 100, out string overCapacityDisplay) &&
            overCapacityDisplay == "187/100 HP",
            "current HP above a changed maximum is shown as raw values instead of clamped or over-100 percent");
        True(WallIntegrityRules.TryFormatHealth(0, 200, out string destroyedDisplay) &&
            destroyedDisplay == "0% (0/200)", "zero current HP remains an exact zero wall reading");
        True(!WallIntegrityRules.TryGetHealthPercentage(-1, 100, out _) &&
            !WallIntegrityRules.TryGetHealthPercentage(1, 0, out _) &&
            !WallIntegrityRules.TryFormatHealth(20, -4, out _),
            "negative HP and unavailable maxima do not fabricate wall health");
        Equal(WallHealthChange.Increased, WallIntegrityRules.CompareHealth(120, 200, 124, 200),
            "repair monitor recognizes HP growth with a stable maximum");
        Equal(WallHealthChange.MaximumChanged, WallIntegrityRules.CompareHealth(120, 200, 124, 250),
            "wall upgrade or statue change resets repair attribution");
        Equal(WallHealthChange.Decreased, WallIntegrityRules.CompareHealth(120, 200, 90, 200),
            "wall damage remains distinct from repair progress");
        Equal(WallHealthChange.Invalid, WallIntegrityRules.CompareHealth(120, 200, 260, 250),
            "invalid current/max HP does not count as repair progress");

        True(HudLayoutRules.TryClassifyPendingToolShop("Bow", true, out HudToolCategory category) && category == HudToolCategory.Bow,
            "native Bow shop pending items map to Bows");
        True(HudLayoutRules.TryClassifyPendingToolShop("Hammer", true, out category) && category == HudToolCategory.Hammer,
            "native Hammer shop pending items map to Hammers");
        True(HudLayoutRules.TryClassifyPendingToolShop("PikeRight", true, out category) && category == HudToolCategory.Pike,
            "biome Pike shop pending items map to Pikes");
        True(HudLayoutRules.TryClassifyPendingToolShop("Forge", true, out category) && category == HudToolCategory.Other,
            "other native tool shops remain separately identifiable");
        True(!HudLayoutRules.TryClassifyPendingToolShop("Bow", false, out category),
            "non-tool payables are excluded from tool counts");
        int accumulated = 2;
        True(HudLayoutRules.TryAccumulateCount(ref accumulated, 3), "native pending tool counts accumulate safely");
        Equal(5, accumulated, "pending item count adds exactly once per shop result");
        True(!HudLayoutRules.TryAccumulateCount(ref accumulated, -1), "invalid pending item count fails closed");

        int fitted = HudLayoutRules.FitVillageFontSize(18, 720, 1080,
            string.Join("\n", new string[22]));
        Equal(18, fitted, "expanded VillageHUD preserves configured scale at 1080p");
        True(HudLayoutRules.FitVillageFontSize(18, 720, 300,
            string.Join("\n", new string[22])) < 18, "expanded VillageHUD scales down on short displays");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string renderer = File.ReadAllText(Path.Combine(projectRoot, "VillageHUDRenderer.cs"));
        int statsStart = renderer.IndexOf("private static void SampleStatistics", StringComparison.Ordinal);
        int currencyStart = renderer.IndexOf("private static void SampleCurrency", StringComparison.Ordinal);
        True(statsStart >= 0 && currencyStart > statsStart &&
            !renderer.Substring(statsStart, currencyStart - statsStart).Contains("FindObjectsOfType<", StringComparison.Ordinal),
            "HUD statistics reuse a separately throttled scene-object cache");
        True(!renderer.Contains("_collectorActivityLine", StringComparison.Ordinal) &&
            !renderer.Contains("_collectorEconomyLine", StringComparison.Ordinal) &&
            !renderer.Contains("TryGetHudEconomy", StringComparison.Ordinal),
            "VillageHUD has no Collector-specific sampling or economy path");
        True(renderer.Contains("string.Equals(nextText, _text, StringComparison.Ordinal)", StringComparison.Ordinal),
            "unchanged formatted HUD text does not replace the cached content or texture key");
        True(renderer.Contains("var nativeArchers = kingdom.Archers", StringComparison.Ordinal) &&
            renderer.Contains("nativeArchers.CopyTo(_archerSnapshot, 0)", StringComparison.Ordinal) &&
            renderer.Contains("archer.isKnightSoldier", StringComparison.Ordinal) &&
            renderer.Contains("GameAccess.Read<System.Collections.Generic.HashSet<Archer>>(owner, \"_archers\").Contains(archer)", StringComparison.Ordinal),
            "archer assignment uses native collection membership and reciprocal Knight ownership");
        True(renderer.Contains("UnityObjectScanCache.FindObjects<Ninja>", StringComparison.Ordinal) &&
            renderer.Contains("CountUniqueUnitIds", StringComparison.Ordinal),
            "Pikes combines live unique Pikeman/Ninja identities");
        True(renderer.Contains("Il2CppReferenceArray<UnityEngine.Object> shops", StringComparison.Ordinal) &&
            renderer.Contains("shop.GetItemCount()", StringComparison.Ordinal) &&
            !renderer.Contains("shop.Pay(", StringComparison.Ordinal),
            "pending tool display reads native shop counts without altering purchases");
        True(renderer.Contains("kingdom.AllPortals", StringComparison.Ordinal) &&
            renderer.Contains("Portal.Type.Cliff", StringComparison.Ordinal) &&
            renderer.Contains("CampfireWorldPosition", StringComparison.Ordinal),
            "cliff direction is sampled from the live portal on kingdom context changes");
        string wallSampling = MethodBody(renderer, "private static void SampleWallIntegrity(", "private static bool TryReadWallIntegrity(");
        string hudRebuild = MethodBody(renderer, "private static void RebuildText(", "private static string ReadLegacyValue(");
        True(wallSampling.Contains("kingdom.Walls", StringComparison.Ordinal) &&
            wallSampling.Contains("CampfireWorldPosition", StringComparison.Ordinal) &&
            renderer.Contains("damageable.hitPoints", StringComparison.Ordinal) &&
            renderer.Contains("GameAccess.Invoke<int>(wall, \"GetTotalMaxHitPoints\")", StringComparison.Ordinal) &&
            !wallSampling.Contains("FindObjectsOfType<", StringComparison.Ordinal),
            "wall integrity reads native outer Wall Damageable health on the existing throttled population cadence");
        True(hudRebuild.Contains("VillageHudTextRules.BuildCompactText", StringComparison.Ordinal) &&
            hudRebuild.Contains("_farmerLine + \" / \" + _farmLine.Trim()", StringComparison.Ordinal) &&
            hudRebuild.Contains("_knightLine + \" · \" + _pikeLine.Trim()", StringComparison.Ordinal) &&
            hudRebuild.Contains("_wallIntegrityLine", StringComparison.Ordinal) &&
            hudRebuild.Contains("_wallLossLine", StringComparison.Ordinal),
            "compact mode groups key statistics; detailed mode preserves every row and includes session wall losses");
        True(renderer.Contains("CountAvailablePeasants", StringComparison.Ordinal) &&
            renderer.Contains("_workerCountLine = \"Builders \"", StringComparison.Ordinal) &&
            renderer.Contains("AutoBuy ", StringComparison.Ordinal) &&
            renderer.Contains("Deposit ", StringComparison.Ordinal) &&
            renderer.Contains("PixelTextRenderer.CurrencyTexture(_automationLine", StringComparison.Ordinal),
            "pixel HUD exposes unassigned villagers, Builders target, AutoBuy and AutoDeposit states");

        string rendererSource = File.ReadAllText(Path.Combine(projectRoot, "PixelTextRenderer.cs"));
        string drawBody = MethodBody(rendererSource, "private static void DrawTexture(", "private static void PutBlock(");
        True(drawBody.Contains("if (_textureStyle == null)", StringComparison.Ordinal) &&
            drawBody.Contains("_textureStyle.padding = new RectOffset", StringComparison.Ordinal) &&
            !rendererSource.Contains("string key = (text ?? string.Empty)", StringComparison.Ordinal),
            "pixel HUD initializes style padding once and compares cached text fields without per-draw key strings");
        True(renderer.Contains("RenderedInputsChanged(detailedMode)", StringComparison.Ordinal) &&
            renderer.Contains("Array.Copy(_textInputSnapshot", StringComparison.Ordinal),
            "HUD formatting is skipped while all displayed data remains unchanged");
        string workerDistribution = File.ReadAllText(Path.Combine(projectRoot, "WorkerDistribution.cs"));
        True(workerDistribution.Contains("EligibleWorkers.Clear();", StringComparison.Ordinal) &&
            workerDistribution.Contains("finally", StringComparison.Ordinal) &&
            workerDistribution.Contains("BoundaryScratch", StringComparison.Ordinal),
            "SmartWorkers reuses scratch collections and releases Worker references after each planner pass");
        string project = File.ReadAllText(Path.Combine(projectRoot, "BetterKingdom.Collectors.csproj"));
        True(!project.Contains("CollectorGraphics.cs", StringComparison.Ordinal) &&
            !project.Contains("CollectorAI.cs", StringComparison.Ordinal),
            "Collector visuals and AI are absent from the final assembly inputs");
    }

    private static void CompactHudLayout()
    {
        string compact = VillageHudTextRules.BuildCompactText(
            "Villagers 20 · Bows 8 · Hammers 5",
            "Scythes 4 · Pikes 2",
            VillageHudTextRules.CompactWorkerLine("Builders 12 / 100", "Busy 4 · Free 8", "Left 7 · Right 5"),
            "Farmers 5 / Plots 6 · Farms 2",
            "Archers 20 · Free L 8/R 8 · With knights 4",
            "Knights 4 · Pikes 6",
            VillageHudTextRules.CompactWallLine("Walls · L 92% · R 88%",
                "Observed wall destruction · L 3 · R 1"),
            VillageHudTextRules.CompactWorldLine("Cliff side · Left"));
        string[] lines = compact.Split('\n');
        Equal("Villagers 20 · Bows 8 · Hammers 5", lines[0],
            "first compact row uses clear Bow and Hammer shop labels");
        Equal("Scythes 4 · Pikes 2", lines[1],
            "second compact row names Scythe and Pike stock without abbreviations");
        Equal("Builders 12 / 100 · Busy 4 · Free 8 · L 7/R 5", lines[2],
            "worker totals, availability, and side counts share one compact row");
        Equal("Walls L 92%/R 88% · Observed destruction L 3/R 1", lines[6],
            "wall row reports observed destruction without claiming a wave boundary");
        Equal("Cliff: Left", lines[7],
            "world row uses the concise cliff label without a redundant FPS counter");
        Equal(VillageHudTextRules.CompactLineCount, lines.Length, "top-left statistics use eight readable rows");
        Equal(16, VillageHudTextRules.CompactFontSize(18), "compact statistics use a larger configured pixel size");
        Equal(12, VillageHudTextRules.CompactFontSize(4), "compact statistics retain a readable minimum font size");
        Equal(154, HudLayoutRules.MeasureHeight(lines.Length, HudLayoutRules.PixelScale(16)),
            "eight compact rows fit the larger pixel-art scale");
        foreach (string sourceLine in lines)
            foreach (string line in HudLayoutRules.WrapLines(sourceLine, HudLayoutRules.VillageHudWidth,
                HudLayoutRules.PixelScale(16)))
                True(HudLayoutRules.MeasureWidth(line, HudLayoutRules.PixelScale(16)) <= HudLayoutRules.VillageHudWidth,
                    "wrapped statistic row fits the top-left renderer width");

        Equal(560, HudLayoutRules.MoneyHudMaximumWidth(1920), "wide screens reserve the DayClock corner for money HUD");
        Equal(366, HudLayoutRules.MoneyHudMaximumWidth(800), "medium screens bound money HUD before the DayClock");
        int moneyX, moneyY;
        True(HudLayoutRules.TryPlaceMoneyHud(420, 60, 1920, 1080, out moneyX, out moneyY),
            "money HUD fits bottom-left at 1080p");
        True(!HudLayoutRules.Overlaps(new HudPanelBounds(moneyX, moneyY, 420, 60),
            HudLayoutRules.DayClock(1920, 1080)), "bottom-left money block avoids the DayClock");
        True(HudLayoutRules.TryPlaceMoneyHud(376, 60, 400, 800, out moneyX, out moneyY),
            "narrow display places money above the DayClock when needed");
        True(!HudLayoutRules.Overlaps(new HudPanelBounds(moneyX, moneyY, 376, 60),
            HudLayoutRules.DayClock(400, 800)), "narrow-display money fallback avoids DayClock overlap");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string renderer = File.ReadAllText(Path.Combine(projectRoot, "VillageHUDRenderer.cs"));
        string plugin = File.ReadAllText(Path.Combine(projectRoot, "Plugin.cs"));
        string rebuild = MethodBody(renderer, "private static void RebuildText(", "private static string ReadLegacyValue(");
        True(renderer.Contains("VillageHudTextRules.BuildCompactText", StringComparison.Ordinal) &&
            renderer.Contains("VillageHudTextRules.CompactFontSize", StringComparison.Ordinal) &&
            renderer.Contains("Plugin.VillageHudDetailedMode.Value", StringComparison.Ordinal),
            "compact and Detailed mode share the pixel renderer and cache");
        True(rebuild.Contains("_currencyLine", StringComparison.Ordinal) == false &&
            rebuild.Contains("_bankLine", StringComparison.Ordinal) == false &&
            renderer.Contains("BankTexture(_bankLine", StringComparison.Ordinal) &&
            renderer.Contains("CurrencyTexture(_currencyLine", StringComparison.Ordinal),
            "Bank and player currency render in their own cached bottom-left block");
        True(rebuild.Contains("_toolCompactLineTwo", StringComparison.Ordinal) &&
            rebuild.Contains("CompactWorkerLine", StringComparison.Ordinal) &&
            rebuild.Contains("CompactWallLine", StringComparison.Ordinal) &&
            rebuild.Contains("CompactWorldLine", StringComparison.Ordinal),
            "compact HUD uses clear tool names, grouped workers, observed losses, and concise cliff text");
        True(!rebuild.Contains("Last wave", StringComparison.OrdinalIgnoreCase),
            "compact HUD never claims an unverified last-wave interval");
        True(plugin.Contains("Config.Bind(\"HUD\", \"DetailedMode\", false", StringComparison.Ordinal),
            "Detailed mode is opt-in and the default layout is compact");
    }

    private static void WallHistoryAccounting()
    {
        True(WallHistoryRules.TryClassifySide(-8f, 0f, out WallHistorySide left) && left == WallHistorySide.Left,
            "wall death positions are classified against the live campfire center on the left");
        True(WallHistoryRules.TryClassifySide(8f, 0f, out WallHistorySide right) && right == WallHistorySide.Right,
            "wall death positions are classified against the live campfire center on the right");
        True(!WallHistoryRules.TryClassifySide(0f, 0f, out _), "a wall at the kingdom center has no side assignment");

        var seen = new HashSet<int>();
        True(WallHistoryRules.TryMarkUniqueInstance(seen, -4582), "negative Unity wall IDs are valid destruction identities");
        True(!WallHistoryRules.TryMarkUniqueInstance(seen, -4582), "duplicate death callbacks for one Unity wall are counted once");
        True(!WallHistoryRules.TryMarkUniqueInstance(seen, 0), "zero Unity identity is rejected");
        int total = 0;
        True(WallHistoryRules.TryIncrement(ref total), "wall destruction event increments safely");
        Equal(1, total, "one unique death event increments the wall history once");
        total = int.MaxValue;
        True(!WallHistoryRules.TryIncrement(ref total), "wall history stops safely instead of overflowing");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string source = File.ReadAllText(Path.Combine(projectRoot, "WallDestructionHistory.cs"));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "SectorManager.cs"));
        True(source.Contains("AccessTools.Method(typeof(Wall), \"HandleOnDeath\", new[] { typeof(GameObject) })", StringComparison.Ordinal) &&
            source.Contains("WallHandleOnDeathHistoryPatch", StringComparison.Ordinal),
            "wall history uses one exact native death callback signature");
        True(source.Contains("TryHasIntactReplacement", StringComparison.Ordinal) &&
            source.Contains("wave interval=unknown", StringComparison.Ordinal) &&
            source.Contains("Observed wall destruction · L ", StringComparison.Ordinal) &&
            !source.Contains(" · Wave interval unknown", StringComparison.Ordinal) &&
            runtime.Contains("WallDestructionHistory.Tick()", StringComparison.Ordinal),
            "next-frame replacement checks filter upgrades/rebuilds and wall history records no wave attribution");
    }

    private static void UniqueAssignments()
    {
        var collectors = new HashSet<int>();
        var sectors = new HashSet<string>(StringComparer.Ordinal);
        True(CollectorRules.TryReserveUniqueAssignment(1, "-10:-5", collectors, sectors), "first NPC assignment");
        True(!CollectorRules.TryReserveUniqueAssignment(1, "-5:0", collectors, sectors), "duplicate NPC rejected");
        True(!CollectorRules.TryReserveUniqueAssignment(2, "-10:-5", collectors, sectors), "duplicate sector rejected");
        True(!CollectorRules.TryReserveUniqueAssignment(0, "", collectors, sectors), "invalid assignment rejected");
    }

    private static void CollectorCoinTargetRules()
    {
        True(CollectorRules.CanAcquireCoinClaim(-77594, -28, 0),
            "negative Unity instance IDs can claim a wildlife coin");
        True(CollectorRules.CanAcquireCoinClaim(-77594, -28, -28),
            "the current Collector can renew its own coin claim");
        True(!CollectorRules.CanAcquireCoinClaim(-77594, -29, -28),
            "another Collector cannot take an active coin claim");
        True(!CollectorRules.CanAcquireCoinClaim(0, -28, 0) &&
            !CollectorRules.CanAcquireCoinClaim(-77594, 0, 0),
            "zero coin or Collector identities cannot reserve targets");
        True(CollectorRules.CanReleaseCoinClaim(-28, -28) &&
            !CollectorRules.CanReleaseCoinClaim(-29, -28) &&
            !CollectorRules.CanReleaseCoinClaim(-28, 0),
            "only the current owner can release a claim, including negative Unity IDs");
        int decodedCoinId;
        int decodedCollectorId;
        long claimState = CollectorRules.PackCoinClaimState(-77594, -28);
        True(CollectorRules.TryUnpackCoinClaimState(claimState, out decodedCoinId, out decodedCollectorId) &&
            decodedCoinId == -77594 && decodedCollectorId == -28 &&
            !CollectorRules.TryUnpackCoinClaimState(CollectorRules.PackCoinClaimState(0, -28), out decodedCoinId, out decodedCollectorId),
            "Harmony claim state preserves negative Unity IDs and rejects zero IDs");

        True(CollectorRules.IsEligibleWildlifeCoin(true, true, true, true, true, true, true),
            "only a settled wildlife coin in the assigned daytime safe sector is targetable");
        True(!CollectorRules.IsEligibleWildlifeCoin(false, true, true, true, true, true, true) &&
            !CollectorRules.IsEligibleWildlifeCoin(true, true, true, false, true, true, true) &&
            !CollectorRules.IsEligibleWildlifeCoin(true, true, false, true, true, true, true) &&
            !CollectorRules.IsEligibleWildlifeCoin(true, true, true, true, false, true, true) &&
            !CollectorRules.IsEligibleWildlifeCoin(true, true, true, true, true, false, true) &&
            !CollectorRules.IsEligibleWildlifeCoin(true, true, true, true, true, true, false),
            "gems, player/NPC currency, moving coins, night, and unsafe states are excluded");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string npc = File.ReadAllText(Path.Combine(projectRoot, "CollectorNPC.cs"));
        string hooks = File.ReadAllText(Path.Combine(projectRoot, "CollectorGameplayHooks.cs"));
        string runtime = File.ReadAllText(Path.Combine(projectRoot, "SectorManager.cs"));
        True(npc.Contains("CollectorCoinClaims.GetWorldCoinSnapshot()", StringComparison.Ordinal) &&
            npc.Contains("CanAcceptPhysicalCoin(coin)", StringComparison.Ordinal) &&
            npc.Contains("_mover.SetGoal(target, speed)", StringComparison.Ordinal) &&
            npc.Contains("!Plugin.EconomyIntegrationReady", StringComparison.Ordinal) &&
            !npc.Contains("TryToGrabCurrency(", StringComparison.Ordinal),
            "Collectors approach eligible coins with native Mover and leave pickup to physical Wallet collisions");
        True(hooks.Contains("WorldCoinSnapshotSeconds = 1.5f", StringComparison.Ordinal) &&
            hooks.Contains("FindObjectsByType", StringComparison.Ordinal) &&
            hooks.Contains("out long __state", StringComparison.Ordinal) &&
            hooks.Contains("CollectorRules.TryUnpackCoinClaimState", StringComparison.Ordinal) &&
            runtime.Contains("CollectorCoinClaims.ClearScene()", StringComparison.Ordinal),
            "coin discovery is cached and claim cleanup preserves the owning Collector");
    }

    private static void TransactionConservation()
    {
        var economy = new CollectorEconomy();
        for (int i = 0; i < 10; i++) economy.RecordPhysicalCoin();
        True(economy.IsBalanced, "commission ledger balances after physical coins");
        Equal(3L, economy.CommissionDue, "30 percent commission rounds by remainder");
        Equal(7L, economy.NetDue, "net collector balance");
        Guid token;
        True(economy.TryBeginNetPayment(4, out token), "begin net payment");
        economy.Cancel(token);
        True(economy.IsBalanced, "cancelled payment preserves coins");
        True(economy.TryBeginCommissionDeposit(2, out token), "begin commission deposit");
        True(economy.Commit(token), "commit commission deposit");
        True(economy.IsBalanced, "committed deposit conserves coins");
        True(!CollectorRules.IsTransactionConserved(1, 1, 1, 0, 0), "duplicate debit/credit rejected");
    }

    private static void CollectorNativePaymentTransactionRules()
    {
        var attempt = new NativePurchaseAttempt();
        True(CollectorNativePaymentRules.TryBegin(ref attempt, 1001, -3001, -41, 4, true, 9, 4),
            "isolated attempt accepts exact four-coin terms with signed Unity IDs and adequate funds");
        True(!CollectorNativePaymentRules.TryBegin(ref attempt, 1002, -3001, -41, 4, true, 9, 4),
            "duplicate start cannot replace a pending native transaction");
        True(!CollectorNativePaymentRules.TryRecordProduct(ref attempt, 1001, -3001, -41, -9002, true),
            "a product cannot be recorded before payment confirmation");
        True(!CollectorNativePaymentRules.TryConfirm(ref attempt, 1002, -3001, -41, 5),
            "a callback from another transaction token cannot confirm payment");
        True(CollectorNativePaymentRules.TryConfirm(ref attempt, 1001, -3001, -41, 5),
            "confirmation requires an exact four-coin decrease tied to the same token, player, and payable");
        True(!CollectorNativePaymentRules.TryConfirm(ref attempt, 1001, -3001, -41, 5),
            "repeated completion callback is idempotently rejected");
        True(!CollectorNativePaymentRules.TryRecordProduct(ref attempt, 1001, -3001, -41, -9002, false),
            "an untagged or otherwise unauthenticated native tool cannot become a Collector bag");
        True(CollectorNativePaymentRules.TryRecordProduct(ref attempt, 1001, -3001, -41, -9002, true),
            "one authenticated product may be recorded after confirmation, including a negative Unity ID");
        True(!CollectorNativePaymentRules.TryRecordProduct(ref attempt, 1001, -3001, -41, -9003, true),
            "a repeated product callback cannot create a second item");
        True(!CollectorNativePaymentRules.TryMarkProductDestroyed(ref attempt, 1001, -9003),
            "an unrelated destroyed item cannot alter the paid product state");
        True(CollectorNativePaymentRules.TryMarkProductDestroyed(ref attempt, 1001, -9002) &&
            attempt.Phase == NativePurchasePhase.ProductDestroyed &&
            !CollectorNativePaymentRules.TryRecordProduct(ref attempt, 1001, -3001, -41, -9004, true),
            "destroyed paid stock is terminal and cannot be duplicated by a repeated callback");

        var insufficient = new NativePurchaseAttempt();
        True(!CollectorNativePaymentRules.TryBegin(ref insufficient, 2001, 5, -41, 4, true, 3, 4),
            "insufficient wallet balance cannot start a purchase");
        True(!CollectorNativePaymentRules.TryBegin(ref insufficient, 2002, 5, -41, 3, true, 9, 4) &&
            !CollectorNativePaymentRules.TryBegin(ref insufficient, 2003, 5, -41, 4, false, 9, 4),
            "wrong price or non-coin currency is rejected");
        True(!CollectorNativePaymentRules.TryBegin(ref insufficient, 2004, 5, -41, 4, true, 9, 0),
            "empty stock cannot start a purchase");
        True(!CollectorNativePaymentRules.TryBegin(ref insufficient, 0, 5, -41, 4, true, 9, 1),
            "zero transaction identity is rejected");

        var wrongDelta = new NativePurchaseAttempt();
        True(CollectorNativePaymentRules.TryBegin(ref wrongDelta, 3001, 5, -41, 4, true, 9, 1),
            "valid transaction starts before interruption check");
        True(!CollectorNativePaymentRules.TryConfirm(ref wrongDelta, 3001, 5, -41, 6) &&
            wrongDelta.Phase == NativePurchasePhase.Rejected,
            "non-exact wallet delta rejects the transaction without producing a product");

        var interrupted = new NativePurchaseAttempt();
        True(CollectorNativePaymentRules.TryBegin(ref interrupted, 4001, 7, -41, 4, true, 9, 1),
            "interrupted transaction begins");
        True(CollectorNativePaymentRules.TryCancel(ref interrupted, 4001), "matching transaction can be cancelled");
        True(interrupted.Phase == NativePurchasePhase.Cancelled &&
            !CollectorNativePaymentRules.TryRecordProduct(ref interrupted, 4001, 7, -41, -10, true),
            "cancelled transaction cannot create a product");

        var sceneChange = new NativePurchaseAttempt();
        True(CollectorNativePaymentRules.TryBegin(ref sceneChange, 5001, -7, -41, 4, true, 8, 1) &&
            CollectorNativePaymentRules.TryHandleSceneChange(ref sceneChange) &&
            sceneChange.Phase == NativePurchasePhase.Cancelled,
            "scene change cancels a payment that has not been confirmed");

        var paidButUnspawned = new NativePurchaseAttempt();
        True(CollectorNativePaymentRules.TryBegin(ref paidButUnspawned, 6001, -7, -41, 4, true, 8, 1) &&
            CollectorNativePaymentRules.TryConfirm(ref paidButUnspawned, 6001, -7, -41, 4) &&
            !CollectorNativePaymentRules.TryHandleSceneChange(ref paidButUnspawned) &&
            paidButUnspawned.Phase == NativePurchasePhase.Confirmed,
            "scene change preserves a confirmed-but-unspawned debit for reconciliation instead of retrying it");

        string projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string prototype = File.ReadAllText(Path.Combine(projectRoot, "CollectorNativePaymentPrototype.cs"));
        string integratedShop = File.ReadAllText(Path.Combine(projectRoot, "IntegratedShop", "IntegratedShopRuntime.cs"));
        True(prototype.Contains("internal const bool Enabled = false", StringComparison.Ordinal) &&
            prototype.Contains("typeof(PayableComponent)", StringComparison.Ordinal) &&
            prototype.Contains("typeof(CurrencyBagPayable)", StringComparison.Ordinal) &&
            !prototype.Contains("PayableManager.AddPayable", StringComparison.Ordinal) &&
            !prototype.Contains("SetPlacedShop(", StringComparison.Ordinal) &&
            !prototype.Contains("ShopPlanner.AddShop(", StringComparison.Ordinal) &&
            !prototype.Contains("PayableShop", StringComparison.Ordinal) &&
            !integratedShop.Contains("CollectorNativePaymentPrototype.TryAttach", StringComparison.Ordinal),
            "native PayableComponent route is evidence-gated, disabled, and not connected to shop activation");
    }

    private static void WallIntegritySelectionRules()
    {
        True(WallIntegrityRules.IsUsable(true, true, -20f, 0f), "intact active left wall is eligible");
        True(!WallIntegrityRules.IsUsable(true, false, -20f, 0f), "destroyed wall is excluded from current defensive integrity");
        True(!WallIntegrityRules.IsUsable(false, true, 20f, 0f), "inactive wall is excluded");
        True(!WallIntegrityRules.IsUsable(true, true, float.NaN, 0f), "non-finite wall geometry is excluded");
        True(!WallIntegrityRules.TryGetSide(0f, 0f, out _), "centerline wall has no defensive side");
        True(WallIntegrityRules.TryGetSide(-12f, 0f, out WallIntegritySide left) && left == WallIntegritySide.Left,
            "left side follows the actual world coordinate sign");
        True(WallIntegrityRules.TryGetSide(12f, 0f, out WallIntegritySide right) && right == WallIntegritySide.Right,
            "right side follows the actual world coordinate sign");
        True(WallIntegrityRules.IsMoreOutward(WallIntegritySide.Left, -30f, -20f), "left selection chooses the outer intact defense");
        True(!WallIntegrityRules.IsMoreOutward(WallIntegritySide.Left, -10f, -20f), "left selection does not regress inward");
        True(WallIntegrityRules.IsMoreOutward(WallIntegritySide.Right, 30f, 20f), "right selection chooses the outer intact defense");
        True(!WallIntegrityRules.IsMoreOutward(WallIntegritySide.Right, 10f, 20f), "right selection does not regress inward");
    }

    private static void GameplayStabilizationSourceSafety()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string project = File.ReadAllText(Path.Combine(root, "BetterKingdom.Collectors.csproj"));
        string plugin = File.ReadAllText(Path.Combine(root, "Plugin.cs"));
        string runtime = File.ReadAllText(Path.Combine(root, "BetterKingdomRuntime.cs"));
        string army = File.ReadAllText(Path.Combine(root, "ArmyTuning.cs"));
        string archerTargeting = File.ReadAllText(Path.Combine(root, "SmartArcherTargeting.cs"));
        string hud = File.ReadAllText(Path.Combine(root, "VillageHUDRenderer.cs"));
        string banker = File.ReadAllText(Path.Combine(root, "AutoBanker.cs"));
        string workers = File.ReadAllText(Path.Combine(root, "WorkerDistribution.cs"));
        string workerJobs = File.ReadAllText(Path.Combine(root, "SmartWorkerJobPlanner.cs"));

        string[] removedCompileItems =
        {
            "SectorManager.cs", "CollectorAI.cs", "CollectorNPC.cs", "CollectorEconomy.cs",
            "CollectorGameplayHooks.cs", "CollectorLifecycle.cs", "CollectorPersistence.cs",
            "CollectorShopRuntime.cs", "CollectorHUD.cs", "IntegratedShop/", "IndependentShop/",
            "SmartKnightFormationPlanner.cs"
        };
        foreach (string item in removedCompileItems)
            True(!project.Contains(item, StringComparison.OrdinalIgnoreCase), "final assembly excludes " + item);
        True(!plugin.Contains("RegisterInjectedType<Collector", StringComparison.Ordinal) &&
            !plugin.Contains("CollectorRuntime", StringComparison.Ordinal) &&
            !plugin.Contains("CollectorLifecycle", StringComparison.Ordinal),
            "plugin bootstrap contains no Collector runtime or IL2CPP registration");
        True(!runtime.Contains("CollectorPlayerInteraction", StringComparison.Ordinal) &&
            !runtime.Contains("CollectorLifecycle", StringComparison.Ordinal) &&
            !runtime.Contains("CollectorNPC", StringComparison.Ordinal),
            "general runtime driver performs no Collector work");
        True(!army.Contains("WallSpacingMultiplier", StringComparison.Ordinal) &&
            !army.Contains("MinWallDistanceMultiplier", StringComparison.Ordinal) &&
            !army.Contains("GetWallTargetPos", StringComparison.Ordinal) &&
            !project.Contains("SmartKnightFormationPlanner.cs", StringComparison.Ordinal),
            "custom Archer wall spacing and Knight formation range overrides are absent from the build");
        True(plugin.Contains("Config.Bind(\"Army\", \"EnableSmartArcherTargetSelection\", false", StringComparison.Ordinal) &&
            archerTargeting.Contains("private static bool Prepare() { return SmartArcherTargeting.Enabled; }", StringComparison.Ordinal) &&
            !archerTargeting.Contains("transform.position =", StringComparison.Ordinal),
            "experimental Archer target hook stays opt-in and cannot move Archers away from native positions");
        True(hud.Contains("!wall.isIntact", StringComparison.Ordinal) &&
            hud.Contains("WallIntegrityRules.IsMoreOutward", StringComparison.Ordinal) &&
            hud.Contains("damageable.hitPoints", StringComparison.Ordinal) &&
            hud.Contains("GameAccess.Invoke<int>(wall, \"GetTotalMaxHitPoints\")", StringComparison.Ordinal) &&
            !hud.Contains("damageable.HealthPercentage", StringComparison.Ordinal),
            "Wall Integrity selects the outermost intact wall and reads current HP against its effective native/statue maximum");
        True(workers.Contains("TryCreateSafeSectorInterval", StringComparison.Ordinal) &&
            workers.Contains("kingdom.IsWithinIntactWalls(sample)", StringComparison.Ordinal) &&
            workers.Contains("if (!kingdom.IsWithinIntactWalls(targetX))", StringComparison.Ordinal),
            "SmartWorkers uses native intact-wall validation both when building sectors and before issuing movement goals");
        True(banker.Contains("AutoBankerPersistence.PersistenceReady", StringComparison.Ordinal) &&
            banker.Contains("AutoBankerRules.CanStartPurchase", StringComparison.Ordinal),
            "AutoBanker keeps its persisted fail-closed native transaction gate");
        True(workerJobs.Contains("chosenWorker.AssignJob(chosenWork.Work)", StringComparison.Ordinal) &&
            workerJobs.Contains("ConfirmPendingAssignment", StringComparison.Ordinal) &&
            workerJobs.Contains("SampleRepairMonitors", StringComparison.Ordinal) &&
            workerJobs.Contains("GameAccess.Invoke<int>(wall, \"GetTotalMaxHitPoints\")", StringComparison.Ordinal) &&
            workerJobs.Contains("wall.JobAvailable()", StringComparison.Ordinal) &&
            workerJobs.Contains("wall repair assigned", StringComparison.Ordinal) &&
            workerJobs.Contains("wall repair observed", StringComparison.Ordinal) &&
            workerJobs.Contains("wall repair complete", StringComparison.Ordinal) &&
            workerJobs.Contains("completion unverified", StringComparison.Ordinal),
            "SmartWorkers retains native assignment and separately reports observed HP growth versus verified or unverified job completion");
        True(project.Contains("AutoBankerPersistence.cs", StringComparison.Ordinal) &&
            project.Contains("AutoBankerPersistenceLifecycle.cs", StringComparison.Ordinal),
            "AutoBanker campaign ledger is built without Collector persistence runtime");
    }

    private static void True(bool value, string label)
    { if (!value) throw new InvalidOperationException("FAILED: " + label); }
    private static void Equal<T>(T expected, T actual, string label)
    { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException("FAILED: " + label + " expected=" + expected + " actual=" + actual); }
}

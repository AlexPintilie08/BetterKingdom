using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    [BepInPlugin("betterkingdom.collectors", "Better Kingdom", "2.0.0-alpha.1")]
    public sealed class Plugin : BasePlugin
    {
        internal static ManualLogSource LogSource;
        internal static AutoBankerSmokeLog SmokeLog;
        internal static ConfigEntry<bool> EnablePersistence;
        internal static ConfigEntry<bool> EnableHUD;
        internal static ConfigEntry<bool> VillageHudVisible;
        internal static ConfigEntry<int> VillageHudX, VillageHudY, VillageHudFontSize;
        internal static ConfigEntry<bool> VillageHudDetailedMode;
        internal static ConfigEntry<bool> AutoBankerEnabled, AutoRecruitment, EnableAutomaticPurchases, AutoBankerOnePurchaseTestMode, DetailedAutomationLog;
        internal static ConfigEntry<int> BankReserve, DailySpendingCap;
        internal static ConfigEntry<bool> EnableExtendedPlayerBag, EnableAutoDeposit;
        internal static ConfigEntry<int> PlayerBagCapacityValue;
        internal static ConfigEntry<bool> EnablePerformanceDiagnostics, EnableGreedDiagnostics;
        internal static ConfigEntry<bool> DiagnosticRunSmartArchers;
        internal static ConfigEntry<bool> DiagnosticRunSmartWorkersGeo, DiagnosticRunSmartWorkersDispatch;
        internal static ConfigEntry<bool> DiagnosticRunEnhancedStatues, DiagnosticRunAutoBanker;
        internal static ConfigEntry<bool> DiagnosticRunVillageHUD;
        internal static ConfigEntry<bool> DiagnosticRunWallIntegrity, DiagnosticRunDayClock;
        internal static ConfigEntry<int> ArcherTarget, WorkerTarget;
        internal static ConfigEntry<float> AutomationInterval;
        internal static ConfigEntry<string> CampaignKey;
        internal static ConfigEntry<bool> EnableIntegratedDayClock, IntegratedDayClockVisible;
        internal static ConfigEntry<bool> EnableWorkerSpeedTuning, EnableGeographicWorkerDistribution;
        internal static ConfigEntry<float> WorkerRunSpeedMultiplier, WorkerWorkTimeMultiplier;
        internal static ConfigEntry<float> WorkerDistributionRefreshSeconds, WorkerMinimumRelocationDistance;
        internal static ConfigEntry<float> WorkerWallSafetyMargin, WorkerMinimumSectorLength;
        internal static ConfigEntry<bool> EnableArmyAdjustments, EnableLargerCamps;
        internal static ConfigEntry<int> ArchersPerKnight, MaxBeggarCampPopulation;
        internal static ConfigEntry<float> KnightDamageMultiplier, PerfectArrowProbability;
        internal static ConfigEntry<bool> EnableSmartArcherTargetSelection;
        internal static ConfigEntry<bool> EnableIndependentArcherWallCorrection;
        internal static ConfigEntry<bool> EnableSmartWorkerJobDispatch, EnableEnhancedStatues, EnableBuilderRepairSpeed;
        internal static ConfigEntry<bool> EnableArcherStatuePrecision, EnableFarmerStatueBonus, EnableBuilderWallBonus;
        internal static ConfigEntry<float> SmartWorkerJobInterval, SmartWorkerMaximumAssignmentDistance;
        internal static ConfigEntry<float> ArcherBasePrecision, ArcherBlessedPrecision;
        internal static ConfigEntry<float> FarmerHarvestTimeMultiplier, BuilderRepairTimeMultiplier, BuilderWallHitPointMultiplier;
        internal static ConfigEntry<float> MaxShotForceError, ArrowDamageMultiplier, BeggarCampSpawnInterval;
        internal static Harmony Harmony;
        internal static bool AutoBankerRuntimeTypeReady { get; private set; }
        internal static bool PlayerBagCapacityRuntimeTypeReady { get; private set; }
        internal static bool BetterKingdomRuntimeTypeReady { get; private set; }
        private GameObject _runtimeRoot;

        internal static bool DiagnosticsRunSmartArchers { get { return DiagnosticEnabled(DiagnosticRunSmartArchers); } }
        internal static bool DiagnosticsRunSmartWorkersGeo { get { return DiagnosticEnabled(DiagnosticRunSmartWorkersGeo); } }
        internal static bool DiagnosticsRunSmartWorkersDispatch { get { return DiagnosticEnabled(DiagnosticRunSmartWorkersDispatch); } }
        internal static bool DiagnosticsRunEnhancedStatues { get { return DiagnosticEnabled(DiagnosticRunEnhancedStatues); } }
        internal static bool DiagnosticsRunAutoBanker { get { return DiagnosticEnabled(DiagnosticRunAutoBanker); } }
        internal static bool DiagnosticsRunVillageHUD { get { return DiagnosticEnabled(DiagnosticRunVillageHUD); } }
        internal static bool DiagnosticsRunWallIntegrity { get { return DiagnosticEnabled(DiagnosticRunWallIntegrity); } }
        internal static bool DiagnosticsRunDayClock { get { return DiagnosticEnabled(DiagnosticRunDayClock); } }

        private static bool DiagnosticEnabled(ConfigEntry<bool> entry)
        { return entry == null || entry.Value; }

#if BETTERKINGDOM_MACOS
        private void Awake() { Load(); }
        private void OnDestroy() { Unload(); }
#endif

        public override void Load()
        {
            LogSource = Log;
            try
            {
                SmokeLog = new AutoBankerSmokeLog(Paths.PluginPath, message =>
                {
                    if (LogSource != null) LogSource.LogWarning(message);
                });
                SmokeLog.StartSession("2.0.0-alpha.1");
                SmokePoint("SMOKE-001", "PASS", "BepInEx invoked Plugin.Load; GUID=betterkingdom.collectors; Version=2.0.0-alpha.1.", true);
            }
            catch (Exception ex) { Log.LogWarning("AutoBanker smoke logger initialization failed safely: " + ex.GetType().Name); }
            EnablePersistence = Config.Bind("Persistence", "EnablePersistence", false, "Persist the AutoBanker transaction and daily-spending ledger under the verified native campaign identity.");
            CampaignKey = Config.Bind("Persistence", "CampaignKey", "local", "Optional profile namespace; native campaign slot and start identity are appended automatically.");
            EnableHUD = Config.Bind("HUD", "Enabled", true, "Show the VillageHUD statistics block.");
            VillageHudVisible = Config.Bind("HUD", "Visible", VillageHUDRenderer.ReadLegacyVisible(Paths.ConfigPath, true), "Show the top-left VillageHUD statistics and bottom-left Bank/Coins/Gems.");
            VillageHudX = Config.Bind("HUD", "X", VillageHUDRenderer.ReadLegacyX(Paths.ConfigPath, 12), "Top-left statistics offset from the left edge; the money block remains bottom-left.");
            VillageHudY = Config.Bind("HUD", "Y", VillageHUDRenderer.ReadLegacyY(Paths.ConfigPath, HudLayoutRules.SteamCounterClearance), "Top-left statistics offset from the top edge; values are clamped below the Steam FPS counter.");
            VillageHudFontSize = Config.Bind("HUD", "FontSize", VillageHUDRenderer.ReadLegacyFontSize(Paths.ConfigPath, 18), "Pixel font size; Coins/Gems render larger than statistics.");
            VillageHudDetailedMode = Config.Bind("HUD", "DetailedMode", false, "Show every VillageHUD detail row; normal mode uses a compact nine-line layout.");
            AutoBankerEnabled = Config.Bind("AutoBanker", "Enabled", false, "Enable AutoBanker planning and the optional Banker-funded native shop purchases.");
            AutoRecruitment = Config.Bind("AutoBanker", "AutoRecruitment", false, "Report target deficits for native Farmers, workers, and archers.");
            EnableAutomaticPurchases = Config.Bind("AutoBanker", "EnableAutomaticPurchases", false, "Allow serial Banker-funded native shop purchases while all budget, reserve, population, persistence, and world-authority checks pass.");
            AutoBankerOnePurchaseTestMode = Config.Bind("AutoBanker", "OnePurchaseTestMode", true, "Safety mode: permit at most one confirmed native tool purchase per campaign. When false, allow repeated purchases subject to the persisted per-island daily budget and reserve.");
            BankReserve = Config.Bind("AutoBanker", "BankReserve", 200, "Minimum native Banker balance to preserve before any automated purchase.");
            DailySpendingCap = Config.Bind("AutoBanker", "DailySpendingCap", 100, "Maximum automated spending per in-game day. Runtime enforces an absolute 100-coin cap.");
            ArcherTarget = Config.Bind("AutoBanker", "ArcherTarget", 200, "Target native archer count.");
            WorkerTarget = Config.Bind("AutoBanker", "WorkerTarget", 100, "Target native worker count.");
            AutomationInterval = Config.Bind("AutoBanker", "CheckIntervalSeconds", 20f, "Minimum interval between native state scans; runtime clamps routine checks to at least 10 seconds and schedules a short recheck after a confirmed purchase.");
            DetailedAutomationLog = Config.Bind("AutoBanker", "DetailedLog", true, "Write read-only population targets and the protected spending budget quote to the BepInEx log.");
            EnableExtendedPlayerBag = Config.Bind("Economy", "EnableExtendedPlayerBag", true, "Keep a high technical Wallet.TotalCapacity so native transactions can complete; AutoDeposit enforces the separate 500-coin player limit.");
            EnableAutoDeposit = Config.Bind("Economy", "EnableAutoDeposit", true, "Transfer only player coins above 500 into the uniquely resolved native Banker; gems are untouched and unavailable banks leave coins in the wallet.");
            PlayerBagCapacityValue = Config.Bind("Economy", "PlayerBagCapacity", 10000, "Technical Wallet.TotalCapacity ceiling; the normal economic player-coin limit is separately fixed at 500.");
            EnablePerformanceDiagnostics = Config.Bind("Diagnostics", "EnablePerformanceDiagnostics", false,
                "Opt-in profiler: collect frame percentiles/spikes, subsystem CPU distributions, scan sizes, and main-thread allocations; writes aggregated summaries every 15 seconds.");
            EnableGreedDiagnostics = Config.Bind("Diagnostics", "EnableGreedDiagnostics", false,
                "Opt-in read-only event log for native Director.ScheduleWaveToday calls and the currently active portal snapshot; does not alter or generate waves.");
            const string isolationDescription = "A/B diagnostic isolation gate. Defaults true to preserve v1.9.48 behavior. Set while the game is closed and restart; native Harmony hooks are never removed during invocation.";
            DiagnosticRunSmartArchers = Config.Bind("Diagnostics", "RunSmartArchers", true, isolationDescription);
            DiagnosticRunSmartWorkersGeo = Config.Bind("Diagnostics", "RunSmartWorkersGeo", true, isolationDescription);
            DiagnosticRunSmartWorkersDispatch = Config.Bind("Diagnostics", "RunSmartWorkersDispatch", true, isolationDescription);
            DiagnosticRunEnhancedStatues = Config.Bind("Diagnostics", "RunEnhancedStatues", true, isolationDescription);
            DiagnosticRunAutoBanker = Config.Bind("Diagnostics", "RunAutoBanker", true, isolationDescription);
            DiagnosticRunVillageHUD = Config.Bind("Diagnostics", "RunVillageHUD", true, isolationDescription);
            DiagnosticRunWallIntegrity = Config.Bind("Diagnostics", "RunWallIntegrity", true, isolationDescription);
            DiagnosticRunDayClock = Config.Bind("Diagnostics", "RunDayClock", true, isolationDescription);

            EnableIntegratedDayClock = Config.Bind("DayClock", "Enabled", true,
                "Render Better Kingdom's guarded native day/time/season clock; suppressed while the original DayClock plugin is loaded.");
            IntegratedDayClockVisible = Config.Bind("DayClock", "Visible", true,
                "Show the integrated lower-right DayClock during playable gameplay.");

            EnableWorkerSpeedTuning = Config.Bind("Workers", "EnableSpeedTuning", true,
                "Apply configurable run-speed and work-time multipliers to native Workers only; legacy FasterWorker assembly suppresses this hook.");
            WorkerRunSpeedMultiplier = Config.Bind("Workers", "RunSpeedMultiplier",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "FasterWorker.cfg", "General", "RunSpeedMultiplier", 1.4f),
                "Worker run speed multiplier; only applied to native Worker components.");
            WorkerWorkTimeMultiplier = Config.Bind("Workers", "WorkTimeMultiplier",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "FasterWorker.cfg", "General", "WorkSpeedMultiplier", 0.5f),
                "Worker workTime multiplier; values below 1 shorten native work time.");

            EnableGeographicWorkerDistribution = Config.Bind("Workers", "EnableGeographicDistribution",
                LegacyModSettings.ReadBoolean(Paths.ConfigPath, "ktc.custom.smartworkers.cfg", "Distribution", "Enabled", true),
                "Spread eligible idle Workers across actual intact wall intervals; legacy KTC.SmartWorkers suppresses this planner.");
            WorkerDistributionRefreshSeconds = Config.Bind("Workers", "DistributionRefreshSeconds",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.smartworkers.cfg", "Distribution", "RefreshSeconds", 10f),
                "Minimum delay between geographic Worker planning passes.");
            WorkerMinimumRelocationDistance = Config.Bind("Workers", "MinimumRelocationDistance",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.smartworkers.cfg", "Distribution", "MinimumRelocationDistance", 12f),
                "Do not issue a Worker movement goal for shorter relocations.");
            WorkerWallSafetyMargin = Config.Bind("Workers", "WallSafetyMargin",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.smartworkers.cfg", "Distribution", "WallSafetyMargin", 8f),
                "Keep assigned idle Worker goals this far inside actual wall positions.");
            WorkerMinimumSectorLength = Config.Bind("Workers", "MinimumSectorLength",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.smartworkers.cfg", "Distribution", "MinSectorLength", 10f),
                "Ignore wall intervals too short for useful Worker distribution.");
            EnableSmartWorkerJobDispatch = Config.Bind("Workers", "EnableCommandedJobDispatch", true,
                "Assign only player-commanded native Wall repair and WorkableBuilding jobs through Worker.AssignJob. Single-player only; requires the Worker to have no current or queued work and suspends if native state does not confirm the assignment.");
            SmartWorkerJobInterval = Config.Bind("Workers", "CommandedJobIntervalSeconds", 4f,
                "Minimum interval between experimental native Workable assignment passes.");
            SmartWorkerMaximumAssignmentDistance = Config.Bind("Workers", "MaximumCommandedJobDistance", 28f,
                "Do not issue experimental assignments beyond this world-space distance.");

            EnableArmyAdjustments = Config.Bind("Army", "Enabled", true,
                "Enable individually bounded native Archer/Knight adjustments; legacy ArmyOverhaul/BetterKnight suppresses integrated hooks.");
            ArchersPerKnight = Config.Bind("Army", "ArchersPerKnight",
                LegacyModSettings.ReadInteger(Paths.ConfigPath, "ktc.custom.armyoverhaul.il2cpp.cfg", "Knights", "MaxArchers", 10),
                "Maximum native Archers assigned to a Knight (bounded to 1..20).");
            KnightDamageMultiplier = Config.Bind("Army", "KnightDamageMultiplier",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.armyoverhaul.il2cpp.cfg", "Knights", "DamageMultiplier", 2f),
                "Multiply base Knight attack and portal damage once when the Knight initializes.");
            PerfectArrowProbability = Config.Bind("Army", "PerfectArrowProbability",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.armyoverhaul.il2cpp.cfg", "Archers", "PerfectArrowProbability", 0.95f),
                "Native Archer perfect-shot probability, clamped to 0..1.");
            EnableSmartArcherTargetSelection = Config.Bind("Army", "EnableSmartArcherTargetSelection", false,
                "Experimental: at night, choose an active native-scanner target for independent field Archers immediately before FireArrow; preserves native trajectory/collision. Disabled until one controlled gameplay validation; changing this requires restart.");
            EnableIndependentArcherWallCorrection = Config.Bind("Army", "EnableIndependentArcherWallCorrection", true,
                "Normalizes independent Archer guard depth at native SetGuardSide assignment and derives the native random offset from cached solid-wall clearance. Preserves native movement, arrival, retreat, aiming and shooting.");
            EnableEnhancedStatues = Config.Bind("Statues", "Enabled", true,
                "Master gate for bounded blessing-aware native effects. Effects require the corresponding deity to be Activated in the current campaign and have separate options below.");
            EnableBuilderRepairSpeed = Config.Bind("Statues", "EnableBuilderRepairSpeed", true,
                "Apply the bounded Worker.workTime adjustment only while repairing a Wall with the native Worker/Builder blessing active.");
            EnableArcherStatuePrecision = Config.Bind("Statues", "EnableArcherPrecision", true,
                "Apply the configured native Archer perfect-shot probability only when the campaign Archer deity status is read successfully.");
            EnableFarmerStatueBonus = Config.Bind("Statues", "EnableFarmerHarvestBonus", true,
                "Apply the bounded Farmer._farmTime adjustment only while the native Farmer deity blessing is active.");
            EnableBuilderWallBonus = Config.Bind("Statues", "EnableBuilderWallIntegrityBonus", true,
                "Apply additional native Wall maximum hit points only while the Builder blessing is active; current HP is never changed.");
            ArcherBasePrecision = Config.Bind("Statues", "ArcherBasePerfectShotProbability", 0.60f,
                "Requested unblessed native Archer perfect-shot probability when Enhanced Statues is enabled (not a guaranteed hit rate).");
            ArcherBlessedPrecision = Config.Bind("Statues", "ArcherStatuePerfectShotProbability", 0.99f,
                "Native Archer perfect-shot probability while the campaign Archer deity status is Activated.");
            FarmerHarvestTimeMultiplier = Config.Bind("Statues", "FarmerHarvestTimeMultiplier", 0.80f,
                "Farmer._farmTime multiplier while the campaign Farmer deity status is Activated; bounded to 0.5..1.0.");
            BuilderWallHitPointMultiplier = Config.Bind("Statues", "BuilderWallMaxHitPointMultiplier", 1.25f,
                "Additional multiplier on native Wall.GetTotalMaxHitPoints while the campaign Worker/Builder deity status is Activated; does not write current HP.");
            BuilderRepairTimeMultiplier = Config.Bind("Statues", "BuilderRepairTimeMultiplier", 0.80f,
                "Worker.workTime multiplier while assigned to a native Wall and the campaign Worker/Builder deity status is Activated.");
            MaxShotForceError = Config.Bind("Army", "MaxShotForceError",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.armyoverhaul.il2cpp.cfg", "Archers", "MaxShotForceError", 0f),
                "Maximum force error for native Archer bow components, clamped to 0..10.");
            ArrowDamageMultiplier = Config.Bind("Army", "ArrowDamageMultiplier",
                LegacyModSettings.ReadSingle(Paths.ConfigPath, "ktc.custom.armyoverhaul.il2cpp.cfg", "Archers", "ArrowDamageMultiplier", 2f),
                "Temporary damage multiplier for arrows owned by registered player-side Archers only.");

            EnableLargerCamps = Config.Bind("Camps", "Enabled", true,
                "Apply configurable BeggarCamp capacity and spawn interval; legacy DewMods LargerCamps suppresses this hook.");
            MaxBeggarCampPopulation = Config.Bind("Camps", "MaxBeggars", 10,
                "Maximum beggars in each native camp, bounded to 1..20.");
            BeggarCampSpawnInterval = Config.Bind("Camps", "SpawnIntervalSeconds", 5f,
                "Native beggar camp spawn interval in seconds, bounded to 5..600.");

            AutoBankerPersistence.Configure(Paths.ConfigPath);
            LogAutoBankerConfiguration();

            bool autoBankerRequested = DiagnosticsRunAutoBanker && (AutoBankerEnabled.Value || EnableAutomaticPurchases.Value);
            bool needsAutoBankerRuntime = autoBankerRequested;
            AutoBankerRuntimeTypeReady = !needsAutoBankerRuntime || RegisterInjectedType<AutoBankerRuntime>("AutoBankerRuntime");
            bool walletRuntimeRequested = EnableExtendedPlayerBag.Value || EnableAutoDeposit.Value;
            PlayerBagCapacityRuntimeTypeReady = !walletRuntimeRequested || RegisterInjectedType<PlayerBagCapacityRuntime>("PlayerBagCapacityRuntime");
            BetterKingdomRuntimeTypeReady = RegisterInjectedType<BetterKingdomRuntime>("BetterKingdomRuntime");

            try
            {
                Harmony = new Harmony("betterkingdom.collectors");
                Harmony.PatchAll(typeof(Plugin).Assembly);
                if (EnableGreedDiagnostics.Value && !GreedWaveDiagnostics.HookAvailable)
                    Log.LogWarning("Greed diagnostics requested, but the exact native Director.ScheduleWaveToday(Wave, Side, Single) target was not found; no wave observer was installed.");
                if (WallDestructionHistory.HookAvailable)
                    Log.LogInfo("Wall destruction history hook resolved: Wall.HandleOnDeath(GameObject); wave interval attribution remains unknown.");
                else
                    Log.LogWarning("Wall destruction history is unavailable: Wall.HandleOnDeath(GameObject) was not found in this game's interop metadata.");
            }
            catch (Exception ex) { Log.LogError("Better Kingdom Harmony setup failed: " + ex); }

            bool autoBankerRuntimeAttached = false;
            string autoBankerInitializationError = null;
            if ((needsAutoBankerRuntime && AutoBankerRuntimeTypeReady) ||
                (walletRuntimeRequested && PlayerBagCapacityRuntimeTypeReady) || BetterKingdomRuntimeTypeReady)
            {
                try
                {
                    _runtimeRoot = new GameObject("BetterKingdom.Runtime");
                    UnityEngine.Object.DontDestroyOnLoad(_runtimeRoot);
                    if (needsAutoBankerRuntime && AutoBankerRuntimeTypeReady)
                    {
                        _runtimeRoot.AddComponent<AutoBankerRuntime>();
                        autoBankerRuntimeAttached = true;
                    }
                    if (walletRuntimeRequested && PlayerBagCapacityRuntimeTypeReady) _runtimeRoot.AddComponent<PlayerBagCapacityRuntime>();
                    if (BetterKingdomRuntimeTypeReady) _runtimeRoot.AddComponent<BetterKingdomRuntime>();
                }
                catch (Exception ex)
                {
                    autoBankerInitializationError = ex.ToString();
                    Log.LogError("Better Kingdom runtime setup failed: " + ex);
                }
            }

            if (needsAutoBankerRuntime)
                SmokePoint("SMOKE-002", autoBankerRuntimeAttached ? "PASS" : "FAIL",
                    autoBankerRuntimeAttached ? "AutoBankerRuntime registered and attached to the persistent runtime root." :
                    (autoBankerInitializationError ?? "AutoBankerRuntime type registration or runtime root setup failed."), true);
            else
                SmokePoint("SMOKE-002", "SKIP", DiagnosticsRunAutoBanker
                    ? "AutoBankerRuntime was not requested because AutoBanker.Enabled and EnableAutomaticPurchases are both false."
                    : "AutoBankerRuntime was withheld by Diagnostics.RunAutoBanker=false; restart required to restore it.", true);

            if (EnablePersistence.Value && !AutoBankerPersistence.StorageConfigured)
                Log.LogWarning("AutoBanker transaction ledger storage could not be configured; automated purchases remain fail-closed.");
            if (walletRuntimeRequested && !PlayerBagCapacityRuntimeTypeReady)
                Log.LogWarning("Player wallet capacity/AutoDeposit runtime remains inactive because its IL2CPP runtime component could not be registered.");
            if (!BetterKingdomRuntimeTypeReady)
                Log.LogWarning("Persistent runtime driver is unavailable; the opt-in performance profiler's frame sampling and integrated DayClock updates may be inactive.");
            Log.LogInfo("Better Kingdom 2.0.0-alpha.1 loaded; Archer guard depth normalized at native assignment; profiler=" +
                (EnablePerformanceDiagnostics.Value ? "enabled (15-second aggregates)" : "disabled") +
                "; AutoBanker purchases=" + (EnableAutomaticPurchases.Value && AutoBankerEnabled.Value
                    ? (AutoBankerOnePurchaseTestMode.Value ? "enabled in one-purchase test mode" : "enabled in serial multi-purchase mode")
                    : "disabled") +
                "; vanilla shops remain untouched; native wallet technical capacity=" +
                (EnableExtendedPlayerBag.Value && PlayerBagCapacityRuntimeTypeReady ? PlayerBagCapacityValue.Value.ToString() : "disabled") +
                "; wallet coin limit=" + (EnableAutoDeposit.Value ? AutoDepositRules.DefaultWalletCoinLimit + " (AutoDeposit enabled)" : "AutoDeposit disabled") +
                "; native coin purse visual scaling=" + (EnableExtendedPlayerBag.Value || EnableAutoDeposit.Value ? "enabled when CurrencyBag initializes" : "disabled") +
                "; read-only Greed schedule observer=" + (EnableGreedDiagnostics.Value && GreedWaveDiagnostics.HookAvailable ? "enabled" : "disabled") + ".");
            Log.LogInfo("Smart feature gates: compact independent Archer wall defense=" +
                (EnableIndependentArcherWallCorrection.Value ? "enabled" : "disabled") +
                "; Knight defense uses native wall-positioning and escort formation; custom escort range override removed" +
                "; Worker job dispatch=" + (EnableSmartWorkerJobDispatch.Value ? "experimental enabled" : "disabled") +
                "; Archer target selection=" + (EnableSmartArcherTargetSelection.Value ? "experimental enabled (restart required)" : "disabled") +
                "; Enhanced Statues master=" + (EnableEnhancedStatues.Value ? "on" : "off") +
                " (Archer=" + EnableArcherStatuePrecision.Value + ", Farmer=" + EnableFarmerStatueBonus.Value +
                ", Builder wall=" + EnableBuilderWallBonus.Value + ", Builder repair=" + EnableBuilderRepairSpeed.Value + ").");
            if (SmokeLog != null)
            {
            SmokeLog.SetSummary("Plugin", "BetterKingdom 2.0.0-alpha.1");
                SmokeLog.SetSummary("AutoBanker", AutoBankerEnabled.Value ? "ENABLED" : "DISABLED");
                SmokeLog.SetSummary("AutomaticPurchases", EnableAutomaticPurchases.Value ? "ENABLED" : "DISABLED");
                SmokeLog.SetSummary("OnePurchaseTestMode", AutoBankerOnePurchaseTestMode.Value ? "TRUE" : "FALSE");
                SmokeLog.SetSummary("BankReserve", BankReserve.Value);
                SmokeLog.SetSummary("DailyBudgetRemaining", "UNKNOWN (runtime ledger not loaded)");
                SmokeLog.Info("AutoBanker initialized=" + (autoBankerRuntimeAttached ? "true" : needsAutoBankerRuntime ? "false" : "not requested") +
                    "; purchase gates: AutoBanker.Enabled=" + AutoBankerEnabled.Value +
                    ", EnableAutomaticPurchases=" + EnableAutomaticPurchases.Value +
                    ", OnePurchaseTestMode=" + AutoBankerOnePurchaseTestMode.Value +
                    "; no native world/Banker/ledger checks have run yet.", flush: true);
                SmokeLog.WriteSummary();
            }
        }

        private static void LogAutoBankerConfiguration()
        {
            if (SmokeLog == null) return;
            string filePath = System.IO.Path.Combine(Paths.ConfigPath, "betterkingdom.collectors.cfg");
            System.Collections.Generic.Dictionary<string, string> fileValues;
            string error;
            bool read = AutoBankerSmokeLog.TryReadAutoBankerConfig(filePath, out fileValues, out error);
            string enabled = AutoBankerEnabled.Value.ToString().ToLowerInvariant();
            string purchases = EnableAutomaticPurchases.Value.ToString().ToLowerInvariant();
            string testMode = AutoBankerOnePurchaseTestMode.Value.ToString().ToLowerInvariant();
            string reserve = BankReserve.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string daily = DailySpendingCap.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            bool matches = read &&
                AutoBankerSmokeLog.CompareConfigValue(fileValues, "Enabled", enabled) == "MATCH" &&
                AutoBankerSmokeLog.CompareConfigValue(fileValues, "EnableAutomaticPurchases", purchases) == "MATCH" &&
                AutoBankerSmokeLog.CompareConfigValue(fileValues, "OnePurchaseTestMode", testMode) == "MATCH" &&
                AutoBankerSmokeLog.CompareConfigValue(fileValues, "BankReserve", reserve) == "MATCH" &&
                AutoBankerSmokeLog.CompareConfigValue(fileValues, "DailySpendingCap", daily) == "MATCH";
            string status = !read ? "UNKNOWN" : matches ? "PASS" : "FAIL";
            string details = "config=betterkingdom.collectors.cfg; AutoBanker.Enabled=" + enabled + " (file=" +
                (read ? AutoBankerSmokeLog.CompareConfigValue(fileValues, "Enabled", enabled) : "UNKNOWN") +
                "); EnableAutomaticPurchases=" + purchases + " (file=" +
                (read ? AutoBankerSmokeLog.CompareConfigValue(fileValues, "EnableAutomaticPurchases", purchases) : "UNKNOWN") +
                "); OnePurchaseTestMode=" + testMode + " (file=" +
                (read ? AutoBankerSmokeLog.CompareConfigValue(fileValues, "OnePurchaseTestMode", testMode) : "UNKNOWN") +
                "); BankReserve=" + reserve + " (file=" +
                (read ? AutoBankerSmokeLog.CompareConfigValue(fileValues, "BankReserve", reserve) : "UNKNOWN") +
                "); DailySpendingCap=" + daily + " (file=" +
                (read ? AutoBankerSmokeLog.CompareConfigValue(fileValues, "DailySpendingCap", daily) : "UNKNOWN") +
                "); DailyBudget config key is DailySpendingCap; " + (read ? "file/effective values compared" : "config read failed: " + error);
            SmokePoint("SMOKE-003", status, details, true);
            SmokeLog.SetSummary("AutoBanker", AutoBankerEnabled.Value ? "ENABLED" : "DISABLED");
            SmokeLog.SetSummary("AutomaticPurchases", EnableAutomaticPurchases.Value ? "ENABLED" : "DISABLED");
            SmokeLog.SetSummary("OnePurchaseTestMode", AutoBankerOnePurchaseTestMode.Value ? "TRUE" : "FALSE");
            SmokeLog.SetSummary("BankReserve", BankReserve.Value);
            SmokeLog.SetSummary("DailyBudgetRemaining", "UNKNOWN (DailySpendingCap=" + daily + "; runtime ledger not loaded)");
        }

        internal static void SmokePoint(string id, string state, string detail, bool flush = false, string transactionId = null)
        {
            try { if (SmokeLog != null) SmokeLog.Point(id, state, detail, transactionId, flush); }
            catch { }
        }

        private bool RegisterInjectedType<T>(string typeName) where T : class
        {
            try { ClassInjector.RegisterTypeInIl2Cpp<T>(); return true; }
            catch (Exception ex) { Log.LogError("Better Kingdom IL2CPP type registration failed for " + typeName + ": " + ex); return false; }
        }

        public override bool Unload()
        {
            try { PlayerBagCapacity.RestoreAll(); }
            catch (Exception ex) { Log.LogWarning("Player wallet capacity restoration failed: " + ex.GetType().Name); }
            try { AutoDeposit.Reset(); }
            catch (Exception ex) { Log.LogWarning("AutoDeposit transient state cleanup failed: " + ex.GetType().Name); }
            try { CoinBagVisualScale.Restore(); }
            catch (Exception ex) { Log.LogWarning("Coin bag visual scale restoration failed: " + ex.GetType().Name); }
            try { GreedWaveDiagnostics.Reset(); }
            catch (Exception ex) { Log.LogWarning("Greed diagnostic state cleanup failed: " + ex.GetType().Name); }
            try { RuntimePerformanceDiagnostics.Reset(); }
            catch (Exception ex) { Log.LogWarning("Performance diagnostics cleanup failed: " + ex.GetType().Name); }
            try { if (Harmony != null) Harmony.UnpatchSelf(); }
            catch (Exception ex) { Log.LogWarning("Harmony cleanup failed: " + ex.GetType().Name); }
            DayClockRenderer.Reset();
            WorkerDistribution.Reset();
            SmartWorkerJobPlanner.Reset();
            SmartArcherTargeting.Reset();
            IndependentArcherWallCorrection.Reset();
            ArmyTuning.Reset();
            StatueEnhancements.Reset();
            try { VillageHUDRenderer.Cleanup(); }
            catch (Exception ex) { Log.LogWarning("VillageHUD cleanup failed: " + ex.GetType().Name); }
            try { PixelTextRenderer.Cleanup(); }
            catch (Exception ex) { Log.LogWarning("Pixel font cleanup failed: " + ex.GetType().Name); }
            try { AutoBankerPersistence.Shutdown(); }
            catch (Exception ex) { Log.LogWarning("AutoBanker persistence cleanup failed: " + ex.GetType().Name); }
            try { WallDestructionHistory.Reset(); }
            catch (Exception ex) { Log.LogWarning("Wall history cleanup failed: " + ex.GetType().Name); }
            try { if (_runtimeRoot != null) UnityEngine.Object.Destroy(_runtimeRoot); }
            catch (Exception ex) { Log.LogWarning("Better Kingdom runtime cleanup failed: " + ex.GetType().Name); }
            return true;
        }
    }
}

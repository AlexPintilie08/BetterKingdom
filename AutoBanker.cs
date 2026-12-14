using System;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterKingdom.Collectors
{
    public sealed class AutoBankerRuntime : MonoBehaviour
    {
        private const float BatchTransactionCooldownSeconds = 0.05f;
        private const float MinimumCheckIntervalSeconds = 0.1f;
        private const float SmokeFlushPollSeconds = 5f;
        private float _nextCheck;
        private float _nextSmokeFlushCheck;
        private float _nextLog;
        private System.Collections.Generic.Dictionary<int, PlanningShopStock> _planningStock;
        private int _planningStockFrame = -1;
        private int _kingdomId;
        private int _islandIndex = -1;
        private int _sceneHandle;
        private ArcherPopulationSnapshot _lastArcherSnapshot;
        private bool _lastArcherSnapshotAvailable;
        private bool _lastArcherSnapshotComplete;
        private string _lastArcherSnapshotReason;
        private float _nextArcherSample;
        private float _nextShopDiscoveryLog;
        private string _ledgerCampaignKey;
        private AutoBankerLedger _ledger;
        private AutoBankerLedger _deferredLedgerWrite;
        private string _deferredLedgerCampaignKey;
        private string _deferredLedgerContext;
        private string _deferredLedgerTransactionId;
        private string _lastPurchaseBlock;
        private string _lastPersistenceDiagnosticCode;
        private float _nextPersistenceDiagnosticLog;
        private string _activeTransactionId;
        private PurchaseObservation _activePurchaseObservation;
        private bool _batchActive;
        private bool _purchaseConfirmedThisTick;
        private int _batchKingdomId;
        private int _batchSceneHandle;
        private int _batchIsland = -1;
        private int _batchConfirmedPurchases;
        private int _batchSpentCoins;
        private int _batchRemainingDeficit;
        private int _batchSpendableCoins;
        private string _batchStopReason;
        private static string _hudBlockingStatus;
        private static string _hudOperationalStatus;
        private static bool _hudOperationalStatusCritical;
        private static string _populationHudLine = "Population --/-- · Free -- · Gap -- · UNKNOWN";
        private static string _populationHudSummaryLine = "Population --/--";
        private static string _recruitmentHudStatus = "UNKNOWN";
        private static AutoBankerRuntime _activeRuntime;
        private bool _nativePurchaseTransactionActive;
        private int _lastBakeryShopInstanceId;
        private bool _hasBakeryShopCursor;

        internal static string HudBlockingStatus { get { return _hudBlockingStatus; } }
        internal static string HudOperationalStatus { get { return _hudOperationalStatus; } }
        internal static bool HudOperationalStatusCritical { get { return _hudOperationalStatusCritical; } }
        internal static string PopulationHudLine { get { return _populationHudLine; } }
        internal static string PopulationHudSummaryLine { get { return _populationHudSummaryLine; } }
        internal static string RecruitmentHudStatus { get { return _recruitmentHudStatus; } }
        internal static bool IsNativePurchaseInProgress
        { get { return _activeRuntime != null && _activeRuntime._nativePurchaseTransactionActive; } }
        internal static bool HasUnresolvedPurchase
        { get { return _activeRuntime != null && _activeRuntime._ledger != null && _activeRuntime._ledger.HasPending; } }

        private sealed class PurchaseObservation
        {
            internal int CallbackCount;
            internal Droppable Item;
            internal string CallbackError;
        }

        private struct PlanningShopStock
        {
            internal int UnclaimedTools;
            internal int BakeryBreads;
            internal int AssociatedDroppables;
            internal bool AmbiguousItemIdentity;
            internal bool IsBakery;
        }

        private struct BakeryRecruitmentSnapshot
        {
            internal int BreadStock;
            internal int BeggarsEnRoute;
            internal int BeggarsEating;
            internal int UnassignedBread;
            internal int RecruitmentPipeline;
            internal int AvailableShopSlots;
            internal int ActiveBakeries;
            internal int RecruitableBakeries;
            internal bool HasBeggarSource;
            internal bool BeggarSourceKnown;
        }

#if !BETTERKINGDOM_MACOS
        public AutoBankerRuntime(IntPtr ptr) : base(ptr) { }
#endif

        private void Update()
        {
            _activeRuntime = this;
            if (!Plugin.DiagnosticsRunAutoBanker) return;
            float now = Time.unscaledTime;
            if (Plugin.SmokeLog != null && now >= _nextSmokeFlushCheck)
            {
                _nextSmokeFlushCheck = now + SmokeFlushPollSeconds;
                Plugin.SmokeLog.FlushIfDue();
            }
            if (Plugin.AutoBankerEnabled == null || Plugin.AutomationInterval == null ||
                now < _nextCheck) return;
            float interval = Plugin.AutomationInterval.Value;
            if (float.IsNaN(interval) || float.IsInfinity(interval)) interval = 0.5f;
            _nextCheck = now + Math.Max(MinimumCheckIntervalSeconds, interval);
            if (!Plugin.AutoBankerEnabled.Value && !Plugin.EnableAutomaticPurchases.Value)
            {
                if (_batchActive) CompleteBatch("CONFIG_DISABLED");
                return;
            }
            Tick();
        }

        private void Tick()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.AutoBanker))
            {
            _purchaseConfirmedThisTick = false;
            if (Plugin.SmokeLog != null) Plugin.SmokeLog.BeginCycle(Time.unscaledTime);
            try { TickCore(); }
            catch (Exception ex)
            {
                if (Plugin.SmokeLog != null) Plugin.SmokeLog.Error("unexpected AutoBanker evaluation exception", ex, _activeTransactionId);
                Block("planning stopped safely: " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (_batchActive && !_purchaseConfirmedThisTick)
                    CompleteBatch(_batchStopReason ?? "BATCH_COMPLETE");
                if (Plugin.SmokeLog != null)
                {
                    Plugin.SmokeLog.EndCycle(_lastPurchaseBlock);
                    Plugin.SmokeLog.WriteSummary();
                }
            }
            }
        }

        private void TickCore()
        {
            SetSummary("Scene", ReadSceneName());
            if (!Managers.InstExists)
            {
                SetSummary("WorldReady", "NO");
                Smoke("SMOKE-004", "SKIP", "Managers.Inst is not ready; active scene=" + ReadSceneName());
                Smoke("SMOKE-005", "SKIP", "World authority cannot be checked before Managers is ready.");
                Block("WORLD_NOT_READY", "Managers.Inst is unavailable; purchase evaluation deferred.");
                return;
            }
            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            if (kingdom == null)
            {
                SetSummary("WorldReady", "NO");
                Smoke("SMOKE-004", "SKIP", "Managers is present but Kingdom is unavailable; scene=" + ReadSceneName());
                Smoke("SMOKE-005", "SKIP", "World authority cannot be checked before Kingdom initialization.");
                Block("WORLD_NOT_READY", "Kingdom is unavailable; purchase evaluation deferred.");
                return;
            }
            Game game = managers.game;
            if (game == null || !game.InPlayableState)
            {
                SetSummary("WorldReady", "NO (game not playable)");
                Smoke("SMOKE-004", "SKIP", "Game is unavailable or not in a playable state; scene=" + ReadSceneName());
                Block("WORLD_NOT_READY", "native Game is unavailable or not playable; purchase evaluation deferred");
                return;
            }

            int island = game.currentLand;
            if (island < 0)
            {
                SetSummary("WorldReady", "NO (island transition)");
                SetSummary("Island", "UNKNOWN");
                Smoke("SMOKE-004", "SKIP", "Game is playable but currentLand is invalid during a transition.");
                Block("BANK_ISLAND_MISMATCH", "current island is unavailable or transitioning");
                return;
            }

            AutoBankerPersistence.Tick(game, kingdom);
            if (!AutoBankerPersistence.PersistenceReady)
            {
                Block("PERSISTENCE_CAMPAIGN_UNAVAILABLE", AutoBankerPersistence.ReadinessDiagnostic);
                return;
            }
            if (!TryFlushDeferredLedgerWrite()) return;

            int kingdomId = kingdom.GetInstanceID();
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Block("WORLD_NOT_READY", "the active playable scene is unavailable");
                return;
            }
            int sceneHandle = activeScene.handle;
            SetSummary("WorldReady", "YES (Managers, Kingdom, playable Game available)");
            SetSummary("Island", island.ToString());
            Smoke("SMOKE-004", "PASS", "Managers, Kingdom, and playable Game are available; scene=" + ReadSceneName() +
                "; island=" + island + ".");
            if (kingdomId != _kingdomId || island != _islandIndex || sceneHandle != _sceneHandle)
            {
                if (_batchActive)
                {
                    Block("SCENE_CHANGED", "kingdom or island identity changed before the next serialized batch transaction");
                    return;
                }
                _kingdomId = kingdomId;
                _islandIndex = island;
                _sceneHandle = sceneHandle;
                _lastArcherSnapshot = default(ArcherPopulationSnapshot);
                _lastArcherSnapshotAvailable = false;
                _lastArcherSnapshotComplete = false;
                _nextArcherSample = 0f;
                _nextShopDiscoveryLog = 0f;
                _lastPurchaseBlock = null;
                _hudBlockingStatus = null;
                _nextLog = 0f;
                _ledger = null;
                _ledgerCampaignKey = null;
            }

            if (_batchActive)
            {
                if (!AutoBankerRules.IsSameBatchContext(_batchKingdomId, kingdomId,
                    _batchIsland, island, _batchSceneHandle, sceneHandle))
                {
                    Block("SCENE_CHANGED", "batch context changed before the next transaction; expected island=" +
                        _batchIsland + ", scene=" + _batchSceneHandle + "; actual island=" + island + ", scene=" + sceneHandle);
                    return;
                }
            }

            Director director = null;
            float currentTime = float.NaN;
            bool isDaytime = false;
            bool timePaused = true;
            int currentDay = -1;
            try
            {
                director = managers.director;
                if (director == null) throw new InvalidOperationException("Managers.director is unavailable");
                currentTime = director.currentTime;
                isDaytime = director.IsDaytime;
                timePaused = director.IsTimePaused;
                currentDay = director.CurrentIslandDays;
            }
            catch (Exception ex)
            {
                SetSummary("GameTime", "UNKNOWN");
                SetSummary("GameDay", "UNKNOWN");
                Smoke("SMOKE-029", "UNKNOWN", "Native Director clock/island-day read failed: " + ex.GetType().Name + ": " + ex.Message, null, true);
                Block("GAME_TIME_UNAVAILABLE", "native Director time, day, or daytime state is unavailable");
                return;
            }
            bool validDay = currentDay >= 0;
            string timeText = float.IsNaN(currentTime) || float.IsInfinity(currentTime)
                ? "UNKNOWN" : currentTime.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " (native 24-hour time)";
            SetSummary("GameTime", timeText + "; IsDaytime=" + isDaytime + "; IsTimePaused=" + timePaused);
            SetSummary("GameDay", validDay ? currentDay.ToString() : "UNKNOWN");
            Smoke("SMOKE-029", validDay && !float.IsNaN(currentTime) && !float.IsInfinity(currentTime) ? "PASS" : "UNKNOWN",
                "Island=" + island + "; Director.CurrentIslandDays=" + (validDay ? currentDay.ToString() : "UNKNOWN") +
                "; Director.currentTime=" + timeText + "; IsDaytime=" + isDaytime + "; IsTimePaused=" + timePaused + ".");
            if (!validDay)
            {
                Block("GAME_DAY_UNAVAILABLE", "Director.CurrentIslandDays returned an invalid island-local day=" + currentDay);
                return;
            }
            bool menuShown;
            try { menuShown = Menu.IsMenuShown; }
            catch (Exception ex)
            {
                Smoke("SMOKE-029", "UNKNOWN", "Menu state could not be verified: " + ex.GetType().Name, null, true);
                Block("GAME_TIME_UNAVAILABLE", "menu state is unavailable; purchase withheld");
                return;
            }
            bool withinWorkingHours = AutoBankerRules.IsWithinWorkingHours(currentTime, isDaytime);
            if (!withinWorkingHours || timePaused || Time.timeScale <= 0f || menuShown)
            {
                string timeGate = "Director.currentTime=" + timeText + "; IsDaytime=" + isDaytime +
                    "; IsTimePaused=" + timePaused + "; timeScale=" + Time.timeScale + "; menu=" + menuShown +
                    "; allowed window is 05:00 until native daytime ends";
                Smoke("SMOKE-029", "SKIP", "OUTSIDE_WORKING_HOURS: " + timeGate);
                Block("OUTSIDE_WORKING_HOURS", "the native daytime purchase window is closed or the game is paused");
                return;
            }

            Banker banker;
            int bankCoins;
            string bankSource;
            string bankReason;
            bool bankAvailable = BankBalanceResolver.TryResolveLiveBanker(kingdom, game, island,
                out banker, out bankCoins, out bankSource, out bankReason);
            SetSummary("BankSource", bankAvailable ? bankSource + "; BankerInstance=" + SafeInstanceId(banker) : bankSource + "; " + bankReason);
            if (bankAvailable)
            {
                Smoke("SMOKE-006", "PASS", "BANK_BALANCE_AVAILABLE; source=" + bankSource + "; BankerInstance=" +
                    SafeInstanceId(banker) + "; island=" + island + "; live _stashedCoins=" + bankCoins +
                    "; resolution=" + bankReason + ".");
                SetSummary("Bank", bankCoins);
                Smoke("SMOKE-007", "PASS", "Authoritative live balance read from " + bankSource + "; Bank=" + bankCoins + ".");
            }
            else
            {
                bankCoins = -1;
                string bankBlock = bankReason != null && bankReason.IndexOf("island-transition", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "BANK_ISLAND_MISMATCH" : "BANK_BALANCE_UNAVAILABLE";
                SetSummary("Bank", "UNKNOWN");
                Smoke("SMOKE-006", "FAIL", bankBlock + "; Kingdom.banker is not used as the only resolver; source=" +
                    bankSource + "; current island=" + island + "; reason=" + bankReason + ".");
                Smoke("SMOKE-007", "UNKNOWN", "Live bank balance is unavailable; saved BankerData was not substituted.");
            }

            int reserve = Math.Max(0, Plugin.BankReserve.Value);
            int spendableAboveReserve = bankAvailable ? Math.Max(0, bankCoins - reserve) : 0;
            SetSummary("BankReserve", reserve);
            SetSummary("SpendableCoins", bankAvailable ? spendableAboveReserve.ToString() : "UNKNOWN");
            Smoke("SMOKE-008", bankAvailable ? (bankCoins >= reserve ? "PASS" : "FAIL") : "SKIP",
                bankAvailable ? "Bank=" + bankCoins + "; BankReserve=" + reserve + "; excess=" + spendableAboveReserve + "."
                    : "Bank reserve cannot be evaluated until BANK_BALANCE_AVAILABLE.");

            bool singlePlayer;
            bool worldAuthority;
            try
            {
                singlePlayer = !Managers.IsP2Active;
                worldAuthority = NetworkBigBoss.HasWorldAuth;
                SetSummary("SinglePlayer", singlePlayer ? "YES" : "NO");
                SetSummary("WorldAuthority", worldAuthority ? "YES" : "NO");
                Smoke("SMOKE-005", singlePlayer && worldAuthority ? "PASS" : "FAIL",
                    "singlePlayer=" + singlePlayer + "; HasWorldAuth=" + worldAuthority + ".");
            }
            catch (Exception ex)
            {
                singlePlayer = false;
                worldAuthority = false;
                SetSummary("SinglePlayer", "UNKNOWN");
                SetSummary("WorldAuthority", "UNKNOWN");
                Smoke("SMOKE-005", "UNKNOWN", "World authority getter threw " + ex.GetType().Name + ".", null, true);
            }

            Player resolvedPlayer = null;
            Wallet resolvedWallet = null;
            try
            {
                resolvedPlayer = kingdom.GetPlayer(0);
                resolvedWallet = resolvedPlayer == null ? null : resolvedPlayer.wallet;
                if (resolvedWallet == null) SetSummary("PlayerWallet", "UNKNOWN (Player 0 or Wallet unavailable)");
                else
                {
                    string walletText = "Coins=" + resolvedWallet.Coins + "; Gems=" + resolvedWallet.Gems +
                        "; Total=" + resolvedWallet.TotalCurrency + "; Capacity=" + resolvedWallet.TotalCapacity;
                    SetSummary("PlayerWallet", walletText);
                    SmokeInfo("Current native Player 0 Wallet: " + walletText + ".");
                }
            }
            catch (Exception ex)
            {
                resolvedPlayer = null;
                resolvedWallet = null;
                SetSummary("PlayerWallet", "UNKNOWN");
                SmokeError("Player 0 / Wallet read failed", ex, null);
            }

            SetSummary("PersistenceReady", AutoBankerPersistence.PersistenceReady ? "YES" : "NO");
            SmokeInfo("Native island-local day=" + currentDay + "; native time=" + timeText + ".");

            int farmers, workers, farmPlots;
            if (!TryCount(kingdom.Farmers, out farmers) || !TryCount(kingdom.Workers, out workers) ||
                !TryCountUsableFarmPlots(kingdom, out farmPlots))
            {
                SetSummary("Farmers", "UNKNOWN");
                SetSummary("Workers", "UNKNOWN");
                SetSummary("Archers", "UNKNOWN");
                SetSummary("FarmPlots", "UNKNOWN");
                Smoke("SMOKE-010", "UNKNOWN", "At least one native NPC or usable farm-plot collection could not be enumerated; no zero value was substituted.", null, true);
                SetSummary("CanPurchase", "NO");
                Block("NATIVE_COUNT_UNAVAILABLE", "native population or usable plot count is UNKNOWN; purchase evaluation stopped safely");
                return;
            }
            int farmerTarget = farmPlots;
            int workerTarget = Math.Max(0, Plugin.WorkerTarget.Value);
            float now = Time.unscaledTime;
            if (now >= _nextArcherSample)
            {
                _nextArcherSample = now + 1f;
                string archerSnapshotReason;
                _lastArcherSnapshotAvailable = ArcherPopulationResolver.TryRead(kingdom,
                    out _lastArcherSnapshot, out archerSnapshotReason);
                _lastArcherSnapshotReason = archerSnapshotReason;
                _lastArcherSnapshotComplete = _lastArcherSnapshotAvailable && _lastArcherSnapshot.Unresolved == 0;
            }
            int independentCap = Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value);
            string archerCount = !_lastArcherSnapshotAvailable ? "UNKNOWN" :
                "free=" + _lastArcherSnapshot.Free + "/" + independentCap + "; Knight=" + _lastArcherSnapshot.KnightAttached +
                "; escort-slots=" + _lastArcherSnapshot.AvailableKnightSlots + "; unresolved=" + _lastArcherSnapshot.Unresolved;
            SetSummary("Farmers", farmers + " / " + farmPlots);
            SetSummary("Builders", workers + " / " + workerTarget);
            SetSummary("Archers", archerCount);
            SetSummary("FarmPlots", farmPlots);
            Smoke("SMOKE-010", "PASS", "Farmers=" + farmers + "; Builders=" + workers + "; Archers=" + archerCount +
                "; usableFarmPlots=" + farmPlots + ".");
            Smoke("SMOKE-011", farmers >= farmPlots ? "PASS" : "UNKNOWN", "Farmers=" + farmers + "; targetPlots=" + farmPlots +
                "; NPC-only deficit=" + Math.Max(0, farmPlots - farmers) + "; outstanding Scythes=UNKNOWN until native shop scan.");
            Smoke("SMOKE-012", workers >= workerTarget ? "PASS" : "UNKNOWN", "Builders=" + workers + "; target=" + workerTarget +
                "; NPC-only deficit=" + Math.Max(0, workerTarget - workers) + "; outstanding Hammers=UNKNOWN until native shop scan.");
            Smoke("SMOKE-013", _lastArcherSnapshotComplete ? "PASS" : "UNKNOWN",
                "Archer demand counts independent Archers against " + independentCap + " plus native free Knight escort slots; " +
                "bows already bought and unclaimed are included before using the shared unreserved Peasant pool. Snapshot=" + archerCount + ".");
            if (now >= _nextShopDiscoveryLog)
            {
                _nextShopDiscoveryLog = now + 30f;
                LogNativeShopDiscovery();
            }

            if (Plugin.DetailedAutomationLog.Value && Time.unscaledTime >= _nextLog)
            {
                _nextLog = Time.unscaledTime + 60f;
                LogInfo("read-only targets Farmers=" + farmers + "/" + farmerTarget +
                    ", Builders=" + workers + "/" + workerTarget + ", Archers=" + archerCount +
                    "; bank=" + bankCoins +
                    ", reserve=" + reserve + ".");
            }

            if (!Plugin.EnableAutomaticPurchases.Value)
            {
                SetSummary("CanPurchase", "NO");
                Block("CONFIG_DISABLED", "EnableAutomaticPurchases=false; diagnostic evaluation only.");
                Smoke("SMOKE-017", "SKIP", "No purchase selected because EnableAutomaticPurchases is false.");
                return;
            }
            if (!Plugin.AutoBankerEnabled.Value)
            { SetSummary("CanPurchase", "NO"); Block("CONFIG_DISABLED", "AutoBanker.Enabled=false; purchase coordinator is gated."); return; }
            if (!singlePlayer || !worldAuthority)
            { SetSummary("CanPurchase", "NO"); Block("NOT_WORLD_AUTHORITY", "automatic purchases require single-player world authority; singlePlayer=" + singlePlayer + "; worldAuthority=" + worldAuthority); return; }
            SmokeInfo("Persistence readiness=" + AutoBankerPersistence.PersistenceReady + "; campaign sidecar key=" +
                (string.IsNullOrEmpty(AutoBankerPersistence.CurrentCampaignKey) ? "UNKNOWN" : "ready") + ".");
            if (Plugin.EnablePersistence == null || !Plugin.EnablePersistence.Value || !AutoBankerPersistence.PersistenceReady)
            { SetSummary("CanPurchase", "NO"); Block("PERSISTENCE_CAMPAIGN_UNAVAILABLE", AutoBankerPersistence.ReadinessDiagnostic); return; }

            int day = currentDay;
            if (!TryLoadLedger(island, day, out int spentToday)) return;

            int spendableBankCoins = bankAvailable
                ? AutoBankerRules.GetSpendableBankCoins(bankCoins, reserve) : 0;
            if (_batchActive) _batchSpendableCoins = spendableBankCoins;
            SetSummary("SpendableCoins", bankAvailable ? spendableBankCoins : "UNKNOWN (bank unavailable)");
            SetSummary("DailySpendDiagnostics", "Island=" + island + "; day=" + day + "; spent=" + spentToday);
            Smoke("SMOKE-009", bankAvailable ? (spendableBankCoins > 0 ? "PASS" : "FAIL") : "SKIP",
                bankAvailable ? "Island=" + island + "; bankSurplusAfterReserve=" + spendableBankCoins +
                    "; diagnostic island-day spend=" + spentToday + "."
                    : "Bank availability is UNKNOWN; no purchase can be made.");

            bool onePurchaseTestMode = Plugin.AutoBankerOnePurchaseTestMode.Value;
            if (AutoBankerRules.IsOnePurchaseTestBlocked(onePurchaseTestMode, _ledger.TestPurchaseCompleted))
            { SetSummary("CanPurchase", "NO"); Block("TEST_PURCHASE_ALREADY_COMPLETED", "OnePurchaseTestMode=true and the persisted campaign test purchase is already complete"); return; }

            string shopReason;
            int outstandingScythes, outstandingHammers, outstandingBows;
            int outstandingPikesLeft, outstandingPikesRight, outstandingNinjasLeft, outstandingNinjasRight;
            int allOutstandingTools;
            if (!TryCountUnclaimedNativeTools(out outstandingScythes, out outstandingHammers, out outstandingBows,
                out outstandingPikesLeft, out outstandingPikesRight, out outstandingNinjasLeft,
                out outstandingNinjasRight, out allOutstandingTools, out shopReason))
            {
                SetSummary("UnclaimedTools", "UNKNOWN");
                SetSummary("CanPurchase", "NO");
                Smoke("SMOKE-016", "UNKNOWN", "Native purchased tool inventory cannot be reconciled: " + shopReason, null, true);
                Block("PENDING_TOOLS_UNKNOWN", shopReason);
                return;
            }
            SetSummary("UnclaimedTools", "Scythes=" + outstandingScythes + "; Hammers=" + outstandingHammers +
                "; Bows=" + outstandingBows + "; PikeLeft=" + outstandingPikesLeft +
                "; PikeRight=" + outstandingPikesRight + "; NinjaLeft=" + outstandingNinjasLeft +
                "; NinjaRight=" + outstandingNinjasRight + "; Total target tools=" + allOutstandingTools);
            Smoke("SMOKE-016", "PASS", "Active unpicked native shop-linked DroppableTools: Scythes=" + outstandingScythes +
                "; Hammers=" + outstandingHammers + "; Bows=" + outstandingBows + "; PikeLeft=" + outstandingPikesLeft +
                "; PikeRight=" + outstandingPikesRight + "; NinjaLeft=" + outstandingNinjasLeft +
                "; NinjaRight=" + outstandingNinjasRight + "; total target tools=" + allOutstandingTools + ".");

            bool smartRecruitmentEnabled = Plugin.SmartRecruitmentEnabled != null && Plugin.SmartRecruitmentEnabled.Value;
            bool autoRecruitmentEnabled = Plugin.AutoRecruitment != null && Plugin.AutoRecruitment.Value;
            SmartPopulationSnapshot population;
            string populationReason;
            bool populationKnown = SmartRecruitmentPopulation.TryReadCached(kingdom, out population, out populationReason);
            int eligiblePeasants = populationKnown ? population.AvailablePeasants : 0;
            bool peasantsKnown = populationKnown;
            string fallbackPopulationReason = null;
            if (!peasantsKnown && !smartRecruitmentEnabled)
                peasantsKnown = TryCountAvailablePeasants(kingdom, out eligiblePeasants, out fallbackPopulationReason);
            if (!peasantsKnown && !string.IsNullOrEmpty(fallbackPopulationReason))
                populationReason = "shared snapshot unavailable; native Kingdom.characters fallback failed: " + fallbackPopulationReason;
            if (!peasantsKnown)
            {
                eligiblePeasants = 0;
                SetSummary("Peasants", "UNKNOWN");
                Smoke("SMOKE-014", "UNKNOWN", "Native Peasant population is unavailable; tool purchases are withheld: " + populationReason, null, true);
            }
            else
            {
                SetSummary("Peasants", eligiblePeasants);
                Smoke("SMOKE-014", eligiblePeasants > 0 ? "PASS" : "FAIL", "Available unassigned Peasants=" + eligiblePeasants + ".");
            }
            int reservePeasants = smartRecruitmentEnabled && Plugin.ReservePeasants != null
                ? Math.Max(0, Plugin.ReservePeasants.Value) : 0;
            int unreservedPeasants = peasantsKnown
                ? smartRecruitmentEnabled
                    ? SmartRecruitmentPopulation.ToolEligiblePeasants(eligiblePeasants, allOutstandingTools, reservePeasants)
                    : AutoBankerRules.GetUnreservedPeasants(eligiblePeasants, allOutstandingTools)
                : 0;
            int farmerDeficit = AutoBankerRules.Deficit(farmerTarget, farmers, outstandingScythes);
            int workerDeficit = AutoBankerRules.Deficit(workerTarget, workers, outstandingHammers);
            int archerDeficit = _lastArcherSnapshotComplete
                ? Math.Min(unreservedPeasants, AutoBankerRules.GetArcherPurchaseDeficit(independentCap,
                    _lastArcherSnapshot.Free, _lastArcherSnapshot.AvailableKnightSlots, outstandingBows))
                : 0;
            bool specialistRecruitmentEnabled = Plugin.EnableSpecialistAutoRecruitment != null &&
                Plugin.EnableSpecialistAutoRecruitment.Value;
            int specialistTargetPerSide = Plugin.SpecialistTargetPerSide == null
                ? 10 : Math.Max(0, Plugin.SpecialistTargetPerSide.Value);
            bool specialistPopulationKnown = SpecialistPopulationResolver.TryRead(kingdom,
                out SpecialistPopulationSnapshot specialists, out string specialistReason);
            int pikeLeftDeficit = 0, pikeRightDeficit = 0, ninjaLeftDeficit = 0, ninjaRightDeficit = 0;
            if (specialistRecruitmentEnabled && specialistPopulationKnown && !specialists.CultureAmbiguous)
            {
                if (specialists.LeftPurchaseKind == AutoBankerPurchaseKind.PikeLeft)
                    pikeLeftDeficit = AutoBankerRules.Deficit(specialistTargetPerSide, specialists.LeftTotal, outstandingPikesLeft);
                else if (specialists.LeftPurchaseKind == AutoBankerPurchaseKind.NinjaLeft)
                    ninjaLeftDeficit = AutoBankerRules.Deficit(specialistTargetPerSide, specialists.LeftTotal, outstandingNinjasLeft);
                if (specialists.RightPurchaseKind == AutoBankerPurchaseKind.PikeRight)
                    pikeRightDeficit = AutoBankerRules.Deficit(specialistTargetPerSide, specialists.RightTotal, outstandingPikesRight);
                else if (specialists.RightPurchaseKind == AutoBankerPurchaseKind.NinjaRight)
                    ninjaRightDeficit = AutoBankerRules.Deficit(specialistTargetPerSide, specialists.RightTotal, outstandingNinjasRight);
            }
            SetSummary("SpecialistPopulation", specialistPopulationKnown
                ? specialists.DisplayName + " L=" + specialists.LeftTotal + "/" + specialistTargetPerSide +
                    "(" + specialists.LeftPurchaseKind + "); R=" + specialists.RightTotal + "/" + specialistTargetPerSide +
                    "(" + specialists.RightPurchaseKind + "); enabled=" + specialistRecruitmentEnabled
                : "UNKNOWN (" + (specialistReason ?? "native specialist snapshot unavailable") + "); enabled=" + specialistRecruitmentEnabled);
            bool populationTargetKnown = populationKnown && _lastArcherSnapshotComplete;
            int requiredPopulation = 0;
            int populationDeficit = 0;
            if (populationTargetKnown)
            {
                long escortTarget = (long)_lastArcherSnapshot.KnightAttached + _lastArcherSnapshot.AvailableKnightSlots;
                int escortArchers = escortTarget > int.MaxValue ? int.MaxValue : Math.Max(0, (int)escortTarget);
                long totalSpecialistTarget = specialistPopulationKnown && specialistRecruitmentEnabled
                    ? (long)specialistTargetPerSide * specialists.SupportedSideCount : 0L;
                requiredPopulation = SmartRecruitmentPopulation.RequiredPopulation(farmerTarget, workerTarget,
                    independentCap, escortArchers, reservePeasants, population.Knights,
                    totalSpecialistTarget > int.MaxValue ? int.MaxValue : (int)totalSpecialistTarget);
                populationDeficit = SmartRecruitmentPopulation.PopulationDeficit(requiredPopulation, population.Residents);
            }

            BakeryRecruitmentSnapshot bakerySnapshot;
            string bakeryReason;
            bool bakerySnapshotKnown = TryCountBakeryRecruitmentSnapshot(kingdom, population, populationKnown,
                out bakerySnapshot, out bakeryReason);
            int bakeryDeficit = 0;
            if (!bakerySnapshotKnown)
            {
                Smoke("SMOKE-015", "UNKNOWN", "Bakery stock/capacity is unavailable; Bakery purchases are withheld while other purchase categories remain eligible: " + bakeryReason, null, true);
            }
            else
            {
                if (!autoRecruitmentEnabled) bakeryDeficit = 0;
                else if (smartRecruitmentEnabled)
                {
                    if (populationTargetKnown && bakerySnapshot.BeggarSourceKnown && bakerySnapshot.HasBeggarSource)
                        bakeryDeficit = SmartRecruitmentPopulation.BakeryPurchaseDemand(requiredPopulation,
                            population.Residents, bakerySnapshot.BreadStock, bakerySnapshot.BeggarsEnRoute,
                            bakerySnapshot.BeggarsEating, bakerySnapshot.AvailableShopSlots);
                }
                else bakeryDeficit = bakerySnapshot.AvailableShopSlots;
            }

            if (!populationTargetKnown)
            {
                _populationHudLine = "Population --/-- · Free " + (peasantsKnown ? eligiblePeasants.ToString() : "--") +
                    " · Gap -- · UNKNOWN";
                _populationHudSummaryLine = "Population --/--";
                _recruitmentHudStatus = "UNKNOWN";
                SetSummary("PopulationTarget", "UNKNOWN (" +
                    (populationReason ?? _lastArcherSnapshotReason ?? "Archer/escort snapshot incomplete") + ")");
                SetSummary("RecruitmentStatus", "UNKNOWN");
            }
            else
            {
                string recruitmentStatus = GetRecruitmentStatus(populationDeficit, bakerySnapshotKnown,
                    bakerySnapshot, autoRecruitmentEnabled, bankAvailable, spendableBankCoins);
                _populationHudLine = "Population " + population.Residents + "/" + requiredPopulation +
                    " · Free " + population.AvailablePeasants + " · Gap " + populationDeficit +
                    " · " + recruitmentStatus;
                _populationHudSummaryLine = "Population " + population.Residents + "/" + requiredPopulation;
                _recruitmentHudStatus = recruitmentStatus;
                SetSummary("PopulationTarget", population.Residents + " / " + requiredPopulation +
                    "; FreePeasants=" + population.AvailablePeasants + "; Deficit=" + populationDeficit +
                    "; EscortArchers=" + (_lastArcherSnapshot.KnightAttached + _lastArcherSnapshot.AvailableKnightSlots));
                SetSummary("RecruitmentStatus", recruitmentStatus);
            }
            SetSummary("BakeryRecruitment", bakerySnapshotKnown
                ? "Bread=" + bakerySnapshot.BreadStock + "; enroute=" + bakerySnapshot.BeggarsEnRoute +
                    "; eating=" + bakerySnapshot.BeggarsEating +
                    "; unassigned=" + bakerySnapshot.UnassignedBread + "; BakeryCapacity=" + bakerySnapshot.AvailableShopSlots
                : "UNKNOWN (" + bakeryReason + ")");
            SetSummary("RecruitmentGate", SmartRecruitmentPopulation.LastRecruitmentGateIssue ?? "READY");
            Smoke("SMOKE-015", bakerySnapshotKnown ? "PASS" : "UNKNOWN",
                bakerySnapshotKnown
                    ? "Island-wide Bakery stock=" + bakerySnapshot.BreadStock + "; Beggars en route=" + bakerySnapshot.BeggarsEnRoute +
                        "; eating=" + bakerySnapshot.BeggarsEating +
                        "; free native slots=" + bakerySnapshot.AvailableShopSlots + "; active Bakeries=" + bakerySnapshot.ActiveBakeries +
                        "; Beggar source=" + (bakerySnapshot.BeggarSourceKnown ? bakerySnapshot.HasBeggarSource.ToString() : "UNKNOWN") +
                        "; planned bread demand=" + bakeryDeficit + "."
                    : "Native Bakery state is unavailable; automatic bread purchases are withheld: " + bakeryReason,
                null, !bakerySnapshotKnown);

            if (!bankAvailable || banker == null)
            {
                string reasonCode = bankReason != null && bankReason.IndexOf("island-transition", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "BANK_ISLAND_MISMATCH" : "BANK_BALANCE_UNAVAILABLE";
                Block(reasonCode, "no live Banker was resolved for island=" + island + "; reason=" + (bankReason ?? "unavailable"));
                return;
            }
            if (spendableBankCoins <= 0)
            {
                Block("INSUFFICIENT_BANK_FUNDS", "no coins are available above the configured bank reserve");
                return;
            }
            int totalDemand = AutoBankerRules.TotalDeficit(farmerDeficit, workerDeficit, archerDeficit, bakeryDeficit,
                pikeLeftDeficit, pikeRightDeficit, ninjaLeftDeficit, ninjaRightDeficit);
            int toolDemand = AutoBankerRules.TotalDeficit(farmerDeficit, workerDeficit, archerDeficit,
                AutoBankerRules.TotalDeficit(pikeLeftDeficit, pikeRightDeficit, ninjaLeftDeficit, ninjaRightDeficit));
            if (_batchActive) _batchRemainingDeficit = totalDemand;
            Player player = resolvedPlayer;
            Wallet wallet = resolvedWallet;
            if (player == null || wallet == null || !player.hasLocalAuthority)
            {
                Block("NOT_WORLD_AUTHORITY", "the local player or authoritative wallet is unavailable");
                return;
            }
            if (_activeTransactionId != null)
            {
                Block("TRANSACTION_PENDING", "another AutoBanker transaction is still active; no second native Pay was started");
                return;
            }

            int unavailableShopMask = 0;
            string skippedShops = null;
            while (true)
            {
                AutoBankerPurchasePlan plan = AutoBankerRules.SelectNextPriority(
                    farmerDeficit, workerDeficit, archerDeficit, unreservedPeasants, bakeryDeficit,
                    pikeLeftDeficit, pikeRightDeficit, ninjaLeftDeficit, ninjaRightDeficit, unavailableShopMask);
                if (plan.Kind == AutoBankerPurchaseKind.None)
                {
                    if (totalDemand <= 0)
                    {
                        _lastPurchaseBlock = null;
                        _hudBlockingStatus = "TARGETS MET";
                        _hudOperationalStatus = "TARGETS MET";
                        _hudOperationalStatusCritical = false;
                        SetSummary("NextPurchase", "NONE (all targets met)");
                        SetSummary("CanPurchase", "NO (no current demand)");
                        SetSummary("BlockingReason", "NONE (all targets met; Bakery stock is full or absent)");
                        return;
                    }
                    SetSummary("NextPurchase", "NONE (no eligible shop)");
                    if (!string.IsNullOrEmpty(skippedShops))
                    {
                        string blockedBy = ClassifySkippedShopReasons(skippedShops);
                        Block(blockedBy, skippedShops);
                    }
                    else if (!bakerySnapshotKnown && autoRecruitmentEnabled && populationDeficit > 0)
                    {
                        Block("SHOP_UNAVAILABLE", "Bakery recruitment demand is withheld because native Baker/PayableShop binding could not be resolved: " + bakeryReason +
                            (unreservedPeasants <= 0 ? "; tool demand is also waiting for free Peasants" : string.Empty));
                    }
                    else if (unreservedPeasants <= 0 && toolDemand > 0)
                    {
                        bool missingBakery = autoRecruitmentEnabled && smartRecruitmentEnabled && populationDeficit > 0 &&
                            bakerySnapshotKnown && bakerySnapshot.ActiveBakeries == 0;
                        bool fullBakery = autoRecruitmentEnabled && smartRecruitmentEnabled && populationDeficit > 0 &&
                            bakerySnapshotKnown && bakerySnapshot.ActiveBakeries > 0 && bakerySnapshot.AvailableShopSlots <= 0;
                        Block("NO_AVAILABLE_PEASANTS", missingBakery
                            ? "tool demand is held by the configured Peasant reserve; Bakery recruitment also has no active native Baker"
                            : fullBakery
                                ? "tool demand remains, but no Peasants are available after outstanding-tool and reserve accounting; Bakery stock is full"
                                : "tool demand remains, but no Peasants are available after outstanding-tool and reserve accounting");
                    }
                    else if (autoRecruitmentEnabled && smartRecruitmentEnabled && populationDeficit > 0 && bakerySnapshotKnown &&
                        bakerySnapshot.ActiveBakeries > 0 && bakerySnapshot.AvailableShopSlots <= 0)
                    {
                        Block("SHOP_FULL", "all active native Bakeries have no free bread slots while population deficit remains");
                    }
                    else Block("SHOP_UNAVAILABLE", "no eligible native shop can satisfy the current demand");
                    return;
                }

                // Revisit this profession on a later update. A different profession can still buy now.
                unavailableShopMask |= 1 << (int)plan.Kind;
                PayableShop.ShopType shopType = GetShopType(plan.Kind);
                string shopTag = GetNativeShopTag(shopType);
                if (!TryFindNativeShop(shopType, out PayableShop shop, out shopReason))
                {
                    RecordSkippedShop(ref skippedShops, shopTag, shopReason);
                    continue;
                }

                if (!TryGetPlanningShopStock(shop, out int outstandingTools, out int associatedDroppables, out shopReason))
                {
                    RecordSkippedShop(ref skippedShops, shopTag, "STOCK_UNKNOWN: " + shopReason);
                    continue;
                }

                int shopMaxItems, price;
                try
                {
                    shopMaxItems = shop.maxItems;
                    price = shop.Price;
                    if (price <= 0 || shop.Currency != CurrencyType.Coins)
                    {
                        RecordSkippedShop(ref skippedShops, shopTag, "INVALID_SHOP_PRICE");
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    RecordSkippedShop(ref skippedShops, shopTag, "SHOP_QUOTE_FAILED: " + ex.GetType().Name + ": " + ex.Message);
                    continue;
                }

                int shopSlotsAvailable = AutoBankerRules.GetAvailableShopSlots(shopMaxItems, associatedDroppables);
                if (shopSlotsAvailable <= 0)
                {
                    RecordSkippedShop(ref skippedShops, shopTag, shopSlotsAvailable == 0 ? "SHOP_FULL" : "SHOP_STOCK_UNKNOWN");
                    continue;
                }
                if (!AutoBankerRules.TryCalculateBankDebit(bankCoins, reserve, price, out _))
                {
                    RecordSkippedShop(ref skippedShops, shopTag, "PRICE_EXCEEDS_SPENDABLE_BANK (cost=" + price + ")");
                    continue;
                }

                if (!AutoBankerRules.CanStartPurchase(true, _ledger == null || _ledger.HasPending,
                    AutoBankerPersistence.PersistenceReady, !Managers.IsP2Active && NetworkBigBoss.HasWorldAuth,
                    bankCoins, reserve, price))
                {
                    Block("TRANSACTION_PREFLIGHT_FAILED", "live authority or ledger preconditions changed before payment");
                    return;
                }

                int plannedPurchases = plan.Kind == AutoBankerPurchaseKind.Bakery
                    ? AutoBankerRules.GetMaximumBatchBakeryPurchaseCount(shopMaxItems - associatedDroppables,
                        shopMaxItems, associatedDroppables, bankCoins, reserve, price)
                    : AutoBankerRules.GetMaximumBatchPurchaseCount(plan.Deficit,
                        smartRecruitmentEnabled ? unreservedPeasants : eligiblePeasants,
                        smartRecruitmentEnabled ? 0 : allOutstandingTools,
                        shopMaxItems, associatedDroppables, bankCoins, reserve, price);
                int selectedShopInstanceId = SafeInstanceId(shop);
                _hudBlockingStatus = null;
                _hudOperationalStatus = "BUYING " + (plan.Kind == AutoBankerPurchaseKind.Worker ? "BUILDERS" :
                    plan.Kind == AutoBankerPurchaseKind.Farmer ? "FARMERS" :
                    plan.Kind == AutoBankerPurchaseKind.Archer ? "ARCHERS" :
                    plan.Kind == AutoBankerPurchaseKind.PikeLeft || plan.Kind == AutoBankerPurchaseKind.PikeRight ? "PIKEMEN" :
                    plan.Kind == AutoBankerPurchaseKind.NinjaLeft || plan.Kind == AutoBankerPurchaseKind.NinjaRight ? "NINJA" : "RECRUITING" );
                _hudOperationalStatusCritical = false;
                SetSummary("ShopFound", "YES (" + shopTag + ", instanceId=" + selectedShopInstanceId + ")");
                Smoke("SMOKE-015", "PASS", "Selected shop=" + shopTag + "; instanceId=" + selectedShopInstanceId + ".");
                SetSummary("NextPurchase", plan.Kind + " (priority: Farmer > Archer > Specialists > Builder > Bakery recruitment; unreserved Peasants=" + unreservedPeasants +
                    "; free shop slots=" + shopSlotsAvailable + ")");
                Smoke("SMOKE-017", "PASS", "Priority scheduler selected " + plan.Kind + "; demand=" + plan.Deficit +
                    "; free slots=" + shopSlotsAvailable + "; skipped=" + (skippedShops ?? "none") + ".");
                SetSummary("CanPurchase", "YES (preflight; CanPay pending)");

                BeginBatch(kingdomId, sceneHandle, island, day, eligiblePeasants,
                    outstandingScythes, outstandingHammers, outstandingBows,
                    outstandingPikesLeft, outstandingPikesRight, outstandingNinjasLeft, outstandingNinjasRight,
                    farmerDeficit, workerDeficit, archerDeficit, pikeLeftDeficit, pikeRightDeficit,
                    ninjaLeftDeficit, ninjaRightDeficit, bakeryDeficit, totalDemand, bankCoins, spendableBankCoins,
                    plan.Kind, plannedPurchases);

                bool tryAnotherShop;
                using (AutoDeposit.Suspend())
                {
                    _nativePurchaseTransactionActive = true;
                    try
                    {
                        ExecutePurchaseTransaction(banker, wallet, player, shop, shopType, selectedShopInstanceId,
                            sceneHandle, price, bankCoins, reserve, day, outstandingTools, associatedDroppables,
                            eligiblePeasants, onePurchaseTestMode, game, director, island, out tryAnotherShop);
                    }
                    finally { _nativePurchaseTransactionActive = false; }
                }
                if (_purchaseConfirmedThisTick)
                {
                    _nextCheck = Time.unscaledTime + BatchTransactionCooldownSeconds;
                }
                if (!tryAnotherShop) return;
                RecordSkippedShop(ref skippedShops, shopTag, "shop unavailable before Pay");
            }
        }

        private static void RecordSkippedShop(ref string details, string shop, string reason)
        {
            details = (details == null ? "" : details + " | ") + shop + ": " + reason;
        }

        [HideFromIl2Cpp]
        private static string ClassifySkippedShopReasons(string details)
        {
            string value = details ?? string.Empty;
            if (value.IndexOf("PRICE_EXCEEDS_SPENDABLE_BANK", StringComparison.Ordinal) >= 0) return "INSUFFICIENT_BANK_FUNDS";
            if (value.IndexOf("SHOP_BUSY", StringComparison.Ordinal) >= 0) return "SHOP_BUSY";
            if (value.IndexOf("SHOP_FULL", StringComparison.Ordinal) >= 0) return "SHOP_FULL";
            if (value.IndexOf("NO_ELIGIBLE_NATIVE_SHOP", StringComparison.Ordinal) >= 0 ||
                value.IndexOf("SHOP_TAG_TYPE_MISMATCH", StringComparison.Ordinal) >= 0 ||
                value.IndexOf("SHOP_COMPONENT_MISSING", StringComparison.Ordinal) >= 0 ||
                value.IndexOf("BAKERY_BINDING", StringComparison.Ordinal) >= 0) return "SHOP_NOT_FOUND";
            if (value.IndexOf("SHOP_UNDER_CONSTRUCTION", StringComparison.Ordinal) >= 0) return "SHOP_UNDER_CONSTRUCTION";
            return "SHOP_UNAVAILABLE";
        }

        private bool TryLoadLedger(int island, int day, out int spentToday)
        {
            spentToday = 0;
            string campaignKey = AutoBankerPersistence.CurrentCampaignKey;
            if (string.IsNullOrEmpty(campaignKey))
            { Block("PERSISTENCE_CAMPAIGN_UNAVAILABLE", AutoBankerPersistence.ReadinessDiagnostic); return false; }

            if (!string.Equals(_ledgerCampaignKey, campaignKey, StringComparison.Ordinal) || _ledger == null)
            {
                _ledgerCampaignKey = campaignKey;
                AutoBankerLedger loaded;
                string error;
                if (AutoBankerPersistence.TryLoadAutoBankerLedger(out loaded, out error))
                {
                    _ledger = loaded;
                    SmokeInfo("Campaign ledger restored: DayIndex=" + loaded.DayIndex + "; DailySpent=" + loaded.DailySpent +
                        "; PurchasesToday=" + loaded.PurchasesToday + "; Pending=" + loaded.HasPending +
                        "; OnePurchaseCompleted=" + loaded.TestPurchaseCompleted + ".", always: true);
                }
                else if (error == AutoBankerLedgerStore.LedgerNotFound)
                {
                    _ledger = new AutoBankerLedger { DayIndex = day, IslandDays = new System.Collections.Generic.List<AutoBankerIslandDayLedger>() };
                    SmokeInfo("No prior AutoBanker ledger exists; initialized an empty per-island ledger for island=" + island + ", island day=" + day + ".", always: true);
                }
                else
                {
                    _ledger = null;
                    Block(GetPersistenceFailureCode(error), "campaign spending ledger could not be read: " + error);
                    return false;
                }
            }

            if (_ledger == null || !_ledger.IsValid())
            { Block("PERSISTENCE_LEDGER_INVALID", "campaign spending ledger failed in-memory validation; the sidecar was retained unchanged"); return false; }
            if (_ledger.HasPending)
            {
                Smoke("SMOKE-026", "FAIL", "Unresolved persisted transaction=" + _ledger.PendingToken + "; amount=" + _ledger.PendingAmount +
                    "; startingBank=" + _ledger.PendingStartingBalance + "; no retry attempted.", _ledger.PendingToken, true);
                Block("TRANSACTION_PENDING", "an unresolved prior purchase reservation exists; no reconciliation or retry was attempted"); return false;
            }
            if (_ledger.IslandDays.Count == 0 && (_ledger.DailySpent > 0 || _ledger.PurchasesToday > 0))
            {
                Block("LEGACY_LEDGER_UNRECONCILED", "prior campaign ledger contains spending without an island identity; it cannot be safely assigned to an island");
                return false;
            }
            AutoBankerIslandDayLedger islandLedger;
            string islandLedgerError;
            if (!_ledger.TryPeekIslandDay(island, day, out islandLedger, out bool needsIslandUpdate, out islandLedgerError))
            { Block("ISLAND_LEDGER_INVALID", islandLedgerError); return false; }
            // The common 0.5-second planning path only reads this small island ledger. Clone
            // and persist it only when a new island/day entry is actually needed.
            AutoBankerLedger updatedLedger = needsIslandUpdate ? CloneLedger(_ledger) : _ledger;
            bool dailyLedgerUpdated = needsIslandUpdate;
            if (needsIslandUpdate && !updatedLedger.TryGetIslandDay(island, day, out islandLedger, out dailyLedgerUpdated, out islandLedgerError))
            {
                Block("ISLAND_LEDGER_INVALID", islandLedgerError);
                return false;
            }
            spentToday = islandLedger.DailySpent;
            if (dailyLedgerUpdated)
            {
                string saveError;
                if (!AutoBankerPersistence.TrySaveAutoBankerLedger(updatedLedger, out saveError))
                { Block(GetPersistenceFailureCode(saveError), "per-island spending ledger could not be persisted before evaluation: " + saveError); return false; }
                _ledger = updatedLedger;
            }
            Smoke("SMOKE-027", dailyLedgerUpdated ? "PASS" : "SKIP",
                (dailyLedgerUpdated ? "Per-island daily ledger was initialized/reset and persisted" : "Restored per-island ledger state is unchanged") +
                "; island=" + island + "; islandDay=" + day + "; DailySpent=" + islandLedger.DailySpent +
                "; PurchasesToday=" + islandLedger.PurchasesToday + "; campaignOnePurchaseCompleted=" + _ledger.TestPurchaseCompleted + ".");
            return true;
        }

        private static PayableShop.ShopType GetShopType(AutoBankerPurchaseKind kind)
        {
            switch (kind)
            {
                case AutoBankerPurchaseKind.Farmer: return PayableShop.ShopType.Scythe;
                case AutoBankerPurchaseKind.Worker: return PayableShop.ShopType.Hammer;
                case AutoBankerPurchaseKind.Archer: return PayableShop.ShopType.Bow;
                case AutoBankerPurchaseKind.Bakery: return PayableShop.ShopType.ShopArtisan;
                case AutoBankerPurchaseKind.PikeLeft: return PayableShop.ShopType.PikeLeft;
                case AutoBankerPurchaseKind.PikeRight: return PayableShop.ShopType.PikeRight;
                case AutoBankerPurchaseKind.NinjaLeft: return PayableShop.ShopType.NinjaLeft;
                case AutoBankerPurchaseKind.NinjaRight: return PayableShop.ShopType.NinjaRight;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        [HideFromIl2Cpp]
        private bool TryFindNativeShop(PayableShop.ShopType type, out PayableShop selected, out string reason)
        {
            selected = null;
            reason = "NO_ELIGIBLE_NATIVE_SHOP: no eligible native shop is active";
            string nativeTag = GetNativeShopTag(type);
            if (nativeTag == null) { reason = "UNSUPPORTED_SHOP_TYPE: no native tag is defined for " + type; return false; }
            bool bakeryShop = type == PayableShop.ShopType.ShopArtisan;

            Scene activeScene;
            try
            {
                activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                {
                    reason = "INVALID_NATIVE_REFERENCE: component=Scene; method=SceneManager.GetActiveScene; phase=shop-selection; active playable scene is unavailable";
                    return false;
                }
            }
            catch (Exception ex)
            {
                reason = FormatShopSelectionException("SceneManager", "GetActiveScene", 0, ex);
                return false;
            }

            if (!NativeShopRegistry.TryGetShops(PerformanceSubsystem.AutoBanker,
                out System.Collections.Generic.List<PayableShop> shops, out string shopRegistryReason))
            {
                reason = "SHOP_SCAN_FAILED: component=PayableShop; method=NativeShopRegistry.TryGetShops; phase=shop-selection; " + shopRegistryReason;
                return false;
            }

            int matchingNativeCount = 0;
            int availableCount = 0;
            int busyCount = 0;
            int fullCount = 0;
            string bakeryIssue = null;
            PayableShop firstBakeryCandidate = null;
            int firstBakeryCandidateId = 0;
            PayableShop nextBakeryCandidate = null;
            int nextBakeryCandidateId = 0;
            for (int i = 0; i < shops.Count; i++)
            {
                PayableShop shop = null;
                int instanceId = 0;
                string component = "PayableShop";
                string method = "TryCast<PayableShop>";
                try
                {
                    shop = shops[i];
                    if (shop == null) continue;
                    instanceId = SafeInstanceId(shop); // Negative Unity instance IDs are valid identities.
                    GameObject owner = shop.gameObject;
                    if (owner == null || !owner.activeInHierarchy || !shop.isActiveAndEnabled) continue;
                    Scene shopScene = owner.scene;
                    if (!shopScene.IsValid() || !shopScene.isLoaded || shopScene.handle != activeScene.handle) continue;

                    component = "GameObject";
                    method = "CompareTag";
                    if (!bakeryShop && !owner.CompareTag(nativeTag)) continue;

                    if (!NativeShopRegistry.TryGetStableComponents(shop, out Baker baker, out ShopTag tag))
                    {
                        reason = "SHOP_COMPONENT_CACHE_UNAVAILABLE: component=PayableShop; method=NativeShopRegistry.TryGetStableComponents; phase=shop-selection; instanceId=" + instanceId;
                        if (bakeryShop) { bakeryIssue = reason; continue; }
                        return false;
                    }

                    if (!bakeryShop)
                    {
                        component = "ShopTag";
                        method = "NativeShopRegistry.TryGetStableComponents";
                        if (tag == null)
                        {
                            reason = "SHOP_COMPONENT_MISSING: component=ShopTag; method=NativeShopRegistry.TryGetStableComponents; phase=shop-selection; instanceId=" + instanceId;
                            return false;
                        }
                        if (tag.type != type)
                        {
                            reason = "SHOP_TAG_TYPE_MISMATCH: component=ShopTag; method=GetComponent<ShopTag>; phase=shop-selection; instanceId=" +
                                instanceId + "; GameObject tag=" + nativeTag + "; ShopTag.type=" + tag.type + "; expected=" + type;
                            return false;
                        }
                    }
                    else
                    {
                        if (baker == null) continue;
                        if (!BakeryPricePolicy.TryResolveBoundShop(baker, out PayableShop boundShop, out string bindingReason) ||
                            SafeInstanceId(boundShop) != instanceId)
                        {
                            bakeryIssue = "BAKERY_BINDING_INVALID: component=Baker._shop; method=TryResolveBoundShop; phase=shop-selection; instanceId=" +
                                instanceId + "; " + (bindingReason ?? "bound shop identity does not match the candidate PayableShop");
                            continue;
                        }
                    }

                    component = bakeryShop ? "Baker/PayableShop.itemPrefab" : "PayableShop.itemPrefab";
                    method = bakeryShop ? "cached Baker/native bread prefab" : "TryCast<DroppableTool>";
                    bool validProduct = bakeryShop
                        ? baker != null && shop.itemPrefab != null && shop.maxItems > 0
                        : (shop.itemPrefab != null && shop.itemPrefab.TryCast<DroppableTool>() != null && shop.maxItems > 0);
                    if (!validProduct)
                    {
                        reason = "SHOP_INVALID: component=PayableShop; method=TryFindNativeShop; phase=shop-selection; instanceId=" +
                            instanceId + "; native " + (bakeryShop ? "Baker/bread prefab" : "tool prefab") + " or stock capacity is invalid";
                        if (!bakeryShop) return false;
                        continue;
                    }
                    if (bakeryShop && (!BakeryPricePolicy.TrySetBreadPrice(shop, out string breadPriceReason) ||
                        shop.Currency != CurrencyType.Coins || shop.Price != 1))
                    {
                        bakeryIssue = "BAKERY_PRICE_INVALID: " + (breadPriceReason ??
                            (shop.Currency != CurrencyType.Coins ? "native currency is " + shop.Currency : "native bread price is " + shop.Price));
                        reason = bakeryIssue;
                        continue;
                    }

                    component = "PayableShop._workableBuilding";
                    method = "UnderConstruction";
                    WorkableBuilding building = GameAccess.Read<WorkableBuilding>(shop, "_workableBuilding");
                    if (building != null && building.UnderConstruction)
                    {
                        reason = "SHOP_UNDER_CONSTRUCTION: component=PayableShop; method=UnderConstruction; phase=shop-selection; instanceId=" + instanceId;
                        if (!bakeryShop) return false;
                        bakeryIssue = reason;
                        continue;
                    }

                    matchingNativeCount++;
                    component = "PayableShop";
                    method = "HasHumanTransaction";
                    if (HasHumanTransaction(shop))
                    {
                        busyCount++;
                        if (bakeryShop) bakeryIssue = "SHOP_BUSY: native Bakery has a human transaction in progress; instanceId=" + instanceId;
                        continue;
                    }

                    if (bakeryShop)
                    {
                        if (!TryGetPlanningShopStock(shop, out _, out int breadStock, out string stockReason))
                        { reason = "BAKERY_STOCK_UNKNOWN: " + stockReason; continue; }
                        if (AutoBankerRules.GetAvailableShopSlots(shop.maxItems, breadStock) <= 0)
                        {
                            fullCount++;
                            bakeryIssue = "SHOP_FULL: native Bakery bread stock=" + breadStock + "; capacity=" + shop.maxItems;
                            reason = bakeryIssue;
                            continue;
                        }
                    }

                    if (bakeryShop)
                    {
                        if (instanceId == 0)
                        {
                            reason = "SHOP_INVALID: active Bakery has no stable Unity instance ID";
                            continue;
                        }
                        availableCount++;
                        if (firstBakeryCandidate == null || instanceId < firstBakeryCandidateId)
                        {
                            firstBakeryCandidate = shop;
                            firstBakeryCandidateId = instanceId;
                        }
                        if (_hasBakeryShopCursor && instanceId > _lastBakeryShopInstanceId &&
                            (nextBakeryCandidate == null || instanceId < nextBakeryCandidateId))
                        {
                            nextBakeryCandidate = shop;
                            nextBakeryCandidateId = instanceId;
                        }
                    }
                    else
                    {
                        availableCount++;
                        selected = shop;
                    }
                }
                catch (Exception ex)
                {
                    reason = FormatShopSelectionException(component, method, instanceId, ex);
                    if (bakeryShop) { bakeryIssue = reason; continue; }
                    return false;
                }
            }

            if (bakeryShop && availableCount > 0 && firstBakeryCandidate != null)
            {
                selected = nextBakeryCandidate ?? firstBakeryCandidate;
                _lastBakeryShopInstanceId = SafeInstanceId(selected);
                _hasBakeryShopCursor = true;
                return true;
            }
            if (availableCount == 1) return true;
            selected = null;
            reason = availableCount > 1
                ? "SHOP_AMBIGUOUS: multiple active native " + type + " shops are eligible; selection is unsafe"
                : busyCount > 0
                    ? "SHOP_BUSY: matching native " + type + " shop has a human transaction in progress"
                    : bakeryShop && fullCount > 0
                        ? "SHOP_FULL: all active native Bakeries have no free bread slots; fullCount=" + fullCount
                        : bakeryShop && bakeryIssue != null
                            ? bakeryIssue
                            : "NO_ELIGIBLE_NATIVE_SHOP: no active native " + type + " shop in the active scene passed " +
                                (bakeryShop ? "Baker._shop, bread-prefab, and stock-capacity validation" : "tag, ShopTag, tool-prefab, and stock-capacity validation") +
                                "; matchingNativeCount=" + matchingNativeCount;
            if (bakeryIssue != null && reason.IndexOf(bakeryIssue, StringComparison.Ordinal) < 0)
                reason += "; BakeryValidation=" + bakeryIssue;
            return false;
        }

        [HideFromIl2Cpp]
        private static string FormatShopSelectionException(string component, string method, int instanceId, Exception ex)
        {
            string message = ex == null ? "unknown native access failure" : ex.GetType().FullName + ": " + ex.Message;
            string lower = message.ToLowerInvariant();
            string code = lower.Contains("corresponding il2cpp class pointer") ||
                (lower.Contains("class pointer") && (lower.Contains("unregistered") || lower.Contains("does not have")))
                    ? "NATIVE_TYPE_UNREGISTERED"
                    : lower.Contains("missingreference") || lower.Contains("objectdisposed") || lower.Contains("il2cppnull")
                        ? "INVALID_NATIVE_REFERENCE"
                        : "SHOP_COMPONENT_INTEROP_FAILURE";
            return code + ": component=" + component + "; method=" + method + "; phase=shop-selection; instanceId=" + instanceId +
                "; " + message + Environment.NewLine + (ex == null ? "" : ex.StackTrace);
        }
        private static string GetNativeShopTag(PayableShop.ShopType type)
        {
            switch (type)
            {
                case PayableShop.ShopType.Scythe: return "ShopScythe";
                case PayableShop.ShopType.Hammer: return "ShopHammer";
                case PayableShop.ShopType.Bow: return "ShopBow";
                case PayableShop.ShopType.ShopArtisan: return "ShopArtisan";
                case PayableShop.ShopType.PikeLeft: return "ShopPikeLeft";
                case PayableShop.ShopType.PikeRight: return "ShopPikeRight";
                case PayableShop.ShopType.NinjaLeft: return "ShopNinjaLeft";
                case PayableShop.ShopType.NinjaRight: return "ShopNinjaRight";
                default: return null;
            }
        }

        [HideFromIl2Cpp]
        private static string GetRecruitmentStatus(int populationDeficit, bool bakerySnapshotKnown,
            BakeryRecruitmentSnapshot bakery, bool autoRecruitmentEnabled, bool bankAvailable, int spendableBankCoins)
        {
            if (populationDeficit <= 0) return "POPULATION FULL";
            if (!bakerySnapshotKnown) return "UNKNOWN";
            if (bakery.BeggarsEnRoute > 0 || bakery.BeggarsEating > 0) return "RECRUITING";
            if (!bakery.BeggarSourceKnown || !bakery.HasBeggarSource || bakery.RecruitableBakeries <= 0)
                return "NO AVAILABLE CAMP OR BAKERY";
            if (bakery.BreadStock > 0) return "WAITING FOR RECRUITS";
            if (bakery.AvailableShopSlots <= 0) return "NO AVAILABLE CAMP OR BAKERY";
            if (!autoRecruitmentEnabled) return "WAITING FOR RECRUITS";
            if (!bankAvailable || spendableBankCoins <= 0) return "INSUFFICIENT FUNDS";
            return "RECRUITING";
        }

        [HideFromIl2Cpp]
        private bool TryCountBakeryRecruitmentSnapshot(Kingdom kingdom, SmartPopulationSnapshot population,
            bool populationKnown, out BakeryRecruitmentSnapshot snapshot, out string reason)
        {
            snapshot = default(BakeryRecruitmentSnapshot);
            reason = null;
            try
            {
                Scene activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                { reason = "active playable scene is unavailable"; return false; }
                if (!NativeShopRegistry.TryGetShops(PerformanceSubsystem.AutoBanker,
                    out System.Collections.Generic.List<PayableShop> shops, out string registryReason))
                { reason = "native PayableShop registry unavailable: " + registryReason; return false; }
                for (int i = 0; i < shops.Count; i++)
                {
                    PayableShop shop = shops[i];
                    if (shop == null || shop.gameObject == null ||
                        !shop.isActiveAndEnabled || !shop.gameObject.activeInHierarchy) continue;
                    Scene scene = shop.gameObject.scene;
                    if (!scene.IsValid() || !scene.isLoaded || scene.handle != activeScene.handle) continue;
                    Baker baker = shop.GetComponent<Baker>();
                    if (baker == null) continue;
                    if (!BakeryPricePolicy.TryResolveBoundShop(baker, out PayableShop boundShop, out string bindingReason))
                    { reason = "native Baker-to-PayableShop binding is unavailable: " + bindingReason; return false; }
                    if (SafeInstanceId(boundShop) != SafeInstanceId(shop))
                    { reason = "active PayableShop does not match the native Baker._shop reference"; return false; }
                    WorkableBuilding building = GameAccess.Read<WorkableBuilding>(shop, "_workableBuilding");
                    if (building != null && building.UnderConstruction) continue;
                    if (shop.maxItems <= 0)
                    { reason = "an active Bakery has no positive native stock capacity"; return false; }
                    if (!TryGetPlanningShopStock(shop, out int breadCount, out int associatedItems, out string stockReason))
                    { reason = "native Bakery stock is ambiguous: " + stockReason; return false; }
                    int freeSlots = AutoBankerRules.GetAvailableShopSlots(shop.maxItems, associatedItems);
                    if (freeSlots < 0) { reason = "native Bakery capacity or stock is invalid"; return false; }

                    long totalBread = (long)snapshot.BreadStock + breadCount;
                    snapshot.BreadStock = totalBread > int.MaxValue ? int.MaxValue : (int)totalBread;
                    snapshot.ActiveBakeries++;
                    if (baker.maxBeggars > 0)
                    {
                        snapshot.RecruitableBakeries++;
                        if (shop.Currency == CurrencyType.Coins)
                        {
                            long totalSlots = (long)snapshot.AvailableShopSlots + freeSlots;
                            snapshot.AvailableShopSlots = totalSlots > int.MaxValue ? int.MaxValue : (int)totalSlots;
                        }
                    }
                }

                if (!SmartRecruitmentPopulation.TryGetBakeryRecruitmentPipeline(snapshot.BreadStock,
                    populationKnown ? population.BeggarsEnRoute : 0,
                    populationKnown ? population.BeggarsEating : 0,
                    out snapshot.UnassignedBread, out snapshot.RecruitmentPipeline))
                { reason = "island-wide native bread stock does not reconcile with Beggars already assigned to Bakeries"; return false; }
                snapshot.BeggarsEnRoute = populationKnown ? population.BeggarsEnRoute : 0;
                snapshot.BeggarsEating = populationKnown ? population.BeggarsEating : 0;
                if (populationKnown)
                {
                    bool hasBeggarSource;
                    string sourceReason;
                    if (!SmartRecruitmentPopulation.TryHasBeggarSource(kingdom, population,
                        out hasBeggarSource, out sourceReason))
                    { reason = sourceReason; return false; }
                    snapshot.BeggarSourceKnown = true;
                    snapshot.HasBeggarSource = hasBeggarSource;
                }
                return true;
            }
            catch (Exception ex)
            {
                reason = ex.GetType().FullName + ": " + ex.Message;
                return false;
            }
        }

        [HideFromIl2Cpp]
        private void ExecutePurchaseTransaction(Banker banker, Wallet wallet, Player player, PayableShop shop,
            PayableShop.ShopType shopType, int selectedShopInstanceId, int selectedShopSceneHandle,
            int price, int bankBefore, int reserve,
            int day, int outstandingToolsBefore, int associatedDroppablesBefore,
            int eligiblePeasants, bool onePurchaseTestMode, Game game, Director director, int island, out bool tryAnotherShop)
        {
            tryAnotherShop = false;
            if (_ledger == null || _ledger.HasPending ||
                AutoBankerRules.IsOnePurchaseTestBlocked(onePurchaseTestMode, _ledger.TestPurchaseCompleted))
            { Block("purchase ledger is unavailable, a transaction is pending, or the enabled one-purchase test latch is consumed"); return; }

            string preflightComponent = "Game/Director";
            string preflightMethod = "native state revalidation";
            float transactionTime = float.NaN;
            try
            {
                if (game == null || !game.InPlayableState || game.currentLand != island)
                { Block("BANK_ISLAND_MISMATCH", "current island changed before transaction start; expected=" + island); return; }
                preflightComponent = "Director";
                preflightMethod = "CurrentIslandDays/currentTime/IsDaytime/IsTimePaused";
                if (director == null || director.CurrentIslandDays != day)
                { Block("GAME_DAY_UNAVAILABLE", "native island-local day changed before transaction start; expected=" + day); return; }
                transactionTime = director.currentTime;
                bool transactionDaytime = director.IsDaytime;
                if (!AutoBankerRules.IsWithinWorkingHours(transactionTime, transactionDaytime) ||
                    director.IsTimePaused || Time.timeScale <= 0f || Menu.IsMenuShown)
                { Block("OUTSIDE_WORKING_HOURS", "native daytime/work window ended before transaction start; time=" + transactionTime + "; IsDaytime=" + transactionDaytime); return; }
                preflightComponent = "Banker";
                preflightMethod = "isActiveAndEnabled/gameObject/_stashedCoins";
                if (banker == null || !banker.isActiveAndEnabled || banker.gameObject == null || !banker.gameObject.activeInHierarchy)
                { Block("BANK_BALANCE_UNAVAILABLE", "resolved live Banker component became inactive before transaction start"); return; }
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankBefore)
                { Block("BANK_BALANCE_CHANGED", "live bank changed between preflight and transaction; expected=" + bankBefore + "; actual=" + GameAccess.Read<int>(banker, "_stashedCoins")); return; }
                preflightComponent = "PayableShop";
                preflightMethod = "isActiveAndEnabled/gameObject/scene/GetInstanceID";
                if (shop == null || shop.gameObject == null)
                { tryAnotherShop = true; return; }
                if (!shop.isActiveAndEnabled || !shop.gameObject.activeInHierarchy)
                { tryAnotherShop = true; return; }
                if (HasHumanTransaction(shop))
                { tryAnotherShop = true; return; }
                preflightComponent = "SceneManager/PayableShop";
                preflightMethod = "GetActiveScene/Scene.handle";
                Scene transactionScene = SceneManager.GetActiveScene();
                if (!transactionScene.IsValid() || !transactionScene.isLoaded || transactionScene.handle != selectedShopSceneHandle ||
                    !AutoBankerRules.IsSameNativeShopIdentity(selectedShopInstanceId, SafeInstanceId(shop),
                        selectedShopSceneHandle, shop.gameObject.scene.handle))
                { Block("SHOP_IDENTITY_CHANGED", "selected PayableShop identity or active scene changed before transaction start; expected instance=" +
                    selectedShopInstanceId + ", scene=" + selectedShopSceneHandle + "; actual instance=" + SafeInstanceId(shop) +
                    ", scene=" + shop.gameObject.scene.handle + ", activeScene=" + (transactionScene.IsValid() ? transactionScene.handle.ToString() : "invalid")); return; }
                preflightMethod = "Price/Currency/maxItems";
                if (shop.Price != price || shop.Currency != CurrencyType.Coins ||
                    AutoBankerRules.GetAvailableShopSlots(shop.maxItems, associatedDroppablesBefore) <= 0)
                { tryAnotherShop = true; return; }
            }
            catch (Exception ex)
            {
                SmokeError("component=" + preflightComponent + "; method=" + preflightMethod + "; phase=transaction-preflight", ex, _activeTransactionId);
                Block("TRANSACTION_PREFLIGHT_FAILED", "component=" + preflightComponent + "; method=" + preflightMethod +
                    "; phase=transaction-preflight; native state changed or became inaccessible: " + ex.GetType().Name + ": " + ex.Message);
                return;
            }

            int bankAfter;
            if (!AutoBankerRules.TryCalculateBankDebit(bankBefore, reserve, price, out bankAfter))
            { Block("live Banker balance cannot cover the full native price while preserving the configured reserve"); return; }

            int walletCoinsBefore;
            int walletGemsBefore;
            int walletTotalBefore;
            int walletCapacity;
            try
            {
                if (Wallet.InfiniteMoney)
                { Block("Wallet.InfiniteMoney is active; purchase test is suspended"); return; }
                walletCoinsBefore = wallet.Coins;
                walletGemsBefore = wallet.Gems;
                walletTotalBefore = wallet.TotalCurrency;
                walletCapacity = wallet.TotalCapacity;
            }
            catch (Exception ex)
            {
                SmokeError("component=Wallet; method=Coins/Gems/TotalCurrency/TotalCapacity; phase=transaction-preflight", ex, _activeTransactionId);
                Block("INVALID_NATIVE_REFERENCE", "component=Wallet; method=Coins/Gems/TotalCurrency/TotalCapacity; phase=transaction-preflight; " + ex.GetType().Name + ": " + ex.Message);
                return;
            }

            if (walletCoinsBefore < 0 || walletGemsBefore < 0 || walletTotalBefore < 0)
            { Block("Player Wallet reported a negative balance"); return; }
            if (!AutoBankerRules.CanTemporarilyCreditWallet(walletTotalBefore, walletCapacity, price))
            { tryAnotherShop = true; return; }

            AutoBankerLedger priorLedger = CloneLedger(_ledger);
            if (_ledger.DayIndex != day)
            {
                _ledger.DayIndex = day;
                _ledger.DailySpent = 0;
                _ledger.PurchasesToday = 0;
            }
            Vector3 shopPosition;
            try { shopPosition = shop.transform.position; }
            catch (Exception ex)
            {
                _ledger = priorLedger;
                SmokeError("component=PayableShop; method=Transform.position; phase=transaction-reservation", ex, _activeTransactionId);
                Block("INVALID_NATIVE_REFERENCE", "component=PayableShop; method=Transform.position; phase=transaction-reservation; " + ex.GetType().Name + ": " + ex.Message);
                return;
            }

            _ledger.PendingToken = Guid.NewGuid().ToString("N");
            _activeTransactionId = _ledger.PendingToken;
            _ledger.PendingDay = day;
            _ledger.PendingAmount = price;
            _ledger.PendingStartingBalance = bankBefore;
            _ledger.PendingStartingPlayerCoins = walletCoinsBefore;
            _ledger.PendingStartingStock = outstandingToolsBefore;
            _ledger.PendingShopType = (int)shopType;
            _ledger.PendingShopPositionX = shopPosition.x;
            _ledger.PendingIslandIndex = island;
            AutoBankerLedger pendingLedger = CloneLedger(_ledger);
            string persistError;
            if (!AutoBankerPersistence.TrySaveAutoBankerLedger(_ledger, out persistError))
            {
                _ledger = priorLedger;
                _activeTransactionId = null;
                Block(GetPersistenceFailureCode(persistError), "transaction reservation was rejected before payment; no native Pay call or currency mutation occurred: " + persistError);
                return;
            }
            SetSummary("LastTransaction", _activeTransactionId + " (started; " + shopType + ")");
            Smoke("SMOKE-019", "PASS", "Transaction reservation persisted; tool=" + shopType + "; price=" + price +
                "; BankBefore=" + bankBefore + "; WalletCoinsBefore=" + walletCoinsBefore +
                "; associatedDroppablesBefore=" + associatedDroppablesBefore + ".", _activeTransactionId, true);

            Player priorInteractingPlayer;
            try { priorInteractingPlayer = shop.interactingPlayer; }
            catch { priorInteractingPlayer = null; }

            bool paymentCallIssued = false;
            bool callbackAttached = false;
#if BETTERKINGDOM_MACOS
            Action<Droppable> nativeHandler = null;
#else
            Il2CppSystem.Action<Droppable> nativeHandler = null;
#endif
            Action<Droppable> managedHandler = null;
            PurchaseObservation observation = new PurchaseObservation();
            _activePurchaseObservation = observation;
            string paymentComponent = "Banker";
            string paymentMethod = "_stashedCoins";
            string paymentPhase = "bank-debit";

            try
            {
                paymentComponent = "Banker";
                paymentMethod = "_stashedCoins setter/readback";
                paymentPhase = "bank-debit";
                GameAccess.Write<int>(banker, "_stashedCoins", bankAfter);
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankAfter)
                    throw new InvalidOperationException("Banker balance setter did not retain the reserved debit");
                Smoke("SMOKE-020", "PASS", "Bank debit written and read back; Bank=" + bankBefore + "->" + GameAccess.Read<int>(banker, "_stashedCoins") +
                    "; amount=" + price + ".", _activeTransactionId, true);

                paymentComponent = "Wallet";
                paymentMethod = "AddCurrency(Coins, price)";
                paymentPhase = "temporary-bank-funding";
                wallet.AddCurrency(CurrencyType.Coins, price);
                if (!AutoBankerRules.IsExactWalletSnapshot(wallet.Coins, wallet.Gems, wallet.TotalCurrency,
                    checked(walletCoinsBefore + price), walletGemsBefore, checked(walletTotalBefore + price)))
                    throw new InvalidOperationException("temporary Wallet credit did not match the exact requested amount");
                Smoke("SMOKE-021", "PASS", "Temporary Wallet bridge added " + price + " coins; WalletCoins=" + walletCoinsBefore + "->" + wallet.Coins +
                    "; Gems=" + wallet.Gems + "; Total=" + wallet.TotalCurrency + ".", _activeTransactionId, true);

                paymentComponent = "PayableShop";
                paymentMethod = "interactingPlayer/CanPay(Player)";
                paymentPhase = "native-payment-preflight";
                shop.interactingPlayer = player;
                bool canPay = shop.CanPay(player);
                Smoke("SMOKE-018", canPay ? "PASS" : "FAIL", "PayableShop.CanPay(Player) returned " + canPay +
                    "; shop=" + shopType + "; price=" + price + ".", _activeTransactionId, true);
                if (!canPay)
                {
                    tryAnotherShop = RollbackBeforePay(banker, wallet, bankBefore, bankAfter, walletCoinsBefore,
                        walletGemsBefore, walletTotalBefore, pendingLedger,
                        "CanPay rejected the funded transaction");
                    return;
                }

                paymentComponent = "Wallet";
                paymentMethod = "RemoveCurrency(Coins, price)";
                paymentPhase = "native-payment-debit";
                wallet.RemoveCurrency(CurrencyType.Coins, price);
                if (!AutoBankerRules.IsExactWalletSnapshot(wallet.Coins, wallet.Gems, wallet.TotalCurrency,
                    walletCoinsBefore, walletGemsBefore, walletTotalBefore))
                    throw new InvalidOperationException("native Wallet debit did not return to the exact pre-transaction snapshot");
                Smoke("SMOKE-021", "PASS", "Wallet bridge debit completed before Pay; exact pre-transaction snapshot restored; Coins=" +
                    wallet.Coins + "; Gems=" + wallet.Gems + "; Total=" + wallet.TotalCurrency + ".", _activeTransactionId, true);

                paymentComponent = "Il2CppInterop.Runtime.DelegateSupport";
                paymentMethod = "ConvertDelegate<Action<Droppable>>";
                paymentPhase = "purchase-observer-setup";
                managedHandler = (Action<Droppable>)OnNativePurchaseItemBought;
#if BETTERKINGDOM_MACOS
                nativeHandler = managedHandler;
#else
                nativeHandler = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Droppable>>(managedHandler);
#endif
                if (nativeHandler == null)
                    throw new InvalidOperationException("native OnItemBought observer conversion returned null");
                paymentComponent = "PayableShop";
                paymentMethod = "add_OnItemBought";
                paymentPhase = "purchase-observer-setup";
#if BETTERKINGDOM_MACOS
                shop.OnItemBought += nativeHandler;
#else
                shop.add_OnItemBought(nativeHandler);
#endif
                callbackAttached = true;

                // This is the sequence present in InstantBuy IL: set interactingPlayer,
                // CanPay(Player), Wallet.RemoveCurrency(Coins, price), then Pay(). The
                // Wallet was temporarily credited from the Bank and is at its original
                // balance before PayableShop.Pay is invoked.
                paymentComponent = "PayableShop";
                paymentMethod = "active state/GetInstanceID/Scene.handle";
                paymentPhase = "pre-Pay-identity-check";
                if (shop == null || shop.gameObject == null)
                    throw new InvalidOperationException("INVALID_NATIVE_REFERENCE: selected PayableShop was destroyed immediately before Pay");
                if (!shop.isActiveAndEnabled || !shop.gameObject.activeInHierarchy ||
                    !AutoBankerRules.IsSameNativeShopIdentity(selectedShopInstanceId, SafeInstanceId(shop),
                        selectedShopSceneHandle, shop.gameObject.scene.handle))
                    throw new InvalidOperationException("SHOP_IDENTITY_CHANGED: selected PayableShop became inactive or changed identity immediately before Pay");
                paymentCallIssued = true;
                paymentMethod = "Pay";
                paymentPhase = "native-Pay-call";
                Smoke("SMOKE-022", "PASS", "Invoking native PayableShop.Pay() exactly once.", _activeTransactionId, true);
                try { shop.Pay(); }
                finally
                {
                    // Pay can create an item even when a later native callback throws.
                    _planningStockFrame = -1;
                }

                paymentComponent = "Wallet";
                paymentMethod = "RestoreWalletSnapshot";
                paymentPhase = "post-Pay-reconciliation";
                bool walletRestored = RestoreWalletSnapshot(wallet, walletCoinsBefore, walletGemsBefore, walletTotalBefore);
                Smoke("SMOKE-025", walletRestored ? "PASS" : "FAIL", "Post-Pay Wallet snapshot " +
                    (walletRestored ? "matches" : "does not match") + " Coins=" + wallet.Coins + "; Gems=" + wallet.Gems +
                    "; Total=" + wallet.TotalCurrency + "; expected Coins=" + walletCoinsBefore + "; expected Gems=" + walletGemsBefore +
                    "; expected Total=" + walletTotalBefore + ".", _activeTransactionId, true);
                paymentComponent = "Banker";
                paymentMethod = "_stashedCoins readback";
                paymentPhase = "post-Pay-reconciliation";
                bool bankDebitedExactly = GameAccess.Read<int>(banker, "_stashedCoins") == bankAfter;
                Smoke("SMOKE-020", bankDebitedExactly ? "PASS" : "FAIL", "Post-Pay Banker balance=" + GameAccess.Read<int>(banker, "_stashedCoins") +
                    "; expected reserved balance=" + bankAfter + "; original=" + bankBefore + "; price=" + price + ".", _activeTransactionId, true);
                int createdProductCount = -1;
                int associatedDroppablesAfter = -1;
                paymentComponent = "Droppable";
                paymentMethod = "TryCountShopProductsForShop";
                paymentPhase = "post-Pay-product-reconciliation";
                bool stockReconciled = TryCountShopProductsForShop(shop, out createdProductCount, out associatedDroppablesAfter, out observation.CallbackError);
                bool authenticProduct = false;
                if (observation.CallbackCount == 1)
                {
                    paymentComponent = "Droppable";
                    paymentMethod = "IsAuthenticShopProduct";
                    authenticProduct = IsAuthenticShopProduct(shop, observation.Item, out observation.CallbackError);
                    Smoke("SMOKE-024", authenticProduct ? "PASS" : "FAIL", authenticProduct
                        ? "OnItemBought item matches the selected native shop product and is active/unpicked; InstanceId=" + GetItemInstanceId(observation.Item) + "; Type=" + observation.Item.GetType().FullName + "."
                        : "Generated item validation failed: " + observation.CallbackError, _activeTransactionId, true);
                }
                else if (observation.CallbackCount > 1)
                    Smoke("SMOKE-024", "FAIL", "More than one OnItemBought item was reported for one transaction; callbackCount=" +
                        observation.CallbackCount + "; item identity is ambiguous.", _activeTransactionId, true);
                bool exactlyOneNewProduct = stockReconciled &&
                    AutoBankerRules.IsSingleStockItemDelta(outstandingToolsBefore, createdProductCount,
                        associatedDroppablesBefore, associatedDroppablesAfter);
                Smoke("SMOKE-026", exactlyOneNewProduct && authenticProduct &&
                    bankDebitedExactly && walletRestored ? "PASS" : "FAIL",
                    "reconcile: callbacks=" + observation.CallbackCount + "; productsBefore=" + outstandingToolsBefore +
                    "; productsAfter=" + (stockReconciled ? createdProductCount.ToString() : "UNKNOWN") +
                    "; associatedBefore=" + associatedDroppablesBefore + "; associatedAfter=" +
                    (stockReconciled ? associatedDroppablesAfter.ToString() : "UNKNOWN") + "; exactlyOneNewProduct=" + exactlyOneNewProduct +
                    "; bankExact=" + bankDebitedExactly +
                    "; walletRestored=" + walletRestored + ".", _activeTransactionId, true);
                if (AutoBankerRules.IsConfirmedSingleShopPurchase(observation.CallbackCount, authenticProduct,
                    outstandingToolsBefore, createdProductCount, associatedDroppablesBefore, associatedDroppablesAfter,
                    GetItemInstanceId(observation.Item), bankDebitedExactly, walletRestored))
                {
                    SetSummary("Bank", GameAccess.Read<int>(banker, "_stashedCoins"));
                    SetSummary("PlayerWallet", "Coins=" + wallet.Coins + "; Gems=" + wallet.Gems +
                        "; Total=" + wallet.TotalCurrency + "; Capacity=" + wallet.TotalCapacity);
                    CommitConfirmedPurchase(price, day, pendingLedger, GameAccess.Read<int>(banker, "_stashedCoins"), wallet.Coins,
                        wallet.Gems, wallet.TotalCurrency, shopType, selectedShopInstanceId, transactionTime,
                        outstandingToolsBefore, createdProductCount, associatedDroppablesBefore,
                        associatedDroppablesAfter, eligiblePeasants, reserve, onePurchaseTestMode);
                    return;
                }

                string reason = observation.CallbackCount == 0
                    ? "native Pay returned without a synchronous OnItemBought item confirmation"
                    : observation.CallbackCount > 1
                        ? "native OnItemBought fired more than once for one Pay call"
                        : observation.CallbackError ?? (!stockReconciled
                            ? "native shop stock could not be reconciled after Pay"
                            : !exactlyOneNewProduct
                                ? "native Pay did not add exactly one unclaimed product and one associated Droppable to the selected shop"
                                : "OnItemBought did not return one valid native shop product");
                if (!walletRestored) reason += "; Player Wallet could not be restored to its exact snapshot";
                if (!bankDebitedExactly) reason += "; live Banker balance diverged from the reserved debit";
                SmokeError("ambiguous native Pay result: " + reason, null, _activeTransactionId);
                BlockAmbiguousPurchase(reason, pendingLedger);
            }
            catch (Exception ex)
            {
                string failedComponent = paymentComponent;
                string failedMethod = paymentMethod;
                string failedPhase = paymentPhase;
                if (!paymentCallIssued)
                {
                    SmokeError("component=" + failedComponent + "; method=" + failedMethod + "; phase=" + failedPhase +
                        "; exception before native Pay was invoked", ex, _activeTransactionId);
                    RollbackBeforePay(banker, wallet, bankBefore, bankAfter, walletCoinsBefore,
                        walletGemsBefore, walletTotalBefore, pendingLedger,
                        "component=" + failedComponent + "; method=" + failedMethod + "; phase=" + failedPhase +
                        "; pre-payment failure " + ex.GetType().Name + ": " + ex.Message);
                }
                else
                {
                    SmokeError("component=" + failedComponent + "; method=" + failedMethod + "; phase=" + failedPhase +
                        "; native payment exception after Pay call was issued", ex, _activeTransactionId);
                    paymentComponent = "Wallet";
                    paymentMethod = "RestoreWalletSnapshot";
                    paymentPhase = "ambiguous-post-Pay-recovery";
                    bool walletRestored = RestoreWalletSnapshot(wallet, walletCoinsBefore, walletGemsBefore, walletTotalBefore);
                    Smoke("SMOKE-025", walletRestored ? "PASS" : "FAIL", "Wallet restore after Pay exception; Coins=" + SafeWalletCoins(wallet) +
                        "; expected=" + walletCoinsBefore + ".", _activeTransactionId, true);
                    Smoke("SMOKE-028", "FAIL", "PAYMENT_FAILED: native Pay was issued, then threw " + ex.GetType().Name + ": " + ex.Message, _activeTransactionId, true);
                    BlockAmbiguousPurchase("Pay was issued, then threw " + ex.GetType().Name + ": " + ex.Message +
                        (walletRestored ? "; Player Wallet snapshot restored" : "; Player Wallet snapshot restoration failed"),
                        pendingLedger, "NATIVE_PAYMENT_EXCEPTION");
                }
            }
            finally
            {
                if (callbackAttached)
                {
#if BETTERKINGDOM_MACOS
                    try { shop.OnItemBought -= nativeHandler; }
#else
                    try { shop.remove_OnItemBought(nativeHandler); }
#endif
                    catch (Exception ex) { LogWarning("one-shot OnItemBought observer cleanup failed: " + ex.GetType().Name); }
                }
                _activePurchaseObservation = null;
                try
                {
                    if (shop != null && shop.interactingPlayer == player)
                        shop.interactingPlayer = priorInteractingPlayer;
                }
                    catch (Exception ex)
                    {
                        tryAnotherShop = false;
                        LogWarning("native shop interactingPlayer cleanup failed: " + ex.GetType().Name);
                    }
                _activeTransactionId = null;
            }
        }

        [HideFromIl2Cpp]
        private void OnNativePurchaseItemBought(Droppable item)
        {
            PurchaseObservation observation = _activePurchaseObservation;
            if (observation == null) return;
            observation.CallbackCount++;
            if (observation.CallbackCount == 1) observation.Item = item;
            Smoke("SMOKE-023", "PASS", "Native OnItemBought callback received; callbackCount=" + observation.CallbackCount +
                "; objectId=" + GetItemInstanceId(item) + "; runtimeType=" + SafeTypeName(item) + ".", _activeTransactionId, true);
        }

        [HideFromIl2Cpp]
        private static bool IsAuthenticShopProduct(PayableShop shop, Droppable item, out string reason)
        {
            reason = null;
            if (shop == null || item == null || item.gameObject == null)
            { reason = "OnItemBought returned a null shop product"; return false; }
            Droppable prefab = shop.itemPrefab;
            if (prefab == null)
            { reason = "selected native shop has no product prefab"; return false; }
            try
            {
                bool bakery = shop.GetComponent<Baker>() != null;
                bool itemIsTool = item.TryCast<DroppableTool>() != null;
                bool prefabIsTool = prefab.TryCast<DroppableTool>() != null;
                if (item.GetType() != prefab.GetType() || itemIsTool != prefabIsTool || (bakery && itemIsTool))
                { reason = "OnItemBought product type does not match the selected native shop prefab"; return false; }
                if (item.parentShopRef != shop)
                { reason = "OnItemBought product is not linked to the selected native shop"; return false; }
                if (item.pickedUp || !item.gameObject.activeInHierarchy)
                { reason = "OnItemBought product is not active and awaiting native pickup"; return false; }
                if (item.GetInstanceID() == 0)
                { reason = "OnItemBought product has an invalid zero Unity instance ID"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                reason = "INVALID_NATIVE_REFERENCE: component=Droppable; method=IsAuthenticShopProduct; phase=product-validation; " +
                    ex.GetType().FullName + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                return false;
            }
        }

        [HideFromIl2Cpp]
        private bool TryCountUnclaimedNativeTools(out int scythes, out int hammers, out int bows,
            out int pikesLeft, out int pikesRight, out int ninjasLeft, out int ninjasRight,
            out int totalTools, out string reason)
        {
            scythes = 0;
            hammers = 0;
            bows = 0;
            pikesLeft = 0;
            pikesRight = 0;
            ninjasLeft = 0;
            ninjasRight = 0;
            totalTools = 0;
            reason = null;
            _planningStockFrame = -1;
            var planningStock = _planningStock ??
                (_planningStock = new System.Collections.Generic.Dictionary<int, PlanningShopStock>());
            planningStock.Clear();
            try
            {
                if (!NativeShopRegistry.TryGetShops(PerformanceSubsystem.AutoBanker,
                    out System.Collections.Generic.List<PayableShop> shops, out string registryReason))
                { reason = "native PayableShop registry unavailable while reconciling stock: " + registryReason; return false; }

                for (int i = 0; i < shops.Count; i++)
                {
                    PayableShop owner = shops[i];
                    if (owner == null || owner.gameObject == null || !owner.gameObject.activeInHierarchy) continue;
                    string ownerTag = owner.gameObject.tag;
                    bool bakery = NativeShopRegistry.TryGetStableComponents(owner, out Baker baker, out ShopTag tag) && baker != null;
                    if (ownerTag != "ShopScythe" && ownerTag != "ShopHammer" && ownerTag != "ShopBow" &&
                        ownerTag != "ShopPikeLeft" && ownerTag != "ShopPikeRight" &&
                        ownerTag != "ShopNinjaLeft" && ownerTag != "ShopNinjaRight" && !bakery) continue;
                    int ownerId = owner.GetInstanceID();
                    if (ownerId == 0)
                    { reason = "PENDING_TOOLS_UNKNOWN: a native target shop has zero Unity instance ID"; return false; }
                    Droppable prefab = owner.itemPrefab;
                    if (prefab == null)
                    { reason = "PENDING_TOOLS_UNKNOWN: native target shop has no item prefab; instanceId=" + ownerId; return false; }
                    bool prefabIsTool = prefab.TryCast<DroppableTool>() != null;
                    planningStock.TryGetValue(ownerId, out PlanningShopStock stock);
                    stock.IsBakery |= bakery;
                    int toolProducts, bakeryProducts;
                    if (!TryCountLiveShopProducts(owner, bakery, prefab, out toolProducts, out bakeryProducts, out string productReason))
                    {
                        reason = "PENDING_PRODUCTS_UNKNOWN: instanceId=" + ownerId + "; " + productReason;
                        return false;
                    }
                    int count = owner.GetItemCount();
                    if (count < 0)
                    {
                        reason = "PENDING_TOOLS_UNKNOWN: native PayableShop.GetItemCount returned a negative stock count; instanceId=" + ownerId;
                        return false;
                    }
                    if (bakery)
                    {
                        if (prefabIsTool)
                        {
                            stock.AmbiguousItemIdentity = true;
                            planningStock[ownerId] = stock;
                            reason = "PENDING_PRODUCTS_UNKNOWN: native Bakery item prefab is a DroppableTool; instanceId=" + ownerId;
                            return false;
                        }
                        stock.BakeryBreads = bakeryProducts;
                        stock.AssociatedDroppables = count;
                        planningStock[ownerId] = stock;
                        continue;
                    }
                    if (!prefabIsTool)
                    {
                        reason = "PENDING_TOOLS_UNKNOWN: tagged native tool shop has a non-tool prefab; tag=" + ownerTag + "; instanceId=" + ownerId;
                        return false;
                    }
                    if (tag == null)
                    { reason = "NATIVE_SHOP_TAG_MISSING: a pending native tool owner has GameObject tag=" + ownerTag; return false; }
                    if (ownerTag == "ShopScythe" && tag.type != PayableShop.ShopType.Scythe ||
                        ownerTag == "ShopHammer" && tag.type != PayableShop.ShopType.Hammer ||
                        ownerTag == "ShopBow" && tag.type != PayableShop.ShopType.Bow ||
                        ownerTag == "ShopPikeLeft" && tag.type != PayableShop.ShopType.PikeLeft ||
                        ownerTag == "ShopPikeRight" && tag.type != PayableShop.ShopType.PikeRight ||
                        ownerTag == "ShopNinjaLeft" && tag.type != PayableShop.ShopType.NinjaLeft ||
                        ownerTag == "ShopNinjaRight" && tag.type != PayableShop.ShopType.NinjaRight)
                    { reason = "NATIVE_SHOP_TAG_MISMATCH: pending tool owner tag=" + ownerTag + "; ShopTag.type=" + tag.type; return false; }

                    stock.UnclaimedTools = toolProducts;
                    stock.AssociatedDroppables = count;
                    planningStock[ownerId] = stock;
                    totalTools = checked(totalTools + toolProducts);
                    if (tag.type == PayableShop.ShopType.Scythe) scythes = checked(scythes + toolProducts);
                    else if (tag.type == PayableShop.ShopType.Hammer) hammers = checked(hammers + toolProducts);
                    else if (tag.type == PayableShop.ShopType.Bow) bows = checked(bows + toolProducts);
                    else if (tag.type == PayableShop.ShopType.PikeLeft) pikesLeft = checked(pikesLeft + toolProducts);
                    else if (tag.type == PayableShop.ShopType.PikeRight) pikesRight = checked(pikesRight + toolProducts);
                    else if (tag.type == PayableShop.ShopType.NinjaLeft) ninjasLeft = checked(ninjasLeft + toolProducts);
                    else if (tag.type == PayableShop.ShopType.NinjaRight) ninjasRight = checked(ninjasRight + toolProducts);
                }
                _planningStockFrame = Time.frameCount;
                return true;
            }
            catch (Exception ex)
            {
                scythes = hammers = bows = pikesLeft = pikesRight = ninjasLeft = ninjasRight = totalTools = 0;
                reason = "PENDING_TOOLS_UNKNOWN: component=PayableShop; method=GetItemCount/TryCountUnclaimedNativeTools; phase=tool-stock; " +
                    ex.GetType().FullName + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                return false;
            }
        }

        [HideFromIl2Cpp]
        private bool TryGetPlanningShopStock(PayableShop shop, out int count, out int associatedDroppables, out string reason)
        {
            count = 0;
            associatedDroppables = 0;
            reason = null;
            if (_planningStockFrame != Time.frameCount || _planningStock == null)
            {
                reason = "the current frame's native stock snapshot is unavailable";
                return false;
            }

            int shopId = SafeInstanceId(shop);
            if (shopId == 0)
            {
                reason = "selected native shop has no valid Unity instance ID";
                return false;
            }

            if (_planningStock.TryGetValue(shopId, out PlanningShopStock stock))
            {
                if (stock.AmbiguousItemIdentity)
                {
                    reason = "selected native shop has an active Droppable with zero Unity instance ID";
                    return false;
                }
                count = stock.IsBakery ? stock.BakeryBreads : stock.UnclaimedTools;
                associatedDroppables = stock.AssociatedDroppables;
            }
            return true;
        }

        [HideFromIl2Cpp]
        private bool TryCountShopProductsForShop(PayableShop shop, out int count, out int associatedDroppables, out string reason)
        {
            count = 0;
            associatedDroppables = 0;
            reason = null;
            if (shop == null)
            { reason = "selected PayableShop is unavailable"; return false; }
            try
            {
                Droppable prefab = shop.itemPrefab;
                if (prefab == null) { reason = "selected native shop has no product prefab"; return false; }
                if (!NativeShopRegistry.TryGetStableComponents(shop, out Baker baker, out _))
                { reason = "selected native shop components could not be resolved from the stable shop cache"; return false; }
                bool bakery = baker != null;
                bool prefabIsTool = prefab.TryCast<DroppableTool>() != null;
                if (bakery == prefabIsTool)
                { reason = "selected native shop prefab type does not match its Bakery/tool role"; return false; }

                int toolProducts, bakeryProducts;
                if (!TryCountLiveShopProducts(shop, bakery, prefab, out toolProducts, out bakeryProducts, out reason))
                    return false;
                int nativeStock = shop.GetItemCount();
                if (nativeStock < 0)
                { reason = "native PayableShop.GetItemCount returned a negative stock count"; return false; }
                count = bakery ? bakeryProducts : toolProducts;
                associatedDroppables = nativeStock;
                return true;
            }
            catch (Exception ex)
            {
                count = 0;
                associatedDroppables = 0;
                reason = "PENDING_PRODUCTS_UNKNOWN: component=PayableShop; method=GetItemCount/TryCountShopProductsForShop; phase=product-stock; " +
                    ex.GetType().FullName + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static bool TryCountLiveShopProducts(PayableShop shop, bool bakery, Droppable prefab,
            out int tools, out int breads, out string reason)
        {
            tools = 0;
            breads = 0;
            reason = null;
            if (Plugin.EnableNativeShopProductRegistry == null || Plugin.EnableNativeShopProductRegistry.Value)
                return NativeShopProductRegistry.TryGetCounts(shop, bakery, prefab, out tools, out breads, out reason);

            try
            {
                var items = UnityObjectScanCache.FindObjects<Droppable>(PerformanceSubsystem.AutoBanker);
                if (items == null) { reason = "Unity returned no Droppable collection for the compatibility scan"; return false; }
                for (int i = 0; i < items.Length; i++)
                {
                    Droppable item = items[i] == null ? null : items[i].TryCast<Droppable>();
                    if (item == null || item.gameObject == null || !item.gameObject.activeInHierarchy || item.pickedUp || item.parentShopRef != shop) continue;
                    if (bakery)
                    {
                        if (item.TryCast<DroppableTool>() != null || item.GetType() != prefab.GetType())
                        { reason = "active Bakery product type is ambiguous; instanceId=" + SafeInstanceId(item); return false; }
                        if (SafeInstanceId(item) == 0)
                        { reason = "active Bakery product has a zero Unity instance ID"; return false; }
                        breads++;
                    }
                    else if (item.TryCast<DroppableTool>() != null)
                    {
                        if (SafeInstanceId(item) == 0)
                        { reason = "active native tool has a zero Unity instance ID"; return false; }
                        tools++;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                reason = "compatibility product scan failed: " + ex.GetType().FullName + ": " + ex.Message;
                return false;
            }
        }

        [HideFromIl2Cpp]
        private void CommitConfirmedPurchase(int price, int day, AutoBankerLedger pendingLedger,
            int actualBank, int actualWalletCoins, int actualWalletGems, int actualWalletTotal,
            PayableShop.ShopType shopType, int shopInstanceId, float gameTime,
            int outstandingToolsBefore, int outstandingToolsAfter,
            int associatedDroppablesBefore, int associatedDroppablesAfter, int eligiblePeasants,
            int reserve, bool onePurchaseTestMode)
        {
            if (_batchActive)
            {
                _batchConfirmedPurchases++;
                _batchSpentCoins = _batchSpentCoins > int.MaxValue - price ? int.MaxValue : _batchSpentCoins + price;
            }
            AutoBankerLedger completed = CloneLedger(pendingLedger);
            int island = pendingLedger.PendingIslandIndex;
            if (island < 0 || pendingLedger.PendingDay != day || !completed.TryRecordIslandSpend(island, day, price))
            {
                _ledger = CloneLedger(pendingLedger);
                LogBatchPurchase(pendingLedger, shopType, price, actualBank, actualWalletCoins,
                    outstandingToolsBefore, outstandingToolsAfter, associatedDroppablesBefore,
                    associatedDroppablesAfter, "UNCOMMITTED");
                Block("ISLAND_LEDGER_COMMIT_FAILED", "native purchase is confirmed, but its per-island daily spend could not be reconciled; pending reservation retained");
                return;
            }
            AutoBankerIslandDayLedger islandLedger;
            bool ledgerChanged;
            string ledgerError;
            if (!completed.TryGetIslandDay(island, day, out islandLedger, out ledgerChanged, out ledgerError))
            {
                _ledger = CloneLedger(pendingLedger);
                LogBatchPurchase(pendingLedger, shopType, price, actualBank, actualWalletCoins,
                    outstandingToolsBefore, outstandingToolsAfter, associatedDroppablesBefore,
                    associatedDroppablesAfter, "UNCOMMITTED");
                Block("ISLAND_LEDGER_COMMIT_FAILED", "native purchase is confirmed, but per-island daily state could not be read: " + ledgerError);
                return;
            }
            completed.DayIndex = day;
            completed.DailySpent = islandLedger.DailySpent;
            completed.PurchasesToday = islandLedger.PurchasesToday;
            completed.TestPurchaseCompleted = onePurchaseTestMode || pendingLedger.TestPurchaseCompleted;
            completed.ClearPending();
            string saveError;
            if (!AutoBankerPersistence.TrySaveAutoBankerLedger(completed, out saveError))
            {
                _ledger = CloneLedger(pendingLedger);
                bool recoveryQueued = QueueDeferredLedgerWrite(AutoBankerPersistence.CurrentCampaignKey, completed,
                    "confirmed native purchase ledger commit", pendingLedger.PendingToken);
                LogBatchPurchase(pendingLedger, shopType, price, actualBank, actualWalletCoins,
                    outstandingToolsBefore, outstandingToolsAfter, associatedDroppablesBefore,
                    associatedDroppablesAfter, "UNCOMMITTED");
                Smoke("SMOKE-027", "FAIL", "Native tool and Bank debit are confirmed, but completed spend and one-shot latch could not be persisted: " +
                    saveError + "; pending reservation retained to prevent retry.", _activeTransactionId, true);
                Smoke("SMOKE-028", "PASS", "Native payment and exactly one authentic native shop product were confirmed; ledger commit failed, so the persisted pending reservation still locks retries.",
                    _activeTransactionId, true);
                _purchaseConfirmedThisTick = true;
                Block(recoveryQueued ? "PERSISTENCE_WRITE_RETRY" : "PERSISTENCE_RECOVERY_CONFLICT",
                    recoveryQueued
                        ? "native purchase and exact Bank/Wallet reconciliation are confirmed; persisted pending reservation remains in place while the completed ledger write is retried: " + saveError
                        : "native purchase is confirmed but its ledger recovery could not be queued because another transaction recovery is unresolved; persisted reservation remains in place: " + saveError);
                return;
            }
            _ledger = completed;
            _lastPurchaseBlock = null;
            _lastPersistenceDiagnosticCode = null;
            _nextPersistenceDiagnosticLog = 0f;
            _hudBlockingStatus = null;
            RuntimePerformanceDiagnostics.RecordEconomicTransaction();
            int spendableAfter = AutoBankerRules.GetSpendableBankCoins(actualBank, reserve);
            _batchSpendableCoins = spendableAfter;
            SetSummary("Bank", actualBank);
            SetSummary("PlayerWallet", "Coins=" + actualWalletCoins + "; Gems=" + actualWalletGems + "; Total=" + actualWalletTotal);
            SetSummary("SpendableCoins", spendableAfter);
            SetSummary("DailySpendDiagnostics", "Island=" + island + "; day=" + day + "; spent=" + islandLedger.DailySpent +
                "; purchases=" + islandLedger.PurchasesToday);
            SetSummary("CanPurchase", onePurchaseTestMode ? "NO (one-purchase test complete)" : "YES (reevaluation scheduled)");
            SetSummary("BlockingReason", "NONE (purchase completed)");
            SetSummary("LastTransaction", _activeTransactionId + " (CONFIRMED; " + pendingLedger.PendingShopType + ")");
            Smoke("SMOKE-027", "PASS", "Completed per-island transaction ledger persisted; island=" + island +
                "; islandDay=" + day + "; DailySpent=" + islandLedger.DailySpent + "; OnePurchaseTestCompleted=" + completed.TestPurchaseCompleted + ".", _activeTransactionId, true);
            Smoke("SMOKE-028", "PASS", "PURCHASE_CONFIRMED: native payment, exactly one authentic native shop product, exact Banker debit, restored Wallet, and ledger commit verified; Bank=" + actualBank +
                "; WalletCoins=" + actualWalletCoins + "; price=" + price + ".", _activeTransactionId, true);
            LogBatchPurchase(pendingLedger, shopType, price, actualBank, actualWalletCoins,
                outstandingToolsBefore, outstandingToolsAfter, associatedDroppablesBefore,
                associatedDroppablesAfter, islandLedger.DailySpent.ToString());
            LogInfo("AUTOBANKER PURCHASE Campaign=" + (AutoBankerPersistence.CurrentCampaignKey ?? "UNKNOWN") +
                "; Island=" + island + "; Day=" + day + "; GameTime=" + gameTime.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
                "; Profession=" + shopType + "; Shop=" + GetNativeShopTag(shopType) + "#" + shopInstanceId +
                "; Price=" + price + "; BankBefore=" + pendingLedger.PendingStartingBalance + "; BankAfter=" + actualBank +
                "; WalletBefore=" + pendingLedger.PendingStartingPlayerCoins + "; WalletAfter=" + actualWalletCoins +
                "; OutstandingToolsBefore=" + outstandingToolsBefore + "; OutstandingToolsAfter=" + outstandingToolsAfter +
                "; PeasantsAvailable=" + eligiblePeasants + "; DailySpentDiagnostic=" + islandLedger.DailySpent +
                "; TransactionId=" + _activeTransactionId +
                "; Result=PURCHASE_CONFIRMED");
            _purchaseConfirmedThisTick = true;
            _batchStopReason = null;
        }

        [HideFromIl2Cpp]
        private bool RollbackBeforePay(Banker banker, Wallet wallet, int bankBefore, int bankAfter,
            int walletCoinsBefore, int walletGemsBefore, int walletTotalBefore,
            AutoBankerLedger pendingLedger, string reason)
        {
            bool walletRestored = RestoreWalletSnapshot(wallet, walletCoinsBefore, walletGemsBefore, walletTotalBefore);
            bool bankRestored = TryRestoreBankBalance(banker, bankBefore, bankAfter);
            if (walletRestored && bankRestored)
            {
                AutoBankerLedger cleared = CloneLedger(pendingLedger);
                cleared.ClearPending();
                string saveError;
                if (AutoBankerPersistence.TrySaveAutoBankerLedger(cleared, out saveError))
                {
                    _ledger = cleared;
                    Smoke("SMOKE-026", "PASS", "Transaction was canceled before Pay; Banker and Player Wallet match their pre-transaction balances.", _activeTransactionId, true);
                    Smoke("SMOKE-027", "PASS", "Canceled transaction reservation was cleared and persisted; no daily spend was recorded.", _activeTransactionId, true);
                    Smoke("SMOKE-028", "SKIP", "Native Pay was not invoked; no purchase was completed.", _activeTransactionId, true);
                    string reasonCode = reason.IndexOf("CanPay rejected", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "CAN_PAY_FAILED"
                        : reason.IndexOf("NATIVE_TYPE_UNREGISTERED", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "NATIVE_TYPE_UNREGISTERED"
                            : reason.IndexOf("INVALID_NATIVE_REFERENCE", StringComparison.OrdinalIgnoreCase) >= 0
                                ? "INVALID_NATIVE_REFERENCE"
                                : reason.IndexOf("SHOP_IDENTITY_CHANGED", StringComparison.OrdinalIgnoreCase) >= 0
                                    ? "SHOP_IDENTITY_CHANGED"
                                    : reason.IndexOf("SHOP_COMPONENT_INTEROP_FAILURE", StringComparison.OrdinalIgnoreCase) >= 0
                                        ? "SHOP_COMPONENT_INTEROP_FAILURE" : "PREPAY_ABORTED";
                    Block(reasonCode, reason + "; no Pay call was issued, Wallet and Bank were restored");
                    return true;
                }
                _ledger = CloneLedger(pendingLedger);
                Smoke("SMOKE-026", "FAIL", "Money was restored before Pay, but persisted transaction reservation remains unresolved.", _activeTransactionId, true);
                Smoke("SMOKE-027", "FAIL", "Reservation cleanup could not be persisted: " + saveError, _activeTransactionId, true);
                Smoke("SMOKE-028", "SKIP", "Native Pay was not invoked; no purchase was completed.", _activeTransactionId, true);
                bool recoveryQueued = QueueDeferredLedgerWrite(AutoBankerPersistence.CurrentCampaignKey, cleared,
                    "verified pre-Pay rollback cleanup", pendingLedger.PendingToken);
                Block(recoveryQueued ? "PERSISTENCE_WRITE_RETRY" : "PERSISTENCE_RECOVERY_CONFLICT",
                    reason + (recoveryQueued
                        ? "; Bank and Wallet match their pre-transaction balances, native Pay was never called, and the persisted reservation will be cleared only after a successful retry: "
                        : "; Bank and Wallet match their pre-transaction balances and native Pay was never called, but another recovery already occupies the retry slot; persisted reservation remains: ") + saveError);
                return false;
            }

            _ledger = CloneLedger(pendingLedger);
            Smoke("SMOKE-026", "FAIL", "Pre-Pay rollback incomplete; Bank restored=" + bankRestored +
                "; Wallet restored=" + walletRestored + "; transaction reservation retained.", _activeTransactionId, true);
            Smoke("SMOKE-027", "SKIP", "Daily spend was not committed; unresolved reservation prevents retry.", _activeTransactionId, true);
            Smoke("SMOKE-028", "SKIP", "Native Pay was not invoked; no purchase was completed.", _activeTransactionId, true);
            Block("PREPAY_ROLLBACK_FAILED", reason + "; pre-Pay rollback incomplete (Bank restored=" + bankRestored +
                ", Wallet restored=" + walletRestored + "); reservation retained and no retry will occur");
            return false;
        }

        [HideFromIl2Cpp]
        private void BlockAmbiguousPurchase(string reason, AutoBankerLedger pendingLedger, string reasonCode = "TRANSACTION_AMBIGUOUS")
        {
            _ledger = CloneLedger(pendingLedger);
            SetSummary("CanPurchase", "NO (ambiguous transaction; retry locked)");
            SetSummary("LastTransaction", pendingLedger.PendingToken + " (PENDING/AMBIGUOUS)");
            Smoke("SMOKE-026", "FAIL", "Ambiguous transaction retained in sidecar; pending token=" + pendingLedger.PendingToken +
                "; amount=" + pendingLedger.PendingAmount + "; no refund or retry.", pendingLedger.PendingToken, true);
            Block(reasonCode, "purchase outcome is ambiguous: " + reason + "; Bank debit reservation remains, no automatic refund or retry will occur");
        }

        [HideFromIl2Cpp]
        private static bool RestoreWalletSnapshot(Wallet wallet, int coinsBefore, int gemsBefore, int totalBefore)
        {
            try
            {
                int currentCoins = wallet.Coins;
                int difference = coinsBefore - currentCoins;
                if (difference > 0) wallet.AddCurrency(CurrencyType.Coins, difference);
                else if (difference < 0) wallet.RemoveCurrency(CurrencyType.Coins, -difference);
                return AutoBankerRules.IsExactWalletSnapshot(wallet.Coins, wallet.Gems, wallet.TotalCurrency,
                    coinsBefore, gemsBefore, totalBefore);
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        private static bool TryRestoreBankBalance(Banker banker, int bankBefore, int bankAfter)
        {
            try
            {
                int current = GameAccess.Read<int>(banker, "_stashedCoins");
                if (current == bankBefore) return true;
                if (current != bankAfter) return false;
                GameAccess.Write<int>(banker, "_stashedCoins", bankBefore);
                return GameAccess.Read<int>(banker, "_stashedCoins") == bankBefore;
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        private static int GetItemInstanceId(Droppable item)
        {
            try { return item == null ? 0 : item.GetInstanceID(); }
            catch { return 0; }
        }

        [HideFromIl2Cpp]
        private static AutoBankerLedger CloneLedger(AutoBankerLedger source)
        {
            return new AutoBankerLedger
            {
                SchemaVersion = source.SchemaVersion,
                DayIndex = source.DayIndex,
                DailySpent = source.DailySpent,
                PurchasesToday = source.PurchasesToday,
                TestPurchaseCompleted = source.TestPurchaseCompleted,
                PendingToken = source.PendingToken,
                PendingDay = source.PendingDay,
                PendingAmount = source.PendingAmount,
                PendingStartingBalance = source.PendingStartingBalance,
                PendingStartingPlayerCoins = source.PendingStartingPlayerCoins,
                PendingStartingStock = source.PendingStartingStock,
                PendingShopType = source.PendingShopType,
                PendingShopPositionX = source.PendingShopPositionX,
                PendingIslandIndex = source.PendingIslandIndex,
                IslandDays = source.IslandDays == null ? null : source.IslandDays.ConvertAll(entry => entry == null ? null : new AutoBankerIslandDayLedger
                {
                    IslandIndex = entry.IslandIndex,
                    DayIndex = entry.DayIndex,
                    DailySpent = entry.DailySpent,
                    PurchasesToday = entry.PurchasesToday
                })
            };
        }

        [HideFromIl2Cpp]
        private void LogNativeShopDiscovery()
        {
            try
            {
                if (!NativeShopRegistry.TryGetShops(PerformanceSubsystem.AutoBanker,
                    out System.Collections.Generic.List<PayableShop> shops, out string registryReason))
                {
                    string unavailable = "UNKNOWN (native shop registry unavailable: " + registryReason + ")";
                    SetSummary("ShopFound", unavailable);
                    Smoke("SMOKE-015", "UNKNOWN", unavailable);
                    return;
                }

                Scene activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                {
                    SetSummary("ShopFound", "UNKNOWN (active scene unavailable)");
                    Smoke("SMOKE-015", "UNKNOWN", "Active scene was unavailable during native shop discovery.");
                    return;
                }

                int scythes = 0, hammers = 0, bows = 0, bakeries = 0;
                var details = new System.Collections.Generic.List<string>(shops.Count);
                for (int i = 0; i < shops.Count; i++)
                {
                    PayableShop shop = shops[i];
                    if (shop == null || shop.gameObject == null || !shop.isActiveAndEnabled || !shop.gameObject.activeInHierarchy)
                        continue;
                    Scene shopScene = shop.gameObject.scene;
                    if (!shopScene.IsValid() || !shopScene.isLoaded || shopScene.handle != activeScene.handle) continue;
                    if (!NativeShopRegistry.TryGetStableComponents(shop, out Baker baker, out ShopTag tag))
                    {
                        details.Add("PayableShop id=" + SafeInstanceId(shop) + " components=UNKNOWN");
                        continue;
                    }

                    string matchedTag = null;
                    try
                    {
                        if (shop.CompareTag("ShopScythe")) { matchedTag = "ShopScythe"; scythes++; }
                        else if (shop.CompareTag("ShopHammer")) { matchedTag = "ShopHammer"; hammers++; }
                        else if (shop.CompareTag("ShopBow")) { matchedTag = "ShopBow"; bows++; }
                    }
                    catch { }

                    if (baker != null)
                    {
                        if (!BakeryPricePolicy.TryResolveBoundShop(baker, out PayableShop boundShop, out string bindingReason) ||
                            SafeInstanceId(boundShop) != SafeInstanceId(shop))
                        {
                            details.Add("BakeryBinding=INVALID (Baker id=" + SafeInstanceId(baker) + "; " + bindingReason + ")");
                            continue;
                        }
                        int breadStock, associatedBread;
                        string stock = TryGetPlanningShopStock(shop, out breadStock, out associatedBread, out string stockReason)
                            ? breadStock + "/" + shop.maxItems + "; slots=" + AutoBankerRules.GetAvailableShopSlots(shop.maxItems, associatedBread)
                            : "UNKNOWN(" + stockReason + ")";
                        bakeries++;
                        details.Add("Bakery.Baker._shop id=" + SafeInstanceId(shop) + " active=" + shop.isActiveAndEnabled +
                            "/" + shop.gameObject.activeInHierarchy + " busy=" + HasHumanTransaction(shop) + " stock=" + stock +
                            " price=" + shop.Price + " " + shop.Currency + " maxBeggars=" + baker.maxBeggars);
                        continue;
                    }

                    if (matchedTag == null) continue;
                    string type = tag == null ? "MISSING" : tag.type.ToString();
                    string prefab = "UNKNOWN";
                    try
                    {
                        DroppableTool tool = shop.itemPrefab == null ? null : shop.itemPrefab.TryCast<DroppableTool>();
                        prefab = tool == null ? "INVALID" : tool.GetType().FullName;
                    }
                    catch (Exception ex) { prefab = "ERROR(" + ex.GetType().Name + ")"; }
                    details.Add(matchedTag + " id=" + SafeInstanceId(shop) + " active=" + shop.isActiveAndEnabled +
                        "/" + shop.gameObject.activeInHierarchy + " busy=" + HasHumanTransaction(shop) + " ShopTag.type=" + type +
                        " price=" + shop.Price + " " + shop.Currency + " prefab=" + prefab + " maxItems=" + shop.maxItems +
                        " CanPay=UNKNOWN(until transaction)");
                }

                string found = "ShopScythe=" + scythes + "; ShopHammer=" + hammers + "; ShopBow=" + bows + "; Bakeries=" + bakeries +
                    (details.Count == 0 ? "; no matching active native PayableShop instances found" : "; " + string.Join(" | ", details.ToArray()));
                SetSummary("ShopFound", found);
                Smoke("SMOKE-015", "PASS", "Incremental native PayableShop registry completed; " + found + ".");
            }
            catch (Exception ex)
            {
                SetSummary("ShopFound", "UNKNOWN (registry diagnostic exception)");
                Smoke("SMOKE-015", "UNKNOWN", "Native shop discovery threw " + ex.GetType().Name + ": " + ex.Message, null, true);
            }
        }

        [HideFromIl2Cpp]
        private static string ReadSceneName()
        {
            try { return SceneManager.GetActiveScene().name; }
            catch { return "UNKNOWN"; }
        }

        [HideFromIl2Cpp]
        private static int SafeInstanceId(UnityEngine.Object value)
        {
            try { return value == null ? 0 : value.GetInstanceID(); }
            catch { return 0; }
        }

        [HideFromIl2Cpp]
        private static int SafeWalletCoins(Wallet wallet)
        {
            try { return wallet == null ? -1 : wallet.Coins; }
            catch { return -1; }
        }

        [HideFromIl2Cpp]
        private static string SafeTypeName(Droppable item)
        {
            try { return item == null ? "NULL" : item.GetType().FullName; }
            catch { return "UNKNOWN"; }
        }

        [HideFromIl2Cpp]
        private static void SetSummary(string key, object value)
        {
            try { if (Plugin.SmokeLog != null) Plugin.SmokeLog.SetSummary(key, value); }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void Smoke(string id, string status, string detail, string transactionId = null, bool flush = false)
        {
            try { if (Plugin.SmokeLog != null) Plugin.SmokeLog.Point(id, status, detail, transactionId, flush); }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void SmokeInfo(string detail, bool always = false)
        {
            try { if (Plugin.SmokeLog != null) Plugin.SmokeLog.Info(detail, always: always); }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void SmokeError(string detail, Exception exception, string transactionId)
        {
            try { if (Plugin.SmokeLog != null) Plugin.SmokeLog.Error(detail, exception, transactionId); }
            catch { }
        }

        private static bool HasHumanTransaction(PayableShop shop)
        {
            return shop == null || shop.interactingPlayer != null || shop.PlayerSelecting != null ||
                shop.selectedByP1 || shop.selectedByP2;
        }

        private static bool TryCountAvailablePeasants(Kingdom kingdom, out int count, out string reason)
        {
            return SmartRecruitmentPopulation.TryCountAvailablePeasantsFromNativeRegistry(kingdom, out count, out reason);
        }

        internal static bool TryCountUsableFarmPlots(Kingdom kingdom, out int plots)
        {
            plots = 0;
            if (kingdom == null || kingdom.Farmlands == null) return false;
            try
            {
                var farmlands = kingdom.Farmlands;
#if BETTERKINGDOM_MACOS
                foreach (Farmland farmland in farmlands)
                {
#else
                int count = farmlands.Count;
                if (count < 0) return false;
                var array = new Il2CppReferenceArray<Farmland>(count);
                farmlands.CopyTo(array, 0);
                for (int i = 0; i < array.Length; i++)
                {
                    Farmland farmland = array[i];
#endif
                    if (farmland == null || farmland.gameObject == null || !farmland.gameObject.activeInHierarchy) continue;
                    Farmhouse farmhouse = farmland.farmhouse;
                    if (!farmland.farmable || farmhouse == null || farmhouse.isStable) continue;
                    plots++;
                }
                return true;
            }
            catch (Exception ex)
            { SmokeError("component=Farmland; method=Farmlands.CopyTo/TryCountUsableFarmPlots; phase=farm-capacity; count remains UNKNOWN", ex, null); plots = 0; return false; }
        }

#if BETTERKINGDOM_MACOS
        private static bool TryCount(System.Collections.Generic.ICollection<Farmer> collection, out int count)
#else
        private static bool TryCount(Il2CppSystem.Collections.Generic.ICollection<Farmer> collection, out int count)
#endif
        {
            count = 0;
            try { if (collection == null) return false; count = Math.Max(0, collection.Count); return true; }
            catch (Exception ex) { SmokeError("Farmer count failed; count remains UNKNOWN", ex, null); return false; }
        }

#if BETTERKINGDOM_MACOS
        private static bool TryCount(System.Collections.Generic.ICollection<Worker> collection, out int count)
#else
        private static bool TryCount(Il2CppSystem.Collections.Generic.ICollection<Worker> collection, out int count)
#endif
        {
            count = 0;
            try { if (collection == null) return false; count = Math.Max(0, collection.Count); return true; }
            catch (Exception ex) { SmokeError("Worker count failed; count remains UNKNOWN", ex, null); return false; }
        }

        [HideFromIl2Cpp]
        private void BeginBatch(int kingdomId, int sceneHandle, int island, int day,
            int peasants, int outstandingScythes, int outstandingHammers, int outstandingBows,
            int outstandingPikesLeft, int outstandingPikesRight, int outstandingNinjasLeft, int outstandingNinjasRight,
            int farmersDeficit, int workersDeficit, int archersDeficit,
            int pikeLeftDeficit, int pikeRightDeficit, int ninjaLeftDeficit, int ninjaRightDeficit, int bakeryDeficit,
            int totalDemand, int bank,
            int spendableBankCoins, AutoBankerPurchaseKind firstKind, int plannedPurchases)
        {
            if (_batchActive) return;
            _batchActive = true;
            _batchKingdomId = kingdomId;
            _batchSceneHandle = sceneHandle;
            _batchIsland = island;
            _batchConfirmedPurchases = 0;
            _batchSpentCoins = 0;
            _batchRemainingDeficit = totalDemand;
            _batchSpendableCoins = spendableBankCoins;
            _batchStopReason = null;
            SmokeInfo("AUTOBANKER BATCH START Island=" + island + "; Day=" + day +
                "; Peasants=" + peasants + "; OutstandingScythes=" + outstandingScythes +
                "; OutstandingHammers=" + outstandingHammers + "; OutstandingBows=" + outstandingBows +
                "; OutstandingPikeTools(L=" + outstandingPikesLeft + ",R=" + outstandingPikesRight + ")" +
                "; OutstandingNinjaTools(L=" + outstandingNinjasLeft + ",R=" + outstandingNinjasRight + ")" +
                "; FarmersDeficit=" + farmersDeficit + "; WorkersDeficit=" + workersDeficit +
                "; ArchersDeficit=" + archersDeficit + "; PikeDeficit(L=" + pikeLeftDeficit + ",R=" + pikeRightDeficit + ")" +
                "; NinjaDeficit(L=" + ninjaLeftDeficit + ",R=" + ninjaRightDeficit + ")" +
                "; BakeryVacancies=" + bakeryDeficit + "; AvailableBank=" + bank +
                "; SpendableAfterReserve=" + spendableBankCoins + "; FirstCandidate=" + firstKind +
                "; CurrentlyAffordableAtFirstShop=" + plannedPurchases +
                "; Scheduling=serial priority (Farmers, Archers, side-specific Specialists, Builders, then Bakery recruitment); SceneHandle=" + sceneHandle + ".", always: true);
        }

        [HideFromIl2Cpp]
        private void LogBatchPurchase(AutoBankerLedger pendingLedger, PayableShop.ShopType shopType,
            int price, int bankAfter, int walletAfter, int toolsBefore, int toolsAfter,
            int associatedBefore, int associatedAfter, string ledgerSpent)
        {
            SmokeInfo("AUTOBANKER BATCH PURCHASE TransactionId=" + pendingLedger.PendingToken +
                "; Product=" + shopType + "; Shop=" + GetNativeShopTag(shopType) +
                "; Price=" + price + "; BankBefore=" + pendingLedger.PendingStartingBalance +
                "; BankAfter=" + bankAfter + "; WalletBefore=" + pendingLedger.PendingStartingPlayerCoins +
                "; WalletAfter=" + walletAfter + "; CallbackConfirmed=true; ProductConfirmed=true" +
                "; ProductsBefore=" + toolsBefore + "; ProductsAfter=" + toolsAfter +
                "; AssociatedBefore=" + associatedBefore + "; AssociatedAfter=" + associatedAfter +
                "; LedgerSpent=" + ledgerSpent + ".", always: true);
        }

        [HideFromIl2Cpp]
        private bool QueueDeferredLedgerWrite(string campaignKey, AutoBankerLedger ledger,
            string context, string transactionId)
        {
            if (string.IsNullOrEmpty(campaignKey) || ledger == null) return false;
            if (_deferredLedgerWrite != null &&
                !string.Equals(_deferredLedgerTransactionId, transactionId, StringComparison.Ordinal))
                return false;
            _deferredLedgerCampaignKey = campaignKey;
            _deferredLedgerWrite = CloneLedger(ledger);
            _deferredLedgerContext = context ?? "ledger recovery";
            _deferredLedgerTransactionId = transactionId;
            return true;
        }

        [HideFromIl2Cpp]
        private bool TryFlushDeferredLedgerWrite()
        {
            if (_deferredLedgerWrite == null) return true;
            if (!AutoBankerPersistence.TrySaveAutoBankerLedgerForVerifiedCampaign(
                _deferredLedgerCampaignKey, _deferredLedgerWrite, out string error))
            {
                Block("PERSISTENCE_WRITE_RETRY", _deferredLedgerContext + " for transaction " +
                    (_deferredLedgerTransactionId ?? "UNKNOWN") + " is safely deferred; the on-disk reservation remains authoritative until this write succeeds: " + error);
                return false;
            }

            string savedCampaign = _deferredLedgerCampaignKey;
            string savedTransaction = _deferredLedgerTransactionId;
            string savedContext = _deferredLedgerContext;
            AutoBankerLedger savedLedger = _deferredLedgerWrite;
            if (string.Equals(AutoBankerPersistence.CurrentCampaignKey, savedCampaign, StringComparison.Ordinal))
            {
                _ledgerCampaignKey = savedCampaign;
                _ledger = CloneLedger(savedLedger);
            }
            _deferredLedgerWrite = null;
            _deferredLedgerCampaignKey = null;
            _deferredLedgerContext = null;
            _deferredLedgerTransactionId = null;
            _lastPersistenceDiagnosticCode = null;
            _nextPersistenceDiagnosticLog = 0f;
            if (_lastPurchaseBlock != null && _lastPurchaseBlock.StartsWith("PERSISTENCE_", StringComparison.Ordinal))
            {
                _lastPurchaseBlock = null;
                _hudBlockingStatus = null;
            }
            if (_batchActive) _batchStopReason = null;
            SetSummary("LastTransaction", (savedTransaction ?? "UNKNOWN") + " (ledger recovery persisted)");
            SetSummary("BlockingReason", "NONE (" + savedContext + " recovered)");
            LogInfo("AutoBanker persistence recovered; " + savedContext + " was committed for verified campaign " + savedCampaign +
                "; the serialized transaction pipeline may resume.");
            return true;
        }

        [HideFromIl2Cpp]
        private static string GetPersistenceFailureCode(string error)
        {
            string value = error ?? string.Empty;
            if (value.StartsWith("CAMPAIGN_KEY_INVALID", StringComparison.Ordinal) ||
                value.StartsWith("CAMPAIGN_IDENTITY_UNAVAILABLE", StringComparison.Ordinal)) return "PERSISTENCE_CAMPAIGN_UNAVAILABLE";
            if (value.StartsWith("LEDGER_INVALID", StringComparison.Ordinal)) return "PERSISTENCE_LEDGER_INVALID";
            if (value.IndexOf("deserialize sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_LEDGER_DESERIALIZATION_FAILED";
            if (value.IndexOf("read sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_READ_FAILED";
            if (value.IndexOf("serialize sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_SERIALIZATION_FAILED";
            if (value.IndexOf("write temporary sidecar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("commit sidecar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("temporary sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_WRITE_FAILED";
            return "PERSISTENCE_STORAGE_FAILED";
        }

        [HideFromIl2Cpp]
        private void CompleteBatch(string reason)
        {
            if (!_batchActive) return;
            string stopped = string.IsNullOrEmpty(reason) ? "BATCH_COMPLETE" : reason;
            SmokeInfo("AUTOBANKER BATCH COMPLETE Status=" + stopped +
                "; PurchasesConfirmed=" + _batchConfirmedPurchases +
                "; CoinsSpent=" + _batchSpentCoins +
                "; RemainingDeficit=" + _batchRemainingDeficit +
                "; SpendableAfterReserve=" + _batchSpendableCoins +
                "; ReasonStopped=" + stopped + ".", always: true);
            _batchActive = false;
            _batchStopReason = null;
            _batchKingdomId = 0;
            _batchSceneHandle = 0;
            _batchIsland = -1;
        }

        [HideFromIl2Cpp]
        private static string GetBatchStopReason(string code)
        {
            switch (code ?? string.Empty)
            {
                case "SCENE_CHANGED":
                case "BANK_ISLAND_MISMATCH":
                case "WORLD_NOT_READY": return "SCENE_CHANGED";
                case "NO_AVAILABLE_PEASANTS": return "WAITING_FOR_PEASANTS";
                case "SHOP_FULL": return "SHOP_FULL";
                case "SHOP_UNAVAILABLE":
                case "SHOP_NOT_FOUND":
                case "SHOP_BUSY":
                case "SHOP_UNDER_CONSTRUCTION": return "SHOP_UNAVAILABLE";
                case "INSUFFICIENT_BANK_FUNDS":
                case "INSUFFICIENT_BANK_RESERVE":
                case "BANK_BALANCE_CHANGED": return "INSUFFICIENT_BANK_FUNDS";
                case "PERSISTENCE_WRITE_RETRY":
                case "PERSISTENCE_WRITE_FAILED":
                case "PERSISTENCE_READ_FAILED":
                case "PERSISTENCE_LEDGER_INVALID":
                case "PERSISTENCE_LEDGER_DESERIALIZATION_FAILED":
                case "PERSISTENCE_CAMPAIGN_UNAVAILABLE":
                case "PERSISTENCE_RECOVERY_CONFLICT": return "PERSISTENCE_RECOVERY";
                case "TEST_PURCHASE_ALREADY_COMPLETED": return "TEST_PURCHASE_ALREADY_COMPLETED";
                case "BATCH_COMPLETE": return "BATCH_COMPLETE";
                default: return "TRANSACTION_UNCONFIRMED";
            }
        }

        private void Block(string reason)
        {
            Block(AutoBankerSmokeLog.ClassifyBlockReason(reason), reason);
        }

        private void Block(string reasonCode, string reason)
        {
            if (_batchActive && string.IsNullOrEmpty(_batchStopReason))
                _batchStopReason = GetBatchStopReason(reasonCode);
            _hudBlockingStatus = ShouldShowHudBlock(reasonCode) ? GetHudBlockLabel(reasonCode, reason) : null;
            _hudOperationalStatus = _hudBlockingStatus;
            _hudOperationalStatusCritical = reasonCode != null &&
                (reasonCode.StartsWith("PERSISTENCE_", StringComparison.Ordinal) ||
                 reasonCode.IndexOf("ROLLBACK", StringComparison.Ordinal) >= 0 ||
                 reasonCode.IndexOf("INTEGRITY", StringComparison.Ordinal) >= 0 ||
                 reasonCode.IndexOf("RECONCILIATION", StringComparison.Ordinal) >= 0);
            string block = reasonCode + ": " + reason;
            SetSummary("BlockingReason", block);
            SetSummary("CanPurchase", "NO");
            if (string.Equals(_lastPurchaseBlock, block, StringComparison.Ordinal)) return;
            _lastPurchaseBlock = block;
            if (reasonCode != null && reasonCode.StartsWith("PERSISTENCE_", StringComparison.Ordinal))
            {
                float now = Time.unscaledTime;
                if (string.Equals(_lastPersistenceDiagnosticCode, reasonCode, StringComparison.Ordinal) &&
                    now < _nextPersistenceDiagnosticLog) return;
                _lastPersistenceDiagnosticCode = reasonCode;
                _nextPersistenceDiagnosticLog = now + 15f;
            }
            if (Plugin.SmokeLog != null) Plugin.SmokeLog.Blocked(reasonCode, reason, _activeTransactionId);
            LogWarning("purchase blocked [" + reasonCode + "]: " + reason);
        }

        private static bool ShouldShowHudBlock(string code)
        {
            switch (code)
            {
                case "OUTSIDE_WORKING_HOURS":
                case "WORLD_NOT_READY":
                case "GAME_TIME_UNAVAILABLE":
                case "GAME_DAY_UNAVAILABLE":
                case "CONFIG_DISABLED":
                    return false;
                default:
                    return true;
            }
        }

        [HideFromIl2Cpp]
        private static string GetHudBlockLabel(string code, string reason)
        {
            if (string.Equals(code, "TARGETS_MET", StringComparison.Ordinal) ||
                string.Equals(code, "TARGETS MET", StringComparison.Ordinal)) return "TARGETS MET";
            if (!string.IsNullOrEmpty(reason) &&
                (reason.IndexOf("ShopBow:", StringComparison.Ordinal) >= 0 ||
                 reason.IndexOf("ShopHammer:", StringComparison.Ordinal) >= 0 ||
                 reason.IndexOf("ShopScythe:", StringComparison.Ordinal) >= 0 ||
                 reason.IndexOf("ShopArtisan:", StringComparison.Ordinal) >= 0))
                return CompactShopBlockers(reason);
            switch (code ?? string.Empty)
            {
                case "NO_AVAILABLE_PEASANTS":
                    if (!string.IsNullOrEmpty(reason) && reason.IndexOf("no active native Baker", StringComparison.OrdinalIgnoreCase) >= 0)
                        return "NO PEASANTS / NO BAKERY";
                    if (!string.IsNullOrEmpty(reason) && reason.IndexOf("Bakery stock is full", StringComparison.OrdinalIgnoreCase) >= 0)
                        return "NO PEASANTS / BAKERY FULL";
                    return "NO FREE PEASANTS";
                case "INSUFFICIENT_BANK_FUNDS":
                case "INSUFFICIENT_BANK_RESERVE": return "BANK BELOW PRICE";
                case "SHOP_FULL": return "STOCK FULL";
                case "SHOP_BUSY": return "SHOP BUSY";
                case "SHOP_NOT_FOUND": return "NO NATIVE SHOP";
                case "SHOP_UNDER_CONSTRUCTION": return "SHOP BUILDING";
                case "BAKERY_UNKNOWN": return "BAKERY UNKNOWN";
                case "SHOP_UNAVAILABLE":
                    if (!string.IsNullOrEmpty(reason) && reason.IndexOf("also waiting for free Peasants", StringComparison.OrdinalIgnoreCase) >= 0)
                        return "NO PEASANTS / BAKERY UNKNOWN";
                    return !string.IsNullOrEmpty(reason) && reason.IndexOf("Bakery", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "BAKERY UNAVAILABLE" : "SHOP UNAVAILABLE";
                case "TRANSACTION_PENDING": return "PAYMENT PENDING";
                case "PERSISTENCE_CAMPAIGN_UNAVAILABLE": return "CAMPAIGN ID UNAVAILABLE";
                case "PERSISTENCE_LEDGER_INVALID": return "LEDGER INVALID";
                case "PERSISTENCE_LEDGER_DESERIALIZATION_FAILED": return "LEDGER READ ERROR";
                case "PERSISTENCE_READ_FAILED": return "LEDGER ACCESS ERROR";
                case "PERSISTENCE_WRITE_RETRY": return "LEDGER SAVE RETRY";
                case "PERSISTENCE_WRITE_FAILED": return "LEDGER WRITE ERROR";
                case "PERSISTENCE_SERIALIZATION_FAILED": return "LEDGER SERIALIZATION ERROR";
                case "PERSISTENCE_STORAGE_FAILED": return "LEDGER STORAGE ERROR";
                case "PERSISTENCE_RECOVERY_CONFLICT": return "LEDGER RECOVERY CONFLICT";
                default: return code;
            }
        }

        [HideFromIl2Cpp]
        private static string CompactShopBlockers(string details)
        {
            string[] entries = (details ?? string.Empty).Split(new[] { " | " }, StringSplitOptions.RemoveEmptyEntries);
            var labels = new System.Collections.Generic.List<string>();
            for (int i = 0; i < entries.Length && labels.Count < 3; i++)
            {
                int separator = entries[i].IndexOf(':');
                if (separator <= 0) continue;
                string shop = entries[i].Substring(0, separator).Trim();
                if (shop.StartsWith("Shop", StringComparison.Ordinal)) shop = shop.Substring(4);
                string detail = entries[i].Substring(separator + 1);
                string state = detail.IndexOf("PRICE_EXCEEDS_SPENDABLE_BANK", StringComparison.Ordinal) >= 0 ? "FUNDS" :
                    detail.IndexOf("SHOP_BUSY", StringComparison.Ordinal) >= 0 ? "BUSY" :
                    detail.IndexOf("SHOP_FULL", StringComparison.Ordinal) >= 0 ? "FULL" :
                    detail.IndexOf("SHOP_UNDER_CONSTRUCTION", StringComparison.Ordinal) >= 0 ? "BUILDING" :
                    detail.IndexOf("NO_ELIGIBLE_NATIVE_SHOP", StringComparison.Ordinal) >= 0 ? "NO SHOP" :
                    detail.IndexOf("BAKERY_", StringComparison.Ordinal) >= 0 ? "BAKERY?" : "UNAVAILABLE";
                labels.Add(shop + " " + state);
            }
            return labels.Count == 0 ? "SHOP UNAVAILABLE" : string.Join(" / ", labels.ToArray());
        }

        private static void LogInfo(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogInfo("AutoBanker: " + message); }

        private static void LogWarning(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("AutoBanker: " + message); }
    }
}

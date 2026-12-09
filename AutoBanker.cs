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
        private const float BatchTransactionCooldownSeconds = 0.35f;
        private const float SmokeFlushPollSeconds = 1f;
        private float _nextCheck;
        private float _nextSmokeFlushCheck;
        private float _nextLog;
        private System.Collections.Generic.HashSet<int> _nativeToolInstanceIds;
        private System.Collections.Generic.HashSet<int> _shopDroppableInstanceIds;
        private int _kingdomId;
        private int _islandIndex = -1;
        private string _ledgerCampaignKey;
        private AutoBankerLedger _ledger;
        private string _lastPurchaseBlock;
        private string _activeTransactionId;
        private PurchaseObservation _activePurchaseObservation;
        private bool _batchActive;
        private bool _purchaseConfirmedThisTick;
        private int _batchKingdomId;
        private int _batchSceneHandle;
        private int _batchIsland = -1;
        private int _batchDay = -1;
        private int _batchConfirmedPurchases;
        private int _batchSpentCoins;
        private int _batchPlannedPurchases;
        private int _batchRemainingDeficit;
        private int _batchRemainingBudget;
        private string _batchStopReason;

        private sealed class PurchaseObservation
        {
            internal int CallbackCount;
            internal Droppable Item;
            internal string CallbackError;
        }

#if !BETTERKINGDOM_MACOS
        public AutoBankerRuntime(IntPtr ptr) : base(ptr) { }
#endif

        private void Update()
        {
            if (!Plugin.DiagnosticsRunAutoBanker) return;
            float now = Time.unscaledTime;
            if (Plugin.SmokeLog != null && now >= _nextSmokeFlushCheck)
            {
                _nextSmokeFlushCheck = now + SmokeFlushPollSeconds;
                Plugin.SmokeLog.FlushIfDue();
            }
            if (Plugin.AutoBankerEnabled == null || Plugin.AutomationInterval == null ||
                now < _nextCheck) return;
            _nextCheck = now + Math.Max(10f, Plugin.AutomationInterval.Value);
            if (!Plugin.AutoBankerEnabled.Value && !Plugin.EnableAutomaticPurchases.Value)
            {
                if (_batchActive) CompleteBatch("BATCH_LIMIT_REACHED");
                return;
            }
            Tick();
        }

        private void Tick()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.AutoBanker))
            {
            _purchaseConfirmedThisTick = false;
            if (Plugin.SmokeLog != null) Plugin.SmokeLog.BeginCycle();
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
                    Plugin.SmokeLog.FlushIfDue();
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
                Block("PERSISTENCE_NOT_READY", "verified native campaign identity or AutoBanker ledger storage is unavailable");
                return;
            }

            int kingdomId = kingdom.GetInstanceID();
            SetSummary("WorldReady", "YES (Managers, Kingdom, playable Game available)");
            SetSummary("Island", island.ToString());
            Smoke("SMOKE-004", "PASS", "Managers, Kingdom, and playable Game are available; scene=" + ReadSceneName() +
                "; island=" + island + ".");
            if (kingdomId != _kingdomId || island != _islandIndex)
            {
                if (_batchActive)
                {
                    Block("SCENE_CHANGED", "kingdom or island identity changed before the next serialized batch transaction");
                    return;
                }
                _kingdomId = kingdomId;
                _islandIndex = island;
                _lastPurchaseBlock = null;
                _nextLog = 0f;
                _ledger = null;
                _ledgerCampaignKey = null;
            }

            if (_batchActive)
            {
                int batchSceneHandle;
                try { batchSceneHandle = SceneManager.GetActiveScene().handle; }
                catch { batchSceneHandle = 0; }
                if (!AutoBankerRules.IsSameBatchContext(_batchKingdomId, kingdomId,
                    _batchIsland, island, _batchSceneHandle, batchSceneHandle))
                {
                    Block("SCENE_CHANGED", "batch context changed before the next transaction; expected island=" +
                        _batchIsland + ", scene=" + _batchSceneHandle + "; actual island=" + island + ", scene=" + batchSceneHandle);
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
            if (_batchActive && _batchDay >= 0 && currentDay != _batchDay)
            {
                Block("BATCH_LIMIT_REACHED", "native island day changed during the serialized batch; the current batch is closed and the next evaluation will use the persisted new-day budget");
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
                Block("OUTSIDE_WORKING_HOURS", timeGate);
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
            int dailyCap = Math.Max(0, Math.Min(AutoBankerRules.AbsoluteDailyCoinCap, Plugin.DailySpendingCap.Value));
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

            int farmers, workers, archers, farmPlots;
            if (!TryCount(kingdom.Farmers, out farmers) || !TryCount(kingdom.Workers, out workers) ||
                !TryCountActiveArchers(out archers) || !TryCountUsableFarmPlots(kingdom, out farmPlots))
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
            int archerTarget = Math.Max(0, Plugin.ArcherTarget.Value);
            SetSummary("Farmers", farmers + " / " + farmPlots);
            SetSummary("Workers", workers + " / " + workerTarget);
            SetSummary("Archers", archers + " / " + archerTarget);
            SetSummary("FarmPlots", farmPlots);
            Smoke("SMOKE-010", "PASS", "Farmers=" + farmers + "; Workers=" + workers + "; Archers(including Knight followers)=" + archers +
                "; usableFarmPlots=" + farmPlots + ".");
            Smoke("SMOKE-011", farmers >= farmPlots ? "PASS" : "UNKNOWN", "Farmers=" + farmers + "; targetPlots=" + farmPlots +
                "; NPC-only deficit=" + Math.Max(0, farmPlots - farmers) + "; outstanding Scythes=UNKNOWN until native shop scan.");
            Smoke("SMOKE-012", workers >= workerTarget ? "PASS" : "UNKNOWN", "Workers=" + workers + "; target=" + workerTarget +
                "; NPC-only deficit=" + Math.Max(0, workerTarget - workers) + "; outstanding Hammers=UNKNOWN until native shop scan.");
            Smoke("SMOKE-013", archers >= archerTarget ? "PASS" : "UNKNOWN", "Archers=" + archers + "; target=" + archerTarget +
                "; NPC-only deficit=" + Math.Max(0, archerTarget - archers) + "; outstanding Bows=UNKNOWN until native shop scan.");
            LogNativeShopDiscovery();

            if (Plugin.DetailedAutomationLog.Value && Time.unscaledTime >= _nextLog)
            {
                _nextLog = Time.unscaledTime + 60f;
                LogInfo("read-only targets Farmers=" + farmers + "/" + farmerTarget +
                    ", Workers=" + workers + "/" + workerTarget + ", Archers=" + archers + "/" + archerTarget +
                    " (active Archer components, including Knight followers); bank=" + bankCoins +
                    ", reserve=" + reserve + ", daily cap=" + dailyCap + ".");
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
            { SetSummary("CanPurchase", "NO"); Block("PERSISTENCE_NOT_READY", "purchase planning requires enabled sidecar persistence and a verified campaign identity"); return; }

            int day = currentDay;
            if (!TryLoadLedger(island, day, out int spentToday)) return;

            int remainingBudget = bankAvailable ? AutoBankerRules.GetRemainingBudget(bankCoins, reserve, dailyCap, spentToday) : 0;
            if (_batchActive) _batchRemainingBudget = remainingBudget;
            SetSummary("DailyBudgetRemaining", bankAvailable ? remainingBudget + " / " + dailyCap + " (island-day spend=" + spentToday + ")" : "UNKNOWN (bank unavailable)");
            Smoke("SMOKE-009", bankAvailable ? (remainingBudget > 0 ? "PASS" : "FAIL") : "SKIP",
                bankAvailable ? "Island=" + island + "; DailySpendingCap=" + dailyCap + "; island-day spent=" + spentToday +
                    "; bankSurplus=" + spendableAboveReserve + "; spendableNow=" + remainingBudget + "."
                    : "Per-island ledger loaded, but spendable budget is UNKNOWN until BANK_BALANCE_AVAILABLE.");

            bool onePurchaseTestMode = Plugin.AutoBankerOnePurchaseTestMode.Value;
            if (AutoBankerRules.IsOnePurchaseTestBlocked(onePurchaseTestMode, _ledger.TestPurchaseCompleted))
            { SetSummary("CanPurchase", "NO"); Block("TEST_PURCHASE_ALREADY_COMPLETED", "OnePurchaseTestMode=true and the persisted campaign test purchase is already complete"); return; }

            string shopReason;
            int outstandingScythes, outstandingHammers, outstandingBows, allOutstandingTools;
            if (!TryCountUnclaimedNativeTools(out outstandingScythes, out outstandingHammers, out outstandingBows,
                out allOutstandingTools, out shopReason))
            {
                SetSummary("UnclaimedTools", "UNKNOWN");
                SetSummary("CanPurchase", "NO");
                Smoke("SMOKE-016", "UNKNOWN", "Native purchased tool inventory cannot be reconciled: " + shopReason, null, true);
                Block("PENDING_TOOLS_UNKNOWN", shopReason);
                return;
            }
            SetSummary("UnclaimedTools", "Scythes=" + outstandingScythes + "; Hammers=" + outstandingHammers +
                "; Bows=" + outstandingBows + "; Total target tools=" + allOutstandingTools);
            Smoke("SMOKE-016", "PASS", "Active unpicked native shop-linked DroppableTools: Scythes=" + outstandingScythes +
                "; Hammers=" + outstandingHammers + "; Bows=" + outstandingBows + "; total target tools=" + allOutstandingTools + ".");

            int eligiblePeasants;
            if (!TryCountAvailablePeasants(out eligiblePeasants))
            {
                SetSummary("Peasants", "UNKNOWN");
                Smoke("SMOKE-014", "UNKNOWN", "Peasant scan failed; no zero value was substituted.", null, true);
                SetSummary("CanPurchase", "NO");
                Block("NATIVE_COUNT_UNAVAILABLE", "available Peasant count is UNKNOWN; no purchase attempted");
                return;
            }
            SetSummary("Peasants", eligiblePeasants);
            Smoke("SMOKE-014", eligiblePeasants > 0 ? "PASS" : "FAIL", "Available unassigned Peasants=" + eligiblePeasants + ".");
            int unreservedPeasants = AutoBankerRules.GetUnreservedPeasants(eligiblePeasants, allOutstandingTools);
            int farmerDeficit = AutoBankerRules.Deficit(farmerTarget, farmers, outstandingScythes);
            int workerDeficit = AutoBankerRules.Deficit(workerTarget, workers, outstandingHammers);
            int archerDeficit = AutoBankerRules.Deficit(archerTarget, archers, outstandingBows);
            int remainingDeficit = AutoBankerRules.TotalDeficit(farmerDeficit, workerDeficit, archerDeficit);
            if (_batchActive) _batchRemainingDeficit = remainingDeficit;

            if (remainingDeficit == 0)
            {
                _lastPurchaseBlock = null;
                SetSummary("NextPurchase", "NONE (all NPC targets covered by NPCs and outstanding tools)");
                SetSummary("CanPurchase", "NO");
                SetSummary("BlockingReason", "NONE");
                Smoke("SMOKE-017", "SKIP", "NO_DEFICIT: NPC counts and native unclaimed stock cover all configured targets.");
                if (_batchActive) _batchStopReason = "BATCH_COMPLETE";
                return;
            }
            if (unreservedPeasants <= 0)
            {
                SetSummary("CanPurchase", "NO (all available Peasants already covered by unclaimed tools)");
                Block("NO_AVAILABLE_PEASANTS", "available Peasants=" + eligiblePeasants + "; outstanding native tools=" +
                    allOutstandingTools + "; unreserved Peasants=0; no Peasant is assigned to more than one pending tool");
                return;
            }

            AutoBankerPurchasePlan plan = default(AutoBankerPurchasePlan);
            PayableShop.ShopType shopType = PayableShop.ShopType.Scythe;
            PayableShop shop = null;
            int outstandingTools = 0;
            int associatedDroppables = 0;
            int shopMaxItems = 0;
            int shopSlotsAvailable = 0;
            int unavailableShopMask = 0;
            bool sawUnavailableShop = false;
            bool sawFullShop = false;
            string unavailableShopDetails = null;

            while (true)
            {
                plan = AutoBankerRules.SelectNextPriority(
                    farmers, farmerTarget, outstandingScythes,
                    workers, workerTarget, outstandingHammers,
                    archers, archerTarget, outstandingBows,
                    unavailableShopMask);
                if (plan.Kind == AutoBankerPurchaseKind.None)
                {
                    if (sawFullShop)
                        Block("SHOP_FULL", "all currently deficient profession shops are at capacity; " + (unavailableShopDetails ?? "no native stock slot is available"));
                    else if (sawUnavailableShop)
                        Block("SHOP_UNAVAILABLE", "no currently deficient profession has an available native shop; " + (unavailableShopDetails ?? "shop unavailable"));
                    else
                        Block("BATCH_LIMIT_REACHED", "no eligible profession/shop pair remains for the current batch");
                    return;
                }

                shopType = GetShopType(plan.Kind);
                if (!TryFindNativeShop(shopType, out shop, out shopReason))
                {
                    string shopFailureCode = AutoBankerRules.ClassifyShopSelectionFailure(shopReason);
                    if (AutoBankerRules.IsTemporaryShopUnavailable(shopFailureCode))
                    {
                        unavailableShopMask |= 1 << (int)plan.Kind;
                        sawUnavailableShop = true;
                        unavailableShopDetails = GetNativeShopTag(shopType) + "=" + shopFailureCode + ": " + shopReason;
                        SmokeInfo("AUTOBANKER BATCH CANDIDATE SKIPPED Tool=" + shopType + "; Shop=" +
                            GetNativeShopTag(shopType) + "; Reason=" + shopFailureCode + "; lower-priority candidates will be re-evaluated.");
                        continue;
                    }
                    SetSummary("ShopFound", "UNKNOWN (" + shopFailureCode + ")");
                    SetSummary("CanPurchase", "NO");
                    Smoke("SMOKE-015", shopFailureCode == "SHOP_AMBIGUOUS" ? "FAIL" : "UNKNOWN",
                        "RequestedShop=" + GetNativeShopTag(shopType) + "; result=" + shopFailureCode + "; " + shopReason);
                    Block(shopFailureCode, "priority deficit is " + plan.Kind + " x" + plan.Deficit +
                        "; RequestedShop=" + GetNativeShopTag(shopType) + "; " + shopReason);
                    return;
                }

                SetSummary("ShopFound", "YES (" + GetNativeShopTag(shopType) + ", instanceId=" + SafeInstanceId(shop) + ")");
                Smoke("SMOKE-015", "PASS", "Selected shop=" + GetNativeShopTag(shopType) + "; instanceId=" + SafeInstanceId(shop) + "; type=" + shopType + ".");

                if (!TryCountUnclaimedToolsForShop(shop, out outstandingTools, out associatedDroppables, out shopReason))
                {
                    SetSummary("UnclaimedTools", "UNKNOWN (" + plan.Kind + ")");
                    SetSummary("CanPurchase", "NO");
                    Smoke("SMOKE-016", "UNKNOWN", "Pending tools cannot be verified: " + shopReason);
                    Block("PENDING_TOOLS_UNKNOWN", "native " + shopType + " stock/capacity could not be reconciled safely: " + shopReason);
                    return;
                }

                int globalToolsForKind = plan.Kind == AutoBankerPurchaseKind.Farmer ? outstandingScythes :
                    plan.Kind == AutoBankerPurchaseKind.Worker ? outstandingHammers : outstandingBows;
                if (outstandingTools > globalToolsForKind)
                {
                    SetSummary("CanPurchase", "NO (native tool stock changed during planning)");
                    Block("PENDING_TOOLS_CHANGED", "selected shop count exceeded the global count for " + shopType +
                        "; selected=" + outstandingTools + "; global=" + globalToolsForKind + "; transaction withheld");
                    return;
                }

                try { shopMaxItems = shop.maxItems; }
                catch (Exception ex)
                {
                    SmokeError("component=PayableShop; method=maxItems; phase=shop-capacity", ex, null);
                    Block("SHOP_STOCK_UNKNOWN", "native " + shopType + " maxItems could not be read");
                    return;
                }
                shopSlotsAvailable = AutoBankerRules.GetAvailableShopSlots(shopMaxItems, associatedDroppables);
                if (shopSlotsAvailable < 0)
                {
                    Block("SHOP_STOCK_UNKNOWN", "native " + shopType + " has invalid maxItems=" + shopMaxItems +
                        " or associated Droppable count=" + associatedDroppables);
                    return;
                }
                Smoke("SMOKE-016", "PASS", "Selected shop=" + shopType + "; active associated Droppables=" +
                    associatedDroppables + "; unpicked tools=" + outstandingTools + "; maxItems=" + shopMaxItems +
                    "; free stock slots=" + shopSlotsAvailable + "; all native unclaimed tools=" + allOutstandingTools + ".");
                if (shopSlotsAvailable == 0)
                {
                    unavailableShopMask |= 1 << (int)plan.Kind;
                    sawFullShop = true;
                    unavailableShopDetails = GetNativeShopTag(shopType) + " full (" + associatedDroppables + "/" + shopMaxItems + ")";
                    SmokeInfo("AUTOBANKER BATCH CANDIDATE SKIPPED Tool=" + shopType + "; Shop=" +
                        GetNativeShopTag(shopType) + "; Reason=SHOP_FULL; Associated=" + associatedDroppables +
                        "; MaxItems=" + shopMaxItems + "; lower-priority candidates will be re-evaluated.");
                    continue;
                }
                break;
            }

            SetSummary("NextPurchase", plan.Kind + " x" + plan.Deficit + " (batch; unreserved Peasants=" + unreservedPeasants +
                "; free shop slots=" + shopSlotsAvailable + ")");
            Smoke("SMOKE-017", "PASS", "Priority selected " + plan.Kind + " deficit=" + plan.Deficit +
                "; unreserved Peasants=" + unreservedPeasants + "; free shop slots=" + shopSlotsAvailable + ".");
            string selectedDeficitPoint = plan.Kind == AutoBankerPurchaseKind.Farmer ? "SMOKE-011" :
                plan.Kind == AutoBankerPurchaseKind.Worker ? "SMOKE-012" : "SMOKE-013";
            Smoke(selectedDeficitPoint, "PASS", "Exact deficit after native outstanding tools: " + plan.Kind + "=" +
                plan.Deficit + "; available unassigned Peasants=" + eligiblePeasants + "; already reserved across all shops=" +
                allOutstandingTools + "; unreserved=" + unreservedPeasants + ".");

            int selectedShopInstanceId = SafeInstanceId(shop);
            int selectedShopSceneHandle = shop.gameObject.scene.handle;

            int budget = AutoBankerRules.GetRemainingBudget(bankCoins, reserve, dailyCap, spentToday);
            int price;
            CurrencyType currency;
            try { price = shop.Price; currency = shop.Currency; }
            catch (Exception ex)
            {
                SmokeError("component=PayableShop; method=Price/Currency; phase=shop-preflight", ex, null);
                Block("SHOP_COMPONENT_INTEROP_FAILURE", "component=PayableShop; method=Price/Currency; phase=shop-preflight; " + ex.GetType().Name + ": " + ex.Message);
                return;
            }
            if (price <= 0 || currency != CurrencyType.Coins)
            { SetSummary("CanPurchase", "NO"); Block("INVALID_SHOP_PRICE", "native " + shopType + " shop has invalid price=" + price + " or non-coin currency=" + currency); return; }
            if (!bankAvailable || banker == null)
            {
                SetSummary("CanPurchase", "NO");
                string reasonCode = bankReason != null && bankReason.IndexOf("island-transition", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "BANK_ISLAND_MISMATCH" : "BANK_BALANCE_UNAVAILABLE";
                Block(reasonCode, "native " + shopType + " price=" + price + "; no unique live authoritative Banker component was resolved for island=" + island +
                    "; reason=" + (bankReason ?? "unavailable") + "; saved BankerData was not used as a substitute");
                return;
            }
            SetSummary("SpendableCoins", bankAvailable ? spendableAboveReserve.ToString() : "UNKNOWN");
            if ((long)bankCoins - price < reserve)
            { SetSummary("CanPurchase", "NO"); Block("INSUFFICIENT_BANK_FUNDS", "Bank=" + bankCoins + "; Reserve=" + reserve + "; Tool=" + plan.Kind + "; Cost=" + price + "; RequiredBankBalance=" + ((long)reserve + price)); return; }
            if (Math.Max(0, dailyCap - spentToday) < price)
            { SetSummary("CanPurchase", "NO"); Block("DAILY_CAP_REACHED", "Tool=" + plan.Kind + "; Cost=" + price + "; DailyBudgetRemaining=" + budget + "; DailyBudget=" + dailyCap + "; SpentToday=" + spentToday); return; }
            if (price > budget)
            { SetSummary("CanPurchase", "NO"); Block("DAILY_CAP_REACHED", "Tool=" + plan.Kind + "; Cost=" + price + "; DailyBudgetRemaining=" + budget + "; DailyBudget=" + dailyCap); return; }
            Smoke("SMOKE-008", "PASS", "Bank=" + bankCoins + "; Reserve=" + reserve + "; cost=" + price + "; required balance=" + ((long)reserve + price) + "; eligible=" + ((long)bankCoins - price >= reserve) + ".");
            Smoke("SMOKE-009", "PASS", "DailyBudget=" + dailyCap + "; spentToday=" + spentToday + "; remaining=" + budget + "; native cost=" + price + ".");

            int plannedPurchases = AutoBankerRules.GetMaximumBatchPurchaseCount(plan.Deficit,
                eligiblePeasants, allOutstandingTools, shopMaxItems, associatedDroppables,
                bankCoins, reserve, price, budget);
            if (!AutoBankerRules.CanStartBatchToolPurchase(plan.Deficit, unreservedPeasants, shopSlotsAvailable) ||
                plannedPurchases <= 0)
            {
                Block(shopSlotsAvailable <= 0 ? "SHOP_FULL" : "BATCH_LIMIT_REACHED",
                    "no safe native purchase fits the current deficit, unreserved Peasants, actual free shop slots, Bank reserve, and daily budget");
                return;
            }

            if (!AutoBankerRules.CanStartPurchase(true,
                _ledger != null && _ledger.HasPending, AutoBankerPersistence.PersistenceReady,
                !Managers.IsP2Active && NetworkBigBoss.HasWorldAuth, bankCoins, reserve, price, budget))
            {
                Block("native transaction preconditions failed for " + plan.Kind + " at " + shopType);
                return;
            }
            SetSummary("CanPurchase", "YES (preflight; CanPay pending)");

            Player player = resolvedPlayer;
            Wallet wallet = resolvedWallet;
            if (player == null || wallet == null)
            { Block("world-authoritative Player 0 or Wallet is unavailable"); return; }

            try
            {
                string walletText = "Coins=" + wallet.Coins + "; Gems=" + wallet.Gems + "; Total=" + wallet.TotalCurrency + "; Capacity=" + wallet.TotalCapacity;
                SetSummary("PlayerWallet", walletText);
                SmokeInfo("Pre-transaction Wallet snapshot: " + walletText + ".");
            }
            catch (Exception ex)
            {
                SetSummary("PlayerWallet", "UNKNOWN");
                Block("WALLET_READ_FAILED", "Player Wallet snapshot failed before transaction: " + ex.GetType().Name + ": " + ex.Message);
                return;
            }

            int activeSceneHandle;
            try { activeSceneHandle = SceneManager.GetActiveScene().handle; }
            catch { activeSceneHandle = selectedShopSceneHandle; }
            if (_activeTransactionId != null)
            { Block("TRANSACTION_PENDING", "another AutoBanker transaction is still active; no second native Pay was started"); return; }
            BeginBatch(kingdomId, activeSceneHandle, island, day, eligiblePeasants,
                outstandingScythes, outstandingHammers, outstandingBows,
                farmerDeficit, workerDeficit, archerDeficit, bankCoins, budget,
                plan.Kind, plannedPurchases);

            using (AutoDeposit.Suspend())
            {
                ExecutePurchaseTransaction(banker, wallet, player, shop, shopType, selectedShopInstanceId,
                    selectedShopSceneHandle, price, bankCoins, reserve, budget,
                    day, spentToday, outstandingTools, associatedDroppables, eligiblePeasants, onePurchaseTestMode,
                    game, director, island);
            }
        }

        private bool TryLoadLedger(int island, int day, out int spentToday)
        {
            spentToday = 0;
            string campaignKey = AutoBankerPersistence.CurrentCampaignKey;
            if (string.IsNullOrEmpty(campaignKey))
            { Block("verified campaign sidecar identity is not available"); return false; }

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
                        "; OnePurchaseCompleted=" + loaded.TestPurchaseCompleted + ".");
                }
                else if (error == "No AutoBanker ledger exists.")
                {
                    _ledger = new AutoBankerLedger { DayIndex = day, IslandDays = new System.Collections.Generic.List<AutoBankerIslandDayLedger>() };
                    SmokeInfo("No prior AutoBanker ledger exists; initialized an empty per-island ledger for island=" + island + ", island day=" + day + ".");
                }
                else
                {
                    _ledger = null;
                    Block("campaign spending ledger could not be read: " + error);
                    return false;
                }
            }

            if (_ledger == null || !_ledger.IsValid())
            { Block("campaign spending ledger is invalid; purchases remain blocked"); return false; }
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
            bool dailyLedgerUpdated;
            string islandLedgerError;
            if (!_ledger.TryGetIslandDay(island, day, out islandLedger, out dailyLedgerUpdated, out islandLedgerError))
            {
                Block("ISLAND_LEDGER_INVALID", islandLedgerError);
                return false;
            }
            spentToday = islandLedger.DailySpent;
            if (dailyLedgerUpdated)
            {
                string saveError;
                if (!AutoBankerPersistence.TrySaveAutoBankerLedger(_ledger, out saveError))
                { Block("per-island spending ledger could not be persisted before evaluation: " + saveError); return false; }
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
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        [HideFromIl2Cpp]
        private static bool TryFindNativeShop(PayableShop.ShopType type, out PayableShop selected, out string reason)
        {
            selected = null;
            reason = "NO_ELIGIBLE_NATIVE_SHOP: no eligible native shop is active";
            string nativeTag = GetNativeShopTag(type);
            if (nativeTag == null) { reason = "UNSUPPORTED_SHOP_TYPE: only Scythe, Hammer, and Bow are accepted"; return false; }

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

            Il2CppReferenceArray<UnityEngine.Object> objects;
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<PayableShop>(), FindObjectsSortMode.None);
            }
            catch (Exception ex)
            {
                reason = FormatShopSelectionException("UnityEngine.Object", "FindObjectsByType(Il2CppType, FindObjectsSortMode)", 0, ex);
                return false;
            }
            if (objects == null)
            {
                reason = "SHOP_SCAN_FAILED: component=PayableShop; method=FindObjectsByType; phase=shop-selection; Unity returned a null object collection";
                return false;
            }

            int matchingNativeCount = 0;
            int availableCount = 0;
            int busyCount = 0;
            for (int i = 0; i < objects.Length; i++)
            {
                PayableShop shop = null;
                int instanceId = 0;
                string component = "PayableShop";
                string method = "TryCast<PayableShop>";
                try
                {
                    UnityEngine.Object nativeObject = objects[i];
                    if (nativeObject == null) continue;
                    shop = nativeObject.TryCast<PayableShop>();
                    if (shop == null) continue;
                    instanceId = SafeInstanceId(shop); // Negative Unity instance IDs are valid identities.
                    GameObject owner = shop.gameObject;
                    if (owner == null || !owner.activeInHierarchy || !shop.isActiveAndEnabled) continue;
                    Scene shopScene = owner.scene;
                    if (!shopScene.IsValid() || !shopScene.isLoaded || shopScene.handle != activeScene.handle) continue;

                    component = "GameObject";
                    method = "CompareTag";
                    if (!owner.CompareTag(nativeTag)) continue;

                    component = "ShopTag";
                    method = "GetComponent<ShopTag>";
                    ShopTag tag = owner.GetComponent<ShopTag>();
                    if (tag == null)
                    {
                        reason = "SHOP_COMPONENT_MISSING: component=ShopTag; method=GetComponent<ShopTag>; phase=shop-selection; instanceId=" + instanceId;
                        return false;
                    }
                    if (tag.type != type)
                    {
                        reason = "SHOP_TAG_TYPE_MISMATCH: component=ShopTag; method=GetComponent<ShopTag>; phase=shop-selection; instanceId=" +
                            instanceId + "; GameObject tag=" + nativeTag + "; ShopTag.type=" + tag.type + "; expected=" + type;
                        return false;
                    }

                    component = "PayableShop.itemPrefab";
                    method = "TryCast<DroppableTool>";
                    DroppableTool prefab = shop.itemPrefab == null ? null : shop.itemPrefab.TryCast<DroppableTool>();
                    if (prefab == null || shop.maxItems <= 0)
                    {
                        reason = "SHOP_INVALID: component=PayableShop; method=TryFindNativeShop; phase=shop-selection; instanceId=" +
                            instanceId + "; native tool prefab or stock capacity is invalid";
                        return false;
                    }

                    component = "PayableShop._workableBuilding";
                    method = "UnderConstruction";
                    if (GameAccess.Read<WorkableBuilding>(shop, "_workableBuilding") != null && GameAccess.Read<WorkableBuilding>(shop, "_workableBuilding").UnderConstruction)
                    {
                        reason = "SHOP_UNDER_CONSTRUCTION: component=PayableShop; method=UnderConstruction; phase=shop-selection; instanceId=" + instanceId;
                        return false;
                    }

                    matchingNativeCount++;
                    component = "PayableShop";
                    method = "HasHumanTransaction";
                    if (HasHumanTransaction(shop))
                    {
                        busyCount++;
                        continue;
                    }

                    availableCount++;
                    selected = shop;
                }
                catch (Exception ex)
                {
                    reason = FormatShopSelectionException(component, method, instanceId, ex);
                    return false;
                }
            }

            if (availableCount == 1) return true;
            selected = null;
            reason = availableCount > 1
                ? "SHOP_AMBIGUOUS: multiple active native " + type + " shops are eligible; selection is unsafe"
                : busyCount > 0
                    ? "SHOP_BUSY: matching native " + type + " shop has a human transaction in progress"
                    : "NO_ELIGIBLE_NATIVE_SHOP: no active native " + type + " shop in the active scene passed tag, ShopTag, prefab, and stock-capacity validation; matchingNativeCount=" + matchingNativeCount;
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
                default: return null;
            }
        }

        [HideFromIl2Cpp]
        private void ExecutePurchaseTransaction(Banker banker, Wallet wallet, Player player, PayableShop shop,
            PayableShop.ShopType shopType, int selectedShopInstanceId, int selectedShopSceneHandle,
            int price, int bankBefore, int reserve, int remainingBudget,
            int day, int spentToday, int outstandingToolsBefore, int associatedDroppablesBefore,
            int eligiblePeasants, bool onePurchaseTestMode, Game game, Director director, int island)
        {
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
                { Block("INVALID_NATIVE_REFERENCE", "component=PayableShop; method=" + preflightMethod + "; phase=transaction-preflight; selected native shop was destroyed"); return; }
                if (!shop.isActiveAndEnabled || !shop.gameObject.activeInHierarchy)
                { Block("SHOP_IDENTITY_CHANGED", "component=PayableShop; method=" + preflightMethod + "; phase=transaction-preflight; selected shop became inactive"); return; }
                if (HasHumanTransaction(shop))
                { Block("SHOP_BUSY", "a human transaction started after shop selection; automatic payment was withheld"); return; }
                preflightComponent = "SceneManager/PayableShop";
                preflightMethod = "GetActiveScene/Scene.handle";
                Scene transactionScene = SceneManager.GetActiveScene();
                if (!transactionScene.IsValid() || !transactionScene.isLoaded ||
                    !AutoBankerRules.IsSameNativeShopIdentity(selectedShopInstanceId, SafeInstanceId(shop),
                        selectedShopSceneHandle, shop.gameObject.scene.handle))
                { Block("SHOP_IDENTITY_CHANGED", "selected PayableShop identity or active scene changed before transaction start; expected instance=" +
                    selectedShopInstanceId + ", scene=" + selectedShopSceneHandle + "; actual instance=" + SafeInstanceId(shop) +
                    ", scene=" + shop.gameObject.scene.handle + ", activeScene=" + (transactionScene.IsValid() ? transactionScene.handle.ToString() : "invalid")); return; }
            }
            catch (Exception ex)
            {
                SmokeError("component=" + preflightComponent + "; method=" + preflightMethod + "; phase=transaction-preflight", ex, _activeTransactionId);
                Block("TRANSACTION_PREFLIGHT_FAILED", "component=" + preflightComponent + "; method=" + preflightMethod +
                    "; phase=transaction-preflight; native state changed or became inaccessible: " + ex.GetType().Name + ": " + ex.Message);
                return;
            }

            int bankAfter;
            if (!AutoBankerRules.TryCalculateBankDebit(bankBefore, reserve, price, out bankAfter) ||
                price > remainingBudget || (long)spentToday + price > AutoBankerRules.AbsoluteDailyCoinCap)
            { Block("live Banker balance or remaining daily budget cannot cover the full native price"); return; }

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

            if (!AutoBankerRules.CanTemporarilyCreditWallet(walletTotalBefore, walletCapacity, price))
            { Block("temporary native payment bridge would exceed Wallet.TotalCapacity"); return; }
            if (walletCoinsBefore < 0 || walletGemsBefore < 0 || walletTotalBefore < 0)
            { Block("Player Wallet reported a negative balance"); return; }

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
                Block("transaction reservation could not be persisted before payment: " + persistError);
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
                    RollbackBeforePay(banker, wallet, bankBefore, bankAfter, walletCoinsBefore,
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
                shop.Pay();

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
                int createdToolCount = -1;
                int associatedDroppablesAfter = -1;
                paymentComponent = "Droppable";
                paymentMethod = "TryCountUnclaimedToolsForShop";
                paymentPhase = "post-Pay-product-reconciliation";
                bool stockReconciled = TryCountUnclaimedToolsForShop(shop, out createdToolCount, out associatedDroppablesAfter, out observation.CallbackError);
                bool authenticTool = false;
                if (observation.CallbackCount == 1)
                {
                    paymentComponent = "DroppableTool";
                    paymentMethod = "IsAuthenticShopTool";
                    authenticTool = IsAuthenticShopTool(shop, observation.Item, out observation.CallbackError);
                    Smoke("SMOKE-024", authenticTool ? "PASS" : "FAIL", authenticTool
                        ? "OnItemBought item is the native shop's active, unpicked DroppableTool; InstanceId=" + GetItemInstanceId(observation.Item) + "; Type=" + observation.Item.GetType().FullName + "."
                        : "Generated item validation failed: " + observation.CallbackError, _activeTransactionId, true);
                }
                else if (observation.CallbackCount > 1)
                    Smoke("SMOKE-024", "FAIL", "More than one OnItemBought item was reported for one transaction; callbackCount=" +
                        observation.CallbackCount + "; item identity is ambiguous.", _activeTransactionId, true);
                bool exactlyOneNewTool = stockReconciled &&
                    AutoBankerRules.IsSingleStockItemDelta(outstandingToolsBefore, createdToolCount,
                        associatedDroppablesBefore, associatedDroppablesAfter);
                Smoke("SMOKE-026", exactlyOneNewTool && authenticTool &&
                    bankDebitedExactly && walletRestored ? "PASS" : "FAIL",
                    "reconcile: callbacks=" + observation.CallbackCount + "; toolsBefore=" + outstandingToolsBefore +
                    "; toolsAfter=" + (stockReconciled ? createdToolCount.ToString() : "UNKNOWN") +
                    "; associatedBefore=" + associatedDroppablesBefore + "; associatedAfter=" +
                    (stockReconciled ? associatedDroppablesAfter.ToString() : "UNKNOWN") + "; exactlyOneNewTool=" + exactlyOneNewTool +
                    "; bankExact=" + bankDebitedExactly +
                    "; walletRestored=" + walletRestored + ".", _activeTransactionId, true);
                if (AutoBankerRules.IsConfirmedSingleToolPurchase(observation.CallbackCount, authenticTool,
                    outstandingToolsBefore, createdToolCount, associatedDroppablesBefore, associatedDroppablesAfter,
                    GetItemInstanceId(observation.Item), bankDebitedExactly, walletRestored))
                {
                    SetSummary("Bank", GameAccess.Read<int>(banker, "_stashedCoins"));
                    SetSummary("PlayerWallet", "Coins=" + wallet.Coins + "; Gems=" + wallet.Gems +
                        "; Total=" + wallet.TotalCurrency + "; Capacity=" + wallet.TotalCapacity);
                    CommitConfirmedPurchase(price, day, pendingLedger, GameAccess.Read<int>(banker, "_stashedCoins"), wallet.Coins,
                        wallet.Gems, wallet.TotalCurrency, shopType, selectedShopInstanceId, transactionTime,
                        outstandingToolsBefore, createdToolCount, associatedDroppablesBefore,
                        associatedDroppablesAfter, eligiblePeasants, reserve, onePurchaseTestMode);
                    return;
                }

                string reason = observation.CallbackCount == 0
                    ? "native Pay returned without a synchronous OnItemBought item confirmation"
                    : observation.CallbackCount > 1
                        ? "native OnItemBought fired more than once for one Pay call"
                        : observation.CallbackError ?? (!stockReconciled
                            ? "native unclaimed stock could not be reconciled after Pay"
                            : !exactlyOneNewTool
                                ? "native Pay did not add exactly one unclaimed DroppableTool and one associated Droppable to the selected shop"
                                : "OnItemBought did not return one valid DroppableTool");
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
                catch (Exception ex) { LogWarning("native shop interactingPlayer cleanup failed: " + ex.GetType().Name); }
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
        private static bool IsAuthenticShopTool(PayableShop shop, Droppable item, out string reason)
        {
            reason = null;
            if (shop == null || item == null || item.gameObject == null)
            { reason = "OnItemBought returned a null shop item"; return false; }
            DroppableTool tool = item.TryCast<DroppableTool>();
            DroppableTool prefab = shop.itemPrefab == null ? null : shop.itemPrefab.TryCast<DroppableTool>();
            if (tool == null || prefab == null)
            { reason = "OnItemBought item or native shop prefab is not a DroppableTool"; return false; }
            try
            {
                if (tool.GetType() != prefab.GetType())
                { reason = "OnItemBought tool type does not match the selected native shop prefab"; return false; }
                if (item.parentShopRef != shop)
                { reason = "OnItemBought tool is not linked to the selected native shop"; return false; }
                if (item.pickedUp || !item.gameObject.activeInHierarchy)
                { reason = "OnItemBought tool is not active and awaiting Peasant pickup"; return false; }
                if (item.GetInstanceID() == 0)
                { reason = "OnItemBought tool has an invalid zero Unity instance ID"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                reason = "INVALID_NATIVE_REFERENCE: component=DroppableTool; method=IsAuthenticShopTool; phase=product-validation; " +
                    ex.GetType().FullName + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                return false;
            }
        }

        [HideFromIl2Cpp]
        private bool TryCountUnclaimedNativeTools(out int scythes, out int hammers, out int bows,
            out int totalTools, out string reason)
        {
            scythes = 0;
            hammers = 0;
            bows = 0;
            totalTools = 0;
            reason = null;
            System.Collections.Generic.HashSet<int> seenInstanceIds = _nativeToolInstanceIds ??
                (_nativeToolInstanceIds = new System.Collections.Generic.HashSet<int>());
            seenInstanceIds.Clear();
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                var items = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Droppable>(), FindObjectsSortMode.None);
                if (items == null)
                { reason = "Unity returned no Droppable collection while reconciling native tool inventory"; return false; }
                for (int i = 0; i < items.Length; i++)
                {
                    Droppable item = items[i] == null ? null : items[i].TryCast<Droppable>();
                    if (item == null || item.gameObject == null || !item.gameObject.activeInHierarchy || item.pickedUp) continue;
                    DroppableTool tool = item.TryCast<DroppableTool>();
                    if (tool == null) continue;
                    PayableShop owner = item.parentShopRef;
                    if (owner == null || owner.gameObject == null) continue;

                    string ownerTag = owner.gameObject.tag;
                    if (ownerTag != "ShopScythe" && ownerTag != "ShopHammer" && ownerTag != "ShopBow") continue;
                    int itemId = item.GetInstanceID();
                    if (itemId == 0)
                    { reason = "PENDING_TOOLS_UNKNOWN: active native shop-linked DroppableTool has zero Unity instance ID; inventory identity is ambiguous"; return false; }
                    if (!seenInstanceIds.Add(itemId)) continue;
                    ShopTag tag = owner.GetComponent<ShopTag>();
                    if (tag == null)
                    { reason = "NATIVE_SHOP_TAG_MISSING: a pending native tool owner has GameObject tag=" + ownerTag; return false; }
                    if (ownerTag == "ShopScythe" && tag.type != PayableShop.ShopType.Scythe ||
                        ownerTag == "ShopHammer" && tag.type != PayableShop.ShopType.Hammer ||
                        ownerTag == "ShopBow" && tag.type != PayableShop.ShopType.Bow)
                    { reason = "NATIVE_SHOP_TAG_MISMATCH: pending tool owner tag=" + ownerTag + "; ShopTag.type=" + tag.type; return false; }

                    totalTools++;
                    if (tag.type == PayableShop.ShopType.Scythe) scythes++;
                    else if (tag.type == PayableShop.ShopType.Hammer) hammers++;
                    else if (tag.type == PayableShop.ShopType.Bow) bows++;
                }
                return true;
            }
            catch (Exception ex)
            {
                scythes = hammers = bows = totalTools = 0;
                reason = "PENDING_TOOLS_UNKNOWN: component=DroppableTool; method=FindObjectsByType/TryCountUnclaimedNativeTools; phase=tool-stock; " +
                    ex.GetType().FullName + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                return false;
            }
            finally { seenInstanceIds.Clear(); }
        }

        [HideFromIl2Cpp]
        private bool TryCountUnclaimedToolsForShop(PayableShop shop, out int count, out int associatedDroppables, out string reason)
        {
            count = 0;
            associatedDroppables = 0;
            reason = null;
            if (shop == null)
            { reason = "selected PayableShop is unavailable"; return false; }

            System.Collections.Generic.HashSet<int> seenInstanceIds = _shopDroppableInstanceIds ??
                (_shopDroppableInstanceIds = new System.Collections.Generic.HashSet<int>());
            seenInstanceIds.Clear();
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                var items = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Droppable>(), FindObjectsSortMode.None);
                if (items == null)
                { reason = "Unity returned no Droppable object collection"; return false; }
                for (int i = 0; i < items.Length; i++)
                {
                    Droppable item = items[i] == null ? null : items[i].TryCast<Droppable>();
                    if (item == null || item.gameObject == null || !item.gameObject.activeInHierarchy || item.pickedUp)
                        continue;
                    if (item.parentShopRef != shop) continue;
                    int itemId = item.GetInstanceID();
                    if (itemId == 0)
                    { reason = "PENDING_TOOLS_UNKNOWN: selected native shop has an active Droppable with zero Unity instance ID"; return false; }
                    if (!seenInstanceIds.Add(itemId)) continue;
                    associatedDroppables++;
                    if (item.TryCast<DroppableTool>() != null) count++;
                }
                return true;
            }
            catch (Exception ex)
            {
                count = 0;
                associatedDroppables = 0;
                reason = "PENDING_TOOLS_UNKNOWN: component=Droppable; method=FindObjectsByType/TryCountUnclaimedToolsForShop; phase=tool-stock; " +
                    ex.GetType().FullName + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                return false;
            }
            finally { seenInstanceIds.Clear(); }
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
                LogBatchPurchase(pendingLedger, shopType, price, actualBank, actualWalletCoins,
                    outstandingToolsBefore, outstandingToolsAfter, associatedDroppablesBefore,
                    associatedDroppablesAfter, "UNCOMMITTED");
                Smoke("SMOKE-027", "FAIL", "Native tool and Bank debit are confirmed, but completed spend and one-shot latch could not be persisted: " +
                    saveError + "; pending reservation retained to prevent retry.", _activeTransactionId, true);
                Smoke("SMOKE-028", "PASS", "Native payment and exactly one authentic DroppableTool were confirmed; ledger commit failed, so the persisted pending reservation still locks retries.",
                    _activeTransactionId, true);
                Block("PERSISTENCE_NOT_READY", "one tool and the Bank debit were confirmed, but the completed ledger could not be saved; pending reservation retained: " + saveError);
                return;
            }
            _ledger = completed;
            _lastPurchaseBlock = null;
            int dailyCap = Math.Max(0, Math.Min(AutoBankerRules.AbsoluteDailyCoinCap, Plugin.DailySpendingCap.Value));
            int dailyRemaining = AutoBankerRules.GetRemainingBudget(actualBank, reserve, dailyCap, islandLedger.DailySpent);
            _batchRemainingBudget = dailyRemaining;
            SetSummary("Bank", actualBank);
            SetSummary("PlayerWallet", "Coins=" + actualWalletCoins + "; Gems=" + actualWalletGems + "; Total=" + actualWalletTotal);
            SetSummary("DailyBudgetRemaining", dailyRemaining + " / " + dailyCap + " (island=" + island + ", island-day spend=" + islandLedger.DailySpent + ")");
            SetSummary("CanPurchase", onePurchaseTestMode ? "NO (one-purchase test complete)" : "YES (reevaluation scheduled)");
            SetSummary("BlockingReason", "NONE (purchase completed)");
            SetSummary("LastTransaction", _activeTransactionId + " (CONFIRMED; " + pendingLedger.PendingShopType + ")");
            Smoke("SMOKE-027", "PASS", "Completed per-island transaction ledger persisted; island=" + island +
                "; islandDay=" + day + "; DailySpent=" + islandLedger.DailySpent + "; OnePurchaseTestCompleted=" + completed.TestPurchaseCompleted + ".", _activeTransactionId, true);
            Smoke("SMOKE-028", "PASS", "PURCHASE_CONFIRMED: native payment, exactly one authentic DroppableTool, exact Banker debit, restored Wallet, and ledger commit verified; Bank=" + actualBank +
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
                "; PeasantsAvailable=" + eligiblePeasants + "; DailySpent=" + islandLedger.DailySpent +
                "; DailyRemaining=" + dailyRemaining + "; TransactionId=" + _activeTransactionId +
                "; Result=PURCHASE_CONFIRMED");
            _purchaseConfirmedThisTick = true;
            _batchStopReason = null;
            _nextCheck = Time.unscaledTime + BatchTransactionCooldownSeconds;
        }

        [HideFromIl2Cpp]
        private void RollbackBeforePay(Banker banker, Wallet wallet, int bankBefore, int bankAfter,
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
                    return;
                }
                _ledger = CloneLedger(pendingLedger);
                Smoke("SMOKE-026", "FAIL", "Money was restored before Pay, but persisted transaction reservation remains unresolved.", _activeTransactionId, true);
                Smoke("SMOKE-027", "FAIL", "Reservation cleanup could not be persisted: " + saveError, _activeTransactionId, true);
                Smoke("SMOKE-028", "SKIP", "Native Pay was not invoked; no purchase was completed.", _activeTransactionId, true);
                Block("PERSISTENCE_NOT_READY", reason + "; money was restored, but reservation cleanup could not be persisted: " + saveError);
                return;
            }

            _ledger = CloneLedger(pendingLedger);
            Smoke("SMOKE-026", "FAIL", "Pre-Pay rollback incomplete; Bank restored=" + bankRestored +
                "; Wallet restored=" + walletRestored + "; transaction reservation retained.", _activeTransactionId, true);
            Smoke("SMOKE-027", "SKIP", "Daily spend was not committed; unresolved reservation prevents retry.", _activeTransactionId, true);
            Smoke("SMOKE-028", "SKIP", "Native Pay was not invoked; no purchase was completed.", _activeTransactionId, true);
            Block("PREPAY_ROLLBACK_FAILED", reason + "; pre-Pay rollback incomplete (Bank restored=" + bankRestored +
                ", Wallet restored=" + walletRestored + "); reservation retained and no retry will occur");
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
        private static void LogNativeShopDiscovery()
        {
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<PayableShop>(), FindObjectsSortMode.None);
                if (objects == null)
                {
                    Smoke("SMOKE-015", "UNKNOWN", "Unity returned no PayableShop collection; ShopScythe/ShopHammer/ShopBow are UNKNOWN.");
                    SetSummary("ShopFound", "UNKNOWN (PayableShop scan unavailable)");
                    return;
                }

                int scythes = 0, hammers = 0, bows = 0;
                var details = new System.Collections.Generic.List<string>();
                for (int i = 0; i < objects.Length; i++)
                {
                    PayableShop shop = objects[i] == null ? null : objects[i].TryCast<PayableShop>();
                    if (shop == null || shop.gameObject == null) continue;
                    string matchedTag = null;
                    try
                    {
                        if (shop.gameObject.CompareTag("ShopScythe")) { matchedTag = "ShopScythe"; scythes++; }
                        else if (shop.gameObject.CompareTag("ShopHammer")) { matchedTag = "ShopHammer"; hammers++; }
                        else if (shop.gameObject.CompareTag("ShopBow")) { matchedTag = "ShopBow"; bows++; }
                    }
                    catch { }
                    if (matchedTag == null) continue;

                    string type = "UNKNOWN";
                    string busy = "UNKNOWN";
                    string prefab = "UNKNOWN";
                    string price = "UNKNOWN";
                    try
                    {
                        ShopTag tag = shop.GetComponent<ShopTag>();
                        if (tag != null) type = tag.type.ToString();
                        busy = HasHumanTransaction(shop).ToString();
                        DroppableTool tool = shop.itemPrefab == null ? null : shop.itemPrefab.TryCast<DroppableTool>();
                        prefab = tool == null ? "INVALID" : tool.GetType().FullName;
                        price = shop.Price + " " + shop.Currency;
                    }
                    catch (Exception ex) { details.Add(matchedTag + " id=" + SafeInstanceId(shop) + " details=ERROR(" + ex.GetType().Name + ")"); continue; }

                    details.Add(matchedTag + " id=" + SafeInstanceId(shop) + " active=" + shop.isActiveAndEnabled +
                        "/" + shop.gameObject.activeInHierarchy + " busy=" + busy + " ShopTag.type=" + type +
                        " price=" + price + " prefab=" + prefab + " maxItems=" + shop.maxItems +
                        " CanPay=UNKNOWN(until transaction)");
                }

                string found = "ShopScythe=" + scythes + "; ShopHammer=" + hammers + "; ShopBow=" + bows +
                    (details.Count == 0 ? "; no matching active PayableShop instances found" : "; " + string.Join(" | ", details.ToArray()));
                SetSummary("ShopFound", found);
                Smoke("SMOKE-015", "PASS", "Unity PayableShop discovery completed; " + found + ".");
            }
            catch (Exception ex)
            {
                SetSummary("ShopFound", "UNKNOWN (scan exception)");
                Smoke("SMOKE-015", "UNKNOWN", "PayableShop discovery threw " + ex.GetType().Name + ": " + ex.Message, null, true);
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
        private static void SmokeInfo(string detail)
        {
            try { if (Plugin.SmokeLog != null) Plugin.SmokeLog.Info(detail); }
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

        private static bool TryCountAvailablePeasants(out int count)
        {
            count = 0;
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Peasant>(), FindObjectsSortMode.None);
                if (objects == null) return false;
                for (int i = 0; i < objects.Length; i++)
                {
                    Peasant peasant = objects[i] == null ? null : objects[i].TryCast<Peasant>();
                    if (peasant == null || peasant.gameObject == null || !peasant.isActiveAndEnabled || !peasant.gameObject.activeInHierarchy) continue;
                    GameObject go = peasant.gameObject;
                    if (go.GetComponent<Farmer>() != null || go.GetComponent<Worker>() != null ||
                        go.GetComponent<Archer>() != null || go.GetComponent<Knight>() != null) continue;
                    count++;
                }
                return true;
            }
            catch (Exception ex) { SmokeError("component=Peasant; method=FindObjectsByType/TryCountAvailablePeasants; phase=population-count; count remains UNKNOWN", ex, null); count = 0; return false; }
        }

        private static bool TryCountActiveArchers(out int count)
        {
            count = 0;
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Archer>(), FindObjectsSortMode.None);
                if (objects == null) return false;
                var seen = new System.Collections.Generic.HashSet<int>();
                for (int i = 0; i < objects.Length; i++)
                {
                    Archer archer = objects[i] == null ? null : objects[i].TryCast<Archer>();
                    if (archer == null || archer.gameObject == null || !archer.isActiveAndEnabled ||
                        !archer.gameObject.activeInHierarchy) continue;
                    seen.Add(archer.GetInstanceID());
                }
                count = seen.Count;
                return true;
            }
            catch (Exception ex) { SmokeError("component=Archer; method=FindObjectsByType/TryCountActiveArchers; phase=population-count; count remains UNKNOWN", ex, null); count = 0; return false; }
        }

        private static bool TryCountUsableFarmPlots(Kingdom kingdom, out int plots)
        {
            plots = 0;
            if (kingdom == null || kingdom.Farmlands == null) return false;
            try
            {
                var farmlands = kingdom.Farmlands;
                int count = farmlands.Count;
                if (count < 0) return false;
                var array = new Il2CppReferenceArray<Farmland>(count);
                farmlands.CopyTo(array, 0);
                for (int i = 0; i < array.Length; i++)
                {
                    Farmland farmland = array[i];
                    if (farmland == null || farmland.gameObject == null || !farmland.gameObject.activeInHierarchy) continue;
                    if (!farmland.farmable || farmland.farmhouse == null) continue;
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
            int farmersDeficit, int workersDeficit, int archersDeficit, int bank,
            int dailyRemaining, AutoBankerPurchaseKind firstKind, int plannedPurchases)
        {
            if (_batchActive) return;
            _batchActive = true;
            _batchKingdomId = kingdomId;
            _batchSceneHandle = sceneHandle;
            _batchIsland = island;
            _batchDay = day;
            _batchConfirmedPurchases = 0;
            _batchSpentCoins = 0;
            _batchPlannedPurchases = plannedPurchases;
            _batchRemainingDeficit = AutoBankerRules.TotalDeficit(farmersDeficit, workersDeficit, archersDeficit);
            _batchRemainingBudget = dailyRemaining;
            _batchStopReason = null;
            SmokeInfo("AUTOBANKER BATCH START Island=" + island + "; Day=" + day +
                "; Peasants=" + peasants + "; OutstandingScythes=" + outstandingScythes +
                "; OutstandingHammers=" + outstandingHammers + "; OutstandingBows=" + outstandingBows +
                "; FarmersDeficit=" + farmersDeficit + "; WorkersDeficit=" + workersDeficit +
                "; ArchersDeficit=" + archersDeficit + "; AvailableBank=" + bank +
                "; DailyRemaining=" + dailyRemaining + "; PlannedPurchases=" + firstKind + " x" + plannedPurchases +
                " (serial; reevaluated after every confirmed transaction); SceneHandle=" + sceneHandle + ".");
        }

        [HideFromIl2Cpp]
        private void LogBatchPurchase(AutoBankerLedger pendingLedger, PayableShop.ShopType shopType,
            int price, int bankAfter, int walletAfter, int toolsBefore, int toolsAfter,
            int associatedBefore, int associatedAfter, string ledgerSpent)
        {
            SmokeInfo("AUTOBANKER BATCH PURCHASE TransactionId=" + pendingLedger.PendingToken +
                "; Tool=" + shopType + "; Shop=" + GetNativeShopTag(shopType) +
                "; Price=" + price + "; BankBefore=" + pendingLedger.PendingStartingBalance +
                "; BankAfter=" + bankAfter + "; WalletBefore=" + pendingLedger.PendingStartingPlayerCoins +
                "; WalletAfter=" + walletAfter + "; CallbackConfirmed=true; ToolConfirmed=true" +
                "; ToolsBefore=" + toolsBefore + "; ToolsAfter=" + toolsAfter +
                "; AssociatedBefore=" + associatedBefore + "; AssociatedAfter=" + associatedAfter +
                "; LedgerSpent=" + ledgerSpent + ".");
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
                "; RemainingBudget=" + _batchRemainingBudget +
                "; ReasonStopped=" + stopped + ".");
            _batchActive = false;
            _batchStopReason = null;
            _batchKingdomId = 0;
            _batchSceneHandle = 0;
            _batchIsland = -1;
            _batchDay = -1;
            _batchPlannedPurchases = 0;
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
                case "DAILY_CAP_REACHED":
                case "INSUFFICIENT_DAILY_BUDGET": return "DAILY_CAP_REACHED";
                case "BATCH_LIMIT_REACHED": return "BATCH_LIMIT_REACHED";
                case "TEST_PURCHASE_ALREADY_COMPLETED": return "BATCH_LIMIT_REACHED";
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
            if (string.Equals(_lastPurchaseBlock, reasonCode + ": " + reason, StringComparison.Ordinal)) return;
            _lastPurchaseBlock = reasonCode + ": " + reason;
            SetSummary("BlockingReason", reasonCode + ": " + reason);
            SetSummary("CanPurchase", "NO");
            if (Plugin.SmokeLog != null) Plugin.SmokeLog.Blocked(reasonCode, reason, _activeTransactionId);
            LogWarning("purchase blocked [" + reasonCode + "]: " + reason);
        }

        private static void LogInfo(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogInfo("AutoBanker: " + message); }

        private static void LogWarning(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("AutoBanker: " + message); }
    }
}

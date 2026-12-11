using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class VillageHUDRenderer
    {
        private const float StatisticsRefreshSeconds = HudLayoutRules.PopulationRefreshSeconds;
        private const float WarningIntervalSeconds = 15f;
        private static float _nextStatisticsRefresh;
        private static float _nextCurrencyRefresh;
        private static float _nextBankRefresh;
        private static float _nextFarmRefresh;
        private static float _nextSceneObjectDiscovery;
        private static float _nextWarning;
        private static string _lastWarning;
        private static string _peasantsLine = "Villagers --";
        private static string _farmerLine = "Farmers --";
        private static string _knightLine = "Knights --";
        private static string _pikeLine = "Pikes --";
        private static string _archerLine = "Archers --";
        private static string _archerSidesLine = "  Free · Left -- · Right --";
        private static string _archerKnightLine = "  With knights --";
        private static string _workerCountLine = "Builders -- / 100";
        private static string _currencyLine = "Coins -- · Gems --";
        private static string _workerSideLine = "  Left -- · Right --";
        private static string _workerAvailabilityLine = "  Busy -- · Free --";
        private static string _farmLine = "Plots -- · Farms --";
        private static string _bakeryLine;
        private static string _toolLineOne = "Tools · Bows -- · Hammers --";
        private static string _toolLineTwo = "       Scythes -- · Pikes --";
        private static string _toolCompactLine = "Bows -- · Hammers --";
        private static string _toolCompactLineTwo = "Scythes -- · Pikes --";
        private static string _otherToolLine;
        private static string _jobsLine = "Jobs --";
        private static string _cliffSideLine = "Cliff: —";
        private static string _wallIntegrityLine = "Walls · L -- · R --";
        private static string _wallLossLine = "Observed losses · L -- · R --";
        private static string _bankLine = "Bank --";
        private static string _automationLine = "AutoBuy OFF · Deposit ON";
        private static int _automationState = -1;
        private static string _automationBlockCode;
        private static string _text;
        private static string _lastDiagnosticState;
        private static string _lastArcherDiagnosticState;
        private static string _lastPikeDiagnosticState;
        private static string _lastCliffDiagnosticState;
        private static bool _ready;
        private static bool _sceneReady;
        private static bool _lastDetailedMode;
        private static int _sceneIsland = -1;
        private static int _sceneKingdomId;
        private static int _cliffSampleAttempts;
        private static float _nextCliffRetry;
        private static Il2CppReferenceArray<UnityEngine.Object> _peasants;
        private static Il2CppReferenceArray<UnityEngine.Object> _ninjas;
        private static Il2CppReferenceArray<UnityEngine.Object> _farmhouses;
        private static Il2CppReferenceArray<UnityEngine.Object> _toolShops;
        private static Il2CppReferenceArray<Worker> _workerSnapshot;
        private static Il2CppReferenceArray<Archer> _archerSnapshot;
        private static Il2CppReferenceArray<Pikeman> _pikemanSnapshot;
        private static Il2CppReferenceArray<Wall> _wallSnapshot;
        private static int _workerSnapshotCount;
        private static int _archerSnapshotCount;
        private static int _pikemanSnapshotCount;
        private static int _wallSnapshotCount;
        private static int _lastLeftWallDiagnosticId = int.MinValue;
        private static int _lastLeftWallDiagnosticHp = int.MinValue;
        private static int _lastLeftWallDiagnosticMax = int.MinValue;
        private static int _lastRightWallDiagnosticId = int.MinValue;
        private static int _lastRightWallDiagnosticHp = int.MinValue;
        private static int _lastRightWallDiagnosticMax = int.MinValue;
        private static float _nextWallHealthDiagnostic;
        private static string _pendingWallHealthDiagnostic;
        private static readonly string[] _textInputSnapshot = new string[23];
        private static readonly string[] _previousTextInputSnapshot = new string[23];
        private static readonly HashSet<int> _seenArcherIds = new HashSet<int>();
        private static readonly HashSet<int> _pikemanIds = new HashSet<int>();
        private static readonly HashSet<int> _ninjaIds = new HashSet<int>();
        private static readonly HashSet<int> _seenShopIds = new HashSet<int>();
        private static readonly HashSet<int> _seenPortalIds = new HashSet<int>();
        private static bool _hasTextInputSnapshot;

        internal static bool SceneReady { get { return _sceneReady; } }

        internal static bool CanReplaceDayClockStatus
        {
            get
            {
                return HudParityRules.ShouldReplaceDayClockStatus(
                    Plugin.EnableHUD != null && Plugin.EnableHUD.Value,
                    Plugin.VillageHudVisible != null && Plugin.VillageHudVisible.Value,
                    _ready);
            }
        }

        internal static bool ReadLegacyVisible(string configDirectory, bool fallback)
        { return string.Equals(ReadLegacyValue(configDirectory, "Visible", fallback ? "true" : "false"), "true", StringComparison.OrdinalIgnoreCase); }

        internal static int ReadLegacyX(string configDirectory, int fallback)
        { return ReadLegacyInt(configDirectory, "X", fallback); }

        internal static int ReadLegacyY(string configDirectory, int fallback)
        { return ReadLegacyInt(configDirectory, "Y", fallback); }

        internal static int ReadLegacyFontSize(string configDirectory, int fallback)
        { return ReadLegacyInt(configDirectory, "FontSize", fallback); }

        internal static void Tick(Kingdom kingdom, Game game, int islandIndex)
        {
            if (!Plugin.DiagnosticsRunVillageHUD)
            {
                if (_ready || _sceneReady) HideForUnavailableScene();
                return;
            }
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.VillageHudSampling))
            {
            int kingdomId;
            HudSceneBlockReason blockReason;
            string blockDetail;
            if (!CanReadPlayableScene(kingdom, game, islandIndex, out kingdomId, out blockReason, out blockDetail))
            {
                ReportDiagnostic("scene-blocked:" + blockReason,
                    "VillageHUD scene gate closed: " + blockReason + (string.IsNullOrEmpty(blockDetail) ? string.Empty : " (" + blockDetail + ")"));
                HideForUnavailableScene();
                return;
            }
            bool contextChanged = !_sceneReady || _sceneIsland != islandIndex || _sceneKingdomId != kingdomId;
            if (HudParityRules.ShouldInvalidateSnapshot(_sceneReady, _sceneIsland, islandIndex, _sceneKingdomId, kingdomId))
            {
                ResetSnapshot();
                _sceneReady = false;
                _ready = false;
            }
            if (!_sceneReady)
                ReportDiagnostic("scene-ready:" + islandIndex + ":" + kingdomId,
                    "VillageHUD gameplay context ready: island=" + islandIndex + ", kingdom=" + kingdomId + ".");
            _sceneReady = true;
            _sceneIsland = islandIndex;
            _sceneKingdomId = kingdomId;
            if (contextChanged)
            {
                ClearSceneObjectCache();
                _cliffSampleAttempts = 1;
                _nextCliffRetry = Time.unscaledTime + 2f;
                SampleCliffSide(kingdom);
            }
            else if (_cliffSampleAttempts == 1 && Time.unscaledTime >= _nextCliffRetry)
            {
                _cliffSampleAttempts = 2;
                SampleCliffSide(kingdom);
            }

            if (Plugin.EnableHUD == null || !Plugin.EnableHUD.Value ||
                Plugin.VillageHudVisible == null || !Plugin.VillageHudVisible.Value)
            {
                if (_ready) BankBalanceResolver.Reset();
                _ready = false;
                ReportDiagnostic("settings-disabled", "VillageHUD suppressed by its enabled/visibility configuration.");
                return;
            }
            try
            {
                bool wasReady = _ready;
                _ready = true;
                UpdateAutomationState();
                if (!wasReady)
                    ReportDiagnostic("renderer-ready:" + islandIndex + ":" + kingdomId,
                        "VillageHUD renderer ready; native snapshot sampling started.");
                float now = Time.unscaledTime;
                bool sampleDue = false;
                if (now >= _nextCurrencyRefresh)
                {
                    _nextCurrencyRefresh = now + HudLayoutRules.CurrencyRefreshSeconds;
                    SampleCurrency(kingdom);
                    sampleDue = true;
                }
                if (now >= _nextBankRefresh)
                {
                    _nextBankRefresh = now + HudLayoutRules.BankRefreshSeconds;
                    SampleBank(kingdom, game, islandIndex);
                    sampleDue = true;
                }
                if (now >= _nextStatisticsRefresh)
                {
                    _nextStatisticsRefresh = now + StatisticsRefreshSeconds;
                    SampleStatistics(kingdom);
                    SampleWallIntegrity(kingdom);
                    sampleDue = true;
                }

                if (now >= _nextFarmRefresh)
                {
                    _nextFarmRefresh = now + HudLayoutRules.FarmRefreshSeconds;
                    SampleFarms();
                    sampleDue = true;
                }

                bool detailedMode = Plugin.VillageHudDetailedMode != null && Plugin.VillageHudDetailedMode.Value;
                bool layoutChanged = detailedMode != _lastDetailedMode;
                if ((sampleDue || layoutChanged || _text == null) &&
                    (RenderedInputsChanged(detailedMode) || _text == null)) RebuildText();
            }
            catch (Exception ex)
            {
                _ready = false;
                ReportWarning("VillageHUD refresh failed: " + ex.GetType().Name + ": " + ex.Message);
            }
            }
        }

        internal static void OnGUI()
        {
            if (!Plugin.DiagnosticsRunVillageHUD) return;
            Event current = Event.current;
            if (current == null || current.type != EventType.Repaint) return;
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.VillageHudRendering))
            {
            string renderBlock = HudParityRules.VillageRenderBlockReason(
                Plugin.EnableHUD != null && Plugin.EnableHUD.Value,
                Plugin.VillageHudVisible != null && Plugin.VillageHudVisible.Value,
                _ready);
            if (renderBlock != null)
            {
                return;
            }
            int maximumWidth = Math.Max(1, Math.Min(HudLayoutRules.VillageHudWidth, Screen.width - 40));
            bool detailedMode = Plugin.VillageHudDetailedMode != null && Plugin.VillageHudDetailedMode.Value;
            float hudScale = Plugin.VillageHudScale == null ? 1f : Mathf.Clamp(Plugin.VillageHudScale.Value, 0.75f, 1.5f);
            int requestedFontSize = detailedMode
                ? Plugin.VillageHudFontSize.Value
                : VillageHudTextRules.CompactFontSize(Plugin.VillageHudFontSize.Value);
            requestedFontSize = Mathf.Clamp(Mathf.RoundToInt(requestedFontSize * hudScale), 1, 36);
            if (!string.IsNullOrEmpty(_text))
            {
                int fontSize = HudLayoutRules.FitVillageFontSize(requestedFontSize,
                    maximumWidth, Screen.height, _text);
                Texture2D texture = PixelTextRenderer.VillageTexture(_text, fontSize, maximumWidth);
                if (texture != null)
                {
                    int x, y;
                    const int padding = 8;
                    HudLayoutRules.ClampVillageHudOrigin(Plugin.VillageHudX.Value, Plugin.VillageHudY.Value,
                        texture.width + padding * 2, texture.height + padding * 2,
                        Screen.width, Screen.height, out x, out y);
                    HudPanelBounds village = HudLayoutRules.VillageHud(x, y,
                        texture.width + padding * 2, texture.height + padding * 2);
                    HudPanelBounds clock = HudLayoutRules.DayClock(Screen.width, Screen.height);
                    if (!HudLayoutRules.Overlaps(village, clock))
                    {
                        PixelTextRenderer.DrawPanel(new Rect(x, y, village.Width, village.Height));
                        bool drew = PixelTextRenderer.DrawVillageLabel(x + padding, y + padding, _text, fontSize, maximumWidth);
                        if (drew && !string.Equals(_lastDiagnosticState, "render-call-complete", StringComparison.Ordinal))
                            ReportDiagnostic("render-call-complete",
                                "VillageHUD statistics draw completed through the pixel renderer; texture=" + texture.width + "x" + texture.height + ", panel=" + x + "," + y + ".");
                    }
                }
            }

            int moneyWidth = HudLayoutRules.MoneyHudMaximumWidth(Screen.width);
            int configuredMoneyFont = Mathf.Clamp(Mathf.RoundToInt(
                (Plugin.VillageHudFontSize == null ? 18 : Plugin.VillageHudFontSize.Value) * hudScale), 1, 36);
            configuredMoneyFont = HudLayoutRules.FitVillageFontSize(configuredMoneyFont, moneyWidth,
                Screen.height, _bankLine + "\n" + _currencyLine + "\n" + _automationLine);
            Texture2D bankTexture = PixelTextRenderer.BankTexture(_bankLine, configuredMoneyFont, moneyWidth);
            Texture2D currencyTexture = PixelTextRenderer.CurrencyTexture(_currencyLine, configuredMoneyFont, moneyWidth);
            Texture2D automationTexture = PixelTextRenderer.CurrencyTexture(_automationLine, configuredMoneyFont, moneyWidth);
            if (bankTexture == null || currencyTexture == null || automationTexture == null) return;
            int moneyHeight = bankTexture.height + 6 + currencyTexture.height + 6 + automationTexture.height;
            int contentWidth = Math.Max(bankTexture.width, Math.Max(currencyTexture.width, automationTexture.width));
            const int moneyPadding = 8;
            if (!HudLayoutRules.TryPlaceMoneyHud(contentWidth + moneyPadding * 2,
                moneyHeight + moneyPadding * 2, Screen.width, Screen.height, out int panelX, out int panelY)) return;
            PixelTextRenderer.DrawPanel(new Rect(panelX, panelY, contentWidth + moneyPadding * 2,
                moneyHeight + moneyPadding * 2));
            int moneyX = panelX + moneyPadding;
            int moneyY = panelY + moneyPadding;
            PixelTextRenderer.DrawTextureLabel(moneyX, moneyY, bankTexture);
            PixelTextRenderer.DrawTextureLabel(moneyX, moneyY + bankTexture.height + 6, currencyTexture);
            PixelTextRenderer.DrawTextureLabel(moneyX, moneyY + bankTexture.height + 6 + currencyTexture.height + 6, automationTexture);
            }
        }

        internal static void SuspendForDiagnostics()
        {
            if (_ready || _sceneReady) HideForUnavailableScene();
        }

        internal static void Cleanup()
        {
            _nextStatisticsRefresh = 0f;
            _nextCurrencyRefresh = 0f;
            _nextBankRefresh = 0f;
            _nextFarmRefresh = 0f;
            _nextSceneObjectDiscovery = 0f;
            _nextWarning = 0f;
            _sceneReady = false;
            _sceneIsland = -1;
            _sceneKingdomId = 0;
            _cliffSampleAttempts = 0;
            _nextCliffRetry = 0f;
            _lastWarning = null;
            _lastDiagnosticState = null;
            _lastArcherDiagnosticState = null;
            _lastPikeDiagnosticState = null;
            _lastCliffDiagnosticState = null;
            _peasantsLine = "Villagers --";
            _farmerLine = "Farmers --";
            _knightLine = "Knights --";
            _pikeLine = "Pikes --";
            _archerLine = "Archers --";
            _archerSidesLine = "  Free · Left -- · Right --";
            _archerKnightLine = "  With knights --";
            _workerCountLine = "Builders -- / 100";
            _currencyLine = "Coins -- · Gems --";
            _workerSideLine = "  Left -- · Right --";
            _workerAvailabilityLine = "  Busy -- · Free --";
            _farmLine = "Plots -- · Farms --";
            _bakeryLine = null;
            _toolLineOne = "Tools · Bows -- · Hammers --";
            _toolLineTwo = "       Scythes -- · Pikes --";
            _toolCompactLine = "Bows -- · Hammers --";
            _toolCompactLineTwo = "Scythes -- · Pikes --";
            _otherToolLine = null;
            _jobsLine = "Jobs --";
            _cliffSideLine = "Cliff: —";
            _wallIntegrityLine = "Walls · L -- · R --";
            _wallLossLine = WallDestructionHistory.DisplayLine;
            _bankLine = "Bank --";
            _automationLine = "AutoBuy OFF · Deposit ON";
            _automationState = -1;
            _automationBlockCode = null;
            ClearSceneObjectCache();
            _text = null;
            _hasTextInputSnapshot = false;
            Array.Clear(_textInputSnapshot, 0, _textInputSnapshot.Length);
            Array.Clear(_previousTextInputSnapshot, 0, _previousTextInputSnapshot.Length);
            _seenArcherIds.Clear();
            _pikemanIds.Clear();
            _ninjaIds.Clear();
            _seenShopIds.Clear();
            _seenPortalIds.Clear();
            _ready = false;
            BankBalanceResolver.Reset();
        }

        private static void SampleStatistics(Kingdom kingdom)
        {
            try
            {
                RefreshSceneObjectCache();
                int workers = kingdom.Workers == null ? 0 : kingdom.Workers.Count;
                int farmers = kingdom.Farmers == null ? 0 : kingdom.Farmers.Count;
                int knights = kingdom.Knights == null ? 0 : kingdom.Knights.Count;
                _farmerLine = "Farmers " + N(farmers);
                _knightLine = "Knights " + N(knights);
                _archerLine = "Free Archers -- / " + N(Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value));
                int workerTarget = Plugin.WorkerTarget == null ? 100 : Math.Max(0, Plugin.WorkerTarget.Value);
                _workerCountLine = "Builders " + N(workers) + " / " + N(workerTarget);
                SampleArcherDistribution(kingdom);
                SamplePikes(kingdom);
            }
            catch (Exception ex)
            {
                _farmerLine = "Farmers --";
                _knightLine = "Knights --";
                _pikeLine = "Pikes --";
                _archerLine = "Archers --";
                _archerSidesLine = "  Free · Left -- · Right --";
                _archerKnightLine = "  Knight Archers --";
                _workerCountLine = "Builders -- / 100";
                ReportWarning("VillageHUD kingdom population read failed: " + ex.GetType().Name);
            }

            try
            {
                bool populationPlannerActive = Plugin.SmartRecruitmentEnabled != null && Plugin.SmartRecruitmentEnabled.Value &&
                    Plugin.DiagnosticsRunAutoBanker &&
                    ((Plugin.AutoBankerEnabled != null && Plugin.AutoBankerEnabled.Value) ||
                     (Plugin.EnableAutomaticPurchases != null && Plugin.EnableAutomaticPurchases.Value));
                if (populationPlannerActive)
                    _peasantsLine = AutoBankerRuntime.PopulationHudLine;
                else
                    _peasantsLine = "Villagers " + N(CountAvailablePeasants(_peasants));
            }
            catch (Exception ex)
            { _peasantsLine = "Villagers --"; ReportWarning("VillageHUD Peasant read failed: " + ex.GetType().Name); }

            SampleWorkerAssignments(kingdom);
            SamplePendingTools();
            SampleBakeries();
            SampleJobs(kingdom);
        }

        private static void SampleCurrency(Kingdom kingdom)
        {
            try
            {
                Player player = kingdom == null ? null : kingdom.GetPlayer(0);
                if (player == null) throw new InvalidOperationException("Kingdom.GetPlayer(0)=null");
                _currencyLine = "Coins " + N(player.coins) + "/" + N(AutoDeposit.ActiveWalletCoinLimit) + " · Gems " + N(player.gems);
            }
            catch (Exception ex)
            {
                _currencyLine = "Coins -- · Gems --";
                ReportWarning("VillageHUD player currency read failed: " + ex.GetType().Name);
            }
        }

        internal static void InvalidateStatistics()
        {
            _nextStatisticsRefresh = 0f;
            _nextCurrencyRefresh = 0f;
            _nextBankRefresh = 0f;
            _nextFarmRefresh = 0f;
            _nextSceneObjectDiscovery = 0f;
        }

        private static void RefreshSceneObjectCache()
        {
            if (Time.unscaledTime < _nextSceneObjectDiscovery && _peasants != null &&
                _ninjas != null && _farmhouses != null && _toolShops != null) return;
            _nextSceneObjectDiscovery = Time.unscaledTime + HudLayoutRules.SceneObjectDiscoverySeconds;
            _peasants = UnityObjectScanCache.FindObjects<Peasant>(PerformanceSubsystem.VillageHudSampling);
            _ninjas = UnityObjectScanCache.FindObjects<Ninja>(PerformanceSubsystem.VillageHudSampling);
            _farmhouses = UnityObjectScanCache.FindObjects<Farmhouse>(PerformanceSubsystem.VillageHudSampling);
            _toolShops = UnityObjectScanCache.FindObjects<PayableShop>(PerformanceSubsystem.VillageHudSampling);
        }

        private static void ClearSceneObjectCache()
        {
            _peasants = null;
            _ninjas = null;
            _farmhouses = null;
            _toolShops = null;
            _workerSnapshot = null;
            _archerSnapshot = null;
            _pikemanSnapshot = null;
            _wallSnapshot = null;
            _workerSnapshotCount = 0;
            _archerSnapshotCount = 0;
            _pikemanSnapshotCount = 0;
            _wallSnapshotCount = 0;
            _nextSceneObjectDiscovery = 0f;
            _lastLeftWallDiagnosticId = _lastLeftWallDiagnosticHp = _lastLeftWallDiagnosticMax = int.MinValue;
            _lastRightWallDiagnosticId = _lastRightWallDiagnosticHp = _lastRightWallDiagnosticMax = int.MinValue;
            _nextWallHealthDiagnostic = 0f;
            _pendingWallHealthDiagnostic = null;
        }

        private static void EnsureWorkerSnapshot(int count)
        {
            if (_workerSnapshot != null && _workerSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _workerSnapshot == null ? 0 : _workerSnapshot.Length * 2);
            _workerSnapshot = new Il2CppReferenceArray<Worker>(Math.Max(count, capacity));
            _workerSnapshotCount = 0;
        }

        private static void EnsureArcherSnapshot(int count)
        {
            if (_archerSnapshot != null && _archerSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _archerSnapshot == null ? 0 : _archerSnapshot.Length * 2);
            _archerSnapshot = new Il2CppReferenceArray<Archer>(Math.Max(count, capacity));
            _archerSnapshotCount = 0;
        }

        private static void EnsurePikemanSnapshot(int count)
        {
            if (_pikemanSnapshot != null && _pikemanSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _pikemanSnapshot == null ? 0 : _pikemanSnapshot.Length * 2);
            _pikemanSnapshot = new Il2CppReferenceArray<Pikeman>(Math.Max(count, capacity));
            _pikemanSnapshotCount = 0;
        }

        private static void EnsureWallSnapshot(int count)
        {
            if (_wallSnapshot != null && _wallSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _wallSnapshot == null ? 0 : _wallSnapshot.Length * 2);
            _wallSnapshot = new Il2CppReferenceArray<Wall>(Math.Max(count, capacity));
            _wallSnapshotCount = 0;
        }

        private static void ClearWorkerSnapshotTail(int count)
        {
            for (int i = count; i < _workerSnapshotCount; i++) _workerSnapshot[i] = null;
            _workerSnapshotCount = count;
        }

        private static void ClearArcherSnapshotTail(int count)
        {
            for (int i = count; i < _archerSnapshotCount; i++) _archerSnapshot[i] = null;
            _archerSnapshotCount = count;
        }

        private static void ClearPikemanSnapshotTail(int count)
        {
            for (int i = count; i < _pikemanSnapshotCount; i++) _pikemanSnapshot[i] = null;
            _pikemanSnapshotCount = count;
        }

        private static void ClearWallSnapshotTail(int count)
        {
            for (int i = count; i < _wallSnapshotCount; i++) _wallSnapshot[i] = null;
            _wallSnapshotCount = count;
        }

        private static int CountAvailablePeasants(Il2CppReferenceArray<UnityEngine.Object> objects)
        {
            if (objects == null) throw new InvalidOperationException("Scene object cache is unavailable");
            int count = 0;
            for (int i = 0; i < objects.Length; i++)
            {
                Peasant item = objects[i] == null ? null : objects[i].TryCast<Peasant>();
                if (item == null || !item.isActiveAndEnabled || item.gameObject == null || !item.gameObject.activeInHierarchy) continue;
                GameObject owner = item.gameObject;
                if (owner.GetComponent<Farmer>() != null || owner.GetComponent<Worker>() != null ||
                    owner.GetComponent<Archer>() != null || owner.GetComponent<Knight>() != null) continue;
                count++;
            }
            return count;
        }

        private static void UpdateAutomationState()
        {
            bool autoBuy = Plugin.AutoBankerEnabled != null && Plugin.AutoBankerEnabled.Value &&
                Plugin.EnableAutomaticPurchases != null && Plugin.EnableAutomaticPurchases.Value;
            bool testMode = Plugin.AutoBankerOnePurchaseTestMode != null && Plugin.AutoBankerOnePurchaseTestMode.Value;
            bool autoDeposit = Plugin.EnableAutoDeposit != null && Plugin.EnableAutoDeposit.Value;
            int state = (autoBuy ? 1 : 0) | (testMode ? 2 : 0) | (autoDeposit ? 4 : 0);
            string blockCode = autoBuy ? AutoBankerRuntime.HudBlockingStatus : null;
            if (_automationState == state && string.Equals(_automationBlockCode, blockCode, StringComparison.Ordinal)) return;
            _automationState = state;
            _automationBlockCode = blockCode;
            string autoBuyStatus = blockCode == "TARGETS MET" ? "TARGETS MET" :
                blockCode != null ? "BLOCKED " + blockCode : autoBuy ? testMode ? "TEST" : "ON" : "OFF";
            _automationLine = "AutoBuy " + autoBuyStatus +
                " · Deposit " + (autoDeposit ? "ON" : "OFF");
        }

        private static void SampleWorkerAssignments(Kingdom kingdom)
        {
            try
            {
                var workers = kingdom == null ? null : kingdom.Workers;
                if (workers == null) throw new InvalidOperationException("native Kingdom.Workers collection is unavailable");
                int registered = workers.Count;
                EnsureWorkerSnapshot(registered);
                workers.CopyTo(_workerSnapshot, 0);
                ClearWorkerSnapshotTail(registered);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.VillageHudSampling, registered);

                float center = kingdom.CampfireWorldPosition;
                int left = 0, right = 0, busy = 0, observed = 0;
                for (int i = 0; i < registered; i++)
                {
                    Worker worker = _workerSnapshot[i];
                    if (worker == null || worker.gameObject == null || !worker.gameObject.activeInHierarchy) continue;
                    observed++;
                    if (worker.transform.position.x < center) left++; else right++;
                    if (GameAccess.Read<Workable>(worker, "_currentWork") != null || GameAccess.Read<Workable>(worker, "_queuedWork") != null) busy++;
                }
                int free;
                if (!HudLayoutRules.TryValidateWorkerCounts(registered, observed, busy, out free) ||
                    !HudLayoutRules.TryValidateSideCounts(registered, observed, left, right))
                { _workerSideLine = "  Left -- · Right --"; _workerAvailabilityLine = "  Busy -- · Free --"; return; }
                _workerSideLine = "  Left " + N(left) + " · Right " + N(right);
                _workerAvailabilityLine = "  Busy " + N(busy) + " · Free " + N(free);
            }
            catch (Exception ex)
            {
                _workerSideLine = "  Left -- · Right --";
                _workerAvailabilityLine = "  Busy -- · Free --";
                ReportWarning("VillageHUD worker read failed: " + ex.GetType().Name);
            }
        }

        private static void SampleArcherDistribution(Kingdom kingdom)
        {
            try
            {
                if (!ArcherPopulationResolver.TryRead(kingdom, out ArcherPopulationSnapshot snapshot, out string reason))
                {
                    _archerLine = "Free Archers -- / " + N(Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value));
                    _archerSidesLine = "  Free · Left -- · Right --";
                    _archerKnightLine = "  Knight Archers --";
                    ReportScopedDiagnostic(ref _lastArcherDiagnosticState, "unavailable:" + reason,
                        "VillageHUD archer split is unavailable: " + reason + ".");
                    return;
                }

                int cap = Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value);
                _archerLine = "Free Archers " + N(snapshot.Free) + " / " + N(cap);
                _archerSidesLine = "  Free · Left " + N(snapshot.FreeLeft) + " · Right " + N(snapshot.FreeRight);
                _archerKnightLine = "  Knight Archers " + N(snapshot.KnightAttached) +
                    " · Escort slots " + N(snapshot.AvailableKnightSlots) +
                    (snapshot.Unresolved > 0 ? " · Unresolved " + N(snapshot.Unresolved) : string.Empty);
                if (snapshot.Unresolved > 0)
                    ReportScopedDiagnostic(ref _lastArcherDiagnosticState,
                        "partial:" + snapshot.Registered + ":" + snapshot.Free + ":" + snapshot.KnightAttached,
                        "VillageHUD archer split has " + snapshot.Unresolved + " unclassified registered archer(s); only active reciprocal Knight._archers links are counted as attached.");
                else
                    ReportScopedDiagnostic(ref _lastArcherDiagnosticState, "complete",
                        "VillageHUD archer split reconciles to the native Kingdom.Archers total.");
            }
            catch (Exception ex)
            {
                _archerLine = "Free Archers -- / " + N(Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value));
                _archerSidesLine = "  Free · Left -- · Right --";
                _archerKnightLine = "  Knight Archers --";
                ReportWarning("VillageHUD archer assignment read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SamplePikes(Kingdom kingdom)
        {
            try
            {
                var nativePikemen = kingdom.Pikemen;
                var nativeCharacters = GameAccess.Read<System.Collections.Generic.HashSet<Character>>(kingdom, "_characters");
                if (nativePikemen == null || nativeCharacters == null)
                { _pikeLine = "Pikes --"; return; }

                _pikemanIds.Clear();
                _ninjaIds.Clear();
                int nativePikemanCount = nativePikemen.Count;
                EnsurePikemanSnapshot(nativePikemanCount);
                nativePikemen.CopyTo(_pikemanSnapshot, 0);
                ClearPikemanSnapshotTail(nativePikemanCount);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.VillageHudSampling, nativePikemanCount);
                for (int i = 0; i < nativePikemanCount; i++)
                {
                    Pikeman pikeman = _pikemanSnapshot[i];
                    if (pikeman == null || pikeman.gameObject == null || !pikeman.isActiveAndEnabled ||
                        !pikeman.gameObject.activeInHierarchy) continue;
                    Character character = pikeman.GetComponent<Character>();
                    if (character == null) character = pikeman.GetComponentInParent<Character>();
                    if (character == null || character.GetInstanceID() == 0)
                    { _pikeLine = "Pikes --"; ReportScopedDiagnostic(ref _lastPikeDiagnosticState, "pikeman-identity-missing", "VillageHUD pike total is unavailable because a live Pikeman has no Character identity."); return; }
                    _pikemanIds.Add(character.GetInstanceID());
                }
                if (_pikemanIds.Count != nativePikemanCount)
                {
                    _pikeLine = "Pikes --";
                    ReportScopedDiagnostic(ref _lastPikeDiagnosticState, "registry-mismatch:" + nativePikemen.Count + ":" + _pikemanIds.Count,
                        "VillageHUD pike total is unavailable: active unique Pikeman identities do not match Kingdom.Pikemen.");
                    return;
                }

                Il2CppReferenceArray<UnityEngine.Object> ninjas = _ninjas;
                for (int i = 0; i < ninjas.Length; i++)
                {
                    Ninja ninja = ninjas[i] == null ? null : ninjas[i].TryCast<Ninja>();
                    if (ninja == null || ninja.gameObject == null || !ninja.isActiveAndEnabled ||
                        !ninja.gameObject.activeInHierarchy) continue;
                    Character character = ninja.GetComponent<Character>();
                    if (character == null) character = ninja.GetComponentInParent<Character>();
                    if (character == null || character.GetInstanceID() == 0)
                    { _pikeLine = "Pikes --"; ReportScopedDiagnostic(ref _lastPikeDiagnosticState, "ninja-identity-missing", "VillageHUD pike total is unavailable because a live Ninja has no Character identity."); return; }
                    if (!nativeCharacters.Contains(character)) continue;
                    _ninjaIds.Add(character.GetInstanceID());
                }

                _pikeLine = "Pikes " + N(HudLayoutRules.CountUniqueUnitIds(_pikemanIds, _ninjaIds));
                ReportScopedDiagnostic(ref _lastPikeDiagnosticState, "complete",
                    "VillageHUD Pikes total combines distinct active Pikeman and Ninja Character identities.");
            }
            catch (Exception ex)
            {
                _pikeLine = "Pikes --";
                ReportWarning("VillageHUD pike/Ninja read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SamplePendingTools()
        {
            int bows = 0, hammers = 0, scythes = 0, pikes = 0, other = 0;
            try
            {
                Il2CppReferenceArray<UnityEngine.Object> shops = _toolShops;
                if (shops == null) throw new InvalidOperationException("native shop cache is unavailable");
                _seenShopIds.Clear();
                for (int i = 0; i < shops.Length; i++)
                {
                    PayableShop shop = shops[i] == null ? null : shops[i].TryCast<PayableShop>();
                    if (shop == null || shop.gameObject == null || !shop.isActiveAndEnabled ||
                        !_seenShopIds.Add(shop.GetInstanceID()) || shop.itemPrefab == null ||
                        shop.itemPrefab.TryCast<DroppableTool>() == null) continue;
                    ShopTag tag = shop.GetComponent<ShopTag>();
                    if (tag == null) continue;

                    HudToolCategory category;
                    if (!HudLayoutRules.TryClassifyPendingToolShop(tag.type.ToString(), true, out category)) continue;
                    int count = shop.GetItemCount();
                    bool added;
                    switch (category)
                    {
                        case HudToolCategory.Bow: added = HudLayoutRules.TryAccumulateCount(ref bows, count); break;
                        case HudToolCategory.Hammer: added = HudLayoutRules.TryAccumulateCount(ref hammers, count); break;
                        case HudToolCategory.Scythe: added = HudLayoutRules.TryAccumulateCount(ref scythes, count); break;
                        case HudToolCategory.Pike: added = HudLayoutRules.TryAccumulateCount(ref pikes, count); break;
                        default: added = HudLayoutRules.TryAccumulateCount(ref other, count); break;
                    }
                    if (!added) throw new InvalidOperationException("Native shop pending-item count was negative or overflowed.");
                }

                _toolLineOne = "Tools · Bows " + N(bows) + " · Hammers " + N(hammers);
                _toolLineTwo = "       Scythes " + N(scythes) + " · Pikes " + N(pikes);
                _otherToolLine = other > 0 ? "       Other tools " + N(other) : null;
                _toolCompactLine = "Bows " + N(bows) + " · Hammers " + N(hammers);
                _toolCompactLineTwo = "Scythes " + N(scythes) + " · Pikes " + N(pikes) +
                    (other > 0 ? " · Other " + N(other) : string.Empty);
            }
            catch (Exception ex)
            {
                _toolLineOne = "Tools · Bows -- · Hammers --";
                _toolLineTwo = "       Scythes -- · Pikes --";
                _toolCompactLine = "Bows -- · Hammers --";
                _toolCompactLineTwo = "Scythes -- · Pikes --";
                _otherToolLine = null;
                ReportWarning("VillageHUD native pending-tool read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SampleBakeries()
        {
            try
            {
                Il2CppReferenceArray<UnityEngine.Object> shops = _toolShops;
                if (shops == null) throw new InvalidOperationException("native shop cache is unavailable");
                int bakeryCount = 0;
                int stock = 0;
                int capacity = 0;
                _seenShopIds.Clear();
                for (int i = 0; i < shops.Length; i++)
                {
                    PayableShop shop = shops[i] == null ? null : shops[i].TryCast<PayableShop>();
                    if (shop == null || shop.gameObject == null || !shop.isActiveAndEnabled ||
                        !shop.gameObject.activeInHierarchy || shop.GetComponent<Baker>() == null ||
                        !_seenShopIds.Add(shop.GetInstanceID())) continue;
                    int count = shop.GetItemCount();
                    int maximum = shop.maxItems;
                    if (count < 0 || maximum < 0) throw new InvalidOperationException("native Bakery stock/capacity is negative");
                    stock = checked(stock + count);
                    capacity = checked(capacity + maximum);
                    bakeryCount++;
                }
                _bakeryLine = bakeryCount == 0 ? null : "Bakery " + N(stock) + "/" + N(capacity);
                if (bakeryCount > 0) _toolCompactLineTwo += " · " + _bakeryLine;
            }
            catch (Exception ex)
            {
                _bakeryLine = null;
                ReportWarning("VillageHUD native Bakery stock read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SampleJobs(Kingdom kingdom)
        {
            try
            {
                var jobs = kingdom.GetTotalWork();
                _jobsLine = jobs == null ? "Jobs --" : "Jobs " + N(jobs.Count);
            }
            catch (Exception ex)
            {
                _jobsLine = "Jobs --";
                ReportWarning("VillageHUD native job read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SampleCliffSide(Kingdom kingdom)
        {
            try
            {
                var portals = kingdom.AllPortals;
                int cliffCount = 0;
                float cliffX = 0f;
                _seenPortalIds.Clear();
                if (portals != null)
                {
                    foreach (Portal portal in portals)
                    {
                        if (portal == null || portal.gameObject == null || !portal.gameObject.activeInHierarchy ||
                            portal.type != Portal.Type.Cliff || !_seenPortalIds.Add(portal.GetInstanceID())) continue;
                        cliffCount++;
                        cliffX = portal.transform.position.x;
                    }
                }

                string side;
                if (HudLayoutRules.TryResolveCliffSide(cliffCount, cliffX, kingdom.CampfireWorldPosition, out side))
                {
                    _cliffSideLine = "Cliff: " + side;
                    ReportScopedDiagnostic(ref _lastCliffDiagnosticState, "resolved:" + _sceneIsland + ":" + side,
                        "VillageHUD cliff side resolved from the active Portal.Type.Cliff position and CampfireWorldPosition.");
                }
                else
                {
                    _cliffSideLine = "Cliff: —";
                    ReportScopedDiagnostic(ref _lastCliffDiagnosticState, "unresolved:" + _sceneIsland + ":" + cliffCount,
                        "VillageHUD cliff side is unavailable: expected exactly one active Cliff portal away from the kingdom center; found " + cliffCount + ".");
                }
            }
            catch (Exception ex)
            {
                _cliffSideLine = "Cliff: —";
                ReportWarning("VillageHUD cliff portal read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SampleWallIntegrity(Kingdom kingdom)
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.WallIntegrity))
            {
            if (!Plugin.DiagnosticsRunWallIntegrity)
            {
                _wallIntegrityLine = "Walls · L -- · R --";
                _wallLossLine = "Observed wall destruction · L -- · R --";
                return;
            }
            _wallLossLine = WallDestructionHistory.DisplayLine;
            try
            {
                if (kingdom == null) throw new InvalidOperationException("Kingdom is unavailable");
                var nativeWalls = kingdom.Walls;
                if (nativeWalls == null || nativeWalls.Count == 0)
                { _wallIntegrityLine = "Walls · L -- · R --"; return; }

                int wallCount = nativeWalls.Count;
                EnsureWallSnapshot(wallCount);
                nativeWalls.CopyTo(_wallSnapshot, 0);
                ClearWallSnapshotTail(wallCount);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.WallIntegrity, wallCount);
                float center = kingdom.CampfireWorldPosition;
                Wall left = null, right = null;
                float leftX = float.PositiveInfinity, rightX = float.NegativeInfinity;
                for (int i = 0; i < wallCount; i++)
                {
                    Wall wall = _wallSnapshot[i];
                    if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy || !wall.isIntact) continue;
                    float x = wall.transform.position.x;
                    if (!WallIntegrityRules.IsUsable(true, wall.isIntact, x, center) ||
                        !WallIntegrityRules.TryGetSide(x, center, out WallIntegritySide side)) continue;
                    if (side == WallIntegritySide.Left && WallIntegrityRules.IsMoreOutward(side, x, leftX))
                    { left = wall; leftX = x; }
                    if (side == WallIntegritySide.Right && WallIntegrityRules.IsMoreOutward(side, x, rightX))
                    { right = wall; rightX = x; }
                }

                bool leftValid = TryReadWallIntegrity(left, out int leftHp, out int leftMax, out string leftValue);
                bool rightValid = TryReadWallIntegrity(right, out int rightHp, out int rightMax, out string rightValue);
                if (!leftValid) leftValue = "--";
                if (!rightValid) rightValue = "--";
                _wallIntegrityLine = "Walls · L " + leftValue + " · R " + rightValue;
                _wallLossLine = WallDestructionHistory.DisplayLine;
                ReportWallHealthDiagnostic(left, leftValid ? leftHp : -1, leftValid ? leftMax : -1, leftValue,
                    right, rightValid ? rightHp : -1, rightValid ? rightMax : -1, rightValue);
            }
            catch (Exception ex)
            {
                _wallIntegrityLine = "Walls · L -- · R --";
                _wallLossLine = WallDestructionHistory.DisplayLine;
                ReportWarning("VillageHUD native wall health read failed: " + ex.GetType().Name);
            }
            }
        }

        private static bool TryReadWallIntegrity(Wall wall, out int currentHitPoints, out int maximumHitPoints,
            out string display)
        {
            currentHitPoints = maximumHitPoints = 0;
            display = "--";
            if (wall == null) return false;
            Damageable damageable = GameAccess.Read<Damageable>(wall, "_damageable");
            if (damageable == null) return false;
            currentHitPoints = damageable.hitPoints;
            maximumHitPoints = GameAccess.Invoke<int>(wall, "GetTotalMaxHitPoints");
            return WallIntegrityRules.TryFormatHealth(currentHitPoints, maximumHitPoints, out display);
        }

        private static void ReportWallHealthDiagnostic(Wall left, int leftHp, int leftMax, string leftDisplay,
            Wall right, int rightHp, int rightMax, string rightDisplay)
        {
            int leftId = left == null ? 0 : left.GetInstanceID();
            int rightId = right == null ? 0 : right.GetInstanceID();
            bool changed = leftId != _lastLeftWallDiagnosticId || leftHp != _lastLeftWallDiagnosticHp ||
                leftMax != _lastLeftWallDiagnosticMax || rightId != _lastRightWallDiagnosticId ||
                rightHp != _lastRightWallDiagnosticHp || rightMax != _lastRightWallDiagnosticMax;
            if (changed)
            {
                _lastLeftWallDiagnosticId = leftId;
                _lastLeftWallDiagnosticHp = leftHp;
                _lastLeftWallDiagnosticMax = leftMax;
                _lastRightWallDiagnosticId = rightId;
                _lastRightWallDiagnosticHp = rightHp;
                _lastRightWallDiagnosticMax = rightMax;
                _pendingWallHealthDiagnostic = "VillageHUD wall health: L wall=" + leftId + " HP=" +
                    (leftHp < 0 ? "unavailable" : leftHp + "/" + leftMax + " (" + leftDisplay + ")") +
                    "; R wall=" + rightId + " HP=" +
                    (rightHp < 0 ? "unavailable" : rightHp + "/" + rightMax + " (" + rightDisplay + ")") +
                    "; source=Damageable.hitPoints/Wall.GetTotalMaxHitPoints.";
            }

            float now = Time.unscaledTime;
            if (_pendingWallHealthDiagnostic == null || now < _nextWallHealthDiagnostic) return;
            _nextWallHealthDiagnostic = now + 5f;
            Plugin.LogSource?.LogInfo(_pendingWallHealthDiagnostic);
            _pendingWallHealthDiagnostic = null;
        }

        private static void SampleFarms()
        {
            try
            {
                Il2CppReferenceArray<UnityEngine.Object> farmhouses = _farmhouses;
                if (farmhouses == null) throw new InvalidOperationException("farm cache is unavailable");
                int farms = 0, spots = 0;
                for (int i = 0; i < farmhouses.Length; i++)
                {
                    Farmhouse farmhouse = farmhouses[i] == null ? null : farmhouses[i].TryCast<Farmhouse>();
                    if (farmhouse == null || farmhouse.gameObject == null ||
                        !farmhouse.gameObject.activeInHierarchy || farmhouse.isStable) continue;
                    farms++;
                    if (farmhouse.farmlands == null)
                    { _farmLine = "Plots -- · Farms --"; return; }
                    spots += farmhouse.farmlands.Count;
                }
                _farmLine = "Plots " + N(spots) + " · Farms " + N(farms);
            }
            catch (Exception ex)
            {
                _farmLine = "Plots -- · Farms --";
                ReportWarning("VillageHUD farm read failed: " + ex.GetType().Name);
            }
        }

        private static void SampleBank(Kingdom kingdom, Game game, int islandIndex)
        {
            int balance;
            string reason;
            bool available = BankBalanceResolver.TryRead(kingdom, game, islandIndex, out balance, out reason);
            _bankLine = available ? "Bank " + N(balance) : "Bank --";
        }

        private static bool RenderedInputsChanged(bool detailedMode)
        {
            int i = 0;
            _textInputSnapshot[i++] = _peasantsLine;
            _textInputSnapshot[i++] = _farmerLine;
            _textInputSnapshot[i++] = _knightLine;
            _textInputSnapshot[i++] = _pikeLine;
            _textInputSnapshot[i++] = _archerLine;
            _textInputSnapshot[i++] = _archerSidesLine;
            _textInputSnapshot[i++] = _archerKnightLine;
            _textInputSnapshot[i++] = _workerCountLine;
            _textInputSnapshot[i++] = _currencyLine;
            _textInputSnapshot[i++] = _workerSideLine;
            _textInputSnapshot[i++] = _workerAvailabilityLine;
            _textInputSnapshot[i++] = _farmLine;
            _textInputSnapshot[i++] = _bakeryLine;
            _textInputSnapshot[i++] = _toolLineOne;
            _textInputSnapshot[i++] = _toolLineTwo;
            _textInputSnapshot[i++] = _toolCompactLine;
            _textInputSnapshot[i++] = _toolCompactLineTwo;
            _textInputSnapshot[i++] = _otherToolLine;
            _textInputSnapshot[i++] = _jobsLine;
            _textInputSnapshot[i++] = _cliffSideLine;
            _textInputSnapshot[i++] = _wallIntegrityLine;
            _textInputSnapshot[i++] = _wallLossLine;
            _textInputSnapshot[i++] = _bankLine;
            bool changed = VillageHudTextRules.SnapshotChanged(_textInputSnapshot,
                _previousTextInputSnapshot, _hasTextInputSnapshot, detailedMode, _lastDetailedMode);
            if (!changed) return false;
            Array.Copy(_textInputSnapshot, _previousTextInputSnapshot, _textInputSnapshot.Length);
            _hasTextInputSnapshot = true;
            _lastDetailedMode = detailedMode;
            return true;
        }

        private static void RebuildText()
        {
            bool detailedMode = Plugin.VillageHudDetailedMode != null && Plugin.VillageHudDetailedMode.Value;
            string nextText;
            if (!detailedMode)
            {
                string workerLine = VillageHudTextRules.CompactWorkerLine(
                    _workerCountLine, _workerAvailabilityLine, _workerSideLine);
                string archerLine = _archerLine + " · " + _archerSidesLine.Trim()
                    .Replace("Free · Left ", "Free L ", StringComparison.Ordinal)
                    .Replace(" · Right ", "/R ", StringComparison.Ordinal) +
                    " · " + _archerKnightLine.Trim();
                string knightsAndPikesLine = _knightLine + " · " + _pikeLine.Trim();
                string worldLine = VillageHudTextRules.CompactWorldLine(_cliffSideLine);
                bool smartPopulation = Plugin.SmartRecruitmentEnabled != null && Plugin.SmartRecruitmentEnabled.Value;
                nextText = VillageHudTextRules.BuildCompactText(
                    smartPopulation
                        ? _peasantsLine + (string.IsNullOrEmpty(_bakeryLine) ? "" : " · " + _bakeryLine)
                        : _peasantsLine + " · " + _toolCompactLine,
                    smartPopulation ? _toolCompactLine + " · " + _toolCompactLineTwo : _toolCompactLineTwo,
                    workerLine,
                    _farmerLine + " / " + _farmLine.Trim(),
                    archerLine,
                    knightsAndPikesLine,
                    VillageHudTextRules.CompactWallLine(_wallIntegrityLine, _wallLossLine),
                    worldLine);
            }
            else
            {
                var lines = new List<string>
                {
                    _peasantsLine,
                    _toolLineOne,
                    _toolLineTwo
                };
                if (!string.IsNullOrEmpty(_otherToolLine)) lines.Add(_otherToolLine);
                lines.Add(_farmerLine + " / " + _farmLine.Trim());
                if (!string.IsNullOrEmpty(_bakeryLine)) lines.Add(_bakeryLine);
                lines.Add(_workerCountLine + " · " + _workerSideLine.Trim());
                lines.Add(_workerAvailabilityLine + " · " + _jobsLine);
                lines.Add(_archerLine);
                lines.Add(_archerSidesLine);
                lines.Add(_archerKnightLine);
                lines.Add(_knightLine + " · " + _pikeLine.Trim());
                lines.Add(_wallIntegrityLine);
                lines.Add(_wallLossLine);
                lines.Add(_cliffSideLine);
                nextText = string.Join("\n", lines);
            }
            if (string.Equals(nextText, _text, StringComparison.Ordinal))
            {
                return;
            }
            _text = nextText;
        }

        private static string ReadLegacyValue(string configDirectory, string key, string fallback)
        {
            try
            {
                string path = Path.Combine(configDirectory, "ktc.custom.villagehud.cfg");
                if (!File.Exists(path)) return fallback;
                bool inHud = false;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw == null ? string.Empty : raw.Trim();
                    if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                    { inHud = string.Equals(line, "[HUD]", StringComparison.OrdinalIgnoreCase); continue; }
                    if (!inHud || line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith(";", StringComparison.Ordinal)) continue;
                    int separator = line.IndexOf('=');
                    if (separator > 0 && string.Equals(line.Substring(0, separator).Trim(), key, StringComparison.OrdinalIgnoreCase))
                        return line.Substring(separator + 1).Trim();
                }
            }
            catch { }
            return fallback;
        }

        private static int ReadLegacyInt(string configDirectory, string key, int fallback)
        {
            string value = ReadLegacyValue(configDirectory, key, fallback.ToString(CultureInfo.InvariantCulture));
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : fallback;
        }

        private static string N(int value)
        { return value < 0 ? "--" : value.ToString("N0", CultureInfo.InvariantCulture); }

        private static string N(long value)
        { return value < 0 ? "--" : value.ToString("N0", CultureInfo.InvariantCulture); }

        private static bool CanReadPlayableScene(Kingdom kingdom, Game game, int islandIndex,
            out int kingdomId, out HudSceneBlockReason blockReason, out string blockDetail)
        {
            kingdomId = 0;
            blockReason = HudSceneBlockReason.None;
            blockDetail = null;
            string stage = "native object availability";
            try
            {
                if (kingdom == null || game == null || islandIndex < 0)
                {
                    blockReason = HudSceneBlockReason.NativeManagersUnavailable;
                    blockDetail = kingdom == null ? "Kingdom is null" : game == null ? "Game is null" : "island index is invalid";
                    return false;
                }
                bool managersAvailable = Managers.InstExists;
                if (HudParityRules.EvaluateManagers(managersAvailable, true) != HudSceneBlockReason.None)
                {
                    blockReason = HudSceneBlockReason.NativeManagersUnavailable;
                    blockDetail = "Managers.InstExists=false";
                    return false;
                }
                Managers managers = Managers.Inst;
                bool contextMatches = managers != null && managers.game == game && managers.kingdom == kingdom;
                if (HudParityRules.EvaluateManagers(true, contextMatches) != HudSceneBlockReason.None)
                {
                    blockReason = HudSceneBlockReason.NativeContextMismatch;
                    blockDetail = "Managers game/kingdom do not match the runtime context";
                    return false;
                }
                stage = "gameplay state getters";
                bool playable = game.InPlayableState;
                int liveIsland = game.currentLand;
                bool menuShown = Menu.IsMenuShown;
                bool paused = Time.timeScale <= 0f;
                blockReason = HudParityRules.EvaluateGameScene(playable, liveIsland == islandIndex, menuShown, paused);
                if (blockReason != HudSceneBlockReason.None)
                {
                    blockDetail = blockReason == HudSceneBlockReason.IslandTransition
                        ? "requested island=" + islandIndex + ", live island=" + liveIsland
                        : blockReason == HudSceneBlockReason.MenuOrOptions
                            ? "Menu.IsMenuShown=true"
                            : blockReason == HudSceneBlockReason.Paused
                                ? "Time.timeScale=" + Time.timeScale
                                : "Game.InPlayableState=false";
                    return false;
                }
                stage = "Director getter";
                Director director = managers.director;
                blockReason = HudParityRules.EvaluateGameplayObjects(director != null, true);
                if (blockReason != HudSceneBlockReason.None)
                {
                    blockDetail = "Managers.director=null";
                    return false;
                }
                stage = "Player 0 getter";
                Player player = kingdom.GetPlayer(0);
                blockReason = HudParityRules.EvaluateGameplayObjects(true, player != null);
                if (blockReason != HudSceneBlockReason.None)
                {
                    blockDetail = "Kingdom.GetPlayer(0)=null";
                    return false;
                }
                if (player.coins < 0 || player.gems < 0)
                {
                    blockReason = HudSceneBlockReason.PlayerUnavailable;
                    blockDetail = "Player 0 currency state is invalid";
                    return false;
                }
                kingdomId = kingdom.GetInstanceID();
                if (kingdomId == 0)
                {
                    blockReason = HudSceneBlockReason.NativeContextMismatch;
                    blockDetail = "Kingdom instance id is zero";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                blockReason = HudSceneBlockReason.NativeGetterFailed;
                blockDetail = stage + " threw " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        private static void HideForUnavailableScene()
        {
            bool wasLive = _sceneReady || _ready;
            _sceneReady = false;
            _ready = false;
            ClearSceneObjectCache();
            if (wasLive) ResetSnapshot();
        }

        private static void ResetSnapshot()
        {
            _nextStatisticsRefresh = 0f;
            _nextCurrencyRefresh = 0f;
            _nextBankRefresh = 0f;
            _nextFarmRefresh = 0f;
            ClearSceneObjectCache();
            _cliffSampleAttempts = 0;
            _nextCliffRetry = 0f;
            _text = null;
            _lastArcherDiagnosticState = null;
            _lastPikeDiagnosticState = null;
            _lastCliffDiagnosticState = null;
            _bankLine = "Bank --";
            _currencyLine = "Coins -- · Gems --";
            _peasantsLine = "Villagers --";
            _farmerLine = "Farmers --";
            _knightLine = "Knights --";
            _pikeLine = "Pikes --";
            _archerLine = "Archers --";
            _archerSidesLine = "  Free · Left -- · Right --";
            _archerKnightLine = "  With knights --";
            _workerCountLine = "Builders -- / 100";
            _workerSideLine = "  Left -- · Right --";
            _workerAvailabilityLine = "  Busy -- · Free --";
            _farmLine = "Plots -- · Farms --";
            _bakeryLine = null;
            _toolLineOne = "Tools · Bows -- · Hammers --";
            _toolLineTwo = "       Scythes -- · Pikes --";
            _toolCompactLine = "Bows -- · Hammers --";
            _toolCompactLineTwo = "Scythes -- · Pikes --";
            _otherToolLine = null;
            _jobsLine = "Jobs --";
            _cliffSideLine = "Cliff: —";
            _wallIntegrityLine = "Walls · L -- · R --";
            _wallLossLine = WallDestructionHistory.DisplayLine;
            BankBalanceResolver.Reset();
        }

        private static void ReportWarning(string message)
        {
            if (Plugin.LogSource == null || (string.Equals(message, _lastWarning, StringComparison.Ordinal) &&
                Time.unscaledTime < _nextWarning)) return;
            _lastWarning = message;
            _nextWarning = Time.unscaledTime + WarningIntervalSeconds;
            Plugin.LogSource.LogWarning(message);
        }

        private static void ReportDiagnostic(string state, string message)
        {
            if (string.Equals(state, _lastDiagnosticState, StringComparison.Ordinal)) return;
            _lastDiagnosticState = state;
            Plugin.LogSource?.LogInfo(message);
        }

        private static void ReportScopedDiagnostic(ref string previousState, string state, string message)
        {
            if (string.Equals(state, previousState, StringComparison.Ordinal)) return;
            previousState = state;
            Plugin.LogSource?.LogInfo(message);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
        private static string _peasantsLine = "Peasants --";
        private static string _populationSummaryLine = "Population --/--";
        private static string _farmerLine = "Farmers --";
        private static string _escortLine = "Escorts --/--";
        private static string _armyArcherLine = "Archers    --   --";
        private static string _armyEscortLine = "Escorts    --   --";
        private static string _knightLine = "Knights --";
        private static string _pikeLine = "Specialists  L --  R --";
        private static string _archerLine = "Archers --";
        private static string _archerSidesLine = "Free pos   L --  R --";
        private static string _archerKnightLine = "Guard set  L --  R --";
        private static string _workerCountLine = "Builders -- / 50";
        private static string _walletLine = "Wallet --/--";
        private static string _gemsLine = "Gems --";
        private static string _recruitmentLine = "Recruitment UNKNOWN";
        private static string _workerSideLine = "  Left -- · Right --";
        private static string _workerAvailabilityLine = "  Busy -- · Free --";
        private static string _farmLine = "Plots -- · Farms --";
        private static string _bakeryLine;
        private static string _toolLineOne = "Tools · Bows -- · Hammers --";
        private static string _toolLineTwo = "       Scythes -- · Specialists --";
        private static string _toolCompactLine = "Bows -- · Hammers --";
        private static string _toolCompactLineTwo = "Scythes -- · Specialists --";
        private static string _otherToolLine;
        private static string _jobsLine = "Jobs --";
        private static string _cliffSideLine = "Cliff: —";
        private static string _wallIntegrityLine = "Walls · L -- · R --";
        private static string _wallLossLine = "Observed losses · L -- · R --";
        private static string _bankLine = "Bank --";
        private static string _automationLine = "AutoBuy OFF · Deposit ON";
        private static string _bakeryEconomyLine = "Bakery --";
        private static int _automationState = -1;
        private static string _automationRequested;
        private static string _automationDisplayedActivity;
        private static string _recruitmentStatusSource;
        private static bool _automationCritical;
        private static string _automationActivityCandidate;
        private static string _automationActivityDisplayed;
        private static float _automationActivityCandidateSince;
        private static string _text;
        private static Texture2D _kingdomTitleTexture;
        private static Texture2D _kingdomBodyTexture;
        private static Texture2D _economyTitleTexture;
        private static Texture2D _bankTexture;
        private static Texture2D _walletTexture;
        private static Texture2D _gemsTexture;
        private static Texture2D _automationTexture;
        private static Texture2D _recruitmentTexture;
        private static Texture2D _bakeryTexture;
        private static Rect _kingdomPanelRect;
        private static Rect _economyPanelRect;
        private static Rect _kingdomTitleRect;
        private static Rect _kingdomBodyRect;
        private static Rect _economyTitleRect;
        private static Rect _bankRect;
        private static Rect _walletRect;
        private static Rect _gemsRect;
        private static Rect _recruitmentRect;
        private static Rect _bakeryRect;
        private static Rect _automationRect;
        private static Color _recruitmentTint = Color.white;
        private static Color _automationTint = Color.white;
        private static int _preparedScreenWidth = -1;
        private static int _preparedScreenHeight = -1;
        private static int _preparedFontSize = -1;
        private static bool _preparedDetailedMode;
        private static float _preparedHudScale = -1f;
        private static int _farmerCount = -1;
        private static int _farmerTargetCount = -1;
        private static ArcherPopulationSnapshot _latestArcherPopulation;
        private static SmartPopulationSnapshot _latestPopulation;
        private static SpecialistPopulationSnapshot _latestSpecialists;
        private static bool _hasLatestArcherPopulation;
        private static bool _hasLatestPopulation;
        private static bool _hasLatestSpecialists;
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
        private static string _confirmedCliffSide;
        private static int _confirmedCliffKingdomId;
        private static int _confirmedCliffIsland = -1;
        private static System.Collections.Generic.List<PayableShop> _toolShops;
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
        private static readonly string[] _bodyTextInputSnapshot = new string[25];
        private static readonly string[] _previousBodyTextInputSnapshot = new string[25];
        private static readonly string[] _economyTextInputSnapshot = new string[6];
        private static readonly string[] _previousEconomyTextInputSnapshot = new string[6];
        private static bool _bodyInputsChanged;
        private static readonly StringBuilder _hudTextBuilder = new StringBuilder(512);
        private static readonly HashSet<int> _seenArcherIds = new HashSet<int>();
        private static readonly HashSet<int> _pikemanIds = new HashSet<int>();
        private static readonly HashSet<int> _ninjaIds = new HashSet<int>();
        private static readonly HashSet<int> _seenShopIds = new HashSet<int>();
        private static readonly HashSet<int> _seenFarmhouseIds = new HashSet<int>();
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
                PixelTextRenderer.CleanupVillageTextures();
                _preparedScreenWidth = -1;
                _preparedScreenHeight = -1;
                ClearSceneObjectCache();
                _cliffSampleAttempts = 1;
                _nextCliffRetry = Time.unscaledTime + 2f;
                if (_confirmedCliffKingdomId != kingdomId || _confirmedCliffIsland != islandIndex)
                {
                    _confirmedCliffSide = null;
                    _confirmedCliffKingdomId = kingdomId;
                    _confirmedCliffIsland = islandIndex;
                }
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
                    SampleFarms(kingdom);
                    sampleDue = true;
                }

                bool detailedMode = Plugin.VillageHudDetailedMode != null && Plugin.VillageHudDetailedMode.Value;
                bool layoutChanged = detailedMode != _lastDetailedMode;
                bool renderedInputsChanged = (sampleDue || layoutChanged || _text == null) &&
                    (RenderedInputsChanged(detailedMode, layoutChanged || _text == null) || _text == null);
                if (_text == null || renderedInputsChanged && _bodyInputsChanged)
                {
                    RebuildText();
                    _bodyInputsChanged = false;
                }
                _recruitmentTint = RecruitmentTint();
                _automationTint = AutomationTint();
                PrepareHudTextures(renderedInputsChanged || Screen.width != _preparedScreenWidth ||
                    Screen.height != _preparedScreenHeight);
            }
            catch (Exception ex)
            {
                _ready = false;
                ReportWarning("VillageHUD refresh failed: " + ex.GetType().Name + ": " + ex.Message);
            }
            }
        }

        private static void PrepareHudTextures(bool inputsChanged)
        {
            PixelTextRenderer.PrepareRenderResources();
            bool detailedMode = Plugin.VillageHudDetailedMode != null && Plugin.VillageHudDetailedMode.Value;
            int configuredFont = Plugin.VillageHudFontSize == null ? 18 : Plugin.VillageHudFontSize.Value;
            float hudScale = Plugin.VillageHudScale == null ? 1f : Mathf.Clamp(Plugin.VillageHudScale.Value, 0.75f, 1.5f);
            int fontSize = Mathf.Clamp(Mathf.RoundToInt((detailedMode ? configuredFont : VillageHudTextRules.CompactFontSize(configuredFont)) * hudScale), 1, 36);
            if (!inputsChanged && _preparedScreenWidth == Screen.width && _preparedScreenHeight == Screen.height &&
                _preparedFontSize == fontSize && _preparedDetailedMode == detailedMode &&
                Mathf.Abs(_preparedHudScale - hudScale) < 0.001f) return;

            _preparedScreenWidth = Screen.width;
            _preparedScreenHeight = Screen.height;
            _kingdomPanelRect = default(Rect);
            _economyPanelRect = default(Rect);
            _kingdomTitleRect = default(Rect);
            _kingdomBodyRect = default(Rect);
            _economyTitleRect = default(Rect);
            _bankRect = default(Rect);
            _walletRect = default(Rect);
            _gemsRect = default(Rect);
            _recruitmentRect = default(Rect);
            _bakeryRect = default(Rect);
            _automationRect = default(Rect);
            _preparedFontSize = fontSize;
            _preparedDetailedMode = detailedMode;
            _preparedHudScale = hudScale;
            const float preferredScale = 1.2f;
            const int padding = 8;
            const int rowGap = 3;
            int maximumWidth = Math.Max(1, Mathf.FloorToInt(Math.Min(HudLayoutRules.VillageHudWidth, Screen.width - 40) / preferredScale));
            int availableHeight = Math.Max(1, Mathf.FloorToInt((Screen.height - HudLayoutRules.SteamCounterClearance - 24) / preferredScale));
            fontSize = HudLayoutRules.FitVillageFontSize(fontSize, maximumWidth, availableHeight, _text ?? string.Empty);
            int titleFontSize = Math.Max(10, fontSize - 2);
            _kingdomTitleTexture = PixelTextRenderer.SectionTitleTexture("KINGDOM", titleFontSize, maximumWidth, false);
            _kingdomBodyTexture = PixelTextRenderer.VillageTexture(_text ?? string.Empty, fontSize, maximumWidth);

            int moneyWidth = Math.Max(1, Mathf.FloorToInt(HudLayoutRules.MoneyHudMaximumWidth(Screen.width) / preferredScale));
            string moneyMeasure = _bankLine + "\n" + _walletLine + "\n" + _gemsLine + "\n" +
                _recruitmentLine + "\n" + _bakeryEconomyLine + "\n" + _automationLine;
            int moneyFont = HudLayoutRules.FitVillageFontSize(fontSize, moneyWidth, availableHeight, moneyMeasure);
            _economyTitleTexture = PixelTextRenderer.SectionTitleTexture("ECONOMY", titleFontSize, moneyWidth, true);
            _bankTexture = PixelTextRenderer.BankTexture(_bankLine, moneyFont, moneyWidth);
            _walletTexture = PixelTextRenderer.CurrencyTexture(_walletLine, moneyFont, moneyWidth);
            _gemsTexture = PixelTextRenderer.GemsTexture(_gemsLine, moneyFont, moneyWidth);
            _recruitmentTexture = PixelTextRenderer.RecruitmentTexture(_recruitmentLine, moneyFont, moneyWidth);
            _bakeryTexture = string.IsNullOrEmpty(_bakeryEconomyLine) ? null : PixelTextRenderer.BakeryTexture(_bakeryEconomyLine, moneyFont, moneyWidth);
            _automationTexture = PixelTextRenderer.AutomationTexture(_automationLine, moneyFont, moneyWidth);

            if (_kingdomTitleTexture == null || _kingdomBodyTexture == null || _economyTitleTexture == null ||
                _bankTexture == null || _walletTexture == null || _gemsTexture == null ||
                _recruitmentTexture == null || _automationTexture == null) return;

            int kingdomContentWidth = Math.Max(_kingdomTitleTexture.width, _kingdomBodyTexture.width);
            int kingdomContentHeight = _kingdomTitleTexture.height + 4 + _kingdomBodyTexture.height;
            int kingdomWidth = Mathf.CeilToInt(kingdomContentWidth * preferredScale) + padding * 2;
            int kingdomHeight = Mathf.CeilToInt(kingdomContentHeight * preferredScale) + padding * 2;
            HudLayoutRules.ClampVillageHudOrigin(Plugin.VillageHudX == null ? 12 : Plugin.VillageHudX.Value,
                Plugin.VillageHudY == null ? HudLayoutRules.SteamCounterClearance : Plugin.VillageHudY.Value,
                kingdomWidth, kingdomHeight, Screen.width, Screen.height, out int kingdomX, out int kingdomY);
            HudPanelBounds kingdomBounds = HudLayoutRules.VillageHud(kingdomX, kingdomY, kingdomWidth, kingdomHeight);
            HudPanelBounds clockBounds = HudLayoutRules.DayClock(Screen.width, Screen.height);
            if (HudLayoutRules.Overlaps(kingdomBounds, clockBounds))
            {
                kingdomY = Math.Max(0, Math.Min(Screen.height - kingdomHeight, HudLayoutRules.SteamCounterClearance));
                kingdomBounds = HudLayoutRules.VillageHud(kingdomX, kingdomY, kingdomWidth, kingdomHeight);
            }

            int economyContentWidth = MaxWidth(_economyTitleTexture, _bankTexture, _walletTexture, _gemsTexture,
                _recruitmentTexture, _bakeryTexture, _automationTexture);
            int economyContentHeight = _economyTitleTexture.height + 4 + _bankTexture.height + rowGap +
                _walletTexture.height + rowGap + _gemsTexture.height + rowGap + _recruitmentTexture.height +
                (_bakeryTexture == null ? 0 : rowGap + _bakeryTexture.height) + rowGap + _automationTexture.height;
            int economyWidth = Mathf.CeilToInt(economyContentWidth * preferredScale) + padding * 2;
            int economyHeight = Mathf.CeilToInt(economyContentHeight * preferredScale) + padding * 2;
            if (!HudLayoutRules.TryPlaceMoneyHud(economyWidth, economyHeight, Screen.width, Screen.height,
                out int economyX, out int economyY)) return;
            HudPanelBounds economyBounds = new HudPanelBounds(economyX, economyY, economyWidth, economyHeight);
            if (HudLayoutRules.Overlaps(economyBounds, kingdomBounds))
            {
                int belowKingdomY = Mathf.CeilToInt(kingdomBounds.Bottom + 8f);
                HudPanelBounds belowKingdom = new HudPanelBounds(economyX, belowKingdomY, economyWidth, economyHeight);
                if (belowKingdom.Bottom <= Screen.height && !HudLayoutRules.Overlaps(belowKingdom, clockBounds))
                    economyBounds = belowKingdom;
                else return;
            }
            _kingdomPanelRect = new Rect(kingdomBounds.X, kingdomBounds.Y, kingdomBounds.Width, kingdomBounds.Height);
            _economyPanelRect = new Rect(economyBounds.X, economyBounds.Y, economyBounds.Width, economyBounds.Height);
            float drawKingdomX = kingdomBounds.X + padding;
            float drawKingdomY = kingdomBounds.Y + padding;
            _kingdomTitleRect = PreparedRect(drawKingdomX, drawKingdomY, _kingdomTitleTexture, preferredScale);
            drawKingdomY += _kingdomTitleRect.height + 4f;
            _kingdomBodyRect = PreparedRect(drawKingdomX, drawKingdomY, _kingdomBodyTexture, preferredScale);

            float drawEconomyX = economyBounds.X + padding;
            float drawEconomyY = economyBounds.Y + padding;
            _economyTitleRect = PreparedRect(drawEconomyX, drawEconomyY, _economyTitleTexture, preferredScale);
            drawEconomyY += _economyTitleRect.height + 4f;
            _bankRect = PreparedRect(drawEconomyX, drawEconomyY, _bankTexture, preferredScale);
            drawEconomyY += _bankRect.height + rowGap;
            _walletRect = PreparedRect(drawEconomyX, drawEconomyY, _walletTexture, preferredScale);
            drawEconomyY += _walletRect.height + rowGap;
            _gemsRect = PreparedRect(drawEconomyX, drawEconomyY, _gemsTexture, preferredScale);
            drawEconomyY += _gemsRect.height + rowGap;
            _recruitmentRect = PreparedRect(drawEconomyX, drawEconomyY, _recruitmentTexture, preferredScale);
            if (_bakeryTexture != null)
            {
                drawEconomyY += _recruitmentRect.height + rowGap;
                _bakeryRect = PreparedRect(drawEconomyX, drawEconomyY, _bakeryTexture, preferredScale);
            }
            _automationRect = PreparedRect(drawEconomyX,
                economyBounds.Bottom - padding - _automationTexture.height * preferredScale,
                _automationTexture, preferredScale);
        }

        private static Rect PreparedRect(float x, float y, Texture2D texture, float scale)
        {
            return texture == null ? default(Rect) : new Rect(x, y, texture.width * scale, texture.height * scale);
        }

        private static int MaxWidth(Texture2D first, Texture2D second, Texture2D third, Texture2D fourth,
            Texture2D fifth, Texture2D sixth, Texture2D seventh)
        {
            int width = 0;
            if (first != null && first.width > width) width = first.width;
            if (second != null && second.width > width) width = second.width;
            if (third != null && third.width > width) width = third.width;
            if (fourth != null && fourth.width > width) width = fourth.width;
            if (fifth != null && fifth.width > width) width = fifth.width;
            if (sixth != null && sixth.width > width) width = sixth.width;
            if (seventh != null && seventh.width > width) width = seventh.width;
            return width;
        }

        internal static void OnGUI()
        {
            if (!Plugin.DiagnosticsRunVillageHUD || !_ready) return;
            Event current = Event.current;
            if (current == null || current.type != EventType.Repaint) return;
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.VillageHudRendering))
            {
            if (_kingdomPanelRect.width > 0f && _kingdomBodyTexture != null)
            {
                PixelTextRenderer.DrawPanel(_kingdomPanelRect);
                PixelTextRenderer.DrawPreparedTexture(_kingdomTitleRect, _kingdomTitleTexture, new Color(0.98f, 0.78f, 0.38f, 1f));
                PixelTextRenderer.DrawPreparedTexture(_kingdomBodyRect, _kingdomBodyTexture, Color.white);
            }
            if (_economyPanelRect.width > 0f && _bankTexture != null && _economyTitleTexture != null)
            {
                PixelTextRenderer.DrawPanel(_economyPanelRect);
                PixelTextRenderer.DrawPreparedTexture(_economyTitleRect, _economyTitleTexture, new Color(0.98f, 0.78f, 0.38f, 1f));
                PixelTextRenderer.DrawPreparedTexture(_bankRect, _bankTexture, Color.white);
                PixelTextRenderer.DrawPreparedTexture(_walletRect, _walletTexture, Color.white);
                PixelTextRenderer.DrawPreparedTexture(_gemsRect, _gemsTexture, new Color(0.70f, 0.86f, 1f, 1f));
                PixelTextRenderer.DrawPreparedTexture(_recruitmentRect, _recruitmentTexture, _recruitmentTint);
                if (_bakeryTexture != null)
                    PixelTextRenderer.DrawPreparedTexture(_bakeryRect, _bakeryTexture, Color.white);
                PixelTextRenderer.DrawPreparedTexture(_automationRect, _automationTexture, _automationTint);
            }
            }
        }

        private static Color AutomationTint()
        {
            if (_automationLine.IndexOf("ERROR ·", StringComparison.Ordinal) >= 0)
                return new Color(1f, 0.46f, 0.36f, 1f);
            return (_automationState & 1) != 0
                ? new Color(0.60f, 0.91f, 0.58f, 1f)
                : new Color(0.78f, 0.76f, 0.70f, 1f);
        }

        private static Color RecruitmentTint()
        {
            if (_recruitmentLine.IndexOf("UNKNOWN", StringComparison.Ordinal) >= 0)
                return new Color(1f, 0.64f, 0.36f, 1f);
            if (_recruitmentLine.IndexOf("FULL", StringComparison.Ordinal) >= 0)
                return new Color(0.60f, 0.91f, 0.58f, 1f);
            if (_recruitmentLine.IndexOf("RECRUITING", StringComparison.Ordinal) >= 0)
                return new Color(0.98f, 0.82f, 0.44f, 1f);
            return Color.white;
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
            _confirmedCliffSide = null;
            _confirmedCliffKingdomId = 0;
            _confirmedCliffIsland = -1;
            _hasLatestSpecialists = false;
            _latestSpecialists = default(SpecialistPopulationSnapshot);
            PixelTextRenderer.CleanupVillageTextures();
            _preparedScreenWidth = -1;
            _preparedScreenHeight = -1;
            _cliffSampleAttempts = 0;
            _nextCliffRetry = 0f;
            _lastWarning = null;
            _lastDiagnosticState = null;
            _lastArcherDiagnosticState = null;
            _lastPikeDiagnosticState = null;
            _lastCliffDiagnosticState = null;
            _peasantsLine = "Peasants --";
            _populationSummaryLine = "Population --/--";
            _farmerLine = "Farmers --";
            _escortLine = "Escorts --/--";
            _armyArcherLine = "Archers    --   --";
            _armyEscortLine = "Escorts    --   --";
            _knightLine = "Knights --";
            _pikeLine = "Specialists  L --  R --";
            _archerLine = "Archers --";
            _archerSidesLine = "Free pos   L --  R --";
            _archerKnightLine = "Guard set  L --  R --";
            _workerCountLine = "Builders -- / 50";
            _walletLine = "Wallet --/--";
            _gemsLine = "Gems --";
            _recruitmentLine = "Recruitment UNKNOWN";
            _workerSideLine = "  Left -- · Right --";
            _workerAvailabilityLine = "  Busy -- · Free --";
            _farmLine = "Plots -- · Farms --";
            _bakeryLine = null;
            _toolLineOne = "Tools · Bows -- · Hammers --";
            _toolLineTwo = "       Scythes -- · Specialists --";
            _toolCompactLine = "Bows -- · Hammers --";
            _toolCompactLineTwo = "Scythes -- · Specialists --";
            _otherToolLine = null;
            _jobsLine = "Jobs --";
            _cliffSideLine = "Cliff: —";
            _wallIntegrityLine = "Walls · L -- · R --";
            _wallLossLine = WallDestructionHistory.DisplayLine;
            _bankLine = "Bank --";
            _automationLine = "AutoBuy OFF · Deposit ON";
            _bakeryEconomyLine = "Bakery --";
            _automationState = -1;
            _automationActivityCandidate = null;
            _automationActivityDisplayed = null;
            _automationActivityCandidateSince = 0f;
            ClearSceneObjectCache();
            _text = null;
            _hasTextInputSnapshot = false;
            Array.Clear(_bodyTextInputSnapshot, 0, _bodyTextInputSnapshot.Length);
            Array.Clear(_previousBodyTextInputSnapshot, 0, _previousBodyTextInputSnapshot.Length);
            Array.Clear(_economyTextInputSnapshot, 0, _economyTextInputSnapshot.Length);
            Array.Clear(_previousEconomyTextInputSnapshot, 0, _previousEconomyTextInputSnapshot.Length);
            _bodyInputsChanged = true;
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
                _farmerCount = farmers;
                _farmerLine = "Farmers " + N(farmers);
                _knightLine = "Knights " + N(knights);
                _archerLine = "Archers -- / " + N(Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value));
                int workerTarget = Plugin.WorkerTarget == null ? 50 : Math.Max(0, Plugin.WorkerTarget.Value);
                _workerCountLine = "Builders " + N(workers).PadLeft(3) + " / " + N(workerTarget).PadLeft(3);
                SampleArcherDistribution(kingdom);
                SamplePikes(kingdom);
            }
            catch (Exception ex)
            {
                _farmerLine = "Farmers --";
                _farmerCount = -1;
                _knightLine = "Knights --";
                _pikeLine = "Specialists  L --  R --";
                _archerLine = "Archers --";
                _archerSidesLine = "Free pos   L --  R --";
                _archerKnightLine = "  Knight Archers --";
                _workerCountLine = "Builders -- /  50";
                ReportWarning("VillageHUD kingdom population read failed: " + ex.GetType().Name);
            }

            try
            {
                if (SmartRecruitmentPopulation.TryReadCached(kingdom, out SmartPopulationSnapshot population, out _))
                {
                    _latestPopulation = population;
                    _hasLatestPopulation = true;
                    _peasantsLine = "Peasants " + N(population.AvailablePeasants);
                }
                else
                {
                    _hasLatestPopulation = false;
                    if (!SmartRecruitmentPopulation.TryCountAvailablePeasantsFromNativeRegistry(
                        kingdom, out int availablePeasants, out string peasantReason))
                        throw new InvalidOperationException(peasantReason ?? "native Peasant registry is unavailable");
                    _peasantsLine = "Peasants " + N(availablePeasants);
                }
                UpdatePopulationSummary();
                _recruitmentLine = "Recruitment " + (AutoBankerRuntime.RecruitmentHudStatus ?? "UNKNOWN");
            }
            catch (Exception ex)
            { _hasLatestPopulation = false; _peasantsLine = "Peasants --"; _populationSummaryLine = "Population --/--"; ReportWarning("VillageHUD Peasant read failed: " + ex.GetType().Name); }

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
                _walletLine = "Wallet " + N(player.coins).PadLeft(5) + "/" + N(AutoDeposit.ActiveWalletCoinLimit).PadLeft(5);
                _gemsLine = "Gems " + N(player.gems).PadLeft(5);
            }
            catch (Exception ex)
            {
                _walletLine = "Wallet " + "--".PadLeft(5) + "/" + "--".PadLeft(5);
                _gemsLine = "Gems " + "--".PadLeft(5);
                ReportWarning("VillageHUD player currency read failed: " + ex.GetType().Name);
            }
        }

        private static void UpdatePopulationSummary()
        {
            if (_hasLatestPopulation && _hasLatestArcherPopulation && _farmerTargetCount >= 0)
            {
                long escortTarget = (long)Math.Max(0, _latestArcherPopulation.KnightAttached) +
                    Math.Max(0, _latestArcherPopulation.AvailableKnightSlots);
                int escorts = escortTarget > int.MaxValue ? int.MaxValue : (int)escortTarget;
                int required = SmartRecruitmentPopulation.RequiredPopulation(
                    _farmerTargetCount,
                    Plugin.WorkerTarget == null ? 50 : Math.Max(0, Plugin.WorkerTarget.Value),
                    Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value),
                    escorts,
                    Plugin.ReservePeasants == null ? 0 : Math.Max(0, Plugin.ReservePeasants.Value),
                    _latestPopulation.Knights,
                    Plugin.EnableSpecialistAutoRecruitment != null && Plugin.EnableSpecialistAutoRecruitment.Value &&
                    _hasLatestSpecialists
                        ? (int)Math.Min(int.MaxValue, (long)(Plugin.SpecialistTargetPerSide == null
                            ? 10 : Math.Max(0, Plugin.SpecialistTargetPerSide.Value)) * _latestSpecialists.SupportedSideCount)
                        : 0);
                _populationSummaryLine = "Population " + N(_latestPopulation.Residents).PadLeft(3) + "/" + N(required).PadLeft(3);
                return;
            }
            _populationSummaryLine = AutoBankerRuntime.PopulationHudSummaryLine ?? "Population --/--";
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
            if (Time.unscaledTime < _nextSceneObjectDiscovery && _toolShops != null) return;
            _nextSceneObjectDiscovery = Time.unscaledTime + HudLayoutRules.SceneObjectDiscoverySeconds;
            if (!NativeShopRegistry.TryGetShops(PerformanceSubsystem.VillageHudSampling,
                out System.Collections.Generic.List<PayableShop> shops, out string reason))
            {
                _toolShops = null;
                throw new InvalidOperationException("native PayableShop registry unavailable: " + reason);
            }
            _toolShops = shops;
        }

        private static void ClearSceneObjectCache()
        {
            _toolShops = null;
            _hasLatestSpecialists = false;
            _latestSpecialists = default(SpecialistPopulationSnapshot);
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

        private static void UpdateAutomationState()
        {
            string recruitmentStatus = AutoBankerRuntime.RecruitmentHudStatus ?? "UNKNOWN";
            if (!string.Equals(recruitmentStatus, _recruitmentStatusSource, StringComparison.Ordinal))
            {
                _recruitmentStatusSource = recruitmentStatus;
                _recruitmentLine = "Recruitment " + recruitmentStatus;
            }
            bool autoBuy = Plugin.AutoBankerEnabled != null && Plugin.AutoBankerEnabled.Value &&
                Plugin.EnableAutomaticPurchases != null && Plugin.EnableAutomaticPurchases.Value;
            bool autoDeposit = Plugin.EnableAutoDeposit != null && Plugin.EnableAutoDeposit.Value;
            int state = (autoBuy ? 1 : 0) | (autoDeposit ? 2 : 0);
            float now = Time.unscaledTime;
            string requested = autoBuy ? AutoBankerRuntime.HudOperationalStatus : "OFF";
            if (string.IsNullOrEmpty(requested)) requested = autoBuy ? "READY" : "OFF";
            bool critical = autoBuy && AutoBankerRuntime.HudOperationalStatusCritical;
            bool statusChanged = state != _automationState || critical != _automationCritical ||
                !string.Equals(requested, _automationRequested, StringComparison.Ordinal);
            if (statusChanged)
            {
                _automationRequested = requested;
                _automationCritical = critical;
                string candidate = critical ? "ERROR · " + requested :
                    string.Equals(requested, "TARGETS MET", StringComparison.Ordinal) || requested.StartsWith("BUYING ", StringComparison.Ordinal)
                        ? requested : "WAITING · " + requested;
                _automationActivityCandidate = candidate;
                if (critical)
                {
                    _automationActivityDisplayed = candidate;
                    _automationActivityCandidateSince = now;
                }
                else
                {
                    _automationActivityCandidateSince = now;
                    if (_automationActivityDisplayed == null) _automationActivityDisplayed = candidate;
                }
            }
            else if (!critical && !string.Equals(_automationActivityDisplayed, _automationActivityCandidate, StringComparison.Ordinal) &&
                now >= _automationActivityCandidateSince && now - _automationActivityCandidateSince >= 2.5f)
            {
                _automationActivityDisplayed = _automationActivityCandidate;
            }
            string activity = autoBuy ? (_automationActivityDisplayed ?? _automationActivityCandidate ?? "WAITING · READY") : "OFF";
            if (_automationState == state && string.Equals(_automationDisplayedActivity, activity, StringComparison.Ordinal) &&
                !statusChanged) return;
            _automationState = state;
            _automationDisplayedActivity = activity;
            _automationLine = "AutoBuy " + (autoBuy ? "ON" : "OFF") + " · Deposit " + (autoDeposit ? "ON" : "OFF") +
                "\nActivity " + activity.PadRight(24);
            _automationTint = critical ? new Color(1f, 0.46f, 0.36f, 1f) :
                autoBuy ? new Color(0.60f, 0.91f, 0.58f, 1f) : new Color(0.78f, 0.76f, 0.70f, 1f);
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
                    _hasLatestArcherPopulation = false;
                    _escortLine = "Escorts --/--";
                    _archerLine = "Archers -- / " + N(Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value));
                    _archerSidesLine = "Free pos   L --  R --";
                    _archerKnightLine = "  Knight Archers --";
                    _armyArcherLine = "Archers    --   --";
                    _armyEscortLine = "Escorts    --   --";
                    ReportScopedDiagnostic(ref _lastArcherDiagnosticState, "unavailable:" + reason,
                        "VillageHUD archer split is unavailable: " + reason + ".");
                    return;
                }

                int cap = Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value);
                _latestArcherPopulation = snapshot;
                _hasLatestArcherPopulation = snapshot.Unresolved == 0;
                _archerLine = "Archers " + N(snapshot.Free).PadLeft(3) + " / " + N(cap).PadLeft(3);
                _archerSidesLine = FormatSideCounts("Free pos", snapshot.FreeLeft, snapshot.FreeRight);
                _archerKnightLine = FormatSideCounts("Guard set", snapshot.GuardLeft, snapshot.GuardRight);
                _armyArcherLine = FormatArmyCounts("Archers", snapshot.GuardLeft, snapshot.GuardRight);
                _armyEscortLine = FormatArmyCounts("Escorts", snapshot.KnightAttachedLeft, snapshot.KnightAttachedRight);
                _escortLine = "Escorts " + N(snapshot.KnightAttached).PadLeft(3) + "/" +
                    N(snapshot.KnightAttached + snapshot.AvailableKnightSlots).PadLeft(3) +
                    " (L " + N(snapshot.KnightAttachedLeft) + " R " + N(snapshot.KnightAttachedRight) + ")";
                _knightLine = FormatArmyCounts("Knights", snapshot.KnightsLeft, snapshot.KnightsRight);
                _archerKnightLine += " · Escort slots " + N(snapshot.AvailableKnightSlots) +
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
                _hasLatestArcherPopulation = false;
                _escortLine = "Escorts --/--";
                _archerLine = "Archers -- / " + N(Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value));
                _archerSidesLine = "Free pos   L --  R --";
                _archerKnightLine = "  Knight Archers --";
                _armyArcherLine = "Archers    --   --";
                _armyEscortLine = "Escorts    --   --";
                ReportWarning("VillageHUD archer assignment read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SamplePikes(Kingdom kingdom)
        {
            try
            {
                if (!SpecialistPopulationResolver.TryRead(kingdom, out SpecialistPopulationSnapshot snapshot, out string reason))
                {
                    _hasLatestSpecialists = false;
                    _pikeLine = "Specialists  L --  R --";
                    ReportScopedDiagnostic(ref _lastPikeDiagnosticState, "unavailable:" + reason,
                        "VillageHUD native specialist side counts are unavailable: " + reason + ".");
                    return;
                }
                _latestSpecialists = snapshot;
                _hasLatestSpecialists = true;
                string label = snapshot.CultureAmbiguous ? "Specialists" : snapshot.DisplayName;
                _pikeLine = FormatArmyCounts(label, snapshot.LeftTotal, snapshot.RightTotal);
                ReportScopedDiagnostic(ref _lastPikeDiagnosticState, "complete",
                    "VillageHUD specialist side counts use distinct native Kingdom.Character identities and native side fields; culture=" + label + ".");
            }
            catch (Exception ex)
            {
                _hasLatestSpecialists = false;
                _pikeLine = "Specialists  L --  R --";
                ReportWarning("VillageHUD pike/Ninja read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SamplePendingTools()
        {
            int bows = 0, hammers = 0, scythes = 0, pikes = 0, ninjas = 0, other = 0;
            try
            {
                System.Collections.Generic.List<PayableShop> shops = _toolShops;
                if (shops == null) throw new InvalidOperationException("native shop cache is unavailable");
                _seenShopIds.Clear();
                for (int i = 0; i < shops.Count; i++)
                {
                    PayableShop shop = shops[i];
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
                        case HudToolCategory.Ninja: added = HudLayoutRules.TryAccumulateCount(ref ninjas, count); break;
                        default: added = HudLayoutRules.TryAccumulateCount(ref other, count); break;
                    }
                    if (!added) throw new InvalidOperationException("Native shop pending-item count was negative or overflowed.");
                }

                _toolLineOne = "Tools · Bows " + N(bows) + " · Hammers " + N(hammers);
                string specialistLabel = _hasLatestSpecialists && !_latestSpecialists.CultureAmbiguous
                    ? _latestSpecialists.DisplayName : "Specialists";
                int specialistTools = checked(pikes + ninjas);
                _toolLineTwo = "       Scythes " + N(scythes) + " · " + specialistLabel + " tools " + N(specialistTools);
                _otherToolLine = other > 0 ? "       Other tools " + N(other) : null;
                _toolCompactLine = "Bows " + N(bows) + " · Hammers " + N(hammers);
                _toolCompactLineTwo = "Scythes " + N(scythes) + " · " + specialistLabel + " tools " + N(specialistTools) +
                    (other > 0 ? " · Other " + N(other) : string.Empty);
            }
            catch (Exception ex)
            {
                _toolLineOne = "Tools · Bows -- · Hammers --";
                _toolLineTwo = "       Scythes -- · Specialists --";
                _toolCompactLine = "Bows -- · Hammers --";
                _toolCompactLineTwo = "Scythes -- · Specialists --";
                _otherToolLine = null;
                ReportWarning("VillageHUD native pending-tool read failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static string FormatSideCounts(string label, int left, int right)
        {
            return (label ?? string.Empty).PadRight(10) + "L " + N(left).PadLeft(3) + " R " + N(right).PadLeft(3);
        }

        private static string FormatArmyCounts(string label, int left, int right)
        {
            return (label ?? string.Empty).PadRight(10) + " " + N(left).PadLeft(3) + "  " + N(right).PadLeft(3);
        }

        private static void SampleBakeries()
        {
            try
            {
                System.Collections.Generic.List<PayableShop> shops = _toolShops;
                if (shops == null) throw new InvalidOperationException("native shop cache is unavailable");
                int bakeryCount = 0;
                int stock = 0;
                int capacity = 0;
                _seenShopIds.Clear();
                for (int i = 0; i < shops.Count; i++)
                {
                    PayableShop shop = shops[i];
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
                _bakeryLine = bakeryCount == 0 ? null : "Bakery " + N(stock).PadLeft(3) + "/" + N(capacity).PadLeft(3);
                _bakeryEconomyLine = bakeryCount == 0 ? null : _bakeryLine + " · En route " +
                    (_hasLatestPopulation ? N(_latestPopulation.BeggarsEnRoute) : "--").PadLeft(3);
            }
            catch (Exception ex)
            {
                _bakeryLine = null;
                _bakeryEconomyLine = null;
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
                    _confirmedCliffSide = side;
                    _confirmedCliffKingdomId = kingdom.GetInstanceID();
                    _confirmedCliffIsland = _sceneIsland;
                    _cliffSideLine = "Cliff: " + side;
                    ReportScopedDiagnostic(ref _lastCliffDiagnosticState, "resolved:" + _sceneIsland + ":" + side,
                        "VillageHUD cliff side resolved from the active Portal.Type.Cliff position and CampfireWorldPosition.");
                }
                else
                {
                    bool destroyedOnKnownSide = cliffCount == 0 && !string.IsNullOrEmpty(_confirmedCliffSide) &&
                        _confirmedCliffKingdomId == kingdom.GetInstanceID() && _confirmedCliffIsland == _sceneIsland;
                    _cliffSideLine = destroyedOnKnownSide
                        ? "Cliff: " + _confirmedCliffSide + " — DESTROYED" : "Cliff: —";
                    ReportScopedDiagnostic(ref _lastCliffDiagnosticState, "unresolved:" + _sceneIsland + ":" + cliffCount,
                        destroyedOnKnownSide
                            ? "The previously confirmed Cliff side is retained for this island after its last active Cliff portal was destroyed."
                            : "VillageHUD cliff side is unavailable: expected exactly one active Cliff portal away from the kingdom center; found " + cliffCount + ".");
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
            // This is an informational snapshot; the HUD itself still refreshes at
            // its normal cadence. Avoid frequent synchronous Unity log writes during
            // repeated wall damage/repair changes.
            _nextWallHealthDiagnostic = now + 30f;
            Plugin.LogSource?.LogInfo(_pendingWallHealthDiagnostic);
            _pendingWallHealthDiagnostic = null;
        }

        private static void SampleFarms(Kingdom kingdom)
        {
            try
            {
                if (kingdom == null || kingdom.Farmlands == null)
                    throw new InvalidOperationException("native Kingdom.Farmlands collection is unavailable");
                var farmlands = kingdom.Farmlands;
                int farms = 0, spots = 0;
                _seenFarmhouseIds.Clear();
                _farmerTargetCount = -1;
#if BETTERKINGDOM_MACOS
                foreach (Farmland farmland in farmlands)
                {
                    AccumulateFarmSummary(farmland, ref spots, ref farms);
                }
#else
                int count = farmlands.Count;
                if (count < 0) throw new InvalidOperationException("native farmland count is negative");
                var snapshot = new Il2CppReferenceArray<Farmland>(count);
                farmlands.CopyTo(snapshot, 0);
                for (int i = 0; i < snapshot.Length; i++)
                    AccumulateFarmSummary(snapshot[i], ref spots, ref farms);
#endif
                _farmerTargetCount = spots;
                _farmLine = "Plots " + N(spots) + " · Farms " + N(farms);
                UpdatePopulationSummary();
            }
            catch (Exception ex)
            {
                _farmerTargetCount = -1;
                _farmLine = "Plots -- · Farms --";
                UpdatePopulationSummary();
                ReportWarning("VillageHUD farm read failed: " + ex.GetType().Name);
            }
        }

        private static void AccumulateFarmSummary(Farmland farmland, ref int spots, ref int farms)
        {
            if (farmland == null || farmland.gameObject == null || !farmland.gameObject.activeInHierarchy ||
                !farmland.farmable) return;
            Farmhouse farmhouse = farmland.farmhouse;
            if (farmhouse == null || farmhouse.isStable) return;
            int farmhouseId = farmhouse.GetInstanceID();
            if (farmhouseId == 0) throw new InvalidOperationException("native Farmhouse has a zero instance ID");
            if (_seenFarmhouseIds.Add(farmhouseId)) farms = checked(farms + 1);
            spots = checked(spots + 1);
        }

        private static void SampleBank(Kingdom kingdom, Game game, int islandIndex)
        {
            int balance;
            string reason;
            bool available = BankBalanceResolver.TryRead(kingdom, game, islandIndex, out balance, out reason);
            _bankLine = "Bank " + (available ? N(balance) : "--").PadLeft(13);
        }

        private static bool RenderedInputsChanged(bool detailedMode, bool layoutChanged)
        {
            int i = 0;
            _bodyTextInputSnapshot[i++] = _peasantsLine;
            _bodyTextInputSnapshot[i++] = _farmerLine;
            _bodyTextInputSnapshot[i++] = _knightLine;
            _bodyTextInputSnapshot[i++] = _pikeLine;
            _bodyTextInputSnapshot[i++] = _archerLine;
            _bodyTextInputSnapshot[i++] = _armyArcherLine;
            _bodyTextInputSnapshot[i++] = _armyEscortLine;
            _bodyTextInputSnapshot[i++] = _archerSidesLine;
            _bodyTextInputSnapshot[i++] = _archerKnightLine;
            _bodyTextInputSnapshot[i++] = _workerCountLine;
            _bodyTextInputSnapshot[i++] = _workerSideLine;
            _bodyTextInputSnapshot[i++] = _workerAvailabilityLine;
            _bodyTextInputSnapshot[i++] = _farmLine;
            _bodyTextInputSnapshot[i++] = _bakeryLine;
            _bodyTextInputSnapshot[i++] = _toolLineOne;
            _bodyTextInputSnapshot[i++] = _toolLineTwo;
            _bodyTextInputSnapshot[i++] = _toolCompactLine;
            _bodyTextInputSnapshot[i++] = _toolCompactLineTwo;
            _bodyTextInputSnapshot[i++] = _otherToolLine;
            _bodyTextInputSnapshot[i++] = _jobsLine;
            _bodyTextInputSnapshot[i++] = _cliffSideLine;
            _bodyTextInputSnapshot[i++] = _wallIntegrityLine;
            _bodyTextInputSnapshot[i++] = _wallLossLine;
            _bodyTextInputSnapshot[i++] = _populationSummaryLine;
            _bodyTextInputSnapshot[i++] = _escortLine;

            _economyTextInputSnapshot[0] = _bankLine;
            _economyTextInputSnapshot[1] = _walletLine;
            _economyTextInputSnapshot[2] = _gemsLine;
            _economyTextInputSnapshot[3] = _recruitmentLine;
            _economyTextInputSnapshot[4] = _bakeryEconomyLine;
            _economyTextInputSnapshot[5] = _automationLine;

            bool hadSnapshot = _hasTextInputSnapshot;
            bool bodyChanged = VillageHudTextRules.SnapshotChanged(_bodyTextInputSnapshot,
                _previousBodyTextInputSnapshot, hadSnapshot, detailedMode, _lastDetailedMode);
            bool economyChanged = VillageHudTextRules.SnapshotChanged(_economyTextInputSnapshot,
                _previousEconomyTextInputSnapshot, hadSnapshot, detailedMode, _lastDetailedMode);
            _bodyInputsChanged = bodyChanged || layoutChanged || !hadSnapshot;
            bool changed = _bodyInputsChanged || economyChanged || layoutChanged || !hadSnapshot;
            if (!changed) return false;
            Array.Copy(_bodyTextInputSnapshot, _previousBodyTextInputSnapshot, _bodyTextInputSnapshot.Length);
            Array.Copy(_economyTextInputSnapshot, _previousEconomyTextInputSnapshot, _economyTextInputSnapshot.Length);
            _hasTextInputSnapshot = true;
            _lastDetailedMode = detailedMode;
            return true;
        }

        private static void RebuildText()
        {
            bool detailedMode = Plugin.VillageHudDetailedMode != null && Plugin.VillageHudDetailedMode.Value;
            StringBuilder builder = _hudTextBuilder;
            builder.Clear();
            bool hasLine = false;
            if (!detailedMode)
            {
                string farmerTarget = _farmerCount < 0 || _farmerTargetCount < 0
                    ? "Farmers --/--" : "Farmers " + N(_farmerCount).PadLeft(3) + "/" + N(_farmerTargetCount).PadLeft(3);
                AppendHudLine(builder, ref hasLine, _populationSummaryLine);
                AppendHudLine(builder, ref hasLine, _cliffSideLine);
                AppendHudLine(builder, ref hasLine, farmerTarget);
                AppendHudLine(builder, ref hasLine, _archerLine);
                AppendHudLine(builder, ref hasLine, _workerCountLine);
                AppendHudLine(builder, ref hasLine, _escortLine);
                AppendHudLine(builder, ref hasLine, "ARMY");
                AppendHudLine(builder, ref hasLine, "           L    R");
                AppendHudLine(builder, ref hasLine, _armyArcherLine);
                AppendHudLine(builder, ref hasLine, _knightLine);
                AppendHudLine(builder, ref hasLine, _armyEscortLine);
                AppendHudLine(builder, ref hasLine, _pikeLine);
                AppendHudLine(builder, ref hasLine, _peasantsLine);
            }
            else
            {
                AppendHudLine(builder, ref hasLine, _populationSummaryLine);
                AppendHudLine(builder, ref hasLine, _peasantsLine);
                AppendHudLine(builder, ref hasLine, _toolLineOne);
                AppendHudLine(builder, ref hasLine, _toolLineTwo);
                if (!string.IsNullOrEmpty(_otherToolLine)) AppendHudLine(builder, ref hasLine, _otherToolLine);
                AppendHudLine(builder, ref hasLine, _farmerLine + " / " + _farmLine.Trim());
                if (!string.IsNullOrEmpty(_bakeryLine)) AppendHudLine(builder, ref hasLine, _bakeryLine);
                AppendHudLine(builder, ref hasLine, _workerCountLine + " · " + _workerSideLine.Trim());
                AppendHudLine(builder, ref hasLine, _workerAvailabilityLine + " · " + _jobsLine);
                AppendHudLine(builder, ref hasLine, "ARMY");
                AppendHudLine(builder, ref hasLine, "           L    R");
                AppendHudLine(builder, ref hasLine, _archerLine);
                AppendHudLine(builder, ref hasLine, _archerSidesLine);
                AppendHudLine(builder, ref hasLine, _archerKnightLine);
                AppendHudLine(builder, ref hasLine, _escortLine);
                AppendHudLine(builder, ref hasLine, _knightLine);
                AppendHudLine(builder, ref hasLine, _armyEscortLine);
                AppendHudLine(builder, ref hasLine, _pikeLine);
                AppendHudLine(builder, ref hasLine, _wallIntegrityLine);
                AppendHudLine(builder, ref hasLine, _wallLossLine);
                AppendHudLine(builder, ref hasLine, _cliffSideLine);
            }
            string nextText = builder.ToString();
            if (string.Equals(nextText, _text, StringComparison.Ordinal))
            {
                return;
            }
            _text = nextText;
        }

        private static void AppendHudLine(StringBuilder builder, ref bool hasLine, string line)
        {
            if (hasLine) builder.Append('\n');
            builder.Append(line ?? string.Empty);
            hasLine = true;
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
            PixelTextRenderer.CleanupVillageTextures();
            _preparedScreenWidth = -1;
            _preparedScreenHeight = -1;
            _nextStatisticsRefresh = 0f;
            _nextCurrencyRefresh = 0f;
            _nextBankRefresh = 0f;
            _nextFarmRefresh = 0f;
            ClearSceneObjectCache();
            _cliffSampleAttempts = 0;
            _nextCliffRetry = 0f;
            _text = null;
            _kingdomTitleTexture = _kingdomBodyTexture = _economyTitleTexture = null;
            _bankTexture = _walletTexture = _gemsTexture = _automationTexture = null;
            _recruitmentTexture = _bakeryTexture = null;
            _hasLatestPopulation = false;
            _hasLatestArcherPopulation = false;
            _hasLatestSpecialists = false;
            _latestSpecialists = default(SpecialistPopulationSnapshot);
            _farmerCount = _farmerTargetCount = -1;
            _lastArcherDiagnosticState = null;
            _lastPikeDiagnosticState = null;
            _lastCliffDiagnosticState = null;
            _bankLine = "Bank --";
            _walletLine = "Wallet --/--";
            _gemsLine = "Gems --";
            _recruitmentLine = "Recruitment UNKNOWN";
            _bakeryEconomyLine = "Bakery --";
            _populationSummaryLine = "Population --/--";
            _peasantsLine = "Peasants --";
            _farmerLine = "Farmers --";
            _escortLine = "Escorts --/--";
            _armyArcherLine = "Archers    --   --";
            _armyEscortLine = "Escorts    --   --";
            _knightLine = "Knights --";
            _pikeLine = "Specialists  L --  R --";
            _archerLine = "Archers --";
            _archerSidesLine = "Free pos   L --  R --";
            _archerKnightLine = "Guard set  L --  R --";
            _workerCountLine = "Builders -- / 50";
            _workerSideLine = "  Left -- · Right --";
            _workerAvailabilityLine = "  Busy -- · Free --";
            _farmLine = "Plots -- · Farms --";
            _bakeryLine = null;
            _toolLineOne = "Tools · Bows -- · Hammers --";
            _toolLineTwo = "       Scythes -- · Specialists --";
            _toolCompactLine = "Bows -- · Hammers --";
            _toolCompactLineTwo = "Scythes -- · Specialists --";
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

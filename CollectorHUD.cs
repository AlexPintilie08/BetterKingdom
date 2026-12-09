using System;
using UnityEngine;
using UnityEngine.UI;

namespace BetterKingdom.Collectors
{
    internal static class CollectorHUD
    {
        private static GameObject _root;
        private static Canvas _canvas;
        private static Image _image;
        private static Texture2D _texture;
        private static Sprite _sprite;
        private static float _nextRefresh;
        private static float _nextClockRefresh;
        private static float _nextPopulationRefresh;
        private static float _nextWalletRefresh;
        private static float _nextBankRefresh;
        private static float _nextDiagnostic;
        private static string _lastText;
        private static string _lastDiagnosticState;
        private static string _pendingDiagnosticState;
        private static string _pendingDiagnosticDetail;
        private static string _dayLine = "DAY -- --:-- --";
        private static string _seasonLine = "SEASON -- DAY --";
        private static string _walletLine = "COINS -- GEMS --";
        private static string _populationLine = "A -- W -- F -- P -- K --";
        private static string _peasantsLine = "PEASANTS --";
        private static string _workerLine = "WORKERS L -- R -- BUSY -- FREE --";
        private static string _farmLine = "FARMS -- PLOTS --";
        private static string _collectorLine = "COLLECTORS --";
        private static string _bankLine = "BANK --";
        private static HudSnapshotFields _renderedFields;
        private static bool _unifiedRendererReady;

        internal static bool CanSuppressDayClock
        {
            get
            {
                bool enabled = Plugin.EnableHUD != null && Plugin.EnableHUD.Value;
                return HudParityRules.ShouldReplaceDayClockStatus(enabled,
                    Plugin.VillageHudVisible != null && Plugin.VillageHudVisible.Value,
                    _unifiedRendererReady && _renderedFields != HudSnapshotFields.None);
            }
        }

        internal static void Tick(Transform parent, Kingdom kingdom, Game game, int islandIndex)
        {
            if (Plugin.EnableHUD == null || !Plugin.EnableHUD.Value)
            {
                _unifiedRendererReady = false;
                if (_canvas != null) _canvas.enabled = false;
                BankBalanceResolver.Reset();
                ReportDiagnostic("disabled", "HUD config is disabled; canvas=" + (_canvas != null));
                return;
            }
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.5f;
            _unifiedRendererReady = false;
            try
            {
                EnsureCanvas(parent);
                if (_canvas == null || _image == null)
                {
                    _renderedFields = HudSnapshotFields.None;
                    BankBalanceResolver.Reset();
                    ReportDiagnostic("canvas-unavailable", "scene island=" + islandIndex + " parent=" + (parent != null) +
                        " canvas=" + (_canvas != null) + " image=" + (_image != null));
                    return;
                }
                _canvas.enabled = kingdom != null;
                _image.enabled = kingdom != null;
                if (kingdom == null)
                {
                    _renderedFields = HudSnapshotFields.None;
                    BankBalanceResolver.Reset();
                    ReportDiagnostic("kingdom-unavailable", "scene island=" + islandIndex + " HUD canvas hidden; kingdom=null");
                    return;
                }

                if (!DayClockRenderer.IsReady)
                {
                    _renderedFields = HudSnapshotFields.None;
                    SampleCollectors();
                    SampleBank(kingdom, game, islandIndex);
                    SetText(_collectorLine + "\n" + _bankLine);
                    ReportDiagnostic("bridge-unavailable", "compact Collector HUD retained; DayClock and integrated statistics remain unsuppressed");
                    return;
                }

                float now = Time.unscaledTime;
                if (now >= _nextClockRefresh)
                {
                    _nextClockRefresh = now + 1f;
                    SampleClock();
                }
                if (now >= _nextWalletRefresh)
                {
                    _nextWalletRefresh = now + 1f;
                    SampleWallet(kingdom);
                }
                if (now >= _nextPopulationRefresh)
                {
                    _nextPopulationRefresh = now + 2f;
                    SamplePopulation(kingdom);
                    SampleWorkerAssignments(kingdom);
                    SampleFarms();
                }
                SampleCollectors();
                if (now >= _nextBankRefresh)
                {
                    _nextBankRefresh = now + 1f;
                    SampleBank(kingdom, game, islandIndex);
                }
                string value = _dayLine + "\n" + _seasonLine + "\n" + _walletLine + "\n" +
                    _populationLine + "\n" + _peasantsLine + "\n" + _workerLine + "\n" +
                    _farmLine + "\n" + _collectorLine + "\n" + _bankLine;
                _renderedFields = HudSnapshotFields.FullDayClockParity;
                if (!string.Equals(value, _lastText, StringComparison.Ordinal)) SetText(value);
                _unifiedRendererReady = _canvas.enabled && _image.enabled && _image.sprite != null &&
                    _root != null && _root.activeInHierarchy;
                ReportDiagnostic(_unifiedRendererReady ? "unified-visible" : "unified-renderer-unavailable",
                    "scene island=" + islandIndex + " renderer=" + _unifiedRendererReady +
                    " fields=" + _renderedFields + " text=" + value.Replace('\n', '|'));
            }
            catch (Exception ex)
            {
                _unifiedRendererReady = false;
                _renderedFields = HudSnapshotFields.None;
                if (!DayClockRenderer.IsReady && _image != null) _image.enabled = false;
                ReportDiagnostic("refresh-exception:" + ex.GetType().Name,
                    "HUD refresh exception=" + ex.GetType().Name + ": " + ex.Message);
            }
        }

        internal static void Cleanup()
        {
            _unifiedRendererReady = false;
            _renderedFields = HudSnapshotFields.None;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_sprite != null) UnityEngine.Object.Destroy(_sprite);
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
            _root = null; _canvas = null; _image = null; _sprite = null; _texture = null;
            _lastText = null; _lastDiagnosticState = null; _pendingDiagnosticState = null;
            _pendingDiagnosticDetail = null; _nextRefresh = 0f; _nextClockRefresh = 0f;
            _nextPopulationRefresh = 0f; _nextWalletRefresh = 0f; _nextBankRefresh = 0f; _nextDiagnostic = 0f;
            BankBalanceResolver.Reset();
        }

        private static void SampleClock()
        {
            try
            {
                if (!Managers.InstExists) throw new InvalidOperationException("Managers.InstExists=false");
                Managers managers = Managers.Inst;
                if (managers == null) throw new InvalidOperationException("Managers.Inst=null");
                Director director = managers.director;
                if (director == null) throw new InvalidOperationException("Managers.director=null");

                int day = director.CurrentDayForSpawning;
                float time = director.currentTime;
                string phase = director.IsNight ? "NIGHT" : director.IsDaytime ? "DAY" : "--";
                if (day < 0 || !Finite(time) || time < 0f)
                    _dayLine = "DAY -- --:-- " + phase;
                else
                {
                    int hour = Mathf.FloorToInt(time);
                    int minute = Mathf.Clamp(Mathf.FloorToInt((time - hour) * 60f), 0, 59);
                    _dayLine = "DAY " + N(day) + " " + hour.ToString("00", System.Globalization.CultureInfo.InvariantCulture) +
                        ":" + minute.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + " " + phase;
                }
                string season = director.CurrentSeason.ToString().ToUpperInvariant();
                int seasonDay = director.CurrentSeasonDay;
                _seasonLine = "SEASON " + (string.IsNullOrEmpty(season) ? "--" : season) + " DAY " + N(seasonDay);
            }
            catch (Exception ex)
            {
                _dayLine = "DAY -- --:-- --";
                _seasonLine = "SEASON -- DAY --";
                ReportDiagnostic("clock-unavailable", "native Director snapshot unavailable: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SampleWallet(Kingdom kingdom)
        {
            try
            {
                Player player = kingdom == null ? null : kingdom.GetPlayer(0);
                if (player == null) throw new InvalidOperationException("Kingdom.GetPlayer(0)=null");
                int coins = player.coins;
                int gems = player.gems;
                _walletLine = "COINS " + N(coins) + " GEMS " + N(gems);
            }
            catch (Exception ex)
            {
                _walletLine = "COINS -- GEMS --";
                ReportDiagnostic("wallet-unavailable", "Player 1 wallet snapshot unavailable: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void SamplePopulation(Kingdom kingdom)
        {
            try { _archers = N(kingdom.Archers.Count); } catch { _archers = "--"; }
            try { _workers = N(kingdom.Workers.Count); } catch { _workers = "--"; }
            try { _farmers = N(kingdom.Farmers.Count); } catch { _farmers = "--"; }
            try { _pikemen = N(kingdom.Pikemen.Count); } catch { _pikemen = "--"; }
            try { _knights = N(kingdom.Knights.Count); } catch { _knights = "--"; }
            _populationLine = "A " + _archers + " W " + _workers + " F " + _farmers + " P " + _pikemen + " K " + _knights;
            try { _peasantsLine = "PEASANTS " + N(UnityEngine.Object.FindObjectsOfType<Peasant>().Length); }
            catch { _peasantsLine = "PEASANTS --"; }
        }

        private static void SampleWorkerAssignments(Kingdom kingdom)
        {
            try
            {
                int registered = kingdom.Workers.Count;
                Worker[] workers = UnityEngine.Object.FindObjectsOfType<Worker>();
                if (workers == null || workers.Length != registered)
                { _workerLine = "WORKERS L -- R -- BUSY -- FREE --"; return; }

                float center = kingdom.CampfireWorldPosition;
                int left = 0, right = 0, busy = 0, observed = 0;
                for (int i = 0; i < workers.Length; i++)
                {
                    Worker worker = workers[i];
                    if (worker == null || worker.gameObject == null || !worker.gameObject.activeInHierarchy) continue;
                    observed++;
                    if (worker.transform.position.x < center) left++; else right++;
                    if (worker._currentWork != null || worker._queuedWork != null) busy++;
                }
                if (observed != registered)
                { _workerLine = "WORKERS L -- R -- BUSY -- FREE --"; return; }
                _workerLine = "WORKERS L " + N(left) + " R " + N(right) + " BUSY " + N(busy) + " FREE " + N(registered - busy);
            }
            catch (Exception ex)
            {
                _workerLine = "WORKERS L -- R -- BUSY -- FREE --";
                ReportDiagnostic("worker-details-unavailable", "worker assignment snapshot unavailable: " + ex.GetType().Name);
            }
        }

        private static void SampleFarms()
        {
            try
            {
                Farmhouse[] farmhouses = UnityEngine.Object.FindObjectsOfType<Farmhouse>();
                int farms = 0, plots = 0;
                for (int i = 0; i < farmhouses.Length; i++)
                {
                    Farmhouse farmhouse = farmhouses[i];
                    if (farmhouse == null || !farmhouse.gameObject.activeInHierarchy || farmhouse.isStable) continue;
                    farms++;
                    if (farmhouse.farmlands == null) { _farmLine = "FARMS -- PLOTS --"; return; }
                    plots += farmhouse.farmlands.Count;
                }
                _farmLine = "FARMS " + N(farms) + " PLOTS " + N(plots);
            }
            catch (Exception ex)
            {
                _farmLine = "FARMS -- PLOTS --";
                ReportDiagnostic("farms-unavailable", "farmhouse snapshot unavailable: " + ex.GetType().Name);
            }
        }

        private static void SampleCollectors()
        {
            int count = 0;
            foreach (CollectorNPC collector in CollectorNPC.Active)
                if (collector != null && collector.isActiveAndEnabled && collector.gameObject.activeInHierarchy && collector.Farmer != null)
                    count++;
            _collectorLine = "COLLECTORS " + N(count);
        }

        private static void SampleBank(Kingdom kingdom, Game game, int islandIndex)
        {
            try
            {
                int balance;
                string reason;
                bool available = BankBalanceResolver.TryRead(kingdom, game, islandIndex, out balance, out reason);
                _bankLine = available ? "BANK " + N(balance) : "BANK --";
                ReportDiagnostic(available ? "bank-visible" : "bank-unavailable",
                    "island=" + islandIndex + " bank=" + (available ? N(balance) : "--") + " source=" + reason);
            }
            catch (Exception ex)
            {
                _bankLine = "BANK --";
                ReportDiagnostic("bank-refresh-exception", "bank snapshot unavailable: " + ex.GetType().Name);
            }
        }

        private static void EnsureCanvas(Transform parent)
        {
            if (parent == null) return;
            if (_root != null && _canvas != null && _image != null && _root.transform.parent == parent) return;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null; _canvas = null; _image = null;
            _root = new GameObject("Better Kingdom Collector HUD");
            _root.AddComponent<RectTransform>();
            _root.transform.SetParent(parent, false);
            _canvas = _root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.pixelPerfect = true;
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = 10;

            GameObject imageObject = new GameObject("Unified Better Kingdom Status");
            imageObject.AddComponent<RectTransform>();
            imageObject.transform.SetParent(_root.transform, false);
            imageObject.AddComponent<CanvasRenderer>();
            _image = imageObject.AddComponent<Image>();
            _image.raycastTarget = false;
            RectTransform rect = _image.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(Mathf.Max(20f, Screen.safeArea.xMin + 20f),
                Mathf.Max(20f, Screen.safeArea.yMin + 20f));
            rect.sizeDelta = Vector2.zero;
            if (_sprite != null && _texture != null)
            {
                _image.sprite = _sprite;
                rect.sizeDelta = new Vector2(_texture.width, _texture.height);
            }
            _lastText = null;
        }

        private static void ReportDiagnostic(string state, string detail)
        {
            if (Plugin.LogSource == null) return;
            if (_lastDiagnosticState != null && Time.unscaledTime < _nextDiagnostic)
            {
                _pendingDiagnosticState = state;
                _pendingDiagnosticDetail = detail;
                return;
            }
            if (_pendingDiagnosticState != null)
            {
                state = _pendingDiagnosticState;
                detail = _pendingDiagnosticDetail;
            }
            _lastDiagnosticState = state;
            _pendingDiagnosticState = null;
            _pendingDiagnosticDetail = null;
            _nextDiagnostic = Time.unscaledTime + 30f;
            Plugin.LogSource.LogInfo("Collector HUD: " + detail);
        }

        private static void SetText(string value)
        {
            if (_image == null) return;
            if (string.Equals(value, _lastText, StringComparison.Ordinal))
            {
                if (_image.sprite != _sprite && _sprite != null) _image.sprite = _sprite;
                return;
            }
            int lineWidth = 0;
            string[] lines = value.Split('\n');
            foreach (string line in lines) lineWidth = Math.Max(lineWidth, line.Length);
            const int pixelScale = 2;
            int width = Math.Max(1, lineWidth * 6 * pixelScale);
            int height = lines.Length * 7 * pixelScale + (lines.Length - 1) * 3 * pixelScale;
            var pixels = new Color32[width * height];
            var clear = new Color32(0, 0, 0, 0);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;
            var shadow = new Color32(24, 20, 17, 235);
            var ink = new Color32(235, 216, 169, 255);

            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                string line = lines[lineIndex];
                int originY = height - (lineIndex + 1) * 7 * pixelScale - lineIndex * 3 * pixelScale;
                for (int charIndex = 0; charIndex < line.Length; charIndex++)
                {
                    if (!HudLayoutRules.TryGetGlyph(char.ToUpperInvariant(line[charIndex]), out string[] glyph)) continue;
                    int originX = charIndex * 6 * pixelScale;
                    for (int y = 0; y < 7; y++)
                        for (int x = 0; x < 5; x++)
                            if (glyph[6 - y][x] == '1')
                            {
                                PutBlock(pixels, width, height, originX + x * pixelScale + 1, originY + y * pixelScale - 1, pixelScale, shadow);
                                PutBlock(pixels, width, height, originX + x * pixelScale, originY + y * pixelScale, pixelScale, ink);
                            }
                }
            }

            if (_texture != null && _texture.width == width && _texture.height == height && _sprite != null)
            {
                _texture.SetPixels32(pixels);
                _texture.Apply(false, false);
            }
            else
            {
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0f, 0f), 1f);
                Sprite oldSprite = _sprite;
                Texture2D oldTexture = _texture;
                _sprite = sprite; _texture = texture; _image.sprite = sprite;
                if (oldSprite != null) UnityEngine.Object.Destroy(oldSprite);
                if (oldTexture != null) UnityEngine.Object.Destroy(oldTexture);
            }
            RectTransform rect = _image.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(width, height);
            _lastText = value;
        }

        private static void PutBlock(Color32[] pixels, int width, int height, int x0, int y0, int size, Color32 color)
        {
            for (int y = y0; y < y0 + size; y++)
                for (int x = x0; x < x0 + size; x++)
                    if (x >= 0 && y >= 0 && x < width && y < height) pixels[y * width + x] = color;
        }

        private static string N(int value)
        { return value < 0 ? "--" : value.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private static string _archers = "--", _workers = "--", _farmers = "--", _pikemen = "--", _knights = "--";
    }
}

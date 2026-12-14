using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BetterKingdom.Collectors
{
    internal sealed class AutoBankerSmokeLog
    {
        internal const int DefaultMaxBytes = 8 * 1024 * 1024;
        // AutoBanker evaluates every 0.5 seconds, but its full diagnostic summary is
        // maintenance data. Sampling it at the transaction cadence caused a large
        // synchronous file write roughly once per second on the Unity main thread.
        private const float DiagnosticSampleInterval = 15f;
        private const double RoutineFlushIntervalSeconds = 15d;
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private static readonly int NewLineSize = Utf8.GetByteCount(Environment.NewLine);
        private static readonly string[] EvaluationPoints =
        {
            "SMOKE-004", "SMOKE-005", "SMOKE-006", "SMOKE-007", "SMOKE-008", "SMOKE-009",
            "SMOKE-010", "SMOKE-011", "SMOKE-012", "SMOKE-013", "SMOKE-014", "SMOKE-015",
            "SMOKE-016", "SMOKE-017", "SMOKE-018", "SMOKE-019", "SMOKE-020", "SMOKE-021",
            "SMOKE-022", "SMOKE-023", "SMOKE-024", "SMOKE-025", "SMOKE-026", "SMOKE-027", "SMOKE-028", "SMOKE-029"
        };
        private static readonly string[] SummaryKeys =
        {
            "Plugin", "AutoBanker", "AutomaticPurchases", "OnePurchaseTestMode", "Scene", "Island", "GameDay",
            "WorldReady", "GameTime", "PersistenceReady", "SinglePlayer", "WorldAuthority", "Bank", "BankSource",
            "BankReserve", "DailySpendDiagnostics", "SpendableCoins", "PlayerWallet", "Peasants", "Farmers",
            "Builders", "BuilderTarget", "Archers", "FarmPlots", "UnclaimedTools", "NextPurchase", "ShopFound", "CanPurchase",
            "PopulationTarget", "SpecialistPopulation", "BakeryRecruitment", "RecruitmentStatus", "RecruitmentGate",
            "BlockingReason", "LastTransaction"
        };

        private readonly object _sync = new object();
        private readonly StringBuilder _buffer = new StringBuilder();
        private readonly Dictionary<string, string> _lastPointState = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _summary = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _seenThisCycle = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, DateTime> _routineErrorTimes = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly Action<string> _onFailure;
        private readonly int _maxBytes;
        private string _path;
        private string _sessionId;
        private DateTime _lastFlushUtc;
        private int _bufferBytes;
        private float _nextDiagnosticSample;
        private bool _cycleRunning;
        private bool _sampleCycle = true;
        private bool _disabled;

        internal AutoBankerSmokeLog(string pluginDirectory, Action<string> onFailure = null, int maxBytes = DefaultMaxBytes)
        {
            _onFailure = onFailure;
            _maxBytes = Math.Max(4096, maxBytes);
            _path = Path.Combine(pluginDirectory ?? string.Empty, "BetterKingdom-SmokeTest.txt");
            _summary["Plugin"] = "BetterKingdom UNKNOWN";
            _summary["AutoBanker"] = "UNKNOWN";
            _summary["AutomaticPurchases"] = "UNKNOWN";
            _summary["OnePurchaseTestMode"] = "UNKNOWN";
            _summary["Scene"] = "UNKNOWN";
            _summary["Island"] = "UNKNOWN";
            _summary["GameDay"] = "UNKNOWN";
            _summary["WorldReady"] = "UNKNOWN";
            _summary["GameTime"] = "UNKNOWN";
            _summary["PersistenceReady"] = "UNKNOWN";
            _summary["SinglePlayer"] = "UNKNOWN";
            _summary["WorldAuthority"] = "UNKNOWN";
            _summary["Bank"] = "UNKNOWN";
            _summary["BankSource"] = "UNKNOWN";
            _summary["BankReserve"] = "UNKNOWN";
            _summary["DailySpendDiagnostics"] = "UNKNOWN";
            _summary["SpendableCoins"] = "UNKNOWN";
            _summary["PlayerWallet"] = "UNKNOWN";
            _summary["Peasants"] = "UNKNOWN";
            _summary["Farmers"] = "UNKNOWN";
            _summary["Builders"] = "UNKNOWN";
            _summary["BuilderTarget"] = "UNKNOWN";
            _summary["Archers"] = "UNKNOWN";
            _summary["FarmPlots"] = "UNKNOWN";
            _summary["UnclaimedTools"] = "UNKNOWN";
            _summary["NextPurchase"] = "UNKNOWN";
            _summary["ShopFound"] = "UNKNOWN";
            _summary["CanPurchase"] = "UNKNOWN";
            _summary["PopulationTarget"] = "UNKNOWN";
            _summary["SpecialistPopulation"] = "UNKNOWN";
            _summary["BakeryRecruitment"] = "UNKNOWN";
            _summary["RecruitmentStatus"] = "UNKNOWN";
            _summary["RecruitmentGate"] = "UNKNOWN";
            _summary["BlockingReason"] = "NONE";
            _summary["LastTransaction"] = "NONE";
        }

        internal string FilePath { get { return _path; } }
        internal bool IsDisabled { get { return _disabled; } }

        internal void StartSession(string version)
        {
            lock (_sync)
            {
                if (_disabled) return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path));
                    TrimFileIfNeeded();
                    _sessionId = Guid.NewGuid().ToString("N");
                    _lastFlushUtc = DateTime.UtcNow;
                    AppendLocked("============================================================");
                    AppendLocked(Format("[INFO]", "Session start; SessionId=" + _sessionId + "; Plugin=BetterKingdom " + version + "; GameDay=UNKNOWN"));
                    AppendLocked(Format("[INFO]", "Diagnostics file initialized; max size=" + _maxBytes + " bytes."));
                    FlushCore();
                }
                catch (Exception ex) { Disable("session initialization failed: " + ex.GetType().Name + ": " + ex.Message); }
            }
        }

        internal void BeginCycle(float? unscaledTime = null)
        {
            lock (_sync)
            {
                _cycleRunning = true;
                _sampleCycle = !unscaledTime.HasValue || unscaledTime.Value >= _nextDiagnosticSample;
                if (!_sampleCycle) return;
                if (unscaledTime.HasValue)
                    _nextDiagnosticSample = unscaledTime.Value + DiagnosticSampleInterval;
                _seenThisCycle.Clear();
            }
        }

        internal void Point(string id, string state, string detail, string transactionId = null, bool flush = false)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            lock (_sync)
            {
                if (_disabled) return;
                bool transaction = !string.IsNullOrEmpty(transactionId);
                if (_cycleRunning && !_sampleCycle && !transaction && !flush) return;
                state = NormalizeState(state);
                detail = Clean(detail);
                if (_cycleRunning && _sampleCycle && IsEvaluationPoint(id)) _seenThisCycle.Add(id);
                string signature = state + "|" + detail + "|" + (transactionId ?? string.Empty);
                string previous;
                if (_lastPointState.TryGetValue(id, out previous) && previous == signature) return;
                _lastPointState[id] = signature;
                string tx = string.IsNullOrEmpty(transactionId) ? string.Empty : " TX=" + transactionId;
                AppendLocked(Format("[" + state + "]", "[" + id + "]" + tx + " " + detail));
                // Transaction outcomes stay in the log. Only failures need an
                // immediate diagnostic write because the ledger is persisted separately.
                if (flush && (!transaction || state == "FAIL" || state == "UNKNOWN")) FlushCore();
            }
        }

        internal void Info(string detail, string transactionId = null, bool flush = false, bool always = false)
        {
            lock (_sync)
            {
                if (_disabled) return;
                if (_cycleRunning && !_sampleCycle && !always && !flush && string.IsNullOrEmpty(transactionId)) return;
                string tx = string.IsNullOrEmpty(transactionId) ? string.Empty : " TX=" + transactionId;
                AppendLocked(Format("[INFO]", tx + " " + Clean(detail)));
                if (flush) FlushCore();
            }
        }

        internal void Warning(string detail, string transactionId = null, bool flush = false)
        {
            lock (_sync)
            {
                if (_disabled) return;
                string tx = string.IsNullOrEmpty(transactionId) ? string.Empty : " TX=" + transactionId;
                AppendLocked(Format("[WARN]", tx + " " + Clean(detail)));
                if (flush) FlushCore();
            }
        }

        internal void Error(string detail, Exception exception = null, string transactionId = null)
        {
            lock (_sync)
            {
                if (_disabled) return;
                if (string.IsNullOrEmpty(transactionId) && !ShouldReportRoutineError(detail, exception)) return;
                string tx = string.IsNullOrEmpty(transactionId) ? string.Empty : " TX=" + transactionId;
                AppendLocked(Format("[ERROR]", tx + " " + Clean(detail)));
                if (exception != null) AppendLocked(Format("[ERROR]", tx + " Exception=" + Clean(exception.ToString())));
                FlushCore();
            }
        }

        internal void Blocked(string reasonCode, string detail, string transactionId = null)
        {
            lock (_sync)
            {
                if (_disabled) return;
                string tx = string.IsNullOrEmpty(transactionId) ? string.Empty : " TX=" + transactionId;
                AppendLocked(Format("[WARN]", "[AUTOBANKER][BLOCKED]" + tx + " Reason: " + Clean(reasonCode) + "; " + Clean(detail)));
                _summary["BlockingReason"] = Clean(reasonCode + (string.IsNullOrEmpty(detail) ? string.Empty : ": " + detail));
                // This is a state diagnostic, not the transaction ledger. Let the
                // bounded routine flush persist it; financial reservations are written
                // synchronously by AutoBankerPersistence before native Pay is called.
            }
        }

        internal void SetSummary(string key, object value)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            lock (_sync) _summary[key] = value == null ? "UNKNOWN" : Clean(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
        }

        internal void WriteSummary()
        {
            lock (_sync)
            {
                if (_disabled || !_sampleCycle) return;
                AppendLocked(Format("[INFO]", "========== AUTOBANKER DIAGNOSTIC =========="));
                foreach (string key in SummaryKeys)
                {
                    string value;
                    if (!_summary.TryGetValue(key, out value)) value = "UNKNOWN";
                    AppendLocked(Format("[INFO]", key + ": " + value));
                }
                AppendLocked(Format("[INFO]", "============================================"));
            }
        }

        internal void EndCycle(string blockingReason)
        {
            lock (_sync)
            {
                try
                {
                    if (_disabled || !_sampleCycle) return;
                    string cause = string.IsNullOrEmpty(blockingReason) ? "later purchase stages were not reached in this evaluation" : blockingReason;
                    foreach (string id in EvaluationPoints)
                        if (!_seenThisCycle.Contains(id)) Point(id, "SKIP", cause);
                }
                finally { _cycleRunning = false; }
            }
        }

        internal void FlushIfDue()
        {
            lock (_sync)
            {
                if (_disabled || _buffer.Length == 0 || (DateTime.UtcNow - _lastFlushUtc).TotalSeconds < RoutineFlushIntervalSeconds) return;
                FlushCore();
            }
        }

        internal void Flush()
        {
            lock (_sync)
            {
                if (_disabled) return;
                FlushCore();
            }
        }

        internal static bool TryReadAutoBankerConfig(string configPath, out Dictionary<string, string> values, out string error)
        {
            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            error = null;
            try
            {
                if (!File.Exists(configPath)) { error = "configuration file does not exist"; return false; }
                bool inSection = false;
                bool foundSection = false;
                foreach (string line in File.ReadAllLines(configPath))
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
                    {
                        inSection = string.Equals(trimmed, "[AutoBanker]", StringComparison.OrdinalIgnoreCase);
                        if (inSection) foundSection = true;
                        continue;
                    }
                    if (!inSection || trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal)) continue;
                    int separator = trimmed.IndexOf('=');
                    if (separator <= 0) continue;
                    values[trimmed.Substring(0, separator).Trim()] = trimmed.Substring(separator + 1).Trim();
                }
                if (!foundSection) { error = "[AutoBanker] section not found"; return false; }
                return true;
            }
            catch (Exception ex) { error = ex.GetType().Name; return false; }
        }

        internal static string CompareConfigValue(Dictionary<string, string> fileValues, string key, string effectiveValue)
        {
            if (fileValues == null) return "UNKNOWN";
            string fileValue;
            if (!fileValues.TryGetValue(key, out fileValue)) return "MISSING";
            return string.Equals(fileValue, effectiveValue, StringComparison.OrdinalIgnoreCase) ? "MATCH" : "MISMATCH(file=" + fileValue + ", effective=" + effectiveValue + ")";
        }

        internal static string ClassifyBlockReason(string reason)
        {
            string text = reason ?? string.Empty;
            if (text.IndexOf("BANK_BALANCE_UNAVAILABLE", StringComparison.OrdinalIgnoreCase) >= 0) return "BANK_BALANCE_UNAVAILABLE";
            if (text.IndexOf("BANK_ISLAND_MISMATCH", StringComparison.OrdinalIgnoreCase) >= 0) return "BANK_ISLAND_MISMATCH";
            if (text.IndexOf("OUTSIDE_WORKING_HOURS", StringComparison.OrdinalIgnoreCase) >= 0) return "OUTSIDE_WORKING_HOURS";
            if (text.IndexOf("NO_DEFICIT", StringComparison.OrdinalIgnoreCase) >= 0) return "NO_DEFICIT";
            if (text.IndexOf("TRANSACTION_PENDING", StringComparison.OrdinalIgnoreCase) >= 0) return "TRANSACTION_PENDING";
            if (text.IndexOf("PAYMENT_FAILED", StringComparison.OrdinalIgnoreCase) >= 0) return "PAYMENT_FAILED";
            if (text.IndexOf("PURCHASE_CONFIRMED", StringComparison.OrdinalIgnoreCase) >= 0) return "PURCHASE_CONFIRMED";
            if (text.IndexOf("LEDGER_INVALID", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_LEDGER_INVALID";
            if (text.IndexOf("deserialize sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_LEDGER_DESERIALIZATION_FAILED";
            if (text.IndexOf("read sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_READ_FAILED";
            if (text.IndexOf("commit sidecar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("write temporary sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_WRITE_FAILED";
            if (text.IndexOf("serialize sidecar", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_SERIALIZATION_FAILED";
            if (text.IndexOf("CAMPAIGN_IDENTITY_UNAVAILABLE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("CAMPAIGN_KEY_INVALID", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_CAMPAIGN_UNAVAILABLE";
            if (text.IndexOf("WorldNotReady", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Managers.Inst is unavailable", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Kingdom is unavailable", StringComparison.OrdinalIgnoreCase) >= 0) return "WORLD_NOT_READY";
            if (text.IndexOf("NO_BANKER", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Banker is unavailable", StringComparison.OrdinalIgnoreCase) >= 0) return "NO_BANKER";
            if (text.IndexOf("Banker balance read failed", StringComparison.OrdinalIgnoreCase) >= 0) return "BANK_BALANCE_READ_FAILED";
            if (text.IndexOf("negative", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("balance", StringComparison.OrdinalIgnoreCase) >= 0) return "INVALID_BANK_BALANCE";
            if (text.IndexOf("AutoBanker.Enabled=false", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("EnableAutomaticPurchases=false", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("set AutoBanker.Enabled", StringComparison.OrdinalIgnoreCase) >= 0) return "CONFIG_DISABLED";
            if (text.IndexOf("world authority", StringComparison.OrdinalIgnoreCase) >= 0) return "NOT_WORLD_AUTHORITY";
            if (text.IndexOf("persistence", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("sidecar", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("campaign identity", StringComparison.OrdinalIgnoreCase) >= 0) return "PERSISTENCE_NOT_READY";
            if (text.IndexOf("campaign day", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("game day", StringComparison.OrdinalIgnoreCase) >= 0) return "GAME_DAY_UNAVAILABLE";
            if (text.IndexOf("already completed", StringComparison.OrdinalIgnoreCase) >= 0) return "TEST_PURCHASE_ALREADY_COMPLETED";
            if (text.IndexOf("OnePurchaseTestMode", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("multi-purchase", StringComparison.OrdinalIgnoreCase) >= 0) return "TEST_MODE_DISABLED";
            if (text.IndexOf("Peasant", StringComparison.OrdinalIgnoreCase) >= 0) return "NO_AVAILABLE_PEASANTS";
            if (text.IndexOf("UNKNOWN_TOOL_STOCK", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("unclaimed stock could not", StringComparison.OrdinalIgnoreCase) >= 0) return "UNKNOWN_TOOL_STOCK";
            if (text.IndexOf("already has", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("unclaimed", StringComparison.OrdinalIgnoreCase) >= 0) return "PENDING_TOOL_EXISTS";
            if (text.IndexOf("multiple active native", StringComparison.OrdinalIgnoreCase) >= 0) return "SHOP_AMBIGUOUS";
            if (text.IndexOf("shop is active", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("no eligible native", StringComparison.OrdinalIgnoreCase) >= 0) return "SHOP_NOT_FOUND";
            if ((text.IndexOf("price", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("reserve", StringComparison.OrdinalIgnoreCase) >= 0) ||
                (text.IndexOf("RequiredBankBalance", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("Reserve", StringComparison.OrdinalIgnoreCase) >= 0)) return "INSUFFICIENT_BANK_RESERVE";
            if (text.IndexOf("CanPay rejected", StringComparison.OrdinalIgnoreCase) >= 0) return "CAN_PAY_FAILED";
            if (text.IndexOf("cannot cover the full native price", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("insufficient bank balance", StringComparison.OrdinalIgnoreCase) >= 0) return "INSUFFICIENT_BANK_BALANCE";
            if (text.IndexOf("reservation exists", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("already pending", StringComparison.OrdinalIgnoreCase) >= 0) return "TRANSACTION_ALREADY_PENDING";
            if (text.IndexOf("NATIVE_PAYMENT_EXCEPTION", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (text.IndexOf("native payment", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0)) return "NATIVE_PAYMENT_EXCEPTION";
            if (text.IndexOf("Wallet", StringComparison.OrdinalIgnoreCase) >= 0) return "WALLET_BRIDGE_FAILED";
            return "AUTOMATION_BLOCKED";
        }

        private bool ShouldReportRoutineError(string detail, Exception exception)
        {
            string key = detail + "|" + exception?.GetType().FullName + "|" + exception?.Message;
            DateTime now = DateTime.UtcNow;
            bool known = _routineErrorTimes.TryGetValue(key, out DateTime previous);
            if (known && (now - previous).TotalSeconds < 5d) return false;
            if (!known && _routineErrorTimes.Count >= 64)
                _routineErrorTimes.Clear();
            _routineErrorTimes[key] = now;
            return true;
        }

        private void AppendLocked(string line)
        {
            int lineLimit = Math.Max(1024, _maxBytes / 4);
            int lineBytes = Utf8.GetByteCount(line);
            if (lineBytes > lineLimit)
            {
                int keepChars = Math.Max(512, lineLimit / 3);
                line = line.Substring(0, Math.Min(keepChars, line.Length)) + " [line truncated to respect diagnostic size limit]";
                lineBytes = Utf8.GetByteCount(line);
            }
            _buffer.AppendLine(line);
            _bufferBytes += lineBytes + NewLineSize;
            if (_bufferBytes <= Math.Max(2048, _maxBytes / 3)) return;

            string content = _buffer.ToString();
            int start = Math.Max(0, content.Length - Math.Max(1024, _maxBytes / 4));
            int newline = content.IndexOf('\n', start);
            if (newline >= 0) start = newline + 1;
            _buffer.Clear();
            _buffer.AppendLine(Format("[WARN]", "Buffered earlier diagnostics trimmed to respect file size limit."));
            _buffer.Append(content, start, content.Length - start);
            _bufferBytes = Utf8.GetByteCount(_buffer.ToString());
        }

        private void FlushCore()
        {
            if (_disabled || _bufferBytes == 0) return;
            try
            {
                TrimFileIfNeeded();
                File.AppendAllText(_path, _buffer.ToString(), Utf8);
                _buffer.Clear();
                _bufferBytes = 0;
                _lastFlushUtc = DateTime.UtcNow;
            }
            catch (Exception ex) { Disable("flush failed: " + ex.GetType().Name + ": " + ex.Message); }
        }

        private void TrimFileIfNeeded()
        {
            if (!File.Exists(_path)) return;
            FileInfo info = new FileInfo(_path);
            if (info.Length + _bufferBytes <= _maxBytes) return;
            byte[] bytes = File.ReadAllBytes(_path);
            string marker = Format("[WARN]", "Earlier diagnostics trimmed to keep the file below its size limit.") + Environment.NewLine;
            int retain = Math.Max(0, Math.Min(_maxBytes / 2, _maxBytes - _bufferBytes - Utf8.GetByteCount(marker)));
            int start = Math.Max(0, bytes.Length - retain);
            while (start < bytes.Length && bytes[start] != (byte)'\n') start++;
            if (start < bytes.Length) start++;
            string tail = Utf8.GetString(bytes, start, bytes.Length - start);
            File.WriteAllText(_path, marker + tail, Utf8);
        }

        private void Disable(string reason)
        {
            _disabled = true;
            try { if (_onFailure != null) _onFailure("AutoBanker diagnostic file disabled: " + reason); }
            catch { }
        }

        private string Format(string label, string content)
        {
            return DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", System.Globalization.CultureInfo.InvariantCulture) + " " + label + " " + Clean(content);
        }

        private static string NormalizeState(string state)
        {
            switch ((state ?? string.Empty).ToUpperInvariant())
            {
                case "PASS": case "FAIL": case "SKIP": case "UNKNOWN": return state.ToUpperInvariant();
                default: return "UNKNOWN";
            }
        }

        private static bool IsEvaluationPoint(string id)
        {
            for (int i = 0; i < EvaluationPoints.Length; i++) if (EvaluationPoints[i] == id) return true;
            return false;
        }

        private static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            value = value.Replace("\r", " ").Replace("\n", " ").Replace("\0", string.Empty);
            return value.Length > 16000 ? value.Substring(0, 16000) + " [truncated]" : value;
        }
    }
}

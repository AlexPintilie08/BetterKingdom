using System;
using System.Collections.Generic;
using System.IO;
#if BETTERKINGDOM_MONO
using System.Globalization;
using Newtonsoft.Json;
#else
using System.Text.Json;
#endif

namespace BetterKingdom.Collectors
{
    internal sealed class AutoBankerLedgerStore
    {
        internal const string LedgerNotFound = "No AutoBanker ledger exists.";
        private readonly string _directory;

        internal AutoBankerLedgerStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A storage directory is required.", nameof(directory));
            _directory = Path.GetFullPath(directory);
        }

        internal bool TrySave(string campaignKey, AutoBankerLedger ledger, out string error)
        {
            error = null;
            if (!TryPath(campaignKey, out string path) || ledger == null || !ledger.IsValid())
            { error = "Invalid campaign key or AutoBanker ledger."; return false; }
            string temp = path + ".tmp";
            string operation = "serialize sidecar";
            try
            {
                string json = LedgerJson.Serialize(ledger);
                operation = "write temporary sidecar";
                Directory.CreateDirectory(_directory);
                File.WriteAllText(temp, json, new System.Text.UTF8Encoding(false));
                operation = "commit sidecar";
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception ex)
            {
                error = DescribeFailure(operation, ex);
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception cleanupError) { error += " (" + DescribeFailure("remove temporary sidecar", cleanupError) + ")"; }
                return false;
            }
        }

        internal bool TryLoad(string campaignKey, out AutoBankerLedger ledger, out string error)
        {
            ledger = null;
            error = null;
            if (!TryPath(campaignKey, out string path)) { error = "Invalid campaign key."; return false; }
            string json;
            try { json = File.ReadAllText(path); }
            catch (FileNotFoundException) { error = LedgerNotFound; return false; }
            catch (DirectoryNotFoundException) { error = LedgerNotFound; return false; }
            catch (Exception ex) { error = DescribeFailure("read sidecar", ex); return false; }
            try
            {
                ledger = LedgerJson.Deserialize(json);
                if (ledger == null || !ledger.IsValid())
                { ledger = null; error = "AutoBanker ledger validation failed."; return false; }
                return true;
            }
            catch (Exception ex) { ledger = null; error = DescribeFailure("deserialize sidecar", ex); return false; }
        }

        private static string DescribeFailure(string operation, Exception exception)
        {
            string detail = operation + ": " + exception.GetType().Name + ": " + exception.Message;
            if (exception.InnerException is Exception cause)
                detail += " (" + cause.GetType().Name + ": " + cause.Message + ")";
            return detail;
        }

        private bool TryPath(string key, out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(key) || key.Length > 80) return false;
            foreach (char c in key) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            path = Path.Combine(_directory, "autobanker-" + key + ".json");
            return true;
        }
    }

    internal static class LedgerJson
    {
#if BETTERKINGDOM_MONO
        // Use the JSON assembly already shipped with the Mono player. Retain the
        // sidecar property names, primitive token types, and initializer defaults.
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Culture = CultureInfo.InvariantCulture,
            DateParseHandling = DateParseHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            TypeNameHandling = TypeNameHandling.None,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            CheckAdditionalContent = true,
            Converters = { new StrictLedgerValues() }
        };

        internal static string Serialize(AutoBankerLedger ledger)
        {
            using (var output = new StringWriter(CultureInfo.InvariantCulture))
            {
                JsonSerializer.Create(Settings).Serialize(output, ledger);
                return output.ToString();
            }
        }

        internal static AutoBankerLedger Deserialize(string json)
        {
            using (var input = new StringReader(json))
            using (var reader = new JsonTextReader(input))
                return JsonSerializer.Create(Settings).Deserialize<AutoBankerLedger>(reader);
        }

        private sealed class StrictLedgerValues : JsonConverter
        {
            public override bool CanWrite { get { return false; } }

            public override bool CanConvert(Type type)
            {
                return type == typeof(int) || type == typeof(float) || type == typeof(bool) || type == typeof(string);
            }

            public override object ReadJson(JsonReader reader, Type type, object existingValue, JsonSerializer serializer)
            {
                JsonToken token = reader.TokenType;
                if (type == typeof(int) && token == JsonToken.Integer)
                    return Convert.ToInt32(reader.Value, CultureInfo.InvariantCulture);
                if (type == typeof(float) && (token == JsonToken.Float || token == JsonToken.Integer))
                    return Convert.ToSingle(reader.Value, CultureInfo.InvariantCulture);
                if (type == typeof(bool) && token == JsonToken.Boolean) return reader.Value;
                if (type == typeof(string) && (token == JsonToken.String || token == JsonToken.Null)) return reader.Value;
                throw new JsonSerializationException("Unexpected JSON token " + token + " for " + type.Name + " at " + reader.Path + ".");
            }

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                throw new NotSupportedException();
            }
        }
#else
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = false };

        internal static string Serialize(AutoBankerLedger ledger) { return JsonSerializer.Serialize(ledger, Options); }
        internal static AutoBankerLedger Deserialize(string json) { return JsonSerializer.Deserialize<AutoBankerLedger>(json, Options); }
#endif
    }

    internal sealed class AutoBankerLedger
    {
        public int SchemaVersion { get; set; } = 1;
        public int DayIndex { get; set; }
        public int DailySpent { get; set; }
        public int PurchasesToday { get; set; }
        public bool TestPurchaseCompleted { get; set; }
        public string PendingToken { get; set; } = "";
        public int PendingDay { get; set; } = -1;
        public int PendingAmount { get; set; }
        public int PendingStartingBalance { get; set; }
        public int PendingStartingPlayerCoins { get; set; }
        public int PendingStartingStock { get; set; }
        public int PendingShopType { get; set; } = -1;
        public float PendingShopPositionX { get; set; }
        public int PendingIslandIndex { get; set; } = -1;
        public List<AutoBankerIslandDayLedger> IslandDays { get; set; } = new List<AutoBankerIslandDayLedger>();

        internal bool HasPending { get { return PendingAmount > 0; } }

        internal bool TryGetIslandDay(int islandIndex, int dayIndex, out AutoBankerIslandDayLedger entry,
            out bool changed, out string error)
        {
            entry = null;
            changed = false;
            error = null;
            if (islandIndex < 0 || dayIndex < 0 || IslandDays == null || IslandDays.Count > 32)
            { error = "Invalid island/day or island ledger collection."; return false; }

            AutoBankerIslandDayLedger match = null;
            for (int i = 0; i < IslandDays.Count; i++)
            {
                AutoBankerIslandDayLedger candidate = IslandDays[i];
                if (candidate == null || !candidate.IsValid())
                { error = "An island daily ledger entry is invalid."; return false; }
                if (candidate.IslandIndex != islandIndex) continue;
                if (match != null)
                { error = "Duplicate island daily ledger entries were found."; return false; }
                match = candidate;
            }

            if (match == null)
            {
                if (IslandDays.Count >= 32)
                { error = "Island daily ledger capacity was reached."; return false; }
                match = new AutoBankerIslandDayLedger { IslandIndex = islandIndex, DayIndex = dayIndex };
                IslandDays.Add(match);
                changed = true;
            }
            else if (dayIndex < match.DayIndex)
            { error = "Current island day moved backwards relative to the persisted daily ledger."; return false; }
            else if (dayIndex > match.DayIndex)
            {
                match.DayIndex = dayIndex;
                match.DailySpent = 0;
                match.PurchasesToday = 0;
                changed = true;
            }

            entry = match;
            return true;
        }

        internal bool TryRecordIslandSpend(int islandIndex, int dayIndex, int amount)
        {
            if (amount <= 0) return false;
            if (!TryGetIslandDay(islandIndex, dayIndex, out AutoBankerIslandDayLedger entry, out _, out _)) return false;
            long updated = (long)entry.DailySpent + amount;
            entry.DailySpent = updated > int.MaxValue ? int.MaxValue : (int)updated;
            if (entry.PurchasesToday < int.MaxValue) entry.PurchasesToday++;
            return true;
        }

        internal bool IsValid()
        {
            if (SchemaVersion != 1 || DayIndex < 0 || DailySpent < 0 || PurchasesToday < 0 || PendingToken == null ||
                IslandDays == null || IslandDays.Count > 32 || PendingIslandIndex < -1)
                return false;
            var islands = new HashSet<int>();
            foreach (AutoBankerIslandDayLedger entry in IslandDays)
                if (entry == null || !entry.IsValid() || !islands.Add(entry.IslandIndex)) return false;
            if (PendingAmount == 0)
                return PendingToken.Length == 0 && PendingDay == -1 && PendingStartingBalance == 0 &&
                    PendingStartingPlayerCoins == 0 && PendingStartingStock == 0 && PendingShopType == -1 &&
                    PendingShopPositionX == 0f && PendingIslandIndex == -1;
            return PendingAmount > 0 && PendingDay >= 0 && PendingStartingBalance >= PendingAmount &&
                    PendingStartingPlayerCoins >= 0 && PendingStartingStock >= 0 && PendingShopType >= 0 && PendingShopType < 15 &&
                !float.IsNaN(PendingShopPositionX) && !float.IsInfinity(PendingShopPositionX) &&
                Guid.TryParse(PendingToken, out Guid token) && token != Guid.Empty;
        }

        internal void ClearPending()
        {
            PendingToken = "";
            PendingDay = -1;
            PendingAmount = 0;
            PendingStartingBalance = 0;
            PendingStartingPlayerCoins = 0;
            PendingStartingStock = 0;
            PendingShopType = -1;
            PendingShopPositionX = 0f;
            PendingIslandIndex = -1;
        }
    }

    internal sealed class AutoBankerIslandDayLedger
    {
        public int IslandIndex { get; set; } = -1;
        public int DayIndex { get; set; } = -1;
        public int DailySpent { get; set; }
        public int PurchasesToday { get; set; }

        internal bool IsValid()
        {
            return IslandIndex >= 0 && DayIndex >= 0 && DailySpent >= 0 &&
                PurchasesToday >= 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace BetterKingdom.Collectors
{
    internal sealed class AutoBankerLedgerStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = false };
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
            try
            {
                Directory.CreateDirectory(_directory);
                File.WriteAllText(temp, JsonSerializer.Serialize(ledger, JsonOptions), new System.Text.UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name;
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception cleanupError) { error += " (temporary file cleanup failed: " + cleanupError.GetType().Name + ")"; }
                return false;
            }
        }

        internal bool TryLoad(string campaignKey, out AutoBankerLedger ledger, out string error)
        {
            ledger = null;
            error = null;
            if (!TryPath(campaignKey, out string path)) { error = "Invalid campaign key."; return false; }
            try
            {
                if (!File.Exists(path)) { error = "No AutoBanker ledger exists."; return false; }
                ledger = JsonSerializer.Deserialize<AutoBankerLedger>(File.ReadAllText(path), JsonOptions);
                if (ledger == null || !ledger.IsValid())
                { ledger = null; error = "AutoBanker ledger validation failed."; return false; }
                return true;
            }
            catch (Exception ex) { ledger = null; error = ex.GetType().Name; return false; }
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
            if (updated > AutoBankerRules.AbsoluteDailyCoinCap || entry.PurchasesToday == int.MaxValue) return false;
            entry.DailySpent = (int)updated;
            entry.PurchasesToday++;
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
                DailySpent <= AutoBankerRules.AbsoluteDailyCoinCap && PurchasesToday >= 0 &&
                PurchasesToday <= AutoBankerRules.AbsoluteDailyCoinCap;
        }
    }
}

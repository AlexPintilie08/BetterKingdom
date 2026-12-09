using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace BetterKingdom.Collectors
{
    internal static class CollectorPersistenceRules
    {
        internal static bool IsRestoreReady(bool sidecarReadable, bool restorePending, int unmatchedRecords)
        { return sidecarReadable && !restorePending && unmatchedRecords == 0; }
    }

    internal sealed class CollectorPersistence
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = false };
        private readonly string _directory;

        internal CollectorPersistence(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A storage directory is required.", nameof(directory));
            _directory = Path.GetFullPath(directory);
        }

        internal bool TrySave(string campaignKey, int islandIndex, CollectorSnapshot snapshot, out string error)
        {
            error = null;
            string path;
            if (!TryPath(campaignKey, islandIndex, out path) || snapshot == null || snapshot.IslandIndex != islandIndex || !snapshot.IsValid())
            { error = "Invalid campaign key, island, or snapshot."; return false; }
            string temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(_directory);
                File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, JsonOptions), new System.Text.UTF8Encoding(false));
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

        internal bool TryLoad(string campaignKey, int islandIndex, out CollectorSnapshot snapshot, out string error)
        {
            snapshot = null;
            error = null;
            string path;
            if (!TryPath(campaignKey, islandIndex, out path)) { error = "Invalid campaign key or island."; return false; }
            try
            {
                if (!File.Exists(path)) { error = "No sidecar exists."; return false; }
                snapshot = JsonSerializer.Deserialize<CollectorSnapshot>(File.ReadAllText(path), JsonOptions);
                if (snapshot == null || snapshot.IslandIndex != islandIndex || !snapshot.IsValid())
                { snapshot = null; error = "Snapshot validation failed."; return false; }
                return true;
            }
            catch (Exception ex) { snapshot = null; error = ex.GetType().Name; return false; }
        }

        internal bool TrySaveAutoBankerLedger(string campaignKey, AutoBankerLedger ledger, out string error)
        {
            error = null;
            string path;
            if (!TryAutoBankerPath(campaignKey, out path) || ledger == null || !ledger.IsValid())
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

        internal bool TryLoadAutoBankerLedger(string campaignKey, out AutoBankerLedger ledger, out string error)
        {
            ledger = null;
            error = null;
            string path;
            if (!TryAutoBankerPath(campaignKey, out path)) { error = "Invalid campaign key."; return false; }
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

        private bool TryAutoBankerPath(string key, out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(key) || key.Length > 80) return false;
            foreach (char c in key) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            path = Path.Combine(_directory, "autobanker-" + key + ".json");
            return true;
        }

        private bool TryPath(string key, int islandIndex, out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(key) || key.Length > 80 || islandIndex < 0) return false;
            foreach (char c in key) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            path = Path.Combine(_directory, "collectors-" + key + "-land-" + islandIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");
            return true;
        }
    }

    internal sealed class CollectorSnapshot
    {
        public int SchemaVersion { get; set; } = 2;
        public int IslandIndex { get; set; }
        public CollectorRecord[] Collectors { get; set; } = Array.Empty<CollectorRecord>();
        public int[] BagPersistentIds { get; set; } = Array.Empty<int>();
        public long GrossCollected { get; set; }
        public long CommissionDue { get; set; }
        public long CommissionDeposited { get; set; }
        public long NetDue { get; set; }
        public long NetPaid { get; set; }

        internal bool IsValid()
        {
            if (SchemaVersion != 2 || IslandIndex < 0 || GrossCollected < 0 || CommissionDue < 0 || CommissionDeposited < 0 || NetDue < 0 || NetPaid < 0 || Collectors == null || BagPersistentIds == null) return false;
            if (!Balanced(GrossCollected, CommissionDue, CommissionDeposited, NetDue, NetPaid)) return false;
            var identities = new HashSet<int>();
            long gross = 0, commissionDue = 0, commissionDeposited = 0, netDue = 0, netPaid = 0;
            foreach (var collector in Collectors)
            {
                if (collector == null || !collector.IsValid() || !identities.Add(collector.Identity)) return false;
                try
                {
                    gross = checked(gross + collector.GrossCollected);
                    commissionDue = checked(commissionDue + collector.CommissionDue);
                    commissionDeposited = checked(commissionDeposited + collector.CommissionDeposited);
                    netDue = checked(netDue + collector.NetDue);
                    netPaid = checked(netPaid + collector.NetPaid);
                }
                catch (OverflowException) { return false; }
            }
            if (gross != GrossCollected || commissionDue != CommissionDue || commissionDeposited != CommissionDeposited || netDue != NetDue || netPaid != NetPaid) return false;
            var bags = new HashSet<int>();
            foreach (int id in BagPersistentIds) if (id < 0 || !bags.Add(id)) return false;
            return true;
        }

        private static bool Balanced(long gross, long commissionDue, long commissionDeposited, long netDue, long netPaid)
        {
            if (commissionDue > gross || commissionDeposited > gross - commissionDue) return false;
            // Commission rounding is per Collector because each ledger keeps its own
            // fractional remainder. The records validate their own 30% total; applying
            // one aggregate floor here would reject valid multi-Collector snapshots.
            if (netDue > gross - commissionDue - commissionDeposited) return false;
            return netPaid == gross - commissionDue - commissionDeposited - netDue;
        }
    }

    internal sealed class CollectorRecord
    {
        public int Identity { get; set; }
        public string SectorKey { get; set; } = "";
        public int StartingWalletCoins { get; set; }
        public long GrossCollected { get; set; }
        public long CommissionDue { get; set; }
        public long CommissionDeposited { get; set; }
        public long NetDue { get; set; }
        public long NetPaid { get; set; }
        public int FeeRemainder { get; set; }
        public string PendingTransactionId { get; set; } = "";
        public int PendingAmount { get; set; }
        public bool PendingCommission { get; set; }

        internal bool IsValid()
        {
            if (Identity <= 0 || SectorKey == null || SectorKey.Length > 80 || StartingWalletCoins < 0) return false;
            if (GrossCollected < 0 || CommissionDue < 0 || CommissionDeposited < 0 || NetDue < 0 || NetPaid < 0 || FeeRemainder < 0 || FeeRemainder >= 100) return false;
            if (!CollectorSnapshotBalance(GrossCollected, CommissionDue, CommissionDeposited, NetDue, NetPaid) || PendingAmount < 0) return false;
            if ((GrossCollected % 100) * 30 % 100 != FeeRemainder) return false;
            if (PendingAmount == 0) return string.IsNullOrEmpty(PendingTransactionId);
            Guid pendingId;
            long due = PendingCommission ? CommissionDue : NetDue;
            return Guid.TryParse(PendingTransactionId, out pendingId) && pendingId != Guid.Empty && PendingAmount <= due;
        }

        private static bool CollectorSnapshotBalance(long gross, long commissionDue, long commissionDeposited, long netDue, long netPaid)
        {
            if (commissionDue > gross || commissionDeposited > gross - commissionDue) return false;
            long expectedCommission = (gross / 100) * 30 + ((gross % 100) * 30) / 100;
            if (commissionDue + commissionDeposited != expectedCommission) return false;
            if (netDue > gross - commissionDue - commissionDeposited) return false;
            return netPaid == gross - commissionDue - commissionDeposited - netDue;
        }
    }
}

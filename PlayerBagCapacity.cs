using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    public sealed class PlayerBagCapacityRuntime : MonoBehaviour
    {
        private float _nextCheck;

#if !BETTERKINGDOM_MACOS
        public PlayerBagCapacityRuntime(IntPtr ptr) : base(ptr) { }
#endif

        private void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            try
            {
                if (Plugin.EnableExtendedPlayerBag != null && Plugin.EnableExtendedPlayerBag.Value)
                    PlayerBagCapacity.Tick();
                else
                    PlayerBagCapacity.RestoreAll();
            }
            catch (Exception ex)
            {
                PlayerBagCapacity.ReportFailure("wallet capacity update skipped: " + ex.GetBaseException());
            }
            try { AutoDeposit.Tick(); }
            catch (Exception ex) { AutoDeposit.ReportException("periodic evaluation", ex); }
        }
    }

    internal static class PlayerBagCapacity
    {
        private sealed class CapacityRecord
        {
            internal Wallet Wallet;
            internal int OriginalCapacity;
            internal int AppliedCapacity;
        }

        private static readonly Dictionary<int, CapacityRecord> Records = new Dictionary<int, CapacityRecord>();
        private static readonly HashSet<int> ReportedWallets = new HashSet<int>();
        private static readonly List<int> DestroyedWalletIds = new List<int>(8);
        private static bool _reportedFailure;

        internal static void Tick()
        {
            if (Plugin.EnableExtendedPlayerBag == null || !Plugin.EnableExtendedPlayerBag.Value)
            {
                RestoreAll();
                return;
            }
            if (!Managers.InstExists) return;

            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            if (kingdom == null) return;

            ApplyToPlayer(kingdom.playerOne);
            ApplyToPlayer(kingdom.playerTwo);
            RemoveDestroyedWallets();
        }

        internal static void RestoreAll()
        {
            foreach (CapacityRecord record in Records.Values) TryRestore(record);
            Records.Clear();
            ReportedWallets.Clear();
        }

        internal static void ReportFailure(string message)
        {
            if (_reportedFailure) return;
            _reportedFailure = true;
            if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Player bag capacity: " + message);
        }

        private static void ApplyToPlayer(Player player)
        {
            if (player == null) return;
            Wallet wallet = player.wallet;
            if (wallet == null) return;

            int instanceId = wallet.GetInstanceID();
            int target = PlayerBagCapacityRules.NormalizeTarget(Plugin.PlayerBagCapacityValue.Value);
            CapacityRecord existing;
            if (Records.TryGetValue(instanceId, out existing) && existing.Wallet != wallet)
            {
                TryRestore(existing);
                Records.Remove(instanceId);
                existing = null;
            }

            int current = wallet.TotalCapacity;
            if (existing != null)
            {
                if (PlayerBagCapacityRules.ShouldIncrease(current, target)) SetAndVerify(wallet, existing, target, current);
                else ReportAppliedCapacity(wallet, current, "already sufficient");
                return;
            }
            if (!PlayerBagCapacityRules.ShouldIncrease(current, target))
            {
                ReportAppliedCapacity(wallet, current, "already sufficient");
                return;
            }

            var record = new CapacityRecord
            {
                Wallet = wallet,
                OriginalCapacity = current,
                AppliedCapacity = target
            };
            Records[instanceId] = record;
            SetAndVerify(wallet, record, target, current);
        }

        private static void SetAndVerify(Wallet wallet, CapacityRecord record, int target, int previous)
        {
            wallet.TotalCapacity = target;
            if (wallet.TotalCapacity == target)
            {
                record.AppliedCapacity = target;
                ReportAppliedCapacity(wallet, target, "set and verified");
                return;
            }

            try { if (wallet.TotalCapacity != previous) wallet.TotalCapacity = previous; }
            catch { }
            Records.Remove(wallet.GetInstanceID());
            ReportFailure("native Wallet.TotalCapacity did not retain the requested value; the previous capacity was restored where possible.");
        }

        private static void RemoveDestroyedWallets()
        {
            DestroyedWalletIds.Clear();
            foreach (KeyValuePair<int, CapacityRecord> pair in Records)
                if (pair.Value.Wallet == null) DestroyedWalletIds.Add(pair.Key);
            for (int i = 0; i < DestroyedWalletIds.Count; i++) Records.Remove(DestroyedWalletIds[i]);
            DestroyedWalletIds.Clear();
        }

        private static void TryRestore(CapacityRecord record)
        {
            if (record == null || record.Wallet == null) return;
            try
            {
                if (PlayerBagCapacityRules.MayRestoreOriginal(record.Wallet.TotalCapacity, record.AppliedCapacity))
                    record.Wallet.TotalCapacity = record.OriginalCapacity;
            }
            catch (Exception ex) { ReportFailure("could not restore a tracked wallet: " + ex.GetType().Name); }
        }

        private static void ReportAppliedCapacity(Wallet wallet, int capacity, string state)
        {
            try
            {
                int id = wallet.GetInstanceID();
                if (ReportedWallets.Add(id) && Plugin.LogSource != null)
                    Plugin.LogSource.LogInfo("Player Wallet " + id + " native TotalCapacity=" + capacity + " (" + state + "); currency amounts remain native; coin purse visuals are handled by the isolated CurrencyBag.Init scaler.");
            }
            catch { }
        }
    }
}

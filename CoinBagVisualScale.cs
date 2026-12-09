using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    [HarmonyPatch(typeof(CurrencyBag), nameof(CurrencyBag.Init))]
    internal static class CoinBagVisualScale
    {
        private sealed class ScaleSnapshot
        {
            internal Transform Target;
            internal Vector3 Original;
            internal Vector3 Applied;
        }

        private static readonly Dictionary<int, ScaleSnapshot> Snapshots = new Dictionary<int, ScaleSnapshot>();
        private static readonly HashSet<string> ReportedStates = new HashSet<string>(StringComparer.Ordinal);

        [HarmonyPrefix]
        private static void BeforeCurrencyBagInit(CurrencyBag __instance)
        {
            bool extendedBagEnabled = Plugin.EnableExtendedPlayerBag != null && Plugin.EnableExtendedPlayerBag.Value;
            bool autoDepositEnabled = Plugin.EnableAutoDeposit != null && Plugin.EnableAutoDeposit.Value;
            if (!extendedBagEnabled && !autoDepositEnabled) return;

            int visualCalibrationCapacity = autoDepositEnabled
                ? CoinBagScaleRules.VisualCalibrationCapacity
                : Plugin.PlayerBagCapacityValue == null
                    ? PlayerBagCapacityRules.DefaultCapacity
                    : PlayerBagCapacityRules.NormalizeTarget(Plugin.PlayerBagCapacityValue.Value);
            float targetScale;
            if (!CoinBagScaleRules.TryGetScale(visualCalibrationCapacity, out targetScale))
            {
                Report("unsupported-capacity-" + visualCalibrationCapacity, true,
                    "Native coin purse scaling is calibrated for the fixed 500-coin visual reference or legacy 10,000 technical capacity; configured target=" + visualCalibrationCapacity + ", so native coin visuals are retained.");
                return;
            }

            if (__instance == null) return;

            string stage = "CurrencyManager lookup";
            try
            {
                if (!Managers.InstExists)
                {
                    Report("managers-unavailable", false, "Native coin purse scaling is waiting for CurrencyManager initialization.");
                    return;
                }

                Managers managers = Managers.Inst;
                CurrencyManager currency = managers == null ? null : managers.currency;
                if (currency == null)
                {
                    Report("currency-manager-unavailable", false, "Native coin purse scaling is waiting for CurrencyManager data.");
                    return;
                }

                stage = "coin CurrencyConfig lookup";
                CurrencyConfig coinConfig;
                if (!currency.TryGetData(CurrencyType.Coins, out coinConfig) || coinConfig == null)
                {
                    Report("coin-config-unavailable", true, "CurrencyManager.TryGetData(Coins) returned no CurrencyConfig; native coin visuals are retained.");
                    return;
                }

                stage = "native coin BagPrefab lookup";
                BagCurrency basePrefab = coinConfig.BagPrefab;
                if (basePrefab == null || basePrefab.gameObject == null || basePrefab.transform == null)
                {
                    Report("coin-prefab-unavailable", true, "The native Coins CurrencyConfig has no usable BagPrefab; native visuals are retained.");
                    return;
                }

                stage = "active biome coin prefab lookup";
                BagCurrency biomePrefab = BiomeData.GetPrefabSwap<BagCurrency>(basePrefab);

                stage = "Gems prefab isolation check";
                CurrencyConfig gemConfig;
                if (!currency.TryGetData(CurrencyType.Gems, out gemConfig) || gemConfig == null ||
                    gemConfig.BagPrefab == null || gemConfig.BagPrefab.gameObject == null || gemConfig.BagPrefab.transform == null)
                {
                    Report("gem-config-unavailable", true,
                        "Could not verify that the native Gems purse prefab is separate; coin scaling is withheld to preserve Gems.");
                    return;
                }
                BagCurrency gemBasePrefab = gemConfig.BagPrefab;
                BagCurrency gemBiomePrefab = BiomeData.GetPrefabSwap<BagCurrency>(gemBasePrefab);
                if (SharesPrefab(basePrefab, gemBasePrefab) || SharesPrefab(basePrefab, gemBiomePrefab) ||
                    SharesPrefab(biomePrefab, gemBasePrefab) || SharesPrefab(biomePrefab, gemBiomePrefab))
                {
                    Report("shared-coin-gem-prefab", true,
                        "Coins and Gems share a native BagPrefab or biome swap; coin scaling is withheld to preserve Gems.");
                    return;
                }

                bool baseChanged = ApplyScale(basePrefab.transform, targetScale);
                bool biomeChanged = biomePrefab != null && biomePrefab.gameObject != null && biomePrefab.transform != null &&
                    ApplyScale(biomePrefab.transform, targetScale);

                int baseId = basePrefab.transform.GetInstanceID();
                int biomeId = biomePrefab == null || biomePrefab.transform == null ? 0 : biomePrefab.transform.GetInstanceID();
                int gemBaseId = gemBasePrefab.transform.GetInstanceID();
                int gemBiomeId = gemBiomePrefab == null || gemBiomePrefab.transform == null ? 0 : gemBiomePrefab.transform.GetInstanceID();
                string key = "applied-" + baseId + "-" + biomeId;
                string calibrationDescription = autoDepositEnabled
                    ? "fixed 500-coin visual reference, independent of AutoDeposit's " + AutoDepositRules.DefaultWalletCoinLimit + "-coin threshold"
                    : "technical capacity " + visualCalibrationCapacity;
                Report(key, false,
                    "Native CurrencyBag coin visuals calibrated before Init using " + calibrationDescription + ": base prefab=" + baseId +
                    ", active biome prefab=" + (biomeId == 0 ? "none" : biomeId.ToString()) +
                    ", isolated Gems prefab=" + gemBaseId + "/" + (gemBiomeId == 0 ? "none" : gemBiomeId.ToString()) +
                    ", target scale=" + targetScale.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture) +
                    ", updated=" + (baseChanged || biomeChanged) + "; Gems and currency balances were not changed.");
            }
            catch (Exception ex)
            {
                Report("exception-" + stage + "-" + ex.GetType().FullName, true,
                    "Native coin purse scaling skipped during " + stage + "; vanilla CurrencyBag.Init continues. " + ex);
            }
        }

        internal static void Restore()
        {
            foreach (ScaleSnapshot snapshot in Snapshots.Values)
            {
                try
                {
                    if (snapshot == null || snapshot.Target == null) continue;
                    if (Approximately(snapshot.Target.localScale, snapshot.Applied))
                        snapshot.Target.localScale = snapshot.Original;
                }
                catch (Exception ex)
                {
                    Report("restore-" + ex.GetType().FullName, true,
                        "Could not restore a native coin prefab scale during plugin unload: " + ex);
                }
            }
            Snapshots.Clear();
            ReportedStates.Clear();
        }

        private static bool ApplyScale(Transform target, float scale)
        {
            if (target == null) return false;

            int id = target.GetInstanceID();
            Vector3 current = target.localScale;
            Vector3 desired = new Vector3(scale, scale, scale);
            ScaleSnapshot snapshot;
            if (!Snapshots.TryGetValue(id, out snapshot) || snapshot == null || snapshot.Target == null)
            {
                snapshot = new ScaleSnapshot { Target = target, Original = current, Applied = desired };
                Snapshots[id] = snapshot;
            }
            else
            {
                snapshot.Applied = desired;
                if (!Approximately(current, desired) && !Approximately(current, snapshot.Original))
                {
                    Report("scale-conflict-" + id, true,
                        "Native coin prefab " + id + " has a third-party scale override; it was left unchanged.");
                    return false;
                }
            }

            if (Approximately(current, desired)) return false;
            target.localScale = desired;
            return true;
        }

        private static bool Approximately(Vector3 first, Vector3 second)
        {
            const float tolerance = 0.000001f;
            return Math.Abs(first.x - second.x) <= tolerance &&
                Math.Abs(first.y - second.y) <= tolerance &&
                Math.Abs(first.z - second.z) <= tolerance;
        }

        private static bool SharesPrefab(BagCurrency first, BagCurrency second)
        {
            if (first == null || second == null || first.gameObject == null || second.gameObject == null ||
                first.transform == null || second.transform == null) return false;
            return first.transform.GetInstanceID() == second.transform.GetInstanceID();
        }

        private static void Report(string key, bool warning, string message)
        {
            if (Plugin.LogSource == null || !ReportedStates.Add(key)) return;
            if (warning) Plugin.LogSource.LogWarning(message);
            else Plugin.LogSource.LogInfo(message);
        }
    }
}

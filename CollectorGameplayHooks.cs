using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class CollectorCoinClaims
    {
        private struct Claim { internal int CollectorId; internal float ExpiresAt; }
        private static readonly Dictionary<int, Claim> Claims = new Dictionary<int, Claim>();
        private static readonly List<int> Expired = new List<int>();
        private const float ClaimLifetimeSeconds = 3f;
        private const float WorldCoinSnapshotSeconds = 1.5f;
        private static readonly List<DroppableCurrency> WorldCoins = new List<DroppableCurrency>();
        private static float _nextWorldCoinSnapshot;
        private static bool _reportedWorldCoinScanFailure;

        internal static bool IsClaimedByOther(int id, int collectorId)
        {
            Prune();
            Claim claim;
            return Claims.TryGetValue(id, out claim) && claim.CollectorId != collectorId;
        }

        internal static bool IsClaimedBy(int id, int collectorId)
        {
            Prune();
            Claim claim;
            return Claims.TryGetValue(id, out claim) && claim.CollectorId == collectorId;
        }

        internal static bool TryClaim(int id, int collectorId)
        {
            Prune();
            Claim current;
            int currentOwner = Claims.TryGetValue(id, out current) ? current.CollectorId : 0;
            if (!CollectorRules.CanAcquireCoinClaim(id, collectorId, currentOwner)) return false;
            Claims[id] = new Claim { CollectorId = collectorId, ExpiresAt = Time.unscaledTime + ClaimLifetimeSeconds };
            return true;
        }

        internal static void Release(int id, int collectorId)
        {
            if (id == 0 || collectorId == 0) return;
            Prune();
            Claim claim;
            if (Claims.TryGetValue(id, out claim) && CollectorRules.CanReleaseCoinClaim(claim.CollectorId, collectorId))
                Claims.Remove(id);
        }

        internal static List<DroppableCurrency> GetWorldCoinSnapshot()
        {
            if (!Plugin.DiagnosticsRunCollectorScans)
            {
                WorldCoins.Clear();
                _nextWorldCoinSnapshot = Time.unscaledTime + WorldCoinSnapshotSeconds;
                return WorldCoins;
            }
            if (Time.unscaledTime < _nextWorldCoinSnapshot) return WorldCoins;
            _nextWorldCoinSnapshot = Time.unscaledTime + WorldCoinSnapshotSeconds;
            WorldCoins.Clear();
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.CollectorCoinScans))
            {
            try
            {
                var objects = UnityEngine.Object.FindObjectsByType(
                    Il2CppType.Of<DroppableCurrency>(), FindObjectsSortMode.None);
                RuntimePerformanceDiagnostics.RecordGlobalScan(PerformanceSubsystem.CollectorCoinScans,
                    objects == null ? 0 : objects.Length);
                if (objects != null)
                    for (int i = 0; i < objects.Length; i++)
                    {
                        var coin = objects[i] == null ? null : objects[i].TryCast<DroppableCurrency>();
                        if (coin != null) WorldCoins.Add(coin);
                    }
            }
            catch (Exception ex)
            {
                WorldCoins.Clear();
                if (!_reportedWorldCoinScanFailure)
                {
                    _reportedWorldCoinScanFailure = true;
                    if (Plugin.LogSource != null)
                        Plugin.LogSource.LogWarning("Collector wildlife coin scan is unavailable; sector patrol continues without target acquisition: " + ex.GetType().Name);
                }
            }
            }
            return WorldCoins;
        }

        internal static void ClearScene()
        {
            Claims.Clear();
            Expired.Clear();
            WorldCoins.Clear();
            _nextWorldCoinSnapshot = 0f;
        }

        private static void Prune()
        {
            float now = Time.unscaledTime;
            Expired.Clear();
            foreach (var claim in Claims) if (now >= claim.Value.ExpiresAt) Expired.Add(claim.Key);
            foreach (int id in Expired) Claims.Remove(id);
        }
    }

    [HarmonyPatch]
    internal static class CollectorNativeCoinClaimPatch
    {
        private static MethodBase TargetMethod()
        { return AccessTools.Method(typeof(Wallet), nameof(Wallet.TryToGrabCurrency), new[] { typeof(GameObject) }); }

        private static bool Prepare()
        { return Plugin.CoinCollectionHookReady && TargetMethod() != null; }

        [HarmonyPrefix]
        private static bool Prefix(Wallet __instance, GameObject __0, ref bool __result, out long __state)
        {
            __state = 0L;
            int coinId = 0;
            int collectorId = 0;
            try
            {
                if (__instance == null || __0 == null) return true;
                if (Managers.IsP2Active || Plugin.EnableCoinCollection == null || !Plugin.EnableCoinCollection.Value) return true;
                var coinComponent = __0.GetComponent(Il2CppType.Of<DroppableCurrency>());
                var coin = coinComponent == null ? null : coinComponent.TryCast<DroppableCurrency>();
                if (coin == null || coin.CurrencyType != CurrencyType.Coins) return true;
                var farmerComponent = __instance.GetComponent(Il2CppType.Of<Farmer>());
                var farmer = farmerComponent == null ? null : farmerComponent.TryCast<Farmer>();
                var collector = farmer == null ? null : farmer.GetComponent<CollectorNPC>();
                if (collector == null) return true;
                coinId = coin.GetInstanceID();
                collectorId = collector.GetInstanceID();
                if (CollectorCoinClaims.IsClaimedByOther(coinId, collectorId))
                {
                    __result = false;
                    return false;
                }
                if (!collector.CanAcceptPhysicalCoin(coin))
                {
                    __result = false;
                    return false;
                }
                if (!CollectorCoinClaims.TryClaim(coinId, collectorId))
                {
                    __result = false;
                    return false;
                }
                __state = PackClaimState(coinId, collectorId);
                // The native wallet still performs the physical pickup and owns its currency transaction.
                return true;
            }
            catch (Exception ex)
            {
                if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector coin claim guard failed closed: " + ex.GetType().Name);
                if (__state != 0L) ReleaseClaimState(__state);
                else if (coinId != 0 && collectorId != 0) CollectorCoinClaims.Release(coinId, collectorId);
                __result = false;
                return false;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(bool __result, long __state)
        { if (__state != 0L && !__result) ReleaseClaimState(__state); }

        private static long PackClaimState(int coinId, int collectorId)
        { return CollectorRules.PackCoinClaimState(coinId, collectorId); }

        private static void ReleaseClaimState(long state)
        {
            int coinId;
            int collectorId;
            if (CollectorRules.TryUnpackCoinClaimState(state, out coinId, out collectorId))
                CollectorCoinClaims.Release(coinId, collectorId);
        }
    }

    internal static class CollectorPlayerInteraction
    {
        private static System.Reflection.PropertyInfo _inputTunnel;
        private static readonly Dictionary<int, bool> PreviousActionDown = new Dictionary<int, bool>();
        private static bool _inputTunnelResolutionAttempted;
        private static bool _actionMaskResolutionAttempted;
        private static bool _actionMaskReady;
        private static long _actionMask;
        private static bool _warnedInputRead;

        internal static void Tick()
        {
            if (!Plugin.EconomyIntegrationReady || Managers.IsP2Active || !Managers.InstExists) return;
            var managers = Managers.Inst;
            var kingdom = managers == null ? null : managers.kingdom;
            var player = kingdom == null ? null : kingdom.playerOne;
            if (player == null) return;
            int playerId = player.GetInstanceID();
            bool down = IsActionKeyDown(player);
            bool wasDown;
            PreviousActionDown.TryGetValue(playerId, out wasDown);
            PreviousActionDown[playerId] = down;
            if (!down || wasDown || !player.CanInteractWithWorld) return;

            try
            {
                CollectorNPC nearest = null;
                float nearestDistance = 1.35f;
                float playerX = player.transform.position.x;
                foreach (var collector in CollectorNPC.Active)
                {
                    if (collector == null || !collector.gameObject.activeInHierarchy) continue;
                    float distance = Mathf.Abs(collector.transform.position.x - playerX);
                    if (distance < nearestDistance) { nearest = collector; nearestDistance = distance; }
                }
                if (nearest != null) nearest.TryTransferTo(player);
            }
            catch (Exception ex)
            { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector action interaction skipped: " + ex.GetType().Name); }
        }

        private static bool IsActionKeyDown(Player player)
        {
            try
            {
                if (!_inputTunnelResolutionAttempted)
                {
                    _inputTunnelResolutionAttempted = true;
                    _inputTunnel = typeof(Player).GetProperty("_inputTunnel", BindingFlags.Instance | BindingFlags.NonPublic);
                }
                if (_inputTunnel == null) return false;
                if (!_actionMaskResolutionAttempted)
                {
                    _actionMaskResolutionAttempted = true;
                    _actionMask = Convert.ToInt64(Enum.Parse(_inputTunnel.PropertyType, "ActionKeyDown"),
                        System.Globalization.CultureInfo.InvariantCulture);
                    _actionMaskReady = true;
                }
                if (!_actionMaskReady) return false;
                object tunnel = _inputTunnel.GetValue(player, null);
                if (tunnel == null) return false;
                long state = Convert.ToInt64(tunnel, System.Globalization.CultureInfo.InvariantCulture);
                return (state & _actionMask) != 0;
            }
            catch (Exception ex)
            {
                if (!_warnedInputRead)
                {
                    _warnedInputRead = true;
                    if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector action input is unavailable; player transfers are disabled: " + ex.GetType().Name);
                }
                return false;
            }
        }
    }
}

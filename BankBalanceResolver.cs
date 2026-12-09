using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterKingdom.Collectors
{
    internal static class BankBalanceResolver
    {
        private const float SceneScanInterval = 2f;
        private static Banker _cachedBanker;
        private static int _kingdomId = int.MinValue;
        private static int _islandIndex = -1;
        private static int _sceneHandle = -1;
        private static float _nextSceneScan;
        private static string _lastSceneScanReason;

        internal static bool TryRead(Kingdom kingdom, Game game, int islandIndex, out int balance, out string reason)
        {
            Banker ignored;
            string source;
            return TryResolveLiveBanker(kingdom, game, islandIndex, out ignored, out balance, out source, out reason);
        }

        internal static bool TryResolveLiveBanker(Kingdom kingdom, Game game, int islandIndex,
            out Banker resolvedBanker, out int balance, out string source, out string reason)
        {
            resolvedBanker = null;
            balance = 0;
            source = "unavailable";
            reason = "native-state-unavailable";
            try
            {
                if (kingdom == null)
                {
                    Reset();
                    reason = "kingdom-unavailable";
                    return false;
                }
                if (game == null)
                {
                    Reset();
                    reason = "game-unavailable";
                    return false;
                }

                int liveIsland = game.currentLand;
                bool playable = game.InPlayableState;
                if (!playable || islandIndex < 0 || liveIsland != islandIndex)
                {
                    Reset();
                    reason = !playable ? "game-not-playable" : "island-transition";
                    return false;
                }

                Scene activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                {
                    Reset();
                    reason = "active-playable-scene-unavailable";
                    return false;
                }
                int liveSceneHandle = activeScene.handle;

                int liveKingdomId = kingdom.GetInstanceID();
                if (!BankBalanceRules.IsSameContext(_kingdomId, _islandIndex, liveKingdomId, liveIsland) || _sceneHandle != liveSceneHandle)
                {
                    ClearCachedBanker();
                    _kingdomId = liveKingdomId;
                    _islandIndex = liveIsland;
                    _sceneHandle = liveSceneHandle;
                }

                bool hasKingdomBalance = false;
                int kingdomBalance = -1;
                Banker directBanker = null;
                string directReadReason = "kingdom-banker-null";
                try
                {
                    directBanker = kingdom.banker;
                    if (TryReadBanker(directBanker, liveSceneHandle, out kingdomBalance, out directReadReason))
                        hasKingdomBalance = true;
                }
                catch (Exception ex)
                {
                    directReadReason = "kingdom-banker-read-exception=" + DescribeReadFailure(ex);
                }

                BankBalanceSource balanceSource;
                if (BankBalanceRules.TryResolveLiveBalance(playable, liveIsland, hasKingdomBalance,
                    kingdomBalance, 0, -1, out balance, out balanceSource))
                {
                    Cache(directBanker, liveKingdomId, liveIsland, liveSceneHandle);
                    resolvedBanker = directBanker;
                    source = "native-Kingdom.banker._stashedCoins";
                    reason = "native-Kingdom.banker._stashedCoins";
                    return true;
                }

                int cachedBalance;
                string cachedReason;
                if (_cachedBanker != null && TryReadBanker(_cachedBanker, liveSceneHandle, out cachedBalance, out cachedReason))
                {
                    if (Time.unscaledTime < _nextSceneScan)
                    {
                        if (BankBalanceRules.TryResolveLiveBalance(playable, liveIsland, false, -1,
                            1, cachedBalance, out balance, out balanceSource))
                        {
                            resolvedBanker = _cachedBanker;
                            source = "cached-active-Banker._stashedCoins";
                            reason = "cached-active-Banker._stashedCoins";
                            return true;
                        }
                    }
                }
                else if (_cachedBanker != null)
                {
                    ClearCachedBanker();
                }

                if (Time.unscaledTime < _nextSceneScan)
                {
                    reason = string.IsNullOrEmpty(_lastSceneScanReason) ? directReadReason : _lastSceneScanReason;
                    return false;
                }

                _nextSceneScan = Time.unscaledTime + SceneScanInterval;
                int activeBankerCount = 0;
                int soleActiveBankerBalance = -1;
                Banker soleActiveBanker = null;
                try
                {
                    var bankers = UnityObjectScanCache.FindObjects<Banker>(PerformanceSubsystem.BankResolver);
                    if (bankers == null) throw new InvalidOperationException("Unity returned no Banker collection");
                    for (int i = 0; i < bankers.Length; i++)
                    {
                        Banker candidate = bankers[i] == null ? null : bankers[i].TryCast<Banker>();
                        if (candidate == null || candidate.gameObject == null || candidate.gameObject.scene.handle != liveSceneHandle) continue;
                        int candidateBalance;
                        string candidateReason;
                        if (!TryReadBanker(candidate, liveSceneHandle, out candidateBalance, out candidateReason)) continue;
                        activeBankerCount++;
                        if (activeBankerCount == 1)
                        {
                            soleActiveBanker = candidate;
                            soleActiveBankerBalance = candidateBalance;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _cachedBanker = null;
                    _lastSceneScanReason = "active-Banker-scan-exception=" + DescribeReadFailure(ex) + "; " + directReadReason;
                    reason = _lastSceneScanReason;
                    return false;
                }

                if (BankBalanceRules.TryResolveLiveBalance(playable, liveIsland, false, -1,
                    activeBankerCount, soleActiveBankerBalance, out balance, out balanceSource))
                {
                    Cache(soleActiveBanker, liveKingdomId, liveIsland, liveSceneHandle);
                    resolvedBanker = soleActiveBanker;
                    source = "active-scene-Banker._stashedCoins";
                    _lastSceneScanReason = "unique-active-Banker-instance";
                    reason = "active-scene-Banker._stashedCoins; " + directReadReason;
                    return true;
                }

                _cachedBanker = null;
                _lastSceneScanReason = activeBankerCount == 0
                    ? "no-active-Banker-instance; " + directReadReason
                    : "multiple-active-Banker-instances=" + activeBankerCount;
                reason = _lastSceneScanReason;
                source = activeBankerCount == 0 ? "no-live-banker-component" : "ambiguous-live-banker-components";
                return false;
            }
            catch (Exception ex)
            {
                Reset();
                reason = "live-balance-read-exception=" + DescribeReadFailure(ex);
                return false;
            }
        }

        internal static void Reset()
        {
            ClearCachedBanker();
            _kingdomId = int.MinValue;
            _islandIndex = -1;
            _sceneHandle = -1;
        }

        private static bool TryReadBanker(Banker banker, int expectedSceneHandle, out int balance, out string reason)
        {
            balance = 0;
            reason = "Banker-unavailable";
            try
            {
                if (banker == null) return false;
                if (!banker.isActiveAndEnabled)
                {
                    reason = "Banker-not-active";
                    return false;
                }
                GameObject owner = banker.gameObject;
                if (owner == null || !owner.activeInHierarchy)
                {
                    reason = "Banker-object-not-active";
                    return false;
                }
                if (owner.scene.handle != expectedSceneHandle)
                {
                    reason = "Banker-not-in-current-playable-scene";
                    return false;
                }

                int liveBalance = GameAccess.Read<int>(banker, "_stashedCoins");
                if (liveBalance < 0)
                {
                    reason = "negative-live-stash=" + liveBalance;
                    return false;
                }
                balance = liveBalance;
                reason = "live-Banker._stashedCoins";
                return true;
            }
            catch (Exception ex)
            {
                reason = "Banker._stashedCoins-read-exception=" + DescribeReadFailure(ex);
                return false;
            }
        }

        private static string DescribeReadFailure(Exception exception)
        {
            Exception cause = exception.GetBaseException();
            return cause.GetType().Name + ": " + cause.Message;
        }

        private static void Cache(Banker banker, int kingdomId, int islandIndex, int sceneHandle)
        {
            _cachedBanker = banker;
            _kingdomId = kingdomId;
            _islandIndex = islandIndex;
            _sceneHandle = sceneHandle;
            _nextSceneScan = Time.unscaledTime + SceneScanInterval;
            _lastSceneScanReason = null;
        }

        private static void ClearCachedBanker()
        {
            _cachedBanker = null;
            _nextSceneScan = 0f;
            _lastSceneScanReason = null;
        }
    }
}

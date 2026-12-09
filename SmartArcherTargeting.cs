using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    // Narrow adapter around the native Archer.FireArrow path. It never suppresses the
    // original shot or replaces ArrowAttack's trajectory/collision implementation.
    internal static class SmartArcherTargeting
    {
        private struct Claim
        {
            internal int ArcherId;
            internal IntPtr ArcherPointer;
            internal IntPtr TargetPointer;
            internal float ExpiresAt;
        }

        private static readonly Dictionary<int, Claim> Claims = new Dictionary<int, Claim>();
        private static readonly Dictionary<int, int> TargetByArcher = new Dictionary<int, int>();
        private static readonly List<int> ExpiredClaims = new List<int>(32);
        private static readonly List<SmartArcherTargetCandidate> CandidateRules = new List<SmartArcherTargetCandidate>(32);
        private static readonly List<GameObject> CandidateObjects = new List<GameObject>(32);
        private static float _nextClaimCleanup;
        private static float _nextDiagnostic;
        private static int _kingdomId;
        private static int _island = -1;
        private static int _attempts;
        private static int _retargets;
        private static int _noTarget;
        private static bool _failureLogged;

        internal static bool Enabled
        { get { return Plugin.DiagnosticsRunSmartArchers && Plugin.EnableSmartArcherTargetSelection != null && Plugin.EnableSmartArcherTargetSelection.Value; } }

        internal static void BeforeFire(Archer archer)
        {
            if (!Enabled || archer == null) return;
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.SmartArchers))
            {
#if BETTERKINGDOM_MACOS
            GameObject[] scannerResults = null;
#else
            Il2CppReferenceArray<GameObject> scannerResults = null;
#endif
            float now;
            try
            {
                now = Time.unscaledTime;
                if (!CanRunForDefense(archer, now)) return;
                _attempts++;
                Scanner scanner = GameAccess.Read<Scanner>(archer, "_enemyScanner");
                if (scanner == null) { _noTarget++; ReportIfDue(now); return; }

                GameAccess.Invoke(scanner, "Refresh", false);
                int resultCount = scanner.GetAll(out scannerResults);
                if (scannerResults == null) { _noTarget++; ReportIfDue(now); return; }
                int count = Mathf.Clamp(resultCount, 0, scannerResults.Length);
                CandidateRules.Clear();
                CandidateObjects.Clear();
                int archerId = archer.GetInstanceID();
                IntPtr archerPointer = NativeObjectIdentity.Get(archer);
                int currentTargetId = 0;
                GameObject currentTarget = GameAccess.Read<GameObject>(archer, "_shootingTarget");
                if (currentTarget != null) currentTargetId = currentTarget.GetInstanceID();
                float range = archer.shootRange;
                if (!Finite(range) || range <= 0f) { _noTarget++; ReportIfDue(now); return; }
                float rangeSquared = range * range;
                Vector3 origin = archer.transform.position;

                CleanupExpiredClaims(now);
                for (int i = 0; i < count; i++)
                {
                    GameObject target = scannerResults[i];
                    if (target == null || target == currentTarget || !target.activeInHierarchy) continue;
                    Enemy enemy = target.GetComponent<Enemy>();
                    if (enemy == null || !Enemy.IsActiveThreat(enemy)) continue;
                    int targetId = target.GetInstanceID();
                    IntPtr targetPointer = NativeObjectIdentity.Get(target);
                    if (targetId == 0 || targetPointer == IntPtr.Zero) continue; // Negative Unity instance IDs are valid.
                    Vector3 targetPosition = target.transform.position;
                    float dx = targetPosition.x - origin.x;
                    float dy = targetPosition.y - origin.y;
                    float distanceSquared = dx * dx + dy * dy;
                    if (!Finite(distanceSquared) || distanceSquared > rangeSquared) continue;
                    CandidateRules.Add(new SmartArcherTargetCandidate
                    {
                        InstanceId = targetId,
                        ActiveThreat = true,
                        IsAttacking = enemy.isAttacking,
                        DistanceSquared = distanceSquared,
                        ClaimedByOther = IsClaimedByOther(targetId, targetPointer, archerId, archerPointer, now)
                    });
                    CandidateObjects.Add(target);
                }

                // A native target can be retained when it is still in the scanner result.
                // Include it explicitly when valid, preserving vanilla target stability.
                if (currentTarget != null && currentTarget.activeInHierarchy)
                {
                    Enemy currentEnemy = currentTarget.GetComponent<Enemy>();
                    if (currentEnemy != null && Enemy.IsActiveThreat(currentEnemy))
                    {
                        int id = currentTarget.GetInstanceID();
                        IntPtr pointer = NativeObjectIdentity.Get(currentTarget);
                        Vector3 p = currentTarget.transform.position;
                        float dx = p.x - origin.x, dy = p.y - origin.y;
                        float distanceSquared = dx * dx + dy * dy;
                        if (id != 0 && pointer != IntPtr.Zero && Finite(distanceSquared) && distanceSquared <= rangeSquared)
                        {
                            CandidateRules.Add(new SmartArcherTargetCandidate
                            {
                                InstanceId = id,
                                ActiveThreat = true,
                                IsAttacking = currentEnemy.isAttacking,
                                DistanceSquared = distanceSquared,
                                ClaimedByOther = IsClaimedByOther(id, pointer, archerId, archerPointer, now)
                            });
                            CandidateObjects.Add(currentTarget);
                        }
                    }
                }

                if (!SmartOverhaulRules.TryChooseArcherTarget(CandidateRules, currentTargetId, out int selected) ||
                    selected < 0 || selected >= CandidateObjects.Count)
                {
                    _noTarget++;
                    ReportIfDue(now);
                    return;
                }

                GameObject chosen = CandidateObjects[selected];
                if (chosen == null) { _noTarget++; ReportIfDue(now); return; }
                int chosenId = chosen.GetInstanceID();
                IntPtr chosenPointer = NativeObjectIdentity.Get(chosen);
                if (chosenId == 0 || chosenPointer == IntPtr.Zero) { _noTarget++; ReportIfDue(now); return; }
                ReleaseArcherClaim(archerId, archerPointer);
                if (chosen != currentTarget)
                {
                    GameAccess.Write<GameObject>(archer, "_shootingTarget", chosen);
                    _retargets++;
                }
                Claims[chosenId] = new Claim
                {
                    ArcherId = archerId,
                    ArcherPointer = archerPointer,
                    TargetPointer = chosenPointer,
                    ExpiresAt = now + 1.5f
                };
                TargetByArcher[archerId] = chosenId;
                _failureLogged = false;
                ReportIfDue(now);
            }
            catch (Exception ex)
            {
                if (!_failureLogged)
                {
                    _failureLogged = true;
                    Plugin.LogSource?.LogWarning("SmartArchers target selection left the native shot unchanged after " + ex.GetType().Name + ".");
                }
            }
            finally
            {
                CandidateRules.Clear();
                CandidateObjects.Clear();
                scannerResults = null;
            }
            }
        }

        internal static void Forget(Archer archer)
        {
            try
            {
                if (archer != null) ReleaseArcherClaim(archer.GetInstanceID(), NativeObjectIdentity.Get(archer));
            }
            catch { }
        }

        internal static void Reset()
        {
            Claims.Clear();
            TargetByArcher.Clear();
            ExpiredClaims.Clear();
            CandidateRules.Clear();
            CandidateObjects.Clear();
            _nextClaimCleanup = _nextDiagnostic = 0f;
            _kingdomId = 0;
            _island = -1;
            _attempts = _retargets = _noTarget = 0;
            _failureLogged = false;
        }

        private static bool CanRunForDefense(Archer archer, float now)
        {
            if (archer.gameObject == null || !archer.gameObject.activeInHierarchy || archer.isKnightSoldier ||
                archer.inGuardSlot || !Managers.InstExists || Managers.IsP2Active || !NetworkBigBoss.HasWorldAuth ||
                Menu.IsMenuShown || Time.timeScale <= 0f) return false;
            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            Game game = managers == null ? null : managers.game;
            if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 || kingdom.isDaytime) return false;
            int kingdomId = kingdom.GetInstanceID();
            if (kingdomId == 0) return false;
            if (_kingdomId != kingdomId || _island != game.currentLand)
            {
                Claims.Clear();
                TargetByArcher.Clear();
                _kingdomId = kingdomId;
                _island = game.currentLand;
                _nextClaimCleanup = 0f;
                _nextDiagnostic = now + 30f;
                _attempts = _retargets = _noTarget = 0;
            }
            return true;
        }

        private static bool IsClaimedByOther(int targetId, IntPtr targetPointer, int archerId,
            IntPtr archerPointer, float now)
        {
            if (!Claims.TryGetValue(targetId, out Claim claim)) return false;
            if (claim.TargetPointer != targetPointer || now >= claim.ExpiresAt)
            {
                Claims.Remove(targetId);
                return false;
            }
            return claim.ArcherId != archerId || claim.ArcherPointer != archerPointer;
        }

        private static void ReleaseArcherClaim(int archerId, IntPtr archerPointer)
        {
            if (!TargetByArcher.TryGetValue(archerId, out int targetId)) return;
            if (Claims.TryGetValue(targetId, out Claim claim) && claim.ArcherId == archerId &&
                claim.ArcherPointer == archerPointer) Claims.Remove(targetId);
            TargetByArcher.Remove(archerId);
        }

        private static void CleanupExpiredClaims(float now)
        {
            if (now < _nextClaimCleanup) return;
            _nextClaimCleanup = now + 5f;
            ExpiredClaims.Clear();
            foreach (KeyValuePair<int, Claim> pair in Claims)
                if (now >= pair.Value.ExpiresAt) ExpiredClaims.Add(pair.Key);
            for (int i = 0; i < ExpiredClaims.Count; i++)
            {
                int targetId = ExpiredClaims[i];
                if (Claims.TryGetValue(targetId, out Claim claim))
                {
                    if (TargetByArcher.TryGetValue(claim.ArcherId, out int mapped) && mapped == targetId)
                        TargetByArcher.Remove(claim.ArcherId);
                    Claims.Remove(targetId);
                }
            }
        }

        private static void ReportIfDue(float now)
        {
            if (now < _nextDiagnostic) return;
            _nextDiagnostic = now + 30f;
            if (_attempts > 0)
                Plugin.LogSource?.LogInfo("SmartArchers native shot selection: attempts=" + _attempts + " retargets=" +
                    _retargets + " noEligibleTarget=" + _noTarget + "; native ArrowAttack trajectory and collision remain unchanged.");
            _attempts = _retargets = _noTarget = 0;
        }

        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }

    [HarmonyPatch(typeof(Archer), "FireArrow", typeof(int), typeof(bool))]
    internal static class SmartArcherTargetSelectionPatch
    {
        private static bool Prepare() { return SmartArcherTargeting.Enabled; }

        [HarmonyPrefix]
        private static void Prefix(Archer __instance) { SmartArcherTargeting.BeforeFire(__instance); }
    }
}

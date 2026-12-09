using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class WallDestructionHistory
    {
        private const float SameWallTolerance = 0.05f;
        private static readonly List<PendingWallDeath> Pending = new List<PendingWallDeath>();
        private static readonly HashSet<int> ObservedWallIds = new HashSet<int>();
        private static int _kingdomId;
        private static int _island = -1;
        private static int _leftCount;
        private static int _rightCount;
        private static bool _reportedNativeReadFailure;
        private static bool _targetResolutionAttempted;
        private static MethodBase _cachedTarget;

        internal static int LeftCount { get { return _leftCount; } }
        internal static int RightCount { get { return _rightCount; } }
        internal static bool HookAvailable { get { return Plugin.DiagnosticsRunWallIntegrity && ResolveTarget() != null; } }

        internal static string DisplayLine
        {
            get
            {
                if (!Plugin.DiagnosticsRunWallIntegrity || ResolveTarget() == null) return "Observed wall destruction · L -- · R --";
                return "Observed wall destruction · L " + _leftCount.ToString(CultureInfo.InvariantCulture) +
                    " · R " + _rightCount.ToString(CultureInfo.InvariantCulture);
            }
        }

        internal static void Observe(Wall wall)
        {
            if (!Plugin.DiagnosticsRunWallIntegrity) return;
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.WallIntegrity))
            {
            try
            {
                if (wall == null || wall.gameObject == null || wall.isIntact) return;
                Damageable damageable = GameAccess.Read<Damageable>(wall, "_damageable");
                if (damageable == null || damageable.hitPoints != 0) return;
                if (!TryGetContext(out Kingdom kingdom, out int island, out int kingdomId, out float center)) return;
                EnsureContext(island, kingdomId);

                int wallId = wall.GetInstanceID();
                if (!WallHistoryRules.TryMarkUniqueInstance(ObservedWallIds, wallId)) return;
                float x = wall.transform.position.x;
                if (!WallHistoryRules.TryClassifySide(x, center, out WallHistorySide side)) return;
                Pending.Add(new PendingWallDeath(wallId, kingdomId, island, Time.frameCount, x, side));
                if (Pending.Count > 128) Pending.RemoveAt(0);
            }
            catch (Exception ex)
            { ReportOnce("wall-death-observe:" + ex.GetType().FullName, "Wall death observation was skipped: " + ex.GetType().Name + "."); }
            }
        }

        internal static void Tick()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.WallIntegrity))
            {
            if (Pending.Count == 0) return;
            if (!TryGetContext(out Kingdom kingdom, out int island, out int kingdomId, out _)) return;
            EnsureContext(island, kingdomId);

            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                PendingWallDeath death = Pending[i];
                if (Time.frameCount <= death.Frame) continue;
                Pending.RemoveAt(i);
                if (death.Island != island || death.KingdomId != kingdomId) continue;
                if (!TryHasIntactReplacement(kingdom, death, out bool replacement))
                {
                    ReportOnce("wall-death-recheck:" + death.WallId,
                        "Wall death was not counted because native wall state could not distinguish destruction from replacement.");
                    continue;
                }
                if (replacement)
                {
                    ReportOnce("wall-replaced:" + death.WallId,
                        "Wall death callback at x=" + F(death.X) + " was excluded because an intact wall already occupies that position (rebuild/upgrade replacement).");
                    continue;
                }

                ref int count = ref (death.Side == WallHistorySide.Left ? ref _leftCount : ref _rightCount);
                if (!WallHistoryRules.TryIncrement(ref count))
                {
                    ReportOnce("wall-count-overflow:" + death.Side,
                        "Wall destruction history stopped counting " + death.Side + "-side events because the counter overflowed.");
                    continue;
                }
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogInfo("Wall destruction recorded: side=" + death.Side + "; x=" + F(death.X) +
                        "; totals L=" + _leftCount + " R=" + _rightCount + "; wave interval=unknown.");
            }
            }
        }

        internal static void Reset()
        {
            Pending.Clear();
            ObservedWallIds.Clear();
            _kingdomId = 0;
            _island = -1;
            _leftCount = 0;
            _rightCount = 0;
            _reportedNativeReadFailure = false;
        }

        private static bool TryGetContext(out Kingdom kingdom, out int island, out int kingdomId, out float center)
        {
            kingdom = null;
            island = -1;
            kingdomId = 0;
            center = 0f;
            try
            {
                if (!Managers.InstExists) return false;
                Managers managers = Managers.Inst;
                kingdom = managers == null ? null : managers.kingdom;
                Game game = managers == null ? null : managers.game;
                if (kingdom == null || game == null) return false;
                island = game.currentLand;
                kingdomId = kingdom.GetInstanceID();
                center = kingdom.CampfireWorldPosition;
                return island >= 0 && kingdomId != 0 && !float.IsNaN(center) && !float.IsInfinity(center);
            }
            catch (Exception ex)
            {
                if (!_reportedNativeReadFailure)
                {
                    _reportedNativeReadFailure = true;
                    if (Plugin.LogSource != null)
                        Plugin.LogSource.LogWarning("Wall destruction history is waiting for native kingdom state: " + ex.GetType().Name + ".");
                }
                return false;
            }
        }

        private static void EnsureContext(int island, int kingdomId)
        {
            if (_island == island && _kingdomId == kingdomId) return;
            Pending.Clear();
            ObservedWallIds.Clear();
            _island = island;
            _kingdomId = kingdomId;
            _leftCount = 0;
            _rightCount = 0;
            _reportedNativeReadFailure = false;
            if (Plugin.LogSource != null)
                Plugin.LogSource.LogInfo("Wall destruction history started for island=" + island + "; wall counts are session-local and wave intervals remain unknown.");
        }

        private static bool TryHasIntactReplacement(Kingdom kingdom, PendingWallDeath death, out bool found)
        {
            found = false;
            try
            {
                var nativeWalls = kingdom == null ? null : kingdom.Walls;
                if (nativeWalls == null) return false;
                var walls = new Il2CppReferenceArray<Wall>(nativeWalls.Count);
                nativeWalls.CopyTo(walls, 0);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.WallIntegrity, walls.Length);
                for (int i = 0; i < walls.Length; i++)
                {
                    Wall candidate = walls[i];
                    if (candidate == null || candidate.gameObject == null || !candidate.gameObject.activeInHierarchy ||
                        candidate.GetInstanceID() == death.WallId || !candidate.isIntact) continue;
                    if (Math.Abs(candidate.transform.position.x - death.X) <= SameWallTolerance)
                    { found = true; return true; }
                }
                return true;
            }
            catch { return false; }
        }

        private static MethodBase ResolveTarget()
        {
            if (_targetResolutionAttempted) return _cachedTarget;
            _targetResolutionAttempted = true;
            try { _cachedTarget = AccessTools.Method(typeof(Wall), "HandleOnDeath", new[] { typeof(GameObject) }); }
            catch { _cachedTarget = null; }
            return _cachedTarget;
        }

        private static void ReportOnce(string key, string message)
        {
            if (!_reported.Add(key)) return;
            if (Plugin.LogSource != null) Plugin.LogSource.LogWarning(message);
        }

        private static string F(float value)
        { return value.ToString("0.00", CultureInfo.InvariantCulture); }

        private static readonly HashSet<string> _reported = new HashSet<string>(StringComparer.Ordinal);

        private readonly struct PendingWallDeath
        {
            internal readonly int WallId;
            internal readonly int KingdomId;
            internal readonly int Island;
            internal readonly int Frame;
            internal readonly float X;
            internal readonly WallHistorySide Side;

            internal PendingWallDeath(int wallId, int kingdomId, int island, int frame, float x, WallHistorySide side)
            {
                WallId = wallId;
                KingdomId = kingdomId;
                Island = island;
                Frame = frame;
                X = x;
                Side = side;
            }
        }
    }

    [HarmonyPatch]
    internal static class WallHandleOnDeathHistoryPatch
    {
        private static MethodBase TargetMethod()
        { return AccessTools.Method(typeof(Wall), "HandleOnDeath", new[] { typeof(GameObject) }); }

        private static bool Prepare()
        { return Plugin.DiagnosticsRunWallIntegrity && TargetMethod() != null; }

        [HarmonyPostfix]
        private static void Postfix(Wall __instance)
        { if (Plugin.DiagnosticsRunWallIntegrity) WallDestructionHistory.Observe(__instance); }
    }
}

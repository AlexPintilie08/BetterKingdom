using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal sealed class ProtectedSector
    {
        private string _key;
        internal float Left { get; private set; }
        internal float Right { get; private set; }

        internal ProtectedSector(float left, float right)
        {
            Left = left;
            Right = right;
        }

        internal void SetBounds(float left, float right)
        {
            if (Left.Equals(left) && Right.Equals(right)) return;
            Left = left;
            Right = right;
            _key = null;
        }

        internal float Center { get { return Left + (Right - Left) * 0.5f; } }
        internal string Key
        {
            get
            {
                if (_key == null)
                    _key = Left.ToString("R", CultureInfo.InvariantCulture) + ":" +
                        Right.ToString("R", CultureInfo.InvariantCulture);
                return _key;
            }
        }
    }

    internal sealed class SectorManager
    {
        private sealed class WallBoundary
        {
            internal float X;
            internal bool IsIntact;
        }

        private sealed class StoneWallBoundary
        {
            internal float X;
            internal bool IsIntact;
            internal bool IsStoneOrBetter;
        }

        private readonly List<WallBoundary> _boundaries = new List<WallBoundary>(16);
        private readonly List<WallBoundary> _boundaryPool = new List<WallBoundary>(16);
        private readonly List<ProtectedSector> _sectorPool = new List<ProtectedSector>(8);
        private Il2CppReferenceArray<Wall> _wallSnapshot;
        private int _wallSnapshotCount;
        private bool _reportedGeometryFailure;
        private string _lastGeometrySummary;
        private static readonly Comparison<WallBoundary> BoundaryComparer = CompareWallBoundary;
        private static readonly Comparison<ProtectedSector> SectorComparer = CompareProtectedSector;

        internal float KingdomCenter { get; private set; }

        internal bool TryRefresh(Kingdom kingdom, List<ProtectedSector> result)
        {
            result.Clear();
            if (kingdom == null) return Fail("kingdom is unavailable");

            Il2CppSystem.Collections.Generic.ICollection<Wall> walls;
            int wallCount;
            try
            {
                walls = kingdom.Walls;
                if (walls == null) return Wait("native Kingdom.Walls collection is unavailable");
                wallCount = walls.Count;
                if (wallCount <= 0) return Wait("native wall collection is empty; waiting for scene geometry");
                EnsureWallSnapshot(wallCount);
                walls.CopyTo(_wallSnapshot, 0);
                ClearWallSnapshotTail(wallCount);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.CollectorSectorGeometry, wallCount);
            }
            catch (Exception ex)
            {
                return Fail("native Kingdom.Walls query failed: " + ex.GetType().Name);
            }

            bool hasActiveWall = false;
            try
            {
                for (int i = 0; i < wallCount; i++)
                {
                    Wall wall = _wallSnapshot[i];
                    if (wall != null && wall.gameObject != null && wall.gameObject.activeInHierarchy)
                    { hasActiveWall = true; break; }
                }
            }
            catch (Exception ex)
            {
                return Fail("native wall activation query failed: " + ex.GetType().Name);
            }
            if (!hasActiveWall) return Wait("native wall collection has no active walls; waiting for scene geometry");

            float center;
            try { center = kingdom.CampfireWorldPosition; }
            catch (Exception ex) { return Fail("CampfireWorldPosition query failed: " + ex.GetType().Name); }
            if (!Finite(center)) return Fail("native CampfireWorldPosition is invalid");

            try
            {
                _boundaries.Clear();
                float leftBorder = float.PositiveInfinity;
                float rightBorder = float.NegativeInfinity;
                for (int i = 0; i < wallCount; i++)
                {
                    Wall wall = _wallSnapshot[i];
                    if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy) continue;

                    float x = wall.transform.position.x;
                    if (!Finite(x)) continue;
                    leftBorder = Mathf.Min(leftBorder, x);
                    rightBorder = Mathf.Max(rightBorder, x);
                    WallBoundary boundary = FindOrAddBoundary(x);
                    boundary.IsIntact |= wall.isIntact;
                }

                if (!Finite(leftBorder) || !Finite(rightBorder) || leftBorder >= center || rightBorder <= center || leftBorder >= rightBorder)
                    return Fail("actual active wall positions do not enclose CampfireWorldPosition");
                _boundaries.Sort(BoundaryComparer);

                int brokenBoundaries = 0;
                for (int i = 0; i < _boundaries.Count; i++)
                    if (!_boundaries[i].IsIntact) brokenBoundaries++;

                int centerSegments = 0;
                for (int i = 0; i + 1 < _boundaries.Count; i++)
                {
                    WallBoundary a = _boundaries[i];
                    WallBoundary b = _boundaries[i + 1];
                    if (!a.IsIntact || !b.IsIntact || !(b.X > a.X)) continue;

                    // A sector is the actual interval between adjacent intact wall
                    // positions. The center interval is the kingdom's shared core.
                    if (a.X <= center && center <= b.X)
                    {
                        centerSegments++;
                        continue;
                    }

                    float sample = a.X + (b.X - a.X) * 0.5f;
                    if (!kingdom.IsWithinIntactWalls(sample)) continue;
                    int sectorIndex = result.Count;
                    ProtectedSector sector;
                    if (sectorIndex < _sectorPool.Count) sector = _sectorPool[sectorIndex];
                    else { sector = new ProtectedSector(a.X, b.X); _sectorPool.Add(sector); }
                    sector.SetBounds(a.X, b.X);
                    result.Add(sector);
                }

                result.Sort(SectorComparer);
                KingdomCenter = center;
                _reportedGeometryFailure = false;
                LogGeometry(_boundaries.Count, brokenBoundaries, centerSegments, result.Count);
                return true;
            }
            catch (Exception ex)
            {
                result.Clear();
                return Fail("Wall geometry scan failed: " + ex.GetType().Name);
            }
        }

        private WallBoundary FindOrAddBoundary(float x)
        {
            for (int i = 0; i < _boundaries.Count; i++)
                if (Mathf.Approximately(_boundaries[i].X, x)) return _boundaries[i];

            int index = _boundaries.Count;
            WallBoundary boundary;
            if (index < _boundaryPool.Count) boundary = _boundaryPool[index];
            else { boundary = new WallBoundary(); _boundaryPool.Add(boundary); }
            boundary.X = x;
            boundary.IsIntact = false;
            _boundaries.Add(boundary);
            return boundary;
        }

        internal void Invalidate()
        {
            _wallSnapshot = null;
            _wallSnapshotCount = 0;
            _boundaries.Clear();
            _boundaryPool.Clear();
            _sectorPool.Clear();
            _reportedGeometryFailure = false;
            _lastGeometrySummary = null;
        }

        private void EnsureWallSnapshot(int count)
        {
            if (_wallSnapshot != null && _wallSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _wallSnapshot == null ? 0 : _wallSnapshot.Length * 2);
            _wallSnapshot = new Il2CppReferenceArray<Wall>(Math.Max(count, capacity));
            _wallSnapshotCount = 0;
        }

        private void ClearWallSnapshotTail(int count)
        {
            for (int i = count; i < _wallSnapshotCount; i++) _wallSnapshot[i] = null;
            _wallSnapshotCount = count;
        }

        private static int CompareWallBoundary(WallBoundary left, WallBoundary right)
        { return left.X.CompareTo(right.X); }

        private static int CompareProtectedSector(ProtectedSector left, ProtectedSector right)
        { return left.Center.CompareTo(right.Center); }

        internal static bool HasStoneProtectionAt(Kingdom kingdom, float positionX, out string reason)
        {
            reason = "native wall protection is unavailable";
            if (kingdom == null) { reason = "native kingdom is unavailable"; return false; }
            if (!Finite(positionX)) { reason = "native shop position is invalid"; return false; }

            try
            {
                var walls = kingdom.Walls;
                if (walls == null || walls.Count < 2)
                { reason = "native wall collection has fewer than two boundary positions"; return false; }
                var wallArray = new Il2CppReferenceArray<Wall>(walls.Count);
                walls.CopyTo(wallArray, 0);
                var boundaries = new List<StoneWallBoundary>();
                float leftmostWall = float.PositiveInfinity;
                float rightmostWall = float.NegativeInfinity;
                for (int i = 0; i < wallArray.Length; i++)
                {
                    Wall wall = wallArray[i];
                    if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy) continue;
                    float x = wall.transform.position.x;
                    if (!Finite(x)) continue;
                    leftmostWall = Mathf.Min(leftmostWall, x);
                    rightmostWall = Mathf.Max(rightmostWall, x);
                    var boundary = FindOrAddStoneBoundary(boundaries, x);
                    bool intact = wall.isIntact;
                    boundary.IsIntact |= intact;
                    boundary.IsStoneOrBetter |= intact && (int)wall.wallEraLevel >= (int)TechnologyAge.Stone;
                }

                if (!Finite(leftmostWall) || !Finite(rightmostWall) || positionX < leftmostWall || positionX > rightmostWall)
                { reason = "native shop position is outside actual wall geometry"; return false; }
                if (!kingdom.IsWithinIntactWalls(positionX))
                { reason = "native shop position is outside intact kingdom walls"; return false; }

                boundaries.Sort((a, b) => a.X.CompareTo(b.X));
                for (int i = 0; i + 1 < boundaries.Count; i++)
                {
                    StoneWallBoundary left = boundaries[i];
                    StoneWallBoundary right = boundaries[i + 1];
                    if (!(right.X > left.X) || positionX < left.X || positionX > right.X) continue;
                    if (!left.IsIntact || !right.IsIntact)
                    { reason = "nearest native wall interval is damaged"; return false; }
                    if (!left.IsStoneOrBetter || !right.IsStoneOrBetter)
                    { reason = "nearest intact wall interval is below Stone age"; return false; }
                    reason = null;
                    return true;
                }

                reason = "no adjacent native wall positions enclose the shop";
                return false;
            }
            catch (Exception ex)
            {
                reason = "native stone-wall query failed: " + ex.GetType().Name;
                return false;
            }
        }

        private static StoneWallBoundary FindOrAddStoneBoundary(List<StoneWallBoundary> boundaries, float x)
        {
            for (int i = 0; i < boundaries.Count; i++)
                if (Mathf.Approximately(boundaries[i].X, x)) return boundaries[i];
            var boundary = new StoneWallBoundary { X = x };
            boundaries.Add(boundary);
            return boundary;
        }

        private bool Fail(string reason)
        {
            if (!_reportedGeometryFailure && Plugin.LogSource != null)
                Plugin.LogSource.LogWarning("Collector sector assignment withheld: " + reason + ".");
            _reportedGeometryFailure = true;
            _lastGeometrySummary = null;
            return false;
        }

        private bool Wait(string reason)
        {
            if (!_reportedGeometryFailure && Plugin.LogSource != null)
                Plugin.LogSource.LogInfo("Collector wall geometry waiting: " + reason + ".");
            _reportedGeometryFailure = true;
            _lastGeometrySummary = null;
            return false;
        }

        private void LogGeometry(int boundaryCount, int brokenCount, int centerCount, int sectorCount)
        {
            string summary = "boundaries=" + boundaryCount + " broken=" + brokenCount +
                " centerIntervals=" + centerCount + " protectedNoncentralSectors=" + sectorCount;
            if (string.Equals(summary, _lastGeometrySummary, StringComparison.Ordinal)) return;
            _lastGeometrySummary = summary;
            if (Plugin.LogSource != null) Plugin.LogSource.LogInfo("Collector wall geometry refreshed: " + summary + ".");
        }

        internal static ProtectedSector SelectNextSector(List<ProtectedSector> sectors, HashSet<string> taken,
            List<float> assignedCenters, float kingdomCenter)
        {
            if (sectors == null || taken == null || assignedCenters == null) return null;

            ProtectedSector best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var sector in sectors)
            {
                if (sector == null || taken.Contains(sector.Key)) continue;
                float score;
                if (assignedCenters.Count == 0)
                {
                    // Start at the built segment closest to the kingdom center.
                    score = -Mathf.Abs(sector.Center - kingdomCenter);
                }
                else
                {
                    // Farthest-point selection spreads workers across the ordered
                    // geography, then fills remaining intervals.
                    score = float.PositiveInfinity;
                    for (int i = 0; i < assignedCenters.Count; i++)
                        score = Mathf.Min(score, Mathf.Abs(sector.Center - assignedCenters[i]));
                }

                if (best == null || score > bestScore ||
                    (Mathf.Approximately(score, bestScore) && sector.Center < best.Center))
                {
                    best = sector;
                    bestScore = score;
                }
            }
            return best;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    public sealed class CollectorRuntime : MonoBehaviour
    {
        internal static int UsableSectorCount { get; private set; }
        private readonly SectorManager _sectorManager = new SectorManager();
        private readonly List<ProtectedSector> _sectors = new List<ProtectedSector>();
        private readonly HashSet<string> _takenSectorKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<int> _assignedCollectorIds = new HashSet<int>();
        private readonly List<float> _assignedSectorCenters = new List<float>(8);
        private float _nextTick;
        private float _nextHudPoll;
        private float _nextGeometry;
        private int _kingdomId;
        private int _islandIndex = -1;
        private bool _reportedEconomyBlock;
        private bool _hudWasEnabled;
        private string _lastAssignmentSummary;

        public CollectorRuntime(IntPtr ptr) : base(ptr) { }

        private void Update()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.RuntimeDriver))
            {
            try { CollectorPlayerInteraction.Tick(); }
            catch (Exception ex)
            {
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogWarning("Collector interaction tick skipped: " + ex.GetType().Name);
            }

            if (Plugin.DiagnosticsRunWallIntegrity)
            {
                try { WallDestructionHistory.Tick(); }
                catch (Exception ex)
                {
                    if (Plugin.LogSource != null)
                        Plugin.LogSource.LogWarning("Wall destruction history tick skipped: " + ex.GetType().Name + ".");
                }
            }

            bool villageHudEnabled = Plugin.DiagnosticsRunVillageHUD &&
                Plugin.EnableHUD != null && Plugin.EnableHUD.Value &&
                Plugin.VillageHudVisible != null && Plugin.VillageHudVisible.Value;
            if (!villageHudEnabled)
            {
                if (_hudWasEnabled) VillageHUDRenderer.SuspendForDiagnostics();
                _hudWasEnabled = false;
            }
            else
            {
                if (!_hudWasEnabled) _nextHudPoll = 0f;
                _hudWasEnabled = true;
                if (Time.unscaledTime >= _nextHudPoll)
                {
                    _nextHudPoll = Time.unscaledTime + 0.1f;
                    Kingdom hudKingdom = null;
                    Game hudGame = null;
                    int hudIslandIndex = -1;
                    try
                    {
                        if (Managers.InstExists)
                        {
                            var hudManagers = Managers.Inst;
                            hudKingdom = hudManagers == null ? null : hudManagers.kingdom;
                            hudGame = hudManagers == null ? null : hudManagers.game;
                            if (hudGame != null) hudIslandIndex = hudGame.currentLand;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (Plugin.LogSource != null)
                            Plugin.LogSource.LogWarning("Collector HUD state lookup skipped: " + ex.GetType().Name);
                    }
                    VillageHUDRenderer.Tick(hudKingdom, hudGame, hudIslandIndex);
                }
            }

            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + 0.5f;
            try { Tick(); }
            catch (Exception ex)
            {
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogWarning("Collector runtime tick skipped: " + ex.GetType().Name + ": " + ex.Message);
            }
            }
        }

        private void OnGUI()
        { VillageHUDRenderer.OnGUI(); }

        private void Tick()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.RuntimeDriver))
            {
            if (!Managers.InstExists)
            {
                ResetScene();
                return;
            }

            var managers = Managers.Inst;
            var kingdom = managers == null ? null : managers.kingdom;
            if (kingdom == null)
            {
                ResetScene();
                return;
            }

            int id = kingdom.GetInstanceID();
            var game = managers.game;
            int islandIndex = game == null ? -1 : game.currentLand;
            if (id != _kingdomId || islandIndex != _islandIndex)
            {
                CollectorCoinClaims.ClearScene();
                _sectorManager.Invalidate();
                _kingdomId = id;
                _islandIndex = islandIndex;
                _sectors.Clear();
                UsableSectorCount = 0;
                _nextGeometry = 0f;
                _lastAssignmentSummary = null;
                CollectorLifecycle.RequestRestore();
            }

            if (Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value)
                StatueEnhancements.Tick(kingdom);
            if (Plugin.EnableSmartWorkerJobDispatch != null && Plugin.EnableSmartWorkerJobDispatch.Value)
                SmartWorkerJobPlanner.Tick(kingdom, game);
            if ((Plugin.EnableSmartKnightFormationPlanning != null && Plugin.EnableSmartKnightFormationPlanning.Value) ||
                SmartKnightFormationPlanner.NativeSpacingEnabled || SmartKnightFormationPlanner.HasAdjustedRanges)
                SmartKnightFormationPlanner.Tick(kingdom, game);
            CollectorLifecycle.Tick(game, kingdom);
            WorkerDistribution.Tick(kingdom, game);

            if (Plugin.EnableSectorAI.Value && Plugin.DiagnosticsRunCollectorSectorGeometry && Time.unscaledTime >= _nextGeometry)
            {
                _nextGeometry = Time.unscaledTime + 3f;
                bool geometryReady;
                using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.CollectorSectorGeometry))
                    geometryReady = _sectorManager.TryRefresh(kingdom, _sectors);
                if (geometryReady)
                {
                    UsableSectorCount = _sectors.Count;
                    AssignCollectors();
                }
                else
                {
                    UsableSectorCount = 0;
                    foreach (var collector in CollectorNPC.Active)
                        if (collector != null) collector.Assign(null);
                }
            }
            else if ((!Plugin.EnableSectorAI.Value || !Plugin.DiagnosticsRunCollectorSectorGeometry) && UsableSectorCount != 0)
            {
                _sectors.Clear();
                UsableSectorCount = 0;
                _lastAssignmentSummary = null;
                foreach (var collector in CollectorNPC.Active)
                    if (collector != null) collector.Assign(null);
            }

            if (!Plugin.EconomyIntegrationReady && !_reportedEconomyBlock &&
                (Plugin.EnableCoinCollection.Value || Plugin.EnableDeposits.Value || Plugin.EnablePersistence.Value))
            {
                _reportedEconomyBlock = true;
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogWarning("Coin claims, transfers, deposits, and sidecar persistence are inactive: ownership and save restoration are not verified.");
            }

            Banker banker = kingdom.banker;
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.CollectorAI))
            foreach (var collector in CollectorNPC.Active)
            {
                if (collector == null || !collector.gameObject.activeInHierarchy) continue;
                ProtectedSector assigned = FindSector(collector.SectorKey);
                if (!Plugin.DiagnosticsRunCollectorAI) assigned = null;
                collector.Tick(kingdom, banker, assigned);
            }
            }
        }

        private void AssignCollectors()
        {
            HashSet<string> taken = _takenSectorKeys;
            HashSet<int> assignedCollectors = _assignedCollectorIds;
            List<float> assignedCenters = _assignedSectorCenters;
            taken.Clear();
            assignedCollectors.Clear();
            assignedCenters.Clear();
            foreach (var collector in CollectorNPC.Active)
            {
                if (collector == null || !collector.NavigationReady || string.IsNullOrEmpty(collector.SectorKey))
                {
                    if (collector != null && !collector.NavigationReady) collector.Assign(null);
                    continue;
                }

                ProtectedSector current = FindSector(collector.SectorKey);
                if (current == null || !CollectorRules.TryReserveUniqueAssignment(
                    collector.Identity, current.Key, assignedCollectors, taken))
                {
                    collector.Assign(null);
                    continue;
                }
                assignedCenters.Add(current.Center);
            }

            while (taken.Count < _sectors.Count)
            {
                CollectorNPC waiting = null;
                foreach (var collector in CollectorNPC.Active)
                {
                    if (collector != null && collector.NavigationReady && string.IsNullOrEmpty(collector.SectorKey))
                    {
                        waiting = collector;
                        break;
                    }
                }
                if (waiting == null) break;

                ProtectedSector next = SectorManager.SelectNextSector(_sectors, taken, assignedCenters, _sectorManager.KingdomCenter);
                if (next == null) break;
                if (!CollectorRules.TryReserveUniqueAssignment(waiting.Identity, next.Key, assignedCollectors, taken))
                {
                    waiting.Assign(null);
                    break;
                }
                waiting.Assign(next);
                assignedCenters.Add(next.Center);
            }

            string summary = "Collectors assigned to=" + taken.Count + "/" + _sectors.Count +
                " sectors; spares=" + Math.Max(0, CollectorNPC.Active.Count - taken.Count) + ".";
            if (!string.Equals(summary, _lastAssignmentSummary, StringComparison.Ordinal))
            {
                _lastAssignmentSummary = summary;
                if (Plugin.LogSource != null) Plugin.LogSource.LogInfo(summary);
            }
        }

        private void ResetScene()
        {
            CollectorCoinClaims.ClearScene();
            _sectorManager.Invalidate();
            _kingdomId = 0;
            _islandIndex = -1;
            CollectorLifecycle.MarkUnavailable();
            _sectors.Clear();
            UsableSectorCount = 0;
            _lastAssignmentSummary = null;
            WorkerDistribution.Reset();
            SmartWorkerJobPlanner.Reset();
            SmartKnightFormationPlanner.Reset();
            SmartArcherTargeting.Reset();
            foreach (var collector in CollectorNPC.Active)
                if (collector != null) collector.Assign(null);
        }

        [HideFromIl2Cpp]
        private ProtectedSector FindSector(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var sector in _sectors)
                if (string.Equals(sector.Key, key, StringComparison.Ordinal)) return sector;
            return null;
        }
    }
}

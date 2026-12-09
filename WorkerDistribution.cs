using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class WorkerDistribution
    {
        private sealed class Boundary { internal float X; internal bool Intact; }
        private sealed class Sector { internal float Left; internal float Right; internal int SideSign; internal float Center { get { return (Left + Right) * 0.5f; } } }
        private struct PendingMovement
        {
            internal IntPtr WorkerPointer;
            internal int TargetSector;
            internal float TargetX;
            internal float AssignedAt;
        }
        private static readonly List<Sector> Sectors = new List<Sector>();
        private static readonly List<Sector> SectorPool = new List<Sector>();
        private static readonly List<Boundary> BoundaryScratch = new List<Boundary>();
        private static readonly List<Boundary> BoundaryPool = new List<Boundary>();
        private static readonly List<Worker> EligibleWorkers = new List<Worker>();
        private static readonly List<int> CurrentSectors = new List<int>();
        private static readonly List<int> SectorSideSigns = new List<int>();
        private static readonly Dictionary<int, PendingMovement> PendingMovements = new Dictionary<int, PendingMovement>();
        private static readonly HashSet<int> ActiveWorkerIds = new HashSet<int>();
        private static readonly List<int> PendingRemoval = new List<int>();
        private static Il2CppReferenceArray<Worker> _workerSnapshot;
        private static Il2CppReferenceArray<Wall> _wallSnapshot;
        private static int _workerSnapshotCount;
        private static int _wallSnapshotCount;
        private static int[] _sectorCounts = Array.Empty<int>();
        private static float _nextPlan;
        private static int _kingdomId;
        private static int _island = -1;
        private static int _lastLoggedSectorCount = -1;
        private static int _lastLoggedEligibleWorkerCount = -1;
        private static int _lastLoggedOrderCount = -1;
        private static int _lastLoggedActiveWorkerCount = -1;
        private static int _lastLoggedMovingCount = -1;
        private static int _lastLoggedArrivalCount = -1;
        private static int _lastLoggedCancelledCount = -1;
        private static string _lastPortalPriorityState;
        private static bool _legacyWarningLogged;
        private static float _nextErrorLog;
        private static bool _inactiveStateReset = true;

        internal static void Tick(Kingdom kingdom, Game game)
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.SmartWorkersGeographic))
            {
            if (!Plugin.DiagnosticsRunSmartWorkersGeo || Plugin.EnableGeographicWorkerDistribution == null || !Plugin.EnableGeographicWorkerDistribution.Value)
            { ResetForInactiveState(); return; }
            try
            {
                if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 ||
                    Menu.IsMenuShown || Time.timeScale <= 0f || Managers.IsP2Active)
                { ResetForInactiveState(); return; }
                int kingdomId = kingdom.GetInstanceID();
                int island = game.currentLand;
                if (kingdomId == 0) { ResetForInactiveState(); return; }
                _inactiveStateReset = false;
                if (_kingdomId != kingdomId || _island != island)
                {
                    _kingdomId = kingdomId;
                    _island = island;
                    _nextPlan = 0f;
                    Sectors.Clear();
                    SectorSideSigns.Clear();
                    PendingMovements.Clear();
                    ActiveWorkerIds.Clear();
                    PendingRemoval.Clear();
                    _lastPortalPriorityState = null;
                    ResetLoggedSummary();
                    ClearNativeSnapshots();
                }
                if (Time.unscaledTime < _nextPlan) return;
                _nextPlan = Time.unscaledTime + Math.Max(4f, Math.Min(60f, Plugin.WorkerDistributionRefreshSeconds.Value));
                if (LegacyModSettings.IsAssemblyLoaded("KTC.SmartWorkers"))
                {
                    if (!_legacyWarningLogged)
                    {
                        Plugin.LogSource?.LogInfo("Integrated geographic worker distribution is suppressed while KTC.SmartWorkers is loaded.");
                        _legacyWarningLogged = true;
                    }
                    return;
                }
                if (!kingdom.isDaytime) return;
                if (!TryBuildSectors(kingdom, Sectors, out string geometryFailure))
                { ReportFailure(geometryFailure); return; }
                bool cliffPriority = TryResolveCliffPriority(kingdom, out int dockSide, out int cliffSide, out string portalState);
                ReportPortalPriorityState(cliffPriority, dockSide, cliffSide, portalState);

                var nativeWorkers = kingdom.Workers;
                if (nativeWorkers == null) { ReportFailure("native Kingdom.Workers collection is unavailable"); return; }
                int workerCount = nativeWorkers.Count;
                EnsureWorkerSnapshot(workerCount);
                nativeWorkers.CopyTo(_workerSnapshot, 0);
                ClearWorkerSnapshotTail(workerCount);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.SmartWorkersGeographic, workerCount);
                EligibleWorkers.Clear();
                CurrentSectors.Clear();
                ActiveWorkerIds.Clear();
                if (_sectorCounts.Length != Sectors.Count) _sectorCounts = new int[Sectors.Count];
                else Array.Clear(_sectorCounts, 0, _sectorCounts.Length);
                int activeWorkers = 0;
                int arrived = 0;
                int moving = 0;
                int cancelled = 0;
                for (int i = 0; i < workerCount; i++)
                {
                    Worker worker = _workerSnapshot[i];
                    if (!IsActive(worker)) continue;
                    activeWorkers++;
                    int workerId = worker.GetInstanceID();
                    IntPtr workerPointer = NativeObjectIdentity.Get(worker);
                    if (workerId == 0 || workerPointer == IntPtr.Zero) continue;
                    ActiveWorkerIds.Add(workerId);
                    int found = FindSector(worker.transform.position.x, Sectors);
                    if (found >= 0)
                    {
                        _sectorCounts[found]++;
                    }
                    bool pendingMoving = false;
                    if (PendingMovements.TryGetValue(workerId, out PendingMovement pending))
                    {
                        if (pending.WorkerPointer != workerPointer)
                        {
                            PendingMovements.Remove(workerId);
                            cancelled++;
                        }
                        else if (pending.TargetSector < 0 || pending.TargetSector >= Sectors.Count ||
                            !WorkerIntegrationRules.IsPendingTargetStillValid(pending.TargetSector, Sectors.Count,
                                pending.TargetX, Sectors[pending.TargetSector].Center,
                                Math.Max(1f, Plugin.WorkerMinimumRelocationDistance.Value * 0.25f)))
                        {
                            PendingMovements.Remove(workerId);
                            cancelled++;
                        }
                        else if (found == pending.TargetSector)
                        {
                            PendingMovements.Remove(workerId);
                            arrived++;
                        }
                        else if (!IsEligible(worker))
                        {
                            PendingMovements.Remove(workerId);
                            cancelled++;
                        }
                        else if (Time.unscaledTime - pending.AssignedAt > 120f)
                        {
                            PendingMovements.Remove(workerId);
                            cancelled++;
                        }
                        else
                        {
                            Mover pendingMover = GameAccess.Read<Mover>(worker, "_mover");
                            if (pendingMover != null && pendingMover.movingToGoal)
                            {
                                moving++;
                                pendingMoving = true;
                                if (found >= 0) _sectorCounts[found]--;
                                _sectorCounts[pending.TargetSector]++;
                            }
                            else
                            {
                                PendingMovements.Remove(workerId);
                                cancelled++;
                            }
                        }
                    }
                    if (!IsEligible(worker) || pendingMoving) continue;
                    EligibleWorkers.Add(worker);
                    CurrentSectors.Add(found);
                }
                PendingRemoval.Clear();
                foreach (KeyValuePair<int, PendingMovement> pending in PendingMovements)
                    if (!ActiveWorkerIds.Contains(pending.Key)) PendingRemoval.Add(pending.Key);
                for (int i = 0; i < PendingRemoval.Count; i++)
                { PendingMovements.Remove(PendingRemoval[i]); cancelled++; }
                PendingRemoval.Clear();

                int protectedWorkers = 0;
                int cliffWorkers = 0;
                for (int i = 0; i < _sectorCounts.Length; i++)
                {
                    protectedWorkers += _sectorCounts[i];
                    if (cliffPriority && SectorSideSigns[i] == cliffSide) cliffWorkers += _sectorCounts[i];
                }
                int cliffQuota = cliffPriority
                    ? WorkerIntegrationRules.CliffWorkerQuota(protectedWorkers, 0.6f)
                    : 0;

                int ordersIssued = 0;
                int alreadyMovingToTarget = 0;
                int invalidSpeed = 0;
                for (int i = 0; i < EligibleWorkers.Count; i++)
                {
                    Worker worker = EligibleWorkers[i];
                    int current = CurrentSectors[i];
                    if (current < 0) continue;
                    int currentSide = SectorSideSigns[current];
                    int target = WorkerIntegrationRules.SelectLeastOccupiedSector(_sectorCounts, current);
                    if (cliffPriority && cliffWorkers < cliffQuota && currentSide != cliffSide)
                        target = WorkerIntegrationRules.SelectLeastOccupiedSectorOnSide(
                            _sectorCounts, SectorSideSigns, cliffSide > 0, current);
                    if (target < 0) continue;
                    int targetSide = SectorSideSigns[target];
                    bool fulfillingCliffQuota = cliffPriority && cliffWorkers < cliffQuota &&
                        currentSide != cliffSide && targetSide == cliffSide;
                    if (cliffPriority && currentSide == cliffSide && targetSide != cliffSide && cliffWorkers <= cliffQuota)
                        continue;
                    if (current == target || (!fulfillingCliffQuota && current >= 0 &&
                        _sectorCounts[current] <= _sectorCounts[target] + 1)) continue;

                    Mover mover = GameAccess.Read<Mover>(worker, "_mover");
                    if (mover == null) continue;
                    float currentX = worker.transform.position.x;
                    float targetX = Sectors[target].Center;
                    if (!WorkerIntegrationRules.IsRelocationNeeded(currentX, targetX, Plugin.WorkerMinimumRelocationDistance.Value)) continue;
                    if (!kingdom.IsWithinIntactWalls(targetX)) continue;
                    bool movingToGoal = mover.movingToGoal;
                    float existingGoalX = movingToGoal ? mover.GetGoal().x : float.NaN;
                    if (WorkerIntegrationRules.IsAlreadyMovingToward(movingToGoal, existingGoalX,
                        targetX, Math.Max(1f, Plugin.WorkerMinimumRelocationDistance.Value * 0.5f)))
                    { alreadyMovingToTarget++; continue; }
                    if (!WorkerIntegrationRules.TrySelectMoverSpeed(mover.Speed, mover.goalSpeed, out float speed))
                    { invalidSpeed++; continue; }

                    // Native signature is SetGoalNoHaglet(goalX, speed). The old code
                    // accidentally passed world Y as movement speed.
                    mover.SetGoalNoHaglet(targetX, speed);
                    int workerId = worker.GetInstanceID();
                    IntPtr workerPointer = NativeObjectIdentity.Get(worker);
                    if (workerId != 0 && workerPointer != IntPtr.Zero)
                        PendingMovements[workerId] = new PendingMovement
                        { WorkerPointer = workerPointer, TargetSector = target, TargetX = targetX, AssignedAt = Time.unscaledTime };
                    if (current >= 0) _sectorCounts[current]--;
                    _sectorCounts[target]++;
                    if (cliffPriority && currentSide != targetSide)
                    {
                        if (targetSide == cliffSide) cliffWorkers++;
                        else if (currentSide == cliffSide) cliffWorkers--;
                    }
                    ordersIssued++;
                }

                if (Plugin.LogSource != null &&
                    (_lastLoggedSectorCount != Sectors.Count ||
                     _lastLoggedEligibleWorkerCount != EligibleWorkers.Count ||
                     _lastLoggedOrderCount != ordersIssued ||
                     _lastLoggedActiveWorkerCount != activeWorkers ||
                     _lastLoggedMovingCount != moving ||
                     _lastLoggedArrivalCount != arrived ||
                     _lastLoggedCancelledCount != cancelled))
                {
                    _lastLoggedSectorCount = Sectors.Count;
                    _lastLoggedEligibleWorkerCount = EligibleWorkers.Count;
                    _lastLoggedOrderCount = ordersIssued;
                    _lastLoggedActiveWorkerCount = activeWorkers;
                    _lastLoggedMovingCount = moving;
                    _lastLoggedArrivalCount = arrived;
                    _lastLoggedCancelledCount = cancelled;
                    Plugin.LogSource.LogInfo("Geographic worker planner refreshed: sectors=" + Sectors.Count +
                        " activeWorkers=" + activeWorkers + " eligibleIdleWorkers=" + EligibleWorkers.Count +
                        " ordersIssued=" + ordersIssued + " alreadyMovingToTarget=" + alreadyMovingToTarget +
                        " pendingMoving=" + moving + " arrivedSincePreviousPlan=" + arrived +
                        " cancelledOrInterrupted=" + cancelled + " invalidMoverSpeed=" + invalidSpeed + ".");
                }
            }
            catch (Exception ex) { ReportFailure("native worker planning threw " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                EligibleWorkers.Clear();
                CurrentSectors.Clear();
            }
            }
        }

        internal static void Reset()
        {
            _inactiveStateReset = true;
            _nextPlan = 0f;
            _kingdomId = 0;
            _island = -1;
            ResetLoggedSummary();
            Sectors.Clear();
            BoundaryScratch.Clear();
            EligibleWorkers.Clear();
            CurrentSectors.Clear();
            SectorSideSigns.Clear();
            ActiveWorkerIds.Clear();
            PendingMovements.Clear();
            PendingRemoval.Clear();
            _lastPortalPriorityState = null;
            if (_sectorCounts.Length != 0) Array.Clear(_sectorCounts, 0, _sectorCounts.Length);
            ClearNativeSnapshots();
        }

        private static void ResetLoggedSummary()
        {
            _lastLoggedSectorCount = -1;
            _lastLoggedEligibleWorkerCount = -1;
            _lastLoggedOrderCount = -1;
            _lastLoggedActiveWorkerCount = -1;
            _lastLoggedMovingCount = -1;
            _lastLoggedArrivalCount = -1;
            _lastLoggedCancelledCount = -1;
        }

        private static void ResetForInactiveState()
        {
            if (_inactiveStateReset) return;
            Reset();
        }

        private static void EnsureWorkerSnapshot(int count)
        {
            if (_workerSnapshot != null && _workerSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _workerSnapshot == null ? 0 : _workerSnapshot.Length * 2);
            _workerSnapshot = new Il2CppReferenceArray<Worker>(Math.Max(count, capacity));
            _workerSnapshotCount = 0;
        }

        private static void EnsureWallSnapshot(int count)
        {
            if (_wallSnapshot != null && _wallSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _wallSnapshot == null ? 0 : _wallSnapshot.Length * 2);
            _wallSnapshot = new Il2CppReferenceArray<Wall>(Math.Max(count, capacity));
            _wallSnapshotCount = 0;
        }

        private static void ClearWorkerSnapshotTail(int count)
        {
            for (int i = count; i < _workerSnapshotCount; i++) _workerSnapshot[i] = null;
            _workerSnapshotCount = count;
        }

        private static void ClearWallSnapshotTail(int count)
        {
            for (int i = count; i < _wallSnapshotCount; i++) _wallSnapshot[i] = null;
            _wallSnapshotCount = count;
        }

        private static void ClearNativeSnapshots()
        {
            _workerSnapshot = null;
            _wallSnapshot = null;
            _workerSnapshotCount = 0;
            _wallSnapshotCount = 0;
        }

        private static bool TryBuildSectors(Kingdom kingdom, List<Sector> result, out string failure)
        {
            result.Clear();
            failure = "no safe wall interval was produced";
            try
            {
                var walls = kingdom.Walls;
                if (walls == null)
                { failure = "native Kingdom.Walls is unavailable"; return false; }
                float kingdomCenter = kingdom.CampfireWorldPosition;
                if (float.IsNaN(kingdomCenter) || float.IsInfinity(kingdomCenter))
                { failure = "native kingdom center is unavailable"; return false; }
                int wallCount = walls.Count;
                if (wallCount < 2)
                { failure = "fewer than two native wall entries (count=" + wallCount + ")"; return false; }
                BoundaryScratch.Clear();
                EnsureWallSnapshot(wallCount);
                walls.CopyTo(_wallSnapshot, 0);
                ClearWallSnapshotTail(wallCount);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.SmartWorkersGeographic, wallCount);
                int activeFiniteWallCount = 0;
                for (int i = 0; i < wallCount; i++)
                {
                    Wall wall = _wallSnapshot[i];
                    if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy) continue;
                    float x = wall.transform.position.x;
                    if (float.IsNaN(x) || float.IsInfinity(x)) continue;
                    activeFiniteWallCount++;
                    Boundary boundary = FindOrAddBoundary(x);
                    boundary.Intact |= wall.isIntact;
                }
                BoundaryScratch.Sort((a, b) => a.X.CompareTo(b.X));
                float margin = Plugin.WorkerWallSafetyMargin.Value;
                float minLength = Plugin.WorkerMinimumSectorLength.Value;
                int intactBoundaryCount = 0;
                for (int i = 0; i < BoundaryScratch.Count; i++)
                    if (BoundaryScratch[i].Intact) intactBoundaryCount++;
                int intactAdjacentPairs = 0, tooNarrowPairs = 0, invalidGeometryPairs = 0, containmentRejectedPairs = 0;
                for (int i = 0; i + 1 < BoundaryScratch.Count; i++)
                {
                    Boundary left = BoundaryScratch[i], right = BoundaryScratch[i + 1];
                    if (!left.Intact || !right.Intact) continue;
                    intactAdjacentPairs++;
                    if (!WorkerIntegrationRules.TryCreateSafeSectorInterval(left.X, left.Intact,
                        right.X, right.Intact, margin, minLength, out float safeLeft, out float safeRight,
                        out WorkerSectorRejection rejection))
                    {
                        if (rejection == WorkerSectorRejection.TooShort) tooNarrowPairs++;
                        else invalidGeometryPairs++;
                        continue;
                    }
                    float sample = safeLeft + (safeRight - safeLeft) * 0.5f;
                    if (!kingdom.IsWithinIntactWalls(sample))
                    { containmentRejectedPairs++; continue; }
                    int sectorIndex = result.Count;
                    Sector sector;
                    if (sectorIndex < SectorPool.Count) sector = SectorPool[sectorIndex];
                    else { sector = new Sector(); SectorPool.Add(sector); }
                    sector.Left = safeLeft;
                    sector.Right = safeRight;
                    sector.SideSign = sample > kingdomCenter ? 1 : sample < kingdomCenter ? -1 : 0;
                    result.Add(sector);
                }
                if (result.Count > 0)
                {
                    EnsureSectorSideSnapshot();
                    return true;
                }
                failure = "no safe interval; nativeWalls=" + wallCount + ", activeFiniteWalls=" + activeFiniteWallCount +
                    ", uniqueBoundaries=" + BoundaryScratch.Count + ", intactBoundaries=" + intactBoundaryCount +
                    ", intactAdjacentPairs=" + intactAdjacentPairs + ", tooNarrow=" + tooNarrowPairs +
                    ", invalidGeometry=" + invalidGeometryPairs + ", outsideKingdomProtection=" + containmentRejectedPairs;
                return false;
            }
            catch (Exception ex)
            {
                result.Clear();
                failure = "native wall geometry read failed (" + ex.GetType().Name + ")";
                return false;
            }
        }

        private static Boundary FindOrAddBoundary(float x)
        {
            for (int i = 0; i < BoundaryScratch.Count; i++)
                if (Mathf.Approximately(BoundaryScratch[i].X, x)) return BoundaryScratch[i];

            int index = BoundaryScratch.Count;
            Boundary boundary;
            if (index < BoundaryPool.Count) boundary = BoundaryPool[index];
            else { boundary = new Boundary(); BoundaryPool.Add(boundary); }
            boundary.X = x;
            boundary.Intact = false;
            BoundaryScratch.Add(boundary);
            return boundary;
        }

        private static bool IsActive(Worker worker)
        {
            try
            {
                return worker != null && worker.gameObject != null && worker.gameObject.activeInHierarchy &&
                    worker.isActiveAndEnabled && !GameAccess.Invoke<bool>(worker, "IsGrabbed") && !GameAccess.Invoke<bool>(worker, "IsInert");
            }
            catch { return false; }
        }

        private static bool IsEligible(Worker worker)
        {
            try
            {
                return worker != null && GameAccess.Read<Workable>(worker, "_currentWork") == null && GameAccess.Read<Workable>(worker, "_queuedWork") == null &&
                    GameAccess.Read<Droppable>(worker, "_targetTool") == null &&
                    GameAccess.Read<Formation>(worker, "currentFormation") == null && worker.IsAvailable();
            }
            catch { return false; }
        }

        private static int FindSector(float x, List<Sector> sectors)
        {
            for (int i = 0; i < sectors.Count; i++)
                if (x >= sectors[i].Left && x <= sectors[i].Right) return i;
            return -1;
        }

        private static void EnsureSectorSideSnapshot()
        {
            SectorSideSigns.Clear();
            for (int i = 0; i < Sectors.Count; i++) SectorSideSigns.Add(Sectors[i].SideSign);
        }

        private static bool TryResolveCliffPriority(Kingdom kingdom, out int dockSide,
            out int cliffSide, out string state)
        {
            dockSide = 0;
            cliffSide = 0;
            state = "portal registry unavailable";
            try
            {
                var portals = kingdom == null ? null : kingdom.AllPortals;
                if (portals == null) return false;
                float center = kingdom.CampfireWorldPosition;
                if (float.IsNaN(center) || float.IsInfinity(center))
                { state = "kingdom center unavailable"; return false; }

                bool sawDock = false;
                bool dockPortalsDestroyed = true;
                bool cliffThreatActive = false;
                bool cliffSideConflict = false;
                bool portalDataIncomplete = false;
                bool leftSpawnCapable = false;
                bool rightSpawnCapable = false;
                bool leftUndestroyedPortal = false;
                bool rightUndestroyedPortal = false;
                foreach (Portal portal in portals)
                {
                    if (portal == null || portal.gameObject == null)
                    { portalDataIncomplete = true; continue; }
                    float x = portal.transform.position.x;
                    if (float.IsNaN(x) || float.IsInfinity(x) || x == center)
                    { portalDataIncomplete = true; continue; }

                    int side = x > center ? 1 : -1;
                    Portal.Type type = portal.type;
                    Portal.State portalState = portal.state;
                    bool canSpawn = portal.canSpawnWave;
                    if (canSpawn)
                    {
                        if (side > 0) rightSpawnCapable = true;
                        else leftSpawnCapable = true;
                    }
                    if (portalState != Portal.State.Destroyed)
                    {
                        if (side > 0) rightUndestroyedPortal = true;
                        else leftUndestroyedPortal = true;
                    }
                    if (type == Portal.Type.Dock)
                    {
                        if (sawDock && dockSide != side) { portalDataIncomplete = true; continue; }
                        sawDock = true;
                        dockSide = side;
                        if (portalState != Portal.State.Destroyed || canSpawn) dockPortalsDestroyed = false;
                    }
                    else if (type == Portal.Type.Cliff && canSpawn)
                    {
                        if (cliffThreatActive && cliffSide != side) cliffSideConflict = true;
                        cliffThreatActive = true;
                        cliffSide = side;
                    }
                }

                if (portalDataIncomplete || cliffSideConflict || !sawDock)
                {
                    state = portalDataIncomplete ? "native portal registry contained unresolved geometry" :
                        cliffSideConflict ? "multiple Cliff portals disagree on side" : "Dock portal side is not known";
                    return false;
                }
                bool dockSideUnsafe = dockSide > 0
                    ? rightSpawnCapable || rightUndestroyedPortal
                    : leftSpawnCapable || leftUndestroyedPortal;
                bool active = WorkerIntegrationRules.ShouldPrioritizeCliffWorkers(dockSide,
                    dockPortalsDestroyed, dockSideUnsafe, cliffThreatActive, cliffSide);
                state = active
                    ? "all registered portals on Dock side are Destroyed and a Cliff portal can spawn waves"
                    : "Dock side contains a non-destroyed portal or Cliff threat is inactive";
                return active;
            }
            catch (Exception ex)
            {
                state = "native portal state read failed (" + ex.GetType().Name + ")";
                return false;
            }
        }

        private static void ReportPortalPriorityState(bool active, int dockSide, int cliffSide, string state)
        {
            if (Plugin.LogSource == null) return;
            string key = (active ? "active:" : "inactive:") + dockSide + ":" + cliffSide + ":" + state;
            if (string.Equals(key, _lastPortalPriorityState, StringComparison.Ordinal)) return;
            _lastPortalPriorityState = key;
            Plugin.LogSource.LogInfo("SmartWorkers port-to-Cliff priority " + (active ? "enabled" : "not applied") +
                "; dockSide=" + SideName(dockSide) + "; cliffSide=" + SideName(cliffSide) + "; reason=" + state + ".");
        }

        private static string SideName(int side)
        { return side > 0 ? "Right" : side < 0 ? "Left" : "unknown"; }

        private static void ReportFailure(string reason)
        {
            if (Time.unscaledTime < _nextErrorLog) return;
            _nextErrorLog = Time.unscaledTime + 30f;
            Plugin.LogSource?.LogWarning("Geographic worker planner withheld: " + reason + ".");
        }
    }
}

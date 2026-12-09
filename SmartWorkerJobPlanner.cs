using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class SmartWorkerJobPlanner
    {
        private struct Candidate
        {
            internal Workable Work;
            internal int InstanceId;
            internal SmartWorkCandidate Rule;
        }

        private struct RepairMonitor
        {
            internal Wall Wall;
            internal IntPtr Pointer;
            internal int InitialHitPoints;
            internal int InitialMaximumHitPoints;
            internal int LastHitPoints;
            internal int LastMaximumHitPoints;
        }

        private static readonly List<Candidate> Candidates = new List<Candidate>();
        private static readonly List<SmartWorkCandidate> RuleCandidates = new List<SmartWorkCandidate>();
        private static readonly Dictionary<int, RepairMonitor> RepairMonitors = new Dictionary<int, RepairMonitor>();
        private static readonly List<int> RepairMonitorRemovals = new List<int>(8);
        private static readonly List<KeyValuePair<int, RepairMonitor>> RepairMonitorUpdates = new List<KeyValuePair<int, RepairMonitor>>(8);
        private static Il2CppReferenceArray<Worker> _workerSnapshot;
        private static Il2CppReferenceArray<Workable> _workSnapshot;
        private static int _workerSnapshotCount;
        private static int _workSnapshotCount;
        private static bool _legacyWarningLogged;
        private static bool _suspendedForScene;
        private static float _nextPlan;
        private static int _kingdomId;
        private static int _island = -1;
        private static int _pendingWorkerId;
        private static int _pendingWorkId;
        private static Wall _pendingRepairWall;
        private static float _pendingSince;
        private static string _lastDiagnostic;

        internal static void Tick(Kingdom kingdom, Game game)
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.SmartWorkersDispatcher))
            {
                if (!Plugin.DiagnosticsRunSmartWorkersDispatch || Plugin.EnableSmartWorkerJobDispatch == null || !Plugin.EnableSmartWorkerJobDispatch.Value)
                    return;
                try
                {
                    if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 ||
                        Menu.IsMenuShown || Time.timeScale <= 0f || !kingdom.isDaytime || Managers.IsP2Active ||
                        !NetworkBigBoss.HasWorldAuth)
                        return;

                    int kingdomId = kingdom.GetInstanceID();
                    int island = game.currentLand;
                    if (kingdomId == 0) return;
                    if (_kingdomId != kingdomId || _island != island)
                    {
                        Reset();
                        _kingdomId = kingdomId;
                        _island = island;
                    }
                    if (Time.unscaledTime < _nextPlan) return;
                    float interval = Mathf.Clamp(Plugin.SmartWorkerJobInterval.Value, 3f, 30f);
                    _nextPlan = Time.unscaledTime + interval;
                    SampleRepairMonitors();
                    if (_suspendedForScene) return;

                    if (LegacyModSettings.IsAssemblyLoaded("KTC.SmartWorkers"))
                    {
                        if (!_legacyWarningLogged)
                        {
                            Plugin.LogSource?.LogInfo("Commanded native Workable dispatch is suppressed while KTC.SmartWorkers is loaded.");
                            _legacyWarningLogged = true;
                        }
                        return;
                    }

                    // Read the native collection once. This single walk both reconciles any
                    // pending assignment and determines whether dispatch work is possible.
                    if (!ReconcilePendingAndCheckAvailability(kingdom, out bool hasAvailableWorker)) return;
                    if (!hasAvailableWorker)
                    {
                        _nextPlan = Time.unscaledTime + SmartOverhaulRules.WorkerNoCandidateBackoff(interval);
                        return;
                    }
                    if (!BuildCandidates(kingdom) || Candidates.Count == 0)
                    {
                        _nextPlan = Time.unscaledTime + SmartOverhaulRules.WorkerNoCandidateBackoff(interval);
                        return;
                    }
                    DispatchOneNearestJob(kingdom);
                }
                catch (Exception ex)
                {
                    Suspend("native job planning threw " + ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    Candidates.Clear();
                    RuleCandidates.Clear();
                }
            }
        }

        internal static void Reset()
        {
            Candidates.Clear();
            RuleCandidates.Clear();
            _workerSnapshot = null;
            _workSnapshot = null;
            _workerSnapshotCount = 0;
            _workSnapshotCount = 0;
            _nextPlan = 0f;
            _kingdomId = 0;
            _island = -1;
            _pendingWorkerId = 0;
            _pendingWorkId = 0;
            _pendingRepairWall = null;
            _pendingSince = 0f;
            RepairMonitors.Clear();
            RepairMonitorRemovals.Clear();
            RepairMonitorUpdates.Clear();
            _lastDiagnostic = null;
            _suspendedForScene = false;
        }

        private static bool ReconcilePendingAndCheckAvailability(Kingdom kingdom, out bool hasAvailableWorker)
        {
            hasAvailableWorker = false;
            try
            {
                var nativeWorkers = kingdom.Workers;
                if (nativeWorkers == null) return false;
                int workerCount = nativeWorkers.Count;
                EnsureWorkerSnapshot(workerCount);
                nativeWorkers.CopyTo(_workerSnapshot, 0);
                ClearWorkerSnapshotTail(workerCount);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.SmartWorkersDispatcher, workerCount);
                Worker pendingWorker = null;
                int pendingWorkerId = _pendingWorkerId;
                for (int i = 0; i < workerCount; i++)
                {
                    Worker worker = _workerSnapshot[i];
                    if (pendingWorkerId != 0 && worker != null && worker.GetInstanceID() == pendingWorkerId)
                        pendingWorker = worker;
                    if (!hasAvailableWorker && worker != null && worker.gameObject != null && worker.gameObject.activeInHierarchy &&
                        GameAccess.Read<Workable>(worker, "_currentWork") == null && GameAccess.Read<Workable>(worker, "_queuedWork") == null && worker.IsAvailable())
                        hasAvailableWorker = true;
                    if (pendingWorkerId == 0 && hasAvailableWorker) break;
                }

                // Resolve an outstanding native assignment before deciding that there are
                // no idle workers. A queued job can make IsAvailable false while confirmation
                // still needs reconciliation.
                if (pendingWorkerId == 0) return true;
                if (pendingWorker == null)
                {
                    _pendingWorkerId = _pendingWorkId = 0;
                    _pendingRepairWall = null;
                    return true;
                }

                Workable current = GameAccess.Read<Workable>(pendingWorker, "_currentWork");
                Workable queued = GameAccess.Read<Workable>(pendingWorker, "_queuedWork");
                if ((current != null && current.GetInstanceID() == _pendingWorkId) ||
                    (queued != null && queued.GetInstanceID() == _pendingWorkId))
                {
                    ConfirmPendingAssignment(queued != null && current == null ? "queued" : "current");
                    return true;
                }
                if (current != null || queued != null)
                {
                    Plugin.LogSource?.LogInfo("SmartWorkers assignment was superseded by native work; worker=" + _pendingWorkerId +
                        ", requestedWork=" + _pendingWorkId + ", currentWork=" + (current == null ? "none" : current.GetInstanceID().ToString()) +
                        ", queuedWork=" + (queued == null ? "none" : queued.GetInstanceID().ToString()) + ".");
                    _pendingWorkerId = _pendingWorkId = 0;
                    _pendingRepairWall = null;
                    return true;
                }
                if (Time.unscaledTime - _pendingSince < 12f) return false;
                Suspend("Worker.AssignJob exposed neither the requested current nor queued Workable within 12 seconds; no retry was issued.");
                _pendingWorkerId = _pendingWorkId = 0;
                _pendingRepairWall = null;
                return false;
            }
            catch (Exception ex)
            {
                Suspend("native worker list could not be read or assignment state could not be reconciled: " + ex.GetType().Name);
                return false;
            }
        }

        private static bool BuildCandidates(Kingdom kingdom)
        {
            var nativeWorks = kingdom.GetTotalWork();
            if (nativeWorks == null) return false;
            int workCount = nativeWorks.Count;
            EnsureWorkSnapshot(workCount);
            nativeWorks.CopyTo(_workSnapshot, 0);
            ClearWorkSnapshotTail(workCount);
            RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.SmartWorkersDispatcher, workCount);
            for (int i = 0; i < workCount; i++)
            {
                Workable work = _workSnapshot[i];
                if (work == null || work.gameObject == null || !work.gameObject.activeInHierarchy) continue;
                bool repair = work is Wall;
                if (!repair && !(work is WorkableBuilding)) continue;
                if (!work.JobAvailable()) continue;

                int capacity = work.GetMaxActors();
                var actors = work.CurrentActors;
                int assigned = actors == null ? 0 : actors.Count;
                if (capacity <= assigned || capacity <= 0) continue;
                float damageRatio = 0f;
                if (repair)
                {
                    Wall wall = (Wall)work;
                    Damageable damageable = GameAccess.Read<Damageable>(wall, "_damageable");
                    int maximum = GameAccess.Invoke<int>(wall, "GetTotalMaxHitPoints");
                    if (damageable == null || maximum <= 0) continue;
                    damageRatio = 1f - SmartOverhaulRules.Clamp01((float)damageable.hitPoints / maximum);
                }

                var candidate = new Candidate
                {
                    Work = work,
                    InstanceId = work.GetInstanceID(),
                    Rule = new SmartWorkCandidate
                    {
                        Kind = repair ? SmartWorkKind.WallRepair : SmartWorkKind.Construction,
                        X = work.transform.position.x,
                        DamageRatio = damageRatio,
                        Assigned = assigned,
                        Capacity = capacity,
                        Available = true
                    }
                };
                if (candidate.InstanceId == 0) continue;
                Candidates.Add(candidate);
                RuleCandidates.Add(candidate.Rule);
            }
            return true;
        }

        private static void DispatchOneNearestJob(Kingdom kingdom)
        {
            if (Candidates.Count == 0) return;
            if (kingdom == null || _workerSnapshot == null) return;
            int workerCount = _workerSnapshotCount;
            int selectedWorker = -1, selectedWork = -1;
            bool selectedRepair = false;
            float selectedDamage = -1f, selectedOccupancy = float.PositiveInfinity, selectedDistance = float.PositiveInfinity;
            float maxDistance = Mathf.Clamp(Plugin.SmartWorkerMaximumAssignmentDistance.Value, 4f, 80f);

            for (int i = 0; i < workerCount; i++)
            {
                Worker worker = _workerSnapshot[i];
                if (worker == null || worker.gameObject == null || !worker.gameObject.activeInHierarchy ||
                    !worker.IsAvailable() || GameAccess.Read<Workable>(worker, "_currentWork") != null || GameAccess.Read<Workable>(worker, "_queuedWork") != null) continue;
                float workerX = worker.transform.position.x;
                if (!SmartOverhaulRules.TryChooseWork(RuleCandidates, workerX, maxDistance, out int workIndex)) continue;
                SmartWorkCandidate rule = RuleCandidates[workIndex];
                float distance = Mathf.Abs(rule.X - workerX);
                bool repair = rule.Kind == SmartWorkKind.WallRepair;
                float occupancy = rule.Capacity <= 0 ? 1f : (float)Math.Max(0, rule.Assigned) / rule.Capacity;
                if (selectedWorker < 0 ||
                    (repair && !selectedRepair) ||
                    (repair == selectedRepair && repair && rule.DamageRatio > selectedDamage) ||
                    (repair == selectedRepair && (!repair || rule.DamageRatio == selectedDamage) && occupancy < selectedOccupancy) ||
                    (repair == selectedRepair && (!repair || rule.DamageRatio == selectedDamage) && occupancy == selectedOccupancy && distance < selectedDistance))
                {
                    selectedWorker = i;
                    selectedWork = workIndex;
                    selectedRepair = repair;
                    selectedDamage = rule.DamageRatio;
                    selectedOccupancy = occupancy;
                    selectedDistance = distance;
                }
            }

            if (selectedWorker < 0 || selectedWork < 0) return;
            if (selectedWorker < 0 || selectedWorker >= workerCount) return;
            Worker chosenWorker = _workerSnapshot[selectedWorker];
            Candidate chosenWork = Candidates[selectedWork];
            if (chosenWorker == null || chosenWork.Work == null || !chosenWork.Work.JobAvailable() ||
                chosenWork.Work.CurrentActors == null || chosenWork.Work.CurrentActors.Count >= chosenWork.Rule.Capacity ||
                !chosenWorker.IsAvailable() || GameAccess.Read<Workable>(chosenWorker, "_currentWork") != null || GameAccess.Read<Workable>(chosenWorker, "_queuedWork") != null) return;

            // One assignment is issued per interval and is not retried until the native Worker state confirms it.
            _pendingWorkerId = chosenWorker.GetInstanceID();
            _pendingWorkId = chosenWork.InstanceId;
            _pendingRepairWall = chosenWork.Work as Wall;
            _pendingSince = Time.unscaledTime;
            try
            {
                chosenWorker.AssignJob(chosenWork.Work);
                string kind = chosenWork.Rule.Kind == SmartWorkKind.WallRepair ? "wall repair" : "player-commanded construction";
                _lastDiagnostic = "worker=" + _pendingWorkerId + ",work=" + _pendingWorkId + ",kind=" + kind;
            }
            catch (Exception ex)
            {
                _pendingWorkerId = _pendingWorkId = 0;
                _pendingRepairWall = null;
                Suspend("Worker.AssignJob failed: " + ex.GetType().Name + ": " + ex.Message);
                return;
            }

            Workable current = GameAccess.Read<Workable>(chosenWorker, "_currentWork");
            Workable queued = GameAccess.Read<Workable>(chosenWorker, "_queuedWork");
            if ((current != null && current.GetInstanceID() == chosenWork.InstanceId) ||
                (queued != null && queued.GetInstanceID() == chosenWork.InstanceId))
                ConfirmPendingAssignment(queued != null && current == null ? "queued" : "current");
            else
            {
                string kind = chosenWork.Rule.Kind == SmartWorkKind.WallRepair ? "wall repair" : "player-commanded construction";
                Plugin.LogSource?.LogInfo("SmartWorkers issued one native " + kind + " assignment; awaiting Worker state confirmation (" + _lastDiagnostic + ").");
            }
        }

        private static void ConfirmPendingAssignment(string state)
        {
            Wall wall = _pendingRepairWall;
            Plugin.LogSource?.LogInfo("SmartWorkers native assignment confirmed: worker=" + _pendingWorkerId +
                ", work=" + _pendingWorkId + ", state=" + state + (wall != null ? ", kind=wall repair assigned" : ", kind=construction") + ".");
            if (wall != null) StartRepairMonitor(wall);
            _pendingWorkerId = _pendingWorkId = 0;
            _pendingRepairWall = null;
        }

        private static void StartRepairMonitor(Wall wall)
        {
            try
            {
                if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy || !wall.isIntact) return;
                Damageable damageable = GameAccess.Read<Damageable>(wall, "_damageable");
                if (damageable == null) return;
                int current = damageable.hitPoints;
                int maximum = GameAccess.Invoke<int>(wall, "GetTotalMaxHitPoints");
                int wallId = wall.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(wall);
                if (wallId == 0 || pointer == IntPtr.Zero || current < 0 || maximum <= 0 || current > maximum)
                {
                    Plugin.LogSource?.LogWarning("SmartWorkers repair assignment confirmed, but wall HP monitoring is unavailable: wall=" + wallId + "; current=" + current + "; max=" + maximum + ".");
                    return;
                }
                RepairMonitors[wallId] = new RepairMonitor
                {
                    Wall = wall,
                    Pointer = pointer,
                    InitialHitPoints = current,
                    InitialMaximumHitPoints = maximum,
                    LastHitPoints = current,
                    LastMaximumHitPoints = maximum
                };
                Plugin.LogSource?.LogInfo("SmartWorkers wall repair monitor started: wall=" + wallId +
                    "; HP before=" + current + "/" + maximum + "; waiting for native HP growth/completion.");
            }
            catch (Exception ex)
            { Plugin.LogSource?.LogWarning("SmartWorkers could not start wall repair monitoring: " + ex.GetType().Name + "."); }
        }

        private static void SampleRepairMonitors()
        {
            if (RepairMonitors.Count == 0) return;
            RepairMonitorRemovals.Clear();
            RepairMonitorUpdates.Clear();
            foreach (KeyValuePair<int, RepairMonitor> pair in RepairMonitors)
            {
                RepairMonitor monitor = pair.Value;
                Wall wall = monitor.Wall;
                try
                {
                    if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy ||
                        NativeObjectIdentity.Get(wall) != monitor.Pointer || !wall.isIntact)
                    {
                        Plugin.LogSource?.LogInfo("SmartWorkers wall repair monitor ended: wall=" + pair.Key + "; reason=destroyed, replaced, or inactive.");
                        RepairMonitorRemovals.Add(pair.Key);
                        continue;
                    }
                    Damageable damageable = GameAccess.Read<Damageable>(wall, "_damageable");
                    if (damageable == null)
                    {
                        Plugin.LogSource?.LogWarning("SmartWorkers wall repair monitor ended: wall=" + pair.Key + "; reason=Damageable unavailable.");
                        RepairMonitorRemovals.Add(pair.Key);
                        continue;
                    }
                    int current = damageable.hitPoints;
                    int maximum = GameAccess.Invoke<int>(wall, "GetTotalMaxHitPoints");
                    WallHealthChange change = WallIntegrityRules.CompareHealth(
                        monitor.LastHitPoints, monitor.LastMaximumHitPoints, current, maximum);
                    if (change == WallHealthChange.Invalid)
                    {
                        Plugin.LogSource?.LogWarning("SmartWorkers wall repair monitor ended: wall=" + pair.Key + "; reason=invalid HP pair current=" + current + ", max=" + maximum + ".");
                        RepairMonitorRemovals.Add(pair.Key);
                        continue;
                    }
                    if (change == WallHealthChange.MaximumChanged)
                    {
                        Plugin.LogSource?.LogInfo("SmartWorkers wall repair monitor refreshed: wall=" + pair.Key + "; effective maximum changed; current=" + current + ", max=" + maximum + ".");
                        if (!wall.JobAvailable())
                        {
                            Plugin.LogSource?.LogInfo("SmartWorkers wall repair monitoring ended after the native job became unavailable during a capacity change; repair completion is unverified.");
                            RepairMonitorRemovals.Add(pair.Key);
                            continue;
                        }
                        monitor.LastHitPoints = current;
                        monitor.LastMaximumHitPoints = maximum;
                        RepairMonitorUpdates.Add(new KeyValuePair<int, RepairMonitor>(pair.Key, monitor));
                        continue;
                    }
                    if (change == WallHealthChange.Increased)
                    {
                        bool complete = current == maximum || !wall.JobAvailable();
                        Plugin.LogSource?.LogInfo("SmartWorkers wall repair observed: wall=" + pair.Key +
                            "; HP before=" + monitor.LastHitPoints + "/" + monitor.LastMaximumHitPoints +
                            "; after=" + current + "/" + maximum + "; HP cause may include concurrent native effects.");
                        if (complete)
                            Plugin.LogSource?.LogInfo("SmartWorkers wall repair complete: wall=" + pair.Key +
                                "; nativeJobComplete=true; assignment baseline=" + monitor.InitialHitPoints + "/" +
                                monitor.InitialMaximumHitPoints + "; current=" + current + "/" + maximum + ".");
                        monitor.LastHitPoints = current;
                        monitor.LastMaximumHitPoints = maximum;
                        if (complete) RepairMonitorRemovals.Add(pair.Key);
                        else RepairMonitorUpdates.Add(new KeyValuePair<int, RepairMonitor>(pair.Key, monitor));
                        continue;
                    }
                    if (current == maximum)
                    {
                        Plugin.LogSource?.LogInfo("SmartWorkers wall repair complete: wall=" + pair.Key +
                            "; nativeJobComplete=" + !wall.JobAvailable() + "; assignment baseline=" +
                            monitor.InitialHitPoints + "/" + monitor.InitialMaximumHitPoints +
                            "; current=" + current + "/" + maximum + ".");
                        RepairMonitorRemovals.Add(pair.Key);
                        continue;
                    }
                    if (!wall.JobAvailable())
                    {
                        Plugin.LogSource?.LogInfo("SmartWorkers native wall-repair job ended without observed HP growth: wall=" +
                            pair.Key + "; assignment baseline=" + monitor.InitialHitPoints + "/" +
                            monitor.InitialMaximumHitPoints + "; current=" + current + "/" + maximum +
                            "; completion unverified.");
                        RepairMonitorRemovals.Add(pair.Key);
                        continue;
                    }
                    if (change == WallHealthChange.Decreased)
                    {
                        Plugin.LogSource?.LogInfo("SmartWorkers monitored wall lost HP during repair work: wall=" + pair.Key + "; current=" + current + "; max=" + maximum + ".");
                        monitor.LastHitPoints = current;
                        monitor.LastMaximumHitPoints = maximum;
                        RepairMonitorUpdates.Add(new KeyValuePair<int, RepairMonitor>(pair.Key, monitor));
                    }
                }
                catch (Exception ex)
                {
                    Plugin.LogSource?.LogWarning("SmartWorkers wall repair monitor ended: wall=" + pair.Key + "; reason=" + ex.GetType().Name + ".");
                    RepairMonitorRemovals.Add(pair.Key);
                }
            }
            for (int i = 0; i < RepairMonitorUpdates.Count; i++)
            {
                KeyValuePair<int, RepairMonitor> update = RepairMonitorUpdates[i];
                RepairMonitors[update.Key] = update.Value;
            }
            for (int i = 0; i < RepairMonitorRemovals.Count; i++) RepairMonitors.Remove(RepairMonitorRemovals[i]);
            RepairMonitorUpdates.Clear();
            RepairMonitorRemovals.Clear();
        }

        private static void Suspend(string reason)
        {
            if (_suspendedForScene) return;
            _suspendedForScene = true;
            Plugin.LogSource?.LogWarning("SmartWorkers commanded-job dispatcher suspended for this island: " + reason);
        }

        private static void EnsureWorkerSnapshot(int count)
        {
            if (_workerSnapshot != null && _workerSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _workerSnapshot == null ? 0 : _workerSnapshot.Length * 2);
            _workerSnapshot = new Il2CppReferenceArray<Worker>(Math.Max(count, capacity));
            _workerSnapshotCount = 0;
        }

        private static void EnsureWorkSnapshot(int count)
        {
            if (_workSnapshot != null && _workSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _workSnapshot == null ? 0 : _workSnapshot.Length * 2);
            _workSnapshot = new Il2CppReferenceArray<Workable>(Math.Max(count, capacity));
            _workSnapshotCount = 0;
        }

        private static void ClearWorkerSnapshotTail(int count)
        {
            for (int i = count; i < _workerSnapshotCount; i++) _workerSnapshot[i] = null;
            _workerSnapshotCount = count;
        }

        private static void ClearWorkSnapshotTail(int count)
        {
            for (int i = count; i < _workSnapshotCount; i++) _workSnapshot[i] = null;
            _workSnapshotCount = count;
        }
    }
}

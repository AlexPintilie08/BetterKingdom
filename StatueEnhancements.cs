using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class StatueBlessingResolver
    {
        private static CampaignSaveData _cachedCampaign;
        private static float _refreshAt;
        private static readonly Dictionary<Statue.Deity, bool> Active = new Dictionary<Statue.Deity, bool>();
        private static bool _loggedReadFailure;
        private static bool _pendingReconcile;
        private static bool _loggedInitialSnapshot;

        internal static bool IsActive(Statue.Deity deity)
        {
            float now;
            try { now = Time.unscaledTime; }
            catch { return false; }
            if (now >= _refreshAt || _cachedCampaign == null)
                RefreshCurrent(false);
            return Active.TryGetValue(deity, out bool active) && active;
        }

        internal static void RefreshCurrent(bool force)
        {
            try
            {
                CampaignSaveData campaign = CampaignSaveData.current;
                if (campaign == null)
                {
                    bool hadCampaign = _cachedCampaign != null;
                    Clear();
                    if (hadCampaign) _pendingReconcile = true;
                    return;
                }
                float now = Time.unscaledTime;
                if (!force && ReferenceEquals(campaign, _cachedCampaign) && now < _refreshAt) return;
                bool hadCampaignSnapshot = _cachedCampaign != null;
                bool sameCampaign = ReferenceEquals(campaign, _cachedCampaign);
                bool oldArcher = ReadCached(Statue.Deity.Archer);
                bool oldFarmer = ReadCached(Statue.Deity.Farmer);
                bool oldWorker = ReadCached(Statue.Deity.Worker);
                bool oldKnight = ReadCached(Statue.Deity.Knight);
                bool newArcher = IsActivated(campaign, Statue.Deity.Archer);
                bool newFarmer = IsActivated(campaign, Statue.Deity.Farmer);
                bool newWorker = IsActivated(campaign, Statue.Deity.Worker);
                bool newKnight = IsActivated(campaign, Statue.Deity.Knight);
                if (hadCampaignSnapshot && (!sameCampaign || oldArcher != newArcher || oldFarmer != newFarmer ||
                    oldWorker != newWorker || oldKnight != newKnight))
                {
                    _pendingReconcile = true;
                    Plugin.LogSource?.LogInfo("Native statue blessing state changed; active=" + FormatActive(newArcher, newFarmer, newWorker, newKnight) + "; existing unit values will be reconciled.");
                }
                else if (!_loggedInitialSnapshot)
                {
                    _loggedInitialSnapshot = true;
                    _pendingReconcile = true;
                    Plugin.LogSource?.LogInfo("Native statue blessing state read from campaign data; active=" + FormatActive(newArcher, newFarmer, newWorker, newKnight) + ".");
                }
                _cachedCampaign = campaign;
                Active[Statue.Deity.Archer] = newArcher;
                Active[Statue.Deity.Farmer] = newFarmer;
                Active[Statue.Deity.Worker] = newWorker;
                Active[Statue.Deity.Knight] = newKnight;
                _refreshAt = now + 1f;
                _loggedReadFailure = false;
            }
            catch (Exception ex)
            {
                bool hadCampaign = _cachedCampaign != null;
                Clear();
                if (hadCampaign) _pendingReconcile = true;
                if (!_loggedReadFailure)
                {
                    _loggedReadFailure = true;
                    Plugin.LogSource?.LogWarning("Native statue blessing state is unavailable; enhancements remain inactive (" + ex.GetType().Name + ").");
                }
            }
        }

        internal static bool IsActivatedStatus(Statue.DeityStatus status)
        { return status == Statue.DeityStatus.Activated; }

        internal static bool ConsumePendingReconcile()
        {
            bool pending = _pendingReconcile;
            _pendingReconcile = false;
            return pending;
        }

        internal static void MarkDirty()
        {
            // Harmony callbacks only invalidate the snapshot. Native enumeration and
            // unit reconciliation happen later from the regular kingdom tick.
            _refreshAt = 0f;
            _pendingReconcile = true;
        }

        private static bool IsActivated(CampaignSaveData campaign, Statue.Deity deity)
        {
            return StatueEnhancementRules.IsActivated(
                (int)CampaignSaveData.GetDeityStatus(deity, campaign),
                (int)Statue.DeityStatus.Activated);
        }

        private static void Clear()
        {
            _cachedCampaign = null;
            _refreshAt = 0f;
            Active.Clear();
            _loggedInitialSnapshot = false;
        }

        internal static void Reset()
        { Clear(); _loggedReadFailure = false; _pendingReconcile = false; }

        private static bool ReadCached(Statue.Deity deity)
        { return Active.TryGetValue(deity, out bool active) && active; }

        private static string FormatActive(bool archer, bool farmer, bool worker, bool knight)
        { return "Archer=" + archer + ", Farmer=" + farmer + ", Builder=" + worker + ", Knight=" + knight; }
    }

    internal static class StatueEnhancements
    {
        private struct NativeFloatBaseline
        {
            internal float Value;
            internal IntPtr NativePointer;
        }

        private static readonly Dictionary<int, NativeFloatBaseline> FarmerBaselines = new Dictionary<int, NativeFloatBaseline>();
        private static readonly Dictionary<int, NativeFloatBaseline> WorkerWorkBaselines = new Dictionary<int, NativeFloatBaseline>();
        private static bool _loggedReconcileFailure;

        private static bool Enabled
        { get { return Plugin.DiagnosticsRunEnhancedStatues && Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value; } }

        private static bool ArcherEnabled
        { get { return Enabled && Plugin.EnableArcherStatuePrecision != null && Plugin.EnableArcherStatuePrecision.Value; } }

        private static bool FarmerEnabled
        { get { return Enabled && Plugin.EnableFarmerStatueBonus != null && Plugin.EnableFarmerStatueBonus.Value; } }

        private static bool BuilderWallEnabled
        { get { return Enabled && Plugin.EnableBuilderWallBonus != null && Plugin.EnableBuilderWallBonus.Value; } }

        internal static bool AnyEnabled
        { get { return ArcherEnabled || FarmerEnabled || BuilderWallEnabled ||
            (Enabled && Plugin.EnableBuilderRepairSpeed != null && Plugin.EnableBuilderRepairSpeed.Value); } }

        internal static float ArcherPrecision(float fallback)
        {
            if (!ArcherEnabled || !ArmyTuning.StatuePrecisionEnabled) return ArmyIntegrationRules.ClampChance(fallback);
            bool blessed = StatueBlessingResolver.IsActive(Statue.Deity.Archer);
            float configured = blessed ? Plugin.ArcherBlessedPrecision.Value : Plugin.ArcherBasePrecision.Value;
            return StatueEnhancementRules.ClampAccuracy(configured);
        }

        internal static void ApplyFarmer(Farmer farmer)
        {
            if (farmer == null) return;
            try
            {
                int id = farmer.GetInstanceID();
                if (id == 0) return;
                IntPtr pointer = NativeObjectIdentity.Get(farmer);
                bool hasBaseline = FarmerBaselines.TryGetValue(id, out NativeFloatBaseline baseline) &&
                    baseline.NativePointer == pointer;
                if (!FarmerEnabled && !hasBaseline)
                {
                    FarmerBaselines.Remove(id);
                    return;
                }
                if (!hasBaseline)
                {
                    float value = GameAccess.Read<float>(farmer, "_farmTime");
                    if (!FinitePositive(value)) return;
                    baseline = new NativeFloatBaseline { Value = value, NativePointer = pointer };
                    FarmerBaselines[id] = baseline;
                }
                float result = baseline.Value;
                if (FarmerEnabled && StatueBlessingResolver.IsActive(Statue.Deity.Farmer))
                    StatueEnhancementRules.TryApplyWorkTimeBonus(baseline.Value,
                        Plugin.FarmerHarvestTimeMultiplier.Value, out result);
                if (!Mathf.Approximately(GameAccess.Read<float>(farmer, "_farmTime"), result)) GameAccess.Write<float>(farmer, "_farmTime", result);
            }
            catch (Exception ex) { LogOnce("farmer", "Farmer statue enhancement skipped safely: " + ex.GetType().Name + "."); }
        }

        internal static void ForgetFarmer(Farmer farmer)
        {
            try
            {
                if (farmer != null && FarmerBaselines.TryGetValue(farmer.GetInstanceID(), out NativeFloatBaseline baseline) &&
                    baseline.NativePointer == NativeObjectIdentity.Get(farmer)) FarmerBaselines.Remove(farmer.GetInstanceID());
            }
            catch { }
        }

        internal static void ApplyWorker(Worker worker)
        {
            if (worker == null) return;
            try
            {
                int id = worker.GetInstanceID();
                if (id == 0) return;
                IntPtr pointer = NativeObjectIdentity.Get(worker);
                Workable current = GameAccess.Read<Workable>(worker, "_currentWork");
                bool repairBonusEnabled = Enabled && Plugin.EnableBuilderRepairSpeed != null && Plugin.EnableBuilderRepairSpeed.Value;
                bool repairingWall = current is Wall && repairBonusEnabled && StatueBlessingResolver.IsActive(Statue.Deity.Worker);
                bool hasBaseline = WorkerWorkBaselines.TryGetValue(id, out NativeFloatBaseline baseline) &&
                    baseline.NativePointer == pointer;
                if (!hasBaseline)
                {
                    WorkerWorkBaselines.Remove(id);
                    if (!repairingWall) return;
                    float value = worker.workTime;
                    if (!FinitePositive(value)) return;
                    baseline = new NativeFloatBaseline { Value = value, NativePointer = pointer };
                    WorkerWorkBaselines[id] = baseline;
                }
                float result = baseline.Value;
                if (repairingWall)
                    StatueEnhancementRules.TryApplyWorkTimeBonus(baseline.Value,
                        Plugin.BuilderRepairTimeMultiplier.Value, out result);
                if (!Mathf.Approximately(worker.workTime, result)) worker.workTime = result;
                if (!repairingWall) WorkerWorkBaselines.Remove(id);
            }
            catch (Exception ex) { LogOnce("worker", "Worker repair statue enhancement skipped safely: " + ex.GetType().Name + "."); }
        }

        internal static void ForgetWorker(Worker worker)
        {
            try
            {
                if (worker != null && WorkerWorkBaselines.TryGetValue(worker.GetInstanceID(), out NativeFloatBaseline baseline) &&
                    baseline.NativePointer == NativeObjectIdentity.Get(worker)) WorkerWorkBaselines.Remove(worker.GetInstanceID());
            }
            catch { }
        }

        internal static int ApplyBuilderWallBonus(Wall wall, int nativeMaximum)
        {
            if (!BuilderWallEnabled || wall == null || nativeMaximum <= 0 || !StatueBlessingResolver.IsActive(Statue.Deity.Worker))
                return nativeMaximum;
            if (StatueEnhancementRules.TryApplyWallHitPointBonus(nativeMaximum,
                Plugin.BuilderWallHitPointMultiplier.Value, out int result)) return result;
            return nativeMaximum;
        }

        internal static void ReconcileAfterBlessingChange()
        {
            if (!AnyEnabled) return;
            StatueBlessingResolver.MarkDirty();
        }

        internal static void Tick(Kingdom kingdom)
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.EnhancedStatues))
            {
            if (!AnyEnabled || kingdom == null) return;
            StatueBlessingResolver.RefreshCurrent(false);
            if (StatueBlessingResolver.ConsumePendingReconcile()) ReconcileExistingUnits(kingdom);
            }
        }

        private static void ReconcileExistingUnits()
        {
            if (!Managers.InstExists) return;
            try
            {
                Managers managers = Managers.Inst;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                if (kingdom == null) return;
                ReconcileExistingUnits(kingdom);
            }
            catch (Exception ex)
            {
                if (!_loggedReconcileFailure)
                {
                    _loggedReconcileFailure = true;
                    Plugin.LogSource?.LogWarning("Existing unit statue effects could not be reconciled yet: " + ex.GetType().Name + ".");
                }
            }
        }

        private static void ReconcileExistingUnits(Kingdom kingdom)
        {
            if (kingdom == null) return;
            try
            {
                if (ArcherEnabled) ArmyTuning.RefreshArcherPrecision(kingdom);
                if (FarmerEnabled) RefreshFarmers(kingdom);
                if (Enabled && Plugin.EnableBuilderRepairSpeed != null && Plugin.EnableBuilderRepairSpeed.Value)
                    RefreshWorkers(kingdom);
                _loggedReconcileFailure = false;
            }
            catch (Exception ex)
            {
                if (!_loggedReconcileFailure)
                {
                    _loggedReconcileFailure = true;
                    Plugin.LogSource?.LogWarning("Existing unit statue effects could not be reconciled yet: " + ex.GetType().Name + ".");
                }
            }
        }

        internal static void RefreshCampaignState()
        { StatueBlessingResolver.MarkDirty(); }

        internal static void Reset()
        {
            try
            {
                if (Managers.InstExists)
                {
                    Managers managers = Managers.Inst;
                    Kingdom kingdom = managers == null ? null : managers.kingdom;
                    if (kingdom != null)
                    {
                        var farmers = kingdom.Farmers;
                        if (farmers != null)
                        {
                            var array = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Farmer>(farmers.Count);
                            farmers.CopyTo(array, 0);
                            for (int i = 0; i < array.Length; i++)
                            {
                                Farmer farmer = array[i];
                                if (farmer != null && FarmerBaselines.TryGetValue(farmer.GetInstanceID(), out NativeFloatBaseline baseline) &&
                                    baseline.NativePointer == NativeObjectIdentity.Get(farmer)) GameAccess.Write<float>(farmer, "_farmTime", baseline.Value);
                            }
                        }
                        var workers = kingdom.Workers;
                        if (workers != null)
                        {
                            var array = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Worker>(workers.Count);
                            workers.CopyTo(array, 0);
                            for (int i = 0; i < array.Length; i++)
                            {
                                Worker worker = array[i];
                                if (worker != null && WorkerWorkBaselines.TryGetValue(worker.GetInstanceID(), out NativeFloatBaseline baseline) &&
                                    baseline.NativePointer == NativeObjectIdentity.Get(worker)) worker.workTime = baseline.Value;
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Plugin.LogSource?.LogWarning("Statue work tuning could not be fully restored during unload: " + ex.GetType().Name + "."); }
            FarmerBaselines.Clear();
            WorkerWorkBaselines.Clear();
            Logged.Clear();
            StatueBlessingResolver.Reset();
            _loggedReconcileFailure = false;
        }

        private static void RefreshFarmers(Kingdom kingdom)
        {
            var natives = kingdom.Farmers;
            if (natives == null) return;
            var array = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Farmer>(natives.Count);
            natives.CopyTo(array, 0);
            for (int i = 0; i < array.Length; i++) ApplyFarmer(array[i]);
        }

        private static void RefreshWorkers(Kingdom kingdom)
        {
            var natives = kingdom.Workers;
            if (natives == null) return;
            var array = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Worker>(natives.Count);
            natives.CopyTo(array, 0);
            for (int i = 0; i < array.Length; i++) ApplyWorker(array[i]);
        }

        private static bool FinitePositive(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f; }

        private static readonly HashSet<string> Logged = new HashSet<string>(StringComparer.Ordinal);
        private static void LogOnce(string key, string message)
        { if (Logged.Add(key)) Plugin.LogSource?.LogWarning(message); }
    }

    [HarmonyPatch(typeof(CampaignSaveData), nameof(CampaignSaveData.SetDeityStatus),
        typeof(Statue.Deity), typeof(Statue.DeityStatus))]
    internal static class EnhancedStatueStatusPatch
    {
        private static bool Prepare()
        { return StatueEnhancements.AnyEnabled; }

        [HarmonyPostfix]
        private static void Postfix() { StatueEnhancements.ReconcileAfterBlessingChange(); }
    }

    [HarmonyPatch(typeof(Farmer), "Awake")]
    internal static class EnhancedStatueFarmerAwakePatch
    {
        private static bool Prepare()
        { return Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value &&
            Plugin.EnableFarmerStatueBonus != null && Plugin.EnableFarmerStatueBonus.Value; }

        [HarmonyPostfix]
        private static void Postfix(Farmer __instance) { StatueEnhancements.ApplyFarmer(__instance); }
    }

    [HarmonyPatch(typeof(Farmer), "OnDestroy")]
    internal static class EnhancedStatueFarmerDestroyPatch
    {
        private static bool Prepare()
        { return Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value &&
            Plugin.EnableFarmerStatueBonus != null && Plugin.EnableFarmerStatueBonus.Value; }

        [HarmonyPostfix]
        private static void Postfix(Farmer __instance) { StatueEnhancements.ForgetFarmer(__instance); }
    }

    [HarmonyPatch(typeof(Worker), nameof(Worker.SetCurrentWork), typeof(Workable))]
    internal static class EnhancedStatueWorkerWorkPatch
    {
        private static bool Prepare()
        { return Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value &&
            Plugin.EnableBuilderRepairSpeed != null && Plugin.EnableBuilderRepairSpeed.Value; }

        [HarmonyPostfix]
        private static void Postfix(Worker __instance) { StatueEnhancements.ApplyWorker(__instance); }
    }

    [HarmonyPatch(typeof(Worker), "ResetWorkState", typeof(bool))]
    internal static class EnhancedStatueWorkerResetPatch
    {
        private static bool Prepare()
        { return Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value &&
            Plugin.EnableBuilderRepairSpeed != null && Plugin.EnableBuilderRepairSpeed.Value; }

        [HarmonyPostfix]
        private static void Postfix(Worker __instance) { StatueEnhancements.ApplyWorker(__instance); }
    }

    [HarmonyPatch(typeof(Worker), "OnDestroy")]
    internal static class EnhancedStatueWorkerDestroyPatch
    {
        private static bool Prepare()
        { return Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value &&
            Plugin.EnableBuilderRepairSpeed != null && Plugin.EnableBuilderRepairSpeed.Value; }

        [HarmonyPostfix]
        private static void Postfix(Worker __instance) { StatueEnhancements.ForgetWorker(__instance); }
    }

    [HarmonyPatch(typeof(Wall), "GetTotalMaxHitPoints")]
    internal static class EnhancedStatueWallHitPointsPatch
    {
        private static bool Prepare()
        { return Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value &&
            Plugin.EnableBuilderWallBonus != null && Plugin.EnableBuilderWallBonus.Value; }

        [HarmonyPostfix]
        private static void Postfix(Wall __instance, ref int __result)
        { __result = StatueEnhancements.ApplyBuilderWallBonus(__instance, __result); }
    }
}

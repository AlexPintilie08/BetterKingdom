using System;
using System.Collections.Generic;
using HarmonyLib;

namespace BetterKingdom.Collectors
{
    internal static class WorkerTuning
    {
        private struct Baseline { internal float RunSpeed; internal float WorkTime; }
        private static readonly Dictionary<int, Baseline> Baselines = new Dictionary<int, Baseline>();
        private static bool _legacyWarningLogged;

        internal static void Apply(Worker worker)
        {
            if (worker == null || Plugin.EnableWorkerSpeedTuning == null || !Plugin.EnableWorkerSpeedTuning.Value) return;
            if (LegacyModSettings.IsAssemblyLoaded("FasterWorker"))
            {
                if (!_legacyWarningLogged)
                {
                    Plugin.LogSource?.LogInfo("Integrated Worker speed tuning is suppressed while FasterWorker is loaded.");
                    _legacyWarningLogged = true;
                }
                return;
            }

            try
            {
                int id = worker.GetInstanceID();
                if (id == 0) return;
                if (!Baselines.TryGetValue(id, out Baseline baseline))
                {
                    baseline = new Baseline { RunSpeed = worker.runSpeed, WorkTime = worker.workTime };
                    if (baseline.RunSpeed <= 0f || baseline.WorkTime <= 0f) return;
                    Baselines[id] = baseline;
                }

                float runSpeed, workTime;
                if (WorkerIntegrationRules.TryScale(baseline.RunSpeed, Plugin.WorkerRunSpeedMultiplier.Value,
                        0.25f, 4f, out runSpeed)) worker.runSpeed = runSpeed;
                if (WorkerIntegrationRules.TryScale(baseline.WorkTime, Plugin.WorkerWorkTimeMultiplier.Value,
                        0.1f, 2f, out workTime)) worker.workTime = workTime;
            }
            catch (Exception ex) { Plugin.LogSource?.LogWarning("Worker speed tuning skipped safely: " + ex.GetType().Name); }
        }

        internal static void Forget(Worker worker)
        {
            try { if (worker != null) Baselines.Remove(worker.GetInstanceID()); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Worker), nameof(Worker.Awake))]
    internal static class WorkerTuningAwakePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Worker __instance) { WorkerTuning.Apply(__instance); }
    }

    [HarmonyPatch(typeof(Worker), nameof(Worker.OnDestroy))]
    internal static class WorkerTuningDestroyPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Worker __instance) { WorkerTuning.Forget(__instance); }
    }
}

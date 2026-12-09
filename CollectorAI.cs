using System;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal enum CollectorState { Waiting, Travelling, Collecting, Returning, Depositing, InteractingWithPlayer, Retreating }

    internal static class CollectorAI
    {
        internal static CollectorState Decide(bool assigned, bool daytime, bool safe, bool atSector, bool atBanker)
        {
            if (!safe || !daytime) return atBanker ? CollectorState.Waiting : CollectorState.Retreating;
            if (!assigned) return atBanker ? CollectorState.Waiting : CollectorState.Returning;
            return atSector ? CollectorState.Collecting : CollectorState.Travelling;
        }
    }

    [HarmonyPatch(typeof(Farmer), nameof(Farmer.IsAvailable))]
    internal static class CollectorFarmerJobPatch
    {
        private static bool _reportedFailure;
        private static bool Prepare() { return Plugin.RecruitmentRuntimeReady; }

        [HarmonyPostfix]
        private static void IsAvailablePostfix(Farmer __instance, ref bool __result)
        {
            try { if (IsCollectorControlled(__instance)) __result = false; }
            catch (Exception ex) { ReportFailure("Farmer availability check", ex); }
        }

        internal static bool IsCollectorControlled(Farmer farmer)
        {
            return farmer != null && farmer.gameObject != null &&
                (farmer.gameObject.GetComponent<CollectorNPC>() != null || farmer.gameObject.GetComponent<CollectorRecruitmentMarker>() != null);
        }

        internal static void ReportFailure(string operation, Exception exception)
        {
            if (_reportedFailure) return;
            _reportedFailure = true;
            if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector " + operation + " could not inspect the native Farmer; vanilla behavior was allowed: " + exception.GetType().Name);
        }
    }

    [HarmonyPatch(typeof(Farmer), nameof(Farmer.AssignJob), typeof(Forageable))]
    internal static class CollectorFarmerAssignJobPatch
    {
        private static bool Prepare() { return Plugin.RecruitmentRuntimeReady; }

        [HarmonyPrefix]
        private static bool AssignJobPrefix(Farmer __instance, Forageable __0)
        {
            try { return !CollectorFarmerJobPatch.IsCollectorControlled(__instance); }
            catch (Exception ex) { CollectorFarmerJobPatch.ReportFailure("job assignment guard", ex); return true; }
        }
    }

    [HarmonyPatch(typeof(Farmer), nameof(Farmer.AssignToFarm), typeof(Farmland))]
    internal static class CollectorFarmerAssignToFarmPatch
    {
        private static bool Prepare() { return Plugin.RecruitmentRuntimeReady; }

        [HarmonyPrefix]
        private static bool AssignToFarmPrefix(Farmer __instance, Farmland __0)
        {
            try { return !CollectorFarmerJobPatch.IsCollectorControlled(__instance); }
            catch (Exception ex) { CollectorFarmerJobPatch.ReportFailure("farm assignment guard", ex); return true; }
        }
    }

    [HarmonyPatch]
    internal static class CollectorFarmerShouldFarmPatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        { return AccessTools.Method(typeof(Farmer), "ShouldFarm", Type.EmptyTypes); }

        private static bool Prepare()
        { return Plugin.RecruitmentRuntimeReady && TargetMethod() != null; }

        [HarmonyPostfix]
        private static void ShouldFarmPostfix(Farmer __instance, ref bool __result)
        {
            try { if (CollectorFarmerJobPatch.IsCollectorControlled(__instance)) __result = false; }
            catch (Exception ex) { CollectorFarmerJobPatch.ReportFailure("ShouldFarm guard", ex); }
        }
    }
}

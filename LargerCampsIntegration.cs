using System;
using HarmonyLib;

namespace BetterKingdom.Collectors
{
    internal static class LargerCampsIntegration
    {
        private static bool _legacyWarningLogged;

        internal static void Apply(BeggarCamp camp)
        {
            if (camp == null || Plugin.EnableLargerCamps == null || !Plugin.EnableLargerCamps.Value) return;
            if (LegacyModSettings.IsAssemblyLoaded("DewMods.LargerCamps.IL2CPP"))
            {
                if (!_legacyWarningLogged)
                {
                    Plugin.LogSource?.LogInfo("Integrated camp settings are suppressed while DewMods LargerCamps is loaded.");
                    _legacyWarningLogged = true;
                }
                return;
            }
            try
            {
                camp.maxBeggars = Math.Max(1, Math.Min(20, Plugin.MaxBeggarCampPopulation.Value));
                float interval = Plugin.BeggarCampSpawnInterval.Value;
                if (!float.IsNaN(interval) && !float.IsInfinity(interval))
                    camp.spawnInterval = Math.Max(5f, Math.Min(600f, interval));
            }
            catch (Exception ex) { Plugin.LogSource?.LogWarning("Beggar camp tuning skipped safely: " + ex.GetType().Name); }
        }
    }

    [HarmonyPatch(typeof(BeggarCamp), nameof(BeggarCamp.Awake))]
    internal static class LargerCampsAwakePatch
    { [HarmonyPostfix] private static void Postfix(BeggarCamp __instance) { LargerCampsIntegration.Apply(__instance); } }
}

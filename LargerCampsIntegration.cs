using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace BetterKingdom.Collectors
{
    internal static class LargerCampsIntegration
    {
        private const float NativeCampScanIntervalSeconds = 5f;
        private const float MinimumSpawnIntervalSeconds = 0.1f;
        private const float MaximumSpawnIntervalSeconds = 600f;
        private const float NativeCampRadius = 5f;
        private static bool _legacyWarningLogged;
        private static bool? _legacyModLoaded;
        private static bool _spawnGuardWarningLogged;
        private static bool _applyWarningLogged;
        private static bool _kingdomRefreshWarningLogged;

        internal static void Apply(BeggarCamp camp)
        {
            if (camp == null || !IsIntegrationEnabled()) return;
            try
            {
                camp.maxBeggars = ClampCapacity(Plugin.MaxBeggarCampPopulation.Value);
                camp.spawnInterval = ConfiguredSpawnInterval();
            }
            catch (Exception ex)
            {
                if (!_applyWarningLogged)
                {
                    Plugin.LogSource?.LogWarning("Beggar camp settings could not be applied: " + ex.GetType().Name + ".");
                    _applyWarningLogged = true;
                }
            }
        }

        internal static void ApplyToKingdom(Kingdom kingdom)
        {
            if (kingdom == null || !IsIntegrationEnabled()) return;
            try
            {
                HashSet<BeggarCamp> camps = kingdom.BeggarCamps;
                if (camps == null) return;
                foreach (BeggarCamp camp in camps) Apply(camp);
            }
            catch (Exception ex)
            {
                if (!_kingdomRefreshWarningLogged)
                {
                    Plugin.LogSource?.LogWarning("Existing BeggarCamp settings could not be refreshed: " + ex.GetType().Name + ".");
                    _kingdomRefreshWarningLogged = true;
                }
            }
        }

        internal static float GetCampPollIntervalSeconds()
        {
            if (!IsIntegrationEnabled()) return NativeCampScanIntervalSeconds;
            return Math.Min(NativeCampScanIntervalSeconds, ConfiguredSpawnInterval());
        }

        internal static float GetPostScanSpawnDelay(BeggarCamp camp)
        {
            if (!IsIntegrationEnabled()) return camp == null ? 0f : camp.spawnInterval;
            float interval = ConfiguredSpawnInterval();
            return Math.Max(0f, interval - Math.Min(NativeCampScanIntervalSeconds, interval));
        }

        internal static bool ShouldAllowNativeSpawn(BeggarCamp camp)
        {
            if (camp == null) return false;
            if (!IsIntegrationEnabled()) return true;

            try
            {
                if (!Managers.InstExists) return WithholdUnverifiedSpawn("game managers are unavailable");
                Managers managers = Managers.Inst;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                if (kingdom == null || kingdom.Beggars == null)
                    return WithholdUnverifiedSpawn("the native Kingdom.Beggars collection is unavailable");

                float campX = camp.transform.position.x;
                if (float.IsNaN(campX) || float.IsInfinity(campX))
                    return WithholdUnverifiedSpawn("the camp position is invalid");

                int capacity = ClampCapacity(Plugin.MaxBeggarCampPopulation.Value);
                int nearbyBeggars = 0;
                foreach (Beggar beggar in kingdom.Beggars)
                {
                    if (beggar == null || beggar.transform == null) continue;
                    if (Math.Abs(beggar.transform.position.x - campX) >= NativeCampRadius) continue;
                    nearbyBeggars++;
                    if (nearbyBeggars >= capacity) return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                return WithholdUnverifiedSpawn("native population count failed (" + ex.GetType().Name + ")");
            }
        }

        internal static void InstallSpawnCadencePatch(Harmony harmony)
        {
            if (harmony == null) throw new ArgumentNullException(nameof(harmony));

            Type iteratorType = null;
            Type[] nestedTypes = typeof(BeggarCamp).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < nestedTypes.Length; i++)
            {
                if (nestedTypes[i].Name.IndexOf("SlowUpdate", StringComparison.Ordinal) >= 0)
                {
                    iteratorType = nestedTypes[i];
                    break;
                }
            }
            if (iteratorType == null)
                throw new MissingMemberException("BeggarCamp SlowUpdate iterator state machine was not found.");

            MethodInfo moveNext = iteratorType.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (moveNext == null)
                throw new MissingMemberException(iteratorType.FullName, "MoveNext");

            harmony.Patch(moveNext,
                transpiler: new HarmonyMethod(typeof(BeggarCampSlowUpdatePatch), nameof(BeggarCampSlowUpdatePatch.Transpiler)));
            Plugin.LogSource?.LogInfo("BeggarCamp native SlowUpdate cadence hook resolved dynamically: " + iteratorType.FullName + ".");
        }

        private static bool IsIntegrationEnabled()
        {
            if (Plugin.EnableLargerCamps == null || !Plugin.EnableLargerCamps.Value) return false;
            if (!_legacyModLoaded.HasValue)
                _legacyModLoaded = LegacyModSettings.IsAssemblyLoaded("DewMods.LargerCamps.IL2CPP");
            if (!_legacyModLoaded.Value) return true;
            if (!_legacyWarningLogged)
            {
                Plugin.LogSource?.LogInfo("Integrated camp settings are suppressed while DewMods LargerCamps is loaded.");
                _legacyWarningLogged = true;
            }
            return false;
        }

        private static int ClampCapacity(int capacity)
        { return Math.Max(1, Math.Min(20, capacity)); }

        private static float ConfiguredSpawnInterval()
        {
            float interval = Plugin.BeggarCampSpawnInterval == null ? 1f : Plugin.BeggarCampSpawnInterval.Value;
            if (float.IsNaN(interval) || float.IsInfinity(interval)) interval = 1f;
            return Math.Max(MinimumSpawnIntervalSeconds, Math.Min(MaximumSpawnIntervalSeconds, interval));
        }

        private static bool WithholdUnverifiedSpawn(string reason)
        {
            if (!_spawnGuardWarningLogged)
            {
                Plugin.LogSource?.LogWarning("Native BeggarCamp spawn was withheld because its live capacity could not be verified: " + reason + ".");
                _spawnGuardWarningLogged = true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(BeggarCamp), "Awake")]
    internal static class LargerCampsAwakePatch
    {
        [HarmonyPostfix]
        private static void Postfix(BeggarCamp __instance)
        { LargerCampsIntegration.Apply(__instance); }
    }

    [HarmonyPatch(typeof(BeggarCamp), "SpawnBeggar")]
    internal static class LargerCampsSpawnLimitPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(BeggarCamp __instance)
        { return LargerCampsIntegration.ShouldAllowNativeSpawn(__instance); }
    }

    internal static class BeggarCampSlowUpdatePatch
    {
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> original = new List<CodeInstruction>();
            foreach (CodeInstruction instruction in instructions) original.Add(instruction);
            List<CodeInstruction> patched = new List<CodeInstruction>(original.Count);
            for (int i = 0; i < original.Count; i++) patched.Add(new CodeInstruction(original[i]));

            MethodInfo pollInterval = AccessTools.Method(typeof(LargerCampsIntegration), nameof(LargerCampsIntegration.GetCampPollIntervalSeconds));
            MethodInfo postScanDelay = AccessTools.Method(typeof(LargerCampsIntegration), nameof(LargerCampsIntegration.GetPostScanSpawnDelay));
            bool pollReplaced = false;
            bool delayReplaced = false;
            int secondsCall = 0;

            for (int i = 0; i < patched.Count; i++)
            {
                MethodInfo calledMethod = patched[i].operand as MethodInfo;
                if (!IsWaitForSeconds(calledMethod)) continue;
                secondsCall++;

                if (secondsCall == 1)
                {
                    int constant = FindPreviousFiveSecondConstant(patched, i);
                    if (constant >= 0 && pollInterval != null)
                    {
                        patched[constant] = CallReplacing(patched[constant], pollInterval);
                        pollReplaced = true;
                    }
                }
                else if (secondsCall == 2)
                {
                    int intervalField = FindPreviousSpawnIntervalField(patched, i);
                    if (intervalField >= 0 && postScanDelay != null)
                    {
                        patched[intervalField] = CallReplacing(patched[intervalField], postScanDelay);
                        delayReplaced = true;
                    }
                }
            }

            if (!pollReplaced || !delayReplaced)
            {
                Plugin.LogSource?.LogError("BeggarCamp SlowUpdate cadence IL did not match the inspected native structure; retaining the original routine. Faster spawning is unavailable until this game's iterator is reviewed. Replaced poll=" + pollReplaced + ", delay=" + delayReplaced + ".");
                return original;
            }

            Plugin.LogSource?.LogInfo("BeggarCamp SlowUpdate keeps its native spawn/recruitment flow with a configured interval and a maximum one-second capacity scan.");
            return patched;
        }

        private static bool IsWaitForSeconds(MethodInfo method)
        {
            if (method == null || method.Name != "Seconds" || method.DeclaringType == null || method.DeclaringType.Name != "IFor") return false;
            ParameterInfo[] parameters = method.GetParameters();
            return parameters.Length > 0 && parameters[0].ParameterType == typeof(float);
        }

        private static int FindPreviousFiveSecondConstant(List<CodeInstruction> code, int callIndex)
        {
            int start = Math.Max(0, callIndex - 10);
            for (int i = callIndex - 1; i >= start; i--)
                if (code[i].opcode == OpCodes.Ldc_R4 && code[i].operand is float value && Math.Abs(value - 5f) < 0.001f)
                    return i;
            return -1;
        }

        private static int FindPreviousSpawnIntervalField(List<CodeInstruction> code, int callIndex)
        {
            int start = Math.Max(0, callIndex - 10);
            for (int i = callIndex - 1; i >= start; i--)
            {
                FieldInfo field = code[i].operand as FieldInfo;
                if (field != null && field.Name == "spawnInterval" && field.DeclaringType == typeof(BeggarCamp))
                    return i;
            }
            return -1;
        }

        private static CodeInstruction CallReplacing(CodeInstruction source, MethodInfo method)
        {
            CodeInstruction replacement = new CodeInstruction(source);
            replacement.opcode = OpCodes.Call;
            replacement.operand = method;
            return replacement;
        }
    }
}

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class ArmyTuning
    {
        private struct ArcherBaseline
        {
            internal float PerfectArrowProbability;
            internal float RegularForceError;
            internal float FireForceError;
        }

        private static readonly HashSet<int> TunedKnights = new HashSet<int>();
        private static readonly Dictionary<int, ArcherBaseline> TunedArchers = new Dictionary<int, ArcherBaseline>();
        private static readonly HashSet<string> LoggedWarnings = new HashSet<string>(StringComparer.Ordinal);
        private static bool _legacyWarningLogged;
        private static bool _legacyStatueWarningLogged;
        private static bool _legacyCheckComplete;
        private static bool _legacyAssemblyPresent;
        private static float _nextLegacyCheck;

        private static bool Enabled
        {
            get
            {
                if (Plugin.EnableArmyAdjustments == null || !Plugin.EnableArmyAdjustments.Value) return false;
                if (!LegacyArmyAssemblyPresent) return true;
                if (!_legacyWarningLogged)
                {
                    Plugin.LogSource?.LogInfo("Integrated army tuning is suppressed while a legacy ArmyOverhaul/BetterKnight assembly is loaded.");
                    _legacyWarningLogged = true;
                }
                return false;
            }
        }

        internal static bool StatuePrecisionEnabled
        {
            get
            {
                if (!Plugin.DiagnosticsRunEnhancedStatues || Plugin.EnableEnhancedStatues == null || !Plugin.EnableEnhancedStatues.Value ||
                    Plugin.EnableArcherStatuePrecision == null || !Plugin.EnableArcherStatuePrecision.Value) return false;
                if (!LegacyArmyAssemblyPresent) return true;
                if (!_legacyStatueWarningLogged)
                {
                    Plugin.LogSource?.LogInfo("Archer statue precision tuning is suppressed while a legacy ArmyOverhaul/BetterKnight assembly is loaded.");
                    _legacyStatueWarningLogged = true;
                }
                return false;
            }
        }

        private static bool LegacyArmyAssemblyPresent
        {
            get
            {
                if (Time.unscaledTime >= _nextLegacyCheck || !_legacyCheckComplete)
                {
                    _nextLegacyCheck = Time.unscaledTime + 5f;
                    _legacyAssemblyPresent = LegacyModSettings.IsAssemblyLoaded("KTC.ArmyOverhaul", "KingdomMod.BetterKnight", "BetterKnight");
                    _legacyCheckComplete = true;
                }
                return _legacyAssemblyPresent;
            }
        }

        internal static void TuneKnight(Knight knight)
        {
            if (!Enabled || knight == null) return;
            try
            {
                int id = knight.GetInstanceID();
                if (id == 0 || !TunedKnights.Add(id)) return;
                GameAccess.Write<int>(knight, "_maxArchers", Math.Max(1, Math.Min(20, Plugin.ArchersPerKnight.Value)));
                if (ArmyIntegrationRules.TryScaleDamage(GameAccess.Read<int>(knight, "_attackDamage"), Plugin.KnightDamageMultiplier.Value, out int attack))
                    GameAccess.Write<int>(knight, "_attackDamage", attack);
                if (ArmyIntegrationRules.TryScaleDamage(GameAccess.Read<int>(knight, "_portalDamage"), Plugin.KnightDamageMultiplier.Value, out int portal))
                    GameAccess.Write<int>(knight, "_portalDamage", portal);
            }
            catch (Exception ex) { WarnOnce("knight-init", "Knight tuning skipped safely: " + ex.GetType().Name); }
        }

        internal static void RefreshExistingKnightCaps(object sender, EventArgs args)
        {
            if (!Enabled || !Managers.InstExists) return;
            try
            {
                Managers managers = Managers.Inst;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                var knights = kingdom == null ? null : kingdom.Knights;
                if (knights == null) return;
                int target = Math.Max(1, Math.Min(20, Plugin.ArchersPerKnight.Value));
#if BETTERKINGDOM_MACOS
                foreach (Knight knight in knights) RefreshKnight(knight, target);
#else
                var snapshot = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Knight>(knights.Count);
                knights.CopyTo(snapshot, 0);
                for (int i = 0; i < snapshot.Length; i++) RefreshKnight(snapshot[i], target);
#endif
            }
            catch (Exception ex) { WarnOnce("knight-cap", "Knight archer-cap setting refresh skipped: " + ex.GetType().Name); }
        }

        private static void ApplyKnightCapIfChanged(Knight knight, int target)
        {
            if (knight == null) return;
            int id = knight.GetInstanceID();
            if (id != 0 && TunedKnights.Contains(id) && GameAccess.Read<int>(knight, "_maxArchers") != target)
                GameAccess.Write<int>(knight, "_maxArchers", target);
        }

        private static void RefreshKnight(Knight knight, int target)
        {
            if (knight == null) return;
            int id = knight.GetInstanceID();
            if (id != 0 && !TunedKnights.Contains(id)) TuneKnight(knight);
            else ApplyKnightCapIfChanged(knight, target);
        }

        internal static void TuneArcher(Archer archer)
        {
            bool armyEnabled = Enabled;
            bool statuePrecisionEnabled = StatuePrecisionEnabled;
            if ((!armyEnabled && !statuePrecisionEnabled) || archer == null) return;
            try
            {
                int id = archer.GetInstanceID();
                if (id == 0) return;
                if (!TunedArchers.ContainsKey(id))
                    TunedArchers[id] = new ArcherBaseline
                    {
                        PerfectArrowProbability = archer.perfectArrowProbability,
                        RegularForceError = GameAccess.Read<ArrowAttack>(archer, "_arrowAttack") == null ? 0f : GameAccess.Read<float>(GameAccess.Read<ArrowAttack>(archer, "_arrowAttack"), "_maxForceError"),
                        FireForceError = GameAccess.Read<ArrowAttack>(archer, "_fireArrowAttack") == null ? 0f : GameAccess.Read<float>(GameAccess.Read<ArrowAttack>(archer, "_fireArrowAttack"), "_maxForceError")
                    };
                if (armyEnabled || statuePrecisionEnabled) ApplyArcherPrecision(archer);
                if (!armyEnabled) return;
                ArrowAttack regular = GameAccess.Read<ArrowAttack>(archer, "_arrowAttack");
                ArrowAttack fire = GameAccess.Read<ArrowAttack>(archer, "_fireArrowAttack");
                if (regular != null) GameAccess.Write<float>(regular, "_maxForceError", NormalizeForceError(Plugin.MaxShotForceError.Value));
                if (fire != null) GameAccess.Write<float>(fire, "_maxForceError", NormalizeForceError(Plugin.MaxShotForceError.Value));
            }
            catch (Exception ex) { WarnOnce("archer-init", "Archer tuning skipped safely: " + ex.GetType().Name); }
        }

        internal static void RefreshArcherPrecision(Kingdom kingdom)
        {
            if (kingdom == null) return;
            bool armyEnabled = Enabled;
            bool statuePrecisionEnabled = StatuePrecisionEnabled;
            if (!armyEnabled && !statuePrecisionEnabled) return;
            try
            {
                var nativeArchers = kingdom.Archers;
                if (nativeArchers == null) return;
                var archers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Archer>(nativeArchers.Count);
                nativeArchers.CopyTo(archers, 0);
                for (int i = 0; i < archers.Length; i++)
                    if (archers[i] != null) ApplyArcherPrecision(archers[i]);
            }
            catch (Exception ex) { WarnOnce("archer-precision-refresh", "Archer statue-precision refresh skipped safely: " + ex.GetType().Name); }
        }

        private static void ApplyArcherPrecision(Archer archer)
        {
            float configured = Plugin.PerfectArrowProbability.Value;
            archer.perfectArrowProbability = StatueEnhancements.ArcherPrecision(configured);
        }

        internal static int PrepareArrowDamage(Arrow arrow)
        {
            if (!Enabled || arrow == null) return 0;
            try
            {
                if (Plugin.ArrowDamageMultiplier.Value <= 0f || arrow.archer == null) return 0;
                if (!Managers.InstExists) return 0;
                Managers managers = Managers.Inst;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                if (kingdom == null) return 0;
                Archer owner;
                bool isPlayerArcher;
                if (!NativeArcherMembershipRegistry.TryResolvePlayerOwner(kingdom, arrow.archer,
                    out owner, out isPlayerArcher))
                {
                    if (kingdom.Archers == null) return 0;
                    owner = arrow.archer.GetComponent<Archer>();
                    if (owner == null) return 0;
                    if (!NativeArcherMembershipRegistry.TryContains(kingdom, owner, out isPlayerArcher))
                        isPlayerArcher = kingdom.Archers.Contains(owner);
                }
                if (!isPlayerArcher) return 0;
                int original = arrow.hitDamage;
                if (!ArmyIntegrationRules.TryScaleDamage(original, Plugin.ArrowDamageMultiplier.Value, out int scaled)) return 0;
                arrow.hitDamage = scaled;
                return original;
            }
            catch (Exception ex) { WarnOnce("arrow-damage", "Player Archer arrow damage adjustment skipped: " + ex.GetType().Name); return 0; }
        }

        internal static void RestoreArrowDamage(Arrow arrow, int original)
        { try { if (arrow != null && original > 0) arrow.hitDamage = original; } catch { } }

        internal static void ForgetKnight(Knight knight)
        { try { if (knight != null) TunedKnights.Remove(knight.GetInstanceID()); } catch { } }
        internal static void ForgetArcher(Archer archer)
        { try { if (archer != null) TunedArchers.Remove(archer.GetInstanceID()); } catch { } }
        internal static void Reset()
        {
            try
            {
                if (Managers.InstExists)
                {
                    Managers managers = Managers.Inst;
                    Kingdom kingdom = managers == null ? null : managers.kingdom;
                    var nativeArchers = kingdom == null ? null : kingdom.Archers;
                    if (nativeArchers != null)
                    {
                        var archers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Archer>(nativeArchers.Count);
                        nativeArchers.CopyTo(archers, 0);
                        for (int i = 0; i < archers.Length; i++)
                        {
                            Archer archer = archers[i];
                            if (archer == null || !TunedArchers.TryGetValue(archer.GetInstanceID(), out ArcherBaseline baseline)) continue;
                            archer.perfectArrowProbability = baseline.PerfectArrowProbability;
                            if (GameAccess.Read<ArrowAttack>(archer, "_arrowAttack") != null) GameAccess.Write<float>(GameAccess.Read<ArrowAttack>(archer, "_arrowAttack"), "_maxForceError", baseline.RegularForceError);
                            if (GameAccess.Read<ArrowAttack>(archer, "_fireArrowAttack") != null) GameAccess.Write<float>(GameAccess.Read<ArrowAttack>(archer, "_fireArrowAttack"), "_maxForceError", baseline.FireForceError);
                        }
                    }
                }
            }
            catch (Exception ex) { WarnOnce("army-unload-restore", "Archer tuning could not be fully restored during unload: " + ex.GetType().Name); }
            TunedKnights.Clear();
            TunedArchers.Clear();
            _legacyWarningLogged = false;
            _legacyStatueWarningLogged = false;
            _legacyCheckComplete = false;
            _legacyAssemblyPresent = false;
            _nextLegacyCheck = 0f;
            LoggedWarnings.Clear();
        }

        private static float NormalizeForceError(float value)
        { return float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, Math.Min(10f, value)); }
        private static void WarnOnce(string key, string message)
        { if (LoggedWarnings.Add(key)) Plugin.LogSource?.LogWarning(message); }
    }

    [HarmonyPatch(typeof(Knight), "Awake")]
    internal static class ArmyKnightAwakePatch
    { [HarmonyPostfix] private static void Postfix(Knight __instance) { ArmyTuning.TuneKnight(__instance); } }

    [HarmonyPatch(typeof(Knight), "OnDestroy")]
    internal static class ArmyKnightDestroyPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Knight __instance)
        {
            ArmyTuning.ForgetKnight(__instance);
        }
    }

    [HarmonyPatch(typeof(Archer), "Awake")]
    internal static class ArmyArcherAwakePatch
    { [HarmonyPostfix] private static void Postfix(Archer __instance) { ArmyTuning.TuneArcher(__instance); } }

    [HarmonyPatch(typeof(Archer), "OnDestroy")]
    internal static class ArmyArcherDestroyPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Archer __instance)
        {
            SmartArcherTargeting.Forget(__instance);
            IndependentArcherWallCorrection.Forget(__instance);
            ArmyTuning.ForgetArcher(__instance);
        }
    }

    [HarmonyPatch(typeof(Arrow), "TryDamage")]
    internal static class ArmyArrowDamagePatch
    {
        [HarmonyPrefix]
        private static void Prefix(Arrow __instance, ref int __state)
        { __state = ArmyTuning.PrepareArrowDamage(__instance); }

        [HarmonyFinalizer]
        private static Exception Finalizer(Arrow __instance, int __state, Exception __exception)
        { ArmyTuning.RestoreArrowDamage(__instance, __state); return __exception; }
    }
}

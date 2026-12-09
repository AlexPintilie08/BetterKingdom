using System;

namespace BetterKingdom.Collectors
{
    internal static class ArmyIntegrationRules
    {
        internal static bool TryScaleDamage(int baseline, float multiplier, out int scaled)
        {
            scaled = baseline;
            if (baseline <= 0 || float.IsNaN(multiplier) || float.IsInfinity(multiplier) || multiplier < 0.1f || multiplier > 5f)
                return false;
            double result = Math.Round((double)baseline * multiplier, MidpointRounding.AwayFromZero);
            if (result < 1d || result > int.MaxValue) return false;
            scaled = (int)result;
            return true;
        }

        internal static float ClampChance(float chance)
        { return float.IsNaN(chance) || float.IsInfinity(chance) ? 0.5f : Math.Max(0f, Math.Min(1f, chance)); }

        internal static float ClampArcherFormationMultiplier(float multiplier)
        {
            if (float.IsNaN(multiplier) || float.IsInfinity(multiplier)) return 1f;
            return Math.Max(1f, Math.Min(2f, multiplier));
        }
    }
}

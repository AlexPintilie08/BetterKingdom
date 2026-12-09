using System;
using System.Globalization;

namespace BetterKingdom.Collectors
{
    internal enum WallIntegritySide { Left, Right }

    internal static class WallIntegrityRules
    {
        internal static bool IsUsable(bool active, bool intact, float x, float center)
        {
            return active && intact && IsFinite(x) && IsFinite(center) && Math.Abs(x - center) > 0.001f;
        }

        internal static bool TryGetSide(float x, float center, out WallIntegritySide side)
        {
            side = WallIntegritySide.Left;
            if (!IsFinite(x) || !IsFinite(center) || Math.Abs(x - center) <= 0.001f) return false;
            side = x < center ? WallIntegritySide.Left : WallIntegritySide.Right;
            return true;
        }

        internal static bool IsMoreOutward(WallIntegritySide side, float candidateX, float currentX)
        {
            if (!IsFinite(candidateX)) return false;
            if (!IsFinite(currentX)) return true;
            return side == WallIntegritySide.Left ? candidateX < currentX : candidateX > currentX;
        }

        internal static bool TryGetHealthPercentage(int currentHitPoints, int maximumHitPoints, out int percentage)
        {
            percentage = 0;
            if (currentHitPoints < 0 || maximumHitPoints <= 0 || currentHitPoints > maximumHitPoints) return false;
            percentage = (int)Math.Round((double)currentHitPoints * 100d / maximumHitPoints,
                MidpointRounding.AwayFromZero);
            return true;
        }

        internal static bool TryFormatHealth(int currentHitPoints, int maximumHitPoints, out string display)
        {
            display = "--";
            if (currentHitPoints < 0 || maximumHitPoints <= 0) return false;
            string current = currentHitPoints.ToString(CultureInfo.InvariantCulture);
            string maximum = maximumHitPoints.ToString(CultureInfo.InvariantCulture);
            if (currentHitPoints > maximumHitPoints)
            {
                // Preserve the observed HP and capacity exactly; never disguise a mismatched
                // native/statue maximum as a clamped 100 percent.
                display = current + "/" + maximum + " HP";
                return true;
            }
            if (!TryGetHealthPercentage(currentHitPoints, maximumHitPoints, out int percentage)) return false;
            display = percentage.ToString(CultureInfo.InvariantCulture) + "% (" + current + "/" + maximum + ")";
            return true;
        }

        internal static WallHealthChange CompareHealth(int previousHitPoints, int previousMaximumHitPoints,
            int currentHitPoints, int currentMaximumHitPoints)
        {
            if (previousHitPoints < 0 || previousMaximumHitPoints <= 0 || previousHitPoints > previousMaximumHitPoints ||
                currentHitPoints < 0 || currentMaximumHitPoints <= 0 || currentHitPoints > currentMaximumHitPoints)
                return WallHealthChange.Invalid;
            if (previousMaximumHitPoints != currentMaximumHitPoints) return WallHealthChange.MaximumChanged;
            if (currentHitPoints > previousHitPoints) return WallHealthChange.Increased;
            if (currentHitPoints < previousHitPoints) return WallHealthChange.Decreased;
            return WallHealthChange.Unchanged;
        }

        private static bool IsFinite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }

    internal enum WallHealthChange
    {
        Invalid,
        MaximumChanged,
        Increased,
        Decreased,
        Unchanged
    }
}

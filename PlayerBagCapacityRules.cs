using System;

namespace BetterKingdom.Collectors
{
    internal static class PlayerBagCapacityRules
    {
        internal const int DefaultCapacity = 10000;
        internal const int MaximumConfiguredCapacity = 1000000;

        internal static int NormalizeTarget(int configuredCapacity)
        { return Math.Max(1, Math.Min(MaximumConfiguredCapacity, configuredCapacity)); }

        internal static bool ShouldIncrease(int currentCapacity, int targetCapacity)
        { return currentCapacity < targetCapacity; }

        internal static bool MayRestoreOriginal(int currentCapacity, int appliedCapacity)
        { return currentCapacity == appliedCapacity; }
    }
}

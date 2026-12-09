using System;
using System.Collections.Generic;

namespace BetterKingdom.Collectors
{
    internal enum WallHistorySide { Left, Right }

    internal static class WallHistoryRules
    {
        internal static bool TryClassifySide(float wallX, float kingdomCenter, out WallHistorySide side)
        {
            side = WallHistorySide.Left;
            if (float.IsNaN(wallX) || float.IsInfinity(wallX) ||
                float.IsNaN(kingdomCenter) || float.IsInfinity(kingdomCenter) ||
                Math.Abs(wallX - kingdomCenter) <= 0.001f) return false;
            side = wallX < kingdomCenter ? WallHistorySide.Left : WallHistorySide.Right;
            return true;
        }

        internal static bool TryMarkUniqueInstance(ISet<int> observedIds, int instanceId)
        { return observedIds != null && instanceId != 0 && observedIds.Add(instanceId); }

        internal static bool TryIncrement(ref int count)
        {
            if (count < 0) return false;
            try { count = checked(count + 1); return true; }
            catch (OverflowException) { return false; }
        }
    }
}

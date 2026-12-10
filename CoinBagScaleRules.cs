using System;

namespace BetterKingdom.Collectors
{
    internal static class CoinBagScaleRules
    {
        internal const int ReferenceCapacity = 100000;
        internal const int VisualCalibrationCapacity = 500;
        internal const int SupportedTechnicalCapacity = 10000;
        internal const float ReferenceScale = 0.021124015f;

        internal const float DefaultFixedScale = 0.14f;
        internal const float MinimumFixedScale = 0.05f;
        internal const float MaximumFixedScale = 1f;

        internal static bool TryNormalizeFixedScale(float requested, out float scale)
        {
            scale = DefaultFixedScale;
            if (float.IsNaN(requested) || float.IsInfinity(requested) ||
                requested < MinimumFixedScale || requested > MaximumFixedScale) return false;
            scale = requested;
            return true;
        }

        internal static bool TryGetScale(int capacity, out float scale)
        {
            scale = 0f;
            if (capacity != VisualCalibrationCapacity && capacity != SupportedTechnicalCapacity) return false;

            double areaRatio = (double)ReferenceCapacity / capacity;
            scale = (float)(ReferenceScale * Math.Sqrt(areaRatio));
            return !float.IsNaN(scale) && !float.IsInfinity(scale) && scale > 0f;
        }
    }
}

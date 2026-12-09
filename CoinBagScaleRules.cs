using System;

namespace BetterKingdom.Collectors
{
    internal static class CoinBagScaleRules
    {
        internal const int ReferenceCapacity = 100000;
        internal const int VisualCalibrationCapacity = 500;
        internal const int SupportedTechnicalCapacity = 10000;
        internal const float ReferenceScale = 0.021124015f;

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

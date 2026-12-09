namespace BetterKingdom.Collectors
{
    [System.Flags]
    internal enum FrameSpikeThreshold
    {
        None = 0,
        Above33Ms = 1,
        Above50Ms = 2,
        Above100Ms = 4,
        Above250Ms = 8
    }

    internal static class FrameSpikeRules
    {
        internal static FrameSpikeThreshold Classify(float milliseconds)
        {
            if (float.IsNaN(milliseconds) || float.IsInfinity(milliseconds) || milliseconds < 0f)
                return FrameSpikeThreshold.None;

            FrameSpikeThreshold result = FrameSpikeThreshold.None;
            if (milliseconds > 33f) result |= FrameSpikeThreshold.Above33Ms;
            if (milliseconds > 50f) result |= FrameSpikeThreshold.Above50Ms;
            if (milliseconds > 100f) result |= FrameSpikeThreshold.Above100Ms;
            if (milliseconds > 250f) result |= FrameSpikeThreshold.Above250Ms;
            return result;
        }
    }
}

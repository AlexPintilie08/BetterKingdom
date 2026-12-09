using System;

namespace BetterKingdom.Collectors
{
    internal static class VillageHudTextRules
    {
        internal const int CompactLineCount = 8;

        internal static bool SnapshotChanged(string[] current, string[] previous, bool hasPrevious,
            bool detailedMode, bool previousDetailedMode)
        {
            if (current == null || previous == null || current.Length != previous.Length ||
                !hasPrevious || detailedMode != previousDetailedMode) return true;

            for (int i = 0; i < current.Length; i++)
                if (!string.Equals(current[i], previous[i], StringComparison.Ordinal)) return true;
            return false;
        }

        internal static string BuildCompactText(string peasantsAndTools,
            string workers, string workerSides, string farmersAndFarms, string archers,
            string knightsAndPikes, string wallIntegrity, string cliff)
        {
            return string.Join("\n", new[]
            {
                peasantsAndTools,
                workers,
                workerSides,
                farmersAndFarms,
                archers,
                knightsAndPikes,
                wallIntegrity,
                cliff
            });
        }

        internal static string CompactWorkerLine(string workers, string availability, string sides)
        {
            string compactSides = (sides ?? string.Empty).Trim()
                .Replace("Left ", "L ", StringComparison.Ordinal)
                .Replace(" · Right ", "/R ", StringComparison.Ordinal);
            return (workers ?? string.Empty).Trim() + " · " + (availability ?? string.Empty).Trim() +
                " · " + compactSides;
        }

        internal static string CompactWorldLine(string cliff)
        {
            return (cliff ?? string.Empty).Replace("Cliff side · ", "Cliff: ", StringComparison.Ordinal);
        }

        internal static string CompactWallLine(string integrity, string observedLosses)
        {
            string compactIntegrity = (integrity ?? string.Empty)
                .Replace("Walls · ", "Walls ", StringComparison.Ordinal)
                .Replace(" · R ", "/R ", StringComparison.Ordinal);
            string compactLosses = (observedLosses ?? string.Empty)
                .Replace("Observed wall destruction · ", "Observed destruction ", StringComparison.Ordinal)
                .Replace(" · R ", "/R ", StringComparison.Ordinal);
            return compactIntegrity + " · " + compactLosses;
        }

        internal static int CompactFontSize(int configuredFontSize)
        { return Math.Max(12, Math.Min(16, configuredFontSize)); }
    }
}

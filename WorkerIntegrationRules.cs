using System;
using System.Collections.Generic;

namespace BetterKingdom.Collectors
{
    internal enum WorkerSectorRejection
    {
        None,
        InvalidGeometry,
        UnprotectedBoundary,
        ReversedBounds,
        TooShort
    }

    internal static class WorkerIntegrationRules
    {
        internal static bool TryCreateSafeSectorInterval(float leftX, bool leftIntact,
            float rightX, bool rightIntact, float margin, float minimumLength,
            out float safeLeft, out float safeRight, out WorkerSectorRejection rejection)
        {
            safeLeft = 0f;
            safeRight = 0f;
            rejection = WorkerSectorRejection.InvalidGeometry;
            if (!IsFinite(leftX) || !IsFinite(rightX) || !IsFinite(margin) || !IsFinite(minimumLength))
                return false;
            if (!leftIntact || !rightIntact)
            {
                rejection = WorkerSectorRejection.UnprotectedBoundary;
                return false;
            }
            if (rightX <= leftX)
            {
                rejection = WorkerSectorRejection.ReversedBounds;
                return false;
            }

            float boundedMargin = Math.Max(0f, Math.Min(30f, margin));
            float boundedMinimumLength = Math.Max(1f, Math.Min(100f, minimumLength));
            safeLeft = leftX + boundedMargin;
            safeRight = rightX - boundedMargin;
            float width = safeRight - safeLeft;
            if (!IsFinite(safeLeft) || !IsFinite(safeRight) || !IsFinite(width))
            {
                safeLeft = safeRight = 0f;
                rejection = WorkerSectorRejection.InvalidGeometry;
                return false;
            }
            if (width < boundedMinimumLength)
            {
                safeLeft = safeRight = 0f;
                rejection = WorkerSectorRejection.TooShort;
                return false;
            }

            rejection = WorkerSectorRejection.None;
            return true;
        }

        internal static bool TryScale(float baseline, float multiplier, float minimum, float maximum, out float value)
        {
            value = baseline;
            if (float.IsNaN(baseline) || float.IsInfinity(baseline) || baseline <= 0f ||
                float.IsNaN(multiplier) || float.IsInfinity(multiplier) || multiplier < minimum || multiplier > maximum)
                return false;
            float scaled = baseline * multiplier;
            if (float.IsNaN(scaled) || float.IsInfinity(scaled) || scaled <= 0f) return false;
            value = scaled;
            return true;
        }

        internal static int SelectLeastOccupiedSector(int[] counts, int currentSector)
        {
            if (counts == null || counts.Length == 0) return -1;
            if (currentSector >= 0 && currentSector < counts.Length && counts[currentSector] < 0) return -1;
            int best = -1;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] < 0) return -1;
                if (best < 0 || counts[i] < counts[best] ||
                    (counts[i] == counts[best] && i == currentSector)) best = i;
            }
            return best;
        }

        internal static bool IsRelocationNeeded(float currentX, float targetX, float minimumDistance)
        {
            return !float.IsNaN(currentX) && !float.IsInfinity(currentX) &&
                !float.IsNaN(targetX) && !float.IsInfinity(targetX) &&
                !float.IsNaN(minimumDistance) && !float.IsInfinity(minimumDistance) && minimumDistance >= 0f &&
                Math.Abs(currentX - targetX) >= minimumDistance;
        }

        internal static bool TrySelectMoverSpeed(float currentSpeed, float previousGoalSpeed, out float speed)
        {
            speed = 0f;
            if (IsFinitePositive(currentSpeed)) speed = currentSpeed;
            else if (IsFinitePositive(previousGoalSpeed)) speed = previousGoalSpeed;
            return speed > 0f;
        }

        internal static bool IsAlreadyMovingToward(bool movingToGoal, float currentGoalX,
            float targetX, float tolerance)
        {
            return movingToGoal && IsFinite(currentGoalX) && IsFinite(targetX) &&
                IsFinite(tolerance) && tolerance >= 0f && Math.Abs(currentGoalX - targetX) <= tolerance;
        }

        internal static bool IsPendingTargetStillValid(int targetSector, int sectorCount,
            float pendingTargetX, float currentSectorCenterX, float tolerance)
        {
            return targetSector >= 0 && targetSector < sectorCount && IsFinite(pendingTargetX) &&
                IsFinite(currentSectorCenterX) && IsFinite(tolerance) && tolerance >= 0f &&
                Math.Abs(pendingTargetX - currentSectorCenterX) <= tolerance;
        }

        internal static bool ShouldPrioritizeCliffWorkers(int dockSide, bool dockPortalsDestroyed,
            bool dockSideUnsafe, bool cliffThreatActive, int cliffSide)
        {
            return (dockSide == -1 || dockSide == 1) && (cliffSide == -1 || cliffSide == 1) &&
                dockSide != cliffSide && dockPortalsDestroyed && !dockSideUnsafe &&
                cliffThreatActive;
        }

        internal static int CliffWorkerQuota(int protectedWorkerCount, float preferredShare)
        {
            if (protectedWorkerCount <= 0 || !IsFinite(preferredShare)) return 0;
            float boundedShare = Math.Max(0.5f, Math.Min(0.75f, preferredShare));
            int quota = (int)Math.Ceiling(protectedWorkerCount * boundedShare);
            return protectedWorkerCount > 1 ? Math.Min(protectedWorkerCount - 1, quota) : quota;
        }

        internal static int SelectLeastOccupiedSectorOnSide(int[] counts, IList<int> sideSigns,
            bool preferRight, int currentSector)
        {
            if (counts == null || sideSigns == null || counts.Length == 0 || counts.Length != sideSigns.Count) return -1;
            int preferredSign = preferRight ? 1 : -1;
            if (currentSector >= 0 && currentSector < counts.Length &&
                (counts[currentSector] < 0 || sideSigns[currentSector] == 0)) return -1;
            int best = -1;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] < 0) return -1;
                if (sideSigns[i] != preferredSign) continue;
                if (best < 0 || counts[i] < counts[best] ||
                    (counts[i] == counts[best] && i == currentSector)) best = i;
            }
            return best;
        }

        private static bool IsFinitePositive(float value)
        { return IsFinite(value) && value > 0f; }

        private static bool IsFinite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}

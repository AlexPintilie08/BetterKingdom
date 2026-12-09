using System;
using System.Collections.Generic;

namespace BetterKingdom.Collectors
{
    internal static class SmartOverhaulRules
    {
        internal static bool TryChooseArcherTarget(IReadOnlyList<SmartArcherTargetCandidate> candidates,
            int currentTargetId, out int selectedIndex)
        {
            selectedIndex = -1;
            if (candidates == null) return false;

            // Keep an attacking native target stable. If it is passive, an attacking
            // unclaimed threat can supersede it; otherwise keep the existing choice.
            int stableCurrent = -1;
            if (currentTargetId != 0)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    SmartArcherTargetCandidate candidate = candidates[i];
                    if (candidate.InstanceId == currentTargetId && candidate.ActiveThreat && !candidate.ClaimedByOther &&
                        Finite(candidate.DistanceSquared) && candidate.DistanceSquared >= 0f)
                    {
                        if (candidate.IsAttacking) { selectedIndex = i; return true; }
                        stableCurrent = i;
                        break;
                    }
                }
            }

            bool selectedAttacking = false;
            float selectedDistance = float.PositiveInfinity;
            bool hasAttackingCandidate = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                SmartArcherTargetCandidate candidate = candidates[i];
                if (candidate.InstanceId != 0 && candidate.ActiveThreat && candidate.IsAttacking && !candidate.ClaimedByOther &&
                    Finite(candidate.DistanceSquared) && candidate.DistanceSquared >= 0f)
                { hasAttackingCandidate = true; break; }
            }
            if (stableCurrent >= 0 && !hasAttackingCandidate)
            { selectedIndex = stableCurrent; return true; }

            for (int i = 0; i < candidates.Count; i++)
            {
                SmartArcherTargetCandidate candidate = candidates[i];
                if (candidate.InstanceId == 0 || !candidate.ActiveThreat || candidate.ClaimedByOther ||
                    !Finite(candidate.DistanceSquared) || candidate.DistanceSquared < 0f) continue;
                if (selectedIndex < 0 || (candidate.IsAttacking && !selectedAttacking) ||
                    (candidate.IsAttacking == selectedAttacking && candidate.DistanceSquared < selectedDistance))
                {
                    selectedIndex = i;
                    selectedAttacking = candidate.IsAttacking;
                    selectedDistance = candidate.DistanceSquared;
                }
            }
            if (selectedIndex >= 0) return true;
            selectedIndex = stableCurrent;
            return stableCurrent >= 0;
        }

        internal static bool TryBuildArcherWallSlots(float wallX, bool leftWall, float innerBoundaryX,
            int count, float colliderHalfWidth, float nativeClearance, float nativeSpacing, out float[] slots)
        {
            slots = Array.Empty<float>();
            if (count <= 0 || !Finite(wallX) || !Finite(innerBoundaryX) || !Finite(colliderHalfWidth) ||
                !Finite(nativeClearance) || !Finite(nativeSpacing) || colliderHalfWidth < 0f ||
                nativeClearance < 0f || nativeSpacing <= 0f) return false;
            float direction = leftWall ? 1f : -1f;
            float available = (innerBoundaryX - wallX) * direction;
            float first = colliderHalfWidth + nativeClearance;
            if (available <= 0f || first + (count - 1) * nativeSpacing > available) return false;

            var result = new float[count];
            for (int i = 0; i < count; i++)
                result[i] = wallX + direction * (first + i * nativeSpacing);
            slots = result;
            return true;
        }

        internal static bool TryBuildKnightEscortSlots(float knightX, bool advancingRight, int count,
            float trailingDistance, float spacing, float safeLeft, float safeRight, out float[] slots)
        {
            slots = Array.Empty<float>();
            if (count <= 0 || !Finite(knightX) || !Finite(trailingDistance) || !Finite(spacing) ||
                !Finite(safeLeft) || !Finite(safeRight) || trailingDistance < 0f || spacing <= 0f || safeLeft > safeRight)
                return false;
            float direction = advancingRight ? -1f : 1f;
            var result = new float[count];
            for (int i = 0; i < count; i++)
            {
                float x = knightX + direction * (trailingDistance + i * spacing);
                if (x < safeLeft || x > safeRight) return false;
                result[i] = x;
            }
            slots = result;
            return true;
        }

        internal static bool TryChooseWork(IReadOnlyList<SmartWorkCandidate> candidates, float workerX,
            float maximumDistance, out int selectedIndex)
        {
            selectedIndex = -1;
            if (candidates == null || !Finite(workerX) || !Finite(maximumDistance) || maximumDistance <= 0f)
                return false;

            bool selectedRepair = false;
            float selectedSeverity = -1f;
            float selectedOccupancy = float.PositiveInfinity;
            float selectedDistance = float.PositiveInfinity;
            for (int i = 0; i < candidates.Count; i++)
            {
                SmartWorkCandidate candidate = candidates[i];
                if (!candidate.Available || candidate.Capacity <= candidate.Assigned || !Finite(candidate.X)) continue;
                float distance = Math.Abs(candidate.X - workerX);
                if (distance > maximumDistance) continue;
                bool repair = candidate.Kind == SmartWorkKind.WallRepair;
                float severity = repair ? Clamp01(candidate.DamageRatio) : 0f;
                float occupancy = candidate.Capacity <= 0 ? 1f :
                    (float)Math.Max(0, candidate.Assigned) / candidate.Capacity;
                if (selectedIndex < 0 ||
                    (repair && !selectedRepair) ||
                    (repair == selectedRepair && repair && severity > selectedSeverity) ||
                    (repair == selectedRepair && (!repair || severity == selectedSeverity) && occupancy < selectedOccupancy) ||
                    (repair == selectedRepair && (!repair || severity == selectedSeverity) && occupancy == selectedOccupancy && distance < selectedDistance))
                {
                    selectedIndex = i;
                    selectedRepair = repair;
                    selectedSeverity = severity;
                    selectedOccupancy = occupancy;
                    selectedDistance = distance;
                }
            }
            return selectedIndex >= 0;
        }

        internal static bool TryExpandKnightEscortRange(float minimum, float maximum, float multiplier,
            out float expandedMinimum, out float expandedMaximum)
        {
            expandedMinimum = minimum;
            expandedMaximum = maximum;
            if (!Finite(minimum) || !Finite(maximum) || !Finite(multiplier) || minimum < 0f ||
                maximum <= minimum || multiplier < 1f || multiplier > 2f) return false;
            float expanded = minimum + (maximum - minimum) * multiplier;
            if (!Finite(expanded) || expanded <= minimum) return false;
            expandedMaximum = expanded;
            return true;
        }

        internal static float WorkerNoCandidateBackoff(float normalInterval)
        {
            if (!Finite(normalInterval) || normalInterval <= 0f) return 8f;
            return Math.Max(8f, Math.Min(30f, normalInterval * 2f));
        }

        internal static float Clamp01(float value)
        { return !Finite(value) ? 0f : Math.Max(0f, Math.Min(1f, value)); }

        internal static bool TryScalePositive(float baseline, float multiplier, float minMultiplier,
            float maxMultiplier, out float value)
        {
            value = baseline;
            if (!Finite(baseline) || baseline <= 0f || !Finite(multiplier) ||
                multiplier < minMultiplier || multiplier > maxMultiplier) return false;
            float scaled = baseline * multiplier;
            if (!Finite(scaled) || scaled <= 0f) return false;
            value = scaled;
            return true;
        }

        internal static bool TryScaleHitPoints(int baseline, float multiplier, out int value)
        {
            value = baseline;
            if (baseline <= 0 || !Finite(multiplier) || multiplier < 1f || multiplier > 3f) return false;
            double scaled = Math.Ceiling((double)baseline * multiplier);
            if (scaled > int.MaxValue) return false;
            value = (int)scaled;
            return true;
        }

        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }

    internal struct SmartArcherTargetCandidate
    {
        internal int InstanceId;
        internal bool ActiveThreat;
        internal bool IsAttacking;
        internal float DistanceSquared;
        internal bool ClaimedByOther;
    }

    internal enum SmartWorkKind
    {
        Construction = 0,
        WallRepair = 1
    }

    internal struct SmartWorkCandidate
    {
        internal SmartWorkKind Kind;
        internal float X;
        internal float DamageRatio;
        internal int Assigned;
        internal int Capacity;
        internal bool Available;
    }

    internal static class StatueEnhancementRules
    {
        internal static bool IsActivated(int status, int activatedStatus)
        { return status == activatedStatus; }

        internal static bool TryApplyWorkTimeBonus(float baseline, float multiplier, out float result)
        { return SmartOverhaulRules.TryScalePositive(baseline, multiplier, 0.5f, 1f, out result); }

        internal static bool TryApplyWallHitPointBonus(int baseline, float multiplier, out int result)
        { return SmartOverhaulRules.TryScaleHitPoints(baseline, multiplier, out result); }

        internal static float ClampAccuracy(float accuracy)
        { return SmartOverhaulRules.Clamp01(accuracy); }
    }
}

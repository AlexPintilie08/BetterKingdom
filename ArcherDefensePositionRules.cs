using System;

namespace BetterKingdom.Collectors
{
    /// <summary>Pure geometry guard for the native Archer wall-target result.</summary>
    internal static class ArcherDefensePositionRules
    {
        private const int SearchSteps = 32;
        internal const int SharedDefensePositionCount = 3;
        internal const float SharedDefensePositionSpacing = 0.16f;

        internal static int GetSharedDefensePositionIndex(int archerInstanceId)
        {
            // Unity instance IDs can be negative. Convert unsigned so int.MinValue is safe too.
            return (int)(unchecked((uint)archerInstanceId) % SharedDefensePositionCount);
        }

        /// <summary>
        /// Rewrites the native guard slot as a single safe front-row position. The native
        /// target formula consumes both guard depth and the per-Archer random offset, so
        /// normalizing depth alone is insufficient. The replacement offset preserves the
        /// native minimum wall standoff and adds only the extra distance required by the
        /// measured solid-collider boundary.
        /// </summary>
        internal static bool TryPlanNativeGuardSlot(float guardAnchorX, float wallInteriorEdgeX,
            float physicalBoundaryX, float kingdomCenterX, float minimumWallDistance,
            float unitSpacingAtWall, int originalDepth, float originalRandomOffset,
            bool rightSide, out int normalizedDepth, out float normalizedRandomOffset,
            out float targetX)
        {
            normalizedDepth = originalDepth;
            normalizedRandomOffset = originalRandomOffset;
            targetX = 0f;
            int sideSign = rightSide ? 1 : -1;
            if (!Finite(guardAnchorX) || !Finite(wallInteriorEdgeX) ||
                !Finite(physicalBoundaryX) || !Finite(kingdomCenterX) ||
                !Finite(minimumWallDistance) || minimumWallDistance <= 0f ||
                !Finite(unitSpacingAtWall) || unitSpacingAtWall <= 0f ||
                originalDepth < 0 || !Finite(originalRandomOffset)) return false;

            if (!TryResolveSharedNearBoundary(guardAnchorX, minimumWallDistance,
                    physicalBoundaryX, kingdomCenterX, sideSign, out float safeTarget)) return false;
            if (!IsBetweenCenterAndWall(kingdomCenterX, safeTarget, wallInteriorEdgeX, rightSide)) return false;

            float targetDistance = sideSign * (guardAnchorX - safeTarget);
            if (!Finite(targetDistance) || targetDistance + 0.001f < minimumWallDistance) return false;
            float replacementOffset = Math.Max(0f, targetDistance - minimumWallDistance);
            float reconstructed = ComputeNativeGuardTargetX(guardAnchorX, sideSign, 0,
                unitSpacingAtWall, minimumWallDistance, replacementOffset);
            if (!Finite(replacementOffset) || !Finite(reconstructed) || Math.Abs(reconstructed - safeTarget) > 0.001f)
                return false;

            normalizedDepth = 0;
            normalizedRandomOffset = replacementOffset;
            targetX = reconstructed;
            return true;
        }

        internal static float ComputeNativeGuardTargetX(float guardAnchorX, int sideSign, int guardDepth,
            float unitSpacingAtWall, float minimumWallDistance, float guardRandomOffset)
        {
            if (sideSign != -1 && sideSign != 1) return float.NaN;
            return guardAnchorX - sideSign *
                (guardDepth * unitSpacingAtWall + minimumWallDistance + guardRandomOffset);
        }

        internal static bool IsWallDefenseOwner(int nativeState, int wallState, int standState,
            bool nativeNeedsWallReturn, bool nativeKingdomIsSafe)
        {
            return nativeState == wallState ||
                (nativeState == standState && (nativeNeedsWallReturn || !nativeKingdomIsSafe));
        }

        internal static bool TryComputePhysicalBoundary(float wallMinX, float wallMaxX,
            float bodyMinOffsetX, float bodyMaxOffsetX, float contactOffset, float centerX,
            int sideSign, out float boundaryX, out float bodyPitch)
        {
            boundaryX = bodyPitch = 0f;
            if (!Finite(wallMinX) || !Finite(wallMaxX) || wallMaxX <= wallMinX ||
                !Finite(bodyMinOffsetX) || !Finite(bodyMaxOffsetX) || bodyMaxOffsetX <= bodyMinOffsetX ||
                !Finite(contactOffset) || contactOffset < 0f || !Finite(centerX) ||
                (sideSign != -1 && sideSign != 1)) return false;
            boundaryX = sideSign > 0
                ? wallMinX - bodyMaxOffsetX - contactOffset
                : wallMaxX - bodyMinOffsetX + contactOffset;
            bodyPitch = bodyMaxOffsetX - bodyMinOffsetX + 2f * contactOffset;
            return Finite(boundaryX) && Finite(bodyPitch) && bodyPitch > 0f &&
                (sideSign > 0 ? boundaryX > centerX : boundaryX < centerX);
        }

        internal static bool TryResolveSharedNearBoundary(float nativeGuardAnchorX,
            float nativeMinimumWallDistance, float physicalBoundaryX, float centerX,
            int sideSign, out float nearBoundaryX)
        {
            nearBoundaryX = 0f;
            if (!Finite(nativeGuardAnchorX) || !Finite(nativeMinimumWallDistance) ||
                nativeMinimumWallDistance <= 0f || !Finite(physicalBoundaryX) || !Finite(centerX) ||
                (sideSign != -1 && sideSign != 1)) return false;
            // Preserve the native front row's ballistic standoff; remove only guard depth and
            // per-Archer random spread. Physical clearance may require a deeper position.
            float frontRowX = nativeGuardAnchorX - sideSign * nativeMinimumWallDistance;
            nearBoundaryX = sideSign > 0 ? Math.Min(frontRowX, physicalBoundaryX)
                : Math.Max(frontRowX, physicalBoundaryX);
            return Finite(nearBoundaryX) &&
                (sideSign > 0 ? nearBoundaryX > centerX : nearBoundaryX < centerX);
        }

        internal static bool TrySelectNormalShotRange(float boostedNativeRange,
            float normalMagnitude, float signedNativeGravity, out float range)
        {
            range = 0f;
            if (!Finite(boostedNativeRange) || boostedNativeRange <= 0f ||
                !Finite(normalMagnitude) || normalMagnitude <= 0f ||
                !Finite(signedNativeGravity) || signedNativeGravity >= 0f) return false;
            float normalRange = normalMagnitude * normalMagnitude / -signedNativeGravity;
            if (!Finite(normalRange) || normalRange <= 0f) return false;
            range = Math.Min(boostedNativeRange, normalRange);
            return true;
        }

        internal static bool HasArrived(float actualX, float targetX, float nativePositionEpsilon)
        {
            return Finite(actualX) && Finite(targetX) && Finite(nativePositionEpsilon) &&
                nativePositionEpsilon > 0f && Math.Abs(actualX - targetX) <= nativePositionEpsilon;
        }

        internal static bool TryFindProtectedTarget(float kingdomCenterX, float wallX, float nativeTargetX,
            bool rightSide, Func<float, bool> isWithinIntactWalls, out float protectedTargetX)
        {
            protectedTargetX = 0f;
            if (isWithinIntactWalls == null || !Finite(kingdomCenterX) || !Finite(wallX) || !Finite(nativeTargetX))
                return false;

            if (rightSide)
            {
                if (!(kingdomCenterX < wallX && nativeTargetX > wallX)) return false;
            }
            else if (!(nativeTargetX < wallX && wallX < kingdomCenterX))
            {
                return false;
            }

            if (!isWithinIntactWalls(kingdomCenterX) || isWithinIntactWalls(nativeTargetX)) return false;

            float inside = kingdomCenterX;
            float outside = nativeTargetX;
            for (int i = 0; i < SearchSteps; i++)
            {
                float midpoint = inside + ((outside - inside) * 0.5f);
                if (midpoint == inside || midpoint == outside) break;
                if (isWithinIntactWalls(midpoint)) inside = midpoint;
                else outside = midpoint;
            }

            if (!Finite(inside) || !isWithinIntactWalls(inside)) return false;
            if (rightSide)
            {
                if (inside < kingdomCenterX || inside > wallX) return false;
            }
            else if (inside > kingdomCenterX || inside < wallX)
            {
                return false;
            }

            protectedTargetX = inside;
            return true;
        }

        internal static bool TryFindColliderClearTarget(float kingdomCenterX, float colliderClearBoundaryX,
            bool rightSide, Func<float, bool> isWithinIntactWalls, out float protectedTargetX)
        {
            protectedTargetX = 0f;
            if (isWithinIntactWalls == null || !Finite(kingdomCenterX) ||
                !Finite(colliderClearBoundaryX) ||
                (rightSide ? colliderClearBoundaryX <= kingdomCenterX : colliderClearBoundaryX >= kingdomCenterX) ||
                !isWithinIntactWalls(kingdomCenterX)) return false;

            float inside = kingdomCenterX;
            float boundary = colliderClearBoundaryX;
            if (isWithinIntactWalls(boundary))
            {
                protectedTargetX = boundary;
                return true;
            }

            // Stay within the physically-clear interval. This search only finds the
            // nearest point that also passes the game's intact-wall containment rule.
            for (int i = 0; i < SearchSteps; i++)
            {
                float midpoint = inside + ((boundary - inside) * 0.5f);
                if (midpoint == inside || midpoint == boundary) break;
                if (isWithinIntactWalls(midpoint)) inside = midpoint;
                else boundary = midpoint;
            }

            if (!Finite(inside) || !isWithinIntactWalls(inside)) return false;
            protectedTargetX = inside;
            return true;
        }

        internal static bool IsColliderClear(float rootX, float clearBoundaryX, bool rightSide)
        {
            if (!Finite(rootX) || !Finite(clearBoundaryX)) return false;
            return rightSide ? rootX <= clearBoundaryX : rootX >= clearBoundaryX;
        }

        internal static bool IsBetweenCenterAndWall(float centerX, float targetX, float wallX, bool rightSide)
        {
            if (!Finite(centerX) || !Finite(targetX) || !Finite(wallX)) return false;
            return rightSide
                ? centerX < targetX && targetX < wallX
                : wallX < targetX && targetX < centerX;
        }

        /// <summary>
        /// Assigns Archers to a small reusable set of shared anchors immediately behind the
        /// measured wall-clearance boundary. Anchor count and spread depend only on safe firing
        /// geometry, never on population, collider width, guard depth, or an Archer capacity.
        /// </summary>
        internal static bool TryPlanSharedWallTarget(float nearBoundaryX, float wallOuterEdgeX,
            float threatX, bool hasObservedThreat, float arrowOriginOffsetX, float nativeProjectileRange,
            int guardSideSign, int stablePositionIndex, float kingdomCenterX,
            Func<float, bool> isWithinIntactWalls, out float targetX, out float safeMinX,
            out float effectiveMaxX, out int uniquePositionCount)
        {
            targetX = safeMinX = effectiveMaxX = 0f;
            uniquePositionCount = 0;
            if (isWithinIntactWalls == null || !Finite(nearBoundaryX) || !Finite(wallOuterEdgeX) ||
                !Finite(threatX) || !Finite(arrowOriginOffsetX) || !Finite(nativeProjectileRange) ||
                nativeProjectileRange <= 0f || (guardSideSign != -1 && guardSideSign != 1) ||
                stablePositionIndex < 0 || stablePositionIndex >= SharedDefensePositionCount || !Finite(kingdomCenterX))
                return false;

            bool geometryValid = guardSideSign > 0
                ? kingdomCenterX < nearBoundaryX && nearBoundaryX < wallOuterEdgeX
                : kingdomCenterX > nearBoundaryX && nearBoundaryX > wallOuterEdgeX;
            if (!geometryValid || !isWithinIntactWalls(nearBoundaryX) || !isWithinIntactWalls(kingdomCenterX))
                return false;

            float effectiveThreatX = hasObservedThreat ? threatX : wallOuterEdgeX;
            if (hasObservedThreat && (guardSideSign > 0
                    ? effectiveThreatX < wallOuterEdgeX
                    : effectiveThreatX > wallOuterEdgeX))
                return false;

            // Native ArrowAttack.Range is the projectile's configured flat-ground maximum.
            // Account for the attack's actual directional origin offset when converting it to
            // an inward root-position boundary.
            float farBoundaryX = effectiveThreatX - guardSideSign * (nativeProjectileRange + arrowOriginOffsetX);
            if (!Finite(farBoundaryX)) return false;
            if (guardSideSign > 0)
                farBoundaryX = Math.Max(kingdomCenterX, Math.Min(nearBoundaryX, farBoundaryX));
            else
                farBoundaryX = Math.Min(kingdomCenterX, Math.Max(nearBoundaryX, farBoundaryX));

            if (guardSideSign > 0 ? farBoundaryX > nearBoundaryX : farBoundaryX < nearBoundaryX)
                return false;
            if (!isWithinIntactWalls(farBoundaryX)) return false;

            float rangeIntervalWidth = Math.Abs(nearBoundaryX - farBoundaryX);
            int geometryLimitedPositionCount = (int)Math.Floor(
                (rangeIntervalWidth + 0.0001f) / SharedDefensePositionSpacing) + 1;
            uniquePositionCount = Math.Min(SharedDefensePositionCount,
                Math.Max(1, geometryLimitedPositionCount));
            int sharedPositionIndex = stablePositionIndex % uniquePositionCount;
            targetX = nearBoundaryX - guardSideSign * sharedPositionIndex * SharedDefensePositionSpacing;
            safeMinX = Math.Min(nearBoundaryX, farBoundaryX);
            effectiveMaxX = Math.Max(nearBoundaryX, farBoundaryX);
            if (!Finite(targetX) || targetX < safeMinX || targetX > effectiveMaxX ||
                !isWithinIntactWalls(targetX)) return false;

            // The native range defines the conservative interval; live-target trajectory
            // feasibility is separately checked by ArrowAttack.BestShot in the runtime hook.
            float shotOriginX = targetX + guardSideSign * arrowOriginOffsetX;
            return Finite(shotOriginX) &&
                Math.Abs(effectiveThreatX - shotOriginX) <= nativeProjectileRange + 0.0001f;
        }

        internal static bool ShouldReplanDefensiveGoal(bool positionSafe, bool movingToGoal, bool goalSafe)
        {
            if (movingToGoal && goalSafe) return false;
            return !positionSafe || movingToGoal;
        }

        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}

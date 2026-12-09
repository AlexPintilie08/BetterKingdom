using System;
using System.Collections.Generic;

namespace BetterKingdom.Collectors
{
    internal struct PlacementGeometrySpan
    {
        internal readonly float Left;
        internal readonly float Right;
        internal readonly float Top;
        internal readonly bool IsTrigger;

        internal PlacementGeometrySpan(float left, float right, float top, bool isTrigger)
        { Left = left; Right = right; Top = top; IsTrigger = isTrigger; }
    }

    internal static class CollectorRules
    {
        internal static int BankBudgetQuote(int bankCoins, int reserve, int dailyCap)
        {
            int surplus = Math.Max(0, Math.Max(0, bankCoins) - Math.Max(0, reserve));
            return Math.Min(surplus, Math.Max(0, dailyCap));
        }

        internal static int BankBudgetAvailable(int bankCoins, int reserve, int dailyCap, int spentToday,
            int purchasesToday, int maximumPurchases)
        {
            if (bankCoins < 0 || reserve < 0 || dailyCap < 0 || spentToday < 0 ||
                purchasesToday < 0 || maximumPurchases < 0 || purchasesToday >= maximumPurchases)
                return 0;
            int dailyRemainder = Math.Max(0, dailyCap - spentToday);
            return Math.Min(BankBudgetQuote(bankCoins, reserve, dailyCap), dailyRemainder);
        }

        internal static bool IsProtectedPlacementEligible(
            float x, float segmentLeft, float segmentRight, float kingdomCenter, float halfWidth,
            bool groundFound, bool footprintClear, bool protectedAtCenter,
            bool protectedAtLeftEdge, bool protectedAtRightEdge)
        {
            if (!Finite(x) || !Finite(segmentLeft) || !Finite(segmentRight) ||
                !Finite(kingdomCenter) || !Finite(halfWidth) || halfWidth <= 0f ||
                segmentLeft >= segmentRight || x - halfWidth < segmentLeft || x + halfWidth > segmentRight)
                return false;
            if (Math.Abs(x - kingdomCenter) <= halfWidth) return false;
            return groundFound && footprintClear && protectedAtCenter && protectedAtLeftEdge && protectedAtRightEdge;
        }

        internal static bool TryFindContinuousGroundLevel(float left, float right,
            IList<PlacementGeometrySpan> spans, float tolerance, out float groundY)
        {
            groundY = 0f;
            if (!Finite(left) || !Finite(right) || left >= right || spans == null ||
                !Finite(tolerance) || tolerance < 0f) return false;

            for (int seed = 0; seed < spans.Count; seed++)
            {
                PlacementGeometrySpan first = spans[seed];
                if (first.IsTrigger || !Finite(first.Left) || !Finite(first.Right) ||
                    !Finite(first.Top) || first.Left >= first.Right) continue;

                float cursor = left;
                bool advanced;
                do
                {
                    advanced = false;
                    float furthest = cursor;
                    for (int i = 0; i < spans.Count; i++)
                    {
                        PlacementGeometrySpan span = spans[i];
                        if (span.IsTrigger || !Finite(span.Left) || !Finite(span.Right) ||
                            !Finite(span.Top) || Math.Abs(span.Top - first.Top) > tolerance ||
                            span.Right <= cursor || span.Left > cursor + tolerance) continue;
                        if (span.Right > furthest) furthest = span.Right;
                    }
                    if (furthest > cursor)
                    { cursor = furthest; advanced = true; }
                }
                while (advanced && cursor < right - tolerance);

                if (cursor >= right - tolerance)
                { groundY = first.Top; return true; }
            }
            return false;
        }

        internal static List<float> BuildPlacementCandidates(float segmentLeft, float segmentRight,
            float preferredX, float halfWidth, IList<PlacementGeometrySpan> groundSpans,
            IList<PlacementGeometrySpan> blockerSpans, float clearance)
        {
            var result = new List<float>();
            if (!Finite(segmentLeft) || !Finite(segmentRight) || !Finite(preferredX) ||
                !Finite(halfWidth) || !Finite(clearance) || halfWidth <= 0f || clearance < 0f ||
                segmentLeft >= segmentRight) return result;

            float minX = segmentLeft + halfWidth;
            float maxX = segmentRight - halfWidth;
            if (minX > maxX) return result;

            AddCandidate(result, minX, minX, maxX, clearance);
            AddCandidate(result, maxX, minX, maxX, clearance);
            AddCandidate(result, Clamp(preferredX, minX, maxX), minX, maxX, clearance);

            if (groundSpans != null)
            {
                var orderedGround = new List<PlacementGeometrySpan>();
                for (int i = 0; i < groundSpans.Count; i++)
                {
                    PlacementGeometrySpan span = groundSpans[i];
                    if (!span.IsTrigger && Finite(span.Left) && Finite(span.Right) && Finite(span.Top) && span.Left < span.Right)
                        orderedGround.Add(span);
                }
                orderedGround.Sort((a, b) =>
                {
                    int level = a.Top.CompareTo(b.Top);
                    return level != 0 ? level : a.Left.CompareTo(b.Left);
                });
                int start = 0;
                while (start < orderedGround.Count)
                {
                    float level = orderedGround[start].Top;
                    float componentLeft = orderedGround[start].Left;
                    float componentRight = orderedGround[start].Right;
                    int next = start + 1;
                    while (next < orderedGround.Count && Math.Abs(orderedGround[next].Top - level) <= clearance)
                    {
                        PlacementGeometrySpan span = orderedGround[next];
                        if (span.Left <= componentRight + clearance)
                            componentRight = Math.Max(componentRight, span.Right);
                        else
                        {
                            AddGroundComponentCandidates(result, componentLeft, componentRight, minX, maxX, halfWidth, clearance);
                            componentLeft = span.Left;
                            componentRight = span.Right;
                        }
                        next++;
                    }
                    AddGroundComponentCandidates(result, componentLeft, componentRight, minX, maxX, halfWidth, clearance);
                    start = next;
                }
            }

            if (blockerSpans != null)
                for (int i = 0; i < blockerSpans.Count; i++)
                {
                    PlacementGeometrySpan span = blockerSpans[i];
                    if (span.IsTrigger || !Finite(span.Left) || !Finite(span.Right) || span.Left >= span.Right) continue;
                    AddCandidate(result, span.Left - halfWidth - clearance, minX, maxX, clearance);
                    AddCandidate(result, span.Right + halfWidth + clearance, minX, maxX, clearance);
                }

            result.Sort((a, b) =>
            {
                int distance = Math.Abs(a - preferredX).CompareTo(Math.Abs(b - preferredX));
                return distance != 0 ? distance : a.CompareTo(b);
            });
            return result;
        }

        internal static bool IsBlockedByGeometry(float x, float halfWidth,
            IList<PlacementGeometrySpan> blockerSpans, float clearance)
        {
            if (!Finite(x) || !Finite(halfWidth) || halfWidth <= 0f ||
                !Finite(clearance) || clearance < 0f || blockerSpans == null) return true;
            float left = x - halfWidth;
            float right = x + halfWidth;
            for (int i = 0; i < blockerSpans.Count; i++)
            {
                PlacementGeometrySpan span = blockerSpans[i];
                if (span.IsTrigger || !Finite(span.Left) || !Finite(span.Right) || span.Left >= span.Right) continue;
                if (left < span.Right - clearance && right > span.Left + clearance) return true;
            }
            return false;
        }

        private static void AddCandidate(List<float> values, float candidate, float minX,
            float maxX, float clearance)
        {
            if (!Finite(candidate) || candidate < minX || candidate > maxX) return;
            float duplicateTolerance = Math.Max(0.0001f, clearance * 0.25f);
            for (int i = 0; i < values.Count; i++)
                if (Math.Abs(values[i] - candidate) <= duplicateTolerance) return;
            values.Add(candidate);
        }

        private static void AddGroundComponentCandidates(List<float> values, float left, float right,
            float minX, float maxX, float halfWidth, float clearance)
        {
            float componentMin = left + halfWidth;
            float componentMax = right - halfWidth;
            if (componentMin > componentMax) return;
            AddCandidate(values, componentMin, minX, maxX, clearance);
            AddCandidate(values, componentMax, minX, maxX, clearance);
            AddCandidate(values, componentMin + (componentMax - componentMin) * 0.5f, minX, maxX, clearance);
        }

        private static float Clamp(float value, float minimum, float maximum)
        { return Math.Max(minimum, Math.Min(maximum, value)); }

        internal static bool TryReserveUniqueAssignment(int collectorIdentity, string sectorKey,
            HashSet<int> assignedCollectors, HashSet<string> assignedSectors)
        {
            if (collectorIdentity <= 0 || string.IsNullOrWhiteSpace(sectorKey) ||
                assignedCollectors == null || assignedSectors == null ||
                assignedCollectors.Contains(collectorIdentity) || assignedSectors.Contains(sectorKey))
                return false;
            assignedCollectors.Add(collectorIdentity);
            assignedSectors.Add(sectorKey);
            return true;
        }

        internal static bool CanAcquireCoinClaim(int coinInstanceId, int collectorInstanceId, int currentOwnerId)
        {
            return coinInstanceId != 0 && collectorInstanceId != 0 &&
                (currentOwnerId == 0 || currentOwnerId == collectorInstanceId);
        }

        internal static bool CanReleaseCoinClaim(int currentOwnerId, int requestingCollectorId)
        {
            return requestingCollectorId != 0 && currentOwnerId == requestingCollectorId;
        }

        internal static long PackCoinClaimState(int coinInstanceId, int collectorInstanceId)
        {
            if (coinInstanceId == 0 || collectorInstanceId == 0) return 0L;
            return ((long)collectorInstanceId << 32) | (uint)coinInstanceId;
        }

        internal static bool TryUnpackCoinClaimState(long state, out int coinInstanceId, out int collectorInstanceId)
        {
            coinInstanceId = unchecked((int)(uint)state);
            collectorInstanceId = unchecked((int)(state >> 32));
            return state != 0L && coinInstanceId != 0 && collectorInstanceId != 0;
        }

        internal static bool IsEligibleWildlifeCoin(bool isCoin, bool unpicked, bool settled,
            bool wildlifeSource, bool insideAssignedSector, bool daytime, bool kingdomSafe)
        {
            return isCoin && unpicked && settled && wildlifeSource && insideAssignedSector && daytime && kingdomSafe;
        }

        internal static bool IsTransactionConserved(long gross, long commissionDue, long commissionDeposited,
            long netDue, long netPaid)
        {
            if (gross < 0 || commissionDue < 0 || commissionDeposited < 0 || netDue < 0 || netPaid < 0)
                return false;
            try { return gross == checked(commissionDue + commissionDeposited + netDue + netPaid); }
            catch (OverflowException) { return false; }
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}

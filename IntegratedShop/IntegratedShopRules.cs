using System;
using System.Collections.Generic;

namespace BetterKingdom.Collectors.IntegratedShop
{
    internal readonly struct CandidateSegment
    {
        internal readonly float Left;
        internal readonly float Right;
        internal readonly bool LeftIntact;
        internal readonly bool RightIntact;
        internal readonly int LeftAge;
        internal readonly int RightAge;

        internal CandidateSegment(float left, float right, bool leftIntact, bool rightIntact,
            int leftAge, int rightAge)
        {
            Left = left;
            Right = right;
            LeftIntact = leftIntact;
            RightIntact = rightIntact;
            LeftAge = leftAge;
            RightAge = rightAge;
        }
    }

    internal readonly struct PlacementBlocker
    {
        internal readonly float Left;
        internal readonly float Right;

        internal PlacementBlocker(float left, float right)
        {
            Left = left;
            Right = right;
        }
    }

    public sealed class ShopRecord
    {
        public string CampaignKey { get; set; } = "";
        public int Island { get; set; } = -1;
        public float X { get; set; }
        public float Y { get; set; }
        public bool HasPosition { get; set; }
        public int PlacementPolicyVersion { get; set; }
        public int PurchasedCount { get; set; }
    }

    internal static class CollectorShopPurchaseRules
    {
        internal const int Price = 4;
        internal const int InitialStock = 4;

        internal static int RemainingStock(int purchasedCount)
        {
            if (purchasedCount < 0 || purchasedCount > InitialStock) return 0;
            return InitialStock - purchasedCount;
        }

        internal static bool CanAfford(int walletCoins, int remainingStock)
        { return walletCoins >= Price && remainingStock > 0; }

        internal static bool CanEnable(bool requested, bool singlePlayer, bool sidecarReady,
            bool recruitmentReady, bool sectorAIReady, bool coinCollectionReady,
            bool nativeToolTemplateReady, bool noExternalPrototype, int purchasedCount)
        {
            return requested && singlePlayer && sidecarReady && recruitmentReady && sectorAIReady &&
                coinCollectionReady && nativeToolTemplateReady && noExternalPrototype &&
                purchasedCount >= 0 && purchasedCount <= InitialStock;
        }

        internal static bool TryRecordPurchase(int purchasedCount, int itemInstanceId,
            ISet<int> processedItems, out int nextPurchasedCount)
        {
            nextPurchasedCount = purchasedCount;
            // Unity IL2CPP runtime instance IDs are signed; live Droppable IDs can be negative.
            if (processedItems == null || itemInstanceId == 0 || purchasedCount < 0 ||
                purchasedCount >= InitialStock || !processedItems.Add(itemInstanceId)) return false;
            nextPurchasedCount = purchasedCount + 1;
            return true;
        }
    }

    internal static class IntegratedShopRules
    {
        internal enum IdentityTransition { None, CampaignOrIslandChanged, SceneInstanceChanged }

        internal static IdentityTransition CompareIdentity(string current, int currentScene,
            string next, int nextScene)
        {
            if (string.IsNullOrEmpty(current) || !string.Equals(current, next, StringComparison.Ordinal))
                return IdentityTransition.CampaignOrIslandChanged;
            return currentScene == nextScene ? IdentityTransition.None : IdentityTransition.SceneInstanceChanged;
        }

        internal static string IslandIdentity(string campaignKey, int island)
        {
            if (string.IsNullOrWhiteSpace(campaignKey) || island < 0) return null;
            return campaignKey + ":land:" + island.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        internal static bool UpgradeSavedPlacementPolicy(ShopRecord record, int currentVersion)
        {
            if (record == null || currentVersion <= 0 || record.PlacementPolicyVersion >= currentVersion) return false;
            // Older releases persisted a coordinate before applying current live geometry ranking.
            // Drop that coordinate once on policy migration so the new policy picks the nearest
            // eligible right-side interval (and then the left-side fallback) from native geometry.
            record.HasPosition = false;
            record.X = 0f;
            record.Y = 0f;
            record.PlacementPolicyVersion = currentVersion;
            return true;
        }

        internal static bool IsEligible(CandidateSegment segment, float x, float center,
            float halfWidth, bool ground, bool clear, int stoneAge)
        {
            if (!Finite(segment.Left) || !Finite(segment.Right) || !Finite(x) || !Finite(center) ||
                !Finite(halfWidth) || halfWidth <= 0f || segment.Left >= segment.Right ||
                x - halfWidth < segment.Left || x + halfWidth > segment.Right) return false;
            if (!segment.LeftIntact || !segment.RightIntact ||
                segment.LeftAge < stoneAge || segment.RightAge < stoneAge) return false;
            if (Math.Abs(x - center) <= halfWidth) return false;
            return ground && clear;
        }

        internal static List<float> CandidateXs(IList<CandidateSegment> segments, float center,
            float halfWidth, IList<PlacementBlocker> blockers)
        {
            var result = new List<float>();
            if (segments == null || !Finite(center) || !Finite(halfWidth) || halfWidth <= 0f) return result;
            for (int i = 0; i < segments.Count; i++)
            {
                CandidateSegment s = segments[i];
                if (!Finite(s.Left) || !Finite(s.Right) || s.Left >= s.Right ||
                    !s.LeftIntact || !s.RightIntact || s.Right - s.Left < halfWidth * 2f) continue;

                var free = new List<FreeInterval> { new FreeInterval(s.Left + halfWidth, s.Right - halfWidth) };
                if (blockers != null)
                {
                    for (int b = 0; b < blockers.Count && free.Count > 0; b++)
                    {
                        PlacementBlocker blocker = blockers[b];
                        if (!Finite(blocker.Left) || !Finite(blocker.Right) || blocker.Left >= blocker.Right) continue;

                        // Keep a gap equal to half of this building's measured world-space width.
                        float forbiddenLeft = blocker.Left - halfWidth * 2f;
                        float forbiddenRight = blocker.Right + halfWidth * 2f;
                        var remaining = new List<FreeInterval>();
                        for (int f = 0; f < free.Count; f++)
                        {
                            FreeInterval interval = free[f];
                            if (forbiddenRight <= interval.Left || forbiddenLeft >= interval.Right)
                            {
                                remaining.Add(interval);
                                continue;
                            }
                            if (forbiddenLeft > interval.Left)
                                remaining.Add(new FreeInterval(interval.Left, Math.Min(forbiddenLeft, interval.Right)));
                            if (forbiddenRight < interval.Right)
                                remaining.Add(new FreeInterval(Math.Max(forbiddenRight, interval.Left), interval.Right));
                        }
                        free = remaining;
                    }
                }

                for (int f = 0; f < free.Count; f++)
                {
                    FreeInterval interval = free[f];
                    if (interval.Left > interval.Right) continue;
                    AddUnique(result, interval.Left);
                    AddUnique(result, interval.Right);
                    AddUnique(result, interval.Left + (interval.Right - interval.Left) * 0.5f);
                }
            }
            result.Sort((a, b) =>
            {
                int sideA = a > center ? 0 : 1;
                int sideB = b > center ? 0 : 1;
                int side = sideA.CompareTo(sideB);
                if (side != 0) return side;
                int distance = Math.Abs(a - center).CompareTo(Math.Abs(b - center));
                return distance != 0 ? distance : a.CompareTo(b);
            });
            return result;
        }

        internal static bool HasMeasuredShopClearance(float x, float halfWidth, PlacementBlocker blocker)
        {
            if (!Finite(x) || !Finite(halfWidth) || halfWidth <= 0f ||
                !Finite(blocker.Left) || !Finite(blocker.Right) || blocker.Left >= blocker.Right) return false;
            float gap = halfWidth;
            return x + halfWidth + gap <= blocker.Left || x - halfWidth - gap >= blocker.Right;
        }

        private readonly struct FreeInterval
        {
            internal readonly float Left;
            internal readonly float Right;
            internal FreeInterval(float left, float right) { Left = left; Right = right; }
        }

        internal static bool ContinuousGround(float left, float right, IList<GroundSpan> spans,
            float tolerance, out float y)
        {
            y = 0f;
            if (!Finite(left) || !Finite(right) || left >= right || spans == null ||
                !Finite(tolerance) || tolerance < 0f) return false;
            for (int seed = 0; seed < spans.Count; seed++)
            {
                GroundSpan first = spans[seed];
                if (first.Trigger || !Finite(first.Left) || !Finite(first.Right) || !Finite(first.Top) ||
                    first.Left >= first.Right) continue;
                float cursor = left;
                bool advanced;
                do
                {
                    advanced = false;
                    float furthest = cursor;
                    for (int i = 0; i < spans.Count; i++)
                    {
                        GroundSpan span = spans[i];
                        if (span.Trigger || !Finite(span.Left) || !Finite(span.Right) || !Finite(span.Top) ||
                            Math.Abs(span.Top - first.Top) > tolerance || span.Right <= cursor ||
                            span.Left > cursor + tolerance) continue;
                        if (span.Right > furthest) furthest = span.Right;
                    }
                    if (furthest > cursor) { cursor = furthest; advanced = true; }
                } while (advanced && cursor < right - tolerance);
                if (cursor >= right - tolerance) { y = first.Top; return true; }
            }
            return false;
        }

        private static void AddUnique(List<float> values, float value)
        {
            for (int i = 0; i < values.Count; i++)
                if (Math.Abs(values[i] - value) < 0.001f) return;
            values.Add(value);
        }

        internal static bool Finite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    }

    internal readonly struct GroundSpan
    {
        internal readonly float Left, Right, Top;
        internal readonly bool Trigger;
        internal GroundSpan(float left, float right, float top, bool trigger)
        { Left = left; Right = right; Top = top; Trigger = trigger; }
    }
}

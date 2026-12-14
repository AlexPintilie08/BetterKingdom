using System;

namespace BetterKingdom.Collectors
{
    internal enum AutoBankerPurchaseKind
    {
        None,
        Farmer,
        Worker,
        Archer,
        Bakery,
        PikeLeft,
        PikeRight,
        NinjaLeft,
        NinjaRight
    }

    internal struct AutoBankerPurchasePlan
    {
        internal readonly AutoBankerPurchaseKind Kind;
        internal readonly int Deficit;

        internal AutoBankerPurchasePlan(AutoBankerPurchaseKind kind, int deficit)
        { Kind = kind; Deficit = deficit; }
    }

    internal static class AutoBankerRules
    {
        internal static AutoBankerPurchasePlan SelectNextPriority(
            int farmerDeficit, int workerDeficit, int archerDeficit, int unreservedPeasants,
            int bakeryDeficit, int unavailableShopMask = 0)
        {
            return SelectNextPriority(farmerDeficit, workerDeficit, archerDeficit, unreservedPeasants,
                bakeryDeficit, 0, 0, 0, 0, unavailableShopMask);
        }

        internal static AutoBankerPurchasePlan SelectNextPriority(
            int farmerDeficit, int workerDeficit, int archerDeficit, int unreservedPeasants,
            int bakeryDeficit, int pikeLeftDeficit, int pikeRightDeficit,
            int ninjaLeftDeficit, int ninjaRightDeficit, int unavailableShopMask = 0)
        {
            // Re-evaluate the highest-priority live demand on every pass. A missing, full,
            // busy, or unaffordable shop is masked by the caller so lower-priority work can proceed.
            for (int i = 0; i < 8; i++)
            {
                AutoBankerPurchaseKind kind = i == 0 ? AutoBankerPurchaseKind.Farmer :
                    i == 1 ? AutoBankerPurchaseKind.Archer :
                    i == 2 ? AutoBankerPurchaseKind.PikeLeft :
                    i == 3 ? AutoBankerPurchaseKind.PikeRight :
                    i == 4 ? AutoBankerPurchaseKind.NinjaLeft :
                    i == 5 ? AutoBankerPurchaseKind.NinjaRight :
                    i == 6 ? AutoBankerPurchaseKind.Worker : AutoBankerPurchaseKind.Bakery;
                if (IsShopUnavailable(unavailableShopMask, kind)) continue;
                int deficit = kind == AutoBankerPurchaseKind.Farmer ? farmerDeficit :
                    kind == AutoBankerPurchaseKind.Archer ? archerDeficit :
                    kind == AutoBankerPurchaseKind.PikeLeft ? pikeLeftDeficit :
                    kind == AutoBankerPurchaseKind.PikeRight ? pikeRightDeficit :
                    kind == AutoBankerPurchaseKind.NinjaLeft ? ninjaLeftDeficit :
                    kind == AutoBankerPurchaseKind.NinjaRight ? ninjaRightDeficit :
                    kind == AutoBankerPurchaseKind.Bakery ? bakeryDeficit : workerDeficit;
                if (kind != AutoBankerPurchaseKind.Bakery && unreservedPeasants <= 0) continue;
                if (deficit > 0) return new AutoBankerPurchasePlan(kind, deficit);
            }
            return default(AutoBankerPurchasePlan);
        }

        internal static int Deficit(int target, int existingNpcs, int outstandingTools)
        {
            if (target <= 0) return 0;
            long deficit = (long)target - MathMaxZero(existingNpcs) - MathMaxZero(outstandingTools);
            return deficit <= 0 ? 0 : deficit > int.MaxValue ? int.MaxValue : (int)deficit;
        }

        internal static AutoBankerPurchasePlan SelectNextRoundRobin(
            AutoBankerPurchaseKind start, int farmerDeficit, int workerDeficit, int unreservedPeasants,
            int unavailableShopMask = 0)
        { return SelectNextRoundRobin(start, farmerDeficit, workerDeficit, unreservedPeasants,
            unreservedPeasants, 0, unavailableShopMask); }

        internal static AutoBankerPurchasePlan SelectNextRoundRobin(
            AutoBankerPurchaseKind start, int farmerDeficit, int workerDeficit, int archerDeficit,
            int unreservedPeasants, int bakeryDeficit, int unavailableShopMask = 0)
        {
            AutoBankerPurchaseKind kind = start == AutoBankerPurchaseKind.None ? AutoBankerPurchaseKind.Farmer : start;
            for (int i = 0; i < 4; i++, kind = NextProfession(kind))
            {
                if (IsShopUnavailable(unavailableShopMask, kind)) continue;
                int deficit = kind == AutoBankerPurchaseKind.Farmer ? farmerDeficit :
                    kind == AutoBankerPurchaseKind.Worker ? workerDeficit :
                    kind == AutoBankerPurchaseKind.Archer ? archerDeficit : bakeryDeficit;
                if (kind != AutoBankerPurchaseKind.Bakery && unreservedPeasants <= 0) continue;
                if (deficit > 0) return new AutoBankerPurchasePlan(kind, deficit);
            }
            return default(AutoBankerPurchasePlan);
        }

        internal static int GetArcherPurchaseDeficit(int independentCap, int freeArchers,
            int availableKnightSlots, int outstandingBows)
        {
            long independentNeed = Math.Max(0, independentCap) - Math.Max(0, freeArchers);
            long escortNeed = Math.Max(0, availableKnightSlots);
            long availableNeed = independentNeed + escortNeed - Math.Max(0, outstandingBows);
            if (availableNeed <= 0) return 0;
            return availableNeed > int.MaxValue ? int.MaxValue : (int)availableNeed;
        }

        internal static AutoBankerPurchaseKind NextProfession(AutoBankerPurchaseKind kind)
        {
            switch (kind)
            {
                case AutoBankerPurchaseKind.Farmer: return AutoBankerPurchaseKind.Worker;
                case AutoBankerPurchaseKind.Worker: return AutoBankerPurchaseKind.Archer;
                case AutoBankerPurchaseKind.Archer: return AutoBankerPurchaseKind.Bakery;
                default: return AutoBankerPurchaseKind.Farmer;
            }
        }

        internal static int GetUnreservedPeasants(int availablePeasants, int allOutstandingTools)
        {
            if (availablePeasants <= 0) return 0;
            if (allOutstandingTools <= 0) return availablePeasants;
            return allOutstandingTools >= availablePeasants ? 0 : availablePeasants - allOutstandingTools;
        }

        internal static int TotalDeficit(int first, int second, int third)
        {
            long total = (long)Math.Max(0, first) + Math.Max(0, second) + Math.Max(0, third);
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        internal static int TotalDeficit(int first, int second, int third, int fourth)
        {
            long total = (long)Math.Max(0, first) + Math.Max(0, second) +
                Math.Max(0, third) + Math.Max(0, fourth);
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        internal static int TotalDeficit(int first, int second, int third, int fourth,
            int fifth, int sixth, int seventh, int eighth)
        {
            long total = (long)Math.Max(0, first) + Math.Max(0, second) +
                Math.Max(0, third) + Math.Max(0, fourth) + Math.Max(0, fifth) +
                Math.Max(0, sixth) + Math.Max(0, seventh) + Math.Max(0, eighth);
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        internal static int GetAvailableShopSlots(int maxItems, int activeAssociatedDroppables)
        {
            if (maxItems <= 0 || activeAssociatedDroppables < 0) return -1;
            return Math.Max(0, maxItems - activeAssociatedDroppables);
        }

        internal static int GetMaximumBatchPurchaseCount(int deficit, int availablePeasants,
            int allOutstandingTools, int maxItems, int activeAssociatedDroppables,
            int bankCoins, int reserve, int price)
        {
            if (deficit <= 0 || price <= 0 || bankCoins < 0 || reserve < 0) return 0;
            int freePeasants = GetUnreservedPeasants(availablePeasants, allOutstandingTools);
            int freeShopSlots = GetAvailableShopSlots(maxItems, activeAssociatedDroppables);
            if (freePeasants <= 0 || freeShopSlots <= 0 || bankCoins < reserve) return 0;

            long bankAffordable = ((long)bankCoins - reserve) / price;
            long limit = Math.Min((long)deficit, freePeasants);
            limit = Math.Min(limit, freeShopSlots);
            limit = Math.Min(limit, bankAffordable);
            return limit <= 0 ? 0 : limit > int.MaxValue ? int.MaxValue : (int)limit;
        }

        internal static int GetMaximumBatchBakeryPurchaseCount(int deficit, int maxItems,
            int activeItems, int bankCoins, int reserve, int price)
        {
            if (deficit <= 0 || price <= 0 || bankCoins < 0 || reserve < 0) return 0;
            int freeSlots = GetAvailableShopSlots(maxItems, activeItems);
            if (freeSlots <= 0 || bankCoins < reserve) return 0;
            long affordable = ((long)bankCoins - reserve) / price;
            long count = Math.Min((long)deficit, Math.Min((long)freeSlots, affordable));
            return count <= 0 ? 0 : count > int.MaxValue ? int.MaxValue : (int)count;
        }

        internal static bool IsSingleStockItemDelta(int toolsBefore, int toolsAfter,
            int associatedDroppablesBefore, int associatedDroppablesAfter)
        {
            return toolsBefore >= 0 && toolsAfter == toolsBefore + 1 &&
                associatedDroppablesBefore >= 0 && associatedDroppablesAfter == associatedDroppablesBefore + 1;
        }

        private static bool IsShopUnavailable(int mask, AutoBankerPurchaseKind kind)
        {
            int bit = 1 << (int)kind;
            return (mask & bit) != 0;
        }

        internal static int GetSpendableBankCoins(int bankCoins, int reserve)
        {
            if (bankCoins < 0 || reserve < 0) return 0;
            long spendable = (long)bankCoins - reserve;
            return spendable <= 0 ? 0 : spendable > int.MaxValue ? int.MaxValue : (int)spendable;
        }

        internal static bool IsWithinWorkingHours(float currentTime, bool isDaytime)
        {
            return isDaytime && !float.IsNaN(currentTime) && !float.IsInfinity(currentTime) &&
                currentTime >= 5f && currentTime < 24f;
        }

        internal static bool IsOnePurchaseTestBlocked(bool onePurchaseTestMode, bool testPurchaseCompleted)
        {
            return onePurchaseTestMode && testPurchaseCompleted;
        }

        internal static bool CanStartBatchToolPurchase(int remainingDeficit, int unreservedPeasants, int availableShopSlots)
        {
            return remainingDeficit > 0 && unreservedPeasants > 0 && availableShopSlots > 0;
        }

        internal static bool CanStartPurchase(bool nativeBankBridgeVerified, bool pendingTransaction,
            bool persistenceReady, bool worldAuthoritativeSinglePlayer, int bankCoins,
            int reserve, int price)
        {
            if (!nativeBankBridgeVerified || pendingTransaction || !persistenceReady ||
                !worldAuthoritativeSinglePlayer || bankCoins < 0 || reserve < 0 || price <= 0)
                return false;
            return (long)bankCoins - price >= reserve;
        }

        internal static bool CanTemporarilyCreditWallet(int totalCurrency, int totalCapacity, int price)
        {
            return totalCurrency >= 0 && totalCapacity > 0 && price > 0 &&
                (long)totalCurrency + price <= totalCapacity;
        }

        internal static bool IsExactWalletSnapshot(int coins, int gems, int total,
            int expectedCoins, int expectedGems, int expectedTotal)
        {
            return coins == expectedCoins && gems == expectedGems && total == expectedTotal;
        }

        internal static bool IsConfirmedSingleToolPurchase(int callbackCount, bool isAuthenticTool,
            int unclaimedToolsBefore, int unclaimedToolsAfter,
            int associatedDroppablesBefore, int associatedDroppablesAfter,
            int itemInstanceId, bool bankDebitedExactly, bool walletRestoredExactly)
        {
            return callbackCount == 1 && isAuthenticTool && itemInstanceId != 0 &&
                IsSingleStockItemDelta(unclaimedToolsBefore, unclaimedToolsAfter,
                    associatedDroppablesBefore, associatedDroppablesAfter) &&
                bankDebitedExactly && walletRestoredExactly;
        }

        internal static bool IsConfirmedSingleShopPurchase(int callbackCount, bool isAuthenticProduct,
            int stockBefore, int stockAfter, int associatedDroppablesBefore, int associatedDroppablesAfter,
            int itemInstanceId, bool bankDebitedExactly, bool walletRestoredExactly)
        {
            return callbackCount == 1 && isAuthenticProduct && itemInstanceId != 0 &&
                IsSingleStockItemDelta(stockBefore, stockAfter, associatedDroppablesBefore, associatedDroppablesAfter) &&
                bankDebitedExactly && walletRestoredExactly;
        }

        internal static bool IsSameNativeShopIdentity(int expectedInstanceId, int actualInstanceId,
            int expectedSceneHandle, int actualSceneHandle)
        {
            return expectedInstanceId != 0 && actualInstanceId != 0 &&
                expectedInstanceId == actualInstanceId && expectedSceneHandle == actualSceneHandle;
        }

        internal static bool IsSameBatchContext(int expectedKingdomId, int actualKingdomId,
            int expectedIsland, int actualIsland, int expectedSceneHandle, int actualSceneHandle)
        {
            return expectedKingdomId == actualKingdomId && expectedIsland >= 0 &&
                expectedIsland == actualIsland && expectedSceneHandle == actualSceneHandle;
        }

        internal static string ClassifyShopSelectionFailure(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return "SHOP_NOT_FOUND";
            int separator = reason.IndexOf(':');
            string code = (separator < 0 ? reason : reason.Substring(0, separator)).Trim();
            switch (code)
            {
                case "NO_ELIGIBLE_NATIVE_SHOP": return "SHOP_NOT_FOUND";
                case "SHOP_AMBIGUOUS": return "SHOP_AMBIGUOUS";
                case "SHOP_BUSY": return "SHOP_BUSY";
                case "SHOP_COMPONENT_MISSING": return "SHOP_COMPONENT_MISSING";
                case "SHOP_TAG_TYPE_MISMATCH": return "SHOP_TAG_TYPE_MISMATCH";
                case "SHOP_INVALID": return "SHOP_INVALID";
                case "SHOP_UNDER_CONSTRUCTION": return "SHOP_UNDER_CONSTRUCTION";
                case "SHOP_SCAN_FAILED": return "SHOP_SCAN_FAILED";
                case "UNSUPPORTED_SHOP_TYPE": return "UNSUPPORTED_SHOP_TYPE";
                case "NATIVE_TYPE_UNREGISTERED": return "NATIVE_TYPE_UNREGISTERED";
                case "INVALID_NATIVE_REFERENCE": return "INVALID_NATIVE_REFERENCE";
                case "SHOP_COMPONENT_INTEROP_FAILURE": return "SHOP_COMPONENT_INTEROP_FAILURE";
                default: return "SHOP_VALIDATION_FAILED";
            }
        }

        internal static bool TryCalculateBankDebit(int balance, int reserve, int price, out int after)
        {
            after = balance;
            if (balance < 0 || reserve < 0 || price <= 0 || (long)balance - price < reserve) return false;
            after = balance - price;
            return true;
        }

        private static int MathMaxZero(int value) { return value < 0 ? 0 : value; }
    }
}

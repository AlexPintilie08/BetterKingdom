using System;

namespace BetterKingdom.Collectors
{
    internal enum AutoBankerPurchaseKind
    {
        None,
        Farmer,
        Worker,
        Archer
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
        internal const int AbsoluteDailyCoinCap = 100;

        internal static int Deficit(int target, int existingNpcs, int outstandingTools)
        {
            if (target <= 0) return 0;
            long deficit = (long)target - MathMaxZero(existingNpcs) - MathMaxZero(outstandingTools);
            return deficit <= 0 ? 0 : deficit > int.MaxValue ? int.MaxValue : (int)deficit;
        }

        internal static AutoBankerPurchasePlan SelectNextPriority(
            int farmers, int farmPlots, int outstandingScythes,
            int workers, int workerTarget, int outstandingHammers,
            int archersIncludingKnightFollowers, int archerTarget, int outstandingBows,
            int unavailableShopMask = 0)
        {
            int deficit = Deficit(farmPlots, farmers, outstandingScythes);
            if (deficit > 0 && !IsShopUnavailable(unavailableShopMask, AutoBankerPurchaseKind.Farmer))
                return new AutoBankerPurchasePlan(AutoBankerPurchaseKind.Farmer, deficit);
            deficit = Deficit(workerTarget, workers, outstandingHammers);
            if (deficit > 0 && !IsShopUnavailable(unavailableShopMask, AutoBankerPurchaseKind.Worker))
                return new AutoBankerPurchasePlan(AutoBankerPurchaseKind.Worker, deficit);
            deficit = Deficit(archerTarget, archersIncludingKnightFollowers, outstandingBows);
            if (deficit > 0 && !IsShopUnavailable(unavailableShopMask, AutoBankerPurchaseKind.Archer))
                return new AutoBankerPurchasePlan(AutoBankerPurchaseKind.Archer, deficit);
            return new AutoBankerPurchasePlan(AutoBankerPurchaseKind.None, 0);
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

        internal static int GetAvailableShopSlots(int maxItems, int activeAssociatedDroppables)
        {
            if (maxItems <= 0 || activeAssociatedDroppables < 0) return -1;
            return Math.Max(0, maxItems - activeAssociatedDroppables);
        }

        internal static int GetMaximumBatchPurchaseCount(int deficit, int availablePeasants,
            int allOutstandingTools, int maxItems, int activeAssociatedDroppables,
            int bankCoins, int reserve, int price, int dailyRemaining)
        {
            if (deficit <= 0 || price <= 0 || bankCoins < 0 || reserve < 0 || dailyRemaining < 0) return 0;
            int freePeasants = GetUnreservedPeasants(availablePeasants, allOutstandingTools);
            int freeShopSlots = GetAvailableShopSlots(maxItems, activeAssociatedDroppables);
            if (freePeasants <= 0 || freeShopSlots <= 0 || bankCoins < reserve) return 0;

            long bankAffordable = ((long)bankCoins - reserve) / price;
            long budgetAffordable = (long)dailyRemaining / price;
            long limit = Math.Min((long)deficit, freePeasants);
            limit = Math.Min(limit, freeShopSlots);
            limit = Math.Min(limit, bankAffordable);
            limit = Math.Min(limit, budgetAffordable);
            return limit <= 0 ? 0 : limit > int.MaxValue ? int.MaxValue : (int)limit;
        }

        internal static bool IsTemporaryShopUnavailable(string reasonCode)
        {
            return string.Equals(reasonCode, "SHOP_NOT_FOUND", StringComparison.Ordinal) ||
                string.Equals(reasonCode, "SHOP_BUSY", StringComparison.Ordinal) ||
                string.Equals(reasonCode, "SHOP_UNDER_CONSTRUCTION", StringComparison.Ordinal);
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

        internal static int GetRemainingBudget(int bankCoins, int reserve, int configuredDailyCap, int spentToday)
        {
            if (bankCoins < 0 || reserve < 0 || configuredDailyCap < 0 || spentToday < 0) return 0;
            int dailyCap = configuredDailyCap > AbsoluteDailyCoinCap ? AbsoluteDailyCoinCap : configuredDailyCap;
            long surplus = (long)bankCoins - reserve;
            long remainder = (long)dailyCap - spentToday;
            if (surplus <= 0 || remainder <= 0) return 0;
            long available = surplus < remainder ? surplus : remainder;
            return available > int.MaxValue ? int.MaxValue : (int)available;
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

        internal static bool TryGetDailySpend(int currentDay, int ledgerDay, int persistedSpent, out int spentToday)
        {
            spentToday = 0;
            if (currentDay < 0 || ledgerDay < 0 || persistedSpent < 0 || currentDay < ledgerDay) return false;
            if (currentDay == ledgerDay) spentToday = persistedSpent;
            return true;
        }

        internal static bool CanStartPurchase(bool nativeBankBridgeVerified, bool pendingTransaction,
            bool persistenceReady, bool worldAuthoritativeSinglePlayer, int bankCoins,
            int reserve, int price, int remainingBudget)
        {
            if (!nativeBankBridgeVerified || pendingTransaction || !persistenceReady ||
                !worldAuthoritativeSinglePlayer || bankCoins < 0 || reserve < 0 || price <= 0 || remainingBudget < price)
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

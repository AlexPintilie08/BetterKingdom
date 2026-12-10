using System;

namespace BetterKingdom.Collectors
{
    internal static class AutoDepositRules
    {
        internal const int DefaultWalletCoinLimit = 200;
        internal const int TravelWalletCoinLimit = 1000;

        internal static int ResolveWalletCoinLimit(bool travelMode)
        { return travelMode ? TravelWalletCoinLimit : DefaultWalletCoinLimit; }

        internal static bool TryPlanWithdrawal(int walletCoins, int walletNonCoinTotal, int walletTotal,
            int walletCapacity, int bankCoins, int coinLimit, out int amount, out int bankAfter)
        {
            amount = 0;
            bankAfter = bankCoins;
            if (walletCoins < 0 || walletNonCoinTotal < 0 || walletTotal < 0 || walletCapacity <= 0 ||
                bankCoins < 0 || coinLimit < 0 || walletTotal != (long)walletCoins + walletNonCoinTotal ||
                walletTotal > walletCapacity)
                return false;

            long thresholdRoom = (long)coinLimit - walletCoins;
            long capacityRoom = (long)walletCapacity - walletTotal;
            if (thresholdRoom <= 0 || capacityRoom <= 0 || bankCoins <= 0) return false;

            long planned = Math.Min(thresholdRoom, Math.Min(capacityRoom, (long)bankCoins));
            long nextCoins = (long)walletCoins + planned;
            long nextTotal = (long)walletTotal + planned;
            long nextBank = (long)bankCoins - planned;
            if (planned <= 0 || planned > int.MaxValue || nextCoins > coinLimit ||
                nextCoins > walletCapacity || nextTotal > walletCapacity || nextBank < 0 || nextBank > int.MaxValue)
                return false;

            amount = (int)planned;
            bankAfter = (int)nextBank;
            return true;
        }

        internal static bool IsExactConservedWithdrawal(int coinsBefore, int nonCoinBefore, int totalBefore,
            int capacityBefore, int bankBefore, int coinsAfter, int nonCoinAfter, int totalAfter,
            int capacityAfter, int bankAfter, int amount, int coinLimit)
        {
            if (amount <= 0 || coinsBefore < 0 || nonCoinBefore < 0 || totalBefore < 0 ||
                capacityBefore <= 0 || bankBefore < amount || coinsAfter < 0 || nonCoinAfter < 0 ||
                totalAfter < 0 || capacityAfter <= 0 || bankAfter < 0 || coinLimit < 0)
                return false;

            return (long)coinsBefore + nonCoinBefore == totalBefore &&
                (long)coinsAfter + nonCoinAfter == totalAfter &&
                (long)coinsAfter - coinsBefore == amount &&
                nonCoinAfter == nonCoinBefore &&
                (long)totalAfter - totalBefore == amount &&
                capacityAfter == capacityBefore && totalAfter <= capacityAfter &&
                coinsAfter <= coinLimit && coinsAfter <= capacityAfter &&
                (long)bankBefore - bankAfter == amount &&
                (long)coinsBefore + bankBefore == (long)coinsAfter + bankAfter;
        }

        internal static bool TryPlan(int walletCoins, int walletNonCoinTotal, int walletTotal, int bankCoins,
            bool bankAvailable, bool enabled, bool suspended, int coinLimit,
            out int transferAmount, out int bankAfter)
        {
            transferAmount = 0;
            bankAfter = bankCoins;
            if (walletCoins < 0 || walletNonCoinTotal < 0 || walletTotal < 0 || coinLimit < 0 ||
                walletTotal != (long)walletCoins + walletNonCoinTotal)
                return false;
            if (!enabled || suspended || !bankAvailable || bankCoins < 0 || walletCoins <= coinLimit)
                return !bankAvailable || bankCoins >= 0;

            long nextBank = (long)bankCoins + walletCoins - coinLimit;
            if (nextBank > int.MaxValue) return false;
            transferAmount = walletCoins - coinLimit;
            bankAfter = (int)nextBank;
            return transferAmount > 0;
        }

        internal static bool IsExactConservedTransfer(int coinsBefore, int nonCoinBefore, int totalBefore,
            int bankBefore, int coinsAfter, int nonCoinAfter, int totalAfter, int bankAfter, int amount)
        {
            if (amount <= 0 || coinsBefore < amount || nonCoinBefore < 0 || bankBefore < 0 ||
                coinsAfter < 0 || nonCoinAfter < 0 || totalBefore < 0 || totalAfter < 0 || bankAfter < 0)
                return false;
            return (long)coinsBefore + nonCoinBefore == totalBefore &&
                (long)coinsAfter + nonCoinAfter == totalAfter &&
                coinsBefore - coinsAfter == amount && nonCoinAfter == nonCoinBefore &&
                totalBefore - totalAfter == amount && bankAfter - bankBefore == amount &&
                (long)coinsBefore + bankBefore == (long)coinsAfter + bankAfter;
        }
    }
}

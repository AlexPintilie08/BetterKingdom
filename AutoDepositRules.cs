using System;

namespace BetterKingdom.Collectors
{
    internal static class AutoDepositRules
    {
        internal const int DefaultWalletCoinLimit = 200;
        internal const int TravelWalletCoinLimit = 1000;

        internal static int ResolveWalletCoinLimit(bool travelMode)
        { return travelMode ? TravelWalletCoinLimit : DefaultWalletCoinLimit; }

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

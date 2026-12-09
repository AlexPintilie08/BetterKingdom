using System;

namespace BetterKingdom.Collectors
{
    internal static class AutoDepositRules
    {
        internal const int DefaultWalletCoinLimit = 200;

        internal static bool TryPlan(int walletCoins, int walletGems, int walletTotal, int bankCoins,
            bool bankAvailable, bool enabled, bool suspended, int coinLimit,
            out int transferAmount, out int bankAfter)
        {
            transferAmount = 0;
            bankAfter = bankCoins;
            if (walletCoins < 0 || walletGems < 0 || walletTotal < 0 || coinLimit < 0 ||
                walletTotal != (long)walletCoins + walletGems)
                return false;
            if (!enabled || suspended || !bankAvailable || bankCoins < 0 || walletCoins <= coinLimit)
                return !bankAvailable || bankCoins >= 0;

            long nextBank = (long)bankCoins + walletCoins - coinLimit;
            if (nextBank > int.MaxValue) return false;
            transferAmount = walletCoins - coinLimit;
            bankAfter = (int)nextBank;
            return transferAmount > 0;
        }

        internal static bool IsExactConservedTransfer(int coinsBefore, int gemsBefore, int totalBefore,
            int bankBefore, int coinsAfter, int gemsAfter, int totalAfter, int bankAfter, int amount)
        {
            if (amount <= 0 || coinsBefore < amount || gemsBefore < 0 || bankBefore < 0 ||
                coinsAfter < 0 || gemsAfter < 0 || totalBefore < 0 || totalAfter < 0 || bankAfter < 0)
                return false;
            return (long)coinsBefore + gemsBefore == totalBefore &&
                (long)coinsAfter + gemsAfter == totalAfter &&
                coinsBefore - coinsAfter == amount && gemsAfter == gemsBefore &&
                totalBefore - totalAfter == amount && bankAfter - bankBefore == amount &&
                (long)coinsBefore + bankBefore == (long)coinsAfter + bankAfter;
        }
    }
}

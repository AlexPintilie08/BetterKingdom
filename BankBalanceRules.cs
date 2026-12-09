namespace BetterKingdom.Collectors
{
    internal enum BankBalanceSource
    {
        Unavailable,
        KingdomBanker,
        ActiveBanker
    }

    internal static class BankBalanceRules
    {
        internal static bool TryResolveLiveBalance(
            bool playable,
            int islandIndex,
            bool hasKingdomBalance,
            int kingdomBalance,
            int activeBankerCount,
            int soleActiveBankerBalance,
            out int balance,
            out BankBalanceSource source)
        {
            balance = 0;
            source = BankBalanceSource.Unavailable;
            if (!playable || islandIndex < 0) return false;

            if (hasKingdomBalance && kingdomBalance >= 0)
            {
                balance = kingdomBalance;
                source = BankBalanceSource.KingdomBanker;
                return true;
            }

            if (activeBankerCount != 1 || soleActiveBankerBalance < 0) return false;
            balance = soleActiveBankerBalance;
            source = BankBalanceSource.ActiveBanker;
            return true;
        }

        internal static bool IsSameContext(int oldKingdomId, int oldIslandIndex, int kingdomId, int islandIndex)
        {
            return oldKingdomId == kingdomId && oldIslandIndex == islandIndex;
        }
    }
}

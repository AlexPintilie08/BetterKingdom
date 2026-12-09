namespace BetterKingdom.Collectors
{
    internal enum NativePurchasePhase : byte
    {
        Idle,
        Started,
        Confirmed,
        ProductCreated,
        ProductDestroyed,
        Rejected,
        Cancelled
    }

    internal struct NativePurchaseAttempt
    {
        internal long Token;
        internal int PayableId;
        internal int PlayerId;
        internal int WalletBefore;
        internal int ProductId;
        internal NativePurchasePhase Phase;
    }

    internal static class CollectorNativePaymentRules
    {
        internal const int Price = 4;

        internal static bool TryBegin(ref NativePurchaseAttempt attempt, long token, int payableId, int playerId,
            int configuredPrice, bool currencyIsCoins, int walletCoins, int remainingStock)
        {
            if (attempt.Phase == NativePurchasePhase.Started || attempt.Phase == NativePurchasePhase.Confirmed)
                return false;
            if (token == 0 || payableId == 0 || playerId == 0 || configuredPrice != Price || !currencyIsCoins ||
                walletCoins < Price || remainingStock <= 0) return false;

            attempt = new NativePurchaseAttempt
            {
                Token = token,
                PayableId = payableId,
                PlayerId = playerId,
                WalletBefore = walletCoins,
                Phase = NativePurchasePhase.Started
            };
            return true;
        }

        internal static bool TryConfirm(ref NativePurchaseAttempt attempt, long token, int payableId, int playerId,
            int walletCoinsAfter)
        {
            if (attempt.Phase != NativePurchasePhase.Started || token == 0 || token != attempt.Token ||
                payableId != attempt.PayableId ||
                playerId != attempt.PlayerId) return false;

            long delta = (long)attempt.WalletBefore - walletCoinsAfter;
            if (delta != Price)
            {
                attempt.Phase = NativePurchasePhase.Rejected;
                return false;
            }
            attempt.Phase = NativePurchasePhase.Confirmed;
            return true;
        }

        internal static bool TryRecordProduct(ref NativePurchaseAttempt attempt, long token, int payableId,
            int playerId, int productId, bool isAuthenticatedCollectorBag)
        {
            if (attempt.Phase != NativePurchasePhase.Confirmed || token == 0 || token != attempt.Token ||
                payableId != attempt.PayableId || playerId != attempt.PlayerId || productId == 0 ||
                !isAuthenticatedCollectorBag) return false;
            attempt.ProductId = productId;
            attempt.Phase = NativePurchasePhase.ProductCreated;
            return true;
        }

        internal static bool TryCancel(ref NativePurchaseAttempt attempt, long token)
        {
            if (attempt.Phase != NativePurchasePhase.Started || token == 0 || token != attempt.Token) return false;
            attempt.Phase = NativePurchasePhase.Cancelled;
            return true;
        }

        internal static bool TryMarkProductDestroyed(ref NativePurchaseAttempt attempt, long token,
            int productId)
        {
            if (attempt.Phase != NativePurchasePhase.ProductCreated || token == 0 || token != attempt.Token ||
                productId == 0 || productId != attempt.ProductId) return false;
            attempt.Phase = NativePurchasePhase.ProductDestroyed;
            return true;
        }

        internal static bool TryHandleSceneChange(ref NativePurchaseAttempt attempt)
        {
            if (attempt.Phase != NativePurchasePhase.Started) return false;
            attempt.Phase = NativePurchasePhase.Cancelled;
            return true;
        }
    }
}

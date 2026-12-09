namespace BetterKingdom.Collectors
{
    internal static class CollectorPickupRules
    {
        // A failed classification must never suppress a native tool pickup.
        // Only an item already identified as a Collector bag is held back from
        // the vanilla Farmer profession when its special handling fails.
        internal static bool AllowNativePickupAfterInspectionFailure(bool collectorBagIdentified)
        { return !collectorBagIdentified; }

        internal static bool CanRecruitAfterPickup(bool collectorBagIdentified, bool nativePickupConfirmed)
        { return collectorBagIdentified && nativePickupConfirmed; }

        internal static bool ShouldWaitForPickupConfirmation(bool collectorBagIdentified,
            bool targetStillAvailable, bool timedOut)
        { return collectorBagIdentified && targetStillAvailable && !timedOut; }

        internal static string AttachmentBlockReason(bool farmerReady, bool walletReady,
            bool persistentIdentityReady, bool navigationReady)
        {
            if (!farmerReady) return "native Farmer component is unavailable";
            if (!walletReady) return "native Farmer Wallet is unavailable";
            if (!persistentIdentityReady) return "native Farmer PersistentId is unavailable";
            if (!navigationReady) return "native Farmer Mover is unavailable";
            return null;
        }
    }
}

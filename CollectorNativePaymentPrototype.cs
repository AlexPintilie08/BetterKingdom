using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>
    /// Isolated gate for the native PayableComponent route. It is deliberately not
    /// called by the visual shop while the native owner and callback lifecycle are
    /// still unverified.
    /// </summary>
    internal static class CollectorNativePaymentPrototype
    {
        internal const bool Enabled = false;
        private const bool NativeOwnerLifecycleValidated = false;

        internal static bool TryAttach(GameObject host, out string reason)
        {
            if (!IsEnabled())
            {
                reason = "native payment prototype is hard-disabled";
                return false;
            }

            if (!IsLifecycleValidated())
            {
                reason = "PayableComponent owner initialization and transaction callback order are not runtime-validated";
                return false;
            }

            if (host == null)
            {
                reason = "Collector visual host is unavailable";
                return false;
            }

            // The only serialized generic PayableComponent pair found so far is
            // Hermes/Easter Bag Payable + CurrencyBagPayable. That owner unlocks a
            // native player currency bag; it is not a generic tool-shop owner.
            // Do not attach it to the Collector kiosk or synthesize an owner here.
            reason = "no verified standalone tool-purchase owner prefab; CurrencyBagPayable is special-purpose";
            return false;
        }

        internal static string NativeEvidence
        {
            get
            {
                return typeof(PayableComponent).FullName + " / " + typeof(CurrencyBagPayable).FullName;
            }
        }

        private static bool IsEnabled()
        {
            return Enabled;
        }

        private static bool IsLifecycleValidated()
        {
            return NativeOwnerLifecycleValidated;
        }
    }
}

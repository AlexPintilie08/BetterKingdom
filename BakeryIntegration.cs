using System;
using HarmonyLib;

namespace BetterKingdom.Collectors
{
    internal static class BakeryPricePolicy
    {
        private static bool _reportedInvalidCurrency;
        private static bool _reportedBindingFailure;

        internal static bool IsNativeBakery(PayableShop shop)
        { return shop != null && shop.GetComponent<Baker>() != null; }

        internal static bool TryResolveBoundShop(Baker baker, out PayableShop shop, out string reason)
        {
            shop = null;
            reason = null;
            if (baker == null) { reason = "native Baker component is unavailable"; return false; }
            try
            {
                PayableShop bound = GameAccess.Read<PayableShop>(baker, "_shop");
                if (bound == null) { reason = "Baker._shop is not initialized"; return false; }
                PayableShop attached = baker.GetComponent<PayableShop>();
                if (attached == null || attached.GetInstanceID() != bound.GetInstanceID())
                { reason = "Baker._shop does not resolve to the PayableShop attached to its native Bakery"; return false; }
                shop = bound;
                return true;
            }
            catch (Exception ex)
            {
                reason = "Baker._shop read failed: " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        internal static bool TrySetBreadPrice(PayableShop shop, out string reason)
        {
            reason = null;
            if (!IsNativeBakery(shop)) { reason = "shop has no native Baker component"; return false; }
            if (shop.Currency != CurrencyType.Coins)
            {
                reason = "native Baker shop currency is " + shop.Currency + "; price override withheld";
                if (!_reportedInvalidCurrency)
                {
                    _reportedInvalidCurrency = true;
                    Plugin.LogSource?.LogWarning("Bakery price change skipped: " + reason + ".");
                }
                return false;
            }
            if (shop.Price != 1) shop.UpdateCurrency(CurrencyType.Coins, 1);
            return shop.Price == 1;
        }

        internal static void ReportBindingFailure(string phase, string reason)
        {
            if (_reportedBindingFailure) return;
            _reportedBindingFailure = true;
            Plugin.LogSource?.LogWarning("Bakery binding was not ready during " + phase + "; native Bakery price was deferred: " + reason + ".");
        }

        internal static void Reset() { _reportedInvalidCurrency = false; _reportedBindingFailure = false; }
    }

    [HarmonyPatch(typeof(Baker), "Start")]
    internal static class BakeryStartPricePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Baker __instance)
        {
            try
            {
                if (!BakeryPricePolicy.TryResolveBoundShop(__instance, out PayableShop shop, out string bindingReason))
                { BakeryPricePolicy.ReportBindingFailure("Baker.Start", bindingReason); return; }
                if (!BakeryPricePolicy.TrySetBreadPrice(shop, out string reason))
                    Plugin.LogSource?.LogWarning("Bakery integration left the native price unchanged after native Start: " + reason + ".");
            }
            catch (Exception ex) { Plugin.LogSource?.LogWarning("Bakery price initialization skipped after native Start: " + ex.GetType().Name + ": " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(Payable), nameof(Payable.UpdateCurrency), typeof(CurrencyType), typeof(int))]
    internal static class BakeryUpdateCurrencyPricePatch
    {
        [HarmonyPrefix]
        private static void Prefix(Payable __instance, ref CurrencyType currency, ref int price)
        {
            PayableShop shop = __instance as PayableShop;
            if (!BakeryPricePolicy.IsNativeBakery(shop)) return;
            currency = CurrencyType.Coins;
            price = 1;
        }
    }

    [HarmonyPatch(typeof(Payable), "PerformPay")]
    internal static class BakeryCompletedPaymentPricePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Payable __instance)
        {
            PayableShop shop = __instance as PayableShop;
            if (BakeryPricePolicy.IsNativeBakery(shop) && !BakeryPricePolicy.TrySetBreadPrice(shop, out _))
                Plugin.LogSource?.LogWarning("Bakery price was not restored to one coin after native payment.");
        }
    }
}

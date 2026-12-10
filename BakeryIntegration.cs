using System;
using HarmonyLib;

namespace BetterKingdom.Collectors
{
    internal static class BakeryPricePolicy
    {
        private static bool _reportedInvalidCurrency;

        internal static bool IsNativeBakery(PayableShop shop)
        { return shop != null && shop.GetComponent<Baker>() != null; }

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

        internal static void Reset() { _reportedInvalidCurrency = false; }
    }

    [HarmonyPatch(typeof(Baker), "Awake")]
    internal static class BakeryAwakePricePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Baker __instance)
        {
            try
            {
                PayableShop shop = GameAccess.Read<PayableShop>(__instance, "_shop");
                if (shop != null && !BakeryPricePolicy.TrySetBreadPrice(shop, out string reason))
                    Plugin.LogSource?.LogWarning("Bakery integration left the native price unchanged: " + reason + ".");
            }
            catch (Exception ex) { Plugin.LogSource?.LogWarning("Bakery price initialization skipped: " + ex.GetType().Name + ": " + ex.Message); }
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

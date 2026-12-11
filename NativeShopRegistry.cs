using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>
    /// Keeps stable native shop component references between planning frames. Stock, price,
    /// busy state, scene membership and construction state are still read live by AutoBanker.
    /// A periodic Unity scan repairs missed lifecycle notifications.
    /// </summary>
    internal static class NativeShopRegistry
    {
        private const float ReconcileSeconds = 8f;
        private static readonly List<PayableShop> Shops = new List<PayableShop>(16);
        private static readonly HashSet<int> ShopIds = new HashSet<int>();
        private static bool _seeded;
        private static float _nextReconcile;

        internal static bool TryGetShops(PerformanceSubsystem subsystem, out List<PayableShop> shops, out string reason)
        {
            shops = Shops;
            reason = null;
            if (_seeded && Time.unscaledTime < _nextReconcile) return true;
            try
            {
                Il2CppReferenceArray<UnityEngine.Object> found = UnityObjectScanCache.FindObjects<PayableShop>(subsystem);
                if (found == null) { reason = "Unity returned a null PayableShop collection"; return false; }
                for (int i = 0; i < found.Length; i++)
                {
                    UnityEngine.Object native = found[i];
                    PayableShop shop = native == null ? null : native.TryCast<PayableShop>();
                    if (shop != null) Add(shop);
                }
                PruneDestroyed();
                _seeded = true;
                _nextReconcile = Time.unscaledTime + ReconcileSeconds;
                return true;
            }
            catch (System.Exception ex)
            {
                reason = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        internal static void Add(PayableShop shop)
        {
            if (shop == null) return;
            try
            {
                int id = shop.GetInstanceID();
                if (id != 0 && ShopIds.Add(id)) Shops.Add(shop);
            }
            catch { }
        }

        internal static void Remove(PayableShop shop)
        {
            if (shop == null) return;
            try
            {
                int id = shop.GetInstanceID();
                ShopIds.Remove(id);
                for (int i = Shops.Count - 1; i >= 0; i--)
                {
                    PayableShop candidate = Shops[i];
                    if (candidate == null || candidate.GetInstanceID() == id) Shops.RemoveAt(i);
                }
            }
            catch { }
        }

        private static void PruneDestroyed()
        {
            for (int i = Shops.Count - 1; i >= 0; i--)
            {
                PayableShop shop = Shops[i];
                if (shop != null) continue;
                Shops.RemoveAt(i);
            }
            ShopIds.Clear();
            for (int i = 0; i < Shops.Count; i++)
            {
                PayableShop shop = Shops[i];
                if (shop != null) ShopIds.Add(shop.GetInstanceID());
            }
        }
    }

    [HarmonyPatch(typeof(PayableShop), "Awake")]
    internal static class NativeShopRegistryAwakePatch
    {
        [HarmonyPostfix]
        private static void Postfix(PayableShop __instance) { NativeShopRegistry.Add(__instance); }
    }

    [HarmonyPatch(typeof(PayableShop), "OnDestroy")]
    internal static class NativeShopRegistryDestroyPatch
    {
        [HarmonyPrefix]
        private static void Prefix(PayableShop __instance) { NativeShopRegistry.Remove(__instance); }
    }
}

using System;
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
        // Shop Awake/OnDestroy callbacks are authoritative between these repair scans.
        private const float ReconcileSeconds = 30f;
        private static readonly List<PayableShop> Shops = new List<PayableShop>(16);
        private static readonly HashSet<int> ShopIds = new HashSet<int>();
        private static readonly Dictionary<int, ShopComponents> ComponentsByShop = new Dictionary<int, ShopComponents>(16);
        private static readonly List<int> StaleComponentIds = new List<int>(8);
        private static bool _seeded;
        private static float _nextReconcile;

        internal static void Reset()
        {
            Shops.Clear();
            ShopIds.Clear();
            ComponentsByShop.Clear();
            StaleComponentIds.Clear();
            _seeded = false;
            _nextReconcile = 0f;
            NativeShopProductRegistry.Reset();
        }

        private struct ShopComponents
        {
            internal PayableShop Shop;
            internal IntPtr ShopPointer;
            internal Baker Baker;
            internal ShopTag ShopTag;
            internal float RefreshAt;
        }

        internal static bool TryGetShops(PerformanceSubsystem subsystem, out List<PayableShop> shops, out string reason)
        {
            shops = Shops;
            reason = null;
            if (_seeded && Time.unscaledTime < _nextReconcile)
            {
                NativeShopProductRegistry.Maintain(subsystem);
                return true;
            }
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
                NativeShopProductRegistry.Maintain(subsystem);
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

        internal static bool TryGetStableComponents(PayableShop shop, out Baker baker, out ShopTag shopTag)
        {
            baker = null;
            shopTag = null;
            if (shop == null) return false;
            try
            {
                int id = shop.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(shop);
                if (id == 0 || pointer == IntPtr.Zero) return false;
                if (ComponentsByShop.TryGetValue(id, out ShopComponents cached) &&
                    cached.ShopPointer == pointer && cached.Shop != null &&
                    Time.unscaledTime < cached.RefreshAt)
                {
                    baker = cached.Baker;
                    shopTag = cached.ShopTag;
                    return true;
                }

                cached = new ShopComponents
                {
                    Shop = shop,
                    ShopPointer = pointer,
                    Baker = shop.GetComponent<Baker>(),
                    ShopTag = shop.GetComponent<ShopTag>(),
                    RefreshAt = Time.unscaledTime + ReconcileSeconds
                };
                ComponentsByShop[id] = cached;
                baker = cached.Baker;
                shopTag = cached.ShopTag;
                return true;
            }
            catch { return false; }
        }

        internal static void Remove(PayableShop shop)
        {
            if (shop == null) return;
            try
            {
                int id = shop.GetInstanceID();
                ShopIds.Remove(id);
                ComponentsByShop.Remove(id);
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
            StaleComponentIds.Clear();
            foreach (KeyValuePair<int, ShopComponents> pair in ComponentsByShop)
                if (!ShopIds.Contains(pair.Key) || pair.Value.Shop == null) StaleComponentIds.Add(pair.Key);
            for (int i = 0; i < StaleComponentIds.Count; i++) ComponentsByShop.Remove(StaleComponentIds[i]);
            StaleComponentIds.Clear();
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

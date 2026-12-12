using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>
    /// Tracks live, unpicked products that still refer to a native tool shop or Bakery.
    /// PayableShop.GetItemCount is kept as the authoritative shop-slot count; this registry
    /// preserves the older population-reservation meaning for products that drift beyond the
    /// native shop's three-unit slot radius.
    /// </summary>
    internal static class NativeShopProductRegistry
    {
        private const float ReconcileSeconds = 8f;
        private const float RetrySeconds = 1f;
        private sealed class ShopProducts
        {
            internal PayableShop Shop;
            internal IntPtr Pointer;
            internal readonly Dictionary<int, Droppable> Items = new Dictionary<int, Droppable>(4);
        }

        private static readonly Dictionary<int, ShopProducts> ByShop = new Dictionary<int, ShopProducts>(16);
        private static readonly Dictionary<int, int> OwnerByItem = new Dictionary<int, int>(32);
        private static readonly HashSet<int> SeenItems = new HashSet<int>();
        private static readonly List<int> StaleItems = new List<int>(16);
        private static readonly List<int> StaleShops = new List<int>(8);
        private static bool _ready;
        private static bool _ambiguousIdentity;
        private static float _nextReconcile;
        private static string _lastReconcileError;

        private static bool Enabled
        {
            get { return Plugin.EnableNativeShopProductRegistry == null || Plugin.EnableNativeShopProductRegistry.Value; }
        }

        internal static void Reset()
        {
            ByShop.Clear();
            OwnerByItem.Clear();
            SeenItems.Clear();
            StaleItems.Clear();
            StaleShops.Clear();
            _ready = false;
            _ambiguousIdentity = false;
            _nextReconcile = 0f;
            _lastReconcileError = null;
        }

        internal static void Maintain(PerformanceSubsystem subsystem)
        {
            if (!Enabled)
            {
                _ready = false;
                _nextReconcile = 0f;
                return;
            }
            if (Time.unscaledTime < _nextReconcile) return;
            try
            {
                Il2CppReferenceArray<UnityEngine.Object> found = UnityObjectScanCache.FindObjects<Droppable>(subsystem);
                if (found == null) throw new InvalidOperationException("Unity returned a null Droppable collection");
                SeenItems.Clear();
                _ambiguousIdentity = false;
                for (int i = 0; i < found.Length; i++)
                {
                    UnityEngine.Object native = found[i];
                    Droppable item = native == null ? null : native.TryCast<Droppable>();
                    if (item == null || !TryRegister(item, out int itemId)) continue;
                    SeenItems.Add(itemId);
                }

                StaleItems.Clear();
                foreach (KeyValuePair<int, int> pair in OwnerByItem)
                    if (!SeenItems.Contains(pair.Key)) StaleItems.Add(pair.Key);
                for (int i = 0; i < StaleItems.Count; i++) RemoveById(StaleItems[i]);
                StaleItems.Clear();
                PruneEmptyShops();
                _ready = true;
                _lastReconcileError = null;
                _nextReconcile = Time.unscaledTime + ReconcileSeconds;
            }
            catch (Exception ex)
            {
                _ready = false;
                _lastReconcileError = ex.GetType().Name + ": " + ex.Message;
                _nextReconcile = Time.unscaledTime + RetrySeconds;
            }
        }

        internal static bool TryGetCounts(PayableShop shop, bool bakery, Droppable prefab,
            out int tools, out int breads, out string reason)
        {
            tools = 0;
            breads = 0;
            reason = null;
            if (!Enabled) { reason = "incremental native shop product registry is disabled"; return false; }
            if (!_ready)
            {
                reason = "native shop product registry is not reconciled" +
                    (_lastReconcileError == null ? string.Empty : ": " + _lastReconcileError);
                return false;
            }
            if (_ambiguousIdentity)
            { reason = "an active shop-linked product has no valid Unity instance ID"; return false; }
            if (shop == null || prefab == null)
            { reason = "native shop or product prefab is unavailable"; return false; }

            int shopId;
            IntPtr shopPointer;
            if (!TryGetShopIdentity(shop, out shopId, out shopPointer))
            { reason = "native shop identity is unavailable"; return false; }
            if (!ByShop.TryGetValue(shopId, out ShopProducts products)) return true;
            if (products.Pointer != shopPointer || products.Shop == null)
            { reason = "native shop identity changed before product reconciliation"; return false; }

            StaleItems.Clear();
            foreach (KeyValuePair<int, Droppable> pair in products.Items)
            {
                Droppable item = pair.Value;
                try
                {
                    if (item == null || item.gameObject == null || !item.gameObject.activeInHierarchy ||
                        item.pickedUp || item.parentShopRef != shop)
                    { StaleItems.Add(pair.Key); continue; }

                    bool itemIsTool = item.TryCast<DroppableTool>() != null;
                    if (bakery)
                    {
                        if (itemIsTool || item.GetType() != prefab.GetType())
                        { reason = "active Bakery product type does not match the native bread prefab; instanceId=" + pair.Key; return false; }
                        breads++;
                    }
                    else if (itemIsTool)
                    {
                        tools++;
                    }
                }
                catch (Exception ex)
                {
                    reason = "shop-linked product could not be validated; instanceId=" + pair.Key + "; " + ex.GetType().Name + ": " + ex.Message;
                    return false;
                }
            }
            for (int i = 0; i < StaleItems.Count; i++) RemoveById(StaleItems[i]);
            StaleItems.Clear();
            return true;
        }

        internal static void Register(Droppable item)
        {
            if (!Enabled || item == null) return;
            try { TryRegister(item, out _); }
            catch { }
        }

        internal static void Remove(Droppable item)
        {
            if (item == null) return;
            try
            {
                int id = item.GetInstanceID();
                if (id != 0 && OwnerByItem.TryGetValue(id, out int ownerId) &&
                    ByShop.TryGetValue(ownerId, out ShopProducts products) &&
                    products.Items.TryGetValue(id, out Droppable existing) &&
                    (existing == null || NativeObjectIdentity.Get(existing) == NativeObjectIdentity.Get(item)))
                    RemoveById(id);
            }
            catch { }
        }

        private static bool TryRegister(Droppable item, out int itemId)
        {
            itemId = 0;
            if (item == null || item.gameObject == null || !item.gameObject.activeInHierarchy || item.pickedUp) return false;
            PayableShop shop = item.parentShopRef;
            if (shop == null || !IsRelevantShop(shop)) return false;
            itemId = item.GetInstanceID();
            if (itemId == 0)
            {
                _ambiguousIdentity = true;
                return false;
            }
            if (!TryGetShopIdentity(shop, out int shopId, out IntPtr shopPointer)) return false;
            if (OwnerByItem.TryGetValue(itemId, out int priorOwner) && priorOwner != shopId) RemoveById(itemId);
            if (!ByShop.TryGetValue(shopId, out ShopProducts products) || products.Pointer != shopPointer || products.Shop == null)
            {
                products = new ShopProducts { Shop = shop, Pointer = shopPointer };
                ByShop[shopId] = products;
            }
            products.Items[itemId] = item;
            OwnerByItem[itemId] = shopId;
            return true;
        }

        private static bool IsRelevantShop(PayableShop shop)
        {
            if (shop == null || shop.gameObject == null) return false;
            string tag = shop.gameObject.tag;
            return tag == "ShopScythe" || tag == "ShopHammer" || tag == "ShopBow" || shop.GetComponent<Baker>() != null;
        }

        private static bool TryGetShopIdentity(PayableShop shop, out int id, out IntPtr pointer)
        {
            id = 0;
            pointer = IntPtr.Zero;
            try
            {
                if (shop == null) return false;
                id = shop.GetInstanceID();
                pointer = NativeObjectIdentity.Get(shop);
                return id != 0 && pointer != IntPtr.Zero;
            }
            catch { return false; }
        }

        private static void RemoveById(int itemId)
        {
            if (!OwnerByItem.TryGetValue(itemId, out int ownerId)) return;
            OwnerByItem.Remove(itemId);
            if (ByShop.TryGetValue(ownerId, out ShopProducts products)) products.Items.Remove(itemId);
        }

        private static void PruneEmptyShops()
        {
            StaleShops.Clear();
            foreach (KeyValuePair<int, ShopProducts> pair in ByShop)
                if (pair.Value.Shop == null || pair.Value.Items.Count == 0) StaleShops.Add(pair.Key);
            for (int i = 0; i < StaleShops.Count; i++) ByShop.Remove(StaleShops[i]);
            StaleShops.Clear();
        }
    }

    [HarmonyPatch(typeof(PayableShop), "AddItem")]
    internal static class NativeShopProductAddPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Droppable __0) { NativeShopProductRegistry.Register(__0); }
    }

    [HarmonyPatch(typeof(Droppable), "OnEnable")]
    internal static class NativeShopProductEnablePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Droppable __instance) { NativeShopProductRegistry.Register(__instance); }
    }

    [HarmonyPatch(typeof(Droppable), "OnDisable")]
    internal static class NativeShopProductDisablePatch
    {
        [HarmonyPrefix]
        private static void Prefix(Droppable __instance) { NativeShopProductRegistry.Remove(__instance); }
    }

    [HarmonyPatch(typeof(Droppable), "set_pickedUp")]
    internal static class NativeShopProductPickupPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Droppable __instance, bool __0)
        {
            if (__0) NativeShopProductRegistry.Remove(__instance);
            else NativeShopProductRegistry.Register(__instance);
        }
    }
}

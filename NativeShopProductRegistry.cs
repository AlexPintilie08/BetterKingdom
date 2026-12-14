using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>
    /// Tracks live, unpicked products linked to a native tool shop or Bakery. Native
    /// PayableShop.GetItemCount remains authoritative for shop capacity; aggregate reservations
    /// preserve products that remain linked after native slot pruning.
    /// </summary>
    internal static class NativeShopProductRegistry
    {
        // Product add/pickup/enable/disable callbacks keep the live index current.
        // The global Droppable scan is only a repair path and includes unrelated
        // currency/interactive drops, so keep it infrequent for large worlds.
        private const float ReconcileSeconds = 30f;
        private const float FirstRepairDelaySeconds = 4f;
        private const float RetrySeconds = 1f;

        private enum ProductKind : byte { Ignored, Tool, Bread, Ambiguous }

        private struct ProductEntry
        {
            internal Droppable Item;
            internal int ShopId;
            internal IntPtr ShopPointer;
            internal ProductKind Kind;
        }

        private sealed class ShopProducts
        {
            internal PayableShop Shop;
            internal IntPtr Pointer;
            internal Type PrefabType;
            internal bool IsBakery;
            internal int Tools;
            internal int Breads;
            internal int Ambiguous;
            internal readonly Dictionary<int, Droppable> Items = new Dictionary<int, Droppable>(4);
        }

        private static readonly Dictionary<int, ShopProducts> ByShop = new Dictionary<int, ShopProducts>(16);
        private static readonly Dictionary<int, ProductEntry> Entries = new Dictionary<int, ProductEntry>(32);
        private static readonly HashSet<int> SeenItems = new HashSet<int>();
        private static readonly List<int> StaleItems = new List<int>(16);
        private static readonly List<int> ShopItemIds = new List<int>(16);
        private static readonly List<int> StaleShops = new List<int>(8);
        private static bool _ready;
        private static bool _reconciling;
        private static bool _needsReconcile;
        private static bool _ambiguousIdentity;
        private static bool _hasCompletedInitialReconcile;
        private static float _nextReconcile;
        private static string _lastReconcileError;

        private static bool Enabled
        {
            get { return Plugin.EnableNativeShopProductRegistry == null || Plugin.EnableNativeShopProductRegistry.Value; }
        }

        internal static void Reset()
        {
            ByShop.Clear();
            Entries.Clear();
            SeenItems.Clear();
            StaleItems.Clear();
            ShopItemIds.Clear();
            StaleShops.Clear();
            _ready = false;
            _reconciling = false;
            _needsReconcile = false;
            _ambiguousIdentity = false;
            _hasCompletedInitialReconcile = false;
            _nextReconcile = 0f;
            _lastReconcileError = null;
        }

        internal static void Maintain(PerformanceSubsystem subsystem)
        {
            if (!Enabled)
            {
                _ready = false;
                _needsReconcile = true;
                _nextReconcile = 0f;
                return;
            }
            if (!_hasCompletedInitialReconcile && !_needsReconcile && _nextReconcile <= 0f)
            {
                // NativeShopRegistry's initial PayableShop snapshot runs first. Give
                // the world four seconds to settle before the broader Droppable repair
                // scan so the two global queries never stack on scene activation.
                _nextReconcile = Time.unscaledTime + FirstRepairDelaySeconds;
                return;
            }
            if (!_needsReconcile && Time.unscaledTime < _nextReconcile) return;

            _reconciling = true;
            _ready = false;
            _needsReconcile = false;
            _ambiguousIdentity = false;
            SeenItems.Clear();
            try
            {
                Il2CppReferenceArray<UnityEngine.Object> found = UnityObjectScanCache.FindObjects<Droppable>(subsystem);
                if (found == null) throw new InvalidOperationException("Unity returned a null Droppable collection");
                for (int i = 0; i < found.Length; i++)
                {
                    UnityEngine.Object native = found[i];
                    Droppable item = native == null ? null : native.TryCast<Droppable>();
                    if (item != null && TryRegister(item, out int itemId)) SeenItems.Add(itemId);
                }

                StaleItems.Clear();
                foreach (KeyValuePair<int, ProductEntry> pair in Entries)
                    if (!SeenItems.Contains(pair.Key)) StaleItems.Add(pair.Key);
                for (int i = 0; i < StaleItems.Count; i++) RemoveById(StaleItems[i]);
                StaleItems.Clear();
                PruneEmptyShops();
                _ready = true;
                _needsReconcile = false;
                _lastReconcileError = null;
                _nextReconcile = Time.unscaledTime +
                    (_hasCompletedInitialReconcile ? ReconcileSeconds : FirstRepairDelaySeconds);
                _hasCompletedInitialReconcile = true;
            }
            catch (Exception ex)
            {
                _ready = false;
                _needsReconcile = true;
                _lastReconcileError = ex.GetType().Name + ": " + ex.Message;
                _nextReconcile = Time.unscaledTime + RetrySeconds;
            }
            finally { _reconciling = false; }
        }

        internal static bool TryGetCounts(PayableShop shop, bool bakery, Droppable prefab,
            out int tools, out int breads, out string reason)
        {
            tools = 0;
            breads = 0;
            reason = null;
            if (!Enabled) { reason = "incremental native shop product registry is disabled"; return false; }
            if (!_ready || _needsReconcile)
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
            if (products.Pointer != shopPointer || products.Shop == null || products.IsBakery != bakery ||
                products.PrefabType != prefab.GetType())
            {
                RequestReconcile();
                reason = "native shop identity or prefab metadata changed; product counts are being reconciled";
                return false;
            }
            if (products.Ambiguous > 0)
            { reason = "an active Bakery product type does not match the current native bread prefab"; return false; }
            tools = products.Tools;
            breads = products.Breads;
            return true;
        }

        internal static void Register(Droppable item)
        {
            if (!Enabled || item == null) return;
            try { TryRegister(item, out _); }
            catch { RequestReconcile(); }
        }

        internal static void Remove(Droppable item)
        {
            if (item == null) return;
            try
            {
                int id = item.GetInstanceID();
                if (id == 0 || !Entries.TryGetValue(id, out ProductEntry entry)) return;
                if (entry.Item == null || NativeObjectIdentity.Get(entry.Item) == NativeObjectIdentity.Get(item))
                    RemoveById(id);
            }
            catch { RequestReconcile(); }
        }

        private static bool TryRegister(Droppable item, out int itemId)
        {
            itemId = 0;
            if (item == null || item.gameObject == null || !item.gameObject.activeInHierarchy || item.pickedUp) return false;
            PayableShop shop = item.parentShopRef;
            if (shop == null || shop.gameObject == null) return false;

            bool bakery = shop.GetComponent<Baker>() != null;
            string tag = shop.gameObject.tag;
            if (!bakery && tag != "ShopScythe" && tag != "ShopHammer" && tag != "ShopBow" &&
                tag != "ShopPikeLeft" && tag != "ShopPikeRight" &&
                tag != "ShopNinjaLeft" && tag != "ShopNinjaRight") return false;
            Droppable prefab = shop.itemPrefab;
            if (prefab == null) return false;

            itemId = item.GetInstanceID();
            if (itemId == 0)
            {
                _ambiguousIdentity = true;
                return false;
            }
            int shopId;
            IntPtr shopPointer;
            if (!TryGetShopIdentity(shop, out shopId, out shopPointer)) return false;

            bool isTool = item.TryCast<DroppableTool>() != null;
            ProductKind kind = bakery
                ? (isTool || item.GetType() != prefab.GetType() ? ProductKind.Ambiguous : ProductKind.Bread)
                : (isTool ? ProductKind.Tool : ProductKind.Ignored);

            if (Entries.TryGetValue(itemId, out ProductEntry previous))
            {
                bool sameObject = previous.Item != null && NativeObjectIdentity.Get(previous.Item) == NativeObjectIdentity.Get(item);
                if (sameObject && previous.ShopId == shopId && previous.ShopPointer == shopPointer && previous.Kind == kind &&
                    ByShop.TryGetValue(shopId, out ShopProducts current) && current.Pointer == shopPointer &&
                    current.IsBakery == bakery && current.PrefabType == prefab.GetType())
                    return true;
                RemoveById(itemId);
            }

            if (kind == ProductKind.Ignored) return false;
            if (!ByShop.TryGetValue(shopId, out ShopProducts products))
            {
                products = new ShopProducts { Shop = shop, Pointer = shopPointer, PrefabType = prefab.GetType(), IsBakery = bakery };
                ByShop.Add(shopId, products);
            }
            else if (products.Pointer != shopPointer || products.IsBakery != bakery || products.PrefabType != prefab.GetType())
            {
                ResetShop(shopId);
                products = new ShopProducts { Shop = shop, Pointer = shopPointer, PrefabType = prefab.GetType(), IsBakery = bakery };
                ByShop[shopId] = products;
                if (!_reconciling) RequestReconcile();
            }

            products.Items.Add(itemId, item);
            ProductEntry entry = new ProductEntry { Item = item, ShopId = shopId, ShopPointer = shopPointer, Kind = kind };
            Entries[itemId] = entry;
            AddCount(products, kind, 1);
            return true;
        }

        private static void AddCount(ShopProducts products, ProductKind kind, int delta)
        {
            if (kind == ProductKind.Tool) products.Tools += delta;
            else if (kind == ProductKind.Bread) products.Breads += delta;
            else if (kind == ProductKind.Ambiguous) products.Ambiguous += delta;
        }

        private static void RemoveById(int itemId)
        {
            if (!Entries.TryGetValue(itemId, out ProductEntry entry)) return;
            Entries.Remove(itemId);
            if (!ByShop.TryGetValue(entry.ShopId, out ShopProducts products)) return;
            products.Items.Remove(itemId);
            AddCount(products, entry.Kind, -1);
            if (products.Items.Count == 0) ByShop.Remove(entry.ShopId);
        }

        private static void ResetShop(int shopId)
        {
            if (!ByShop.TryGetValue(shopId, out ShopProducts products)) return;
            ShopItemIds.Clear();
            foreach (KeyValuePair<int, Droppable> pair in products.Items) ShopItemIds.Add(pair.Key);
            for (int i = 0; i < ShopItemIds.Count; i++) Entries.Remove(ShopItemIds[i]);
            ShopItemIds.Clear();
            ByShop.Remove(shopId);
        }

        private static void PruneEmptyShops()
        {
            StaleShops.Clear();
            foreach (KeyValuePair<int, ShopProducts> pair in ByShop)
                if (pair.Value.Shop == null || pair.Value.Items.Count == 0) StaleShops.Add(pair.Key);
            for (int i = 0; i < StaleShops.Count; i++) ByShop.Remove(StaleShops[i]);
            StaleShops.Clear();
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

        private static void RequestReconcile()
        {
            _ready = false;
            _needsReconcile = true;
            _nextReconcile = 0f;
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

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterKingdom.Collectors
{
    internal struct SpecialistPopulationSnapshot
    {
        internal int PikemenLeft;
        internal int PikemenRight;
        internal int NinjasLeft;
        internal int NinjasRight;
        internal bool PikeShopLeft;
        internal bool PikeShopRight;
        internal bool NinjaShopLeft;
        internal bool NinjaShopRight;
        internal bool UsesNinja;
        internal bool CultureAmbiguous;

        internal int LeftTotal { get { return PikemenLeft + NinjasLeft; } }
        internal int RightTotal { get { return PikemenRight + NinjasRight; } }
        internal int SupportedSideCount { get { return (SupportsLeft ? 1 : 0) + (SupportsRight ? 1 : 0); } }
        internal bool HasPikeCulture
        { get { return !UsesNinja && !CultureAmbiguous && (PikeShopLeft || PikeShopRight || LeftTotal > 0 || RightTotal > 0); } }
        internal bool SupportsLeft
        { get { return !CultureAmbiguous && (UsesNinja ? NinjaShopLeft : HasPikeCulture && PikeShopLeft); } }
        internal bool SupportsRight
        { get { return !CultureAmbiguous && (UsesNinja ? NinjaShopRight : HasPikeCulture && PikeShopRight); } }
        internal string DisplayName { get { return UsesNinja ? "Ninja" : HasPikeCulture ? "Pikemen" : "Pikes/Ninja"; } }

        internal AutoBankerPurchaseKind LeftPurchaseKind
        {
            get
            {
                if (CultureAmbiguous) return AutoBankerPurchaseKind.None;
                return UsesNinja ? AutoBankerPurchaseKind.NinjaLeft :
                    HasPikeCulture ? AutoBankerPurchaseKind.PikeLeft : AutoBankerPurchaseKind.None;
            }
        }

        internal AutoBankerPurchaseKind RightPurchaseKind
        {
            get
            {
                if (CultureAmbiguous) return AutoBankerPurchaseKind.None;
                return UsesNinja ? AutoBankerPurchaseKind.NinjaRight :
                    HasPikeCulture ? AutoBankerPurchaseKind.PikeRight : AutoBankerPurchaseKind.None;
            }
        }
    }

    /// <summary>
    /// Reads the island's native Character registry and native sided specialist shops. The shop's
    /// item prefab must be a real DroppableTool; promotion and side assignment remain native.
    /// </summary>
    internal static class SpecialistPopulationResolver
    {
        private const float CacheSeconds = 0.75f;
        private static SpecialistPopulationSnapshot _cached;
        private static int _cachedKingdomId;
        private static int _cachedSceneHandle = -1;
        private static float _cachedAt = -1f;
        private static bool _valid;

        internal static bool TryRead(Kingdom kingdom, out SpecialistPopulationSnapshot snapshot, out string reason)
        {
            snapshot = default(SpecialistPopulationSnapshot);
            reason = null;
            if (kingdom == null) { reason = "native Kingdom is unavailable"; return false; }
            try
            {
                Scene scene = SceneManager.GetActiveScene();
                if (!scene.IsValid() || !scene.isLoaded)
                { reason = "active playable scene is unavailable"; return false; }
                int kingdomId = kingdom.GetInstanceID();
                float now = Time.unscaledTime;
                if (_valid && _cachedKingdomId == kingdomId && _cachedSceneHandle == scene.handle &&
                    now >= _cachedAt && now - _cachedAt <= CacheSeconds)
                {
                    snapshot = _cached;
                    return true;
                }

                if (!SmartRecruitmentPopulation.TryReadCached(kingdom,
                    out SmartPopulationSnapshot population, out reason))
                {
                    _valid = false;
                    return false;
                }
                if (!population.SpecialistDataKnown)
                { _valid = false; reason = "native specialist population has a duplicate or invalid side assignment"; return false; }
                SpecialistPopulationSnapshot next = new SpecialistPopulationSnapshot
                {
                    PikemenLeft = population.PikemenLeft,
                    PikemenRight = population.PikemenRight,
                    NinjasLeft = population.NinjasLeft,
                    NinjasRight = population.NinjasRight
                };
                if (!TryReadNativeShops(scene, ref next, out reason))
                {
                    _valid = false;
                    return false;
                }

                ResolveCulture(ref next);
                _cached = next;
                _cachedKingdomId = kingdomId;
                _cachedSceneHandle = scene.handle;
                _cachedAt = now;
                _valid = true;
                snapshot = next;
                return true;
            }
            catch (Exception ex)
            {
                _valid = false;
                reason = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        internal static void Invalidate()
        {
            _valid = false;
            _cachedAt = -1f;
            _cachedSceneHandle = -1;
            _cachedKingdomId = 0;
            _cached = default(SpecialistPopulationSnapshot);
        }

        private static bool TryReadNativeShops(Scene scene, ref SpecialistPopulationSnapshot snapshot, out string reason)
        {
            reason = null;
            if (!NativeShopRegistry.TryGetShops(PerformanceSubsystem.AutoBanker,
                out List<PayableShop> shops, out string registryReason))
            { reason = "native specialist shop registry unavailable: " + registryReason; return false; }

            for (int i = 0; i < shops.Count; i++)
            {
                PayableShop shop = shops[i];
                if (shop == null || shop.gameObject == null || !shop.isActiveAndEnabled || !shop.gameObject.activeInHierarchy) continue;
                Scene shopScene = shop.gameObject.scene;
                if (!shopScene.IsValid() || !shopScene.isLoaded || shopScene.handle != scene.handle) continue;
                string ownerTag = shop.gameObject.tag;
                if (ownerTag != "ShopPikeLeft" && ownerTag != "ShopPikeRight" &&
                    ownerTag != "ShopNinjaLeft" && ownerTag != "ShopNinjaRight") continue;

                if (!NativeShopRegistry.TryGetStableComponents(shop, out _, out ShopTag tag) || tag == null)
                { reason = "specialist shop has no stable native ShopTag component"; return false; }
                PayableShop.ShopType type = tag.type;
                string expectedTag = NativeTag(type);
                if (expectedTag == null || !string.Equals(ownerTag, expectedTag, StringComparison.Ordinal))
                { reason = "specialist shop tag does not match ShopTag.type=" + type; return false; }
                if (shop.itemPrefab == null || shop.itemPrefab.TryCast<DroppableTool>() == null || shop.maxItems <= 0)
                { reason = "specialist shop does not expose a native DroppableTool prefab and positive stock capacity"; return false; }

                switch (type)
                {
                    case PayableShop.ShopType.PikeLeft: snapshot.PikeShopLeft = true; break;
                    case PayableShop.ShopType.PikeRight: snapshot.PikeShopRight = true; break;
                    case PayableShop.ShopType.NinjaLeft: snapshot.NinjaShopLeft = true; break;
                    case PayableShop.ShopType.NinjaRight: snapshot.NinjaShopRight = true; break;
                }
            }
            return true;
        }

        private static void ResolveCulture(ref SpecialistPopulationSnapshot snapshot)
        {
            bool pikeShop = snapshot.PikeShopLeft || snapshot.PikeShopRight;
            bool ninjaShop = snapshot.NinjaShopLeft || snapshot.NinjaShopRight;
            bool hasPikes = snapshot.PikemenLeft + snapshot.PikemenRight > 0;
            bool hasNinjas = snapshot.NinjasLeft + snapshot.NinjasRight > 0;
            if (pikeShop && ninjaShop)
            {
                if (hasPikes == hasNinjas)
                {
                    snapshot.CultureAmbiguous = true;
                    return;
                }
                snapshot.UsesNinja = hasNinjas;
            }
            else snapshot.UsesNinja = ninjaShop || (!pikeShop && hasNinjas && !hasPikes);
        }

        private static string NativeTag(PayableShop.ShopType type)
        {
            switch (type)
            {
                case PayableShop.ShopType.PikeLeft: return "ShopPikeLeft";
                case PayableShop.ShopType.PikeRight: return "ShopPikeRight";
                case PayableShop.ShopType.NinjaLeft: return "ShopNinjaLeft";
                case PayableShop.ShopType.NinjaRight: return "ShopNinjaRight";
                default: return null;
            }
        }
    }
}

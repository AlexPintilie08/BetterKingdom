using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

using MainPlugin = BetterKingdom.Collectors.Plugin;

namespace BetterKingdom.Collectors.IntegratedShop
{
    public sealed class IntegratedShopMarker : MonoBehaviour
    {
        public string Identity = "";
        public int VisualVersion;
        public IntegratedShopMarker(IntPtr ptr) : base(ptr) { }
    }

    public sealed class IntegratedShopRuntime : MonoBehaviour
    {
        private const float RetrySeconds = 2f;
        private const float Epsilon = 0.01f;
        private const int CurrentVisualVersion = 9;
        private const int CurrentPlacementPolicyVersion = 5;
        private static IntegratedShopRuntime _instance;
        private float _nextTick;
        private float _nextConflictCheck;
        private float _nextLog;
        private string _lastMessage;
        private string _identity;
        private int _kingdomInstance;
        private int _activeSceneHandle = -1;
        private int _rootInstanceId;
        private string _wallSignature;
        private ShopRecord _record;
        private PrototypeStore _store;
        private GameObject _root;
        private Bounds _footprint;
        private bool _reportedIdentityWait;
        private bool _reportedLegacyConflict;
        private bool _reportedPurchaseLifecycleBlocked;
        private bool _nativePurchaseLifecycleLocked;
        private bool _nativePurchaseProxyReady;
        private float _nextPurchaseProxyCheck;
        private PayableShop _purchaseShop;
        private GameObject _paymentRoot;
        private Il2CppSystem.Action<Droppable> _purchaseHandler;
        private SpriteRenderer[] _bagSlots;
        private readonly HashSet<int> _processedPurchaseItems = new HashSet<int>();
        private readonly HashSet<int> _reportedNativeShopIds = new HashSet<int>();
        private readonly Dictionary<int, NativeShopProbe> _nativeShopProbes = new Dictionary<int, NativeShopProbe>();

        public IntegratedShopRuntime(IntPtr ptr) : base(ptr) { }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                UnityEngine.Object.Destroy(gameObject);
                return;
            }
            _instance = this;
            try { _activeSceneHandle = SceneManager.GetActiveScene().handle; }
            catch { _activeSceneHandle = -1; }
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            _instance = null;
            CleanupAllOwnedRoots("runtime destroyed");
            IntegratedShopArt.Cleanup();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + RetrySeconds;
            try { Tick(); }
            catch (Exception ex) { Report("runtime safely deferred after " + ex.GetType().Name + ": " + ex.Message, true); }
        }

        private void Tick()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.CollectorShopPlacement))
            {
            if (MainPlugin.EnableIndependentShop == null || !MainPlugin.EnableIndependentShop.Value)
            {
                CleanupAllOwnedRoots("prototype disabled");
                IntegratedShopArt.Cleanup();
                return;
            }

            int activeSceneHandle = SceneManager.GetActiveScene().handle;
            if (_activeSceneHandle >= 0 && activeSceneHandle != _activeSceneHandle)
            {
                CleanupAllOwnedRoots("active scene changed");
                IntegratedShopArt.Cleanup();
                _wallSignature = null;
            }
            _activeSceneHandle = activeSceneHandle;

            if (!TryResolveCampaignIdentity(out string campaign, out int island, out Kingdom kingdom, out Game game))
            {
                CleanupRoot("campaign, island, or native managers are not ready");
                if (!_reportedIdentityWait) Report("waiting for native campaign identity and island state; placement is withheld", false);
                _reportedIdentityWait = true;
                return;
            }
            _reportedIdentityWait = false;

            if (Managers.IsP2Active)
            {
                CleanupAllOwnedRoots("multiplayer is disabled for this prototype");
                IntegratedShopArt.Cleanup();
                Report("placement and purchases withheld while P2 is active", false);
                return;
            }

            if (IsExternalPrototypeLoaded())
            {
                CleanupAllOwnedRoots("separate IndependentShop prototype is active");
                IntegratedShopArt.Cleanup();
                Report("integrated shop withheld because IndependentShop prototype 0.1.5 is active; only one Collector shop may run", true);
                return;
            }

            bool legacyEnabled;
            if (!TryReadMainConfig("EnableCollectorShop", out legacyEnabled) || legacyEnabled)
            {
                CleanupAllOwnedRoots("legacy Scythe-clone shop must be disabled in Better Kingdom");
                IntegratedShopArt.Cleanup();
                if (!_reportedLegacyConflict)
                    Report("legacy Better Kingdom Collector Shop is enabled or unreadable; prototype withheld to prevent the Scythe registry collision", true);
                _reportedLegacyConflict = true;
                return;
            }
            _reportedLegacyConflict = false;

            string nextIdentity = IntegratedShopRules.IslandIdentity(campaign, island);
            int currentKingdom = kingdom.GetInstanceID();
            IntegratedShopRules.IdentityTransition transition = IntegratedShopRules.CompareIdentity(
                _identity, _kingdomInstance, nextIdentity, currentKingdom);
            if (transition == IntegratedShopRules.IdentityTransition.CampaignOrIslandChanged)
            {
                CleanupAllOwnedRoots("campaign or island changed");
                IntegratedShopArt.Cleanup();
                _identity = nextIdentity;
                _record = null;
                _wallSignature = null;
                _store = new PrototypeStore(MainPlugin.ConfigPath);
                string error;
                if (!_store.TryLoad(campaign, island, out _record, out error))
                {
                    if (error != "No record")
                    {
                        _record = null;
                        Report("placement withheld because this island's position sidecar is invalid: " + error, true);
                        return;
                    }
                    _record = new ShopRecord
                    {
                        CampaignKey = campaign,
                        Island = island,
                        PlacementPolicyVersion = CurrentPlacementPolicyVersion
                    };
                }
                bool hadSavedPosition = _record.HasPosition;
                float previousSavedX = _record.X;
                bool updatedPlacementPolicy = IntegratedShopRules.UpgradeSavedPlacementPolicy(
                    _record, CurrentPlacementPolicyVersion);
                if (updatedPlacementPolicy)
                {
                    if (!_store.TrySave(_record, out string migrationError))
                    {
                        _record = null;
                        Report("placement withheld because placement-policy metadata could not be persisted: " + migrationError, true);
                        return;
                    }
                    Report("migrated placement policy to v" + CurrentPlacementPolicyVersion +
                        (hadSavedPosition ? "; discarded legacy saved x=" + F(previousSavedX) : "; no legacy coordinate was stored") +
                        "; recalculating from current protected wall, ground, and occupancy geometry", true);
                }
                _kingdomInstance = currentKingdom;
            }
            else if (transition == IntegratedShopRules.IdentityTransition.SceneInstanceChanged)
            {
                CleanupAllOwnedRoots("scene instance changed");
                IntegratedShopArt.Cleanup();
                _wallSignature = null;
                _kingdomInstance = currentKingdom;
            }

            if (_record == null || _store == null) return;

            if (TryAdoptOrCleanExistingRoot(nextIdentity))
            {
                if (_wallSignature == null && !IsCurrentLocationProtected(kingdom, out string existingProtectionFailure))
                {
                    InvalidateAndRemoveCurrentRoot("existing saved kiosk failed current protection validation: " + existingProtectionFailure);
                    return;
                }
                TrackWallStateChange(kingdom);
                if (_root != null && Time.unscaledTime >= _nextConflictCheck)
                {
                    _nextConflictCheck = Time.unscaledTime + 5f;
                    if (!CurrentShopSpacingIsValid(out string conflict))
                        InvalidateAndRemoveCurrentRoot("new native shop violates measured clearance: " + conflict);
                }
                EnsureNativePurchaseShop();
                return;
            }

            if (_root != null)
            {
                TrackWallStateChange(kingdom);
                return;
            }

            if (!TryGetVisualSource(out GameObject source, out string sourceError))
            { Report("active-biome Scythe visuals unavailable: " + sourceError, false); return; }
            if (!IntegratedShopArt.TryCreate(source, out IndependentShopVisual visual, out string visualError))
            { Report("active-biome shop template cannot load and size the Collector PNG art: " + visualError, false); return; }
            if (visual == null || visual.Sprite == null || visual.WorldSize.x <= 0f || visual.WorldSize.y <= 0f)
            { Report("original Collector kiosk visual has no valid world footprint", true); return; }

            List<CandidateSegment> segments = ReadProtectedSegments(kingdom, out float center, out string wallError);
            if (segments == null)
            { Report("wall placement data unavailable: " + wallError, false); return; }
            if (!TryReadNativeShopBlockers(out List<NativeShopBlocker> nativeShops, out string blockerError))
            { Report("placement withheld because native shop geometry is incomplete: " + blockerError, false); return; }
            List<Collider2D> grounds = FindGroundColliders();
            List<GroundSpan> groundSpans = BuildGroundSpans(grounds);
            if (groundSpans.Count == 0)
            { Report("no enabled solid Ground collider is available", false); return; }

            var blockers = new List<PlacementBlocker>(nativeShops.Count);
            for (int i = 0; i < nativeShops.Count; i++)
                blockers.Add(new PlacementBlocker(nativeShops[i].Bounds.min.x, nativeShops[i].Bounds.max.x));
            List<float> candidates = IntegratedShopRules.CandidateXs(segments, center, visual.WorldSize.x * 0.5f, blockers);
            var rejected = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                float x = candidates[i];
                CandidateSegment segment;
                if (!TryGetSegment(segments, x, out segment)) { AddReject(rejected, "x=" + F(x) + " no adjacent wall segment"); continue; }
                float halfWidth = visual.WorldSize.x * 0.5f;
                if (!IntegratedShopRules.IsEligible(segment, x, center, halfWidth, true, true, (int)TechnologyAge.Stone))
                { AddReject(rejected, "x=" + F(x) + " walls are damaged, below Stone, central, or footprint crosses a wall"); continue; }
                if (TryFindShopClearanceConflict(x, halfWidth, nativeShops, out string nearbyShop, out float edgeGap))
                { AddReject(rejected, "x=" + F(x) + " too close to " + nearbyShop + " (edge gap " + F(edgeGap) + ")"); continue; }

                float groundY;
                if (!IntegratedShopRules.ContinuousGround(x - halfWidth, x + halfWidth, groundSpans, Epsilon, out groundY))
                { AddReject(rejected, "x=" + F(x) + " ground gap or uneven ground"); continue; }
                if (!HasGroundSupport(x - halfWidth, x + halfWidth, groundY, grounds))
                { AddReject(rejected, "x=" + F(x) + " Ground collider support is incomplete"); continue; }

                Vector3 rootPosition = new Vector3(x, groundY, source.transform.position.z);
                Vector2 boxCenter = new Vector2(x, groundY + visual.WorldSize.y * 0.5f);
                Vector2 boxSize = visual.WorldSize;
                string collision;
                if (!IsFootprintClear(boxCenter, boxSize, grounds, null, out collision))
                { AddReject(rejected, "x=" + F(x) + " occupied: " + collision); continue; }

                float oldX = _record.X;
                bool replacingSavedPosition = _record.HasPosition && Mathf.Abs(_record.X - x) > Epsilon;
                if (!CreateShopRoot(source, visual, rootPosition, nextIdentity))
                { Report("original visual-only kiosk root failed validation; no native shop object was created", true); return; }
                _record.X = _footprint.center.x;
                _record.Y = _footprint.center.y;
                _record.HasPosition = true;
                _record.PlacementPolicyVersion = CurrentPlacementPolicyVersion;
                if (!_store.TrySave(_record, out string saveError))
                {
                    CleanupRoot("shop location could not be persisted");
                    Report("building removed because its island identity/position could not be saved: " + saveError, true);
                    return;
                }
                TryGetWallStateSignature(kingdom, out _wallSignature);
                _nextConflictCheck = Time.unscaledTime + 5f;
                string neighbor = NearestShopSummary(_footprint, nativeShops);
                string moved = replacingSavedPosition ? "; migrated adjacent saved coordinate " + F(oldX) : string.Empty;
                string rejectionSummary = rejected.Count == 0 ? "none" :
                    string.Join(" | ", rejected.GetRange(0, Math.Min(3, rejected.Count)).ToArray());
                Report("created independent Collector kiosk instance=" + _rootInstanceId + " at x=" + F(_footprint.center.x) +
                    " side=" + (rootPosition.x < center ? "left" : "right") + "; actual footprint=" + F(boxSize.x) + "x" + F(boxSize.y) +
                    "; center=" + F(center) + "; protected wall interval=" + F(segment.Left) + ".." + F(segment.Right) +
                    " (ages " + segment.LeftAge + "/" + segment.RightAge + "); center offset=" + F(_footprint.center.x - center) +
                    "; nearer candidates rejected=" + rejectionSummary +
                    "; Stone-protected; " + neighbor + moved + "; identity=" + nextIdentity +
                    "; purchases withheld until the native PayableShop clone lifecycle is safe", true);
                return;
            }

            string details = rejected.Count == 0 ? "no candidate segment can fit the actual prefab footprint" : string.Join("; ", rejected.ToArray());
            Report("no eligible independent shop position; candidate checks: " + details, false);
            }
        }

        [HideFromIl2Cpp]
        private bool CreateShopRoot(GameObject source, IndependentShopVisual visual, Vector3 position, string identity)
        {
            GameObject root = null;
            try
            {
                root = new GameObject("BetterKingdom.Collectors.IntegratedShop." + ShortKey(identity));
                root.SetActive(false);
                root.transform.position = position;
                root.transform.rotation = source.transform.rotation;
                root.transform.localScale = Vector3.one;

                GameObject visualObject = new GameObject("Original Collector Kiosk Pixel Art");
                visualObject.layer = visual.GameObjectLayer;
                visualObject.transform.SetParent(root.transform, false);
                visualObject.transform.localPosition = Vector3.zero;
                visualObject.transform.localRotation = Quaternion.identity;
                visualObject.transform.localScale = new Vector3(visual.NativeTransformScale.x,
                    visual.NativeTransformScale.y, 1f);
                SpriteRenderer renderer = visualObject.AddComponent<SpriteRenderer>();
                renderer.sprite = visual.Sprite;
                renderer.color = Color.white;
                renderer.sortingLayerID = visual.SortingLayerId;
                renderer.sortingOrder = visual.SortingOrder;
                renderer.flipX = visual.FlipX;
                renderer.flipY = visual.FlipY;
                if (visual.Material != null) renderer.sharedMaterial = visual.Material;

                float bagSpacingPixels = visual.PixelWidth * 0.11f;
                float bagHeightPixels = visual.PixelHeight * 0.39f;
                _bagSlots = new SpriteRenderer[CollectorShopPurchaseRules.InitialStock];
                for (int slotIndex = 0; slotIndex < CollectorShopPurchaseRules.InitialStock; slotIndex++)
                {
                    GameObject bagObject = new GameObject("Collector Bag Display Slot " + (slotIndex + 1));
                    bagObject.layer = visual.GameObjectLayer;
                    bagObject.transform.SetParent(root.transform, false);
                    bagObject.transform.localPosition = new Vector3(
                        (slotIndex - 1.5f) * bagSpacingPixels * visual.WorldUnitsPerPixel.x,
                        bagHeightPixels * visual.WorldUnitsPerPixel.y, -0.01f);
                    bagObject.transform.localScale = new Vector3(visual.NativeTransformScale.x,
                        visual.NativeTransformScale.y, 1f);
                    SpriteRenderer bagRenderer = bagObject.AddComponent<SpriteRenderer>();
                    bagRenderer.sprite = visual.BagSprite;
                    bagRenderer.color = Color.white;
                    bagRenderer.sortingLayerID = visual.SortingLayerId;
                    bagRenderer.sortingOrder = visual.SortingOrder + 1;
                    bagRenderer.flipX = visual.FlipX;
                    bagRenderer.flipY = visual.FlipY;
                    if (visual.Material != null) bagRenderer.sharedMaterial = visual.Material;
                    bagRenderer.enabled = slotIndex >= _record.PurchasedCount;
                    _bagSlots[slotIndex] = bagRenderer;
                }

                IntegratedShopMarker marker = root.AddComponent<IntegratedShopMarker>();
                if (marker == null) throw new InvalidOperationException("mod-owned identity marker could not be added");
                marker.Identity = identity;
                marker.VisualVersion = CurrentVisualVersion;

                _footprint = new Bounds(new Vector3(position.x, position.y + visual.WorldSize.y * 0.5f, position.z),
                    new Vector3(visual.WorldSize.x, visual.WorldSize.y, 0f));
                _root = root;
                root.SetActive(true);
                if (!_root.activeInHierarchy) throw new InvalidOperationException("visual-only root failed activation");
                _rootInstanceId = root.GetInstanceID();
                return true;
            }
            catch (Exception ex)
            {
                DetachPurchaseShop();
                if (root != null) UnityEngine.Object.Destroy(root);
                _root = null;
                _rootInstanceId = 0;
                _bagSlots = null;
                Report("mod-owned visual construction failed: " + ex.GetType().Name + ": " + ex.Message, true);
                return false;
            }
        }

        [HideFromIl2Cpp]
        private bool CanConfigurePurchaseShop(PayableShop template, out string reason)
        {
            if (!MainPlugin.NativePayableProxyLifecycleValidated)
            {
                reason = "native PayableShop cloning is disabled after v1.9.19 logged PayableShop.Awake and OnDestroy NullReferenceException; the indicator field is not treated as the cause";
                return false;
            }
            if (template == null) { reason = "active-biome Scythe prefab has no PayableShop"; return false; }
            if (template.itemPrefab == null || !CollectorGraphics.CanDecorateCollectorBagPrefab(template.itemPrefab))
            { reason = "active-biome Scythe prefab has no validated DroppableTool item prefab"; return false; }
            if (MainPlugin.IntegratedShopPurchasesReady && !Managers.IsP2Active &&
                CollectorLifecycle.PersistenceReady && _store != null && MainPlugin.RecruitmentRuntimeReady &&
                MainPlugin.EnableSectorAI != null && MainPlugin.EnableSectorAI.Value &&
                MainPlugin.EnableCoinCollection != null && MainPlugin.EnableCoinCollection.Value &&
                !IsExternalPrototypeLoaded() && _record != null && _record.PurchasedCount >= 0 &&
                _record.PurchasedCount <= CollectorShopPurchaseRules.InitialStock)
            {
                // Continue through the shared rule check and writable-sidecar validation below.
            }
            else
            {
                if (Managers.IsP2Active) reason = "native Collector purchases are single-player only";
                else if (!CollectorLifecycle.PersistenceReady || _store == null) reason = "campaign sidecar persistence is not ready";
                else if (!MainPlugin.RecruitmentRuntimeReady) reason = "Collector recruitment IL2CPP types are not ready";
                else if (MainPlugin.EnableSectorAI == null || !MainPlugin.EnableSectorAI.Value) reason = "Collector sector AI is disabled";
                else if (MainPlugin.EnableCoinCollection == null || !MainPlugin.EnableCoinCollection.Value) reason = "Collector coin collection is disabled";
                else if (IsExternalPrototypeLoaded()) reason = "IndependentShop prototype is active";
                else if (_record == null || _record.PurchasedCount < 0 || _record.PurchasedCount > CollectorShopPurchaseRules.InitialStock)
                    reason = "island purchase sidecar is unavailable or has an invalid stock count";
                else reason = "integrated Collector purchase feature readiness gate is closed";
                return false;
            }

            bool hasTool = template.itemPrefab != null && CollectorGraphics.CanDecorateCollectorBagPrefab(template.itemPrefab);
            bool enabled = CollectorShopPurchaseRules.CanEnable(
                MainPlugin.IntegratedShopPurchasesReady,
                !Managers.IsP2Active,
                CollectorLifecycle.PersistenceReady && _store != null,
                MainPlugin.RecruitmentRuntimeReady,
                MainPlugin.EnableSectorAI != null && MainPlugin.EnableSectorAI.Value,
                MainPlugin.EnableCoinCollection != null && MainPlugin.EnableCoinCollection.Value,
                hasTool,
                !IsExternalPrototypeLoaded(),
                _record == null ? -1 : _record.PurchasedCount);
            if (!enabled) { reason = "shared native-purchase safety rules rejected the current shop state"; return false; }
            string saveError;
            if (!_store.TrySave(_record, out saveError))
            { reason = "purchase-count sidecar is not writable: " + saveError; return false; }
            reason = null;
            return true;
        }

        [HideFromIl2Cpp]
        private bool TryConfigureNativePurchases(GameObject hostRoot, PayableShop template, Vector3 shopPosition, out string reason)
        {
            reason = "native PayableShop could not be prepared";
            if (_nativePurchaseLifecycleLocked)
            { reason = "native prefab payment proxy is locked after a failed initialization or isolation check"; return false; }
            if (hostRoot == null) { reason = "mod-owned visual root is unavailable"; return false; }
            if (hostRoot.GetComponent<ShopTag>() != null)
            { reason = "mod-owned root unexpectedly has a native ShopTag; payment setup withheld"; return false; }
            if (hostRoot.GetComponentInChildren<PayableShop>(true) != null)
            { reason = "a PayableShop already exists under the mod-owned root; duplicate payment component withheld"; return false; }
            if (!CanConfigurePurchaseShop(template, out reason)) return false;

            RuntimePerformanceDiagnostics.RecordGlobalScan();
            PayableManager[] managers = UnityEngine.Object.FindObjectsOfType<PayableManager>();
            bool managerReady = false;
            for (int i = 0; i < managers.Length; i++)
                if (managers[i] != null && managers[i].isActiveAndEnabled) { managerReady = true; break; }
            if (!managerReady)
            { reason = "native PayableManager is not active yet"; return false; }

            ObserveNearestNativeShop(shopPosition);
            if (!ConfigurePurchaseShop(hostRoot, template, out reason)) return false;
            if (hostRoot.activeInHierarchy && !TryFinalizeNativePaymentProxy(out reason)) return false;
            return true;
        }

        [HideFromIl2Cpp]
        private void ObserveNearestNativeShop(Vector3 shopPosition)
        {
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                PayableShop[] shops = UnityEngine.Object.FindObjectsOfType<PayableShop>();
                PayableShop selected = null;
                ShopTag selectedTag = null;
                int selectedPriority = int.MaxValue;
                float selectedDistance = float.PositiveInfinity;
                for (int i = 0; i < shops.Length; i++)
                {
                    PayableShop candidate = shops[i];
                    if (candidate == null || !candidate.isActiveAndEnabled || candidate.gameObject == null ||
                        !candidate.gameObject.activeInHierarchy) continue;
                    ShopTag tag = candidate.GetComponent<ShopTag>();
                    if (tag == null) continue;
                    int priority = tag.type == PayableShop.ShopType.Scythe ? 0 : 1;
                    float distance = Mathf.Abs(candidate.transform.position.x - shopPosition.x);
                    if (priority > selectedPriority || (priority == selectedPriority && distance >= selectedDistance)) continue;
                    selected = candidate;
                    selectedTag = tag;
                    selectedPriority = priority;
                    selectedDistance = distance;
                }
                if (selected != null) ObserveNativeShop(selected, selectedTag);
                else Report("no active native tagged shop is available for the comparison probe; payment uses the full prefab clone", false);
            }
            catch (Exception ex)
            { Report("native shop comparison probe deferred after " + ex.GetType().Name, false); }
        }
        [HideFromIl2Cpp]
        private bool ConfigurePurchaseShop(GameObject root, PayableShop template, out string reason)
        {
            reason = "native prefab payment proxy could not be prepared";
            if (!MainPlugin.NativePayableProxyLifecycleValidated)
            {
                reason = "native PayableShop clone activation remains disabled after the observed lifecycle exceptions";
                return false;
            }
            GameObject inactiveHost = null;
            GameObject paymentRoot = null;
            PayableShop shop = null;
            Il2CppSystem.Action<Droppable> handler = null;
            try
            {
                if (root == null || template == null || template.gameObject == null || template.itemPrefab == null ||
                    root.GetComponent<ShopTag>() != null || root.GetComponentInChildren<PayableShop>(true) != null)
                { reason = "native payment setup requires a complete active-biome shop prefab, validated DroppableTool, and an untagged mod-owned root"; return false; }

                inactiveHost = new GameObject("BetterKingdom.Collectors.InactivePaymentHost");
                inactiveHost.SetActive(false);
                inactiveHost.transform.SetParent(root.transform, false);
                paymentRoot = UnityEngine.Object.Instantiate(template.gameObject, inactiveHost.transform, false);
                if (paymentRoot == null) throw new InvalidOperationException("native ShopScythe prefab clone returned null");
                paymentRoot.SetActive(false);
                paymentRoot.name = "BetterKingdom.Collectors.NativePaymentProxy";
                paymentRoot.transform.SetParent(root.transform, false);
                paymentRoot.transform.localPosition = Vector3.zero;
                paymentRoot.transform.localRotation = Quaternion.identity;
                paymentRoot.transform.localScale = template.transform.localScale;
                UnityEngine.Object.DestroyImmediate(inactiveHost);
                inactiveHost = null;

                if (!StripNativeBuildingIdentity(paymentRoot, out string identityError))
                    throw new InvalidOperationException(identityError);
                if (paymentRoot.tag != "Untagged" || paymentRoot.GetComponentsInChildren<ShopTag>(true).Length != 0)
                    throw new InvalidOperationException("native prefab clone retained a ShopScythe tag or ShopTag component");

                shop = paymentRoot.GetComponent<PayableShop>();
                if (shop == null) throw new InvalidOperationException("complete native shop prefab clone has no root PayableShop");
                if (paymentRoot.GetComponentsInChildren<PayableShop>(true).Length != 1)
                    throw new InvalidOperationException("native prefab clone must contain exactly one PayableShop");

                shop.forceBlockPayment = true;
                shop.Currency = CurrencyType.Coins;
                shop.Price = CollectorShopPurchaseRules.Price;
                shop.itemPrefab = template.itemPrefab;
                shop.shouldDropTools = template.shouldDropTools;
                shop.maxItems = CollectorShopPurchaseRules.InitialStock;
                shop._limitedNumItems = CollectorShopPurchaseRules.RemainingStock(_record.PurchasedCount);
                shop._items = new Il2CppReferenceArray<Droppable>(CollectorShopPurchaseRules.InitialStock);
                DisableNativePrefabSprites(paymentRoot);

                handler = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Droppable>>(
                    (Action<Droppable>)OnCollectorItemBought);
                if (handler == null) throw new InvalidOperationException("IL2CPP OnItemBought callback conversion failed");
                shop.add_OnItemBought(handler);

                _purchaseShop = shop;
                _paymentRoot = paymentRoot;
                _purchaseHandler = handler;
                _nativePurchaseProxyReady = false;
                _nextPurchaseProxyCheck = 0f;
                reason = null;
                return true;
            }
            catch (Exception ex)
            {
                reason = ex is InvalidOperationException
                    ? ex.Message
                    : "native prefab payment proxy setup threw " + ex.GetType().Name + ": " + ex.Message;
                _nativePurchaseLifecycleLocked = true;
            }

            try { if (shop != null) { shop.forceBlockPayment = true; shop.enabled = false; } }
            catch { }
            try { if (shop != null && handler != null) shop.remove_OnItemBought(handler); }
            catch { }
            try { if (paymentRoot != null) UnityEngine.Object.DestroyImmediate(paymentRoot); }
            catch { }
            try { if (inactiveHost != null) UnityEngine.Object.DestroyImmediate(inactiveHost); }
            catch { }
            if (_purchaseShop == shop)
            {
                _purchaseShop = null;
                _paymentRoot = null;
                _purchaseHandler = null;
                _nativePurchaseProxyReady = false;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private bool StripNativeBuildingIdentity(GameObject nativeRoot, out string reason)
        {
            reason = null;
            if (nativeRoot == null) { reason = "native shop clone is null"; return false; }
            try
            {
                nativeRoot.tag = "Untagged";
                RemoveNativeIdentityComponents<ShopTag>(nativeRoot);
                RemoveNativeIdentityComponents<WorkableBuilding>(nativeRoot);
                RemoveNativeIdentityComponents<ClearSpaceOnStart>(nativeRoot);
                RemoveNativeIdentityComponents<Persistent>(nativeRoot);
                RemoveNativeIdentityComponents<PrefabID>(nativeRoot);
                RemoveNativeIdentityComponents<ConstructionBuildingComponent>(nativeRoot);
                RemoveNativeIdentityComponents<CRPCStamp>(nativeRoot);

                if (nativeRoot.tag != "Untagged" || HasNativeBuildingIdentity(nativeRoot))
                { reason = "a typed native shop/building identity component remained after removal"; return false; }
                return true;
            }
            catch (Exception ex)
            { reason = "native building identity stripping failed with " + ex.GetType().Name; return false; }
        }

        [HideFromIl2Cpp]
        private static void RemoveNativeIdentityComponents<T>(GameObject nativeRoot) where T : Component
        {
            T[] components = nativeRoot.GetComponentsInChildren<T>(true);
            for (int i = 0; i < components.Length; i++)
                if (components[i] != null) UnityEngine.Object.DestroyImmediate(components[i]);
        }

        [HideFromIl2Cpp]
        private static bool HasNativeBuildingIdentity(GameObject nativeRoot)
        {
            return nativeRoot.GetComponentsInChildren<ShopTag>(true).Length != 0 ||
                nativeRoot.GetComponentsInChildren<WorkableBuilding>(true).Length != 0 ||
                nativeRoot.GetComponentsInChildren<ClearSpaceOnStart>(true).Length != 0 ||
                nativeRoot.GetComponentsInChildren<Persistent>(true).Length != 0 ||
                nativeRoot.GetComponentsInChildren<PrefabID>(true).Length != 0 ||
                nativeRoot.GetComponentsInChildren<ConstructionBuildingComponent>(true).Length != 0 ||
                nativeRoot.GetComponentsInChildren<CRPCStamp>(true).Length != 0;
        }

        [HideFromIl2Cpp]
        private static void DisableNativePrefabSprites(GameObject nativeRoot)
        {
            if (nativeRoot == null) return;
            SpriteRenderer[] renderers = nativeRoot.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = false;
        }

        [HideFromIl2Cpp]
        private bool TryFinalizeNativePaymentProxy(out string reason)
        {
            reason = "native payment proxy is not configured";
            if (!MainPlugin.NativePayableProxyLifecycleValidated)
            {
                reason = "native PayableShop clone lifecycle has not been validated; payment remains disabled";
                return false;
            }
            if (_purchaseShop == null || _paymentRoot == null || _root == null)
            { reason = "native prefab clone or visual kiosk is unavailable"; return false; }
            if (_nativePurchaseProxyReady) { reason = null; return true; }
            if (Time.unscaledTime < _nextPurchaseProxyCheck)
            { reason = "waiting for the cloned native PayableShop lifecycle check"; return false; }
            _nextPurchaseProxyCheck = Time.unscaledTime + RetrySeconds;

            try
            {
                _purchaseShop.forceBlockPayment = true;
                if (!_purchaseShop.enabled) _purchaseShop.enabled = true;
                if (!_paymentRoot.activeSelf)
                {
                    _paymentRoot.SetActive(true);
                    _purchaseShop.forceBlockPayment = true;
                }

                if (_paymentRoot.tag != "Untagged" || _paymentRoot.GetComponentsInChildren<ShopTag>(true).Length != 0)
                { reason = "native payment proxy has a ShopTag identity; payment remains blocked"; LockNativePurchaseProxy(reason); return false; }
                if (!TryCheckShopPlannerEntry(_paymentRoot, out bool plannerRegistered, out string plannerError))
                { reason = "ShopPlanner isolation could not be verified: " + plannerError; LockNativePurchaseProxy(reason); return false; }
                if (plannerRegistered)
                { reason = "native payment proxy entered ShopPlanner.shops; payment remains blocked"; LockNativePurchaseProxy(reason); return false; }

                Collider2D[] colliders = _paymentRoot.GetComponentsInChildren<Collider2D>(true);
                var colliderInfo = new StringBuilder();
                for (int i = 0; i < colliders.Length; i++)
                {
                    Collider2D collider = colliders[i];
                    if (collider == null) continue;
                    if (!collider.isTrigger)
                    {
                        collider.enabled = false;
                        reason = "native payment clone contains a non-trigger collider on " + collider.gameObject.name +
                            "; that collider was disabled to preserve movement and payment remains blocked";
                        return false;
                    }
                    if (colliderInfo.Length > 0) colliderInfo.Append('|');
                    colliderInfo.Append(collider.gameObject.name).Append(':').Append(collider.GetType().Name)
                        .Append(" trigger=").Append(collider.isTrigger);
                }

                if (!_purchaseShop.isActiveAndEnabled)
                { reason = "cloned PayableShop has not become active yet"; return false; }
                if (!IsRegisteredWithPayableManager(_purchaseShop))
                { reason = "PayableManager has not registered the cloned PayableShop yet"; return false; }
                if (_purchaseShop._currencyIndicatorContainer == null)
                    Report("currency-indicator container is null; this is not treated as transaction failure because the live vanilla Scythe PayableShop registered and emitted TransactionStarted/OnItemBought callbacks with the same null field", false);
                if (_purchaseHandler == null)
                {
                    _purchaseHandler = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Droppable>>(
                        (Action<Droppable>)OnCollectorItemBought);
                    if (_purchaseHandler == null)
                    { reason = "native OnItemBought callback conversion returned null"; LockNativePurchaseProxy(reason); return false; }
                    _purchaseShop.add_OnItemBought(_purchaseHandler);
                }

                _nativePurchaseProxyReady = true;
                _purchaseShop.forceBlockPayment = CollectorShopPurchaseRules.RemainingStock(_record.PurchasedCount) == 0;
                Report("native prefab payment proxy ready; PayableManager registered; native currency indicator initialized; ShopTag absent; ShopPlanner entry absent; colliders=" +
                    (colliderInfo.Length == 0 ? "none" : colliderInfo.ToString()), true);
                reason = null;
                return true;
            }
            catch (Exception ex)
            {
                reason = "native prefab lifecycle verification threw " + ex.GetType().Name + ": " + ex.Message;
                LockNativePurchaseProxy(reason);
                return false;
            }
        }

        [HideFromIl2Cpp]
        private void LockNativePurchaseProxy(string reason)
        {
            _nativePurchaseLifecycleLocked = true;
            DisablePurchaseShop(reason);
            try { if (_paymentRoot != null) _paymentRoot.SetActive(false); }
            catch { }
        }

        [HideFromIl2Cpp]
        private static bool TryCheckShopPlannerEntry(GameObject target, out bool registered, out string error)
        {
            registered = false;
            error = null;
            if (target == null) { error = "payment clone is null"; return false; }
            try
            {
                int targetId = target.GetInstanceID();
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                ShopPlanner[] planners = UnityEngine.Object.FindObjectsOfType<ShopPlanner>();
                for (int p = 0; p < planners.Length; p++)
                {
                    ShopPlanner planner = planners[p];
                    if (planner == null || planner.shops == null) continue;
                    var shops = planner.shops;
                    for (int i = 0; i < shops.Count; i++)
                        if (shops[i] != null && shops[i].GetInstanceID() == targetId)
                        { registered = true; return true; }
                }
                return true;
            }
            catch (Exception ex)
            { error = ex.GetType().Name + ": " + ex.Message; return false; }
        }

        [HideFromIl2Cpp]
        private void EnsureNativePurchaseShop()
        {
            if (_root == null || !_root.activeInHierarchy || _record == null ||
                MainPlugin.EnableIndependentShopPurchases == null || !MainPlugin.EnableIndependentShopPurchases.Value) return;
            _nativePurchaseLifecycleLocked = true;
            if (_purchaseShop != null)
            {
                try { _purchaseShop.forceBlockPayment = true; } catch { }
                try { _purchaseShop.enabled = false; } catch { }
                try { if (_paymentRoot != null) _paymentRoot.SetActive(false); } catch { }
            }
            if (_reportedPurchaseLifecycleBlocked) return;
            _reportedPurchaseLifecycleBlocked = true;
            Report("Collector purchases withheld: the live vanilla Scythe shop transacted with indicator=null, so that field is not a valid blocker; however, activating the identity-stripped clone logged PayableShop.Awake/OnDestroy NullReferenceException. The visual bags remain decorative until a native payment lifecycle can be isolated without cloning PayableShop.", true);
        }
        [HideFromIl2Cpp]
        private void OnCollectorItemBought(Droppable item)
        {
            try
            {
                if (_purchaseShop != null) _purchaseShop.forceBlockPayment = true;
                if (item == null || item.gameObject == null)
                { DisablePurchaseShop("OnItemBought returned a null item"); Report("paid item could not be identified; native purchases locked", true); return; }
                DroppableTool tool = item.TryCast<DroppableTool>();
                if (tool == null || tool.gameObject == null)
                { DisablePurchaseShop("OnItemBought returned a non-tool Droppable"); Report("paid item was not a DroppableTool; native purchases locked", true); return; }

                int itemId = tool.GetInstanceID();
                if (_processedPurchaseItems.Contains(itemId))
                {
                    if (_purchaseShop != null && _record != null && CollectorShopPurchaseRules.RemainingStock(_record.PurchasedCount) > 0)
                        _purchaseShop.forceBlockPayment = false;
                    return;
                }
                if (_record == null || CollectorShopPurchaseRules.RemainingStock(_record.PurchasedCount) <= 0)
                {
                    DisablePurchaseShop("native OnItemBought arrived after the persisted four-bag stock was exhausted");
                    Report("unexpected paid tool was not tagged as a Collector bag because persisted stock is exhausted", true);
                    return;
                }
                CollectorBagTag tag = tool.gameObject.GetComponent<CollectorBagTag>();
                if (tag == null) tag = tool.gameObject.AddComponent<CollectorBagTag>();
                if (tag == null)
                { DisablePurchaseShop("authentic paid tool could not receive CollectorBagTag"); Report("paid tool was tagged unsuccessfully; further purchases locked", true); return; }
                bool visualReady = CollectorGraphics.ApplyCollectorBagVisual(tool);

                if (!CollectorShopPurchaseRules.TryRecordPurchase(_record.PurchasedCount, itemId,
                    _processedPurchaseItems, out int nextCount))
                {
                    if (_processedPurchaseItems.Contains(itemId)) return;
                    DisablePurchaseShop("native OnItemBought exceeded the persisted four-bag stock limit");
                    Report("native purchase callback exceeded the four-bag limit; item was marked to prevent Farmer conversion", true);
                    return;
                }

                _record.PurchasedCount = nextCount;
                bool purchasePersisted = false;
                if (_store == null)
                {
                    DisablePurchaseShop("purchased stock count could not be saved: sidecar unavailable");
                    Report("native payment completed and item tagged, but stock persistence failed; further purchases locked", true);
                }
                else if (!_store.TrySave(_record, out string saveError))
                {
                    DisablePurchaseShop("purchased stock count could not be saved: " + saveError);
                    Report("native payment completed and item tagged, but stock persistence failed; further purchases locked", true);
                }
                else purchasePersisted = true;
                if (_bagSlots != null && nextCount - 1 < _bagSlots.Length && _bagSlots[nextCount - 1] != null)
                    _bagSlots[nextCount - 1].enabled = false;
                if (_purchaseShop != null)
                    _purchaseShop.forceBlockPayment = !purchasePersisted || nextCount >= CollectorShopPurchaseRules.InitialStock;

                string playerId = "unavailable";
                try
                {
                    Player player = _purchaseShop == null ? null : _purchaseShop.interactingPlayer;
                    if (player != null) playerId = player.playerId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                catch { }
                Report("native OnItemBought confirmed one 4-coin transaction and one spawned Collector bag; purchase=" + nextCount + "/4; player=" + playerId +
                    "; item=" + itemId + "; bag visual=" + (visualReady ? "ready" : "unavailable"), true);
                VillageHUDRenderer.InvalidateStatistics();
            }
            catch (Exception ex)
            {
                DisablePurchaseShop("purchase callback failed: " + ex.GetType().Name);
                Report("paid Collector item callback failed: " + ex.GetType().Name + "; further purchases locked", true);
            }
        }

        [HideFromIl2Cpp]
        private void DisablePurchaseShop(string reason)
        {
            if (_purchaseShop == null) return;
            try { _purchaseShop.forceBlockPayment = true; _purchaseShop.enabled = false; }
            catch (Exception ex) { if (MainPlugin.LogSource != null) MainPlugin.LogSource.LogWarning("IndependentShop: could not disable native purchases: " + ex.GetType().Name); }
            if (MainPlugin.LogSource != null) MainPlugin.LogSource.LogWarning("IndependentShop: native purchases locked: " + reason);
        }

        internal static void ReportPaymentStarted(PayableShop shop, Player player)
        {
            IntegratedShopRuntime runtime = _instance;
            if (runtime == null || shop == null || runtime._purchaseShop == null ||
                runtime._purchaseShop.GetInstanceID() != shop.GetInstanceID()) return;
            int playerId = -1;
            try { if (player != null) playerId = player.GetInstanceID(); }
            catch { }
            runtime.Report("native Payable.TransactionStarted observed for Collector Shop; shop=" + shop.GetInstanceID() +
                "; player=" + playerId + "; expected price=" + CollectorShopPurchaseRules.Price + " Coins", true);
        }

        [HideFromIl2Cpp]
        private bool IsRegisteredWithPayableManager(PayableShop shop)
        {
            if (shop == null) return false;
            try
            {
                RuntimePerformanceDiagnostics.RecordGlobalScan();
                PayableManager[] managers = UnityEngine.Object.FindObjectsOfType<PayableManager>();
                for (int m = 0; m < managers.Length; m++)
                {
                    PayableManager manager = managers[m];
                    if (manager == null || !manager.isActiveAndEnabled || manager.AllPayables == null) continue;
                    var payables = manager.AllPayables;
                    for (int i = 0; i < payables.Length; i++)
                        if (payables[i] != null && payables[i].GetInstanceID() == shop.GetInstanceID()) return true;
                }
            }
            catch (Exception ex) { Report("native PayableManager verification failed: " + ex.GetType().Name, true); }
            return false;
        }

        [HideFromIl2Cpp]
        private void ObserveNativeShop(PayableShop shop, ShopTag tag)
        {
            if (shop == null || tag == null || shop.gameObject == null) return;
            int id;
            string shopName;
            string shopType;
            try
            {
                id = shop.GetInstanceID();
                shopName = shop.gameObject.name;
                shopType = tag.type.ToString();
            }
            catch (Exception ex) { Report("vanilla shop probe skipped while reading identity: " + ex.GetType().Name, true); return; }

            if (_reportedNativeShopIds.Add(id))
            {
                try
                {
                    string itemName = shop.itemPrefab == null ? "null" : shop.itemPrefab.name;
                    string placementName = shop.itemPlacement.ToString();
                    FixedDirection indicator = shop._currencyIndicatorContainer;
                    string indicatorName = indicator == null ? "null" : indicator.gameObject.name +
                        "(active=" + indicator.gameObject.activeInHierarchy + ")";
                    int itemArrayLength = shop._items == null ? -1 : shop._items.Length;
                    int colliderCount = shop.GetComponentsInChildren<Collider2D>(true).Length;
                    Component[] rootComponents = shop.GetComponents<Component>();
                    StringBuilder componentNames = new StringBuilder();
                    for (int c = 0; c < rootComponents.Length; c++)
                    {
                        if (rootComponents[c] == null) continue;
                        if (componentNames.Length > 0) componentNames.Append(',');
                        componentNames.Append(rootComponents[c].GetType().Name);
                    }
                    Report("vanilla shop comparison instance=" + id + "; name=" + shopName + "; type=" + shopType +
                        "; active=" + shop.isActiveAndEnabled + "/" + shop.gameObject.activeSelf + "/" + shop.gameObject.activeInHierarchy +
                        "; managerRegistered=" + IsRegisteredWithPayableManager(shop) +
                        "; price=" + shop.Price + "; currency=" + shop.Currency + "; maxItems=" + shop.maxItems +
                        "; remaining=" + shop._limitedNumItems + "; dropsTools=" + shop.shouldDropTools +
                        "; itemPrefab=" + itemName + "; itemPlacement=" + placementName +
                        "; itemArrayLength=" + itemArrayLength + "; indicator=" + indicatorName +
                        "; rootChildren=" + shop.transform.childCount + "; rootComponents=" + componentNames +
                        "; childColliders=" + colliderCount, true);
                }
                catch (Exception ex)
                { Report("vanilla shop comparison instance=" + id + " could not read all native fields: " + ex.GetType().Name, true); }
            }

            if (_nativeShopProbes.ContainsKey(id)) return;
            try
            {
                Action<Droppable> managedHandler = item => OnVanillaShopItemBought(id, shopName, shopType, item);
                Il2CppSystem.Action<Droppable> nativeHandler =
                    DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Droppable>>(managedHandler);
                if (nativeHandler == null) throw new InvalidOperationException("OnItemBought probe delegate conversion returned null");
                shop.add_OnItemBought(nativeHandler);
                _nativeShopProbes.Add(id, new NativeShopProbe(shop, nativeHandler, managedHandler));
                Report("vanilla OnItemBought probe attached to " + shopName + " (" + shopType + ", instance=" + id + ")", true);
            }
            catch (Exception ex)
            { Report("vanilla OnItemBought probe could not attach to " + shopName + " (" + shopType + "): " + ex.GetType().Name, true); }
        }

        [HideFromIl2Cpp]
        private void OnVanillaShopItemBought(int shopId, string shopName, string shopType, Droppable item)
        {
            try
            {
                if (item == null || item.gameObject == null)
                {
                    Report("vanilla OnItemBought observed for " + shopName + " (" + shopType + ", instance=" + shopId +
                        "); item=null", true);
                    return;
                }
                DroppableTool tool = item.TryCast<DroppableTool>();
                int colliders = item.GetComponentsInChildren<Collider2D>(true).Length;
                Vector3 position = item.transform.position;
                bool tagged = item.gameObject.GetComponent<CollectorBagTag>() != null;
                Report("vanilla OnItemBought observed for " + shopName + " (" + shopType + ", instance=" + shopId +
                    "); item=" + item.GetInstanceID() + "; type=" + item.GetType().Name + "; tool=" + (tool != null) +
                    "; active=" + item.gameObject.activeInHierarchy + "; position=" + F(position.x) + "," + F(position.y) +
                    "; colliders=" + colliders + "; CollectorBagTag=" + tagged, true);
            }
            catch (Exception ex)
            { Report("vanilla OnItemBought diagnostic failed for shop=" + shopId + ": " + ex.GetType().Name, true); }
        }

        [HideFromIl2Cpp]
        private void DetachNativeShopProbes()
        {
            foreach (KeyValuePair<int, NativeShopProbe> pair in _nativeShopProbes)
            {
                NativeShopProbe probe = pair.Value;
                try
                {
                    if (probe != null && probe.Shop != null && probe.Handler != null)
                        probe.Shop.remove_OnItemBought(probe.Handler);
                }
                catch (Exception ex)
                { if (MainPlugin.LogSource != null) MainPlugin.LogSource.LogWarning("IndependentShop: vanilla shop probe cleanup skipped: " + ex.GetType().Name); }
            }
            _nativeShopProbes.Clear();
            _reportedNativeShopIds.Clear();
        }

        internal static void ReportNativePaymentStarted(PayableShop shop, Player player, ShopTag tag)
        {
            IntegratedShopRuntime runtime = _instance;
            if (runtime == null || shop == null || tag == null) return;
            try
            {
                int playerId = player == null ? -1 : player.GetInstanceID();
                runtime.Report("vanilla Payable.TransactionStarted: shop=" + shop.gameObject.name + " (" + tag.type +
                    ", instance=" + shop.GetInstanceID() + "); player=" + playerId + "; price=" + shop.Price +
                    "; currency=" + shop.Currency + "; frame=" + Time.frameCount +
                    "; managerRegistered=" + runtime.IsRegisteredWithPayableManager(shop), true);
            }
            catch (Exception ex)
            { runtime.Report("vanilla payment-start diagnostic failed: " + ex.GetType().Name, true); }
        }

        [HideFromIl2Cpp]
        private void DetachPurchaseShop()
        {
            if (_purchaseShop != null)
            {
                try
                {
                    if (_purchaseHandler != null) _purchaseShop.remove_OnItemBought(_purchaseHandler);
                    _purchaseShop.forceBlockPayment = true;
                    _purchaseShop.enabled = false;
                }
                catch (Exception ex) { if (MainPlugin.LogSource != null) MainPlugin.LogSource.LogWarning("IndependentShop: native payable cleanup failed: " + ex.GetType().Name); }
            }
            _purchaseShop = null;
            _paymentRoot = null;
            _purchaseHandler = null;
            _nativePurchaseProxyReady = false;
            _nextPurchaseProxyCheck = 0f;
            _bagSlots = null;
            _processedPurchaseItems.Clear();
        }

        [HideFromIl2Cpp]
        private static bool IsExternalPrototypeLoaded()
        {
            try
            {
                var plugins = IL2CPPChainloader.Instance == null ? null : IL2CPPChainloader.Instance.Plugins;
                return plugins != null && plugins.ContainsKey("betterkingdom.collectors.independent-shop-prototype");
            }
            catch { return true; }
        }

        [HideFromIl2Cpp]
        private void TrackWallStateChange(Kingdom kingdom)
        {
            if (!TryGetWallStateSignature(kingdom, out string current)) return;
            if (_wallSignature == null)
            {
                _wallSignature = current;
                if (!IsCurrentLocationProtected(kingdom, out string initialReason))
                    InvalidateAndRemoveCurrentRoot("existing visual root failed current wall/ground validation: " + initialReason);
                return;
            }
            if (string.Equals(_wallSignature, current, StringComparison.Ordinal)) return;

            _wallSignature = current;
            bool protectedNow = IsCurrentLocationProtected(kingdom, out string reason);
            if (!protectedNow)
            {
                InvalidateAndRemoveCurrentRoot("wall/ground protection changed: " + reason);
                return;
            }
            if (!CurrentShopSpacingIsValid(out string conflict))
            {
                InvalidateAndRemoveCurrentRoot("wall change left insufficient native shop clearance: " + conflict);
                return;
            }
            Report("wall state changed at fixed shop x=" + F(_footprint.center.x) + "; visual instance=" + _rootInstanceId +
                " retained in place; Stone wall, Ground, and native-shop spacing remain valid", true);
        }

        [HideFromIl2Cpp]
        private bool IsCurrentLocationProtected(Kingdom kingdom, out string reason)
        {
            reason = "wall data unavailable";
            List<CandidateSegment> segments = ReadProtectedSegments(kingdom, out float center, out string wallError);
            if (segments == null) { reason = wallError; return false; }
            if (!TryGetSegment(segments, _footprint.center.x, out CandidateSegment segment))
            { reason = "no intact wall interval contains the saved footprint"; return false; }
            if (!IntegratedShopRules.IsEligible(segment, _footprint.center.x, center, _footprint.extents.x,
                true, true, (int)TechnologyAge.Stone))
            { reason = "wall boundaries are damaged, below Stone, central, or too close"; return false; }

            List<Collider2D> grounds = FindGroundColliders();
            List<GroundSpan> spans = BuildGroundSpans(grounds);
            if (!IntegratedShopRules.ContinuousGround(_footprint.min.x, _footprint.max.x, spans, Epsilon, out float y))
            { reason = "continuous solid Ground support was lost"; return false; }
            if (Mathf.Abs(y - _footprint.min.y) > Epsilon ||
                !HasGroundSupport(_footprint.min.x, _footprint.max.x, y, grounds))
            { reason = "Ground support no longer matches the saved footprint"; return false; }

            reason = "Stone walls and solid Ground remain valid";
            return true;
        }

        [HideFromIl2Cpp]
        private static bool TryGetWallStateSignature(Kingdom kingdom, out string signature)
        {
            signature = null;
            if (kingdom == null) return false;
            try
            {
                var walls = kingdom.Walls;
                if (walls == null) return false;
                var array = new Il2CppReferenceArray<Wall>(walls.Count);
                walls.CopyTo(array, 0);
                var entries = new List<string>();
                for (int i = 0; i < array.Length; i++)
                {
                    Wall wall = array[i];
                    if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy) continue;
                    Vector3 position = wall.transform.position;
                    entries.Add(position.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "," +
                        position.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "," +
                        ((int)wall.wallEraLevel).ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                        (wall.isIntact ? "1" : "0") + "," + wall.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                entries.Sort(StringComparer.Ordinal);
                var builder = new StringBuilder();
                builder.Append(kingdom.CampfireWorldPosition.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                for (int i = 0; i < entries.Count; i++) builder.Append('|').Append(entries[i]);
                signature = builder.ToString();
                return true;
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        private bool TryGetVisualSource(out GameObject source, out string reason)
        {
            source = null;
            reason = "active ShopPlanner was not found";
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            ShopPlanner[] planners = UnityEngine.Object.FindObjectsOfType<ShopPlanner>();
            for (int i = 0; i < planners.Length; i++)
            {
                ShopPlanner planner = planners[i];
                if (planner == null || !planner.gameObject.activeInHierarchy) continue;
                GameObject prefab;
                try { prefab = planner.GetShopPrefab(PayableShop.ShopType.Scythe); }
                catch (Exception ex) { reason = "native visual prefab query threw " + ex.GetType().Name; continue; }
                if (prefab == null) continue;
                SpriteRenderer[] renderers = prefab.GetComponentsInChildren<SpriteRenderer>(true);
                bool hasSprite = false;
                for (int r = 0; r < renderers.Length; r++)
                    if (renderers[r] != null && renderers[r].sprite != null && renderers[r].enabled)
                    { hasSprite = true; break; }
                if (!hasSprite) { reason = "native prefab has no visible sprite renderers"; continue; }
                source = prefab;
                reason = null;
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private static List<CandidateSegment> ReadProtectedSegments(Kingdom kingdom, out float center, out string error)
        {
            center = 0f;
            error = "native wall collection is unavailable";
            if (kingdom == null) return null;
            try
            {
                center = kingdom.CampfireWorldPosition;
                var walls = kingdom.Walls;
                if (walls == null || walls.Count < 2) { error = "fewer than two wall boundaries"; return null; }
                var wallArray = new Il2CppReferenceArray<Wall>(walls.Count);
                walls.CopyTo(wallArray, 0);
                var boundaries = new List<WallBoundary>();
                for (int i = 0; i < wallArray.Length; i++)
                {
                    Wall wall = wallArray[i];
                    if (wall == null || wall.gameObject == null || !wall.gameObject.activeInHierarchy) continue;
                    float x = wall.transform.position.x;
                    if (!IntegratedShopRules.Finite(x)) continue;
                    WallBoundary b = null;
                    for (int j = 0; j < boundaries.Count; j++)
                        if (Mathf.Approximately(boundaries[j].X, x)) { b = boundaries[j]; break; }
                    if (b == null) { b = new WallBoundary { X = x }; boundaries.Add(b); }
                    b.Intact |= wall.isIntact;
                    b.StoneOrBetter |= wall.isIntact && (int)wall.wallEraLevel >= (int)TechnologyAge.Stone;
                }
                boundaries.Sort((a, b) => a.X.CompareTo(b.X));
                if (boundaries.Count < 2) { error = "no usable wall boundaries"; return null; }
                var result = new List<CandidateSegment>();
                for (int i = 0; i + 1 < boundaries.Count; i++)
                {
                    WallBoundary left = boundaries[i], right = boundaries[i + 1];
                    if (left.X >= right.X || left.X <= center && center <= right.X) continue;
                    float sample = left.X + (right.X - left.X) * 0.5f;
                    if (!kingdom.IsWithinIntactWalls(sample)) continue;
                    result.Add(new CandidateSegment(left.X, right.X, left.Intact, right.Intact,
                        left.StoneOrBetter ? (int)TechnologyAge.Stone : (int)TechnologyAge.Wood,
                        right.StoneOrBetter ? (int)TechnologyAge.Stone : (int)TechnologyAge.Wood));
                }
                error = result.Count == 0 ? "no noncentral intact wall intervals" : null;
                return result;
            }
            catch (Exception ex) { error = "native wall query failed: " + ex.GetType().Name; return null; }
        }

        [HideFromIl2Cpp]
        private static bool TryGetSegment(List<CandidateSegment> segments, float x, out CandidateSegment found)
        {
            for (int i = 0; i < segments.Count; i++)
                if (x >= segments[i].Left && x <= segments[i].Right) { found = segments[i]; return true; }
            found = default(CandidateSegment);
            return false;
        }

        [HideFromIl2Cpp]
        private static List<Collider2D> FindGroundColliders()
        {
            var result = new List<Collider2D>();
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            Ground[] grounds = UnityEngine.Object.FindObjectsOfType<Ground>();
            for (int i = 0; i < grounds.Length; i++)
            {
                Ground ground = grounds[i];
                if (ground == null || !ground.gameObject.activeInHierarchy) continue;
                Collider2D[] colliders = ground.GetComponentsInChildren<Collider2D>(true);
                for (int c = 0; c < colliders.Length; c++)
                    if (colliders[c] != null && colliders[c].enabled && !colliders[c].isTrigger &&
                        colliders[c].gameObject.activeInHierarchy && !result.Contains(colliders[c])) result.Add(colliders[c]);
            }
            return result;
        }

        [HideFromIl2Cpp]
        private static List<GroundSpan> BuildGroundSpans(List<Collider2D> grounds)
        {
            var result = new List<GroundSpan>();
            for (int i = 0; i < grounds.Count; i++)
            {
                Collider2D collider = grounds[i];
                if (collider == null || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy) continue;
                Bounds b = collider.bounds;
                if (IntegratedShopRules.Finite(b.min.x) && IntegratedShopRules.Finite(b.max.x) &&
                    IntegratedShopRules.Finite(b.max.y) && b.min.x < b.max.x)
                    result.Add(new GroundSpan(b.min.x, b.max.x, b.max.y, false));
            }
            return result;
        }

        [HideFromIl2Cpp]
        private static bool HasGroundSupport(float left, float right, float groundY, List<Collider2D> grounds)
        {
            if (left >= right || grounds == null || grounds.Count == 0) return false;
            float[] probes = { left + Epsilon, (left + right) * 0.5f, right - Epsilon };
            for (int i = 0; i < probes.Length; i++)
            {
                Collider2D[] hits = Physics2D.OverlapBoxAll(new Vector2(probes[i], groundY - Epsilon),
                    new Vector2(Epsilon, Epsilon), 0f);
                bool supported = false;
                for (int h = 0; h < hits.Length; h++)
                    if (hits[h] != null && grounds.Contains(hits[h])) { supported = true; break; }
                if (!supported) return false;
            }
            return true;
        }

        [HideFromIl2Cpp]
        private static bool IsFootprintClear(Vector2 center, Vector2 size, List<Collider2D> grounds,
            Transform ignoredRoot, out string reason)
        {
            reason = null;
            Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, 0f);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D hit = hits[i];
                if (hit == null || !hit.enabled || !hit.gameObject.activeInHierarchy || hit.isTrigger ||
                    grounds.Contains(hit) || (ignoredRoot != null &&
                    (hit.transform == ignoredRoot || hit.transform.IsChildOf(ignoredRoot)))) continue;
                reason = hit.gameObject.name;
                return false;
            }
            return true;
        }

        [HideFromIl2Cpp]
        private bool TryAdoptOrCleanExistingRoot(string identity)
        {
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            IntegratedShopMarker[] markers = UnityEngine.Object.FindObjectsOfType<IntegratedShopMarker>();
            IntegratedShopMarker keep = null;
            for (int i = 0; i < markers.Length; i++)
            {
                IntegratedShopMarker marker = markers[i];
                if (marker == null || marker.gameObject == null) continue;
                if (marker.Identity != identity)
                {
                    UnityEngine.Object.Destroy(marker.gameObject);
                    continue;
                }
                if (marker.VisualVersion == CurrentVisualVersion && keep == null)
                { keep = marker; continue; }
                UnityEngine.Object.Destroy(marker.gameObject);
            }
            if (keep == null)
            {
                if (_root != null) UnityEngine.Object.Destroy(_root);
                _root = null; _rootInstanceId = 0;
                return false;
            }
            if (!keep.gameObject.activeInHierarchy || !TryGetObjectBounds(keep.gameObject, out Bounds bounds))
            {
                UnityEngine.Object.Destroy(keep.gameObject);
                _root = null; _rootInstanceId = 0;
                Report("removed existing mod-owned shop marker with an invalid visual footprint", true);
                return false;
            }
            _root = keep.gameObject;
            _rootInstanceId = _root.GetInstanceID();
            _footprint = bounds;
            _bagSlots = new SpriteRenderer[CollectorShopPurchaseRules.InitialStock];
            for (int i = 0; i < _bagSlots.Length; i++)
            {
                Transform slot = _root.transform.Find("Collector Bag Display Slot " + (i + 1));
                _bagSlots[i] = slot == null ? null : slot.GetComponent<SpriteRenderer>();
                if (_bagSlots[i] != null) _bagSlots[i].enabled = i >= _record.PurchasedCount;
            }
            return true;
        }

        [HideFromIl2Cpp]
        private bool TryReadNativeShopBlockers(out List<NativeShopBlocker> blockers, out string error)
        {
            blockers = new List<NativeShopBlocker>();
            error = null;
            var seen = new HashSet<int>();
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            ShopTag[] tags = UnityEngine.Object.FindObjectsOfType<ShopTag>();
            for (int i = 0; i < tags.Length; i++)
            {
                ShopTag tag = tags[i];
                if (tag == null || tag.gameObject == null || !tag.gameObject.activeInHierarchy) continue;
                int id = tag.gameObject.GetInstanceID();
                if (!seen.Add(id)) continue;
                if (!TryGetObjectBounds(tag.gameObject, out Bounds bounds))
                { error = tag.gameObject.name + " ShopTag has no measurable active sprite/collider bounds"; return false; }
                blockers.Add(new NativeShopBlocker(tag.gameObject.name + " (" + tag.type + ")", bounds));
            }

            RuntimePerformanceDiagnostics.RecordGlobalScan();
            ShopPlanner[] planners = UnityEngine.Object.FindObjectsOfType<ShopPlanner>();
            for (int p = 0; p < planners.Length; p++)
            {
                ShopPlanner planner = planners[p];
                if (planner == null || !planner.gameObject.activeInHierarchy || planner.shops == null) continue;
                var shops = planner.shops;
                for (int i = 0; i < shops.Count; i++)
                {
                    GameObject shop = shops[i];
                    if (shop == null || !shop.activeInHierarchy) continue;
                    int id = shop.GetInstanceID();
                    if (!seen.Add(id) || (_root != null &&
                        (shop.transform == _root.transform || shop.transform.IsChildOf(_root.transform)))) continue;
                    Bounds occupied;
                    if (!TryGetObjectBounds(shop, out occupied))
                    { error = shop.name + " registered in ShopPlanner.shops has no measurable active bounds"; return false; }
                    blockers.Add(new NativeShopBlocker(shop.name, occupied));
                }
            }
            return true;
        }

        [HideFromIl2Cpp]
        private static bool TryFindShopClearanceConflict(float x, float halfWidth,
            List<NativeShopBlocker> shops, out string shopName, out float edgeGap)
        {
            shopName = null;
            edgeGap = float.PositiveInfinity;
            if (shops == null) return false;
            for (int i = 0; i < shops.Count; i++)
            {
                Bounds bounds = shops[i].Bounds;
                float gap;
                if (x + halfWidth <= bounds.min.x) gap = bounds.min.x - (x + halfWidth);
                else if (x - halfWidth >= bounds.max.x) gap = (x - halfWidth) - bounds.max.x;
                else gap = -Mathf.Min(x + halfWidth - bounds.min.x, bounds.max.x - (x - halfWidth));
                if (gap < edgeGap) { edgeGap = gap; shopName = shops[i].Name; }
                if (!IntegratedShopRules.HasMeasuredShopClearance(x, halfWidth,
                    new PlacementBlocker(bounds.min.x, bounds.max.x))) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private string NearestShopSummary(Bounds footprint, List<NativeShopBlocker> shops)
        {
            if (shops == null || shops.Count == 0) return "no registered native shops nearby";
            float best = float.PositiveInfinity;
            string name = "none";
            for (int i = 0; i < shops.Count; i++)
            {
                Bounds bounds = shops[i].Bounds;
                if (bounds.max.y < footprint.min.y || bounds.min.y > footprint.max.y) continue;
                float gap = footprint.max.x <= bounds.min.x ? bounds.min.x - footprint.max.x :
                    footprint.min.x >= bounds.max.x ? footprint.min.x - bounds.max.x : 0f;
                if (gap < best) { best = gap; name = shops[i].Name; }
            }
            return float.IsPositiveInfinity(best) ? "no vertically adjacent native shops" :
                "nearest native shop=" + name + " measured edge-gap=" + F(best);
        }

        [HideFromIl2Cpp]
        private bool CurrentShopSpacingIsValid(out string conflict)
        {
            conflict = "native shop geometry is unavailable";
            if (_root == null || _footprint.size.x <= 0f) return false;
            if (!TryReadNativeShopBlockers(out List<NativeShopBlocker> shops, out string error))
            { conflict = error; return false; }
            if (TryFindShopClearanceConflict(_footprint.center.x, _footprint.extents.x, shops,
                out string name, out float gap))
            { conflict = name + " at measured edge gap " + F(gap); return false; }
            conflict = null;
            return true;
        }

        [HideFromIl2Cpp]
        private void InvalidateAndRemoveCurrentRoot(string reason)
        {
            float oldX = _footprint.center.x;
            CleanupRoot(reason);
            if (_record != null && _store != null)
            {
                _record.HasPosition = false;
                _record.X = 0f;
                _record.Y = 0f;
                if (!_store.TrySave(_record, out string error)) reason += "; location sidecar update failed: " + error;
            }
            Report("removed mod-owned Collector kiosk at x=" + F(oldX) + "; saved position invalidated: " + reason, true);
        }

        [HideFromIl2Cpp]
        private static bool TryGetObjectBounds(GameObject root, out Bounds bounds)
        {
            bounds = new Bounds();
            bool found = false;
            Collider2D[] colliders = root.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy) continue;
                if (!found) { bounds = collider.bounds; found = true; }
                else bounds.Encapsulate(collider.bounds);
            }
            SpriteRenderer[] renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled || renderer.sprite == null || !renderer.gameObject.activeInHierarchy) continue;
                if (!found) { bounds = renderer.bounds; found = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return found && bounds.size.x > 0f && bounds.size.y > 0f;
        }

        [HideFromIl2Cpp]
        private static bool TryResolveCampaignIdentity(out string campaign, out int island,
            out Kingdom kingdom, out Game game)
        {
            campaign = null; island = -1; kingdom = null; game = null;
            try
            {
                if (!Managers.InstExists) return false;
                Managers managers = Managers.Inst;
                if (managers == null) return false;
                kingdom = managers.kingdom;
                game = managers.game;
                if (kingdom == null || game == null) return false;
                island = game.currentLand;
                if (island < 0 || !TryGetCampaignKey(out campaign) || string.IsNullOrWhiteSpace(campaign)) return false;
                return true;
            }
            catch { campaign = null; kingdom = null; game = null; island = -1; return false; }
        }

        [HideFromIl2Cpp]
        private static bool TryGetCampaignKey(out string key)
        {
            key = null;
            try
            {
                Type lifecycle = typeof(MainPlugin).Assembly.GetType("BetterKingdom.Collectors.CollectorLifecycle", false);
                PropertyInfo property = lifecycle == null ? null : lifecycle.GetProperty("CurrentCampaignKey",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                key = property == null ? null : property.GetValue(null, null) as string;
                return !string.IsNullOrWhiteSpace(key);
            }
            catch { key = null; return false; }
        }

        [HideFromIl2Cpp]
        private static bool TryReadMainConfig(string name, out bool value)
        {
            value = false;
            try
            {
                FieldInfo field = typeof(MainPlugin).GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                object entry = field == null ? null : field.GetValue(null);
                PropertyInfo property = entry == null ? null : entry.GetType().GetProperty("Value");
                object result = property == null ? null : property.GetValue(entry, null);
                if (!(result is bool)) return false;
                value = (bool)result;
                return true;
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        private void CleanupRoot(string why)
        {
            if (_root == null && _rootInstanceId == 0 && _purchaseShop == null && _purchaseHandler == null) return;
            int destroyedId = _rootInstanceId;
            DetachPurchaseShop();
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _rootInstanceId = 0;
            _wallSignature = null;
            Report("mod-owned visual root destroyed instance=" + destroyedId + "; reason=" + why, true);
        }

        [HideFromIl2Cpp]
        private void CleanupAllOwnedRoots(string why)
        {
            DetachPurchaseShop();
            DetachNativeShopProbes();
            _nativePurchaseLifecycleLocked = false;
            IntegratedShopMarker[] markers;
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            try { markers = UnityEngine.Object.FindObjectsOfType<IntegratedShopMarker>(); }
            catch { CleanupRoot(why); return; }
            int count = 0;
            bool trackedRootFound = false;
            for (int i = 0; i < markers.Length; i++)
            {
                IntegratedShopMarker marker = markers[i];
                if (marker == null || marker.gameObject == null) continue;
                if (_root != null && marker.gameObject == _root) trackedRootFound = true;
                count++;
                UnityEngine.Object.Destroy(marker.gameObject);
            }
            if (_root != null && !trackedRootFound)
            {
                UnityEngine.Object.Destroy(_root);
                count++;
            }
            int id = _rootInstanceId;
            _root = null;
            _rootInstanceId = 0;
            _footprint = new Bounds();
            _wallSignature = null;
            if (count > 0) Report("removed " + count + " mod-owned shop root(s); reason=" + why + "; previous instance=" + id, true);
        }

        [HideFromIl2Cpp]
        private void AddReject(List<string> list, string message)
        { if (list.Count < 6) list.Add(message); }

        [HideFromIl2Cpp]
        private void Report(string message, bool force)
        {
            if (string.Equals(message, _lastMessage, StringComparison.Ordinal)) return;
            if (!force && Time.unscaledTime < _nextLog) return;
            _lastMessage = message;
            _nextLog = Time.unscaledTime + 10f;
            if (MainPlugin.IndependentShopDetailedPlacementLog != null && !MainPlugin.IndependentShopDetailedPlacementLog.Value && !force) return;
            if (MainPlugin.LogSource != null) MainPlugin.LogSource.LogInfo("IndependentShop: " + message);
        }

        private static string F(float value) { return value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }
        [HideFromIl2Cpp]
        private static string ShortKey(string value)
        { using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").Substring(0, 12); }

        private sealed class WallBoundary
        { internal float X; internal bool Intact; internal bool StoneOrBetter; }

        private sealed class NativeShopProbe
        {
            internal readonly PayableShop Shop;
            internal readonly Il2CppSystem.Action<Droppable> Handler;
            internal readonly Action<Droppable> ManagedHandler;
            internal NativeShopProbe(PayableShop shop, Il2CppSystem.Action<Droppable> handler,
                Action<Droppable> managedHandler)
            { Shop = shop; Handler = handler; ManagedHandler = managedHandler; }
        }

        private sealed class NativeShopBlocker
        {
            internal readonly string Name;
            internal readonly Bounds Bounds;
            internal NativeShopBlocker(string name, Bounds bounds) { Name = name; Bounds = bounds; }
        }
    }

    [HarmonyPatch]
    internal static class IntegratedShopPaymentStartDiagnosticsPatch
    {
        private static MethodBase TargetMethod()
        { return AccessTools.Method(typeof(Payable), nameof(Payable.TransactionStarted), new[] { typeof(Player) }); }

        private static bool Prepare()
        { return Plugin.IntegratedShopRuntimeTypeReady && TargetMethod() != null; }

        [HarmonyPostfix]
        private static void Postfix(Payable __instance, Player __0)
        {
            try
            {
                if (__instance == null) return;
                PayableShop shop = __instance.TryCast<PayableShop>();
                if (shop == null) return;
                if (shop.GetComponentInParent<IntegratedShopMarker>() != null)
                {
                    IntegratedShopRuntime.ReportPaymentStarted(shop, __0);
                    return;
                }
                ShopTag tag = shop.GetComponent<ShopTag>();
                if (tag != null) IntegratedShopRuntime.ReportNativePaymentStarted(shop, __0, tag);
            }
            catch (Exception ex)
            { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("IndependentShop: payment-start diagnostic skipped: " + ex.GetType().Name); }
        }
    }

    internal sealed class PrototypeStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = false };
        private readonly string _directory;
        internal PrototypeStore(string configPath) { _directory = Path.Combine(configPath, "BetterKingdom", "IntegratedShop"); }

        internal bool TryLoad(string campaign, int island, out ShopRecord record, out string error)
        {
            record = null; error = "No record";
            try
            {
                string path = PathFor(campaign, island);
                if (!File.Exists(path)) return false;
                ShopRecord loaded = JsonSerializer.Deserialize<ShopRecord>(File.ReadAllText(path), JsonOptions);
                if (loaded == null || loaded.CampaignKey != campaign || loaded.Island != island ||
                    loaded.PurchasedCount < 0 || loaded.PurchasedCount > CollectorShopPurchaseRules.InitialStock ||
                    (loaded.HasPosition && (!IntegratedShopRules.Finite(loaded.X) || !IntegratedShopRules.Finite(loaded.Y))))
                { error = "record identity, purchase count, or position validation failed"; return false; }
                record = loaded; error = null; return true;
            }
            catch (Exception ex) { error = ex.GetType().Name; return false; }
        }

        internal bool TrySave(ShopRecord record, out string error)
        {
            error = null;
            if (record == null || string.IsNullOrWhiteSpace(record.CampaignKey) || record.Island < 0 ||
                record.PurchasedCount < 0 || record.PurchasedCount > CollectorShopPurchaseRules.InitialStock ||
                (record.HasPosition && (!IntegratedShopRules.Finite(record.X) || !IntegratedShopRules.Finite(record.Y))))
            { error = "record invariant failed"; return false; }
            string path = PathFor(record.CampaignKey, record.Island);
            string temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(_directory);
                File.WriteAllText(temp, JsonSerializer.Serialize(record, JsonOptions), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name;
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return false;
            }
        }

        private string PathFor(string campaign, int island)
        {
            string safe = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(campaign))).Substring(0, 20);
            return Path.Combine(_directory, "independent-shop-" + safe + "-land-" + island.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");
        }
    }
}

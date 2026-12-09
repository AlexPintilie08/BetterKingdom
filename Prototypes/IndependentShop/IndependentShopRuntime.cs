using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BepInEx;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

using MainPlugin = BetterKingdom.Collectors.Plugin;

namespace BetterKingdom.Collectors.IndependentShop
{
    public sealed class IndependentShopMarker : MonoBehaviour
    {
        public string Identity = "";
        public int VisualVersion;
        public IndependentShopMarker(IntPtr ptr) : base(ptr) { }
    }

    public sealed class IndependentShopRuntime : MonoBehaviour
    {
        private const float RetrySeconds = 2f;
        private const float Epsilon = 0.01f;
        private const int CurrentVisualVersion = 5;
        private const int CurrentPlacementPolicyVersion = 2;
        private static IndependentShopRuntime _instance;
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

        public IndependentShopRuntime(IntPtr ptr) : base(ptr) { }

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
            IndependentShopArt.Cleanup();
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
            if (IndependentShopPlugin.Enabled == null || !IndependentShopPlugin.Enabled.Value)
            {
                CleanupAllOwnedRoots("prototype disabled");
                IndependentShopArt.Cleanup();
                return;
            }

            int activeSceneHandle = SceneManager.GetActiveScene().handle;
            if (_activeSceneHandle >= 0 && activeSceneHandle != _activeSceneHandle)
            {
                CleanupAllOwnedRoots("active scene changed");
                IndependentShopArt.Cleanup();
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
                IndependentShopArt.Cleanup();
                Report("placement and purchases withheld while P2 is active", false);
                return;
            }

            bool legacyEnabled;
            if (!TryReadMainConfig("EnableCollectorShop", out legacyEnabled) || legacyEnabled)
            {
                CleanupAllOwnedRoots("legacy Scythe-clone shop must be disabled in Better Kingdom");
                IndependentShopArt.Cleanup();
                if (!_reportedLegacyConflict)
                    Report("legacy Better Kingdom Collector Shop is enabled or unreadable; prototype withheld to prevent the Scythe registry collision", true);
                _reportedLegacyConflict = true;
                return;
            }
            _reportedLegacyConflict = false;

            string nextIdentity = PrototypeRules.IslandIdentity(campaign, island);
            int currentKingdom = kingdom.GetInstanceID();
            PrototypeRules.IdentityTransition transition = PrototypeRules.CompareIdentity(
                _identity, _kingdomInstance, nextIdentity, currentKingdom);
            if (transition == PrototypeRules.IdentityTransition.CampaignOrIslandChanged)
            {
                CleanupAllOwnedRoots("campaign or island changed");
                IndependentShopArt.Cleanup();
                _identity = nextIdentity;
                _record = null;
                _wallSignature = null;
                _store = new PrototypeStore(Paths.ConfigPath);
                string error;
                if (!_store.TryLoad(campaign, island, out _record, out error))
                {
                    if (error != "No record")
                    {
                        _record = null;
                        Report("placement withheld because this island's position sidecar is invalid: " + error, true);
                        return;
                    }
                    _record = new ShopRecord { CampaignKey = campaign, Island = island };
                }
                if (PrototypeRules.UpgradeSavedPlacementPolicy(_record, CurrentPlacementPolicyVersion))
                    Report("saved kiosk coordinate revalidated under nearest eligible right-side-first placement policy", true);
                _kingdomInstance = currentKingdom;
            }
            else if (transition == PrototypeRules.IdentityTransition.SceneInstanceChanged)
            {
                CleanupAllOwnedRoots("scene instance changed");
                IndependentShopArt.Cleanup();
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
                return;
            }

            if (_root != null)
            {
                TrackWallStateChange(kingdom);
                return;
            }

            if (!TryGetVisualSource(out GameObject source, out string sourceError))
            { Report("active-biome Scythe visuals unavailable: " + sourceError, false); return; }
            if (!IndependentShopArt.TryCreate(source, out IndependentShopVisual visual, out string visualError))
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
            List<float> candidates = PrototypeRules.CandidateXs(segments, center, visual.WorldSize.x * 0.5f, blockers);
            if (_record.HasPosition) candidates.Insert(0, _record.X);
            var rejected = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                float x = candidates[i];
                CandidateSegment segment;
                if (!TryGetSegment(segments, x, out segment)) { AddReject(rejected, "x=" + F(x) + " no adjacent wall segment"); continue; }
                float halfWidth = visual.WorldSize.x * 0.5f;
                if (!PrototypeRules.IsEligible(segment, x, center, halfWidth, true, true, (int)TechnologyAge.Stone))
                { AddReject(rejected, "x=" + F(x) + " walls are damaged, below Stone, central, or footprint crosses a wall"); continue; }
                if (TryFindShopClearanceConflict(x, halfWidth, nativeShops, out string nearbyShop, out float edgeGap))
                { AddReject(rejected, "x=" + F(x) + " too close to " + nearbyShop + " (edge gap " + F(edgeGap) + ")"); continue; }

                float groundY;
                if (!PrototypeRules.ContinuousGround(x - halfWidth, x + halfWidth, groundSpans, Epsilon, out groundY))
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
                Report("created visual-only Collector kiosk with four decorative bag slots instance=" + _rootInstanceId + " at x=" + F(_footprint.center.x) +
                    " side=" + (rootPosition.x < center ? "left" : "right") + "; actual footprint=" + F(boxSize.x) + "x" + F(boxSize.y) +
                    "; Stone-protected; " + neighbor + moved + "; identity=" + nextIdentity, true);
                return;
            }

            string details = rejected.Count == 0 ? "no candidate segment can fit the actual prefab footprint" : string.Join("; ", rejected.ToArray());
            Report("no eligible independent shop position; candidate checks: " + details, false);
        }

        [HideFromIl2Cpp]
        private bool CreateShopRoot(GameObject source, IndependentShopVisual visual, Vector3 position, string identity)
        {
            GameObject root = null;
            try
            {
                root = new GameObject("BetterKingdom.Collectors.IndependentShop." + ShortKey(identity));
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
                for (int slotIndex = 0; slotIndex < 4; slotIndex++)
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
                }

                IndependentShopMarker marker = root.AddComponent<IndependentShopMarker>();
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
                if (root != null) UnityEngine.Object.Destroy(root);
                _root = null;
                _rootInstanceId = 0;
                Report("mod-owned visual construction failed: " + ex.GetType().Name + ": " + ex.Message, true);
                return false;
            }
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
            if (!PrototypeRules.IsEligible(segment, _footprint.center.x, center, _footprint.extents.x,
                true, true, (int)TechnologyAge.Stone))
            { reason = "wall boundaries are damaged, below Stone, central, or too close"; return false; }

            List<Collider2D> grounds = FindGroundColliders();
            List<GroundSpan> spans = BuildGroundSpans(grounds);
            if (!PrototypeRules.ContinuousGround(_footprint.min.x, _footprint.max.x, spans, Epsilon, out float y))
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
                    if (!PrototypeRules.Finite(x)) continue;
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
                if (PrototypeRules.Finite(b.min.x) && PrototypeRules.Finite(b.max.x) &&
                    PrototypeRules.Finite(b.max.y) && b.min.x < b.max.x)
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
            IndependentShopMarker[] markers = UnityEngine.Object.FindObjectsOfType<IndependentShopMarker>();
            IndependentShopMarker keep = null;
            for (int i = 0; i < markers.Length; i++)
            {
                IndependentShopMarker marker = markers[i];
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
            return true;
        }

        [HideFromIl2Cpp]
        private bool TryReadNativeShopBlockers(out List<NativeShopBlocker> blockers, out string error)
        {
            blockers = new List<NativeShopBlocker>();
            error = null;
            var seen = new HashSet<int>();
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
                if (!PrototypeRules.HasMeasuredShopClearance(x, halfWidth,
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
            if (_root == null && _rootInstanceId == 0) return;
            int destroyedId = _rootInstanceId;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _rootInstanceId = 0;
            _wallSignature = null;
            Report("mod-owned visual root destroyed instance=" + destroyedId + "; reason=" + why, true);
        }

        [HideFromIl2Cpp]
        private void CleanupAllOwnedRoots(string why)
        {
            IndependentShopMarker[] markers;
            try { markers = UnityEngine.Object.FindObjectsOfType<IndependentShopMarker>(); }
            catch { CleanupRoot(why); return; }
            int count = 0;
            bool trackedRootFound = false;
            for (int i = 0; i < markers.Length; i++)
            {
                IndependentShopMarker marker = markers[i];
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
            if (IndependentShopPlugin.DetailedPlacementLog != null && !IndependentShopPlugin.DetailedPlacementLog.Value && !force) return;
            if (IndependentShopPlugin.LogSource != null) IndependentShopPlugin.LogSource.LogInfo("IndependentShop: " + message);
        }

        private static string F(float value) { return value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }
        [HideFromIl2Cpp]
        private static string ShortKey(string value)
        { using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").Substring(0, 12); }

        private sealed class WallBoundary
        { internal float X; internal bool Intact; internal bool StoneOrBetter; }

        private sealed class NativeShopBlocker
        {
            internal readonly string Name;
            internal readonly Bounds Bounds;
            internal NativeShopBlocker(string name, Bounds bounds) { Name = name; Bounds = bounds; }
        }
    }

    internal sealed class PrototypeStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = false };
        private readonly string _directory;
        internal PrototypeStore(string configPath) { _directory = Path.Combine(configPath, "BetterKingdom", "IndependentShopPrototype"); }

        internal bool TryLoad(string campaign, int island, out ShopRecord record, out string error)
        {
            record = null; error = "No record";
            try
            {
                string path = PathFor(campaign, island);
                if (!File.Exists(path)) return false;
                ShopRecord loaded = JsonSerializer.Deserialize<ShopRecord>(File.ReadAllText(path), JsonOptions);
                if (loaded == null || loaded.CampaignKey != campaign || loaded.Island != island ||
                    (loaded.HasPosition && (!PrototypeRules.Finite(loaded.X) || !PrototypeRules.Finite(loaded.Y))))
                { error = "record validation failed"; return false; }
                record = loaded; error = null; return true;
            }
            catch (Exception ex) { error = ex.GetType().Name; return false; }
        }

        internal bool TrySave(ShopRecord record, out string error)
        {
            error = null;
            if (record == null || string.IsNullOrWhiteSpace(record.CampaignKey) || record.Island < 0 ||
                (record.HasPosition && (!PrototypeRules.Finite(record.X) || !PrototypeRules.Finite(record.Y))))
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

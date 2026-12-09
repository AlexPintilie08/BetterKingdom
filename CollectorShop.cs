using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    // Owns one runtime-cloned native Scythe shop per loaded island. The cloned
    // PayableShop is configured while inactive, then registered by its native
    // OnEnable lifecycle. Only its sold tools are relabeled as Collector bags.
    public sealed class CollectorShopRuntime : MonoBehaviour
    {
        private const float RetryInterval = 3f;
        private const float PlacementEpsilon = 0.01f;
        private float _nextAttempt;
        private string _islandKey;
        private string _lastBlockedReason;
        private string _lastRuntimeFailure;
        private float _nextBlockedLog;
        private GameObject _buildingRoot;
        private PayableShop _nativeShop;
        private Bounds _placedFootprint;
        private bool _retiring;
        private bool? _reportedEnabledState;

        public CollectorShopRuntime(IntPtr ptr) : base(ptr) { }

        private void Update()
        {
            bool enabled = Plugin.EnableCollectorShop != null && Plugin.EnableCollectorShop.Value;
            if (!_reportedEnabledState.HasValue || _reportedEnabledState.Value != enabled)
            {
                _reportedEnabledState = enabled;
                Info("configuration EnableBuilding=" + enabled.ToString().ToLowerInvariant());
            }
            if (!enabled)
            {
                RetireOrRemove("shop disabled while preserving already-paid stock");
                return;
            }
            if (Time.unscaledTime < _nextAttempt) return;
            _nextAttempt = Time.unscaledTime + RetryInterval;
            try { Tick(); }
            catch (Exception ex)
            {
                string failure = ex.GetType().Name + ": " + ex.Message;
                if (!string.Equals(failure, _lastRuntimeFailure, StringComparison.Ordinal))
                { _lastRuntimeFailure = failure; Warn("placement safely deferred after exception: " + failure); }
            }
        }

        private void Tick()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.CollectorShopPlacement))
            {
            if (!Managers.InstExists)
            {
                RetireOrRemove("managers are unavailable; already-paid stock is preserved");
                _islandKey = null;
                return;
            }
            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            Game game = managers == null ? null : managers.game;
            if (kingdom == null || game == null)
            {
                RetireOrRemove("scene is not ready; already-paid stock is preserved");
                _islandKey = null;
                return;
            }

            string key = kingdom.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                game.currentLand.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!string.Equals(_islandKey, key, StringComparison.Ordinal))
            {
                _islandKey = key;
                _lastBlockedReason = null;
                if (_buildingRoot != null)
                {
                    RetireOrRemove("island changed; sales disabled until already-paid stock is collected");
                    if (_buildingRoot != null) return;
                }
            }

            if (_buildingRoot != null)
            {
                if (!_buildingRoot.activeInHierarchy)
                { ReportBlocked("owned native shop became inactive; duplicate placement withheld"); return; }
                if (_retiring)
                {
                    if (GetStockCount(_nativeShop) > 0) return;
                    RemoveBuilding();
                }
                if (_buildingRoot != null)
                {
                    if (ValidatePlacedShop(kingdom))
                    {
                        if (GetStockCount(_nativeShop) > 0 && !DecoratePurchasedStock(_nativeShop))
                            ReportBlocked("paid Collector Shop stock could not yet be decorated; pickup guard remains active");
                        return;
                    }
                    RetireOrRemove("placement conditions changed; paid stock is preserved");
                    if (_buildingRoot != null) return;
                }
            }

            if (!Plugin.CollectorBagSalesReady)
            { ReportBlocked("bag pickup conversion is not ready; enable recruitment and sector AI and verify IL2CPP type registration"); return; }

            GameObject prefab;
            Bounds visualBounds;
            string reason;
            if (!TryGetScythePrefab(out prefab, out visualBounds, out reason))
            { ReportBlocked(reason); return; }

            PayableShop prefabShop = prefab.GetComponent<PayableShop>();
            ShopTag prefabTag = prefab.GetComponent<ShopTag>();
            if (prefabShop == null || prefabTag == null)
            { ReportBlocked("active biome Scythe prefab lacks its native PayableShop or ShopTag"); return; }
            if (prefabTag.type != PayableShop.ShopType.Scythe)
            { ReportBlocked("active biome prefab is not tagged as the Scythe Shop"); return; }
            if (prefabShop.itemPrefab == null || !CollectorGraphics.CanDecorateCollectorBagPrefab(prefabShop.itemPrefab))
            { ReportBlocked("native Scythe item prefab cannot be safely decorated as a Collector bag"); return; }

            Bounds footprint;
            bool hasSolidFootprint;
            if (!TryGetFootprint(prefab, visualBounds, out footprint, out hasSolidFootprint))
            { ReportBlocked("active biome Scythe prefab has no finite footprint"); return; }
            var sectorReader = new SectorManager();
            var sectors = new List<ProtectedSector>();
            if (!sectorReader.TryRefresh(kingdom, sectors))
            { ReportBlocked("native wall geometry is not ready"); return; }
            var grounds = FindGroundColliders();
            if (grounds.Count == 0)
            { ReportBlocked("no active Ground collider is available"); return; }

            float halfWidth = footprint.extents.x;
            float halfHeight = footprint.extents.y;
            float xOffset = footprint.center.x - prefab.transform.position.x;
            float bottomOffset = footprint.min.y - prefab.transform.position.y;
            if (!Finite(halfWidth) || !Finite(halfHeight) || halfWidth <= 0f || halfHeight <= 0f)
            { ReportBlocked("native shop footprint is degenerate"); return; }

            var groundSpans = BuildPlacementSpans(grounds);
            if (groundSpans.Count == 0)
            { ReportBlocked("active Ground objects have no enabled solid colliders"); return; }
            float minGroundY = float.PositiveInfinity;
            float maxGroundY = float.NegativeInfinity;
            for (int i = 0; i < groundSpans.Count; i++)
            { minGroundY = Mathf.Min(minGroundY, groundSpans[i].Top); maxGroundY = Mathf.Max(maxGroundY, groundSpans[i].Top); }
            var blockers = FindPlacementBlockers(grounds, minGroundY, maxGroundY + halfHeight * 2f);
            var attempts = new List<string>();

            // Try the nearest right-side protected segments first, then use a
            // left-side segment only when no right-side geometry is eligible.
            List<ProtectedSector> right = OrderSectors(sectors, sectorReader.KingdomCenter, true);
            List<ProtectedSector> left = OrderSectors(sectors, sectorReader.KingdomCenter, false);
            string sideSummary;
            if (TryPlaceInSectors(kingdom, sectorReader.KingdomCenter, right, grounds, groundSpans, blockers,
                prefab, visualBounds, halfWidth, halfHeight, xOffset, bottomOffset, hasSolidFootprint, attempts, out sideSummary)) return;
            if (TryPlaceInSectors(kingdom, sectorReader.KingdomCenter, left, grounds, groundSpans, blockers,
                prefab, visualBounds, halfWidth, halfHeight, xOffset, bottomOffset, hasSolidFootprint, attempts, out sideSummary)) return;
            ReportBlocked("no placement candidate passed actual ground, collision, and Stone-protection checks; " +
                "protectedIntervals=" + sectors.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                " footprint=" + Format(halfWidth * 2f) + "x" + Format(halfHeight * 2f) + "; " +
                (attempts.Count == 0 ? "no noncentral protected intervals were available" : string.Join(" | ", attempts.ToArray())));
            }
        }

        [HideFromIl2Cpp]
        private bool TryPlaceInSectors(Kingdom kingdom, float center, List<ProtectedSector> sectors,
            List<Collider2D> grounds, List<PlacementGeometrySpan> groundSpans,
            List<PlacementGeometrySpan> blockers, GameObject prefab, Bounds visualBounds,
            float halfWidth, float halfHeight, float xOffset, float bottomOffset,
            bool hasSolidFootprint, List<string> attempts, out string diagnostics)
        {
            diagnostics = null;
            for (int i = 0; i < sectors.Count; i++)
            {
                string sectorDiagnostics;
                if (TryPlaceInSector(kingdom, center, sectors[i], grounds, groundSpans, blockers, prefab,
                    visualBounds, halfWidth, halfHeight, xOffset, bottomOffset, hasSolidFootprint,
                    out sectorDiagnostics)) return true;
                if (attempts.Count < 6) attempts.Add(sectorDiagnostics);
            }
            return false;
        }

        private static List<ProtectedSector> OrderSectors(List<ProtectedSector> sectors, float center, bool right)
        {
            var ordered = new List<ProtectedSector>();
            for (int i = 0; i < sectors.Count; i++)
            {
                ProtectedSector candidate = sectors[i];
                if (candidate == null || (right ? candidate.Center <= center : candidate.Center >= center)) continue;
                int insert = ordered.Count;
                float distance = Mathf.Abs(candidate.Center - center);
                for (int j = 0; j < ordered.Count; j++)
                    if (distance < Mathf.Abs(ordered[j].Center - center)) { insert = j; break; }
                ordered.Insert(insert, candidate);
            }
            return ordered;
        }

        [HideFromIl2Cpp]
        private bool TryPlaceInSector(Kingdom kingdom, float center, ProtectedSector sector,
            List<Collider2D> grounds, List<PlacementGeometrySpan> groundSpans,
            List<PlacementGeometrySpan> blockers, GameObject prefab, Bounds visualBounds,
            float halfWidth, float halfHeight, float xOffset, float bottomOffset,
            bool hasSolidFootprint, out string diagnostics)
        {
            float segmentWidth = sector.Right - sector.Left;
            if (segmentWidth < halfWidth * 2f)
            {
                diagnostics = (sector.Center > center ? "R" : "L") + "[" + Format(sector.Left) + "," + Format(sector.Right) +
                    "] width=" + Format(segmentWidth) + " < footprint=" + Format(halfWidth * 2f);
                return false;
            }

            List<float> candidates = CollectorRules.BuildPlacementCandidates(sector.Left, sector.Right,
                sector.Center, halfWidth, groundSpans, blockers, PlacementEpsilon);
            int grounded = 0, shapeGrounded = 0, clear = 0, protectedCount = 0;
            int noGround = 0, unsupportedShape = 0, occupied = 0, unprotected = 0, invalid = 0;
            string firstGroundFailure = null, firstCollision = null, firstWallFailure = null;
            for (int c = 0; c < candidates.Count; c++)
            {
                float candidateX = candidates[c];
                float footprintLeft = candidateX - halfWidth;
                float footprintRight = candidateX + halfWidth;
                float groundY;
                if (!CollectorRules.TryFindContinuousGroundLevel(footprintLeft, footprintRight,
                    groundSpans, PlacementEpsilon, out groundY))
                {
                    noGround++;
                    if (firstGroundFailure == null) firstGroundFailure = Format(candidateX) + " has no continuous Ground bounds";
                    continue;
                }
                grounded++;
                if (!HasGroundSupportAcrossFootprint(footprintLeft, footprintRight, groundY, grounds))
                {
                    unsupportedShape++;
                    if (firstGroundFailure == null) firstGroundFailure = Format(candidateX) + " Ground collider shape has a gap at y=" + Format(groundY);
                    continue;
                }
                shapeGrounded++;

                Vector2 boxCenter = new Vector2(candidateX, groundY + halfHeight);
                Vector2 boxSize = new Vector2(halfWidth * 2f, halfHeight * 2f);
                if (!IsFootprintClear(boxCenter, boxSize, grounds, null))
                {
                    occupied++;
                    if (firstCollision == null) firstCollision = Format(candidateX) + " overlaps a solid object or shop trigger";
                    continue;
                }
                clear++;

                string centerReason, leftReason, rightReason;
                bool protectedCenter = SectorManager.HasStoneProtectionAt(kingdom, candidateX, out centerReason);
                bool protectedLeft = SectorManager.HasStoneProtectionAt(kingdom, footprintLeft, out leftReason);
                bool protectedRight = SectorManager.HasStoneProtectionAt(kingdom, footprintRight, out rightReason);
                if (!CollectorRules.IsProtectedPlacementEligible(candidateX, sector.Left, sector.Right,
                    center, halfWidth, true, true, protectedCenter, protectedLeft, protectedRight))
                {
                    unprotected++;
                    if (firstWallFailure == null)
                    {
                        if (!protectedCenter) firstWallFailure = Format(candidateX) + " center: " + centerReason;
                        else if (!protectedLeft) firstWallFailure = Format(footprintLeft) + " left edge: " + leftReason;
                        else if (!protectedRight) firstWallFailure = Format(footprintRight) + " right edge: " + rightReason;
                        else if (Math.Abs(candidateX - center) <= halfWidth) firstWallFailure = Format(candidateX) + " intersects kingdom center";
                        else firstWallFailure = Format(candidateX) + " footprint falls outside adjacent wall positions";
                    }
                    continue;
                }
                protectedCount++;

                float rootX = candidateX - xOffset;
                float rootY = groundY - bottomOffset;
                GameObject host = new GameObject("BetterKingdom.Collectors.ShopHost." + _islandKey);
                host.SetActive(false);
                host.transform.SetParent(transform, false);
                host.transform.position = new Vector3(rootX, rootY, prefab.transform.position.z);
                GameObject clone = null;
                try
                {
                    clone = UnityEngine.Object.Instantiate(prefab, host.transform, false);
                    if (clone == null) throw new InvalidOperationException("native prefab instantiation returned null");
                    clone.name = "BetterKingdom.Collectors.NativeShop";
                    clone.transform.localPosition = Vector3.zero;
                    clone.transform.localRotation = prefab.transform.rotation;
                    clone.transform.localScale = prefab.transform.lossyScale;

                    PayableShop shop = clone.GetComponent<PayableShop>();
                    ShopTag tag = clone.GetComponent<ShopTag>();
                    if (shop == null || tag == null || shop.itemPrefab == null ||
                        !CollectorGraphics.CanDecorateCollectorBagPrefab(shop.itemPrefab))
                        throw new InvalidOperationException("cloned native Scythe shop failed required component validation");

                    tag.type = PayableShop.ShopType.Scythe;
                    shop.Currency = CurrencyType.Coins;
                    shop.Price = 4;
                    shop.maxItems = 4;
                    shop._limitedNumItems = 4;
                    shop._items = new Il2CppReferenceArray<Droppable>(4);
                    shop.shouldDropTools = true;
                    if (!hasSolidFootprint)
                    {
                        var collider = clone.AddComponent<BoxCollider2D>();
                        collider.isTrigger = false;
                        collider.size = new Vector2(boxSize.x / SafeScale(clone.transform.lossyScale.x),
                            boxSize.y / SafeScale(clone.transform.lossyScale.y));
                        collider.offset = new Vector2(xOffset / SafeScale(clone.transform.lossyScale.x),
                            (visualBounds.center.y - prefab.transform.position.y) / SafeScale(clone.transform.lossyScale.y));
                    }

                    _buildingRoot = host;
                    _nativeShop = shop;
                    _placedFootprint = new Bounds(boxCenter, boxSize);
                    host.SetActive(true);
                    if (!shop.isActiveAndEnabled)
                        throw new InvalidOperationException("native PayableShop did not activate/register");

                    Info("native Collector Shop placed side=" + (candidateX > center ? "right" : "left") +
                        " x=" + Format(candidateX) + " price=4 stockCapacity=4 island=" + _islandKey + " footprint=" +
                        (hasSolidFootprint ? "native-collider" : "sprite-bounds-fallback"));
                    diagnostics = null;
                    return true;
                }
                catch
                {
                    _buildingRoot = null;
                    _nativeShop = null;
                    UnityEngine.Object.Destroy(host);
                    throw;
                }
            }

            invalid = candidates.Count - noGround - unsupportedShape - occupied - unprotected - protectedCount;
            diagnostics = (sector.Center > center ? "R" : "L") + "[" + Format(sector.Left) + "," + Format(sector.Right) +
                "] width=" + Format(segmentWidth) + " candidates=" + candidates.Count + " grounded=" + grounded +
                " shapeSupported=" + shapeGrounded + " clear=" + clear + " protected=" + protectedCount +
                " reject{noGround=" + noGround + ",shape=" + unsupportedShape + ",occupied=" + occupied +
                ",wall=" + unprotected + ",other=" + Math.Max(0, invalid) + "}" +
                (firstGroundFailure == null ? "" : " ground=" + firstGroundFailure) +
                (firstCollision == null ? "" : " collision=" + firstCollision) +
                (firstWallFailure == null ? "" : " protection=" + firstWallFailure);
            return false;
        }

        private bool ValidatePlacedShop(Kingdom kingdom)
        {
            if (_nativeShop == null || !_nativeShop.isActiveAndEnabled || _nativeShop.Price != 4 ||
                _nativeShop.Currency != CurrencyType.Coins)
            { ReportBlocked("native Collector PayableShop became unavailable or its payment settings changed"); return false; }
            var grounds = FindGroundColliders();
            float x = _placedFootprint.center.x;
            float halfWidth = _placedFootprint.extents.x;
            var groundSpans = BuildPlacementSpans(grounds);
            float currentGroundY;
            bool groundValid = grounds.Count > 0 && CollectorRules.TryFindContinuousGroundLevel(
                x - halfWidth, x + halfWidth, groundSpans, PlacementEpsilon, out currentGroundY) &&
                HasGroundSupportAcrossFootprint(x - halfWidth, x + halfWidth, currentGroundY, grounds) &&
                Mathf.Abs(currentGroundY - _placedFootprint.min.y) <= PlacementEpsilon;
            string ignored;
            if (!groundValid || !SectorManager.HasStoneProtectionAt(kingdom, x, out ignored) ||
                !SectorManager.HasStoneProtectionAt(kingdom, x - halfWidth, out ignored) ||
                !SectorManager.HasStoneProtectionAt(kingdom, x + halfWidth, out ignored) ||
                !IsFootprintClear(_placedFootprint.center, _placedFootprint.size, grounds, _buildingRoot.transform))
            {
                ReportBlocked("Stone wall protection, ground, or clear footprint was lost; native shop removed until valid placement returns");
                return false;
            }
            return true;
        }

        private static bool TryGetScythePrefab(out GameObject prefab, out Bounds visualBounds, out string reason)
        {
            prefab = null;
            visualBounds = new Bounds();
            reason = "active biome ShopPlanner is unavailable";
            var planners = UnityEngine.Object.FindObjectsOfType<ShopPlanner>();
            for (int i = 0; i < planners.Length; i++)
            {
                ShopPlanner planner = planners[i];
                if (planner == null || !planner.gameObject.activeInHierarchy) continue;
                GameObject candidate;
                try { candidate = planner.GetShopPrefab(PayableShop.ShopType.Scythe); }
                catch (Exception ex) { reason = "active biome Scythe prefab lookup failed: " + ex.GetType().Name; continue; }
                if (candidate == null) continue;
                var renderers = candidate.GetComponentsInChildren<SpriteRenderer>(true);
                bool found = false;
                for (int r = 0; r < renderers.Length; r++)
                {
                    SpriteRenderer renderer = renderers[r];
                    if (renderer == null || renderer.sprite == null || !renderer.enabled ||
                        !IsVisibleInTemplate(renderer.transform, candidate.transform)) continue;
                    if (!found) { visualBounds = renderer.bounds; found = true; }
                    else visualBounds.Encapsulate(renderer.bounds);
                }
                if (!found) { reason = "active biome Scythe prefab has no visible SpriteRenderer sprites"; continue; }
                prefab = candidate;
                reason = null;
                return true;
            }
            return false;
        }

        private static bool TryGetFootprint(GameObject prefab, Bounds visualBounds, out Bounds footprint, out bool hasSolid)
        {
            footprint = new Bounds();
            hasSolid = false;
            var colliders = prefab.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || collider.isTrigger || !collider.enabled ||
                    !IsVisibleInTemplate(collider.transform, prefab.transform)) continue;
                Bounds bounds = collider.bounds;
                if (!Finite(bounds.center.x) || !Finite(bounds.center.y) || bounds.size.x <= 0f || bounds.size.y <= 0f) continue;
                if (!hasSolid) { footprint = bounds; hasSolid = true; }
                else footprint.Encapsulate(bounds);
            }
            if (!hasSolid) footprint = visualBounds;
            return Finite(footprint.center.x) && Finite(footprint.center.y) &&
                Finite(footprint.size.x) && Finite(footprint.size.y) && footprint.size.x > 0f && footprint.size.y > 0f;
        }

        private static List<Collider2D> FindGroundColliders()
        {
            var result = new List<Collider2D>();
            var grounds = UnityEngine.Object.FindObjectsOfType<Ground>();
            for (int i = 0; i < grounds.Length; i++)
            {
                Ground ground = grounds[i];
                if (ground == null || !ground.gameObject.activeInHierarchy) continue;
                var colliders = ground.gameObject.GetComponentsInChildren<Collider2D>(true);
                for (int c = 0; c < colliders.Length; c++)
                {
                    Collider2D collider = colliders[c];
                    if (collider != null && collider.enabled && !collider.isTrigger &&
                        collider.gameObject.activeInHierarchy && !result.Contains(collider))
                        result.Add(collider);
                }
            }
            return result;
        }

        private static List<PlacementGeometrySpan> BuildPlacementSpans(List<Collider2D> colliders)
        {
            var spans = new List<PlacementGeometrySpan>();
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy) continue;
                Bounds bounds = collider.bounds;
                if (!Finite(bounds.min.x) || !Finite(bounds.max.x) || !Finite(bounds.max.y) || bounds.min.x >= bounds.max.x) continue;
                spans.Add(new PlacementGeometrySpan(bounds.min.x, bounds.max.x, bounds.max.y, false));
            }
            return spans;
        }

        private static List<PlacementGeometrySpan> FindPlacementBlockers(List<Collider2D> grounds,
            float minimumY, float maximumY)
        {
            var spans = new List<PlacementGeometrySpan>();
            var colliders = UnityEngine.Object.FindObjectsOfType<Collider2D>();
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D collider = colliders[i];
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy || grounds.Contains(collider)) continue;
                PayableShop attachedShop = collider.GetComponentInParent<PayableShop>();
                ShopTag attachedTag = collider.GetComponentInParent<ShopTag>();
                if (collider.isTrigger && attachedShop == null && attachedTag == null) continue;
                Bounds bounds = collider.bounds;
                if (!Finite(bounds.min.x) || !Finite(bounds.max.x) || !Finite(bounds.min.y) || !Finite(bounds.max.y) || bounds.min.x >= bounds.max.x ||
                    bounds.max.y < minimumY - PlacementEpsilon || bounds.min.y > maximumY + PlacementEpsilon) continue;
                spans.Add(new PlacementGeometrySpan(bounds.min.x, bounds.max.x, bounds.max.y, false));
            }
            return spans;
        }

        private static bool HasGroundSupportAcrossFootprint(float left, float right, float groundY,
            List<Collider2D> grounds)
        {
            if (!Finite(left) || !Finite(right) || !Finite(groundY) || left >= right) return false;
            var edges = new List<float> { left, right };
            for (int i = 0; i < grounds.Count; i++)
            {
                Collider2D ground = grounds[i];
                if (ground == null || !ground.enabled || !ground.gameObject.activeInHierarchy) continue;
                Bounds bounds = ground.bounds;
                if (Mathf.Abs(bounds.max.y - groundY) > PlacementEpsilon) continue;
                if (bounds.min.x > left && bounds.min.x < right) edges.Add(bounds.min.x);
                if (bounds.max.x > left && bounds.max.x < right) edges.Add(bounds.max.x);
            }
            edges.Sort();
            var samples = new List<float>();
            samples.Add(left + Math.Min(PlacementEpsilon * 0.5f, (right - left) * 0.1f));
            samples.Add(right - Math.Min(PlacementEpsilon * 0.5f, (right - left) * 0.1f));
            for (int i = 0; i + 1 < edges.Count; i++)
            {
                if (edges[i + 1] <= edges[i]) continue;
                samples.Add(edges[i] + (edges[i + 1] - edges[i]) * 0.5f);
            }
            float probeSize = Math.Max(PlacementEpsilon * 0.5f, 0.001f);
            float probeY = groundY - PlacementEpsilon * 0.5f;
            for (int i = 0; i < samples.Count; i++)
            {
                var hits = Physics2D.OverlapBoxAll(new Vector2(samples[i], probeY),
                    new Vector2(probeSize, probeSize), 0f);
                bool supported = false;
                for (int h = 0; h < hits.Length; h++)
                    if (hits[h] != null && grounds.Contains(hits[h])) { supported = true; break; }
                if (!supported) return false;
            }
            return true;
        }

        private static bool IsFootprintClear(Vector2 center, Vector2 size, List<Collider2D> grounds, Transform ignoredRoot)
        {
            var overlaps = Physics2D.OverlapBoxAll(center, size, 0f);
            for (int i = 0; i < overlaps.Length; i++)
            {
                Collider2D overlap = overlaps[i];
                if (overlap == null || !overlap.enabled || !overlap.gameObject.activeInHierarchy) continue;
                if (grounds.Contains(overlap)) continue;
                if (ignoredRoot != null && (overlap.transform == ignoredRoot || overlap.transform.IsChildOf(ignoredRoot))) continue;
                if (overlap.isTrigger && overlap.GetComponentInParent<PayableShop>() == null &&
                    overlap.GetComponentInParent<ShopTag>() == null) continue;
                return false;
            }
            return true;
        }

        private static bool IsVisibleInTemplate(Transform value, Transform root)
        {
            for (Transform node = value; node != null; node = node.parent)
            {
                if (!node.gameObject.activeSelf) return false;
                if (node == root) return true;
            }
            return false;
        }

        internal bool OwnsShop(PayableShop shop)
        {
            return shop != null && _buildingRoot != null &&
                (shop.transform == _buildingRoot.transform || shop.transform.IsChildOf(_buildingRoot.transform));
        }

        internal static bool TryDecorateIfOwnedStock(DroppableTool tool, out bool ownedStock)
        {
            ownedStock = false;
            if (tool == null || tool.gameObject == null) return false;
            int itemId = tool.GetInstanceID();
            var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<PayableShop>(), FindObjectsSortMode.None);
            if (objects == null) return false;
            for (int i = 0; i < objects.Length; i++)
            {
                PayableShop shop = objects[i] == null ? null : objects[i].TryCast<PayableShop>();
                var runtime = shop == null ? null : shop.GetComponentInParent<CollectorShopRuntime>();
                if (runtime == null || !runtime.OwnsShop(shop) || shop._items == null) continue;
                for (int j = 0; j < shop._items.Length; j++)
                {
                    Droppable stock = shop._items[j];
                    if (stock == null || stock.GetInstanceID() != itemId) continue;
                    ownedStock = true;
                    return DecoratePurchasedStock(shop);
                }
            }
            return false;
        }

        internal static bool DecoratePurchasedStock(PayableShop shop)
        {
            if (shop == null || shop._items == null || !Plugin.CollectorBagSalesReady) return false;
            bool decorated = false;
            for (int i = 0; i < shop._items.Length; i++)
            {
                Droppable item = shop._items[i];
                if (item == null) continue;
                DroppableTool tool = item.TryCast<DroppableTool>();
                if (tool == null || tool.gameObject == null) return false;
                var existing = tool.gameObject.GetComponent(Il2CppType.Of<CollectorBagTag>());
                if (existing == null)
                {
                    var tag = tool.gameObject.AddComponent<CollectorBagTag>();
                    if (tag == null) return false;
                }
                if (!CollectorGraphics.ApplyCollectorBagVisual(tool)) return false;
                decorated = true;
            }
            return decorated;
        }

        private static float SafeScale(float value) { return Mathf.Abs(value) < 0.0001f ? 1f : value; }
        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private static string Format(float value)
        { return value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

        private void RemoveBuilding()
        {
            if (_buildingRoot != null) UnityEngine.Object.Destroy(_buildingRoot);
            _buildingRoot = null;
            _nativeShop = null;
            _placedFootprint = new Bounds();
            _retiring = false;
        }

        private void RetireOrRemove(string reason)
        {
            int stock = GetStockCount(_nativeShop);
            if (stock <= 0) { RemoveBuilding(); return; }
            _retiring = true;
            if (_nativeShop != null && _nativeShop.enabled) _nativeShop.enabled = false;
            ReportBlocked(reason + "; remaining paid item count=" + stock);
        }

        private static int GetStockCount(PayableShop shop)
        {
            if (shop == null) return 0;
            try { return Math.Max(0, shop.GetItemCount()); }
            catch { return int.MaxValue; }
        }

        internal static bool CanUnloadSafely()
        {
            if (!Plugin.CollectorShopRuntimeTypeReady) return true;
            if (Plugin.CollectorBagTagTypeReady)
            {
                var tools = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<DroppableTool>(), FindObjectsSortMode.None);
                if (tools != null)
                    for (int i = 0; i < tools.Length; i++)
                    {
                        DroppableTool tool = tools[i] == null ? null : tools[i].TryCast<DroppableTool>();
                        if (tool != null && tool.gameObject != null &&
                            tool.gameObject.GetComponent(Il2CppType.Of<CollectorBagTag>()) != null)
                        {
                            if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("CollectorShop: plugin unload withheld while a paid Collector bag remains in the world.");
                            return false;
                        }
                    }
            }
            var shops = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<PayableShop>(), FindObjectsSortMode.None);
            if (shops != null)
                for (int i = 0; i < shops.Length; i++)
                {
                    PayableShop shop = shops[i] == null ? null : shops[i].TryCast<PayableShop>();
                    var runtime = shop == null ? null : shop.GetComponentInParent<CollectorShopRuntime>();
                    bool taggedStock = false;
                    if (runtime != null && runtime.OwnsShop(shop) && shop._items != null)
                        for (int j = 0; j < shop._items.Length; j++)
                        {
                            Droppable item = shop._items[j];
                            DroppableTool tool = item == null ? null : item.TryCast<DroppableTool>();
                            if (tool != null && tool.gameObject != null &&
                                tool.gameObject.GetComponent(Il2CppType.Of<CollectorBagTag>()) != null)
                            { taggedStock = true; break; }
                        }
                    if (runtime != null && runtime.OwnsShop(shop) && (taggedStock || GetStockCount(shop) > 0))
                    {
                        if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("CollectorShop: plugin unload withheld while paid native shop stock remains.");
                        return false;
                    }
                }
            return true;
        }

        private void ReportBlocked(string reason)
        {
            if (string.Equals(reason, _lastBlockedReason, StringComparison.Ordinal)) return;
            if (Time.unscaledTime < _nextBlockedLog) return;
            _lastBlockedReason = reason;
            _nextBlockedLog = Time.unscaledTime + 10f;
            Warn("native shop withheld: " + reason);
        }

        private static void Info(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogInfo("CollectorShop: " + message); }
        private static void Warn(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("CollectorShop: " + message); }
    }

    [HarmonyLib.HarmonyPatch]
    internal static class CollectorShopSalePatch
    {
        private static System.Reflection.MethodBase TargetMethod()
        { return HarmonyLib.AccessTools.Method(typeof(PayableShop), nameof(PayableShop.Pay), Type.EmptyTypes); }

        private static bool Prepare()
        { return Plugin.CollectorShopRuntimeTypeReady && TargetMethod() != null; }

        [HarmonyLib.HarmonyPostfix]
        private static void Postfix(PayableShop __instance)
        {
            try
            {
                if (__instance == null) return;
                var runtime = __instance.GetComponentInParent<CollectorShopRuntime>();
                if (runtime == null || !runtime.OwnsShop(__instance)) return;
                if (!CollectorShopRuntime.DecoratePurchasedStock(__instance) && Plugin.LogSource != null)
                    Plugin.LogSource.LogError("CollectorShop: native payment completed but purchased stock decoration failed; bag prefab validation had passed.");
            }
            catch (Exception ex)
            { if (Plugin.LogSource != null) Plugin.LogSource.LogError("CollectorShop: sale decoration failed after native purchase: " + ex.GetType().Name); }
        }
    }
}

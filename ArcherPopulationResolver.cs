using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterKingdom.Collectors
{
    internal struct ArcherPopulationSnapshot
    {
        internal int Registered;
        internal int FreeLeft;
        internal int FreeRight;
        internal int GuardLeft;
        internal int GuardRight;
        internal int AvailableGuardLeft;
        internal int AvailableGuardRight;
        internal int KnightAttached;
        internal int KnightAttachedLeft;
        internal int KnightAttachedRight;
        internal int KnightsLeft;
        internal int KnightsRight;
        internal int Unresolved;
        internal int AvailableKnightSlots;

        internal int Free { get { return FreeLeft + FreeRight; } }
    }

    /// <summary>Shared, fail-closed Archer/Knight link reader used by HUD and AutoBuy.</summary>
    internal static class ArcherPopulationResolver
    {
        private const float CacheSeconds = 0.5f;
        private static readonly HashSet<int> SeenArchers = new HashSet<int>();
        private static readonly HashSet<int> SeenKnights = new HashSet<int>();
        private static readonly Dictionary<int, int> AttachedByKnight = new Dictionary<int, int>();
        private static ArcherPopulationSnapshot _cachedSnapshot;
        private static int _cachedKingdomId;
        private static int _cachedSceneHandle = -1;
        private static float _cachedAt = -1f;
        private static bool _cacheValid;

        internal static void Invalidate()
        {
            _cacheValid = false;
            _cachedAt = -1f;
            _cachedSceneHandle = -1;
            _cachedKingdomId = 0;
            _cachedSnapshot = default(ArcherPopulationSnapshot);
        }

        internal static bool TryRead(Kingdom kingdom, out ArcherPopulationSnapshot snapshot, out string reason)
        {
            snapshot = default(ArcherPopulationSnapshot);
            reason = null;
            if (kingdom == null || kingdom.Archers == null || kingdom.Knights == null)
            { reason = "native Archer or Knight registry is unavailable"; return false; }

            int kingdomId;
            int sceneHandle;
            float now = Time.unscaledTime;
            try
            {
                kingdomId = kingdom.GetInstanceID();
                Scene scene = SceneManager.GetActiveScene();
                if (kingdomId == 0 || !scene.IsValid() || !scene.isLoaded)
                { reason = "active Kingdom or playable scene identity is unavailable"; return false; }
                sceneHandle = scene.handle;
                if (_cacheValid && _cachedKingdomId == kingdomId && _cachedSceneHandle == sceneHandle &&
                    now >= _cachedAt && now - _cachedAt <= CacheSeconds)
                { snapshot = _cachedSnapshot; return true; }
            }
            catch (Exception ex)
            { reason = ex.GetType().Name + ": " + ex.Message; return false; }

            SeenArchers.Clear();
            SeenKnights.Clear();
            AttachedByKnight.Clear();
            try
            {
                var archers = kingdom.Archers;
                var knights = kingdom.Knights;
                int registered = archers.Count;
                snapshot.Registered = registered;
                float center = kingdom.CampfireWorldPosition;
#if BETTERKINGDOM_MACOS
                foreach (Archer archer in archers)
#else
                var archerCopy = new Il2CppReferenceArray<Archer>(registered);
                archers.CopyTo(archerCopy, 0);
                for (int i = 0; i < registered; i++)
                {
                    Archer archer = archerCopy[i];
#endif
                {
                    if (archer == null) { snapshot.Unresolved++; continue; }
                    int archerId = archer.GetInstanceID();
                    if (archerId == 0 || !SeenArchers.Add(archerId))
                    { snapshot.Unresolved++; continue; }
                    if (archer.gameObject == null || !archer.isActiveAndEnabled || !archer.gameObject.activeInHierarchy)
                    { snapshot.Unresolved++; continue; }

                    bool flaggedAsKnightSoldier = archer.isKnightSoldier;
                    Knight owner = GameAccess.Read<Knight>(archer, "_knight");
                    bool reciprocal = false;
                    int ownerId = 0;
                    if (owner != null && owner.gameObject != null && owner.isActiveAndEnabled &&
                        owner.gameObject.activeInHierarchy && knights.Contains(owner))
                    {
                        ownerId = owner.GetInstanceID();
                        HashSet<Archer> linkedArchers = GameAccess.Read<HashSet<Archer>>(owner, "_archers");
                        reciprocal = linkedArchers != null && linkedArchers.Contains(archer);
                    }

                    if (flaggedAsKnightSoldier && reciprocal)
                    {
                        snapshot.KnightAttached++;
                        if (owner.side == Side.Left) snapshot.KnightAttachedLeft++;
                        else if (owner.side == Side.Right) snapshot.KnightAttachedRight++;
                        if (!AttachedByKnight.TryGetValue(ownerId, out int attached)) attached = 0;
                        AttachedByKnight[ownerId] = attached + 1;
                    }
                    else if (!flaggedAsKnightSoldier && owner == null)
                    {
                        if (archer.transform.position.x < center) snapshot.FreeLeft++;
                        else snapshot.FreeRight++;
                        Side assignedSide = GameAccess.Read<Side>(archer, "_guardSide");
                        if (assignedSide == Side.Left)
                        {
                            snapshot.GuardLeft++;
                            if (archer.isAvailable) snapshot.AvailableGuardLeft++;
                        }
                        else if (assignedSide == Side.Right)
                        {
                            snapshot.GuardRight++;
                            if (archer.isAvailable) snapshot.AvailableGuardRight++;
                        }
                    }
                    else snapshot.Unresolved++;
                }
#if !BETTERKINGDOM_MACOS
                }
#endif

                int observedKnights = 0;
#if BETTERKINGDOM_MACOS
                foreach (Knight knight in knights)
#else
                var knightCopy = new Il2CppReferenceArray<Knight>(knights.Count);
                knights.CopyTo(knightCopy, 0);
                for (int i = 0; i < knightCopy.Length; i++)
                {
                    Knight knight = knightCopy[i];
#endif
                {
                    if (knight == null) continue;
                    int knightId = knight.GetInstanceID();
                    if (knightId == 0 || !SeenKnights.Add(knightId) || knight.gameObject == null ||
                        !knight.isActiveAndEnabled || !knight.gameObject.activeInHierarchy) continue;
                    observedKnights++;
                    if (knight.side == Side.Left) snapshot.KnightsLeft++;
                    else if (knight.side == Side.Right) snapshot.KnightsRight++;
                    int capacity = GameAccess.Read<int>(knight, "_maxArchers");
                    int attached = AttachedByKnight.TryGetValue(knightId, out int value) ? value : 0;
                    if (capacity < 0 || attached > capacity)
                    { reason = "native Knight Archer capacity does not reconcile with reciprocal escort links"; return false; }
                    snapshot.AvailableKnightSlots = checked(snapshot.AvailableKnightSlots + capacity - attached);
                }
#if !BETTERKINGDOM_MACOS
                }
#endif
                if (observedKnights > knights.Count)
                { reason = "native Knight registry changed during the population snapshot"; return false; }
                _cachedSnapshot = snapshot;
                _cachedKingdomId = kingdomId;
                _cachedSceneHandle = sceneHandle;
                _cachedAt = now;
                _cacheValid = true;
                return true;
            }
            catch (Exception ex)
            {
                snapshot = default(ArcherPopulationSnapshot);
                Invalidate();
                reason = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            finally
            {
                SeenArchers.Clear();
                SeenKnights.Clear();
                AttachedByKnight.Clear();
            }
        }
    }
}

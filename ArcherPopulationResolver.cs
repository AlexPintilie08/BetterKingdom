using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal struct ArcherPopulationSnapshot
    {
        internal int Registered;
        internal int FreeLeft;
        internal int FreeRight;
        internal int KnightAttached;
        internal int Unresolved;
        internal int AvailableKnightSlots;

        internal int Free { get { return FreeLeft + FreeRight; } }
    }

    /// <summary>Shared, fail-closed Archer/Knight link reader used by HUD and AutoBuy.</summary>
    internal static class ArcherPopulationResolver
    {
        private static readonly HashSet<int> SeenArchers = new HashSet<int>();
        private static readonly HashSet<int> SeenKnights = new HashSet<int>();
        private static readonly Dictionary<int, int> AttachedByKnight = new Dictionary<int, int>();

        internal static bool TryRead(Kingdom kingdom, out ArcherPopulationSnapshot snapshot, out string reason)
        {
            snapshot = default(ArcherPopulationSnapshot);
            reason = null;
            if (kingdom == null || kingdom.Archers == null || kingdom.Knights == null)
            { reason = "native Archer or Knight registry is unavailable"; return false; }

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
                        if (!AttachedByKnight.TryGetValue(ownerId, out int attached)) attached = 0;
                        AttachedByKnight[ownerId] = attached + 1;
                    }
                    else if (!flaggedAsKnightSoldier && owner == null)
                    {
                        if (archer.transform.position.x < center) snapshot.FreeLeft++;
                        else snapshot.FreeRight++;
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
                return true;
            }
            catch (Exception ex)
            {
                snapshot = default(ArcherPopulationSnapshot);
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

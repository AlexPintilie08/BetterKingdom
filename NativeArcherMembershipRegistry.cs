using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>
    /// Caches native Kingdom.Archers membership for arrow-hit checks. Membership remains sourced
    /// from the live native collection, with AddArcher/RemoveArcher callbacks and a bounded refresh.
    /// </summary>
    internal static class NativeArcherMembershipRegistry
    {
        // AddArcher/RemoveArcher maintain both indexes; this is a bounded recovery pass.
        private const float RefreshSeconds = 30f;
        private struct Entry
        {
            internal Archer Archer;
            internal IntPtr Pointer;
            internal int OwnerGameObjectId;
            internal bool OwnerAmbiguous;
        }

        private static readonly Dictionary<int, Entry> Members = new Dictionary<int, Entry>(128);
        private static readonly Dictionary<int, Entry> MembersByOwnerGameObject = new Dictionary<int, Entry>(128);
        private static IntPtr _kingdomPointer;
        private static bool _ready;
        private static float _nextRefresh;

        private static bool Enabled
        {
            get { return Plugin.EnableNativeArcherMembershipCache == null || Plugin.EnableNativeArcherMembershipCache.Value; }
        }

        internal static void Reset()
        {
            Members.Clear();
            MembersByOwnerGameObject.Clear();
            _kingdomPointer = IntPtr.Zero;
            _ready = false;
            _nextRefresh = 0f;
        }

        internal static bool TryContains(Kingdom kingdom, Archer archer, out bool contains)
        {
            contains = false;
            if (!Enabled || kingdom == null || archer == null) return false;
            try
            {
                IntPtr kingdomPointer = NativeObjectIdentity.Get(kingdom);
                if (kingdomPointer == IntPtr.Zero) return false;
                if (!_ready || _kingdomPointer != kingdomPointer || Time.unscaledTime >= _nextRefresh)
                    if (!Refresh(kingdom, kingdomPointer)) return false;

                int id = archer.GetInstanceID();
                IntPtr archerPointer = NativeObjectIdentity.Get(archer);
                if (id == 0 || archerPointer == IntPtr.Zero) return false;
                if (Members.TryGetValue(id, out Entry entry) && entry.Archer != null && entry.Pointer == archerPointer)
                    contains = true;
                return true;
            }
            catch { return false; }
        }

        internal static bool TryResolvePlayerOwner(Kingdom kingdom, GameObject ownerObject,
            out Archer archer, out bool isMember)
        {
            archer = null;
            isMember = false;
            if (!Enabled || kingdom == null || ownerObject == null) return false;
            try
            {
                IntPtr kingdomPointer = NativeObjectIdentity.Get(kingdom);
                if (kingdomPointer == IntPtr.Zero) return false;
                if (!_ready || _kingdomPointer != kingdomPointer || Time.unscaledTime >= _nextRefresh)
                    if (!Refresh(kingdom, kingdomPointer)) return false;

                int ownerId = ownerObject.GetInstanceID();
                if (ownerId == 0) return false;
                if (!MembersByOwnerGameObject.TryGetValue(ownerId, out Entry entry)) return true;
                if (entry.OwnerAmbiguous) return false;
                if (entry.Archer == null || entry.Pointer != NativeObjectIdentity.Get(entry.Archer) ||
                    entry.OwnerGameObjectId != ownerId || entry.Archer.gameObject != ownerObject)
                {
                    MembersByOwnerGameObject.Remove(ownerId);
                    if (entry.Archer != null) Members.Remove(entry.Archer.GetInstanceID());
                    _nextRefresh = 0f;
                    return false;
                }
                archer = entry.Archer;
                isMember = true;
                return true;
            }
            catch { return false; }
        }

        internal static void OnAdded(Kingdom kingdom, Archer archer)
        {
            ArcherPopulationResolver.Invalidate();
            if (!Enabled || !_ready || kingdom == null || archer == null) return;
            try
            {
                if (NativeObjectIdentity.Get(kingdom) != _kingdomPointer) return;
                int id = archer.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(archer);
                int ownerId = archer.gameObject == null ? 0 : archer.gameObject.GetInstanceID();
                if (id != 0 && pointer != IntPtr.Zero && ownerId != 0)
                {
                    var entry = new Entry { Archer = archer, Pointer = pointer, OwnerGameObjectId = ownerId };
                    Members[id] = entry;
                    AddOwnerMapping(ownerId, entry);
                }
            }
            catch { }
        }

        internal static void OnRemoved(Kingdom kingdom, Archer archer)
        {
            ArcherPopulationResolver.Invalidate();
            if (!Enabled || !_ready || kingdom == null || archer == null) return;
            try
            {
                if (NativeObjectIdentity.Get(kingdom) != _kingdomPointer) return;
                int id = archer.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(archer);
                if (id != 0 && Members.TryGetValue(id, out Entry entry) && entry.Pointer == pointer)
                {
                    Members.Remove(id);
                    if (entry.OwnerGameObjectId != 0 && MembersByOwnerGameObject.TryGetValue(entry.OwnerGameObjectId, out Entry ownerEntry) &&
                        (ownerEntry.OwnerAmbiguous || ownerEntry.Pointer == pointer))
                    {
                        MembersByOwnerGameObject.Remove(entry.OwnerGameObjectId);
                        if (ownerEntry.OwnerAmbiguous) _nextRefresh = 0f;
                    }
                }
            }
            catch { }
        }

        private static bool Refresh(Kingdom kingdom, IntPtr kingdomPointer)
        {
            try
            {
                var archers = kingdom.Archers;
                if (archers == null) return false;
                Members.Clear();
                MembersByOwnerGameObject.Clear();
#if BETTERKINGDOM_MACOS
                foreach (Archer archer in archers) Add(archer);
#else
                var snapshot = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Archer>(archers.Count);
                archers.CopyTo(snapshot, 0);
                for (int i = 0; i < snapshot.Length; i++) Add(snapshot[i]);
#endif
                _kingdomPointer = kingdomPointer;
                _ready = true;
                _nextRefresh = Time.unscaledTime + RefreshSeconds;
                return true;
            }
            catch
            {
                _ready = false;
                _kingdomPointer = IntPtr.Zero;
                Members.Clear();
                MembersByOwnerGameObject.Clear();
                _nextRefresh = Time.unscaledTime + 1f;
                return false;
            }
        }

        private static void Add(Archer archer)
        {
            if (archer == null) return;
            int id = archer.GetInstanceID();
            IntPtr pointer = NativeObjectIdentity.Get(archer);
            int ownerId = archer.gameObject == null ? 0 : archer.gameObject.GetInstanceID();
            if (id != 0 && pointer != IntPtr.Zero && ownerId != 0)
            {
                var entry = new Entry { Archer = archer, Pointer = pointer, OwnerGameObjectId = ownerId };
                Members[id] = entry;
                AddOwnerMapping(ownerId, entry);
            }
        }

        private static void AddOwnerMapping(int ownerId, Entry entry)
        {
            if (MembersByOwnerGameObject.TryGetValue(ownerId, out Entry existing))
            {
                if (existing.OwnerAmbiguous) return;
                if (existing.Pointer != entry.Pointer)
                {
                    MembersByOwnerGameObject[ownerId] = new Entry
                    {
                        OwnerGameObjectId = ownerId,
                        OwnerAmbiguous = true
                    };
                    return;
                }
            }
            MembersByOwnerGameObject[ownerId] = entry;
        }
    }

    [HarmonyPatch(typeof(Kingdom), "AddArcher", new Type[] { typeof(Archer) })]
    internal static class NativeArcherMembershipAddPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Kingdom __instance, Archer __0)
        { NativeArcherMembershipRegistry.OnAdded(__instance, __0); }
    }

    [HarmonyPatch(typeof(Kingdom), "RemoveArcher", new Type[] { typeof(Archer) })]
    internal static class NativeArcherMembershipRemovePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Kingdom __instance, Archer __0)
        { NativeArcherMembershipRegistry.OnRemoved(__instance, __0); }
    }
}

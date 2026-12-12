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
        private const float RefreshSeconds = 8f;
        private struct Entry
        {
            internal Archer Archer;
            internal IntPtr Pointer;
        }

        private static readonly Dictionary<int, Entry> Members = new Dictionary<int, Entry>(128);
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

        internal static void OnAdded(Kingdom kingdom, Archer archer)
        {
            if (!Enabled || !_ready || kingdom == null || archer == null) return;
            try
            {
                if (NativeObjectIdentity.Get(kingdom) != _kingdomPointer) return;
                int id = archer.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(archer);
                if (id != 0 && pointer != IntPtr.Zero) Members[id] = new Entry { Archer = archer, Pointer = pointer };
            }
            catch { }
        }

        internal static void OnRemoved(Kingdom kingdom, Archer archer)
        {
            if (!Enabled || !_ready || kingdom == null || archer == null) return;
            try
            {
                if (NativeObjectIdentity.Get(kingdom) != _kingdomPointer) return;
                int id = archer.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(archer);
                if (id != 0 && Members.TryGetValue(id, out Entry entry) && entry.Pointer == pointer)
                    Members.Remove(id);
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
                _nextRefresh = Time.unscaledTime + 1f;
                return false;
            }
        }

        private static void Add(Archer archer)
        {
            if (archer == null) return;
            int id = archer.GetInstanceID();
            IntPtr pointer = NativeObjectIdentity.Get(archer);
            if (id != 0 && pointer != IntPtr.Zero) Members[id] = new Entry { Archer = archer, Pointer = pointer };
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

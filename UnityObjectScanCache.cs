using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    // Shares each unsorted scene query for the current Unity frame. The cache is
    // deliberately frame-scoped so population and purchase planning never reuse
    // a previous frame's entity list. Transactions refresh stock after Pay.
    internal static class UnityObjectScanCache
    {
        private static readonly Dictionary<Type, Il2CppReferenceArray<UnityEngine.Object>> FrameSnapshots =
            new Dictionary<Type, Il2CppReferenceArray<UnityEngine.Object>>();
        private static int _snapshotFrame = -1;

        internal static Il2CppReferenceArray<UnityEngine.Object> FindObjects<T>(PerformanceSubsystem subsystem)
            where T : UnityEngine.Object
        {
            int frame = Time.frameCount;
            if (frame != _snapshotFrame)
            {
                FrameSnapshots.Clear();
                _snapshotFrame = frame;
            }

            Type type = typeof(T);
            if (FrameSnapshots.TryGetValue(type, out Il2CppReferenceArray<UnityEngine.Object> cached))
            {
                RuntimePerformanceDiagnostics.RecordScanCacheHit();
                return cached;
            }

            RuntimePerformanceDiagnostics.RecordScanCacheMiss();
            Il2CppReferenceArray<UnityEngine.Object> found;
#if BETTERKINGDOM_MACOS
            UnityEngine.Object[] results = UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None);
            found = results;
#else
            found = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<T>(), FindObjectsSortMode.None);
#endif
            if (found == null) return null;

            FrameSnapshots[type] = found;
            RuntimePerformanceDiagnostics.RecordGlobalScan(subsystem, found.Length);
            return found;
        }

        internal static void Invalidate<T>() where T : UnityEngine.Object
        {
            FrameSnapshots.Remove(typeof(T));
        }

        internal static void Invalidate()
        {
            FrameSnapshots.Clear();
            _snapshotFrame = -1;
        }
    }
}

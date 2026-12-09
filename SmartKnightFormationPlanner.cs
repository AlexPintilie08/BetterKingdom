using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class SmartKnightFormationPlanner
    {
        private struct ArcherRangeBaseline
        {
            internal FloatRange Range;
            internal int KnightId;
            internal IntPtr NativePointer;
        }

        private static float _nextPlan;
        private static int _kingdomId;
        private static int _island = -1;
        private static string _lastSummary;
        private static bool _reconcileRequested;
        private static readonly List<Archer> ArcherScratch = new List<Archer>(16);
        private static readonly List<FloatRange> NativeRangeScratch = new List<FloatRange>(16);
        private static readonly List<FloatRange> ProposedRangeScratch = new List<FloatRange>(16);
        private static readonly Dictionary<int, ArcherRangeBaseline> RangeBaselines = new Dictionary<int, ArcherRangeBaseline>();
        private static readonly Comparison<Archer> ArcherComparer = CompareArcherX;
        private static Il2CppReferenceArray<Knight> _knightSnapshot;
        private static Il2CppReferenceArray<Archer> _memberSnapshot;
        private static Il2CppReferenceArray<Archer> _kingdomArcherSnapshot;
        private static int _knightSnapshotCount;
        private static int _memberSnapshotCount;
        private static int _kingdomArcherSnapshotCount;

        internal static bool NativeSpacingEnabled
        {
            get
            {
                bool direct = Plugin.EnableSmartKnightNativeSpacing != null && Plugin.EnableSmartKnightNativeSpacing.Value;
                return Plugin.DiagnosticsRunSmartKnights && (direct || StatueEnhancements.KnightFormationBonusEnabled);
            }
        }

        internal static bool HasAdjustedRanges { get { return RangeBaselines.Count != 0; } }

        // The planner reports native escort slots. The optional adapter changes only the
        // native FloatRange consumed by Formation; it never writes Transform or issues goals.
        internal static void Tick(Kingdom kingdom, Game game)
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.SmartKnights))
            {
            if (!Plugin.DiagnosticsRunSmartKnights)
            {
                if (RangeBaselines.Count != 0) RestoreKnownRanges(kingdom);
                _reconcileRequested = false;
                ResetState();
                return;
            }
            bool plan = Plugin.EnableSmartKnightFormationPlanning != null && Plugin.EnableSmartKnightFormationPlanning.Value;
            bool adjust = NativeSpacingEnabled;
            // Native component lists and properties are only touched from this bounded
            // kingdom tick, after the playable-world gate below. Harmony callbacks can
            // run while IL2CPP is still constructing a component.
            if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 ||
                Menu.IsMenuShown || Time.timeScale <= 0f || Managers.IsP2Active || !NetworkBigBoss.HasWorldAuth)
            {
                if (RangeBaselines.Count != 0) _reconcileRequested = true;
                ClearTransientState();
                return;
            }

            try
            {
                int kingdomId = kingdom.GetInstanceID();
                int island = game.currentLand;
                if (kingdomId == 0) { RestoreKnownRanges(kingdom); ResetState(); return; }
                if (_kingdomId != kingdomId || _island != island)
                {
                    RestoreKnownRanges(kingdom);
                    ClearNativeSnapshots();
                    _reconcileRequested = false;
                    _kingdomId = kingdomId;
                    _island = island;
                    _nextPlan = 0f;
                    _lastSummary = null;
                }
                if (!plan && !adjust)
                {
                    RestoreKnownRanges(kingdom);
                    _reconcileRequested = false;
                    ResetState();
                    return;
                }
                if (_reconcileRequested)
                {
                    RestoreKnownRanges(kingdom);
                    _reconcileRequested = false;
                    _nextPlan = 0f;
                }
                if (Time.unscaledTime < _nextPlan) return;
                _nextPlan = Time.unscaledTime + 2f;

                var nativeKnights = kingdom.Knights;
                if (nativeKnights == null) return;
                int knightCount = nativeKnights.Count;
                EnsureKnightSnapshot(knightCount);
                nativeKnights.CopyTo(_knightSnapshot, 0);
                ClearKnightSnapshotTail(knightCount);
                RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.SmartKnights, knightCount);
                int defensiveGroups = 0, linkedArchers = 0, plannedSlots = 0, blockedSlots = 0;
                int adjustedArchers = 0, rejectedRanges = 0;
                for (int i = 0; i < knightCount; i++)
                {
                    Knight knight = _knightSnapshot[i];
                    if (knight == null || knight.gameObject == null || !knight.gameObject.activeInHierarchy) continue;
                    var members = knight._archers;
                    if (members == null || members.Count == 0) continue;
                    int memberCount = members.Count;
                    EnsureMemberSnapshot(memberCount);
                    members.CopyTo(_memberSnapshot, 0);
                    ClearMemberSnapshotTail(memberCount);
                    RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.SmartKnights, memberCount);
                    ArcherScratch.Clear();
                    for (int a = 0; a < memberCount; a++)
                    {
                        Archer archer = _memberSnapshot[a];
                        if (archer != null && archer.gameObject != null && archer.gameObject.activeInHierarchy &&
                            archer.isKnightSoldier && archer._knight == knight) ArcherScratch.Add(archer);
                    }
                    ArcherScratch.Sort(ArcherComparer);
                    int validCount = ArcherScratch.Count;
                    if (validCount == 0) continue;
                    bool defensive = knight.ShouldGoToWall();
                    if (defensive) defensiveGroups++;
                    linkedArchers += validCount;
                    if (!defensive)
                    {
                        for (int a = 0; a < validCount; a++) RestoreRange(ArcherScratch[a], knight.GetInstanceID());
                    }
                    else
                    {
                        float knightX = knight.transform.position.x;
                        float direction = knight.side == Side.Left ? 1f : -1f;
                        bool rangeValid = BuildRangePlan(kingdom, knight, validCount, adjust);
                        if (adjust && !rangeValid) rejectedRanges++;
                        for (int a = 0; a < validCount; a++)
                        {
                            Archer archer = ArcherScratch[a];
                            FloatRange range = rangeValid ? ProposedRangeScratch[a] : NativeRangeScratch[a];
                            int slot = a;
                            float nativeOffset = range.GetDistributedPosition(slot, validCount);
                            if (float.IsNaN(nativeOffset) || float.IsInfinity(nativeOffset) || nativeOffset < 0f) continue;
                            float targetX = knightX + direction * nativeOffset;
                            if (kingdom.IsWithinIntactWalls(targetX)) plannedSlots++;
                            else blockedSlots++;
                        }
                        if (rangeValid)
                        {
                            for (int a = 0; a < validCount; a++)
                                if (ApplyRange(ArcherScratch[a], knight, NativeRangeScratch[a], ProposedRangeScratch[a])) adjustedArchers++;
                        }
                        else
                        {
                            for (int a = 0; a < validCount; a++) RestoreRange(ArcherScratch[a], knight.GetInstanceID());
                        }
                        NativeRangeScratch.Clear();
                        ProposedRangeScratch.Clear();
                    }
                }

                string summary = "defensiveGroups=" + defensiveGroups + " linkedArchers=" + linkedArchers +
                    " nativeSlotsInsideIntactWalls=" + plannedSlots + " rejectedOutsideWalls=" + blockedSlots +
                    " nativeSpacingAdjusted=" + adjustedArchers + " rejectedRangePlans=" + rejectedRanges;
                if (!string.Equals(summary, _lastSummary, StringComparison.Ordinal))
                {
                    _lastSummary = summary;
                    if (adjust)
                        Plugin.LogSource?.LogInfo("SmartKnights native formation pass (no Transform writes or attack orders): " + summary + ".");
                    else if (plan)
                        Plugin.LogSource?.LogInfo("SmartKnights read-only formation plan refreshed; no native goals were changed: " + summary + ".");
                }
            }
            catch (Exception ex)
            {
                Plugin.LogSource?.LogWarning("SmartKnights formation pass skipped safely: " + ex.GetType().Name + ".");
                _nextPlan = Time.unscaledTime + 10f;
            }
            finally
            {
                ArcherScratch.Clear();
            }
            }
        }

        internal static void OnArcherLinked(Archer archer)
        {
            // Do not inspect Archer/Knight wrappers in SetKnight callbacks. Defer the
            // complete reconciliation to Tick, once the native world is playable.
            _reconcileRequested = true;
            _nextPlan = 0f;
        }

        internal static void OnArcherUnlinked(Archer archer)
        {
            _reconcileRequested = true;
            _nextPlan = 0f;
        }

        internal static void ForgetKnight(Knight knight)
        {
            // Knight.OnDestroy may run while Unity is tearing down its native object.
            // Record managed intent only; never dereference the callback argument here.
            _reconcileRequested = true;
            _nextPlan = 0f;
        }

        internal static void Reset()
        {
            Kingdom kingdom = null;
            try
            {
                if (Managers.InstExists)
                {
                    Managers managers = Managers.Inst;
                    kingdom = managers == null ? null : managers.kingdom;
                }
            }
            catch { }
            RestoreKnownRanges(kingdom);
            ResetState();
        }

        private static bool BuildRangePlan(Kingdom kingdom, Knight knight, int count, bool enabled)
        {
            float multiplier = 1f;
            bool multiplierEnabled = false;
            if (enabled && Plugin.EnableSmartKnightNativeSpacing != null && Plugin.EnableSmartKnightNativeSpacing.Value)
            {
                multiplier = Mathf.Clamp(Plugin.SmartKnightEscortSpacingMultiplier.Value, 1f, 1.5f);
                multiplierEnabled = true;
            }
            if (enabled && StatueEnhancements.KnightFormationBonusEnabled && StatueBlessingResolver.IsActive(Statue.Deity.Knight))
            {
                multiplier *= Mathf.Clamp(Plugin.KnightStatueFormationSpacingMultiplier.Value, 1f, 1.25f);
                multiplierEnabled = true;
            }
            NativeRangeScratch.Clear();
            ProposedRangeScratch.Clear();
            if (count <= 0 || ArcherScratch.Count != count || knight == null || kingdom == null || !knight.ShouldGoToWall()) return false;
            bool valid = multiplierEnabled && multiplier > 1f;
            for (int i = 0; i < count; i++)
            {
                FloatRange native = NativeRangeFor(ArcherScratch[i], knight);
                NativeRangeScratch.Add(native);
                if (valid && SmartOverhaulRules.TryExpandKnightEscortRange(native.min, native.max, multiplier,
                    out float min, out float max))
                    ProposedRangeScratch.Add(new FloatRange(min, max));
                else
                {
                    ProposedRangeScratch.Add(native);
                    valid = false;
                }
            }
            if (!valid) return false;
            float direction = knight.side == Side.Left ? 1f : -1f;
            float knightX = knight.transform.position.x;
            for (int slot = 0; slot < count; slot++)
            {
                float offset = ProposedRangeScratch[slot].GetDistributedPosition(slot, count);
                if (float.IsNaN(offset) || float.IsInfinity(offset) || offset < 0f ||
                    !knight.gameObject.activeInHierarchy || kingdom == null || !kingdom.IsWithinIntactWalls(knightX + direction * offset)) return false;
            }
            return true;
        }

        private static bool ApplyRange(Archer archer, Knight knight, FloatRange nativeRange, FloatRange expanded)
        {
            if (archer == null || knight == null) return false;
            int id = archer.GetInstanceID();
            if (id == 0) return false;
            IntPtr nativePointer = archer.Pointer;
            if (!RangeBaselines.TryGetValue(id, out ArcherRangeBaseline baseline) ||
                baseline.KnightId != knight.GetInstanceID() || baseline.NativePointer != nativePointer)
            {
                baseline = new ArcherRangeBaseline { Range = nativeRange, KnightId = knight.GetInstanceID(), NativePointer = nativePointer };
                RangeBaselines[id] = baseline;
            }
            bool changed = !Mathf.Approximately(archer.distanceFromKnight.min, expanded.min) ||
                !Mathf.Approximately(archer.distanceFromKnight.max, expanded.max);
            if (changed)
                archer.distanceFromKnight = expanded;
            return changed;
        }

        private static FloatRange NativeRangeFor(Archer archer, Knight knight)
        {
            if (archer == null || knight == null) return default;
            try
            {
                int id = archer.GetInstanceID();
                return id != 0 && RangeBaselines.TryGetValue(id, out ArcherRangeBaseline baseline) &&
                    baseline.KnightId == knight.GetInstanceID() && baseline.NativePointer == archer.Pointer
                    ? baseline.Range : archer.distanceFromKnight;
            }
            catch { return default; }
        }

        private static void RestoreKnownRanges(Kingdom kingdom)
        {
            if (RangeBaselines.Count == 0) return;
            try
            {
                var natives = kingdom == null ? null : kingdom.Archers;
                if (natives != null)
                {
                    int archerCount = natives.Count;
                    EnsureKingdomArcherSnapshot(archerCount);
                    natives.CopyTo(_kingdomArcherSnapshot, 0);
                    ClearKingdomArcherSnapshotTail(archerCount);
                    RuntimePerformanceDiagnostics.RecordSnapshot(PerformanceSubsystem.SmartKnights, archerCount);
                    for (int i = 0; i < archerCount; i++) RestoreRange(_kingdomArcherSnapshot[i], 0);
                }
            }
            catch { }
            // Remaining wrappers belonged to a scene/island that is already going away.
            RangeBaselines.Clear();
        }

        private static void RestoreRange(Archer archer, int expectedKnightId)
        {
            if (RangeBaselines.Count == 0 || ReferenceEquals(archer, null)) return;
            try
            {
                int id = archer.GetInstanceID();
                if (!RangeBaselines.TryGetValue(id, out ArcherRangeBaseline baseline) ||
                    (expectedKnightId != 0 && baseline.KnightId != expectedKnightId)) return;
                if (baseline.NativePointer == archer.Pointer && archer != null)
                    archer.distanceFromKnight = baseline.Range;
                RangeBaselines.Remove(id);
            }
            catch { }
        }

        private static void ResetState()
        {
            ClearTransientState();
            _kingdomId = 0;
            _island = -1;
        }

        private static void ClearTransientState()
        {
            ArcherScratch.Clear();
            NativeRangeScratch.Clear();
            ProposedRangeScratch.Clear();
            _nextPlan = 0f;
            _lastSummary = null;
            ClearNativeSnapshots();
        }

        private static void EnsureKnightSnapshot(int count)
        {
            if (_knightSnapshot != null && _knightSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _knightSnapshot == null ? 0 : _knightSnapshot.Length * 2);
            _knightSnapshot = new Il2CppReferenceArray<Knight>(Math.Max(count, capacity));
            _knightSnapshotCount = 0;
        }

        private static void EnsureMemberSnapshot(int count)
        {
            if (_memberSnapshot != null && _memberSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _memberSnapshot == null ? 0 : _memberSnapshot.Length * 2);
            _memberSnapshot = new Il2CppReferenceArray<Archer>(Math.Max(count, capacity));
            _memberSnapshotCount = 0;
        }

        private static void EnsureKingdomArcherSnapshot(int count)
        {
            if (_kingdomArcherSnapshot != null && _kingdomArcherSnapshot.Length >= count) return;
            int capacity = Math.Max(4, _kingdomArcherSnapshot == null ? 0 : _kingdomArcherSnapshot.Length * 2);
            _kingdomArcherSnapshot = new Il2CppReferenceArray<Archer>(Math.Max(count, capacity));
            _kingdomArcherSnapshotCount = 0;
        }

        private static void ClearKnightSnapshotTail(int count)
        {
            for (int i = count; i < _knightSnapshotCount; i++) _knightSnapshot[i] = null;
            _knightSnapshotCount = count;
        }

        private static void ClearMemberSnapshotTail(int count)
        {
            for (int i = count; i < _memberSnapshotCount; i++) _memberSnapshot[i] = null;
            _memberSnapshotCount = count;
        }

        private static void ClearKingdomArcherSnapshotTail(int count)
        {
            for (int i = count; i < _kingdomArcherSnapshotCount; i++) _kingdomArcherSnapshot[i] = null;
            _kingdomArcherSnapshotCount = count;
        }

        private static void ClearNativeSnapshots()
        {
            _knightSnapshot = null;
            _memberSnapshot = null;
            _kingdomArcherSnapshot = null;
            _knightSnapshotCount = 0;
            _memberSnapshotCount = 0;
            _kingdomArcherSnapshotCount = 0;
        }

        private static int CompareArcherX(Archer left, Archer right)
        {
            if (left == null || left.gameObject == null) return right == null || right.gameObject == null ? 0 : 1;
            if (right == null || right.gameObject == null) return -1;
            return left.transform.position.x.CompareTo(right.transform.position.x);
        }
    }

}

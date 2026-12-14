using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using BepInEx.Configuration;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal enum PerformanceSubsystem
    {
        SmartArchers,
        SmartWorkersGeographic,
        SmartWorkersDispatcher,
        EnhancedStatues,
        AutoBanker,
        VillageHudSampling,
        VillageHudRendering,
        WallIntegrity,
        DayClock,
        RuntimeDriver,
        ArmyHooks,
        BankResolver,
        ArcherDepthAssignment,
        ArcherPlanner,
        ArcherGeometry,
        ArcherWallTarget,
        ArcherMoverHooks,
        ArcherShouldGoToWall,
        ArcherShouldShoot,
        Persistence,
        NpcBanking,
        BakeryRecruitment,
        Count
    }

    internal static class RuntimePerformanceDiagnostics
    {
        private const float ReportIntervalSeconds = 15f;
        private const int FrameSampleCapacity = 16384;
        private const int SubsystemSampleCapacity = 512;
        private const int MaximumScopeDepth = 64;
        private const int SpikeBandCount = 4;
        private const int NativeMarkerRecorderCapacity = 64;
        private const int MaximumNativeMarkerRecorders = 12;
        private static readonly int SubsystemCount = (int)PerformanceSubsystem.Count;
        private static readonly long[] Calls = new long[(int)PerformanceSubsystem.Count];
        private static readonly long[] TotalTicks = new long[(int)PerformanceSubsystem.Count];
        private static readonly long[] PeakTicks = new long[(int)PerformanceSubsystem.Count];
        private static readonly long[] ManagedBytes = new long[(int)PerformanceSubsystem.Count];
        private static readonly long[][] DurationSamples = new long[(int)PerformanceSubsystem.Count][];
        private static readonly int[] DurationWriteIndex = new int[(int)PerformanceSubsystem.Count];
        private static readonly int[] DurationSampleCount = new int[(int)PerformanceSubsystem.Count];
        private static readonly int[] SamplingCounters = new int[(int)PerformanceSubsystem.Count];
        private static readonly long[] UnsampledHookCalls = new long[(int)PerformanceSubsystem.Count];
        private static readonly long[] ScanCounts = new long[(int)PerformanceSubsystem.Count];
        private static readonly long[] ScanSizes = new long[(int)PerformanceSubsystem.Count];
        private static readonly int[] ScanKnownSizeCounts = new int[(int)PerformanceSubsystem.Count];
        private static readonly int[] ScanMaximumSize = new int[(int)PerformanceSubsystem.Count];
        private static readonly long[] SnapshotCounts = new long[(int)PerformanceSubsystem.Count];
        private static readonly long[] SnapshotSizes = new long[(int)PerformanceSubsystem.Count];
        private static readonly int[] SnapshotKnownSizeCounts = new int[(int)PerformanceSubsystem.Count];
        private static readonly int[] SnapshotMaximumSize = new int[(int)PerformanceSubsystem.Count];
        private static readonly string[] SubsystemNames =
        {
            "SmartArchers", "SmartWorkersGeo", "SmartWorkersDispatch", "EnhancedStatues", "AutoBanker",
            "VillageHUDSampling", "VillageHUDRendering", "WallIntegrity", "DayClock", "RuntimeDriver",
            "ArmyHooks", "BankResolver", "ArcherDepthAssignment", "ArcherPlanner", "ArcherGeometry",
            "ArcherWallTarget", "ArcherMoverHooks", "ArcherShouldGoToWall", "ArcherShouldShoot", "Persistence",
            "NpcBanking", "BakeryRecruitment"
        };
        private static readonly FrameSpikeThreshold[] SpikeBands =
        {
            FrameSpikeThreshold.Above33Ms,
            FrameSpikeThreshold.Above50Ms,
            FrameSpikeThreshold.Above100Ms,
            FrameSpikeThreshold.Above250Ms
        };
        private static readonly string[] SpikeBandNames = { ">33ms", ">50ms", ">100ms", ">250ms" };
        private static float[] _frameSamples;
        private static float[] _frameSortBuffer;
        private static long[] _durationSortBuffer;
        private static long[] _spikeCounts = new long[SpikeBandCount];
        private static readonly long[,] SpikeSubsystemCorrelation = new long[SpikeBandCount, (int)PerformanceSubsystem.Count];
        private static int _frameWriteIndex;
        private static int _frameSampleCount;
        private static long _frameIntervalCount;
        private static double _frameIntervalSeconds;
        private static float _maximumFrameMilliseconds;
        private static long _unknownGlobalScans;
        private static long _nonOverlappingTicks;
        private static long _nonOverlappingCalls;
        private static long _nonOverlappingManagedBytes;
        private static long _profilerScopeStarts;
        private static long _profilerTimestampReads;
        private static long _profilerAllocationCounterReads;
        private static long _profilerHookProbes;
        private static long _scanCacheHits;
        private static long _scanCacheMisses;
        private static long _economicTransactions;
        private static long _hudTextureRegenerations;
        private static long _npcWalletsProcessed;
        private static long _bakeryAssignments;
        private static int _bakeryBeggarsEnRoute;
        private static int _bakeryReservations;
        private static int _currentNpcCount = -1;
        private static int _gc0AtReportStart;
        private static int _gc1AtReportStart;
        private static int _gc2AtReportStart;
        private static bool _overlayVisible;
        private static bool _runtimeCollectionRequested;
        private static bool _reportedOwnShortcutConflict;
        private static bool _reportedNativePauseConflict;
        private static string _overlayText = "Collecting the first 15-second sample…";
        private static GUIStyle _overlayBoxStyle;
        private static GUIStyle _overlayTextStyle;
        private static uint _subsystemsInSampleInterval;
        private static float _nextReport;
        private static long _allocatedAtLastReport;
        private static bool _allocationCounterAvailable;
        private static bool _active;
        private static bool _startFailed;
        private static readonly List<NativeMarkerSample> NativeMarkerSamples = new List<NativeMarkerSample>(MaximumNativeMarkerRecorders);
        private static readonly List<ProfilerRecorderHandle> NativeMarkerHandles = new List<ProfilerRecorderHandle>(256);
        private static readonly long[] NativeMarkerSortBuffer = new long[NativeMarkerRecorderCapacity];
        [ThreadStatic] private static ScopeStack _scopeStack;

        private sealed class NativeMarkerSample
        {
            internal ProfilerRecorder Recorder;
            internal string Category;
            internal string Name;
            internal ProfilerMarkerDataUnit Unit;
        }

        internal sealed class ScopeStack
        {
            internal readonly long[] ChildTicks = new long[MaximumScopeDepth];
            internal readonly long[] ChildManagedBytes = new long[MaximumScopeDepth];
            internal readonly int[] SubsystemIndices = new int[MaximumScopeDepth];
            internal int Depth;
        }

        internal struct Scope : IDisposable
        {
            private readonly int _subsystem;
            private readonly ScopeStack _stack;
            private readonly int _depth;
            private readonly long _startedAt;
            private readonly long _managedBytesAtStart;
            private readonly bool _allocationCounterAvailable;
            private readonly bool _enabled;

            internal Scope(int subsystem, ScopeStack stack, int depth, long startedAt,
                long managedBytesAtStart, bool allocationCounterAvailable)
            {
                _subsystem = subsystem;
                _stack = stack;
                _depth = depth;
                _startedAt = startedAt;
                _managedBytesAtStart = managedBytesAtStart;
                _allocationCounterAvailable = allocationCounterAvailable;
                _enabled = true;
            }

            public void Dispose()
            {
                if (!_enabled) return;
                _profilerTimestampReads++;
                long elapsed = Stopwatch.GetTimestamp() - _startedAt;
                if (elapsed < 0) return;

                long allocated = 0L;
                if (_allocationCounterAvailable)
                {
                    _profilerAllocationCounterReads++;
                    if (TryGetAllocatedBytes(out long currentBytes) && currentBytes >= _managedBytesAtStart)
                        allocated = currentBytes - _managedBytesAtStart;
                }

                long exclusiveTicks = elapsed;
                long exclusiveAllocated = allocated;
                if (_stack != null && _depth >= 0 && _depth < MaximumScopeDepth)
                {
                    if (_stack.Depth == _depth + 1)
                    {
                        exclusiveTicks = Math.Max(0L, elapsed - _stack.ChildTicks[_depth]);
                        exclusiveAllocated = Math.Max(0L, allocated - _stack.ChildManagedBytes[_depth]);
                        _stack.Depth = _depth;
                        if (_depth > 0)
                        {
                            _stack.ChildTicks[_depth - 1] += elapsed;
                            _stack.ChildManagedBytes[_depth - 1] += allocated;
                        }
                    }
                }

                if (_active) Record(_subsystem, exclusiveTicks, exclusiveAllocated);
            }
        }

        internal static Scope Measure(PerformanceSubsystem subsystem)
        {
            if (!_active) return default(Scope);
            int index = (int)subsystem;
            if (index < 0 || index >= SubsystemCount) return default(Scope);

            ScopeStack stack = _scopeStack;
            if (stack == null) _scopeStack = stack = new ScopeStack();
            int depth = stack.Depth;
            _profilerScopeStarts++;
            _profilerTimestampReads++;
            long startedAt = Stopwatch.GetTimestamp();
            long allocatedAtStart = 0L;
            bool allocationAvailable = false;
            if (_allocationCounterAvailable)
            {
                _profilerAllocationCounterReads++;
                allocationAvailable = TryGetAllocatedBytes(out allocatedAtStart);
            }
            if (depth >= MaximumScopeDepth)
                return new Scope(index, null, -1, startedAt, allocatedAtStart, allocationAvailable);

            stack.ChildTicks[depth] = 0L;
            stack.ChildManagedBytes[depth] = 0L;
            stack.SubsystemIndices[depth] = index;
            stack.Depth = depth + 1;
            return new Scope(index, stack, depth, startedAt, allocatedAtStart, allocationAvailable);
        }

        /// <summary>Samples high-frequency native hooks only during the opt-in profiling run.</summary>
        internal static Scope MeasureSampled(PerformanceSubsystem subsystem, int sampleEvery)
        {
            if (!_active) return default(Scope);
            int index = (int)subsystem;
            if (index < 0 || index >= SubsystemCount) return default(Scope);
            _profilerHookProbes++;
            if (sampleEvery <= 1) return Measure(subsystem);
            int counter = unchecked(++SamplingCounters[index]);
            if ((counter & (sampleEvery - 1)) != 0)
            {
                UnsampledHookCalls[index]++;
                return default(Scope);
            }
            return Measure(subsystem);
        }

        internal static void RecordGlobalScan()
        {
            if (!_active) return;
            ScopeStack stack = _scopeStack;
            if (stack != null && stack.Depth > 0 && stack.Depth <= MaximumScopeDepth)
                RecordGlobalScan((PerformanceSubsystem)stack.SubsystemIndices[stack.Depth - 1], -1);
            else
                _unknownGlobalScans++;
        }

        internal static void RecordGlobalScan(PerformanceSubsystem subsystem, int resultCount)
        { RecordCollectionCore(subsystem, resultCount, true); }

        internal static void RecordSnapshot(PerformanceSubsystem subsystem, int resultCount)
        { RecordCollectionCore(subsystem, resultCount, false); }

        internal static void RecordScanCacheHit()
        {
            if (_active) _scanCacheHits++;
        }

        internal static void RecordScanCacheMiss()
        {
            if (_active) _scanCacheMisses++;
        }

        internal static void RecordEconomicTransaction()
        {
            if (_active) _economicTransactions++;
        }

        internal static void RecordHudTextureRegeneration()
        {
            if (_active) _hudTextureRegenerations++;
        }

        internal static bool IsActive { get { return _active; } }

        internal static void RecordNpcWalletProcessed()
        {
            if (_active) _npcWalletsProcessed++;
        }

        internal static void RecordBakeryPipeline(int assignments, int beggarsEnRoute, int reservations)
        {
            if (!_active) return;
            if (assignments > 0) _bakeryAssignments += assignments;
            _bakeryBeggarsEnRoute = Math.Max(0, beggarsEnRoute);
            _bakeryReservations = Math.Max(0, reservations);
        }

        internal static void RecordNpcCount(int count)
        {
            if (_active && count >= 0) _currentNpcCount = count;
        }

        internal static void TickInput()
        {
            bool configured = Plugin.EnablePerformanceDiagnostics != null && Plugin.EnablePerformanceDiagnostics.Value;
            if (!_overlayVisible && !configured) _runtimeCollectionRequested = false;

            ConfigEntry<KeyboardShortcut> entry = Plugin.PerformanceOverlayKey;
            if (entry == null || entry.Value.MainKey == KeyCode.None || !entry.Value.IsDown())
            {
                if (_overlayVisible && !configured) _runtimeCollectionRequested = true;
                return;
            }
            if (Menu.IsMenuShown) return;

            KeyCode key = entry.Value.MainKey;
            if (ConflictsWithBetterKingdomShortcut(key))
            {
                if (!_reportedOwnShortcutConflict)
                {
                    _reportedOwnShortcutConflict = true;
                    Plugin.LogSource?.LogWarning("Performance overlay key ignored because it matches Better Kingdom's Q, E, or T shortcut. Choose another PerformanceOverlayKey.");
                }
                return;
            }
            if (key == KeyCode.P && NativeDebugToolsOwnsPauseKey())
            {
                if (!_reportedNativePauseConflict)
                {
                    _reportedNativePauseConflict = true;
                    Plugin.LogSource?.LogWarning("Performance overlay left P to the native DebugTools pause handler; choose another PerformanceOverlayKey to avoid changing game time.");
                }
                return;
            }

            _overlayVisible = !_overlayVisible;
            _runtimeCollectionRequested = _overlayVisible && !configured;
            if (_overlayVisible && !_active) _overlayText = "Collecting the first 15-second sample…";
        }

        internal static void OnGUI()
        {
            if (!_overlayVisible || Event.current == null || Event.current.type != EventType.Repaint) return;
            try
            {
                if (_overlayBoxStyle == null)
                {
                    _overlayBoxStyle = new GUIStyle(GUI.skin.box);
                    _overlayBoxStyle.alignment = TextAnchor.UpperLeft;
                    _overlayBoxStyle.padding = new RectOffset(10, 10, 8, 8);
                    _overlayTextStyle = new GUIStyle(GUI.skin.label);
                    _overlayTextStyle.alignment = TextAnchor.UpperLeft;
                    _overlayTextStyle.fontSize = 12;
                    _overlayTextStyle.wordWrap = true;
                    _overlayTextStyle.normal.textColor = new Color(0.94f, 0.88f, 0.72f, 1f);
                }
                float width = Math.Max(220f, Math.Min(460f, Screen.width - 24f));
                float height = Math.Min(196f, Math.Max(120f, Screen.height - 24f));
                float x = Math.Max(12f, Screen.width - width - 12f);
                const float y = 12f;
                Rect bounds = new Rect(x, y, width, height);
                GUI.Box(bounds, "Better Kingdom · Performance", _overlayBoxStyle);
                GUI.Label(new Rect(x + 10f, y + 28f, width - 20f, height - 36f),
                    _overlayText, _overlayTextStyle);
            }
            catch (Exception ex)
            {
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogWarning("Performance overlay draw skipped: " + ex.GetType().Name);
                _overlayVisible = false;
            }
        }

        private static bool ConflictsWithBetterKingdomShortcut(KeyCode key)
        {
            return (Plugin.WalletModeToggle != null && Plugin.WalletModeToggle.Value.MainKey == key) ||
                (Plugin.QuickWithdrawKey != null && Plugin.QuickWithdrawKey.Value.MainKey == key) ||
                (Plugin.FastTimeKey != null && Plugin.FastTimeKey.Value.MainKey == key);
        }

        private static bool NativeDebugToolsOwnsPauseKey()
        {
            try
            {
                if (!DebugTools.InstExists) return false;
                DebugTools native = DebugTools.Inst as DebugTools;
                return native == null || native.isActiveAndEnabled;
            }
            catch { return true; }
        }

        private static void RecordCollectionCore(PerformanceSubsystem subsystem, int resultCount, bool global)
        {
            if (!_active) return;
            int index = (int)subsystem;
            if (index < 0 || index >= SubsystemCount)
            {
                if (global) _unknownGlobalScans++;
                return;
            }
            long[] counts = global ? ScanCounts : SnapshotCounts;
            long[] sizes = global ? ScanSizes : SnapshotSizes;
            int[] knownSizeCounts = global ? ScanKnownSizeCounts : SnapshotKnownSizeCounts;
            int[] maximumSizes = global ? ScanMaximumSize : SnapshotMaximumSize;
            counts[index]++;
            if (resultCount >= 0)
            {
                sizes[index] += resultCount;
                knownSizeCounts[index]++;
                if (resultCount > maximumSizes[index]) maximumSizes[index] = resultCount;
            }
            _subsystemsInSampleInterval |= 1u << index;
        }

        internal static void SampleFrame(float unscaledDeltaTime)
        {
            bool requested = (Plugin.EnablePerformanceDiagnostics != null && Plugin.EnablePerformanceDiagnostics.Value) ||
                _runtimeCollectionRequested;
            if (!requested)
            {
                if (_active) Stop();
                _startFailed = false;
                return;
            }
            if (!_active)
            {
                if (_startFailed || !Start())
                {
                    _startFailed = true;
                    return;
                }
            }

            uint intervalSubsystems = _subsystemsInSampleInterval;
            _subsystemsInSampleInterval = 0u;
            if (unscaledDeltaTime > 0f && !float.IsNaN(unscaledDeltaTime) && !float.IsInfinity(unscaledDeltaTime))
            {
                _frameSamples[_frameWriteIndex] = unscaledDeltaTime;
                _frameWriteIndex = (_frameWriteIndex + 1) % _frameSamples.Length;
                if (_frameSampleCount < _frameSamples.Length) _frameSampleCount++;
                _frameIntervalCount++;
                _frameIntervalSeconds += unscaledDeltaTime;
                float frameMilliseconds = unscaledDeltaTime * 1000f;
                if (frameMilliseconds > _maximumFrameMilliseconds) _maximumFrameMilliseconds = frameMilliseconds;
                FrameSpikeThreshold crossed = FrameSpikeRules.Classify(frameMilliseconds);
                if (crossed != FrameSpikeThreshold.None) RecordSpike(crossed, intervalSubsystems);
            }

            float now = Time.unscaledTime;
            if (now >= _nextReport)
            {
                _nextReport = now + ReportIntervalSeconds;
                WriteReport();
            }
        }

        internal static void Reset()
        {
            if (_active) Stop();
            else ClearMetrics();
            _startFailed = false;
            _overlayVisible = false;
            _runtimeCollectionRequested = false;
            _reportedOwnShortcutConflict = false;
            _reportedNativePauseConflict = false;
            _overlayText = "Collecting the first 15-second sample…";
            _overlayBoxStyle = null;
            _overlayTextStyle = null;
        }

        private static bool Start()
        {
            try
            {
                _frameSamples = new float[FrameSampleCapacity];
                _frameSortBuffer = new float[FrameSampleCapacity];
                _durationSortBuffer = new long[SubsystemSampleCapacity];
                for (int i = 0; i < DurationSamples.Length; i++) DurationSamples[i] = new long[SubsystemSampleCapacity];
                _frameWriteIndex = 0;
                _frameSampleCount = 0;
                _maximumFrameMilliseconds = 0f;
                _nextReport = Time.unscaledTime + ReportIntervalSeconds;
                ClearMetrics();
                _allocationCounterAvailable = TryGetAllocatedBytes(out _allocatedAtLastReport);
                _active = true;
                StartNativeMarkerRecorders();
                return true;
            }
            catch (Exception ex)
            {
                _frameSamples = null;
                _frameSortBuffer = null;
                _durationSortBuffer = null;
                for (int i = 0; i < DurationSamples.Length; i++) DurationSamples[i] = null;
                Plugin.LogSource?.LogWarning("Performance diagnostics could not initialize: " + ex.GetType().Name);
                return false;
            }
        }

        private static void Stop()
        {
            _active = false;
            _startFailed = false;
            DisposeNativeMarkerRecorders();
            _frameSamples = null;
            _frameSortBuffer = null;
            _durationSortBuffer = null;
            for (int i = 0; i < DurationSamples.Length; i++) DurationSamples[i] = null;
            ClearMetrics();
        }

        private static void ClearMetrics()
        {
            _frameWriteIndex = 0;
            _frameSampleCount = 0;
            _frameIntervalCount = 0L;
            _frameIntervalSeconds = 0d;
            _maximumFrameMilliseconds = 0f;
            _unknownGlobalScans = 0L;
            _nonOverlappingTicks = 0L;
            _nonOverlappingCalls = 0L;
            _nonOverlappingManagedBytes = 0L;
            _subsystemsInSampleInterval = 0u;
            _allocationCounterAvailable = false;
            _profilerScopeStarts = 0L;
            _profilerTimestampReads = 0L;
            _profilerAllocationCounterReads = 0L;
            _profilerHookProbes = 0L;
            _scanCacheHits = 0L;
            _scanCacheMisses = 0L;
            _economicTransactions = 0L;
            _hudTextureRegenerations = 0L;
            _npcWalletsProcessed = 0L;
            _bakeryAssignments = 0L;
            _bakeryBeggarsEnRoute = 0;
            _bakeryReservations = 0;
            _currentNpcCount = -1;
            Array.Clear(Calls, 0, Calls.Length);
            Array.Clear(TotalTicks, 0, TotalTicks.Length);
            Array.Clear(PeakTicks, 0, PeakTicks.Length);
            Array.Clear(ManagedBytes, 0, ManagedBytes.Length);
            Array.Clear(DurationWriteIndex, 0, DurationWriteIndex.Length);
            Array.Clear(DurationSampleCount, 0, DurationSampleCount.Length);
            Array.Clear(SamplingCounters, 0, SamplingCounters.Length);
            Array.Clear(UnsampledHookCalls, 0, UnsampledHookCalls.Length);
            Array.Clear(ScanCounts, 0, ScanCounts.Length);
            Array.Clear(ScanSizes, 0, ScanSizes.Length);
            Array.Clear(ScanKnownSizeCounts, 0, ScanKnownSizeCounts.Length);
            Array.Clear(ScanMaximumSize, 0, ScanMaximumSize.Length);
            Array.Clear(SnapshotCounts, 0, SnapshotCounts.Length);
            Array.Clear(SnapshotSizes, 0, SnapshotSizes.Length);
            Array.Clear(SnapshotKnownSizeCounts, 0, SnapshotKnownSizeCounts.Length);
            Array.Clear(SnapshotMaximumSize, 0, SnapshotMaximumSize.Length);
            Array.Clear(_spikeCounts, 0, _spikeCounts.Length);
            Array.Clear(SpikeSubsystemCorrelation, 0, SpikeSubsystemCorrelation.Length);
            for (int i = 0; i < DurationSamples.Length; i++)
                if (DurationSamples[i] != null) Array.Clear(DurationSamples[i], 0, DurationSamples[i].Length);
            _gc0AtReportStart = GC.CollectionCount(0);
            _gc1AtReportStart = GC.CollectionCount(1);
            _gc2AtReportStart = GC.CollectionCount(2);
        }

        private static void Record(int subsystem, long exclusiveTicks, long exclusiveAllocated)
        {
            if (subsystem < 0 || subsystem >= SubsystemCount) return;
            Calls[subsystem]++;
            TotalTicks[subsystem] += exclusiveTicks;
            ManagedBytes[subsystem] += exclusiveAllocated;
            if (exclusiveTicks > PeakTicks[subsystem]) PeakTicks[subsystem] = exclusiveTicks;
            long[] samples = DurationSamples[subsystem];
            if (samples != null && samples.Length > 0)
            {
                samples[DurationWriteIndex[subsystem]] = exclusiveTicks;
                DurationWriteIndex[subsystem] = (DurationWriteIndex[subsystem] + 1) % samples.Length;
                if (DurationSampleCount[subsystem] < samples.Length) DurationSampleCount[subsystem]++;
            }
            _nonOverlappingTicks += exclusiveTicks;
            _nonOverlappingCalls++;
            _nonOverlappingManagedBytes += exclusiveAllocated;
            _subsystemsInSampleInterval |= 1u << subsystem;
        }

        private static void RecordSpike(FrameSpikeThreshold crossed, uint intervalSubsystems)
        {
            for (int band = 0; band < SpikeBandCount; band++)
            {
                if ((crossed & SpikeBands[band]) == 0) continue;
                _spikeCounts[band]++;
                for (int subsystem = 0; subsystem < SubsystemCount; subsystem++)
                    if ((intervalSubsystems & (1u << subsystem)) != 0)
                        SpikeSubsystemCorrelation[band, subsystem]++;
            }
        }

        private static void WriteReport()
        {
            try
            {
                int count = _frameSampleCount;
                for (int i = 0; i < count; i++)
                {
                    float sample = _frameSamples[(_frameWriteIndex - count + i + _frameSamples.Length) % _frameSamples.Length];
                    _frameSortBuffer[i] = sample;
                }
                Array.Sort(_frameSortBuffer, 0, count);

                var line = new StringBuilder(1600);
                line.Append("Better Kingdom performance (15s aggregate, frameN=")
                    .Append(count.ToString(CultureInfo.InvariantCulture)).Append("): FPS avg=")
                    .Append(_frameIntervalCount > 0 && _frameIntervalSeconds > 0d
                        ? (_frameIntervalCount / _frameIntervalSeconds).ToString("F1", CultureInfo.InvariantCulture) : "--")
                    .Append("; frametime ms avg/p50/p95/p99/max=")
                    .Append(_frameIntervalCount > 0
                        ? (_frameIntervalSeconds * 1000d / _frameIntervalCount).ToString("F2", CultureInfo.InvariantCulture) : "--").Append('/');
                if (count > 0)
                {
                    line.Append(PercentileMilliseconds(count, 0.50d).ToString("F2", CultureInfo.InvariantCulture)).Append('/')
                        .Append(PercentileMilliseconds(count, 0.95d).ToString("F2", CultureInfo.InvariantCulture)).Append('/')
                        .Append(PercentileMilliseconds(count, 0.99d).ToString("F2", CultureInfo.InvariantCulture)).Append('/')
                        .Append(_maximumFrameMilliseconds.ToString("F2", CultureInfo.InvariantCulture));
                }
                else line.Append("--/--/--/--");

                long managedHeapBytes = GC.GetTotalMemory(false);
                int gc0 = Math.Max(0, GC.CollectionCount(0) - _gc0AtReportStart);
                int gc1 = Math.Max(0, GC.CollectionCount(1) - _gc1AtReportStart);
                int gc2 = Math.Max(0, GC.CollectionCount(2) - _gc2AtReportStart);
                long cacheOperations = _scanCacheHits + _scanCacheMisses;
                double cacheHitRate = cacheOperations == 0 ? 0d : (double)_scanCacheHits / cacheOperations;
                line.Append("; managed-heap-bytes=").Append(managedHeapBytes.ToString(CultureInfo.InvariantCulture))
                    .Append("; GC collections since previous report(0/1/2)=")
                    .Append(gc0.ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(gc1.ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(gc2.ToString(CultureInfo.InvariantCulture));
                line.Append("; frame-scan-cache hits/misses/rate=")
                    .Append(_scanCacheHits.ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(_scanCacheMisses.ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(cacheHitRate.ToString("P1", CultureInfo.InvariantCulture));
                line.Append("; NPCs=").Append(_currentNpcCount < 0 ? "unavailable" : _currentNpcCount.ToString(CultureInfo.InvariantCulture))
                    .Append("; confirmed economic transactions=").Append(_economicTransactions.ToString(CultureInfo.InvariantCulture))
                    .Append("; HUD texture regenerations=").Append(_hudTextureRegenerations.ToString(CultureInfo.InvariantCulture))
                    .Append("; NPC wallets processed=").Append(_npcWalletsProcessed.ToString(CultureInfo.InvariantCulture))
                    .Append("; Bakery assignments=").Append(_bakeryAssignments.ToString(CultureInfo.InvariantCulture))
                    .Append("; Bakery en-route/reservations=").Append(_bakeryBeggarsEnRoute.ToString(CultureInfo.InvariantCulture))
                    .Append('/').Append(_bakeryReservations.ToString(CultureInfo.InvariantCulture));
                AppendSessionContext(line);
                line.Append("; FastTime=").Append(FastTimeController.MultiplierLabel)
                    .Append("; Unity timeScale=").Append(Time.timeScale.ToString("F2", CultureInfo.InvariantCulture));
                AppendNativeMarkerSummary(line);

                line.Append("; spikes >33/50/100/250ms=")
                    .Append(_spikeCounts[0].ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(_spikeCounts[1].ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(_spikeCounts[2].ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(_spikeCounts[3].ToString(CultureInfo.InvariantCulture));
                for (int band = 0; band < SpikeBandCount; band++)
                {
                    line.Append("; near ").Append(SpikeBandNames[band]).Append('=');
                    AppendCorrelatedSubsystems(line, band);
                }

                line.Append("; instrumented non-overlapping total-ms=")
                    .Append(ToMilliseconds(_nonOverlappingTicks).ToString("F2", CultureInfo.InvariantCulture))
                    .Append(" calls=").Append(_nonOverlappingCalls.ToString(CultureInfo.InvariantCulture))
                    .Append(" managed-bytes=").Append(_nonOverlappingManagedBytes.ToString(CultureInfo.InvariantCulture));
                if (_allocationCounterAvailable)
                {
                    if (TryGetAllocatedBytes(out long allocated))
                    {
                        line.Append("; main-thread managed bytes=")
                            .Append(Math.Max(0L, allocated - _allocatedAtLastReport).ToString(CultureInfo.InvariantCulture));
                        _allocatedAtLastReport = allocated;
                    }
                    else
                    {
                        _allocationCounterAvailable = false;
                        line.Append("; main-thread managed bytes=unavailable");
                    }
                }
                else line.Append("; main-thread managed bytes=unavailable");
                line.Append("; profiler-overhead scopes=").Append(_profilerScopeStarts.ToString(CultureInfo.InvariantCulture))
                    .Append(" timestamp-reads=").Append(_profilerTimestampReads.ToString(CultureInfo.InvariantCulture))
                    .Append(" allocation-counter-reads=").Append(_profilerAllocationCounterReads.ToString(CultureInfo.InvariantCulture))
                    .Append(" sampled-hook-probes=").Append(_profilerHookProbes.ToString(CultureInfo.InvariantCulture))
                    .Append(" (counts only; compare enabled/disabled runs for measured overhead)");
                line.Append("; unclassified global scans=").Append(_unknownGlobalScans.ToString(CultureInfo.InvariantCulture));

                for (int i = 0; i < Calls.Length; i++)
                {
                    if (Calls[i] == 0 && ScanCounts[i] == 0 && SnapshotCounts[i] == 0) continue;
                    if (Calls[i] > 0) AppendSubsystemMetrics(line, i);
                    if (ScanCounts[i] > 0) AppendScanMetrics(line, i);
                    if (SnapshotCounts[i] > 0) AppendSnapshotMetrics(line, i);
                }

                _overlayText = BuildOverlayText(count, managedHeapBytes, gc0, gc1, gc2,
                    cacheHitRate, cacheOperations, Time.timeScale);
                Plugin.LogSource?.LogInfo(line.ToString());
                bool allocationCounterWasAvailable = _allocationCounterAvailable;
                ClearMetrics();
                _allocationCounterAvailable = allocationCounterWasAvailable && TryGetAllocatedBytes(out _allocatedAtLastReport);
            }
            catch (Exception ex)
            { Plugin.LogSource?.LogWarning("Performance diagnostic sample was skipped: " + ex.GetType().Name); }
        }

        private static void StartNativeMarkerRecorders()
        {
            DisposeNativeMarkerRecorders();
            try
            {
                NativeMarkerHandles.Clear();
                ProfilerRecorderHandle.GetAvailable(NativeMarkerHandles);
                // Discover markers from this running Unity player. We select only numeric
                // time, byte, or count samples in engine categories relevant to the stutter
                // investigation; no version-specific marker names are assumed.
                for (int i = 0; i < NativeMarkerHandles.Count && NativeMarkerSamples.Count < MaximumNativeMarkerRecorders; i++)
                {
                    ProfilerRecorderHandle handle = NativeMarkerHandles[i];
                    if (!handle.Valid) continue;
                    ProfilerRecorderDescription description = ProfilerRecorderHandle.GetDescription(handle);
                    string category = description.Category.Name ?? string.Empty;
                    if (!IsRelevantNativeProfilerCategory(category) || !IsNumericProfilerType(description.DataType) ||
                        (description.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds &&
                         description.UnitType != ProfilerMarkerDataUnit.Bytes &&
                         description.UnitType != ProfilerMarkerDataUnit.Count)) continue;

                    ProfilerRecorder recorder = new ProfilerRecorder(handle,
                        NativeMarkerRecorderCapacity, ProfilerRecorderOptions.Default);
                    if (!recorder.Valid)
                    {
                        recorder.Dispose();
                        continue;
                    }
                    NativeMarkerSamples.Add(new NativeMarkerSample
                    {
                        Recorder = recorder,
                        Category = category,
                        Name = description.Name ?? "(unnamed)",
                        Unit = description.UnitType
                    });
                }
                if (NativeMarkerSamples.Count == 0)
                    Plugin.LogSource?.LogInfo("Optional Unity profiler found no compatible native markers in relevant engine categories; managed frame and subsystem sampling remains active.");
                else
                    Plugin.LogSource?.LogInfo("Optional Unity profiler dynamically enabled " + NativeMarkerSamples.Count.ToString(CultureInfo.InvariantCulture) +
                        " available native marker recorders; names and categories are emitted in each aggregate.");
            }
            catch (Exception ex)
            {
                DisposeNativeMarkerRecorders();
                Plugin.LogSource?.LogWarning("Optional Unity ProfilerRecorder marker discovery was unavailable: " + ex.GetType().Name + ": " + ex.Message +
                    "; managed frame and subsystem sampling remains active.");
            }
        }

        private static bool IsRelevantNativeProfilerCategory(string category)
        {
            return string.Equals(category, "Scripts", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "Physics", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "Physics 2D", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "Physics2D", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "Memory", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "Loading", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "File I/O", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "Render", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(category, "Internal", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsNumericProfilerType(ProfilerMarkerDataType type)
        {
            return type == ProfilerMarkerDataType.Int32 || type == ProfilerMarkerDataType.UInt32 ||
                type == ProfilerMarkerDataType.Int64 || type == ProfilerMarkerDataType.UInt64 ||
                type == ProfilerMarkerDataType.Float || type == ProfilerMarkerDataType.Double;
        }

        private static void AppendNativeMarkerSummary(StringBuilder line)
        {
            line.Append("; dynamically discovered native markers=");
            if (NativeMarkerSamples.Count == 0)
            {
                line.Append("none");
                return;
            }
            for (int markerIndex = 0; markerIndex < NativeMarkerSamples.Count; markerIndex++)
            {
                NativeMarkerSample marker = NativeMarkerSamples[markerIndex];
                if (markerIndex > 0) line.Append('|');
                line.Append(marker.Category).Append('/').Append(marker.Name).Append('[').Append(marker.Unit).Append("]=");
                int count;
                try { count = Math.Min(marker.Recorder.Count, NativeMarkerRecorderCapacity); }
                catch { count = 0; }
                if (count <= 0)
                {
                    line.Append("no-samples");
                    continue;
                }
                for (int i = 0; i < count; i++)
                {
                    try { NativeMarkerSortBuffer[i] = marker.Recorder.GetSample(i).Value; }
                    catch { NativeMarkerSortBuffer[i] = 0L; }
                }
                Array.Sort(NativeMarkerSortBuffer, 0, count);
                long p95 = NativeMarkerSortBuffer[Math.Max(0, (int)Math.Ceiling(count * 0.95d) - 1)];
                long last;
                try { last = marker.Recorder.LastValue; }
                catch { last = 0L; }
                if (marker.Unit == ProfilerMarkerDataUnit.TimeNanoseconds)
                    line.Append("p95ms=").Append((p95 / 1000000d).ToString("F3", CultureInfo.InvariantCulture))
                        .Append(",lastms=").Append((last / 1000000d).ToString("F3", CultureInfo.InvariantCulture));
                else
                    line.Append("p95=").Append(p95.ToString(CultureInfo.InvariantCulture))
                        .Append(",last=").Append(last.ToString(CultureInfo.InvariantCulture));
                line.Append(",samples=").Append(count.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static void DisposeNativeMarkerRecorders()
        {
            for (int i = 0; i < NativeMarkerSamples.Count; i++)
            {
                try { NativeMarkerSamples[i].Recorder.Dispose(); }
                catch { }
            }
            NativeMarkerSamples.Clear();
            NativeMarkerHandles.Clear();
        }

        private static void AppendSessionContext(StringBuilder line)
        {
            try
            {
                if (!Managers.InstExists)
                {
                    line.Append("; session island=unavailable; player-coins=unavailable");
                    return;
                }

                Managers managers = Managers.Inst;
                Game game = managers == null ? null : managers.game;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                line.Append("; session island=")
                    .Append(game == null ? "unavailable" : game.currentLand.ToString(CultureInfo.InvariantCulture))
                    .Append("; player-coins p1=").Append(ReadPlayerCoins(kingdom == null ? null : kingdom.playerOne))
                    .Append(" p2=").Append(ReadPlayerCoins(kingdom == null ? null : kingdom.playerTwo));
            }
            catch
            {
                line.Append("; session island=unavailable; player-coins=unavailable");
            }
        }

        private static string ReadPlayerCoins(Player player)
        {
            try
            {
                if (player == null) return "none";
                Wallet wallet = player.wallet;
                return wallet == null ? "none" : wallet.Coins.ToString(CultureInfo.InvariantCulture);
            }
            catch { return "unavailable"; }
        }

        private static string BuildOverlayText(int frameSampleCount, long managedHeapBytes,
            int gc0, int gc1, int gc2, double cacheHitRate, long cacheOperations, float unityTimeScale)
        {
            var text = new StringBuilder(512);
            text.Append("15 s sample · FPS ")
                .Append(_frameIntervalSeconds > 0d ? (_frameIntervalCount / _frameIntervalSeconds).ToString("F1", CultureInfo.InvariantCulture) : "--")
                .Append(" · frame ms avg/P50/P95/P99 ");
            if (frameSampleCount > 0)
                text.Append((_frameIntervalCount > 0 ? _frameIntervalSeconds * 1000d / _frameIntervalCount : 0d).ToString("F2", CultureInfo.InvariantCulture))
                    .Append('/').Append(PercentileMilliseconds(frameSampleCount, 0.50d).ToString("F2", CultureInfo.InvariantCulture))
                    .Append('/').Append(PercentileMilliseconds(frameSampleCount, 0.95d).ToString("F2", CultureInfo.InvariantCulture))
                    .Append('/').Append(PercentileMilliseconds(frameSampleCount, 0.99d).ToString("F2", CultureInfo.InvariantCulture));
            else text.Append("--/--/--/--");

            text.Append("\nManaged heap ").Append((managedHeapBytes / (1024d * 1024d)).ToString("F1", CultureInfo.InvariantCulture))
                .Append(" MiB · GC Δ ").Append(gc0).Append('/').Append(gc1).Append('/').Append(gc2);
            text.Append("\nScene scans ").Append((_scanCacheMisses / ReportIntervalSeconds).ToString("F2", CultureInfo.InvariantCulture))
                .Append("/s · frame-cache hit ").Append(cacheOperations == 0 ? "--" : cacheHitRate.ToString("P0", CultureInfo.InvariantCulture));
            text.Append("\nNPCs ").Append(_currentNpcCount < 0 ? "--" : _currentNpcCount.ToString(CultureInfo.InvariantCulture))
                .Append(" · transactions ").Append(_economicTransactions.ToString(CultureInfo.InvariantCulture))
                .Append(" · wallets ").Append(_npcWalletsProcessed.ToString(CultureInfo.InvariantCulture))
                .Append(" · HUD textures ").Append(_hudTextureRegenerations.ToString(CultureInfo.InvariantCulture))
                .Append(" · Bakery assign/en-route/reserved ").Append(_bakeryAssignments.ToString(CultureInfo.InvariantCulture))
                .Append('/').Append(_bakeryBeggarsEnRoute.ToString(CultureInfo.InvariantCulture))
                .Append('/').Append(_bakeryReservations.ToString(CultureInfo.InvariantCulture));
            text.Append("\nBetter Kingdom measured CPU ").Append(ToMilliseconds(_nonOverlappingTicks).ToString("F2", CultureInfo.InvariantCulture))
                .Append(" ms · native frame remainder is not assigned");
            text.Append("\nSimulation · Fast Time ").Append(FastTimeController.MultiplierLabel)
                .Append(" · Unity timeScale ").Append(unityTimeScale.ToString("F2", CultureInfo.InvariantCulture));

            int first = -1, second = -1;
            for (int i = 0; i < Calls.Length; i++)
            {
                if (Calls[i] == 0) continue;
                if (first < 0 || TotalTicks[i] > TotalTicks[first]) { second = first; first = i; }
                else if (second < 0 || TotalTicks[i] > TotalTicks[second]) second = i;
            }
            if (first >= 0)
            {
                text.Append("\nTop module ").Append(SubsystemNames[first]).Append(' ')
                    .Append(ToMilliseconds(TotalTicks[first]).ToString("F2", CultureInfo.InvariantCulture)).Append(" ms");
                if (second >= 0)
                    text.Append(" · ").Append(SubsystemNames[second]).Append(' ')
                        .Append(ToMilliseconds(TotalTicks[second]).ToString("F2", CultureInfo.InvariantCulture)).Append(" ms");
            }
            return text.ToString();
        }

        private static void AppendSubsystemMetrics(StringBuilder line, int index)
        {
            double totalMs = ToMilliseconds(TotalTicks[index]);
            double averageMs = Calls[index] == 0 ? 0d : totalMs / Calls[index];
            double maxMs = ToMilliseconds(PeakTicks[index]);
            int sampleCount = DurationSampleCount[index];
            line.Append("; ").Append(SubsystemNames[index]).Append(" calls/total/avg/p50/p95/p99/max-ms=")
                .Append(Calls[index].ToString(CultureInfo.InvariantCulture)).Append('/')
                .Append(totalMs.ToString("F2", CultureInfo.InvariantCulture)).Append('/')
                .Append(averageMs.ToString("F4", CultureInfo.InvariantCulture)).Append('/');
            if (sampleCount > 0)
            {
                long[] samples = DurationSamples[index];
                Array.Copy(samples, _durationSortBuffer, sampleCount);
                Array.Sort(_durationSortBuffer, 0, sampleCount);
                line.Append(DurationPercentileMilliseconds(sampleCount, 0.50d).ToString("F4", CultureInfo.InvariantCulture)).Append('/')
                    .Append(DurationPercentileMilliseconds(sampleCount, 0.95d).ToString("F4", CultureInfo.InvariantCulture)).Append('/')
                    .Append(DurationPercentileMilliseconds(sampleCount, 0.99d).ToString("F4", CultureInfo.InvariantCulture)).Append('/')
                    .Append(maxMs.ToString("F4", CultureInfo.InvariantCulture)).Append(" sampleN=")
                    .Append(sampleCount.ToString(CultureInfo.InvariantCulture));
            }
            else line.Append("--/--/--/").Append(maxMs.ToString("F4", CultureInfo.InvariantCulture)).Append(" sampleN=0");

            line.Append(" managed-bytes-total/avg=");
            if (_allocationCounterAvailable)
            {
                line.Append(ManagedBytes[index].ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append((Calls[index] == 0 ? 0d : (double)ManagedBytes[index] / Calls[index]).ToString("F1", CultureInfo.InvariantCulture));
            }
            else line.Append("unavailable");
            if (UnsampledHookCalls[index] > 0)
            {
                long hookCalls = Calls[index] + UnsampledHookCalls[index];
                line.Append("; sampled-hook-calls=").Append(Calls[index].ToString(CultureInfo.InvariantCulture))
                    .Append('/').Append(hookCalls.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static void AppendScanMetrics(StringBuilder line, int index)
        {
            line.Append("; scans ").Append(SubsystemNames[index]).Append(" count/s/avgItems/maxItems=")
                .Append(ScanCounts[index].ToString(CultureInfo.InvariantCulture)).Append('/')
                .Append((ScanCounts[index] / ReportIntervalSeconds).ToString("F2", CultureInfo.InvariantCulture)).Append('/');
            int known = ScanKnownSizeCounts[index];
            if (known > 0)
                line.Append(((double)ScanSizes[index] / known).ToString("F1", CultureInfo.InvariantCulture)).Append('/')
                    .Append(ScanMaximumSize[index].ToString(CultureInfo.InvariantCulture));
            else line.Append("na/na");
        }

        private static void AppendSnapshotMetrics(StringBuilder line, int index)
        {
            line.Append("; snapshots ").Append(SubsystemNames[index]).Append(" count/s/avgItems/maxItems=")
                .Append(SnapshotCounts[index].ToString(CultureInfo.InvariantCulture)).Append('/')
                .Append((SnapshotCounts[index] / ReportIntervalSeconds).ToString("F2", CultureInfo.InvariantCulture)).Append('/');
            int known = SnapshotKnownSizeCounts[index];
            if (known > 0)
                line.Append(((double)SnapshotSizes[index] / known).ToString("F1", CultureInfo.InvariantCulture)).Append('/')
                    .Append(SnapshotMaximumSize[index].ToString(CultureInfo.InvariantCulture));
            else line.Append("na/na");
        }

        private static void AppendCorrelatedSubsystems(StringBuilder line, int band)
        {
            bool any = false;
            for (int i = 0; i < SubsystemCount; i++)
            {
                long count = SpikeSubsystemCorrelation[band, i];
                if (count <= 0) continue;
                if (any) line.Append(',');
                line.Append(SubsystemNames[i]).Append(':').Append(count.ToString(CultureInfo.InvariantCulture));
                any = true;
            }
            if (!any) line.Append("none");
        }

        private static double PercentileMilliseconds(int count, double percentile)
        {
            int index = PercentileIndex(count, percentile);
            return _frameSortBuffer[index] * 1000d;
        }

        private static double DurationPercentileMilliseconds(int count, double percentile)
        {
            int index = PercentileIndex(count, percentile);
            return _durationSortBuffer[index] * 1000d / Stopwatch.Frequency;
        }

        private static int PercentileIndex(int count, double percentile)
        {
            int index = (int)Math.Ceiling(count * percentile) - 1;
            if (index < 0) return 0;
            return index >= count ? count - 1 : index;
        }

        private static double ToMilliseconds(long ticks)
        { return ticks * 1000d / Stopwatch.Frequency; }

        private static bool TryGetAllocatedBytes(out long value)
        {
            try { value = GC.GetAllocatedBytesForCurrentThread(); return true; }
            catch { value = 0L; return false; }
        }
    }
}

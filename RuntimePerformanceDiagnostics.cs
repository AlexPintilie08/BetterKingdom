using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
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
        Count
    }

    internal static class RuntimePerformanceDiagnostics
    {
        private const float ReportIntervalSeconds = 15f;
        private const int FrameSampleCapacity = 16384;
        private const int SubsystemSampleCapacity = 512;
        private const int MaximumScopeDepth = 64;
        private const int SpikeBandCount = 4;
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
            "ArcherWallTarget", "ArcherMoverHooks", "ArcherShouldGoToWall", "ArcherShouldShoot"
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
        private static uint _subsystemsInSampleInterval;
        private static float _nextReport;
        private static long _allocatedAtLastReport;
        private static bool _allocationCounterAvailable;
        private static bool _active;
        private static bool _startFailed;
        [ThreadStatic] private static ScopeStack _scopeStack;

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
            bool requested = Plugin.EnablePerformanceDiagnostics != null && Plugin.EnablePerformanceDiagnostics.Value;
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

                Plugin.LogSource?.LogInfo(line.ToString());
                bool allocationCounterWasAvailable = _allocationCounterAvailable;
                ClearMetrics();
                _allocationCounterAvailable = allocationCounterWasAvailable && TryGetAllocatedBytes(out _allocatedAtLastReport);
            }
            catch (Exception ex)
            { Plugin.LogSource?.LogWarning("Performance diagnostic sample was skipped: " + ex.GetType().Name); }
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

// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    internal sealed record OptionalWorkMeasurement(int Units, int ResolverCalls, int GatheringMisses, int GatheringHits,
        int NumericalMisses, int NumericalHits, int ProcurementMisses,
        int Candidates, int Started, int Completed, int Improved, int CacheHits, double Milliseconds, long AllocatedBytes,
        string? StopReason, int Deferred, int Interrupted, int LevelWins, int LevelLosses,
        int LevelEarlyRejections, int LevelInterruptions);

    internal sealed class OptionalSearchLimit(int resolverLimit = 320)
    {
        private const int HardUnits = 6144;
        private const long MiB = 1024 * 1024;
        private const double FollowUpMilliseconds = 200;
        private const double ReservedMilliseconds = 500;
        private const long HardBytes = 48 * MiB;
        private bool _adaptive;
        private bool _boundedByWork;
        private CancellationToken _token;
        private long _started;
        private long _allocated;
        private double _elapsedMs;
        private long _bytes;
        private int _nextSafetyCheck;
        private int _ownedStarts;
        private int _procurementStarts;
        private int _procurementCompleted;
        private int _candidateStart;
        private int _lastProcurementUnits;
        private double _candidateMs;
        private double _procurementMs;
        private long _candidateBytes;
        private long _procurementBytes;
        private bool _procurement;
        private bool _evaluating;
        private string? _stopReason;

        internal static OptionalSearchLimit Adaptive(CancellationToken token) =>
            new(768) { _adaptive = true, _token = token };

        internal static OptionalSearchLimit BoundedByWork(CancellationToken token) =>
            new(768) { _boundedByWork = true, _token = token };

        internal int Units { get; private set; }
        internal int Candidates { get; set; }
        internal int ResolverCalls { get; private set; }
        internal int CacheHits { get; set; }
        private int GatheringMisses { get; set; }
        internal int GatheringHits { get; set; }
        private int NumericalMisses { get; set; }
        internal int NumericalHits { get; set; }
        private int ProcurementMisses { get; set; }
        private int Completed { get; set; }
        private int Improved { get; set; }
        private int Deferred { get; set; }
        private int Interrupted { get; set; }
        private int LevelWins { get; set; }
        private int LevelLosses { get; set; }
        private int LevelEarlyRejections { get; set; }
        private int LevelInterruptions { get; set; }
        internal bool HasLevelComparisons => LevelWins + LevelLosses + LevelEarlyRejections + LevelInterruptions > 0;
        internal bool IsExhausted => _stopReason is not null || ResolverCalls >= resolverLimit;
        private double ElapsedMs => _elapsedMs + (_started == 0 ? 0 : Stopwatch.GetElapsedTime(_started).TotalMilliseconds);
        private long Bytes => _bytes + (_started == 0 ? 0 : GC.GetAllocatedBytesForCurrentThread() - _allocated);
        private bool SoftLimit => Units >= 480 || ElapsedMs >= 50 || Bytes >= 12 * MiB;
        internal bool CanProbeProcurement => !_adaptive || !SoftLimit || _procurementCompleted == 0 && _procurementStarts < 3;

        internal void Resume()
        {
            _allocated = GC.GetAllocatedBytesForCurrentThread();
            _started = Stopwatch.GetTimestamp();
        }

        internal void Pause()
        {
            if (_started == 0)
                return;
            _elapsedMs = ElapsedMs;
            _bytes = Bytes;
            _started = 0;
        }

        internal bool TryBeginCandidate(bool procurement, double optimisticSaving)
        {
            CheckSafety();
            if (_adaptive && SoftLimit)
            {
                var reserve = procurement
                    ? _procurementCompleted == 0 && _procurementStarts < 3
                    : _ownedStarts == 0;
                var fits = _lastProcurementUnits > 0 && Units + _lastProcurementUnits <= HardUnits &&
                    ElapsedMs + _procurementMs < FollowUpMilliseconds && Bytes + _procurementBytes < HardBytes;
                if (!reserve && !(procurement && _procurementStarts < 3 && fits && optimisticSaving >= .01))
                {
                    Deferred++;
                    return false;
                }
            }
            if (procurement) _procurementStarts++; else _ownedStarts++;
            _candidateStart = Units;
            _candidateMs = ElapsedMs;
            _candidateBytes = Bytes;
            _procurement = procurement;
            _evaluating = true;
            return true;
        }

        internal void EndCandidate(bool comparable, bool improved)
        {
            if (!_evaluating)
                return;
            _evaluating = false;
            if (_procurement)
            {
                _lastProcurementUnits = Math.Max(_lastProcurementUnits, Units - _candidateStart);
                _procurementMs = Math.Max(_procurementMs, ElapsedMs - _candidateMs);
                _procurementBytes = Math.Max(_procurementBytes, Bytes - _candidateBytes);
                if (comparable) _procurementCompleted++;
            }
            if (comparable) Completed++;
            if (improved) Improved++;
        }

        // Progression dispositions are telemetry only. Admission and reserved follow-up still
        // use the existing work counters, so measuring a completed loss cannot change ordering.
        internal void RecordLevelComparison(bool completed, bool improved)
        {
            if (improved) LevelWins++;
            else if (completed) LevelLosses++;
            else LevelEarlyRejections++;
        }

        internal void RecordLevelInterruption() => LevelInterruptions++;

        internal void Visit()
        {
            if (ResolverCalls >= resolverLimit)
                Stop("resolver-limit");
            ResolverCalls++;
            Charge(1);
        }

        internal void GatheringMiss()
        {
            GatheringMisses++;
            Charge(2);
        }

        internal void NumericalMiss(int size)
        {
            NumericalMisses++;
            Charge(1 + Math.Min(15, (int)Math.Sqrt(size) / 32));
        }

        internal void CacheMiss()
        {
            ProcurementMisses++;
            Charge(1);
        }

        private void Charge(int units)
        {
            Units += units;
            if (Units >= _nextSafetyCheck)
                CheckSafety();
        }

        private void CheckSafety()
        {
            _token.ThrowIfCancellationRequested();
            _nextSafetyCheck = Units + 8;
            if ((_adaptive || _boundedByWork) && Units >= HardUnits) Stop("weighted-work-limit");
            if (!_adaptive)
                return;
            if (Bytes >= HardBytes) Stop("allocation-limit");
            // Allow the first reserved extension to survive cold numerical/JIT setup.
            // Speculative follow-up never inherits that grace period.
            var timeLimit = _procurementStarts == 0 || _evaluating && _procurement && _procurementStarts == 1
                ? ReservedMilliseconds : FollowUpMilliseconds;
            if (ElapsedMs >= timeLimit) Stop("elapsed-limit");
        }

        private void Stop(string reason)
        {
            _stopReason = reason;
            if (_evaluating)
            {
                Interrupted++;
                _evaluating = false;
            }
            throw new Exhausted();
        }

        internal OptionalWorkMeasurement Measurement() => new(Units, ResolverCalls, GatheringMisses, GatheringHits,
            NumericalMisses, NumericalHits, ProcurementMisses,
            Candidates, _ownedStarts + _procurementStarts, Completed, Improved, CacheHits, ElapsedMs, Bytes, _stopReason,
            Deferred, Interrupted, LevelWins, LevelLosses, LevelEarlyRejections, LevelInterruptions);

        internal sealed class Exhausted : Exception;
    }
}

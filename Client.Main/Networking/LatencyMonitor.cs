#nullable enable
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace Client.Main.Networking
{
    /// <summary>
    /// Measures the real game round-trip time (client → OpenMU → client) from request/echo pairs
    /// that already exist in the MU protocol, so it works even though the server blocks ICMP ping:
    ///  • walk request  → the server's echo of our own ObjectWalked (0xD4)
    ///  • hit request   → the damage packet (0x11) for the attacked target
    /// The displayed value is an exponentially smoothed average, like the original client's ping.
    /// </summary>
    public static class LatencyMonitor
    {
        private const long MaxPendingAgeMs = 3000;
        private const double Smoothing = 0.3;

        private static readonly ConcurrentQueue<long> _pendingWalks = new();
        private static readonly ConcurrentDictionary<ushort, long> _pendingHits = new();
        private static double _smoothedMs = -1d;
        private static long _lastSampleTickMs;
        private static readonly object _lock = new();

        /// <summary>Smoothed round-trip time in ms, or null if no sample in the last 30 s.</summary>
        public static int? CurrentMs
        {
            get
            {
                lock (_lock)
                {
                    if (_smoothedMs < 0d || Environment.TickCount64 - _lastSampleTickMs > 30000)
                        return null;
                    return (int)Math.Round(_smoothedMs);
                }
            }
        }

        public static void Reset()
        {
            while (_pendingWalks.TryDequeue(out _)) { }
            _pendingHits.Clear();
            lock (_lock)
            {
                _smoothedMs = -1d;
                _lastSampleTickMs = 0;
            }
        }

        public static void NoteWalkSent()
        {
            _pendingWalks.Enqueue(Environment.TickCount64);
            while (_pendingWalks.Count > 8 && _pendingWalks.TryDequeue(out _)) { }
        }

        public static void NoteOwnWalkEcho()
        {
            long now = Environment.TickCount64;
            while (_pendingWalks.TryDequeue(out long sent))
            {
                long rtt = now - sent;
                if (rtt <= MaxPendingAgeMs)
                {
                    AddSample(rtt);
                    return;
                }
            }
        }

        public static void NoteHitSent(ushort targetId)
        {
            if (targetId == 0)
                return;
            _pendingHits[targetId] = Environment.TickCount64;
        }

        public static void NoteHitReceived(ushort targetId)
        {
            if (!_pendingHits.TryRemove(targetId, out long sent))
                return;
            long rtt = Environment.TickCount64 - sent;
            if (rtt <= MaxPendingAgeMs)
                AddSample(rtt);
        }

        private static void AddSample(long rttMs)
        {
            double value = Math.Clamp(rttMs, 1, MaxPendingAgeMs);
            lock (_lock)
            {
                _smoothedMs = _smoothedMs < 0d ? value : _smoothedMs + (value - _smoothedMs) * Smoothing;
                _lastSampleTickMs = Environment.TickCount64;
            }
        }
    }
}

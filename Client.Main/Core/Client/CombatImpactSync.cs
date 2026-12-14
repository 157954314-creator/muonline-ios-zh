#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Client.Main.Core.Client
{
    /// <summary>
    /// Synchronizes server-authoritative hit/death packets with local weapon swing and projectile
    /// travel times so ranged spells never kill monsters before the visual reaches them, while
    /// also providing a server-safe attack cadence guard (matching OpenMU SpeedHackDetectPlugIn).
    /// </summary>
    internal static class CombatImpactSync
    {
        private readonly struct PendingVisualEvent
        {
            public double ExecuteAtMs { get; init; }
            public long Sequence { get; init; }
            public Action Callback { get; init; }
        }

        private readonly struct TargetImpactEntry
        {
            public double ImpactAtMs { get; init; }
            public double ExpiresAtMs { get; init; }
            public ushort SkillId { get; init; }
            public bool IsRanged { get; init; }
        }

        private readonly struct AreaCastEntry
        {
            public Vector2 CasterTile { get; init; }
            public double CastAtMs { get; init; }
            public ushort SkillId { get; init; }
            public bool IsRanged { get; init; }
            public double WindupMs { get; init; }
        }

        /// <summary>Upper bound for delaying server hit/death visuals behind local animations.</summary>
        private const double MaxVisualDelayMs = 950d;

        private static bool _castWindupPending;
        private static ushort _pendingWindupTargetId;
        private static double _appliedCastWindupMs;
        private static readonly Dictionary<ushort, TargetImpactEntry> _targetImpacts = new(32);
        private static readonly List<PendingVisualEvent> _pendingEvents = new(64);
        private static readonly List<ushort> _staleTargetIds = new(16);
        private static AreaCastEntry _lastAreaCast;
        private static bool _hasLastAreaCast;
        private static long _sequenceCounter;
        private static double _lastLocalDispatchMs = -10000d;

        /// <summary>
        /// Clears all tracked attacks and queued visual callbacks (e.g. on map change or disconnect).
        /// </summary>
        public static void Clear()
        {
            _targetImpacts.Clear();
            _pendingEvents.Clear();
            _staleTargetIds.Clear();
            _hasLastAreaCast = false;
            _lastLocalDispatchMs = -10000d;
        }

        /// <summary>
        /// Server-safe minimum interval between consecutive local attacks/skills.
        /// Mirrors OpenMU SpeedHackDetectConfiguration (floor 60ms) without artificially capping high-agility animation cadence.
        /// </summary>
        public static double GetSafeMinAttackIntervalMs(ushort effectiveSpeed)
        {
            return Math.Max(70d, 380d - effectiveSpeed * 1.15d);
        }

        public static bool CanDispatchLocalAttack(double nowMs, ushort effectiveSpeed)
        {
            return nowMs - _lastLocalDispatchMs >= GetSafeMinAttackIntervalMs(effectiveSpeed);
        }

        public static void NoteLocalDispatch(double nowMs)
        {
            _lastLocalDispatchMs = nowMs;
        }

        /// <summary>
        /// Records a local hero basic attack (melee swing or bow/crossbow arrow).
        /// <paramref name="windupMs"/> is the time from swing start until the weapon contact / arrow release frame.
        /// </summary>
        public static void RecordLocalBasicAttack(
            Vector2 heroTile,
            ushort targetId,
            Vector2 targetTile,
            bool isArrow,
            double nowMs,
            double windupMs = 0d)
        {
            _lastLocalDispatchMs = nowMs;
            _castWindupPending = false;
            _appliedCastWindupMs = 0d;
            if (targetId == 0)
                return;

            float dist = Vector2.Distance(heroTile, targetTile);
            double contactMs = Math.Clamp(windupMs, 75d, MaxVisualDelayMs);
            double travelMs = isArrow
                ? contactMs + Math.Clamp(40d + dist * 22d, 60d, 200d)
                : contactMs; // melee weapon contact frame

            _targetImpacts[targetId] = new TargetImpactEntry
            {
                ImpactAtMs = nowMs + travelMs,
                ExpiresAtMs = nowMs + travelMs + 450d,
                SkillId = 0,
                IsRanged = isArrow
            };
        }

        /// <summary>
        /// Shifts (or refines) the impact time of the skill cast recorded just before by the caster's own
        /// animation wind-up (frames until the strike/spell is released).
        /// </summary>
        public static void ApplyLocalCastWindup(double windupMs)
        {
            if (!_castWindupPending)
                return;

            double clamped = Math.Max(0d, windupMs);
            double delta = clamped - _appliedCastWindupMs;
            if (Math.Abs(delta) < 0.001d)
                return;

            _appliedCastWindupMs = clamped;

            if (_pendingWindupTargetId != 0 && _targetImpacts.TryGetValue(_pendingWindupTargetId, out var entry))
            {
                _targetImpacts[_pendingWindupTargetId] = new TargetImpactEntry
                {
                    ImpactAtMs = entry.ImpactAtMs + delta,
                    ExpiresAtMs = entry.ExpiresAtMs + delta,
                    SkillId = entry.SkillId,
                    IsRanged = entry.IsRanged
                };
            }

            if (_hasLastAreaCast)
            {
                _lastAreaCast = new AreaCastEntry
                {
                    CasterTile = _lastAreaCast.CasterTile,
                    CastAtMs = _lastAreaCast.CastAtMs,
                    SkillId = _lastAreaCast.SkillId,
                    IsRanged = _lastAreaCast.IsRanged,
                    WindupMs = clamped
                };
            }
        }

        internal static bool IsMeleeSkillId(ushort skillId) => IsMeleeSkill(skillId);

        /// <summary>
        /// Records a local hero targeted or area skill cast so incoming 0x11/0x17 visual feedback
        /// lands right when the projectile/beam/strike reaches the monster.
        /// </summary>
        public static void RecordLocalSkillCast(
            ushort skillId,
            Vector2 heroTile,
            ushort targetId,
            Vector2 targetTile,
            bool isAreaSkill,
            double nowMs)
        {
            _lastLocalDispatchMs = nowMs;
            bool ranged = IsRangedProjectileSkill(skillId);
            _castWindupPending = true;
            _pendingWindupTargetId = targetId;
            _appliedCastWindupMs = 0d;

            if (targetId != 0)
            {
                double travelMs = ComputeSkillTravelMs(skillId, Vector2.Distance(heroTile, targetTile));
                _targetImpacts[targetId] = new TargetImpactEntry
                {
                    ImpactAtMs = nowMs + travelMs,
                    ExpiresAtMs = nowMs + travelMs + 450d,
                    SkillId = skillId,
                    IsRanged = ranged
                };
            }

            if (isAreaSkill || targetId == 0)
            {
                _lastAreaCast = new AreaCastEntry
                {
                    CasterTile = heroTile,
                    CastAtMs = nowMs,
                    SkillId = skillId,
                    IsRanged = ranged,
                    WindupMs = 0d
                };
                _hasLastAreaCast = true;
            }
        }

        /// <summary>
        /// Returns remaining milliseconds until visual impact should play for <paramref name="targetId"/>,
        /// plus whether the hit came from a ranged spell/projectile (for impact sound selection).
        /// Returns 0 for remote players' attacks or impacts already past their arrival time.
        /// </summary>
        public static double GetImpactVisualDelayMs(
            ushort targetId,
            Vector2 targetTile,
            double nowMs,
            out bool isLocalAttack,
            out bool isRanged)
        {
            if (_targetImpacts.TryGetValue(targetId, out var entry))
            {
                if (nowMs <= entry.ExpiresAtMs)
                {
                    isLocalAttack = true;
                    isRanged = entry.IsRanged;
                    double remaining = entry.ImpactAtMs - nowMs;
                    return remaining > 8d ? Math.Min(remaining, MaxVisualDelayMs) : 0d;
                }
                _targetImpacts.Remove(targetId);
            }

            if (_hasLastAreaCast)
            {
                double sinceCast = nowMs - _lastAreaCast.CastAtMs;
                if (sinceCast >= 0d && sinceCast <= 450d + _lastAreaCast.WindupMs)
                {
                    float dist = Vector2.Distance(_lastAreaCast.CasterTile, targetTile);
                    if (dist <= 12.5f)
                    {
                        isLocalAttack = true;
                        isRanged = _lastAreaCast.IsRanged;
                        double travelMs = _lastAreaCast.WindupMs + ComputeSkillTravelMs(_lastAreaCast.SkillId, dist);
                        double remaining = (_lastAreaCast.CastAtMs + travelMs) - nowMs;
                        return remaining > 8d ? Math.Min(remaining, MaxVisualDelayMs) : 0d;
                    }
                }
                else if (sinceCast > 600d + _lastAreaCast.WindupMs)
                {
                    _hasLastAreaCast = false;
                }
            }

            isLocalAttack = false;
            isRanged = false;
            return 0d;
        }

        /// <summary>
        /// Runs <paramref name="callback"/> immediately if <paramref name="delayMs"/> is &lt;= 0,
        /// otherwise queues it on the main thread for the exact target timestamp.
        /// </summary>
        public static void ScheduleOrRun(double delayMs, double nowMs, Action callback)
        {
            if (callback == null)
                return;

            if (delayMs <= 0d)
            {
                callback();
                return;
            }

            _pendingEvents.Add(new PendingVisualEvent
            {
                ExecuteAtMs = nowMs + delayMs,
                Sequence = ++_sequenceCounter,
                Callback = callback
            });
        }

        /// <summary>
        /// Executes all due visual hit/death callbacks on the main thread (called once per frame in GameScene.Update).
        /// </summary>
        public static void Pump(double nowMs)
        {
            if (_pendingEvents.Count > 0)
            {
                // Drain in chronological + FIFO packet order so ObjectHit always precedes ObjectGotKilled.
                for (int i = 0; i < _pendingEvents.Count; i++)
                {
                    if (_pendingEvents[i].ExecuteAtMs > nowMs)
                        continue;

                    var cb = _pendingEvents[i].Callback;
                    _pendingEvents.RemoveAt(i);
                    i--;
                    try
                    {
                        cb();
                    }
                    catch
                    {
                        // Never let a single VFX callback stall the frame loop.
                    }
                }
            }

            if (_targetImpacts.Count > 0)
            {
                _staleTargetIds.Clear();
                foreach (var kv in _targetImpacts)
                {
                    if (nowMs > kv.Value.ExpiresAtMs)
                        _staleTargetIds.Add(kv.Key);
                }
                for (int i = 0; i < _staleTargetIds.Count; i++)
                    _targetImpacts.Remove(_staleTargetIds[i]);
            }
        }

        private static bool IsMeleeSkill(ushort skillId) =>
            skillId is 19 or 20 or 21 or 22 or 23 or 41 or 42 or 43 or 47 or 49 or 55 or 236
                or 260 or 261 or 330 or 331 or 332 or 333 or 481 or 490;

        private static bool IsInstantAreaOrBoltSkill(ushort skillId) =>
            skillId is 2 or 3 or 5 or 8 or 9 or 10 or 13 or 14 or 38 or 39 or 40
                or 62 or 76 or 214 or 215 or 223 or 224 or 225 or 230 or 232 or 237 or 264
                or 302 or 303 or 304 or 305 or 306
                or 378 or 381 or 382 or 385 or 387 or 388
                or 456 or 458 or 483 or 484 or 486 or 487
                or 512 or 515 or 516 or 517 or 519;

        private static bool IsRangedProjectileSkill(ushort skillId) =>
            !IsMeleeSkill(skillId) && skillId != 0;

        private static double ComputeSkillTravelMs(ushort skillId, float distTiles)
        {
            if (IsMeleeSkill(skillId))
                return 80d;

            if (IsInstantAreaOrBoltSkill(skillId))
                return Math.Clamp(75d + distTiles * 10d, 80d, 135d);

            // Projectile / wave / beam / arrow skills (Fire Ball, Energy Ball, Power Wave, Force,
            // Fire Burst, Fire Blast, Fire Scream, Power Slash, Triple Shot, Ice Arrow, Penetration, etc.)
            return Math.Clamp(75d + distTiles * 27d, 95d, 235d);
        }
    }
}

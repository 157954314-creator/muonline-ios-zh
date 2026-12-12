#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Client.Data.ATT;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using MUnique.OpenMU.Network.Packets.ServerToClient;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// Long-distance chunked A* auto-walk controller for per-map AFK grinding spots.
    /// Splits full 256x256 A* routes into 11-step segments to stay safely under MU's
    /// 15-step 0xD4 WalkRequest packet cap, yields immediately to manual input, and
    /// optionally starts MU Helper upon reaching the grinding spot.
    /// </summary>
    public sealed class AutoWalkController : IDisposable
    {
        private const int ChunkSteps = 11;
        private const float ArrivalDistanceTiles = 2.5f;
        private const float ChunkLookaheadTiles = 2.2f;
        private const double MinChunkDispatchIntervalSeconds = 0.35;
        private const double StallReplanSeconds = 2.4;
        private const float DriftReplanTiles = 8.5f;
        private const int MaxReplanRetries = 2;

        private readonly GameScene _scene;

        private CancellationTokenSource? _pathCts;
        private int _requestGeneration;
        private WorldControl? _originWorld;
        private ushort _originMapId;

        private List<Vector2>? _fullPath;
        private int _pathCursor;
        private Vector2 _resolvedGoal;
        private Vector2 _currentChunkEnd;
        private bool _hasChunkInFlight;
        private double _lastDispatchTimeSeconds;

        private Vector2 _lastProgressTile;
        private double _lastProgressTimeSeconds;
        private int _replanRetries;

        public bool IsActive { get; private set; }
        public bool IsComputingPath { get; private set; }
        public GrindingSpot? ActiveSpot { get; private set; }
        public string TargetLabel { get; private set; } = string.Empty;
        public Vector2 TargetTile { get; private set; }
        public bool AutoStartHelperOnArrival { get; set; } = true;
        public IReadOnlyList<Vector2>? CurrentPath => _fullPath;

        public int RemainingTiles
        {
            get
            {
                if (!IsActive)
                    return 0;

                if (_fullPath is { Count: > 0 } && _pathCursor < _fullPath.Count)
                    return Math.Max(0, _fullPath.Count - 1 - _pathCursor);

                var hero = _scene.Hero;
                if (hero == null)
                    return 0;

                return (int)MathF.Ceiling(Vector2.Distance(hero.Location, TargetTile));
            }
        }

        public AutoWalkController(GameScene scene)
        {
            _scene = scene ?? throw new ArgumentNullException(nameof(scene));
        }

        public void StartToSpot(GrindingSpot spot)
        {
            string label = string.IsNullOrWhiteSpace(spot.Zone)
                ? spot.Name
                : $"{spot.Zone}·{spot.Name}";
            StartToTile(label, new Vector2(spot.X, spot.Y), spot);
        }

        public void StartToTile(string label, Vector2 targetTile, GrindingSpot? spot = null)
        {
            var world = _scene.World;
            var hero = _scene.Hero;
            if (world == null || hero == null || hero.IsDead)
            {
                Notify("当前状态无法启动自动寻路。", toast: true);
                return;
            }

            // Stop MU Helper before starting long-distance walk so it doesn't fight pathing.
            if (_scene.MuHelper?.IsRunning == true)
            {
                _scene.MuHelper.Stop("开始自动寻路前往挂机点。");
            }

            Vector2? walkableGoal = FindNearestWalkableTile(world, targetTile, maxRadius: 4);
            if (!walkableGoal.HasValue)
            {
                Notify($"目标点「{label}」附近无可通行坐标。", toast: true);
                return;
            }

            CancelInternal();

            ActiveSpot = spot;
            TargetLabel = string.IsNullOrWhiteSpace(label)
                ? $"({(int)targetTile.X}, {(int)targetTile.Y})"
                : label;
            TargetTile = targetTile;
            _resolvedGoal = walkableGoal.Value;
            _originWorld = world;
            _originMapId = world.MapId;
            _replanRetries = 0;
            _lastProgressTile = hero.Location;
            _lastProgressTimeSeconds = 0;
            _lastDispatchTimeSeconds = 0;
            _hasChunkInFlight = false;
            IsActive = true;

            if (Vector2.Distance(hero.Location, _resolvedGoal) <= ArrivalDistanceTiles)
            {
                HandleArrival(world, hero);
                return;
            }

            RequestFullPath(world, hero.Location, _resolvedGoal, isRetry: false);
        }

        public void Cancel(string? reason = null, bool toast = false)
        {
            if (!IsActive && !IsComputingPath)
                return;

            CancelInternal();

            var hero = _scene.Hero;
            if (hero != null && hero.IsMoving)
            {
                hero.StopMovement();
            }

            if (!string.IsNullOrWhiteSpace(reason))
            {
                Notify(reason, toast);
            }
        }

        /// <summary>
        /// Called when the player manually moves (ground click/tap, joystick, attack target).
        /// Does not reset the hero so the player's new manual move proceeds uninterrupted.
        /// </summary>
        public void CancelFromManualInput()
        {
            if (!IsActive && !IsComputingPath)
                return;

            CancelInternal();
            Notify("已切换手动操作，自动寻路已取消。", toast: false);
        }

        public void Update(GameTime gameTime)
        {
            if (!IsActive)
                return;

            var world = _scene.World;
            var hero = _scene.Hero;
            if (world == null ||
                hero == null ||
                hero.IsDead ||
                !ReferenceEquals(world, _originWorld) ||
                world.MapId != _originMapId)
            {
                CancelInternal();
                return;
            }

            // Yield immediately to mobile joystick or manually started MU Helper.
            if (_scene.IsJoystickActive)
            {
                CancelFromManualInput();
                return;
            }

            if (_scene.MuHelper?.IsRunning == true)
            {
                CancelInternal();
                return;
            }

            double nowSeconds = gameTime.TotalGameTime.TotalSeconds;
            if (_lastProgressTimeSeconds <= 0)
            {
                _lastProgressTimeSeconds = nowSeconds;
                _lastProgressTile = hero.Location;
            }

            // Arrival check
            if (Vector2.Distance(hero.Location, _resolvedGoal) <= ArrivalDistanceTiles)
            {
                HandleArrival(world, hero);
                return;
            }

            if (IsComputingPath)
                return;

            if (_fullPath == null || _fullPath.Count == 0)
            {
                CancelInternal();
                return;
            }

            // Update progress tracker
            if (Vector2.Distance(hero.Location, _lastProgressTile) >= 1.25f)
            {
                _lastProgressTile = hero.Location;
                _lastProgressTimeSeconds = nowSeconds;
                _replanRetries = 0;
            }

            // Advance cursor to the closest tile near the hero along the planned route
            AdvancePathCursor(hero.Location);

            // Detect large drift (e.g. server knockback/resync) or prolonged stall
            float distToPath = Vector2.Distance(hero.Location, _fullPath[_pathCursor]);
            bool stalled = nowSeconds - _lastProgressTimeSeconds >= StallReplanSeconds;
            if (distToPath > DriftReplanTiles || stalled)
            {
                if (_replanRetries < MaxReplanRetries)
                {
                    _replanRetries++;
                    _lastProgressTimeSeconds = nowSeconds;
                    _lastProgressTile = hero.Location;
                    RequestFullPath(world, hero.Location, _resolvedGoal, isRetry: true);
                    return;
                }

                Cancel("寻路受阻，已自动停止寻路。", toast: true);
                return;
            }

            // Dispatch next 11-step chunk seamlessly before the previous chunk completes
            bool readyForNextChunk = !_hasChunkInFlight ||
                                     !hero.IsMoving ||
                                     Vector2.Distance(hero.Location, _currentChunkEnd) <= ChunkLookaheadTiles;

            if (readyForNextChunk && nowSeconds - _lastDispatchTimeSeconds >= MinChunkDispatchIntervalSeconds)
            {
                DispatchNextChunk(hero, nowSeconds);
            }
        }

        private void AdvancePathCursor(Vector2 heroLoc)
        {
            if (_fullPath == null || _fullPath.Count == 0)
                return;

            int searchEnd = Math.Min(_fullPath.Count - 1, _pathCursor + ChunkSteps + 6);
            int bestIndex = _pathCursor;
            float bestDistSq = Vector2.DistanceSquared(heroLoc, _fullPath[_pathCursor]);

            for (int i = _pathCursor + 1; i <= searchEnd; i++)
            {
                float dSq = Vector2.DistanceSquared(heroLoc, _fullPath[i]);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIndex = i;
                }
            }

            _pathCursor = bestIndex;
        }

        private void DispatchNextChunk(Objects.Player.PlayerObject hero, double nowSeconds)
        {
            if (_fullPath == null || _fullPath.Count == 0)
                return;

            int targetIndex = Math.Min(_pathCursor + ChunkSteps, _fullPath.Count - 1);
            Vector2 chunkTarget = _fullPath[targetIndex];

            // If we're practically on top of the final tile already, wait for arrival check.
            if (Vector2.Distance(hero.Location, chunkTarget) < 0.75f && targetIndex == _fullPath.Count - 1)
                return;

            _currentChunkEnd = chunkTarget;
            _hasChunkInFlight = true;
            _lastDispatchTimeSeconds = nowSeconds;
            hero.MoveTo(chunkTarget, sendToServer: true);
        }

        private void RequestFullPath(WorldControl world, Vector2 start, Vector2 goal, bool isRetry)
        {
            CancelPendingPathCts();
            var cts = new CancellationTokenSource();
            _pathCts = cts;
            int generation = ++_requestGeneration;
            IsComputingPath = true;
            _hasChunkInFlight = false;

            Vector2 startTile = new((int)MathF.Round(start.X), (int)MathF.Round(start.Y));
            Vector2 goalTile = new((int)MathF.Round(goal.X), (int)MathF.Round(goal.Y));

            _ = Task.Run(async () =>
            {
                List<Vector2>? path = null;
                try
                {
                    path = await Pathfinding.FindPathAsync(startTile, goalTile, world, cts.Token).ConfigureAwait(false);
                }
                catch
                {
                    path = null;
                }

                if (cts.IsCancellationRequested)
                    return;

                MuGame.ScheduleOnMainThread(() =>
                {
                    if (generation != _requestGeneration || !IsActive || !ReferenceEquals(_scene.World, world))
                        return;

                    IsComputingPath = false;

                    if (path == null || path.Count == 0)
                    {
                        string label = TargetLabel;
                        CancelInternal();
                        Notify(
                            isRetry
                                ? $"前往「{label}」路线受阻，已停止自动寻路。"
                                : $"当前位置无法步行直达「{label}」，请先通过传送门或选择同区域挂机点。",
                            toast: true);
                        return;
                    }

                    _fullPath = path;
                    _pathCursor = 0;
                    _hasChunkInFlight = false;
                    _lastDispatchTimeSeconds = 0;

                    if (!isRetry)
                    {
                        Notify(
                            $"开始自动寻路：前往「{TargetLabel}」({(int)TargetTile.X}, {(int)TargetTile.Y})，约 {Math.Max(0, path.Count - 1)} 格。",
                            toast: false);
                    }
                }, MainThreadDispatcher.WorkPriority.High, "AutoWalk.ApplyFullPath");
            });
        }

        private void HandleArrival(WorldControl world, Objects.Player.PlayerObject hero)
        {
            string label = TargetLabel;
            Vector2 tile = TargetTile;
            bool shouldAutoHelper = AutoStartHelperOnArrival;

            CancelInternal();

            if (hero.IsMoving)
            {
                hero.StopMovement();
            }

            bool inSafeZone = world.Terrain != null &&
                              world.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y)
                                  .HasFlag(TWFlags.SafeZone);

            if (shouldAutoHelper && !inSafeZone && _scene.MuHelper != null && !_scene.MuHelper.IsRunning)
            {
                Notify($"已到达挂机点「{label}」({(int)tile.X}, {(int)tile.Y})，自动开启挂机。", toast: true);
                _scene.MuHelper.Start();
            }
            else
            {
                Notify($"已到达挂机点「{label}」({(int)tile.X}, {(int)tile.Y})。", toast: true);
            }
        }

        private static Vector2? FindNearestWalkableTile(WorldControl world, Vector2 desired, int maxRadius)
        {
            int cx = Math.Clamp((int)MathF.Round(desired.X), 0, 255);
            int cy = Math.Clamp((int)MathF.Round(desired.Y), 0, 255);

            var center = new Vector2(cx, cy);
            if (world.IsWalkable(center))
                return center;

            for (int r = 1; r <= maxRadius; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r)
                            continue;

                        int nx = cx + dx;
                        int ny = cy + dy;
                        if ((uint)nx >= 256 || (uint)ny >= 256)
                            continue;

                        var candidate = new Vector2(nx, ny);
                        if (world.IsWalkable(candidate))
                            return candidate;
                    }
                }
            }

            return null;
        }

        private void CancelInternal()
        {
            unchecked { _requestGeneration++; }
            CancelPendingPathCts();
            IsActive = false;
            IsComputingPath = false;
            ActiveSpot = null;
            TargetLabel = string.Empty;
            TargetTile = Vector2.Zero;
            _fullPath = null;
            _pathCursor = 0;
            _hasChunkInFlight = false;
            _originWorld = null;
            _originMapId = 0;
            _replanRetries = 0;
        }

        private void CancelPendingPathCts()
        {
            var prev = Interlocked.Exchange(ref _pathCts, null);
            if (prev == null)
                return;

            try { prev.Cancel(); } catch { }
            try { prev.Dispose(); } catch { }
        }

        private void Notify(string message, bool toast)
        {
            _scene.ChatLog?.AddMessage("System", message, MessageType.System);
            if (toast)
            {
                _scene.ShowNotificationMessage(ServerMessage.MessageType.BlueNormal, message);
            }
        }

        public void Dispose()
        {
            CancelInternal();
        }
    }
}

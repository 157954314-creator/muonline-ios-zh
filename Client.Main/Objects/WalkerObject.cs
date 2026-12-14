using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Core.Utilities;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Objects.Monsters;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Client.Main.Objects
{
    public abstract class WalkerObject : ModelObject
    {
        protected override bool RequiresPerFrameAnimation => true;

        // Fields: rotation and movement
        private Vector3 _targetAngle;
        private Direction _direction;
        private Vector2 _location;
        private Vector3 _cachedTargetPosition;
        private bool _targetPositionDirty = true;
        private bool _pendingTerrainSnap;
        protected Queue<Vector2> _currentPath;   // FIFO – cheaper removal than List.RemoveAt(0)
        private uint _moveRequestVersion;
        private CancellationTokenSource _pathRequestCancellation;
        private float _serverGlideRemaining;

        public static int LastPathLength { get; private set; }
        public static double LastPathApplyMs { get; private set; }
        public static double LastPathQueueMs { get; private set; }
        public static double LastPathFacingMs { get; private set; }
        public static double LastPathBuildDirectionsMs { get; private set; }
        public static double LastPathSendScheduleMs { get; private set; }

    private readonly MainPlayerCameraController _mainPlayerCameraController = new();
    /// <summary>Showcase camera (inventory open in a safe zone), see <see cref="MainPlayerCameraController.Showcase"/>.</summary>
    public bool CameraShowcase
    {
        get => _mainPlayerCameraController.Showcase;
        set => _mainPlayerCameraController.Showcase = value;
    }

    public bool MouseScrollToZoom
    {
        get => _mainPlayerCameraController.MouseScrollToZoom;
        set => _mainPlayerCameraController.MouseScrollToZoom = value;
    }


        private const float RotationSpeed = 10f;
        private const float RotationEase = 14f;
        // How far before a tile's centre a walker turns towards the next tile of its path (tiles are 100 wide).
        private const float PathCornerRadius = 45f;
        // How fast the walking direction may turn (rad/s): at walking speed this bends corners into ~40 unit arcs.
        private const float PathTurnRate = 7.5f;
        private Vector2 _walkDirection;

        private static Vector2 TurnTowards(Vector2 from, Vector2 to, float maxAngle)
        {
            float a = MathF.Atan2(from.Y, from.X);
            float b = MathF.Atan2(to.Y, to.X);
            float diff = MathHelper.WrapAngle(b - a);
            // A reversal (new order behind the walker) turns at once instead of circling.
            if (MathF.Abs(diff) > MathHelper.PiOver2 + 0.3f)
                return to;
            float angle = a + MathHelper.Clamp(diff, -maxAngle, maxAngle);
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }
        private int _previousActionForSound = -1;
        private bool _serverControlledAnimation = false;
        private bool _hasActiveServerWalk;
        private Vector2 _serverWalkEndTile;
        private Vector2 _lastWalkStartTile;
        private Vector2 _firstWalkStepTile;
        private Vector2 _lastStepFromTile;
        private int _pendingServerWalkEchoes;
        private Vector2 _lastStopSyncTile;
        private long _lastStopSyncTickMs;
        private const byte DebuffPoison = 55;
        private const byte DebuffFreeze = 56;
        private static readonly Color DebuffTintNone = Color.White;
        private static readonly Color DebuffTintIce = new Color(150, 175, 220, 255);
        private static readonly Color DebuffTintPoison = new Color(145, 205, 145, 255);
        private Color _activeDebuffTint = DebuffTintNone;
        private Color _temporaryDebuffTint = DebuffTintNone;
        private double _temporaryDebuffTintUntilMs;
        private double _nextDebuffTintCheckMs;
        private const double DebuffTintCheckIntervalMs = 100d;

        // Properties
        public bool IsMainWalker => World is WalkableWorldControl walkableWorld && walkableWorld.Walker == this;

        public Vector2 Location
        {
            get => _location;
            set => OnLocationChanged(_location, value);
        }

        public float ExtraHeight { get; set; }

        public Direction Direction
        {
            get => _direction;
            set
            {
                if (_direction != value)
                {
                    _direction = value;
                    OnDirectionChanged();
                }
            }
        }

        public Vector3 TargetPosition
        {
            get
            {
                if (!_targetPositionDirty)
                    return _cachedTargetPosition;

                var x = Location.X * Constants.TERRAIN_SCALE + 0.5f * Constants.TERRAIN_SCALE;
                var y = Location.Y * Constants.TERRAIN_SCALE + 0.5f * Constants.TERRAIN_SCALE;
                var z = World is null ? 0 : World.Terrain.RequestTerrainHeight(x, y);
                _cachedTargetPosition = new Vector3(x, y, z);
                _targetPositionDirty = false;
                return _cachedTargetPosition;
            }
        }

        public Vector3 MoveTargetPosition { get; set; }

        /// <summary>
        /// Invalidates the cached world-space target. The cache depends on the current
        /// terrain and must not survive a world transition even when the tile coordinates
        /// stay unchanged.
        /// </summary>
        internal void InvalidateTerrainTarget()
        {
            _targetPositionDirty = true;
            _pendingTerrainSnap = true;
        }

        /// <summary>
        /// Snaps the walker to the current world's terrain immediately. Teleports and map
        /// changes must not use the interpolation path because the previous world's Z value
        /// can otherwise remain visible until the first movement update.
        /// </summary>
        internal void SnapToTerrainHeight(bool updateCamera = true)
        {
            if (World == null)
            {
                _targetPositionDirty = true;
                _pendingTerrainSnap = true;
                return;
            }

            // Preview/cinematic worlds place walkers directly in world space. Applying the
            // tile-based terrain position there moves actors (for example character selection)
            // away from their authored display position on the first update.
            if (World is not WalkableWorldControl walkableWorld)
            {
                _pendingTerrainSnap = false;
                return;
            }

            if (walkableWorld.Terrain?.Status != GameControlStatus.Ready)
            {
                _targetPositionDirty = true;
                _pendingTerrainSnap = true;
                return;
            }

            _targetPositionDirty = true;
            _pendingTerrainSnap = false;
            Vector3 terrainTarget = TargetPosition;
            float heightOffset = ExtraHeight + walkableWorld.ExtraHeight;

            MoveTargetPosition = terrainTarget;
            _walkDirection = Vector2.Zero;
            Position = new Vector3(terrainTarget.X, terrainTarget.Y, terrainTarget.Z + heightOffset);

            if (updateCamera && IsMainWalker)
                _mainPlayerCameraController.Apply(MoveTargetPosition);
        }

        public float MoveSpeed { get; set; } = Constants.MOVE_SPEED;
        public bool IsMoving => Vector3.DistanceSquared(MoveTargetPosition, TargetPosition) > 0.0001f;
        protected bool IsServerGliding => _serverGlideRemaining > 0f;
        internal bool HasPendingOffscreenWork =>
            IsMoving || _movementIntent || (_currentPath is { Count: > 0 }) || _serverGlideRemaining > 0f;

        // Keep moving and combat walkers animating at full display FPS so legs never stutter at 23 FPS while
        // the body translates smoothly at 60 FPS; idle standing monsters stay throttled to save CPU.
        protected internal override bool AnimateEveryFrame => IsMainWalker || IsMoving || IsOneShotPlaying || base.AnimateEveryFrame;
        public new ushort NetworkId { get; set; }

        public ushort idanim = 0;

        // Public Methods
        protected readonly AnimationController _animationController;
        private double _lastAnimControllerTotalSeconds; // TotalGameTime at last AnimationController update

        public bool IsOneShotPlaying => _animationController?.IsOneShotPlaying ?? false;

        public bool IsAttackOrSkillAnimationPlaying()
        {
            if (!IsOneShotPlaying)
                return false;

            var type = _animationController.GetAnimationType((ushort)CurrentAction);
            return type == AnimationType.Attack || type == AnimationType.Skill;
        }

        /// <summary>
        /// Returns true while the hero's attack/skill animation should still block starting the next
        /// attack or skill. Mirrors SourceMain5.2 SkillExecution.cpp (waits for the current cast/swing
        /// animation to finish before starting the next cast) while respecting the server's interval floor.
        /// </summary>
        public bool IsAttackOrSkillBlockingNextAction(ushort effectiveSpeed)
        {
            double nowMs = MuGame.Instance?.GameTime?.TotalGameTime.TotalMilliseconds ?? Environment.TickCount64;
            if (!Core.Client.CombatImpactSync.CanDispatchLocalAttack(nowMs, effectiveSpeed))
                return true;

            if (!IsAttackOrSkillAnimationPlaying())
                return false;

            // Allow seamless chaining only at the very end of the full keyframe cycle (>= 99% of totalFrames),
            // matching SourceMain5.2 SkillExecution.cpp cadence across all 7 classes without chopping the last frame.
            var actions = Model?.Actions;
            if (actions != null && CurrentAction >= 0 && CurrentAction < actions.Length && actions[CurrentAction] is { } act)
            {
                int totalFrames = Math.Max(act.LockPositions ? act.NumAnimationKeys - 1 : act.NumAnimationKeys, 1);
                if (totalFrames > 2 && AnimationFramePosition >= totalFrames * 0.99d)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Milliseconds from the start of <paramref name="action"/> until the given fraction of its keyframes
        /// has played, using the same fps formula as AnimationController (AnimationSpeed * PlaySpeed).
        /// Used to land server hit/death visuals on the weapon contact / spell release frame.
        /// </summary>
        public double GetActionImpactDelayMs(int action, float fraction)
        {
            var actions = Model?.Actions;
            if (actions == null || action < 0 || action >= actions.Length || actions[action] is not { } act)
                return 0d;

            float frames = Math.Max(act.NumAnimationKeys - 1, 1);
            float mul = act.PlaySpeed == 0 ? 1f : act.PlaySpeed;
            float fps = Math.Max(0.1f, AnimationSpeed * mul);
            return Math.Clamp(frames * fraction / fps * 1000d, 0d, 900d);
        }

        /// <summary>
        /// Milliseconds from the start of <paramref name="action"/> until <paramref name="targetFrame"/>
        /// (or <paramref name="maxSeconds"/> fallback) is reached, matching <see cref="Objects.Effects.Joints.SourceSkillEffectBase"/>.
        /// </summary>
        public double GetActionFrameDelayMs(int action, float targetFrame, float maxSeconds)
        {
            double maxMs = maxSeconds > 0f ? maxSeconds * 1000d : 900d;
            var actions = Model?.Actions;
            if (actions == null || action < 0 || action >= actions.Length || actions[action] is not { } act)
                return Math.Clamp(maxMs, 0d, 900d);

            int totalFrames = Math.Max(act.LockPositions ? act.NumAnimationKeys - 1 : act.NumAnimationKeys, 1);
            float maxFrame = Math.Max(totalFrames - 1, 1);
            float effectiveFrame = targetFrame < 1000f
                ? MathF.Min(targetFrame, maxFrame * 0.85f)
                : maxFrame;
            float mul = act.PlaySpeed == 0 ? 1f : act.PlaySpeed;
            float fps = Math.Max(0.1f, AnimationSpeed * mul);
            double frameMs = targetFrame < 1000f ? effectiveFrame / fps * 1000d : maxMs;
            return Math.Clamp(Math.Min(frameMs, maxMs), 0d, 900d);
        }

        internal void NotifyOneShotAnimationCompleted()
        {
            _animationController.NotifyAnimationCompleted();
        }

        protected WalkerObject()
        {
            _animationController = new AnimationController(this);
            UseSunLight = false; // Characters (players/NPCs/monsters) rely on dynamic lights only, no sun-tint
            RenderShadow = true; // All walkers (players, NPCs, monsters) should cast shadows
            BoundingBoxLocal = new BoundingBox(new Vector3(-40, -40, 0), new Vector3(40, 40, 180));
        }

        public new virtual async Task Load()
        {
            MoveTargetPosition = Vector3.Zero;
            _walkDirection = Vector2.Zero;
            _targetPositionDirty = true;
            _mainPlayerCameraController.Initialize();

            await base.Load();
        }

        public void Reset()
        {
            CancelPendingPathRequest();
            _currentPath?.Clear();
            _currentPath = null;
            MoveTargetPosition = Vector3.Zero;
            _walkDirection = Vector2.Zero;
            _movementIntent = false;
            _hasActiveServerWalk = false;
            _serverGlideRemaining = 0f;
            _targetPositionDirty = true;
            _nextDebuffTintCheckMs = 0d;
            _lastStopSyncTickMs = 0;
            unchecked { _moveRequestVersion++; }
            Interlocked.Exchange(ref _pendingServerWalkEchoes, 0);

            // Reset animation state to clear any stuck death animations
            _animationController?.Reset();
        }

        public virtual void FreezeOnDeath()
        {
            CancelPendingPathRequest();
            _currentPath?.Clear();
            _currentPath = null;
            _movementIntent = false;
            _hasActiveServerWalk = false;
            _walkDirection = Vector2.Zero;
            _serverGlideRemaining = 0f;
            unchecked { _moveRequestVersion++; }
            Interlocked.Exchange(ref _pendingServerWalkEchoes, 0);

            Vector2 stopTile = new(
                (int)(Position.X / Constants.TERRAIN_SCALE),
                (int)(Position.Y / Constants.TERRAIN_SCALE));
            if (World != null && !World.IsWalkable(stopTile) && World.IsWalkable(_location))
                stopTile = _location;

            _location = stopTile;
            _serverWalkEndTile = stopTile;
            _targetPositionDirty = true;
            MoveTargetPosition = TargetPosition;
            _targetAngle = Angle;
        }

        /// <summary>
        /// Immediately stops any ongoing movement for this walker.
        /// Clears the current path and locks the movement target to the
        /// current world position so the object stays exactly where it is.
        /// The logical <see cref="Location"/> is also synchronized without
        /// triggering direction changes.
        /// </summary>
        public void StopMovement()
        {
            CancelPendingPathRequest();
            _currentPath?.Clear();
            _currentPath = null;
            _movementIntent = false;
            unchecked { _moveRequestVersion++; }

            _walkDirection = Vector2.Zero;

            Vector2 stopTile = new(
                (int)(Position.X / Constants.TERRAIN_SCALE),
                (int)(Position.Y / Constants.TERRAIN_SCALE));
            if (World != null && !World.IsWalkable(stopTile) && World.IsWalkable(_location))
                stopTile = _location;

            // Update the logical tile position without invoking OnLocationChanged, and let
            // MoveTargetPosition settle onto the center of stopTile instead of freezing off-grid.
            _location = stopTile;
            _targetPositionDirty = true;
            _serverGlideRemaining = 0.08f;

            // Inform server if we interrupted an in-progress server walk before its final tile
            // so OpenMU stops its server-side Walker instead of drifting up to 15 tiles away.
            SyncInterruptedServerWalkToServer(_location);

            // Align target angle with current rotation to prevent snapping
            _targetAngle = Angle;
        }

        /// <summary>
        /// Clears any queued tiles beyond the current step so the walker finishes stepping onto
        /// <see cref="Location"/> and comes to a natural stop right in front of a melee target.
        /// </summary>
        protected void ClearQueuedPathTail()
        {
            CancelPendingPathRequest();
            _currentPath?.Clear();
            _currentPath = null;
        }

        /// <summary>
        /// Horizontal world-unit distance remaining for the walker's visual position to finish
        /// arriving at the center of its current logical tile (<see cref="TargetPosition"/>).
        /// </summary>
        protected float RemainingStepDistanceToCurrentTile()
        {
            Vector3 target = TargetPosition;
            float dx = target.X - MoveTargetPosition.X;
            float dy = target.Y - MoveTargetPosition.Y;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Halts pathing and plants the walker firmly at <see cref="TargetPosition"/> (once already
        /// within arrival tolerance) so melee swings never slide across the floor.
        /// </summary>
        protected void PlantFeetAtCurrentTileForAttack()
        {
            CancelPendingPathRequest();
            _currentPath?.Clear();
            _currentPath = null;
            _movementIntent = false;
            _hasActiveServerWalk = false;
            _walkDirection = Vector2.Zero;
            _serverGlideRemaining = 0f;
            MoveTargetPosition = TargetPosition;
            if (IsMainWalker)
                _mainPlayerCameraController.Apply(MoveTargetPosition);
            SyncInterruptedServerWalkToServer(Location);
        }

        /// <summary>
        /// Clears any remaining queued path tiles while allowing the walker to smoothly
        /// finish stepping onto the current tile (keeps client &amp; OpenMU server tiles aligned).
        /// </summary>
        public void ClearQueuedSteps()
        {
            CancelPendingPathRequest();
            _currentPath?.Clear();
            _movementIntent = false;
            SyncInterruptedServerWalkToServer(_location);
        }

        private static readonly SemaphoreSlim _movementSendLock = new(1, 1);
        private static long _lastWalkDispatchTickMs;

        internal bool IsRecentSelfStopEcho(byte x, byte y)
        {
            if (!IsMainWalker || _lastStopSyncTickMs == 0)
                return false;

            if ((Environment.TickCount64 - _lastStopSyncTickMs) > 1500)
                return false;

            if ((int)_lastStopSyncTile.X != x || (int)_lastStopSyncTile.Y != y)
                return false;

            // Ignore our own stop-sync echo whenever we are moving OR a newer walk has been dispatched
            // since that stop-sync (even if the newer walk already finished before the echo arrived).
            return IsMoving || MovementIntent || _lastWalkDispatchTickMs >= _lastStopSyncTickMs;
        }

        internal bool ConsumeServerWalkEchoAndCheckLatest()
        {
            int remaining = Interlocked.Decrement(ref _pendingServerWalkEchoes);
            if (remaining < 0)
            {
                Interlocked.Exchange(ref _pendingServerWalkEchoes, 0);
                remaining = 0;
            }
            return remaining == 0;
        }

        internal void ReconcileLatestServerWalkEcho(Vector2 serverTarget, Vector2? serverSource)
        {
            var authTarget = new Vector2((int)serverTarget.X, (int)serverTarget.Y);
            if ((int)_serverWalkEndTile.X == (int)authTarget.X &&
                (int)_serverWalkEndTile.Y == (int)authTarget.Y)
            {
                if (!IsMoving && !MovementIntent && Vector2.Distance(_location, authTarget) >= 1.0f)
                {
                    MoveFromServerWalk(authTarget, serverSource);
                }
                return;
            }

            // Server truncated or overrode our walk target (e.g. server WalkMap blocked a later step).
            _serverWalkEndTile = authTarget;
            if (_currentPath != null && _currentPath.Count > 0)
            {
                if ((int)_location.X == (int)authTarget.X && (int)_location.Y == (int)authTarget.Y)
                {
                    _currentPath.Clear();
                    return;
                }

                var steps = _currentPath.ToArray();
                int idx = -1;
                for (int i = 0; i < steps.Length; i++)
                {
                    if ((int)steps[i].X == (int)authTarget.X && (int)steps[i].Y == (int)authTarget.Y)
                    {
                        idx = i;
                        break;
                    }
                }

                if (idx >= 0)
                {
                    _currentPath.Clear();
                    for (int i = 0; i <= idx; i++)
                        _currentPath.Enqueue(steps[i]);
                    return;
                }
            }

            if (Vector2.Distance(_location, authTarget) >= 1.0f)
            {
                ResyncPosition(authTarget);
            }
        }

        protected void SyncInterruptedServerWalkToServer(Vector2 stopTile)
        {
            if (!IsMainWalker || !_hasActiveServerWalk)
                return;

            _hasActiveServerWalk = false;

            int sx = Math.Clamp((int)stopTile.X, 0, Constants.TERRAIN_SIZE - 1);
            int sy = Math.Clamp((int)stopTile.Y, 0, Constants.TERRAIN_SIZE - 1);
            if (sx == (int)_serverWalkEndTile.X && sy == (int)_serverWalkEndTile.Y)
                return;

            var targetStop = new Vector2(sx, sy);
            _lastStopSyncTile = targetStop;
            _lastStopSyncTickMs = Environment.TickCount64;

            // Vanilla OpenMU deactivates CharacterMoveHandlerPlugIn (0x15 InstantMoveRequest) by default,
            // and ignores 0-step 0xD4 packets. Sending a 1-step 0xD4 WalkRequest from an adjacent walkable
            // tile onto stopTile invokes PlayerMovement.WalkToAsync -> _walker.StopAsync() and immediately
            // places the server player on stopTile at 0ms.
            if (TryResolveStopStepOrigin(targetStop, out Vector2 fromTile))
            {
                byte[] stopDirections = BuildServerDirections(new List<Vector2>(1) { targetStop }, fromTile);
                if (stopDirections.Length == 1)
                {
                    _serverWalkEndTile = targetStop;
                    _lastWalkDispatchTickMs = Environment.TickCount64;
                    Interlocked.Increment(ref _pendingServerWalkEchoes);
                    _ = SendWalkDirectionsToServerSafelyAsync(stopDirections, fromTile);
                }
            }
        }

        private bool TryResolveStopStepOrigin(Vector2 stopTile, out Vector2 fromTile)
        {
            static bool IsAdjacent(Vector2 a, Vector2 b)
            {
                int dx = Math.Abs((int)a.X - (int)b.X);
                int dy = Math.Abs((int)a.Y - (int)b.Y);
                return (dx != 0 || dy != 0) && dx <= 1 && dy <= 1;
            }

            bool IsValidOrigin(Vector2 candidate) =>
                candidate.X >= 0 && candidate.Y >= 0 &&
                candidate.X < Constants.TERRAIN_SIZE && candidate.Y < Constants.TERRAIN_SIZE &&
                IsAdjacent(candidate, stopTile) &&
                (World == null || World.IsWalkable(candidate));

            if (IsValidOrigin(_lastStepFromTile))
            {
                fromTile = new Vector2((int)_lastStepFromTile.X, (int)_lastStepFromTile.Y);
                return true;
            }

            if (IsValidOrigin(_lastWalkStartTile))
            {
                fromTile = new Vector2((int)_lastWalkStartTile.X, (int)_lastWalkStartTile.Y);
                return true;
            }

            if (IsValidOrigin(_firstWalkStepTile))
            {
                fromTile = new Vector2((int)_firstWalkStepTile.X, (int)_firstWalkStepTile.Y);
                return true;
            }

            Vector2 best = Vector2.Zero;
            float bestDistSq = float.MaxValue;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;

                    var candidate = new Vector2(stopTile.X + dx, stopTile.Y + dy);
                    if (!IsValidOrigin(candidate))
                        continue;

                    float dSq = Vector2.DistanceSquared(candidate, _serverWalkEndTile);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = candidate;
                    }
                }
            }

            if (bestDistSq < float.MaxValue)
            {
                fromTile = best;
                return true;
            }

            fromTile = Vector2.Zero;
            return false;
        }

        public void OnDirectionChanged()
        {
            if (World is WalkableWorldControl)
            {
                // While walking the facing follows the actual walking direction; the tile direction (one of 8) would
                // pull it a few degrees aside at every tile.
                if (_walkDirection != Vector2.Zero && Constants.SMOOTH_PATH_CORNERS)
                    return;
                _targetAngle = _direction.ToAngle();
            }
            else
                Angle = _direction.ToAngle();
        }

        public override void Update(GameTime gameTime)
        {
            if (_pendingTerrainSnap && World?.Terrain?.Status == GameControlStatus.Ready)
                SnapToTerrainHeight(updateCamera: false);

            if (Status != GameControlStatus.Ready || World == null || !Visible)
            {
                base.Update(gameTime);
                return;
            }

            UpdateDebuffTint(gameTime.TotalGameTime.TotalMilliseconds);
            base.Update(gameTime);

            float controllerDelta;
            double totalSeconds = gameTime.TotalGameTime.TotalSeconds;
            if (_lastAnimControllerTotalSeconds > 0)
                controllerDelta = (float)(totalSeconds - _lastAnimControllerTotalSeconds);
            else
                controllerDelta = (float)gameTime.ElapsedGameTime.TotalSeconds;
            _lastAnimControllerTotalSeconds = totalSeconds;

            _animationController?.Update(controllerDelta);

            // --- animation test ---
            // if (IsMainWalker)
            // {
            //     KeyboardState currentKeyboardState = Keyboard.GetState();
            //     if (currentKeyboardState.IsKeyDown(Keys.A) && _previousKeyboardState_WalkerTest.IsKeyUp(Keys.A))
            //     {
            //         idanim += 1;
            //         Debug.WriteLine($"[WALKER_ANIM_TEST] Key 'A' pressed. Changing animation to ID: {idanim}");
            //         PlayAction((ushort)idanim);
            //     }

            //     if (currentKeyboardState.IsKeyDown(Keys.B) && _previousKeyboardState_WalkerTest.IsKeyUp(Keys.B)) 
            //     {
            //         idanim -= 1;
            //         Debug.WriteLine($"[WALKER_ANIM_TEST] Key 'A' pressed. Changing animation to ID: {idanim}");
            //         PlayAction((ushort)idanim);
            //     }
            //     _previousKeyboardState_WalkerTest = currentKeyboardState;
            // }
            // -----------------------------------------


            if (IsMainWalker)
                HandleMouseInput();

            BeforeUpdatePosition(gameTime);
            UpdatePosition(gameTime);

            // Animation handled centrally to preserve cross-action blending

            if (_currentPath != null && _currentPath.Count > 0 && !IsMoving)
            {
                var next = _currentPath.Dequeue();
                MoveTowards(next, gameTime);
            }

            if (CurrentAction != _previousActionForSound)
            {
                if (this is MonsterObject)
                {
                    // Monster-specific sound methods are called in PlayAction
                }
                _previousActionForSound = CurrentAction;
            }
        }

        /// <summary>
        /// Plays the specified action using the centralized animation controller.
        /// </summary>
        public void PlayAction(ushort actionIndex, bool fromServer = false)
        {
            TryPlayAction(actionIndex, fromServer);
        }

        protected bool TryPlayAction(ushort actionIndex, bool fromServer)
        {
            if (!_animationController.TryPlayAnimation(actionIndex, fromServer))
                return false;

            // If we re-trigger a one-shot while already in the same action, restart it.
            // This avoids "stuck" or jittery attacks/skills at low FPS / packet bursts.
            if (_priorActionIndex == actionIndex)
            {
                var kind = _animationController.GetAnimationType(actionIndex);
                if (kind is AnimationType.Attack or AnimationType.Skill or AnimationType.Emote or AnimationType.Appear)
                {
                    ResetAnimationPlaybackToStart(resetTime: true);
                }
            }
            else
            {
                ResetAnimationPlaybackToStart(resetTime: false);
            }

            _serverControlledAnimation = fromServer;
            return true;
        }

        // Overload for backward compatibility
        public void PlayAction(ushort actionIndex)
        {
            PlayAction(actionIndex, false);
        }

        public virtual void MoveTo(Vector2 targetLocation, bool sendToServer = true, bool usePathfinding = true)
        {
            if (World == null || targetLocation == Location || !this.IsAlive())
                return;

            if (IsMainWalker && MuGame.Network?.GetCharacterState()?.IsTeleporting == true)
                return;

            _movementIntent = true;
            _serverGlideRemaining = 0f;
            UpdateFacingFromVector(targetLocation - Location);

            if (this is PlayerObject player)
                player.OnPlayerMoved();

            Vector2 startPos = new((int)Location.X, (int)Location.Y);
            WorldControl currentWorld = World;
            uint requestVersion = unchecked(++_moveRequestVersion);

            CancelPendingPathRequest();

            if (!usePathfinding)
            {
                var path = Pathfinding.BuildDirectPath(startPos, targetLocation);
                ApplyPathOnMainThread(path, sendToServer, currentWorld, startPos, requestVersion);
                return;
            }

            var cancellation = new CancellationTokenSource();
            _pathRequestCancellation = cancellation;
            _ = ComputePathAsync(
                startPos,
                targetLocation,
                sendToServer,
                currentWorld,
                requestVersion,
                cancellation);
        }

        /// <summary>
        /// Applies an already-computed step-by-step tile path synchronously without re-running async A*,
        /// ensuring exact adherence to long-distance chunked routes (up to MU's 15-step packet cap).
        /// </summary>
        public bool FollowPrecomputedPath(List<Vector2> path, Vector2 startPos, bool sendToServer = true)
        {
            if (World == null || path == null || path.Count == 0 || !this.IsAlive())
                return false;

            if (IsMainWalker && MuGame.Network?.GetCharacterState()?.IsTeleporting == true)
                return false;

            _movementIntent = true;
            _serverGlideRemaining = 0f;
            UpdateFacingFromVector(path[0] - Location);

            if (this is PlayerObject player)
                player.OnPlayerMoved();

            uint requestVersion = unchecked(++_moveRequestVersion);
            CancelPendingPathRequest();
            ApplyPathOnMainThread(path, sendToServer, World, startPos, requestVersion);
            return _currentPath is { Count: > 0 };
        }

        // A server walk covers at most 15 steps; this budget finds any detour of that length and bounds the cost of
        // an unreachable target.
        private const int ServerWalkSearchNodes = 2048;
        // Farther than this from the walk's source tile the visual position has lost track of the server: resync.
        private const int ServerWalkResyncTiles = 1;

        /// <summary>
        /// Walk of another object reported by the server (ObjectWalked). ReceiveMoveCharacter follows the server path
        /// tile by tile; when the server includes StepData we follow the exact authoritative tiles, otherwise we
        /// rebuild the path around blocked tiles synchronously with a bounded search.
        /// </summary>
        public void MoveFromServerWalk(Vector2 target, Vector2? source = null, List<Vector2> serverPath = null)
        {
            if (World == null || !this.IsAlive())
                return;

            float sourceDrift = 0f;
            if (source.HasValue)
            {
                Vector2 s = source.Value;
                sourceDrift = MathF.Max(MathF.Abs((int)Location.X - s.X), MathF.Abs((int)Location.Y - s.Y));
                float hardSnapThreshold = this is MonsterObject ? 6.5f : 2.5f;
                if (sourceDrift > hardSnapThreshold)
                {
                    // True teleport / severe desync: snap cleanly to the authoritative start tile instead of
                    // walking across the map from an obsolete position.
                    Location = s;
                    SnapToTerrainHeight(updateCamera: false);
                    sourceDrift = 0f;
                }
                else if (sourceDrift > ServerWalkResyncTiles && this is not MonsterObject)
                {
                    Location = s;
                    sourceDrift = 0f;
                }
            }

            if (target == Location && (serverPath == null || serverPath.Count == 0))
                return;

            _movementIntent = true;
            Vector2 startPos = new((int)Location.X, (int)Location.Y);
            uint requestVersion = unchecked(++_moveRequestVersion);
            CancelPendingPathRequest();

            List<Vector2> path;
            if (serverPath is { Count: > 0 } && sourceDrift <= 1.5f)
            {
                path = serverPath;
            }
            else
            {
                path = Pathfinding.IsDirectPathWalkable(startPos, target, World)
                    ? Pathfinding.BuildDirectPath(startPos, target)
                    : Pathfinding.FindPath(startPos, target, World, CancellationToken.None, ServerWalkSearchNodes)
                      ?? Pathfinding.BuildDirectPath(startPos, target);
            }
            ApplyPathOnMainThread(path, sendToServer: false, World, startPos, requestVersion);
        }

        private async Task ComputePathAsync(
            Vector2 startPos,
            Vector2 targetLocation,
            bool sendToServer,
            WorldControl expectedWorld,
            uint requestVersion,
            CancellationTokenSource cancellation)
        {
            CancellationToken token = cancellation.Token;
            try
            {
                List<Vector2> path = await Pathfinding.FindPathAsync(
                    startPos,
                    targetLocation,
                    expectedWorld,
                    token).ConfigureAwait(false);

                if (token.IsCancellationRequested)
                    return;

                if ((path == null || path.Count == 0) && !sendToServer)
                    path = Pathfinding.BuildDirectPath(startPos, targetLocation);

                byte[] preparedDirections = sendToServer
                    ? BuildServerDirections(path, startPos)
                    : null;

                MuGame.ScheduleOnMainThread(
                    () =>
                    {
                        if (!token.IsCancellationRequested)
                        {
                            ApplyPathOnMainThread(
                                path,
                                sendToServer,
                                expectedWorld,
                                startPos,
                                requestVersion,
                                preparedDirections);
                        }
                    },
                    MainThreadDispatcher.WorkPriority.High,
                    $"ComputePathAsync.ApplyPath[{path?.Count ?? 0}]");
            }
            catch (OperationCanceledException)
            {
                // A newer movement request superseded this path.
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WalkerObject] Pathfinding failed: {ex}");
            }
            finally
            {
                if (ReferenceEquals(Interlocked.CompareExchange(
                        ref _pathRequestCancellation,
                        null,
                        cancellation),
                    cancellation))
                {
                    cancellation.Dispose();
                }
            }
        }

        /// <summary>
        /// Immediately cancels any active path and synchronizes the walker to the server-authoritative tile (0x15 ObjectMoved).
        /// For short server-driven moves (e.g. weapon skill lunges like Cyclone/Slash/Lunge or knockback <= 4.5 tiles),
        /// mirrors S6 SourceMain5.2 JumpTime smooth exponential glide so neither the hero nor the camera jumps abruptly.
        /// For large desyncs (> 4.5 tiles), snaps immediately to prevent straight-line sliding through walls.
        /// </summary>
        public void ResyncPosition(Vector2 tile)
        {
            if (!this.IsAlive())
                return;

            CancelPendingPathRequest();
            _currentPath?.Clear();
            _movementIntent = false;
            _hasActiveServerWalk = false;
            _walkDirection = Vector2.Zero;
            unchecked { _moveRequestVersion++; }

            Vector2 newTile = new((int)tile.X, (int)tile.Y);
            _serverWalkEndTile = newTile;
            Interlocked.Exchange(ref _pendingServerWalkEchoes, 0);
            float tileDist = Vector2.Distance(_location, newTile);

            if (MoveTargetPosition != Vector3.Zero)
            {
                if (IsMainWalker && tileDist <= 4.5f)
                {
                    // Smooth glide for local hero (e.g. Cyclone/Lunge) so camera never jumps.
                    _location = newTile;
                    _targetPositionDirty = true;
                    _serverGlideRemaining = 0.55f;
                    return;
                }
                if (!IsMainWalker && tileDist <= 1.2f)
                {
                    // Tight fast settle for monsters/remote players, facing the motion direction to prevent sideways sliding.
                    if (tileDist > 0.05f)
                        UpdateFacingFromVector(newTile - _location, immediate: this is MonsterObject);
                    _location = newTile;
                    _targetPositionDirty = true;
                    _serverGlideRemaining = this is MonsterObject ? 0.08f : 0.12f;
                    return;
                }
            }

            _serverGlideRemaining = 0f;
            Location = newTile;
            SnapToTerrainHeight();
        }

        protected void CancelPendingPathRequest()
        {
            var previous = Interlocked.Exchange(ref _pathRequestCancellation, null);
            if (previous == null)
                return;

            try
            {
                previous.Cancel();
            }
            finally
            {
                previous.Dispose();
            }
        }

        protected uint BeginExternalPathRequest()
        {
            CancelPendingPathRequest();
            _serverGlideRemaining = 0f;
            return unchecked(++_moveRequestVersion);
        }

        protected void ApplyPathOnMainThread(
            List<Vector2> path,
            bool sendToServer,
            WorldControl expectedWorld,
            Vector2? pathStart = null,
            uint requestVersion = 0,
            byte[] preparedDirections = null)
        {
            if (MuGame.Instance.ActiveScene?.World != expectedWorld || Status == GameControlStatus.Disposed || !this.IsAlive())
            {
                _currentPath?.Clear();
                _movementIntent = false;
                return;
            }

            if (requestVersion != 0 && requestVersion != _moveRequestVersion)
            {
                // Ignore stale async path results from older movement requests.
                return;
            }

            if (path == null || path.Count == 0)
            {
                _currentPath?.Clear();
                _movementIntent = false;
                return;
            }

            // Never let a residual server-glide timer accelerate a newly applied walk path.
            _serverGlideRemaining = 0f;

            LastPathBuildDirectionsMs = 0d;
            LastPathSendScheduleMs = 0d;
            int stepLimit = path.Count;
            if (sendToServer && IsMainWalker)
            {
                var start = pathStart ?? new Vector2((int)Location.X, (int)Location.Y);
                long directionsStarted = Stopwatch.GetTimestamp();
                preparedDirections ??= BuildServerDirections(path, start);
                LastPathBuildDirectionsMs = Stopwatch.GetElapsedTime(directionsStarted).TotalMilliseconds;

                // MU walk protocol supports at most 15 steps per packet. Never let the local walker
                // advance beyond the steps actually sent to the server, otherwise server/client desync
                // triggers repeated ObjectMoved resyncs.
                if (preparedDirections.Length > 0)
                {
                    stepLimit = Math.Min(path.Count, preparedDirections.Length);
                    _hasActiveServerWalk = true;
                    _lastWalkStartTile = start;
                    _firstWalkStepTile = path[0];
                    _serverWalkEndTile = path[stepLimit - 1];
                    _lastWalkDispatchTickMs = Environment.TickCount64;
                    Interlocked.Increment(ref _pendingServerWalkEchoes);
                    long sendScheduleStarted = Stopwatch.GetTimestamp();
                    _ = SendWalkDirectionsToServerSafelyAsync(preparedDirections, start);
                    LastPathSendScheduleMs = Stopwatch.GetElapsedTime(sendScheduleStarted).TotalMilliseconds;
                }
                else
                {
                    _currentPath?.Clear();
                    _movementIntent = false;
                    return;
                }
            }

            long applyStarted = Stopwatch.GetTimestamp();
            long queueStarted = applyStarted;
            _currentPath ??= new Queue<Vector2>(Math.Max(16, stepLimit));
            _currentPath.Clear();
            _currentPath.EnsureCapacity(stepLimit);
            for (int i = 0; i < stepLimit; i++)
                _currentPath.Enqueue(path[i]);
            LastPathQueueMs = Stopwatch.GetElapsedTime(queueStarted).TotalMilliseconds;

            long facingStarted = Stopwatch.GetTimestamp();
            UpdateFacingFromVector(path[0] - Location);
            LastPathFacingMs = Stopwatch.GetElapsedTime(facingStarted).TotalMilliseconds;

            LastPathLength = stepLimit;
            LastPathApplyMs = Stopwatch.GetElapsedTime(applyStarted).TotalMilliseconds;
        }

        public void FaceTowards(Vector2 targetLocation, bool immediate = false)
        {
            UpdateFacingFromVector(targetLocation - Location, immediate);
        }

        /// <summary>
        /// o->Angle[2] = CreateAngle2D(o->Position, target->Position): continuous facing to another object's world
        /// position (not one of the 8 tile directions).
        /// </summary>
        public void FaceTowardsObject(WorldObject target, bool immediate = false)
        {
            Vector3 from = WorldPosition.Translation;
            Vector3 to = target.WorldPosition.Translation;
            UpdateFacingFromVector(new Vector2(to.X - from.X, to.Y - from.Y), immediate);
        }

        /// <summary>Sets the facing (yaw, degrees, C++ o->Angle[2]) at once.</summary>
        public void SetFacingYawDegrees(float yawDegrees) => SetFacingAngleZ(MathHelper.ToRadians(yawDegrees), immediate: true);

        /// <summary>ReceiveAction: c->Object.Angle[2] = (Angle - 1) * 45 is applied at once, not eased.</summary>
        public void SnapFacingToDirection()
        {
            Vector3 angle = _direction.ToAngle();
            SetFacingAngleZ(angle.Z, immediate: true);
        }

        private static byte[] BuildServerDirections(List<Vector2> path, Vector2 startPos)
        {
            if (path == null || path.Count == 0)
                return Array.Empty<byte>();

            static byte GetClientDirectionCode(Vector2 from, Vector2 to)
            {
                int dx = (int)(to.X - from.X);
                int dy = (int)(to.Y - from.Y);
                return (dx, dy) switch
                {
                    (-1, 0) => 0,
                    (-1, 1) => 1,
                    (0, 1) => 2,
                    (1, 1) => 3,
                    (1, 0) => 4,
                    (1, -1) => 5,
                    (0, -1) => 6,
                    (-1, -1) => 7,
                    _ => 0xFF
                };
            }

            int count = Math.Min(path.Count, 15);
            var result = new byte[count];
            var directionMap = MuGame.Network?.GetDirectionMap();
            Vector2 current = startPos;
            int written = 0;

            for (int i = 0; i < count; i++)
            {
                Vector2 step = path[i];
                byte clientDirection = GetClientDirectionCode(current, step);
                if (clientDirection > 7)
                    break;

                result[written++] = directionMap != null &&
                    directionMap.TryGetValue(clientDirection, out byte serverDirection)
                        ? serverDirection
                        : (byte)(7 - clientDirection);
                current = step;
            }

            if (written == result.Length)
                return result;
            if (written == 0)
                return Array.Empty<byte>();

            Array.Resize(ref result, written);
            return result;
        }

        private static async Task SendWalkDirectionsToServerSafelyAsync(byte[] directions, Vector2 startPos)
        {
            await _movementSendLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var network = MuGame.Network;
                if (network == null || directions == null || directions.Length == 0)
                    return;

                await network.SendWalkRequestAsync(
                    (byte)startPos.X,
                    (byte)startPos.Y,
                    directions).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WalkerObject] Failed to send walk path: {ex}");
            }
            finally
            {
                _movementSendLock.Release();
            }
        }

        // Private Methods
        protected virtual void OnLocationChanged(Vector2 oldLocation, Vector2 newLocation)
        {
            if (oldLocation == newLocation) return;
            if (oldLocation != Vector2.Zero)
                _lastStepFromTile = new Vector2((int)oldLocation.X, (int)oldLocation.Y);
            _location = new Vector2((int)newLocation.X, (int)newLocation.Y);
            _targetPositionDirty = true;

            if (oldLocation == Vector2.Zero)
                return;

            // Use helper that already maps delta → Direction enum
            Direction = DirectionExtensions.GetDirectionFromMovementDelta(
                            (int)(newLocation.X - oldLocation.X),
                            (int)(newLocation.Y - oldLocation.Y));
        }

        public void UpdatePosition(GameTime gameTime)
        {
            if (World is not WalkableWorldControl walkableWorld)
                return;

            UpdateMoveTargetPosition(gameTime);

            float worldExtraHeight = walkableWorld.ExtraHeight;
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (_targetAngle != Angle)
            {
                float localDeltaTime = deltaTime;
                Vector3 angleDifference = _targetAngle - Angle;
                angleDifference.Z = MathHelper.WrapAngle(angleDifference.Z);

                // Monsters turn crisply so they always face the exact direction their feet are walking
                // (slow turning makes monsters appear to crab-walk / slide sideways around corners).
                float rotSpeed = this is MonsterObject ? 22f : RotationSpeed;
                float rotEase = this is MonsterObject ? 28f : RotationEase;
                float maxStep = rotSpeed * localDeltaTime;
                float eased = angleDifference.Z * (1f - MathF.Exp(-rotEase * localDeltaTime));
                float stepZ = MathHelper.Clamp(eased, -maxStep, maxStep);

                Angle = new Vector3(Angle.X, Angle.Y, Angle.Z + stepZ);

                if (Math.Abs(angleDifference.Z) <= 0.002f)
                    Angle = new Vector3(Angle.X, Angle.Y, _targetAngle.Z);
            }

            // Sample the exact terrain surface under the current world XY so walking over hills,
            // stairs, or curved corners never cuts underneath the ground, and clamp lerp factor
            // so frame hitches never extrapolate below the terrain.
            float groundZ = walkableWorld.Terrain != null
                ? walkableWorld.Terrain.RequestTerrainHeight(MoveTargetPosition.X, MoveTargetPosition.Y)
                : MoveTargetPosition.Z;
            float targetHeight = groundZ + worldExtraHeight + ExtraHeight;
            float interpolationFactor = MathHelper.Clamp(18f * deltaTime, 0f, 1f);
            float newZ = targetHeight > Position.Z
                ? targetHeight
                : MathHelper.Lerp(Position.Z, targetHeight, interpolationFactor);

            Position = new Vector3(MoveTargetPosition.X, MoveTargetPosition.Y, newZ);
        }


        private void UpdateMoveTargetPosition(GameTime time)
        {
            Vector3 targetPosition = TargetPosition;

            if (!this.IsAlive())
            {
                _currentPath?.Clear();
                _walkDirection = Vector2.Zero;
                _serverGlideRemaining = 0f;
                _movementIntent = false;
                _hasActiveServerWalk = false;
                MoveTargetPosition = targetPosition;
                UpdateCameraPosition(MoveTargetPosition);
                return;
            }

            if (MoveTargetPosition == Vector3.Zero)
            {
                MoveTargetPosition = targetPosition;
                UpdateCameraPosition(MoveTargetPosition);
                return;
            }

            Vector3 remaining = targetPosition - MoveTargetPosition;
            float remainingDistanceSq = remaining.LengthSquared();
            if (remainingDistanceSq <= 0.0001f)
            {
                while (_currentPath != null && _currentPath.Count > 0)
                {
                    MoveTowards(_currentPath.Dequeue(), time);
                    targetPosition = TargetPosition;
                    remaining = targetPosition - MoveTargetPosition;
                    remainingDistanceSq = remaining.LengthSquared();
                    if (remainingDistanceSq > 0.0001f)
                        break;
                }

                if (remainingDistanceSq <= 0.0001f)
                {
                    _walkDirection = Vector2.Zero;
                    _serverGlideRemaining = 0f;
                    _movementIntent = false;
                    _hasActiveServerWalk = false;
                    MoveTargetPosition = targetPosition;
                    UpdateCameraPosition(MoveTargetPosition);
                    return;
                }
            }

            if (_serverGlideRemaining > 0f)
            {
                float glideDt = MathF.Min((float)time.ElapsedGameTime.TotalSeconds, 0.05f);
                _serverGlideRemaining -= glideDt;

                // Cap resync glide speed so a server position correction (e.g. truncated walk or
                // StopMovement settle near an NPC) never blasts the hero forward at 5x-10x walk speed.
                float maxGlideSpeed = MathF.Max(MoveSpeed, Constants.MOVE_SPEED) * 1.25f;
                float maxGlideStep = maxGlideSpeed * glideDt;
                float remainingDist = MathF.Sqrt(remainingDistanceSq);

                Vector3 glided;
                if (_serverGlideRemaining <= 0f || remainingDist <= MathF.Max(2f, maxGlideStep))
                {
                    glided = targetPosition;
                    _serverGlideRemaining = 0f;
                }
                else
                {
                    glided = MoveTargetPosition + remaining * (maxGlideStep / remainingDist);
                }

                UpdateCameraPosition(glided);
                return;
            }

            // Walk the path continuously and smoothly:
            // - what is left of this frame's step after reaching a tile carries on towards the next one in the same
            //   frame (taking it only on the following frame stopped the walker for a frame at every tile);
            // - with more tiles queued the walker heads for the next one a little before the centre of the current one;
            // - the walking direction turns at a limited rate, so the corners of the tile path become arcs and the
            //   character's facing (which follows the walking direction) never jumps.
            // Every tile is still visited in order (Location, gates and the server path are unchanged).
            float deltaTime = MathF.Min((float)time.ElapsedGameTime.TotalSeconds, 0.05f);
            float step = MoveSpeed * deltaTime;
            Vector3 position = MoveTargetPosition;
            // Monsters follow crisp tile-to-tile paths without wide-arc corner drifting so feet match facing.
            bool smooth = Constants.SMOOTH_PATH_CORNERS && this is not MonsterObject;
            for (int hop = 0; hop < 4 && step > 0.001f; hop++)
            {
                Vector3 target = TargetPosition;
                Vector3 toTarget = target - position;
                float distance = MathF.Sqrt(toTarget.LengthSquared());
                bool hasNext = Constants.CONTINUOUS_PATH_WALK && _currentPath != null && _currentPath.Count > 0;

                if (hasNext && (smooth ? distance <= PathCornerRadius : distance <= step))
                {
                    if (!smooth)
                    {
                        position = target;
                        step -= distance;
                    }
                    MoveTowards(_currentPath.Dequeue(), time);
                    continue;
                }

                if (!hasNext && distance <= step)
                {
                    position = target;
                    if (_currentPath == null || _currentPath.Count == 0)
                    {
                        _movementIntent = false;
                        _hasActiveServerWalk = false;
                    }
                    break;
                }

                Vector2 desired = new Vector2(toTarget.X, toTarget.Y) / MathF.Max(distance, 0.001f);
                Vector2 direction = desired;
                // Steer only while there is room to curve: near the end of the path go straight to the tile.
                if (smooth && _walkDirection != Vector2.Zero && (hasNext || distance > PathCornerRadius * 2f))
                    direction = TurnTowards(_walkDirection, desired, PathTurnRate * deltaTime);

                // Up to the point where the next tile takes over (or the end): the rest of the step goes on from there.
                float move = (hasNext && smooth)
                    ? MathF.Min(step, MathF.Max(distance - PathCornerRadius + 0.5f, 0.5f))
                    : MathF.Min(step, distance);
                position += new Vector3(direction * move, toTarget.Z / MathF.Max(distance, 0.001f) * move);
                _walkDirection = direction;
                step -= move;
            }

            if ((_currentPath == null || _currentPath.Count == 0) &&
                Vector3.DistanceSquared(position, TargetPosition) <= 0.0001f)
            {
                position = TargetPosition;
                _movementIntent = false;
                _hasActiveServerWalk = false;
            }

            if (_walkDirection != Vector2.Zero)
                UpdateFacingFromVector(_walkDirection);

            UpdateCameraPosition(position);
        }

        private void UpdateCameraPosition(Vector3 position)
        {
            MoveTargetPosition = position;
            if (!IsMainWalker)
                return;

            _mainPlayerCameraController.Apply(position);
        }

        private double _hitFlashUntilMs;
        private Color _hitFlashTint = Color.White;

        /// <summary>
        /// Triggers a crisp combat hit-flash tint on this walker for visual impact feedback.
        /// </summary>
        public void TriggerHitFlash(Color flashTint, float durationSeconds = 0.085f)
        {
            double nowMs = MuGame.Instance?.GameTime?.TotalGameTime.TotalMilliseconds ?? Environment.TickCount64;
            _hitFlashTint = flashTint;
            _hitFlashUntilMs = nowMs + Math.Clamp(durationSeconds, 0.04f, 0.18f) * 1000d;
            _nextDebuffTintCheckMs = 0d;

            if (_activeDebuffTint.PackedValue != flashTint.PackedValue)
            {
                _activeDebuffTint = flashTint;
                ApplyTintRecursive(this, flashTint);
                InvalidateBuffers(BufferFlagLighting);
            }
        }

        private void UpdateDebuffTint(double nowMs)
        {
            bool flashActive = _hitFlashUntilMs > 0d;
            if (flashActive)
            {
                if (nowMs < _hitFlashUntilMs)
                    return;

                _hitFlashUntilMs = 0d;
                _nextDebuffTintCheckMs = 0d;
            }

            if (nowMs < _nextDebuffTintCheckMs)
                return;

            // Stagger network-state lookups so a crowd of walkers does not query buffs
            // on the same frame.
            _nextDebuffTintCheckMs = nowMs + DebuffTintCheckIntervalMs + (NetworkId & 0x0F);

            Color tint = ResolveDebuffTint(nowMs);
            if (tint.PackedValue == _activeDebuffTint.PackedValue)
                return;

            _activeDebuffTint = tint;
            ApplyTintRecursive(this, tint);
            InvalidateBuffers(BufferFlagLighting);
        }

        private Color ResolveDebuffTint(double nowMs)
        {
            if (_temporaryDebuffTint.PackedValue != DebuffTintNone.PackedValue)
            {
                if (nowMs <= _temporaryDebuffTintUntilMs)
                    return _temporaryDebuffTint;

                _temporaryDebuffTint = DebuffTintNone;
                _temporaryDebuffTintUntilMs = 0d;
            }

            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return DebuffTintNone;

            ushort objectId = IsMainWalker ? charState.Id : NetworkId;
            if (objectId == 0)
                return DebuffTintNone;

            bool hasFreeze = charState.HasActiveBuff(DebuffFreeze, objectId);
            bool hasPoison = charState.HasActiveBuff(DebuffPoison, objectId);

            if (hasFreeze)
                return DebuffTintIce;

            if (hasPoison)
                return DebuffTintPoison;

            return DebuffTintNone;
        }

        public void ApplyTemporaryDebuffTint(byte effectId, float durationSeconds)
        {
            Color tint = effectId switch
            {
                DebuffFreeze => DebuffTintIce,
                DebuffPoison => DebuffTintPoison,
                _ => DebuffTintNone
            };

            if (tint.PackedValue == DebuffTintNone.PackedValue)
                return;

            double nowMs = MuGame.Instance?.GameTime?.TotalGameTime.TotalMilliseconds ?? Environment.TickCount64;
            double untilMs = nowMs + Math.Max(0.1f, durationSeconds) * 1000d;

            _temporaryDebuffTint = tint;
            if (untilMs > _temporaryDebuffTintUntilMs)
                _temporaryDebuffTintUntilMs = untilMs;
            _nextDebuffTintCheckMs = 0d;
        }

        private static void ApplyTintRecursive(ModelObject model, Color tint)
        {
            model.Color = tint;

            var children = model.Children.GetSnapshotArray();
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i] is ModelObject childModel)
                    ApplyTintRecursive(childModel, tint);
            }
        }

        private void MoveTowards(Vector2 target, GameTime gameTime)
        {
            Location = target;

            if (this is MonsterObject monster)
            {
                // Check if a one-shot animation is currently playing
                if (_animationController?.IsOneShotPlaying == true)
                {
                    // Don't override the animation if a one-shot is playing
                    // Debug.WriteLine($"[WalkerObject] Monster one-shot animation is playing, not overriding with walk animation");
                    return;
                }

                const int MONSTER_ACTION_WALK = (int)MonsterActionType.Walk;
                int moveAction = MONSTER_ACTION_WALK;
                if (Model?.Actions?.Length > (int)MonsterActionType.Run &&
                    Model.Actions[(int)MonsterActionType.Run]?.NumAnimationKeys > 0)
                {
                    // Optionally choose run instead of walk here
                }

                if (CurrentAction != moveAction)
                {
                    // Debug.WriteLine($"[WalkerObject] Monster starting walk animation: {moveAction}");
                    PlayAction((byte)moveAction);
                }
            }
        }

        private void HandleMouseInput()
        {
            _mainPlayerCameraController.Update(MuGame.Instance.GameTime);

            // Showcase camera: a hero standing still turns to face it.
            if (_mainPlayerCameraController.Showcase)
            {
                var standing = new Vector2(MoveTargetPosition.X - Position.X, MoveTargetPosition.Y - Position.Y).LengthSquared() < 25f;
                if (standing)
                {
                    Vector2 toCamera = _mainPlayerCameraController.TowardCamera;
                    SetFacingAngleZ(MathF.Atan2(toCamera.X, -toCamera.Y));
                }
            }
        }

        /// <summary>
        /// Hook for derived walkers to run logic after input but before position/rotation updates.
        /// </summary>
        protected virtual void BeforeUpdatePosition(GameTime gameTime)
        {
        }

        /// <summary>
        /// Sets a continuous facing angle (Z, in radians) without changing <see cref="Direction"/>.
        /// Useful for MU-like stand rotation behaviors which are not limited to 8 directions.
        /// </summary>
        protected void SetFacingAngleZ(float angleZ, bool immediate = false)
        {
            angleZ = MathHelper.WrapAngle(angleZ);
            _targetAngle = new Vector3(_targetAngle.X, _targetAngle.Y, angleZ);

            if (immediate)
            {
                Angle = new Vector3(Angle.X, Angle.Y, angleZ);
            }
        }

        private void UpdateFacingFromVector(Vector2 direction, bool immediate = false)
        {
            if (direction.LengthSquared() <= 0.0001f) return;

            float angleDeg = AngleUtils.CreateAngleDegrees(0f, 0f, direction.X, direction.Y);
            SetFacingAngleZ(MathHelper.ToRadians(angleDeg), immediate);
        }

        protected bool _movementIntent;
        public bool MovementIntent => _movementIntent;

        public override void Dispose()
        {
            CancelPendingPathRequest();
            base.Dispose();
        }

        // protected override void Dispose(bool disposing)
        // {
        //     if (disposing)
        //     {
        //         _animationController?.Dispose();
        //     }
        //     base.Dispose(disposing);
        // }

        protected override void OnWorldChanged(WorldControl newWorld, WorldControl prevWorld)
        {
            if (!ReferenceEquals(newWorld, prevWorld))
            {
                CancelPendingPathRequest();
                _targetPositionDirty = true;
                _pendingTerrainSnap = newWorld is WalkableWorldControl;
                MoveTargetPosition = Vector3.Zero;
                _walkDirection = Vector2.Zero;
            }

            base.OnWorldChanged(newWorld, prevWorld);

            // During initial world construction the terrain may not be ready yet. The scene
            // and map controllers call SnapToTerrainHeight again after initialization.
            if (newWorld is WalkableWorldControl &&
                newWorld.Status == GameControlStatus.Ready &&
                newWorld.Terrain?.Status == GameControlStatus.Ready)
            {
                SnapToTerrainHeight();
            }
            else
            {
                UpdateCameraPosition(Position);
            }
        }
    }
}

using Client.Data.BMD;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Content;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;
using System.Linq;

namespace Client.Main.Objects
{
    public abstract partial class MonsterObject : WalkerObject
    {
        // --- Fields ---
        private int _lastActionForIdleSound = -1;
        private bool _isFading = false;
        private float _fadeTimer = 0f;
        private float _fadeDuration = 3.5f; // longer fade for smoother disappearance
        private bool _isSpawnFadingIn = false;
        private float _spawnFadeInTimer = 0f;
        private float _spawnFadeInDuration = 0.35f;
        private float _startZ;
        private float _fadeGroundZ;
        private const float SinkBelowGround = 30f; // how deep to sink below terrain surface
        // Match S6 NewUINameWindow.cpp: BoundingBoxMax[2] + 60.f
        private const float NameplateHeightOffset = 58f;

        private static ushort s_activeCombatTargetId;
        private static long s_activeCombatTargetUntilTickMs;
        private static bool s_activeCombatTargetIsPrimary;

        public static void NoteCombatTarget(ushort rawOrMaskedId, bool primary = true)
        {
            ushort masked = (ushort)(rawOrMaskedId & 0x7FFF);
            if (masked == 0 || masked == 0x7FFF)
                return;

            long now = System.Environment.TickCount64;
            if (!primary && s_activeCombatTargetId != 0 && s_activeCombatTargetId != masked &&
                s_activeCombatTargetIsPrimary && now < s_activeCombatTargetUntilTickMs)
            {
                // Keep primary single-target lock while the monster is still visually alive
                // (including during pending-death windup before impact); otherwise AoE hit claims the banner.
                if (MuGame.Instance?.ActiveScene?.World is WorldControl w &&
                    w.TryGetWalkerById(s_activeCombatTargetId, out var existing) &&
                    existing is MonsterObject { _isFading: false, Visible: true })
                {
                    return;
                }
            }

            s_activeCombatTargetId = masked;
            s_activeCombatTargetIsPrimary = primary;
            s_activeCombatTargetUntilTickMs = now + 6000;
        }

        private float _healthFraction = 1f;
        private bool _hasHealthFraction;
        private string _cachedDisplayName;

        /// <summary>
        /// Determines whether a blood stain should be spawned when the monster dies.
        /// </summary>
        public bool Blood { get; set; } = true;

        /// <summary>
        /// Last target id received from server animation packets (used for attack effects).
        /// </summary>
        public ushort LastAttackTargetId { get; internal set; }

        /// <summary>
        /// Set of mesh indices that should NOT use blending (equivalent to NoneBlendMesh = true in original code).
        /// </summary>
        public HashSet<int> NoneBlendMeshes { get; set; } = new HashSet<int>();

        /// <summary>
        /// Gets the monster's display name defined by <see cref="NpcInfoAttribute"/>.
        /// </summary>
        /// <summary>
        /// Name shown instead of the monster name: summoned monsters show their owner, players transformed by a
        /// ring keep their character name (original ReceiveCreateSummonViewport / ReceiveCreateTransformViewport).
        /// </summary>
        public string DisplayNameOverride { get; set; }

        /// <summary>True for a player that appears as this monster (transformation ring).</summary>
        public bool IsTransformedPlayer { get; set; }

        /// <summary>Summons use player targeting rules despite using a monster model.</summary>
        public bool IsSummoned { get; set; }

        public override string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(DisplayNameOverride))
                    return DisplayNameOverride;
                if (!string.IsNullOrEmpty(_cachedDisplayName))
                    return _cachedDisplayName;

                var attr = (NpcInfoAttribute)GetType()
                    .GetCustomAttributes(typeof(NpcInfoAttribute), inherit: false)
                    .FirstOrDefault();
                _cachedDisplayName = attr != null
                    ? Localization.Loc.NpcName(attr.TypeId, attr.DisplayName)
                    : Localization.Loc.NpcName(base.DisplayName);
                return _cachedDisplayName;
            }
        }

        // --- Constructors ---
        public MonsterObject() : base()
        {
            Interactive = true;
            // SourceMain5.2 runs at 25 FPS and SetActionSpeed doubles the source speed (2 * 12.5 = 25 FPS).
            // Previously 6f ran monster walk legs at < 48% speed while MoveSpeed translated at 100%, causing sliding.
            AnimationSpeed = 12.5f;
            // Align default monster speed with OpenMU standard 400ms/tile (100 world units / 0.4s = 250f).
            MoveSpeed = 250f;
            // SourceMain5.2 CreateCharacterPointer: o->Scale = 0.9f default for every
            // character/monster; per-monster cases in CreateMonster override it.
            Scale = 0.9f;
        }

        public void StartSpawnFadeIn(float duration = 0.35f)
        {
            if (_isFading || _pendingDeath)
                return;

            _isSpawnFadingIn = true;
            _spawnFadeInTimer = 0f;
            _spawnFadeInDuration = Math.Max(0.12f, duration);
            Alpha = 0.05f;
            Color = new Color(36, 36, 36, 255);
            InvalidateBuffers(MeshDirtyFlags.Material);
        }

        public void StartDeathFade(float duration = 3.5f)
        {
            if (_isFading) return;

            _isSpawnFadingIn = false;

            // Ensure the monster stops moving while the death animation plays
            StopMovement();
            Interactive = false; // prevent dead monsters from blocking selection
            _isFading = true;
            _fadeDuration = Math.Max(1.5f, duration);
            _fadeTimer = 0f;
            _startZ = Position.Z;
            _fadeGroundZ = World?.Terrain?.RequestTerrainHeight(Position.X, Position.Y) ?? _startZ;

            RenderShadow = false;
            var children = Children.GetSnapshotArray();
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i] is ModelObject modelChild)
                    modelChild.RenderShadow = false;
            }

            if (Blood && World != null)
            {
                var stain = new Effects.BloodStainEffect
                {
                    Position = new Vector3(Position.X, Position.Y,
                        World.Terrain.RequestTerrainHeight(Position.X, Position.Y) + Effects.BloodStainEffect.GroundOffset)
                };
                World.Objects.Add(stain);
                _ = stain.Load();
            }
        }

        /// <summary>
        /// Indicates whether the monster is in its death fade stage.
        /// While true the monster should no longer be considered alive.
        /// </summary>
        private bool _pendingDeath;

        /// <summary>
        /// Marks the monster as logically dead immediately when 0x17 arrives so targeting and MU Helper
        /// stop attacking it while the killing projectile finishes its visual flight.
        /// </summary>
        public void MarkPendingDeath()
        {
            if (_pendingDeath)
                return;

            _pendingDeath = true;
            StopMovement();
            Interactive = false;
        }

        /// <summary>
        /// Indicates whether the monster is dead (dying/fading or awaiting projectile impact death).
        /// </summary>
        public bool IsDead => _isFading || _pendingDeath;

        // --- Public Methods ---
        public override void Update(GameTime gameTime)
        {
            bool wasMoving = IsMoving;

            // Smooth spawn fade-in prevents newly spawned/entering-scope monsters from harshly popping in.
            if (_isSpawnFadingIn && !_isFading)
            {
                _spawnFadeInTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;
                float p = MathHelper.Clamp(_spawnFadeInTimer / _spawnFadeInDuration, 0f, 1f);
                Alpha = MathHelper.Lerp(0.05f, 1f, p);
                byte shade = (byte)Math.Clamp((int)MathF.Round(MathHelper.Lerp(36f, 255f, p)), 36, 255);
                Color = new Color(shade, shade, shade, (byte)255);
                InvalidateBuffers(MeshDirtyFlags.Material);
                if (p >= 1f)
                {
                    Alpha = 1f;
                    Color = Color.White;
                    _isSpawnFadingIn = false;
                }
            }

            // Apply fading BEFORE base.Update so buffers/shaders see updated alpha/color this frame
            if (_isFading)
            {
                _fadeTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;
                float p = MathHelper.Clamp(_fadeTimer / _fadeDuration, 0f, 1f);

                // Smooth fade (ease-out)
                float alpha = 1f - p * p; // quadratic ease-out
                Alpha = MathHelper.Clamp(alpha, 0f, 1f);

                // Also darken body color for shader paths that ignore alpha
                byte shade = (byte)(255 * Alpha);
                Color = new Color(shade, shade, shade, (byte)255);
                InvalidateBuffers(MeshDirtyFlags.Material);

                float targetZ = _fadeGroundZ - SinkBelowGround;

                // Start sinking after a short delay for better readability
                const float sinkStart = 0.3f; // start sinking after 30% of fade time
                float sinkP = p <= sinkStart ? 0f : (p - sinkStart) / (1f - sinkStart);
                // Ease-in sink for natural fall
                float sinkEase = sinkP * sinkP;
                float newZ = MathHelper.Lerp(_startZ, targetZ, sinkEase);
                Position = new Vector3(Position.X, Position.Y, newZ);

                if (p >= 1f)
                {
                    _isFading = false;
                    World?.RemoveObject(this);
                    Dispose();
                    return;
                }
            }

            bool attackWasPlaying = _attackSource != AttackSource.None && CurrentAction == (int)_attackAction;
            base.Update(gameTime);
            if (_attackSource != AttackSource.None)
                UpdateAttackAfterAnimation(gameTime, attackWasPlaying);

            // If the monster just stopped moving
            if (wasMoving && !IsMoving && !IsOneShotPlaying)
            {
                // Transition to idle animation if appropriate
                if (CurrentAction == (int)MonsterActionType.Walk ||
                    CurrentAction == (int)MonsterActionType.Run)
                {
                    PlayAction((byte)MonsterActionType.Stop1);
                }

                // Play idle sound once
                if (CurrentAction == (int)MonsterActionType.Stop1 &&
                    _lastActionForIdleSound != CurrentAction)
                {
                    OnIdle();
                    _lastActionForIdleSound = CurrentAction;
                }
            }
            // If the monster just started moving
            else if (!wasMoving && IsMoving)
            {
                bool canOverrideForWalk = !IsOneShotPlaying ||
                    (!IsServerGliding && (CurrentAction == (int)MonsterActionType.Shock || CurrentAction == (int)MonsterActionType.Appear));
                if (!IsDead && canOverrideForWalk &&
                    CurrentAction != (int)MonsterActionType.Walk &&
                    CurrentAction != (int)MonsterActionType.Run)
                {
                    PlayAction((byte)MonsterActionType.Walk);
                }
                OnStartWalk();
                _lastActionForIdleSound = -1;
            }
            // If still moving, ensure the monster never glides in a standing/shock pose
            else if (IsMoving)
            {
                bool canOverrideForWalk = !IsOneShotPlaying ||
                    (!IsServerGliding && (CurrentAction == (int)MonsterActionType.Shock || CurrentAction == (int)MonsterActionType.Appear));
                if (!IsDead && canOverrideForWalk &&
                    CurrentAction != (int)MonsterActionType.Walk &&
                    CurrentAction != (int)MonsterActionType.Run)
                {
                    PlayAction((byte)MonsterActionType.Walk);
                }
                _lastActionForIdleSound = -1;
            }
            // If idle and sound not yet played
            else
            {
                if (!IsDead && !MovementIntent && !IsOneShotPlaying &&
                    (CurrentAction == (int)MonsterActionType.Walk ||
                     CurrentAction == (int)MonsterActionType.Run))
                {
                    PlayAction((byte)MonsterActionType.Stop1);
                }

                if (!IsOneShotPlaying &&
                    CurrentAction == (int)MonsterActionType.Stop1 &&
                    _lastActionForIdleSound != CurrentAction)
                {
                    OnIdle();
                    _lastActionForIdleSound = CurrentAction;
                }
            }
        }

        public override void DrawAfter(GameTime gameTime)
        {
            base.DrawAfter(gameTime);

            if (Visible && BrightOverlay > 0f && Model?.Meshes != null && UsesGoldenMaterial)
                DrawGoldenMaterial();

            DrawNameplate();
        }

        public override void DrawHoverName()
        {
            // Monster nameplates are drawn persistently; skip hover-only name rendering.
        }

        // --- Protected Virtual Methods for Overriding ---

        /// <summary>Called when the spawn appearance animation starts.</summary>
        public virtual void OnAppearAnimationStart()
        {
        }

        /// <summary>
        /// Called when the monster enters idle state.
        /// </summary>
        protected virtual void OnIdle()
        {
            // Base does nothing; override to play idle sound.
        }

        /// <summary>
        /// Called when the monster starts walking.
        /// </summary>
        protected virtual void OnStartWalk()
        {
            // Base does nothing; override to play walk sound.
        }

        /// <summary>
        /// Called when the monster performs an attack.
        /// </summary>
        /// <param name="attackType">Attack variation index.</param>
        public virtual void OnPerformAttack(int attackType = 1)
        {
            _lastActionForIdleSound = -1;
            // Override to play attack sound.
        }

        /// <summary>
        /// Resolves the world position of the last attack target received from
        /// server animation packets; falls back to this monster's position.
        /// </summary>
        protected bool TryGetAttackTargetPosition(out Vector3 targetPosition)
        {
            if (_attackPoint.HasValue)
            {
                targetPosition = _attackPoint.Value;
                return true;
            }

            if (TryGetAttackTarget(out var target))
            {
                targetPosition = target.WorldPosition.Translation;
                return true;
            }

            targetPosition = Position;
            return false;
        }

        protected bool TryGetAttackTarget(out WalkerObject target)
        {
            target = null;
            return LastAttackTargetId != 0 && World is WalkableWorldControl world &&
                   world.TryGetWalkerById(LastAttackTargetId, out target) && target.Visible &&
                   target is not (MonsterObject { IsDead: true } or PlayerObject { IsDead: true });
        }

        /// <summary>
        /// Starts a short bone-to-target magic attack effect using the target id
        /// captured from the server animation packet.
        /// </summary>
        protected void SpawnMagicAttackEffect(
            int[] sourceBones,
            MonsterActionType action,
            Vector3 sourceOffset = default)
        {
            if (World is not WalkableWorldControl world ||
                Status != GameControlStatus.Ready ||
                Model == null)
                return;

            var effect = new Effects.MonsterMagicAttackEffect(
                this,
                sourceBones,
                LastAttackTargetId,
                (int)action,
                sourceOffset);
            world.Objects.Add(effect);
            _ = effect.Load();
        }

        /// <summary>
        /// Called when the monster receives damage.
        /// </summary>
        public virtual void OnReceiveDamage()
        {
            _lastActionForIdleSound = -1;
            // Override to play hit sound.
        }

        /// <summary>
        /// Whether the standard hit-blood burst is spawned when this monster is damaged.
        /// SourceMain5.2 hit-blood loop (ZzzCharacter.cpp:4712) only skips MODEL_GHOST
        /// (the ambient Lorencia ghost), not MODEL_GHOST_MONSTER — monsters keep the burst.
        /// </summary>
        public virtual bool SpawnsHitBlood => true;

        /// <summary>
        /// Spawns the standard blood burst used by the original client when this monster is hit.
        /// Also emits melee impact sparks (SourceMain5.2 CreateSpark on weapon hits).
        /// </summary>
        public void SpawnHitEffect(bool isHeavyHit = false, Vector3? sparkLight = null)
        {
            if (World == null || Status != GameControlStatus.Ready || !SpawnsHitBlood)
                return;

            var effect = new Effects.MonsterHitEffect(Position, Angle);
            World.Objects.Add(effect);
            _ = effect.Load();

            var spark = new Effects.MonsterHitSparkEffect(Position, isHeavyHit, sparkLight);
            World.Objects.Add(spark);
            _ = spark.Load();
        }

        /// <summary>
        /// Minimal health/shield update shim to accept server-provided fractions.
        /// Starts death fade when health reaches zero. Hit reactions are handled by the hit packet.
        /// </summary>
        public void UpdateHealthFractions(float? healthFraction, float? shieldFraction, uint? healthDamage = null, uint? shieldDamage = null)
        {
            if (healthFraction.HasValue)
            {
                float hf = MathHelper.Clamp(healthFraction.Value, 0f, 1f);
                _healthFraction = hf;
                _hasHealthFraction = true;
                if (hf <= 0f)
                {
                    StartDeathFade();
                }
            }
        }

        private void DrawNameplate()
        {
            // Keep the overhead HP bar visible during _pendingDeath while the killing blow is still
            // swinging/flying; only hide it once _isFading starts at the exact visual impact frame.
            if (_isFading || !Visible)
                return;

            string name = DisplayName;
            if (string.IsNullOrWhiteSpace(name))
                return;

            if (IsTransformedPlayer || IsSummoned)
            {
                if (IsMouseHover && OverheadNameplateRenderer.TryProject(BoundingBoxWorld, NameplateHeightOffset, out var friendlyScreen))
                {
                    OverheadNameplateRenderer.EnqueueHoverLabel(friendlyScreen, name, Constants.RENDER_SCALE);
                }
                return;
            }

            // Show compact 8-segment overhead HP bar above damaged/targeted/hovered monsters,
            // plus the monster's name right above the HP bar when hovered or selected as target.
            float? hp = _hasHealthFraction ? _healthFraction : null;
            ushort maskedSelfId = (ushort)(NetworkId & 0x7FFF);
            bool isCombatTarget = maskedSelfId != 0 &&
                                  maskedSelfId == s_activeCombatTargetId &&
                                  System.Environment.TickCount64 <= s_activeCombatTargetUntilTickMs;

            bool isDamaged = _hasHealthFraction && _healthFraction < 0.998f;
            bool showName = IsMouseHover || isCombatTarget;
            bool showBar = OverheadNameplateRenderer.ShowMonsterOverheadBars || isDamaged || showName;
            if (showBar && OverheadNameplateRenderer.TryProject(BoundingBoxWorld, NameplateHeightOffset, out var screen))
            {
                OverheadNameplateRenderer.EnqueueMonsterOverheadBar(
                    screen,
                    hp ?? 1f,
                    Constants.RENDER_SCALE,
                    showName ? name : null,
                    isHovered: IsMouseHover);
            }
        }

        /// <summary>
        /// Called when the monster’s death animation starts.
        /// </summary>
        public virtual void OnDeathAnimationStart()
        {
            _lastActionForIdleSound = -1;
            // Override to play death sound.
        }

        // --- Helper method for setting speed ---
        protected bool IsValidAction(int actionIndex)
        {
            return Model != null
                && Model.Actions != null
                && actionIndex >= 0
                && actionIndex < Model.Actions.Length
                && Model.Actions[actionIndex] != null;
        }

        protected void SetActionSpeed(MonsterActionType actionType, float speed)
        {
            int actionIndex = (int)actionType;
            if (IsValidAction(actionIndex))
            {
                var action = Model.Actions[actionIndex];
                action.PlaySpeed = speed * 2;
            }
            else
            {
                _logger?.LogDebug($"Warning: Cannot set PlaySpeed for action {(MonsterActionType)actionType} ({actionIndex}). Action does not exist or is null.");
            }
        }

        protected internal static BMDTextureAction[] BuildActionArray(
            BMD srcModel,
            int dstCount,
            IReadOnlyDictionary<int, int> map)
        {
            var actions = new BMDTextureAction[dstCount];
            foreach (var kv in map)
            {
                int dst = kv.Key;
                int src = kv.Value;
                if (dst < 0 || dst >= actions.Length ||
                    srcModel.Actions == null || src < 0 || src >= srcModel.Actions.Length)
                    continue;

                var srcAction = srcModel.Actions[src];
                if (srcAction == null)
                    continue;

                // Clone the action to avoid sharing PlaySpeed with player
                // Player's dynamic attack speed modifiers should not affect monsters
                // Use base PlaySpeed values from PlayerObject.InitializeActionSpeeds()
                float basePlaySpeed = GetPlayerActionBaseSpeed(src);
                actions[dst] = new BMDTextureAction
                {
                    NumAnimationKeys = srcAction.NumAnimationKeys,
                    LockPositions = srcAction.LockPositions,
                    Positions = srcAction.Positions, // Array reference is fine, positions don't change
                    PlaySpeed = basePlaySpeed
                };
            }
            return actions;
        }

        /// <summary>
        /// Returns base PlaySpeed for player actions used by monsters.
        /// Values mirror PlayerObject.InitializeActionSpeeds() and base attack speeds.
        /// </summary>
        private static float GetPlayerActionBaseSpeed(int playerActionIndex)
        {
            var action = (PlayerAction)playerActionIndex;

            return action switch
            {
                // Stop animations
                PlayerAction.PlayerStopMale or PlayerAction.PlayerStopFemale => 0.28f,
                PlayerAction.PlayerStopSword => 0.26f,
                PlayerAction.PlayerStopTwoHandSword => 0.24f,
                PlayerAction.PlayerStopSpear => 0.24f,
                PlayerAction.PlayerStopScythe => 0.28f,
                PlayerAction.PlayerStopBow => 0.22f,
                PlayerAction.PlayerStopCrossbow => 0.22f,

                // Walk animations
                PlayerAction.PlayerWalkMale or PlayerAction.PlayerWalkFemale or
                PlayerAction.PlayerWalkSword or PlayerAction.PlayerWalkTwoHandSword or
                PlayerAction.PlayerWalkSpear or PlayerAction.PlayerWalkScythe or
                PlayerAction.PlayerWalkBow or
                PlayerAction.PlayerWalkCrossbow => 0.38f,

                // Run animations
                PlayerAction.PlayerRun or PlayerAction.PlayerRunSword or
                PlayerAction.PlayerRunSpear => 0.34f,

                // Attack animations: base 0.25f (without player's attack speed bonus)
                PlayerAction.PlayerAttackFist => 0.25f,
                PlayerAction.PlayerAttackSwordRight1 or PlayerAction.PlayerAttackSwordRight2 or
                PlayerAction.PlayerAttackSwordLeft1 or PlayerAction.PlayerAttackSwordLeft2 or
                PlayerAction.PlayerAttackTwoHandSword1 or PlayerAction.PlayerAttackTwoHandSword2 or
                PlayerAction.PlayerAttackTwoHandSword3 or PlayerAction.PlayerAttackSpear1 or
                PlayerAction.PlayerAttackScythe1 or PlayerAction.PlayerAttackScythe2 or
                PlayerAction.PlayerAttackScythe3 => 0.25f,
                PlayerAction.PlayerAttackBow or PlayerAction.PlayerAttackCrossbow => 0.30f,

                // Two-handed staff attacks
                PlayerAction.PlayerSkillWeapon1 or PlayerAction.PlayerSkillWeapon2 => 0.29f,

                // Shock
                PlayerAction.PlayerShock => 0.40f,

                // Defense
                PlayerAction.PlayerDefense1 => 0.32f,

                // Die
                PlayerAction.PlayerDie1 or PlayerAction.PlayerDie2 => 0.45f,

                // Appear/ComeUp
                PlayerAction.PlayerComeUp => 0.40f,

                // Default fallback for any other action
                _ => 0.30f
            };
        }

        protected internal static BMDTextureBone[] BuildBoneArray(
            BMD srcModel,
            int actionCount,
            IReadOnlyDictionary<int, int> map)
        {
            var bones = new BMDTextureBone[srcModel.Bones.Length];

            for (int i = 0; i < bones.Length; i++)
            {
                var src = srcModel.Bones[i];
                if (ReferenceEquals(src, BMDTextureBone.Dummy))
                {
                    bones[i] = BMDTextureBone.Dummy;
                    continue;
                }

                var matrices = new BMDBoneMatrix[actionCount];
                foreach (var kv in map)
                {
                    int dst = kv.Key;
                    int srcIdx = kv.Value;
                    if (dst >= 0 && dst < matrices.Length &&
                        src.Matrixes != null && srcIdx >= 0 && srcIdx < src.Matrixes.Length)
                        matrices[dst] = src.Matrixes[srcIdx];
                }

                bones[i] = new BMDTextureBone
                {
                    Name = src.Name,
                    Parent = src.Parent,
                    Matrixes = matrices
                };
            }

            return bones;
        }

        protected new ILogger _logger = ModelObject.AppLoggerFactory?.CreateLogger<MonsterObject>();

        /// <summary>
        /// Override to support NoneBlendMeshes functionality from original code.
        /// </summary>
        protected override bool IsBlendMesh(int mesh)
        {
            // If mesh is in NoneBlendMeshes set, it should NOT use blending
            if (NoneBlendMeshes.Contains(mesh))
                return false;

            // Otherwise use the base implementation
            return base.IsBlendMesh(mesh);
        }

        // --- SourceMain5.2 bright/chrome body passes ---

        private static readonly Vector3 GoldenBodyTint = new(1f, 0.52f, 0.15f);
        private bool _hasGoldenOverlay;
        private bool UsesGoldenMaterial => _hasGoldenOverlay && GraphicsManager.Instance.ItemMaterialEffect != null;

        /// <summary>
        /// Golden monsters use a gold-tinted metal pass and an animated chrome pass.
        /// Golden Titan and Golden Soldier use only the metal pass with Shiny02.
        /// </summary>
        protected void ApplyGoldenOverlay(bool metalOnly = false)
        {
            _hasGoldenOverlay = true;
            BrightOverlay = 1f;
            BrightOverlayTexturePath = metalOnly ? "Effect/Shiny02.jpg" : "Effect/Shiny01.jpg";
            BrightOverlayTint = new Vector3(1f, 0.5f, 0f);
            BrightOverlayTexturePath2 = metalOnly ? null : "Effect/Chrome01.jpg";
            BrightOverlayTint2 = BrightOverlayTint;
        }

        private Texture2D _brightOverlayTexture;

        /// <summary>
        /// When greater than zero, all visible meshes are redrawn additively after the main
        /// pass — approximates SourceMain5.2 RENDER_BRIGHT / RENDER_CHROME | RENDER_BRIGHT
        /// body passes (RenderCharacter golden-monster block, White Wizard, etc.).
        /// </summary>
        public float BrightOverlay { get; set; } = 0f;

        private static readonly Dictionary<Type, bool> DrawOverrideByType = new();

        /// <summary>
        /// The walker crowd instancing batch draws only the body meshes and skips <see cref="Draw"/>. Monsters with
        /// extra passes there (the golden / chrome <see cref="BrightOverlay"/> passes, or a subclass overriding
        /// Draw such as the Blood Castle statues) must be drawn one by one, otherwise the passes appear only when
        /// instancing is off, e.g. during the death animation.
        /// </summary>
        internal bool RequiresPerObjectDraw
        {
            get
            {
                if (BrightOverlay > 0f)
                    return true;

                Type type = GetType();
                lock (DrawOverrideByType)
                {
                    if (!DrawOverrideByType.TryGetValue(type, out bool overrides))
                    {
                        overrides = type.GetMethod(nameof(Draw), new[] { typeof(GameTime) })?.DeclaringType != typeof(MonsterObject);
                        DrawOverrideByType[type] = overrides;
                    }

                    return overrides;
                }
            }
        }

        /// <summary>
        /// Color tint applied during the BrightOverlay pass — SourceMain5.2
        /// glColor(BodyLight) on RENDER_CHROME/BRIGHT body passes
        /// (ZzzObject.cpp RenderPartObjectBodyColor + PartObjectColor).
        /// </summary>
        public Vector3 BrightOverlayTint { get; set; } = Vector3.One;

        /// <summary>
        /// Optional texture replacing mesh textures during the overlay pass
        /// (RENDER_CHROME uses BITMAP_CHROME, RENDER_METAL uses BITMAP_SHINY).
        /// </summary>
        public string BrightOverlayTexturePath { get; set; }

        /// <summary>Tint for the second overlay pass (BrightOverlayTexturePath2).</summary>
        public Vector3 BrightOverlayTint2 { get; set; } = Vector3.One;

        /// <summary>
        /// Optional second overlay texture drawn as another additive pass right after
        /// the first (e.g. DRAKAN renders CHROME|BRIGHT and then CHROME2|LIGHTMAP).
        /// </summary>
        public string BrightOverlayTexturePath2 { get; set; }

        private Texture2D _brightOverlayTexture2;

        public override async Task LoadContent()
        {
            await base.LoadContent();
            ApplyDefaultMonsterActionSpeeds();

            if (!string.IsNullOrEmpty(BrightOverlayTexturePath))
                _brightOverlayTexture = await TextureLoader.Instance.PrepareAndGetTexture(BrightOverlayTexturePath);
            if (!string.IsNullOrEmpty(BrightOverlayTexturePath2))
                _brightOverlayTexture2 = await TextureLoader.Instance.PrepareAndGetTexture(BrightOverlayTexturePath2);
        }

        private void ApplyDefaultMonsterActionSpeeds()
        {
            // Only apply SourceMain5.2 defaults to standard monster BMDs using 12.5f base speed
            // (skip Player.bmd-based monsters with AnimationSpeed == 25f and subclasses that already set PlaySpeed).
            if (Model?.Actions == null || MathF.Abs(AnimationSpeed - 12.5f) > 0.05f)
                return;

            void TryDefault(MonsterActionType actionType, float sourceSpeed)
            {
                int idx = (int)actionType;
                if (IsValidAction(idx) && MathF.Abs(Model.Actions[idx].PlaySpeed - 1f) < 0.001f)
                {
                    Model.Actions[idx].PlaySpeed = sourceSpeed * 2f;
                }
            }

            TryDefault(MonsterActionType.Stop1, 0.25f);
            TryDefault(MonsterActionType.Stop2, 0.20f);
            TryDefault(MonsterActionType.Walk, 0.34f);
            TryDefault(MonsterActionType.Attack1, 0.33f);
            TryDefault(MonsterActionType.Attack2, 0.33f);
            TryDefault(MonsterActionType.Shock, 0.50f);
            TryDefault(MonsterActionType.Die, 0.55f);
            TryDefault(MonsterActionType.Appear, 0.30f);
            TryDefault(MonsterActionType.Run, 0.34f);
        }

        public override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);

            if (BrightOverlay > 0f && !Hidden && Model?.Meshes != null && !UsesGoldenMaterial)
                DrawBrightOverlayPass();
        }

        protected override Vector3 GetMeshBodyLight(int mesh)
        {
            Vector3 bodyLight = base.GetMeshBodyLight(mesh);
            return _hasGoldenOverlay ? bodyLight * GoldenBodyTint : bodyLight;
        }

        public override void DrawModel(bool isAfterDraw)
        {
            // The lit shader uses MaterialTint in place of the CPU vertex color.
            var tintParam = _hasGoldenOverlay
                ? GraphicsManager.Instance.DynamicLightingEffect?.Parameters["MaterialTint"]
                : null;
            if (tintParam == null)
            {
                base.DrawModel(isAfterDraw);
                return;
            }

            Vector3 previousTint = tintParam.GetValueVector3();
            tintParam.SetValue(GoldenBodyTint);
            try
            {
                base.DrawModel(isAfterDraw);
            }
            finally
            {
                tintParam.SetValue(previousTint);
            }
        }

        private void DrawGoldenMaterial()
        {
            var previousBlendState = GraphicsDevice.BlendState;
            var previousRasterizerState = GraphicsDevice.RasterizerState;
            bool skipBlendMeshes = LowQuality && !RenderPolicy.PreserveBlendMeshesInLowQuality;

            try
            {
                // DrawAfter submits the cutout and blend meshes before their gold reflections.
                for (int meshIndex = 0; meshIndex < Model.Meshes.Length; meshIndex++)
                {
                    if (skipBlendMeshes && IsBlendMesh(meshIndex))
                        continue;

                    if (_brightOverlayTexture != null)
                        DrawMeshItemOverlay(meshIndex, ItemOverlayMode.Metal, BrightOverlayTint, _brightOverlayTexture);
                    if (_brightOverlayTexture2 != null)
                        DrawMeshItemOverlay(meshIndex, ItemOverlayMode.Chrome, BrightOverlayTint2, _brightOverlayTexture2);
                }
            }
            finally
            {
                GraphicsDevice.BlendState = previousBlendState;
                GraphicsDevice.RasterizerState = previousRasterizerState;
            }
        }

        private void DrawBrightOverlayPass()
        {
            var previousBlendState = BlendState;
            BlendState = Blendings.OneOneAdditive;

            // SourceMain5.2 tints chrome passes via glColor(BodyLight). The port's
            // DynamicLighting shader multiplies by the MaterialTint uniform instead.
            var tintParam = GraphicsManager.Instance.DynamicLightingEffect?.Parameters["MaterialTint"];

            try
            {
                for (int meshIndex = 0; meshIndex < Model.Meshes.Length; meshIndex++)
                {
                    if (HiddenMesh == meshIndex || HiddenMesh == -2 || !ShouldRenderMesh(meshIndex))
                        continue;

                    Texture2D originalTexture = GetMeshTexture(meshIndex);
                    try
                    {
                        if (_brightOverlayTexture != null)
                        {
                            tintParam?.SetValue(BrightOverlayTint);
                            SetMeshTextureOverride(meshIndex, _brightOverlayTexture);
                            DrawMesh(meshIndex);
                        }
                        else if (originalTexture != null)
                        {
                            tintParam?.SetValue(BrightOverlayTint);
                            DrawMesh(meshIndex);
                        }

                        if (_brightOverlayTexture2 != null)
                        {
                            tintParam?.SetValue(BrightOverlayTint2);
                            SetMeshTextureOverride(meshIndex, _brightOverlayTexture2);
                            DrawMesh(meshIndex);
                        }
                    }
                    finally
                    {
                        if (_brightOverlayTexture != null || _brightOverlayTexture2 != null)
                        {
                            if (originalTexture != null)
                                SetMeshTextureOverride(meshIndex, originalTexture);
                            else
                                ClearMeshTextureOverride(meshIndex);
                        }
                    }
                }
            }
            finally
            {
                tintParam?.SetValue(Vector3.One);
                BlendState = previousBlendState;
            }
        }
    }
}

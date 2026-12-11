#nullable enable
using Client.Data.BMD;
using Client.Data.ATT;
using Client.Main.Content;
using Client.Main.Controls;
using Client.Main.Controllers;
using Client.Main.Core.Models;
using Client.Main.Core.Utilities;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Objects.Effects;
using Client.Main.Objects.Player;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Client.Main.Objects.Pets
{
    public enum FlyingHelperKind
    {
        None = -1,
        GuardianAngel = 0,
        Imp = 1,
        DarkRaven = 2,
        Demon = 3,
        SpiritOfGuardian = 4,
        Rudolph = 5,
        Panda = 6,
        PetUnicorn = 7,
        Skeleton = 8
    }

    public enum DarkRavenCommandMode
    {
        Follow = 0,
        AutoAttack = 1,
        AttackWithCharacter = 2,
        AttackTarget = 3
    }

    public enum DarkRavenAttackKind
    {
        SingleTarget = 0,
        Range = 1
    }

    /// <summary>
    /// Guardian Angel flies independently around its owner. Imp keeps its own animated BMD pose,
    /// but follows the player's right shoulder. Dark Raven follows the original DarkSpirit
    /// flight/stand state machine and emits its blue bone sparks.
    /// </summary>
    public sealed class FlyingHelperObject : ModelObject
    {
        private const string GuardianModelPath = "Player/Helper01.bmd";
        private const string ImpModelPath = "Player/Helper02.bmd";
        private const string DarkRavenModelPath = "Skill/DarkSpirit.bmd";
        private const string DemonModelPath = "Item/demon.bmd";
        // Authentic S6 Spirit of Guardian (13:65) model is Item/maria.bmd (smartangel02.jpg + smartangel01.tga).
        private const string SpiritOfGuardianModelPath = "Item/maria.bmd";
        private const string RudolphModelPath = "Item/xmas_deer.bmd";
        private const string PandaModelPath = "Item/PandaPet.bmd";
        private const string PetUnicornModelPath = "Item/pet_unicorn.bmd";
        private const string SkeletonPetModelPath = "Item/skeletonpet.bmd";
        private const string DarkRavenRushSoundPath = "Sound/DSpirit_Rush.wav";
        private const string DarkRavenMissileSoundPath = "Sound/DSpirit_Missile.wav";
        private const string SparkTexturePath = "Effect/Spark01.jpg";
        private const string LightTexturePath = "Effect/flare01.jpg";
        private const string PandaLeafTexturePath = "Effect/Leaf_panda.OZJ";

        private const float LegacyStepSeconds = 1f / 25f;
        // ModelObject advances BMD frames in real-time units. The previous 12.5 fps port was
        // visibly 2-3x faster than the classic helper wing cycle, so keep the helper animation
        // at a deliberately slower 5 frames per second.
        private const float HelperWingAnimationSpeed = 5f;
        private const float GuardianWorldScale = 0.65f;
        private const float GuardianCharacterSceneScale = 0.78f;
        private const float ImpWorldScale = 0.5f;
        private const float ImpCharacterSceneScale = 0.6f;
        // SourceMain's CreatePetPointer initializes DarkSpirit at scale 0.7.
        private const float DarkRavenWorldScale = 0.7f;
        private const float DarkRavenCharacterSceneScale = 0.7f;
        // Scales calibrated against posed BMD frame-0 bounds (Player height ~170 units) and S6 live appearance:
        private const float DemonWorldScale = 0.28f;
        private const float DemonCharacterSceneScale = 0.31f;
        private const float SpiritOfGuardianWorldScale = 0.62f;
        private const float SpiritOfGuardianCharacterSceneScale = 0.68f;
        private const float RudolphWorldScale = 0.85f;
        private const float RudolphCharacterSceneScale = 0.92f;
        private const float PandaWorldScale = 1.15f;
        private const float PandaCharacterSceneScale = 1.25f;
        private const float PetUnicornWorldScale = 0.68f;
        private const float PetUnicornCharacterSceneScale = 0.74f;
        private const float SkeletonPetWorldScale = 0.44f;
        private const float SkeletonPetCharacterSceneScale = 0.48f;
        private const float DarkRavenAnimationSpeed = 10f;
        private const float DarkRavenStartHeight = 300f;
        private const float DarkRavenFlightHeight = 250f;
        private const float DarkRavenStandAngleOffset = -2.0943952f;
        private const float DarkRavenSkillSpinRadiansPerFrame = 0.7853982f;
        private const int DarkRavenStandBoneIndex = 37;
        private const int DarkRavenSparkBoneCount = 66;
        private const int DarkRavenAttackBoneCount = 66;
        private const ushort NoDarkRavenTarget = 0xFFFF;
        private const int MaxLegacyStepsPerFrame = 5;
        private const float FlyRange = 150f;
        private const int MaxSparks = 128;
        private const int MaxBillboardQuads = MaxSparks + 1;

        private readonly Random _random = new();
        private readonly SemaphoreSlim _modelApplyGate = new(1, 1);
        private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];
        private bool _sparksUsed;
        private readonly VertexPositionColorTexture[] _billboardVertices =
            new VertexPositionColorTexture[MaxBillboardQuads * 4];
        private static readonly short[] BillboardIndices = QuadIndexCache.Get(MaxBillboardQuads);

        private FlyingHelperKind _kind = FlyingHelperKind.None;
        private int _modelRequestVersion;
        private bool _spawnInitialized;
        private bool _modelContentReady;
        private bool _hasPendingKind;
        private FlyingHelperKind _pendingKind;
        private Vector3 _previousSimulationPosition;
        private Vector3 _simulationPosition;
        private float _simulationYaw;
        private float _localSpeed;
        private float _verticalSpeed;
        private float _legacyAccumulator;
        private float _s6OrbitPhase;
        private int _s6ParticleTick;
        private DarkRavenMotion _darkRavenMotion = DarkRavenMotion.Flying;
        private float _darkRavenLandingSpeed;
        private DarkRavenCommandMode _darkRavenCommandMode = DarkRavenCommandMode.Follow;
        private ushort _darkRavenCommandTargetId = NoDarkRavenTarget;
        private DarkRavenAttackKind? _darkRavenAttackKind;
        private ushort _darkRavenAttackTargetId = NoDarkRavenTarget;
        private int _darkRavenAttackTime;
        private bool _darkRavenAttackFlashSpawned;

        // S6 Zen-collecting pet AI (Rudolph, Panda, Unicorn, Skeleton): visibly fly/run to ground Zen before picking up.
        private const float PetZenSearchRadiusWorld = 9.0f * Constants.TERRAIN_SCALE;
        private const float PetZenPickupArriveRadiusWorld = 62f;
        private const long PetZenPerDropCooldownMs = 1500;
        private const long PetZenGlobalThrottleMs = 180;
        private ushort _zenTargetRawId;
        private long _nextZenPickupSendMs;
        private readonly Dictionary<ushort, long> _zenPickupCooldowns = new(16);
        private static long s_lastPetZenPickupMs;

        public static bool WasRecentPetZenPickup(long windowMs = 3500)
        {
            long last = Volatile.Read(ref s_lastPetZenPickupMs);
            return last > 0 && Environment.TickCount64 - last <= windowMs;
        }

        private const int ImpLinkBoneIndex = 34;
        private static readonly Vector3 ImpLinkOffset = new(20f, 0f, 0f);

        private BasicEffect? _billboardEffect;
        private Texture2D? _sparkTexture;
        private Texture2D? _lightTexture;
        private Texture2D? _pandaLeafTexture;
        private bool _ownsSparkTexture;
        private bool _ownsLightTexture;

        public FlyingHelperKind Kind => _kind;
        public DarkRavenCommandMode CommandMode => _darkRavenCommandMode;
        public ushort CommandTargetId => _darkRavenCommandTargetId;

        protected override bool RequiresPerFrameAnimation => true;
        protected override bool PreserveBlendMeshesInLowQuality => true;
        // Helper01/02 are legacy flying-effect models. The inventory preview renders them
        // correctly with CPU geometry and culling disabled, while the generic world GPU/culling
        // path can reject their entire mesh. Keep these two models on the compatibility path.
        protected override bool AllowGpuSkinning => false;
        protected override bool AllowDynamicLightingShader => false;
        protected override bool ForceTwoSidedMeshes => true;

        protected override bool ShouldRenderMesh(int meshIndex)
        {
            // SourceMain renders DarkSpirit's base mesh (2) together with its effect mesh (3)
            // for the default pet level. Keep alternate data packs with fewer meshes usable.
            if (_kind != FlyingHelperKind.DarkRaven || Model?.Meshes == null || Model.Meshes.Length < 4)
                return true;

            return meshIndex == 2 || meshIndex == 3;
        }

        public FlyingHelperObject()
        {
            Hidden = true;
            RenderShadow = false;
            IsTransparent = true;
            AffectedByTransparency = true;
            BlendState = BlendState.AlphaBlend;
            BlendMeshState = Blendings.OneOneAdditive;
            DepthState = DepthStencilState.DepthRead;
            BlendMesh = -1;
            Alpha = 0f;
            Light = new Vector3(3f, 3f, 3f);
            LightEnabled = true;
            Scale = ImpWorldScale;
            CurrentAction = 0;
            AnimationSpeed = HelperWingAnimationSpeed;
            ContinuousAnimation = true;
            LinkParentAnimation = false;
            ParentBoneLink = -1;
            BoundingBoxLocal = new BoundingBox(
                new Vector3(-80f, -80f, -80f),
                new Vector3(80f, 80f, 120f));

        }

        public void SetDarkRavenCommand(DarkRavenCommandMode mode, ushort targetId)
        {
            if (_kind != FlyingHelperKind.DarkRaven ||
                (int)mode < (int)DarkRavenCommandMode.Follow ||
                (int)mode > (int)DarkRavenCommandMode.AttackTarget)
            {
                return;
            }

            _darkRavenCommandMode = mode;
            _darkRavenCommandTargetId = mode == DarkRavenCommandMode.AttackTarget
                ? targetId
                : NoDarkRavenTarget;
        }

        public void StartDarkRavenAttack(DarkRavenAttackKind attackKind, ushort targetId)
        {
            if (_kind != FlyingHelperKind.DarkRaven ||
                Status != GameControlStatus.Ready ||
                _darkRavenMotion != DarkRavenMotion.Flying)
            {
                return;
            }

            _darkRavenAttackKind = attackKind;
            _darkRavenAttackTargetId = targetId;
            _darkRavenAttackTime = 0;
            _darkRavenAttackFlashSpawned = false;
            SetDarkRavenAnimation(3);
            SoundController.Instance.PlayBuffer(
                attackKind == DarkRavenAttackKind.Range
                    ? DarkRavenMissileSoundPath
                    : DarkRavenRushSoundPath);
        }

        public override async Task Load()
        {
            await base.Load();

            // ModelObject.LoadContent() treats a null model as a valid ready state. Equipment
            // updates can arrive while the outer WorldObject.Load() is still in progress, so the
            // helper kind must be applied only after the complete child lifecycle has finished.
            if (Status == GameControlStatus.Ready && _hasPendingKind)
            {
                FlyingHelperKind pendingKind = _pendingKind;
                _hasPendingKind = false;
                await SetKindAsync(pendingKind);
            }
        }

        public async Task SetKindAsync(FlyingHelperKind kind)
        {
            int requestVersion = Interlocked.Increment(ref _modelRequestVersion);

            if (IsDisposeRequested || Status == GameControlStatus.Disposed)
                return;

            // Parent and child content loads run concurrently. Defer equipment changes until the
            // complete WorldObject.Load() has finished, not merely until a null-model content pass
            // temporarily reports Ready.
            if ((Status is GameControlStatus.NonInitialized or GameControlStatus.Initializing) ||
                IsLoadInProgress)
            {
                _pendingKind = kind;
                _hasPendingKind = true;
                return;
            }

            _hasPendingKind = false;

            BMD? model = null;
            if (kind != FlyingHelperKind.None)
            {
                if (_kind == kind && Model != null && _modelContentReady)
                    return;

                string primaryPath = kind switch
                {
                    FlyingHelperKind.GuardianAngel => GuardianModelPath,
                    FlyingHelperKind.Imp => ImpModelPath,
                    FlyingHelperKind.DarkRaven => DarkRavenModelPath,
                    FlyingHelperKind.Demon => DemonModelPath,
                    FlyingHelperKind.SpiritOfGuardian => SpiritOfGuardianModelPath,
                    FlyingHelperKind.Rudolph => RudolphModelPath,
                    FlyingHelperKind.Panda => PandaModelPath,
                    FlyingHelperKind.PetUnicorn => PetUnicornModelPath,
                    FlyingHelperKind.Skeleton => SkeletonPetModelPath,
                    _ => string.Empty
                };

                model = await PrepareModelWithFallbackAsync(primaryPath, kind);
                if (requestVersion != Volatile.Read(ref _modelRequestVersion))
                    return;
            }

            await ApplyResolvedKindOnMainThreadAsync(kind, model, requestVersion);
        }

        private Task ApplyResolvedKindOnMainThreadAsync(
            FlyingHelperKind kind,
            BMD? model,
            int requestVersion)
        {
            if (MuGame.IsMainThread)
                return ApplyResolvedKindAsync(kind, model, requestVersion);

            var completion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            MuGame.ScheduleOnMainThread(async () =>
            {
                try
                {
                    await ApplyResolvedKindAsync(kind, model, requestVersion);
                    completion.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            }, MainThreadDispatcher.WorkPriority.High, "FlyingHelper.ApplyModel");

            return completion.Task;
        }

        private async Task ApplyResolvedKindAsync(
            FlyingHelperKind requestedKind,
            BMD? resolvedModel,
            int requestVersion)
        {
            await _modelApplyGate.WaitAsync();
            try
            {
                if (requestVersion != Volatile.Read(ref _modelRequestVersion) ||
                    IsDisposeRequested || Status == GameControlStatus.Disposed)
                {
                    return;
                }

                // Assigning Model while Ready starts an unobserved fire-and-forget reload in the
                // base property setter. Put the helper into Initializing and perform exactly one
                // awaited model-content pass, so meshes, textures, bone matrices and buffers are
                // ready before the object becomes visible.
                Status = GameControlStatus.Initializing;
                Hidden = true;
                _modelContentReady = false;
                _spawnInitialized = false;
                ClearSparks();
                ClearDarkRavenAttack();

                _kind = resolvedModel == null ? FlyingHelperKind.None : requestedKind;
                Model = resolvedModel;
                bool isS6Pet = IsS6XShopPet(_kind);
                IsTransparent = !isS6Pet;
                DepthState = isS6Pet ? DepthStencilState.Default : DepthStencilState.DepthRead;
                // S6 additive glow meshes:
                // - GuardianAngel: texture slot 1 (fairy2.jpg)
                // - Rudolph (xmas_deer.bmd): texture slot 0 (FLARERED.JPG glowing red nose!)
                // - PetUnicorn (pet_unicorn.bmd): texture slot 2 (mu_rgb_lights.jpg rainbow aura!)
                BlendMesh = _kind switch
                {
                    FlyingHelperKind.GuardianAngel => 1,
                    FlyingHelperKind.Rudolph => 0,
                    FlyingHelperKind.PetUnicorn => 2,
                    _ => -1
                };
                BlendMeshLight = _kind is FlyingHelperKind.Rudolph or FlyingHelperKind.PetUnicorn ? 1.45f : 1f;
                // SourceMain's DarkSpirit pointer explicitly disables its cast shadow.
                RenderShadow = IsGroundCompanion(_kind);
                Alpha = 0f;
                CurrentAction = 0;
                AnimationSpeed = HelperWingAnimationSpeed;
                Scale = GetWorldScale(requestedKind);
                _darkRavenMotion = DarkRavenMotion.Flying;
                _darkRavenCommandMode = DarkRavenCommandMode.Follow;
                _darkRavenCommandTargetId = NoDarkRavenTarget;
                Light = _kind switch
                {
                    FlyingHelperKind.DarkRaven => new Vector3(0.5f, 0.5f, 0.5f),
                    FlyingHelperKind.Demon => new Vector3(1.65f, 1.05f, 1.05f),
                    FlyingHelperKind.SpiritOfGuardian => new Vector3(1.45f, 1.75f, 1.95f),
                    FlyingHelperKind.Skeleton => new Vector3(1.30f, 1.48f, 1.60f),
                    FlyingHelperKind.PetUnicorn => new Vector3(1.35f, 1.38f, 1.45f),
                    FlyingHelperKind.Rudolph => new Vector3(1.25f, 1.22f, 1.20f),
                    FlyingHelperKind.Panda => new Vector3(1.22f, 1.22f, 1.22f),
                    _ => new Vector3(3f, 3f, 3f)
                };

                // Load only the ModelObject content here. Billboard resources belong to the helper
                // itself and were already initialized by the normal child Load() lifecycle.
                await base.LoadContent();
                ConfigureWingAnimation();

                bool stillCurrent = requestVersion == Volatile.Read(ref _modelRequestVersion);
                _modelContentReady = stillCurrent && resolvedModel != null && Model == resolvedModel;
                Hidden = !_modelContentReady;
                Status = GameControlStatus.Ready;
            }
            catch
            {
                _kind = FlyingHelperKind.None;
                _modelContentReady = false;
                _spawnInitialized = false;
                Hidden = true;
                Model = null;
                Status = GameControlStatus.Error;
                throw;
            }
            finally
            {
                _modelApplyGate.Release();
            }

            // A newer equipment update may have arrived while this model was loading. Apply only
            // the final requested helper after the current content pass has fully completed.
            if (_hasPendingKind && Status == GameControlStatus.Ready)
            {
                FlyingHelperKind pendingKind = _pendingKind;
                _hasPendingKind = false;
                await SetKindAsync(pendingKind);
            }
        }

        public override async Task LoadContent()
        {
            await base.LoadContent();

            if (_sparkTexture == null || _sparkTexture.IsDisposed)
            {
                _sparkTexture = await PrepareTextureAsync(SparkTexturePath);
                if (_sparkTexture == null)
                {
                    await MuGame.YieldToNextFrameAsync("FlyingHelper.SparkTexture");
                    _sparkTexture = CreateRadialTexture(GraphicsDevice, 32, 2.8f);
                    _ownsSparkTexture = true;
                }
            }

            if (_lightTexture == null || _lightTexture.IsDisposed)
            {
                _lightTexture = await PrepareTextureAsync(LightTexturePath);
                if (_lightTexture == null)
                {
                    await MuGame.YieldToNextFrameAsync("FlyingHelper.LightTexture");
                    _lightTexture = CreateRadialTexture(GraphicsDevice, 64, 2.2f);
                    _ownsLightTexture = true;
                }
            }

            if (_pandaLeafTexture == null || _pandaLeafTexture.IsDisposed)
            {
                _pandaLeafTexture = await PrepareTextureAsync(PandaLeafTexturePath);
            }

            if (_billboardEffect == null && !MuGame.IsMainThread)
                await MuGame.YieldToNextFrameAsync("FlyingHelper.BillboardEffect");

            _billboardEffect ??= new BasicEffect(GraphicsDevice)
            {
                TextureEnabled = true,
                VertexColorEnabled = true,
                LightingEnabled = false,
                FogEnabled = false,
                World = Matrix.Identity
            };
        }

        public override void Update(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || Parent is not PlayerObject owner)
                return;

            bool blocked = _kind == FlyingHelperKind.None ||
                           Model == null ||
                           !_modelContentReady ||
                           owner.Hidden ||
                           owner.World == null ||
                           IsChaosCastleMap(owner.World.WorldIndex);

            if (blocked)
            {
                Hidden = true;
                _spawnInitialized = false;
                ClearSparks();
                return;
            }

            if (!_spawnInitialized)
                InitializeSpawn(owner);

            Hidden = false;
            bool characterScene = MuGame.Instance.ActiveScene is SelectCharacterScene;
            Scale = characterScene
                ? GetCharacterSceneScale(_kind)
                : GetWorldScale(_kind);

            float elapsed = MathHelper.Clamp(
                (float)gameTime.ElapsedGameTime.TotalSeconds,
                0f,
                LegacyStepSeconds * MaxLegacyStepsPerFrame);

            _legacyAccumulator += elapsed;
            int steps = 0;
            while (_legacyAccumulator >= LegacyStepSeconds && steps < MaxLegacyStepsPerFrame)
            {
                TickLegacy(owner);
                _legacyAccumulator -= LegacyStepSeconds;
                steps++;
            }

            if (steps == MaxLegacyStepsPerFrame)
                _legacyAccumulator = MathF.Min(_legacyAccumulator, LegacyStepSeconds);

            if (_kind == FlyingHelperKind.Imp)
            {
                UpdateImpShoulderTransform(owner);
            }
            else if (_kind == FlyingHelperKind.DarkRaven)
            {
                UpdateDarkRavenTransform(owner);
            }
            else
            {
                float interpolation = MathHelper.Clamp(_legacyAccumulator / LegacyStepSeconds, 0f, 1f);
                Position = Vector3.Lerp(_previousSimulationPosition, _simulationPosition, interpolation);
                Angle = new Vector3(0f, 0f, _simulationYaw);
            }

            base.Update(gameTime);
        }

        public override void DrawAfter(GameTime gameTime)
        {
            base.DrawAfter(gameTime);

            if (!Visible ||
                (_kind != FlyingHelperKind.GuardianAngel &&
                 _kind != FlyingHelperKind.DarkRaven &&
                 !IsS6XShopPet(_kind)) ||
                _billboardEffect == null || Parent is not PlayerObject owner)
            {
                return;
            }

            float inheritedAlpha = MathHelper.Clamp(TotalAlpha, 0f, 1f);
            if (inheritedAlpha <= 0.01f)
                return;

            BlendState previousBlend = GraphicsDevice.BlendState;
            DepthStencilState previousDepth = GraphicsDevice.DepthStencilState;
            RasterizerState previousRasterizer = GraphicsDevice.RasterizerState;
            SamplerState previousSampler = GraphicsDevice.SamplerStates[0];

            try
            {
                GraphicsDevice.BlendState = Blendings.OneOneAdditive;
                GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
                GraphicsDevice.RasterizerState = RasterizerState.CullNone;
                GraphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;

                _billboardEffect.World = Matrix.Identity;
                _billboardEffect.View = Camera.Instance.View;
                _billboardEffect.Projection = Camera.Instance.Projection;

                if (_kind == FlyingHelperKind.GuardianAngel)
                {
                    DrawGuardianGlow(inheritedAlpha);
                    if (owner.TotalAlpha >= 0.8f)
                        DrawGuardianSparks(inheritedAlpha);
                }
                else if (_kind == FlyingHelperKind.SpiritOfGuardian)
                {
                    DrawTintedAura(inheritedAlpha, new Vector3(0.42f, 0.82f, 1.0f), 46f, 44f * Scale);
                    if (owner.TotalAlpha >= 0.8f)
                        DrawSparks(inheritedAlpha, new Vector3(0.58f, 0.88f, 1.0f), 1.35f);
                }
                else if (_kind == FlyingHelperKind.Demon)
                {
                    DrawTintedAura(inheritedAlpha, new Vector3(0.95f, 0.22f, 0.08f), 54f, 130f * Scale);
                    if (owner.TotalAlpha >= 0.8f)
                        DrawSparks(inheritedAlpha, new Vector3(1.0f, 0.34f, 0.10f), 1.55f);
                }
                else if (_kind == FlyingHelperKind.Skeleton)
                {
                    DrawTintedAura(inheritedAlpha, new Vector3(0.36f, 0.78f, 0.98f), 44f, 82f * Scale);
                    if (owner.TotalAlpha >= 0.8f)
                        DrawSparks(inheritedAlpha, new Vector3(0.48f, 0.86f, 1.0f), 1.30f);
                }
                else if (_kind == FlyingHelperKind.PetUnicorn)
                {
                    DrawTintedAura(inheritedAlpha, new Vector3(0.75f, 0.82f, 1.0f), 40f, 48f * Scale);
                    if (owner.TotalAlpha >= 0.8f)
                        DrawSparks(inheritedAlpha, new Vector3(0.85f, 0.88f, 1.0f), 1.15f);
                }
                else if (_kind == FlyingHelperKind.Rudolph)
                {
                    if (owner.TotalAlpha >= 0.8f)
                        DrawSparks(inheritedAlpha, new Vector3(1.0f, 0.78f, 0.50f), 1.05f);
                }
                else if (_kind == FlyingHelperKind.Panda)
                {
                    if (owner.TotalAlpha >= 0.8f)
                        DrawPandaLeaves(inheritedAlpha);
                }
                else if (owner.TotalAlpha >= 0.8f)
                {
                    DrawDarkRavenSparks(inheritedAlpha);
                }
            }
            finally
            {
                GraphicsDevice.BlendState = previousBlend;
                GraphicsDevice.DepthStencilState = previousDepth;
                GraphicsDevice.RasterizerState = previousRasterizer;
                GraphicsDevice.SamplerStates[0] = previousSampler;
            }
        }

        protected override void RecalculateWorldPosition()
        {
            // Position is already expressed in world coordinates. Guardian uses its simulated
            // position, while Imp receives a shoulder position sampled from the player's current
            // bone palette. The helper still uses its own bones for wing animation.
            WorldPosition = Matrix.CreateScale(Scale)
                * Matrix.CreateFromQuaternion(Client.Main.Core.Utilities.MathUtils.AngleQuaternion(Angle))
                * Matrix.CreateTranslation(Position);
        }

        private void InitializeSpawn(PlayerObject owner)
        {
            Vector3 ownerPosition = owner.WorldPosition.Translation;
            Vector3 spawn;

            if (_kind == FlyingHelperKind.GuardianAngel)
            {
                spawn = new Vector3(
                    ownerPosition.X + _random.Next(-120, 120),
                    ownerPosition.Y + _random.Next(-120, 120),
                    ownerPosition.Z + _random.Next(128, 220));
            }
            else if (IsS6FlyingCompanion(_kind))
            {
                _s6OrbitPhase = owner.Angle.Z - MathF.PI * 0.35f;
                float hoverZ = GetS6FlyingHoverBaseZ(_kind);
                spawn = new Vector3(
                    ownerPosition.X + MathF.Sin(_s6OrbitPhase) * 85f,
                    ownerPosition.Y - MathF.Cos(_s6OrbitPhase) * 85f,
                    ownerPosition.Z + hoverZ);
            }
            else if (IsGroundCompanion(_kind))
            {
                float backAngle = owner.Angle.Z + MathF.PI * 0.75f;
                float sx = ownerPosition.X + MathF.Sin(backAngle) * 95f;
                float sy = ownerPosition.Y - MathF.Cos(backAngle) * 95f;
                float sz = SampleGroundHeight(owner, sx, sy);
                spawn = new Vector3(sx, sy, sz);
            }
            else if (_kind == FlyingHelperKind.DarkRaven)
            {
                spawn = ownerPosition + new Vector3(0f, 0f, DarkRavenStartHeight);
                _darkRavenMotion = DarkRavenMotion.Flying;
            }
            else
            {
                spawn = GetImpShoulderPosition(owner);
            }

            _previousSimulationPosition = spawn;
            _simulationPosition = spawn;
            _simulationYaw = owner.Angle.Z;
            _localSpeed = 0f;
            _verticalSpeed = 0f;
            _legacyAccumulator = 0f;
            Alpha = 0f;
            BlendMeshLight = 1f;
            // ModelObject's CPU path bakes TotalAlpha into vertex lighting. A reused helper may
            // still have buffers created at full alpha, so explicitly rebuild them for fade-in.
            InvalidateBuffers(BufferFlagLighting | BufferFlagMaterial);
            Position = spawn;
            Angle = new Vector3(0f, 0f, _simulationYaw);
            ClearSparks();
            _spawnInitialized = true;
        }

        private void TickLegacy(PlayerObject owner)
        {
            _previousSimulationPosition = _simulationPosition;

            float previousAlpha = Alpha;
            Alpha += (1f - Alpha) * 0.1f;
            if (MathF.Abs(Alpha - previousAlpha) > 0.0001f)
            {
                // Non-blend CPU meshes store alpha in their vertex RGB lighting. Without this
                // invalidation Helper01/02 are built once at Alpha=0 and remain black forever,
                // even though the independently rendered Guardian billboard fades in correctly.
                InvalidateBuffers(BufferFlagLighting | BufferFlagMaterial);
            }

            float targetBlendLight = _kind is FlyingHelperKind.Rudolph or FlyingHelperKind.PetUnicorn ? Alpha * 1.45f : Alpha;
            BlendMeshLight = targetBlendLight;

            if (_kind == FlyingHelperKind.Imp)
            {
                Vector3 shoulder = GetImpShoulderPosition(owner);
                _previousSimulationPosition = shoulder;
                _simulationPosition = shoulder;
                _simulationYaw = owner.Angle.Z;
                _localSpeed = 0f;
                _verticalSpeed = 0f;
                ClearSparks();
                return;
            }

            if (_kind == FlyingHelperKind.DarkRaven)
            {
                TickDarkRaven(owner);
                return;
            }

            if (IsS6FlyingCompanion(_kind))
            {
                TickS6FlyingCompanion(owner);
                return;
            }

            if (IsGroundCompanion(_kind))
            {
                TickGroundCompanion(owner);
                return;
            }

            Vector3 ownerPosition = owner.WorldPosition.Translation;
            Vector2 delta = new(
                ownerPosition.X - _simulationPosition.X,
                ownerPosition.Y - _simulationPosition.Y);
            float distanceSquared = delta.LengthSquared();

            if (distanceSquared >= FlyRange * FlyRange)
            {
                float targetYaw = MathF.Atan2(delta.X, -delta.Y);
                _simulationYaw = TurnTowards(_simulationYaw, targetYaw, MathHelper.ToRadians(20f));
            }

            float forwardX = MathF.Sin(_simulationYaw);
            float forwardY = -MathF.Cos(_simulationYaw);
            _simulationPosition.X += forwardX * -_localSpeed;
            _simulationPosition.Y += forwardY * -_localSpeed;
            _simulationPosition.Z += _verticalSpeed;
            _simulationPosition.Z += _random.Next(-8, 8);

            if (_random.Next(32) == 0)
            {
                if (distanceSquared >= FlyRange * FlyRange)
                {
                    _localSpeed = -(_random.Next(128, 192) * 0.1f);
                }
                else
                {
                    _localSpeed = -(_random.Next(16, 80) * 0.1f);
                    _simulationYaw = MathHelper.ToRadians(_random.Next(0, 360));
                }

                _verticalSpeed = _random.Next(-32, 32) * 0.1f;
            }

            float minHoverZ = 100f;
            float maxHoverZ = 200f;
            if (_simulationPosition.Z < ownerPosition.Z + minHoverZ)
                _verticalSpeed += 1.5f;
            if (_simulationPosition.Z > ownerPosition.Z + maxHoverZ)
                _verticalSpeed -= 1.5f;

            if (_kind == FlyingHelperKind.GuardianAngel && owner.TotalAlpha >= 0.8f)
            {
                for (int i = 0; i < 4; i++)
                    SpawnSpark();
            }

            UpdateSparks();
        }

        private static float GetS6FlyingHoverBaseZ(FlyingHelperKind kind) => kind switch
        {
            // Demon's pelvis/body is ~40 world units above local origin (Scale 0.28).
            FlyingHelperKind.Demon => 68f,
            // Maria's body center is ~25 world units above local origin (Scale 0.62).
            FlyingHelperKind.SpiritOfGuardian => 92f,
            // Skeleton dragon body center is ~38 world units above local origin (Scale 0.44).
            FlyingHelperKind.Skeleton => 76f,
            _ => 90f
        };

        /// <summary>
        /// Authentic S6 smooth orbital shoulder-companion motion for Demon, Spirit of Guardian, and Skeleton.
        /// Eliminates the legacy GuardianAngel random Z-jitter and erratic 360° darting.
        /// </summary>
        private void TickS6FlyingCompanion(PlayerObject owner)
        {
            Vector3 ownerPosition = owner.WorldPosition.Translation;
            float dxOwner = ownerPosition.X - _simulationPosition.X;
            float dyOwner = ownerPosition.Y - _simulationPosition.Y;
            float distOwner = MathF.Sqrt(dxOwner * dxOwner + dyOwner * dyOwner);

            if (distOwner > 600f)
            {
                float hoverResetZ = GetS6FlyingHoverBaseZ(_kind);
                _simulationPosition = new Vector3(
                    ownerPosition.X + MathF.Sin(_s6OrbitPhase) * 85f,
                    ownerPosition.Y - MathF.Cos(_s6OrbitPhase) * 85f,
                    ownerPosition.Z + hoverResetZ);
                _previousSimulationPosition = _simulationPosition;
                _simulationYaw = owner.Angle.Z;
                _zenTargetRawId = 0;
                ClearSparks();
                return;
            }

            if (IsZenCollectorCompanion(_kind) && TryAcquireZenTarget(owner, out ushort zenRawId, out Vector3 zenWorldPos))
            {
                float zenTargetZ = zenWorldPos.Z + 38f;
                float zdx = zenWorldPos.X - _simulationPosition.X;
                float zdy = zenWorldPos.Y - _simulationPosition.Y;
                float zdz = zenTargetZ - _simulationPosition.Z;
                float horizDist = MathF.Sqrt(zdx * zdx + zdy * zdy);

                if (horizDist > 4f)
                {
                    float targetYaw = MathF.Atan2(zdx, -zdy);
                    _simulationYaw = TurnTowards(_simulationYaw, targetYaw, MathHelper.ToRadians(28f));
                    float step = MathF.Min(horizDist, 22f);
                    _simulationPosition.X += (zdx / horizDist) * step;
                    _simulationPosition.Y += (zdy / horizDist) * step;
                }
                _simulationPosition.Z += zdz * 0.28f;

                if (horizDist <= PetZenPickupArriveRadiusWorld)
                {
                    TrySendPetZenPickup(zenRawId, bodyCenterZ: 84f * Scale);
                }

                if (owner.TotalAlpha >= 0.8f && (_s6ParticleTick++ & 1) == 0)
                    SpawnS6PetParticle(84f * Scale, spreadXy: 20f, riseSpeed: 1.5f);
                UpdateSparks();
                return;
            }

            _s6OrbitPhase = MathHelper.WrapAngle(_s6OrbitPhase + (_kind == FlyingHelperKind.Demon ? 0.042f : 0.036f));

            float orbitRadius = _kind == FlyingHelperKind.Demon ? 88f : 82f;
            float targetX = ownerPosition.X + MathF.Sin(_s6OrbitPhase) * orbitRadius;
            float targetY = ownerPosition.Y - MathF.Cos(_s6OrbitPhase) * orbitRadius;
            float bobZ = MathF.Sin(_s6OrbitPhase * 2.2f) * 14f;
            float targetZ = ownerPosition.Z + GetS6FlyingHoverBaseZ(_kind) + bobZ;

            float toX = targetX - _simulationPosition.X;
            float toY = targetY - _simulationPosition.Y;
            float toZ = targetZ - _simulationPosition.Z;
            float toDist = MathF.Sqrt(toX * toX + toY * toY);

            float followFactor = distOwner > 170f ? 0.24f : 0.15f;
            float moveX = toX * followFactor;
            float moveY = toY * followFactor;
            _simulationPosition.X += moveX;
            _simulationPosition.Y += moveY;
            _simulationPosition.Z += toZ * 0.16f;

            if (toDist > 26f)
            {
                float moveYaw = MathF.Atan2(moveX, -moveY);
                _simulationYaw = TurnTowards(_simulationYaw, moveYaw, MathHelper.ToRadians(16f));
            }
            else
            {
                // Face gently along the orbital tangent / owner heading for natural S6 look.
                float tangentYaw = MathHelper.WrapAngle(_s6OrbitPhase + MathF.PI * 0.5f);
                _simulationYaw = TurnTowards(_simulationYaw, tangentYaw, MathHelper.ToRadians(12f));
            }

            if (owner.TotalAlpha >= 0.8f)
            {
                _s6ParticleTick++;
                int emitCount = _kind == FlyingHelperKind.Demon ? 2 : 1;
                if (_kind != FlyingHelperKind.Demon && (_s6ParticleTick & 1) != 0)
                    emitCount = 0;

                float bodyCenterZ = _kind switch
                {
                    FlyingHelperKind.Demon => 130f * Scale,
                    FlyingHelperKind.SpiritOfGuardian => 46f * Scale,
                    FlyingHelperKind.Skeleton => 84f * Scale,
                    _ => 36f
                };

                for (int i = 0; i < emitCount; i++)
                    SpawnS6PetParticle(bodyCenterZ, spreadXy: 22f, riseSpeed: _kind == FlyingHelperKind.Demon ? 2.4f : 1.5f);
            }

            UpdateSparks();
        }

        private void TickGroundCompanion(PlayerObject owner)
        {
            Vector3 ownerPosition = owner.WorldPosition.Translation;
            float dx = ownerPosition.X - _simulationPosition.X;
            float dy = ownerPosition.Y - _simulationPosition.Y;
            float dist = MathF.Sqrt(dx * dx + dy * dy);

            if (dist > 550f)
            {
                float backAngle = owner.Angle.Z + MathF.PI * 0.75f;
                _simulationPosition.X = ownerPosition.X + MathF.Sin(backAngle) * 95f;
                _simulationPosition.Y = ownerPosition.Y - MathF.Cos(backAngle) * 95f;
                _simulationPosition.Z = SampleGroundHeight(owner, _simulationPosition.X, _simulationPosition.Y);
                _previousSimulationPosition = _simulationPosition;
                _simulationYaw = owner.Angle.Z;
                _zenTargetRawId = 0;
                SetDarkRavenAnimation(0);
                ClearSparks();
                return;
            }

            if (IsZenCollectorCompanion(_kind) && TryAcquireZenTarget(owner, out ushort zenRawId, out Vector3 zenWorldPos))
            {
                float toX = zenWorldPos.X - _simulationPosition.X;
                float toY = zenWorldPos.Y - _simulationPosition.Y;
                float horizDist = MathF.Sqrt(toX * toX + toY * toY);

                if (horizDist > 4f)
                {
                    float targetYaw = MathF.Atan2(toX, -toY);
                    _simulationYaw = TurnTowards(_simulationYaw, targetYaw, MathHelper.ToRadians(30f));
                    float step = MathF.Min(horizDist, 18.5f);
                    _simulationPosition.X += (toX / horizDist) * step;
                    _simulationPosition.Y += (toY / horizDist) * step;
                    int runAction = Model?.Actions != null && Model.Actions.Length > 2 ? 2 : (Model?.Actions != null && Model.Actions.Length > 1 ? 1 : 0);
                    SetDarkRavenAnimation(runAction);
                }
                else
                {
                    SetDarkRavenAnimation(0);
                }

                float zenGroundZ = SampleGroundHeight(owner, _simulationPosition.X, _simulationPosition.Y);
                _simulationPosition.Z = MathHelper.Lerp(_simulationPosition.Z, zenGroundZ, 0.40f);

                if (horizDist <= PetZenPickupArriveRadiusWorld)
                {
                    float zOff = _kind == FlyingHelperKind.PetUnicorn ? 52f * Scale : 32f * Scale;
                    TrySendPetZenPickup(zenRawId, bodyCenterZ: zOff);
                }

                if (owner.TotalAlpha >= 0.8f && (_s6ParticleTick++ % 3) == 0)
                {
                    float zOff = _kind == FlyingHelperKind.PetUnicorn ? 52f * Scale : 32f * Scale;
                    SpawnS6PetParticle(zOff, spreadXy: 22f, riseSpeed: _kind == FlyingHelperKind.Panda ? -0.45f : 1.2f);
                }
                UpdateSparks();
                return;
            }

            bool moving = dist > 105f;
            if (moving)
            {
                float targetYaw = MathF.Atan2(dx, -dy);
                _simulationYaw = TurnTowards(_simulationYaw, targetYaw, MathHelper.ToRadians(24f));
                float step = MathHelper.Clamp((dist - 82f) * 0.16f, 4.5f, 18.5f);
                _simulationPosition.X += (dx / dist) * step;
                _simulationPosition.Y += (dy / dist) * step;
                // S6 Rudolph/Panda/Unicorn BMDs all place their LockPositions run/trot cycle at Action[2].
                int runAction = Model?.Actions != null && Model.Actions.Length > 2 ? 2 : (Model?.Actions != null && Model.Actions.Length > 1 ? 1 : 0);
                SetDarkRavenAnimation(runAction);
            }
            else
            {
                SetDarkRavenAnimation(0);
            }

            float targetZ = SampleGroundHeight(owner, _simulationPosition.X, _simulationPosition.Y);
            _simulationPosition.Z = MathHelper.Lerp(_simulationPosition.Z, targetZ, 0.35f);

            if (owner.TotalAlpha >= 0.8f)
            {
                _s6ParticleTick++;
                int interval = _kind == FlyingHelperKind.Panda ? 6 : (moving ? 2 : 5);
                if (_s6ParticleTick % interval == 0)
                {
                    float zOff = _kind == FlyingHelperKind.PetUnicorn ? 52f * Scale : 32f * Scale;
                    SpawnS6PetParticle(zOff, spreadXy: 26f, riseSpeed: _kind == FlyingHelperKind.Panda ? -0.45f : 1.2f);
                }
            }

            UpdateSparks();
        }

        private float SampleGroundHeight(PlayerObject owner, float worldX, float worldY)
        {
            float baseZ = owner.WorldPosition.Translation.Z;
            if (owner.World?.Terrain != null)
            {
                float terrainZ = owner.World.Terrain.RequestTerrainHeight(worldX, worldY);
                if (!float.IsNaN(terrainZ) && !float.IsInfinity(terrainZ))
                    baseZ = terrainZ;
            }
            return _kind == FlyingHelperKind.PetUnicorn ? baseZ + 8f : baseZ;
        }

        private static bool IsS6XShopPet(FlyingHelperKind kind) => kind is
            FlyingHelperKind.Demon or
            FlyingHelperKind.SpiritOfGuardian or
            FlyingHelperKind.Rudolph or
            FlyingHelperKind.Panda or
            FlyingHelperKind.PetUnicorn or
            FlyingHelperKind.Skeleton;

        private static bool IsS6FlyingCompanion(FlyingHelperKind kind) => kind is
            FlyingHelperKind.Demon or
            FlyingHelperKind.SpiritOfGuardian or
            FlyingHelperKind.Skeleton;

        private static bool IsGroundCompanion(FlyingHelperKind kind) => kind is
            FlyingHelperKind.Rudolph or
            FlyingHelperKind.Panda or
            FlyingHelperKind.PetUnicorn;

        private static bool IsZenCollectorCompanion(FlyingHelperKind kind) => kind is
            FlyingHelperKind.Rudolph or
            FlyingHelperKind.Panda or
            FlyingHelperKind.PetUnicorn or
            FlyingHelperKind.Skeleton;

        private bool TryAcquireZenTarget(PlayerObject owner, out ushort zenRawId, out Vector3 zenWorldPos)
        {
            zenRawId = 0;
            zenWorldPos = default;

            if (!owner.IsMainWalker || owner.IsDead || IsOwnerInSafeZone(owner))
            {
                _zenTargetRawId = 0;
                return false;
            }

            var scopeMgr = MuGame.Network?.GetScopeManager();
            if (scopeMgr == null)
            {
                _zenTargetRawId = 0;
                return false;
            }

            long nowMs = Environment.TickCount64;
            if (_zenPickupCooldowns.Count > 24)
            {
                // Prune expired cooldown entries without allocating a list every tick
                List<ushort>? expired = null;
                foreach (var kv in _zenPickupCooldowns)
                {
                    if (nowMs >= kv.Value)
                        (expired ??= new List<ushort>()).Add(kv.Key);
                }
                if (expired != null)
                {
                    for (int i = 0; i < expired.Count; i++)
                        _zenPickupCooldowns.Remove(expired[i]);
                }
            }

            Vector3 ownerPos = owner.WorldPosition.Translation;
            float maxOwnerDistSq = PetZenSearchRadiusWorld * PetZenSearchRadiusWorld;

            MoneyScopeObject? best = null;
            float bestPetDistSq = float.MaxValue;
            Vector3 bestWorldPos = default;

            foreach (var item in scopeMgr.GetScopeItems(ScopeObjectType.Money))
            {
                if (item is not MoneyScopeObject money || (money.PositionX == 0 && money.PositionY == 0))
                    continue;

                if (_zenPickupCooldowns.TryGetValue(money.RawId, out long retryAfterMs) && nowMs < retryAfterMs)
                    continue;

                float wx = (money.PositionX + 0.5f) * Constants.TERRAIN_SCALE;
                float wy = (money.PositionY + 0.5f) * Constants.TERRAIN_SCALE;
                float odx = wx - ownerPos.X;
                float ody = wy - ownerPos.Y;
                if (odx * odx + ody * ody > maxOwnerDistSq)
                    continue;

                // Keep sticking to the current Zen target until picked up so the pet never ping-pongs.
                if (_zenTargetRawId != 0 && money.RawId == _zenTargetRawId)
                {
                    zenRawId = money.RawId;
                    zenWorldPos = new Vector3(wx, wy, SampleGroundHeight(owner, wx, wy));
                    return true;
                }

                float pdx = wx - _simulationPosition.X;
                float pdy = wy - _simulationPosition.Y;
                float petDistSq = pdx * pdx + pdy * pdy;
                if (petDistSq < bestPetDistSq)
                {
                    bestPetDistSq = petDistSq;
                    best = money;
                    bestWorldPos = new Vector3(wx, wy, SampleGroundHeight(owner, wx, wy));
                }
            }

            if (best == null)
            {
                _zenTargetRawId = 0;
                return false;
            }

            _zenTargetRawId = best.RawId;
            zenRawId = best.RawId;
            zenWorldPos = bestWorldPos;
            return true;
        }

        private void TrySendPetZenPickup(ushort zenRawId, float bodyCenterZ)
        {
            long nowMs = Environment.TickCount64;
            if (nowMs < _nextZenPickupSendMs)
                return;

            var net = MuGame.Network;
            var charSvc = net?.GetCharacterService();
            if (net == null || charSvc == null)
                return;

            _nextZenPickupSendMs = nowMs + PetZenGlobalThrottleMs;
            _zenPickupCooldowns[zenRawId] = nowMs + PetZenPerDropCooldownMs;
            _zenTargetRawId = 0;
            Volatile.Write(ref s_lastPetZenPickupMs, nowMs);

            // Emit a celebratory sparkle burst right at the coin pile as the pet scoops it up.
            for (int i = 0; i < 4; i++)
                SpawnS6PetParticle(bodyCenterZ, spreadXy: 18f, riseSpeed: 2.2f);

            var targetVersion = net.TargetVersion;
            _ = Task.Run(async () =>
            {
                try
                {
                    await charSvc.SendPickupItemRequestAsync(zenRawId, targetVersion).ConfigureAwait(false);
                }
                catch { }
            });
        }

        private void TickDarkRaven(PlayerObject owner)
        {
            if (IsOwnerInSafeZone(owner))
            {
                ClearDarkRavenAttack();
                _localSpeed = 0f;
                _verticalSpeed = 0f;
                ClearSparks();

                if (_darkRavenMotion == DarkRavenMotion.Flying)
                {
                    _darkRavenMotion = DarkRavenMotion.Landing;
                    _darkRavenLandingSpeed = 3f;
                }

                if (_darkRavenMotion == DarkRavenMotion.Landing)
                {
                    TickDarkRavenLanding(owner);
                    return;
                }

                SetDarkRavenAnimation(2);
                return;
            }

            if (_darkRavenMotion == DarkRavenMotion.Standing ||
                _darkRavenMotion == DarkRavenMotion.Landing)
            {
                _darkRavenMotion = DarkRavenMotion.Flying;
                Vector3 ownerPosition = owner.WorldPosition.Translation;
                _previousSimulationPosition = _simulationPosition =
                    ownerPosition + new Vector3(0f, 0f, DarkRavenFlightHeight);
                _simulationYaw = owner.Angle.Z;
            }

            if (_darkRavenAttackKind.HasValue)
            {
                TickDarkRavenAttack(owner);
                return;
            }

            Vector3 currentOwnerPosition = owner.WorldPosition.Translation;
            Vector2 delta = new(
                currentOwnerPosition.X - _simulationPosition.X,
                currentOwnerPosition.Y - _simulationPosition.Y);
            float distanceSquared = delta.LengthSquared();

            if (distanceSquared >= FlyRange * FlyRange)
            {
                float targetYaw = MathF.Atan2(delta.X, -delta.Y);
                _simulationYaw = TurnTowards(_simulationYaw, targetYaw, MathHelper.ToRadians(20f));
            }

            float forwardX = MathF.Sin(_simulationYaw);
            float forwardY = -MathF.Cos(_simulationYaw);
            _simulationPosition.X += forwardX * -_localSpeed;
            _simulationPosition.Y += forwardY * -_localSpeed;
            _simulationPosition.Z += _verticalSpeed;
            _simulationPosition.Z += _random.Next(-32, 32) * 0.1f;

            if (_random.Next(32) == 0)
            {
                if (distanceSquared >= FlyRange * FlyRange)
                {
                    _localSpeed = -(_random.Next(128, 192) * 0.1f);
                }
                else
                {
                    _localSpeed = -(_random.Next(16, 80) * 0.1f);
                    _simulationYaw = MathHelper.ToRadians(_random.Next(0, 360));
                }

                _verticalSpeed = _random.Next(-32, 32) * 0.1f;
            }

            float targetHeight = currentOwnerPosition.Z + DarkRavenFlightHeight;
            if (_simulationPosition.Z < targetHeight - 25f)
                _verticalSpeed += 1.5f;
            if (_simulationPosition.Z > targetHeight + 25f)
                _verticalSpeed -= 1.5f;

            SetDarkRavenAnimation(_localSpeed <= -12f ? 1 : 0);

            // SourceMain emits one blue spark from a random DarkSpirit bone per legacy tick.
            if (owner.TotalAlpha >= 0.8f)
                SpawnSpark();

            UpdateSparks();
        }

        private void TickDarkRavenLanding(PlayerObject owner)
        {
            if (!owner.TryGetBoneWorldMatrix(PlayerObject.RightHandBoneIndex, out Matrix handMatrix))
            {
                _darkRavenMotion = DarkRavenMotion.Standing;
                SetDarkRavenAnimation(2);
                return;
            }

            Vector3 handPosition = handMatrix.Translation;
            Vector3 toHand = handPosition - _simulationPosition;
            float distance = toHand.Length();
            if (distance < 50f)
            {
                _simulationPosition = handPosition;
                _darkRavenMotion = DarkRavenMotion.Standing;
                _darkRavenLandingSpeed = 0f;
                SetDarkRavenAnimation(2);
                return;
            }

            _simulationYaw = MathF.Atan2(toHand.X, -toHand.Y);
            _simulationPosition += toHand / distance * MathF.Min(distance, _darkRavenLandingSpeed);
            _darkRavenLandingSpeed += 1f;
            SetDarkRavenAnimation(1);
        }

        private void TickDarkRavenAttack(PlayerObject owner)
        {
            DarkRavenAttackKind attackKind = _darkRavenAttackKind!.Value;
            WalkerObject target = null;
            if (_darkRavenAttackTargetId != NoDarkRavenTarget &&
                owner.World is WalkableWorldControl world)
            {
                ushort maskedTargetId = (ushort)(_darkRavenAttackTargetId & 0x7FFF);
                world.TryGetWalkerById(maskedTargetId, out target);
            }

            Vector3 targetPosition = target?.WorldPosition.Translation ?? _simulationPosition;
            Vector3 movementTarget = targetPosition;
            if (attackKind == DarkRavenAttackKind.SingleTarget && target != null)
                movementTarget.Z += 50f;

            Vector3 toTarget = movementTarget - _simulationPosition;
            float distance = toTarget.Length();

            if (distance > 0.01f)
                _simulationYaw = MathF.Atan2(toTarget.X, -toTarget.Y);

            // SourceMain's physical attack advances the raven toward its target while the
            // attack action is active. The range attack stays in place and only turns toward it.
            if (attackKind == DarkRavenAttackKind.SingleTarget &&
                distance > 20f &&
                _darkRavenAttackTime < 20)
            {
                _simulationPosition += toTarget / distance * MathF.Min(24f, distance);
            }

            distance = Vector3.Distance(movementTarget, _simulationPosition);

            SetDarkRavenAnimation(3);

            if (attackKind == DarkRavenAttackKind.SingleTarget)
            {
                if (target != null && _darkRavenAttackTime <= 2)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        SpawnDarkRavenAttackLight(
                            _simulationPosition + new Vector3(
                                _random.Next(-20, 21),
                                _random.Next(-20, 21),
                                _random.Next(-8, 25)),
                            new Vector3(1f, 0.8f, 0.6f),
                            0.18f);
                    }

                    if (!_darkRavenAttackFlashSpawned)
                    {
                        SpawnDarkRavenModelEffect(
                            "Skill/darklordskill.bmd",
                            "Skill/DarkLordSkill.bmd",
                            _simulationPosition,
                            new Vector3(
                                MathHelper.ToRadians(45f),
                                MathHelper.ToRadians(_random.Next(-90, 91)),
                                0f),
                            new Vector3(1f, 0.8f, 0.6f),
                            0.2f,
                            -2,
                            10f,
                            growthPerFrame: 0.1f,
                            growthAcceleration: 0.04f,
                            fadeBase: 1f / 1.8f,
                            fadeStartFrame: 3f);
                        _darkRavenAttackFlashSpawned = true;
                    }
                }

                if (_darkRavenAttackTime > 3 &&
                    _darkRavenAttackTime % 2 == 1 &&
                    distance > 20f &&
                    _simulationPosition.Z > owner.WorldPosition.Translation.Z + 100f)
                {
                    Vector3 airForcePosition = GetDarkRavenBoneWorldPosition(
                        6,
                        new Vector3(50f, 0f, 0f),
                        _simulationPosition);
                    SpawnDarkRavenModelEffect(
                        "Skill/AirForce.bmd",
                        "Skill/airforce.bmd",
                        airForcePosition,
                        new Vector3(0f, 0f, _simulationYaw),
                        Light,
                        0.6f,
                        -2,
                        15f,
                        growthPerFrame: 0.2f,
                        fadeBase: 1f / 1.5f);
                }
            }
            else
            {
                if (_darkRavenAttackTime < 15)
                    SpawnDarkRavenMagicAttackLights();
                else if (target != null && _darkRavenAttackTime == 15)
                    SpawnDarkRavenMagicImpact(targetPosition);
            }

            _darkRavenAttackTime++;
            int attackLife = attackKind == DarkRavenAttackKind.Range ? 16 : 22;
            if (_darkRavenAttackTime >= attackLife)
            {
                ClearDarkRavenAttack();
                _darkRavenMotion = DarkRavenMotion.Flying;
                SetDarkRavenAnimation(1);
            }

            UpdateSparks();
        }

        private void UpdateDarkRavenTransform(PlayerObject owner)
        {
            if (_darkRavenMotion == DarkRavenMotion.Standing)
            {
                Position = GetDarkRavenStandPosition(owner);
                Vector3 angle = owner.Angle;
                angle.Z += DarkRavenStandAngleOffset;
                Angle = angle;
                return;
            }

            float interpolation = MathHelper.Clamp(_legacyAccumulator / LegacyStepSeconds, 0f, 1f);
            Position = Vector3.Lerp(
                _previousSimulationPosition,
                _simulationPosition,
                interpolation);
            Angle = new Vector3(0f, 0f, _simulationYaw);
        }

        private Vector3 GetDarkRavenStandPosition(PlayerObject owner)
        {
            if (owner.TryGetBoneWorldMatrix(DarkRavenStandBoneIndex, out Matrix boneMatrix))
            {
                return Vector3.Transform(new Vector3(-10f, 0f, 10f), boneMatrix);
            }

            float bodyHeight = owner.BodyHeight > 1f ? owner.BodyHeight * 0.72f : 110f;
            return owner.WorldPosition.Translation + new Vector3(0f, 0f, bodyHeight);
        }

        private static bool IsOwnerInSafeZone(PlayerObject owner)
        {
            return owner.World is WalkableWorldControl world &&
                   world.Terrain.RequestTerrainFlag((int)owner.Location.X, (int)owner.Location.Y)
                       .HasFlag(TWFlags.SafeZone);
        }

        private void SetDarkRavenAnimation(int action)
        {
            int resolvedAction = action;
            if (Model?.Actions == null ||
                action < 0 || action >= Model.Actions.Length ||
                Model.Actions[action] == null)
            {
                resolvedAction = ResolveWingAnimationAction();
            }

            if (CurrentAction == resolvedAction)
                return;

            CurrentAction = resolvedAction;
            InvalidateBuffers(BufferFlagAnimation);
        }

        /// <summary>
        /// Rebinds an equipped helper after the persistent player object is moved to another
        /// WorldControl. Map changes intentionally retain the local player, so no equipment packet
        /// is guaranteed to arrive and recreate the helper.
        /// </summary>
        public async Task RestoreAfterWorldChangeAsync(FlyingHelperKind equippedKind)
        {
            if (IsDisposeRequested || Status == GameControlStatus.Disposed)
                return;

            if (equippedKind != FlyingHelperKind.None &&
                (_kind != equippedKind || Model == null || !_modelContentReady ||
                 Status != GameControlStatus.Ready))
            {
                await SetKindAsync(equippedKind);
            }
            else if (equippedKind == FlyingHelperKind.None && _kind != FlyingHelperKind.None)
            {
                await SetKindAsync(FlyingHelperKind.None);
            }

            if (equippedKind == FlyingHelperKind.None || _kind == FlyingHelperKind.None)
                return;

            _spawnInitialized = false;
            _legacyAccumulator = 0f;
            _darkRavenMotion = DarkRavenMotion.Flying;
            ClearDarkRavenAttack();
            Hidden = true;
            Alpha = 0f;
            BlendMeshLight = 1f;
            ClearSparks();
            InvalidateBuffers(BufferFlagLighting | BufferFlagMaterial | BufferFlagAnimation);
        }

        private static float GetWorldScale(FlyingHelperKind kind) => kind switch
        {
            FlyingHelperKind.GuardianAngel => GuardianWorldScale,
            FlyingHelperKind.Imp => ImpWorldScale,
            FlyingHelperKind.DarkRaven => DarkRavenWorldScale,
            FlyingHelperKind.Demon => DemonWorldScale,
            FlyingHelperKind.SpiritOfGuardian => SpiritOfGuardianWorldScale,
            FlyingHelperKind.Rudolph => RudolphWorldScale,
            FlyingHelperKind.Panda => PandaWorldScale,
            FlyingHelperKind.PetUnicorn => PetUnicornWorldScale,
            FlyingHelperKind.Skeleton => SkeletonPetWorldScale,
            _ => ImpWorldScale
        };

        private static float GetCharacterSceneScale(FlyingHelperKind kind) => kind switch
        {
            FlyingHelperKind.GuardianAngel => GuardianCharacterSceneScale,
            FlyingHelperKind.Imp => ImpCharacterSceneScale,
            FlyingHelperKind.DarkRaven => DarkRavenCharacterSceneScale,
            FlyingHelperKind.Demon => DemonCharacterSceneScale,
            FlyingHelperKind.SpiritOfGuardian => SpiritOfGuardianCharacterSceneScale,
            FlyingHelperKind.Rudolph => RudolphCharacterSceneScale,
            FlyingHelperKind.Panda => PandaCharacterSceneScale,
            FlyingHelperKind.PetUnicorn => PetUnicornCharacterSceneScale,
            FlyingHelperKind.Skeleton => SkeletonPetCharacterSceneScale,
            _ => ImpCharacterSceneScale
        };

        private void ConfigureWingAnimation()
        {
            if (_kind == FlyingHelperKind.DarkRaven)
            {
                CurrentAction = ResolveWingAnimationAction();
                AnimationSpeed = DarkRavenAnimationSpeed;
            }
            else if (IsS6XShopPet(_kind))
            {
                CurrentAction = ResolveWingAnimationAction();
                AnimationSpeed = _kind switch
                {
                    FlyingHelperKind.Demon => 12f,
                    FlyingHelperKind.SpiritOfGuardian => 10f,
                    FlyingHelperKind.PetUnicorn => 12f,
                    FlyingHelperKind.Rudolph => 10f,
                    FlyingHelperKind.Panda => 9f,
                    FlyingHelperKind.Skeleton => 8f,
                    _ => 8f
                };
            }
            else
            {
                CurrentAction = ResolveWingAnimationAction();
                AnimationSpeed = HelperWingAnimationSpeed;
            }

            ContinuousAnimation = true;
            FreezeAnimationPose = false;
            InvalidateBuffers(BufferFlagAnimation);
        }

        private int ResolveWingAnimationAction()
        {
            if (Model?.Actions == null || Model.Actions.Length == 0)
                return 0;

            if (Model.Actions[0] != null && Model.Actions[0].NumAnimationKeys > 1)
                return 0;

            for (int i = 1; i < Model.Actions.Length; i++)
            {
                if (Model.Actions[i] != null && Model.Actions[i].NumAnimationKeys > 1)
                    return i;
            }

            return 0;
        }

        private void UpdateImpShoulderTransform(PlayerObject owner)
        {
            Vector3 shoulder = GetImpShoulderPosition(owner);
            _previousSimulationPosition = shoulder;
            _simulationPosition = shoulder;
            _simulationYaw = owner.Angle.Z;
            Position = shoulder;
            Angle = new Vector3(0f, 0f, owner.Angle.Z);
        }

        private Vector3 GetImpShoulderPosition(PlayerObject owner)
        {
            // Original client (RenderLinkObject for MODEL_IMP): the imp is linked to player bone 34
            // with a local offset of (20, 0, 0).
            if (owner.TryGetBoneWorldMatrix(ImpLinkBoneIndex, out Matrix boneMatrix))
                return Vector3.Transform(ImpLinkOffset, boneMatrix);

            float shoulderHeight = owner.BodyHeight > 1f ? owner.BodyHeight * 0.72f : 110f;
            return owner.WorldPosition.Translation + new Vector3(0f, 0f, shoulderHeight);
        }

        private int FindSparkSlot()
        {
            for (int i = 0; i < _sparks.Length; i++)
            {
                if (!_sparks[i].Active)
                    return i;
            }

            return _random.Next(_sparks.Length);
        }

        private void SpawnSpark()
        {
            int slot = FindSparkSlot();

            Vector3 position = _kind == FlyingHelperKind.DarkRaven
                ? GetDarkRavenSparkPosition()
                : _simulationPosition + new Vector3(
                    _random.Next(-8, 8),
                    _random.Next(-8, 8),
                    _random.Next(-8, 8));

            int lifeTicks = 10 + _random.Next(0, 5);
            _sparksUsed = true;
            _sparks[slot] = new SparkParticle
            {
                Active = true,
                UseLightTexture = false,
                Color = Vector3.Zero,
                Position = position,
                PreviousPosition = position,
                VelocityPerTick = new Vector3(
                    (_random.NextSingle() - 0.5f) * 1.2f,
                    (_random.NextSingle() - 0.5f) * 1.2f,
                    0.7f + _random.NextSingle() * 1.1f),
                Rotation = _random.NextSingle() * MathHelper.TwoPi,
                RotationPerTick = (_random.NextSingle() - 0.5f) * 0.35f,
                Scale = 0.16f + _random.NextSingle() * 0.10f,
                LifeTicks = lifeTicks,
                MaxLifeTicks = lifeTicks
            };
        }

        private Vector3 GetDarkRavenSparkPosition()
        {
            Matrix[] bones = GetBoneTransforms();
            if (bones != null && bones.Length > 0)
            {
                int boneCount = Math.Min(DarkRavenSparkBoneCount, bones.Length);
                int boneIndex = _random.Next(boneCount);
                return Vector3.Transform(
                    Vector3.Zero,
                    bones[boneIndex] * GetDarkRavenSimulationWorldMatrix());
            }

            return _simulationPosition;
        }

        private Vector3 GetDarkRavenBoneWorldPosition(
            int boneIndex,
            Vector3 localPosition,
            Vector3 fallback)
        {
            Matrix[] bones = GetBoneTransforms();
            if (bones != null && (uint)boneIndex < (uint)bones.Length)
            {
                return Vector3.Transform(
                    localPosition,
                    bones[boneIndex] * GetDarkRavenSimulationWorldMatrix());
            }

            return fallback;
        }

        private Matrix GetDarkRavenSimulationWorldMatrix()
        {
            return Matrix.CreateScale(Scale) *
                   Matrix.CreateFromQuaternion(
                       Client.Main.Core.Utilities.MathUtils.AngleQuaternion(
                           new Vector3(0f, 0f, _simulationYaw))) *
                   Matrix.CreateTranslation(_simulationPosition);
        }

        private void SpawnDarkRavenAttackLight(Vector3 position, Vector3 color, float scale)
        {
            int slot = FindSparkSlot();
            int lifeTicks = 4 + _random.Next(0, 4);
            _sparksUsed = true;
            _sparks[slot] = new SparkParticle
            {
                Active = true,
                UseLightTexture = true,
                Color = color,
                Position = position,
                PreviousPosition = position,
                VelocityPerTick = new Vector3(
                    (_random.NextSingle() - 0.5f) * 2.4f,
                    (_random.NextSingle() - 0.5f) * 2.4f,
                    (_random.NextSingle() - 0.5f) * 1.8f),
                Rotation = _random.NextSingle() * MathHelper.TwoPi,
                RotationPerTick = (_random.NextSingle() - 0.5f) * 0.5f,
                Scale = scale,
                LifeTicks = lifeTicks,
                MaxLifeTicks = lifeTicks
            };
        }

        private void SpawnDarkRavenMagicAttackLights()
        {
            Matrix[] bones = GetBoneTransforms();
            if (bones == null || bones.Length == 0)
                return;

            int boneCount = Math.Min(DarkRavenAttackBoneCount, bones.Length);
            int start = _random.Next(2);
            for (int i = start; i < boneCount; i += 2)
            {
                if (Model?.Bones != null && Model.Bones[i] == BMDTextureBone.Dummy)
                    continue;

                Vector3 position = Vector3.Transform(Vector3.Zero, bones[i] * WorldPosition);
                SpawnDarkRavenAttackLight(position, new Vector3(1f, 0.6f, 0.4f), 0.11f);
            }
        }

        private void SpawnDarkRavenMagicImpact(Vector3 position)
        {
            for (int i = 0; i < 12; i++)
            {
                SpawnDarkRavenAttackLight(
                    position + new Vector3(
                        _random.Next(-24, 25),
                        _random.Next(-24, 25),
                        _random.Next(0, 42)),
                    new Vector3(1f, 0.6f, 0.4f),
                    0.16f);
            }
        }

        private void SpawnDarkRavenModelEffect(
            string modelPath,
            string fallbackModelPath,
            Vector3 position,
            Vector3 angle,
            Vector3 light,
            float scale,
            int blendMesh,
            float lifeFrames,
            float growthPerFrame = 0f,
            float growthAcceleration = 0f,
            float fadeBase = 1f,
            float fadeStartFrame = 0f)
        {
            if (World == null)
                return;

            World.Objects.Add(new DarkRavenAttackModelEffect(
                modelPath,
                fallbackModelPath,
                position,
                angle,
                light,
                scale,
                blendMesh,
                lifeFrames,
                growthPerFrame,
                growthAcceleration,
                fadeBase,
                fadeStartFrame,
                modelPath.EndsWith("DarkLordSkill.bmd", StringComparison.OrdinalIgnoreCase)
                    ? DarkRavenSkillSpinRadiansPerFrame
                    : 0f));
        }

        private void UpdateSparks()
        {
            for (int i = 0; i < _sparks.Length; i++)
            {
                if (!_sparks[i].Active)
                    continue;

                SparkParticle spark = _sparks[i];
                spark.PreviousPosition = spark.Position;
                spark.Position += spark.VelocityPerTick;
                spark.VelocityPerTick *= 0.92f;
                spark.Rotation += spark.RotationPerTick;
                spark.LifeTicks--;
                if (spark.LifeTicks <= 0)
                    spark.Active = false;
                _sparks[i] = spark;
            }
        }

        private void SpawnS6PetParticle(float bodyCenterZ, float spreadXy, float riseSpeed)
        {
            int slot = FindSparkSlot();
            Vector3 position = _simulationPosition + new Vector3(
                (_random.NextSingle() - 0.5f) * 2f * spreadXy,
                (_random.NextSingle() - 0.5f) * 2f * spreadXy,
                bodyCenterZ + (_random.NextSingle() - 0.5f) * 24f);

            int lifeTicks = _kind == FlyingHelperKind.Panda ? 22 + _random.Next(0, 10) : 12 + _random.Next(0, 8);
            _sparksUsed = true;
            _sparks[slot] = new SparkParticle
            {
                Active = true,
                UseLightTexture = false,
                Color = Vector3.Zero,
                Position = position,
                PreviousPosition = position,
                VelocityPerTick = new Vector3(
                    (_random.NextSingle() - 0.5f) * 1.8f,
                    (_random.NextSingle() - 0.5f) * 1.8f,
                    riseSpeed + (_random.NextSingle() - 0.5f) * 0.8f),
                Rotation = _random.NextSingle() * MathHelper.TwoPi,
                RotationPerTick = (_random.NextSingle() - 0.5f) * 0.25f,
                Scale = 0.75f + _random.NextSingle() * 0.55f,
                LifeTicks = lifeTicks,
                MaxLifeTicks = lifeTicks
            };
        }

        private void DrawTintedAura(float alpha, Vector3 tint, float baseHalfSize, float zOffset)
        {
            if (_lightTexture == null || _lightTexture.IsDisposed)
                return;

            Vector3 cameraRight = Camera.Instance.Right;
            Vector3 cameraUp = Camera.Instance.Up;
            float pulse = 0.78f + 0.22f * MathF.Sin(_s6OrbitPhase * 4.5f);
            Color color = ToAdditiveColor(tint * (pulse * alpha));
            Vector3 center = Position + new Vector3(0f, 0f, zOffset);

            WriteBillboardQuad(0, center, cameraRight * baseHalfSize, cameraUp * baseHalfSize, color);
            DrawBillboardBatch(_lightTexture, 1);
        }

        private void DrawPandaLeaves(float alpha)
        {
            Texture2D? tex = _pandaLeafTexture != null && !_pandaLeafTexture.IsDisposed ? _pandaLeafTexture : _sparkTexture;
            if (tex == null || tex.IsDisposed)
                return;

            Vector3 cameraRight = Camera.Instance.Right;
            Vector3 cameraUp = Camera.Instance.Up;
            float interpolation = MathHelper.Clamp(_legacyAccumulator / LegacyStepSeconds, 0f, 1f);
            int quadCount = 0;

            for (int i = 0; i < _sparks.Length && quadCount < MaxSparks; i++)
            {
                SparkParticle spark = _sparks[i];
                if (!spark.Active || spark.UseLightTexture)
                    continue;

                Vector3 center = Vector3.Lerp(spark.PreviousPosition, spark.Position, interpolation);
                float life = MathHelper.Clamp(spark.LifeTicks / (float)Math.Max(1, spark.MaxLifeTicks), 0f, 1f);
                float fadeIn = MathHelper.Clamp((1f - life) * 5f, 0f, 1f);
                float intensity = MathF.Pow(life, 0.75f) * fadeIn * alpha;
                float halfSize = 11f * spark.Scale * (0.75f + life * 0.25f);

                Vector3 right = cameraRight * halfSize;
                Vector3 up = cameraUp * halfSize;
                RotateBillboardAxes(ref right, ref up, spark.Rotation);
                Color color = ToAdditiveColor(new Vector3(0.55f, 0.95f, 0.45f) * intensity);
                WriteBillboardQuad(quadCount++, center, right, up, color);
            }

            DrawBillboardBatch(tex, quadCount);
        }

        private void DrawGuardianGlow(float alpha)
        {
            if (_lightTexture == null || _lightTexture.IsDisposed)
                return;

            Vector3 cameraRight = Camera.Instance.Right;
            Vector3 cameraUp = Camera.Instance.Up;
            float luminosity = 0.70f + _random.NextSingle() * 0.30f;
            Vector3 light = new(
                luminosity * 0.5f,
                luminosity * 0.8f,
                luminosity * 0.6f);
            Color color = ToAdditiveColor(light * alpha);
            float halfSize = 32f * (Scale / 1f);

            WriteBillboardQuad(0, Position, cameraRight * halfSize, cameraUp * halfSize, color);
            DrawBillboardBatch(_lightTexture, 1);
        }

        private void DrawGuardianSparks(float alpha)
        {
            DrawSparks(alpha, new Vector3(0.4f, 0.4f, 0.4f), 1f);
        }

        private void DrawDarkRavenSparks(float alpha)
        {
            DrawSparks(alpha, new Vector3(0.22f, 0.45f, 1f), 0.9f);
            DrawDarkRavenAttackLights(alpha);
        }

        private void DrawSparks(float alpha, Vector3 sparkColor, float sizeMultiplier)
        {
            if (_sparkTexture == null || _sparkTexture.IsDisposed)
                return;

            Vector3 cameraRight = Camera.Instance.Right;
            Vector3 cameraUp = Camera.Instance.Up;
            float interpolation = MathHelper.Clamp(_legacyAccumulator / LegacyStepSeconds, 0f, 1f);
            int quadCount = 0;

            for (int i = 0; i < _sparks.Length && quadCount < MaxSparks; i++)
            {
                SparkParticle spark = _sparks[i];
                if (!spark.Active || spark.UseLightTexture)
                    continue;

                Vector3 center = Vector3.Lerp(spark.PreviousPosition, spark.Position, interpolation);
                float life = MathHelper.Clamp(spark.LifeTicks / (float)Math.Max(1, spark.MaxLifeTicks), 0f, 1f);
                float fadeIn = MathHelper.Clamp((1f - life) * 5f, 0f, 1f);
                float intensity = MathF.Pow(life, 0.8f) * fadeIn * alpha;
                float scaleFactor = IsS6XShopPet(_kind) ? 1f : (Scale / 1f);
                float halfSize = 9f * spark.Scale * (0.65f + life * 0.35f) * sizeMultiplier * scaleFactor;

                Vector3 right = cameraRight * halfSize;
                Vector3 up = cameraUp * halfSize;
                RotateBillboardAxes(ref right, ref up, spark.Rotation);
                Color color = ToAdditiveColor(sparkColor * intensity);
                WriteBillboardQuad(quadCount++, center, right, up, color);
            }

            DrawBillboardBatch(_sparkTexture, quadCount);
        }

        private void DrawDarkRavenAttackLights(float alpha)
        {
            if (_lightTexture == null || _lightTexture.IsDisposed)
                return;

            Vector3 cameraRight = Camera.Instance.Right;
            Vector3 cameraUp = Camera.Instance.Up;
            float interpolation = MathHelper.Clamp(_legacyAccumulator / LegacyStepSeconds, 0f, 1f);
            int quadCount = 0;

            for (int i = 0; i < _sparks.Length && quadCount < MaxSparks; i++)
            {
                SparkParticle spark = _sparks[i];
                if (!spark.Active || !spark.UseLightTexture)
                    continue;

                Vector3 center = Vector3.Lerp(spark.PreviousPosition, spark.Position, interpolation);
                float life = MathHelper.Clamp(spark.LifeTicks / (float)Math.Max(1, spark.MaxLifeTicks), 0f, 1f);
                float intensity = MathF.Pow(life, 0.7f) * alpha;
                float halfSize = 14f * spark.Scale * (0.75f + life * 0.35f) * (Scale / 1f);
                Vector3 right = cameraRight * halfSize;
                Vector3 up = cameraUp * halfSize;
                RotateBillboardAxes(ref right, ref up, spark.Rotation);
                WriteBillboardQuad(quadCount++, center, right, up,
                    ToAdditiveColor(spark.Color * intensity));
            }

            DrawBillboardBatch(_lightTexture, quadCount);
        }

        private void DrawBillboardBatch(Texture2D texture, int quadCount)
        {
            if (quadCount <= 0 || _billboardEffect == null)
                return;

            _billboardEffect.Texture = texture;
            _billboardEffect.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawUserIndexedPrimitives(
                PrimitiveType.TriangleList,
                _billboardVertices,
                0,
                quadCount * 4,
                BillboardIndices,
                0,
                quadCount * 2);
        }

        private void WriteBillboardQuad(
            int quadIndex,
            Vector3 center,
            Vector3 right,
            Vector3 up,
            Color color)
        {
            int vertex = quadIndex * 4;
            _billboardVertices[vertex] = new VertexPositionColorTexture(
                center - right - up, color, new Vector2(0f, 1f));
            _billboardVertices[vertex + 1] = new VertexPositionColorTexture(
                center + right - up, color, new Vector2(1f, 1f));
            _billboardVertices[vertex + 2] = new VertexPositionColorTexture(
                center + right + up, color, new Vector2(1f, 0f));
            _billboardVertices[vertex + 3] = new VertexPositionColorTexture(
                center - right + up, color, new Vector2(0f, 0f));
        }

        private void ClearSparks()
        {
            // Called every simulation step for helpers that never emit sparks (Imp, safe-zone raven).
            if (!_sparksUsed)
                return;
            Array.Clear(_sparks, 0, _sparks.Length);
            _sparksUsed = false;
        }

        private void ClearDarkRavenAttack()
        {
            _darkRavenAttackKind = null;
            _darkRavenAttackTargetId = NoDarkRavenTarget;
            _darkRavenAttackTime = 0;
            _darkRavenAttackFlashSpawned = false;
        }

        private static float TurnTowards(float current, float target, float maxStep)
        {
            float delta = MathHelper.WrapAngle(target - current);
            return MathHelper.WrapAngle(current + MathHelper.Clamp(delta, -maxStep, maxStep));
        }

        private static void RotateBillboardAxes(ref Vector3 right, ref Vector3 up, float radians)
        {
            float cosine = MathF.Cos(radians);
            float sine = MathF.Sin(radians);
            Vector3 originalRight = right;
            right = originalRight * cosine + up * sine;
            up = up * cosine - originalRight * sine;
        }

        private static Color ToAdditiveColor(Vector3 color)
        {
            return new Color(
                MathHelper.Clamp(color.X, 0f, 1f),
                MathHelper.Clamp(color.Y, 0f, 1f),
                MathHelper.Clamp(color.Z, 0f, 1f),
                1f);
        }

        private async Task<BMD?> PrepareModelWithFallbackAsync(
            string primaryPath,
            FlyingHelperKind kind)
        {
            string fileName = kind switch
            {
                FlyingHelperKind.GuardianAngel => "helper01.bmd",
                FlyingHelperKind.Imp => "helper02.bmd",
                FlyingHelperKind.DarkRaven => "DarkSpirit.bmd",
                FlyingHelperKind.Demon => "demon.bmd",
                FlyingHelperKind.SpiritOfGuardian => "maria.bmd",
                FlyingHelperKind.Rudolph => "xmas_deer.bmd",
                FlyingHelperKind.Panda => "PandaPet.bmd",
                FlyingHelperKind.PetUnicorn => "pet_unicorn.bmd",
                FlyingHelperKind.Skeleton => "skeletonpet.bmd",
                _ => string.Empty
            };

            string? inventoryPath = null;
            if (kind != FlyingHelperKind.DarkRaven)
            {
                short itemNumber = kind switch
                {
                    FlyingHelperKind.GuardianAngel => 0,
                    FlyingHelperKind.Imp => 1,
                    FlyingHelperKind.Demon => 64,
                    FlyingHelperKind.SpiritOfGuardian => 65,
                    FlyingHelperKind.Rudolph => 67,
                    FlyingHelperKind.Panda => 80,
                    FlyingHelperKind.PetUnicorn => 106,
                    FlyingHelperKind.Skeleton => 123,
                    _ => -1
                };
                if (itemNumber >= 0)
                {
                    var definition = ItemDatabase.GetItemDefinition(13, itemNumber);
                    inventoryPath = NormalizeModelPath(definition?.TexturePath);
                }
            }

            // Use the explicit S6 pet model path first for X-Shop pets (e.g. Item/PandaPet.bmd instead
            // of panda transformation ring), and the item database path first for legacy helpers.
            string?[] paths = kind == FlyingHelperKind.DarkRaven
                ? new[] { primaryPath, "Skill/darkspirit.bmd" }
                : IsS6XShopPet(kind)
                    ? new[] { primaryPath, inventoryPath, $"Item/{fileName}" }
                    : new[] { inventoryPath, primaryPath, $"Item/{fileName}" };

            for (int i = 0; i < paths.Length; i++)
            {
                string? path = paths[i];
                if (string.IsNullOrWhiteSpace(path))
                    continue;

                bool duplicate = false;
                for (int previous = 0; previous < i; previous++)
                {
                    if (string.Equals(paths[previous], path, StringComparison.OrdinalIgnoreCase))
                    {
                        duplicate = true;
                        break;
                    }
                }

                if (duplicate)
                    continue;

                var model = await BMDLoader.Instance.Prepare(path).ConfigureAwait(false);
                if (model != null)
                    return model;
            }

            return null;
        }

        private static string? NormalizeModelPath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            string normalized = path.Replace('\\', '/').TrimStart('/');
            if (normalized.StartsWith("Data/", StringComparison.OrdinalIgnoreCase))
                normalized = normalized[5..];

            return normalized;
        }

        private static async Task<Texture2D?> PrepareTextureAsync(string path)
        {
            try
            {
                await TextureLoader.Instance.Prepare(path);
                return await TextureLoader.Instance.PrepareAndGetTexture(path);
            }
            catch
            {
                return null;
            }
        }

        private static Texture2D CreateRadialTexture(GraphicsDevice graphicsDevice, int size, float exponent)
        {
            var texture = new Texture2D(graphicsDevice, size, size);
            var pixels = new Color[size * size];
            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) / radius;
                    float dy = (y - center) / radius;
                    float distance = MathF.Sqrt(dx * dx + dy * dy);
                    float intensity = MathF.Pow(MathHelper.Clamp(1f - distance, 0f, 1f), exponent);
                    pixels[y * size + x] = new Color(intensity, intensity, intensity, intensity);
                }
            }

            texture.SetData(pixels);
            return texture;
        }

        private static bool IsChaosCastleMap(short worldIndex) =>
            (worldIndex >= 18 && worldIndex <= 23) || worldIndex == 53 || worldIndex == 97;

        public override void Dispose()
        {
            _billboardEffect?.Dispose();
            _billboardEffect = null;

            if (_ownsSparkTexture)
                _sparkTexture?.Dispose();
            if (_ownsLightTexture)
                _lightTexture?.Dispose();

            _sparkTexture = null;
            _lightTexture = null;
            base.Dispose();
        }

        private struct SparkParticle
        {
            public bool Active;
            public bool UseLightTexture;
            public Vector3 Color;
            public Vector3 Position;
            public Vector3 PreviousPosition;
            public Vector3 VelocityPerTick;
            public float Rotation;
            public float RotationPerTick;
            public float Scale;
            public int LifeTicks;
            public int MaxLifeTicks;
        }

        private enum DarkRavenMotion
        {
            Flying,
            Landing,
            Standing
        }
    }
}

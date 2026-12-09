#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Graphics;
using Client.Main.Objects.Effects.Joints;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects.Effects
{
    /// <summary>
    /// Fire Burst (AT_SKILL_LONGPIER_ATTACK = 61, masters AT_SKILL_FIRE_BUST_UP..+4), SourceMain5.2:
    /// packet   WSclient.cpp:3985       PLAYER_ATTACK_STRIKE (ride / Fenrir), sound map eFirebust
    /// gate     ZzzCharacter.cpp:2705   AnimationFrame &gt;= 3 in the strike actions
    /// release  ZzzCharacter.cpp:4930   bone 0 (80,0,20): 3 x MODEL_PIER_PART sub 0 (yaw +90 / 0 / -90, offsets
    ///          (0,0,H), (0,0,H/2), (0,0,H/2) from the target, H = target BoundingBoxMax.z),
    ///          MODEL_DARKLORD_SKILL sub 0 + 1 (Light (1,0.6,0.3))
    /// pier     ZzzEffect.cpp:3483 (sub 0: LifeTime 20, Gravity 2, Velocity 10, HiddenMesh 1, Scale 1.2,
    ///          Direction (0,-26,0); sub 1: LifeTime = owner, HiddenMesh 0, Scale 0.5, Alpha (20 - LifeTime) / 5,
    ///          BITMAP_FIRE+1 sub 0), 13162 (sub 0: i &lt; Gravity steps of MoveHumming + Direction + sub 1 FpsChecked,
    ///          SOUND_ATTACK_FIRE_BUST_EXP every tick; sub 1: LifeTime &lt; 5 Alpha / 1.3^F), no PlayAnimation / MoveParticle
    /// flash    ZzzEffect.cpp:3551 (LifeTime 10, Scale 0.2, Velocity 0.1, Angle (45, +-45, 0)), 13236 (break),
    ///          ZzzObject.cpp:954 (BodyLight = Light)
    /// fire     ZzzEffectParticle.cpp (BITMAP_FIRE+1 sub 0: defaults, LifeTime 2, static, Fire02.jpg additive)
    /// </summary>
    internal sealed class FireBurstEffect : SourceSkillEffectBase
    {
        private const string PierPartModelPath = "Skill/PierPart.bmd";           // MODEL_PIER_PART
        private const string DarkLordSkillModelPath = "Skill/DarkLordSkill.bmd"; // MODEL_DARKLORD_SKILL
        private const string FireTexturePath = "Effect/Fire02.jpg";              // BITMAP_FIRE + 1 (64x64)
        private const string FlameTexturePath = "Effect/Flame01.jpg";            // BITMAP_FLAME (64x64)
        private const string ExplosionTexturePath = "Effect/Explotion01.jpg";    // BITMAP_EXPLOTION (4x4, 256x256)
        private const string SparkTexturePath = "Effect/Spark03.jpg";            // BITMAP_SPARK
        private const string ExplosionSoundPath = "Sound/eFirebustBoom.wav";     // SOUND_ATTACK_FIRE_BUST_EXP

        private const float SegmentSpacing = 22f;
        private const float ImpactRadius = 46f;
        private static readonly Vector3 FlashLight = new(1.0f, 0.62f, 0.24f);
        private static readonly Vector3 HeadWarmLight = new(1.45f, 0.85f, 0.36f);
        private static readonly Vector3 SegmentWarmLight = new(1.25f, 0.68f, 0.26f);
        private static readonly Vector3 FlameBrightColor = new(1.0f, 0.56f, 0.14f);
        private static readonly Vector3 FlameDeepColor = new(0.92f, 0.22f, 0.04f);
        private static readonly Vector3 HeadGlowColor = new(1.0f, 0.52f, 0.12f);
        private static readonly Vector3 ImpactColor = new(1.0f, 0.65f, 0.22f);
        private static readonly Vector3 SparkColor = new(1.0f, 0.72f, 0.28f);

        private struct Head
        {
            public bool Live;
            public bool Impacted;
            public Vector3 Position;
            public Vector3 Angle;
            public Vector3 Offset;
            public float Velocity;
            public float Gravity;
            public float LifeTime;
            public float SegmentCarry;
            public float Travelled;
        }

        private struct Segment
        {
            public bool Live;
            public Vector3 Position;
            public Vector3 Angle;
            public float Alpha;
            public float LifeTime;
        }

        private struct Fire
        {
            public bool Live;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Scale;
            public float Rotation;
            public float Spin;
            public float LifeTime;
            public float MaxLifeTime;
        }

        private struct Flash
        {
            public bool Live;
            public Vector3 Position;
            public Vector3 Angle;
            public float Frame;
            public float LifeTime;
        }

        private struct ImpactBurst
        {
            public bool Live;
            public Vector3 Position;
            public float Scale;
            public float LifeTime;
            public float MaxLifeTime;
        }

        private struct Spark
        {
            public bool Live;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Scale;
            public float Rotation;
            public float LifeTime;
            public float MaxLifeTime;
        }

        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        private readonly ushort _targetId;
        private readonly Head[] _heads = new Head[3];
        private readonly Segment[] _segments = new Segment[IsMobile ? 108 : 144];
        private readonly Fire[] _fires = new Fire[IsMobile ? 120 : 180];
        private readonly Flash[] _flashes = new Flash[2];
        private readonly ImpactBurst[] _impacts = new ImpactBurst[3];
        private readonly Spark[] _sparks = new Spark[18];
        private int _segmentCursor;
        private int _fireCursor;
        private int _sparkCursor;
        private int _explosionSoundTick;
        private WalkerObject? _target;
        private Vector3 _lastTargetPos;
        private SourceModelRenderer? _headRenderer;
        private SourceModelRenderer? _segmentRenderer;
        private SourceModelRenderer? _flashRenderer;
        private Texture2D? _fireTexture;
        private Texture2D? _flameTexture;
        private Texture2D? _explosionTexture;
        private Texture2D? _sparkTexture;

        // Dynamic lights (slot 0: homing heads, slot 1: cast/impact flash).
        private static readonly Vector3 FireLightColor = new(1f, 0.50f, 0.16f);
        private Vector3 _castPosition;
        private float _lightAge;

        public FireBurstEffect(WalkerObject caster, ushort targetId)
            : base(caster, triggerFrame: 3f, triggerTimeoutSeconds: 14f * 0.04f, maxQuads: IsMobile ? 160 : 224)
        {
            _targetId = targetId;
        }

        protected override async Task LoadEffectContent()
        {
            _headRenderer = await LoadModel(PierPartModelPath, -1, 1);
            _segmentRenderer = await LoadModel(PierPartModelPath, -1, 0);
            _flashRenderer = await LoadModel(DarkLordSkillModelPath, -2); // Additive starburst flash

            if (_headRenderer != null)
            {
                _headRenderer.AnimationSpeed = 0f;
                _headRenderer.UseNormalBlend();
                _headRenderer.ChromeBrightPass = true;
                _headRenderer.ChromePassHiddenMesh = 1;
            }

            if (_segmentRenderer != null)
            {
                _segmentRenderer.AnimationSpeed = 0f;
                _segmentRenderer.UseNormalBlend();
                _segmentRenderer.ChromeBrightPass = true;
                _segmentRenderer.ChromePassHiddenMesh = 0;
            }

            if (_flashRenderer != null)
            {
                _flashRenderer.AnimationSpeed = 0f;
            }

            _fireTexture = await LoadTexture(FireTexturePath);
            _flameTexture = await LoadTexture(FlameTexturePath);
            _explosionTexture = await LoadTexture(ExplosionTexturePath);
            _sparkTexture = await LoadTexture(SparkTexturePath);
            await SoundController.Instance.PreloadSoundAsync(ExplosionSoundPath);
        }

        protected override void OnStart()
        {
            if (World is WalkableWorldControl walkable && walkable.TryGetWalkerById(_targetId, out WalkerObject target))
                _target = target;

            Vector3 position = CasterPosition + Vector3.UnitZ * 100f;
            if (Caster is PlayerObject player && player.TryGetBoneWorldMatrix(0, out Matrix bone))
                position = Vector3.Transform(new Vector3(80f, 0f, 20f), bone);

            _castPosition = position;
            float yaw = CasterYawDegrees;
            if (_target != null && _target.Status != Models.GameControlStatus.Disposed)
            {
                _lastTargetPos = _target.WorldPosition.Translation;
            }
            else
            {
                // Fallback forward target so chains always arc cleanly even if target died on packet arrival.
                Vector3 forward = SourceJointMath.Rotate(new Vector3(0f, -420f, 0f), new Vector3(0f, 0f, yaw));
                _lastTargetPos = CasterPosition + forward;
            }

            float height = MathF.Max(80f, _target?.BoundingBoxLocal.Max.Z ?? 110f);
            SpawnHead(0, position, yaw + 85f, new Vector3(0f, 0f, height * 0.85f));
            SpawnHead(1, position, yaw, new Vector3(0f, 0f, height * 0.50f));
            SpawnHead(2, position, yaw - 85f, new Vector3(0f, 0f, height * 0.50f));

            // Cast flash starburst at the weapon
            for (int i = 0; i < 2; i++)
                _flashes[i] = new Flash { Live = true, Position = position, Angle = new Vector3(45f, 45f - 90f * i, 0f), LifeTime = 10f };
        }

        private void SpawnHead(int index, Vector3 position, float yaw, Vector3 offset)
        {
            _heads[index] = new Head
            {
                Live = true,
                Impacted = false,
                Position = position,
                Angle = new Vector3(0f, 0f, yaw),
                Offset = offset,
                Velocity = 12f,
                Gravity = 1.6f,
                LifeTime = 20f,
                SegmentCarry = SegmentSpacing * 0.5f,
                Travelled = 0f,
            };
        }

        protected override void OnTick(float factor)
        {
            if (_target != null)
            {
                if (_target.Status == Models.GameControlStatus.Disposed)
                    _target = null;
                else
                    _lastTargetPos = _target.WorldPosition.Translation;
            }

            for (int h = 0; h < _heads.Length; h++)
            {
                ref Head head = ref _heads[h];
                if (!head.Live)
                    continue;

                Vector3 targetPoint = _lastTargetPos + head.Offset;
                Vector3 prevPos = head.Position;
                Vector3 prevAngle = head.Angle;

                // Smooth sub-stepped homing so curves stay sweeping and continuous at any FPS.
                float turnRate = head.Velocity + (head.LifeTime < 12f ? 6f : 0f);
                float dist = SourceJointMath.MoveHumming(ref head.Position, ref head.Angle, targetPoint, turnRate, factor);

                if (head.LifeTime > 12f && FpsCheck(2, factor))
                    head.Angle.X += head.Angle.X < -90f ? 14f * factor : -14f * factor;

                head.Velocity += 0.55f * factor;
                head.Gravity += 0.10f * factor;

                float stepSpeed = (28f + (head.Gravity - 1.6f) * 18f) * factor;
                if (dist < stepSpeed)
                {
                    head.Position = targetPoint;
                }
                else
                {
                    head.Position += SourceJointMath.Rotate(new Vector3(0f, -stepSpeed, 0f), head.Angle);
                }

                Vector3 delta = head.Position - prevPos;
                float moved = delta.Length();
                if (moved > 0.001f)
                {
                    float remaining = moved;
                    float walked = 0f;
                    while (head.SegmentCarry + remaining >= SegmentSpacing)
                    {
                        float need = SegmentSpacing - head.SegmentCarry;
                        walked += need;
                        remaining -= need;
                        head.SegmentCarry = 0f;
                        head.Travelled += SegmentSpacing;

                        float t = MathHelper.Clamp(walked / moved, 0f, 1f);
                        Vector3 segPos = Vector3.Lerp(prevPos, head.Position, t);
                        Vector3 segAng = Vector3.Lerp(prevAngle, head.Angle, t);
                        SpawnSegment(segPos, segAng, head.LifeTime, head.Travelled);
                    }
                    head.SegmentCarry += remaining;
                }

                if (!head.Impacted && Vector3.Distance(head.Position, targetPoint) <= ImpactRadius)
                {
                    head.Impacted = true;
                    head.Live = false;
                    SpawnImpact(h, targetPoint);
                    if (++_explosionSoundTick <= 2)
                        SoundController.Instance.PlayBufferSingleChannel(ExplosionSoundPath);
                    continue;
                }

                head.LifeTime -= factor;
                if (head.LifeTime <= 0f)
                {
                    head.Live = false;
                    if (!head.Impacted)
                        SpawnImpact(h, head.Position);
                }
            }

            float fade = MathF.Pow(1f / 1.25f, factor);
            for (int i = 0; i < _segments.Length; i++)
            {
                ref Segment s = ref _segments[i];
                if (!s.Live)
                    continue;
                if (s.LifeTime < 5f)
                    s.Alpha *= fade;
                s.LifeTime -= factor;
                if (s.LifeTime <= 0f)
                    s.Live = false;
            }

            for (int i = 0; i < _fires.Length; i++)
            {
                ref Fire f = ref _fires[i];
                if (!f.Live)
                    continue;
                f.Position += f.Velocity * factor;
                f.Rotation += f.Spin * factor;
                f.LifeTime -= factor;
                if (f.LifeTime <= 0f)
                    f.Live = false;
            }

            for (int i = 0; i < _flashes.Length; i++)
            {
                ref Flash f = ref _flashes[i];
                if (!f.Live)
                    continue;
                f.Frame += 0.1f * factor;
                f.LifeTime -= factor;
                if (f.LifeTime <= 0f)
                    f.Live = false;
            }

            for (int i = 0; i < _impacts.Length; i++)
            {
                ref ImpactBurst b = ref _impacts[i];
                if (!b.Live)
                    continue;
                b.LifeTime -= factor;
                if (b.LifeTime <= 0f)
                    b.Live = false;
            }

            for (int i = 0; i < _sparks.Length; i++)
            {
                ref Spark sp = ref _sparks[i];
                if (!sp.Live)
                    continue;
                sp.Position += sp.Velocity * factor;
                sp.Velocity.Z -= 2.4f * factor;
                sp.Rotation += 12f * factor;
                sp.LifeTime -= factor;
                if (sp.LifeTime <= 0f)
                    sp.Live = false;
            }

            UpdateLights(factor);
        }

        private void UpdateLights(float factor)
        {
            _lightAge += factor * 0.04f;

            Vector3 sum = Vector3.Zero;
            float life = 0f;
            int live = 0;
            for (int i = 0; i < _heads.Length; i++)
            {
                ref Head h = ref _heads[i];
                if (!h.Live)
                    continue;
                sum += h.Position;
                life = MathF.Max(life, h.LifeTime);
                live++;
            }

            if (live > 0)
            {
                float k = MathF.Min(1f, _lightAge / 0.08f) * MathHelper.Clamp(life / 5f, 0f, 1f);
                Lights.Set(0, sum / live, FireLightColor, 260f, 1.35f * k * EffectLights.Flicker(_lightAge, 0.7f, 0.15f));
            }
            else
            {
                Lights.Hide(0);
            }

            float flash = MathF.Min(1f, _lightAge / 0.04f) * EffectLights.Flash(_lightAge, 0.35f, 1.4f);
            if (flash > 0f)
                Lights.Set(1, _castPosition, FireLightColor, 200f, 1.0f * flash);
            else
                Lights.Hide(1);
        }

        private void SpawnSegment(Vector3 position, Vector3 angle, float ownerLifeTime, float travelled)
        {
            int segIdx = _segmentCursor;
            _segmentCursor = (_segmentCursor + 1) % _segments.Length;
            float initialAlpha = MathHelper.Clamp(0.55f + (20f - ownerLifeTime) / 6f, 0.55f, 1f);
            _segments[segIdx] = new Segment
            {
                Live = true,
                Position = position,
                Angle = angle,
                LifeTime = MathF.Max(8f, ownerLifeTime),
                Alpha = initialAlpha,
            };

            // Avoid stacking fire sprites on top of the caster in the first 35 units (prevents white blowout).
            if (travelled < 35f)
                return;

            int fireIdx = _fireCursor;
            _fireCursor = (_fireCursor + 1) % _fires.Length;
            float maxLife = 6.5f + MuGame.Random.Next(30) * 0.1f;
            _fires[fireIdx] = new Fire
            {
                Live = true,
                Position = position + new Vector3(
                    (MuGame.Random.Next(12) - 6) * 0.8f,
                    (MuGame.Random.Next(12) - 6) * 0.8f,
                    (MuGame.Random.Next(10) - 3) * 0.8f),
                Velocity = new Vector3(
                    (MuGame.Random.Next(10) - 5) * 0.35f,
                    (MuGame.Random.Next(10) - 5) * 0.35f,
                    2.8f + MuGame.Random.Next(20) * 0.12f),
                Scale = 0.62f + MuGame.Random.Next(26) * 0.01f,
                Rotation = MuGame.Random.Next(360),
                Spin = (MuGame.Random.Next(2) == 0 ? 1f : -1f) * (3f + MuGame.Random.Next(4)),
                LifeTime = maxLife,
                MaxLifeTime = maxLife,
            };
        }

        private void SpawnImpact(int headIndex, Vector3 position)
        {
            if (headIndex >= 0 && headIndex < _impacts.Length)
            {
                _impacts[headIndex] = new ImpactBurst
                {
                    Live = true,
                    Position = position + new Vector3(
                        (MuGame.Random.Next(24) - 12),
                        (MuGame.Random.Next(24) - 12),
                        (MuGame.Random.Next(16) - 4)),
                    Scale = 0.68f + MuGame.Random.Next(18) * 0.01f,
                    LifeTime = 12f,
                    MaxLifeTime = 12f,
                };
            }

            // Scatter 5 hot ember sparks from each chain impact
            for (int k = 0; k < 5; k++)
            {
                int idx = _sparkCursor;
                _sparkCursor = (_sparkCursor + 1) % _sparks.Length;
                float ang = MathHelper.ToRadians(MuGame.Random.Next(360));
                float spd = 8f + MuGame.Random.Next(12);
                float maxLife = 8f + MuGame.Random.Next(6);
                _sparks[idx] = new Spark
                {
                    Live = true,
                    Position = position,
                    Velocity = new Vector3(MathF.Cos(ang) * spd, MathF.Sin(ang) * spd, 8f + MuGame.Random.Next(10)),
                    Scale = 0.38f + MuGame.Random.Next(22) * 0.01f,
                    Rotation = MuGame.Random.Next(360),
                    LifeTime = maxLife,
                    MaxLifeTime = maxLife,
                };
            }
        }

        protected override bool HasActiveContent()
        {
            for (int i = 0; i < _heads.Length; i++) if (_heads[i].Live) return true;
            for (int i = 0; i < _flashes.Length; i++) if (_flashes[i].Live) return true;
            for (int i = 0; i < _segments.Length; i++) if (_segments[i].Live) return true;
            for (int i = 0; i < _fires.Length; i++) if (_fires[i].Live) return true;
            for (int i = 0; i < _impacts.Length; i++) if (_impacts[i].Live) return true;
            for (int i = 0; i < _sparks.Length; i++) if (_sparks[i].Live) return true;
            return false;
        }

        private static Vector3 ToRadians(Vector3 deg) =>
            new(MathHelper.ToRadians(deg.X), MathHelper.ToRadians(deg.Y), MathHelper.ToRadians(deg.Z));

        protected override void OnDraw()
        {
            if (_segmentRenderer != null)
            {
                for (int i = 0; i < _segments.Length; i++)
                {
                    ref Segment s = ref _segments[i];
                    if (s.Live)
                        _segmentRenderer.DrawInstance(s.Position, ToRadians(s.Angle), 0.56f, SegmentWarmLight, 1f,
                            MathF.Round(MathHelper.Clamp(s.Alpha, 0.003f, 1f) * 50f) / 50f);
                }
            }

            if (_headRenderer != null)
            {
                for (int i = 0; i < _heads.Length; i++)
                {
                    ref Head h = ref _heads[i];
                    if (h.Live)
                        _headRenderer.DrawInstance(h.Position, ToRadians(h.Angle), 1.15f, HeadWarmLight, 1f);
                }
            }

            if (_flashRenderer != null)
            {
                for (int i = 0; i < _flashes.Length; i++)
                {
                    ref Flash f = ref _flashes[i];
                    if (!f.Live)
                        continue;
                    float intensity = MathHelper.Clamp(f.LifeTime / 10f, 0f, 1f);
                    _flashRenderer.SetAnimationTime(f.Frame);
                    _flashRenderer.Update(LastGameTime);
                    _flashRenderer.DrawInstance(f.Position, ToRadians(f.Angle), 0.22f, FlashLight * intensity, intensity);
                }
            }

            // Blazing flame trail along the chains (rich orange-to-crimson, never blown-out white)
            Texture2D? trailTex = _flameTexture ?? _fireTexture;
            if (trailTex != null && Batch.Begin(trailTex, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _fires.Length; i++)
                {
                    ref Fire f = ref _fires[i];
                    if (!f.Live)
                        continue;
                    float t = MathHelper.Clamp(f.LifeTime / MathF.Max(0.01f, f.MaxLifeTime), 0f, 1f);
                    Vector3 color = Vector3.Lerp(FlameDeepColor, FlameBrightColor, t) * (0.25f + 0.75f * t);
                    float scale = f.Scale * (0.35f + 0.65f * t);
                    Batch.AddSprite(f.Position, scale, color, f.Rotation);
                }
                Batch.End();
            }

            // Fiery core glow on each flying chain head
            if (_fireTexture != null && Batch.Begin(_fireTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _heads.Length; i++)
                {
                    ref Head h = ref _heads[i];
                    if (!h.Live)
                        continue;
                    float fadeIn = MathHelper.Clamp(h.Travelled / 60f, 0.25f, 1f);
                    Batch.AddSprite(h.Position, 1.05f, HeadGlowColor * fadeIn, _lightAge * 360f + i * 120f);
                }
                Batch.End();
            }

            // Animated fire impact burst on target hit (Explotion01.jpg has 10 valid frames 0..9; cells 10..15 are solid white!)
            if (_explosionTexture != null && Batch.Begin(_explosionTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _impacts.Length; i++)
                {
                    ref ImpactBurst b = ref _impacts[i];
                    if (!b.Live)
                        continue;
                    float elapsed = MathHelper.Clamp(1f - b.LifeTime / MathF.Max(0.01f, b.MaxLifeTime), 0f, 0.999f);
                    int frame = Math.Clamp((int)(elapsed * 10f), 0, 9);
                    float u = (frame % 4) * 0.25f + 0.005f;
                    float v = (frame / 4) * 0.25f + 0.005f;
                    float size = _explosionTexture.Width * 0.25f * b.Scale * 2.0f;
                    Vector3 color = ImpactColor * MathHelper.Clamp(1.1f - elapsed * 0.55f, 0.1f, 1f);
                    Batch.AddSpriteRegion(b.Position, size, size, color, 0f, u, v, 0.25f - 0.01f, 0.25f - 0.01f);
                }
                Batch.End();
            }

            // Hot ember sparks flying out from impacts
            if (_sparkTexture != null && Batch.Begin(_sparkTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _sparks.Length; i++)
                {
                    ref Spark sp = ref _sparks[i];
                    if (!sp.Live)
                        continue;
                    float t = MathHelper.Clamp(sp.LifeTime / MathF.Max(0.01f, sp.MaxLifeTime), 0f, 1f);
                    Batch.AddSprite(sp.Position, sp.Scale * (0.4f + 0.6f * t), SparkColor * t, sp.Rotation);
                }
                Batch.End();
            }
        }

        protected override void DisposeEffect()
        {
            _headRenderer?.Dispose();
            _segmentRenderer?.Dispose();
            _flashRenderer?.Dispose();
        }
    }
}

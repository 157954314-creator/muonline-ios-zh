#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Controllers;
using Client.Main.Graphics;
using Client.Main.Models;
using Client.Main.Objects.Effects.Joints;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects.Effects
{
    /// <summary>
    /// High-visibility Fairy Elf support cast effect (Heal sub 1, Greater Defense sub 2, Greater Damage / summons sub 3).
    /// Features vivid dual-layer terrain rune circles (Magic_Ground1/2), luminous rising twin spring-blue
    /// healing rings (JointThunder01), bold spiraling energy wisps, and clearly visible ascending starlight motes.
    /// </summary>
    internal sealed class HealingCircleEffect : SourceSkillEffectBase
    {
        private const string MagicOuterTexturePath = "Effect/Magic_Ground2.jpg"; // 128x128 pure white max=255
        private const string MagicInnerTexturePath = "Effect/Magic_Ground1.jpg"; // 128x128 pure white max=255
        private const string RibbonTexturePath = "Effect/JointThunder01.jpg";    // 256x32 pure white seamless beam
        private const string GlowTexturePath = "Effect/flare02.jpg";             // 64x64 bright neutral glow
        private const string StarTexturePath = "Effect/Shiny02.jpg";             // 32x64 crisp star core
        private const float ReleaseDelaySeconds = 14f * 0.04f;
        private const int RingSegments = 28;
        private const int MaxWisps = 64;
        private const int MaxSparkles = 30;

        private struct HealingWisp
        {
            public bool Live;
            public Vector3 Position;
            public Vector3 Angle;
            public Vector3 Light;
            public float Velocity;
            public float LifeTime;
            public float MaxLifeTime;
            public bool Flash;
            public Vector3 FlashPosition;
            public SourceTrail Trail;
        }

        private struct HealingSparkle
        {
            public bool Live;
            public float Angle;
            public float Radius;
            public float Height;
            public float RiseSpeed;
            public float AngularSpeed;
            public float Age;
            public float Lifetime;
            public float Scale;
            public bool WarmAccent;
        }

        private readonly WalkerObject _owner;
        private readonly int _subType;
        private readonly Vector3 _tint;
        private readonly Vector3 _accentTint;
        private readonly string? _sound;
        private readonly HealingWisp[] _wisps = new HealingWisp[MaxWisps];
        private readonly HealingSparkle[] _sparkles = new HealingSparkle[MaxSparkles];

        private Texture2D? _magicOuterTexture;
        private Texture2D? _magicInnerTexture;
        private Texture2D? _ribbonTexture;
        private Texture2D? _glowTexture;
        private Texture2D? _starTexture;

        private Vector3 _center;
        private float _angleZ;
        private float _lifeTime;
        private float _totalLifeTime;
        private float _age;
        private float _spawnAccumulator;
        private float _sparkleAccumulator;

        public HealingCircleEffect(WalkerObject caster, WalkerObject owner, int subType, string? sound)
            : base(caster, 5f, ReleaseDelaySeconds, 512)
        {
            _owner = owner;
            _subType = subType;
            _sound = sound;

            switch (subType)
            {
                case 2: // Greater Defense — vivid emerald jade
                    _tint = new Vector3(0.18f, 1.0f, 0.58f);
                    _accentTint = new Vector3(0.68f, 1.0f, 0.88f);
                    break;
                case 3: // Greater Damage / Summon — blazing amber gold
                    _tint = new Vector3(1.0f, 0.70f, 0.22f);
                    _accentTint = new Vector3(1.0f, 0.92f, 0.56f);
                    break;
                default: // Heal (subType 1) — luminous spring sky blue & pearl white
                    _tint = new Vector3(0.24f, 0.88f, 1.0f);
                    _accentTint = new Vector3(0.84f, 0.97f, 1.0f);
                    break;
            }

            if (!string.IsNullOrEmpty(_sound))
                SoundController.Instance.PlayBuffer(_sound);
        }

        protected override async Task LoadEffectContent()
        {
            _magicOuterTexture = await LoadTexture(MagicOuterTexturePath);
            _magicInnerTexture = await LoadTexture(MagicInnerTexturePath);
            _ribbonTexture = await LoadTexture(RibbonTexturePath);
            _glowTexture = await LoadTexture(GlowTexturePath);
            _starTexture = await LoadTexture(StarTexturePath);
        }

        protected override void OnStart()
        {
            _center = OwnerAlive ? _owner.WorldPosition.Translation : CasterPosition;
            _angleZ = MathHelper.ToDegrees(_owner.Angle.Z);
            _totalLifeTime = _subType == 1 ? 36f : 28f; // 1.44s Heal / 1.12s Buff cast
            _lifeTime = _totalLifeTime;
            _age = 0f;
            _spawnAccumulator = 2f;
            _sparkleAccumulator = 4f;
        }

        private bool OwnerAlive => _owner.Status != GameControlStatus.Disposed && _owner.World != null;

        protected override void OnTick(float factor)
        {
            if (OwnerAlive)
            {
                _center = _owner.WorldPosition.Translation;
                Position = _center;
            }

            float dt = factor * 0.04f;
            _age += factor;

            if (_lifeTime > 0f)
            {
                if (_lifeTime > _totalLifeTime * 0.22f)
                {
                    _spawnAccumulator += factor * (_subType == 1 ? 1.35f : 1.05f);
                    while (_spawnAccumulator >= 1f)
                    {
                        _spawnAccumulator -= 1f;
                        CreateHealingWisps(2);
                    }

                    _sparkleAccumulator += dt * (_subType == 1 ? 26f : 16f);
                    while (_sparkleAccumulator >= 1f)
                    {
                        _sparkleAccumulator -= 1f;
                        SpawnSparkle();
                    }
                }

                _lifeTime -= factor;
            }

            float lightDuration = _totalLifeTime + 12f;
            Vector3 glowPosition = _center + Vector3.UnitZ * 80f;
            Lights.Set(0, glowPosition, _tint, 320f, 1.05f * EffectLights.Envelope(_age, lightDuration, 4f, 16f));

            Vector3 target = _center + new Vector3(0f, 0f, 100f);
            for (int i = 0; i < _wisps.Length; i++)
            {
                ref HealingWisp w = ref _wisps[i];
                if (!w.Live)
                    continue;

                SourceJointMath.AngleBasis(w.Angle, out Vector3 right, out Vector3 forward, out Vector3 up);
                w.Position += -forward * (w.Velocity * factor);
                w.Velocity += factor * 3.6f;
                SourceJointMath.MoveHumming(ref w.Position, ref w.Angle, target, 11f, factor);

                float progress = 1f - MathHelper.Clamp(w.LifeTime / w.MaxLifeTime, 0f, 1f);
                float luminosity = MathF.Sin(progress * MathF.PI);
                w.Light = Vector3.Lerp(_tint, _accentTint, progress * 0.65f) * luminosity;
                w.Flash = w.LifeTime > 0.6f && w.LifeTime <= 2.0f;
                w.FlashPosition = target;

                w.Trail.Push(w.Position, right, up, 12f);
                w.LifeTime -= factor;
                if (w.LifeTime < 0f)
                    w.Live = false;
            }

            for (int i = 0; i < _sparkles.Length; i++)
            {
                ref HealingSparkle s = ref _sparkles[i];
                if (!s.Live)
                    continue;

                s.Age += dt;
                if (s.Age >= s.Lifetime)
                {
                    s.Live = false;
                    continue;
                }

                s.Height += s.RiseSpeed * dt;
                s.Angle += s.AngularSpeed * dt;
            }
        }

        private void CreateHealingWisps(int count)
        {
            int maxTails = SourceJointMath.ScaledMaxTails(5);
            for (int j = 0; j < count; j++)
            {
                var angle = new Vector3(MuGame.Random.Next(20, 75), 0f, MuGame.Random.Next(360));
                float startDist = MathHelper.Lerp(120f, 175f, (float)MuGame.Random.NextDouble());
                Vector3 start = _center - SourceJointMath.Rotate(new Vector3(0f, -startDist, 0f), angle);
                start.Z = _center.Z + MathHelper.Lerp(18f, 95f, (float)MuGame.Random.NextDouble());

                for (int i = 0; i < _wisps.Length; i++)
                {
                    ref HealingWisp w = ref _wisps[i];
                    if (w.Live)
                        continue;

                    w.Live = true;
                    w.Position = start;
                    w.Angle = angle;
                    w.Velocity = 1.8f;
                    w.MaxLifeTime = 14f;
                    w.LifeTime = 14f;
                    w.Flash = false;
                    w.Light = Vector3.Zero;
                    if (w.Trail == null || w.Trail.MaxTails != maxTails)
                        w.Trail = new SourceTrail(maxTails);
                    else
                        w.Trail.Clear();
                    w.Trail.Push(start, angle, 12f);
                    break;
                }
            }
        }

        private void SpawnSparkle()
        {
            for (int i = 0; i < _sparkles.Length; i++)
            {
                ref HealingSparkle s = ref _sparkles[i];
                if (s.Live)
                    continue;

                s.Live = true;
                s.Angle = (float)(MuGame.Random.NextDouble() * MathHelper.TwoPi);
                s.Radius = MathHelper.Lerp(28f, 84f, (float)MuGame.Random.NextDouble());
                s.Height = MathHelper.Lerp(14f, 52f, (float)MuGame.Random.NextDouble());
                s.RiseSpeed = MathHelper.Lerp(62f, 108f, (float)MuGame.Random.NextDouble());
                s.AngularSpeed = (i % 2 == 0 ? 1f : -1f) * MathHelper.Lerp(0.9f, 1.7f, (float)MuGame.Random.NextDouble());
                s.Age = 0f;
                s.Lifetime = MathHelper.Lerp(0.75f, 1.25f, (float)MuGame.Random.NextDouble());
                s.Scale = MathHelper.Lerp(0.82f, 1.28f, (float)MuGame.Random.NextDouble());
                s.WarmAccent = _subType == 1 && (i % 4 == 0);
                return;
            }
        }

        protected override bool HasActiveContent()
        {
            if (_lifeTime > 0f)
                return true;
            for (int i = 0; i < _wisps.Length; i++)
                if (_wisps[i].Live)
                    return true;
            for (int i = 0; i < _sparkles.Length; i++)
                if (_sparkles[i].Live)
                    return true;
            return false;
        }

        protected override void OnDraw()
        {
            float ownerScale = OwnerAlive ? MathHelper.Clamp(_owner.TotalScale, 0.75f, 1.35f) : 1f;

            // 1. Vivid dual-layer terrain rune circle (double-pass additive)
            if (_lifeTime > 0f && _totalLifeTime > 0f)
            {
                float progress = 1f - MathHelper.Clamp(_lifeTime / _totalLifeTime, 0f, 1f);
                float easeOut = 1f - (1f - progress) * (1f - progress);
                float alpha = progress < 0.12f
                    ? progress / 0.12f
                    : (progress > 0.65f ? (1f - progress) / 0.35f : 1f);
                alpha = MathHelper.Clamp(alpha, 0f, 1f);

                float outerSize = MathHelper.Lerp(0.95f, 3.05f, easeOut) * ownerScale;
                float innerSize = MathHelper.Lerp(0.70f, 2.35f, easeOut) * ownerScale;
                float rotOuter = -_angleZ + _age * 2.1f;
                float rotInner = -_angleZ - _age * 2.8f;

                if (Batch.Begin(_magicOuterTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
                {
                    Batch.AddTerrainDecal(World?.Terrain, _center.X, _center.Y, outerSize, outerSize, _tint * alpha, rotOuter, 1f, height: 5.5f);
                    Batch.AddTerrainDecal(World?.Terrain, _center.X, _center.Y, outerSize * 0.95f, outerSize * 0.95f, _accentTint * (0.65f * alpha), rotOuter + 12f, 1f, height: 6.5f);
                    Batch.End();
                }

                if (Batch.Begin(_magicInnerTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
                {
                    Batch.AddTerrainDecal(World?.Terrain, _center.X, _center.Y, innerSize, innerSize, _accentTint * (0.95f * alpha), rotInner, 1f, height: 7.5f);
                    Batch.End();
                }

                // 2. Signature luminous rising healing rings sweeping smoothly feet -> head
                if (progress < 0.92f)
                {
                    DrawRisingCastRings(progress / 0.92f, ownerScale);
                }
            }

            // 3. Bold spiraling homing energy wisps
            if (Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _wisps.Length; i++)
                {
                    ref HealingWisp w = ref _wisps[i];
                    if (w.Live)
                        Batch.AddTrail(w.Trail, SourceQuadBatch.TrailFaces.Both, w.Light, SourceQuadBatch.TrailShade.Flat, w.Trail.MaxTails - 1);
                }
                Batch.End();
            }

            // 4. Prominent ascending starlight halos & arrival bloom
            if (Batch.Begin(_glowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _wisps.Length; i++)
                {
                    ref HealingWisp w = ref _wisps[i];
                    if (w.Live && w.Flash)
                        Batch.AddSprite(w.FlashPosition, 1.35f * ownerScale, w.Light * 0.85f, _age * 16f + i * 25f);
                }

                for (int i = 0; i < _sparkles.Length; i++)
                {
                    ref HealingSparkle s = ref _sparkles[i];
                    if (!s.Live)
                        continue;

                    float p = s.Age / s.Lifetime;
                    float fade = MathF.Sin(p * MathF.PI);
                    Vector3 pos = GetSparklePosition(in s, ownerScale);
                    Vector3 col = s.WarmAccent ? new Vector3(1.0f, 0.94f, 0.72f) : _accentTint;
                    Batch.AddSprite(pos, s.Scale * ownerScale * (0.82f + 0.28f * fade), col * fade, s.Age * 50f);
                }
                Batch.End();
            }

            // 5. Crisp starlight cores inside ascending sparkles
            if (Batch.Begin(_starTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < _sparkles.Length; i++)
                {
                    ref HealingSparkle s = ref _sparkles[i];
                    if (!s.Live)
                        continue;

                    float p = s.Age / s.Lifetime;
                    float fade = MathF.Sin(p * MathF.PI);
                    Vector3 pos = GetSparklePosition(in s, ownerScale);
                    Batch.AddSprite(pos, s.Scale * ownerScale * 0.95f, _accentTint * fade, -s.Age * 45f);
                }
                Batch.End();
            }
        }

        private void DrawRisingCastRings(float t, float ownerScale)
        {
            if (!Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearWrap))
                return;

            // Heal gets twin luminous rings sweeping up the whole body; Defense/Damage cast gets one crisp rising ring
            DrawSingleHorizontalRing(t, radiusStart: 84f, radiusEnd: 56f, bandHeight: 28f, intensity: 1.0f, uScroll: -_age * 0.04f, ownerScale);
            if (_subType == 1 && t > 0.18f)
            {
                float t2 = MathHelper.Clamp((t - 0.18f) / 0.82f, 0f, 1f);
                DrawSingleHorizontalRing(t2, radiusStart: 72f, radiusEnd: 46f, bandHeight: 20f, intensity: 0.85f, uScroll: _age * 0.05f, ownerScale);
            }

            Batch.End();
        }

        private void DrawSingleHorizontalRing(float t, float radiusStart, float radiusEnd, float bandHeight, float intensity, float uScroll, float ownerScale)
        {
            float ease = 1f - (1f - t) * (1f - t);
            float alpha = MathF.Sin(t * MathF.PI) * intensity;
            if (alpha <= 0.01f)
                return;

            float radius = MathHelper.Lerp(radiusStart, radiusEnd, ease) * ownerScale;
            float zCenter = _center.Z + MathHelper.Lerp(12f, 168f, ease) * ownerScale;
            float halfH = bandHeight * 0.5f * ownerScale;

            Vector3 colVec = Vector3.Lerp(_tint, _accentTint, t * 0.55f) * alpha;
            Color color = SourceQuadBatch.ToColor(colVec);

            float step = MathHelper.TwoPi / RingSegments;
            for (int i = 0; i < RingSegments; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;

                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

                Vector3 b0 = new(_center.X + c0 * radius, _center.Y + s0 * radius, zCenter - halfH);
                Vector3 t0 = new(_center.X + c0 * radius, _center.Y + s0 * radius, zCenter + halfH);
                Vector3 t1 = new(_center.X + c1 * radius, _center.Y + s1 * radius, zCenter + halfH);
                Vector3 b1 = new(_center.X + c1 * radius, _center.Y + s1 * radius, zCenter - halfH);

                float u0 = (i / (float)RingSegments) * 2f + uScroll;
                float u1 = ((i + 1) / (float)RingSegments) * 2f + uScroll;

                // Vertical luminous water-light curtain ring
                Batch.AddQuad(b0, new Vector2(u0, 0.02f), t0, new Vector2(u0, 0.98f), t1, new Vector2(u1, 0.98f), b1, new Vector2(u1, 0.02f), color);

                // Wide horizontal ring visible from overhead isometric view
                float innerR = radius * 0.72f;
                Vector3 in0 = new(_center.X + c0 * innerR, _center.Y + s0 * innerR, zCenter);
                Vector3 out0 = new(_center.X + c0 * radius, _center.Y + s0 * radius, zCenter);
                Vector3 out1 = new(_center.X + c1 * radius, _center.Y + s1 * radius, zCenter);
                Vector3 in1 = new(_center.X + c1 * innerR, _center.Y + s1 * innerR, zCenter);
                Batch.AddQuad(in0, new Vector2(u0, 0.02f), out0, new Vector2(u0, 0.98f), out1, new Vector2(u1, 0.98f), in1, new Vector2(u1, 0.02f), color);
            }
        }

        private Vector3 GetSparklePosition(in HealingSparkle s, float ownerScale)
        {
            float r = s.Radius * ownerScale;
            return new Vector3(
                _center.X + MathF.Cos(s.Angle) * r,
                _center.Y + MathF.Sin(s.Angle) * r,
                _center.Z + s.Height * ownerScale);
        }
    }
}

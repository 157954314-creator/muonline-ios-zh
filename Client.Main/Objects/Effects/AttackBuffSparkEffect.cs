#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Graphics;
using Client.Main.Objects.Effects.Joints;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Objects.Effects
{
    /// <summary>
    /// High-visibility 3D aura for Elf Greater Damage (BuffEffectId.GreaterDamage = 1):
    /// vivid warm amber-gold weapon &amp; forearm enchantment (smooth breathing, zero strobe),
    /// two full golden-flame energy ribbons wrapping the hands/wrists, and clearly visible
    /// ascending golden embers. Uses high-luminance Fire04 + flare02 + JointLaser02 assets.
    /// </summary>
    internal sealed class AttackBuffSparkEffect : SourceSkillEffectBase
    {
        private const string FlameAuraTexturePath = "Effect/Fire04.jpg";        // 64x64 bright warm gold flame
        private const string CoreGlowTexturePath = "Effect/flare02.jpg";        // 64x64 bright neutral glow
        private const string RibbonTexturePath = "Effect/JointLaser02.jpg";     // 128x32 blazing gold seamless beam
        private const string SparkStarTexturePath = "Effect/Shiny02.jpg";       // 32x64 crisp sparkle

        private static readonly int[] HandBones = { PlayerObject.LeftHandBoneIndex, PlayerObject.RightHandBoneIndex };
        private static readonly int[] ForearmBones = { PlayerObject.LeftHandBoneIndex - 6, PlayerObject.RightHandBoneIndex - 6 };

        private static readonly Vector3 BlazingGold = new(1.0f, 0.80f, 0.28f);
        private static readonly Vector3 FieryAmber = new(1.0f, 0.48f, 0.14f);
        private static readonly Vector3 GoldCore = new(1.0f, 0.94f, 0.56f);
        private static readonly Vector3 EmberDeep = new(0.95f, 0.34f, 0.08f);

        private const int MaxEmbers = 22;
        private const int WispSegments = 18;

        private struct Ember
        {
            public bool Live;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Lifetime;
            public float Scale;
            public float Spin;
        }

        private readonly Ember[] _embers = new Ember[MaxEmbers];

        private Texture2D? _flameTexture;
        private Texture2D? _coreTexture;
        private Texture2D? _ribbonTexture;
        private Texture2D? _sparkTexture;
        private float _elapsed;
        private float _emberSpawnAccum;
        private int _nextHandToggle;
        private bool _stopped;

        public AttackBuffSparkEffect(WalkerObject owner)
            : base(owner, 0f, 0f, 384)
        {
        }

        internal bool IsOwnedBy(WalkerObject owner) => ReferenceEquals(Caster, owner);

        public void Stop()
        {
            _stopped = true;
            RemoveSelf();
        }

        protected override async Task LoadEffectContent()
        {
            _flameTexture = await LoadTexture(FlameAuraTexturePath);
            _coreTexture = await LoadTexture(CoreGlowTexturePath);
            _ribbonTexture = await LoadTexture(RibbonTexturePath);
            _sparkTexture = await LoadTexture(SparkStarTexturePath);
        }

        protected override void OnStart()
        {
            Position = CasterPosition;
        }

        protected override void OnTick(float factor)
        {
            Position = CasterPosition;
            float dt = factor * 0.04f;
            _elapsed += dt;

            if (Caster is not PlayerObject player || player.Hidden || player.IsDead)
            {
                Lights.Set(0, Position, BlazingGold, 0f, 0f);
                UpdateEmbers(dt);
                return;
            }

            float ownerScale = MathHelper.Clamp(player.TotalScale, 0.75f, 1.35f);
            float breath = 0.86f + 0.14f * MathF.Sin(_elapsed * 2.4f);
            Lights.Set(0, Position + Vector3.UnitZ * 105f, FieryAmber, 210f, 0.45f * breath);

            // Spawn clearly visible rising golden embers (~16/sec across both hands/weapons)
            _emberSpawnAccum += dt * 16f;
            while (_emberSpawnAccum >= 1f)
            {
                _emberSpawnAccum -= 1f;
                int handIdx = (_nextHandToggle++) & 1;
                if (player.TryGetBoneWorldMatrix(HandBones[handIdx], out Matrix mat))
                {
                    Vector3 spawnPos = mat.Translation;
                    Vector3 bladeDir = GetWeaponDir(mat);
                    spawnPos += bladeDir * MathHelper.Lerp(0f, 48f * ownerScale, (float)MuGame.Random.NextDouble());
                    SpawnEmber(spawnPos, ownerScale);
                }
            }

            UpdateEmbers(dt);
        }

        private static Vector3 GetWeaponDir(in Matrix handMat)
        {
            // Hand bone local axes point along the held weapon/forearm; normalize safely
            Vector3 dir = handMat.Up;
            float lenSq = dir.LengthSquared();
            if (lenSq < 0.0001f)
                return Vector3.UnitZ;
            return dir / MathF.Sqrt(lenSq);
        }

        private void SpawnEmber(Vector3 origin, float ownerScale)
        {
            for (int i = 0; i < MaxEmbers; i++)
            {
                ref Ember e = ref _embers[i];
                if (e.Live)
                    continue;

                float angle = (float)(MuGame.Random.NextDouble() * MathHelper.TwoPi);
                float spread = MathHelper.Lerp(6f, 20f, (float)MuGame.Random.NextDouble()) * ownerScale;
                float horizSpeed = MathHelper.Lerp(10f, 26f, (float)MuGame.Random.NextDouble());

                e.Live = true;
                e.Position = origin + new Vector3(
                    MathF.Cos(angle) * spread,
                    MathF.Sin(angle) * spread,
                    MathHelper.Lerp(-6f, 12f, (float)MuGame.Random.NextDouble()));
                e.Velocity = new Vector3(
                    MathF.Cos(angle) * horizSpeed,
                    MathF.Sin(angle) * horizSpeed,
                    MathHelper.Lerp(36f, 64f, (float)MuGame.Random.NextDouble()));
                e.Age = 0f;
                e.Lifetime = MathHelper.Lerp(0.75f, 1.25f, (float)MuGame.Random.NextDouble());
                e.Scale = MathHelper.Lerp(0.62f, 1.02f, (float)MuGame.Random.NextDouble()) * ownerScale;
                e.Spin = MathHelper.Lerp(-110f, 110f, (float)MuGame.Random.NextDouble());
                return;
            }
        }

        private void UpdateEmbers(float dt)
        {
            for (int i = 0; i < MaxEmbers; i++)
            {
                ref Ember e = ref _embers[i];
                if (!e.Live)
                    continue;

                e.Age += dt;
                if (e.Age >= e.Lifetime)
                {
                    e.Live = false;
                    continue;
                }

                float drag = MathF.Max(0.45f, 1f - (e.Age / e.Lifetime) * 0.5f);
                e.Position += e.Velocity * (drag * dt);
            }
        }

        protected override bool HasActiveContent() => !_stopped;

        protected override void OnDraw()
        {
            if (Caster is not PlayerObject player || player.Hidden || player.IsDead)
                return;

            float ownerScale = MathHelper.Clamp(player.TotalScale, 0.75f, 1.35f);

            // 1. Vivid warm golden-amber flame aura on hands, forearms, and extending along weapon blade
            if (Batch.Begin(_flameTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int h = 0; h < 2; h++)
                {
                    float phase = h * 1.5f;
                    float breath = 0.84f + 0.16f * MathF.Sin(_elapsed * 2.4f + phase);

                    if (player.TryGetBoneWorldMatrix(HandBones[h], out Matrix handMat))
                    {
                        Vector3 handPos = handMat.Translation;
                        Vector3 bladeDir = GetWeaponDir(handMat);

                        // Hand grip fiery golden glow
                        Batch.AddSprite(handPos, 1.40f * ownerScale * breath, BlazingGold * (0.95f * breath), _elapsed * 32f);
                        // Weapon blade mid & tip fiery shimmer
                        Batch.AddSprite(handPos + bladeDir * (28f * ownerScale), 1.10f * ownerScale, FieryAmber * (0.85f * breath), -_elapsed * 40f);
                        Batch.AddSprite(handPos + bladeDir * (56f * ownerScale), 0.85f * ownerScale, BlazingGold * (0.72f * breath), _elapsed * 52f);
                    }

                    if (player.TryGetBoneWorldMatrix(ForearmBones[h], out Matrix armMat))
                    {
                        Batch.AddSprite(armMat.Translation, 1.05f * ownerScale, FieryAmber * (0.72f * breath), -_elapsed * 26f);
                    }
                }
                Batch.End();
            }

            // 2. Crisp bright golden core glow on both hands + rising ember glows
            if (Batch.Begin(_coreTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int h = 0; h < 2; h++)
                {
                    float breath = 0.86f + 0.14f * MathF.Sin(_elapsed * 2.4f + h * 1.5f);
                    if (player.TryGetBoneWorldMatrix(HandBones[h], out Matrix handMat))
                    {
                        Batch.AddSprite(handMat.Translation, 0.92f * ownerScale * breath, GoldCore * (0.88f * breath), -_elapsed * 36f);
                    }
                }

                for (int i = 0; i < MaxEmbers; i++)
                {
                    ref Ember e = ref _embers[i];
                    if (!e.Live)
                        continue;

                    float p = e.Age / e.Lifetime;
                    float fade = MathF.Sin(p * MathF.PI);
                    Vector3 color = Vector3.Lerp(GoldCore, EmberDeep, p) * fade;
                    float scale = e.Scale * (1f - 0.30f * p);
                    Batch.AddSprite(e.Position, scale, color, e.Age * e.Spin);
                }
                Batch.End();
            }

            // 3. Two full 360-degree golden flame ribbons smoothly swirling around both hands/weapons
            if (Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearWrap))
            {
                for (int h = 0; h < 2; h++)
                {
                    if (!player.TryGetBoneWorldMatrix(HandBones[h], out Matrix handMat))
                        continue;

                    float dir = h == 0 ? 1f : -1f;
                    DrawHandFlameRing(
                        handMat.Translation,
                        radius: 28f * ownerScale,
                        width: 18f * ownerScale,
                        tiltRad: MathHelper.ToRadians(h == 0 ? 38f : -38f),
                        yawRad: _elapsed * 1.4f * dir + h * 1.7f,
                        uScroll: -_elapsed * 1.1f * dir,
                        colorVec: BlazingGold);
                }
                Batch.End();
            }

            // 4. Crisp sparkle cores on the brightest rising embers
            if (Batch.Begin(_sparkTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MaxEmbers; i++)
                {
                    ref Ember e = ref _embers[i];
                    if (!e.Live)
                        continue;

                    float p = e.Age / e.Lifetime;
                    float fade = MathF.Sin(p * MathF.PI);
                    Batch.AddSprite(e.Position, e.Scale * 0.85f, GoldCore * (fade * 0.9f), -e.Age * e.Spin);
                }
                Batch.End();
            }
        }

        private void DrawHandFlameRing(
            Vector3 center,
            float radius,
            float width,
            float tiltRad,
            float yawRad,
            float uScroll,
            Vector3 colorVec)
        {
            float halfW = width * 0.5f;
            float ct = MathF.Cos(tiltRad), st = MathF.Sin(tiltRad);
            float cy = MathF.Cos(yawRad), sy = MathF.Sin(yawRad);

            Vector3 normal = new Vector3(st * sy, -st * cy, ct) * halfW;
            float step = MathHelper.TwoPi / WispSegments;

            for (int i = 0; i < WispSegments; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;

                float wave0 = 0.65f + 0.35f * MathF.Sin(a0 * 2f + uScroll * MathHelper.TwoPi);
                float wave1 = 0.65f + 0.35f * MathF.Sin(a1 * 2f + uScroll * MathHelper.TwoPi);
                Color col0 = SourceQuadBatch.ToColor(colorVec * wave0);
                Color col1 = SourceQuadBatch.ToColor(colorVec * wave1);

                Vector3 d0 = RingDir(a0, ct, st, cy, sy);
                Vector3 d1 = RingDir(a1, ct, st, cy, sy);

                Vector3 p0 = center + d0 * radius;
                Vector3 p1 = center + d1 * radius;

                float u0 = (i / (float)WispSegments) * 2f + uScroll;
                float u1 = ((i + 1) / (float)WispSegments) * 2f + uScroll;

                Batch.AddQuad(
                    p0 - normal, new Vector2(u0, 0.04f),
                    p0 + normal, new Vector2(u0, 0.96f),
                    p1 + normal, new Vector2(u1, 0.96f),
                    p1 - normal, new Vector2(u1, 0.04f),
                    col0, col1);

                Vector3 rad0 = d0 * (halfW * 0.85f);
                Vector3 rad1 = d1 * (halfW * 0.85f);
                Batch.AddQuad(
                    p0 - rad0, new Vector2(u0, 0.04f),
                    p0 + rad0, new Vector2(u0, 0.96f),
                    p1 + rad1, new Vector2(u1, 0.96f),
                    p1 - rad1, new Vector2(u1, 0.04f),
                    col0, col1);
            }
        }

        private static Vector3 RingDir(float angle, float ct, float st, float cy, float sy)
        {
            float ca = MathF.Cos(angle);
            float sa = MathF.Sin(angle);
            float tx = ca;
            float ty = sa * ct;
            float tz = sa * st;
            return new Vector3(tx * cy - ty * sy, tx * sy + ty * cy, tz);
        }
    }
}

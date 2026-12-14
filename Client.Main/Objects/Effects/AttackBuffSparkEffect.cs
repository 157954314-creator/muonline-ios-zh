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
    /// Redesigned 3D aura for Elf Greater Damage (BuffEffectId.GreaterDamage = 1):
    /// controlled breathing amber-gold enchantment on hands/weapons with two slender
    /// golden-amber wrist wisps and gently rising warm ember sparks. Replaces the old
    /// 60Hz-strobing overexposed red hand blobs.
    /// </summary>
    internal sealed class AttackBuffSparkEffect : SourceSkillEffectBase
    {
        private const string AuraGlowTexturePath = "Effect/flare01.jpg";
        private const string WispRibbonTexturePath = "Effect/Flare.jpg";
        private const string EmberTexturePath = "Effect/Shiny05.jpg";

        private static readonly int[] HandBones = { PlayerObject.LeftHandBoneIndex, PlayerObject.RightHandBoneIndex };
        private static readonly int[] ForearmBones = { PlayerObject.LeftHandBoneIndex - 6, PlayerObject.RightHandBoneIndex - 6 };

        private static readonly Vector3 AmberGold = new(1.0f, 0.72f, 0.28f);
        private static readonly Vector3 WarmFlame = new(0.95f, 0.44f, 0.16f);
        private static readonly Vector3 EmberHot = new(1.0f, 0.84f, 0.42f);
        private static readonly Vector3 EmberCool = new(0.86f, 0.34f, 0.10f);

        private const int MaxEmbers = 16;
        private const int WispTailLength = 14;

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
        private readonly SourceTrail[] _wisps = new SourceTrail[2];
        private readonly Vector3[] _lastHandPos = new Vector3[2];
        private readonly bool[] _hasLastHandPos = new bool[2];

        private Texture2D? _auraTexture;
        private Texture2D? _wispTexture;
        private Texture2D? _emberTexture;
        private float _elapsed;
        private float _emberSpawnAccum;
        private int _nextHandToggle;
        private bool _stopped;

        public AttackBuffSparkEffect(WalkerObject owner)
            : base(owner, 0f, 0f, 224)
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
            _auraTexture = await LoadTexture(AuraGlowTexturePath);
            _wispTexture = await LoadTexture(WispRibbonTexturePath);
            _emberTexture = await LoadTexture(EmberTexturePath);
        }

        protected override void OnStart()
        {
            Position = CasterPosition;
            int maxTails = SourceJointMath.ScaledMaxTails(WispTailLength);
            for (int i = 0; i < 2; i++)
            {
                _wisps[i] = new SourceTrail(maxTails);
                _hasLastHandPos[i] = false;
            }
        }

        protected override void OnTick(float factor)
        {
            Position = CasterPosition;
            float dt = factor * 0.04f;
            _elapsed += dt;

            if (Caster is not PlayerObject player || player.Hidden || player.IsDead)
            {
                UpdateEmbers(dt);
                return;
            }

            float ownerScale = MathHelper.Clamp(player.TotalScale, 0.7f, 1.35f);

            // Advance slender golden-amber energy wisps orbiting each wrist/weapon grip
            for (int h = 0; h < 2; h++)
            {
                if (!player.TryGetBoneWorldMatrix(HandBones[h], out Matrix handMat))
                    continue;

                Vector3 handPos = handMat.Translation;
                if (_hasLastHandPos[h])
                {
                    Vector3 delta = handPos - _lastHandPos[h];
                    _wisps[h].Translate(delta);
                }
                _lastHandPos[h] = handPos;
                _hasLastHandPos[h] = true;

                float phase = h == 0 ? 0f : MathF.PI;
                float dir = h == 0 ? 1f : -1f;
                float a = _elapsed * 3.1f * dir + phase;
                float r = 13f * ownerScale;
                float vz = MathF.Sin(_elapsed * 2.2f + phase) * 9f * ownerScale;

                Vector3 offset = new(MathF.Cos(a) * r, MathF.Sin(a) * r, vz);
                Vector3 radial = new(MathF.Cos(a), MathF.Sin(a), 0f);
                Vector3 up = Vector3.UnitZ;
                _wisps[h].Push(handPos + offset, radial, up, 5.5f * ownerScale);
            }

            // Spawn gentle rising amber embers (~11/sec total across both hands)
            _emberSpawnAccum += dt * 11f;
            while (_emberSpawnAccum >= 1f)
            {
                _emberSpawnAccum -= 1f;
                int handIdx = (_nextHandToggle++) & 1;
                if (player.TryGetBoneWorldMatrix(HandBones[handIdx], out Matrix mat))
                {
                    SpawnEmber(mat.Translation, ownerScale);
                }
            }

            UpdateEmbers(dt);
        }

        private void SpawnEmber(Vector3 origin, float ownerScale)
        {
            for (int i = 0; i < MaxEmbers; i++)
            {
                ref Ember e = ref _embers[i];
                if (e.Live)
                    continue;

                float angle = (float)(MuGame.Random.NextDouble() * MathHelper.TwoPi);
                float spread = MathHelper.Lerp(4f, 14f, (float)MuGame.Random.NextDouble()) * ownerScale;
                float horizSpeed = MathHelper.Lerp(6f, 18f, (float)MuGame.Random.NextDouble());

                e.Live = true;
                e.Position = origin + new Vector3(MathF.Cos(angle) * spread, MathF.Sin(angle) * spread, MathHelper.Lerp(-4f, 10f, (float)MuGame.Random.NextDouble()));
                e.Velocity = new Vector3(MathF.Cos(angle) * horizSpeed, MathF.Sin(angle) * horizSpeed, MathHelper.Lerp(26f, 44f, (float)MuGame.Random.NextDouble()));
                e.Age = 0f;
                e.Lifetime = MathHelper.Lerp(0.75f, 1.25f, (float)MuGame.Random.NextDouble());
                e.Scale = MathHelper.Lerp(0.18f, 0.30f, (float)MuGame.Random.NextDouble()) * ownerScale;
                e.Spin = MathHelper.Lerp(-90f, 90f, (float)MuGame.Random.NextDouble());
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

                float drag = MathF.Max(0.4f, 1f - (e.Age / e.Lifetime) * 0.55f);
                e.Position += e.Velocity * (drag * dt);
            }
        }

        protected override bool HasActiveContent() => !_stopped;

        protected override void OnDraw()
        {
            if (Caster is not PlayerObject player || player.Hidden || player.IsDead)
                return;

            float ownerScale = MathHelper.Clamp(player.TotalScale, 0.7f, 1.35f);

            // 1. Controlled smooth-breathing amber-gold hand & forearm enchantment (no strobe!)
            if (Batch.Begin(_auraTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int h = 0; h < 2; h++)
                {
                    float phase = h * 1.4f;
                    float breath = 0.80f + 0.20f * MathF.Sin(_elapsed * 2.3f + phase);

                    if (player.TryGetBoneWorldMatrix(HandBones[h], out Matrix handMat))
                    {
                        Vector3 handPos = handMat.Translation;
                        // Warm outer flame halo + crisp golden inner core
                        Batch.AddSprite(handPos, 0.62f * ownerScale * (0.94f + 0.08f * breath), WarmFlame * (0.48f * breath), _elapsed * 24f);
                        Batch.AddSprite(handPos, 0.36f * ownerScale, AmberGold * (0.64f * breath), -_elapsed * 32f);
                    }

                    if (player.TryGetBoneWorldMatrix(ForearmBones[h], out Matrix armMat))
                    {
                        Batch.AddSprite(armMat.Translation, 0.40f * ownerScale, WarmFlame * (0.28f * breath), _elapsed * 18f);
                    }
                }
                Batch.End();
            }

            // 2. Two slender amber-gold silk flame wisps wrapping the wrists
            if (Batch.Begin(_wispTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int h = 0; h < 2; h++)
                {
                    SourceTrail trail = _wisps[h];
                    if (trail == null)
                        continue;

                    int segments = trail.SegmentCount;
                    if (segments <= 0)
                        continue;

                    float denom = MathF.Max(segments, 1);
                    for (int s = 0; s < segments; s++)
                    {
                        float t0 = 1f - s / denom;
                        float t1 = 1f - (s + 1) / denom;
                        Vector3 c0 = Vector3.Lerp(EmberCool, AmberGold, t0) * (t0 * t0 * 0.72f);
                        Vector3 c1 = Vector3.Lerp(EmberCool, AmberGold, t1) * (t1 * t1 * 0.72f);
                        Color col0 = SourceQuadBatch.ToColor(c0);
                        Color col1 = SourceQuadBatch.ToColor(c1);

                        Batch.AddQuad(
                            trail.Get(s, 2), new Vector2(t0, 1f),
                            trail.Get(s, 3), new Vector2(t0, 0f),
                            trail.Get(s + 1, 3), new Vector2(t1, 0f),
                            trail.Get(s + 1, 2), new Vector2(t1, 1f),
                            col0, col1);

                        Batch.AddQuad(
                            trail.Get(s, 0), new Vector2(t0, 0f),
                            trail.Get(s, 1), new Vector2(t0, 1f),
                            trail.Get(s + 1, 1), new Vector2(t1, 1f),
                            trail.Get(s + 1, 0), new Vector2(t1, 0f),
                            col0, col1);
                    }
                }
                Batch.End();
            }

            // 3. Gently rising warm golden embers
            if (Batch.Begin(_emberTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MaxEmbers; i++)
                {
                    ref Ember e = ref _embers[i];
                    if (!e.Live)
                        continue;

                    float p = e.Age / e.Lifetime;
                    float fade = MathF.Sin(p * MathF.PI);
                    Vector3 color = Vector3.Lerp(EmberHot, EmberCool, p) * (fade * 0.85f);
                    float scale = e.Scale * (1f - 0.35f * p);
                    Batch.AddSprite(e.Position, scale, color, e.Age * e.Spin);
                }
                Batch.End();
            }
        }
    }
}

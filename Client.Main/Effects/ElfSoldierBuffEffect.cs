#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Graphics;
using Client.Main.Objects;
using Client.Main.Objects.Effects.Joints;
using Client.Main.Objects.Player;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Effects
{
    /// <summary>
    /// High-visibility 3D aura for the Elf Soldier NPC blessing (BuffEffectId.ElfSoldier = 3):
    /// vivid dual-layer champagne-gold &amp; ice-cyan rune circles on the ground, a subtle pair
    /// of lower-body ascending golden-cyan spiral ribbons, and clearly visible floating starlight motes.
    /// Uses bright neutral-white OZJ assets (Magic_Ground1/2, JointThunder01, flare02, Shiny02)
    /// so the blessing stands out crisply on both dark stone and bright snow maps.
    /// </summary>
    internal sealed class ElfSoldierBuffEffect : SourceSkillEffectBase
    {
        private const string OuterCircleTexturePath = "Effect/Magic_Ground2.jpg"; // 128x128 pure white max=255
        private const string InnerCircleTexturePath = "Effect/Magic_Ground1.jpg"; // 128x128 pure white max=255
        private const string RibbonTexturePath = "Effect/JointThunder01.jpg";     // 256x32 pure white seamless beam
        private const string MoteGlowTexturePath = "Effect/flare02.jpg";          // 64x64 bright neutral glow
        private const string MoteStarTexturePath = "Effect/Shiny02.jpg";          // 32x64 crisp star core

        private const int MoteCount = 12;
        private const int RingSegments = 28;

        private static readonly Vector3 ChampagneGold = new(1.0f, 0.84f, 0.34f);
        private static readonly Vector3 WarmGoldCore = new(1.0f, 0.94f, 0.62f);
        private static readonly Vector3 IceCyan = new(0.28f, 0.92f, 1.0f);
        private static readonly Vector3 SoftGlowLight = new(0.72f, 0.88f, 0.78f);

        private struct StarMote
        {
            public float Angle;
            public float Radius;
            public float Progress;
            public float Speed;
            public float AngularSpeed;
            public float MaxHeight;
            public float BaseScale;
            public bool IsGold;
        }

        private readonly StarMote[] _motes = new StarMote[MoteCount];
        private Texture2D? _outerTexture;
        private Texture2D? _innerTexture;
        private Texture2D? _ribbonTexture;
        private Texture2D? _moteGlowTexture;
        private Texture2D? _moteStarTexture;
        private float _elapsed;
        private bool _stopped;

        public ElfSoldierBuffEffect(WalkerObject owner)
            : base(owner, 0f, 0f, 384)
        {
            for (int i = 0; i < MoteCount; i++)
            {
                InitMote(ref _motes[i], i, initialSpread: true);
            }
        }

        internal bool IsOwnedBy(WalkerObject owner) => ReferenceEquals(Caster, owner);

        public void Stop()
        {
            _stopped = true;
            RemoveSelf();
        }

        protected override async Task LoadEffectContent()
        {
            _outerTexture = await LoadTexture(OuterCircleTexturePath);
            _innerTexture = await LoadTexture(InnerCircleTexturePath);
            _ribbonTexture = await LoadTexture(RibbonTexturePath);
            _moteGlowTexture = await LoadTexture(MoteGlowTexturePath);
            _moteStarTexture = await LoadTexture(MoteStarTexturePath);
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

            bool ownerVisible = !Caster.Hidden && Caster is not PlayerObject { IsDead: true };
            if (ownerVisible)
            {
                float breath = 0.86f + 0.14f * MathF.Sin(_elapsed * 1.5f);
                Lights.Set(0, Position + Vector3.UnitZ * 45f, SoftGlowLight, 230f, 0.48f * breath);
            }
            else
            {
                Lights.Set(0, Position, SoftGlowLight, 0f, 0f);
            }

            for (int i = 0; i < MoteCount; i++)
            {
                ref StarMote m = ref _motes[i];
                m.Progress += m.Speed * dt;
                m.Angle += m.AngularSpeed * dt;
                if (m.Progress >= 1f)
                {
                    InitMote(ref m, i, initialSpread: false);
                }
            }
        }

        private static void InitMote(ref StarMote m, int slot, bool initialSpread)
        {
            float baseAngle = (MathHelper.TwoPi / MoteCount) * slot;
            float jitter = (float)(MuGame.Random.NextDouble() * 0.5 - 0.25);
            m.Angle = baseAngle + jitter;
            m.Radius = MathHelper.Lerp(38f, 82f, (float)MuGame.Random.NextDouble());
            m.Progress = initialSpread
                ? (slot / (float)MoteCount) + (float)MuGame.Random.NextDouble() * 0.08f
                : 0f;
            if (m.Progress >= 1f)
                m.Progress -= 1f;
            m.Speed = MathHelper.Lerp(0.28f, 0.42f, (float)MuGame.Random.NextDouble());
            m.AngularSpeed = (slot % 2 == 0 ? 1f : -1f) * MathHelper.Lerp(0.35f, 0.65f, (float)MuGame.Random.NextDouble());
            m.MaxHeight = MathHelper.Lerp(115f, 165f, (float)MuGame.Random.NextDouble());
            m.BaseScale = MathHelper.Lerp(0.85f, 1.30f, (float)MuGame.Random.NextDouble());
            m.IsGold = (slot % 2) == 0;
        }

        protected override bool HasActiveContent() => !_stopped;

        protected override void OnDraw()
        {
            if (Caster.Hidden || Caster is PlayerObject { IsDead: true })
                return;

            Vector3 origin = CasterPosition;
            float ownerScale = MathHelper.Clamp(Caster.TotalScale, 0.75f, 1.35f);
            var terrain = World?.Terrain;

            float outerBreath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.4f);
            float innerBreath = 0.88f + 0.12f * MathF.Cos(_elapsed * 1.15f);

            // 1. Vivid outer champagne-gold rune circle (double-pass additive so it pops even on bright ground)
            if (terrain != null && Batch.Begin(_outerTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float outerSize = 2.75f * ownerScale;
                float outerRot = _elapsed * 26f;
                Vector3 goldCol = ChampagneGold * outerBreath;
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, outerSize, outerSize, goldCol, outerRot, 1f, height: 5f);
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, outerSize * 0.96f, outerSize * 0.96f, WarmGoldCore * (0.65f * outerBreath), outerRot + 15f, 1f, height: 6f);
                Batch.End();
            }

            // 2. Crisp counter-rotating ice-cyan inner arcane circle
            if (terrain != null && Batch.Begin(_innerTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float innerSize = 2.15f * ownerScale;
                float innerRot = -_elapsed * 20f;
                Vector3 cyanCol = IceCyan * innerBreath;
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, innerSize, innerSize, cyanCol, innerRot, 1f, height: 7f);
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, innerSize * 0.92f, innerSize * 0.92f, cyanCol * 0.72f, innerRot - 30f, 1f, height: 7.5f);
                Batch.End();
            }

            // 3. Lower-body floating halo ribbon (ankle-to-waist) so the blessing is unmistakable on the character too
            if (Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearWrap))
            {
                DrawFloatingRing(origin, radius: 66f * ownerScale, heightZ: 28f * ownerScale, bandHeight: 16f * ownerScale,
                    tiltRad: MathHelper.ToRadians(8f), yawRad: _elapsed * 0.45f, uScroll: -_elapsed * 0.45f,
                    colorVec: ChampagneGold * (0.92f * outerBreath));
                DrawFloatingRing(origin, radius: 56f * ownerScale, heightZ: 54f * ownerScale, bandHeight: 13f * ownerScale,
                    tiltRad: MathHelper.ToRadians(-10f), yawRad: -_elapsed * 0.38f + 1.4f, uScroll: _elapsed * 0.38f,
                    colorVec: IceCyan * (0.85f * innerBreath));
                Batch.End();
            }

            // 4. Clearly visible glowing starlight motes floating smoothly upward
            if (Batch.Begin(_moteGlowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MoteCount; i++)
                {
                    ref StarMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Vector3 color = (m.IsGold ? ChampagneGold : IceCyan) * (fade * 0.95f);
                    float scale = m.BaseScale * ownerScale * (0.78f + 0.32f * fade);
                    Batch.AddSprite(pos, scale, color, m.Angle * 35f);
                }
                Batch.End();
            }

            // 5. Crisp starlight sparkle cores inside each mote
            if (Batch.Begin(_moteStarTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MoteCount; i++)
                {
                    ref StarMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Vector3 coreTint = m.IsGold ? WarmGoldCore : new Vector3(0.78f, 0.98f, 1f);
                    float scale = m.BaseScale * ownerScale * 0.92f * (0.75f + 0.25f * fade);
                    Batch.AddSprite(pos, scale, coreTint * fade, -m.Angle * 30f);
                }
                Batch.End();
            }
        }

        private void DrawFloatingRing(
            Vector3 origin,
            float radius,
            float heightZ,
            float bandHeight,
            float tiltRad,
            float yawRad,
            float uScroll,
            Vector3 colorVec)
        {
            Color col = SourceQuadBatch.ToColor(colorVec);
            float halfH = bandHeight * 0.5f;
            float ct = MathF.Cos(tiltRad), st = MathF.Sin(tiltRad);
            float cy = MathF.Cos(yawRad), sy = MathF.Sin(yawRad);

            // Plane normal of the tilted ring
            Vector3 normal = new Vector3(st * sy, -st * cy, ct) * halfH;
            float step = MathHelper.TwoPi / RingSegments;

            for (int i = 0; i < RingSegments; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;

                Vector3 r0 = RingDir(a0, ct, st, cy, sy);
                Vector3 r1 = RingDir(a1, ct, st, cy, sy);

                Vector3 p0 = new(origin.X + r0.X * radius, origin.Y + r0.Y * radius, origin.Z + heightZ + r0.Z * radius);
                Vector3 p1 = new(origin.X + r1.X * radius, origin.Y + r1.Y * radius, origin.Z + heightZ + r1.Z * radius);

                float u0 = (i / (float)RingSegments) * 2f + uScroll;
                float u1 = ((i + 1) / (float)RingSegments) * 2f + uScroll;

                // Vertical ribbon face
                Batch.AddQuad(
                    p0 - normal, new Vector2(u0, 0.02f),
                    p0 + normal, new Vector2(u0, 0.98f),
                    p1 + normal, new Vector2(u1, 0.98f),
                    p1 - normal, new Vector2(u1, 0.02f),
                    col);

                // Radial ribbon face so top-down isometric cameras see the full ring width too
                Vector3 rad0 = r0 * (halfH * 0.9f);
                Vector3 rad1 = r1 * (halfH * 0.9f);
                Batch.AddQuad(
                    p0 - rad0, new Vector2(u0, 0.02f),
                    p0 + rad0, new Vector2(u0, 0.98f),
                    p1 + rad1, new Vector2(u1, 0.98f),
                    p1 - rad1, new Vector2(u1, 0.02f),
                    col);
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

        private static Vector3 GetMotePosition(in StarMote m, Vector3 origin, float ownerScale)
        {
            float sway = MathF.Sin(m.Progress * MathF.PI * 2f + m.Angle) * 6f;
            float r = (m.Radius + sway) * ownerScale;
            float z = (14f + m.Progress * m.MaxHeight) * ownerScale;
            return new Vector3(
                origin.X + MathF.Cos(m.Angle) * r,
                origin.Y + MathF.Sin(m.Angle) * r,
                origin.Z + z);
        }
    }
}

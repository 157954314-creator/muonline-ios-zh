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
    /// High-visibility 3D aura for Elf Greater Defense (BuffEffectId.GreaterDefense = 2):
    /// two full 360-degree closed, intersecting emerald-jade energy rings orbiting the torso
    /// at +/-35 degrees, with flowing-water UV scroll and four gliding mint-jade light nodes.
    /// Rendered with crossed dual-plane quads using pure-white seamless JointThunder01 + flare02
    /// so the barrier looks luminous, dimensional, and unmistakable from every camera angle.
    /// </summary>
    internal sealed class ElfDefenseBuffEffect : SourceSkillEffectBase
    {
        private const string RibbonTexturePath = "Effect/JointThunder01.jpg"; // 256x32 pure white seamless horizontal beam
        private const string NodeGlowTexturePath = "Effect/flare02.jpg";      // 64x64 bright neutral glow
        private const string NodeStarTexturePath = "Effect/Shiny02.jpg";      // 32x64 crisp sparkle core

        private const int RingSegments = 32;

        private static readonly Vector3 EmeraldOuter = new(0.16f, 1.0f, 0.56f);
        private static readonly Vector3 MintCore = new(0.62f, 1.0f, 0.86f);
        private static readonly Vector3 NodeGlow = new(0.45f, 1.0f, 0.78f);

        private Texture2D? _ribbonTexture;
        private Texture2D? _nodeGlowTexture;
        private Texture2D? _nodeStarTexture;
        private float _elapsed;
        private bool _stopped;
        private bool _fenrir;

        public ElfDefenseBuffEffect(WalkerObject owner)
            : base(owner, 0f, 0f, RingSegments * 8 + 16)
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
            _ribbonTexture = await LoadTexture(RibbonTexturePath);
            _nodeGlowTexture = await LoadTexture(NodeGlowTexturePath);
            _nodeStarTexture = await LoadTexture(NodeStarTexturePath);
        }

        protected override void OnStart()
        {
            Position = CasterPosition;
        }

        protected override void OnTick(float factor)
        {
            float dt = factor * 0.04f;
            _elapsed += dt;
            _fenrir = Caster is PlayerObject { IsRidingFenrir: true } rider && !IsInSafeZone(rider);
            Position = CasterPosition;

            bool ownerVisible = !Caster.Hidden && Caster is not PlayerObject { IsDead: true };
            if (ownerVisible)
            {
                float breath = 0.86f + 0.14f * MathF.Sin(_elapsed * 1.9f);
                Lights.Set(0, Position + Vector3.UnitZ * 95f, EmeraldOuter, 210f, 0.42f * breath);
            }
            else
            {
                Lights.Set(0, Position, EmeraldOuter, 0f, 0f);
            }
        }

        private bool IsInSafeZone(PlayerObject player)
        {
            var terrain = World?.Terrain;
            return terrain != null &&
                   terrain.RequestTerrainFlag((int)player.Location.X, (int)player.Location.Y)
                       .HasFlag(Client.Data.ATT.TWFlags.SafeZone);
        }

        protected override bool HasActiveContent() => !_stopped;

        protected override void OnDraw()
        {
            if (Caster.Hidden || Caster is PlayerObject { IsDead: true })
                return;

            Vector3 origin = CasterPosition;
            float ownerScale = MathHelper.Clamp(Caster.TotalScale, 0.75f, 1.35f);
            float centerZ = (_fenrir ? 136f : 96f) * ownerScale;
            float radiusA = (76f + MathF.Sin(_elapsed * 1.5f) * 3.5f) * ownerScale;
            float radiusB = (74f + MathF.Cos(_elapsed * 1.35f) * 3.5f) * ownerScale;
            float breath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.8f);

            float tiltA = MathHelper.ToRadians(35f);
            float yawA = MathHelper.ToRadians(22f) + _elapsed * 0.28f;
            float tiltB = MathHelper.ToRadians(-35f);
            float yawB = MathHelper.ToRadians(112f) - _elapsed * 0.24f;

            // 1. Two full 360-degree intersecting emerald-jade rings (outer jade aura + bright mint core)
            if (Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearWrap))
            {
                // Ring A: outer vibrant emerald + inner bright mint silk core
                DrawClosedRing(origin, centerZ, radiusA, width: 26f * ownerScale, tiltA, yawA, uScroll: -_elapsed * 0.55f, EmeraldOuter * breath);
                DrawClosedRing(origin, centerZ, radiusA, width: 12f * ownerScale, tiltA, yawA, uScroll: -_elapsed * 0.85f + 0.35f, MintCore * (0.85f * breath));

                // Ring B: orthogonal intersecting counter-flowing jade ring
                DrawClosedRing(origin, centerZ, radiusB, width: 26f * ownerScale, tiltB, yawB, uScroll: _elapsed * 0.50f + 0.5f, EmeraldOuter * breath);
                DrawClosedRing(origin, centerZ, radiusB, width: 12f * ownerScale, tiltB, yawB, uScroll: _elapsed * 0.78f + 0.15f, MintCore * (0.85f * breath));

                Batch.End();
            }

            // 2. Four luminous emerald-mint energy nodes gliding smoothly along the two rings
            Vector3 n0 = ComputeRingPoint(origin, centerZ, radiusA, tiltA, yawA, _elapsed * 1.85f);
            Vector3 n1 = ComputeRingPoint(origin, centerZ, radiusA, tiltA, yawA, _elapsed * 1.85f + MathF.PI);
            Vector3 n2 = ComputeRingPoint(origin, centerZ, radiusB, tiltB, yawB, -_elapsed * 1.65f + 0.8f);
            Vector3 n3 = ComputeRingPoint(origin, centerZ, radiusB, tiltB, yawB, -_elapsed * 1.65f + 0.8f + MathF.PI);

            if (Batch.Begin(_nodeGlowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float s = 1.05f * ownerScale * breath;
                Vector3 c = NodeGlow * (0.95f * breath);
                Batch.AddSprite(n0, s, c, _elapsed * 40f);
                Batch.AddSprite(n1, s, c, _elapsed * 40f + 90f);
                Batch.AddSprite(n2, s, c, -_elapsed * 40f);
                Batch.AddSprite(n3, s, c, -_elapsed * 40f + 90f);
                Batch.End();
            }

            if (Batch.Begin(_nodeStarTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float s = 0.95f * ownerScale;
                Vector3 c = MintCore * breath;
                Batch.AddSprite(n0, s, c, -_elapsed * 55f);
                Batch.AddSprite(n1, s, c, -_elapsed * 55f + 45f);
                Batch.AddSprite(n2, s, c, _elapsed * 55f);
                Batch.AddSprite(n3, s, c, _elapsed * 55f + 45f);
                Batch.End();
            }
        }

        private void DrawClosedRing(
            Vector3 origin,
            float centerZ,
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
            float step = MathHelper.TwoPi / RingSegments;

            for (int i = 0; i < RingSegments; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;

                // Subtle flowing wave brightness modulation along the ring so it feels alive like silk water
                float wave0 = 0.72f + 0.28f * MathF.Sin(a0 * 2f + uScroll * MathHelper.TwoPi);
                float wave1 = 0.72f + 0.28f * MathF.Sin(a1 * 2f + uScroll * MathHelper.TwoPi);
                Color col0 = SourceQuadBatch.ToColor(colorVec * wave0);
                Color col1 = SourceQuadBatch.ToColor(colorVec * wave1);

                Vector3 d0 = RingDir(a0, ct, st, cy, sy);
                Vector3 d1 = RingDir(a1, ct, st, cy, sy);

                Vector3 p0 = new(origin.X + d0.X * radius, origin.Y + d0.Y * radius, origin.Z + centerZ + d0.Z * radius);
                Vector3 p1 = new(origin.X + d1.X * radius, origin.Y + d1.Y * radius, origin.Z + centerZ + d1.Z * radius);

                float u0 = (i / (float)RingSegments) * 2f + uScroll;
                float u1 = ((i + 1) / (float)RingSegments) * 2f + uScroll;

                // Face 1: along plane normal
                Batch.AddQuad(
                    p0 - normal, new Vector2(u0, 0.02f),
                    p0 + normal, new Vector2(u0, 0.98f),
                    p1 + normal, new Vector2(u1, 0.98f),
                    p1 - normal, new Vector2(u1, 0.02f),
                    col0, col1);

                // Face 2: along radial outward axis (crossed volumetric ribbon visible from top & side)
                Vector3 rad0 = d0 * halfW;
                Vector3 rad1 = d1 * halfW;
                Batch.AddQuad(
                    p0 - rad0, new Vector2(u0, 0.02f),
                    p0 + rad0, new Vector2(u0, 0.98f),
                    p1 + rad1, new Vector2(u1, 0.98f),
                    p1 - rad1, new Vector2(u1, 0.02f),
                    col0, col1);
            }
        }

        private static Vector3 ComputeRingPoint(Vector3 origin, float centerZ, float radius, float tiltRad, float yawRad, float angle)
        {
            Vector3 d = RingDir(angle, MathF.Cos(tiltRad), MathF.Sin(tiltRad), MathF.Cos(yawRad), MathF.Sin(yawRad));
            return new Vector3(
                origin.X + d.X * radius,
                origin.Y + d.Y * radius,
                origin.Z + centerZ + d.Z * radius);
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

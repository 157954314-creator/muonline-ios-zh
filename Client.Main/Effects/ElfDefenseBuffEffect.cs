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
    /// Refined, non-occluding 3D aura for Elf Greater Defense (BuffEffectId.GreaterDefense = 2):
    /// two sleek, 360-degree closed translucent emerald-jade silk rings intersecting cleanly
    /// outside the torso (radius 76, slender width 11, single-pass), with one delicate gliding
    /// mint glint per ring so the character's armor stays completely sharp and visible.
    /// </summary>
    internal sealed class ElfDefenseBuffEffect : SourceSkillEffectBase
    {
        private const string RibbonTexturePath = "Effect/JointThunder01.jpg";
        private const string NodeGlowTexturePath = "Effect/flare02.jpg";
        private const string NodeStarTexturePath = "Effect/Shiny02.jpg";

        private const int RingSegments = 32;

        private static readonly Vector3 EmeraldJade = new(0.14f, 0.86f, 0.50f);
        private static readonly Vector3 MintGlint = new(0.58f, 1.0f, 0.84f);

        private Texture2D? _ribbonTexture;
        private Texture2D? _nodeGlowTexture;
        private Texture2D? _nodeStarTexture;
        private float _elapsed;
        private bool _stopped;
        private bool _fenrir;

        public ElfDefenseBuffEffect(WalkerObject owner)
            : base(owner, 0f, 0f, RingSegments * 4 + 8)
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
                float breath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.7f);
                Lights.Set(0, Position + Vector3.UnitZ * 90f, EmeraldJade, 170f, 0.24f * breath);
            }
            else
            {
                Lights.Set(0, Position, EmeraldJade, 0f, 0f);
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
            float centerZ = (_fenrir ? 132f : 92f) * ownerScale;
            float radiusA = (76f + MathF.Sin(_elapsed * 1.4f) * 2.5f) * ownerScale;
            float radiusB = (74f + MathF.Cos(_elapsed * 1.25f) * 2.5f) * ownerScale;
            float breath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.6f);

            float tiltA = MathHelper.ToRadians(34f);
            float yawA = MathHelper.ToRadians(22f) + _elapsed * 0.24f;
            float tiltB = MathHelper.ToRadians(-34f);
            float yawB = MathHelper.ToRadians(112f) - _elapsed * 0.21f;

            // 1. Two sleek, translucent 360-degree closed emerald-jade silk rings (single pass — never blocks armor)
            if (Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearWrap))
            {
                Vector3 ringCol = EmeraldJade * (0.72f * breath);
                DrawClosedRing(origin, centerZ, radiusA, width: 11f * ownerScale, tiltA, yawA, uScroll: -_elapsed * 0.45f, ringCol);
                DrawClosedRing(origin, centerZ, radiusB, width: 11f * ownerScale, tiltB, yawB, uScroll: _elapsed * 0.40f + 0.5f, ringCol);
                Batch.End();
            }

            // 2. Two delicate gliding jade glints (one per ring)
            Vector3 n0 = ComputeRingPoint(origin, centerZ, radiusA, tiltA, yawA, _elapsed * 1.55f);
            Vector3 n1 = ComputeRingPoint(origin, centerZ, radiusB, tiltB, yawB, -_elapsed * 1.40f + 2.1f);

            if (Batch.Begin(_nodeGlowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float s = 0.42f * ownerScale;
                Vector3 c = MintGlint * (0.68f * breath);
                Batch.AddSprite(n0, s, c, _elapsed * 35f);
                Batch.AddSprite(n1, s, c, -_elapsed * 35f);
                Batch.End();
            }

            if (Batch.Begin(_nodeStarTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float s = 0.48f * ownerScale;
                Vector3 c = MintGlint * (0.80f * breath);
                Batch.AddSprite(n0, s, c, -_elapsed * 45f);
                Batch.AddSprite(n1, s, c, _elapsed * 45f);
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

                float wave0 = 0.65f + 0.35f * MathF.Sin(a0 * 2f + uScroll * MathHelper.TwoPi);
                float wave1 = 0.65f + 0.35f * MathF.Sin(a1 * 2f + uScroll * MathHelper.TwoPi);
                Color col0 = SourceQuadBatch.ToColor(colorVec * wave0);
                Color col1 = SourceQuadBatch.ToColor(colorVec * wave1);

                Vector3 d0 = RingDir(a0, ct, st, cy, sy);
                Vector3 d1 = RingDir(a1, ct, st, cy, sy);

                Vector3 p0 = new(origin.X + d0.X * radius, origin.Y + d0.Y * radius, origin.Z + centerZ + d0.Z * radius);
                Vector3 p1 = new(origin.X + d1.X * radius, origin.Y + d1.Y * radius, origin.Z + centerZ + d1.Z * radius);

                float u0 = (i / (float)RingSegments) * 2f + uScroll;
                float u1 = ((i + 1) / (float)RingSegments) * 2f + uScroll;

                Batch.AddQuad(
                    p0 - normal, new Vector2(u0, 0.02f),
                    p0 + normal, new Vector2(u0, 0.98f),
                    p1 + normal, new Vector2(u1, 0.98f),
                    p1 - normal, new Vector2(u1, 0.02f),
                    col0, col1);

                Vector3 rad0 = d0 * (halfW * 0.85f);
                Vector3 rad1 = d1 * (halfW * 0.85f);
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

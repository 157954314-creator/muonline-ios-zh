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
    /// Refined 3D aura for Elf Greater Defense (BuffEffectId.GreaterDefense = 2):
    /// two sleek 360-degree closed emerald-jade silk rings tilted at +/-50 degrees for full
    /// lower-leg-to-shoulder vertical coverage, paired with four gliding mint glints and
    /// six delicate outer-rim jade motes while keeping the character's armor clearly visible.
    /// </summary>
    internal sealed class ElfDefenseBuffEffect : SourceSkillEffectBase
    {
        private const string RibbonTexturePath = "Effect/JointThunder01.jpg";
        private const string NodeGlowTexturePath = "Effect/flare02.jpg";
        private const string NodeStarTexturePath = "Effect/Shiny02.jpg";

        private const int RingSegments = 32;
        private const int MoteCount = 6;

        private static readonly Vector3 EmeraldJade = new(0.16f, 0.92f, 0.54f);
        private static readonly Vector3 MintGlint = new(0.62f, 1.0f, 0.86f);

        private struct JadeMote
        {
            public float Angle;
            public float Radius;
            public float Progress;
            public float Speed;
            public float AngularSpeed;
            public float BaseScale;
        }

        private readonly JadeMote[] _motes = new JadeMote[MoteCount];
        private Texture2D? _ribbonTexture;
        private Texture2D? _nodeGlowTexture;
        private Texture2D? _nodeStarTexture;
        private float _elapsed;
        private bool _stopped;
        private bool _fenrir;

        public ElfDefenseBuffEffect(WalkerObject owner)
            : base(owner, 0f, 0f, RingSegments * 4 + 24)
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
                Lights.Set(0, Position + Vector3.UnitZ * 96f, EmeraldJade, 185f, 0.30f * breath);
            }
            else
            {
                Lights.Set(0, Position, EmeraldJade, 0f, 0f);
            }

            for (int i = 0; i < MoteCount; i++)
            {
                ref JadeMote m = ref _motes[i];
                m.Progress += m.Speed * dt;
                m.Angle += m.AngularSpeed * dt;
                if (m.Progress >= 1f)
                {
                    InitMote(ref m, i, initialSpread: false);
                }
            }
        }

        private static void InitMote(ref JadeMote m, int slot, bool initialSpread)
        {
            m.Angle = (MathHelper.TwoPi / MoteCount) * slot + (float)(MuGame.Random.NextDouble() * 0.4 - 0.2);
            m.Radius = MathHelper.Lerp(68f, 86f, (float)MuGame.Random.NextDouble());
            m.Progress = initialSpread
                ? (slot / (float)MoteCount) + (float)MuGame.Random.NextDouble() * 0.1f
                : 0f;
            if (m.Progress >= 1f)
                m.Progress -= 1f;
            m.Speed = MathHelper.Lerp(0.32f, 0.46f, (float)MuGame.Random.NextDouble());
            m.AngularSpeed = (slot % 2 == 0 ? 1f : -1f) * MathHelper.Lerp(0.45f, 0.80f, (float)MuGame.Random.NextDouble());
            m.BaseScale = MathHelper.Lerp(0.28f, 0.38f, (float)MuGame.Random.NextDouble());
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
            float radiusA = (78f + MathF.Sin(_elapsed * 1.4f) * 2.5f) * ownerScale;
            float radiusB = (76f + MathF.Cos(_elapsed * 1.25f) * 2.5f) * ownerScale;
            float breath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.6f);

            // +/-50 deg tilt spans smoothly from lower legs (Z ~36) up past shoulders (Z ~156)
            float tiltA = MathHelper.ToRadians(50f);
            float yawA = MathHelper.ToRadians(22f) + _elapsed * 0.26f;
            float tiltB = MathHelper.ToRadians(-50f);
            float yawB = MathHelper.ToRadians(112f) - _elapsed * 0.23f;

            // 1. Two sleek, taller 360-degree closed emerald-jade silk rings
            if (Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearWrap))
            {
                Vector3 ringCol = EmeraldJade * (0.88f * breath);
                DrawClosedRing(origin, centerZ, radiusA, width: 14.5f * ownerScale, tiltA, yawA, uScroll: -_elapsed * 0.48f, ringCol);
                DrawClosedRing(origin, centerZ, radiusB, width: 14.5f * ownerScale, tiltB, yawB, uScroll: _elapsed * 0.42f + 0.5f, ringCol);
                Batch.End();
            }

            // 2. Four delicate gliding mint-jade glints (two opposite per ring) + six subtle outer motes
            Vector3 n0 = ComputeRingPoint(origin, centerZ, radiusA, tiltA, yawA, _elapsed * 1.60f);
            Vector3 n1 = ComputeRingPoint(origin, centerZ, radiusA, tiltA, yawA, _elapsed * 1.60f + MathF.PI);
            Vector3 n2 = ComputeRingPoint(origin, centerZ, radiusB, tiltB, yawB, -_elapsed * 1.45f + 1.1f);
            Vector3 n3 = ComputeRingPoint(origin, centerZ, radiusB, tiltB, yawB, -_elapsed * 1.45f + 1.1f + MathF.PI);

            if (Batch.Begin(_nodeGlowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float s = 0.48f * ownerScale;
                Vector3 c = MintGlint * (0.78f * breath);
                Batch.AddSprite(n0, s, c, _elapsed * 35f);
                Batch.AddSprite(n1, s, c, _elapsed * 35f + 90f);
                Batch.AddSprite(n2, s, c, -_elapsed * 35f);
                Batch.AddSprite(n3, s, c, -_elapsed * 35f + 90f);

                for (int i = 0; i < MoteCount; i++)
                {
                    ref JadeMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Batch.AddSprite(pos, m.BaseScale * ownerScale, EmeraldJade * (fade * 0.72f), m.Angle * 30f);
                }
                Batch.End();
            }

            if (Batch.Begin(_nodeStarTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float s = 0.54f * ownerScale;
                Vector3 c = MintGlint * (0.88f * breath);
                Batch.AddSprite(n0, s, c, -_elapsed * 45f);
                Batch.AddSprite(n1, s, c, -_elapsed * 45f + 45f);
                Batch.AddSprite(n2, s, c, _elapsed * 45f);
                Batch.AddSprite(n3, s, c, _elapsed * 45f + 45f);

                for (int i = 0; i < MoteCount; i++)
                {
                    ref JadeMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Batch.AddSprite(pos, m.BaseScale * ownerScale * 0.9f, MintGlint * (fade * 0.80f), -m.Angle * 25f);
                }
                Batch.End();
            }
        }

        private Vector3 GetMotePosition(in JadeMote m, Vector3 origin, float ownerScale)
        {
            float baseZ = _fenrir ? 72f : 34f;
            float z = (baseZ + m.Progress * 124f) * ownerScale;
            float r = m.Radius * ownerScale;
            return new Vector3(
                origin.X + MathF.Cos(m.Angle) * r,
                origin.Y + MathF.Sin(m.Angle) * r,
                origin.Z + z);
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

                float wave0 = 0.68f + 0.32f * MathF.Sin(a0 * 2f + uScroll * MathHelper.TwoPi);
                float wave1 = 0.68f + 0.32f * MathF.Sin(a1 * 2f + uScroll * MathHelper.TwoPi);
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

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
    /// Redesigned 3D aura for Elf Greater Defense (BuffEffectId.GreaterDefense = 2):
    /// two graceful, tilted intersecting emerald-jade silk ribbons smoothly orbiting the torso.
    /// Occupies the mid-body orbital layer so it never clashes with Elf Soldier (ground)
    /// or Greater Damage (hands/weapon).
    /// </summary>
    internal sealed class ElfDefenseBuffEffect : SourceSkillEffectBase
    {
        private const string RibbonTexturePath = "Effect/flareBlue.jpg";
        private const string HeadGlowTexturePath = "Effect/Shiny05.jpg";
        private const int RibbonCount = 2;
        private const int BaseTailLength = 26;

        private static readonly Vector3 JadeHeadColor = new(0.32f, 0.96f, 0.68f);
        private static readonly Vector3 JadeTailColor = new(0.10f, 0.54f, 0.38f);
        private static readonly Vector3 MintSparkColor = new(0.68f, 1f, 0.86f);

        private struct OrbitRibbon
        {
            public float TiltRad;
            public float YawRad;
            public float SpeedRad;
            public float Phase;
            public float Angle;
            public Vector3 HeadPos;
            public SourceTrail Trail;
        }

        private readonly OrbitRibbon[] _ribbons = new OrbitRibbon[RibbonCount];
        private Texture2D? _ribbonTexture;
        private Texture2D? _headGlowTexture;
        private Vector3 _lastOrigin;
        private float _elapsed;
        private bool _stopped;
        private bool _fenrir;

        public ElfDefenseBuffEffect(WalkerObject owner)
            : base(owner, 0f, 0f, RibbonCount * 2 * 96 + 8)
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
            _headGlowTexture = await LoadTexture(HeadGlowTexturePath);
        }

        protected override void OnStart()
        {
            _lastOrigin = CasterPosition;
            Position = _lastOrigin;

            int maxTails = SourceJointMath.ScaledMaxTails(BaseTailLength);

            // Two orthogonal 34-degree tilted rings flowing smoothly in opposite directions
            _ribbons[0] = new OrbitRibbon
            {
                TiltRad = MathHelper.ToRadians(34f),
                YawRad = MathHelper.ToRadians(20f),
                SpeedRad = 1.95f,
                Phase = 0f,
                Angle = 0f,
                Trail = new SourceTrail(maxTails),
            };
            _ribbons[1] = new OrbitRibbon
            {
                TiltRad = MathHelper.ToRadians(-34f),
                YawRad = MathHelper.ToRadians(110f),
                SpeedRad = -1.75f,
                Phase = MathF.PI,
                Angle = MathF.PI,
                Trail = new SourceTrail(maxTails),
            };

            // Pre-seed the ribbons along their orbital arc so they appear graceful immediately
            float ownerScale = MathHelper.Clamp(Caster.TotalScale, 0.7f, 1.35f);
            float centerZ = (_fenrir ? 132f : 92f) * ownerScale;
            float radius = 64f * ownerScale;
            float width = 14f * ownerScale;

            for (int i = 0; i < RibbonCount; i++)
            {
                ref OrbitRibbon r = ref _ribbons[i];
                float stepAngle = -r.SpeedRad * 0.04f;
                for (int s = maxTails - 1; s >= 0; s--)
                {
                    float a = r.Angle + stepAngle * s;
                    ComputeOrbitPoint(in r, a, _lastOrigin, centerZ, radius, out Vector3 pos, out Vector3 radial, out Vector3 normal);
                    r.Trail.Push(pos, radial, normal, width);
                    if (s == 0)
                        r.HeadPos = pos;
                }
            }
        }

        protected override void OnTick(float factor)
        {
            float dt = factor * 0.04f;
            _elapsed += dt;

            _fenrir = Caster is PlayerObject { IsRidingFenrir: true } rider && !IsInSafeZone(rider);

            Vector3 origin = CasterPosition;
            Vector3 delta = origin - _lastOrigin;
            _lastOrigin = origin;
            Position = origin;

            float ownerScale = MathHelper.Clamp(Caster.TotalScale, 0.7f, 1.35f);
            float centerZ = (_fenrir ? 132f : 92f) * ownerScale;
            float baseRadius = 64f * ownerScale;
            float width = 14f * ownerScale;

            for (int i = 0; i < RibbonCount; i++)
            {
                ref OrbitRibbon r = ref _ribbons[i];
                r.Trail.Translate(delta);
                r.Angle += r.SpeedRad * dt;

                float radius = baseRadius + MathF.Sin(_elapsed * 1.45f + r.Phase) * (3.5f * ownerScale);
                ComputeOrbitPoint(in r, r.Angle, origin, centerZ, radius, out Vector3 pos, out Vector3 radial, out Vector3 normal);
                r.HeadPos = pos;
                r.Trail.Push(pos, radial, normal, width);
            }
        }

        private static void ComputeOrbitPoint(
            in OrbitRibbon ribbon,
            float angle,
            Vector3 origin,
            float centerZ,
            float radius,
            out Vector3 position,
            out Vector3 radialOut,
            out Vector3 planeNormal)
        {
            // Point on unit circle in XY plane
            float ca = MathF.Cos(angle);
            float sa = MathF.Sin(angle);

            // Tilt around X axis by TiltRad
            float ct = MathF.Cos(ribbon.TiltRad);
            float st = MathF.Sin(ribbon.TiltRad);
            float tx = ca;
            float ty = sa * ct;
            float tz = sa * st;

            // Rotate around Z axis by YawRad
            float cy = MathF.Cos(ribbon.YawRad);
            float sy = MathF.Sin(ribbon.YawRad);
            float rx = tx * cy - ty * sy;
            float ry = tx * sy + ty * cy;
            float rz = tz;

            radialOut = new Vector3(rx, ry, rz);

            // Plane normal: (0, -st, ct) rotated by YawRad around Z
            float nx = -(-st) * sy; // st * sy
            float ny = (-st) * cy;
            float nz = ct;
            planeNormal = new Vector3(nx, ny, nz);

            position = new Vector3(
                origin.X + rx * radius,
                origin.Y + ry * radius,
                origin.Z + centerZ + rz * radius);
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

            float breath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.8f);
            float ownerScale = MathHelper.Clamp(Caster.TotalScale, 0.7f, 1.35f);

            // 1. Two intersecting emerald-jade flowing ribbons
            if (Batch.Begin(_ribbonTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < RibbonCount; i++)
                {
                    SourceTrail trail = _ribbons[i].Trail;
                    int segments = trail.SegmentCount;
                    if (segments <= 0)
                        continue;

                    float denom = MathF.Max(segments, 1);
                    for (int s = 0; s < segments; s++)
                    {
                        float t0 = 1f - s / denom;
                        float t1 = 1f - (s + 1) / denom;

                        // Smooth bell fade at leading edge + soft tapered tail
                        float fade0 = t0 * t0 * (s == 0 ? 0.75f : 1f);
                        float fade1 = t1 * t1;

                        Vector3 c0 = Vector3.Lerp(JadeTailColor, JadeHeadColor, t0) * (fade0 * 0.85f * breath);
                        Vector3 c1 = Vector3.Lerp(JadeTailColor, JadeHeadColor, t1) * (fade1 * 0.85f * breath);
                        Color col0 = SourceQuadBatch.ToColor(c0);
                        Color col1 = SourceQuadBatch.ToColor(c1);

                        float u0 = t0;
                        float u1 = t1;

                        Batch.AddQuad(
                            trail.Get(s, 2), new Vector2(u0, 1f),
                            trail.Get(s, 3), new Vector2(u0, 0f),
                            trail.Get(s + 1, 3), new Vector2(u1, 0f),
                            trail.Get(s + 1, 2), new Vector2(u1, 1f),
                            col0, col1);

                        Batch.AddQuad(
                            trail.Get(s, 0), new Vector2(u0, 0f),
                            trail.Get(s, 1), new Vector2(u0, 1f),
                            trail.Get(s + 1, 1), new Vector2(u1, 1f),
                            trail.Get(s + 1, 0), new Vector2(u1, 0f),
                            col0, col1);
                    }
                }
                Batch.End();
            }

            // 2. Soft leading mint-jade glow at each ribbon's front
            if (Batch.Begin(_headGlowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < RibbonCount; i++)
                {
                    Batch.AddSprite(_ribbons[i].HeadPos, 0.44f * ownerScale, MintSparkColor * (0.68f * breath), _elapsed * 45f * (i == 0 ? 1f : -1f));
                }
                Batch.End();
            }
        }
    }
}

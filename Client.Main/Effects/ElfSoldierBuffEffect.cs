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
    /// Refined, non-occluding 3D aura for the Elf Soldier NPC blessing (BuffEffectId.ElfSoldier = 3):
    /// a crisp single-pass champagne-gold &amp; ice-cyan dual rune circle flat on the ground,
    /// plus 7 dainty starlight motes drifting upward around the outer perimeter so the character's
    /// armor, weapons, and wings remain 100% clear and unobstructed.
    /// </summary>
    internal sealed class ElfSoldierBuffEffect : SourceSkillEffectBase
    {
        private const string OuterCircleTexturePath = "Effect/Magic_Ground2.jpg";
        private const string InnerCircleTexturePath = "Effect/Magic_Ground1.jpg";
        private const string MoteGlowTexturePath = "Effect/flare02.jpg";
        private const string MoteStarTexturePath = "Effect/Shiny02.jpg";

        private const int MoteCount = 7;

        private static readonly Vector3 ChampagneGold = new(0.96f, 0.80f, 0.36f);
        private static readonly Vector3 WarmGoldCore = new(1.0f, 0.92f, 0.64f);
        private static readonly Vector3 IceCyan = new(0.32f, 0.86f, 0.96f);
        private static readonly Vector3 SoftGlowLight = new(0.68f, 0.84f, 0.74f);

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
        private Texture2D? _moteGlowTexture;
        private Texture2D? _moteStarTexture;
        private float _elapsed;
        private bool _stopped;

        public ElfSoldierBuffEffect(WalkerObject owner)
            : base(owner, 0f, 0f, 160)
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
                float breath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.4f);
                Lights.Set(0, Position + Vector3.UnitZ * 32f, SoftGlowLight, 175f, 0.28f * breath);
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
            float jitter = (float)(MuGame.Random.NextDouble() * 0.45 - 0.225);
            m.Angle = baseAngle + jitter;
            // Keep motes on the outer perimeter (58..84) so they frame the character without covering the body
            m.Radius = MathHelper.Lerp(58f, 84f, (float)MuGame.Random.NextDouble());
            m.Progress = initialSpread
                ? (slot / (float)MoteCount) + (float)MuGame.Random.NextDouble() * 0.1f
                : 0f;
            if (m.Progress >= 1f)
                m.Progress -= 1f;
            m.Speed = MathHelper.Lerp(0.25f, 0.36f, (float)MuGame.Random.NextDouble());
            m.AngularSpeed = (slot % 2 == 0 ? 1f : -1f) * MathHelper.Lerp(0.26f, 0.48f, (float)MuGame.Random.NextDouble());
            m.MaxHeight = MathHelper.Lerp(95f, 138f, (float)MuGame.Random.NextDouble());
            m.BaseScale = MathHelper.Lerp(0.32f, 0.46f, (float)MuGame.Random.NextDouble());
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

            float outerBreath = 0.88f + 0.12f * MathF.Sin(_elapsed * 1.35f);
            float innerBreath = 0.88f + 0.12f * MathF.Cos(_elapsed * 1.1f);

            // 1. Crisp single-pass champagne-gold ground rune circle (~14s per full turn)
            if (terrain != null && Batch.Begin(_outerTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float outerSize = 2.25f * ownerScale;
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, outerSize, outerSize, ChampagneGold * (0.78f * outerBreath), _elapsed * 25f, 1f, height: 5f);
                Batch.End();
            }

            // 2. Crisp single-pass counter-rotating ice-cyan inner circle
            if (terrain != null && Batch.Begin(_innerTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float innerSize = 1.72f * ownerScale;
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, innerSize, innerSize, IceCyan * (0.64f * innerBreath), -_elapsed * 19f, 1f, height: 6.5f);
                Batch.End();
            }

            // 3. Dainty outer-perimeter starlight halos (crisp pinpoint glow, never obscuring the body)
            if (Batch.Begin(_moteGlowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MoteCount; i++)
                {
                    ref StarMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Vector3 color = (m.IsGold ? ChampagneGold : IceCyan) * (fade * 0.72f);
                    float scale = m.BaseScale * ownerScale * (0.8f + 0.25f * fade);
                    Batch.AddSprite(pos, scale, color, m.Angle * 30f);
                }
                Batch.End();
            }

            // 4. Crisp tiny star sparkle cores
            if (Batch.Begin(_moteStarTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MoteCount; i++)
                {
                    ref StarMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Vector3 coreTint = m.IsGold ? WarmGoldCore : new Vector3(0.76f, 0.96f, 1f);
                    float scale = m.BaseScale * ownerScale * 0.92f;
                    Batch.AddSprite(pos, scale, coreTint * (fade * 0.85f), -m.Angle * 25f);
                }
                Batch.End();
            }
        }

        private static Vector3 GetMotePosition(in StarMote m, Vector3 origin, float ownerScale)
        {
            float sway = MathF.Sin(m.Progress * MathF.PI * 2f + m.Angle) * 4f;
            float r = (m.Radius + sway) * ownerScale;
            float z = (12f + m.Progress * m.MaxHeight) * ownerScale;
            return new Vector3(
                origin.X + MathF.Cos(m.Angle) * r,
                origin.Y + MathF.Sin(m.Angle) * r,
                origin.Z + z);
        }
    }
}

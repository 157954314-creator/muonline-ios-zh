#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Graphics;
using Client.Main.Objects;
using Client.Main.Objects.Effects.Joints;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Effects
{
    /// <summary>
    /// Redesigned 3D aura for the Elf Soldier NPC blessing (BuffEffectId.ElfSoldier = 3):
    /// a low-profile dual-ring champagne-gold &amp; ice-cyan arcane ground circle with slowly
    /// drifting starlight motes. Designed to sit cleanly at ground/lower-body level so it
    /// stacks harmoniously with Elf Greater Defense (torso) and Greater Damage (hands/weapon).
    /// </summary>
    internal sealed class ElfSoldierBuffEffect : SourceSkillEffectBase
    {
        private const string OuterCircleTexturePath = "Effect/Magic_Ground2.jpg";
        private const string InnerHaloTexturePath = "Effect/hikorora.jpg";
        private const string MoteGlowTexturePath = "Effect/Shiny05.jpg";
        private const string MoteCoreTexturePath = "Effect/pin_lights.jpg";

        private const int MoteCount = 8;

        private static readonly Vector3 ChampagneGold = new(0.92f, 0.78f, 0.44f);
        private static readonly Vector3 IceCyan = new(0.42f, 0.86f, 0.96f);
        private static readonly Vector3 SoftGlowLight = new(0.66f, 0.82f, 0.72f);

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
        private Texture2D? _moteCoreTexture;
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
            _innerTexture = await LoadTexture(InnerHaloTexturePath);
            _moteGlowTexture = await LoadTexture(MoteGlowTexturePath);
            _moteCoreTexture = await LoadTexture(MoteCoreTexturePath);
        }

        protected override void OnStart()
        {
            Position = CasterPosition;
        }

        protected override void OnTick(float factor)
        {
            Position = CasterPosition;
            float dt = factor * 0.04f; // 25 Hz legacy factor -> seconds
            _elapsed += dt;

            bool ownerVisible = !Caster.Hidden && Caster is not Client.Main.Objects.Player.PlayerObject { IsDead: true };
            if (ownerVisible)
            {
                float breath = 0.85f + 0.15f * MathF.Sin(_elapsed * 1.4f);
                Lights.Set(0, Position + Vector3.UnitZ * 35f, SoftGlowLight, 185f, 0.28f * breath);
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
            float jitter = (float)(MuGame.Random.NextDouble() * 0.65 - 0.325);
            m.Angle = baseAngle + jitter;
            m.Radius = MathHelper.Lerp(34f, 68f, (float)MuGame.Random.NextDouble());
            m.Progress = initialSpread
                ? (slot / (float)MoteCount) + (float)MuGame.Random.NextDouble() * 0.1f
                : 0f;
            if (m.Progress >= 1f)
                m.Progress -= 1f;
            m.Speed = MathHelper.Lerp(0.24f, 0.36f, (float)MuGame.Random.NextDouble()); // ~2.8 - 4.1s rise
            m.AngularSpeed = (slot % 2 == 0 ? 1f : -1f) * MathHelper.Lerp(0.28f, 0.52f, (float)MuGame.Random.NextDouble());
            m.MaxHeight = MathHelper.Lerp(92f, 132f, (float)MuGame.Random.NextDouble());
            m.BaseScale = MathHelper.Lerp(0.24f, 0.38f, (float)MuGame.Random.NextDouble());
            m.IsGold = (slot % 2) == 0;
        }

        protected override bool HasActiveContent() => !_stopped;

        protected override void OnDraw()
        {
            if (Caster.Hidden || Caster is Client.Main.Objects.Player.PlayerObject { IsDead: true })
                return;

            Vector3 origin = CasterPosition;
            float ownerScale = MathHelper.Clamp(Caster.TotalScale, 0.7f, 1.35f);
            var terrain = World?.Terrain;

            // Gentle, slow breathing (flowing-water pace, never strobing)
            float outerBreath = 0.86f + 0.14f * MathF.Sin(_elapsed * 1.35f);
            float innerBreath = 0.86f + 0.14f * MathF.Cos(_elapsed * 1.05f);

            // 1. Outer champagne-gold rune circle on ground (~12s per full revolution)
            if (terrain != null && Batch.Begin(_outerTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float outerSize = 2.08f * ownerScale;
                float outerRot = _elapsed * 28f;
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, outerSize, outerSize, ChampagneGold * (0.72f * outerBreath), outerRot, 1f, height: 4.5f);
                Batch.End();
            }

            // 2. Inner counter-rotating ice-cyan halo ring on ground
            if (terrain != null && Batch.Begin(_innerTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                float innerSize = 1.62f * ownerScale;
                float innerRot = -_elapsed * 21f;
                Batch.AddTerrainDecal(terrain, origin.X, origin.Y, innerSize, innerSize, IceCyan * (0.58f * innerBreath), innerRot, 1f, height: 6f);
                Batch.End();
            }

            // 3. Soft drifting starlight halos
            if (Batch.Begin(_moteGlowTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MoteCount; i++)
                {
                    ref StarMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Vector3 color = (m.IsGold ? ChampagneGold : IceCyan) * (fade * 0.78f);
                    float scale = m.BaseScale * ownerScale * (0.75f + 0.35f * fade);
                    Batch.AddSprite(pos, scale, color, m.Angle * 35f);
                }
                Batch.End();
            }

            // 4. Crisp starlight cores inside each mote
            if (Batch.Begin(_moteCoreTexture, Blendings.OneOneAdditive, DepthStencilState.DepthRead, SamplerState.LinearClamp))
            {
                for (int i = 0; i < MoteCount; i++)
                {
                    ref StarMote m = ref _motes[i];
                    float fade = MathF.Sin(m.Progress * MathF.PI);
                    if (fade <= 0.01f)
                        continue;

                    Vector3 pos = GetMotePosition(in m, origin, ownerScale);
                    Vector3 coreTint = m.IsGold
                        ? new Vector3(1f, 0.92f, 0.68f)
                        : new Vector3(0.74f, 0.96f, 1f);
                    float scale = m.BaseScale * ownerScale * 0.58f * (0.7f + 0.3f * fade);
                    Batch.AddSprite(pos, scale, coreTint * (fade * 0.85f), -m.Angle * 25f);
                }
                Batch.End();
            }
        }

        private static Vector3 GetMotePosition(in StarMote m, Vector3 origin, float ownerScale)
        {
            float sway = MathF.Sin(m.Progress * MathF.PI * 2f + m.Angle) * 4f;
            float r = (m.Radius + sway) * ownerScale;
            float z = (10f + m.Progress * m.MaxHeight) * ownerScale;
            return new Vector3(
                origin.X + MathF.Cos(m.Angle) * r,
                origin.Y + MathF.Sin(m.Angle) * r,
                origin.Z + z);
        }
    }
}

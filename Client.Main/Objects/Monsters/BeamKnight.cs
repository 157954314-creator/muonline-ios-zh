using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Controls;
using Client.Main.Objects.Effects;
using Joints = Client.Main.Objects.Effects.Joints;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Client.Main.Objects.Monsters
{
    [NpcInfo(61, "Beam Knight")]
    public class BeamKnight : MonsterObject
    {
        private GlowingEyesEffect _eyeGlow;

        public BeamKnight()
        {
            Scale = 1.5f;
            MoveSpeed = 250f;

            // Eyes: bones 8 (Right), 9 (Left) — original MoveEye(o, b, 8, 9)
            _eyeGlow = new GlowingEyesEffect
            {
                LeftEyeBone = 9,
                RightEyeBone = 8,
                GlowColor = new Color(40, 100, 255),
                GlowScale = 0.8f,
                GlowAlpha = 0.85f,
                TrailWidth = 4f,
                TrailDuration = 0.5f
            };
            Children.Add(_eyeGlow);
            Children.Add(new MonsterBoneFireEffect
            {
                SourceBones = new[] { 62, 77 },
                EmissionRate = 12.5f,
                TexturePath = "Effect/Flame01.jpg",
                TextureColumns = 1,
                SourceParticleSubType = 1,
                ParticleScaleMin = 0.18f,
                ParticleScaleMax = 0.22f,
                ParticleLifetimeFrames = 20f
            });
            Children.Add(new SourceMonsterSandSmokeEffect());
        }

        public override async Task Load()
        {
            Model = await BMDLoader.Instance.Prepare($"Monster/Monster45.bmd");
            await base.Load();
            SetActionSpeed(MonsterActionType.Stop1, 0.25f);
            SetActionSpeed(MonsterActionType.Stop2, 0.20f);
            SetActionSpeed(MonsterActionType.Walk, 0.34f);
            SetActionSpeed(MonsterActionType.Attack1, 0.33f);
            SetActionSpeed(MonsterActionType.Attack2, 0.33f);
            SetActionSpeed(MonsterActionType.Shock, 0.50f);
            SetActionSpeed(MonsterActionType.Die, 0.30f);
            // C++: Models[MODEL_MONSTER01+Type].BoneHead = 6;
        }

        // Sound mapping based on C++ SetMonsterSound(MODEL_MONSTER01 + Type, 154, 154, 155, 155, 156);
        protected override void OnIdle()
        {
            base.OnIdle();
            Vector3 listenerPosition = ((WalkableWorldControl)World).Walker.Position;
            SoundController.Instance.PlayBufferWithAttenuation("Sound/death1.wav", Position, listenerPosition); // Sound 154
        }

        public override void OnPerformAttack(int attackType = 1)
        {
            base.OnPerformAttack(attackType);
            Vector3 listenerPosition = ((WalkableWorldControl)World).Walker.Position;
            SoundController.Instance.PlayBufferWithAttenuation("Sound/death_attack1.wav", Position, listenerPosition); // Sound 155
        }

        protected override void OnAttackProgress(in AttackProgress progress)
        {
            if (World is not { } world || progress.SkillId != EnergyBallAttackSkill)
                return;

            if (!(progress.CrossedTick(4) || (progress.SkillStarted && progress.Tick >= 4)))
                return;

            // 1) Swirling golden-orange flame vortex ring around BeamKnight's feet (Skill/Inferno01.bmd)
            MonsterAttackModelEffect.Spawn(
                world,
                "Skill/Inferno01.bmd",
                Position + Vector3.UnitZ * 6f,
                new Vector3(0f, 0f, Angle.Z),
                new Vector3(1.15f, 0.90f, 0.55f),
                lifetime: 0.65f,
                scale: 0.95f,
                endScale: 1.15f,
                animated: true);

            // 2) Intense cyan-white laser beam from mouth/head (bone 6) directly toward the target
            Matrix[] bones = GetBoneTransforms();
            Vector3 headOrigin = bones != null && 6 < bones.Length
                ? (bones[6] * WorldPosition).Translation
                : Position + Vector3.UnitZ * 120f;

            float beamYaw = MathHelper.ToDegrees(Angle.Z);
            if (TryGetAttackTarget(out var target))
            {
                Vector3 TargetPos() => target.WorldPosition.Translation + Vector3.UnitZ * 70f;
                beamYaw = Joints.SourceJointMath.CreateAngle2D(headOrigin, TargetPos());

                var beam = Joints.SourceJointEffect.LaserSwarm(headOrigin, TargetPos, scale: 34f, redTint: false);
                beam.LightTint = new Vector3(0.45f, 0.88f, 1f);
                world.Objects.Add(beam);
                _ = beam.Load();
            }

            Joints.SourceProjectileEffect.Spawn(world, Joints.SourceProjectileKind.BossLaser, headOrigin, new Vector3(0f, 0f, beamYaw));
            PlayAttackSound("Sound/sAquaFlash.wav");
        }

        public override void OnReceiveDamage()
        {
            base.OnReceiveDamage();
            Vector3 listenerPosition = ((WalkableWorldControl)World).Walker.Position;
            SoundController.Instance.PlayBufferWithAttenuation("Sound/death_attack1.wav", Position, listenerPosition);
        }

        public override void OnDeathAnimationStart()
        {
            base.OnDeathAnimationStart();
            Vector3 listenerPosition = ((WalkableWorldControl)World).Walker.Position;
            SoundController.Instance.PlayBufferWithAttenuation("Sound/death_die.wav", Position, listenerPosition); // Sound 156
        }
    }
}

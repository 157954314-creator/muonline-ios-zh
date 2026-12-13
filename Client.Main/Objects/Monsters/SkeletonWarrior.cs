using Client.Main.Content;
using Client.Main.Models;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main.Controllers;
using System.Linq;
using System;
using Client.Main.Objects.Player;
using Client.Main.Objects.Effects;
using Client.Main.Core.Utilities;

namespace Client.Main.Objects.Monsters
{
    [NpcInfo(14, "Skeleton Warrior")]
    public class SkeletonWarrior : MonsterObject
    {
        protected static readonly Dictionary<MonsterActionType, PlayerAction> _actionMap = new()
        {
            { MonsterActionType.Stop1,   PlayerAction.PlayerStopSword },
            { MonsterActionType.Stop2,   PlayerAction.PlayerStopSword },
            { MonsterActionType.Walk,    PlayerAction.PlayerWalkSword },
            { MonsterActionType.Attack1, PlayerAction.PlayerAttackSwordRight1 },
            { MonsterActionType.Attack2, PlayerAction.PlayerAttackSwordRight2 },
            { MonsterActionType.Shock,   PlayerAction.PlayerShock },
            { MonsterActionType.Die,     PlayerAction.PlayerDie1 },
            { MonsterActionType.Appear,  PlayerAction.PlayerComeUp },
            { MonsterActionType.Attack3, PlayerAction.PlayerAttackSwordRight1 },
            { MonsterActionType.Attack4, PlayerAction.PlayerAttackSwordRight2 },
            { MonsterActionType.Run,     PlayerAction.PlayerRun }
        };
        private WeaponObject _rightHandWeapon;
        private WeaponObject _leftHandWeapon;
        public SkeletonWarrior()
        {
            Scale = 0.95f; // Set according to C++ Setting_Monster
            RenderShadow = true;
            MoveSpeed = 250f; // SourceMain5.2: default monster MoveSpeed (10 * 25 FPS)
            AnimationSpeed = 25f; // Uses Player.bmd animations, needs player animation speed
            _rightHandWeapon = new WeaponObject
            {
                LinkParentAnimation = false,
                ParentBoneLink = 33
            };
            _leftHandWeapon = new WeaponObject
            {
                LinkParentAnimation = false,
                ParentBoneLink = 42
            };
            Children.Add(_rightHandWeapon);
            Children.Add(_leftHandWeapon);
        }

        public override async Task Load()
        {
            // Skeleton models don't contain their own animations, so we reuse
            // the player animation set and remap the indices for monster actions.

            var skeletonModel = await BMDLoader.Instance.Prepare("Skill/Skeleton01.bmd");
            var playerModel = await BMDLoader.Instance.Prepare("Player/Player.bmd");

            if (skeletonModel != null && playerModel != null)
            {
                int count = Enum.GetValues(typeof(MonsterActionType)).Length;
                var map = _actionMap.ToDictionary(
                    p => (int)p.Key,
                    p => (int)p.Value);

                skeletonModel.Actions = BuildActionArray(playerModel, count, map);
                skeletonModel.Bones = BuildBoneArray(playerModel, count, map);
            }

            Model = skeletonModel;

            var item = ItemDatabase.GetItemDefinition(0, 6); // Gladius
            if (item != null)
                _rightHandWeapon.Model = await BMDLoader.Instance.Prepare(item.TexturePath);
            var shield = ItemDatabase.GetItemDefinition(6, 4); // Buckler
            if (shield != null)
                _leftHandWeapon.Model = await BMDLoader.Instance.Prepare(shield.TexturePath);

            await base.Load();
            // No specific sounds assigned in C++ for this SubType
        }

        protected Task LoadBaseAsync() => base.Load();

        protected override void OnStartWalk()
        {
            base.OnStartWalk();
            var listenerPosition = ((Controls.WalkableWorldControl)World).Walker.Position;
            SoundController.Instance.PlayBufferWithAttenuation("Sound/mBone1.wav", Position, listenerPosition);
        }

        public override void OnReceiveDamage()
        {
            base.OnReceiveDamage();
            var listenerPosition = ((Controls.WalkableWorldControl)World).Walker.Position;
            SoundController.Instance.PlayBufferWithAttenuation("Sound/mBone1.wav", Position, listenerPosition);
        }

        public override void OnDeathAnimationStart()
        {
            base.OnDeathAnimationStart();
            Blood = false;
            if (World != null)
            {
                var effect = new SkeletonDeathBoneEffect(Position, Angle);
                World.Objects.Add(effect);
                _ = effect.Load();
            }
            var listenerPosition = ((Controls.WalkableWorldControl)World).Walker.Position;
            SoundController.Instance.PlayBufferWithAttenuation("Sound/mBone2.wav", Position, listenerPosition);
        }
    }

    /// <summary>
    /// Season 6 Skeleton Transformation Ring (13:122) player skin (OpenMU CharacterTransformationSkin.Skeleton = 548).
    /// Uses a non-mutating skeleton driver + LinkParentAnimation child with authentic S6 Item/trans_skeleton.bmd
    /// so shared cached BMD assets (Player.bmd & trans_skeleton.bmd) remain untouched for PlayerObject.
    /// </summary>
    [NpcInfo(548, "Skeleton")]
    public sealed class SkeletonTransformation : SkeletonWarrior
    {
        private readonly SkeletonSkinObject _skinBody;
        private readonly Client.Main.Objects.Effects.SkeletonSoulAuraEffect _soulAura;

        public SkeletonTransformation()
        {
            Scale = 0.85f;
            _skinBody = new SkeletonSkinObject();
            Children.Add(_skinBody);
            _soulAura = new Client.Main.Objects.Effects.SkeletonSoulAuraEffect { IsActive = true };
            AddItemEffect(_soulAura);
        }

        public override async Task Load()
        {
            var transModel = await BMDLoader.Instance.Prepare("Item/trans_skeleton.bmd");
            var playerModel = await BMDLoader.Instance.Prepare("Player/Player.bmd");

            if (transModel != null && playerModel != null)
            {
                int count = Enum.GetValues(typeof(MonsterActionType)).Length;
                var map = _actionMap.ToDictionary(p => (int)p.Key, p => (int)p.Value);

                Model = new Client.Data.BMD.BMD
                {
                    Name = "SkeletonTransformationDriver",
                    Meshes = Array.Empty<Client.Data.BMD.BMDTextureMesh>(),
                    Actions = BuildActionArray(playerModel, count, map),
                    Bones = BuildBoneArray(playerModel, count, map)
                };

                _skinBody.ApplyModel(transModel);
                _skinBody.Hidden = false;

                await LoadBaseMonsterAsync();
                return;
            }

            _skinBody.Hidden = true;
            await base.Load();
        }

        private Task LoadBaseMonsterAsync() => base.LoadBaseAsync();

        private sealed class SkeletonSkinObject : ModelObject
        {
            public SkeletonSkinObject()
            {
                LinkParentAnimation = true;
                RenderShadow = true;
                Hidden = true;
                ItemLevel = 13;
                Color = new Microsoft.Xna.Framework.Color(210, 240, 255);
            }

            public void ApplyModel(Client.Data.BMD.BMD model)
            {
                Model = model;
                if (Model != null && Status == GameControlStatus.Error)
                {
                    Status = GameControlStatus.Ready;
                }
            }
        }
    }
}

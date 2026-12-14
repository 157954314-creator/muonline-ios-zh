using System;
using System.Collections.Generic;
using Client.Data.ATT;
using Client.Main.Controls;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Skills;
using Client.Main.Core.Utilities;
using Client.Main.Objects;
using Client.Main.Objects.Effects;
using Client.Main.Objects.Player;
using Client.Main.Objects.Pets;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;
using MUnique.OpenMU.Network.Packets.ClientToServer;

namespace Client.Main.Scenes
{
    internal sealed class GameSceneSkillController
    {
        private const ushort TeleportSkillId = 6;
        private const ushort SoulBarrierSkillId = 16;
        private const ushort InvisibilitySkillId = 70;
        private const ushort CancelInvisibilitySkillId = 71;
        private const ushort AbolishMagicSkillId = 72;
        private const ushort TwisterSkillId = 8;
        private const ushort HellFireSkillId = 10;
        private const ushort InfernoSkillId = 14;
        private const ushort EvilSpiritSkillId = 9;
        private const ushort NovaSkillId = 40;
        private const ushort NovaStartSkillId = 58;
        private const ushort DarkRavenCommandFirstSkillId = 120;
        private const ushort DarkRavenCommandLastSkillId = 123;

        private readonly GameScene _scene;
        private readonly ModernBottomHud _hud;
        private readonly ILogger _logger;
        private readonly Func<PlayerObject, bool> _isDuelAttackTarget;

        private Core.Client.SkillEntryState _pendingSkill;
        private ushort _pendingSkillTargetId;
        private Vector2 _pendingSkillTargetLocation;
        private bool _pendingSkillHasLocation;
        private uint _pendingSkillRange;
        private bool _pendingSkillIsArea;
        private bool _pendingSkillTargetIsPlayer;
        private bool _pendingSkillFromTouch;
        private readonly Dictionary<ushort, double> _nextSkillAllowedMs = new();
        private byte _nextAreaSkillAnimationCounter;
        private bool _novaCharging;
        private double _lastSiegeSkillNoticeMs;
        private double _lastSummonSafeZoneNoticeMs;

        public GameSceneSkillController(
            GameScene scene,
            ModernBottomHud hud,
            ILogger logger,
            Func<PlayerObject, bool> isDuelAttackTarget)
        {
            _scene = scene ?? throw new ArgumentNullException(nameof(scene));
            _hud = hud ?? throw new ArgumentNullException(nameof(hud));
            _logger = logger;
            _isDuelAttackTarget = isDuelAttackTarget ?? (_ => false);
        }

        public void Update()
        {
            UpdatePendingSkill();
            UpdateNovaState();
        }

        public void ClearPending()
        {
            ClearPendingSkill();
            if (_scene.World is WalkableWorldControl world && _scene.Hero != null)
                ForceReleaseNovaCharge(world, _scene.Hero);
            else
                _novaCharging = false;
        }

        public void NotifyLocalSkillAnimation(ushort skillId)
        {
            if (skillId == NovaStartSkillId)
            {
                _novaCharging = true;
                return;
            }

            if (skillId == NovaSkillId)
            {
                _novaCharging = false;
            }
        }

        public void HandleRightClickSkillUsage()
        {
            var mouse = MuGame.Instance.Mouse;
            var prevMouse = MuGame.Instance.PrevMouseState;
            bool rightPressed = mouse.RightButton == ButtonState.Pressed;
            bool rightJustPressed = rightPressed && prevMouse.RightButton == ButtonState.Released;
            bool rightJustReleased = !rightPressed && prevMouse.RightButton == ButtonState.Pressed;
            bool leftJustPressed = mouse.LeftButton == ButtonState.Pressed && prevMouse.LeftButton == ButtonState.Released;

            var skill = _hud.SelectedSkill;
            var hero = _scene.Hero;
            var walkableForSkills = _scene.World as WalkableWorldControl;

            if (_novaCharging && (rightJustReleased || leftJustPressed))
            {
                TryReleaseNovaCharge(hero, walkableForSkills);
                return;
            }

            if (_scene.IsMouseInputConsumedThisFrame)
                return;

            if (IsMouseOverUi())
                return;

            // Allow continuous skill usage while holding right mouse button
            // The cooldown system (TryConsumeSkillDelay) will rate-limit the casting
            if (!rightPressed)
                return;

            if (skill == null)
                return;

            if (hero == null || hero.IsDead || walkableForSkills == null)
                return;

            if (IsDarkRavenCommandSkill(skill.SkillId))
            {
                TryUseDarkRavenCommand(skill.SkillId, hero, rightJustPressed);
                return;
            }

            if (skill.SkillId == NovaSkillId)
            {
                TryStartNovaCharge(skill, hero, walkableForSkills, rightJustPressed);
                return;
            }

            // Check if player is in SafeZone
            var terrainFlags = walkableForSkills.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y);
            if (terrainFlags.HasFlag(TWFlags.SafeZone))
            {
                NotifySummonBlockedInSafeZone(skill.SkillId);
                _logger?.LogDebug("Cannot use skill in SafeZone");
                _scene.SetMouseInputConsumed();
                return;
            }

            ClearPendingSkill();
            uint allowedRange = GetEffectiveSkillRange(skill.SkillId);

            if (skill.SkillId == TeleportSkillId)
            {
                var mouseTile = new Vector2(walkableForSkills.MouseTileX, walkableForSkills.MouseTileY);
                if (IsInSkillRange(mouseTile, allowedRange))
                {
                    UseAreaSkill(skill, 0, mouseTile);
                }
                else
                {
                    _logger?.LogDebug("Teleport target out of range. Target=({X},{Y}) Range={Range}",
                        mouseTile.X, mouseTile.Y, allowedRange);
                }

                _scene.SetMouseInputConsumed();
                return;
            }

            // Invisibility targets a selected player, or the caster when nothing is selected.
            if (skill.SkillId == InvisibilitySkillId)
            {
                if (_scene.MouseHoverObject is PlayerObject invisibleTarget && invisibleTarget != hero &&
                    !invisibleTarget.IsDead && invisibleTarget.World == _scene.World)
                    UseSkillOnPlayerTarget(skill, invisibleTarget);
                else if (GetHoveredSkillTarget() == null)
                    UseSelfSkill(skill, hero);
                _scene.SetMouseInputConsumed();
                return;
            }

            // The original cancellation targets the selected character, or self if none is selected.
            if (skill.SkillId is CancelInvisibilitySkillId or AbolishMagicSkillId)
            {
                if (_scene.MouseHoverObject is PlayerObject cancelTarget && cancelTarget != hero &&
                    !cancelTarget.IsDead && cancelTarget.World == _scene.World)
                    UseSkillOnPlayerTarget(skill, cancelTarget);
                else if (GetHoveredSkillTarget() is MonsterObject cancelMonster)
                    UseSkillOnTarget(skill, cancelMonster);
                else
                    UseSelfSkill(skill, hero);
                _scene.SetMouseInputConsumed();
                return;
            }

            // Elf support skills: a selected player gets the buff (walking into range first), anything
            // else casts on the hero (AttackElf, ZzzInterface.cpp:4856-5005; SelectCharacter prefers
            // players for these skills, ZzzInterface.cpp:8086-8101).
            if (IsElfSupportSkill(skill.SkillId))
            {
                if (_scene.MouseHoverObject is PlayerObject supportTarget && supportTarget != hero &&
                    !supportTarget.IsDead && supportTarget.World == _scene.World)
                {
                    if (IsInSkillRange(supportTarget.Location, allowedRange))
                        UseSkillOnPlayerTarget(skill, supportTarget);
                    else
                        QueueSkillCast(skill, supportTarget, allowedRange, isAreaSkill: false);
                }
                else
                {
                    UseSelfSkill(skill, hero);
                }
                _scene.SetMouseInputConsumed();
                return;
            }

            // Self skills (e.g. Swell Life) are sent with the hero's own key wherever the cursor is,
            // as SourceMain5.2 does with SendRequestMagic(Skill, HeroKey) (ZzzInterface.cpp:5650).
            if (SkillDatabase.IsSelfSkill(skill.SkillId))
            {
                UseSelfSkill(skill, hero);
                _scene.SetMouseInputConsumed();
                return;
            }

            if (skill.SkillId == SoulBarrierSkillId)
            {
                if (_scene.MouseHoverObject is PlayerObject partyTarget && partyTarget != hero &&
                    !partyTarget.IsDead && partyTarget.World == _scene.World)
                {
                    if (IsPartyMember(partyTarget))
                    {
                        if (IsInSkillRange(partyTarget.Location, allowedRange))
                            UseSkillOnPlayerTarget(skill, partyTarget);
                        else
                            QueueSkillCast(skill, partyTarget, allowedRange, isAreaSkill: false);
                    }
                }
                else if (GetHoveredSkillTarget() == null)
                {
                    UseSelfSkill(skill, hero);
                }
                _scene.SetMouseInputConsumed();
                return;
            }

            var hoveredTarget = GetHoveredSkillTarget();
            if ((skill.SkillId == 76 || RequiresAreaTarget(skill.SkillId)) && hoveredTarget == null)
            {
                _scene.SetMouseInputConsumed();
                return;
            }
            if (IsAreaSkill(skill.SkillId))
            {
                if (IsCasterCenteredAreaSkill(skill.SkillId))
                {
                    UseAreaSkill(skill, hoveredTarget?.NetworkId ?? 0);
                    _scene.SetMouseInputConsumed();
                    return;
                }

                var skillTarget = hoveredTarget;
                var mouseTile = new Vector2(walkableForSkills.MouseTileX, walkableForSkills.MouseTileY);
                if (skillTarget == null)
                {
                    if (IsDirectionalAreaSkill(skill.SkillId) || IsInSkillRange(mouseTile, allowedRange))
                    {
                        UseAreaSkill(skill, 0, mouseTile);
                    }
                    else
                    {
                        QueueAreaSkillCast(skill, mouseTile, allowedRange);
                    }
                }
                else if (IsInSkillRange(skillTarget.Location, allowedRange))
                {
                    UseAreaSkill(skill, skillTarget.NetworkId);
                }
                else
                {
                    QueueSkillCast(skill, skillTarget, allowedRange, isAreaSkill: true);
                }
            }
            else
            {
                // Generous cursor-tile fallback for targeted attack skills (e.g. Dark Lord Force 60,
                // Fire Burst 61, Force Wave 66, Fire Blast 74) so slightly missing a moving monster's
                // 3D bounding box still locks on and hits instead of silently doing nothing.
                if (hoveredTarget == null)
                {
                    hoveredTarget = FindNearCursorMonster(walkableForSkills, maxCursorTileRadius: 2.5f, allowedRange);
                }

                if (hoveredTarget is MonsterObject targetMonster)
                {
                    if (IsInSkillRange(targetMonster.Location, allowedRange))
                        UseSkillOnTarget(skill, targetMonster);
                    else
                        QueueSkillCast(skill, targetMonster, allowedRange, isAreaSkill: false);
                }
                else if (hoveredTarget is PlayerObject targetPlayer)
                {
                    if (IsInSkillRange(targetPlayer.Location, allowedRange))
                        UseSkillOnPlayerTarget(skill, targetPlayer);
                    else
                        QueueSkillCast(skill, targetPlayer, allowedRange, isAreaSkill: false);
                }
            }

            _scene.SetMouseInputConsumed();
        }

        private void TryUseDarkRavenCommand(ushort skillId, PlayerObject hero, bool rightJustPressed)
        {
            if (!rightJustPressed)
                return;

            if (hero.EquippedHelper?.Kind != FlyingHelperKind.DarkRaven)
            {
                _logger?.LogDebug("Dark Raven command ignored because Dark Raven is not equipped.");
                _scene.SetMouseInputConsumed();
                return;
            }

            PetCommandMode commandMode = (PetCommandMode)(skillId - DarkRavenCommandFirstSkillId);
            ushort targetId = 0xFFFF;
            if (commandMode == PetCommandMode.AttackTarget)
            {
                WalkerObject target = GetHoveredSkillTarget();
                if (target == null)
                {
                    _logger?.LogDebug("Dark Raven target command ignored because no valid target is hovered.");
                    _scene.SetMouseInputConsumed();
                    return;
                }

                targetId = target.NetworkId;
            }

            _ = MuGame.Network.GetCharacterService().SendDarkRavenCommandAsync(commandMode, targetId);
            _scene.SetMouseInputConsumed();
        }

        private void UpdateNovaState()
        {
            if (!_novaCharging)
                return;

            var hero = _scene.Hero;
            if (hero == null || hero.IsDead)
            {
                if (_scene.World is WalkableWorldControl deadWorld && hero != null)
                    NovaChargeEffect.StopForCaster(deadWorld, hero.NetworkId);

                _novaCharging = false;
                return;
            }

            var selectedSkill = _hud.SelectedSkill;
            if (selectedSkill?.SkillId == NovaSkillId)
                return;

            // If player switched skill while charging, stop local charging state and visuals.
            if (_scene.World is WalkableWorldControl world)
                ForceReleaseNovaCharge(world, hero);
            else
                _novaCharging = false;
        }

        private void TryStartNovaCharge(Core.Client.SkillEntryState skill, PlayerObject hero, WalkableWorldControl world, bool rightJustPressed)
        {
            if (_novaCharging || !rightJustPressed)
                return;

            var terrainFlags = world.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y);
            if (terrainFlags.HasFlag(TWFlags.SafeZone))
            {
                _logger?.LogDebug("Cannot use Nova in SafeZone");
                _scene.SetMouseInputConsumed();
                return;
            }

            if (hero.IsAttackOrSkillAnimationPlaying())
                return;

            if (!TryConsumeSkillDelay(NovaSkillId))
                return;

            if (!HasResourcesForNovaStart())
                return;

            _novaCharging = true;
            ClearPendingSkill();

            var startAction = hero.GetSkillAction(NovaStartSkillId, isInSafeZone: false);
            hero.PlayAction((ushort)startAction);
            hero.TriggerVehicleSkillAnimation();

            ushort targetId = hero.NetworkId != 0 ? hero.NetworkId : (ushort)_scene.Hero.NetworkId;
            _ = MuGame.Network.GetCharacterService().SendSkillRequestAsync(NovaStartSkillId, targetId);

            // Start local charging visuals immediately; server packets will refine stage.
            NovaChargeEffect.GetOrCreate(world, hero);

            _logger?.LogInformation("Started Nova charge (skill {SkillId} -> start {StartSkillId})", skill.SkillId, NovaStartSkillId);
            _scene.SetMouseInputConsumed();
        }

        private void TryReleaseNovaCharge(PlayerObject hero, WalkableWorldControl world)
        {
            if (!_novaCharging)
                return;

            _novaCharging = false;

            if (hero == null || hero.IsDead || world == null)
                return;

            var releaseAction = hero.GetSkillAction(NovaSkillId, isInSafeZone: false);
            hero.PlayAction((ushort)releaseAction);
            hero.TriggerVehicleSkillAnimation();

            ushort targetId = ResolveNovaReleaseTargetId(hero);
            _ = MuGame.Network.GetCharacterService().SendSkillRequestAsync(NovaSkillId, targetId);

            SpawnNovaExplosion(world, hero);

            _logger?.LogInformation("Released Nova charge with target {TargetId}", targetId);
            _scene.SetMouseInputConsumed();
        }

        private void ForceReleaseNovaCharge(WalkableWorldControl world, PlayerObject hero)
        {
            if (!_novaCharging || hero == null || hero.IsDead || world == null)
            {
                _novaCharging = false;
                return;
            }

            _novaCharging = false;

            // Leave the held PLAYER_SKILL_HELL_BEGIN loop like a normal release does.
            hero.PlayAction((ushort)hero.GetSkillAction(NovaSkillId, isInSafeZone: false));
            hero.TriggerVehicleSkillAnimation();

            ushort targetId = hero.NetworkId != 0 ? hero.NetworkId : ResolveNovaReleaseTargetId(hero);
            _ = MuGame.Network.GetCharacterService().SendSkillRequestAsync(NovaSkillId, targetId);
            SpawnNovaExplosion(world, hero);
        }

        /// <summary>
        /// Consumes the current Nova charge stage and spawns the release explosion
        /// (matches remote-player path via NovaSkillEffect factory).
        /// </summary>
        private void SpawnNovaExplosion(WalkableWorldControl world, PlayerObject hero)
        {
            byte stage = NovaChargeEffect.ConsumeStageAndStop(world, hero.NetworkId);
            var explosion = new NovaReleaseEffect(hero, stage);
            world.Objects.Add(explosion);
            _ = explosion.Load();
        }

        private ushort ResolveNovaReleaseTargetId(PlayerObject hero)
        {
            var hoveredTarget = GetHoveredSkillTarget();
            if (hoveredTarget is MonsterObject monster && !monster.IsDead)
            {
                hero.FaceTowardsObject(monster, immediate: true);
                return monster.NetworkId;
            }

            if (hoveredTarget is PlayerObject player && !player.IsDead && _scene.CanAttackPlayer(player))
            {
                hero.FaceTowardsObject(player, immediate: true);
                return player.NetworkId;
            }

            return hero.NetworkId != 0 ? hero.NetworkId : _characterStateSafeIdFallback();

            ushort _characterStateSafeIdFallback()
            {
                var state = MuGame.Network?.GetCharacterState();
                return state?.Id ?? (ushort)0;
            }
        }

        private bool HasResourcesForNovaStart()
        {
            var characterState = MuGame.Network?.GetCharacterState();
            if (characterState == null)
                return true;

            ushort manaCost = SkillDatabase.GetSkillManaCost(NovaSkillId);
            ushort agCost = SkillDatabase.GetSkillAGCost(NovaStartSkillId);
            if (agCost == 0)
                agCost = SkillDatabase.GetSkillAGCost(NovaSkillId);

            if (characterState.CurrentMana < manaCost)
            {
                _logger?.LogDebug("Not enough mana for Nova charge start. Required: {Required}, Current: {Current}",
                    manaCost, characterState.CurrentMana);
                return false;
            }

            if (characterState.CurrentAbility < agCost)
            {
                _logger?.LogDebug("Not enough AG for Nova charge start. Required: {Required}, Current: {Current}",
                    agCost, characterState.CurrentAbility);
                return false;
            }

            return true;
        }

        private WalkerObject GetHoveredSkillTarget()
        {
            if (_scene.World != null)
            {
                MonsterObject targetedMonster = WorldHoverSystem.FindBestLiveMonster(
                    _scene.World.VisibleObjects,
                    MuGame.Instance.MouseRay,
                    _scene.World);
                if (targetedMonster != null)
                    return targetedMonster;
            }

            if (_scene.MouseHoverObject is MonsterObject monster)
            {
                if (!monster.IsDead && !monster.IsSummoned && monster.World == _scene.World)
                    return monster;
                return null;
            }

            if (_scene.MouseHoverObject is PlayerObject player)
            {
                if (_scene.CanAttackPlayer(player))
                {
                    return player;
                }
            }

            // Fallback: snap to a live monster standing on the hovered terrain tile (matches left-click targeting)
            if (_scene.World is WalkableWorldControl walkable && walkable.Monsters != null)
            {
                var monsters = walkable.Monsters;
                for (int i = 0; i < monsters.Count; i++)
                {
                    var m = monsters[i];
                    if (m != null && !m.IsDead && !m.IsSummoned && m.World == walkable &&
                        (int)m.Location.X == walkable.MouseTileX &&
                        (int)m.Location.Y == walkable.MouseTileY)
                    {
                        return m;
                    }
                }
            }

            return null;
        }

        private bool IsMouseOverUi()
        {
            return _scene.MouseHoverControl != null && _scene.MouseHoverControl != _scene.World;
        }

        private static bool IsAreaSkill(ushort skillId)
        {
            return SkillDatabase.IsAreaSkill(skillId);
        }

        private static bool IsDarkRavenCommandSkill(ushort skillId)
        {
            return skillId >= DarkRavenCommandFirstSkillId &&
                   skillId <= DarkRavenCommandLastSkillId;
        }

        private bool IsInSkillRange(Vector2 targetLocation, uint allowedRange)
        {
            var hero = _scene.Hero;
            if (hero == null)
                return false;

            return allowedRange == 0 || Vector2.Distance(hero.Location, targetLocation) <= allowedRange;
        }

        private void QueueSkillCast(Core.Client.SkillEntryState skill, WalkerObject target, uint allowedRange, bool isAreaSkill, bool fromTouch = false)
        {
            var hero = _scene.Hero;
            if (skill == null || target == null || hero == null)
                return;

            _pendingSkill = skill;
            _pendingSkillTargetId = target.NetworkId;
            _pendingSkillRange = allowedRange;
            _pendingSkillIsArea = isAreaSkill;
            _pendingSkillTargetIsPlayer = target is PlayerObject;
            _pendingSkillFromTouch = fromTouch;

            if (target is MonsterObject queuedMonster)
                MonsterObject.NoteCombatTarget(queuedMonster.NetworkId, primary: true);

            MoveHeroTowardsTarget(target.Location, force: true);
        }

        private void UpdatePendingSkill()
        {
            var hero = _scene.Hero;
            if (_pendingSkill == null || hero == null || hero.IsDead)
            {
                ClearPendingSkill();
                return;
            }

            if (_pendingSkill.SkillId == HellFireSkillId || _pendingSkill.SkillId == InfernoSkillId || _pendingSkill.SkillId == EvilSpiritSkillId)
            {
                ClearPendingSkill();
                return;
            }

            if (_pendingSkill.SkillId == TeleportSkillId)
            {
                // Teleport is an instant skill; it shouldn't path towards the target.
                ClearPendingSkill();
                return;
            }

            if (_pendingSkillTargetId == 0 && !_pendingSkillHasLocation)
            {
                ClearPendingSkill();
                return;
            }

            if (!_pendingSkillFromTouch && (_hud.SelectedSkill == null || _hud.SelectedSkill.SkillId != _pendingSkill.SkillId))
            {
                ClearPendingSkill();
                return;
            }

            if (_scene.World is not WalkableWorldControl walkableWorld)
            {
                ClearPendingSkill();
                return;
            }

            var terrainFlags = walkableWorld.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y);
            if (terrainFlags.HasFlag(TWFlags.SafeZone))
            {
                ClearPendingSkill();
                return;
            }

            if (_pendingSkillHasLocation)
            {
                if (IsInSkillRange(_pendingSkillTargetLocation, _pendingSkillRange))
                {
                    bool sent = UseAreaSkill(_pendingSkill, 0, _pendingSkillTargetLocation);
                    if (sent)
                        ClearPendingSkill();
                }
                else
                {
                    MoveHeroTowardsTarget(_pendingSkillTargetLocation, force: false);
                }
                return;
            }

            if (!walkableWorld.WalkerObjectsById.TryGetValue(_pendingSkillTargetId, out var walker))
            {
                ClearPendingSkill();
                return;
            }

            if (_pendingSkillTargetIsPlayer)
            {
                if (walker is not PlayerObject targetPlayer || targetPlayer.IsDead || !CanUseSkillOnPlayer(_pendingSkill.SkillId, targetPlayer))
                {
                    ClearPendingSkill();
                    return;
                }

                if (IsInSkillRange(targetPlayer.Location, _pendingSkillRange))
                {
                    bool sent = _pendingSkillIsArea
                        ? UseAreaSkill(_pendingSkill, targetPlayer.NetworkId)
                        : UseSkillOnPlayerTarget(_pendingSkill, targetPlayer);
                    if (sent)
                        ClearPendingSkill();
                }
                else
                {
                    MoveHeroTowardsTarget(targetPlayer.Location, force: false);
                }
                return;
            }

            if (walker is not MonsterObject targetMonster || targetMonster.IsDead || targetMonster.IsSummoned || targetMonster.World != _scene.World)
            {
                ClearPendingSkill();
                return;
            }

            if (IsInSkillRange(targetMonster.Location, _pendingSkillRange))
            {
                bool sent = _pendingSkillIsArea
                    ? UseAreaSkill(_pendingSkill, targetMonster.NetworkId)
                    : UseSkillOnTarget(_pendingSkill, targetMonster);
                if (sent)
                    ClearPendingSkill();
            }
            else
            {
                MoveHeroTowardsTarget(targetMonster.Location, force: false);
            }
        }

        private void ClearPendingSkill()
        {
            _pendingSkill = null;
            _pendingSkillTargetId = 0;
            _pendingSkillTargetLocation = Vector2.Zero;
            _pendingSkillHasLocation = false;
            _pendingSkillRange = 0;
            _pendingSkillIsArea = false;
            _pendingSkillTargetIsPlayer = false;
            _pendingSkillFromTouch = false;
        }

        private void MoveHeroTowardsTarget(Vector2 targetLocation, bool force)
        {
            var hero = _scene.Hero;
            if (hero == null)
                return;

            if (!force && (hero.IsMoving || hero.MovementIntent))
                return;

            bool usePathfinding = !hero.IsAttackOrSkillAnimationPlaying();
            hero.MoveTo(targetLocation, sendToServer: true, usePathfinding: usePathfinding);
        }

        private bool UseSkillOnTarget(Core.Client.SkillEntryState skill, MonsterObject target)
        {
            var hero = _scene.Hero;
            if (skill == null || target == null || target.IsSummoned || hero == null)
                return false;

            if (hero.IsDead)
                return false;

            if (!TryBeginSkillCast(skill, hero))
                return false;

            hero.StopMovement();
            hero.FaceTowardsObject(target, immediate: true);

            _logger?.LogInformation("Using targeted skill {SkillId} (Level {Level}) on target {TargetId}",
                skill.SkillId, skill.SkillLevel, target.NetworkId);

            Core.Client.CombatImpactSync.RecordLocalSkillCast(
                skill.SkillId,
                hero.Location,
                target.NetworkId,
                target.Location,
                isAreaSkill: false,
                nowMs: GetNowMs());

            _ = MuGame.Network.GetCharacterService().SendSkillRequestAsync(
                skill.SkillId,
                target.NetworkId);
            StartLocalCastAnimation(skill.SkillId, hero);
            SpawnLocalSkillVisual(skill.SkillId, hero, target.NetworkId, target.WorldPosition.Translation);

            return true;
        }

        /// <summary>
        /// Casts a skill activated by the Classic touch hotbar using its declared usage type.
        /// Target skills use the nearest monster, area skills use that monster's position,
        /// and self skills target the player's own character.
        /// </summary>
        /// <summary>
        /// Smart touch skill execution supporting PvP player lock, open-world PK mode,
        /// auto-chase into skill range, and joystick-directional Wizard Teleport.
        /// </summary>
        internal bool CastSkillFromTouch(
            Core.Client.SkillEntryState skill,
            Vector2 worldMoveDirection,
            bool justPressed,
            Vector2? explicitAimWorldDirection = null)
        {
            var hero = _scene.Hero;
            if (skill == null || hero == null || hero.IsDead || _scene.World is not WalkableWorldControl walkableWorld)
                return false;

            Vector2 effectiveMoveDir = explicitAimWorldDirection is { } aim && aim.LengthSquared() > 0.01f
                ? Vector2.Normalize(aim)
                : worldMoveDirection;

            if (IsDarkRavenCommandSkill(skill.SkillId))
            {
                TryUseDarkRavenCommand(skill.SkillId, hero, justPressed);
                return true;
            }

            if (skill.SkillId == NovaSkillId)
            {
                TryStartNovaCharge(skill, hero, walkableWorld, justPressed);
                return true;
            }

            var terrainFlags = walkableWorld.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y);
            if (terrainFlags.HasFlag(TWFlags.SafeZone))
            {
                NotifySummonBlockedInSafeZone(skill.SkillId);
                return false;
            }

            uint allowedRange = GetEffectiveSkillRange(skill.SkillId);

            // Wizard Teleport (SkillId 6): blink in aimed direction (or joystick / hero facing direction)
            if (skill.SkillId == TeleportSkillId)
            {
                if (!justPressed)
                    return false;

                Vector2 dir = effectiveMoveDir;
                if (dir.LengthSquared() < 0.001f)
                {
                    float az = hero.Angle.Z;
                    dir = new Vector2(MathF.Sin(az), -MathF.Cos(az));
                }
                if (dir.LengthSquared() < 0.001f)
                    dir = new Vector2(1f, 0f);
                else
                    dir.Normalize();

                int maxStep = (int)Math.Clamp(allowedRange > 0 ? allowedRange : 6u, 2u, 6u);
                for (int step = maxStep; step >= 2; step--)
                {
                    int tx = (int)MathF.Round(hero.Location.X + dir.X * step);
                    int ty = (int)MathF.Round(hero.Location.Y + dir.Y * step);
                    if (tx < 0 || ty < 0 || tx >= Constants.TERRAIN_SIZE || ty >= Constants.TERRAIN_SIZE)
                        continue;
                    var destTile = new Vector2(tx, ty);
                    if (!walkableWorld.IsWalkable(destTile))
                        continue;
                    var destFlags = walkableWorld.Terrain.RequestTerrainFlag(tx, ty);
                    if (destFlags.HasFlag(TWFlags.SafeZone))
                        continue;
                    if (IsInSkillRange(destTile, allowedRange > 0 ? allowedRange : 6u))
                        return UseAreaSkill(skill, 0, destTile);
                }
                return false;
            }

            if (SkillDatabase.IsSelfSkill(skill.SkillId) || skill.SkillId == SoulBarrierSkillId ||
                IsElfSupportSkill(skill.SkillId))
            {
                return UseSelfSkill(skill, hero);
            }

            // Caster-centered AoE skills (Evil Spirit, Hellfire, Inferno, Twisting Slash, etc.) fire immediately!
            if (IsAreaSkill(skill.SkillId) && IsCasterCenteredAreaSkill(skill.SkillId))
            {
                WalkerObject nearTarget = ResolvePrimaryCombatTarget(10f);
                return UseAreaSkill(skill, nearTarget?.NetworkId ?? 0);
            }

            // Honor of Kings style right-thumb directional wheel aiming:
            if (explicitAimWorldDirection is { } aimVec && aimVec.LengthSquared() > 0.01f)
            {
                Vector2 aimDir = Vector2.Normalize(aimVec);
                WalkerObject coneTarget = ResolveDirectionalCombatTarget(aimDir, Math.Max(allowedRange + 3u, 9u), minCos: 0.42f);
                if (IsAreaSkill(skill.SkillId))
                {
                    if (coneTarget != null && IsInSkillRange(coneTarget.Location, allowedRange))
                        return UseAreaSkill(skill, coneTarget.NetworkId, coneTarget.Location);

                    int castDist = (int)Math.Clamp(allowedRange > 0 ? allowedRange : 5u, 2u, 7u);
                    for (int step = castDist; step >= 1; step--)
                    {
                        int tx = Math.Clamp((int)MathF.Round(hero.Location.X + aimDir.X * step), 0, Constants.TERRAIN_SIZE - 1);
                        int ty = Math.Clamp((int)MathF.Round(hero.Location.Y + aimDir.Y * step), 0, Constants.TERRAIN_SIZE - 1);
                        var aimTile = new Vector2(tx, ty);
                        if (!walkableWorld.Terrain.RequestTerrainFlag(tx, ty).HasFlag(TWFlags.NoGround))
                            return UseAreaSkill(skill, coneTarget?.NetworkId ?? 0, aimTile);
                    }
                }
                else if (coneTarget != null)
                {
                    if (coneTarget is PlayerObject aimedPlayer)
                    {
                        if (IsInSkillRange(aimedPlayer.Location, allowedRange))
                            return UseSkillOnPlayerTarget(skill, aimedPlayer);
                        QueueSkillCast(skill, aimedPlayer, allowedRange, isAreaSkill: false, fromTouch: true);
                        return true;
                    }
                    if (coneTarget is MonsterObject aimedMonster)
                    {
                        if (IsInSkillRange(aimedMonster.Location, allowedRange))
                            return UseSkillOnTarget(skill, aimedMonster);
                        QueueSkillCast(skill, aimedMonster, allowedRange, isAreaSkill: false, fromTouch: true);
                        return true;
                    }
                }
            }

            WalkerObject target = ResolvePrimaryCombatTarget(13f);
            if (target == null)
            {
                if (IsAreaSkill(skill.SkillId) && !RequiresAreaTarget(skill.SkillId) && skill.SkillId != 76)
                    return UseAreaSkill(skill, 0, hero.Location);
                return false;
            }

            if (IsAreaSkill(skill.SkillId))
            {
                if (IsInSkillRange(target.Location, allowedRange))
                    return UseAreaSkill(skill, target.NetworkId, target.Location);
                QueueSkillCast(skill, target, allowedRange, isAreaSkill: true, fromTouch: true);
                return true;
            }

            if (target is PlayerObject targetPlayer)
            {
                if (IsInSkillRange(targetPlayer.Location, allowedRange))
                    return UseSkillOnPlayerTarget(skill, targetPlayer);
                QueueSkillCast(skill, targetPlayer, allowedRange, isAreaSkill: false, fromTouch: true);
                return true;
            }

            if (target is MonsterObject targetMonster)
            {
                if (IsInSkillRange(targetMonster.Location, allowedRange))
                    return UseSkillOnTarget(skill, targetMonster);
                QueueSkillCast(skill, targetMonster, allowedRange, isAreaSkill: false, fromTouch: true);
                return true;
            }

            return false;
        }

        private WalkerObject ResolvePrimaryCombatTarget(float maxTiles)
        {
            var state = MuGame.Network?.GetCharacterState();
            bool preferPlayer = _scene.IsPkModeEnabled ||
                                _scene.LockedPvpTargetId != 0 ||
                                state?.IsDuelActive == true;
            if (preferPlayer)
            {
                PlayerObject pvpTarget = _scene.GetLockedOrNearestPvpTarget(maxTiles);
                if (pvpTarget != null && _scene.CanAttackPlayer(pvpTarget))
                    return pvpTarget;
            }

            var world = _scene.World;
            var hero = _scene.Hero;
            if (world?.Monsters == null || hero == null)
                return null;

            MonsterObject nearest = null;
            float best = maxTiles * maxTiles;
            var hloc = hero.Location;
            var monsters = world.Monsters;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m == null || !m.Interactive || m.IsDead || m.IsSummoned || m.World != world)
                    continue;
                float d = Vector2.DistanceSquared(hloc, m.Location);
                if (d < best)
                {
                    best = d;
                    nearest = m;
                }
            }
            return nearest;
        }

        private WalkerObject ResolveDirectionalCombatTarget(Vector2 aimWorldDir, float maxTiles, float minCos)
        {
            var world = _scene.World;
            var hero = _scene.Hero;
            if (world == null || hero == null || aimWorldDir.LengthSquared() < 0.001f)
                return null;

            Vector2 dir = Vector2.Normalize(aimWorldDir);
            Vector2 hloc = hero.Location;
            float maxDistSq = maxTiles * maxTiles;

            var state = MuGame.Network?.GetCharacterState();
            bool preferPlayer = _scene.IsPkModeEnabled ||
                                _scene.LockedPvpTargetId != 0 ||
                                state?.IsDuelActive == true;

            if (preferPlayer && world.Players != null)
            {
                PlayerObject bestPlayer = null;
                float bestPlayerScore = float.MaxValue;
                var players = world.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    var p = players[i];
                    if (p == null || p == hero || p.IsDead || p.World != world || !_scene.CanAttackPlayer(p))
                        continue;

                    Vector2 delta = p.Location - hloc;
                    float dSq = delta.LengthSquared();
                    if (dSq < 0.01f || dSq > maxDistSq)
                        continue;

                    float dist = MathF.Sqrt(dSq);
                    float cos = Vector2.Dot(delta / dist, dir);
                    if (cos < minCos)
                        continue;

                    float score = dist / MathF.Max(0.25f, cos * cos);
                    if (score < bestPlayerScore)
                    {
                        bestPlayerScore = score;
                        bestPlayer = p;
                    }
                }

                if (bestPlayer != null)
                    return bestPlayer;
            }

            if (world.Monsters == null)
                return null;

            MonsterObject bestMonster = null;
            float bestScore = float.MaxValue;
            var monsters = world.Monsters;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m == null || !m.Interactive || m.IsDead || m.IsSummoned || m.World != world)
                    continue;

                Vector2 delta = m.Location - hloc;
                float dSq = delta.LengthSquared();
                if (dSq < 0.01f || dSq > maxDistSq)
                    continue;

                float dist = MathF.Sqrt(dSq);
                float cos = Vector2.Dot(delta / dist, dir);
                if (cos < minCos)
                    continue;

                float score = dist / MathF.Max(0.25f, cos * cos);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestMonster = m;
                }
            }

            return bestMonster;
        }

        private int _manualPartySupportRoundRobin;

        internal bool CastSkillFromHotbar(Core.Client.SkillEntryState skill, MonsterObject target, bool selfOnly = false)
        {
            var hero = _scene.Hero;
            if (skill == null || hero == null || hero.IsDead)
                return false;

            if ((skill.SkillId == 76 || RequiresAreaTarget(skill.SkillId)) && target == null)
                return false;

            if (!selfOnly && (IsElfSupportSkill(skill.SkillId) || skill.SkillId == SoulBarrierSkillId))
            {
                var partyTarget = FindManualPartySupportTarget(skill.SkillId, hero);
                if (partyTarget != null)
                    return UseSkillOnPlayerTarget(skill, partyTarget);
            }

            if (SkillDatabase.IsSelfSkill(skill.SkillId) || skill.SkillId == SoulBarrierSkillId ||
                IsElfSupportSkill(skill.SkillId))
                return UseSelfSkill(skill, hero);

            if (SkillDatabase.IsAreaSkill(skill.SkillId))
            {
                Vector2 targetLocation = target?.Location ?? hero.Location;
                ushort targetId = target?.NetworkId ?? (ushort)0;
                return UseAreaSkill(skill, targetId, targetLocation);
            }

            return target != null && UseSkillOnTarget(skill, target);
        }

        internal bool CastSupportSkillOnPlayer(Core.Client.SkillEntryState skill, ushort targetId, Vector2 targetLocation)
        {
            var hero = _scene.Hero;
            if (skill == null || hero == null || hero.IsDead || targetId == 0)
                return false;

            if (_scene.World is WalkableWorldControl walkable &&
                walkable.FindPlayerById(targetId) is PlayerObject liveTarget &&
                liveTarget != hero && !liveTarget.IsDead)
            {
                return UseSkillOnPlayerTarget(skill, liveTarget);
            }

            if (!TryBeginSkillCast(skill, hero))
                return false;

            hero.StopMovement();
            Core.Client.CombatImpactSync.NoteLocalDispatch(GetNowMs());
            _ = MuGame.Network.GetCharacterService().SendSkillRequestAsync(skill.SkillId, targetId);
            StartLocalCastAnimation(skill.SkillId, hero);
            var worldPos = new Vector3(
                (targetLocation.X + 0.5f) * Constants.TERRAIN_SCALE,
                (targetLocation.Y + 0.5f) * Constants.TERRAIN_SCALE,
                hero.WorldPosition.Translation.Z);
            SpawnLocalSkillVisual(skill.SkillId, hero, targetId, worldPos);
            return true;
        }

        private PlayerObject FindManualPartySupportTarget(ushort skillId, PlayerObject hero)
        {
            var partyMgr = MuGame.Network?.GetPartyManager();
            var world = _scene.World;
            if (partyMgr == null || !partyMgr.IsPartyActive() || world == null)
                return null;

            var candidates = new List<PlayerObject>(4);
            var objs = world.Objects;
            for (int i = 0; i < objs.Count; i++)
            {
                if (objs[i] is not PlayerObject po || po.IsMainWalker || po.IsDead || po.Hidden)
                    continue;
                if (!partyMgr.IsMember(po.NetworkId, po.Name))
                    continue;
                if (Vector2.Distance(hero.Location, po.Location) > 7.5f)
                    continue;
                candidates.Add(po);
            }

            if (candidates.Count == 0)
                return null;

            // Heal (#26): if a nearby teammate is injured (< 90% HP) and lower than hero, heal them first.
            if (skillId == 26)
            {
                var charState = MuGame.Network?.GetCharacterState();
                float heroPct = charState is { MaximumHealth: > 0 }
                    ? (float)charState.CurrentHealth / charState.MaximumHealth
                    : 1f;
                PlayerObject lowest = null;
                float lowestPct = MathF.Min(0.90f, heroPct);
                foreach (var po in candidates)
                {
                    foreach (var m in partyMgr.GetPartyMembers())
                    {
                        if (m == null || m.MaximumHealth == 0) continue;
                        bool match = (m.Id != 0 && (ushort)(m.Id & 0x7FFF) == (ushort)(po.NetworkId & 0x7FFF)) ||
                                     (!string.IsNullOrEmpty(m.Name) && string.Equals(m.Name, po.Name, StringComparison.OrdinalIgnoreCase));
                        if (!match) continue;
                        if (m.HealthPercentage < lowestPct)
                        {
                            lowestPct = m.HealthPercentage;
                            lowest = po;
                        }
                        break;
                    }
                }
                return lowest;
            }

            // Buffs (#27 Defense / #28 Damage / #16 Soul Barrier): cycle self -> teammate1 -> teammate2 ...
            // (0 = self, 1..N = teammates) so repeated taps on mobile buff both self and every nearby teammate.
            int slot = _manualPartySupportRoundRobin++ % (candidates.Count + 1);
            return slot == 0 ? null : candidates[slot - 1];
        }

        private static bool IsElfSummonSkill(ushort skillId) =>
            skillId is 30 or 31 or 32 or 33 or 34 or 35 or 36 or 432;

        private void NotifySummonBlockedInSafeZone(ushort skillId)
        {
            if (!IsElfSummonSkill(skillId))
                return;

            NotifySummonRequirement("安全区内无法召唤怪物，请走出安全区后再使用。");
        }

        private void NotifySummonRequirement(string message)
        {
            double nowMs = GetNowMs();
            if (nowMs - _lastSummonSafeZoneNoticeMs >= 2000d)
            {
                _lastSummonSafeZoneNoticeMs = nowMs;
                _scene.ChatLog?.AddMessage("System", message, Models.MessageType.System);
            }
        }

        private bool UseSelfSkill(Core.Client.SkillEntryState skill, PlayerObject hero)
        {
            if (skill == null || hero == null || hero.IsDead)
                return false;

            if (IsElfSummonSkill(skill.SkillId) &&
                _scene.World is WalkableWorldControl walkable &&
                walkable.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y).HasFlag(TWFlags.SafeZone))
            {
                NotifySummonBlockedInSafeZone(skill.SkillId);
                return false;
            }

            if (!TryBeginSkillCast(skill, hero))
                return false;

            ushort targetId = hero.NetworkId;
            if (targetId == 0)
                targetId = MuGame.Network?.GetCharacterState()?.Id ?? (ushort)0;

            _logger?.LogInformation("Using self skill {SkillId} (Level {Level}) on player {TargetId}",
                skill.SkillId, skill.SkillLevel, targetId);

            Core.Client.CombatImpactSync.NoteLocalDispatch(GetNowMs());
            _ = MuGame.Network.GetCharacterService().SendSkillRequestAsync(skill.SkillId, targetId);
            if (IsElfSummonSkill(skill.SkillId))
            {
                string sName = SkillDatabase.GetSkillName(skill.SkillId) ?? $"Skill#{skill.SkillId}";
                NotifySummonRequirement($"已发送召唤请求：{sName} (ID:{skill.SkillId}, 目标:{targetId})");
            }
            StartLocalCastAnimation(skill.SkillId, hero);
            SpawnLocalSkillVisual(skill.SkillId, hero, targetId, hero.WorldPosition.Translation);
            return true;
        }

        private bool UseSkillOnPlayerTarget(Core.Client.SkillEntryState skill, PlayerObject target)
        {
            var hero = _scene.Hero;
            if (skill == null || target == null || hero == null)
                return false;

            if (hero.IsDead || target.IsDead)
                return false;

            if (!CanUseSkillOnPlayer(skill.SkillId, target))
                return false;

            if (!TryBeginSkillCast(skill, hero))
                return false;

            hero.StopMovement();
            hero.FaceTowardsObject(target, immediate: true);

            _logger?.LogInformation("Using targeted skill {SkillId} (Level {Level}) on player {TargetId}",
                skill.SkillId, skill.SkillLevel, target.NetworkId);

            Core.Client.CombatImpactSync.NoteLocalDispatch(GetNowMs());
            _ = MuGame.Network.GetCharacterService().SendSkillRequestAsync(
                skill.SkillId,
                target.NetworkId);
            StartLocalCastAnimation(skill.SkillId, hero);
            SpawnLocalSkillVisual(skill.SkillId, hero, target.NetworkId, target.WorldPosition.Translation);

            return true;
        }

        private static bool IsPartyMember(PlayerObject target) =>
            MuGame.Network?.GetPartyManager()?.IsMember(target.NetworkId, target.Name) == true;

        // AT_SKILL_HEALING / DEFENSE / ATTACK / RECOVER.
        private static bool IsElfSupportSkill(ushort skillId) => skillId is 26 or 27 or 28 or 234;

        private bool CanUseSkillOnPlayer(ushort skillId, PlayerObject target) =>
            skillId is InvisibilitySkillId or CancelInvisibilitySkillId or AbolishMagicSkillId ||
            IsElfSupportSkill(skillId) ||
            (skillId == SoulBarrierSkillId ? IsPartyMember(target) : _scene.CanAttackPlayer(target));

        private bool UseAreaSkill(Core.Client.SkillEntryState skill, ushort extraTargetId = 0, Vector2? targetLocationOverride = null)
        {
            var hero = _scene.Hero;
            if (skill == null || hero == null)
                return false;

            if (RequiresAreaTarget(skill.SkillId) && extraTargetId == 0)
                return false;

            if (hero.IsDead)
                return false;

            Vector2 targetTile = hero.Location;
            if (!IsCasterCenteredAreaSkill(skill.SkillId))
            {
                if (targetLocationOverride.HasValue)
                {
                    targetTile = targetLocationOverride.Value;
                }
                else if (_scene.World is WalkableWorldControl world)
                {
                    if (extraTargetId != 0 && world.TryGetWalkerById(extraTargetId, out var target))
                        targetTile = target.Location;
                    else
                        targetTile = new Vector2(world.MouseTileX, world.MouseTileY);
                }
            }

            byte targetX = (byte)Math.Clamp((int)targetTile.X, 0, Constants.TERRAIN_SIZE - 1);
            byte targetY = (byte)Math.Clamp((int)targetTile.Y, 0, Constants.TERRAIN_SIZE - 1);
            byte requestTargetX = targetX;
            byte requestTargetY = targetY;

            if (skill.SkillId == TeleportSkillId)
            {
                if (_scene.World is WorldControl worldForTeleport &&
                    !worldForTeleport.IsWalkable(new Vector2(targetX, targetY)))
                {
                    _logger?.LogDebug("Teleport target ({X},{Y}) is not walkable.", targetX, targetY);
                    return false;
                }
            }

            if (!TryBeginSkillCast(skill, hero))
                return false;

            WalkerObject resolvedTarget = null;
            if (extraTargetId != 0 && _scene.World is WalkableWorldControl faceWorld &&
                faceWorld.TryGetWalkerById(extraTargetId, out var faceTarget))
            {
                resolvedTarget = faceTarget;
            }

            hero.StopMovement();
            if (resolvedTarget != null)
                hero.FaceTowardsObject(resolvedTarget, immediate: true);
            else
                hero.FaceTowards(new Vector2(targetX, targetY), immediate: true);

            var characterState = MuGame.Network?.GetCharacterState();

            if (UsesCasterTileForAreaRequest(skill.SkillId))
            {
                if (skill.SkillId is 41 or 330 or 332 or 481)
                    hero.StopMovement();
                requestTargetX = (byte)Math.Clamp((int)hero.Location.X, 0, Constants.TERRAIN_SIZE - 1);
                requestTargetY = (byte)Math.Clamp((int)hero.Location.Y, 0, Constants.TERRAIN_SIZE - 1);
            }

            if (skill.SkillId == TeleportSkillId)
            {
                _logger?.LogInformation("Using teleport skill {SkillId} (Level {Level}) to position ({X},{Y})",
                    skill.SkillId, skill.SkillLevel, targetX, targetY);

                characterState?.BeginTeleport();

                hero.StopMovement();
                // AT_SKILL_TELEPORT start flash; the arrival flash is spawned on MapChanged.
                TeleportSparkEffect.Spawn(_scene.World, hero.WorldPosition.Translation, hero);
                hero.Hidden = true; // Hide hero until server responds

                _ = MuGame.Network.GetCharacterService().SendEnterGateRequestAsync(0, targetX, targetY);
                return true;
            }

            byte animationCounter = NextAreaSkillAnimationCounter();
            if (characterState != null)
            {
                characterState.LastAreaSkillId = skill.SkillId;
                characterState.LastAreaSkillTargetX = requestTargetX;
                characterState.LastAreaSkillTargetY = requestTargetY;
                characterState.LastAreaSkillTargetId = extraTargetId;
                characterState.LastAreaSkillAnimationCounter = animationCounter;
                characterState.LastAreaSkillSentAtMs = GetNowMs();
            }

            if (extraTargetId != 0)
            {
                _logger?.LogInformation("Using skill {SkillId} (Level {Level}) at position ({X},{Y}) with target {TargetId}",
                    skill.SkillId, skill.SkillLevel, requestTargetX, requestTargetY, extraTargetId);
            }
            else
            {
                _logger?.LogInformation("Using area skill {SkillId} (Level {Level}) at position ({X},{Y})",
                    skill.SkillId, skill.SkillLevel, requestTargetX, requestTargetY);
            }

            // Match OpenMU's FrustumBasedTargetFilter angle convention (integer tile delta -> 0..255)
            // so directional Dark Lord skills (Fire Scream 78, Electric Spike 65, Chaotic Diseier 238)
            // never miss due to sub-tile WorldPosition lag or (byte)256 wrap-around.
            Vector2 aimTile = resolvedTarget != null ? resolvedTarget.Location : new Vector2(targetX, targetY);
            float aimDx = aimTile.X - hero.Location.X;
            float aimDy = aimTile.Y - hero.Location.Y;
            byte rotation;
            if (MathF.Abs(aimDx) > 0.001f || MathF.Abs(aimDy) > 0.001f)
            {
                float aimDeg = AngleUtils.CreateAngleDegrees(0f, 0f, aimDx, aimDy);
                rotation = (byte)Math.Clamp((int)MathF.Round(aimDeg / 360f * 255f), 0, 255);
            }
            else
            {
                float angleZ = MathHelper.WrapAngle(hero.Angle.Z);
                if (angleZ < 0f)
                {
                    angleZ += MathHelper.TwoPi;
                }
                rotation = (byte)Math.Clamp((int)MathF.Round(angleZ / MathHelper.TwoPi * 255f), 0, 255);
            }

            Core.Client.CombatImpactSync.RecordLocalSkillCast(
                skill.SkillId,
                hero.Location,
                extraTargetId,
                aimTile,
                isAreaSkill: true,
                nowMs: GetNowMs());

            _ = MuGame.Network.GetCharacterService().SendAreaSkillRequestAsync(
                skill.SkillId,
                requestTargetX,
                requestTargetY,
                rotation,
                extraTargetId: extraTargetId,
                animationCounter: animationCounter);
            StartLocalCastAnimation(skill.SkillId, hero);
            if (_scene.World is WalkableWorldControl areaWorld)
            {
                Vector3 areaPoint;
                if (resolvedTarget != null)
                {
                    areaPoint = resolvedTarget.WorldPosition.Translation;
                }
                else
                {
                    float worldX = (targetX + 0.5f) * Constants.TERRAIN_SCALE;
                    float worldY = (targetY + 0.5f) * Constants.TERRAIN_SCALE;
                    areaPoint = new Vector3(worldX, worldY, areaWorld.Terrain.RequestTerrainHeight(worldX, worldY));
                }
                SpawnLocalSkillVisual(skill.SkillId, hero, extraTargetId, areaPoint);
            }

            return true;
        }

        /// <summary>
        /// SourceMain5.2 plays the hero's cast action when the request is sent (UseSkillWizard: SendRequestMagic +
        /// SetPlayerMagic, ZzzInterface.cpp:2385); ReceiveMagic only restarts AttackTime for the hero
        /// (WSclient.cpp:3930), so the release gate runs on an animation that is already playing.
        /// </summary>
        private static void StartLocalCastAnimation(ushort skillId, PlayerObject hero)
        {
            if (skillId is NovaSkillId or NovaStartSkillId or TeleportSkillId)
                return;

            int animationId = ArrowProjectileSpawner.IsArrowSkill(skillId)
                ? (int)hero.GetArrowSkillAnimation(skillId)
                : hero.GetPacketSkillAnimation(skillId);
            animationId = hero.ApplySlashSwordCount(skillId, animationId);
            if (animationId <= 0)
            {
                animationId = (int)hero.GetSkillAction(skillId, isInSafeZone: false);
            }

            if (animationId > 0)
            {
                hero.BeginLocalCast(skillId, animationId);

                // Delay server hit/death visuals until the cast animation actually releases the strike/spell,
                // instead of showing damage the instant the server echo arrives (~1 RTT after the key press).
                float releaseFraction = Core.Client.CombatImpactSync.IsMeleeSkillId(skillId) ? 0.42f : 0.28f;
                double windupMs = hero.GetActionImpactDelayMs(animationId, releaseFraction);
                Core.Client.CombatImpactSync.ApplyLocalCastWindup(windupMs);
            }
        }

        /// <summary>
        /// MoveCharacter releases the hero's skill from its own Skill / AttackTime state set at request time, so the
        /// visual starts with the local cast and releases at AttackStage's trigger keyframe; the server echo then skips
        /// it (PlayerObject.ConsumeLocalSkillVisual).
        /// </summary>
        private void SpawnLocalSkillVisual(ushort skillId, PlayerObject hero, ushort targetId, Vector3 targetPosition)
        {
            if (skillId is NovaSkillId or NovaStartSkillId or TeleportSkillId ||
                _scene.World is not WalkableWorldControl world)
                return;

            var context = new Objects.Effects.Skills.SkillEffectContext
            {
                Caster = hero,
                TargetId = targetId,
                SkillId = skillId,
                TargetPosition = targetPosition,
                World = world
            };
            if (!Objects.Effects.Skills.SkillVisualEffectRegistry.SpawnInWorld(skillId, context, world, out WorldObject? effect) ||
                effect == null)
                return;

            hero.NoteLocalSkillVisual(skillId);

            if (effect is Objects.Effects.Joints.SourceSkillEffectBase sourceEffect && sourceEffect.TriggerFrame > 0f)
            {
                double exactWindupMs = hero.GetActionFrameDelayMs(
                    (int)hero.CurrentAction,
                    sourceEffect.TriggerFrame,
                    sourceEffect.TriggerTimeoutSeconds);
                Core.Client.CombatImpactSync.ApplyLocalCastWindup(exactWindupMs);
            }
        }

        private static uint GetEffectiveSkillRange(ushort skillId)
        {
            // Override skills whose Skill.bmd Distance is 0 (infinite!) or stores diameter instead of radius,
            // so manual casts & touch auto-chase match OpenMU's actual server hit radius.
            return skillId switch
            {
                62 or 512 or 516 => 5u, // Dark Horse Earthshake (BMD stores diameter 10; OpenMU radius is 5)
                10 or 388 => 3u,        // Hellfire (BMD Distance=0; OpenMU AoE radius ~3)
                14 or 381 or 486 => 4u, // Inferno (BMD Distance=0; OpenMU AoE radius ~4)
                20 or 21 or 22 or 23 or 41 or 43 or 55 or 260 or 261 or 330 or 332 or 481 or 490 => 2u, // Melee weapon/spin skills
                19 or 42 or 47 or 49 or 236 or 331 or 333 => 3u, // Short-range cleave / slam / flame strike
                _ => SkillDatabase.GetSkillRange(skillId)
            };
        }

        private MonsterObject FindNearCursorMonster(WalkableWorldControl walkable, float maxCursorTileRadius, uint allowedRange)
        {
            var hero = _scene.Hero;
            if (walkable?.Monsters == null || hero == null)
                return null;

            var cursorTile = new Vector2(walkable.MouseTileX, walkable.MouseTileY);
            float maxCursorDistSq = maxCursorTileRadius * maxCursorTileRadius;
            float allowedRangeSq = allowedRange > 0 ? allowedRange * allowedRange : float.MaxValue;

            MonsterObject bestInRange = null;
            float bestInRangeCursorDistSq = maxCursorDistSq;
            MonsterObject bestAny = null;
            float bestAnyCursorDistSq = maxCursorDistSq;

            var monsters = walkable.Monsters;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m == null || m.IsDead || m.IsSummoned || !m.Visible || m.World != walkable)
                    continue;

                float cursorDistSq = Vector2.DistanceSquared(cursorTile, m.Location);
                if (cursorDistSq > maxCursorDistSq)
                    continue;

                if (cursorDistSq < bestAnyCursorDistSq)
                {
                    bestAnyCursorDistSq = cursorDistSq;
                    bestAny = m;
                }

                if (Vector2.DistanceSquared(hero.Location, m.Location) <= allowedRangeSq &&
                    cursorDistSq < bestInRangeCursorDistSq)
                {
                    bestInRangeCursorDistSq = cursorDistSq;
                    bestInRange = m;
                }
            }

            return bestInRange ?? bestAny;
        }

        private static bool IsCasterCenteredAreaSkill(ushort skillId) =>
            skillId is HellFireSkillId or InfernoSkillId or EvilSpiritSkillId
                or 41 or 330 or 332 or 481
                or 62 or 512 or 516
                or 381 or 385 or 388 or 486 or 487;

        // Directional cone/beam area skills that originate at the caster and fire along the facing angle
        // (should fire immediately toward the cursor instead of walking to distant mouse tiles).
        private static bool IsDirectionalAreaSkill(ushort skillId) =>
            skillId is 12 or 24 or 52 or 55 or 56 or 65 or 78 or 235 or 238
                or 414 or 416 or 418 or 482 or 484 or 490 or 518;

        // These skills aim at the selected tile but send the caster's tile in the request
        // (so OpenMU's GetAttackablesInRange(targetAreaCenter, range) covers the entire caster-anchored frustum/ring).
        private static bool UsesCasterTileForAreaRequest(ushort skillId) =>
            skillId is TwisterSkillId or 12 or 24 or 41 or 52 or 55 or 56 or 62 or 65 or 76 or 78
                or 230 or 235 or 236 or 237 or 238
                or 330 or 332 or 414 or 416 or 418 or 456 or 481 or 482 or 490 or 512 or 516 or 518;

        private static bool IsDrainLife(ushort skillId) => skillId is 214 or 458;

        // ZzzInterface.cpp:6373 & OpenMU SkillType=5 (AreaSkillExplicitTarget):
        // Drain Life, Chain Lightning (+Master), Dragon Roar (+Master), and Phoenix Shot send the selected target key with the 0x1E area request.
        private static bool RequiresAreaTarget(ushort skillId) =>
            IsDrainLife(skillId) || skillId is 215 or 455 or 264 or 560 or 270;

        private void QueueAreaSkillCast(Core.Client.SkillEntryState skill, Vector2 targetLocation, uint allowedRange)
        {
            var hero = _scene.Hero;
            if (skill == null || hero == null)
                return;

            _pendingSkill = skill;
            _pendingSkillTargetId = 0;
            _pendingSkillTargetLocation = targetLocation;
            _pendingSkillHasLocation = true;
            _pendingSkillRange = allowedRange;
            _pendingSkillIsArea = true;
            _pendingSkillTargetIsPlayer = false;

            MoveHeroTowardsTarget(targetLocation, force: true);
        }

        private bool TryBeginSkillCast(Core.Client.SkillEntryState skill, PlayerObject hero)
        {
            var characterState = MuGame.Network?.GetCharacterState();
            if (Controls.UI.Game.MuHelper.MuHelperController.IsCastleSiegeOnlySkill(skill.SkillId) &&
                characterState != null && characterState.MapId != 30)
            {
                double nowMs = GetNowMs();
                if (nowMs - _lastSiegeSkillNoticeMs >= 2000d)
                {
                    _lastSiegeSkillNoticeMs = nowMs;
                    _scene.ChatLog?.AddMessage("System", "【攻城战限定】该技能仅可在罗兰峡谷攻城战地图使用。", Models.MessageType.System);
                }

                return false;
            }

            if (skill.SkillId == 47 && !hero.IsRidingMount)
            {
                double nowMs = GetNowMs();
                if (nowMs - _lastSiegeSkillNoticeMs >= 2000d)
                {
                    _lastSiegeSkillNoticeMs = nowMs;
                    _scene.ChatLog?.AddMessage("System", "钻云枪需要在骑乘坐骑（彩云兽/炎狼兽等）时才能释放。", Models.MessageType.System);
                }

                return false;
            }

            ushort effectiveSpeed = characterState != null
                ? Math.Max(characterState.AttackSpeed, characterState.MagicSpeed)
                : (ushort)0;

            if (hero.IsAttackOrSkillBlockingNextAction(effectiveSpeed))
            {
                if (IsElfSummonSkill(skill.SkillId))
                    NotifySummonRequirement("动作中无法召唤，请停下后再点一次。");
                return false;
            }

            if (!TryConsumeSkillDelay(skill.SkillId))
            {
                if (IsElfSummonSkill(skill.SkillId))
                    NotifySummonRequirement("召唤技能冷却中，请稍候再试。");
                return false;
            }

            // Check player resources and stat requirements (mirrors SourceMain CSkillManager + OpenMU server checks)
            ushort effectiveManaCost = 0;
            if (characterState != null)
            {
                effectiveManaCost = Core.Client.SkillManager.GetEffectiveManaCost(characterState, skill);
                ushort agCost = SkillDatabase.GetSkillAGCost(skill.SkillId);

                if (characterState.EffectiveCurrentMana < effectiveManaCost)
                {
                    _logger?.LogDebug("Not enough mana to use skill {SkillId}. Required: {Required}, EffectiveCurrent: {Current} (Raw: {Raw})",
                        skill.SkillId, effectiveManaCost, characterState.EffectiveCurrentMana, characterState.CurrentMana);
                    if (IsElfSummonSkill(skill.SkillId))
                        NotifySummonRequirement($"魔法值不足（需要 {effectiveManaCost} MP），无法召唤宠物。");
                    return false;
                }

                if (characterState.CurrentAbility < agCost)
                {
                    _logger?.LogDebug("Not enough AG to use skill {SkillId}. Required: {Required}, Current: {Current}",
                        skill.SkillId, agCost, characterState.CurrentAbility);
                    if (IsElfSummonSkill(skill.SkillId))
                        NotifySummonRequirement($"AG 值不足（需要 {agCost} AG），无法召唤宠物。");
                    return false;
                }

                // Stat requirement check (SourceMain: DemendConditionCheckSkill)
                var demand = Core.Client.SkillManager.GetUnmetDemand(characterState, skill.SkillId, out int required);
                if (demand != Core.Client.SkillManager.SkillDemand.None)
                {
                    _logger?.LogDebug("Skill {SkillId} demand not met: {Demand} {Required}", skill.SkillId, demand, required);
                    if (IsElfSummonSkill(skill.SkillId))
                        NotifySummonRequirement($"属性/等级条件未满足（需要 {demand} {required}），无法召唤宠物。");
                    return false;
                }
            }

            bool isInSafeZone = false;
            if (_scene.World is WalkableWorldControl walkableWorld)
            {
                var flags = walkableWorld.Terrain.RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y);
                isInSafeZone = flags.HasFlag(TWFlags.SafeZone);
            }

            if (effectiveManaCost > 0)
            {
                characterState?.NoteLocalManaSpend(effectiveManaCost);
            }

            var action = hero.GetSkillAction(skill.SkillId, isInSafeZone);
            hero.PlayAction((ushort)action);
            hero.TriggerVehicleSkillAnimation();
            return true;
        }

        private bool TryConsumeSkillDelay(ushort skillId)
        {
            double now = GetNowMs();
            if (!Core.Client.SkillCooldownTracker.TryConsume(skillId, now))
                return false;

            // Mirror to local tracking for backward compat
            int delayMs = SkillDatabase.GetSkillCooldown(skillId);
            if (delayMs <= 0)
                return true;

            _nextSkillAllowedMs[skillId] = now + delayMs;
            return true;
        }

        private static double GetNowMs()
        {
            var gameTime = MuGame.Instance?.GameTime;
            if (gameTime != null)
                return gameTime.TotalGameTime.TotalMilliseconds;

            return Environment.TickCount64;
        }

        private byte NextAreaSkillAnimationCounter()
        {
            // Mirrors original client behavior: a small rolling serial number is used
            // to tie AreaSkillHit packets to the AreaSkill animation.
            _nextAreaSkillAnimationCounter++;
            if (_nextAreaSkillAnimationCounter > 50)
                _nextAreaSkillAnimationCounter = 1;

            return _nextAreaSkillAnimationCounter;
        }
    }
}

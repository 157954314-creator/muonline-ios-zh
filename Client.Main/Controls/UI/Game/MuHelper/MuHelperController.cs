#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Client.Main.Core.Client;
using Client.Main.Core.Models;
using Client.Main.Core.Utilities;
using Client.Main.Models;
using Client.Main.Objects;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using MUnique.OpenMU.Network.Packets;
using MUnique.OpenMU.Network.Packets.ClientToServer;

namespace Client.Main.Controls.UI.Game.MuHelper
{
    /// <summary>
    /// Modular S6-grade MU Helper (游戏助手) controller with full class-specific support:
    /// - Primary + timed Secondary & Tertiary skill rotation, fallback basic attack
    /// - Dark Knight: 3-skill Combo rotation (Basic -> Secondary -> Tertiary)
    /// - Fairy Elf: Auto Heal skill (self & party) + Party Buff
    /// - Dark Wizard: Party Buff
    /// - Summoner: Auto Drain Life on low HP
    /// - Dark Lord: Dark Raven pet mode (Cease / Auto / Attack with Owner)
    /// - Timed self-buff rotation (up to 3 buff slots), auto HP/MP potions & auto self-repair
    /// - Auto pickup with Zen / Jewels / Excellent / Ancient / Extra keyword filters
    /// - Obstacle skip & max-seconds-away return to origin + 257-byte OpenMU 0xAE sync
    /// </summary>
    public sealed class MuHelperController
    {
        private readonly GameScene _scene;
        private readonly CharacterState _state;

        public MuHelperConfig Config { get; private set; }
        public MuHelperClassFamily ClassFamily => MuHelperConfig.GetClassFamily(_state.Class);
        public bool IsRunning { get; private set; }
        public bool IsStartPending => _startPending;
        public uint LastChargedZen { get; private set; }
        private bool _serverHelperActive;
        private bool _startPending;
        private DateTime _startRequestedAtUtc;
        public Vector2 OriginTile { get; private set; }
        public ushort OriginMapId { get; private set; }
        public string StatusSummary { get; private set; } = "未开启";

        private double _lastTickTime;
        private double _lastHealTime;
        private double _lastManaTime;
        private double _lastAttackTime;
        private double _lastSecondarySkillTime;
        private double _lastTertiarySkillTime;
        private double _lastBuffCycleTime;
        private int _buffCycleIndex;
        private double _lastHealSkillTime;
        private double _lastDrainLifeTime;
        private double _lastPickupTime;
        private double _lastReturnTime;
        private double _lastRepairCheckTime;
        private double _lastAmmoEquipTime;
        private double _lastAmmoWarnTime;
        private double _lastInfinityArrowCastTime;
        private double _awayFromOriginSince;
        private int _comboStep;
        private double _comboLastStepTime;
        private int _appliedDarkRavenMode = -1;
        private readonly Dictionary<ushort, (int Tries, byte X, byte Y, double LastTime)> _pickupAttempts = new();
        private readonly HashSet<ushort> _livePickupIds = new();
        private readonly List<ushort> _stalePickupIds = new();
        private readonly Dictionary<ushort, double> _unreachableUntil = new();
        private readonly Dictionary<(string MemberName, ushort SkillId), double> _partyBuffLastCast = new();
        private ushort _chaseTargetId;
        private float _chaseBestDist = float.MaxValue;
        private double _chaseProgressTime;
        private ushort _pickupChaseRawId;
        private float _pickupChaseBestDist = float.MaxValue;
        private double _pickupChaseProgressTime;

        private static readonly int[] HpPotionPriority = { 3, 2, 1, 0 }; // 大红 > 中红 > 小红 > 苹果
        private static readonly int[] MpPotionPriority = { 6, 5, 4 };    // 大蓝 > 中蓝 > 小蓝

        private string _loadedCharacterName = string.Empty;
        private string _autoResumeAttemptedForCharacter = string.Empty;
        private double _autoResumeReadyElapsed;

        public event EventHandler? StateChanged;

        public MuHelperController(GameScene scene, CharacterState state)
        {
            _scene = scene;
            _state = state;
            Config = new MuHelperConfig();
            LoadConfigForCurrentCharacter();
        }

        private void LoadConfigForCurrentCharacter()
        {
            string currentName = _state.Name ?? string.Empty;
            _loadedCharacterName = currentName;
            _autoResumeAttemptedForCharacter = string.Empty;
            _autoResumeReadyElapsed = 0;
            _partyBuffLastCast.Clear();
            Config = MuHelperConfig.Load(currentName);

            if (_state.PendingMuHelperWireData is { Length: >= 257 } wire)
            {
                string wireOwner = _state.PendingMuHelperWireOwner ?? string.Empty;
                bool ownerMatches = string.IsNullOrEmpty(wireOwner) ||
                                    string.Equals(wireOwner, currentName, StringComparison.OrdinalIgnoreCase);
                if (ownerMatches)
                {
                    Config.ApplyFromWireBytes(wire);
                }
            }
        }

        public void EnsureConfigMatchesCurrentCharacter()
        {
            string currentName = _state.Name ?? string.Empty;
            if (string.Equals(_loadedCharacterName, currentName, StringComparison.OrdinalIgnoreCase))
                return;

            if (IsRunning || _startPending)
                Stop();

            LoadConfigForCurrentCharacter();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ReloadConfig()
        {
            LoadConfigForCurrentCharacter();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        public void SaveConfig(bool syncToServer = true)
        {
            EnsureConfigMatchesCurrentCharacter();
            Config.Save(_state.Name);
            if (syncToServer)
            {
                var svc = MuGame.Network?.GetCharacterService();
                if (svc != null)
                {
                    byte[] payload = Config.ToWireBytes();
                    _ = svc.SendMuHelperSaveDataRequestAsync(payload);
                }
            }
        }

        public void ApplyServerWireData(ReadOnlySpan<byte> wireData, string? wireOwner = null)
        {
            EnsureConfigMatchesCurrentCharacter();

            string currentName = _state.Name ?? string.Empty;
            if (!string.IsNullOrEmpty(wireOwner) &&
                !string.IsNullOrEmpty(currentName) &&
                !string.Equals(wireOwner, currentName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (Config.ApplyFromWireBytes(wireData))
            {
                Config.Save(currentName);
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Toggle()
        {
            if (IsRunning || _startPending) Stop("已手动停止游戏助手。", clearAutoResume: true);
            else Start();
        }

        public void Start()
        {
            EnsureConfigMatchesCurrentCharacter();
            var net = MuGame.Network;
            if (!Client.Main.Diagnostics.StressHarness.Enabled &&
                (net == null || !net.IsConnected || net.CurrentState != Core.Client.ClientConnectionState.InGame))
            {
                if (IsRunning || _startPending) Stop("已与服务器断开连接，游戏助手自动停止。");
                return;
            }

            var hero = _scene.Hero;
            if (hero == null || hero.IsDead)
            {
                Notify("当前状态无法启动游戏助手。");
                return;
            }

            if (IsHeroInSafeZone(hero))
            {
                SetAutoResumeFlag(false);
                Notify("安全区内无法开启游戏助手，请走出安全区后再开启。");
                return;
            }

            if (IsRunning || _startPending)
            {
                return;
            }

            if (Client.Main.Diagnostics.StressHarness.Enabled)
            {
                ActivateHelperRuntime(hero);
                Notify($"游戏助手已开启（{MuHelperConfig.GetClassFamilyDisplayName(ClassFamily)} | 原点：{(int)OriginTile.X}, {(int)OriginTile.Y}，范围：{Config.HuntingRange} 格）。");
                StateChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            // Server-authoritative start: wait for 0xBF/0x51 approval after server Zen deduction.
            _startPending = true;
            _startRequestedAtUtc = DateTime.UtcNow;
            StatusSummary = "校验扣费中...";
            StateChanged?.Invoke(this, EventArgs.Empty);
            SyncServerHelperStartFireAndForget();
        }

        private void ActivateHelperRuntime(WalkerObject hero)
        {
            OriginTile = hero.Location;
            OriginMapId = _state.MapId;
            _pickupAttempts.Clear();
            _unreachableUntil.Clear();
            _chaseTargetId = 0;
            _chaseBestDist = float.MaxValue;
            _awayFromOriginSince = 0;
            _lastBuffCycleTime = -999; // trigger initial buff cast shortly after start
            _buffCycleIndex = 0;
            _lastSecondarySkillTime = -999;
            _lastTertiarySkillTime = -999;
            _lastAmmoWarnTime = 0;
            _lastInfinityArrowCastTime = -999;
            _comboStep = 0;
            _comboLastStepTime = 0;
            _appliedDarkRavenMode = -1;
            LastChargedZen = 0;
            _startPending = false;
            IsRunning = true;
            StatusSummary = "挂机中";
            SetAutoResumeFlag(true);
            ApplyDarkRavenModeIfNeeded();
        }

        public void ClearAutoResumeOnDeath()
        {
            SetAutoResumeFlag(false);
        }

        private void TryAutoResumeOnLogin(GameTime gameTime)
        {
            string currentName = _state.Name ?? string.Empty;
            if (string.IsNullOrWhiteSpace(currentName) ||
                string.Equals(_autoResumeAttemptedForCharacter, currentName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var net = MuGame.Network;
            if (!Client.Main.Diagnostics.StressHarness.Enabled &&
                (net == null || !net.IsConnected || net.CurrentState != Core.Client.ClientConnectionState.InGame))
            {
                _autoResumeReadyElapsed = 0;
                return;
            }

            var hero = _scene.Hero;
            var world = _scene.World;
            if (hero == null || hero.IsDead || world == null || world.Status != Models.GameControlStatus.Ready)
            {
                _autoResumeReadyElapsed = 0;
                return;
            }

            if (IsHeroInSafeZone(hero))
            {
                SetAutoResumeFlag(false);
                _autoResumeAttemptedForCharacter = currentName;
                return;
            }

            _autoResumeReadyElapsed += gameTime.ElapsedGameTime.TotalSeconds;
            if (_autoResumeReadyElapsed < 1.0)
                return;

            _autoResumeAttemptedForCharacter = currentName;
            Start();
        }

        private bool IsHeroInSafeZone(WalkerObject? hero)
        {
            if (hero == null || _scene.World is not WalkableWorldControl world || world.Terrain == null)
                return false;

            return world.Terrain
                .RequestTerrainFlag((int)hero.Location.X, (int)hero.Location.Y)
                .HasFlag(Client.Data.ATT.TWFlags.SafeZone);
        }

        private void SetAutoResumeFlag(bool enabled)
        {
            if (Config.AutoResumeOnLogin == enabled)
                return;

            Config.AutoResumeOnLogin = enabled;
            if (!string.IsNullOrWhiteSpace(_state.Name))
                Config.Save(_state.Name);
        }

        public void Stop(string? reason = null, bool clearAutoResume = false)
        {
            if (clearAutoResume)
                SetAutoResumeFlag(false);

            if (!IsRunning && !_startPending) return;
            _startPending = false;
            IsRunning = false;
            _partyBuffLastCast.Clear();
            StatusSummary = "未开启";
            SyncServerHelperStopFireAndForget();
            if (!string.IsNullOrEmpty(reason))
                Notify(reason);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Ensures the server has the latest MU Helper configuration (0xAE) and active state (0xBF/0x51)
        /// before sending /offlevel so OfflineLevelingChatCommandPlugIn sees IsMuHelperActive == 1.
        /// </summary>
        public async Task SyncForOfflineStartAsync()
        {
            SetAutoResumeFlag(true);
            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return;

            try
            {
                byte[] payload = Config.ToWireBytes();
                await svc.SendMuHelperSaveDataRequestAsync(payload);
                if (!_serverHelperActive)
                {
                    if (await svc.SendMuHelperStatusChangeRequestAsync(pause: false))
                    {
                        _serverHelperActive = true;
                    }
                }
            }
            catch
            {
                // Ignore transient send errors; server will reply with validation feedback if needed.
            }
        }

        internal void OnServerStatusUpdate(bool running)
        {
            _serverHelperActive = running;
            if (running)
            {
                if (_startPending || !IsRunning)
                {
                    var hero = _scene.Hero;
                    if (hero != null && !hero.IsDead && !IsHeroInSafeZone(hero))
                    {
                        ActivateHelperRuntime(hero);
                        Notify($"游戏助手已开启（{MuHelperConfig.GetClassFamilyDisplayName(ClassFamily)} | 原点：{(int)OriginTile.X}, {(int)OriginTile.Y}，范围：{Config.HuntingRange} 格）。");
                        StateChanged?.Invoke(this, EventArgs.Empty);
                    }
                    else
                    {
                        _startPending = false;
                        if (hero != null && IsHeroInSafeZone(hero))
                        {
                            SetAutoResumeFlag(false);
                            Notify("安全区内无法开启游戏助手，请走出安全区后再开启。");
                        }
                        SyncServerHelperStopFireAndForget();
                        StateChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
            else
            {
                bool wasPending = _startPending;
                bool wasRunning = IsRunning;
                _startPending = false;
                IsRunning = false;
                StatusSummary = "未开启";
                if (wasPending)
                {
                    Notify("游戏助手启动失败（请检查金币余额或角色等级）。");
                    StateChanged?.Invoke(this, EventArgs.Empty);
                }
                else if (wasRunning)
                {
                    Notify("游戏助手已停止（服务端终止或金币不足）。");
                    StateChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        internal void OnServerMoneyConsumed(uint money)
        {
            if (money == 0)
            {
                return;
            }

            LastChargedZen = money;
            if (IsRunning)
            {
                StatusSummary = $"挂机中（{money:N0}金币/5分）";
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void SyncServerHelperStartFireAndForget()
        {
            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
            {
                _startPending = false;
                StatusSummary = "未开启";
                Notify("网络未就绪，无法启动游戏助手。");
                StateChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            byte[] payload = Config.ToWireBytes();
            _ = Task.Run(async () =>
            {
                try
                {
                    await svc.SendMuHelperSaveDataRequestAsync(payload);
                    if (!await svc.SendMuHelperStatusChangeRequestAsync(pause: false))
                    {
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            if (_startPending)
                            {
                                _startPending = false;
                                StatusSummary = "未开启";
                                Notify("发送游戏助手开启请求失败，请重试。");
                                StateChanged?.Invoke(this, EventArgs.Empty);
                            }
                        });
                    }
                }
                catch
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        if (_startPending)
                        {
                            _startPending = false;
                            StatusSummary = "未开启";
                            StateChanged?.Invoke(this, EventArgs.Empty);
                        }
                    });
                }
            });
        }

        private void SyncServerHelperStopFireAndForget()
        {
            bool wasActive = _serverHelperActive;
            _serverHelperActive = false;
            if (!wasActive)
                return;

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await svc.SendMuHelperStatusChangeRequestAsync(pause: true);
                }
                catch
                {
                    // Ignore transient send errors.
                }
            });
        }

        public void Update(GameTime gameTime)
        {
            if (_startPending && (DateTime.UtcNow - _startRequestedAtUtc).TotalSeconds > 5.0)
            {
                _startPending = false;
                StatusSummary = "未开启";
                Notify("游戏助手启动超时，请稍后重试。");
                StateChanged?.Invoke(this, EventArgs.Empty);
            }

            var currentHero = _scene.Hero;
            if (currentHero != null && currentHero.IsDead)
            {
                SetAutoResumeFlag(false);
            }
            else if (!IsRunning && !_startPending && Config.AutoResumeOnLogin)
            {
                TryAutoResumeOnLogin(gameTime);
            }

            bool pkEscortOnly = !IsRunning && _scene.IsPkModeEnabled;
            if (!IsRunning && !pkEscortOnly) return;

            var net = MuGame.Network;
            if (!Client.Main.Diagnostics.StressHarness.Enabled &&
                (net == null || !net.IsConnected || net.CurrentState != Core.Client.ClientConnectionState.InGame))
            {
                if (IsRunning) Stop("已与服务器断开连接，游戏助手自动停止。");
                return;
            }

            var hero = _scene.Hero;
            if (hero == null || _scene.World == null)
            {
                if (IsRunning) Stop();
                return;
            }

            if (hero.IsDead)
            {
                if (IsRunning) Stop("角色已阵亡，游戏助手自动停止。", clearAutoResume: true);
                else SetAutoResumeFlag(false);
                return;
            }

            if (IsRunning && IsHeroInSafeZone(hero))
            {
                Stop("已进入安全区，游戏助手自动停止。", clearAutoResume: true);
                return;
            }

            if (IsRunning && _state.MapId != OriginMapId)
            {
                Stop("已切换地图，游戏助手自动停止。");
                return;
            }

            double now = gameTime.TotalGameTime.TotalSeconds;
            if (now - _lastTickTime < 0.18)
                return;
            _lastTickTime = now;

            // 1. Auto Potion (HP / MP) — runs in both normal AFK and PK manual escort mode!
            TryAutoPotions(now);

            // 2.8. Fairy Elf: Auto Heal skill (self & party)
            if (ClassFamily == MuHelperClassFamily.FairyElf && TryElfAutoHeal(now, hero))
                return;

            if (pkEscortOnly)
                return;

            // 2. Auto Repair worn equipment (throttled every 15s)
            if (Config.AutoRepairEnabled && now - _lastRepairCheckTime >= 15.0)
            {
                _lastRepairCheckTime = now;
                TryAutoRepairEquipment();
            }

            // 2.5. Dark Lord: sync Dark Raven attack mode if changed
            ApplyDarkRavenModeIfNeeded();

            // 3. Auto Self-Buffs & Party Buffs (timed rotation)
            if (Config.AutoBuffEnabled && TryAutoBuffs(now))
                return;

            // In PK mode or while manually steering the joystick, yield movement & targeting
            // to the player while keeping Auto-Potion & Self-Buffs active!
            if (_scene.IsPkModeEnabled || _scene.IsJoystickActive)
            {
                StatusSummary = _scene.IsPkModeEnabled ? "PK 护航补给" : "手动走位中";
                return;
            }

            // 4. Auto Pickup — runs BEFORE return-to-origin leash so fresh Zen/loot at the hero's feet
            // is always collected immediately after a kill rather than abandoned on leash timeout.
            if (Config.AutoPickupEnabled && TryAutoPickup(now, hero))
                return;

            // 5. Max-seconds-away leash back to origin
            if (Config.ReturnToOrigin && Config.MaxSecondsAway > 0)
            {
                float distFromOrigin = Vector2.Distance(hero.Location, OriginTile);
                if (distFromOrigin > 2.2f)
                {
                    if (_awayFromOriginSince <= 0) _awayFromOriginSince = now;
                    if (now - _awayFromOriginSince >= Config.MaxSecondsAway)
                    {
                        if (!hero.IsMoving && now - _lastReturnTime >= 1.2)
                        {
                            _lastReturnTime = now;
                            StatusSummary = "超时返回原点";
                            hero.MoveTo(OriginTile, sendToServer: true, usePathfinding: true);
                        }
                        return;
                    }
                }
                else
                {
                    _awayFromOriginSince = 0;
                }
            }

            // 6. Auto Hunt nearest monster in range
            var target = FindNearestMonster(now, hero);
            if (target != null)
            {
                StatusSummary = $"攻击：{target.DisplayName}";
                TryAttackMonster(now, hero, target);
                return;
            }

            // 7. Return to origin when idle
            if (Config.ReturnToOrigin)
            {
                float distToOrigin = Vector2.Distance(hero.Location, OriginTile);
                if (distToOrigin > 1.8f && !hero.IsMoving && now - _lastReturnTime >= 1.2)
                {
                    _lastReturnTime = now;
                    StatusSummary = "返回原点";
                    hero.MoveTo(OriginTile, sendToServer: true, usePathfinding: true);
                    return;
                }
            }

            StatusSummary = "寻敌中...";
        }

        private void TryAutoPotions(double now)
        {
            double healInterval = _scene.IsPkModeEnabled ? 0.45 : 1.0;
            if (Config.AutoHealEnabled && _state.MaximumHealth > 0 && now - _lastHealTime >= healInterval)
            {
                float hpPct = (_state.CurrentHealth * 100f) / _state.MaximumHealth;
                if (hpPct <= Config.AutoHealPercent)
                {
                    if (TryConsumeBestPotion(HpPotionPriority))
                        _lastHealTime = now;
                }
            }

            if (Config.AutoManaEnabled && _state.MaximumMana > 0 && now - _lastManaTime >= 1.0)
            {
                float mpPct = (_state.CurrentMana * 100f) / _state.MaximumMana;
                if (mpPct <= Config.AutoManaPercent)
                {
                    if (TryConsumeBestPotion(MpPotionPriority))
                        _lastManaTime = now;
                }
            }
        }

        private bool TryConsumeBestPotion(int[] idPriority)
        {
            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null) return false;

            var items = _state.GetInventoryItems();
            for (int p = 0; p < idPriority.Length; p++)
            {
                int targetId = idPriority[p];
                foreach (var kv in items)
                {
                    if (kv.Key < 12) continue; // skip equipment slots
                    var def = ItemDatabase.GetItemDefinition(kv.Value);
                    if (def != null && def.Group == 14 && def.Id == targetId)
                    {
                        byte slot = kv.Key;
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await svc.SendConsumeItemRequestAsync(slot);
                                await Task.Delay(250);
                                MuGame.ScheduleOnMainThread(() => _state.RaiseInventoryChanged());
                            }
                            catch { }
                        });
                        return true;
                    }
                }
            }
            return false;
        }

        private void TryAutoRepairEquipment()
        {
            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null || _state.InventoryZen < 500)
                return;

            var items = _state.GetInventoryItems();
            for (byte slot = 0; slot < 12; slot++)
            {
                if (slot == 8) continue; // skip helper/pet slot
                if (!items.TryGetValue(slot, out var data) || data == null || data.Length < 3)
                    continue;

                var def = ItemDatabase.GetItemDefinition(data);
                if (def == null || def.BaseDurability <= 1)
                    continue;
                if (def.Group == 4 && (def.Id == 7 || def.Id == 15))
                    continue; // skip Arrows/Bolts (consumable ammo cannot be repaired)

                var details = ItemDatabase.ParseItemDetails(data);
                int maxDur = Common.ItemUiHelper.CalculateMaxDurability(def, details, isStaff: def.Group == 5);
                if (maxDur <= 1) continue;

                int curDur = ItemDatabase.GetItemDurability(data);
                if (curDur <= maxDur * 0.35f)
                {
                    byte repairSlot = slot;
                    string itemName = def.Name ?? "装备";
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await svc.SendRepairItemRequestAsync(repairSlot, isSelfRepair: true);
                        }
                        catch { }
                    });
                    Notify($"游戏助手：已自动修理 {itemName}。");
                    return; // one slot per check cycle
                }
            }
        }

        private void ApplyDarkRavenModeIfNeeded()
        {
            if (ClassFamily != MuHelperClassFamily.DarkLord || !Config.UseDarkRaven)
                return;

            int desired = Math.Clamp(Config.DarkRavenMode, 0, 2);
            if (_appliedDarkRavenMode == desired)
                return;

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return;

            _appliedDarkRavenMode = desired;
            var mode = (PetCommandMode)desired;
            _ = svc.SendDarkRavenCommandAsync(mode, 0);
        }

        private bool TryElfAutoHeal(double now, Objects.Player.PlayerObject hero)
        {
            if (now - _lastHealSkillTime < 1.5)
                return false;

            bool checkSelf = Config.AutoHealSkillEnabled && _state.MaximumHealth > 0;
            bool checkParty = Config.PartySupportEnabled && Config.PartyAutoHealEnabled;
            if (!checkSelf && !checkParty)
                return false;

            var healSkill = FindLearnedSkill(413) ?? FindLearnedSkill(26); // Master Heal / Heal
            if (healSkill == null || !SkillManager.MeetsDemandConditions(healSkill.SkillId))
                return false;

            var def = SkillDatabase.GetSkillDefinition(healSkill.SkillId);
            if (def != null && (_state.CurrentMana < def.ManaCost || _state.CurrentAbility < def.AbilityGaugeCost))
                return false;

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null)
                return false;

            // 1. Self heal first if below threshold
            if (checkSelf)
            {
                float selfHpPct = (_state.CurrentHealth * 100f) / _state.MaximumHealth;
                if (selfHpPct <= Config.AutoHealSkillPercent)
                {
                    _lastHealSkillTime = now;
                    _ = svc.SendSkillRequestAsync(healSkill.SkillId, _state.Id);
                    StatusSummary = "治疗自身";
                    return true;
                }
            }

            // 2. Party heal: lowest-HP party member on same map within 7.5 tiles
            // Resolve teammate live NetworkId & Location from World/Scope by Name as well as Id so
            // teammates whose 0x42 PartyList arrived with Id=0 or stale coords still receive heals.
            if (checkParty)
            {
                var partyMgr = MuGame.Network?.GetPartyManager();
                if (partyMgr != null)
                {
                    PartyMemberInfo? injured = null;
                    ushort injuredTargetId = 0;
                    Vector2 injuredPos = Vector2.Zero;
                    float lowestPct = Config.PartyHealPercent;
                    foreach (var m in partyMgr.GetPartyMembers())
                    {
                        if (m == null || IsSelfPartyMember(m) || m.MapId != _state.MapId)
                            continue;
                        if (m.MaximumHealth == 0 || m.CurrentHealth == 0)
                            continue;
                        float pct = m.HealthPercentage * 100f;
                        if (pct > lowestPct)
                            continue;
                        if (!TryResolveLivePartyTarget(m, out ushort targetId, out Vector2 pos))
                            continue;
                        float dist = Vector2.Distance(hero.Location, pos);
                        if (dist > 7.5f)
                            continue;
                        lowestPct = pct;
                        injured = m;
                        injuredTargetId = targetId;
                        injuredPos = pos;
                    }

                    if (injured != null && injuredTargetId != 0)
                    {
                        _lastHealSkillTime = now;
                        if (_scene.SkillController?.CastSupportSkillOnPlayer(healSkill, injuredTargetId, injuredPos) != true)
                            _ = svc.SendSkillRequestAsync(healSkill.SkillId, injuredTargetId);
                        StatusSummary = $"治疗队友：{injured.Name}";
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryAutoBuffs(double now)
        {
            if (_scene.SkillController == null)
                return false;

            var hero = _scene.Hero;
            if (hero == null || hero.IsAttackOrSkillAnimationPlaying())
                return false;

            // Always prioritize Elf Greater Defense (27) first, then other configured buffs in slot order.
            var orderedBuffs = new List<ushort>(3);
            ushort[] rawSlots = { Config.BuffSkill0Id, Config.BuffSkill1Id, Config.BuffSkill2Id };
            foreach (ushort id in rawSlots)
            {
                if (id == 27 && !orderedBuffs.Contains(id))
                    orderedBuffs.Add(id);
            }
            foreach (ushort id in rawSlots)
            {
                if (id != 0 && id != 27 && !orderedBuffs.Contains(id))
                    orderedBuffs.Add(id);
            }

            if (orderedBuffs.Count == 0)
            {
                _buffCycleIndex = 0;
                _lastBuffCycleTime = now;
                return false;
            }

            // Fairy Elf automatically supports nearby teammates with slotted party buffs whenever in a party
            // (so support Elves work out of the box without needing hidden nested sub-panel checkboxes).
            // Dark Wizard buffs teammates when PartySupport + PartyBuff are enabled.
            bool canPartyBuff =
                (ClassFamily == MuHelperClassFamily.FairyElf && Config.AutoBuffEnabled)
                || ((ClassFamily == MuHelperClassFamily.FairyElf || ClassFamily == MuHelperClassFamily.DarkWizard)
                    && Config.PartySupportEnabled && Config.PartyBuffEnabled);
            var partyMembers = canPartyBuff ? MuGame.Network?.GetPartyManager()?.GetPartyMembers() : null;
            bool hasTeammates = partyMembers != null && partyMembers.Count > 1;

            // Cast due party buffs one target per cast animation (smooth, animated, faces teammate)
            // even between self-buff cycles so newly joined or newly approached teammates get buffed immediately.
            if (canPartyBuff && hasTeammates && TryCastPendingPartyBuff(now, hero, orderedBuffs, partyMembers!))
                return true;

            // If Infinity Arrow (77/441) is configured and currently NOT active, cast it immediately
            // without waiting for BuffIntervalSec so the Elf never stalls on missing arrows.
            if (_buffCycleIndex == 0 && now - _lastBuffCycleTime < Config.BuffIntervalSec)
            {
                if (!HasInfinityArrowActive(hero) && now - _lastInfinityArrowCastTime >= 2.5)
                {
                    foreach (ushort id in orderedBuffs)
                    {
                        if (!IsInfinityArrowSkill(id))
                            continue;
                        if (TryCastInfinityArrowSkill(now, id))
                            return true;
                    }
                }
                return false;
            }

            bool castedThisStep = false;
            while (_buffCycleIndex < orderedBuffs.Count)
            {
                ushort skillId = orderedBuffs[_buffCycleIndex];
                _buffCycleIndex++;

                // Infinity Arrow lasts 600s; avoid wasting 50 MP + 10 AG recasting it every short cycle
                // when it still has plenty of duration left.
                if (IsInfinityArrowSkill(skillId))
                {
                    if (!NeedsInfinityArrowRefresh(hero) || now - _lastInfinityArrowCastTime < 2.5)
                        continue;
                }

                var skill = FindLearnedSkill(skillId);
                if (skill == null || !SkillManager.MeetsDemandConditions(skill.SkillId))
                    continue;

                var def = SkillDatabase.GetSkillDefinition(skill.SkillId);
                if (def != null && (_state.CurrentMana < def.ManaCost || _state.CurrentAbility < def.AbilityGaugeCost))
                    continue;

                if (_scene.SkillController.CastSkillFromHotbar(skill, target: null, selfOnly: true))
                {
                    castedThisStep = true;
                    if (IsInfinityArrowSkill(skill.SkillId))
                        _lastInfinityArrowCastTime = now;
                    StatusSummary = $"施放增益：{SkillDatabase.GetSkillName(skill.SkillId)}";
                }

                if (castedThisStep)
                    break;
            }

            if (_buffCycleIndex >= orderedBuffs.Count)
            {
                _buffCycleIndex = 0;
                _lastBuffCycleTime = now;
            }

            return castedThisStep;
        }

        private bool IsSelfPartyMember(PartyMemberInfo m)
        {
            if (m == null) return true;
            if (m.Id != 0 && (ushort)(m.Id & 0x7FFF) == (ushort)(_state.Id & 0x7FFF))
                return true;
            if (!string.IsNullOrEmpty(m.Name) && !string.IsNullOrEmpty(_state.Name) &&
                string.Equals(m.Name, _state.Name, StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }

        private bool TryResolveLivePartyTarget(PartyMemberInfo m, out ushort targetId, out Vector2 position)
        {
            targetId = 0;
            position = new Vector2(m.PositionX, m.PositionY);
            ushort memberMaskedId = (ushort)(m.Id & 0x7FFF);

            // 1. Prefer live PlayerObject in the active 3D world (works for offline, transformed, and moving teammates)
            if (_scene.World != null)
            {
                var objs = _scene.World.Objects;
                for (int i = 0; i < objs.Count; i++)
                {
                    if (objs[i] is not Objects.Player.PlayerObject po || po.IsMainWalker || po.IsDead)
                        continue;

                    ushort pid = (ushort)(po.NetworkId & 0x7FFF);
                    if (pid == 0)
                        continue;

                    bool idMatch = memberMaskedId != 0 && pid == memberMaskedId;
                    bool nameMatch = !string.IsNullOrEmpty(m.Name) && !string.IsNullOrEmpty(po.Name) &&
                                     string.Equals(po.Name, m.Name, StringComparison.OrdinalIgnoreCase);
                    if (idMatch || nameMatch)
                    {
                        targetId = pid;
                        position = po.Location;
                        return true;
                    }
                }
            }

            // 2. Fallback to ScopeManager (by Id or Name)
            var scope = MuGame.Network?.GetScopeManager();
            if (scope != null)
            {
                foreach (var obj in scope.GetScopeItems(ScopeObjectType.Player))
                {
                    if (obj is not PlayerScopeObject p)
                        continue;

                    ushort pid = (ushort)(p.Id & 0x7FFF);
                    if (pid == 0 || pid == (ushort)(_state.Id & 0x7FFF))
                        continue;

                    bool idMatch = memberMaskedId != 0 && pid == memberMaskedId;
                    bool nameMatch = !string.IsNullOrEmpty(m.Name) && !string.IsNullOrEmpty(p.Name) &&
                                     string.Equals(p.Name, m.Name, StringComparison.OrdinalIgnoreCase);
                    if (idMatch || nameMatch)
                    {
                        targetId = pid;
                        position = new Vector2(p.PositionX, p.PositionY);
                        return true;
                    }
                }
            }

            // 3. Final fallback to PartyMemberInfo snapshot if ID is known
            if (memberMaskedId != 0 && memberMaskedId != (ushort)(_state.Id & 0x7FFF))
            {
                targetId = memberMaskedId;
                return true;
            }

            return false;
        }

        private bool TryCastPendingPartyBuff(
            double now,
            Objects.Player.PlayerObject hero,
            List<ushort> orderedBuffs,
            IReadOnlyCollection<PartyMemberInfo> partyMembers)
        {
            double refreshInterval = Math.Max(5.0, Config.BuffIntervalSec);

            foreach (ushort skillId in orderedBuffs)
            {
                if (!CanCastBuffOnPartyMember(skillId) || skillId == 26) // Heal (#26) is handled by HP-threshold TryAutoHeal
                    continue;

                var skill = FindLearnedSkill(skillId);
                if (skill == null || !SkillManager.MeetsDemandConditions(skill.SkillId))
                    continue;

                var def = SkillDatabase.GetSkillDefinition(skill.SkillId);
                if (def != null && (_state.CurrentMana < def.ManaCost || _state.CurrentAbility < def.AbilityGaugeCost))
                    continue;

                foreach (var m in partyMembers)
                {
                    if (m == null || IsSelfPartyMember(m) || m.MapId != _state.MapId)
                        continue;

                    if (!TryResolveLivePartyTarget(m, out ushort targetId, out Vector2 pos))
                        continue;

                    if (Vector2.Distance(hero.Location, pos) > 7.5f)
                        continue;

                    string keyName = string.IsNullOrEmpty(m.Name) ? targetId.ToString() : m.Name;
                    var key = (keyName, skill.SkillId);
                    if (_partyBuffLastCast.TryGetValue(key, out double lastCast) && now - lastCast < refreshInterval)
                        continue;

                    if (_scene.SkillController?.CastSupportSkillOnPlayer(skill, targetId, pos) == true)
                    {
                        _partyBuffLastCast[key] = now;
                        StatusSummary = $"队友增益：{SkillDatabase.GetSkillName(skill.SkillId)} → {m.Name}";
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryAutoPickup(double now, Objects.Player.PlayerObject hero)
        {
            if (now - _lastPickupTime < 0.28)
                return false;

            var scopeManager = MuGame.Network?.GetScopeManager();
            var svc = MuGame.Network?.GetCharacterService();
            var network = MuGame.Network;
            if (scopeManager == null || svc == null || network == null)
                return false;

            // Prune attempt counters for drops that left scope (picked up or despawned),
            // keyed by masked Id (0x7FFF) so fresh-drop high bit (0x8000) never mismatches.
            _livePickupIds.Clear();
            ScopeObject? best = null;
            float bestDist = float.MaxValue;

            foreach (var obj in scopeManager.GetScopeItems(ScopeObjectType.Item).Concat(scopeManager.GetScopeItems(ScopeObjectType.Money)))
            {
                ushort maskedId = (ushort)(obj.Id & 0x7FFF);
                _livePickupIds.Add(maskedId);

                if (_pickupAttempts.TryGetValue(maskedId, out var rec))
                {
                    if (rec.X != obj.PositionX || rec.Y != obj.PositionY || (now - rec.LastTime) > 4.5)
                    {
                        // Reused ID at a new tile or cooldown expired — allow pickup again.
                        _pickupAttempts.Remove(maskedId);
                    }
                    else if (rec.Tries >= 3)
                    {
                        continue;
                    }
                }

                if (!ShouldPickup(obj))
                    continue;

                var pos = new Vector2(obj.PositionX, obj.PositionY);
                float distFromHero = Vector2.Distance(pos, hero.Location);

                // Always allow looting items/Zen near the hero (<= 3.6 tiles) even if
                // a monster died past PickupRange from OriginTile.
                if (distFromHero > 3.6f)
                {
                    float distFromAnchor = Vector2.Distance(pos, Config.ReturnToOrigin ? OriginTile : hero.Location);
                    if (distFromAnchor > Config.PickupRange)
                        continue;
                }

                if (distFromHero < bestDist)
                {
                    bestDist = distFromHero;
                    best = obj;
                }
            }

            if (_pickupAttempts.Count > 0)
            {
                _stalePickupIds.Clear();
                foreach (var id in _pickupAttempts.Keys)
                {
                    if (!_livePickupIds.Contains(id))
                        _stalePickupIds.Add(id);
                }
                for (int i = 0; i < _stalePickupIds.Count; i++)
                {
                    _pickupAttempts.Remove(_stalePickupIds[i]);
                }
            }

            if (best == null)
            {
                _pickupChaseRawId = 0;
                return false;
            }

            ushort bestMaskedId = (ushort)(best.Id & 0x7FFF);
            var itemPos = new Vector2(best.PositionX, best.PositionY);
            var walkable = _scene.World as WalkableWorldControl;
            float visualDist = Vector2.Distance(ItemPickupHelper.GetVisualTile(hero), itemPos);
            if (!ItemPickupHelper.HasArrivedAtPickupTile(walkable, hero, itemPos))
            {
                // Track approach progress so an unreachable dropped item (behind a wall/fence)
                // never stalls MU Helper forever and blocks combat.
                bool switchedTarget = _pickupChaseRawId != bestMaskedId;
                if (switchedTarget)
                {
                    _pickupChaseRawId = bestMaskedId;
                    _pickupChaseBestDist = visualDist;
                    _pickupChaseProgressTime = now;
                }
                else if (visualDist < _pickupChaseBestDist - 0.35f)
                {
                    _pickupChaseBestDist = visualDist;
                    _pickupChaseProgressTime = now;
                }
                else if (now - _pickupChaseProgressTime > 3.8)
                {
                    if (Vector2.Distance(hero.Location, itemPos) <= 3.2f)
                    {
                        _lastPickupTime = now;
                        ItemPickupHelper.TrySendPickup(best);
                    }
                    _pickupAttempts[bestMaskedId] = (3, best.PositionX, best.PositionY, now);
                    _pickupChaseRawId = 0;
                    return false;
                }

                Vector2 walkGoal = ItemPickupHelper.ResolveWalkGoal(walkable, hero.Location, itemPos);
                StatusSummary = "前往拾取";
                if ((switchedTarget || !hero.IsMoving) && Vector2.Distance(hero.Location, walkGoal) > 0.1f)
                {
                    MoveTowardCapped(hero, walkGoal, maxTiles: 5);
                }
                return true;
            }

            _pickupChaseRawId = 0;

            _lastPickupTime = now;
            int prevTries = _pickupAttempts.TryGetValue(bestMaskedId, out var prevRec) &&
                            prevRec.X == best.PositionX && prevRec.Y == best.PositionY
                ? prevRec.Tries
                : 0;
            _pickupAttempts[bestMaskedId] = (prevTries + 1, best.PositionX, best.PositionY, now);
            StatusSummary = best is MoneyScopeObject ? "拾取金币" : "拾取物品";
            ItemPickupHelper.TrySendPickup(best);
            return true;
        }

        private bool ShouldPickup(ScopeObject obj)
        {
            if (obj is MoneyScopeObject)
                return Config.PickupZen || Config.PickupAll;

            if (obj is ItemScopeObject itemObj)
            {
                if (Config.PickupAll)
                    return true;

                var data = itemObj.ItemData.ToArray();
                var def = ItemDatabase.GetItemDefinition(data);
                if (def != null && Config.PickupJewels && IsJewel(def.Group, def.Id))
                    return true;

                var details = ItemDatabase.ParseItemDetails(data);
                if (Config.PickupExcellent && details.IsExcellent)
                    return true;
                if (Config.PickupAncient && details.IsAncient)
                    return true;

                if (Config.PickupExtraEnabled && Config.ExtraPickupKeywords.Count > 0)
                {
                    string displayName = ItemDatabase.GetItemName(data) ?? def?.Name ?? string.Empty;
                    if (!string.IsNullOrEmpty(displayName))
                    {
                        for (int i = 0; i < Config.ExtraPickupKeywords.Count; i++)
                        {
                            string kw = Config.ExtraPickupKeywords[i];
                            if (!string.IsNullOrWhiteSpace(kw) &&
                                displayName.Contains(kw.Trim(), StringComparison.OrdinalIgnoreCase))
                            {
                                return true;
                            }
                        }
                    }
                }
            }

            return false;
        }

        private static bool IsJewel(int group, int id)
        {
            // Chaos (12/15), Bless (14/13), Soul (14/14), Life (14/16), Creation (14/22), Guardian (14/31), Harmony (14/41-44)
            if (group == 12 && id == 15) return true;
            if (group == 14 && (id == 13 || id == 14 || id == 16 || id == 22 || id == 31 || id == 41 || id == 42 || id == 43 || id == 44))
                return true;
            return false;
        }

        private MonsterObject? FindNearestMonster(double now, Objects.Player.PlayerObject hero)
        {
            var world = _scene.World;
            if (world == null) return null;

            Vector2 anchor = Config.ReturnToOrigin ? OriginTile : hero.Location;
            MonsterObject? best = null;
            float bestDist = float.MaxValue;

            var objects = world.Objects.GetSnapshot();
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is not MonsterObject mob)
                    continue;
                if (!mob.Interactive || mob.IsDead || mob.Hidden || mob.IsSummoned || mob.IsTransformedPlayer)
                    continue;
                if (_unreachableUntil.TryGetValue(mob.NetworkId, out double skipUntil) && now < skipUntil)
                    continue;

                float distFromAnchor = Vector2.Distance(mob.Location, anchor);
                if (distFromAnchor > Config.HuntingRange)
                    continue;

                float distFromHero = Vector2.Distance(mob.Location, hero.Location);
                if (distFromHero < bestDist)
                {
                    bestDist = distFromHero;
                    best = mob;
                }
            }

            return best;
        }

        private void TryAttackMonster(double now, Objects.Player.PlayerObject hero, MonsterObject target)
        {
            // Never interrupt an active skill/attack swing apex or exceed OpenMU's speedhack cadence.
            ushort effectiveSpeed = Math.Max(_state.AttackSpeed, _state.MagicSpeed);
            if (hero.IsAttackOrSkillBlockingNextAction(effectiveSpeed))
                return;

            if (now - _lastAttackTime < 0.14)
                return;

            float dist = Vector2.Distance(hero.Location, target.Location);

            // Track chase progress so obstacles / safe-zone walls never lock the helper on one mob forever
            if (_chaseTargetId != target.NetworkId)
            {
                _chaseTargetId = target.NetworkId;
                _chaseBestDist = dist;
                _chaseProgressTime = now;
            }
            else if (dist < _chaseBestDist - 0.4f)
            {
                _chaseBestDist = dist;
                _chaseProgressTime = now;
            }

            // 0. Summoner: Auto Drain Life when HP drops below threshold
            if (ClassFamily == MuHelperClassFamily.Summoner && Config.AutoDrainLifeEnabled &&
                _state.MaximumHealth > 0 && now - _lastDrainLifeTime >= 2.0)
            {
                float hpPct = (_state.CurrentHealth * 100f) / _state.MaximumHealth;
                if (hpPct <= Config.AutoDrainLifePercent)
                {
                    var drainSkill = FindLearnedSkill(458) ?? FindLearnedSkill(214); // Master Drain Life / Drain Life
                    if (drainSkill != null && TryCastAttackSkill(now, hero, target, dist, drainSkill))
                    {
                        _lastDrainLifeTime = now;
                        StatusSummary = "施放吸血回血";
                        return;
                    }
                }
            }

            // 0.5. Dark Knight: 3-skill Combo (Basic -> Secondary -> Tertiary)
            if (ClassFamily == MuHelperClassFamily.DarkKnight && Config.UseActiveSkill && Config.UseCombo &&
                Config.BasicSkillId > 0 && Config.SecondarySkillId > 0 && Config.TertiarySkillId > 0 &&
                _scene.SkillController != null)
            {
                if (_comboStep > 0 && now - _comboLastStepTime > 3.5)
                    _comboStep = 0;

                ushort comboSkillId = _comboStep switch
                {
                    0 => Config.BasicSkillId,
                    1 => Config.SecondarySkillId,
                    _ => Config.TertiarySkillId
                };
                var comboSkill = FindLearnedSkill(comboSkillId);
                if (comboSkill != null && TryCastAttackSkill(now, hero, target, dist, comboSkill))
                {
                    // Advance step only when actually cast (not while still chasing out of range)
                    var def = SkillDatabase.GetSkillDefinition(comboSkill.SkillId);
                    float range = ResolveHelperSkillRange(comboSkill.SkillId, def);
                    if (dist <= range)
                    {
                        _comboStep = (_comboStep + 1) % 3;
                        _comboLastStepTime = now;
                        StatusSummary = $"剑士连击 ({(_comboStep == 0 ? 3 : _comboStep)}/3)";
                    }
                    return;
                }
            }

            // 1. Secondary Skill (ActivationSkill1): delay OR monster-count condition
            if (Config.UseActiveSkill && Config.SecondarySkillId > 0 && _scene.SkillController != null)
            {
                bool secReady =
                    (Config.SecondarySkillUseDelay && now - _lastSecondarySkillTime >= Config.SecondarySkillIntervalSec) ||
                    (Config.SecondarySkillUseCondition && IsSkillConditionMet(hero, Config.SecondarySkillPreCon, Config.SecondarySkillSubCon));

                if (secReady)
                {
                    var secSkill = FindLearnedSkill(Config.SecondarySkillId);
                    if (TryCastAttackSkill(now, hero, target, dist, secSkill))
                    {
                        _lastSecondarySkillTime = now;
                        return;
                    }
                }
            }

            // 1.5. Tertiary Skill (ActivationSkill2, all classes except Dark Lord): delay OR condition
            if (ClassFamily != MuHelperClassFamily.DarkLord &&
                Config.UseActiveSkill && Config.TertiarySkillId > 0 && _scene.SkillController != null)
            {
                bool terReady =
                    (Config.TertiarySkillUseDelay && now - _lastTertiarySkillTime >= Config.TertiarySkillIntervalSec) ||
                    (Config.TertiarySkillUseCondition && IsSkillConditionMet(hero, Config.TertiarySkillPreCon, Config.TertiarySkillSubCon));

                if (terReady)
                {
                    var terSkill = FindLearnedSkill(Config.TertiarySkillId);
                    if (TryCastAttackSkill(now, hero, target, dist, terSkill))
                    {
                        _lastTertiarySkillTime = now;
                        return;
                    }
                }
            }

            // 2. Primary Skill
            if (Config.UseActiveSkill && _scene.SkillController != null)
            {
                var primary = GetPreferredActiveSkill();
                int neededAmmoId = 15;
                byte ammoEquipSlot = 0;
                bool missingArrowAmmo = primary != null && IsElfArrowSkill(primary.SkillId) &&
                    !HasInfinityArrowActive(hero) &&
                    !HasEquippedAmmoForWeapon(out neededAmmoId, out ammoEquipSlot);

                if (missingArrowAmmo)
                {
                    TryAutoEquipAmmoFromBag(now, neededAmmoId, ammoEquipSlot);
                    // Re-check synchronously in case an earlier async equip just completed
                    missingArrowAmmo = !HasEquippedAmmoForWeapon(out _, out _);

                    // If still out of arrows and the Elf knows Infinity Arrow (441 / 77), auto-cast it immediately.
                    if (missingArrowAmmo && now - _lastInfinityArrowCastTime >= 2.5)
                    {
                        var infSkill = FindLearnedInfinityArrowSkill();
                        if (infSkill != null && TryCastInfinityArrowSkill(now, infSkill.SkillId))
                            return;
                    }
                }

                if (!missingArrowAmmo)
                {
                    if (TryCastAttackSkill(now, hero, target, dist, primary, waitOnCooldown: true))
                        return;
                }

                // If primary skill is temporarily blocked by AG/Mana (e.g. MG Fire Slash / Flame Strike)
                // or out of ammo, use another affordable learned attack skill before falling back.
                var altSkill = FindAffordableFallbackAttackSkill(primary?.SkillId ?? 0);
                if (altSkill != null &&
                    (!IsElfArrowSkill(altSkill.SkillId) || HasInfinityArrowActive(hero) || HasEquippedAmmoForWeapon(out _, out _)) &&
                    TryCastAttackSkill(now, hero, target, dist, altSkill, waitOnCooldown: true))
                    return;

                if (missingArrowAmmo)
                {
                    StatusSummary = "缺少箭矢";
                    if (!_state.IsAnyInventoryMoveInFlight && now - _lastAmmoWarnTime >= 15.0)
                    {
                        _lastAmmoWarnTime = now;
                        Notify("游戏助手：箭矢/弩箭已耗尽，请补充箭矢或开启无影箭。");
                    }
                    return;
                }
            }

            // 3. Fallback: basic attack (uses equipped weapon range: ~1.75 melee, ~2.3 spear, ~6.2 bow)
            if (!Config.FallbackBasicAttack && Config.UseActiveSkill)
            {
                var primaryForStatus = GetPreferredActiveSkill();
                if (primaryForStatus != null && !CanAffordSkill(primaryForStatus))
                {
                    StatusSummary = "魔法值不足";
                }
                return;
            }

            float basicRange = Math.Clamp(hero.GetAttackRangeTiles() - 0.1f, 1.75f, 6.2f);
            if (dist > basicRange)
            {
                if (now - _chaseProgressTime > 4.0)
                {
                    _unreachableUntil[target.NetworkId] = now + 6.0;
                    _chaseTargetId = 0;
                    return;
                }
                if (!hero.IsMoving)
                    MoveTowardCapped(hero, target.Location, maxTiles: 5);
                return;
            }

            if (hero.Attack(target))
            {
                _lastAttackTime = now;
                _chaseProgressTime = now;
            }
        }

        private bool IsSkillConditionMet(Objects.Player.PlayerObject hero, int preCon, int subCon)
        {
            if (_scene.World is not WalkableWorldControl world)
                return false;

            int requiredCount = Math.Clamp(subCon, 0, 3) + 2; // 0->2+, 1->3+, 2->4+, 3->5+
            Vector2 anchor = preCon == 1
                ? hero.Location
                : (Config.ReturnToOrigin ? OriginTile : hero.Location);
            float radius = preCon == 1 ? 3.5f : Math.Max(2f, Config.HuntingRange);

            int count = 0;
            foreach (var monster in world.Monsters)
            {
                if (monster == null || !monster.Interactive || monster.IsDead || monster.Status == GameControlStatus.Disposed)
                    continue;
                if (Vector2.Distance(monster.Location, anchor) <= radius)
                {
                    count++;
                    if (count >= requiredCount)
                        return true;
                }
            }

            return false;
        }

        private bool TryCastAttackSkill(double now, Objects.Player.PlayerObject hero, MonsterObject target, float dist, SkillEntryState? skill, bool waitOnCooldown = false)
        {
            if (skill == null || _scene.SkillController == null || !SkillManager.MeetsDemandConditions(skill.SkillId))
                return false;

            var skillDef = SkillDatabase.GetSkillDefinition(skill.SkillId);
            float skillRange = ResolveHelperSkillRange(skill.SkillId, skillDef);
            ushort effectiveManaCost = SkillManager.GetEffectiveManaCost(_state, skill);
            bool enoughMana = _state.EffectiveCurrentMana >= effectiveManaCost;
            bool enoughAg = skillDef == null || _state.CurrentAbility >= skillDef.AbilityGaugeCost;
            if (!enoughMana || !enoughAg)
                return false;

            if (dist > skillRange)
            {
                if (now - _chaseProgressTime > 4.0)
                {
                    _unreachableUntil[target.NetworkId] = now + 6.0;
                    _chaseTargetId = 0;
                    return true;
                }
                if (!hero.IsMoving)
                    MoveTowardCapped(hero, target.Location, maxTiles: 5);
                return true;
            }

            if (_scene.SkillController.CastSkillFromHotbar(skill, target))
            {
                _lastAttackTime = now;
                _chaseProgressTime = now;
                return true;
            }

            // Skill is learned, in range, and resources/demands are met; if CastSkillFromHotbar
            // returned false only because of a short cooldown/animation gate, wait instead of
            // falling back to melee basic attack and walking into the monster.
            return waitOnCooldown;
        }

        private static float ResolveHelperSkillRange(ushort skillId, Client.Data.BMD.SkillBMD? skillDef)
        {
            // Dark Horse Earthshake (62/512/516) has Distance=10 (diameter) in Skill.bmd,
            // but OpenMU's TargetAreaDiameter=10 uses radius 5.0 around the caster.
            if (skillId is 62 or 512 or 516)
                return 4.5f;

            if (skillDef != null && skillDef.Distance > 0)
                return Math.Clamp(skillDef.Distance - 0.15f, 1.8f, 7.5f);

            // Melee / self-centered spin skills (e.g. Twisting Slash 41, Rageful Blow 42, Death Stab 43)
            // have Distance == 0 in Skill.bmd; keep them in actual hit range instead of casting in empty air.
            return skillId switch
            {
                9 or 38 or 39 or 40 or 237 or 385 or 387 or 487 => 5.8f, // Evil Spirit, Decay, Ice Storm, Nova, Gigantic Storm & Master variants
                14 or 381 or 486 => 3.6f, // Inferno & Master Inferno
                10 or 388 => 2.8f,        // Hellfire & Master Hellfire
                56 or 482 => 4.8f,        // Power Slash (玄月斩)
                236 => 2.8f,              // Flame Strike (烈火斩)
                _ => 1.85f
            };
        }

        internal static bool IsBuffOrSupportSkill(ushort skillId) =>
            SkillDatabase.IsSelfSkill(skillId) ||
            skillId is 16 or 26 or 27 or 28 or 234; // Soul Barrier, Heal, Greater Defense, Greater Damage, Recovery

        /// <summary>
        /// True Castle-Siege-only non-hunting utility skills (Stun, Cancel Stun, Swell Mana,
        /// Invisibility, Cancel Invisibility, Abolish Magic). OpenMU allows starter DirectHit
        /// attack skills like Fire Blast (74), Spiral Slash (57), Mana Rays (73), Crescent Moon
        /// Slash (44), Starfall (46), and Charge (269) on all hunting maps.
        /// </summary>
        internal static bool IsCastleSiegeOnlySkill(ushort skillId) =>
            skillId is 44 or 45 or 46 or 57 or 67 or 68 or 69 or 70 or 71 or 72 or 73 or 74;

        internal static bool IsNonAttackUtilitySkill(ushort skillId) =>
            skillId is 6 or 15 or 30 or 31 or 32 or 33 or 34 or 35 or 36 or 58 or 120 or 121 or 122 or 123 ||
            IsCastleSiegeOnlySkill(skillId);

        private static bool IsInfinityArrowSkill(ushort skillId) =>
            skillId is 77 or 441;

        private static bool CanCastBuffOnPartyMember(ushort skillId) =>
            skillId is 16 or 26 or 27 or 28 or 234 or 403 or 406 or 417 or 420 or 422 or 423;

        private static bool IsElfArrowSkill(ushort skillId) =>
            skillId is 24 or 51 or 52 or 235 or 414 or 416 or 418;

        private bool HasInfinityArrowActive(Objects.Player.PlayerObject hero) =>
            _state.HasActiveBuff((byte)BuffEffectId.InfiniteArrow, _state.Id) ||
            (hero != null && hero.NetworkId != 0 && _state.HasActiveBuff((byte)BuffEffectId.InfiniteArrow, hero.NetworkId));

        private bool NeedsInfinityArrowRefresh(Objects.Player.PlayerObject hero)
        {
            var buff = _state.GetActiveBuff((byte)BuffEffectId.InfiniteArrow, _state.Id);
            if (buff == null && hero != null && hero.NetworkId != 0)
                buff = _state.GetActiveBuff((byte)BuffEffectId.InfiniteArrow, hero.NetworkId);
            if (buff == null)
                return true;

            var remaining = buff.GetRemainingTime(DateTime.UtcNow);
            return !remaining.HasValue || remaining.Value <= TimeSpan.FromSeconds(60);
        }

        private SkillEntryState? FindLearnedInfinityArrowSkill() =>
            FindLearnedSkill(441) ?? FindLearnedSkill(77);

        private bool TryCastInfinityArrowSkill(double now, ushort skillId)
        {
            if (_scene.SkillController == null)
                return false;

            var skill = FindLearnedSkill(skillId);
            if (skill == null || !SkillManager.MeetsDemandConditions(skill.SkillId))
                return false;

            var def = SkillDatabase.GetSkillDefinition(skill.SkillId);
            if (def != null && (_state.CurrentMana < def.ManaCost || _state.CurrentAbility < def.AbilityGaugeCost))
                return false;

            if (_scene.SkillController.CastSkillFromHotbar(skill, target: null))
            {
                _lastInfinityArrowCastTime = now;
                StatusSummary = $"施放增益：{SkillDatabase.GetSkillName(skill.SkillId)}";
                return true;
            }

            return false;
        }

        private bool HasEquippedAmmoForWeapon(out int neededAmmoId, out byte targetEquipSlot)
        {
            neededAmmoId = 15; // Arrows default
            targetEquipSlot = 0; // LeftHand for Arrows
            var items = _state.GetInventoryItems();
            bool hasBow = false;
            bool hasCrossbow = false;
            bool hasArrows = false;
            bool hasBolts = false;

            for (byte slot = 0; slot <= 1; slot++)
            {
                if (!items.TryGetValue(slot, out var raw))
                    continue;
                var def = ItemDatabase.GetItemDefinition(raw);
                if (def == null || def.Group != 4)
                    continue;
                if (def.Id == 15)
                {
                    if (ItemDatabase.GetItemDurability(raw) > 0)
                        hasArrows = true;
                }
                else if (def.Id == 7)
                {
                    if (ItemDatabase.GetItemDurability(raw) > 0)
                        hasBolts = true;
                }
                else if ((def.Id >= 0 && def.Id <= 6) || def.Id == 17 || (def.Id >= 20 && def.Id <= 24)) hasBow = true;
                else hasCrossbow = true;
            }

            if (hasCrossbow)
            {
                neededAmmoId = 7;
                targetEquipSlot = 1; // RightHand for Bolts
                return hasBolts;
            }
            if (hasBow)
            {
                neededAmmoId = 15;
                targetEquipSlot = 0; // LeftHand for Arrows
                return hasArrows;
            }
            return true;
        }

        private void TryAutoEquipAmmoFromBag(double now, int ammoId, byte targetEquipSlot)
        {
            if (now - _lastAmmoEquipTime < 2.0)
                return;

            var svc = MuGame.Network?.GetCharacterService();
            if (svc == null || _state.IsAnyInventoryMoveInFlight)
                return;

            var items = _state.GetInventoryItems();
            if (items.TryGetValue(targetEquipSlot, out var existing) && ItemDatabase.GetItemDurability(existing) > 0)
                return;

            foreach (var kv in items)
            {
                if (kv.Key < 12)
                    continue;
                var def = ItemDatabase.GetItemDefinition(kv.Value);
                if (def != null && def.Group == 4 && def.Id == ammoId && ItemDatabase.GetItemDurability(kv.Value) > 0)
                {
                    _lastAmmoEquipTime = now;
                    byte srcSlot = kv.Key;
                    var raw = kv.Value;
                    var version = MuGame.Network?.TargetVersion ?? TargetProtocolVersion.Season6;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            var ack = _state.BeginPendingInventoryMove(srcSlot, targetEquipSlot);
                            await svc.SendItemMoveRequestAsync(srcSlot, targetEquipSlot, version, raw).ConfigureAwait(false);
                            await Task.WhenAny(ack, Task.Delay(2000)).ConfigureAwait(false);
                            MuGame.ScheduleOnMainThread(() => _state.RaiseInventoryChanged());
                        }
                        catch { }
                    });
                    return;
                }
            }
        }

        private bool CanAffordSkill(SkillEntryState skill)
        {
            if (skill == null)
                return false;
            var def = SkillDatabase.GetSkillDefinition(skill.SkillId);
            ushort effectiveManaCost = SkillManager.GetEffectiveManaCost(_state, skill);
            if (_state.EffectiveCurrentMana < effectiveManaCost)
                return false;
            if (def != null && _state.CurrentAbility < def.AbilityGaugeCost)
                return false;
            return true;
        }

        private static bool IsPassiveMasterSkill(ushort skillId)
        {
            if (skillId < 300)
                return false;
            var def = SkillDatabase.GetSkillDefinition(skillId);
            return def != null &&
                   def.ManaCost == 0 &&
                   def.AbilityGaugeCost == 0 &&
                   def.Distance == 0 &&
                   !SkillDatabase.IsAreaSkill(skillId) &&
                   !SkillDatabase.IsTargetSkill(skillId);
        }

        private SkillEntryState? GetPreferredActiveSkill()
        {
            bool inCastleSiegeMap = _state.MapId == 30; // Valley of Loren

            if (Config.BasicSkillId > 0 && (inCastleSiegeMap || !IsCastleSiegeOnlySkill(Config.BasicSkillId)))
            {
                var configured = FindLearnedSkill(Config.BasicSkillId);
                if (configured != null && SkillManager.MeetsDemandConditions(configured.SkillId))
                    return configured;
            }

            var hud = _scene.ModernHud;
            if (hud?.SelectedSkill != null &&
                !IsBuffOrSupportSkill(hud.SelectedSkill.SkillId) &&
                !IsNonAttackUtilitySkill(hud.SelectedSkill.SkillId) &&
                SkillManager.MeetsDemandConditions(hud.SelectedSkill.SkillId))
            {
                return hud.SelectedSkill;
            }

            var skills = _state.GetSkills();
            if (skills == null)
                return null;

            SkillEntryState? firstUsable = null;
            foreach (var s in skills)
            {
                if (s != null &&
                    !IsBuffOrSupportSkill(s.SkillId) &&
                    !IsNonAttackUtilitySkill(s.SkillId) &&
                    SkillManager.MeetsDemandConditions(s.SkillId))
                {
                    if (!IsPassiveMasterSkill(s.SkillId) && CanAffordSkill(s))
                        return s;
                    if (!IsPassiveMasterSkill(s.SkillId))
                        firstUsable ??= s;
                }
            }
            return firstUsable;
        }

        private SkillEntryState? FindAffordableFallbackAttackSkill(ushort excludeSkillId)
        {
            var skills = _state.GetSkills();
            if (skills == null)
                return null;

            foreach (var s in skills)
            {
                if (s != null &&
                    s.SkillId != excludeSkillId &&
                    !IsBuffOrSupportSkill(s.SkillId) &&
                    !IsNonAttackUtilitySkill(s.SkillId) &&
                    !IsPassiveMasterSkill(s.SkillId) &&
                    SkillManager.MeetsDemandConditions(s.SkillId) &&
                    CanAffordSkill(s))
                {
                    return s;
                }
            }
            return null;
        }

        private SkillEntryState? FindLearnedSkill(ushort skillId)
        {
            var skills = _state.GetSkills();
            if (skills == null) return null;
            foreach (var s in skills)
            {
                if (s?.SkillId == skillId)
                    return s;
            }
            return null;
        }

        private static void MoveTowardCapped(Objects.Player.PlayerObject hero, Vector2 goal, int maxTiles)
        {
            Vector2 delta = goal - hero.Location;
            float dist = delta.Length();
            if (dist <= maxTiles)
            {
                hero.MoveTo(goal, sendToServer: true, usePathfinding: true);
                return;
            }

            float scale = maxTiles / dist;
            int tx = Math.Clamp((int)MathF.Round(hero.Location.X + delta.X * scale), 0, Constants.TERRAIN_SIZE - 1);
            int ty = Math.Clamp((int)MathF.Round(hero.Location.Y + delta.Y * scale), 0, Constants.TERRAIN_SIZE - 1);
            var stepGoal = new Vector2(tx, ty);
            // If the intermediate tile is blocked, let pathfinding route directly to the real goal.
            if (hero.World?.IsWalkable(stepGoal) == true)
                hero.MoveTo(stepGoal, sendToServer: true, usePathfinding: true);
            else
                hero.MoveTo(goal, sendToServer: true, usePathfinding: true);
        }

        private void Notify(string message)
        {
            _scene.ChatLog?.AddMessage("System", message, MessageType.System);
        }
    }
}

// GameScene.cs
using Client.Main.Controls;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Game;
using Client.Main.Models;
using Client.Main.Objects.Player;
using Client.Main.Worlds;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using Client.Main.Objects;
using Client.Main.Objects.Effects;
using Client.Main.Objects.Effects.Skills;
using Client.Main.Core.Utilities;
using Client.Main.Networking.PacketHandling.Handlers; // For CharacterClassNumber
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.Guild;
using Client.Main.Controls.UI.Game.Friends;
using Client.Main.Controls.UI.Game.Map;
using Client.Main.Controls.UI.Game.Party;
using Client.Main.Controls.UI.Game.PauseMenu;
using Client.Main.Controls.UI.Loading;
using Client.Main.Controls.UI.Game.Character;
using Client.Main.Controls.UI.Game.Trade;
using Client.Main.Controls.UI.Game.Quest;
using Microsoft.Xna.Framework.Graphics;
using Client.Main.Networking;
using System.Reflection;
using System.Diagnostics.CodeAnalysis;
using Client.Main.Controls.UI.Game.Buffs;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.MuHelper;
using Client.Main.Controls.UI.Game.Command;
using MUnique.OpenMU.Network.Packets;
using Client.Main.Controllers;
using Client.Main.Helpers;
using Client.Main.Content;

namespace Client.Main.Scenes
{
    public enum PkMode
    {
        /// <summary>Safe mode: never attack other players unless dueling or holding Ctrl on PC.</summary>
        Peace = 0,
        /// <summary>Personal PK: can attack ALL players (including party and guild members).</summary>
        Personal = 1,
        /// <summary>Party PK: can attack all players outside your own party.</summary>
        Party = 2,
        /// <summary>Guild PK: can attack all players outside your own guild.</summary>
        Guild = 3,
    }

    public class GameScene : BaseScene
    {
        // ──────────────────────────── Fields ────────────────────────────
        private readonly HeroObject _hero;
        private double _lastHeartbeatMs;
        private const double HeartbeatIntervalMs = 1000.0;
        private ModernBottomHud _modernHud;
        private BottomBarControl _classicBottomBar;
        private TouchActionButtonsControl _classicTouchActions;
        private TouchMenuControl _classicTouchMenu;
        private NearbyNpcPromptControl _nearbyNpcPrompt;
        private VirtualJoystickControl _classicJoystick;
        private MobileHudLayoutEditorControl _mobileHudLayoutEditor;
        private SkillImprintControl _classicSkillImprint;
        private PotionImprintControl _classicPotionImprint;
        private Controls.UI.Game.Skills.MasterSkillTreeControl _masteryTree;
        private MasteryTreeControl _classicMasteryTree;
        private EquipmentDurabilityHud _equipmentDurabilityHud;
        private GameSceneMapController _mapController;
        private MapListControl _mapListControl;
        private ChatLogWindow _chatLog;
        private MoveCommandWindow _moveCommandWindow;
        public MoveCommandWindow MoveCommandWindow => _moveCommandWindow;
        private ChatInputBoxControl _chatInput;
        private InventoryControl _inventoryControl;
        internal PlayerShopControl PlayerShop { get; private set; }
        internal OwnPlayerShopControl OwnPlayerShop { get; private set; }
        internal GuildInfoWindow GuildInfo { get; private set; }
        internal GuildCreateWindow GuildCreate { get; private set; }
        internal FriendListWindow FriendList { get; private set; }
        internal LetterReadWindow LetterRead { get; private set; }
        internal LetterComposeWindow LetterCompose { get; private set; }
        internal MiniGameScoreWindow MiniGameScore { get; private set; }
        private Client.Main.Core.Client.GuildManager _guildManager;
        private Client.Main.Core.Client.FriendManager _friendManager;
        private Controls.UI.NotificationManager _notificationManager;
        private PartyPanelControl _partyPanel;
        public PartyPanelControl PartyPanel => _partyPanel;
        private readonly (string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) _characterInfo;
        private CharacterInfoWindowControl _characterInfoWindow;
        public CharacterInfoWindowControl CharacterInfoWindow => _characterInfoWindow;
        private MiniMapControl _miniMap;
        private MiniMapToggleButtonControl _miniMapToggleButton;
        private AutoWalkController _autoWalk;
        private GrindingSpotOverlayControl _grindingSpotOverlay;
        private GrindingSpotWindow _grindingSpotWindow;
        private ILogger _logger = MuGame.AppLoggerFactory?.CreateLogger<GameScene>() ?? NullLogger<GameScene>.Instance;
        private LabelControl _pingLabel; // Displays current ping
        private LabelControl _fpsLabel; // Displays current FPS independently of DebugPanel
        private double _pingTimer = 0;
        private double _fpsTimer = 0;
        private int? _lastPingValue = null;
        private int _lastFpsValue = -1;
        private PauseMenuControl _pauseMenu; // ESC menu
        // (SkillQuickSlot removed — replaced by ModernBottomHud)
        private Controls.UI.Game.Skills.SkillSelectionPanel _skillSelectionPanel; // Skill selection panel (independent)
        private bool _modernSkillSelectionWasVisible;
        private bool _modernSkillSelectionWasInteractive;
        private bool _modernMasteryWasVisible;
        private bool _modernMasteryWasInteractive;
        private bool _uiThemeVisibilityInitialized;
        private UiThemeId _lastAppliedUiTheme;
        private CurrentLocationControl _currentLocationControl; // Current map + coordinates (top-left)
        private ActiveBuffsPanel _activeBuffsPanel; // Active buffs display (top-left corner)
        private MuHelperController _muHelper;
        private MuHelperBarControl _muHelperBar;
        private MuHelperWindow _muHelperWindow;
        internal void OpenMuHelperSettings() => _muHelperWindow?.Show();
        private Controls.UI.Game.XShop.XShopWindow _xShopWindow;
        private Controls.UI.Game.Market.MarketWindow _marketWindow;
        private PartyWindow _partyWindow;
        private CommandWindow _commandWindow;
        private Client.Main.Effects.BuffEffectController _buffEffectController;
        internal Client.Main.Effects.BuffEffectController BuffEffects => _buffEffectController;
        private Texture2D _backgroundTexture;
        private LoadingScreenView _loadingView;
        private GameSceneSkillController _skillController;
        private GameSceneNotificationController _notificationController;
        private GameScenePlayerMenuController _playerMenuController;
        internal void ShowPlayerQuickMenu(string playerName, Point screenPos, ushort playerId = 0)
            => _playerMenuController?.ShowQuickMenuForPlayerName(playerName, screenPos, playerId);
        private GameSceneHotkeys _hotkeys;
        private GameSceneScopeImportController _scopeImportController;
        private GameSceneObjectEditorController _objectEditorController;
        private GameSceneDuelController _duelController;
        private GameSceneChatController _chatController;
        private GameSceneUiPreloadController _uiPreloadController;
        private GameSceneWindowCloseController _windowCloseController;
        private Task _sceneShellInitializationTask;
        private Task _firstPresentedFramePreparationTask;
        private LoadingScreenControl _initialLoadingScreen;
        private bool _sceneShellInitialized;
        private Action _pendingWorldActivation;
        private TaskCompletionSource<bool> _pendingWorldActivationCompletion;
        private bool _pendingWorldActivationScheduled;
        private bool _pendingWorldActivationCleansLoadingUi;
        private string _pendingWorldActivationName;
        private bool _initialWorldActivationCooldown;
        private bool _initialWorldLoadInProgress = true;
        private double _stuckWorldNotReadyElapsed;
        private bool _isDisconnectedFromServer;
        private bool _wasMuHelperRunningBeforeDisconnect;
        private bool _returnToLoginOnDisconnectTriggered;
        private UIControl _disconnectBackdrop;
        private RequestDialog _disconnectDialog;
        private ushort _pendingBasicAttackTargetId;

        // Performance optimization fields - track object IDs for O(1) lookups
        // ───────────────────────── Properties ─────────────────────────
        public HeroObject Hero => _hero;
        public ChatLogWindow ChatLog => _chatLog;
        public ChatInputBoxControl ChatInput => _chatInput;
        public PkMode CurrentPkMode { get; private set; } = PkMode.Peace;
        public bool IsPkModeEnabled => CurrentPkMode != PkMode.Peace;
        public ushort LockedPvpTargetId { get; private set; }
        public bool IsJoystickActive => _classicJoystick?.IsActive == true;
        public Vector2 JoystickWorldDirection => _classicJoystick?.CurrentWorldDirection ?? Vector2.Zero;
        internal bool IsMobileHudLayoutEditorOpen => _mobileHudLayoutEditor?.Visible == true;

        internal void OpenMobileHudLayoutEditor()
        {
            if (_pauseMenu?.Visible == true)
                _pauseMenu.ResumeGame();
            if (_classicTouchActions != null)
            {
                _classicTouchActions.Visible = true;
                _classicTouchActions.MasterAlpha = 1f;
            }
            if (_classicJoystick != null)
                _classicJoystick.Visible = true;
            _mobileHudLayoutEditor?.Open();
            Cursor?.BringToFront();
        }

        public void PickupNearestItem() => _hotkeys?.TriggerPickupNearestItem();

        private static bool IsSameParty(PlayerObject targetPlayer)
        {
            if (targetPlayer == null)
                return false;
            return MuGame.Network?.GetPartyManager()?.IsMember(targetPlayer.NetworkId, targetPlayer.Name) == true;
        }

        private static bool IsSameGuild(PlayerObject targetPlayer)
        {
            if (targetPlayer == null)
                return false;
            var guilds = MuGame.Network?.GetGuildManager();
            if (guilds == null || !guilds.HasGuild)
                return false;
            ushort maskedId = (ushort)(targetPlayer.NetworkId & 0x7FFF);
            return maskedId != 0 && guilds.GetPlayerGuildId(maskedId) == guilds.OwnGuildId;
        }

        public bool CanAttackPlayer(PlayerObject targetPlayer)
        {
            if (targetPlayer == null || targetPlayer == _hero || targetPlayer.IsDead || targetPlayer.World != World)
                return false;
            if (_duelController?.IsDuelAttackTarget(targetPlayer) == true)
                return true;
            var kb = MuGame.Instance.Keyboard;
            if (kb.IsKeyDown(Keys.LeftControl) || kb.IsKeyDown(Keys.RightControl))
                return true;

            return CurrentPkMode switch
            {
                PkMode.Personal => true,
                PkMode.Party => !IsSameParty(targetPlayer),
                PkMode.Guild => !IsSameGuild(targetPlayer),
                _ => false
            };
        }

        public void TogglePkMode()
        {
            CurrentPkMode = CurrentPkMode switch
            {
                PkMode.Peace => PkMode.Personal,
                PkMode.Personal => PkMode.Party,
                PkMode.Party => PkMode.Guild,
                _ => PkMode.Peace
            };

            if (CurrentPkMode == PkMode.Peace)
            {
                LockedPvpTargetId = 0;
            }
            else if (LockedPvpTargetId != 0 && World?.Players != null)
            {
                bool stillAttackable = false;
                var players = World.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] is { } p && p.NetworkId == LockedPvpTargetId && CanAttackPlayer(p))
                    {
                        stillAttackable = true;
                        break;
                    }
                }
                if (!stillAttackable)
                    LockedPvpTargetId = 0;
            }

            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            bool zh = Localization.Loc.IsChinese;
            string msg = CurrentPkMode switch
            {
                PkMode.Personal => zh ? "已切换为 [个人 PK] 模式（可攻击所有玩家，自动补血护航已激活）" : "PK Mode: Personal (Attack ALL players)",
                PkMode.Party => zh ? "已切换为 [组队 PK] 模式（可攻击队伍以外的玩家）" : "PK Mode: Party (Attack non-party players)",
                PkMode.Guild => zh ? "已切换为 [战盟 PK] 模式（可攻击战盟以外的玩家）" : "PK Mode: Guild (Attack non-guild players)",
                _ => zh ? "已切回 [和平] 模式" : "Peace Mode ON"
            };
            _chatLog?.AddMessage("System", msg, MessageType.System);
        }

        public PlayerObject GetLockedOrNearestPvpTarget(float maxTiles = 13f)
        {
            if (World?.Players == null || _hero == null)
                return null;

            var players = World.Players;
            float maxLockSq = 16f * 16f;
            if (LockedPvpTargetId != 0)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    var p = players[i];
                    if (p != null && p != _hero && !p.IsDead && p.World == World &&
                        p.NetworkId == LockedPvpTargetId &&
                        CanAttackPlayer(p) &&
                        Vector2.DistanceSquared(_hero.Location, p.Location) <= maxLockSq)
                    {
                        return p;
                    }
                }
                LockedPvpTargetId = 0;
            }

            PlayerObject nearest = null;
            float bestSq = maxTiles * maxTiles;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null || p == _hero || p.IsDead || p.World != World || !CanAttackPlayer(p))
                    continue;
                float d = Vector2.DistanceSquared(_hero.Location, p.Location);
                if (d < bestSq)
                {
                    bestSq = d;
                    nearest = p;
                }
            }
            return nearest;
        }

        public PlayerObject CyclePvpTarget(float maxTiles = 15f)
        {
            if (World?.Players == null || _hero == null)
                return null;

            bool duelActive = MuGame.Network?.GetCharacterState()?.IsDuelActive == true;
            if (!IsPkModeEnabled && !duelActive)
            {
                LockedPvpTargetId = 0;
                return null;
            }

            var candidates = new List<PlayerObject>();
            float maxSq = maxTiles * maxTiles;
            var players = World.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null || p == _hero || p.IsDead || p.World != World || !CanAttackPlayer(p))
                    continue;
                if (Vector2.DistanceSquared(_hero.Location, p.Location) <= maxSq)
                    candidates.Add(p);
            }

            if (candidates.Count == 0)
            {
                LockedPvpTargetId = 0;
                _chatLog?.AddMessage("System", Localization.Loc.IsChinese ? "附近没有可锁定的玩家。" : "No players nearby to lock.", MessageType.System);
                return null;
            }

            candidates.Sort((a, b) =>
                Vector2.DistanceSquared(_hero.Location, a.Location)
                    .CompareTo(Vector2.DistanceSquared(_hero.Location, b.Location)));

            int nextIdx = 0;
            if (LockedPvpTargetId != 0)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (candidates[i].NetworkId == LockedPvpTargetId)
                    {
                        nextIdx = (i + 1) % candidates.Count;
                        break;
                    }
                }
            }

            PlayerObject chosen = candidates[nextIdx];
            LockedPvpTargetId = chosen.NetworkId;

            int distTiles = (int)MathF.Round(Vector2.Distance(_hero.Location, chosen.Location));
            _chatLog?.AddMessage("System",
                Localization.Loc.IsChinese ? $"已锁定对手：{chosen.Name}（{distTiles} 格）" : $"Locked target: {chosen.Name} ({distTiles}m)",
                MessageType.System);
            return chosen;
        }
        public InventoryControl InventoryControl => _inventoryControl;
        public TradeControl TradeControl => TradeControl.Instance;
        public PauseMenuControl PauseMenu => _pauseMenu;
        internal ModernBottomHud ModernHud => _modernHud;
        internal GameSceneSkillController SkillController => _skillController;
        internal MuHelperController MuHelper => _muHelper;
        internal MuHelperWindow MuHelperWindow => _muHelperWindow;
        internal AutoWalkController AutoWalk => _autoWalk;
        internal GrindingSpotOverlayControl GrindingSpotOverlay => _grindingSpotOverlay;
        internal GrindingSpotWindow GrindingSpotWindow => _grindingSpotWindow;
        internal PartyWindow PartyWindow => _partyWindow;
        internal CommandWindow CommandWindow => _commandWindow;
        internal Controls.UI.Game.Skills.MasterSkillTreeControl MasteryTree => _masteryTree;
        internal MasteryTreeControl ClassicMasteryTree => _classicMasteryTree;

        public override bool CanRenderWhileInitializing => true;

        public static readonly IReadOnlyDictionary<byte, Type> MapWorldRegistry = DiscoverWorlds();

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "World registry uses reflection; trimming is not supported for scene discovery.")]
        private static IReadOnlyDictionary<byte, Type> DiscoverWorlds()
        {
            var registry = new Dictionary<byte, Type>();
            var worldTypes = Assembly.GetExecutingAssembly().GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && typeof(WalkableWorldControl).IsAssignableFrom(t));

            foreach (var type in worldTypes)
            {
                var attr = type.GetCustomAttribute<WorldInfoAttribute>();
                if (attr != null)
                {
                    if (!registry.TryAdd((byte)attr.MapId, type))
                    {
                        // A duplicate MapId makes the registry pick an arbitrary class and leaves
                        // the intended map unreachable (it falls back to Lorencia), so surface it.
                        MuGame.AppLoggerFactory?.CreateLogger<GameScene>().LogWarning(
                            "Duplicate WorldInfo MapId {MapId}: {Type} ignored, {Existing} already registered.",
                            attr.MapId, type.Name, registry[(byte)attr.MapId].Name);
                    }
                }
            }
            return registry;
        }

        // ──────────────────────── Constructors ────────────────────────
        public GameScene((string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) characterInfo)
        {
            _characterInfo = characterInfo;
            _logger?.LogDebug(
                "GameScene shell created for Character: {Name} ({Class})",
                _characterInfo.Name,
                _characterInfo.Class);

            // Keep the constructor intentionally small. Scene construction happens inside a
            // main-thread dispatcher action, so building the full HUD here previously made
            // HandleEnteredGame block the game for roughly 150 ms.
            _hero = new HeroObject(new AppearanceData(characterInfo.Appearance));
        }

        public override Task PrepareForFirstPresentedFrameAsync()
        {
            _firstPresentedFramePreparationTask ??= PrepareFirstPresentedFrameCoreAsync();
            return _firstPresentedFramePreparationTask;
        }

        private async Task PrepareFirstPresentedFrameCoreAsync()
        {
            // Build only scene-owned loading resources here. Shared/singleton game controls are
            // attached after the previous GameScene has been disposed, so a GameScene-to-GameScene
            // fallback cannot detach or reset controls which already belong to the new scene.
            if (_backgroundTexture == null)
            {
                try
                {
                    _backgroundTexture = MuGame.Instance.Content.Load<Texture2D>("Background");
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug("[GameScene] Background load failed: {Message}", ex.Message);
                }
            }

            if (_loadingView == null)
            {
                _loadingView = new LoadingScreenView { FallbackTexture = _backgroundTexture };
                var mapId = MuGame.Network?.GetCharacterState()?.MapId;
                if (mapId.HasValue && MapWorldRegistry.TryGetValue((byte)mapId.Value, out Type destination))
                    _loadingView.SetDestination(destination);
                _loadingView.Progress = 0.01f;
                _loadingView.StatusText = "Preparing game interface...";
                Controls.Add(_loadingView);
                await LoadingScreenView.PreloadAsync(_loadingView.Art);
            }

            if (_initialLoadingScreen == null)
            {
                _initialLoadingScreen = new LoadingScreenControl
                {
                    Visible = true,
                    Message = "Preparing game interface...",
                    Progress = 0.01f
                };
                Controls.Add(_initialLoadingScreen);
            }

            if (_loadingView.Status == GameControlStatus.NonInitialized)
                await _loadingView.Initialize();

            if (_initialLoadingScreen.Status == GameControlStatus.NonInitialized)
                await _initialLoadingScreen.Initialize();
        }

        public override async Task InitializeWithProgressReporting(Action<string, float> progressCallback)
        {
            await PrepareForFirstPresentedFrameAsync();

            Action<string, float> effectiveProgressCallback = progressCallback ?? UpdateLoadProgress;
            _sceneShellInitializationTask ??= InitializeSceneShellAsync(effectiveProgressCallback);
            await _sceneShellInitializationTask;

            await MuGame.YieldToNextFrameAsync(
                "GameScene.InitializeControls",
                MainThreadDispatcher.WorkPriority.High);
            await base.InitializeWithProgressReporting(effectiveProgressCallback);
        }

        private async Task InitializeSceneShellAsync(Action<string, float> progressCallback)
        {
            void Report(string message, float progress)
            {
                progressCallback?.Invoke(message, progress);

                var loading = _initialLoadingScreen ?? _mapController?.LoadingScreen;
                if (loading != null)
                {
                    loading.Message = message;
                    loading.Progress = progress;
                }

                if (_loadingView != null)
                {
                    _loadingView.StatusText = message;
                    _loadingView.Progress = progress;
                }
            }

            Report("Preparing game interface...", 0.01f);

            // Phase 1: controls required by the loading and messaging paths.
            Controls.Add(NpcShopControl.Instance);
            Controls.Add(VaultControl.Instance);
            Controls.Add(ChaosMixControl.Instance);
            Controls.Add(TradeControl.Instance);
            Controls.Add(QuestDialogControl.Instance);
            Controls.Add(DevilSquareEnterControl.Instance);
            Controls.Add(BloodCastleEnterControl.Instance);
            Controls.Add(BloodCastleTimeControl.Instance);
            Controls.Add(BloodCastleResultControl.Instance);
            PlayerShop = new PlayerShopControl();
            PlayerShop.ShopClosed += (ownerId, ownerName) =>
            {
                var service = MuGame.Network?.GetCharacterService();
                if (service != null) _ = service.SendPlayerShopCloseOtherAsync(ownerId, ownerName);
            };
            PlayerShop.RefreshRequested += (ownerId, ownerName) =>
            {
                var service = MuGame.Network?.GetCharacterService();
                if (service != null) _ = service.SendPlayerStoreListRequestAsync(ownerId, ownerName);
            };
            PlayerShop.BuyRequested += async (ownerId, ownerName, slot) =>
            {
                var service = MuGame.Network?.GetCharacterService();
                if (service == null || !await service.SendPlayerShopItemBuyRequestAsync(ownerId, ownerName, slot))
                {
                    PlayerShop.PurchaseFinished();
                    RequestDialog.ShowInfo("Could not send the purchase request.");
                }
            };
            Controls.Add(PlayerShop);

            _mapListControl = new MapListControl { Visible = false };
            _chatLog = new ChatLogWindow
            {
                X = 5
            };
            Controls.Add(_chatLog);

            _chatInput = new ChatInputBoxControl(_chatLog, MuGame.AppLoggerFactory)
            {
                X = 5
            };
            Controls.Add(_chatInput);
            ApplyChatThemeLayout();
            _duelController = new GameSceneDuelController(this, _chatLog, _logger);

            _notificationManager = new Controls.UI.NotificationManager();
            Controls.Add(_notificationManager);
            _notificationManager.BringToFront();
            _notificationController = new GameSceneNotificationController(_notificationManager, _chatLog);
            _notificationController.AddPending(ChatMessageHandler.TakePendingServerMessages());
            _scopeImportController = new GameSceneScopeImportController(this, _logger);

            await MuGame.YieldToNextFrameAsync(
                "GameScene.BuildShell.Inventory",
                MainThreadDispatcher.WorkPriority.High);

            // Phase 2: inventory and common windows.
            _inventoryControl = new InventoryControl(MuGame.Network, MuGame.AppLoggerFactory);
            Controls.Add(_inventoryControl);
            _inventoryControl.HookEvents();
            OwnPlayerShop = new OwnPlayerShopControl(MuGame.Network.GetCharacterState());
            Controls.Add(OwnPlayerShop);
            _guildManager = MuGame.Network.GetGuildManager();
            GuildInfo = new GuildInfoWindow(_guildManager, MuGame.Network.GetCharacterState());
            Controls.Add(GuildInfo);
            GuildCreate = new GuildCreateWindow();
            Controls.Add(GuildCreate);
            var friendManager = MuGame.Network.GetFriendManager();
            FriendList = new FriendListWindow(friendManager);
            Controls.Add(FriendList);
            LetterRead = new LetterReadWindow(friendManager);
            Controls.Add(LetterRead);
            LetterCompose = new LetterComposeWindow(friendManager);
            Controls.Add(LetterCompose);
            Controls.Add(new LetterNotifierControl(friendManager));
            MiniGameScore = new MiniGameScoreWindow();
            Controls.Add(MiniGameScore);
            _friendManager = friendManager;
            _friendManager.FriendRequestReceived += OnFriendRequestReceived;
            _friendManager.ChatRoomOpened += OnChatRoomOpened;
            _friendManager.NewLetterReceived += OnNewLetterReceived;
            _friendManager.FriendCameOnline += OnFriendCameOnline;
            _guildManager.GuildMasterDialogRequested += OnGuildMasterDialogRequested;
            _guildManager.GuildJoinRequestReceived += OnGuildJoinRequestReceived;
            _guildManager.GuildCreationDialogRequested += OnGuildCreationDialogRequested;
            _windowCloseController = new GameSceneWindowCloseController(_inventoryControl, _logger);

            _moveCommandWindow = new MoveCommandWindow(MuGame.AppLoggerFactory, MuGame.Network);
            Controls.Add(_moveCommandWindow);
            _moveCommandWindow.MapWarpRequested += OnMapWarpRequested;

            _characterInfoWindow = new CharacterInfoWindowControl { X = 20, Y = 50, Visible = false };
            Controls.Add(_characterInfoWindow);
            _miniMap = new MiniMapControl(this);
            Controls.Add(_miniMap);
            _miniMapToggleButton = new MiniMapToggleButtonControl(_miniMap);
            Controls.Add(_miniMapToggleButton);
            _autoWalk = new AutoWalkController(this);
            _grindingSpotOverlay = new GrindingSpotOverlayControl(_autoWalk);
            Controls.Add(_grindingSpotOverlay);
            _grindingSpotWindow = new GrindingSpotWindow(this, _autoWalk);
            Controls.Add(_grindingSpotWindow);
            _partyPanel = new PartyPanelControl();
            Controls.Add(_partyPanel);

            _fpsLabel = new LabelControl
            {
                Text = "FPS: --",
                Align = ControlAlign.Top | ControlAlign.Right,
                FontSize = 10,
                TextColor = Color.LightGreen,
                Visible = false
            };
            Controls.Add(_fpsLabel);

            _pingLabel = new LabelControl
            {
                Text = "延迟: --",
                Align = ControlAlign.Top | ControlAlign.Right,
                FontSize = 10,
                TextColor = Color.White,
                Visible = false
            };
            Controls.Add(_pingLabel);
            ApplyTopRightStatsLayout();

            await MuGame.YieldToNextFrameAsync(
                "GameScene.BuildShell.Hud",
                MainThreadDispatcher.WorkPriority.High);

            // Phase 3: HUD and interaction controllers.
            var characterState = MuGame.Network.GetCharacterState();
            _pauseMenu = new PauseMenuControl();
            Controls.Add(_pauseMenu);

            _skillSelectionPanel = new Controls.UI.Game.Skills.SkillSelectionPanel();
            Controls.Add(_skillSelectionPanel);

            _modernHud = new ModernBottomHud(characterState, _skillSelectionPanel);
            Controls.Add(_modernHud);

            // Classic owns a separate HUD tree. The controls are created once and only their
            // visibility changes, so switching themes cannot leave either HUD underneath.
            _classicBottomBar = new BottomBarControl(characterState, _modernHud);
            _classicTouchActions = new TouchActionButtonsControl();
            _classicJoystick = new VirtualJoystickControl();
            _mobileHudLayoutEditor = new MobileHudLayoutEditorControl(_classicJoystick, _classicTouchActions);
            _classicSkillImprint = new SkillImprintControl(characterState, _modernHud);
            _classicPotionImprint = new PotionImprintControl(characterState, _modernHud);
            _classicTouchMenu = new TouchMenuControl
            {
                HotbarToHide = _classicTouchActions,
                ImprintPanel = _classicSkillImprint,
                PotionPanel = _classicPotionImprint
            };
            _nearbyNpcPrompt = new NearbyNpcPromptControl();
            Controls.Add(_classicBottomBar);
            Controls.Add(_classicTouchActions);
            Controls.Add(_classicJoystick);
            Controls.Add(_mobileHudLayoutEditor);
            Controls.Add(_nearbyNpcPrompt);
            Controls.Add(_classicSkillImprint);
            Controls.Add(_classicPotionImprint);
            Controls.Add(_classicTouchMenu);

            _masteryTree = new Controls.UI.Game.Skills.MasterSkillTreeControl();
            _classicMasteryTree = new MasteryTreeControl(characterState);
            Controls.Add(_masteryTree);
            Controls.Add(_classicMasteryTree);
            _equipmentDurabilityHud = new EquipmentDurabilityHud(characterState);
            Controls.Add(_equipmentDurabilityHud);
            _skillController = new GameSceneSkillController(
                this,
                _modernHud,
                _logger,
                _duelController.IsDuelAttackTarget);
            ApplyUiThemeVisibility();

            _currentLocationControl = new CurrentLocationControl(characterState);
            Controls.Add(_currentLocationControl);
            _activeBuffsPanel = new ActiveBuffsPanel(characterState, _currentLocationControl);
            Controls.Add(_activeBuffsPanel);

            _muHelper = new MuHelperController(this, characterState);
            _muHelperWindow = new MuHelperWindow(_muHelper);
            _xShopWindow = new Controls.UI.Game.XShop.XShopWindow(_muHelper);
            _marketWindow = new Controls.UI.Game.Market.MarketWindow();
            _muHelperBar = new MuHelperBarControl(
                _muHelper,
                _currentLocationControl,
                openSettings: () => _muHelperWindow.Toggle(),
                startOffLevel: () => _xShopWindow.PromptStartOfflineLeveling(),
                openXShop: () => _xShopWindow.Toggle(),
                openMarket: () => _marketWindow.Toggle(),
                openSpots: () => _grindingSpotWindow.Toggle());
            _equipmentDurabilityHud.TopBarBottomProvider = () =>
                Math.Max(
                    _currentLocationControl?.DisplayRectangle.Bottom ?? 0,
                    _muHelperBar?.DisplayRectangle.Bottom ?? 0);
            Controls.Add(_muHelperBar);
            Controls.Add(_muHelperWindow);
            Controls.Add(_xShopWindow);
            Controls.Add(_marketWindow);

            _partyWindow = new PartyWindow();
            Controls.Add(_partyWindow);

            _commandWindow = new CommandWindow(
                this,
                StartWhisperToPlayer,
                _duelController.OnDuelRequestedFromContextMenu);
            Controls.Add(_commandWindow);

            var duelHud = new DuelHudControl(characterState);
            Controls.Add(duelHud);
            Controls.Add(DevilSquareCountdownControl.Instance);

            await MuGame.YieldToNextFrameAsync(
                "GameScene.BuildShell.Controllers",
                MainThreadDispatcher.WorkPriority.High);

            // Phase 4: interaction controllers.
            _playerMenuController = new GameScenePlayerMenuController(
                this,
                StartWhisperToPlayer,
                _duelController.OnDuelRequestedFromContextMenu);
            _playerMenuController.Initialize();
            _objectEditorController = new GameSceneObjectEditorController(this, _logger);
            _objectEditorController.Initialize();
            _hotkeys = new GameSceneHotkeys(
                this,
                _pauseMenu,
                _playerMenuController,
                _moveCommandWindow,
                _inventoryControl,
                _characterInfoWindow,
                _miniMap,
                _chatInput,
                _chatLog,
                _objectEditorController,
                _logger);

            await MuGame.YieldToNextFrameAsync(
                "GameScene.BuildShell.LoadingInfrastructure",
                MainThreadDispatcher.WorkPriority.High);

            // Phase 5: complete the loading infrastructure prepared before scene activation.
            // The background and progress controls already exist, so no active frame can expose
            // only the cleared render target while this heavier shell is being assembled.
            _mapController = new GameSceneMapController(
                this,
                _modernHud,
                _loadingView,
                _chatLog,
                _chatInput,
                _mapListControl,
                DebugPanel,
                Cursor,
                _scopeImportController,
                _logger,
                _initialLoadingScreen);
            _initialLoadingScreen = null;
            _mapController.EnsureLoadingScreen();
            _chatController = new GameSceneChatController(_mapController, _duelController, _chatLog, _logger);
            _chatInput.MessageSendRequested += _chatController.OnChatMessageSendRequested;
            _uiPreloadController = new GameSceneUiPreloadController(this, _logger);

            await MuGame.YieldToNextFrameAsync(
                "GameScene.BuildShell.Ordering",
                MainThreadDispatcher.WorkPriority.High);

            // Phase 6: z-order changes are separated because BringToFront mutates the controls
            // collection and repeatedly recalculates ordering.
            _fpsLabel.BringToFront();
            _pingLabel.BringToFront();
            _chatInput.BringToFront();
            _modernHud.BringToFront();
            _classicBottomBar.BringToFront();
            _classicTouchActions.BringToFront();
            _classicJoystick.BringToFront();
            _nearbyNpcPrompt.BringToFront();
            _classicSkillImprint.BringToFront();
            _classicPotionImprint.BringToFront();
            _classicMasteryTree.BringToFront();
            _classicTouchMenu.BringToFront();
            _currentLocationControl.BringToFront();
            _activeBuffsPanel.BringToFront();
            _muHelperBar.BringToFront();
            _equipmentDurabilityHud.BringToFront();
            _miniMapToggleButton?.BringToFront();
            _xShopWindow.BringToFront();
            duelHud.BringToFront();
            DevilSquareCountdownControl.Instance.BringToFront();
            _pauseMenu.BringToFront();
            DebugPanel.BringToFront();
            Cursor.BringToFront();

            // Subscribe after the complete UI tree exists. ThemeChanged is synchronous, so
            // this makes control layout updates finish before the scene repositions dependent
            // controls such as the chat log and input box.
            UiThemeManager.ThemeChanged += HandleUiThemeChanged;
            if (MuGame.Network != null)
            {
                MuGame.Network.ConnectionStateChanged += HandleNetworkConnectionStateChanged;
                MuGame.Network.LogoutResponseReceived += HandleNetworkLogoutResponse;
                MuGame.Network.AutoReconnectStatusChanged += HandleAutoReconnectStatusChanged;
                MuGame.Network.AutoReconnectSucceeded += HandleAutoReconnectSucceeded;
                MuGame.Network.AutoReconnectFailed += HandleAutoReconnectFailed;
            }
            _sceneShellInitialized = true;
            Report("Game interface prepared.", 0.04f);

            // Optional assets are deliberately not awaited by the scene transition.
            _ = _uiPreloadController.StartPreloadAsync();
        }

        public GameScene() : this(GetCharacterInfoFromState())
        {
        }

        public override void AfterLoad()
        {
            base.AfterLoad();
            ApplyChatThemeLayout();
        }

        public GameScene((string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) characterInfo, NetworkManager networkManager)
            : this(characterInfo)
        {
            // Optionally store networkManager if needed in the future
        }

        private static (string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance) GetCharacterInfoFromState()
        {
            var state = MuGame.Network?.GetCharacterState();
            if (state != null)
            {
                return (state.Name ?? "Unknown", state.Class, state.Level, Array.Empty<byte>());
            }
            return ("Unknown", CharacterClassNumber.DarkKnight, 1, Array.Empty<byte>());
        }

        // ───────────────────── Content Loading (Progressive) ─────────────────────
        private void UpdateLoadProgress(string message, float progress)
        {
            if (MuGame.IsMainThread)
            {
                _mapController?.UpdateLoadProgress(message, progress);
                return;
            }

            MuGame.ScheduleOnMainThread(
                () => _mapController?.UpdateLoadProgress(message, progress),
                MainThreadDispatcher.WorkPriority.High,
                "GameScene.UpdateLoadProgress");
        }

        protected override async Task LoadSceneContentWithProgress(Action<string, float> progressCallback)
        {
            WorldControl worldInstance = null;
            try
            {
                UpdateLoadProgress("Initializing Game Scene...", 0.0f);

                var charState = MuGame.Network?.GetCharacterState();
                if (charState == null)
                {
                    UpdateLoadProgress("Error: CharacterState is null.", 1.0f);
                    _logger?.LogDebug("CharacterState is null in GameScene.Load, cannot proceed.");
                    _modernHud.Visible = false;
                    return;
                }

                // Phase 1: apply the small, data-only hero state.
                UpdateLoadProgress("Setting up hero info...", 0.05f);
                _hero.CharacterClass = _characterInfo.Class;
                _hero.Name = _characterInfo.Name;
                charState.UpdateCoreCharacterInfo(
                    charState.Id,
                    _characterInfo.Name,
                    _characterInfo.Class,
                    _characterInfo.Level,
                    charState.PositionX,
                    charState.PositionY,
                    charState.MapId);
                _hero.NetworkId = charState.Id;
                _hero.Location = new Vector2(charState.PositionX, charState.PositionY);
                if (_windowCloseController != null)
                {
                    _hero.PlayerMoved += _windowCloseController.OnHeroMoved;
                    _hero.PlayerTookDamage += _windowCloseController.OnHeroTookDamage;
                }

                Type initialWorldType = typeof(LorenciaWorld);
                if (MapWorldRegistry.TryGetValue((byte)charState.MapId, out Type mappedType))
                    initialWorldType = mappedType;
                else
                    _logger?.LogWarning("Unknown MapId {MapId}. Defaulting to Lorencia.", charState.MapId);

                await MuGame.YieldToNextFrameAsync(
                    $"GameScene.Load.CreateWorld.{initialWorldType.Name}",
                    MainThreadDispatcher.WorkPriority.Critical);

                // Phase 2: create a hidden world shell. Keeping it hidden prevents the renderer
                // from cold-starting terrain, culling and model buffers before loading completes.
                UpdateLoadProgress($"Creating world: {initialWorldType.Name}...", 0.20f);
                if (World != null)
                {
                    Controls.Remove(World);
                    World.Dispose();
                    World = null;
                }

                if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                    GC.Collect(2, GCCollectionMode.Optimized, blocking: false);

                worldInstance = (WorldControl)Activator.CreateInstance(initialWorldType);
                worldInstance.Visible = false;
                worldInstance.AudioSuppressed = true;
                Controls.Add(worldInstance);
                World = worldInstance;

                if (worldInstance is WalkableWorldControl walkable)
                {
                    walkable.Walker = _hero;
                    _scopeImportController?.EnsureWalkerNetworkId(walkable, charState.Id, "initial world shell");
                }

                _hero.World = worldInstance;

                await MuGame.YieldToNextFrameAsync(
                    $"GameScene.Load.InitializeWorld.{initialWorldType.Name}",
                    MainThreadDispatcher.WorkPriority.Critical);

                // Phase 3: initialize the hidden world. Any unavoidable cold I/O is now isolated
                // to a named transition phase and cannot be combined with hero publication.
                UpdateLoadProgress($"Loading world: {initialWorldType.Name}...", 0.30f);
                await worldInstance.Initialize();
                UpdateLoadProgress($"World {initialWorldType.Name} initialized.", 0.60f);

                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.HeroAssets",
                    MainThreadDispatcher.WorkPriority.Critical);

                // Phase 4: load the hero before adding it to the live object collection.
                UpdateLoadProgress("Loading hero assets...", 0.65f);
                if (_hero.Status == GameControlStatus.NonInitialized ||
                    _hero.Status == GameControlStatus.Initializing)
                {
                    await _hero.Load();
                }

                // Asset loading may complete on the thread pool. Marshal back before touching
                // model buffers and split prewarm from publication into separate frames.
                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.PrepareHero",
                    MainThreadDispatcher.WorkPriority.Critical);
                _scopeImportController?.EnsureHeroNetworkId(charState.Id, "after hero Load()");
                _hero.SnapToTerrainHeight(updateCamera: false);
                await _hero.PrepareGpuTexturesForFirstFrameAsync();
                _hero.PrepareRenderResourcesForFirstFrame();
                await CharacterSpawnEffect.PreloadAsync();

                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.PublishHero",
                    MainThreadDispatcher.WorkPriority.Critical);

                if (!worldInstance.Objects.Contains(_hero))
                {
                    worldInstance.Objects.Add(_hero);
                    CharacterSpawnEffect.Start(_hero);
                }
                if (worldInstance is WalkableWorldControl initializedWalkable)
                    _scopeImportController?.EnsureWalkerNetworkId(initializedWalkable, charState.Id, "after hero publication");

                // Phase 5: queue each scope category in a separate frame. Remote objects load
                // asynchronously and are published only after their own assets are ready.
                UpdateLoadProgress("Importing nearby players...", 0.80f);
                await (_scopeImportController?.ImportPendingRemotePlayersAsync() ?? Task.CompletedTask);
                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.ImportNpcsMonsters",
                    MainThreadDispatcher.WorkPriority.High);

                UpdateLoadProgress("Importing nearby NPCs and monsters...", 0.86f);
                await (_scopeImportController?.ImportPendingNpcsMonstersAsync() ?? Task.CompletedTask);
                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.ImportDroppedItems",
                    MainThreadDispatcher.WorkPriority.High);

                UpdateLoadProgress("Importing dropped items...", 0.90f);
                await (_scopeImportController?.ImportPendingDroppedItemsAsync() ?? Task.CompletedTask);

                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.PrepareVisibility",
                    MainThreadDispatcher.WorkPriority.High);

                // Build the first visibility snapshot while the loading screen is still active.
                // This moves the initial spatial/culling rebuild out of the first gameplay frame.
                await worldInstance.PrepareInitialRenderResourcesAsync(
                    "GameScene.Load.PrewarmModel");

                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.PreloadCombatAssets",
                    MainThreadDispatcher.WorkPriority.Low);
                UpdateLoadProgress("Preloading effects and sounds...", 0.96f);
                await PreloadCombatAssetsAsync();
                await MonsterHitEffect.PrewarmRenderingAsync(worldInstance);

                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.PrewarmCombatRendering",
                    MainThreadDispatcher.WorkPriority.Low);
                DamageTextObject.PrewarmRendering();

                await MuGame.YieldToNextFrameAsync(
                    "GameScene.Load.Finalize",
                    MainThreadDispatcher.WorkPriority.Critical);

                if (worldInstance is WalkableWorldControl finalWalkable)
                    _scopeImportController?.EnsureWalkerNetworkId(finalWalkable, charState.Id, "final verification");

                _mapController?.UpdateLoadProgress("Preparing first frame...", 0.99f);
                _ = QueueWorldActivationAfterLoadingFrame(() =>
                {
                    _hero.SnapToTerrainHeight();
                    worldInstance.Visible = true;
                    worldInstance.AudioSuppressed = false;
                    worldInstance.ApplyWorldAudio();
                    _modernHud.Visible = true;
                    _mapController?.UpdateLoadProgress("Game ready!", 1.0f);
                    ScheduleMapNameUpdateNextFrame("GameScene.UpdateInitialMapName");
                    _ = RefreshMiniMapAsync();
                }, "GameScene.ActivateInitialWorld");

                // Complete this nested async workflow outside the dispatcher action which ran
                // GameScene.Load.Finalize. This prevents parent scene-initialization continuations
                // from being charged to (and executed inside) the same frame-budgeted action.
                await Task.Yield();
            }
            finally
            {
                // Activation owns loading-screen cleanup. On failures there is no queued
                // activation, so release the loading UI immediately.
                if (_pendingWorldActivation == null)
                {
                    _initialWorldLoadInProgress = false;
                    _mapController?.DisposeLoadingScreen();
                    if (_loadingView != null)
                        _loadingView.Visible = false;
                }
            }
        }

        public override async Task Load()
        {
            // This method is called by BaseScene.Initialize() if LoadSceneContentWithProgress is not overridden,
            // OR if the overridden method calls base.Load().
            // For GameScene, we want the progressive loading, so we'll call it from here if this Load is hit.
            // However, with the new structure, InitializeWithProgressReporting should call LoadSceneContentWithProgress directly.
            // This is a fallback / ensures old paths might still work or for clarity.
            if (Status == GameControlStatus.Initializing) // Check if we are already in the new init flow
            {
                await LoadSceneContentWithProgress(UpdateLoadProgress);
            }
            else
            {
                // Fallback to old behavior or log a warning
                _logger?.LogDebug("GameScene.Load() called outside of InitializeWithProgressReporting flow. Consider refactoring.");
                await base.Load(); // Which is empty in BaseScene, then calls derived GameScene's old Load logic
            }
        }

        private async void OnMapWarpRequested(int mapIndex, string mapDisplayName)
        {
            _logger?.LogDebug($"Player requested warp to map index: {mapIndex}");
            var mapName = mapDisplayName;
            _chatLog.AddMessage("System", $"Warping to {mapName} (ID {mapIndex})...", MessageType.System);

            try
            {
                await MuGame.Network.SendWarpRequestAsync((ushort)mapIndex);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, $"Error sending warp request for map index {mapIndex}.");
                _chatLog.AddMessage("System", $"Error warping: {ex.Message}", MessageType.Error);
            }
        }

        // ─────────────────── Map Change Logic (Remains largely the same) ───────────────────
        public async Task ChangeMap([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type worldType)
        {
            if (_mapController != null)
            {
                await _mapController.ChangeMap(worldType);
            }
        }

        public async Task ChangeMap<T>() where T : WalkableWorldControl, new()
        {
            await ChangeMap(typeof(T));
        }

        // ─────────────────── Notification Handling ───────────────────
        public void ShowNotificationMessage(ServerMessage.MessageType messageType, string message)
        {
            _notificationController?.Enqueue(messageType, message);
        }

        // ─────────────────────────── Update Loop ───────────────────────────
        private void UpdateLowHealthHeartbeat(GameTime gameTime)
        {
            var state = MuGame.Network?.GetCharacterState();
            if (state == null || state.MaximumHealth == 0 || state.CurrentHealth == 0)
                return;

            if (state.CurrentHealth / (float)state.MaximumHealth >= 0.2f)
                return;

            double nowMs = gameTime.TotalGameTime.TotalMilliseconds;
            if (nowMs - _lastHeartbeatMs < HeartbeatIntervalMs)
                return;

            _lastHeartbeatMs = nowMs;
            SoundController.Instance.PlayBuffer("Sound/pHeartBeat.wav");
        }

        public override void Update(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready)
            {
                _mapController?.UpdateLoading(gameTime);
                SchedulePendingWorldActivation();
                return;
            }

            // Detect server disconnect immediately (even during map loading) and freeze local
            // gameplay so the client never keeps walking, attacking, or running MU Helper out of sync.
            var net = MuGame.Network;
            if (!_isDisconnectedFromServer &&
                !Client.Main.Diagnostics.StressHarness.Enabled &&
                net != null &&
                net.CurrentState == Core.Client.ClientConnectionState.Disconnected &&
                !net.IsIntentionalLogout)
            {
                TriggerUnexpectedDisconnect();
            }

            if (_isDisconnectedFromServer)
            {
                if (_disconnectBackdrop != null)
                {
                    _disconnectBackdrop.ControlSize = UiScaler.VirtualSize;
                    _disconnectBackdrop.ViewSize = UiScaler.VirtualSize;
                }

                // Keep BaseScene UI input & touch-to-mouse processing active so modal buttons work
                // on both PC and Android, while completely skipping all local gameplay updates.
                base.Update(gameTime);
                _hero?.StopMovement();
                _disconnectBackdrop?.BringToFront();
                _disconnectDialog?.BringToFront();
                Cursor?.BringToFront();

                if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Enter) &&
                    MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Enter))
                {
                    ReturnToLoginAfterDisconnect();
                }
                return;
            }

            if (_initialWorldLoadInProgress ||
                _mapController?.IsChangingWorld == true ||
                _pendingWorldActivation != null ||
                _initialWorldActivationCooldown ||
                World == null ||
                !World.Visible ||
                World.Status != GameControlStatus.Ready)
            {
                _mapController?.UpdateLoading(gameTime);
                SchedulePendingWorldActivation();

                // Self-healing guard: if no map transition or initial load is active anymore,
                // prevent a stale Visible=false or Initializing status from trapping the loading screen.
                if (!_initialWorldLoadInProgress &&
                    _mapController?.IsChangingWorld != true &&
                    _pendingWorldActivation == null &&
                    !_initialWorldActivationCooldown &&
                    World != null)
                {
                    if (World.Status == GameControlStatus.Ready && !World.Visible)
                    {
                        World.Visible = true;
                    }
                    else if (World.Status == GameControlStatus.Initializing &&
                             World.Terrain?.Status != GameControlStatus.Error)
                    {
                        _stuckWorldNotReadyElapsed += gameTime.ElapsedGameTime.TotalSeconds;
                        if (_stuckWorldNotReadyElapsed >= 3.0)
                        {
                            _stuckWorldNotReadyElapsed = 0;
                            World.ForceReadyAfterTimeout();
                            World.Visible = true;
                        }
                    }
                }
                else
                {
                    _stuckWorldNotReadyElapsed = 0;
                }
                return;
            }
            _stuckWorldNotReadyElapsed = 0;

            var currentKeyboardState = MuGame.Instance.Keyboard;
            var previousKeyboardState = MuGame.Instance.PrevKeyboard;

            Objects.Effects.Joints.SourceParticleWind.Update(FPSCounter.Instance.FPS_ANIMATION_FACTOR);
            base.Update(gameTime);
            if (Status != GameControlStatus.Ready)
                return;

            UpdateLowHealthHeartbeat(gameTime);

            long buffsStarted = UpdatePassProfiler.Start();
            if (_buffEffectController == null && MuGame.Network != null)
                _buffEffectController = new Client.Main.Effects.BuffEffectController(
                    MuGame.Network.GetBuffManager(), MuGame.AppLoggerFactory ?? NullLoggerFactory.Instance);
            MuGame.Network?.UpdateBuffs();
            _buffEffectController?.EnsureLocalManaShield(this, _hero.NetworkId);
            MuGame.Network?.GetCharacterState()?.ExpireActiveBuffs();
            _hotkeys?.HandleGlobal(currentKeyboardState, previousKeyboardState);
            if (!IsTextInputActive &&
                currentKeyboardState.IsKeyDown(Keys.X) &&
                previousKeyboardState.IsKeyUp(Keys.X))
            {
                _xShopWindow?.Toggle();
            }
            UpdatePassProfiler.AddGameBuffs(buffsStarted);

            long notificationsStarted = UpdatePassProfiler.Start();
            _notificationManager?.Update(gameTime);
            _notificationController?.ProcessPending();
            if (!_initialWorldLoadInProgress
                && (_loadingView == null || !_loadingView.Visible)
                && World?.Status == GameControlStatus.Ready
                && ChatMessageHandler.TryTakePendingOfflineReport(out string pendingOfflineReport))
            {
                MessageWindow.Show(pendingOfflineReport);
            }
            UpdatePassProfiler.AddGameNotifications(notificationsStarted);

            long scopeStarted = UpdatePassProfiler.Start();
            if (World is WalkableWorldControl walkableWorld)
                ScopeHandler.PumpNpcSpawnQueue(walkableWorld);
            Core.Client.CombatImpactSync.Pump(gameTime.TotalGameTime.TotalMilliseconds);
            UpdatePassProfiler.AddGameScopePump(scopeStarted);

            if (World == null || World.Status != GameControlStatus.Ready)
            {
                _playerMenuController?.ResetOnWorldUnavailable();
                _skillController?.ClearPending();
                _pendingBasicAttackTargetId = 0;
                Core.Client.CombatImpactSync.Clear();
                return;
            }

            long interactionStarted = UpdatePassProfiler.Start();
            var uiMouse = MuGame.Instance.UiMouseState;
            var prevUiMouse = MuGame.Instance.PrevUiMouseState;

            long playerMenuStarted = UpdatePassProfiler.Start();
            _playerMenuController?.Update(gameTime, currentKeyboardState, uiMouse, prevUiMouse);
            UpdatePassProfiler.AddGamePlayerMenu(playerMenuStarted);

            long skillUpdateStarted = UpdatePassProfiler.Start();
            _skillController?.Update();
            UpdatePendingBasicAttack();
            _muHelper?.Update(gameTime);
            _autoWalk?.Update(gameTime);
            UpdatePassProfiler.AddGameSkillUpdate(skillUpdateStarted);

            long attackInputStarted = UpdatePassProfiler.Start();
            bool leftDown = MuGame.Instance.Mouse.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftDown && MuGame.Instance.PrevMouseState.LeftButton == ButtonState.Released;
            bool rightDown = MuGame.Instance.Mouse.RightButton == ButtonState.Pressed;

            if (rightDown)
                _pendingBasicAttackTargetId = 0;

            // Handle attack clicks (and hold-to-attack / auto-chase) on monsters
            if (!IsMouseInputConsumedThisFrame &&
                !WorldHoverSystem.IsAltPressed() &&
                leftDown)
            {
                MonsterObject hoveredAttackMonster = WorldHoverSystem.FindBestLiveMonster(
                    World.VisibleObjects,
                    MuGame.Instance.MouseRay,
                    World);

                if (hoveredAttackMonster != null &&
                    Hero != null &&
                    !Hero.IsDead)
                {
                    MonsterObject.NoteCombatTarget(hoveredAttackMonster.NetworkId, primary: true);
                    if (Vector2.Distance(Hero.Location, hoveredAttackMonster.Location) <= Hero.GetAttackRangeTiles())
                    {
                        _autoWalk?.CancelFromManualInput();
                        if (Hero.Attack(hoveredAttackMonster))
                            _pendingBasicAttackTargetId = 0;
                        else
                            _pendingBasicAttackTargetId = hoveredAttackMonster.NetworkId;
                        SetMouseInputConsumed();
                    }
                    else if (leftJustPressed)
                    {
                        // Auto-chase into melee/bow range instead of ignoring the click
                        _autoWalk?.CancelFromManualInput();
                        _pendingBasicAttackTargetId = hoveredAttackMonster.NetworkId;
                        Hero.MoveTo(hoveredAttackMonster.Location);
                        SetMouseInputConsumed();
                    }
                }
                else if (leftJustPressed)
                {
                    _pendingBasicAttackTargetId = 0;
                }
            }

            // Handle attack clicks on players (duel opponent, PK mode, or Ctrl force-attack)
            if (!IsMouseInputConsumedThisFrame &&
                MouseHoverObject is PlayerObject targetPlayer &&
                CanAttackPlayer(targetPlayer) &&
                MuGame.Instance.Mouse.LeftButton == ButtonState.Pressed &&
                MuGame.Instance.PrevMouseState.LeftButton == ButtonState.Released) // Fresh press
            {
                if (Hero != null &&
                    !Hero.IsDead &&
                    !targetPlayer.IsDead &&
                    targetPlayer.World == World)
                {
                    Hero.Attack(targetPlayer);
                    SetMouseInputConsumed();
                }
            }

            UpdatePassProfiler.AddGameAttackInput(attackInputStarted);

            // Handle skill usage with right-click. These paths are measured independently so
            // the next runtime trace can identify packet/effect cold starts precisely.
            long rightClickSkillStarted = UpdatePassProfiler.Start();
            _skillController?.HandleRightClickSkillUsage();
            UpdatePassProfiler.AddGameRightClickSkill(rightClickSkillStarted);

            long hotkeysStarted = UpdatePassProfiler.Start();
            _hotkeys?.HandleInWorld(currentKeyboardState, previousKeyboardState);
            UpdatePassProfiler.AddGameHotkeys(hotkeysStarted);
            UpdatePassProfiler.AddGameInteraction(interactionStarted);

            long housekeepingStarted = UpdatePassProfiler.Start();
            // Update ping every 2 seconds (cheap: reads the passive walk/hit round-trip monitor)
            _pingTimer += gameTime.ElapsedGameTime.TotalSeconds;
            if (_pingTimer >= 2.0)
            {
                _pingTimer = 0;
                _ = UpdatePingAsync();
            }

            // Keep this separate from DebugPanel so it is always available.
            _fpsTimer += gameTime.ElapsedGameTime.TotalSeconds;
            if (_fpsTimer >= 0.25)
            {
                _fpsTimer = 0;
                UpdateFpsLabel();
            }
            UpdatePassProfiler.AddGameHousekeeping(housekeepingStarted);
        }

        internal void StartOrExecuteBasicAttack(MonsterObject target)
        {
            if (Hero == null || Hero.IsDead || target == null || target.IsDead || target.IsSummoned || target.IsTransformedPlayer)
                return;

            MonsterObject.NoteCombatTarget(target.NetworkId, primary: true);
            _autoWalk?.CancelFromManualInput();
            if (Hero.Attack(target))
                _pendingBasicAttackTargetId = 0;
            else
                _pendingBasicAttackTargetId = target.NetworkId;
        }

        private void UpdatePendingBasicAttack()
        {
            if (_pendingBasicAttackTargetId == 0)
                return;

            if (Hero == null || Hero.IsDead || World is not WalkableWorldControl world || _muHelper?.IsRunning == true)
            {
                _pendingBasicAttackTargetId = 0;
                return;
            }

            if (!world.TryGetWalkerById(_pendingBasicAttackTargetId, out var walker) ||
                walker is not MonsterObject target ||
                target.IsDead ||
                target.IsSummoned ||
                target.World != world)
            {
                _pendingBasicAttackTargetId = 0;
                return;
            }

            float dist = Vector2.Distance(Hero.Location, target.Location);
            if (dist <= Hero.GetAttackRangeTiles())
            {
                if (Hero.Attack(target))
                    _pendingBasicAttackTargetId = 0;
            }
            else if (!Hero.IsMoving)
            {
                Hero.MoveTo(target.Location);
            }
        }

        internal void ScheduleMapNameUpdateNextFrame(string actionName)
        {
            _ = UpdateMapNameNextFrameAsync(actionName);
        }

        internal Task RefreshMiniMapAsync()
        {
            return _miniMap != null && World != null
                ? _miniMap.LoadContentForWorld(World.WorldIndex)
                : Task.CompletedTask;
        }

        private async Task UpdateMapNameNextFrameAsync(string actionName)
        {
            await MuGame.YieldToNextFrameAsync(
                string.IsNullOrWhiteSpace(actionName) ? "GameScene.UpdateMapName" : actionName,
                MainThreadDispatcher.WorkPriority.High);
            _mapController?.UpdateMapName();
        }

        internal Task QueueWorldActivationAfterLoadingFrame(
            Action activation,
            string actionName,
            bool cleanupLoadingUi = true)
        {
            ArgumentNullException.ThrowIfNull(activation);
            if (_pendingWorldActivation != null)
            {
                _logger?.LogWarning("Replacing stale pending world activation '{OldName}' with '{NewName}'.",
                    _pendingWorldActivationName, actionName);
                _pendingWorldActivationCompletion?.TrySetResult(false);
                _pendingWorldActivation = null;
                _pendingWorldActivationCompletion = null;
                _pendingWorldActivationScheduled = false;
                _pendingWorldActivationCleansLoadingUi = false;
                _pendingWorldActivationName = null;
            }

            _pendingWorldActivation = activation;
            _pendingWorldActivationScheduled = false;
            _pendingWorldActivationCleansLoadingUi = cleanupLoadingUi;
            _pendingWorldActivationName = string.IsNullOrWhiteSpace(actionName)
                ? "GameScene.ActivateWorldAfterLoadingFrame"
                : actionName;
            _pendingWorldActivationCompletion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            return _pendingWorldActivationCompletion.Task;
        }

        internal void ClearPendingWorldActivation()
        {
            _pendingWorldActivationCompletion?.TrySetResult(false);
            _pendingWorldActivation = null;
            _pendingWorldActivationCompletion = null;
            _pendingWorldActivationScheduled = false;
            _pendingWorldActivationCleansLoadingUi = false;
            _pendingWorldActivationName = null;
        }

        private void SchedulePendingWorldActivation()
        {
            if (_pendingWorldActivation == null || _pendingWorldActivationScheduled)
                return;

            _pendingWorldActivationScheduled = true;
            MuGame.ScheduleOnMainThread(() =>
            {
                Action activation = _pendingWorldActivation;
                TaskCompletionSource<bool> completion = _pendingWorldActivationCompletion;
                try
                {
                    activation?.Invoke();
                    if (_pendingWorldActivationCleansLoadingUi)
                        _initialWorldActivationCooldown = true;
                    completion?.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    completion?.TrySetException(ex);
                    throw;
                }
                finally
                {
                    _pendingWorldActivation = null;
                    _pendingWorldActivationCompletion = null;
                    _pendingWorldActivationScheduled = false;
                    _pendingWorldActivationCleansLoadingUi = false;
                    _pendingWorldActivationName = null;
                }
            }, MainThreadDispatcher.WorkPriority.Critical, _pendingWorldActivationName);
        }

        // ─────────────────────────── Draw Loop ───────────────────────────
        internal bool IsLoadingWorld =>
            !_sceneShellInitialized ||
            _initialWorldLoadInProgress ||
            _mapController?.IsChangingWorld == true ||
            _pendingWorldActivation != null ||
            _initialWorldActivationCooldown ||
            World == null ||
            !World.Visible ||
            World.Status != GameControlStatus.Ready;

        private bool IsWorldReadyToDraw => !_initialWorldLoadInProgress &&
            _mapController?.IsChangingWorld != true && _pendingWorldActivation == null &&
            !_initialWorldActivationCooldown && World != null && World.Visible &&
            World.Status == GameControlStatus.Ready;

        internal void PrepareShadowMapForDraw()
        {
            if (_sceneShellInitialized && IsWorldReadyToDraw)
                World.PrepareShadowMapForDraw();
        }

        public override void Draw(GameTime gameTime)
        {
            if (!_sceneShellInitialized)
            {
                GraphicsDevice.Clear(new Color(12, 12, 20));

                var initialLoading = _initialLoadingScreen ?? _mapController?.LoadingScreen;
                if (_loadingView != null)
                {
                    _loadingView.Progress = initialLoading?.Progress ?? _loadingView.Progress;
                    _loadingView.StatusText = initialLoading?.Message ?? "Preparing game interface...";
                    _loadingView.Visible = true;
                    DrawLoadingView(_loadingView, gameTime);
                }
                return;
            }

            if (!IsWorldReadyToDraw)
            {
                GraphicsDevice.Clear(new Color(12, 12, 20));
                var loading = _mapController?.LoadingScreen;
                _loadingView.Progress = loading?.Progress ?? 0f;
                if (loading != null)
                {
                    _loadingView.StatusText = loading.Message ?? "Loading...";
                }
                else if (!string.IsNullOrEmpty(_mapController?.LastError))
                {
                    _loadingView.StatusText = $"Map error: {_mapController.LastError}";
                }
                else
                {
                    _loadingView.StatusText =
                        $"Loading... (W={World?.GetType().Name ?? "null"} S={World?.Status} V={World?.Visible} I={_initialWorldLoadInProgress} C={_mapController?.IsChangingWorld} A={_pendingWorldActivation != null})";
                }
                _loadingView.Visible = true;
                DrawLoadingView(_loadingView, gameTime);
                SchedulePendingWorldActivation();
                if (_initialWorldActivationCooldown && _pendingWorldActivation == null)
                {
                    _initialWorldActivationCooldown = false;
                    _initialWorldLoadInProgress = false;
                    _mapController?.DisposeLoadingScreen();
                    _loadingView.Visible = false;
                    // Signal server that initial world loading & first-frame handoff completed
                    // so the server can safely shorten its initial login loading protection window.
                    _ = MuGame.Network?.SendClientReadyAfterMapChangeAsync();
                    Client.Main.Controls.UI.Game.XShop.XShopState.Reset();
                    Client.Main.Controls.UI.Game.XShop.XShopWindow.RequestSyncFromServer();
                    Client.Main.Controls.UI.Game.Market.MarketClient.Reset();
                    Client.Main.Controls.UI.Game.Market.MarketClient.RequestAuthTokenFromServer(force: true);
                }
                return;
            }

            // BaseScene draws the world and then the UI. A preliminary UI pass is
            // overwritten by the world and repeats all inventory/HUD rendering work.
            base.Draw(gameTime);
        }

        protected override void DrawInterface(GameTime gameTime)
        {
            base.DrawInterface(gameTime);

            // Final top-most pass: draw dragged item previews above all UI windows
            using (new SpriteBatchScope(
                       GraphicsManager.Instance.Sprite,
                       SpriteSortMode.Deferred,
                       BlendState.AlphaBlend,
                       SamplerState.LinearClamp,
                       DepthStencilState.None,
                       transform: UiScaler.SpriteTransform))
            {
                var sprite = GraphicsManager.Instance.Sprite;
                DrawPvpLockOverlay(sprite);
                _inventoryControl?.DrawTopmostTooltip(sprite);
                _inventoryControl?._pickedItemRenderer?.Draw(sprite, gameTime);
                VaultControl.Instance?.DrawPickedPreview(sprite, gameTime);
                ChaosMixControl.Instance?.DrawPickedPreview(sprite, gameTime);
                TradeControl.Instance?.DrawPickedPreview(sprite, gameTime);
                DrawPerformanceOverlay(gameTime);
            }
        }

        private void DrawPerformanceOverlay(GameTime gameTime)
        {
            if (_fpsLabel?.Visible == true)
                _fpsLabel.Draw(gameTime);
            if (_pingLabel?.Visible == true)
                _pingLabel.Draw(gameTime);
        }

        private void DrawPvpLockOverlay(SpriteBatch sprite)
        {
            if (sprite == null || World == null || _hero == null)
                return;

            PlayerObject locked = null;
            if (LockedPvpTargetId != 0 && World.Players != null)
            {
                var players = World.Players;
                for (int i = 0; i < players.Count; i++)
                {
                    var p = players[i];
                    if (p != null && !p.IsDead && p.World == World && p.NetworkId == LockedPvpTargetId)
                    {
                        locked = p;
                        break;
                    }
                }
                if (locked == null)
                    LockedPvpTargetId = 0;
            }

            if (locked == null)
                return;

            var pixel = GraphicsManager.Instance.Pixel;
            var font = GraphicsManager.Instance.SmallFont ?? GraphicsManager.Instance.Font;
            if (pixel == null || font == null)
                return;

            // 1. World-projected crimson target marker around locked opponent's feet
            var cam = Graphics.Camera.Instance;
            if (cam != null)
            {
                Vector3 footWorld = locked.WorldPosition.Translation + new Vector3(0f, 0f, 12f);
                Vector3 projected = GraphicsDevice.Viewport.Project(
                    footWorld, cam.Projection, cam.View, Matrix.Identity);
                if (projected.Z is >= 0f and <= 1f)
                {
                    Point vp = UiScaler.ToVirtual(new Point((int)projected.X, (int)projected.Y));
                    var ringRect = new Rectangle(vp.X - 28, vp.Y - 12, 56, 24);
                    Color lockCol = new Color(255, 64, 64);
                    sprite.Draw(pixel, new Rectangle(ringRect.X, ringRect.Y, ringRect.Width, 2), lockCol * 0.9f);
                    sprite.Draw(pixel, new Rectangle(ringRect.X, ringRect.Bottom - 2, ringRect.Width, 2), lockCol * 0.9f);
                    sprite.Draw(pixel, new Rectangle(ringRect.X, ringRect.Y, 2, ringRect.Height), lockCol * 0.9f);
                    sprite.Draw(pixel, new Rectangle(ringRect.Right - 2, ringRect.Y, 2, ringRect.Height), lockCol * 0.9f);
                }
            }

            // 2. Top-center PK Lock Pill
            int dist = (int)MathF.Round(Vector2.Distance(_hero.Location, locked.Location));
            string label = Localization.Loc.IsChinese
                ? $"PK 锁定：{locked.Name}  ({dist}格)"
                : $"LOCKED: {locked.Name} ({dist}m)";
            const float scale = 0.72f;
            Vector2 sz = font.MeasureString(label) * scale;
            int pw = (int)sz.X + 28;
            int ph = 28;
            int px = (UiScaler.VirtualSize.X - pw) / 2;
            int py = 10;
            var pill = new Rectangle(px, py, pw, ph);
            sprite.Draw(pixel, pill, new Color(36, 8, 12) * 0.86f);
            sprite.Draw(pixel, new Rectangle(pill.X, pill.Y, pill.Width, 2), new Color(235, 65, 65));
            sprite.Draw(pixel, new Rectangle(pill.X, pill.Bottom - 1, pill.Width, 1), new Color(160, 40, 40));
            Vector2 tp = new(px + (pw - sz.X) / 2f, py + (ph - sz.Y) / 2f);
            sprite.DrawString(font, label, tp + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sprite.DrawString(font, label, tp, new Color(255, 215, 195), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }


        private Task PreloadCombatAssetsAsync()
        {
            // Move reflection-based skill effect discovery out of the first combat packet.
            SkillVisualEffectRegistry.Initialize();

            return Task.WhenAll(
                // Upload common impact textures while the loading screen is active, so
                // the first hit does not pay for decoding or creating GPU resources.
                MonsterHitEffect.PreloadAsync(),
                MonsterHitSparkEffect.PreloadAsync(),
                BloodStainEffect.PreloadAsync(),
                ArrowProjectileEffect.PreloadMonsterBombAsync(),
                BMDLoader.Instance.Prepare("Skill/Blizzard.bmd"),
                BMDLoader.Instance.Prepare("Skill/Circle01.bmd"),
                TextureLoader.Instance.PrepareAndGetTexture(MonsterFireRainEffect.FireTexturePath),
                SoundController.Instance.PreloadSoundAsync("Sound/eExplosion.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/eMeteorite.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/iron_attack1.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/mGoblinAttack1.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/mGoblinAttack2.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/pDropItem.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/pDropMoney.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/eGem.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/Jewel_Sound.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/pGetItem.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/pWalk(Grass).wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/pWalk(Snow).wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/pWalk(Soil).wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/pSwim.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/mHomord1.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/mHomordAttack1.wav"),
                SoundController.Instance.PreloadSoundAsync("Sound/mHomordDie.wav"));
        }

        private async Task UpdatePingAsync()
        {
            if (MuGame.Network == null)
                return;

            // Real game round-trip (walk/hit echo). The Aliyun security group drops ICMP,
            // so the System.Net ping is only a fallback.
            int? ping = Networking.LatencyMonitor.CurrentMs;
            if (!ping.HasValue)
            {
                // System.Net Ping may perform an expensive synchronous first-use setup. Keep that
                // work away from the game thread and only publish the final value through the
                // dispatcher.
                ping = await Task.Run(
                    async () => await MuGame.Network.PingServerAsync().ConfigureAwait(false))
                    .ConfigureAwait(false);
            }

            MuGame.ScheduleOnMainThread(() =>
            {
                if (_pingLabel == null)
                    return;

                if (ping == _lastPingValue)
                    return;

                _lastPingValue = ping;
                _pingLabel.Text = ping.HasValue ? $"延迟: {ping.Value} ms" : "延迟: -- (走动后显示)";
                _pingLabel.TextColor = !ping.HasValue ? Color.White
                    : ping.Value <= 80 ? Color.LightGreen
                    : ping.Value <= 150 ? Color.Gold
                    : Color.OrangeRed;
            });
        }

        private void UpdateFpsLabel()
        {
            if (_fpsLabel == null || !_fpsLabel.Visible)
                return;

            int fps = (int)FPSCounter.Instance.FPS_AVG;
            if (fps == _lastFpsValue)
                return;

            _lastFpsValue = fps;
            _fpsLabel.Text = $"FPS: {fps}";
        }

        private void StartWhisperToPlayer(string playerName)
        {
            if (string.IsNullOrWhiteSpace(playerName) || _chatInput == null)
            {
                return;
            }

            _chatInput.StartWhisperTo(playerName);
        }

        internal void SetWorldInternal(WorldControl world)
        {
            World = world;
        }

        internal void NotifyLocalSkillAnimation(ushort skillId)
        {
            _skillController?.NotifyLocalSkillAnimation(skillId);
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            ApplyTopRightStatsLayout();
            ApplyChatThemeLayout();
        }

        private void HandleUiThemeChanged(object sender, UiThemeChangedEventArgs e)
        {
            ApplyTopRightStatsLayout();
            ApplyChatThemeLayout();
            ApplyUiThemeVisibility();
        }

        private void ApplyTopRightStatsLayout()
        {
            bool classic = UiThemeManager.CurrentId == UiThemeId.Season6;
            int rightMargin = UiScaler.SafeInsetRight + (classic ? 146 : 14);
            if (_fpsLabel != null)
                _fpsLabel.Margin = new Margin { Top = 28, Right = rightMargin };
            if (_pingLabel != null)
                _pingLabel.Margin = new Margin { Top = 46, Right = rightMargin };
        }

        private void ApplyChatThemeLayout()
        {
            if (_chatLog == null || _chatInput == null)
                return;

            bool classic = !ChatUiTheme.UseModernLayout;
            bool mobile = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            if (mobile)
            {
                int leftInset = UiScaler.SafeInsetLeft + 18;
                _chatInput.X = Math.Max(leftInset, (UiScaler.VirtualSize.X - _chatInput.ViewSize.X) / 2);
                _chatInput.Y = Math.Max(80, UiScaler.VirtualSize.Y - _chatInput.ViewSize.Y - 122);
                // Anchor mobile chat/system log bottom-center above the skill bar (leaving top-left exclusively for Party).
                _chatLog.RefreshMobileLayout();
            }
            else if (classic)
            {
                int leftInset = UiScaler.SafeInsetLeft + 12;
                _chatLog.X = leftInset;
                _chatLog.Y = 58;
                _chatInput.X = leftInset;
                _chatInput.Y = UiScaler.VirtualSize.Y - UiThemeManager.Current.Metrics.ChatInputSize.Y - 8;
            }
            else
            {
                _chatLog.X = 5;
                _chatLog.Y = UiScaler.VirtualSize.Y - 160 - ChatInputBoxControl.CHATBOX_HEIGHT;
                _chatInput.X = 5;
                _chatInput.Y = UiScaler.VirtualSize.Y - 65 - ChatInputBoxControl.CHATBOX_HEIGHT;
            }
        }

        private void ApplyUiThemeVisibility()
        {
            UiThemeId currentTheme = UiThemeManager.CurrentId;
            bool classic = currentTheme == UiThemeId.Classic;
            bool mobileTouchOverlay = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
            bool showTouchControls = classic || mobileTouchOverlay;
            bool enteringTheme = !_uiThemeVisibilityInitialized || _lastAppliedUiTheme != currentTheme;
            bool pauseMenuWasVisible = _pauseMenu?.Visible == true;

            if (enteringTheme && classic)
            {
                _modernSkillSelectionWasVisible = _skillSelectionPanel?.Visible == true;
                _modernSkillSelectionWasInteractive = _skillSelectionPanel?.Interactive == true;
                _modernMasteryWasVisible = _masteryTree?.Visible == true;
                _modernMasteryWasInteractive = _masteryTree?.Interactive == true;
            }

            // Keep the Modern control alive as the shared quick-slot state owner, but never
            // let it draw or consume pointer input while Classic is active.
            if (_modernHud != null)
            {
                _modernHud.Visible = true;
                _modernHud.Interactive = !classic;
            }

            // Durability warnings belong to both themes; the control tightly sizes its own interactive strip.
            if (_equipmentDurabilityHud != null)
            {
                _equipmentDurabilityHud.Visible = true;
            }

            if (_skillSelectionPanel != null)
            {
                if (classic)
                {
                    _skillSelectionPanel.Visible = false;
                    _skillSelectionPanel.Interactive = false;
                }
                else
                {
                    bool restoreModernState = enteringTheme && _uiThemeVisibilityInitialized;
                    _skillSelectionPanel.Visible = restoreModernState
                        ? _modernSkillSelectionWasVisible
                        : _skillSelectionPanel.Visible;
                    _skillSelectionPanel.Interactive = restoreModernState
                        ? _modernSkillSelectionWasInteractive
                        : _skillSelectionPanel.Visible;
                }
            }
            if (_masteryTree != null)
            {
                if (classic)
                {
                    _masteryTree.Visible = false;
                    _masteryTree.Interactive = false;
                }
                else
                {
                    bool restoreModernState = enteringTheme && _uiThemeVisibilityInitialized;
                    _masteryTree.Visible = restoreModernState
                        ? _modernMasteryWasVisible
                        : _masteryTree.Visible;
                    _masteryTree.Interactive = restoreModernState
                        ? _modernMasteryWasInteractive
                        : _masteryTree.Visible;
                }
            }
            if (_classicMasteryTree != null && !classic)
            {
                _classicMasteryTree.Visible = false;
                _classicMasteryTree.Interactive = false;
            }

            if (_classicBottomBar != null)
            {
                _classicBottomBar.Visible = classic;
                _classicBottomBar.Interactive = classic;
            }
            if (_classicTouchActions != null)
            {
                _classicTouchActions.Visible = showTouchControls;
                _classicTouchActions.Interactive = showTouchControls;
                _classicTouchActions.MasterAlpha = showTouchControls ? 1f : 0f;
            }
            if (_classicJoystick != null)
            {
                _classicJoystick.Visible = showTouchControls;
                _classicJoystick.Interactive = showTouchControls;
            }
            if (_classicTouchMenu != null)
            {
                _classicTouchMenu.Visible = classic;
                _classicTouchMenu.Interactive = classic;
                if (!classic)
                    _classicTouchMenu.Close();
            }
            if (_classicSkillImprint != null)
            {
                if (!classic)
                {
                    _classicSkillImprint.Visible = false;
                    _classicSkillImprint.Interactive = false;
                }
                else
                {
                    _classicSkillImprint.Interactive = _classicSkillImprint.Visible;
                }
            }
            if (_classicPotionImprint != null)
            {
                if (!classic)
                {
                    _classicPotionImprint.Visible = false;
                    _classicPotionImprint.Interactive = false;
                }
                else
                {
                    _classicPotionImprint.Interactive = _classicPotionImprint.Visible;
                }
            }

            if (classic)
            {
                if (Status == GameControlStatus.Ready)
                    _ = EnsureClassicAssetsAsync();
                _classicBottomBar?.BringToFront();
                _classicTouchActions?.BringToFront();
                _classicJoystick?.BringToFront();
                _classicSkillImprint?.BringToFront();
                _classicPotionImprint?.BringToFront();
                _classicMasteryTree?.BringToFront();
                _classicTouchMenu?.BringToFront();
                _equipmentDurabilityHud?.BringToFront();
                _chatLog?.BringToFront();
                _chatInput?.BringToFront();
            }
            else if (mobileTouchOverlay)
            {
                if (Status == GameControlStatus.Ready)
                    _ = EnsureMobileTouchAssetsAsync();
                _classicTouchActions?.BringToFront();
                _classicJoystick?.BringToFront();
                _equipmentDurabilityHud?.BringToFront();
                _chatLog?.BringToFront();
                _chatInput?.BringToFront();
            }

            // The theme option lives inside the pause menu. Reordering the replacement HUD
            // must not put it above an already open settings/modal surface.
            if (pauseMenuWasVisible)
                _pauseMenu?.BringToFront();

            _lastAppliedUiTheme = currentTheme;
            _uiThemeVisibilityInitialized = true;
        }

        private async Task EnsureMobileTouchAssetsAsync()
        {
            try
            {
                await Task.WhenAll(
                    _classicTouchActions?.Load() ?? Task.CompletedTask,
                    _classicJoystick?.Load() ?? Task.CompletedTask);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to load mobile touch overlay assets.");
            }
        }

        private async Task EnsureClassicAssetsAsync()
        {
            try
            {
                await Task.WhenAll(
                    _classicBottomBar?.Load() ?? Task.CompletedTask,
                    _classicTouchActions?.Load() ?? Task.CompletedTask,
                    _classicJoystick?.Load() ?? Task.CompletedTask,
                    _classicSkillImprint?.Load() ?? Task.CompletedTask,
                    _classicPotionImprint?.Load() ?? Task.CompletedTask,
                    _classicMasteryTree?.Load() ?? Task.CompletedTask,
                    _classicTouchMenu?.Load() ?? Task.CompletedTask);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Classic UI asset warm-up failed; controls will use procedural fallbacks.");
            }
        }

        /// <summary>Guild master NPC dialog (0x54), as UIGuildMaster.cpp: proceed to the creation window or cancel.</summary>
        private void OnGuildMasterDialogRequested()
        {
            var service = MuGame.Network?.GetCharacterService();
            if (service == null) return;
            RequestDialog.Show(
                Localization.Loc.IsChinese ? "是否要创建战盟？" : "Do you want to create a guild?",
                onAccept: () => _ = AcceptGuildMasterDialogAsync(service),
                onReject: () => _ = service.SendGuildMasterAnswerAsync(false));
        }

        /// <summary>
        /// Answers the Guild Master NPC dialog directly; server handles state transition atomically.
        /// </summary>
        private static async System.Threading.Tasks.Task AcceptGuildMasterDialogAsync(Client.Main.Networking.Services.CharacterService service)
        {
            await service.SendGuildMasterAnswerAsync(true);
        }

        private void OnGuildCreationDialogRequested() => GuildCreate?.Show();

        /// <summary>GuildJoinRequest (0x50): another player asks to join the own guild.</summary>
        private void OnGuildJoinRequestReceived(ushort requesterId, string requesterName)
        {
            var service = MuGame.Network?.GetCharacterService();
            if (service == null) return;
            RequestDialog.Show(
                Localization.Loc.IsChinese ? $"{requesterName} 申请加入你的战盟，是否同意？" : $"{requesterName} wants to join your guild.",
                onAccept: () => _ = service.SendGuildJoinResponseAsync(true, requesterId),
                onReject: () => _ = service.SendGuildJoinResponseAsync(false, requesterId));
        }

        private readonly System.Collections.Generic.List<ChatRoomWindow> _chatRooms = new();

        private void OnFriendRequestReceived(string requester)
        {
            var service = MuGame.Network?.GetCharacterService();
            if (service == null) return;
            RequestDialog.Show(
                $"{requester} wants to add you as a friend.",
                onAccept: () => _ = service.SendFriendAddResponseAsync(true, requester),
                onReject: () => _ = service.SendFriendAddResponseAsync(false, requester));
        }

        private void OnChatRoomOpened(Client.Main.Core.Client.ChatRoomInvite invite)
            => OpenChatRoom(invite.Host, invite.RoomId, invite.Token, invite.FriendName);

        // Original alert sounds (ZzzOpenData.cpp: SOUND_FRIEND_MAIL_ALERT / SOUND_FRIEND_LOGIN_ALERT).
        private void OnNewLetterReceived(Client.Main.Core.Client.LetterEntry letter)
            => SoundController.Instance.PlayBuffer("Sound/iFMailAlert.wav");

        private void OnFriendCameOnline(string name)
            => SoundController.Instance.PlayBuffer("Sound/iFLogInAlert.wav");

        /// <summary>
        /// ChatRoomConnectionInfo (0xCA): connects to the chat server and opens a chat window for the room
        /// (or shows the existing one).
        /// </summary>
        internal async void OpenChatRoom(string host, ushort roomId, uint token, string friendName)
        {
            _chatRooms.RemoveAll(w => w.Status == Models.GameControlStatus.Disposed || w.Parent == null);
            foreach (var existing in _chatRooms)
            {
                if (existing.RoomId == roomId)
                {
                    existing.Show();
                    return;
                }
            }

            var session = new Client.Main.Networking.ChatRoomSession(MuGame.AppLoggerFactory, roomId, token, friendName);
            string ownName = MuGame.Network?.GetCharacterState()?.Name ?? string.Empty;
            var window = new ChatRoomWindow(session, ownName);
            Controls.Add(window);
            _chatRooms.Add(window);
            window.Show();

            if (!await session.ConnectAsync(host))
                ChatLog?.AddMessage("System", $"Could not connect to the chat server ({host}).", Models.MessageType.Error);
        }

        internal async Task SyncPendingScopeAfterReconnectAsync()
        {
            var charState = MuGame.Network?.GetCharacterState();
            if (charState != null)
            {
                _scopeImportController?.EnsureHeroNetworkId(charState.Id, "AutoReconnect");
                if (World is WalkableWorldControl walkable)
                    _scopeImportController?.EnsureWalkerNetworkId(walkable, charState.Id, "AutoReconnect");
            }

            if (_scopeImportController != null)
            {
                await _scopeImportController.ImportPendingRemotePlayersAsync();
                await _scopeImportController.ImportPendingNpcsMonstersAsync();
                await _scopeImportController.ImportPendingDroppedItemsAsync();
            }
        }

        private void HandleNetworkConnectionStateChanged(object sender, Core.Client.ClientConnectionState newState)
        {
            if (newState != Core.Client.ClientConnectionState.Disconnected)
                return;
            if (Client.Main.Diagnostics.StressHarness.Enabled)
                return;
            if (MuGame.Network?.IsIntentionalLogout == true || MuGame.Network?.IsAppExiting == true)
                return;
            if (_isDisconnectedFromServer || MuGame.Network?.IsAutoReconnecting == true)
                return;
            if (!ReferenceEquals(MuGame.Instance?.ActiveScene, this))
                return;

            MuGame.ScheduleOnMainThread(TriggerUnexpectedDisconnect, MainThreadDispatcher.WorkPriority.Critical, "GameScene.Disconnect");
        }

        private void TriggerUnexpectedDisconnect()
        {
            if (_isDisconnectedFromServer || !ReferenceEquals(MuGame.Instance?.ActiveScene, this))
                return;

            _isDisconnectedFromServer = true;
            _wasMuHelperRunningBeforeDisconnect = _muHelper?.IsRunning == true;
            _muHelper?.Stop();
            _hero?.StopMovement();
            _skillController?.ClearPending();
            CloseSessionBoundWindowsOnDisconnect();
            _scopeImportController?.ClearRemoteScopeObjectsForReconnect();
            if (World != null)
                World.Interactive = false;
            if (MuGame.Network != null)
                MuGame.Network.GetCharacterState().IsInGame = false;

            if (_disconnectBackdrop == null)
            {
                _disconnectBackdrop = new DisconnectBackdropControl
                {
                    Interactive = true,
                    AutoViewSize = false,
                    ControlSize = UiScaler.VirtualSize,
                    ViewSize = UiScaler.VirtualSize,
                    BackgroundColor = new Color(0, 0, 0, 150),
                    Visible = true
                };
                Controls.Add(_disconnectBackdrop);
            }
            _disconnectBackdrop.BringToFront();

            bool canAutoReconnect = MuGame.Network?.CanAutoReconnect == true;
            string msg = canAutoReconnect
                ? (Localization.Loc.IsChinese
                    ? "网络波动断开，正在自动重新连接服务器...\n重连成功后将原地回到当前角色（挂机状态将自动恢复）。\n\n也可点击「返回登录」手动切换账号，或「退出游戏」。"
                    : "Connection interrupted. Automatically reconnecting...\nYour character and AFK state will resume automatically.")
                : (Localization.Loc.IsChinese
                    ? "与服务器断开连接。\n已停止本地角色行动与挂机，避免数据不同步。\n\n请选择「重新连接」返回登录界面，或「退出游戏」。"
                    : "Disconnected from server.\nLocal gameplay has been paused to prevent desync.\n\nChoose Reconnect or Exit.");
            string acceptLabel = canAutoReconnect
                ? (Localization.Loc.IsChinese ? "返回登录" : "Login Screen")
                : (Localization.Loc.IsChinese ? "重新连接" : "Reconnect");
            string cancelLabel = Localization.Loc.IsChinese ? "退出游戏" : "Exit";

            _disconnectDialog = RequestDialog.Show(
                msg,
                onAccept: () =>
                {
                    MuGame.Network?.CancelAutoReconnect();
                    ReturnToLoginAfterDisconnect();
                },
                onReject: () =>
                {
                    MuGame.Network?.CancelAutoReconnect();
                    MuGame.QuitApplication();
                },
                acceptText: acceptLabel,
                rejectText: cancelLabel);
            _disconnectDialog?.BringToFront();
            Cursor?.BringToFront();

            if (canAutoReconnect)
            {
                MuGame.Network.StartAutoReconnect();
            }
        }

        protected override bool OnGroundLeftPress(Point uiMousePosition)
        {
            if (_isDisconnectedFromServer || _initialWorldLoadInProgress)
                return false;

            if (_mobileHudLayoutEditor?.Visible == true)
                return false;

            // Preserve item-drop-to-ground gesture whenever the player is dragging an item.
            if (InventoryControl.Instance?.GetDraggedItem() != null ||
                VaultControl.Instance?.GetDraggedItem() != null ||
                ChaosMixControl.Instance?.GetDraggedItem() != null)
                return false;

            return CloseOpenDialogsOnGroundTap();
        }

        private bool CloseOpenDialogsOnGroundTap()
        {
            bool closedAny = false;
            bool needCloseNpcOnServer = false;

            // 1. Dynamic DialogControl overlays (MessageWindow, RequestDialog, etc.) except active disconnect modal
            var snapshot = Controls.GetSnapshot();
            for (int i = snapshot.Count - 1; i >= 0; i--)
            {
                var ctrl = snapshot[i];
                if (ctrl == null || !ctrl.Visible || ReferenceEquals(ctrl, _disconnectDialog))
                    continue;

                if (ctrl is DialogControl dialog)
                {
                    dialog.Close();
                    closedAny = true;
                }
                else if (ctrl is ObjectSelectionDialog objDialog)
                {
                    objDialog.Hide();
                    closedAny = true;
                }
                else if (ctrl is BlendingEditorControl blendEditor)
                {
                    blendEditor.Hide();
                    closedAny = true;
                }
                else if (ctrl is PlayerContextMenu contextMenu)
                {
                    contextMenu.Visible = false;
                    closedAny = true;
                }
            }

            // 2. NPC / Economy / Trade windows (properly notify server so dialog lock never sticks)
            if (NpcShopControl.Instance?.Visible == true)
            {
                NpcShopControl.Instance.Visible = false;
                needCloseNpcOnServer = true;
                closedAny = true;
            }

            if (VaultControl.Instance?.Visible == true)
            {
                VaultControl.Instance.CloseWindow();
                needCloseNpcOnServer = true;
                closedAny = true;
            }

            if (ChaosMixControl.Instance?.Visible == true)
            {
                // CloseWindow returns false (with a warning) if items remain inside the Chaos Box;
                // still consume the ground tap so the player doesn't walk away unintentionally.
                ChaosMixControl.Instance.CloseWindow();
                closedAny = true;
            }

            if (TradeControl.Instance?.Visible == true)
            {
                TradeControl.Instance.Hide();
                var svc = MuGame.Network?.GetCharacterService();
                if (svc != null)
                    _ = svc.SendTradeCancelAsync();
                closedAny = true;
            }

            if (QuestDialogControl.Instance?.Visible == true)
            {
                QuestDialogControl.Instance.Close();
                needCloseNpcOnServer = true;
                closedAny = true;
            }

            if (DevilSquareEnterControl.Instance?.Visible == true)
            {
                DevilSquareEnterControl.Instance.CloseWindow();
                needCloseNpcOnServer = true;
                closedAny = true;
            }

            if (BloodCastleEnterControl.Instance?.Visible == true)
            {
                BloodCastleEnterControl.Instance.CloseWindow();
                needCloseNpcOnServer = true;
                closedAny = true;
            }

            if (BloodCastleResultControl.Instance?.Visible == true)
            {
                BloodCastleResultControl.Instance.CloseWindow();
                closedAny = true;
            }

            if (PlayerShop?.Visible == true)
            {
                PlayerShop.CloseShop();
                closedAny = true;
            }

            if (OwnPlayerShop?.Visible == true)
            {
                OwnPlayerShop.Hide();
                closedAny = true;
            }

            // 3. Character, Bag, Helper, Shop, Market, Warp, Social & Skill panels
            if (_inventoryControl?.Visible == true)
            {
                _inventoryControl.Hide();
                closedAny = true;
            }

            if (_characterInfoWindow?.Visible == true)
            {
                _characterInfoWindow.HideWindow();
                closedAny = true;
            }

            if (_muHelperWindow?.Visible == true)
            {
                _muHelperWindow.Hide();
                closedAny = true;
            }

            if (_xShopWindow?.Visible == true)
            {
                _xShopWindow.Hide();
                closedAny = true;
            }

            if (_marketWindow?.Visible == true)
            {
                _marketWindow.Hide();
                closedAny = true;
            }

            if (_moveCommandWindow?.Visible == true)
            {
                _moveCommandWindow.Visible = false;
                closedAny = true;
            }

            if (_grindingSpotWindow?.Visible == true)
            {
                _grindingSpotWindow.Hide();
                closedAny = true;
            }

            if (_commandWindow?.Visible == true)
            {
                _commandWindow.Hide();
                closedAny = true;
            }

            if (_partyWindow?.Visible == true)
            {
                _partyWindow.Hide();
                closedAny = true;
            }

            if (_mapListControl?.Visible == true)
            {
                _mapListControl.Visible = false;
                closedAny = true;
            }

            if (GuildInfo?.Visible == true)
            {
                GuildInfo.Hide();
                closedAny = true;
            }

            if (GuildCreate?.Visible == true)
            {
                GuildCreate.Hide();
                closedAny = true;
            }

            if (FriendList?.Visible == true)
            {
                FriendList.Visible = false;
                closedAny = true;
            }

            if (LetterRead?.Visible == true)
            {
                LetterRead.Visible = false;
                closedAny = true;
            }

            if (LetterCompose?.Visible == true)
            {
                LetterCompose.Visible = false;
                closedAny = true;
            }

            if (MiniGameScore?.Visible == true)
            {
                MiniGameScore.Visible = false;
                closedAny = true;
            }

            if (_masteryTree?.Visible == true)
            {
                _masteryTree.Visible = false;
                _masteryTree.Interactive = false;
                closedAny = true;
            }

            if (_classicMasteryTree?.Visible == true)
            {
                _classicMasteryTree.Visible = false;
                closedAny = true;
            }

            if (_skillSelectionPanel?.Visible == true)
            {
                _skillSelectionPanel.Close();
                closedAny = true;
            }

            if (_classicSkillImprint?.Visible == true)
            {
                _classicSkillImprint.Visible = false;
                closedAny = true;
            }

            if (_classicPotionImprint?.Visible == true)
            {
                _classicPotionImprint.Visible = false;
                closedAny = true;
            }

            if (_chatInput?.Visible == true)
            {
                _chatInput.Hide();
                closedAny = true;
            }

            if (needCloseNpcOnServer)
            {
                var charSvc = MuGame.Network?.GetCharacterService();
                if (charSvc != null && !charSvc.IsElfBuffSequenceInProgress)
                {
                    _ = charSvc.SendCloseNpcRequestAsync();
                }
            }

            if (closedAny)
            {
                if (FocusControl != null)
                {
                    FocusControl.OnBlur();
                    FocusControl = null;
                }
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }

            return closedAny;
        }

        private void CloseSessionBoundWindowsOnDisconnect()
        {
            try
            {
                if (VaultControl.Instance?.Visible == true)
                    VaultControl.Instance.CloseWindow();
                if (NpcShopControl.Instance?.Visible == true)
                    NpcShopControl.Instance.Visible = false;
                if (ChaosMixControl.Instance?.Visible == true)
                    ChaosMixControl.Instance.CloseWindow();
                if (TradeControl.Instance?.Visible == true)
                    TradeControl.Instance.Hide();
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Ignored error closing session-bound windows on disconnect.");
            }
        }

        private void HandleAutoReconnectStatusChanged(object sender, string statusMessage)
        {
            if (!_isDisconnectedFromServer || !ReferenceEquals(MuGame.Instance?.ActiveScene, this))
                return;
            if (_disconnectDialog == null || _disconnectDialog.Status == GameControlStatus.Disposed)
                return;

            string suffix = Localization.Loc.IsChinese
                ? "\n\n连接恢复后将自动回到当前角色（若刚才在挂机将自动恢复）。\n也可点击「返回登录」手动切换账号。"
                : "\n\nWill automatically resume in-place once connected.";
            _disconnectDialog.Text = statusMessage + suffix;
            _disconnectDialog.BringToFront();
            Cursor?.BringToFront();
        }

        private void HandleAutoReconnectSucceeded(object sender, EventArgs e)
        {
            if (!ReferenceEquals(MuGame.Instance?.ActiveScene, this))
                return;

            bool resumeMuHelper = _wasMuHelperRunningBeforeDisconnect;
            _wasMuHelperRunningBeforeDisconnect = false;
            _isDisconnectedFromServer = false;
            _returnToLoginOnDisconnectTriggered = false;

            if (_disconnectDialog != null)
            {
                try { _disconnectDialog.Close(); } catch { }
                _disconnectDialog = null;
            }

            if (_disconnectBackdrop != null)
            {
                Controls.Remove(_disconnectBackdrop);
                _disconnectBackdrop.Dispose();
                _disconnectBackdrop = null;
            }

            if (World != null)
                World.Interactive = true;
            if (MuGame.Network != null)
                MuGame.Network.GetCharacterState().IsInGame = true;

            string okMsg = Localization.Loc.IsChinese
                ? (resumeMuHelper ? "已自动重新连接服务器，正在恢复自动挂机！" : "已自动重新连接服务器！")
                : "Automatically reconnected to server!";
            _notificationController?.Enqueue(ServerMessage.MessageType.GoldenCenter, okMsg);
            _chatLog?.AddMessage(Localization.Loc.IsChinese ? "系统" : "System", okMsg, MessageType.System);

            if (resumeMuHelper)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(900).ConfigureAwait(false);
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        if (_isDisconnectedFromServer || !ReferenceEquals(MuGame.Instance?.ActiveScene, this))
                            return;
                        if (_muHelper != null && !_muHelper.IsRunning && _hero != null && !_hero.IsDead)
                        {
                            _muHelper.Start();
                        }
                    }, MainThreadDispatcher.WorkPriority.Normal, "GameScene.AutoResumeMuHelper");
                });
            }
        }

        private void HandleAutoReconnectFailed(object sender, string reason)
        {
            if (!_isDisconnectedFromServer || !ReferenceEquals(MuGame.Instance?.ActiveScene, this))
                return;
            if (_disconnectDialog != null && _disconnectDialog.Status != GameControlStatus.Disposed)
            {
                _disconnectDialog.Text = reason;
                _disconnectDialog.BringToFront();
                Cursor?.BringToFront();
            }
        }

        private sealed class DisconnectBackdropControl : UIControl
        {
            public override bool OnClick() => true;
        }

        private void HandleNetworkLogoutResponse(object sender, MUnique.OpenMU.Network.Packets.LogOutType type)
        {
            if (type != MUnique.OpenMU.Network.Packets.LogOutType.CloseGame || _isDisconnectedFromServer)
                return;
            if (MuGame.Network?.IsAppExiting == true)
                return;

            MuGame.ScheduleOnMainThread(() =>
            {
                if (_isDisconnectedFromServer || Status == GameControlStatus.Disposed)
                    return;

                _isDisconnectedFromServer = true;
                _muHelper?.Stop();
                _hero?.StopMovement();

                if (_disconnectBackdrop == null)
                {
                    _disconnectBackdrop = new DisconnectBackdropControl
                    {
                        Interactive = true,
                        AutoViewSize = false,
                        X = 0,
                        Y = 0,
                        ControlSize = UiScaler.VirtualSize,
                        ViewSize = UiScaler.VirtualSize,
                        BackgroundColor = new Color(6, 8, 14, 175)
                    };
                    Controls.Add(_disconnectBackdrop);
                }
                _disconnectBackdrop.BringToFront();

                _disconnectDialog = RequestDialog.Show(
                    "已成功开启服务端离线挂机！\n角色将继续在服务器自动打怪升级。\n\n点击「切换账号」返回登录界面，可继续登录第 2、3 个账号（单台手机最多同时挂 3 个号）。",
                    onAccept: ReturnToLoginAfterDisconnect,
                    onReject: ReturnToLoginAfterDisconnect,
                    acceptText: "切换账号",
                    rejectText: "返回登录");
                _disconnectDialog?.BringToFront();
                Cursor?.BringToFront();
            }, MainThreadDispatcher.WorkPriority.Critical, "GameScene.OffLevelLogout");
        }

        private void ReturnToLoginAfterDisconnect()
        {
            if (_returnToLoginOnDisconnectTriggered)
                return;
            _returnToLoginOnDisconnectTriggered = true;
            Networking.QuickLoginHelper.SuppressAutoLogin();
            MuGame.Network?.ClearAutoReconnectSession();
            _disconnectDialog = null;
            if (_disconnectBackdrop != null)
            {
                Controls.Remove(_disconnectBackdrop);
                _disconnectBackdrop.Dispose();
                _disconnectBackdrop = null;
            }

            try
            {
                var net = MuGame.Network;
                if (net != null && !net.IsConnected)
                {
                    _ = net.ConnectToConnectServerAsync();
                }
            }
            catch { }

            MuGame.Instance.ChangeScene<LoginScene>();
        }

        public override void Dispose()
        {
            _muHelper?.Stop();
            _autoWalk?.Dispose();
            _pendingBasicAttackTargetId = 0;
            Core.Client.CombatImpactSync.Clear();
            _buffEffectController?.Dispose();
            _buffEffectController = null;
            UiThemeManager.ThemeChanged -= HandleUiThemeChanged;
            if (MuGame.Network != null)
            {
                MuGame.Network.CancelAutoReconnect();
                MuGame.Network.ConnectionStateChanged -= HandleNetworkConnectionStateChanged;
                MuGame.Network.LogoutResponseReceived -= HandleNetworkLogoutResponse;
                MuGame.Network.AutoReconnectStatusChanged -= HandleAutoReconnectStatusChanged;
                MuGame.Network.AutoReconnectSucceeded -= HandleAutoReconnectSucceeded;
                MuGame.Network.AutoReconnectFailed -= HandleAutoReconnectFailed;
            }
            if (_friendManager != null)
            {
                _friendManager.FriendRequestReceived -= OnFriendRequestReceived;
                _friendManager.ChatRoomOpened -= OnChatRoomOpened;
                _friendManager.NewLetterReceived -= OnNewLetterReceived;
                _friendManager.FriendCameOnline -= OnFriendCameOnline;
            }
            foreach (var room in _chatRooms.ToArray())
                room.Hide();
            if (_guildManager != null)
            {
                _guildManager.GuildMasterDialogRequested -= OnGuildMasterDialogRequested;
                _guildManager.GuildJoinRequestReceived -= OnGuildJoinRequestReceived;
                _guildManager.GuildCreationDialogRequested -= OnGuildCreationDialogRequested;
            }
            _pendingWorldActivation = null;
            _pendingWorldActivationScheduled = false;
            _initialWorldActivationCooldown = false;
            _pendingWorldActivationCompletion?.TrySetCanceled();
            _pendingWorldActivationCompletion = null;

            if (_hero != null)
            {
                if (_windowCloseController != null)
                {
                    _hero.PlayerMoved -= _windowCloseController.OnHeroMoved;
                    _hero.PlayerTookDamage -= _windowCloseController.OnHeroTookDamage;
                }
            }
            base.Dispose();
        }
    }
}

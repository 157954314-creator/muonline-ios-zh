using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Client.Main;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Networking;
using Client.Main.Models;
using Client.Main.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;
using MUnique.OpenMU.Network.Packets.ServerToClient;

namespace Client.Main.Controls.UI.Game.Trade
{
    /// <summary>
    /// Player-to-player trade window with two 8x4 grids (partner + player).
    /// </summary>
    public class TradeControl : UIControl, IKeyboardCapture
    {
        // ═══════════════════════════════════════════════════════════════
        // WINDOW DIMENSIONS (Authentic MU Season 6 vertical panel, 304x568)
        // Matches InventoryControl width (S6ClassicFrame.PanelWidth = 304)
        // and fits comfortably between top MuHelperBar and bottom HUD even on 720p phones.
        // ═══════════════════════════════════════════════════════════════
        private static readonly int WINDOW_WIDTH = IsMobileTouch ? 400 : S6ClassicFrame.PanelWidth; // 400 mobile / 304 desktop
        private static readonly int WINDOW_HEIGHT = IsMobileTouch ? 704 : 536;

        private const int HEADER_HEIGHT = 48;
        private const int TRADE_COLUMNS = 8;
        private const int TRADE_ROWS = 4;
        private static readonly int TRADE_SQUARE_WIDTH = IsMobileTouch ? 44 : 32;
        private static readonly int TRADE_SQUARE_HEIGHT = IsMobileTouch ? 44 : 30;
        // Matches the original client behavior (~150 frames @ 60fps).
        private const int TRADE_RED_SECONDS = 3;

        private static readonly int GRID_WIDTH = TRADE_COLUMNS * TRADE_SQUARE_WIDTH;
        private static readonly int GRID_HEIGHT = TRADE_ROWS * TRADE_SQUARE_HEIGHT;
        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        // ═══════════════════════════════════════════════════════════════
        // MODERN DARK THEME
        // ═══════════════════════════════════════════════════════════════
        private static class Theme
        {
            public static Color BgDarkest => ModernHudTheme.BgDarkest;
            public static Color BgDark => ModernHudTheme.BgDark;
            public static Color BgMid => ModernHudTheme.BgMid;
            public static Color BgLight => ModernHudTheme.BgLight;

            public static Color Accent => ModernHudTheme.Accent;
            public static Color AccentBright => ModernHudTheme.AccentBright;
            public static Color AccentDim => ModernHudTheme.AccentDim;
            public static Color AccentGlow => ModernHudTheme.AccentGlow;

            public static Color Secondary => ModernHudTheme.Secondary;

            public static Color BorderOuter => ModernHudTheme.BorderOuter;
            public static Color BorderInner => ModernHudTheme.BorderInner;
            public static Color BorderHighlight => ModernHudTheme.BorderHighlight;

            public static Color SlotBg => ModernHudTheme.SlotBg;
            public static Color SlotBorder => ModernHudTheme.SlotBorder;
            public static Color SlotHover => ModernHudTheme.SlotHover;
            public static Color SlotSelected => ModernHudTheme.SlotSelected;

            public static readonly Color GlowNormal = new(150, 150, 150, 25);
            public static readonly Color GlowMagic = new(100, 150, 255, 50);
            public static readonly Color GlowExcellent = new(120, 255, 120, 60);
            public static readonly Color GlowAncient = new(80, 200, 255, 70);
            public static readonly Color GlowLegendary = new(255, 180, 80, 70);

            public static Color TextWhite => ModernHudTheme.TextWhite;
            public static Color TextGold => ModernHudTheme.TextGold;
            public static Color TextGray => ModernHudTheme.TextGray;

            public static Color Success => ModernHudTheme.Success;
            public static Color Warning => ModernHudTheme.Warning;
            public static Color Danger => ModernHudTheme.Danger;

            // Level-based partner name colors
            public static Color LevelRed => ModernHudTheme.Danger;      // 1-49
            public static Color LevelOrange => ModernHudTheme.Warning;  // 50-99
            public static Color LevelGreen => ModernHudTheme.Success;   // 100-199
            public static Color LevelWhite => ModernHudTheme.TextWhite; // 200+
        }

        private static readonly ItemGlowPalette GlowPalette = new(
            Theme.GlowNormal,
            Theme.GlowMagic,
            Theme.GlowExcellent,
            Theme.GlowAncient,
            Theme.GlowLegendary);

        // ═══════════════════════════════════════════════════════════════
        // FIELDS
        // ═══════════════════════════════════════════════════════════════
        private static TradeControl _instance;

        private readonly List<InventoryItem> _partnerItems = new();
        private readonly List<InventoryItem> _myItems = new();
        private InventoryItem[,] _partnerGrid = new InventoryItem[TRADE_COLUMNS, TRADE_ROWS];
        private InventoryItem[,] _myGrid = new InventoryItem[TRADE_COLUMNS, TRADE_ROWS];

        private readonly Dictionary<string, Texture2D> _itemTextureCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(InventoryItem item, int width, int height, bool animated), Texture2D> _bmdPreviewCache = new();
        private readonly List<(InventoryItem Item, Rectangle Rect)> _jewelEntries = new();

        private Rectangle _headerRect;
        private Rectangle _partnerInfoRect;
        private Rectangle _partnerGridFrameRect;
        private Rectangle _partnerGridRect;
        private Rectangle _partnerMoneyRect;
        private Rectangle _warningRect;
        private Rectangle _partnerConfirmRect;
        private Rectangle _dividerRect;
        private Rectangle _myInfoRect;
        private Rectangle _myGridFrameRect;
        private Rectangle _myGridRect;
        private Rectangle _myMoneyInputRect;
        private Rectangle _statusHintRect;
        private Rectangle _moneyButtonRect;
        private Rectangle _tradeButtonRect;
        private Rectangle _cancelButtonRect;
        private Rectangle _closeButtonRect;

        private SpriteFont _font;
        private CharacterState _characterState;
        private readonly NetworkManager _networkManager;
        private readonly ILogger<TradeControl> _logger;

        private InventoryItem _hoveredItem;
        private Point _hoveredSlot = new(-1, -1);
        private bool _hoverIsPartnerGrid;

        private InventoryItem _draggedItem;
        private Point _draggedOriginalSlot = new(-1, -1);
        private Point _dragStartScreenPos;
        private bool _dragMoved;
        private Point _pendingDropSlot = new(-1, -1);

        private GameTime _currentGameTime;
        private bool _closeHovered;
        private bool _tradeButtonHovered;
        private bool _cancelButtonHovered;
        private bool _moneyButtonHovered;

        // Money input
        private const uint MaxZen = 2_000_000_000;
        private const int MoneyInputMaxDigits = 10;
        private const double CursorBlinkIntervalMs = 500;
        private bool _isMoneyInputActive;
        private TextFieldControl _mobileMoneyField;
        private bool _mobileMoneyPromptActive;

        /// <summary>The amount field reads digits itself while it is active.</summary>
        public bool IsCapturingKeyboard => Visible && (_isMoneyInputActive || _mobileMoneyPromptActive);
        private bool _moneyInputHovered;
        private string _moneyInputText = string.Empty;
        private double _moneyInputBlinkTimer;
        private bool _moneyInputShowCursor;

        // Window drag support
        private bool _isDragging;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;

        // Trade state
        private string _partnerName = string.Empty;
        private ushort _partnerLevel;
        private string _partnerGuild = string.Empty;
        private uint _partnerMoney;
        private uint _myMoney;
        private TradeButtonStateChanged.TradeButtonState _myButtonState = TradeButtonStateChanged.TradeButtonState.Unchecked;
        private TradeButtonStateChanged.TradeButtonState _partnerButtonState = TradeButtonStateChanged.TradeButtonState.Unchecked;
        private DateTime _myLockEndTime = DateTime.MinValue;
        private DateTime _partnerLockEndTime = DateTime.MinValue;

        private bool IsMyTradeLocked => _myButtonState == TradeButtonStateChanged.TradeButtonState.Checked;
        private bool IsPartnerTradeLocked => _partnerButtonState == TradeButtonStateChanged.TradeButtonState.Checked;
        private bool IsMyButtonCoolingDown => _myButtonState == TradeButtonStateChanged.TradeButtonState.Red && _myLockEndTime > DateTime.UtcNow;

        private readonly object _tradeSendLock = new();
        private Task _tradeSendChain = Task.CompletedTask;

        // ═══════════════════════════════════════════════════════════════
        // CONSTRUCTOR
        // ═══════════════════════════════════════════════════════════════
        private TradeControl(NetworkManager networkManager = null, ILoggerFactory loggerFactory = null)
        {
            _networkManager = networkManager ?? MuGame.Network;
            var factory = loggerFactory ?? MuGame.AppLoggerFactory;
            _logger = factory?.CreateLogger<TradeControl>();

            BuildLayoutMetrics();

            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.VerticalCenter | ControlAlign.HorizontalCenter;

            EnsureCharacterState();
        }

        public static TradeControl Instance => _instance ??= new TradeControl();

        // ═══════════════════════════════════════════════════════════════
        // PUBLIC API (for inventory drop support)
        // ═══════════════════════════════════════════════════════════════
        public InventoryItem GetDraggedItem() => _draggedItem;

        public Point GetSlotAtScreenPosition(Point screenPos)
        {
            return ItemGridRenderHelper.GetSlotAtScreenPosition(
                DisplayRectangle, _myGridRect, TRADE_COLUMNS, TRADE_ROWS,
                TRADE_SQUARE_WIDTH, TRADE_SQUARE_HEIGHT, screenPos);
        }

        public bool TryFindFreeSlot(InventoryItem item, out Point slot)
        {
            slot = new Point(-1, -1);
            if (IsMyTradeLocked || item?.Definition == null)
                return false;

            for (int y = 0; y <= TRADE_ROWS - item.Definition.Height; y++)
            {
                for (int x = 0; x <= TRADE_COLUMNS - item.Definition.Width; x++)
                {
                    var candidate = new Point(x, y);
                    if (CanPlaceAt(candidate, item))
                    {
                        slot = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        public bool CanPlaceAt(Point gridSlot, InventoryItem item)
        {
            return CanPlaceAt(_myGrid, gridSlot, item);
        }

        public void AcceptItemFromInventory(InventoryItem item, Point dropSlot, byte inventorySlot)
        {
            if (item == null || !CanPlaceAt(dropSlot, item)) return;

            UnacceptTradeIfNeeded();

            // Calculate trade slot (0-31 for 8x4 grid)
            byte tradeSlot = (byte)(dropSlot.Y * TRADE_COLUMNS + dropSlot.X);

            // Add to my grid (visual feedback)
            PlaceItemOnGrid(_myGrid, item, dropSlot);
            _myItems.Add(item);

            // Send to server using ItemMoveRequest (0x24) with ItemStorageKind.Trade
            var svc = _networkManager?.GetCharacterService();
            var state = _networkManager?.GetCharacterState();
            if (svc != null && state != null)
            {
                var raw = item.RawData ?? Array.Empty<byte>();
                state.AddOrUpdateMyTradeItem(tradeSlot, raw);

                // Mark both inventory and trade moves as pending for clean server ACK / rollback
                state.StashPendingInventoryMove(inventorySlot, inventorySlot);
                state.EnqueuePendingTradeMove(fromTrade: false, fromSlot: inventorySlot, toSlot: tradeSlot);

                EnqueueTradeSend(async () =>
                {
                    await svc.SendStorageItemMoveAsync(
                        ItemStorageKind.Inventory,  // FromStorage = Inventory (0)
                        inventorySlot,              // FromSlot = inventory slot
                        ItemStorageKind.Trade,      // ToStorage = Trade (1)
                        tradeSlot,                  // ToSlot = trade slot (0-31)
                        _networkManager.TargetVersion,
                        raw);
                });

                MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
            }
        }

        public void DrawPickedPreview(SpriteBatch spriteBatch, GameTime gameTime)
        {
            if (_draggedItem == null || spriteBatch == null) return;

            int w = _draggedItem.Definition.Width * TRADE_SQUARE_WIDTH;
            int h = _draggedItem.Definition.Height * TRADE_SQUARE_HEIGHT;

            Point mouse = MuGame.Instance.UiMouseState.Position;
            var destRect = new Rectangle(mouse.X - w / 2, mouse.Y - h / 2, w, h);

            Texture2D texture = ResolveItemTexture(_draggedItem, w, h, animated: false)
                                ?? BmdPreviewRenderer.GetPreview(
                                    _draggedItem,
                                    _draggedItem.Definition.Width * InventoryControl.INVENTORY_SQUARE_WIDTH,
                                    _draggedItem.Definition.Height * InventoryControl.INVENTORY_SQUARE_HEIGHT);

            if (texture != null)
            {
                spriteBatch.Draw(texture, destRect, Color.White * 0.85f);
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // LAYOUT (Authentic MU Season 6 NewUITrade.cpp vertical proportions)
        // ═══════════════════════════════════════════════════════════════
        private void BuildLayoutMetrics()
        {
            // Top scrollwork header & built-in golden (X) close icon
            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
            _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT));

            int gridX = (WINDOW_WIDTH - GRID_WIDTH) / 2;

            if (IsMobileTouch)
            {
                // Full-height 400x704 crisp 1:1 mobile trade panel with 44x44 touch-friendly slots
                _partnerInfoRect = new Rectangle(16, 52, WINDOW_WIDTH - 32, 30);
                _partnerGridRect = new Rectangle(gridX, 88, GRID_WIDTH, GRID_HEIGHT);
                _partnerGridFrameRect = new Rectangle(gridX - 4, 84, GRID_WIDTH + 8, GRID_HEIGHT + 8);
                _partnerMoneyRect = new Rectangle(16, 274, WINDOW_WIDTH - 32, 32);

                _warningRect = new Rectangle(18, 312, 286, 40);
                _partnerConfirmRect = new Rectangle(312, 312, 70, 40);
                _dividerRect = new Rectangle(10, 356, WINDOW_WIDTH - 20, 12);

                _myInfoRect = new Rectangle(16, 372, WINDOW_WIDTH - 32, 30);
                _myGridRect = new Rectangle(gridX, 408, GRID_WIDTH, GRID_HEIGHT);
                _myGridFrameRect = new Rectangle(gridX - 4, 404, GRID_WIDTH + 8, GRID_HEIGHT + 8);
                _myMoneyInputRect = new Rectangle(16, 594, WINDOW_WIDTH - 32, 32);

                _cancelButtonRect = new Rectangle(20, 636, 68, 52);
                _statusHintRect = new Rectangle(94, 636, 132, 52);
                _moneyButtonRect = new Rectangle(232, 636, 68, 52);
                _tradeButtonRect = new Rectangle(312, 636, 68, 52);
                return;
            }

            // Partner name plaque (newui_Account_title.tga 170x28 -> 272x26)
            _partnerInfoRect = new Rectangle(16, 47, WINDOW_WIDTH - 32, 26);

            // Partner 8x4 grid (256x120 centered inside 304px width)
            _partnerGridRect = new Rectangle(gridX, 79, GRID_WIDTH, GRID_HEIGHT);
            _partnerGridFrameRect = new Rectangle(gridX - 4, 75, GRID_WIDTH + 8, GRID_HEIGHT + 8);

            // Partner Zen bar (newui_item_money.tga 170x26 -> 272x28)
            _partnerMoneyRect = new Rectangle(16, 205, WINDOW_WIDTH - 32, 28);

            // S6 warning notice (left) + Partner confirm indicator (right, newui_Bt_accept.tga)
            _warningRect = new Rectangle(18, 236, 208, 38);
            _partnerConfirmRect = new Rectangle(232, 236, 54, 38);

            // S6 ornate horizontal divider (newui_myquest_Line.tga 188x21 -> 284x12)
            _dividerRect = new Rectangle(10, 276, WINDOW_WIDTH - 20, 12);

            // My name plaque (newui_Account_title.tga 170x28 -> 272x26)
            _myInfoRect = new Rectangle(16, 290, WINDOW_WIDTH - 32, 26);

            // My 8x4 grid (256x120 centered inside 304px width)
            _myGridRect = new Rectangle(gridX, 322, GRID_WIDTH, GRID_HEIGHT);
            _myGridFrameRect = new Rectangle(gridX - 4, 318, GRID_WIDTH + 8, GRID_HEIGHT + 8);

            // My Zen input bar (newui_item_money.tga 170x26 -> 272x28)
            _myMoneyInputRect = new Rectangle(16, 448, WINDOW_WIDTH - 32, 28);

            // Bottom S6 action row (matches NewUITrade.cpp: Exit left, Zen middle-right, Accept far-right)
            // Kept at full 56x44 touch size while clearing ModernBottomHud's Blue Mana Orb & ring (Y=558 on 720p).
            _cancelButtonRect = new Rectangle(20, 481, 56, 44);
            _statusHintRect = new Rectangle(78, 481, 86, 44);
            _moneyButtonRect = new Rectangle(166, 481, 56, 44);
            _tradeButtonRect = new Rectangle(228, 481, 56, 44);
        }

        // ═══════════════════════════════════════════════════════════════
        // LIFECYCLE
        // ═══════════════════════════════════════════════════════════════
        public override async Task Load()
        {
            await base.Load();
            _font = GraphicsManager.Instance.Font;
            await S6ClassicFrame.EnsureLoadedAsync();
        }

        public void Show()
        {
            _ = S6ClassicFrame.EnsureLoadedAsync();
            InventoryControl.DockLeftOfInventory(this);
            PositionSafelyOnScreen();
            Visible = true;
            BringToFront();
            SoundController.Instance.PlayBuffer("Sound/iCreateWindow.wav");
        }

        private void PositionSafelyOnScreen()
        {
            Point screen = Parent?.DisplaySize ?? UiScaler.VirtualSize;
            if (IsMobileTouch)
            {
                // Keep the bottom action row (Cancel / Zen / Confirm) cleanly above the
                // ModernBottomHud Blue Mana Orb & dragon ring (~166px bottom reserve on 720p,
                // where _mpRingRect.Y = 558 and _mpOrbRect.Y = 578).
                int minY = 10;
                int bottomReserve = 166;
                int maxY = Math.Max(minY, screen.Y - WINDOW_HEIGHT - bottomReserve);
                Y = Math.Clamp(Y, minY, maxY);
            }
            else
            {
                int maxY = Math.Max(54, screen.Y - WINDOW_HEIGHT - 58);
                Y = Math.Clamp(Y, 54, maxY);
            }
        }

        public void Hide()
        {
            Visible = false;
            _isDragging = false;
            ClearTradeData();
        }

        public override void Dispose()
        {
            base.Dispose();

            if (_characterState != null)
            {
                _characterState.TradeWindowOpened -= OnTradeWindowOpened;
                _characterState.TradeFinished -= OnTradeFinished;
                _characterState.TradeItemsChanged -= OnTradeItemsChanged;
                _characterState.TradeMoneyChanged -= OnTradeMoneyChanged;
                _characterState.TradeButtonStateChanged -= OnTradeButtonStateChanged;
                _characterState = null;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // UPDATE
        // ═══════════════════════════════════════════════════════════════
        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            EnsureCharacterState();
            _currentGameTime = gameTime;

            if (!Visible) return;

            UpdateTradeLockTimers();

            // ESC: close money input first, otherwise cancel trade
            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                if (_isMoneyInputActive)
                {
                    CancelMoneyInput();
                    Scene?.ConsumeKeyboardEscape();
                    return;
                }

                CancelTrade();
                return;
            }

            Point mousePos = MuGame.Instance.UiMouseState.Position;
            bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

            UpdateChromeHover(mousePos);

            // Handle mobile native keyboard Zen input completion
            if (_mobileMoneyPromptActive && _mobileMoneyField != null && !_mobileMoneyField.IsFocused)
            {
                _mobileMoneyPromptActive = false;
                string raw = _mobileMoneyField.Value ?? string.Empty;
                var digits = new System.Text.StringBuilder(MoneyInputMaxDigits);
                for (int i = 0; i < raw.Length && digits.Length < MoneyInputMaxDigits; i++)
                {
                    if (char.IsDigit(raw[i]))
                        digits.Append(raw[i]);
                }

                if (digits.Length > 0)
                {
                    _moneyInputText = digits.ToString();
                    CommitMoneyInput();
                }
                else
                {
                    CancelMoneyInput();
                }
                _isMoneyInputActive = false;
            }

            // Click outside money input commits it before other interactions (e.g. accept/cancel).
            if (_isMoneyInputActive && !_mobileMoneyPromptActive && leftJustPressed && !_moneyInputHovered && !_moneyButtonHovered)
            {
                CommitMoneyInput();
                _isMoneyInputActive = false;
            }

            HandleMoneyInputKeyboard();

            // If the user taps anywhere inside TradeControl on mobile, dismiss any lingering
            // InventoryControl item tooltip card so it never steals or obscures Trade buttons.
            if (IsMobileTouch && leftJustPressed && DisplayRectangle.Contains(mousePos))
            {
                InventoryControl.Instance?.ClearMobilePreview();
                BringToFront();
            }

            // Handle close button (top-right built-in S6 golden X)
            if (leftJustPressed && _closeHovered)
            {
                Scene?.SetMouseInputConsumed();
                CancelTrade();
                return;
            }

            // Handle bottom S6 Exit/Cancel button
            if (leftJustPressed && _cancelButtonHovered)
            {
                Scene?.SetMouseInputConsumed();
                CancelTrade();
                return;
            }

            // Handle bottom S6 Zen input button
            if (leftJustPressed && _moneyButtonHovered)
            {
                Scene?.SetMouseInputConsumed();
                BeginMoneyInput();
                return;
            }

            // Handle bottom S6 Confirm/Accept button
            if (leftJustPressed && _tradeButtonHovered)
            {
                Scene?.SetMouseInputConsumed();
                ToggleTradeButton();
                return;
            }

            // Handle window dragging
            if (leftJustPressed && IsMouseOverDragArea(mousePos) && !_isDragging && _draggedItem == null)
            {
                DateTime now = DateTime.Now;
                if ((now - _lastClickTime).TotalMilliseconds < 500)
                {
                    InventoryControl.DockLeftOfInventory(this);
                    PositionSafelyOnScreen();
                    _lastClickTime = DateTime.MinValue;
                }
                else
                {
                    // Window dragging disabled so interactive Trade window stays locked in place.
                    _isDragging = false;
                }
            }
            else if (leftJustReleased && _isDragging)
            {
                _isDragging = false;
            }
            else if (_isDragging && leftPressed)
            {
                X = mousePos.X - _dragOffset.X;
                Y = mousePos.Y - _dragOffset.Y;
            }

            if (!_isDragging)
            {
                UpdateHoverState();
                HandleMouseInput(leftJustPressed, leftJustReleased);
            }
        }

        private bool IsMouseOverDragArea(Point mousePos)
        {
            Rectangle headerScreen = Translate(_headerRect);
            Rectangle closeScreen = Translate(_closeButtonRect);
            closeScreen.Inflate(6, 6);
            return headerScreen.Contains(mousePos) && !closeScreen.Contains(mousePos);
        }

        private void UpdateChromeHover(Point mousePos)
        {
            var closeRect = Translate(_closeButtonRect);
            closeRect.Inflate(8, 8);
            _closeHovered = closeRect.Contains(mousePos);

            var tradeButtonRect = Translate(_tradeButtonRect);
            _tradeButtonHovered = tradeButtonRect.Contains(mousePos);

            var cancelButtonRect = Translate(_cancelButtonRect);
            _cancelButtonHovered = cancelButtonRect.Contains(mousePos);

            var moneyButtonRect = Translate(_moneyButtonRect);
            _moneyButtonHovered = moneyButtonRect.Contains(mousePos);

            var moneyRect = Translate(_myMoneyInputRect);
            _moneyInputHovered = moneyRect.Contains(mousePos);
        }

        // ═══════════════════════════════════════════════════════════════
        // DRAW (Authentic MU Season 6 Trade UI)
        // ═══════════════════════════════════════════════════════════════
        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;

            var gm = GraphicsManager.Instance;
            var spriteBatch = gm?.Sprite;
            if (spriteBatch == null) return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, transform: UiScaler.SpriteTransform);
            }

            try
            {
                DrawS6TradeWindow(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        public override void DrawAfter(GameTime gameTime)
        {
            if (!Visible || _hoveredItem == null) return;

            var gm = GraphicsManager.Instance;
            var spriteBatch = gm?.Sprite;
            if (spriteBatch == null) return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, transform: UiScaler.SpriteTransform);
            }

            try
            {
                DrawTooltip(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawS6TradeWindow(SpriteBatch spriteBatch)
        {
            float alpha = Alpha;
            bool zh = Localization.Loc.IsChinese;
            Rectangle frame = DisplayRectangle;
            var pixel = GraphicsManager.Instance.Pixel;

            // 1. Authentic S6 5-piece scrollwork frame + title + built-in golden (X) close hover
            S6ClassicFrame.DrawWindowFrame(spriteBatch, frame, zh ? "交易" : "TRADE", alpha, titleColor: new Color(255, 224, 140));
            S6ClassicFrame.DrawBuiltInCloseHover(spriteBatch, frame, _closeHovered, alpha);

            // 2. Partner Name Plaque (newui_Account_title.tga)
            DrawPartnerNamePlaque(spriteBatch, alpha);

            // 3. Partner 8x4 Grid (newui_item_table01~03 + newui_item_box.tga)
            DrawS6ItemGrid(spriteBatch, _partnerGridFrameRect, _partnerGridRect, alpha);

            // 4. Partner Zen Bar (newui_item_money.tga)
            S6ClassicFrame.DrawMoneyBar(spriteBatch, Translate(_partnerMoneyRect), _partnerMoney, alpha);

            // 5. S6 Warning Notice + Partner Confirm Indicator (newui_Bt_accept.tga)
            DrawWarningAndPartnerConfirm(spriteBatch, alpha, zh);

            // 6. S6 Ornate Horizontal Divider (newui_myquest_Line.tga)
            S6ClassicFrame.DrawTradeDividerLine(spriteBatch, Translate(_dividerRect), alpha);

            // 7. My Name Plaque (newui_Account_title.tga)
            DrawMyNamePlaque(spriteBatch, alpha, zh);

            // 8. My 8x4 Grid (newui_item_table01~03 + newui_item_box.tga)
            DrawS6ItemGrid(spriteBatch, _myGridFrameRect, _myGridRect, alpha);

            // Hover highlight on active grid
            if (_hoveredItem != null && pixel != null)
            {
                Rectangle gridRect = _hoverIsPartnerGrid ? _partnerGridRect : _myGridRect;
                ItemGridRenderHelper.DrawGridOverlays(spriteBatch, pixel, DisplayRectangle, gridRect, _hoveredItem, _hoveredSlot,
                                 TRADE_SQUARE_WIDTH, TRADE_SQUARE_HEIGHT, new Color(255, 214, 128, 42), new Color(248, 206, 108), alpha);
            }

            // 9. Items (Partner + My) with S6 rarity rims + jewel shine
            _jewelEntries.Clear();
            DrawTradeItems(spriteBatch, _partnerItems, _partnerGridRect, isPartnerGrid: true, alpha);
            DrawTradeItems(spriteBatch, _myItems, _myGridRect, isPartnerGrid: false, alpha);
            if (_jewelEntries.Count > 0)
            {
                JewelShineOverlay.DrawBatch(spriteBatch, _jewelEntries, _currentGameTime, alpha, UiScaler.SpriteTransform);
            }

            // Pending drop overlay when dragging (internal or from inventory)
            var inventoryDragging = InventoryControl.Instance?._pickedItemRenderer?.Item;
            if ((_draggedItem != null || inventoryDragging != null) && _pendingDropSlot.X >= 0)
            {
                DrawPendingDropOverlay(spriteBatch, _draggedItem ?? inventoryDragging);
            }

            // Lock overlays on confirmed grids
            DrawTradeLockOverlays(spriteBatch);

            // 10. My Zen Bar (newui_item_money.tga, editable)
            DrawMyMoneyBar(spriteBatch, alpha);

            // 11. Bottom S6 Action Row: [Exit] [Status] [Zen] [Accept]
            DrawBottomActionRow(spriteBatch, alpha, zh);
        }

        private void DrawS6ItemGrid(SpriteBatch spriteBatch, Rectangle frameLocal, Rectangle gridLocal, float alpha)
        {
            S6ClassicFrame.DrawTableBox(spriteBatch, Translate(frameLocal), alpha, 0.62f);

            Rectangle grid = Translate(gridLocal);
            for (int row = 0; row < TRADE_ROWS; row++)
            {
                for (int col = 0; col < TRADE_COLUMNS; col++)
                {
                    var cell = new Rectangle(
                        grid.X + col * TRADE_SQUARE_WIDTH,
                        grid.Y + row * TRADE_SQUARE_HEIGHT,
                        TRADE_SQUARE_WIDTH,
                        TRADE_SQUARE_HEIGHT);
                    S6ClassicFrame.DrawItemBoxCell(spriteBatch, cell, alpha);
                }
            }
        }

        private void DrawPartnerNamePlaque(SpriteBatch spriteBatch, float alpha)
        {
            Rectangle rect = Translate(_partnerInfoRect);
            S6ClassicFrame.DrawAccountTitleBar(spriteBatch, rect, alpha);

            if (string.IsNullOrEmpty(_partnerName))
                return;

            string levelText = $"Lv.{_partnerLevel}";
            Color levelColor = GetLevelColor(_partnerLevel);
            var levelArea = new Rectangle(rect.Right - 78, rect.Y, 68, rect.Height);
            OrnateDraw.TextRight(spriteBatch, levelText, levelArea, 12.5f, levelColor, alpha, bold: true);

            string nameText = string.IsNullOrEmpty(_partnerGuild)
                ? _partnerName
                : $"{_partnerName} [{_partnerGuild}]";
            var nameArea = new Rectangle(rect.X + 12, rect.Y, Math.Max(40, rect.Width - 96), rect.Height);
            float nameSize = OrnateDraw.FitSize(nameText, 13f, nameArea.Width, 10.5f);
            // Authentic S6 partner name color: crisp ice-blue (210, 230, 255) from NewUITrade.cpp
            OrnateDraw.TextLeft(spriteBatch, nameText, nameArea, nameSize, new Color(210, 230, 255), alpha, bold: true);
        }

        private void DrawWarningAndPartnerConfirm(SpriteBatch spriteBatch, float alpha, bool zh)
        {
            Rectangle warnRect = Translate(_warningRect);
            double totalMs = _currentGameTime?.TotalGameTime.TotalMilliseconds ?? 0;
            bool blinkBright = ((int)(totalMs / 550.0) & 1) == 0;
            Color alertRed = blinkBright ? new Color(255, 86, 72) : new Color(220, 120, 88);

            var line1 = new Rectangle(warnRect.X, warnRect.Y + 2, warnRect.Width, 18);
            var line2 = new Rectangle(warnRect.X, warnRect.Y + 20, warnRect.Width, 18);

            if (zh)
            {
                string prefix = "注意!";
                OrnateDraw.TextLeft(spriteBatch, prefix, line1, 12f, alertRed, alpha, bold: true);
                float prefixW = OrnateDraw.Measure(prefix, 12f).X + 4f;
                var rest1 = new Rectangle(line1.X + (int)prefixW, line1.Y, Math.Max(10, line1.Width - (int)prefixW), line1.Height);
                OrnateDraw.TextLeft(spriteBatch, "请仔细核对对方物品", rest1, 11.5f, new Color(240, 212, 148), alpha);
                OrnateDraw.TextLeft(spriteBatch, "与角色等级后再确认交易", line2, 11.5f, new Color(205, 194, 168), alpha);
            }
            else
            {
                string prefix = "WARN!";
                OrnateDraw.TextLeft(spriteBatch, prefix, line1, 12f, alertRed, alpha, bold: true);
                float prefixW = OrnateDraw.Measure(prefix, 12f).X + 4f;
                var rest1 = new Rectangle(line1.X + (int)prefixW, line1.Y, Math.Max(10, line1.Width - (int)prefixW), line1.Height);
                OrnateDraw.TextLeft(spriteBatch, "Check partner level", rest1, 11.5f, new Color(240, 212, 148), alpha);
                OrnateDraw.TextLeft(spriteBatch, "& items before accepting", line2, 11.5f, new Color(205, 194, 168), alpha);
            }

            // Authentic S6 Partner Confirm indicator (newui_Bt_accept.tga frame 0 = unchecked, frame 1 = checked)
            Rectangle confirmRect = Translate(_partnerConfirmRect);
            bool partnerRed = _partnerButtonState == TradeButtonStateChanged.TradeButtonState.Red;
            S6ClassicFrame.DrawTradeAcceptButton(
                spriteBatch,
                confirmRect,
                isChecked: IsPartnerTradeLocked,
                isRedCooldown: partnerRed,
                hovered: false,
                alpha: IsPartnerTradeLocked || partnerRed ? alpha : alpha * 0.85f);
        }

        private void DrawMyNamePlaque(SpriteBatch spriteBatch, float alpha, bool zh)
        {
            Rectangle rect = Translate(_myInfoRect);
            S6ClassicFrame.DrawAccountTitleBar(spriteBatch, rect, alpha);

            string myName = _characterState?.Name ?? string.Empty;
            string statusText;
            Color statusColor;
            if (IsMyButtonCoolingDown)
            {
                int sec = Math.Max(1, GetRemainingSeconds(_myLockEndTime));
                statusText = zh ? $"冷却({sec}s)" : $"Wait({sec}s)";
                statusColor = new Color(255, 108, 92);
            }
            else if (IsMyTradeLocked)
            {
                statusText = zh ? "已确认" : "READY";
                statusColor = new Color(118, 240, 146);
            }
            else
            {
                statusText = zh ? "我方交易栏" : "YOUR OFFER";
                statusColor = new Color(206, 188, 148);
            }

            var statusArea = new Rectangle(rect.Right - 96, rect.Y, 86, rect.Height);
            OrnateDraw.TextRight(spriteBatch, statusText, statusArea, 11.5f, statusColor, alpha, bold: IsMyTradeLocked || IsMyButtonCoolingDown);

            if (!string.IsNullOrEmpty(myName))
            {
                var nameArea = new Rectangle(rect.X + 12, rect.Y, Math.Max(40, rect.Width - 114), rect.Height);
                float nameSize = OrnateDraw.FitSize(myName, 13f, nameArea.Width, 10.5f);
                OrnateDraw.TextLeft(spriteBatch, myName, nameArea, nameSize, new Color(246, 238, 214), alpha, bold: true);
            }
        }

        private void DrawMyMoneyBar(SpriteBatch spriteBatch, float alpha)
        {
            Rectangle rect = Translate(_myMoneyInputRect);
            if (_isMoneyInputActive)
            {
                string display = (_moneyInputText.Length == 0 ? "0" : _moneyInputText) + (_moneyInputShowCursor ? "|" : string.Empty);
                S6ClassicFrame.DrawMoneyBarText(
                    spriteBatch, rect, display, new Color(255, 232, 128), alpha, active: true, hovered: _moneyInputHovered);
            }
            else
            {
                S6ClassicFrame.DrawMoneyBarText(
                    spriteBatch, rect, _myMoney.ToString("N0"), S6ClassicFrame.GetS6GoldColor(_myMoney), alpha,
                    active: false, hovered: _moneyInputHovered && !IsMyTradeLocked);
            }
        }

        private void DrawBottomActionRow(SpriteBatch spriteBatch, float alpha, bool zh)
        {
            // Left: Authentic S6 Exit/Cancel button (newui_exit_00.tga)
            Rectangle cancelRect = Translate(_cancelButtonRect);
            S6ClassicFrame.DrawSquareActionButton(
                spriteBatch, S6ClassicFrame.BtnExit, cancelRect, _cancelButtonHovered, false, alpha: alpha);

            // Center-left: concise live trade status hint
            Rectangle statusRect = Translate(_statusHintRect);
            string hintTop;
            string hintBot;
            Color hintColor;
            if (IsMyButtonCoolingDown)
            {
                int sec = Math.Max(1, GetRemainingSeconds(_myLockEndTime));
                hintTop = zh ? "变更冷却" : "COOLDOWN";
                hintBot = zh ? $"等待 {sec}秒" : $"Wait {sec}s";
                hintColor = new Color(255, 112, 96);
            }
            else if (IsMyTradeLocked && IsPartnerTradeLocked)
            {
                hintTop = zh ? "双方已确认" : "BOTH READY";
                hintBot = zh ? "成交中..." : "Trading...";
                hintColor = new Color(120, 240, 148);
            }
            else if (IsMyTradeLocked)
            {
                hintTop = zh ? "我方已确认" : "ACCEPTED";
                hintBot = zh ? "等待对方" : "Wait partner";
                hintColor = new Color(120, 240, 148);
            }
            else if (IsPartnerTradeLocked)
            {
                hintTop = zh ? "对方已确认" : "PARTNER OK";
                hintBot = zh ? "点右侧✓成交" : "Tap ✓ to trade";
                hintColor = new Color(255, 224, 128);
            }
            else
            {
                hintTop = zh ? "左取消/右✓" : "Exit / ✓ OK";
                hintBot = zh ? "点金币输禅币" : "Tap coin: Zen";
                hintColor = new Color(204, 192, 166);
            }

            OrnateDraw.TextCentered(spriteBatch, hintTop, new Rectangle(statusRect.X, statusRect.Y + 4, statusRect.Width, 18), 11f, hintColor, alpha, bold: true);
            OrnateDraw.TextCentered(spriteBatch, hintBot, new Rectangle(statusRect.X, statusRect.Y + 22, statusRect.Width, 18), 10.5f, new Color(188, 178, 156), alpha);

            // Middle-right: Authentic S6 Zen input button (newui_Bt_money01.tga)
            Rectangle moneyRect = Translate(_moneyButtonRect);
            S6ClassicFrame.DrawSquareActionButton(
                spriteBatch, S6ClassicFrame.BtnTradeMoney, moneyRect,
                _moneyButtonHovered, false, disabled: IsMyTradeLocked, selected: _isMoneyInputActive, alpha: alpha);

            // Far-right: Authentic S6 Confirm/Accept button (newui_Bt_accept.tga)
            Rectangle acceptRect = Translate(_tradeButtonRect);
            bool isRed = _myButtonState == TradeButtonStateChanged.TradeButtonState.Red;
            S6ClassicFrame.DrawTradeAcceptButton(
                spriteBatch, acceptRect, isChecked: IsMyTradeLocked, isRedCooldown: isRed, hovered: _tradeButtonHovered, alpha: alpha);

            if (isRed)
            {
                int sec = Math.Max(1, GetRemainingSeconds(_myLockEndTime));
                OrnateDraw.TextCentered(spriteBatch, $"{sec}s", acceptRect, 14f, Color.White, alpha, bold: true);
            }

            // Subtle S6 hover label above hovered action icon
            if (_cancelButtonHovered)
                DrawButtonMiniTooltip(spriteBatch, cancelRect, zh ? "取消交易" : "Cancel Trade", alpha);
            else if (_moneyButtonHovered)
                DrawButtonMiniTooltip(spriteBatch, moneyRect, zh ? "输入交易金币" : "Input Zen", alpha);
            else if (_tradeButtonHovered)
            {
                string tip = isRed
                    ? (zh ? "变更冷却中" : "Locked briefly")
                    : IsMyTradeLocked
                        ? (zh ? "取消确认" : "Unaccept")
                        : (zh ? "确认交易" : "Accept Trade");
                DrawButtonMiniTooltip(spriteBatch, acceptRect, tip, alpha);
            }
        }

        private static void DrawButtonMiniTooltip(SpriteBatch spriteBatch, Rectangle anchor, string text, float alpha)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel == null || string.IsNullOrEmpty(text))
                return;

            Vector2 size = OrnateDraw.Measure(text, 11.5f);
            int w = (int)MathF.Ceiling(size.X) + 14;
            int h = 22;
            int x = anchor.Center.X - w / 2;
            int y = anchor.Y - h - 4;
            Rectangle box = new(x, y, w, h);

            spriteBatch.Draw(pixel, box, new Color(12, 14, 20) * (0.92f * alpha));
            UiDrawHelper.DrawBorder(spriteBatch, box, new Color(196, 164, 96) * (0.85f * alpha), 1);
            OrnateDraw.TextCentered(spriteBatch, text, box, 11.5f, new Color(255, 236, 178), alpha);
        }

        private Color GetLevelColor(ushort level)
        {
            if (level >= 200) return new Color(246, 246, 250); // White
            if (level >= 100) return new Color(118, 242, 134); // Green
            if (level >= 50) return new Color(255, 178, 72);   // Orange
            return new Color(255, 88, 78);                     // Red
        }

        private static Color? RarityColor(InventoryItem item) =>
            item.Details.IsExcellent ? new Color(110, 230, 110) :
            item.Details.IsAncient ? new Color(90, 190, 255) :
            item.Details.Level >= 7 ? OrnateStyle.Gold :
            null;

        private void DrawTradeItems(SpriteBatch spriteBatch, List<InventoryItem> items, Rectangle gridLocal, bool isPartnerGrid, float alpha)
        {
            var font = _font ?? GraphicsManager.Instance.Font;
            var pixel = GraphicsManager.Instance.Pixel;
            Point gridOrigin = new(DisplayRectangle.X + gridLocal.X, DisplayRectangle.Y + gridLocal.Y);

            foreach (var item in items)
            {
                if (!isPartnerGrid && item == _draggedItem) continue;

                var rect = new Rectangle(
                    gridOrigin.X + item.GridPosition.X * TRADE_SQUARE_WIDTH,
                    gridOrigin.Y + item.GridPosition.Y * TRADE_SQUARE_HEIGHT,
                    item.Definition.Width * TRADE_SQUARE_WIDTH,
                    item.Definition.Height * TRADE_SQUARE_HEIGHT);

                bool isHovered = item == _hoveredItem && _hoverIsPartnerGrid == isPartnerGrid;
                OrnateItemUi.ItemBacking(spriteBatch, rect, isHovered ? OrnateStyle.Gold : RarityColor(item), alpha);
                if (isHovered && pixel != null)
                {
                    spriteBatch.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4),
                        new Color(255, 214, 128) * (0.14f * alpha));
                }

                Texture2D texture = ResolveItemTexture(item, rect.Width, rect.Height, isHovered);
                if (texture != null)
                {
                    spriteBatch.Draw(texture, rect, Color.White * alpha);
                    if (JewelShineOverlay.ShouldShine(item))
                    {
                        _jewelEntries.Add((item, rect));
                    }
                }
                else if (pixel != null)
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(spriteBatch, pixel, font, rect, item, Theme.BgLight, Theme.TextGray * 0.8f);
                }

                if (font != null && item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                {
                    ItemGridRenderHelper.DrawItemStackCount(spriteBatch, font, rect, item.Durability, Theme.TextGold, alpha);
                }

                if (font != null && item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(spriteBatch, pixel, font, rect, item.Details.Level,
                                       lvl => lvl >= 9 ? Theme.AccentBright :
                                              lvl >= 7 ? Theme.Accent :
                                              lvl >= 4 ? Theme.AccentDim :
                                              Theme.TextGray,
                                       new Color(0, 0, 0, 180));
                }
            }
        }

        private void DrawTooltip(SpriteBatch spriteBatch)
        {
            if (_hoveredItem == null) return;

            var lines = ItemUiHelper.BuildTooltipLines(_hoveredItem);
            Rectangle gridLocal = _hoverIsPartnerGrid ? _partnerGridRect : _myGridRect;
            var itemRect = new Rectangle(
                DisplayRectangle.X + gridLocal.X + _hoveredItem.GridPosition.X * TRADE_SQUARE_WIDTH,
                DisplayRectangle.Y + gridLocal.Y + _hoveredItem.GridPosition.Y * TRADE_SQUARE_HEIGHT,
                _hoveredItem.Definition.Width * TRADE_SQUARE_WIDTH,
                _hoveredItem.Definition.Height * TRADE_SQUARE_HEIGHT);

            Color rarity = RarityColor(_hoveredItem) ?? OrnateStyle.TextLight;
            if (IsMobileTouch)
            {
                var anchorWindowRect = new Rectangle(DisplayRectangle.X, itemRect.Y, DisplayRectangle.Width, itemRect.Height);
                OrnateItemUi.Tooltip(spriteBatch, lines, rarity, anchorWindowRect, near: null);
            }
            else
            {
                OrnateItemUi.Tooltip(spriteBatch, lines, rarity, itemRect, MuGame.Instance.UiMouseState.Position);
            }
        }

        private void DrawPendingDropOverlay(SpriteBatch spriteBatch, InventoryItem itemBeingDragged)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || itemBeingDragged == null) return;

            Point gridOrigin = new(DisplayRectangle.X + _myGridRect.X, DisplayRectangle.Y + _myGridRect.Y);

            bool canPlace = CanPlaceAt(_myGrid, _pendingDropSlot, itemBeingDragged);
            Color highlightColor = canPlace ? Theme.Success * 0.4f : Theme.Danger * 0.4f;

            for (int y = 0; y < itemBeingDragged.Definition.Height; y++)
            {
                for (int x = 0; x < itemBeingDragged.Definition.Width; x++)
                {
                    int sx = _pendingDropSlot.X + x;
                    int sy = _pendingDropSlot.Y + y;

                    if (sx >= 0 && sx < TRADE_COLUMNS && sy >= 0 && sy < TRADE_ROWS)
                    {
                        var rect = new Rectangle(
                            gridOrigin.X + sx * TRADE_SQUARE_WIDTH,
                            gridOrigin.Y + sy * TRADE_SQUARE_HEIGHT,
                            TRADE_SQUARE_WIDTH, TRADE_SQUARE_HEIGHT);
                        spriteBatch.Draw(pixel, rect, highlightColor);
                    }
                }
            }
        }

        private void DrawTradeLockOverlays(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            if (IsMyTradeLocked)
            {
                int remaining = _myButtonState == TradeButtonStateChanged.TradeButtonState.Red
                    ? GetRemainingSeconds(_myLockEndTime)
                    : 0;

                DrawLockOverlay(spriteBatch, _myGridRect, true, _myButtonState, remaining);
            }

            if (IsPartnerTradeLocked)
            {
                int remaining = _partnerButtonState == TradeButtonStateChanged.TradeButtonState.Red
                    ? GetRemainingSeconds(_partnerLockEndTime)
                    : 0;

                DrawLockOverlay(spriteBatch, _partnerGridRect, false, _partnerButtonState, remaining);
            }
        }

        private void DrawLockOverlay(SpriteBatch spriteBatch, Rectangle localRect, bool isMine, TradeButtonStateChanged.TradeButtonState state, int remainingSeconds)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var rect = Translate(localRect);
            bool isRed = state == TradeButtonStateChanged.TradeButtonState.Red;
            Color overlayColor = isRed
                ? new Color(180, 36, 36) * (0.28f * Alpha)
                : new Color(36, 150, 78) * (0.18f * Alpha);
            Color borderColor = isRed
                ? new Color(255, 96, 86) * (0.85f * Alpha)
                : new Color(110, 232, 142) * (0.82f * Alpha);

            spriteBatch.Draw(pixel, rect, overlayColor);
            UiDrawHelper.DrawBorder(spriteBatch, rect, borderColor, 2);

            bool zh = Localization.Loc.IsChinese;
            string label = isMine
                ? (zh ? "我方已确认" : "YOUR OFFER LOCKED")
                : (zh ? "对方已确认" : "PARTNER READY");
            if (isRed)
            {
                label = isMine
                    ? (zh ? "变更冷却中" : "LOCKING")
                    : (zh ? "对方冷却中" : "PARTNER LOCKING");
            }
            if (remainingSeconds > 0)
            {
                label += $" ({remainingSeconds}s)";
            }

            Vector2 size = OrnateDraw.Measure(label, 12.5f);
            int badgeW = Math.Min(rect.Width - 16, (int)MathF.Ceiling(size.X) + 18);
            int badgeH = 24;
            Rectangle badge = new(rect.Center.X - badgeW / 2, rect.Center.Y - badgeH / 2, badgeW, badgeH);
            spriteBatch.Draw(pixel, badge, new Color(10, 12, 16) * (0.78f * Alpha));
            UiDrawHelper.DrawBorder(spriteBatch, badge, borderColor, 1);
            OrnateDraw.TextCentered(spriteBatch, label, badge, 12.5f, isRed ? Color.White : new Color(138, 248, 162), Alpha, bold: true);
        }

        // ═══════════════════════════════════════════════════════════════
        // INPUT HANDLING
        // ═══════════════════════════════════════════════════════════════
        private void UpdateHoverState()
        {
            var mousePos = MuGame.Instance.UiMouseState.Position;

            // Check if dragging from inventory
            var inventoryItem = InventoryControl.Instance?._pickedItemRenderer?.Item;

            // If dragging (either internal or from inventory), show pending drop slot
            InventoryItem draggedItemToCheck = IsMyTradeLocked ? null : _draggedItem ?? inventoryItem;

            if (draggedItemToCheck != null)
            {
                var myGridScreen = Translate(_myGridRect);
                if (myGridScreen.Contains(mousePos))
                {
                    var dropSlot = ItemGridRenderHelper.GetSlotAtScreenPosition(DisplayRectangle, _myGridRect, TRADE_COLUMNS, TRADE_ROWS, TRADE_SQUARE_WIDTH, TRADE_SQUARE_HEIGHT, mousePos);
                    _pendingDropSlot = (dropSlot.X >= 0 && CanPlaceAt(_myGrid, dropSlot, draggedItemToCheck)) ? dropSlot : new Point(-1, -1);
                    _hoveredItem = null;
                    _hoveredSlot = dropSlot;
                    _hoverIsPartnerGrid = false;
                }
                else
                {
                    _pendingDropSlot = new Point(-1, -1);
                    _hoveredItem = null;
                    _hoveredSlot = new Point(-1, -1);
                    _hoverIsPartnerGrid = false;
                }
                return;
            }
            else
            {
                _pendingDropSlot = new Point(-1, -1);
            }

            // Check partner grid
            var partnerGridScreen = Translate(_partnerGridRect);
            if (partnerGridScreen.Contains(mousePos))
            {
                _hoveredSlot = ItemGridRenderHelper.GetSlotAtScreenPosition(DisplayRectangle, _partnerGridRect, TRADE_COLUMNS, TRADE_ROWS, TRADE_SQUARE_WIDTH, TRADE_SQUARE_HEIGHT, mousePos);
                _hoveredItem = GetItemAt(mousePos, _partnerItems, _partnerGridRect);
                _hoverIsPartnerGrid = true;
                return;
            }

            // Check my grid
            var myGridScreenRect = Translate(_myGridRect);
            if (myGridScreenRect.Contains(mousePos))
            {
                _hoveredSlot = ItemGridRenderHelper.GetSlotAtScreenPosition(DisplayRectangle, _myGridRect, TRADE_COLUMNS, TRADE_ROWS, TRADE_SQUARE_WIDTH, TRADE_SQUARE_HEIGHT, mousePos);
                _hoveredItem = GetItemAt(mousePos, _myItems, _myGridRect);
                _hoverIsPartnerGrid = false;
                return;
            }

            _hoveredItem = null;
            _hoveredSlot = new Point(-1, -1);
            _hoverIsPartnerGrid = false;
        }

        private void HandleMouseInput(bool leftJustPressed, bool leftJustReleased)
        {
            if (IsMyTradeLocked)
            {
                CancelDragIfLocked();
                return;
            }

            bool rightJustPressed = MuGame.Instance.UiMouseState.RightButton == ButtonState.Pressed &&
                                    MuGame.Instance.PrevUiMouseState.RightButton == ButtonState.Released;
            if (rightJustPressed && _draggedItem == null && !_hoverIsPartnerGrid && _hoveredItem != null)
            {
                if (TryQuickWithdrawToInventory(_hoveredItem))
                {
                    Scene?.SetMouseInputConsumed();
                    return;
                }
            }

            var mousePos = MuGame.Instance.UiMouseState.Position;
            bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            if (_draggedItem != null && leftPressed && !_dragMoved)
            {
                if (Math.Abs(mousePos.X - _dragStartScreenPos.X) >= 10 ||
                    Math.Abs(mousePos.Y - _dragStartScreenPos.Y) >= 10)
                {
                    _dragMoved = true;
                }
            }

            if (leftJustReleased && _draggedItem != null && _dragMoved)
            {
                AttemptDrop(mousePos);
                Scene?.SetMouseInputConsumed();
                return;
            }

            if (!leftJustPressed) return;

            // Money input focus
            if (_moneyInputHovered && _draggedItem == null)
            {
                BeginMoneyInput();
                Scene?.SetMouseInputConsumed();
                return;
            }

            // If we're already dragging an item, try to drop it (click-click behavior)
            if (_draggedItem != null)
            {
                AttemptDrop(mousePos);
                Scene?.SetMouseInputConsumed();
                return;
            }

            // Otherwise, try to pick up an item from my grid (partner grid is read-only)
            var myGridScreen = Translate(_myGridRect);
            if (myGridScreen.Contains(mousePos) && _hoveredItem != null && !_hoverIsPartnerGrid)
            {
                bool mobileTouch = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
                if ((mobileTouch || VaultControl.QuickTransferEnabled) && TryQuickWithdrawToInventory(_hoveredItem))
                {
                    Scene?.SetMouseInputConsumed();
                    return;
                }
                BeginDrag(_hoveredItem);
                Scene?.SetMouseInputConsumed();
                return;
            }
        }

        private void BeginDrag(InventoryItem item)
        {
            UnacceptTradeIfNeeded();
            _draggedItem = item;
            _draggedOriginalSlot = item.GridPosition;
            _dragStartScreenPos = MuGame.Instance.UiMouseState.Position;
            _dragMoved = false;
            RemoveItemFromGrid(_myGrid, item);
            _hoveredItem = null;
            _pendingDropSlot = new Point(-1, -1);
        }

        private void AttemptDrop(Point mousePos)
        {
            if (_draggedItem == null) return;
            UnacceptTradeIfNeeded();

            var myGridScreen = Translate(_myGridRect);
            bool dropped = false;

            // Check drop back to my grid
            if (myGridScreen.Contains(mousePos))
            {
                var dropSlot = ItemGridRenderHelper.GetSlotAtScreenPosition(DisplayRectangle, _myGridRect, TRADE_COLUMNS, TRADE_ROWS, TRADE_SQUARE_WIDTH, TRADE_SQUARE_HEIGHT, mousePos);
                if (dropSlot.X >= 0 && CanPlaceAt(_myGrid, dropSlot, _draggedItem))
                {
                    PlaceDraggedItem(dropSlot);
                    if (dropSlot != _draggedOriginalSlot)
                    {
                        // Item moved within trade grid - no network call needed
                    }
                    dropped = true;
                }
            }

            // Check drop back to inventory
            var inventory = InventoryControl.Instance;
            if (!dropped && inventory != null && inventory.Visible && inventory.DisplayRectangle.Contains(mousePos))
            {
                if (inventory.TryResolveDropSlotAtScreenPosition(mousePos, _draggedItem, out Point invSlot))
                {
                    MoveMyTradeItemToInventory(_draggedItem, _draggedOriginalSlot, invSlot, inventory);
                    dropped = true;
                }
            }

            if (!dropped)
            {
                // Return to original position
                ReturnDraggedItem();
            }

            _draggedItem = null;
            _draggedOriginalSlot = new Point(-1, -1);
            _dragMoved = false;
            _pendingDropSlot = new Point(-1, -1);
        }

        private bool TryQuickWithdrawToInventory(InventoryItem item)
        {
            if (item == null || !_myItems.Contains(item) || IsMyTradeLocked)
                return false;

            var inventory = InventoryControl.Instance;
            if (inventory == null)
                return false;

            if (!inventory.TryFindFirstFreeSlotPublic(item, out Point targetSlot))
            {
                MessageWindow.Show("背包空间不足，无法取回。");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return false;
            }

            UnacceptTradeIfNeeded();
            Point origSlot = item.GridPosition;
            RemoveItemFromGrid(_myGrid, item);
            MoveMyTradeItemToInventory(item, origSlot, targetSlot, inventory);
            _hoveredItem = null;
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            return true;
        }

        private void MoveMyTradeItemToInventory(InventoryItem item, Point origSlot, Point invSlot, InventoryControl inventory)
        {
            byte tradeSlot = (byte)(origSlot.Y * TRADE_COLUMNS + origSlot.X);
            byte targetInventorySlot = inventory != null
                ? inventory.BagGridToServerSlot(invSlot)
                : (byte)(InventoryControl.InventorySlotOffsetConstant + (invSlot.Y * InventoryControl.Columns) + invSlot.X);
            var svc = _networkManager?.GetCharacterService();
            var state = _networkManager?.GetCharacterState();
            if (svc != null && state != null)
            {
                byte[] raw = item.RawData ?? Array.Empty<byte>();

                state.RemoveMyTradeItem(tradeSlot);
                state.EnqueuePendingTradeMove(fromTrade: true, fromSlot: tradeSlot, toSlot: targetInventorySlot);
                EnqueueTradeSend(async () =>
                {
                    await svc.SendStorageItemMoveAsync(
                        ItemStorageKind.Trade,
                        tradeSlot,
                        ItemStorageKind.Inventory,
                        targetInventorySlot,
                        _networkManager.TargetVersion,
                        raw);
                });

                MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
            }

            _myItems.Remove(item);
            inventory?.BringToFront();
        }

        private void ReturnDraggedItem()
        {
            if (_draggedItem != null && _draggedOriginalSlot.X >= 0)
            {
                PlaceItemOnGrid(_myGrid, _draggedItem, _draggedOriginalSlot);
            }
        }

        private void PlaceDraggedItem(Point newSlot)
        {
            if (_draggedItem == null) return;
            PlaceItemOnGrid(_myGrid, _draggedItem, newSlot);
        }

        private void CancelDragIfLocked()
        {
            if (_draggedItem == null) return;

            ReturnDraggedItem();
            _draggedItem = null;
            _draggedOriginalSlot = new Point(-1, -1);
            _pendingDropSlot = new Point(-1, -1);
        }

        // ═══════════════════════════════════════════════════════════════
        // STATE MANAGEMENT
        // ═══════════════════════════════════════════════════════════════
        private void EnsureCharacterState()
        {
            if (_characterState != null) return;

            _characterState = _networkManager?.GetCharacterState();
            if (_characterState != null)
            {
                _characterState.TradeWindowOpened += OnTradeWindowOpened;
                _characterState.TradeFinished += OnTradeFinished;
                _characterState.TradeItemsChanged += OnTradeItemsChanged;
                _characterState.TradeMoneyChanged += OnTradeMoneyChanged;
                _characterState.TradeButtonStateChanged += OnTradeButtonStateChanged;
            }
        }

        private void ApplyMyButtonState(TradeButtonStateChanged.TradeButtonState state, bool syncCharacterState = false)
        {
            _myButtonState = state;

            if (state == TradeButtonStateChanged.TradeButtonState.Red)
            {
                _myLockEndTime = DateTime.UtcNow.AddSeconds(TRADE_RED_SECONDS);
            }
            else
            {
                _myLockEndTime = DateTime.MinValue;
            }

            if (syncCharacterState)
            {
                _characterState?.SetMyTradeButtonState(state);
            }

            if (IsMyTradeLocked)
            {
                CancelDragIfLocked();
            }
        }

        private void ApplyPartnerButtonState(TradeButtonStateChanged.TradeButtonState state)
        {
            _partnerButtonState = state;

            if (state == TradeButtonStateChanged.TradeButtonState.Red)
            {
                _partnerLockEndTime = DateTime.UtcNow.AddSeconds(TRADE_RED_SECONDS);
            }
            else
            {
                _partnerLockEndTime = DateTime.MinValue;
            }
        }

        private void OnTradeWindowOpened()
        {
            if (_characterState == null) return;

            _partnerName = _characterState.TradePartnerName;
            _partnerLevel = _characterState.TradePartnerLevel;
            _partnerGuild = _characterState.TradePartnerGuild;

            MuGame.ScheduleOnMainThread(() =>
            {
                // Open inventory first so DockLeftOfInventory aligns TradeControl right beside it,
                // then Show() brings TradeControl to front cleanly above bottom HUD.
                var inventory = InventoryControl.Instance;
                inventory?.Show();
                inventory?.ClearMobilePreview();
                Show();
            });
        }

        private void OnTradeFinished(TradeFinished.TradeResult result)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                Hide();
            });
        }

        private void OnTradeItemsChanged()
        {
            if (_characterState == null) return;

            MuGame.ScheduleOnMainThread(() =>
            {
                RefreshTradeItems();
            });
        }

        private void OnTradeMoneyChanged()
        {
            if (_characterState == null) return;

            MuGame.ScheduleOnMainThread(() =>
            {
                _partnerMoney = _characterState.TradePartnerMoney;
                _myMoney = _characterState.MyTradeMoney;
            });
        }

        private void OnTradeButtonStateChanged()
        {
            if (_characterState == null) return;

            MuGame.ScheduleOnMainThread(() =>
            {
                ApplyMyButtonState(_characterState.MyTradeButtonState);
                ApplyPartnerButtonState(_characterState.PartnerTradeButtonState);
            });
        }

        private void UpdateTradeLockTimers()
        {
            var now = DateTime.UtcNow;

            if (_myButtonState == TradeButtonStateChanged.TradeButtonState.Red &&
                _myLockEndTime != DateTime.MinValue &&
                now >= _myLockEndTime)
            {
                // "Red" is a temporary warning state; it always returns to Unchecked.
                ApplyMyButtonState(TradeButtonStateChanged.TradeButtonState.Unchecked, true);
            }

            if (_partnerButtonState == TradeButtonStateChanged.TradeButtonState.Red &&
                _partnerLockEndTime != DateTime.MinValue &&
                now >= _partnerLockEndTime)
            {
                _partnerLockEndTime = DateTime.MinValue;
                _partnerButtonState = TradeButtonStateChanged.TradeButtonState.Unchecked;
                _characterState?.SetPartnerTradeButtonState(TradeButtonStateChanged.TradeButtonState.Unchecked);
            }
        }

        private void RefreshTradeItems()
        {
            if (_characterState == null) return;

            // Refresh partner items
            _partnerItems.Clear();
            ClearGrid(_partnerGrid);
            var partnerItems = _characterState.GetPartnerTradeItems();
            foreach (var kv in partnerItems)
            {
                byte slot = kv.Key;
                byte[] data = kv.Value;

                int gridX = slot % TRADE_COLUMNS;
                int gridY = slot / TRADE_COLUMNS;

                var def = ItemDatabase.GetItemDefinition(data)
                    ?? new ItemDefinition(0, ItemDatabase.GetItemName(data) ?? "Unknown Item", 1, 1, "Interface/newui_item_box.tga");

                var item = new InventoryItem(def, new Point(gridX, gridY), data, ItemDatabase.GetItemDurability(data));

                _partnerItems.Add(item);
                PlaceItemOnGrid(_partnerGrid, item, item.GridPosition);
            }

            // Refresh my items
            _myItems.Clear();
            ClearGrid(_myGrid);
            var myItems = _characterState.GetMyTradeItems();
            foreach (var kv in myItems)
            {
                byte slot = kv.Key;
                byte[] data = kv.Value;

                int gridX = slot % TRADE_COLUMNS;
                int gridY = slot / TRADE_COLUMNS;

                var def = ItemDatabase.GetItemDefinition(data)
                    ?? new ItemDefinition(0, ItemDatabase.GetItemName(data) ?? "Unknown Item", 1, 1, "Interface/newui_item_box.tga");

                var item = new InventoryItem(def, new Point(gridX, gridY), data, ItemDatabase.GetItemDurability(data));

                _myItems.Add(item);
                PlaceItemOnGrid(_myGrid, item, item.GridPosition);
            }
        }

        private void ClearTradeData()
        {
            _partnerName = string.Empty;
            _partnerLevel = 0;
            _partnerGuild = string.Empty;
            _partnerMoney = 0;
            _myMoney = 0;
            _myButtonState = TradeButtonStateChanged.TradeButtonState.Unchecked;
            _partnerButtonState = TradeButtonStateChanged.TradeButtonState.Unchecked;
            _myLockEndTime = DateTime.MinValue;
            _partnerLockEndTime = DateTime.MinValue;
            _isMoneyInputActive = false;
            _mobileMoneyPromptActive = false;
            _moneyInputText = string.Empty;
            _moneyInputBlinkTimer = 0;
            _moneyInputShowCursor = false;

            _partnerItems.Clear();
            _myItems.Clear();
            ClearGrid(_partnerGrid);
            ClearGrid(_myGrid);

            _draggedItem = null;
            _draggedOriginalSlot = new Point(-1, -1);
            _hoveredItem = null;
            _hoveredSlot = new Point(-1, -1);
            _pendingDropSlot = new Point(-1, -1);
            _itemTextureCache.Clear();
            _bmdPreviewCache.Clear();
        }

        private void BeginMoneyInput()
        {
            if (_isDragging || IsMyTradeLocked)
            {
                return;
            }

            _isMoneyInputActive = true;
            _moneyInputText = _myMoney == 0 ? string.Empty : _myMoney.ToString();
            _moneyInputBlinkTimer = 0;
            _moneyInputShowCursor = true;

            if (IsMobileTouch)
            {
                _mobileMoneyField ??= TextFieldControl.Create();
                _mobileMoneyField.NumericOnly = true;
                _mobileMoneyField.ShowQuickZenButtons = true;
                ulong available = (ulong)(_characterState?.InventoryZen ?? 0) + (ulong)_myMoney;
                bool zh = Localization.Loc.IsChinese;
                _mobileMoneyField.Label = zh ? "交易金币" : "Trade Zen";
                _mobileMoneyField.Placeholder = zh
                    ? $"输入交易金额（最多 {available:N0}）"
                    : $"Enter Zen (Max {available:N0})";
                _mobileMoneyField.Value = _myMoney == 0 ? string.Empty : _myMoney.ToString();
                _mobileMoneyPromptActive = true;
                _mobileMoneyField.OnFocus();
            }
        }

        private void CancelMoneyInput()
        {
            _isMoneyInputActive = false;
            _mobileMoneyPromptActive = false;
            _moneyInputText = string.Empty;
            _moneyInputBlinkTimer = 0;
            _moneyInputShowCursor = false;
        }

        private void HandleMoneyInputKeyboard()
        {
            if (!_isMoneyInputActive || !Visible)
            {
                return;
            }

            if (_currentGameTime != null)
            {
                _moneyInputBlinkTimer += _currentGameTime.ElapsedGameTime.TotalMilliseconds;
                if (_moneyInputBlinkTimer >= CursorBlinkIntervalMs)
                {
                    _moneyInputShowCursor = !_moneyInputShowCursor;
                    _moneyInputBlinkTimer = 0;
                }
            }

            KeyboardState keyboard = MuGame.Instance.Keyboard;
            KeyboardState previousKeyboard = MuGame.Instance.PrevKeyboard;
            Keys[] inputKeys = DesktopTextInputKeys.DigitsAndCommands;
            for (int i = 0; i < inputKeys.Length; i++)
            {
                Keys key = inputKeys[i];
                if (keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key))
                {
                    if (key == Keys.Back)
                    {
                        if (_moneyInputText.Length > 0)
                        {
                            _moneyInputText = _moneyInputText[..^1];
                        }
                    }
                    else if (key == Keys.Enter)
                    {
                        Scene?.ConsumeKeyboardEnter();
                        CommitMoneyInput();
                        _isMoneyInputActive = false;
                        return;
                    }
                    else if (key == Keys.Escape)
                    {
                        Scene?.ConsumeKeyboardEscape();
                        CancelMoneyInput();
                        return;
                    }
                    else if (TryGetDigitKey(key, out char digit))
                    {
                        if (_moneyInputText.Length < MoneyInputMaxDigits)
                        {
                            _moneyInputText += digit;
                        }
                    }
                }
            }
        }

        private static bool TryGetDigitKey(Keys key, out char digit)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
            {
                digit = (char)('0' + (key - Keys.D0));
                return true;
            }

            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                digit = (char)('0' + (key - Keys.NumPad0));
                return true;
            }

            digit = '\0';
            return false;
        }

        private void CommitMoneyInput()
        {
            if (_characterState == null)
            {
                return;
            }

            uint requested = 0;
            if (!string.IsNullOrWhiteSpace(_moneyInputText))
            {
                _ = uint.TryParse(_moneyInputText, out requested);
            }

            ulong available = (ulong)_characterState.InventoryZen + (ulong)_myMoney;
            ulong clamped = requested;
            if (clamped > available)
            {
                clamped = available;
            }
            if (clamped > MaxZen)
            {
                clamped = MaxZen;
            }
            uint amount = (uint)clamped;

            if (amount == _myMoney)
            {
                _moneyInputText = string.Empty;
                return;
            }

            _characterState.SetMyTradeMoney(amount);

            var svc = _networkManager?.GetCharacterService();
            if (svc != null)
            {
                EnqueueTradeSend(() => svc.SendTradeMoneyAsync(amount));
            }

            _moneyInputText = string.Empty;
        }

        private void CancelTrade()
        {
            var svc = _networkManager?.GetCharacterService();
            if (svc != null)
            {
                EnqueueTradeSend(svc.SendTradeCancelAsync);
            }
            Hide();
        }

        private void ToggleTradeButton()
        {
            bool accept = _myButtonState != TradeButtonStateChanged.TradeButtonState.Checked;

            if (accept && IsMyButtonCoolingDown)
            {
                // Still in "red" warning state; ignore accept attempts.
                return;
            }

            var svc = _networkManager?.GetCharacterService();
            if (svc == null)
            {
                _logger?.LogWarning("Not connected — cannot toggle trade button.");
                return;
            }

            ApplyMyButtonState(
                accept ? TradeButtonStateChanged.TradeButtonState.Checked : TradeButtonStateChanged.TradeButtonState.Unchecked,
                true);
            EnqueueTradeSend(() => svc.SendTradeButtonAsync(accept));
        }

        private void UnacceptTradeIfNeeded()
        {
            if (_myButtonState != TradeButtonStateChanged.TradeButtonState.Checked)
            {
                return;
            }

            var svc = _networkManager?.GetCharacterService();
            if (svc == null)
            {
                ApplyMyButtonState(TradeButtonStateChanged.TradeButtonState.Unchecked, true);
                return;
            }

            ApplyMyButtonState(TradeButtonStateChanged.TradeButtonState.Unchecked, true);
            EnqueueTradeSend(() => svc.SendTradeButtonAsync(false));
        }

        private void EnqueueTradeSend(Func<Task> sendAsync)
        {
            if (sendAsync == null) return;

            lock (_tradeSendLock)
            {
                _tradeSendChain = _tradeSendChain.ContinueWith(async previous =>
                {
                    try
                    {
                        if (previous.Exception != null)
                        {
                            _logger?.LogDebug(previous.Exception, "Previous trade send task faulted.");
                        }
                    }
                    catch
                    {
                        // ignore
                    }

                    try
                    {
                        await sendAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogError(ex, "Trade send task failed.");
                    }
                }, System.Threading.Tasks.TaskScheduler.Default).Unwrap();
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // HELPERS
        // ═══════════════════════════════════════════════════════════════
        private Rectangle Translate(Rectangle rect)
            => new(DisplayRectangle.X + rect.X, DisplayRectangle.Y + rect.Y, rect.Width, rect.Height);

        private InventoryItem GetItemAt(Point mousePos, List<InventoryItem> items, Rectangle gridRect)
        {
            if (!DisplayRectangle.Contains(mousePos)) return null;

            Point gridOrigin = new(DisplayRectangle.X + gridRect.X, DisplayRectangle.Y + gridRect.Y);

            foreach (var item in items)
            {
                var rect = new Rectangle(
                    gridOrigin.X + item.GridPosition.X * TRADE_SQUARE_WIDTH,
                    gridOrigin.Y + item.GridPosition.Y * TRADE_SQUARE_HEIGHT,
                    item.Definition.Width * TRADE_SQUARE_WIDTH,
                    item.Definition.Height * TRADE_SQUARE_HEIGHT);

                if (rect.Contains(mousePos)) return item;
            }

            return null;
        }

        private bool CanPlaceAt(InventoryItem[,] grid, Point gridSlot, InventoryItem item)
        {
            if (item?.Definition == null) return false;

            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    int gx = gridSlot.X + x;
                    int gy = gridSlot.Y + y;

                    if (gx < 0 || gx >= TRADE_COLUMNS || gy < 0 || gy >= TRADE_ROWS)
                        return false;

                    var occupant = grid[gx, gy];
                    if (occupant != null && occupant != item)
                        return false;
                }
            }

            return true;
        }

        private void PlaceItemOnGrid(InventoryItem[,] grid, InventoryItem item, Point slot)
        {
            item.GridPosition = slot;
            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    int gx = slot.X + x;
                    int gy = slot.Y + y;
                    if (gx >= 0 && gx < TRADE_COLUMNS && gy >= 0 && gy < TRADE_ROWS)
                    {
                        grid[gx, gy] = item;
                    }
                }
            }
        }

        private void RemoveItemFromGrid(InventoryItem[,] grid, InventoryItem item)
        {
            for (int y = 0; y < TRADE_ROWS; y++)
            {
                for (int x = 0; x < TRADE_COLUMNS; x++)
                {
                    if (grid[x, y] == item)
                    {
                        grid[x, y] = null;
                    }
                }
            }
        }

        private void ClearGrid(InventoryItem[,] grid) => Array.Clear(grid, 0, grid.Length);

        private int GetRemainingSeconds(DateTime until)
        {
            if (until == DateTime.MinValue) return 0;

            int remaining = (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds);
            return Math.Max(0, remaining);
        }

        private Texture2D ResolveItemTexture(InventoryItem item, int width, int height, bool animated)
        {
            if (item?.Definition == null) return null;

            string texturePath = item.Definition.TexturePath;
            if (string.IsNullOrEmpty(texturePath)) return null;

            bool isBmd = texturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase);

            if (!isBmd)
            {
                if (_itemTextureCache.TryGetValue(texturePath, out var cached) && cached != null)
                    return cached;

                var tex = TextureLoader.Instance.GetTexture2D(texturePath);
                if (tex != null) _itemTextureCache[texturePath] = tex;
                return tex;
            }

            var cacheKey = (item, width, height, animated);
            if (_bmdPreviewCache.TryGetValue(cacheKey, out var cachedPreview) && cachedPreview != null)
                return cachedPreview;

            bool isHovered = animated;

            // Material animation for non-hovered items (if enabled)
            if (!isHovered && Constants.ENABLE_ITEM_MATERIAL_ANIMATION)
            {
                try
                {
                    var mat = BmdPreviewRenderer.GetMaterialAnimatedPreview(item, width, height, _currentGameTime);
                    if (mat != null)
                    {
                        return mat;
                    }
                }
                catch { }
            }

            if (isHovered)
            {
                try
                {
                    var animatedTexture = BmdPreviewRenderer.GetAnimatedPreview(item, width, height, _currentGameTime);
                    if (animatedTexture != null)
                    {
                        _bmdPreviewCache[cacheKey] = animatedTexture;
                        return animatedTexture;
                    }
                }
                catch { return null; }
            }

            try
            {
                var preview = BmdPreviewRenderer.GetPreview(item, width, height);
                if (preview != null)
                {
                    _bmdPreviewCache[cacheKey] = preview;
                }
                return preview;
            }
            catch { return null; }
        }
    }
}

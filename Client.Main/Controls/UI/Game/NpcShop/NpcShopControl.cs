using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Client.Main;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Controls.UI;
using Client.Main.Models;
using Client.Main.Helpers;
using Client.Main.Networking.PacketHandling.Handlers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game
{
    public partial class NpcShopControl : UIControl
    {
        // ═══════════════════════════════════════════════════════════════
        // SHOP MODE
        // ═══════════════════════════════════════════════════════════════
        public enum ShopMode
        {
            BuyAndSell = 1,
            Repair = 2
        }

        // ═══════════════════════════════════════════════════════════════
        // WINDOW DIMENSIONS
        // ═══════════════════════════════════════════════════════════════
        private const int SHOP_COLUMNS = 8;
        private static bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;
        private static bool IsMobilePagedShop => IsMobileTouch && !IsSeason6;
        private static bool IsMobileEnlargedShop => IsMobilePagedShop && Constants.MOBILE_PANEL_SCALE > 1.12f;
        private static bool IsMobileLargeShop => IsMobilePagedShop && Constants.MOBILE_PANEL_SCALE > 1.45f;
        private static int SHOP_ROWS => IsSeason6 ? NpcShopLayout.GridRows : 15;
        private static int VisibleShopRows => IsMobileLargeShop ? 4 : (IsMobilePagedShop ? 8 : SHOP_ROWS);
        private int _mobilePageCount = 1;
        private int _mobileLayoutBuiltForRows = -1;
        private readonly Dictionary<InventoryItem, (int Page, Point VisualPos)> _mobilePagedLayout = new();
        private int MobilePageCount => IsMobilePagedShop ? Math.Max(1, _mobilePageCount) : 1;
        private int _shopSquareSize = 38;
        private int SHOP_SQUARE_WIDTH => IsSeason6 ? 32 : _shopSquareSize;
        private int SHOP_SQUARE_HEIGHT => IsSeason6 ? 32 : _shopSquareSize;

        private static int HEADER_HEIGHT => IsSeason6 ? NpcShopLayout.DragBarH : 46;

        private int GRID_WIDTH => SHOP_COLUMNS * SHOP_SQUARE_WIDTH;
        private int GRID_HEIGHT => VisibleShopRows * SHOP_SQUARE_HEIGHT;
        private int WINDOW_WIDTH => IsSeason6
            ? NpcShopLayout.PanelW
            : GRID_WIDTH + OrnateSidePad * 2;
        private int WindowHeight => IsSeason6
            ? NpcShopLayout.PanelH
            : GetOrnateWindowHeight();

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
        }

        private static readonly ItemGlowPalette GlowPalette = new(
            Theme.GlowNormal,
            Theme.GlowMagic,
            Theme.GlowExcellent,
            Theme.GlowAncient,
            Theme.GlowLegendary);

        private static NpcShopControl _instance;

        private readonly List<InventoryItem> _items = new();
        private readonly List<(InventoryItem Item, Rectangle Rect)> _jewelEntries = new();
        private readonly Dictionary<string, Texture2D> _itemTextureCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(InventoryItem item, int width, int height, bool animated), Texture2D> _bmdPreviewCache = new();

        private Rectangle _headerRect;
        private Rectangle _gridRect;
        private Rectangle _gridFrameRect;
        private Rectangle _buttonAreaRect;
        private Rectangle _footerRect;
        private Rectangle _closeButtonRect;
        private Rectangle _repairButtonRect;
        private Rectangle _repairAllButtonRect;
        private bool _repairButtonHovered;
        private bool _repairAllButtonHovered;
        private int _mobilePage;
        private Rectangle _mobilePrevPageRect;
        private Rectangle _mobileNextPageRect;
        private bool _mobilePrevPageHovered;
        private bool _mobileNextPageHovered;

        private int MobileRowStart => IsMobilePagedShop ? _mobilePage * VisibleShopRows : 0;
        private int MobileRowEnd => MobileRowStart + VisibleShopRows;

        private void EnsureMobilePageLayout()
        {
            if (!IsMobilePagedShop)
                return;

            if (_mobileLayoutBuiltForRows != VisibleShopRows || _mobilePagedLayout.Count != _items.Count)
                RebuildMobilePageLayout();
        }

        /// <summary>
        /// Assigns each shop item a non-overflowing (Page, VisualPos) within the mobile 8xVisibleShopRows grid
        /// while preserving item.GridPosition for server buy/sell slot addressing. Items that fit in their
        /// natural server row stay put; tall items crossing a page boundary move cleanly to the next page so
        /// they never spill over the Repair / Quick-Buy footer buttons.
        /// </summary>
        private void RebuildMobilePageLayout()
        {
            _mobilePagedLayout.Clear();
            int rows = VisibleShopRows;
            _mobileLayoutBuiltForRows = rows;

            if (!IsMobilePagedShop || _items.Count == 0 || rows <= 0)
            {
                _mobilePageCount = 1;
                _mobilePage = 0;
                return;
            }

            var ordered = new List<InventoryItem>(_items);
            ordered.Sort(static (a, b) =>
            {
                int cmp = a.GridPosition.Y.CompareTo(b.GridPosition.Y);
                return cmp != 0 ? cmp : a.GridPosition.X.CompareTo(b.GridPosition.X);
            });

            var pages = new List<bool[,]>();

            static bool CanPlace(bool[,] occ, int x, int y, int w, int h, int maxRows)
            {
                if (x < 0 || y < 0 || x + w > SHOP_COLUMNS || y + h > maxRows)
                    return false;
                for (int dy = 0; dy < h; dy++)
                {
                    for (int dx = 0; dx < w; dx++)
                    {
                        if (occ[x + dx, y + dy])
                            return false;
                    }
                }
                return true;
            }

            static void Mark(bool[,] occ, int x, int y, int w, int h)
            {
                for (int dy = 0; dy < h; dy++)
                {
                    for (int dx = 0; dx < w; dx++)
                    {
                        occ[x + dx, y + dy] = true;
                    }
                }
            }

            void EnsurePage(int pageIdx)
            {
                while (pages.Count <= pageIdx)
                    pages.Add(new bool[SHOP_COLUMNS, rows]);
            }

            int maxUsedPage = 0;
            foreach (var item in ordered)
            {
                int w = Math.Clamp(item.Definition?.Width ?? 1, 1, SHOP_COLUMNS);
                int h = Math.Clamp(item.Definition?.Height ?? 1, 1, rows);
                int prefPage = Math.Max(0, item.GridPosition.Y / rows);
                int prefY = Math.Max(0, item.GridPosition.Y % rows);
                int prefX = Math.Clamp(item.GridPosition.X, 0, SHOP_COLUMNS - w);

                EnsurePage(prefPage);
                if (CanPlace(pages[prefPage], prefX, prefY, w, h, rows))
                {
                    Mark(pages[prefPage], prefX, prefY, w, h);
                    _mobilePagedLayout[item] = (prefPage, new Point(prefX, prefY));
                    if (prefPage > maxUsedPage)
                        maxUsedPage = prefPage;
                    continue;
                }

                // Item overflows bottom of preferred page (or collides with a spilled item):
                // place cleanly on the next available page, preferring the same column first.
                bool placed = false;
                for (int p = prefPage + 1; !placed; p++)
                {
                    EnsurePage(p);
                    var occ = pages[p];

                    for (int y = 0; y <= rows - h && !placed; y++)
                    {
                        if (CanPlace(occ, prefX, y, w, h, rows))
                        {
                            Mark(occ, prefX, y, w, h);
                            _mobilePagedLayout[item] = (p, new Point(prefX, y));
                            if (p > maxUsedPage)
                                maxUsedPage = p;
                            placed = true;
                        }
                    }

                    for (int y = 0; y <= rows - h && !placed; y++)
                    {
                        for (int x = 0; x <= SHOP_COLUMNS - w && !placed; x++)
                        {
                            if (CanPlace(occ, x, y, w, h, rows))
                            {
                                Mark(occ, x, y, w, h);
                                _mobilePagedLayout[item] = (p, new Point(x, y));
                                if (p > maxUsedPage)
                                    maxUsedPage = p;
                                placed = true;
                            }
                        }
                    }
                }
            }

            _mobilePageCount = Math.Max(1, maxUsedPage + 1);
            _mobilePage = Math.Clamp(_mobilePage, 0, _mobilePageCount - 1);
        }

        private bool TryGetVisibleItemRect(InventoryItem item, Point gridOrigin, out Rectangle rect)
        {
            if (IsMobilePagedShop)
            {
                EnsureMobilePageLayout();
                if (!_mobilePagedLayout.TryGetValue(item, out var entry) || entry.Page != _mobilePage)
                {
                    rect = Rectangle.Empty;
                    return false;
                }

                int w = Math.Clamp(item.Definition.Width, 1, SHOP_COLUMNS);
                int h = Math.Clamp(item.Definition.Height, 1, VisibleShopRows);
                rect = new Rectangle(
                    gridOrigin.X + entry.VisualPos.X * SHOP_SQUARE_WIDTH,
                    gridOrigin.Y + entry.VisualPos.Y * SHOP_SQUARE_HEIGHT,
                    w * SHOP_SQUARE_WIDTH,
                    h * SHOP_SQUARE_HEIGHT);
                return true;
            }

            int rowStart = MobileRowStart;
            int rowEnd = MobileRowEnd;
            if (item.GridPosition.Y < rowStart || item.GridPosition.Y >= rowEnd)
            {
                rect = Rectangle.Empty;
                return false;
            }

            int visualY = item.GridPosition.Y - rowStart;
            rect = new Rectangle(
                gridOrigin.X + item.GridPosition.X * SHOP_SQUARE_WIDTH,
                gridOrigin.Y + visualY * SHOP_SQUARE_HEIGHT,
                item.Definition.Width * SHOP_SQUARE_WIDTH,
                item.Definition.Height * SHOP_SQUARE_HEIGHT);
            return true;
        }

        private void SetMobilePage(int page)
        {
            if (!IsMobilePagedShop)
                return;
            int next = Math.Clamp(page, 0, MobilePageCount - 1);
            if (next == _mobilePage)
                return;
            _mobilePage = next;
            _hoveredItem = null;
            _hoveredSlot = new Point(-1, -1);
        }

        // Bottom Quick-Buy Bar (买1 / ×5 / ×10 / 买满)
        private Rectangle _quickBuyAreaRect;
        private Rectangle _quickBuyStatusRect;
        private readonly Rectangle[] _quickBuyBtnRects = new Rectangle[4];
        private int _quickBuyHoveredIndex = -1;
        private InventoryItem _selectedShopItem;
        private volatile bool _isBatchBuying;
        private CancellationTokenSource _batchBuyCts;
        private TaskCompletionSource<(bool Success, string Reason)> _pendingBatchBuyTcs;
        private DateTime _batchBuyRequestSentUtc;
        private string _quickBuyStatusText = string.Empty;
        private bool _holdingBuy1;
        private double _holdBuy1Elapsed;
        private double _holdBuy1NextRepeat;

        private RenderTarget2D _staticSurface;
        private bool _staticSurfaceDirty = true;

        private Texture2D _s6Panel;
        private Texture2D _s6Rect;
        private Texture2D _s6DarkCard;
        private Texture2D _s6GridRow;
        private Texture2D _s6Close;
        private Texture2D _s6ButtonGold;
        private Task _season6AssetsTask;

        private SpriteFont _font;
        private CharacterState _characterState;

        private InventoryItem _hoveredItem;
        private Point _hoveredSlot = new(-1, -1);
        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        private GameTime _currentGameTime;

        internal void ClearMobileSelection()
        {
            CancelBatchBuy();
            _selectedShopItem = null;
            _quickBuyStatusText = string.Empty;
        }

        private bool _wasVisible;
        private bool _closeRequestSent;
        private bool _closeHovered;
        private bool _pendingShow;
        private bool _warmupComplete;
        private float _appliedPanelScale = -1f;

        // Drag support
        private bool _isDragging;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;

        // Repair mode
        private ShopMode _shopMode = ShopMode.BuyAndSell;
        private bool _isRepairShop = false;

        private NpcShopControl()
        {
            BuildLayoutMetrics();

            ControlSize = new Point(WINDOW_WIDTH, WindowHeight);
            ViewSize = ControlSize;
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.VerticalCenter | ControlAlign.Left;

            EnsureCharacterState();
        }

        public override bool NonDisposable => true;
        public static NpcShopControl Instance => _instance ??= new NpcShopControl();
        public static bool IsOpen => _instance?.Visible == true;

        /// <summary>
        /// Forces immediate position calculation based on Align property.
        /// Call this before showing the control to prevent position flickering.
        /// </summary>
        internal void DockNextToInventory()
        {
            if (!IsSeason6)
                UpdateLayoutForCurrentViewport(realignIfVisible: false);

            InventoryControl.DockLeftOfInventory(this, alignToInventoryY: true);
        }

        private void ForceAlignNow()
        {
            if (Parent == null || Align == ControlAlign.None)
                return;

            DockNextToInventory();
        }

        private void BuildQuickBuyRects(int x, int y, int width, int totalHeight = 72)
        {
            bool compact = totalHeight < 68;
            int statusH = compact ? 18 : 22;
            int btnYOffset = statusH + 4;
            int btnH = Math.Max(36, totalHeight - btnYOffset - 4);

            _quickBuyAreaRect = new Rectangle(x, y, width, totalHeight);
            _quickBuyStatusRect = new Rectangle(x, y + 1, width, statusH);

            const int gap = 7;
            int btnY = y + btnYOffset;
            int totalGap = gap * 3;
            int baseW = (width - totalGap) / 4;
            int lastW = width - totalGap - baseW * 3;

            int curX = x;
            for (int i = 0; i < 4; i++)
            {
                int w = i == 3 ? lastW : baseW;
                _quickBuyBtnRects[i] = new Rectangle(curX, btnY, w, btnH);
                curX += w + gap;
            }
        }

        internal void OnMobilePanelScaleChanged()
        {
            if (IsSeason6 || !IsMobilePagedShop)
                return;

            _appliedPanelScale = Constants.MOBILE_PANEL_SCALE;
            RebuildMobilePageLayout();
            _mobilePage = Math.Clamp(_mobilePage, 0, MobilePageCount - 1);
            UpdateLayoutForCurrentViewport(realignIfVisible: Visible);
        }

        private void UpdateLayoutForCurrentViewport(bool realignIfVisible = false)
        {
            int previousSquare = _shopSquareSize;
            _appliedPanelScale = Constants.MOBILE_PANEL_SCALE;
            BuildLayoutMetrics();
            var newSize = new Point(WINDOW_WIDTH, WindowHeight);
            if (ControlSize != newSize || ViewSize != newSize)
            {
                ControlSize = newSize;
                ViewSize = newSize;
                InvalidateStaticSurface();
            }

            if (previousSquare != _shopSquareSize)
            {
                _bmdPreviewCache.Clear();
                InvalidateStaticSurface();
            }

            if (realignIfVisible && Visible)
            {
                DockNextToInventory();
            }
        }

        private void BuildLayoutMetrics()
        {
            if (IsSeason6)
            {
                _headerRect = new Rectangle(0, 0, NpcShopLayout.PanelW, NpcShopLayout.DragBarH);
                _gridFrameRect = new Rectangle(NpcShopLayout.CardX, NpcShopLayout.CardY,
                    NpcShopLayout.CardW, NpcShopLayout.CardH);
                _gridRect = new Rectangle(NpcShopLayout.GridX, NpcShopLayout.GridY,
                    NpcShopLayout.GridCols * SHOP_SQUARE_WIDTH,
                    NpcShopLayout.GridRows * SHOP_SQUARE_HEIGHT);
                _buttonAreaRect = _isRepairShop
                    ? new Rectangle(NpcShopLayout.RepairButtonX, NpcShopLayout.RepairButtonY,
                        NpcShopLayout.RepairButtonW * 2 + NpcShopLayout.RepairButtonGap,
                        NpcShopLayout.RepairButtonH)
                    : Rectangle.Empty;
                _footerRect = new Rectangle(0, NpcShopLayout.FooterY,
                    NpcShopLayout.PanelW, NpcShopLayout.FooterH);
                _closeButtonRect = new Rectangle(NpcShopLayout.CloseX, NpcShopLayout.CloseY,
                    NpcShopLayout.CloseW, NpcShopLayout.CloseH);
                _repairButtonRect = new Rectangle(NpcShopLayout.RepairButtonX, NpcShopLayout.RepairButtonY,
                    NpcShopLayout.RepairButtonW, NpcShopLayout.RepairButtonH);
                _repairAllButtonRect = new Rectangle(
                    NpcShopLayout.RepairButtonX + NpcShopLayout.RepairButtonW + NpcShopLayout.RepairButtonGap,
                    NpcShopLayout.RepairButtonY, NpcShopLayout.RepairButtonW, NpcShopLayout.RepairButtonH);
                BuildQuickBuyRects(18, 636, NpcShopLayout.PanelW - 36);
                return;
            }

            BuildOrnateLayout();
        }

        public override async System.Threading.Tasks.Task Load()
        {
            await base.Load();
            _font = GraphicsManager.Instance.Font;
            if (IsSeason6)
                await EnsureSeason6AssetsAsync();
            else
                await S6ClassicFrame.EnsureLoadedAsync();
            InvalidateStaticSurface();
        }

        public Task EnsureSeason6AssetsAsync()
        {
            if (!IsSeason6)
                return Task.CompletedTask;
            return _season6AssetsTask ??= LoadSeason6AssetsAsync();
        }

        private async Task LoadSeason6AssetsAsync()
        {
            async Task<Texture2D> Load(string path, string fallback = null)
            {
                try { return await UiThemeManager.LoadThemeTextureAsync(path, fallback); }
                catch { return null; }
            }

            _s6Panel = await Load("Interface/Imprint/imprint_panel.OZP", "Interface/GFx/NpcShop_I3.ozd");
            _s6Rect = await Load("Interface/Inventory/inv_rect.OZP");
            _s6DarkCard = await Load("Interface/Imprint/imprint_dark_card.OZP");
            _s6GridRow = await Load("Interface/Inventory/inv_grid_row.OZP");
            _s6Close = await Load("Interface/Imprint/imprint_close.OZP", "Interface/newui_exit_00.tga");
            _s6ButtonGold = await Load("Interface/Inventory/inv_btn_gold.OZP");
            InvalidateStaticSurface();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            EnsureCharacterState();

            // Handle deferred show - wait one frame after warmup to avoid black screen
            if (_pendingShow && !Visible)
            {
                if (_warmupComplete)
                {
                    // Warmup done in previous frame, now safe to show
                    Visible = true;
                    BringToFront();
                    SoundController.Instance.PlayBuffer("Sound/iCreateWindow.wav");
                    _pendingShow = false;
                    _warmupComplete = false;
                }
                else
                {
                    // Do warmup this frame, show next frame
                    WarmupTexturesSync();
                    InvalidateStaticSurface();
                    EnsureStaticSurface();
                    _warmupComplete = true;
                }
            }

            if (Visible)
            {
                _currentGameTime = gameTime;

                if (!IsSeason6 && IsMobilePagedShop && MathF.Abs(_appliedPanelScale - Constants.MOBILE_PANEL_SCALE) > 0.001f)
                {
                    _appliedPanelScale = Constants.MOBILE_PANEL_SCALE;
                    UpdateLayoutForCurrentViewport(realignIfVisible: true);
                }

                if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                    MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
                {
                    Visible = false;
                    HandleVisibilityLost();
                    _wasVisible = false;
                    return;
                }

                // Handle 'L' key for repair mode toggle (only if repair shop and no dragged item)
                if (_isRepairShop &&
                    Scene?.IsTextInputActive != true &&
                    MuGame.Instance.Keyboard.IsKeyDown(Keys.L) &&
                    MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.L))
                {
                    // Only toggle if not dragging an item
                    if (InventoryControl.Instance?.GetDraggedItem() == null)
                    {
                        ToggleRepairMode();
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    }
                }

                Point mousePos = MuGame.Instance.UiMouseState.Position;
                if (InventoryControl.Instance?.IsPointOverMobileTooltipCard(mousePos) == true)
                {
                    _wasVisible = Visible;
                    return;
                }
                bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
                bool leftJustPressed = leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
                bool leftJustReleased = !leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

                UpdateChromeHover(mousePos);

                // Handle close button
                if (leftJustPressed && _closeHovered)
                {
                    CloseShop(alsoCloseInventory: true);
                    return;
                }

                if (IsMobilePagedShop && leftJustPressed)
                {
                    if (_mobilePrevPageHovered)
                    {
                        SetMobilePage(_mobilePage - 1);
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        Scene?.SetMouseInputConsumed();
                        return;
                    }
                    if (_mobileNextPageHovered)
                    {
                        SetMobilePage(_mobilePage + 1);
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        Scene?.SetMouseInputConsumed();
                        return;
                    }
                }

                // Handle repair buttons (only if repair shop)
                if (_isRepairShop && leftJustPressed)
                {
                    if (_repairButtonHovered)
                    {
                        // Toggle repair mode
                        ToggleRepairMode();
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        return;
                    }
                    else if (_repairAllButtonHovered)
                    {
                        // Prompt confirmation with item list and NPC-discounted repair cost, repairing equipped + bag items
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        if (InventoryControl.Instance != null)
                        {
                            InventoryControl.Instance.PromptRepairAllDamagedItems(npcDiscount: true);
                        }
                        else
                        {
                            var svc = MuGame.Network?.GetCharacterService();
                            if (svc != null)
                                _ = svc.SendRepairItemRequestAsync(0xFF, false);
                        }
                        return;
                    }
                }

                // Window dragging is intentionally disabled so interactive NPC shop stays locked beside Inventory.
                _isDragging = false;
                UpdateHoldBuy1Repeat(gameTime, leftPressed, mousePos);
                UpdateHoverState();
                HandleMouseInput();
            }
            else if (_wasVisible)
            {
                HandleVisibilityLost();
            }

            _wasVisible = Visible;
        }

        private bool IsMouseOverDragArea(Point mousePos)
        {
            mousePos = PointerForHitTest(mousePos);
            Rectangle headerScreen = Translate(_headerRect);
            Rectangle closeScreen = Translate(_closeButtonRect);
            return headerScreen.Contains(mousePos) && !closeScreen.Contains(mousePos);
        }

        private void UpdateChromeHover(Point mousePos)
        {
            mousePos = PointerForHitTest(mousePos);
            var closeRect = Translate(_closeButtonRect);
            _closeHovered = closeRect.Contains(mousePos);
            _mobilePrevPageHovered = IsMobilePagedShop && Translate(_mobilePrevPageRect).Contains(mousePos);
            _mobileNextPageHovered = IsMobilePagedShop && Translate(_mobileNextPageRect).Contains(mousePos);
            _quickBuyHoveredIndex = GetQuickBuyButtonAtScreenPos(mousePos);

            // Handle repair button hover (only show if repair shop)
            if (_isRepairShop)
            {
                var repairRect = Translate(_repairButtonRect);
                var repairAllRect = Translate(_repairAllButtonRect);
                _repairButtonHovered = repairRect.Contains(mousePos);
                _repairAllButtonHovered = repairAllRect.Contains(mousePos);
            }
            else
            {
                _repairButtonHovered = false;
                _repairAllButtonHovered = false;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;

            if (IsSeason6)
                EnsureStaticSurface();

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
                if (!IsSeason6)
                {
                    DrawOrnateShop(spriteBatch);
                    return;
                }

                if (_staticSurface != null && !_staticSurface.IsDisposed)
                {
                    spriteBatch.Draw(_staticSurface, DisplayRectangle, Color.White * Alpha);
                }

                var pixel = GraphicsManager.Instance.Pixel;
                ItemGridRenderHelper.DrawGridOverlays(spriteBatch, pixel, DisplayRectangle, _gridRect, _hoveredItem, _hoveredSlot,
                                                      SHOP_SQUARE_WIDTH, SHOP_SQUARE_HEIGHT, Theme.SlotHover, Theme.Accent, Alpha);
                DrawShopItems(spriteBatch);
                DrawCloseButton(spriteBatch);
                if (_isRepairShop)
                {
                    DrawRepairButtons(spriteBatch);
                }
                DrawQuickBuySection(spriteBatch);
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
                if (IsSeason6)
                    DrawTooltip(spriteBatch);
                else
                    DrawOrnateTooltip(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        public override void Dispose()
        {
            base.Dispose();

            if (_characterState != null)
            {
                _characterState.ShopItemsChanged -= RefreshShopContent;
                _characterState = null;
            }

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = null;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            UpdateLayoutForCurrentViewport(realignIfVisible: true);
        }

        // ═══════════════════════════════════════════════════════════════
        // DRAWING PRIMITIVES
        // ═══════════════════════════════════════════════════════════════

        private void DrawWindowBackground(SpriteBatch spriteBatch, Rectangle rect)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            spriteBatch.Draw(pixel, rect, Theme.BorderOuter);

            var innerRect = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);
            UiDrawHelper.DrawVerticalGradient(spriteBatch, innerRect, Theme.BgDark, Theme.BgDarkest);

            spriteBatch.Draw(pixel, new Rectangle(innerRect.X, innerRect.Y, innerRect.Width, 1), Theme.BorderInner * 0.5f);
            spriteBatch.Draw(pixel, new Rectangle(innerRect.X, innerRect.Y, 1, innerRect.Height), Theme.BorderInner * 0.3f);

            UiDrawHelper.DrawCornerAccents(spriteBatch, rect, Theme.Accent * 0.4f);
        }

        private void DrawPanel(SpriteBatch spriteBatch, Rectangle rect, Color bgColor, bool withBorder = true)
        {
            UiDrawHelper.DrawPanel(spriteBatch, rect, bgColor,
                withBorder ? Theme.BorderInner * 0.8f : (Color?)null,
                withBorder ? Theme.BorderOuter : (Color?)null,
                withBorder ? Theme.BorderInner * 0.6f : null);
        }

        private void EnsureStaticSurface()
        {
            if (!_staticSurfaceDirty && _staticSurface != null && !_staticSurface.IsDisposed)
                return;

            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null) return;

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = Client.Main.Graphics.UiRenderTargetPool.Rent(gd, WINDOW_WIDTH, WindowHeight);

            var previousTargets = gd.GetRenderTargets();
            gd.SetRenderTarget(_staticSurface);
            gd.Clear(Color.Transparent);

            var spriteBatch = GraphicsManager.Instance.Sprite;
            using (new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp))
            {
                DrawStaticElements(spriteBatch);
            }

            gd.SetRenderTargets(previousTargets);
            _staticSurfaceDirty = false;
        }

        private void InvalidateStaticSurface() => _staticSurfaceDirty = true;

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            BuildLayoutMetrics();
            ControlSize = new Point(WINDOW_WIDTH, WindowHeight);
            ViewSize = ControlSize;
            if (Visible)
                ForceAlignNow();
            if (IsSeason6)
            {
                _season6AssetsTask = null;
                _ = EnsureSeason6AssetsAsync();
            }
            else
            {
                _s6Panel = null;
                _s6Rect = null;
                _s6DarkCard = null;
                _s6GridRow = null;
                _s6Close = null;
                _s6ButtonGold = null;
                _season6AssetsTask = null;
            }
            InvalidateStaticSurface();
        }

        private void DrawStaticElements(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            if (IsSeason6)
            {
                DrawSeason6StaticElements(spriteBatch);
                return;
            }

        }

        private void DrawSeason6StaticElements(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            var fullRect = new Rectangle(0, 0, WINDOW_WIDTH, WindowHeight);
            if (IsUsableTexture(_s6Panel))
                spriteBatch.Draw(_s6Panel, fullRect, Color.White);
            else
                DrawWindowBackground(spriteBatch, fullRect);

            if (_font != null)
            {
                string title = Localization.Loc.IsChinese ? "商店" : "Merchant";
                float scale = 13f / 25f;
                Vector2 size = _font.MeasureString(title) * scale;
                Vector2 pos = new((WINDOW_WIDTH - size.X) / 2f, 65f - size.Y / 2f);
                spriteBatch.DrawString(_font, title, pos + Vector2.One, Color.Black * 0.6f,
                    0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, title, pos, Theme.TextWhite,
                    0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            if (IsUsableTexture(_s6DarkCard))
                spriteBatch.Draw(_s6DarkCard, _gridFrameRect, Color.White);
            if (IsUsableTexture(_s6Rect))
                DrawNineSlice(spriteBatch, _s6Rect, _gridFrameRect);
            else if (!IsUsableTexture(_s6DarkCard))
                DrawPanel(spriteBatch, _gridFrameRect, Theme.BgMid);

            if (IsUsableTexture(_s6GridRow))
            {
                for (int row = 0; row < SHOP_ROWS; row++)
                {
                    var rowRect = new Rectangle(_gridRect.X, _gridRect.Y + row * SHOP_SQUARE_HEIGHT,
                        _gridRect.Width, SHOP_SQUARE_HEIGHT);
                    spriteBatch.Draw(_s6GridRow, rowRect, Color.White);
                }
            }
            else
            {
                spriteBatch.Draw(pixel, _gridRect, Theme.SlotBg);
                for (int x = 1; x < SHOP_COLUMNS; x++)
                    spriteBatch.Draw(pixel, new Rectangle(_gridRect.X + x * SHOP_SQUARE_WIDTH, _gridRect.Y, 1, _gridRect.Height), Theme.SlotBorder);
                for (int y = 1; y < SHOP_ROWS; y++)
                    spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Y + y * SHOP_SQUARE_HEIGHT, _gridRect.Width, 1), Theme.SlotBorder);
            }
        }

        private static bool IsUsableTexture(Texture2D texture)
            => texture != null && !texture.IsDisposed;

        private static void DrawNineSlice(SpriteBatch spriteBatch, Texture2D texture, Rectangle destination, int margin = 8)
        {
            if (!IsUsableTexture(texture) || destination.Width <= margin * 2 || destination.Height <= margin * 2)
            {
                if (IsUsableTexture(texture)) spriteBatch.Draw(texture, destination, Color.White);
                return;
            }

            int sw = texture.Width - margin * 2;
            int sh = texture.Height - margin * 2;
            int dw = destination.Width - margin * 2;
            int dh = destination.Height - margin * 2;
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Y, margin, margin), new Rectangle(0, 0, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Y, margin, margin), new Rectangle(texture.Width - margin, 0, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Bottom - margin, margin, margin), new Rectangle(0, texture.Height - margin, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Bottom - margin, margin, margin), new Rectangle(texture.Width - margin, texture.Height - margin, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Y, dw, margin), new Rectangle(margin, 0, sw, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Bottom - margin, dw, margin), new Rectangle(margin, texture.Height - margin, sw, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Y + margin, margin, dh), new Rectangle(0, margin, margin, sh), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Y + margin, margin, dh), new Rectangle(texture.Width - margin, margin, margin, sh), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Y + margin, dw, dh), new Rectangle(margin, margin, sw, sh), Color.White);
        }

        private void DrawRepairButtons(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _font == null) return;

            // Draw Repair button
            var repairRect = Translate(_repairButtonRect);
            Color repairBg = _shopMode == ShopMode.Repair ? Theme.AccentDim : Theme.BgLight;
            Color repairBorder = _repairButtonHovered ? Theme.Accent : Theme.BorderInner;
            UiDrawHelper.DrawPanel(spriteBatch, repairRect, repairBg, repairBorder, Theme.BorderOuter);

            // Draw "Repair item" text for Repair
            string repairText = "Repair item";
            float scale = 0.4f;
            Vector2 textSize = _font.MeasureString(repairText) * scale;
            Vector2 textPos = new(repairRect.X + (repairRect.Width - textSize.X) / 2,
                                  repairRect.Y + (repairRect.Height - textSize.Y) / 2);
            spriteBatch.DrawString(_font, repairText, textPos + Vector2.One, Color.Black * 0.6f,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, repairText, textPos, Theme.TextWhite,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

            // Draw Repair All button
            var repairAllRect = Translate(_repairAllButtonRect);
            Color repairAllBorder = _repairAllButtonHovered ? Theme.Accent : Theme.BorderInner;
            UiDrawHelper.DrawPanel(spriteBatch, repairAllRect, Theme.BgLight, repairAllBorder, Theme.BorderOuter);

            // Draw "Repair all" text for Repair All
            string allText = "Repair all";
            scale = 0.4f;
            textSize = _font.MeasureString(allText) * scale;
            textPos = new(repairAllRect.X + (repairAllRect.Width - textSize.X) / 2,
                          repairAllRect.Y + (repairAllRect.Height - textSize.Y) / 2);
            spriteBatch.DrawString(_font, allText, textPos + Vector2.One, Color.Black * 0.6f,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, allText, textPos, Theme.TextWhite,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        // ═══════════════════════════════════════════════════════════════
        // DYNAMIC DRAWING
        // ═══════════════════════════════════════════════════════════════

        private void DrawCloseButton(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var rect = Translate(_closeButtonRect);
            if (IsSeason6 && IsUsableTexture(_s6Close))
            {
                spriteBatch.Draw(_s6Close, rect, Color.White);
                return;
            }
            Color btnColor = _closeHovered ? Theme.Accent : Theme.TextGray;

            // Draw X symbol
            int cx = rect.X + rect.Width / 2;
            int cy = rect.Y + rect.Height / 2;
            int halfSize = 6;
            int thickness = 2;

            // Draw diagonal lines for X
            for (int i = -halfSize; i <= halfSize; i++)
            {
                spriteBatch.Draw(pixel, new Rectangle(cx + i - thickness / 2, cy + i - thickness / 2, thickness, thickness), btnColor);
                spriteBatch.Draw(pixel, new Rectangle(cx + i - thickness / 2, cy - i - thickness / 2, thickness, thickness), btnColor);
            }
        }

        private void DrawShopItems(SpriteBatch spriteBatch)
        {
            var font = _font ?? GraphicsManager.Instance.Font;
            Point gridOrigin = new(DisplayRectangle.X + _gridRect.X, DisplayRectangle.Y + _gridRect.Y);
            var pixel = GraphicsManager.Instance.Pixel;
            _jewelEntries.Clear();

            foreach (var item in _items)
            {
                if (!TryGetVisibleItemRect(item, gridOrigin, out var rect))
                    continue;

                bool isSelected = item == _selectedShopItem;
                bool isHovered = item == _hoveredItem || isSelected;
                Texture2D texture = ResolveItemTexture(item, rect.Width, rect.Height, isHovered);

                // Glow similar to inventory/vault
                Color glowColor = ItemUiHelper.GetItemGlowColor(item, GlowPalette);
                if (glowColor.A > 0 || isHovered)
                {
                    Color finalGlow = isHovered ? Color.Lerp(glowColor, Theme.Accent, 0.4f) : glowColor;
                    finalGlow.A = (byte)Math.Min(255, finalGlow.A + (isHovered ? 40 : 0));
                    ItemUiHelper.DrawItemGlow(spriteBatch, pixel, rect, finalGlow);
                }

                // Cell background
                if (pixel != null)
                {
                    var bgRect = new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
                    spriteBatch.Draw(pixel, bgRect, isSelected ? Theme.SlotSelected : (isHovered ? Theme.SlotHover : Theme.SlotBg));
                    if (isSelected)
                    {
                        UiDrawHelper.DrawBorder(spriteBatch, rect, Theme.AccentBright * Alpha, 2);
                    }
                }

                if (texture != null)
                {
                    spriteBatch.Draw(texture, rect, Color.White * Alpha);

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
                    ItemGridRenderHelper.DrawItemStackCount(spriteBatch, font, rect, item.Durability, Theme.TextGold, Alpha);
                }

                ItemGridRenderHelper.DrawItemLevelBadge(spriteBatch, GraphicsManager.Instance.Pixel, font, rect, item.Details.Level,
               lvl => lvl >= 9 ? Theme.AccentBright :
                      lvl >= 7 ? Theme.Accent :
                      lvl >= 4 ? Theme.AccentDim :
                      Theme.TextGray,
               new Color(0, 0, 0, 180));

                if (_jewelEntries.Count > 0)
                {
                    JewelShineOverlay.DrawBatch(spriteBatch, _jewelEntries, _currentGameTime, Alpha, UiScaler.SpriteTransform);
                }
            }
        }

        private void DrawTooltip(SpriteBatch spriteBatch)
        {
            if (_hoveredItem == null || _font == null) return;

            var lines = ItemUiHelper.BuildTooltipLines(_hoveredItem, new Core.Utilities.ItemTooltip.ItemTooltipContext
            {
                Type = Core.Utilities.ItemTooltip.ItemTooltipType.NpcShop,
                NpcShopOpen = true,
            });
            if (_selectedShopItem == _hoveredItem)
            {
                lines.Add((Localization.Loc.IsChinese ? "点下方「买1 / ×5 / ×10 / 买满」快捷购买" : "Use Quick-Buy buttons below", Theme.TextGold));
            }
            const float scale = 0.44f;
            const int lineSpacing = 4;
            const int paddingX = 14;
            const int paddingY = 12;

            int maxWidth = 0;
            int totalHeight = 0;
            foreach (var (text, _) in lines)
            {
                Vector2 sz = _font.MeasureString(text) * scale;
                maxWidth = Math.Max(maxWidth, (int)MathF.Ceiling(sz.X));
                totalHeight += (int)MathF.Ceiling(sz.Y) + lineSpacing;
            }
            totalHeight += 6;

            int tooltipWidth = maxWidth + paddingX * 2;
            int tooltipHeight = totalHeight + paddingY * 2;

            Point mouse = MuGame.Instance.UiMouseState.Position;
            Point gridOrigin = new(DisplayRectangle.X + _gridRect.X, DisplayRectangle.Y + _gridRect.Y);
            if (!TryGetVisibleItemRect(_hoveredItem, gridOrigin, out var itemRect))
            {
                itemRect = new Rectangle(
                    gridOrigin.X + _hoveredItem.GridPosition.X * SHOP_SQUARE_WIDTH,
                    gridOrigin.Y + Math.Max(0, _hoveredItem.GridPosition.Y - MobileRowStart) * SHOP_SQUARE_HEIGHT,
                    _hoveredItem.Definition.Width * SHOP_SQUARE_WIDTH,
                    _hoveredItem.Definition.Height * SHOP_SQUARE_HEIGHT);
            }

            Rectangle tooltipRect = IsMobileTouch
                ? new(DisplayRectangle.Right + 10, itemRect.Y, tooltipWidth, tooltipHeight)
                : new(mouse.X + 16, mouse.Y + 16, tooltipWidth, tooltipHeight);
            Rectangle screenBounds = new(0, 0, UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);

            if (tooltipRect.Intersects(itemRect))
            {
                tooltipRect.X = itemRect.X - tooltipWidth - 8;
                tooltipRect.Y = itemRect.Y;

                if (tooltipRect.X < 10 || tooltipRect.Intersects(itemRect))
                {
                    tooltipRect.X = itemRect.X;
                    tooltipRect.Y = itemRect.Y - tooltipHeight - 8;

                    if (tooltipRect.Y < 10)
                    {
                        tooltipRect.X = itemRect.X;
                        tooltipRect.Y = itemRect.Bottom + 8;
                    }
                }
            }

            tooltipRect.X = Math.Clamp(tooltipRect.X, 10, screenBounds.Right - tooltipRect.Width - 10);
            tooltipRect.Y = Math.Clamp(tooltipRect.Y, 10, screenBounds.Bottom - tooltipRect.Height - 10);

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var shadowRect = new Rectangle(tooltipRect.X + 4, tooltipRect.Y + 4, tooltipRect.Width, tooltipRect.Height);
            spriteBatch.Draw(pixel, shadowRect, Color.Black * 0.5f);

            UiDrawHelper.DrawVerticalGradient(spriteBatch, tooltipRect, new Color(20, 24, 32, 252), new Color(12, 14, 18, 254));

            bool isExcellent = _hoveredItem.Details.IsExcellent;
            bool isAncient = _hoveredItem.Details.IsAncient;
            bool isHighLevel = _hoveredItem.Details.Level >= 7;

            Color borderColor = isExcellent ? Theme.GlowExcellent :
                                isAncient ? Theme.GlowAncient :
                                isHighLevel ? Theme.Accent :
                                Theme.TextWhite;

            const int borderThickness = 2;
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Y, tooltipRect.Width, borderThickness), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Bottom - borderThickness, tooltipRect.Width, borderThickness), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Y, borderThickness, tooltipRect.Height), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.Right - borderThickness, tooltipRect.Y, borderThickness, tooltipRect.Height), borderColor);

            int textY = tooltipRect.Y + paddingY;
            bool firstLine = true;
            for (int row = 0; row < lines.Count; row++)
            {
                var (text, color) = lines[row];
                Vector2 textSize = _font.MeasureString(text) * scale;
                int textX = tooltipRect.X + (tooltipRect.Width - (int)textSize.X) / 2;

                spriteBatch.DrawString(_font, text, new Vector2(textX + 1, textY + 1), Color.Black * 0.7f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                Color lineColor = color;
                ItemUiHelper.DrawTooltipRow(spriteBatch, _font, lines, row, text, new Vector2(textX, textY), lineColor, scale,
                    new Rectangle(tooltipRect.X + 4, textY, tooltipRect.Width - 8, (int)MathF.Ceiling(textSize.Y)));

                textY += (int)textSize.Y + lineSpacing;

                if (firstLine)
                {
                    textY += 2;
                    spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X + 8, textY, tooltipRect.Width - 16, 1), borderColor * 0.3f);
                    textY += 4;
                    firstLine = false;
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // INPUT HANDLING
        // ═══════════════════════════════════════════════════════════════

        private void HandleMouseInput()
        {
            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;

            bool leftJustPressed = mouse.LeftButton == ButtonState.Pressed &&
                                   prev.LeftButton == ButtonState.Released;
            bool rightJustPressed = !IsMobileTouch &&
                                    mouse.RightButton == ButtonState.Pressed &&
                                    prev.RightButton == ButtonState.Released;

            if (!leftJustPressed && !rightJustPressed) return;

            // Prevent input when a modal dialog is open (e.g., sell confirmation)
            if (IsModalDialogOpen()) return;
            if (Scene?.FocusControl != this) return;

            // Ignore shop clicks while dragging an item from inventory/vault (so a sell drop doesn't auto-buy a shop item)
            if (InventoryControl.Instance?.GetDraggedItem() != null || VaultControl.Instance?.GetDraggedItem() != null)
            {
                Scene?.SetMouseInputConsumed();
                return;
            }

            Point mousePos = PointerForHitTest(mouse.Position);

            if (DisplayRectangle.Contains(mousePos))
            {
                Scene?.SetMouseInputConsumed();
            }

            if (rightJustPressed)
            {
                if (_hoveredItem == null) return;
                _selectedShopItem = _hoveredItem;
                _quickBuyStatusText = string.Empty;
                byte rSlot = (byte)(_hoveredItem.GridPosition.Y * SHOP_COLUMNS + _hoveredItem.GridPosition.X);
                var rSvc = MuGame.Network?.GetCharacterService();
                if (rSvc != null)
                {
                    _ = rSvc.SendBuyItemFromNpcRequestAsync(rSlot);
                }
                return;
            }

            int qbBtnIndex = GetQuickBuyButtonAtScreenPos(mousePos);
            if (qbBtnIndex >= 0 || Translate(_quickBuyAreaRect).Contains(mousePos))
            {
                if (qbBtnIndex >= 0)
                {
                    HandleQuickBuyButtonPressed(qbBtnIndex);
                }
                return;
            }

            if (IsMobileTouch)
            {
                var tappedItem = GetItemAt(mouse.Position);
                if (tappedItem == null)
                {
                    if (!_isBatchBuying)
                    {
                        _selectedShopItem = null;
                        _quickBuyStatusText = string.Empty;
                    }
                    return;
                }

                InventoryControl.Instance?.ClearMobilePreview();

                if (_selectedShopItem != tappedItem)
                {
                    CancelBatchBuy();
                    _selectedShopItem = tappedItem;
                    _quickBuyStatusText = string.Empty;
                }
                _hoveredItem = tappedItem;
                _hoveredSlot = tappedItem.GridPosition;
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            if (_hoveredItem == null) return;

            _selectedShopItem = _hoveredItem;
            _quickBuyStatusText = string.Empty;
            byte slot = (byte)(_hoveredItem.GridPosition.Y * SHOP_COLUMNS + _hoveredItem.GridPosition.X);
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendBuyItemFromNpcRequestAsync(slot);
            }
        }

        private int GetQuickBuyButtonAtScreenPos(Point screenMousePos)
        {
            var area = Translate(_quickBuyAreaRect);
            if (area.IsEmpty)
                return -1;

            // Expand vertical touch zone slightly across the button strip so top/bottom border taps never miss
            int stripTop = DisplayRectangle.Y + _quickBuyBtnRects[0].Y - 3;
            int stripBottom = area.Bottom + 3;
            if (screenMousePos.Y < stripTop || screenMousePos.Y > stripBottom ||
                screenMousePos.X < area.X - 2 || screenMousePos.X > area.Right + 2)
            {
                return -1;
            }

            // Partition horizontally by midpoints between buttons so there are zero dead gaps between buttons
            int mid01 = DisplayRectangle.X + (_quickBuyBtnRects[0].Right + _quickBuyBtnRects[1].X) / 2;
            int mid12 = DisplayRectangle.X + (_quickBuyBtnRects[1].Right + _quickBuyBtnRects[2].X) / 2;
            int mid23 = DisplayRectangle.X + (_quickBuyBtnRects[2].Right + _quickBuyBtnRects[3].X) / 2;

            if (screenMousePos.X < mid01) return 0;
            if (screenMousePos.X < mid12) return 1;
            if (screenMousePos.X < mid23) return 2;
            return 3;
        }

        private void HandleQuickBuyButtonPressed(int index)
        {
            if (_shopMode == ShopMode.Repair)
            {
                _quickBuyStatusText = Localization.Loc.IsChinese
                    ? "当前处于修理模式，请先关闭修理再购买"
                    : "Exit Repair mode before buying";
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            if (_isBatchBuying && index == 3)
            {
                CancelBatchBuy();
                _quickBuyStatusText = Localization.Loc.IsChinese ? "已停止批量购买" : "Batch buy stopped";
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            if (_selectedShopItem == null || !_items.Contains(_selectedShopItem))
            {
                _selectedShopItem = null;
                _quickBuyStatusText = Localization.Loc.IsChinese
                    ? "请先点选上方要购买的商品！"
                    : "Tap an item above first!";
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            switch (index)
            {
                case 0: // 买1 (supports hold-to-repeat)
                    CancelBatchBuy();
                    BuySelectedOnce();
                    _holdingBuy1 = true;
                    _holdBuy1Elapsed = 0;
                    _holdBuy1NextRepeat = 0.36;
                    break;
                case 1: // ×5
                    StartBatchBuy(5, untilFull: false);
                    break;
                case 2: // ×10
                    StartBatchBuy(10, untilFull: false);
                    break;
                case 3: // 买满
                    StartBatchBuy(200, untilFull: true);
                    break;
            }
        }

        private void UpdateHoldBuy1Repeat(GameTime gameTime, bool leftPressed, Point rawMousePos)
        {
            if (!_holdingBuy1)
                return;

            Point hitPos = PointerForHitTest(rawMousePos);
            if (!leftPressed || _selectedShopItem == null || !_items.Contains(_selectedShopItem) || GetQuickBuyButtonAtScreenPos(hitPos) != 0)
            {
                _holdingBuy1 = false;
                return;
            }

            _holdBuy1Elapsed += gameTime.ElapsedGameTime.TotalSeconds;
            if (_holdBuy1Elapsed >= _holdBuy1NextRepeat)
            {
                _holdBuy1NextRepeat = _holdBuy1Elapsed + 0.13;
                BuySelectedOnce();
            }
        }

        private void BuySelectedOnce()
        {
            if (_selectedShopItem == null)
                return;

            byte shopSlot = (byte)(_selectedShopItem.GridPosition.Y * SHOP_COLUMNS + _selectedShopItem.GridPosition.X);
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                string itemName = _selectedShopItem.Definition?.Name ?? "商品";
                _quickBuyStatusText = Localization.Loc.IsChinese
                    ? $"已选：{itemName}（单次购买）"
                    : $"Bought 1x {itemName}";
                _ = svc.SendBuyItemFromNpcRequestAsync(shopSlot);
            }
        }

        private void StartBatchBuy(int count, bool untilFull)
        {
            if (_selectedShopItem == null)
                return;

            CancelBatchBuy();
            var item = _selectedShopItem;
            byte shopSlot = (byte)(item.GridPosition.Y * SHOP_COLUMNS + item.GridPosition.X);
            string itemName = item.Definition?.Name ?? "商品";

            _isBatchBuying = true;
            var cts = new CancellationTokenSource();
            _batchBuyCts = cts;
            var token = cts.Token;

            _ = Task.Run(async () =>
            {
                int bought = 0;
                try
                {
                    var svc = MuGame.Network?.GetCharacterService();
                    if (svc == null)
                        return;

                    for (int i = 0; i < count; i++)
                    {
                        if (token.IsCancellationRequested || !Visible || _shopMode == ShopMode.Repair)
                            break;

                        _quickBuyStatusText = Localization.Loc.IsChinese
                            ? (untilFull ? $"正在买满：{itemName}（已买 {bought}）" : $"正在购买：{itemName}（{bought + 1}/{count}）")
                            : (untilFull ? $"Filling {itemName} ({bought})..." : $"Buying {itemName} ({bought + 1}/{count})...");

                        var tcs = new TaskCompletionSource<(bool Success, string Reason)>(TaskCreationOptions.RunContinuationsAsynchronously);
                        _pendingBatchBuyTcs = tcs;
                        _batchBuyRequestSentUtc = DateTime.UtcNow.AddMilliseconds(-20);

                        await svc.SendBuyItemFromNpcRequestAsync(shopSlot).ConfigureAwait(false);

                        var completed = await Task.WhenAny(tcs.Task, Task.Delay(1200, token)).ConfigureAwait(false);
                        _pendingBatchBuyTcs = null;

                        if (token.IsCancellationRequested)
                            break;

                        if (completed != tcs.Task)
                        {
                            _quickBuyStatusText = Localization.Loc.IsChinese
                                ? (bought > 0 ? $"已完成购买 ×{bought}（金币不足或已满）" : "金币不足或背包已满")
                                : (bought > 0 ? $"Bought x{bought} (stopped)" : "Insufficient Zen or space");
                            break;
                        }

                        var (ok, reason) = await tcs.Task.ConfigureAwait(false);
                        if (!ok)
                        {
                            string cleanReason = string.IsNullOrWhiteSpace(reason)
                                ? (Localization.Loc.IsChinese ? "背包已满或金币不足" : "Inventory full or insufficient Zen")
                                : reason.Trim();
                            _quickBuyStatusText = Localization.Loc.IsChinese
                                ? (bought > 0
                                    ? (untilFull ? $"已买满！（共购买 ×{bought}）" : $"已买 ×{bought}（{cleanReason}）")
                                    : cleanReason)
                                : (bought > 0 ? $"Bought x{bought} ({cleanReason})" : cleanReason);
                            break;
                        }

                        bought++;
                        if (i + 1 < count)
                        {
                            await Task.Delay(25, token).ConfigureAwait(false);
                        }
                        else
                        {
                            _quickBuyStatusText = Localization.Loc.IsChinese
                                ? (untilFull ? $"已连续购买 ×{bought}" : $"已完成购买 ×{bought}：{itemName}")
                                : $"Bought x{bought} {itemName}";
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch
                {
                    _quickBuyStatusText = Localization.Loc.IsChinese ? "批量购买已中止" : "Batch buy stopped";
                }
                finally
                {
                    _pendingBatchBuyTcs = null;
                    if (ReferenceEquals(_batchBuyCts, cts))
                    {
                        _isBatchBuying = false;
                    }
                }
            }, token);
        }

        internal bool NotifyBuyPacketReceived(bool isShortPacket)
        {
            var tcs = _pendingBatchBuyTcs;
            if (!_isBatchBuying || tcs == null)
                return false;

            if (!isShortPacket)
            {
                tcs.TrySetResult((true, null));
                return true;
            }

            string failReason = ChatMessageHandler.TryConsumeBlueSystemMessageSince(_batchBuyRequestSentUtc);
            if (!string.IsNullOrWhiteSpace(failReason))
            {
                tcs.TrySetResult((false, failReason));
                return true;
            }

            // 0x32 FF without any blue error message means a consumable stacked onto an existing inventory stack!
            tcs.TrySetResult((true, null));
            return true;
        }

        private void CancelBatchBuy()
        {
            _holdingBuy1 = false;
            _isBatchBuying = false;
            _pendingBatchBuyTcs?.TrySetCanceled();
            _pendingBatchBuyTcs = null;
            var cts = Interlocked.Exchange(ref _batchBuyCts, null);
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
            }
        }

        private void DrawQuickBuySection(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            var font = _font ?? GraphicsManager.Instance.Font;
            if (pixel == null || font == null || _quickBuyAreaRect.IsEmpty)
                return;

            float alpha = Alpha;
            bool zh = Localization.Loc.IsChinese;
            bool hasItem = _selectedShopItem != null && _items.Contains(_selectedShopItem) && _shopMode != ShopMode.Repair;

            var areaScreen = Translate(_quickBuyAreaRect);
            if (!IsSeason6)
            {
                Rectangle tray = new(areaScreen.X - 4, areaScreen.Y - 2, areaScreen.Width + 8, areaScreen.Height + 2);
                sb.Draw(pixel, tray, new Color(11, 13, 18, 220) * alpha);
                UiDrawHelper.DrawBorder(sb, tray, new Color(116, 94, 54, 145) * alpha, 1);
            }

            var statusScreen = Translate(_quickBuyStatusRect);
            string statusLine;
            Color statusColor;
            if (!string.IsNullOrWhiteSpace(_quickBuyStatusText))
            {
                statusLine = _quickBuyStatusText;
                statusColor = _isBatchBuying ? new Color(130, 235, 160) : Theme.TextGold;
            }
            else if (hasItem)
            {
                string itemName = _selectedShopItem.Definition?.Name ?? (zh ? "商品" : "Item");
                statusLine = zh ? $"已选中：{itemName}" : $"Selected: {itemName}";
                statusColor = new Color(255, 228, 126);
            }
            else
            {
                statusLine = zh ? "点击上方商品，再按下方按钮购买" : "Select an item above to quick-buy";
                statusColor = new Color(188, 182, 166);
            }

            if (!IsSeason6)
            {
                OrnateDraw.TextCentered(sb, statusLine, statusScreen, 12.5f, statusColor, alpha, bold: hasItem || _isBatchBuying);
            }
            else
            {
                const float statusScale = 0.35f;
                Vector2 statusSz = font.MeasureString(statusLine) * statusScale;
                float statusX = statusScreen.X + (statusScreen.Width - statusSz.X) * 0.5f;
                float statusY = statusScreen.Y + (statusScreen.Height - statusSz.Y) * 0.5f;
                sb.DrawString(font, statusLine, new Vector2(statusX + 1, statusY + 1), Color.Black * (0.85f * alpha), 0f, Vector2.Zero, statusScale, SpriteEffects.None, 0f);
                sb.DrawString(font, statusLine, new Vector2(statusX, statusY), statusColor * alpha, 0f, Vector2.Zero, statusScale, SpriteEffects.None, 0f);
            }

            string[] labels =
            {
                zh ? "买 1" : "Buy 1",
                "×5",
                "×10",
                _isBatchBuying ? (zh ? "停止" : "Stop") : (zh ? "买满" : "Fill")
            };

            for (int i = 0; i < 4; i++)
            {
                var btnRect = Translate(_quickBuyBtnRects[i]);
                bool hovered = _quickBuyHoveredIndex == i;
                bool isStopBtn = _isBatchBuying && i == 3;
                bool enabled = isStopBtn || hasItem;

                if (!IsSeason6)
                {
                    var accent = isStopBtn
                        ? ShopBtnAccent.Crimson
                        : (i == 3 ? ShopBtnAccent.Emerald : ShopBtnAccent.Gold);
                    DrawOrnateShopActionButton(
                        sb, btnRect, labels[i], hovered, disabled: !enabled,
                        accent: accent, fontSize: 14.5f, alpha: alpha);
                    continue;
                }

                Color topCol;
                Color botCol;
                Color borderCol;
                Color textCol;

                if (isStopBtn)
                {
                    topCol = hovered ? new Color(175, 52, 52, 245) : new Color(140, 38, 38, 240);
                    botCol = new Color(88, 22, 22, 248);
                    borderCol = new Color(245, 130, 130);
                    textCol = Color.White;
                }
                else if (!enabled)
                {
                    topCol = new Color(34, 38, 46, 210);
                    botCol = new Color(22, 25, 32, 220);
                    borderCol = Theme.BorderInner * 0.6f;
                    textCol = Theme.TextGray * 0.75f;
                }
                else if (i == 3) // 买满 (emerald green accent)
                {
                    topCol = hovered ? new Color(46, 122, 76, 245) : new Color(34, 96, 58, 240);
                    botCol = new Color(20, 62, 38, 248);
                    borderCol = hovered ? new Color(150, 245, 180) : new Color(104, 205, 135);
                    textCol = new Color(235, 255, 240);
                }
                else // 买1 / ×5 / ×10 (warm MU gold/amber accent)
                {
                    topCol = hovered ? new Color(118, 90, 36, 245) : new Color(84, 64, 26, 240);
                    botCol = new Color(46, 34, 14, 248);
                    borderCol = hovered ? Theme.AccentBright : Theme.Accent;
                    textCol = hovered ? Color.White : new Color(255, 236, 175);
                }

                UiDrawHelper.DrawVerticalGradient(sb, btnRect, topCol * alpha, botCol * alpha);
                UiDrawHelper.DrawBorder(sb, btnRect, borderCol * alpha, hovered && enabled ? 2 : 1);

                const float btnScale = 0.43f;
                Vector2 tsz = font.MeasureString(labels[i]) * btnScale;
                Vector2 tpos = new(
                    btnRect.X + (btnRect.Width - tsz.X) * 0.5f,
                    btnRect.Y + (btnRect.Height - tsz.Y) * 0.5f);
                sb.DrawString(font, labels[i], tpos + Vector2.One, Color.Black * (0.85f * alpha), 0f, Vector2.Zero, btnScale, SpriteEffects.None, 0f);
                sb.DrawString(font, labels[i], tpos, textCol * alpha, 0f, Vector2.Zero, btnScale, SpriteEffects.None, 0f);
            }
        }

        private void UpdateHoverState()
        {
            var mousePos = MuGame.Instance.UiMouseState.Position;
            _hoveredSlot = ItemGridRenderHelper.GetSlotAtScreenPosition(DisplayRectangle, _gridRect, SHOP_COLUMNS, VisibleShopRows, SHOP_SQUARE_WIDTH, SHOP_SQUARE_HEIGHT, mousePos);
            _hoveredItem = GetItemAt(mousePos);

            if (IsMobileTouch && _hoveredItem == null && _selectedShopItem != null && _items.Contains(_selectedShopItem))
            {
                _hoveredItem = _selectedShopItem;
                _hoveredSlot = _selectedShopItem.GridPosition;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // HELPERS
        // ═══════════════════════════════════════════════════════════════

        private Rectangle Translate(Rectangle rect)
            => new(DisplayRectangle.X + rect.X, DisplayRectangle.Y + rect.Y, rect.Width, rect.Height);

        private InventoryItem GetItemAt(Point mousePos)
        {
            mousePos = PointerForHitTest(mousePos);
            if (!DisplayRectangle.Contains(mousePos)) return null;

            Point gridOrigin = new(DisplayRectangle.X + _gridRect.X, DisplayRectangle.Y + _gridRect.Y);

            foreach (var item in _items)
            {
                if (!TryGetVisibleItemRect(item, gridOrigin, out var rect))
                    continue;

                if (rect.Contains(mousePos)) return item;
            }

            return null;
        }

        private void HandleVisibilityLost()
        {
            CancelBatchBuy();
            SendCloseNpcRequest();
            _characterState?.ClearShopItems();
            _items.Clear();
            _mobilePagedLayout.Clear();
            _mobilePageCount = 1;
            _mobileLayoutBuiltForRows = -1;
            _selectedShopItem = null;
            _quickBuyStatusText = string.Empty;
            _itemTextureCache.Clear();
            _bmdPreviewCache.Clear();
            _hoveredItem = null;
            _hoveredSlot = new Point(-1, -1);
            _isDragging = false;
            _pendingShow = false;

            // Reset repair mode when closing shop
            _shopMode = ShopMode.BuyAndSell;
            _warmupComplete = false;
        }

        public bool HasOpenModalDialog => IsModalDialogOpen();

        public void CloseShop(bool alsoCloseInventory = true)
        {
            if (!Visible && !_pendingShow)
                return;

            Visible = false;
            HandleVisibilityLost();
            _wasVisible = false;
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

            if (alsoCloseInventory && InventoryControl.Instance?.Visible == true)
            {
                InventoryControl.Instance.Hide();
            }
        }

        private bool IsModalDialogOpen()
        {
            var scene = Scene;
            if (scene == null) return false;

            var controls = scene.Controls.GetSnapshotArray();
            for (int i = controls.Length - 1; i >= 0; i--)
            {
                if (controls[i] is DialogControl dialog && dialog.Visible)
                {
                    return true;
                }
            }

            return false;
        }

        private void SendCloseNpcRequest()
        {
            if (_closeRequestSent) return;
            _closeRequestSent = true;
            var svc = MuGame.Network?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendCloseNpcRequestAsync();
            }
        }

        private void EnsureCharacterState()
        {
            if (_characterState != null) return;

            _characterState = MuGame.Network?.GetCharacterState();
            if (_characterState != null)
            {
                _characterState.ShopItemsChanged += RefreshShopContent;
            }
        }

        private void RefreshShopContent()
        {
            if (_characterState == null) return;

            CancelBatchBuy();
            _mobilePage = 0;
            _items.Clear();
            _mobilePagedLayout.Clear();
            _mobileLayoutBuiltForRows = -1;
            _selectedShopItem = null;
            _quickBuyStatusText = string.Empty;
            _itemTextureCache.Clear();
            _bmdPreviewCache.Clear();

            var shopItems = _characterState.GetShopItems();
            int maxSlots = SHOP_COLUMNS * SHOP_ROWS;
            foreach (var kv in shopItems)
            {
                byte slot = kv.Key;
                if (slot >= maxSlots)
                    continue;

                byte[] data = kv.Value;

                int gridX = slot % SHOP_COLUMNS;
                int gridY = slot / SHOP_COLUMNS;

                var def = ItemDatabase.GetItemDefinition(data)
                    ?? new ItemDefinition(0, ItemDatabase.GetItemName(data) ?? "Unknown Item", 1, 1, "Interface/newui_item_box.tga");

                var item = new InventoryItem(def, new Point(gridX, gridY), data, ItemDatabase.GetItemDurability(data));

                _items.Add(item);
            }

            RebuildMobilePageLayout();

            foreach (var item in _items)
            {
                if (!string.IsNullOrEmpty(item.Definition.TexturePath) &&
                    !item.Definition.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
                {
                    _ = TextureLoader.Instance.Prepare(item.Definition.TexturePath);
                }
            }

            if (_items.Count > 0)
            {
                if (!IsSeason6 && S6ClassicFrame.Back == null)
                    _ = S6ClassicFrame.EnsureLoadedAsync();

                // Recompute adaptive cell size for current viewport (e.g. foldable vs 16:9) before aligning
                UpdateLayoutForCurrentViewport();
                DockNextToInventory();
                // Use deferred show - warmup happens in Update(), window shows one frame later
                // to avoid black screen flicker from render target switches during Draw().
                _pendingShow = true;
                _warmupComplete = false;
                _closeRequestSent = false;
                _isDragging = false;
            }
        }

        private void WarmupTexturesSync()
        {
            if (GraphicsManager.Instance?.Sprite == null)
                return;

            foreach (var item in _items)
            {
                int w = item.Definition.Width * SHOP_SQUARE_WIDTH;
                int h = item.Definition.Height * SHOP_SQUARE_HEIGHT;
                _ = ResolveItemTexture(item, w, h, animated: false);
            }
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
                    return BmdPreviewRenderer.GetSmoothAnimatedPreview(item, width, height, _currentGameTime);
                }
                catch { return null; }
            }

            var cacheKey = (item, width, height, false);
            if (_bmdPreviewCache.TryGetValue(cacheKey, out var cachedPreview) && cachedPreview != null)
                return cachedPreview;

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

        // ═══════════════════════════════════════════════════════════════
        // REPAIR MODE
        // ═══════════════════════════════════════════════════════════════

        public ShopMode GetShopMode() => _shopMode;
        public bool IsRepairShop => _isRepairShop;
        public bool IsRepairMode => _shopMode == ShopMode.Repair;

        public void SetRepairShop(bool canRepair)
        {
            _isRepairShop = canRepair;
            if (!canRepair && _shopMode == ShopMode.Repair)
            {
                // If NPC can't repair, reset to buy/sell mode
                _shopMode = ShopMode.BuyAndSell;
            }
            UpdateLayoutForCurrentViewport(realignIfVisible: true);
        }

        public void ToggleRepairMode()
        {
            if (!_isRepairShop) return;

            if (_shopMode == ShopMode.BuyAndSell)
            {
                CancelBatchBuy();
                _shopMode = ShopMode.Repair;
            }
            else
            {
                _shopMode = ShopMode.BuyAndSell;
            }

            InvalidateStaticSurface();
            InventoryControl.Instance?.OnNpcRepairModeChanged(_shopMode == ShopMode.Repair);
        }

    }
}

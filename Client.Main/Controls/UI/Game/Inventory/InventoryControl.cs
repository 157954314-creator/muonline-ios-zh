using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Client.Main;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Core.Utilities;
using Client.Main.Core.Client;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game;
using Client.Main.Models;
using Client.Main.Networking;
using Client.Main.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Ornate;

namespace Client.Main.Controls.UI.Game.Inventory
{
    public class InventoryControl : UIControl, IUiTexturePreloadable
    {
        private const string LayoutJsonResource = "Client.Main.Controls.UI.Game.Layouts.InventoryLayout.json";
        private const string TextureRectJsonResource = "Client.Main.Controls.UI.Game.Layouts.InventoryRect.json";
        private const string LayoutTexturePath = "Interface/GFx/NpcShop_I3.ozd";

        private static readonly string[] s_inventoryTexturePaths =
        {
            "Interface/newui_item_box.tga",
            "Interface/newui_item_table01(L).tga",
            "Interface/newui_item_table01(R).tga",
            "Interface/newui_item_table02(L).tga",
            "Interface/newui_item_table02(R).tga",
            "Interface/newui_item_table03(Up).tga",
            "Interface/newui_item_table03(Dw).tga",
            "Interface/newui_item_table03(L).tga",
            "Interface/newui_item_table03(R).tga",
            "Interface/newui_msgbox_back.jpg"
        };

        // ═══════════════════════════════════════════════════════════════
        // WINDOW DIMENSIONS - REDESIGNED
        // ═══════════════════════════════════════════════════════════════
        private static bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;
        private int WINDOW_WIDTH => IsSeason6
            ? Hud.InventoryLayout.PanelW
            : (IsMobileEnlargedBagView ? _mobileAdaptiveWindowWidth : S6ClassicFrame.PanelWidth);
        private int WINDOW_HEIGHT => IsSeason6
            ? Hud.InventoryLayout.PanelH
            : (IsMobileEnlargedBagView ? _mobileAdaptiveWindowHeight : (IsMobilePagedLayout ? MobilePagedWindowHeight : S6ClassicFrame.PanelHeight));

        private int HEADER_HEIGHT => IsSeason6 ? Hud.InventoryLayout.DragBarH : 52;
        private const int SECTION_SPACING = 16;
        private const int PANEL_PADDING = 14;
        private const int EQUIP_SECTION_HEIGHT = 228;
        private const int MobilePagedWindowHeight = 468;
        private const int MobileAdaptiveSidePad = 18;
        private int _mobileAdaptiveCellSize = 56;
        private int _mobileAdaptiveWindowWidth = 484;
        private int _mobileAdaptiveWindowHeight = 708;

        // The window is drawn at this fraction of its layout. Layout, item rects and hit tests stay in layout units
        // around the window's top-left (LayoutRectangle, ToLayout); UiScaler.PushLocalScale scales the drawing.
        // 80%-110% uses classic 8x8 scaled bag (304x468); 120%-140% uses crisp 1:1 full-height 8x8;
        // 150%-300% switches to crisp 1:1 full-height 8x4 two-page extra-large cells.
        private static bool IsMobilePagedLayout => IsMobileTouch && !IsSeason6;
        internal static bool IsMobileEnlarged => IsMobilePagedLayout && Constants.MOBILE_PANEL_SCALE > 1.12f;
        internal static bool IsMobileLargeGrid => IsMobilePagedLayout && Constants.MOBILE_PANEL_SCALE > 1.45f;
        private bool IsMobileEnlargedBagView => IsMobileEnlarged && _mobilePage == 0;
        private bool IsMobileLargeBagView => IsMobileLargeGrid && _mobilePage == 0;
        private int BagVisibleRowStart => (IsMobileLargeBagView && _bagSection == 0) ? (_bagSubPage * 4) : 0;
        private int BagVisibleRowCount => IsMobileLargeBagView ? 4 : ActiveBagRows;

        private static bool IsDualCompanionVisible()
        {
            return VaultControl.Instance?.Visible == true ||
                   NpcShopControl.Instance?.Visible == true ||
                   Client.Main.Controls.UI.Game.Trade.TradeControl.Instance?.Visible == true ||
                   Client.Main.Controls.UI.Game.ChaosMixControl.Instance?.Visible == true;
        }

        private void ComputeMobileAdaptiveMetrics(bool forceDualWidth, out int cellSize, out int winW, out int winH)
        {
            float userFactor = MathHelper.Clamp(Constants.MOBILE_PANEL_SCALE, 0.80f, 3.00f);
            int vw = UiScaler.VirtualSize.X > 0 ? UiScaler.VirtualSize.X : Constants.BASE_UI_WIDTH;
            int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;

            // Always utilize full vertical screen height cleanly (6px top + 6px bottom margin).
            winH = Math.Max(468, vh - 12);

            int visibleRows = IsMobileLargeGrid ? 4 : 8;
            // Tight crisp 1:1 native chrome: Header+Tabs(88) + topGap(6) + botGap(6) + Zen(34) + gap(6) + Actions(42) + bottomPad(12) = 194px
            const int chromeH = 194;
            int maxCellH = Math.Max(32, (winH - chromeH) / visibleRows);

            bool dualOpen = forceDualWidth || IsDualCompanionVisible();
            int maxWinW = dualOpen
                ? Math.Max(320, (vw - 20) / 2)
                : Math.Max(320, vw - 24);
            int maxCellW = Math.Max(32, (maxWinW - MobileAdaptiveSidePad * 2) / Columns);
            int maxFit = Math.Max(32, Math.Min(maxCellH, maxCellW));

            if (!IsMobileLargeGrid)
            {
                // 120%-140% (8x8 full bag): fill 100% of available vertical height (~64px cells on 720p), zero empty stone bands.
                cellSize = maxFit;
            }
            else
            {
                // 150%-300% (8x4 extra-large paged bag): scale smoothly up to full vertical/horizontal fit (up to ~128px single / ~74px dual).
                float t = Math.Clamp((userFactor - 1.50f) / 0.80f, 0f, 1f);
                int minLarge = Math.Min(maxFit, Math.Max(68, (int)MathF.Round(maxFit * 0.78f)));
                int desiredCell = (int)MathF.Round(MathHelper.Lerp(minLarge, maxFit, t));
                cellSize = Math.Clamp(desiredCell, 32, maxFit);
            }
            winW = Columns * cellSize + MobileAdaptiveSidePad * 2;
        }

        private float ComputeWindowScale(bool forceDualWidth = false)
        {
            if (!IsMobilePagedLayout)
                return 0.96f;

            float userFactor = MathHelper.Clamp(Constants.MOBILE_PANEL_SCALE, 0.80f, 3.00f);
            int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;

            if (userFactor <= 1.12f)
            {
                float desired = 1.38f * userFactor;
                float maxFit = MathF.Max(1.0f, (vh - 12f) / MobilePagedWindowHeight);
                return MathF.Min(desired, maxFit);
            }

            if (_mobilePage != 0)
            {
                // Equipment paperdoll tab fills the exact same full screen height (vh - 12) smoothly.
                return MathF.Max(1.0f, (vh - 12f) / MobilePagedWindowHeight);
            }

            // Enlarged Bag views (120%-300%) render at crisp 1:1 native scale (no blurry header blowup).
            return 1.0f;
        }

        private float WindowScale => ComputeWindowScale();
        private bool _appliedEnlargedBagView;
        private bool _appliedLargeBagView;
        private int _appliedAdaptiveCellSize;
        private int _appliedAdaptiveWinH;

        /// <summary>
        /// Immediately re-syncs Inventory, Shop, and Vault when the user changes MOBILE_PANEL_SCALE
        /// in Settings so scaling up and scaling back down always restores cleanly and symmetrically.
        /// </summary>
        internal static void NotifyMobilePanelScaleChanged()
        {
            var inv = _instance;
            if (inv != null)
            {
                inv._userDragged = false;
                if (!IsMobileLargeGrid)
                    inv._bagSubPage = 0;
                inv.SyncPanelScaleIfNeeded(forceDock: true, forceRebuild: true);
            }

            if (NpcShopControl.IsOpen || NpcShopControl.Instance != null)
            {
                NpcShopControl.Instance.OnMobilePanelScaleChanged();
            }

            if (VaultControl.Instance != null)
            {
                VaultControl.Instance.OnMobilePanelScaleChanged();
            }
        }

        internal void SyncPanelScaleIfNeeded(bool forceDock = false, bool forceDualWidth = false, bool forceRebuild = false)
        {
            if (IsSeason6)
                return;

            bool enlargedBag = IsMobileEnlargedBagView;
            bool largeBag = IsMobileLargeBagView;

            if (enlargedBag)
            {
                ComputeMobileAdaptiveMetrics(forceDualWidth, out int cell, out int w, out int h);
                _mobileAdaptiveCellSize = cell;
                _mobileAdaptiveWindowWidth = w;
                _mobileAdaptiveWindowHeight = h;
            }

            bool layoutChanged = forceRebuild ||
                                 enlargedBag != _appliedEnlargedBagView ||
                                 largeBag != _appliedLargeBagView ||
                                 (enlargedBag && (_mobileAdaptiveCellSize != _appliedAdaptiveCellSize || _mobileAdaptiveWindowHeight != _appliedAdaptiveWinH)) ||
                                 ViewSize.X != WINDOW_WIDTH ||
                                 ViewSize.Y != WINDOW_HEIGHT;

            if (layoutChanged)
            {
                _appliedEnlargedBagView = enlargedBag;
                _appliedLargeBagView = largeBag;
                _appliedAdaptiveCellSize = _mobileAdaptiveCellSize;
                _appliedAdaptiveWinH = _mobileAdaptiveWindowHeight;
                if (!largeBag || _bagSection != 0)
                    _bagSubPage = 0;
                BuildLayoutMetrics();
                ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
                ViewSize = ControlSize;
                InvalidateStaticSurface();
            }

            float target = ComputeWindowScale(forceDualWidth);
            if (MathF.Abs(Scale - target) > 0.001f || layoutChanged)
            {
                Scale = target;
                InvalidateStaticSurface();
                if (Visible || forceDock)
                    DockForS6Layout(force: true);
            }
        }

        public const int INVENTORY_SQUARE_WIDTH = 34;
        public const int INVENTORY_SQUARE_HEIGHT = 34;
        private int GridCellWidth => IsSeason6 ? INVENTORY_SQUARE_WIDTH : (IsMobileEnlargedBagView ? _mobileAdaptiveCellSize : 32);
        private int GridCellHeight => IsSeason6 ? INVENTORY_SQUARE_HEIGHT : (IsMobileEnlargedBagView ? _mobileAdaptiveCellSize : 32);

        public static int Columns => IsSeason6 ? Hud.InventoryLayout.GridCols : 8;
        public static int Rows => IsSeason6 ? Hud.InventoryLayout.GridRows : 8;
        internal const int InventorySlotOffsetConstant = 12;
        internal const int InventoryExt1SlotOffset = 76;
        internal const int InventoryExt2SlotOffset = 140;
        internal const int InventoryExtRows = 8;

        // ═══════════════════════════════════════════════════════════════
        // MODERN DARK THEME
        // ═══════════════════════════════════════════════════════════════
        private static class Theme
        {
            public static Color BgDarkest => ModernHudTheme.BgDarkest;
            public static Color BgDark => ModernHudTheme.BgDark;
            public static Color BgMid => ModernHudTheme.BgMid;
            public static Color BgLight => ModernHudTheme.BgLight;
            public static Color BgLighter => ModernHudTheme.BgLighter;
            public static Color Accent => ModernHudTheme.Accent;
            public static Color AccentBright => ModernHudTheme.AccentBright;
            public static Color AccentDim => ModernHudTheme.AccentDim;
            public static Color AccentGlow => ModernHudTheme.AccentGlow;
            public static Color Secondary => ModernHudTheme.Secondary;
            public static Color SecondaryBright => ModernHudTheme.SecondaryBright;
            public static Color SecondaryDim => ModernHudTheme.SecondaryDim;
            public static Color BorderOuter => ModernHudTheme.BorderOuter;
            public static Color BorderInner => ModernHudTheme.BorderInner;
            public static Color BorderHighlight => ModernHudTheme.BorderHighlight;
            public static Color SlotBg => ModernHudTheme.SlotBg;
            public static Color SlotBorder => ModernHudTheme.SlotBorder;
            public static Color SlotHover => ModernHudTheme.SlotHover;
            public static Color SlotSelected => ModernHudTheme.SlotSelected;

            // Item rarity glow
            public static readonly Color GlowNormal = new(150, 150, 150, 25);
            public static readonly Color GlowMagic = new(100, 150, 255, 50);
            public static readonly Color GlowExcellent = new(120, 255, 120, 60);
            public static readonly Color GlowAncient = new(80, 200, 255, 70);
            public static readonly Color GlowLegendary = new(255, 180, 80, 70);

            public static Color TextWhite => ModernHudTheme.TextWhite;
            public static Color TextGold => ModernHudTheme.TextGold;
            public static Color TextGray => ModernHudTheme.TextGray;
            public static Color TextDark => ModernHudTheme.TextDark;
            public static Color Success => ModernHudTheme.Success;
            public static Color Warning => ModernHudTheme.Warning;
            public static Color Danger => ModernHudTheme.Danger;
        }

        private static readonly ItemGlowPalette GlowPalette = new(
            Theme.GlowNormal,
            Theme.GlowMagic,
            Theme.GlowExcellent,
            Theme.GlowAncient,
            Theme.GlowLegendary);

        private readonly struct LayoutInfo
        {
            public string Name { get; init; }
            public float ScreenX { get; init; }
            public float ScreenY { get; init; }
            public int Width { get; init; }
            public int Height { get; init; }
            public int Z { get; init; }
        }

        private readonly struct TextureRectData
        {
            public string Name { get; init; }
            public int X { get; init; }
            public int Y { get; init; }
            public int Width { get; init; }
            public int Height { get; init; }
        }

        private sealed class EquipSlotLayout
        {
            public EquipSlotLayout(byte slot, Rectangle rect, Point size, string label, bool accentRed = false)
            {
                Slot = slot;
                Rect = rect;
                Size = size;
                Label = label;
                AccentRed = accentRed;
            }

            public byte Slot { get; }
            public Rectangle Rect { get; }
            public Point Size { get; }
            public string Label { get; }
            public bool AccentRed { get; }
        }

        private enum TextAlignment
        {
            Left,
            Center,
            Right
        }

        private sealed class InventoryTextEntry
        {
            public InventoryTextEntry(Vector2 basePosition, float fontScale, Color color, TextAlignment alignment)
            {
                BasePosition = basePosition;
                FontScale = fontScale;
                Color = color;
                Alignment = alignment;
            }

            public Vector2 BasePosition { get; }
            public float FontScale { get; }
            public Color Color { get; set; }
            public TextAlignment Alignment { get; }
            public string Text { get; set; } = string.Empty;
            public bool Visible { get; set; } = true;
        }

        private Texture2D _layoutTexture;
        private Texture2D _slotTexture;
        private Texture2D _texSquare;
        private Texture2D _texTableTopLeft;
        private Texture2D _texTableTopRight;
        private Texture2D _texTableBottomLeft;
        private Texture2D _texTableBottomRight;
        private Texture2D _texTableTopPixel;
        private Texture2D _texTableBottomPixel;
        private Texture2D _texTableLeftPixel;
        private Texture2D _texTableRightPixel;
        private Texture2D _texBackground;
        private Texture2D _s6Panel;
        private Texture2D _s6Rect;
        private Texture2D _s6Circle;
        private Texture2D _s6GridRow;
        private Texture2D _s6BottomBar;
        private Texture2D _s6ButtonDark;
        private Texture2D _s6ButtonGold;
        private Texture2D _s6Close;
        private readonly Dictionary<byte, Texture2D> _s6EquipmentTextures = new();
        private Task _season6AssetsTask;

        private RenderTarget2D _staticSurface;
        private bool _staticSurfaceDirty = true;

        private readonly List<InventoryTextEntry> _texts = new();
        private InventoryTextEntry _zenText;

        private readonly Dictionary<string, Texture2D> _itemTextureCache = new(StringComparer.OrdinalIgnoreCase);

        private readonly List<InventoryItem> _items = new();
        private readonly List<(InventoryItem Item, Rectangle Rect)> _jewelEntries = new();
        private readonly Dictionary<byte, InventoryItem> _equippedItems = new();
        private InventoryItem[,] _itemGrid;

        private readonly NetworkManager _networkManager;
        private readonly ILogger<InventoryControl> _logger;

        private SpriteFont _font;

        private Rectangle _headerRect;
        private Rectangle _paperdollPanelRect;
        private Rectangle _beamRect;
        private Rectangle _gridRect;
        private Rectangle _gridFrameRect;
        private Rectangle _footerRect;
        private Rectangle _zenFieldRect;
        private Rectangle _zenIconRect;
        private Rectangle _closeButtonRect;
        private Rectangle _footerExitButtonRect;
        private Rectangle _footerSortButtonRect;
        private Rectangle _footerLeftButtonRect;
        private Rectangle _footerRightButtonRect;
        private int _mobilePage; // 0 = 背包格 (Bag), 1 = 装备栏 (Equipment)
        private int _bagSection; // 0 = 主背包 (12..75, 8x8), 1 = 扩展背包1 (76..139, 8x4), 2 = 扩展背包2 (140..203, 8x4)
        private int _bagSubPage; // 0 = rows 0..3 (主1), 1 = rows 4..7 (主2) in 8x4 large-cell paged mode
        private int _pickedFromBagSection = -1;
        private int _hoveredBagTabIndex = -1; // 0..2 = bag sections, 3 = mobile equip tab
        private int _hoveredBagSubPage = -1;
        private Rectangle _mobileTabBagRect;
        private Rectangle _mobileTabEquipRect;
        private bool _mobileTabBagHovered;
        private bool _mobileTabEquipHovered;

        private InventoryItem _hoveredItem;
        private Point _hoveredSlot = new(-1, -1);
        private int _hoveredEquipSlot = -1;
        private int _pickedFromEquipSlot = -1;
        private Point _pickedItemOriginalGrid = new(-1, -1);
        private Point _pickedAtMousePos;
        private bool _itemDragMoved;

        // Mobile touch UX: single tap previews tooltip, long-press (or drag) picks up item,
        // double-tap sells (when NPC shop is open) or uses consumables/skill books.
        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        private const double MobileLongPressSeconds = 0.28;
        private const double MobileDoubleTapSeconds = 0.65;
        private InventoryItem _mobilePreviewItem;
        private int _mobilePreviewEquipSlot = -1;
        private Rectangle _mobileActionBarRect;
        private Rectangle _mobileUseBtnRect;
        private Rectangle _mobileSellBtnRect;
        private Rectangle _mobileCloseBtnRect;
        private Rectangle _mobileTooltipCardRect;
        private bool _mobileActionBarDockedInTooltip;
        private bool _swallowReleaseAfterMobileBar;
        private bool _swallowInputUntilRelease;
        private bool _mobileJewelTapMode;
        private bool _isSwappingEquip;
        private InventoryItem _mobilePressItem;
        private int _mobilePressEquipSlot = -1;
        private Point _mobilePressStartPos;
        private double _mobilePressElapsedSec;
        private bool _mobileLongPressTriggered;
        private InventoryItem _mobileLastTapItem;
        private int _mobileLastTapEquipSlot = -1;
        private double _mobileLastTapTimeSec;

        internal bool IsPointOverMobileTooltipCard(Point screenPos) =>
            Visible && !_mobileTooltipCardRect.IsEmpty && _mobileTooltipCardRect.Contains(screenPos);

        public override bool CapturesPointerOverlayAt(Point point)
        {
            if (!Visible || HasOpenModalDialog())
                return false;

            if (Scene?.Controls != null)
            {
                var controls = Scene.Controls.GetSnapshot();
                for (int i = 0; i < controls.Count; i++)
                {
                    if (controls[i] is { Visible: true } c &&
                        (c is Client.Main.Controls.UI.Game.XShop.XShopWindow ||
                         c is Client.Main.Controls.UI.Game.Market.MarketWindow ||
                         c is Client.Main.Controls.UI.Game.PauseMenu.PauseMenuControl))
                        return false;
                }
            }

            return (!_mobileTooltipCardRect.IsEmpty && _mobileTooltipCardRect.Contains(point))
                || (!_mobileActionBarRect.IsEmpty && _mobileActionBarRect.Contains(point));
        }

        public override bool ContainsScreenPoint(Point point)
            => base.ContainsScreenPoint(point) || CapturesPointerOverlayAt(point);

        internal void ClearMobilePreview()
        {
            _mobilePreviewItem = null;
            _mobilePreviewEquipSlot = -1;
            _mobilePressItem = null;
            _mobilePressEquipSlot = -1;
            _mobileLongPressTriggered = false;
            _mobileTooltipCardRect = Rectangle.Empty;
            _mobileActionBarDockedInTooltip = false;
        }

        private bool _isDragging;
        private bool _userDragged;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;
        private DateTime _lastBagItemClickTime = DateTime.MinValue;
        private Point _lastBagItemClickGrid = new(-1, -1);

        private long _zenAmount;
        private GameTime _currentGameTime;
        private bool _closeHovered;
        private bool _exitFooterHovered;
        private bool _sortFooterHovered;
        private bool _leftFooterHovered;
        private bool _rightFooterHovered;
        private bool _isSortingInventory;

        private bool _isRepairMode;
        private int _repairEnableLevel = 50;

        public bool IsSelfRepairMode => _isRepairMode;

        public readonly PickedItemRenderer _pickedItemRenderer;

        private readonly List<LayoutInfo> _layoutInfos = new();
        private readonly Dictionary<string, TextureRectData> _textureRectLookup = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<byte, EquipSlotLayout> _equipSlots = new();
        private CharacterClassNumber? _equipSlotsBuiltForClass;
        private Vector2 _layoutScale = Vector2.One;

        private static InventoryControl _instance;

        public InventoryControl(NetworkManager networkManager = null, ILoggerFactory loggerFactory = null)
        {
            // Ensure the singleton points to the active UI instance (needed by VaultControl drops).
            _instance = this;

            _networkManager = networkManager;
            var factory = loggerFactory ?? MuGame.AppLoggerFactory;
            _logger = factory?.CreateLogger<InventoryControl>();

            LoadLayoutDefinitions();
            BuildLayoutMetrics();

            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.VerticalCenter | ControlAlign.Right;
            Scale = WindowScale;

            _itemGrid = new InventoryItem[Columns, Rows];
            _pickedItemRenderer = new PickedItemRenderer();

            InitializeTextEntries();
        }

        public static InventoryControl Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = new InventoryControl();
                }

                return _instance;
            }
        }

        public IEnumerable<string> GetPreloadTexturePaths()
            => IsSeason6
                ? new[]
                {
                    "Interface/Imprint/imprint_panel.OZP",
                    "Interface/Inventory/inv_rect.OZP",
                    "Interface/Inventory/inv_circle.OZP",
                    "Interface/Inventory/inv_grid_row.OZP",
                    "Interface/Inventory/inv_bottom_bar.OZP"
                }
                : s_inventoryTexturePaths.Concat(S6ClassicFrame.PreloadPaths).Append(LayoutTexturePath);

        public long ZenAmount
        {
            get => _zenAmount;
            set
            {
                if (_zenAmount != value)
                {
                    _zenAmount = value;
                    UpdateZenText();
                }
            }
        }

        public override async Task Load()
        {
            await base.Load();

            if (IsSeason6)
            {
                await EnsureSeason6AssetsAsync();
                _font = GraphicsManager.Instance.Font;
                UpdateZenFromNetwork();
                UpdateZenText();
                InvalidateStaticSurface();
                return;
            }

            _ = OrnateAssets.PreloadAsync(OrnateItemUi.PreloadPaths);
            _ = S6ClassicFrame.EnsureLoadedAsync();
            await EnsureClassicAssetsAsync();
        }

        private Task _classicAssetsTask;

        private Task EnsureClassicAssetsAsync()
        {
            if (_texSquare != null || _classicAssetsTask != null)
                return _classicAssetsTask ?? Task.CompletedTask;

            return _classicAssetsTask = LoadClassicAssetsAsync();
        }

        private async Task LoadClassicAssetsAsync()
        {
            var tl = TextureLoader.Instance;
            var textureLoadTasks = s_inventoryTexturePaths.Select(path => tl.PrepareAndGetTexture(path)).ToList();
            var loadedTextures = await Task.WhenAll(textureLoadTasks);

            _texSquare = loadedTextures.ElementAtOrDefault(0);
            _texTableTopLeft = loadedTextures.ElementAtOrDefault(1);
            _texTableTopRight = loadedTextures.ElementAtOrDefault(2);
            _texTableBottomLeft = loadedTextures.ElementAtOrDefault(3);
            _texTableBottomRight = loadedTextures.ElementAtOrDefault(4);
            _texTableTopPixel = loadedTextures.ElementAtOrDefault(5);
            _texTableBottomPixel = loadedTextures.ElementAtOrDefault(6);
            _texTableLeftPixel = loadedTextures.ElementAtOrDefault(7);
            _texTableRightPixel = loadedTextures.ElementAtOrDefault(8);
            _texBackground = loadedTextures.ElementAtOrDefault(9);

            _layoutTexture = await tl.PrepareAndGetTexture(LayoutTexturePath);
            _slotTexture = _layoutTexture;
            _font = GraphicsManager.Instance.Font;
            UpdateZenFromNetwork();
            UpdateZenText();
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
            async Task<Texture2D> Load(UiThemeAsset asset)
            {
                string fallback = asset == UiThemeAsset.InventoryPanel
                    ? LayoutTexturePath
                    : asset >= UiThemeAsset.InventoryBoxWeapon && asset <= UiThemeAsset.InventoryBoxRing
                        ? "Interface/newui_item_box.tga"
                        : null;
                try { return await UiThemeManager.LoadNativeTextureAsync(asset, fallback); }
                catch { return null; }
            }

            _s6Panel = await Load(UiThemeAsset.InventoryPanel);
            _s6Rect = await Load(UiThemeAsset.InventoryRect);
            _s6Circle = await Load(UiThemeAsset.InventoryCircle);
            _s6GridRow = await Load(UiThemeAsset.InventoryGridRow);
            _s6BottomBar = await Load(UiThemeAsset.InventoryBottomBar);
            _s6ButtonDark = await Load(UiThemeAsset.InventoryButtonDark);
            _s6ButtonGold = await Load(UiThemeAsset.InventoryButtonGold);
            _s6Close = await UiThemeManager.LoadThemeTextureAsync(
                "Interface/Imprint/imprint_close.OZP", "Interface/newui_exit_00.tga");

            _s6EquipmentTextures[0] = await Load(UiThemeAsset.InventoryBoxWeapon);
            _s6EquipmentTextures[1] = await Load(UiThemeAsset.InventoryBoxShield);
            _s6EquipmentTextures[2] = await Load(UiThemeAsset.InventoryBoxHelm);
            _s6EquipmentTextures[3] = await Load(UiThemeAsset.InventoryBoxArmor);
            _s6EquipmentTextures[4] = await Load(UiThemeAsset.InventoryBoxPants);
            _s6EquipmentTextures[5] = await Load(UiThemeAsset.InventoryBoxGloves);
            _s6EquipmentTextures[6] = await Load(UiThemeAsset.InventoryBoxBoots);
            _s6EquipmentTextures[7] = await Load(UiThemeAsset.InventoryBoxWings);
            _s6EquipmentTextures[8] = await Load(UiThemeAsset.InventoryBoxPet);
            _s6EquipmentTextures[9] = await Load(UiThemeAsset.InventoryBoxPend);
            _s6EquipmentTextures[10] = await Load(UiThemeAsset.InventoryBoxRing);
            _s6EquipmentTextures[11] = _s6EquipmentTextures[10];
            InvalidateStaticSurface();
        }

        public void Preload()
        {
            RefreshInventoryContent();
        }

        public InventoryItem GetDraggedItem() => _pickedItemRenderer.Item;

        public void Show()
        {
            if (!IsSeason6)
            {
                _ = S6ClassicFrame.EnsureLoadedAsync();
                _userDragged = false;
                SyncPanelScaleIfNeeded(forceDock: true);
            }

            // Force correct position BEFORE first draw to prevent flash on wrong side
            ForceAlignNow();
            Align = ControlAlign.None; // Prevent auto-realignment
            UpdateZenFromNetwork();
            EnsureEquipSlotsMatchCurrentClass();
            RefreshInventoryContent();

            Visible = true;
            BringToFront();
            Scene.FocusControl = this;

            // Authentic S6 side-by-side docking (Image 1): Inventory sits cleanly to Character Info's left when both are open,
            // or docks at the far right edge when opened alone.
            if (!IsSeason6)
            {
                DockForS6Layout(force: true);
            }

            _zenText.Visible = IsSeason6; // the Modern theme draws the amount inside its ornate Zen field
            UpdateZenText();

            _pickedItemRenderer.Visible = false;

            // Reset repair mode and stale mobile bar release latch when reopening inventory
            _isRepairMode = false;
            _swallowReleaseAfterMobileBar = false;

            InvalidateStaticSurface();
        }

        /// <summary>
        /// Docks the S6 vertical Inventory panel to match original S6 layout (Image 1):
        /// kissed cleanly to the left of Character Info when both are open, or docked to the far right edge alone.
        /// </summary>
        internal void DockForS6Layout(bool force = false)
        {
            if (IsSeason6 || (_userDragged && !force))
                return;

            Point screen = Parent?.DisplaySize ?? UiScaler.VirtualSize;
            int w = ViewSize.X > 0 ? (int)MathF.Round(ViewSize.X * Scale) : DisplaySize.X;
            int h = ViewSize.Y > 0 ? (int)MathF.Round(ViewSize.Y * Scale) : DisplaySize.Y;
            int rightMargin = Math.Max(6, UiScaler.SafeInsetRight + 4);
            bool fullHeight = h >= screen.Y - 40;
            int bottomReserve = fullHeight ? 6 : (h > screen.Y - 68 ? 6 : 56);
            int minTop = fullHeight ? 6 : (h > screen.Y - 68 ? 6 : 10);
            int availH = Math.Max(h, screen.Y - bottomReserve);
            int targetY = fullHeight
                ? Math.Max(4, (screen.Y - h) / 2)
                : Math.Clamp((availH - h) / 2, minTop, Math.Max(minTop, screen.Y - h - bottomReserve));

            if (Scene is Client.Main.Scenes.GameScene gs && gs.CharacterInfoWindow is { Visible: true } ci && ci.X - w - 2 >= 8)
            {
                X = ci.X - w - 2;
                Y = ci.Y;
            }
            else
            {
                X = Math.Max(8, screen.X - w - rightMargin);
                Y = targetY;
            }
        }

        /// <summary>
        /// Docks an NPC/companion item window (Shop, Vault, Chaos Machine, Trade, etc.)
        /// immediately to the left of the Inventory panel so both sit side-by-side on the right.
        /// When <paramref name="alignToInventoryY"/> is true, aligns the top/bottom edges directly with Inventory.
        /// </summary>
        internal static void DockLeftOfInventory(UIControl control, int gap = 4, bool alignToInventoryY = false)
        {
            if (control == null)
                return;

            Point screen = control.Parent?.DisplaySize ?? UiScaler.VirtualSize;
            int winW = control.ViewSize.X > 0 ? (int)MathF.Round(control.ViewSize.X * control.Scale) : control.DisplaySize.X;
            int winH = control.ViewSize.Y > 0 ? (int)MathF.Round(control.ViewSize.Y * control.Scale) : control.DisplaySize.Y;
            int rightMargin = Math.Max(10, UiScaler.SafeInsetRight + 6);
            const int bottomHudReserve = 56;

            var inv = Instance;
            if (inv != null && inv.Parent != null)
            {
                inv.SyncPanelScaleIfNeeded(forceDock: inv.Visible, forceDualWidth: true);
                int invW = inv.ViewSize.X > 0 ? (int)MathF.Round(inv.ViewSize.X * inv.Scale) : inv.DisplaySize.X;
                int invH = inv.ViewSize.Y > 0 ? (int)MathF.Round(inv.ViewSize.Y * inv.Scale) : inv.DisplaySize.Y;

                int invBottomReserve = invH >= screen.Y - 40 ? 6 : (invH > screen.Y - 68 ? 6 : bottomHudReserve);
                int invMinTop = invH >= screen.Y - 40 ? 6 : (invH > screen.Y - 68 ? 6 : 10);
                int invX = inv.Visible
                    ? inv.X
                    : Math.Max(6, screen.X - invW - Math.Max(6, UiScaler.SafeInsetRight + 4));
                int invY = inv.Visible
                    ? inv.Y
                    : (invH >= screen.Y - 40
                        ? Math.Max(4, (screen.Y - invH) / 2)
                        : Math.Clamp((Math.Max(invH, screen.Y - invBottomReserve) - invH) / 2, invMinTop, Math.Max(invMinTop, screen.Y - invH - invBottomReserve)));

                control.X = Math.Clamp(invX - winW - gap, 4, Math.Max(4, screen.X - winW - 4));
                if (alignToInventoryY)
                {
                    int targetY = invH > 0 ? invY + (invH - winH) / 2 : invY;
                    control.Y = Math.Clamp(targetY, 4, Math.Max(4, screen.Y - winH - 4));
                }
                else
                {
                    int minTop = IsMobileTouch ? 56 : 4;
                    int bottomPad = IsMobileTouch ? 64 : 4;
                    int targetY = invH > 0
                        ? invY + (invH - winH) / 2
                        : (screen.Y - winH) / 2;
                    int maxTop = Math.Max(minTop, screen.Y - winH - bottomPad);
                    control.Y = Math.Clamp(targetY, minTop, maxTop);
                }
            }
            else
            {
                control.X = Math.Max(4, screen.X - winW - rightMargin);
                int minTop = IsMobileTouch ? 56 : 4;
                int bottomPad = IsMobileTouch ? 64 : 4;
                control.Y = Math.Clamp((screen.Y - winH) / 2, minTop, Math.Max(minTop, screen.Y - winH - bottomPad));
            }

            control.Align = ControlAlign.None;
        }

        /// <summary>
        /// Forces immediate position calculation based on Align property.
        /// Call this before showing the control to prevent position flickering.
        /// </summary>
        private void ForceAlignNow()
        {
            if (Parent == null || Align == ControlAlign.None)
                return;

            const int padding = 20;
            const int bottomHudReserve = 56;

            if (Align.HasFlag(ControlAlign.VerticalCenter))
            {
                // Keep S6 vertical inventory cleanly above the bottom HUD bar on both PC and mobile,
                // aligned to the exact same Y coordinate as CharacterInfoWindowControl.
                int availH = Math.Max(DisplaySize.Y, Parent.DisplaySize.Y - bottomHudReserve);
                Y = Math.Clamp((availH - DisplaySize.Y) / 2, 10, Math.Max(10, Parent.DisplaySize.Y - DisplaySize.Y - bottomHudReserve));
            }
            else if (Align.HasFlag(ControlAlign.Top))
                Y = padding;
            else if (Align.HasFlag(ControlAlign.Bottom))
                Y = Parent.DisplaySize.Y - DisplaySize.Y - padding;

            if (Align.HasFlag(ControlAlign.Left))
                X = Math.Max(padding, UiScaler.SafeInsetLeft + 8);
            else if (Align.HasFlag(ControlAlign.Right))
                X = Math.Max(8, Parent.DisplaySize.X - DisplaySize.X - Math.Max(12, UiScaler.SafeInsetRight + 8));
            else if (Align.HasFlag(ControlAlign.HorizontalCenter))
                X = (Parent.DisplaySize.X / 2) - (DisplaySize.X / 2);
        }

        public void Hide()
        {
            if (ChaosMixControl.Instance?.Visible == true &&
                !ChaosMixControl.Instance.CloseWindow(alsoCloseInventory: false))
            {
                return;
            }

            if (_pickedItemRenderer.Item != null)
            {
                InventoryItem itemToReturn = _pickedItemRenderer.Item;
                AddItem(itemToReturn);
                ReleasePickedItem();
            }

            ClearMobilePreview();
            _swallowReleaseAfterMobileBar = false;
            Visible = false;
            if (Scene?.FocusControl == this)
            {
                Scene.FocusControl = null;
            }

            _zenText.Visible = false;

            if (NpcShopControl.IsOpen)
            {
                NpcShopControl.Instance.CloseShop(alsoCloseInventory: false);
            }
            if (VaultControl.Instance?.Visible == true)
            {
                VaultControl.Instance.CloseWindow(alsoCloseInventory: false);
            }
            if ((Scene as Scenes.GameScene)?.OwnPlayerShop?.Visible == true)
            {
                (Scene as Scenes.GameScene)?.OwnPlayerShop?.Hide();
            }
        }

        public void HookEvents()
        {
            if (_networkManager == null)
            {
                return;
            }

            var state = _networkManager.GetCharacterState();
            state.InventoryChanged += () => MuGame.ScheduleOnMainThread(RefreshInventoryContent);
            state.MoneyChanged += () => MuGame.ScheduleOnMainThread(() => ZenAmount = state.InventoryZen);
        }

        public bool AddItem(InventoryItem item)
        {
            if (CanPlaceItem(item, item.GridPosition))
            {
                _items.Add(item);
                PlaceItemOnGrid(item);
                return true;
            }

            return false;
        }

        public Point GetSlotAtScreenPositionPublic(Point screenPos) => GetSlotAtScreenPosition(ToLayout(screenPos));

        /// <summary>
        /// Resolves a valid drop slot in the currently visible bag grid for an item dragged from
        /// Chaos Machine / Vault / Trade. Accounts for touch drag previews centered under the finger.
        /// </summary>
        public bool TryResolveDropSlotAtScreenPosition(Point screenPos, InventoryItem item, out Point resolvedSlot)
        {
            resolvedSlot = new Point(-1, -1);
            if (item?.Definition == null)
                return false;

            Point raw = GetSlotAtScreenPositionPublic(screenPos);
            if (raw.X < 0)
                return false;

            if (CanPlaceAt(raw, item))
            {
                resolvedSlot = raw;
                return true;
            }

            int w = Math.Max(1, item.Definition.Width);
            int h = Math.Max(1, item.Definition.Height);
            int maxX = Math.Max(0, Columns - w);
            int maxY = Math.Max(0, Rows - h);

            Point centered = new(
                Math.Clamp(raw.X - (w - 1) / 2, 0, maxX),
                Math.Clamp(raw.Y - (h - 1) / 2, 0, maxY));
            if (centered != raw && CanPlaceAt(centered, item))
            {
                resolvedSlot = centered;
                return true;
            }

            Point clamped = new(Math.Clamp(raw.X, 0, maxX), Math.Clamp(raw.Y, 0, maxY));
            if (clamped != raw && clamped != centered && CanPlaceAt(clamped, item))
            {
                resolvedSlot = clamped;
                return true;
            }

            return false;
        }

        /// <summary>The window in layout units (the drawn window is <see cref="WindowScale"/> of it).</summary>
        private Rectangle LayoutRectangle => new(DisplayRectangle.Location, ViewSize);

        /// <summary>A screen (virtual UI) position in the window's layout units.</summary>
        private Point ToLayout(Point screen)
        {
            Point origin = DisplayRectangle.Location;
            float scale = MathF.Max(Scale, 0.01f);
            return new Point(
                origin.X + (int)MathF.Floor((screen.X - origin.X) / scale),
                origin.Y + (int)MathF.Floor((screen.Y - origin.Y) / scale));
        }

        /// <summary>A rectangle in the window's layout units on screen.</summary>
        private Rectangle ToScreen(Rectangle layout)
        {
            Point origin = DisplayRectangle.Location;
            return new Rectangle(
                origin.X + (int)MathF.Round((layout.X - origin.X) * Scale),
                origin.Y + (int)MathF.Round((layout.Y - origin.Y) * Scale),
                (int)MathF.Round(layout.Width * Scale),
                (int)MathF.Round(layout.Height * Scale));
        }

        public bool CanPlaceAt(Point gridSlot, InventoryItem item) => CanPlaceItem(item, gridSlot);

        public override void Update(GameTime gameTime)
        {
            _currentGameTime = gameTime;
            SyncPanelScaleIfNeeded();

            bool isTyping = Scene?.IsTextInputActive == true;

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape) &&
                Scene?.IsKeyboardEscapeConsumedThisFrame != true)
            {
                Hide();
                return;
            }

            if (!isTyping &&
                MuGame.Instance.Keyboard.IsKeyDown(Keys.L) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.L))
            {
                ToggleRepairMode();
            }

            // Inventory open in a safe zone: the camera moves in to show off the character's equipment.
            if (Scene is Client.Main.Scenes.GameScene { Hero: { } hero })
            {
                var heroState = _networkManager?.GetCharacterState();
                hero.CameraShowcase = Constants.INVENTORY_CAMERA_SHOWCASE && Visible && heroState != null && IsHeroInSafeZone(heroState);
            }

            if (!Visible)
            {
                _pickedItemRenderer.Visible = false;
                return;
            }

            EnsureEquipSlotsMatchCurrentClass();
            base.Update(gameTime);

            bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            if (HasOpenModalDialog())
            {
                _swallowInputUntilRelease = true;
                _pickedItemRenderer.Update(gameTime);
                return;
            }
            if (_swallowInputUntilRelease)
            {
                if (!leftPressed && MuGame.Instance.UiMouseState.RightButton == ButtonState.Released)
                    _swallowInputUntilRelease = false;
                _pickedItemRenderer.Update(gameTime);
                return;
            }

            // Window dragging works in screen units; hit tests in layout units.
            Point screenMousePos = MuGame.Instance.UiMouseState.Position;
            Point mousePos = ToLayout(screenMousePos);
            _hoveredItem = null;
            _hoveredSlot = new Point(-1, -1);
            _hoveredEquipSlot = GetEquipSlotAtScreenPosition(mousePos);

            bool leftJustPressed = leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

            if ((IsMobileTouch || IsAnyRepairModeActive) && _swallowReleaseAfterMobileBar)
            {
                if (!leftPressed || leftJustReleased)
                    _swallowReleaseAfterMobileBar = false;
                _sortFooterHovered = _leftFooterHovered = _rightFooterHovered = false;
                Scene?.SetMouseInputConsumed();
                return;
            }

            // Evaluate the docked mobile / repair action bar BEFORE footer chrome ("整理"/"开店"/"修理")
            // because the bar overlays either the docked tooltip card or the bottom footer strip.
            if ((IsMobileTouch || IsAnyRepairModeActive) && !_isDragging)
            {
                ComputeMobileActionBarRects(out _, out _, out _, out _);
                if (!_mobileActionBarRect.IsEmpty && _mobileActionBarRect.Contains(screenMousePos))
                {
                    _sortFooterHovered = _leftFooterHovered = _rightFooterHovered = false;
                    if (leftJustPressed)
                    {
                        HandleMobileActionBarClick(screenMousePos);
                        _swallowReleaseAfterMobileBar = true;
                    }
                    if (leftJustPressed || leftPressed || leftJustReleased)
                    {
                        Scene?.SetMouseInputConsumed();
                        return;
                    }
                }
                else if (IsPointOverMobileTooltipCard(screenMousePos))
                {
                    _sortFooterHovered = _leftFooterHovered = _rightFooterHovered = false;
                    if (leftJustPressed || leftPressed || leftJustReleased)
                    {
                        Scene?.SetMouseInputConsumed();
                        return;
                    }
                }
            }

            UpdateChromeHover(mousePos);

            if (leftJustPressed && HandleChromeClick())
            {
                return;
            }

            // Window dragging is intentionally disabled so interactive inventory stays locked in place.
            _isDragging = false;

            if (IsMouseOver && !_isDragging)
            {
                HandleInventoryInteraction(mousePos, leftJustPressed, leftJustReleased);
            }
            else if (IsMobileTouch && leftJustPressed && !_isDragging && _mobileJewelTapMode)
            {
                Point pos = MuGame.Instance.UiMouseState.Position;
                bool overPartnerWindow =
                    (VaultControl.Instance is { Visible: true } v && v.DisplayRectangle.Contains(pos)) ||
                    (ChaosMixControl.Instance is { Visible: true } c && c.DisplayRectangle.Contains(pos)) ||
                    (Client.Main.Controls.UI.Game.Trade.TradeControl.Instance is { Visible: true } t && t.DisplayRectangle.Contains(pos)) ||
                    (OwnPlayerShop is { } ps && ps.DisplayRectangle.Contains(pos));

                if (overPartnerWindow)
                {
                    HandleDropOutsideInventory();
                    Scene?.SetMouseInputConsumed();
                }
                else
                {
                    RestorePickedItemToOriginalLocation();
                }
            }
            else if (IsMobileTouch && leftJustPressed && !_isDragging && _pickedItemRenderer.Item == null)
            {
                ClearMobilePreview();
            }

            if (IsMobileTouch)
            {
                UpdateMobileTouchGestures(gameTime, mousePos, leftPressed, leftJustReleased);
            }

            if (_hoveredItem == null && _hoveredEquipSlot >= 0 && _equippedItems.TryGetValue((byte)_hoveredEquipSlot, out var hoveredEquip))
            {
                _hoveredItem = hoveredEquip;
            }

            if (IsMobileTouch && _hoveredItem == null && _pickedItemRenderer.Item == null && _mobilePreviewItem != null)
            {
                bool stillValid = _mobilePreviewEquipSlot >= 0
                    ? (_equippedItems.TryGetValue((byte)_mobilePreviewEquipSlot, out var eq) && eq == _mobilePreviewItem)
                    : _items.Contains(_mobilePreviewItem);
                if (stillValid)
                {
                    _hoveredItem = _mobilePreviewItem;
                    _hoveredEquipSlot = _mobilePreviewEquipSlot;
                }
                else
                {
                    ClearMobilePreview();
                }
            }

            if (leftJustReleased && _pickedItemRenderer.Item != null && !_isDragging)
            {
                // Simple click without moving (or mobile tap-to-enhance mode) keeps the item picked up;
                // only place/use on release after an actual drag gesture.
                if (!_itemDragMoved || _mobileJewelTapMode)
                {
                    return;
                }

                // Support drag-and-release directly onto a bag section tab ([主包]/[扩1]/[扩2]) or [主1]/[主2] sub-page tab.
                if (TryHitBagSectionTab(mousePos, out int dropTabSection, out int dropTabSubPage) && dropTabSection >= 0)
                {
                    if (IsMobileLargeBagView && dropTabSection == _bagSection && dropTabSection == 0 && dropTabSubPage != _bagSubPage)
                    {
                        _bagSubPage = Math.Clamp(dropTabSubPage, 0, 1);
                        _hoveredItem = null;
                        _hoveredSlot = new Point(-1, -1);
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        return;
                    }
                    if (TryQuickDropPickedItemToBagSection(dropTabSection))
                    {
                        return;
                    }
                }

                // Support drag-and-release onto bag grid slots (both PC and Mobile) so dragging a
                // Jewel of Bless/Soul/Life onto bag equipment or moving items works immediately on drop.
                Point dropGrid = GetSlotAtScreenPosition(mousePos);
                if (dropGrid.X >= 0)
                {
                    if (TryPlacePickedItemIntoGridSlot(dropGrid))
                    {
                        return;
                    }
                    if (TryUsePickedJewelOnInventory(dropGrid))
                    {
                        return;
                    }
                }

                if (_hoveredEquipSlot >= 0 && TryPlacePickedItemIntoEquipSlot((byte)_hoveredEquipSlot))
                {
                    return;
                }

                if (!IsMouseOver && _itemDragMoved)
                {
                    HandleDropOutsideInventory();
                    return;
                }

                if (IsMouseOver && _itemDragMoved)
                {
                    RestorePickedItemToOriginalLocation();
                    return;
                }

                if (IsMobileTouch && _pickedItemRenderer.Item != null)
                {
                    RestorePickedItemToOriginalLocation();
                }
            }

            if (_pickedItemRenderer.Item != null && !_itemDragMoved && !_mobileJewelTapMode)
            {
                // _pickedAtMousePos is in layout units (hit-test space): compare in the same space, otherwise a
                // scaled window counts a plain click as a drag and drops an equipped item straight back.
                var current = ToLayout(MuGame.Instance.UiMouseState.Position);
                if (Vector2.Distance(current.ToVector2(), _pickedAtMousePos.ToVector2()) > 2f)
                {
                    _itemDragMoved = true;
                }
            }

            _pickedItemRenderer.Update(gameTime);
        }

        private bool IsNpcRepairShopOpen => NpcShopControl.IsOpen && NpcShopControl.Instance?.IsRepairShop == true;
        private bool IsNpcRepairModeActive => NpcShopControl.IsOpen && NpcShopControl.Instance?.IsRepairMode == true;
        private bool IsAnyRepairModeActive => _isRepairMode || IsNpcRepairModeActive;

        private bool CanPlayerRepairNow()
        {
            if (IsNpcRepairShopOpen)
                return true;
            var state = _networkManager?.GetCharacterState();
            return state != null && state.Level >= _repairEnableLevel;
        }

        private static bool IsItemDamagedAndRepairable(InventoryItem item, byte slot, bool npcRepair, out int maxDurability)
        {
            maxDurability = 0;
            if (item?.Definition == null)
                return false;
            if (!npcRepair && slot == 8)
                return false; // Server blocks self-repair on Pet slot without NPC
            if (!Core.Utilities.ItemPriceCalculator.IsRepairable(item))
                return false;

            bool isStaff = item.Definition.Group == 5;
            maxDurability = ItemUiHelper.CalculateMaxDurability(item.Definition, item.Details, isStaff);
            return maxDurability > 0 && item.Durability < maxDurability;
        }

        private List<(byte Slot, InventoryItem Item, int MaxDur, int Cost, bool IsEquipped)> CollectDamagedRepairableItems(
            bool npcDiscount,
            IReadOnlyCollection<byte> onlyEquippedSlots = null)
        {
            var result = new List<(byte Slot, InventoryItem Item, int MaxDur, int Cost, bool IsEquipped)>();
            HashSet<byte> slotFilter = onlyEquippedSlots != null ? new HashSet<byte>(onlyEquippedSlots) : null;

            // Bulk repair only targets equipped non-pet slots (0..11, excluding pet slot 8),
            // matching server ItemRepairAction.RepairAllItemsAsync and avoiding unintended repair of looted bag items.
            foreach (var kv in _equippedItems.OrderBy(k => k.Key))
            {
                if (kv.Key == 8)
                    continue;
                if (slotFilter != null && !slotFilter.Contains(kv.Key))
                    continue;
                if (IsItemDamagedAndRepairable(kv.Value, kv.Key, npcDiscount, out int maxDur))
                {
                    int cost = Core.Utilities.ItemPriceCalculator.CalculateRepairPrice(kv.Value, npcDiscount);
                    result.Add((kv.Key, kv.Value, maxDur, Math.Max(0, cost), true));
                }
            }

            return result;
        }

        internal int CountDamagedRepairableItems(bool npcDiscount = true)
        {
            return CollectDamagedRepairableItems(npcDiscount).Count;
        }

        private bool HasDamagedEquippedItems(bool npcDiscount)
        {
            foreach (var kv in _equippedItems)
            {
                if (kv.Key == 8)
                    continue;
                if (IsItemDamagedAndRepairable(kv.Value, kv.Key, npcDiscount, out _))
                    return true;
            }
            return false;
        }

        internal void OnNpcRepairModeChanged(bool repairModeOn)
        {
            if (repairModeOn)
            {
                _isRepairMode = false;
                ClearMobilePreview();
                if (IsMobilePagedLayout && _mobilePage == 0 && HasDamagedEquippedItems(npcDiscount: true))
                {
                    _mobilePage = 1;
                }
                int count = CountDamagedRepairableItems(npcDiscount: true);
                ShowInventoryNotice(count > 0
                    ? $"已开启 NPC 修理模式（{count} 件装备受损），点选橙框装备或点底部「一键全修」。"
                    : "已开启 NPC 修理模式，当前所有装备耐久已满。");
            }
            else
            {
                ClearMobilePreview();
            }
        }

        private void ExitAllRepairModes()
        {
            _isRepairMode = false;
            if (NpcShopControl.Instance?.IsRepairMode == true)
            {
                NpcShopControl.Instance.ToggleRepairMode();
            }
            ClearMobilePreview();
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private void TryRepairSingleItem(InventoryItem item, byte slot, bool npcRepair)
        {
            if (item?.Definition == null)
                return;

            string name = item.Definition.Name ?? "物品";
            if (!npcRepair && slot == 8)
            {
                ShowInventoryNotice("宠物耐久需前往驯兽师处修理。");
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            if (!Core.Utilities.ItemPriceCalculator.IsRepairable(item))
            {
                ShowInventoryNotice($"【{name}】无法修理。");
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            bool isStaff = item.Definition.Group == 5;
            int maxDur = ItemUiHelper.CalculateMaxDurability(item.Definition, item.Details, isStaff);
            if (maxDur <= 0 || item.Durability >= maxDur)
            {
                ShowInventoryNotice($"【{name}】耐久已满，无需修理。");
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            int cost = Core.Utilities.ItemPriceCalculator.CalculateRepairPrice(item, npcDiscount: npcRepair);
            if (ZenAmount < cost)
            {
                ShowInventoryNotice($"金币不足！修理【{name}】需要 {cost:N0} 金币。");
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                return;
            }

            var svc = _networkManager?.GetCharacterService();
            if (svc == null)
                return;

            _ = svc.SendRepairItemRequestAsync(slot, !npcRepair);
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            ShowInventoryNotice($"已修理【{name}】（花费约 {cost:N0} 金币）");
        }

        internal void PromptRepairAllDamagedItems(bool npcDiscount, IReadOnlyCollection<byte> onlyEquippedSlots = null)
        {
            var targets = CollectDamagedRepairableItems(npcDiscount, onlyEquippedSlots);
            if (targets.Count == 0)
            {
                ShowInventoryNotice("当前所有装备耐久已满，无需修理。");
                return;
            }

            long totalCost = 0;
            for (int i = 0; i < targets.Count; i++)
                totalCost += targets[i].Cost;

            if (ZenAmount < totalCost)
            {
                string tip = !npcDiscount ? "\n（提示：回城找铁匠/武器店 NPC 修理可省 60% 费用）" : string.Empty;
                string shortMsg = $"金币不足，无法修理！\n共 {targets.Count} 件受损装备，需要 {totalCost:N0} 金币，当前持有 {ZenAmount:N0} 金币。{tip}";
                RequestDialog.ShowInfo(shortMsg);
                return;
            }

            var lines = new List<string>
            {
                npcDiscount
                    ? $"确认使用 NPC 优惠价修理以下 {targets.Count} 件穿戴装备？"
                    : $"确认随身修理以下 {targets.Count} 件穿戴装备？（随身修理费为 NPC 的 2.5 倍）"
            };

            int previewCount = Math.Min(targets.Count, 4);
            for (int i = 0; i < previewCount; i++)
            {
                var t = targets[i];
                string n = t.Item.Definition?.Name ?? "装备";
                lines.Add($"· {n}（耐久 {t.Item.Durability}/{t.MaxDur}，约 {t.Cost:N0} 金币）");
            }
            if (targets.Count > previewCount)
            {
                lines.Add($"…以及其他 {targets.Count - previewCount} 件受损装备");
            }
            lines.Add($"预计总费用：{totalCost:N0} 金币");

            bool useRepairAllPacket = npcDiscount && onlyEquippedSlots == null;
            RequestDialog.Show(
                string.Join("\n", lines),
                onAccept: () => _ = ExecuteRepairAllAsync(targets, npcDiscount, totalCost, useRepairAllPacket),
                acceptText: "一键修理",
                rejectText: "取消");
        }

        private async Task ExecuteRepairAllAsync(
            List<(byte Slot, InventoryItem Item, int MaxDur, int Cost, bool IsEquipped)> targets,
            bool npcDiscount,
            long totalCost,
            bool useRepairAllPacket)
        {
            var svc = _networkManager?.GetCharacterService();
            if (svc == null || targets.Count == 0)
                return;

            bool hasEquipped = targets.Any(t => t.IsEquipped);
            if (useRepairAllPacket && hasEquipped)
            {
                // 0xFF repairs all equipped non-pet items at NPC discount in one packet
                await svc.SendRepairItemRequestAsync(0xFF, false);
                foreach (var t in targets.Where(x => !x.IsEquipped))
                {
                    await Task.Delay(45);
                    await svc.SendRepairItemRequestAsync(t.Slot, false);
                }
            }
            else
            {
                // Self-repair or targeted HUD subset repair: send per-slot requests cleanly
                for (int i = 0; i < targets.Count; i++)
                {
                    if (i > 0)
                        await Task.Delay(45);
                    await svc.SendRepairItemRequestAsync(targets[i].Slot, !npcDiscount);
                }
            }

            MuGame.ScheduleOnMainThread(() =>
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                ShowInventoryNotice($"已完成一键修理：共 {targets.Count} 件，花费约 {totalCost:N0} 金币。");
            });
        }

        private void ToggleRepairMode()
        {
            if (IsNpcRepairModeActive)
            {
                NpcShopControl.Instance?.ToggleRepairMode();
                return;
            }

            var state = _networkManager?.GetCharacterState();
            if (state == null || state.Level < _repairEnableLevel)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                ShowInventoryNotice($"随身修理需角色达到 {_repairEnableLevel} 级开启，当前请找铁匠/武器店 NPC 修理。");
                return;
            }

            _isRepairMode = !_isRepairMode;
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            ClearMobilePreview();

            if (_isRepairMode)
            {
                if (IsMobilePagedLayout && _mobilePage == 0 && HasDamagedEquippedItems(npcDiscount: false))
                {
                    _mobilePage = 1;
                }
                int damaged = CountDamagedRepairableItems(npcDiscount: false);
                ShowInventoryNotice(damaged > 0
                    ? $"已开启修理模式（{damaged} 件装备受损），点选橙框装备或点底部「一键全修」。"
                    : "已开启修理模式，当前所有装备耐久已满。");
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
            {
                return;
            }

            var graphicsManager = GraphicsManager.Instance;
            if (graphicsManager?.Sprite == null)
            {
                return;
            }

            if (IsSeason6)
                EnsureStaticSurface();

            var spriteBatch = graphicsManager.Sprite;

            // The window at WindowScale; the tooltip after it at full size.
            using (UiScaler.PushLocalScale(DisplayRectangle.Location.ToVector2(), Scale))
            using (new SpriteBatchScope(
                       spriteBatch,
                       SpriteSortMode.Deferred,
                       BlendState.AlphaBlend,
                       GraphicsManager.GetQualityLinearSamplerState(),
                       transform: UiScaler.SpriteTransform))
            {
                if (!IsSeason6)
                {
                    // Ornate frame drawn directly: its corner ornaments and title wings reach past the window edge.
                    DrawOrnateFrame(spriteBatch);
                }
                else if (_staticSurface != null && !_staticSurface.IsDisposed)
                {
                    spriteBatch.Draw(_staticSurface, LayoutRectangle, Color.White * Alpha);
                }

                // Draw overlays beneath items (consistent with vault/NPC shop)
                DrawGridOverlays(spriteBatch);
                if (IsSeason6)
                    DrawEquipHighlights(spriteBatch);
                DrawInventoryItems(spriteBatch);
                DrawEquippedItems(spriteBatch);
                DrawChrome(spriteBatch);
                DrawTexts(spriteBatch);
            }

            using (new SpriteBatchScope(
                       spriteBatch,
                       SpriteSortMode.Deferred,
                       BlendState.AlphaBlend,
                       GraphicsManager.GetQualityLinearSamplerState(),
                       transform: UiScaler.SpriteTransform))
            {
                if (Scene is not Scenes.GameScene)
                    DrawTooltip(spriteBatch);
                DrawOrnateFooterHint(spriteBatch);
                DrawMobileActionBar(spriteBatch);
            }
        }

        internal void DrawTopmostTooltip(SpriteBatch spriteBatch)
        {
            if (Status != GameControlStatus.Ready || !Visible || spriteBatch == null)
                return;

            DrawTooltip(spriteBatch);
        }

        public override void Dispose()
        {
            base.Dispose();
            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = null;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            InvalidateStaticSurface();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            BuildLayoutMetrics();
            _itemGrid = new InventoryItem[Columns, Rows];
            RefreshInventoryContent();
            InitializeTextEntries();
            if (IsSeason6)
            {
                _season6AssetsTask = null;
                _ = EnsureSeason6AssetsAsync();
            }
            else
            {
                _s6Panel = null;
                _s6Rect = null;
                _s6Circle = null;
                _s6GridRow = null;
                _s6BottomBar = null;
                _s6ButtonDark = null;
                _s6ButtonGold = null;
                _s6Close = null;
                _s6EquipmentTextures.Clear();
                _season6AssetsTask = null;
                _ = EnsureClassicAssetsAsync();
            }
            InvalidateStaticSurface();
        }

        private void InitializeTextEntries()
        {
            _texts.Clear();

            // Title is now drawn in DrawModernHeader, so we skip the title text

            // Zen text - positioned inside zen field
            _zenText = CreateText(new Vector2(_zenFieldRect.X + 8, _zenFieldRect.Y + _zenFieldRect.Height * 0.5f - 6f),
                                  12f, Theme.TextGold);
            _zenText.Visible = false;
        }

        private InventoryTextEntry CreateText(Vector2 basePosition, float fontSize, Color color, TextAlignment alignment = TextAlignment.Left)
        {
            float fontScale = fontSize / Constants.BASE_FONT_SIZE;
            var entry = new InventoryTextEntry(basePosition, fontScale, color, alignment);
            _texts.Add(entry);
            return entry;
        }

        private void UpdateZenFromNetwork()
        {
            if (_networkManager == null)
            {
                return;
            }

            var state = _networkManager.GetCharacterState();
            ZenAmount = state?.InventoryZen ?? 0;
        }

        private void UpdateZenText()
        {
            if (_zenText != null)
            {
                _zenText.Text = ZenAmount.ToString();
            }
        }

        private void LoadLayoutDefinitions()
        {
            try
            {
                var layoutData = LoadEmbeddedJson<List<LayoutInfo>>(LayoutJsonResource);
                if (layoutData != null)
                {
                    _layoutInfos.Clear();
                    _layoutInfos.AddRange(layoutData.OrderBy(info => info.Z));
                }

                var rectData = LoadEmbeddedJson<List<TextureRectData>>(TextureRectJsonResource);
                if (rectData != null)
                {
                    _textureRectLookup.Clear();
                    foreach (var rect in rectData)
                    {
                        _textureRectLookup[rect.Name] = rect;
                    }
                }

                if (_layoutInfos.Count == 0)
                {
                    _layoutInfos.Add(new LayoutInfo
                    {
                        Name = "Board",
                        ScreenX = 0,
                        ScreenY = 0,
                        Width = WINDOW_WIDTH,
                        Height = WINDOW_HEIGHT,
                        Z = 0
                    });
                }

                RecalculateLayoutScale();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to load inventory layout definitions.");
            }
        }

        private void RecalculateLayoutScale()
        {
            // For inventory we want the JSON sizes to be used directly (no auto-scaling).
            _layoutScale = Vector2.One;
        }

        private void BuildLayoutMetrics()
        {
            BuildEquipSlots();

            if (IsSeason6)
            {
                _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
                _paperdollPanelRect = new Rectangle(Hud.InventoryLayout.EquipmentX,
                    Hud.InventoryLayout.EquipmentY, Hud.InventoryLayout.EquipmentW,
                    Hud.InventoryLayout.EquipmentH);
                _gridRect = new Rectangle(Hud.InventoryLayout.GridX, Hud.InventoryLayout.GridY,
                    Columns * Hud.InventoryLayout.GridCellSize,
                    Rows * Hud.InventoryLayout.GridCellSize);
                _gridFrameRect = new Rectangle(Hud.InventoryLayout.GridFrameX,
                    Hud.InventoryLayout.GridFrameY, Hud.InventoryLayout.GridFrameW,
                    Hud.InventoryLayout.GridFrameH);
                _footerRect = new Rectangle(PANEL_PADDING, Hud.InventoryLayout.FooterY,
                    WINDOW_WIDTH - PANEL_PADDING * 2, WINDOW_HEIGHT - Hud.InventoryLayout.FooterY - 8);
                _zenIconRect = new Rectangle(32, Hud.InventoryLayout.MoneyY, 26, 26);
                _zenFieldRect = new Rectangle(57, Hud.InventoryLayout.MoneyY, 143, 30);
                _closeButtonRect = new Rectangle(Hud.InventoryLayout.CloseX, Hud.InventoryLayout.CloseY,
                    Hud.InventoryLayout.CloseW, Hud.InventoryLayout.CloseH);
                const int footerButtonSize = 32;
                _footerRightButtonRect = new Rectangle(
                    _footerRect.Right - footerButtonSize - 8,
                    _footerRect.Y + 9,
                    footerButtonSize,
                    footerButtonSize);
                _footerLeftButtonRect = new Rectangle(
                    _footerRightButtonRect.X - footerButtonSize - 8,
                    _footerRightButtonRect.Y,
                    footerButtonSize,
                    footerButtonSize);
                _footerSortButtonRect = new Rectangle(
                    _footerLeftButtonRect.X - footerButtonSize - 8,
                    _footerRightButtonRect.Y,
                    footerButtonSize,
                    footerButtonSize);
                _beamRect = Rectangle.Empty;
                return;
            }

            if (IsMobilePagedLayout)
            {
                if (IsMobileEnlargedBagView)
                {
                    // Crisp 1:1 native full-height Inventory (fills vh - 12 edge-to-edge with zero wasted stone bands):
                    // Header (0..50), Tabs (52..88), Grid fills well (94..winH-100), Zen + Actions anchored cleanly at bottom.
                    _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
                    const int sidePad = MobileAdaptiveSidePad;
                    const int eTabY = 52;
                    const int eTabH = 36;
                    const int eTabGap = 6;
                    int eTabW = (WINDOW_WIDTH - sidePad * 2 - eTabGap) / 2;
                    _mobileTabBagRect = new Rectangle(sidePad, eTabY, eTabW, eTabH);
                    _mobileTabEquipRect = new Rectangle(sidePad + eTabW + eTabGap, eTabY, eTabW, eTabH);

                    _paperdollPanelRect = new Rectangle(sidePad, 96, WINDOW_WIDTH - sidePad * 2, EQUIP_SECTION_HEIGHT);

                    int actionsH = 42;
                    int actionsY = WINDOW_HEIGHT - 12 - actionsH;
                    int zenH = 34;
                    int zenY = actionsY - 6 - zenH;

                    int eGridRows = IsMobileLargeBagView ? 4 : Rows;
                    int eGridW = Columns * GridCellWidth;
                    int eGridH = eGridRows * GridCellHeight;
                    int eGridX = (WINDOW_WIDTH - eGridW) / 2;
                    int wellTop = eTabY + eTabH + 6;
                    int wellBot = zenY - 6;
                    int extraSlack = Math.Max(0, (wellBot - wellTop) - eGridH);
                    int eGridY = wellTop + extraSlack / 2;

                    _gridRect = new Rectangle(eGridX, eGridY, eGridW, eGridH);
                    _gridFrameRect = new Rectangle(eGridX - 4, eGridY - 4, eGridW + 8, eGridH + 8);

                    _zenFieldRect = new Rectangle(sidePad, zenY, WINDOW_WIDTH - sidePad * 2, zenH);
                    _zenIconRect = Rectangle.Empty;

                    _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT));

                    int totalActW = WINDOW_WIDTH - sidePad * 2;
                    const int actGap = 10;
                    const int smallBtnW = 60; // Matches native 36x29 icon aspect ratio at 46px height without stretching
                    int sortBtnW = Math.Clamp(totalActW - smallBtnW * 3 - actGap * 3, 110, 180);
                    _footerRect = new Rectangle(sidePad, actionsY, totalActW, actionsH);
                    _footerExitButtonRect = new Rectangle(sidePad, actionsY, smallBtnW, actionsH);
                    _footerRightButtonRect = new Rectangle(_footerExitButtonRect.Right + actGap, actionsY, smallBtnW, actionsH);
                    _footerLeftButtonRect = new Rectangle(_footerRightButtonRect.Right + actGap, actionsY, smallBtnW, actionsH);
                    _footerSortButtonRect = new Rectangle(WINDOW_WIDTH - sidePad - sortBtnW, actionsY, sortBtnW, actionsH);
                    _beamRect = Rectangle.Empty;
                    return;
                }

                _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
                const int tabY = 54;
                const int tabH = 36;
                const int tabGap = 6;
                int tabW = (WINDOW_WIDTH - 36 - tabGap) / 2;
                _mobileTabBagRect = new Rectangle(18, tabY, tabW, tabH);
                _mobileTabEquipRect = new Rectangle(18 + tabW + tabGap, tabY, tabW, tabH);

                _paperdollPanelRect = new Rectangle(12, 94, WINDOW_WIDTH - 24, 268);

                int mobileGridW = Columns * GridCellWidth;   // 256
                int mobileGridH = Rows * GridCellHeight;    // 256
                int mobileGridX = (WINDOW_WIDTH - mobileGridW) / 2; // 24
                int mobileGridY = 98;

                _gridRect = new Rectangle(mobileGridX, mobileGridY, mobileGridW, mobileGridH);
                _gridFrameRect = new Rectangle(mobileGridX - 4, mobileGridY - 4, mobileGridW + 8, mobileGridH + 8);

                _zenFieldRect = new Rectangle(16, 364, WINDOW_WIDTH - 32, 36);
                _zenIconRect = Rectangle.Empty;

                _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT));

                _footerRect = new Rectangle(18, 406, WINDOW_WIDTH - 36, 44);
                _footerExitButtonRect = new Rectangle(18, 406, 56, 44);
                _footerRightButtonRect = new Rectangle(78, 406, 56, 44);
                _footerLeftButtonRect = new Rectangle(138, 406, 56, 44);
                _footerSortButtonRect = new Rectangle(198, 406, 88, 44);
                _beamRect = Rectangle.Empty;
                return;
            }

            // Authentic MU Season 6 vertical panel (304x644, 190x429 native S6 ratio):
            // Header (0..54) -> Equipment paperdoll (58..282) -> 8x8 Bag grid (288..544) -> Zen bar (550..586) -> Action bar (590..634).
            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
            _paperdollPanelRect = new Rectangle(16, 56, WINDOW_WIDTH - 32, EQUIP_SECTION_HEIGHT);

            int gridTotalWidth = Columns * GridCellWidth;   // 8 * 32 = 256
            int gridTotalHeight = Rows * GridCellHeight;    // 8 * 32 = 256
            int gridX = (WINDOW_WIDTH - gridTotalWidth) / 2; // 24
            int gridY = 288;

            _gridRect = new Rectangle(gridX, gridY, gridTotalWidth, gridTotalHeight);
            _gridFrameRect = new Rectangle(gridX - 4, gridY - 4, gridTotalWidth + 8, gridTotalHeight + 8);

            // Zen bar (POT-cropped newui_item_money.tga 170x26) right beneath the 8x8 inventory grid
            _zenFieldRect = new Rectangle(16, 550, WINDOW_WIDTH - 32, 36);
            _zenIconRect = Rectangle.Empty;

            // Built-in ornate golden (X) close hit area baked into newui_item_back04.tga
            _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT));

            // Footer action row: [Exit] [Repair] [Shop] [Sort] matching S6 native 36x29 square + 64x29 pill proportions
            _footerRect = new Rectangle(18, 590, WINDOW_WIDTH - 36, 44);
            _footerExitButtonRect = new Rectangle(18, 590, 56, 44);
            _footerRightButtonRect = new Rectangle(78, 590, 56, 44);  // Repair (newui_repair_00.tga)
            _footerLeftButtonRect = new Rectangle(138, 590, 56, 44);  // Personal Shop (newui_Bt_openshop/closeshop.tga)
            _footerSortButtonRect = new Rectangle(198, 590, 88, 44);  // Auto-Sort S6 stone pill

            // Beam rect not used in S6 layout
            _beamRect = Rectangle.Empty;
        }

        private bool IsEquipSlotEnabledForCurrentClass(byte slot)
        {
            var cls = (_networkManager ?? MuGame.Network)?.GetCharacterState()?.Class;
            if (slot == 2 && cls is CharacterClassNumber.MagicGladiator or CharacterClassNumber.DuelMaster)
                return false; // Magic Gladiator / Duel Master has no Helm slot
            if (slot == 5 && cls is CharacterClassNumber.RageFighter or CharacterClassNumber.FistMaster)
                return false; // Rage Fighter / Fist Master has no Gloves slot
            return true;
        }

        private void EnsureEquipSlotsMatchCurrentClass()
        {
            var currentClass = (_networkManager ?? MuGame.Network)?.GetCharacterState()?.Class;
            if (currentClass == _equipSlotsBuiltForClass && _equipSlots.Count > 0)
                return;

            BuildEquipSlots();
            InvalidateStaticSurface();
        }

        private void BuildEquipSlots()
        {
            _equipSlots.Clear();
            _equipSlotsBuiltForClass = (_networkManager ?? MuGame.Network)?.GetCharacterState()?.Class;

            if (!IsSeason6)
            {
                if (IsMobilePagedLayout)
                {
                    // Mobile full-height Equipment tab: enlarge all paperdoll slots to fill the entire
                    // vertical span (Y=96..360) down to the Zen bar (Y=364) with zero dead stone band,
                    // keeping exact horizontal symmetry around X=152 (12px side margins).
                    // Row 0 (Y=96, H=74): PET | HELM | WINGS
                    AddEquipSlot(8, new Rectangle(12, 96, 68, 74), "PET");
                    AddEquipSlot(2, new Rectangle(118, 96, 68, 74), "HELM");
                    AddEquipSlot(7, new Rectangle(190, 96, 102, 74), "WINGS");

                    // Row 1 (Y=174, H=108): L.HAND | PEND | ARMOR | R.HAND
                    AddEquipSlot(0, new Rectangle(12, 174, 68, 108), "L.HAND");
                    AddEquipSlot(9, new Rectangle(82, 178, 34, 38), "PEND");
                    AddEquipSlot(3, new Rectangle(118, 174, 68, 108), "ARMOR");
                    AddEquipSlot(1, new Rectangle(224, 174, 68, 108), "R.HAND");

                    // Row 2 (Y=286, H=74): GLOVES | RING_L | PANTS | RING_R | BOOTS
                    AddEquipSlot(5, new Rectangle(12, 286, 68, 74), "GLOVES");
                    AddEquipSlot(10, new Rectangle(82, 298, 34, 38), "RING");
                    AddEquipSlot(4, new Rectangle(118, 286, 68, 74), "PANTS");
                    AddEquipSlot(11, new Rectangle(188, 298, 34, 38), "RING");
                    AddEquipSlot(6, new Rectangle(224, 286, 68, 74), "BOOTS");
                    return;
                }

                // Authentic MU Season 6 vertical equipment paperdoll (Image 1 exact proportions, symmetric 18px side margins).
                // Row 0 (Y=58, H=64): PET | HELM | WINGS
                AddEquipSlot(8, new Rectangle(18, 58, 66, 64), "PET");
                AddEquipSlot(2, new Rectangle(119, 58, 66, 64), "HELM");
                AddEquipSlot(7, new Rectangle(189, 58, 97, 64), "WINGS");

                // Row 1 (Y=124, H=92): L.HAND | PEND | ARMOR | R.HAND
                AddEquipSlot(0, new Rectangle(18, 124, 66, 92), "L.HAND");
                AddEquipSlot(9, new Rectangle(85, 126, 33, 33), "PEND");
                AddEquipSlot(3, new Rectangle(119, 124, 66, 92), "ARMOR");
                AddEquipSlot(1, new Rectangle(220, 124, 66, 92), "R.HAND");

                // Row 2 (Y=218, H=64): GLOVES | RING_L | PANTS | RING_R | BOOTS
                AddEquipSlot(5, new Rectangle(18, 218, 66, 64), "GLOVES");
                AddEquipSlot(10, new Rectangle(85, 226, 33, 33), "RING");
                AddEquipSlot(4, new Rectangle(119, 218, 66, 64), "PANTS");
                AddEquipSlot(11, new Rectangle(186, 226, 33, 33), "RING");
                AddEquipSlot(6, new Rectangle(220, 218, 66, 64), "BOOTS");
                return;
            }

            AddEquipSlot(8, new Rectangle(Hud.InventoryLayout.PetX, Hud.InventoryLayout.PetY,
                Hud.InventoryLayout.PetW, Hud.InventoryLayout.PetH), "PET");
            AddEquipSlot(9, new Rectangle(Hud.InventoryLayout.PendantX, Hud.InventoryLayout.PendantY,
                Hud.InventoryLayout.PendantW, Hud.InventoryLayout.PendantH), "PEND");
            AddEquipSlot(2, new Rectangle(Hud.InventoryLayout.HelmetX, Hud.InventoryLayout.HelmetY,
                Hud.InventoryLayout.HelmetW, Hud.InventoryLayout.HelmetH), "HELM");
            AddEquipSlot(7, new Rectangle(Hud.InventoryLayout.WingsX, Hud.InventoryLayout.WingsY,
                Hud.InventoryLayout.WingsW, Hud.InventoryLayout.WingsH), "WINGS");
            AddEquipSlot(0, new Rectangle(Hud.InventoryLayout.WeaponX, Hud.InventoryLayout.WeaponY,
                Hud.InventoryLayout.WeaponW, Hud.InventoryLayout.WeaponH), "L.HAND");
            AddEquipSlot(3, new Rectangle(Hud.InventoryLayout.ArmorX, Hud.InventoryLayout.ArmorY,
                Hud.InventoryLayout.ArmorW, Hud.InventoryLayout.ArmorH), "ARMOR");
            AddEquipSlot(1, new Rectangle(Hud.InventoryLayout.ShieldX, Hud.InventoryLayout.ShieldY,
                Hud.InventoryLayout.ShieldW, Hud.InventoryLayout.ShieldH), "R.HAND");
            AddEquipSlot(10, new Rectangle(Hud.InventoryLayout.RingLeftX, Hud.InventoryLayout.RingLeftY,
                Hud.InventoryLayout.RingLeftW, Hud.InventoryLayout.RingLeftH), "RING");
            AddEquipSlot(11, new Rectangle(Hud.InventoryLayout.RingRightX, Hud.InventoryLayout.RingRightY,
                Hud.InventoryLayout.RingRightW, Hud.InventoryLayout.RingRightH), "RING");
            AddEquipSlot(5, new Rectangle(Hud.InventoryLayout.GlovesX, Hud.InventoryLayout.GlovesY,
                Hud.InventoryLayout.GlovesW, Hud.InventoryLayout.GlovesH), "GLOVES");
            AddEquipSlot(4, new Rectangle(Hud.InventoryLayout.PantsX, Hud.InventoryLayout.PantsY,
                Hud.InventoryLayout.PantsW, Hud.InventoryLayout.PantsH), "PANTS");
            AddEquipSlot(6, new Rectangle(Hud.InventoryLayout.BootsX, Hud.InventoryLayout.BootsY,
                Hud.InventoryLayout.BootsW, Hud.InventoryLayout.BootsH), "BOOTS");
        }

        private void AddEquipSlot(byte slot, Rectangle rect, string ghostLabel, bool accentRed = false)
        {
            if (!IsEquipSlotEnabledForCurrentClass(slot))
                return;

            var size = new Point(
                Math.Max(1, (int)MathF.Round(rect.Width / (float)INVENTORY_SQUARE_WIDTH)),
                Math.Max(1, (int)MathF.Round(rect.Height / (float)INVENTORY_SQUARE_HEIGHT)));
            _equipSlots[slot] = new EquipSlotLayout(slot, rect, size, ghostLabel, accentRed);
        }

        private static T LoadEmbeddedJson<T>(string resourceName)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using Stream stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException($"Resource not found: {resourceName}. Available: {string.Join(", ", assembly.GetManifestResourceNames())}");
            using var reader = new StreamReader(stream);
            string json = reader.ReadToEnd();
            return System.Text.Json.JsonSerializer.Deserialize<T>(json);
        }

        private void InvalidateStaticSurface()
        {
            _staticSurfaceDirty = true;
        }

        private void EnsureStaticSurface()
        {
            if (!_staticSurfaceDirty && _staticSurface != null && !_staticSurface.IsDisposed)
            {
                return;
            }

            var graphicsDevice = GraphicsManager.Instance?.GraphicsDevice;
            if (graphicsDevice == null)
            {
                return;
            }

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = Client.Main.Graphics.UiRenderTargetPool.Rent(graphicsDevice, WINDOW_WIDTH, WINDOW_HEIGHT);

            var previousTargets = graphicsDevice.GetRenderTargets();
            graphicsDevice.SetRenderTarget(_staticSurface);
            graphicsDevice.Clear(Color.Transparent);

            var spriteBatch = GraphicsManager.Instance.Sprite;
            using (new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp))
            {
                DrawStaticElements(spriteBatch);
            }

            graphicsDevice.SetRenderTargets(previousTargets);
            _staticSurfaceDirty = false;
        }

        // ═══════════════════════════════════════════════════════════════
        // CORE DRAWING PRIMITIVES
        // ═══════════════════════════════════════════════════════════════

        private void DrawWindowBackground(SpriteBatch spriteBatch, Rectangle rect)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            // Outer border
            spriteBatch.Draw(pixel, rect, Theme.BorderOuter);

            // Main background with vertical gradient
            var innerRect = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);
            UiDrawHelper.DrawVerticalGradient(spriteBatch, innerRect, Theme.BgDark, Theme.BgDarkest);

            // Subtle inner border highlight
            spriteBatch.Draw(pixel, new Rectangle(innerRect.X, innerRect.Y, innerRect.Width, 1), Theme.BorderInner * 0.5f);
            spriteBatch.Draw(pixel, new Rectangle(innerRect.X, innerRect.Y, 1, innerRect.Height), Theme.BorderInner * 0.3f);

            // Corner accents
            UiDrawHelper.DrawCornerAccents(spriteBatch, rect, Theme.Accent * 0.4f);
        }

        private void DrawPanel(SpriteBatch spriteBatch, Rectangle rect, Color bgColor, bool withBorder = true, bool withGlow = false)
        {
            UiDrawHelper.DrawPanel(spriteBatch, rect, bgColor,
                withBorder ? Theme.BorderInner : (Color?)null,
                withBorder ? Theme.BorderOuter : (Color?)null,
                withBorder ? Theme.BorderHighlight * 0.3f : null,
                withGlow, withGlow ? Theme.Accent * 0.15f : null);
        }

        private void DrawSectionHeader(SpriteBatch spriteBatch, string title, int x, int y, int width)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _font == null) return;

            float scale = 0.36f;
            Vector2 textSize = _font.MeasureString(title) * scale;

            // Decorative lines on sides
            int lineY = y + (int)(textSize.Y / 2);
            int textPadding = 12;
            int textX = x + (width - (int)textSize.X) / 2;

            // Left line with fade
            int leftLineWidth = textX - x - textPadding;
            if (leftLineWidth > 20)
            {
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(x, lineY, leftLineWidth, 1),
                    Theme.Accent * 0.1f, Theme.Accent * 0.5f);
                spriteBatch.Draw(pixel, new Rectangle(textX - textPadding - 3, lineY - 1, 3, 3), Theme.Accent * 0.6f);
            }

            // Right line with fade
            int rightLineStart = textX + (int)textSize.X + textPadding;
            int rightLineWidth = x + width - rightLineStart;
            if (rightLineWidth > 20)
            {
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(rightLineStart, lineY, rightLineWidth, 1),
                    Theme.Accent * 0.5f, Theme.Accent * 0.1f);
                spriteBatch.Draw(pixel, new Rectangle(rightLineStart, lineY - 1, 3, 3), Theme.Accent * 0.6f);
            }

            // Text shadow
            spriteBatch.DrawString(_font, title, new Vector2(textX + 1, y + 1), Color.Black * 0.6f,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            // Text
            spriteBatch.DrawString(_font, title, new Vector2(textX, y), Theme.TextGold,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawStaticElements(SpriteBatch spriteBatch)
        {
            if (GraphicsManager.Instance.Pixel != null && IsSeason6)
                DrawSeason6StaticElements(spriteBatch);
        }

        private void DrawSeason6StaticElements(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            var fullRect = new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT);

            if (IsUsableTexture(_s6Panel))
                spriteBatch.Draw(_s6Panel, fullRect, Color.White);
            else
                DrawWindowBackground(spriteBatch, fullRect);

            // The panel texture already contains the title bar. Only the text is drawn here.
            DrawSeason6Title(spriteBatch, Localization.Loc.IsChinese ? "背包" : "Inventory");

            if (IsUsableTexture(_s6Rect))
                DrawNineSlice(spriteBatch, _s6Rect, _paperdollPanelRect);
            else
                DrawPanel(spriteBatch, _paperdollPanelRect, Theme.BgMid);

            if (IsUsableTexture(_s6Circle))
            {
                spriteBatch.Draw(_s6Circle, new Rectangle(
                    Hud.InventoryLayout.PaperdollX,
                    Hud.InventoryLayout.PaperdollY,
                    Hud.InventoryLayout.PaperdollW,
                    Hud.InventoryLayout.PaperdollH), Color.White);
            }

            foreach (var layout in _equipSlots.Values)
            {
                if (IsUsableTexture(GetSeason6EquipmentTexture(layout.Slot)))
                    spriteBatch.Draw(GetSeason6EquipmentTexture(layout.Slot), layout.Rect, Color.White);
                else
                    DrawPanel(spriteBatch, layout.Rect, Theme.SlotBg);
            }

            if (IsUsableTexture(_s6Rect))
                DrawNineSlice(spriteBatch, _s6Rect, _gridFrameRect);
            else
                DrawPanel(spriteBatch, _gridFrameRect, Theme.BgMid);

            if (IsUsableTexture(_s6GridRow))
            {
                int sourceCellWidth = Math.Max(1, _s6GridRow.Width / Columns);
                for (int row = 0; row < Rows; row++)
                {
                    for (int column = 0; column < Columns; column++)
                    {
                        var cellRect = new Rectangle(
                            _gridRect.X + column * Hud.InventoryLayout.GridCellSize,
                            _gridRect.Y + row * Hud.InventoryLayout.GridCellSize,
                            Hud.InventoryLayout.GridCellSize,
                            Hud.InventoryLayout.GridCellSize);
                        var sourceRect = new Rectangle(
                            column * sourceCellWidth,
                            0,
                            sourceCellWidth,
                            _s6GridRow.Height);
                        spriteBatch.Draw(_s6GridRow, cellRect, sourceRect, Color.White);
                    }
                }
            }
            else
            {
                spriteBatch.Draw(pixel, _gridRect, Theme.SlotBg);
                for (int x = 1; x < Columns; x++)
                    spriteBatch.Draw(pixel, new Rectangle(_gridRect.X + x * Hud.InventoryLayout.GridCellSize, _gridRect.Y, 1, _gridRect.Height), Theme.SlotBorder);
                for (int y = 1; y < Rows; y++)
                    spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Y + y * Hud.InventoryLayout.GridCellSize, _gridRect.Width, 1), Theme.SlotBorder);
            }

            if (IsUsableTexture(_s6BottomBar))
                spriteBatch.Draw(_s6BottomBar, FitTexture(_s6BottomBar, _footerRect), Color.White);
            else
                DrawPanel(spriteBatch, _footerRect, Theme.BgMid);

        }

        private void DrawSeason6Title(SpriteBatch spriteBatch, string title)
        {
            if (_font == null)
                return;

            float scale = 0.52f;
            Vector2 size = _font.MeasureString(title) * scale;
            Vector2 pos = new((WINDOW_WIDTH - size.X) / 2f, (HEADER_HEIGHT - size.Y) / 2f + 2f);
            spriteBatch.DrawString(_font, title, pos + Vector2.One, Color.Black * 0.55f,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, title, pos, Theme.TextWhite,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static bool IsUsableTexture(Texture2D texture)
            => texture != null && !texture.IsDisposed;

        private static Rectangle FitTexture(Texture2D texture, Rectangle destination)
        {
            if (!IsUsableTexture(texture) || destination.Width <= 0 || destination.Height <= 0)
                return destination;

            float scale = MathF.Min(
                destination.Width / (float)texture.Width,
                destination.Height / (float)texture.Height);
            int width = Math.Max(1, (int)MathF.Round(texture.Width * scale));
            int height = Math.Max(1, (int)MathF.Round(texture.Height * scale));
            return new Rectangle(
                destination.X + (destination.Width - width) / 2,
                destination.Y + (destination.Height - height) / 2,
                width,
                height);
        }

        private Texture2D GetSeason6EquipmentTexture(byte slot)
            => _s6EquipmentTextures.TryGetValue(slot, out var texture) ? texture : null;

        private static void DrawNineSlice(SpriteBatch spriteBatch, Texture2D texture, Rectangle destination, int margin = 8)
        {
            if (!IsUsableTexture(texture) || destination.Width <= margin * 2 || destination.Height <= margin * 2)
            {
                if (IsUsableTexture(texture)) spriteBatch.Draw(texture, destination, Color.White);
                return;
            }

            int sourceCenterWidth = texture.Width - margin * 2;
            int sourceCenterHeight = texture.Height - margin * 2;
            int destCenterWidth = destination.Width - margin * 2;
            int destCenterHeight = destination.Height - margin * 2;
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Y, margin, margin), new Rectangle(0, 0, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Y, margin, margin), new Rectangle(texture.Width - margin, 0, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Bottom - margin, margin, margin), new Rectangle(0, texture.Height - margin, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Bottom - margin, margin, margin), new Rectangle(texture.Width - margin, texture.Height - margin, margin, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Y, destCenterWidth, margin), new Rectangle(margin, 0, sourceCenterWidth, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Bottom - margin, destCenterWidth, margin), new Rectangle(margin, texture.Height - margin, sourceCenterWidth, margin), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X, destination.Y + margin, margin, destCenterHeight), new Rectangle(0, margin, margin, sourceCenterHeight), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.Right - margin, destination.Y + margin, margin, destCenterHeight), new Rectangle(texture.Width - margin, margin, margin, sourceCenterHeight), Color.White);
            spriteBatch.Draw(texture, new Rectangle(destination.X + margin, destination.Y + margin, destCenterWidth, destCenterHeight), new Rectangle(margin, margin, sourceCenterWidth, sourceCenterHeight), Color.White);
        }

        // ═══════════════════════════════════════════════════════════════
        // ORNATE (MODERN THEME) FRAME
        // ═══════════════════════════════════════════════════════════════

        private const int TitlePlateHeight = 28;
        private const int TitleCenterY = 30;

        /// <summary>Engraved glyph shown in an empty equipment slot.</summary>
        private static string EquipGlyph(byte slot) => slot switch
        {
            0 => "weapon",
            1 => "shield",
            2 => "helm",
            3 => "armor",
            4 => "pants",
            5 => "gloves",
            6 => "boots",
            7 => "wings",
            8 => "pet",
            9 => "pendant",
            _ => "ring",
        };

        /// <summary>Window, title, equipment slots, 8x8 backpack grid and Zen bar using POT-cropped authentic S6 newui_* textures.</summary>
        private void DrawOrnateFrame(SpriteBatch spriteBatch)
        {
            float alpha = Alpha;
            var pixel = GraphicsManager.Instance?.Pixel;
            Rectangle frame = LayoutRectangle;
            bool zh = Localization.Loc.IsChinese;

            S6ClassicFrame.DrawWindowFrame(spriteBatch, frame, zh ? "装备" : "Inventory", alpha);

            // Authentic S6 POT-cropped equipment paperdoll slots
            if (!IsMobilePagedLayout || _mobilePage == 1)
            {
                if (pixel != null && IsAnyRepairModeActive)
                {
                    Rectangle paperdoll = Translate(_paperdollPanelRect);
                    UiDrawHelper.DrawBorder(spriteBatch, paperdoll, OrnateStyle.Danger * (0.9f * alpha), 2);
                }

                foreach (var layout in _equipSlots.Values)
                {
                    Rectangle slotRect = Translate(layout.Rect);
                    bool occupied = _equippedItems.ContainsKey(layout.Slot);
                    S6ClassicFrame.DrawEquipSlotBackground(
                        spriteBatch,
                        layout.Slot,
                        slotRect,
                        occupied,
                        _hoveredEquipSlot == layout.Slot,
                        alpha);
                }
            }

            // Authentic S6 8x8 inventory grid tiled with POT-cropped newui_item_box.tga (21x21)
            if (!IsMobilePagedLayout || _mobilePage == 0)
            {
                Rectangle grid = Translate(_gridRect);
                Rectangle gridFrame = Translate(_gridFrameRect);
                if (pixel != null)
                {
                    spriteBatch.Draw(pixel, gridFrame, new Color(8, 10, 14) * (0.78f * alpha));
                    UiDrawHelper.DrawBorder(spriteBatch, gridFrame,
                        (IsAnyRepairModeActive ? OrnateStyle.Danger : new Color(138, 134, 126)) * (0.85f * alpha),
                        IsAnyRepairModeActive ? 2 : 1);
                }

                int visibleRows = BagVisibleRowCount;
                for (int r = 0; r < visibleRows; r++)
                {
                    for (int c = 0; c < Columns; c++)
                    {
                        var cell = new Rectangle(
                            grid.X + c * GridCellWidth,
                            grid.Y + r * GridCellHeight,
                            GridCellWidth,
                            GridCellHeight);
                        S6ClassicFrame.DrawItemBoxCell(spriteBatch, cell, alpha);
                    }
                }

                if (!IsMobileLargeBagView && _bagSection > 0 && visibleRows < Rows && pixel != null)
                {
                    int inactiveY = grid.Y + visibleRows * GridCellHeight;
                    int inactiveH = (Rows - visibleRows) * GridCellHeight;
                    var inactiveRect = new Rectangle(grid.X, inactiveY, grid.Width, inactiveH);
                    spriteBatch.Draw(pixel, inactiveRect, new Color(8, 10, 14) * (0.86f * alpha));
                    UiDrawHelper.DrawBorder(spriteBatch, inactiveRect, new Color(96, 84, 62) * (0.6f * alpha), 1);

                    string extTitle = zh
                        ? $"扩展背包 {_bagSection}（64 格 · 8×8）"
                        : $"Expanded Bag {_bagSection} (64 slots · 8x8)";
                    string extHint = zh
                        ? "拖拽到上方页签可快速跨背包移动"
                        : "Drag items onto bag tabs to move between bags";
                    var titleRect = new Rectangle(inactiveRect.X + 8, inactiveRect.Y + inactiveH / 2 - 22, inactiveRect.Width - 16, 22);
                    var hintRect = new Rectangle(inactiveRect.X + 8, inactiveRect.Y + inactiveH / 2 + 2, inactiveRect.Width - 16, 20);
                    OrnateDraw.TextCentered(spriteBatch, extTitle, titleRect, 13f, new Color(224, 198, 136), alpha, bold: true);
                    OrnateDraw.TextCentered(spriteBatch, extHint, hintRect, 11.5f, new Color(165, 170, 180), alpha);
                }
            }

            // Authentic S6 Zen bar (POT-cropped newui_item_money.tga 170x26) + official getGoldColor progression
            S6ClassicFrame.DrawMoneyBar(spriteBatch, Translate(_zenFieldRect), ZenAmount, alpha);
        }

        /// <summary>Rim colour of an item's backing plate by rarity; null for plain items.</summary>
        private static Color? OrnateRarity(InventoryItem item) =>
            item.Details.IsExcellent ? new Color(110, 230, 110) :
            item.Details.IsAncient ? new Color(90, 190, 255) :
            item.Details.Level >= 7 ? OrnateStyle.Gold :
            null;

        /// <summary>Built-in (X) hover, Exit, Repair, Personal Shop and Auto-Sort buttons of the S6 vertical inventory panel.</summary>
        private void DrawOrnateChrome(SpriteBatch spriteBatch)
        {
            float alpha = Alpha;
            var state = _networkManager?.GetCharacterState();
            bool shopOpen = state?.IsPlayerShopOpen == true;
            bool canRepair = state?.Level >= _repairEnableLevel;
            bool zh = Localization.Loc.IsChinese;

            // Built-in golden ornate (X) icon baked into newui_item_back04.tga (no duplicate boxy X)
            S6ClassicFrame.DrawBuiltInCloseHover(spriteBatch, LayoutRectangle, _closeHovered, alpha);

            int unlockedExt = GetUnlockedBagExtensionCount();
            if (IsMobilePagedLayout)
            {
                var tabs = GetBagHeaderTabs(unlockedExt, zh);
                float tabFontSize = IsMobileEnlargedBagView
                    ? 14f
                    : (tabs.Count >= 4 ? 12f : (tabs.Count == 3 ? 12.5f : 13.5f));
                for (int i = 0; i < tabs.Count; i++)
                {
                    var tab = tabs[i];
                    bool selected = tab.IsEquip
                        ? _mobilePage == 1
                        : (_mobilePage == 0 && _bagSection == tab.Section && (!IsMobileLargeGrid || tab.Section != 0 || _bagSubPage == tab.SubPage));
                    bool hovered = tab.IsEquip
                        ? _hoveredBagTabIndex == 3
                        : (_hoveredBagTabIndex == tab.Section && (!IsMobileLargeGrid || tab.Section != 0 || _hoveredBagSubPage == tab.SubPage));
                    S6ClassicFrame.DrawThreeFramePillButton(spriteBatch, Translate(tab.Rect),
                        tab.Label,
                        hovered: hovered, pressed: false, selected: selected,
                        disabled: false, fontSize: tabFontSize, alpha: alpha, useSmall: true);
                }
            }
            else if (unlockedExt > 0)
            {
                var tabs = GetBagHeaderTabs(unlockedExt, zh);
                for (int i = 0; i < tabs.Count; i++)
                {
                    var tab = tabs[i];
                    bool selected = _bagSection == tab.Section;
                    bool hovered = _hoveredBagTabIndex == tab.Section;
                    S6ClassicFrame.DrawThreeFramePillButton(spriteBatch, Translate(tab.Rect),
                        tab.Label,
                        hovered: hovered, pressed: false, selected: selected,
                        disabled: false, fontSize: 11.5f, alpha: alpha, useSmall: true);
                }
            }

            Rectangle exitRect = Translate(_footerExitButtonRect);
            Rectangle repairRect = Translate(_footerRightButtonRect);
            Rectangle shopRect = Translate(_footerLeftButtonRect);
            Rectangle sortRect = Translate(_footerSortButtonRect);

            S6ClassicFrame.DrawSquareActionButton(spriteBatch, S6ClassicFrame.BtnExit, exitRect, _exitFooterHovered, false, alpha: alpha);
            S6ClassicFrame.DrawSquareActionButton(spriteBatch, S6ClassicFrame.BtnRepair, repairRect, _rightFooterHovered, false,
                disabled: !canRepair && !IsNpcRepairShopOpen, selected: IsAnyRepairModeActive, alpha: alpha);
            S6ClassicFrame.DrawSquareActionButton(spriteBatch, shopOpen ? S6ClassicFrame.BtnCloseShop : S6ClassicFrame.BtnOpenShop,
                shopRect, _leftFooterHovered, false, selected: shopOpen, alpha: alpha);
            S6ClassicFrame.DrawThreeFramePillButton(spriteBatch, sortRect,
                zh ? (_isSortingInventory ? "整理中" : "整理") : (_isSortingInventory ? "..." : "Sort"),
                hovered: _sortFooterHovered, pressed: false, selected: false, disabled: _isSortingInventory, fontSize: 13.5f, alpha: alpha, useSmall: true);
        }

        /// <summary>Draws footer button hints in unscaled screen coordinates so they are never clipped or misaligned.</summary>
        private void DrawOrnateFooterHint(SpriteBatch spriteBatch)
        {
            if (IsSeason6 || IsMobileTouch || !_mobileActionBarRect.IsEmpty)
                return;

            float alpha = Alpha;
            var state = _networkManager?.GetCharacterState();
            bool shopOpen = state?.IsPlayerShopOpen == true;
            bool canRepair = (state?.Level >= _repairEnableLevel) || IsNpcRepairShopOpen;
            bool zh = Localization.Loc.IsChinese;

            if (_exitFooterHovered)
                OrnateItemUi.Hint(spriteBatch, ToScreen(Translate(_footerExitButtonRect)), zh ? "关闭装备 (I)" : "Close Inventory (I)", alpha);
            else if (_sortFooterHovered)
                OrnateItemUi.Hint(spriteBatch, ToScreen(Translate(_footerSortButtonRect)), zh ? "一键整理背包物品与药水" : "Auto-sort inventory", alpha);
            else if (_leftFooterHovered)
                OrnateItemUi.Hint(spriteBatch, ToScreen(Translate(_footerLeftButtonRect)), shopOpen ? (zh ? "个人商店（已开启）" : "Personal Shop (open)") : (zh ? "个人商店" : "Personal Shop"), alpha);
            else if (_rightFooterHovered)
                OrnateItemUi.Hint(spriteBatch, ToScreen(Translate(_footerRightButtonRect)),
                    !canRepair ? (zh ? $"修理（{_repairEnableLevel} 级开启）" : $"Repair (from level {_repairEnableLevel})") : IsAnyRepairModeActive ? (zh ? "修理模式：开启 (L)" : "Repair mode: ON (L)") : (zh ? "修理模式 (L)" : "Repair mode (L)"),
                    alpha, !canRepair ? OrnateStyle.TextMuted : IsAnyRepairModeActive ? OrnateStyle.Danger : null);
        }


        private void RefreshInventoryContent()
        {
            if (_networkManager == null)
            {
                return;
            }

            Point? prevPreviewGrid = _mobilePreviewItem != null && _mobilePreviewEquipSlot < 0 ? _mobilePreviewItem.GridPosition : null;
            int prevPreviewEquipSlot = _mobilePreviewEquipSlot;
            int prevPreviewGroup = _mobilePreviewItem?.Definition?.Group ?? -1;
            int prevPreviewId = _mobilePreviewItem?.Definition?.Id ?? -1;

            _items.Clear();
            _itemGrid = new InventoryItem[Columns, Rows];
            _equippedItems.Clear();

            var characterItems = _network_manager_getitems();
            const string defaultItemIconTexturePath = "Interface/newui_item_box.tga";

            foreach (var entry in characterItems.Where(e => e.Key <= 11))
            {
                byte slotIndex = entry.Key;
                byte[] itemData = entry.Value;

                ItemDefinition itemDef = ItemDatabase.GetItemDefinition(itemData)
                    ?? new ItemDefinition(0, ItemDatabase.GetItemName(itemData) ?? "Unknown Item", 1, 1, defaultItemIconTexturePath);

                var invItem = new InventoryItem(itemDef, Point.Zero, itemData);
                invItem.Durability = ItemDatabase.GetItemDurability(itemData);

                _equippedItems[slotIndex] = invItem;
            }

            int unlockedExt = GetUnlockedBagExtensionCount();
            if (_bagSection > unlockedExt)
            {
                _bagSection = 0;
            }

            int sectionStart = ActiveBagSlotOffset;
            int sectionRows = ActiveBagRows;
            int sectionEnd = sectionStart + (Columns * sectionRows);

            foreach (var entry in characterItems.Where(e => e.Key >= sectionStart && e.Key < sectionEnd))
            {
                byte slotIndex = entry.Key;
                byte[] itemData = entry.Value;

                int adjustedIndex = slotIndex - sectionStart;
                if (adjustedIndex < 0)
                {
                    _logger?.LogWarning("SlotIndex {SlotIndex} is below inventory offset. Skipping.", slotIndex);
                    continue;
                }

                int gridX = adjustedIndex % Columns;
                int gridY = adjustedIndex / Columns;

                if (gridX >= Columns || gridY >= sectionRows)
                {
                    string itemName = ItemDatabase.GetItemName(itemData) ?? "Unknown Item";
                    _logger?.LogWarning("Item at slot {SlotIndex} ({ItemName}) has invalid grid position ({GridX},{GridY}). Skipping.", slotIndex, itemName, gridX, gridY);
                    continue;
                }

                string itemNameFinal = ItemDatabase.GetItemName(itemData) ?? "Unknown Item";
                ItemDefinition itemDef = ItemDatabase.GetItemDefinition(itemData);
                if (itemDef == null)
                {
                    itemDef = new ItemDefinition(0, itemNameFinal, 1, 1, defaultItemIconTexturePath);
                }

                InventoryItem newItem = new(itemDef, new Point(gridX, gridY), itemData);

                newItem.Durability = ItemDatabase.GetItemDurability(itemData);

                if (!AddItem(newItem))
                {
                    _logger?.LogWarning("Failed to add item '{ItemName}' to inventory UI at slot {SlotIndex}. Slot might be occupied unexpectedly.", itemNameFinal, slotIndex);
                }
            }

            var preloadTasks = new List<Task>();
            foreach (var item in _items)
            {
                if (!string.IsNullOrEmpty(item.Definition.TexturePath) &&
                    !item.Definition.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
                {
                    preloadTasks.Add(TextureLoader.Instance.Prepare(item.Definition.TexturePath));
                }
            }

            if (preloadTasks.Count > 0)
            {
                _ = Task.WhenAll(preloadTasks);
            }

            if (_mobilePreviewItem != null)
            {
                if (prevPreviewEquipSlot >= 0)
                {
                    if (_equippedItems.TryGetValue((byte)prevPreviewEquipSlot, out var newEq) &&
                        newEq?.Definition?.Group == prevPreviewGroup &&
                        newEq?.Definition?.Id == prevPreviewId)
                    {
                        _mobilePreviewItem = newEq;
                    }
                    else
                    {
                        ClearMobilePreview();
                    }
                }
                else if (prevPreviewGrid is { } pg &&
                         pg.X >= 0 && pg.X < Columns && pg.Y >= 0 && pg.Y < Rows &&
                         _itemGrid[pg.X, pg.Y] is { } newBagItem &&
                         newBagItem.GridPosition == pg &&
                         newBagItem.Definition?.Group == prevPreviewGroup &&
                         newBagItem.Definition?.Id == prevPreviewId)
                {
                    _mobilePreviewItem = newBagItem;
                }
                else
                {
                    ClearMobilePreview();
                }
            }

            InvalidateStaticSurface();
        }

        private Dictionary<byte, byte[]> _network_manager_getitems()
        {
            return new Dictionary<byte, byte[]>(_networkManager.GetCharacterState().GetInventoryItems());
        }

        private void UpdateChromeHover(Point mousePos)
        {
            mousePos = PointerForHitTest(mousePos);
            var closeRect = Translate(_closeButtonRect);
            var exitRect = Translate(_footerExitButtonRect);
            var sortRect = Translate(_footerSortButtonRect);
            var leftRect = Translate(_footerLeftButtonRect);
            var rightRect = Translate(_footerRightButtonRect);

            _closeHovered = closeRect.Contains(mousePos);
            _hoveredBagTabIndex = -1;
            _hoveredBagSubPage = -1;
            _mobileTabBagHovered = false;
            _mobileTabEquipHovered = false;
            int unlockedExt = GetUnlockedBagExtensionCount();
            if (IsMobilePagedLayout || unlockedExt > 0)
            {
                var tabs = GetBagHeaderTabs(unlockedExt, Localization.Loc.IsChinese);
                for (int i = 0; i < tabs.Count; i++)
                {
                    if (Translate(tabs[i].Rect).Contains(mousePos))
                    {
                        _hoveredBagTabIndex = tabs[i].IsEquip ? 3 : tabs[i].Section;
                        _hoveredBagSubPage = tabs[i].IsEquip ? -1 : tabs[i].SubPage;
                        _mobileTabBagHovered = !tabs[i].IsEquip;
                        _mobileTabEquipHovered = tabs[i].IsEquip;
                        break;
                    }
                }
            }
            bool footerCoveredByMobileBar = (IsMobileTouch || IsAnyRepairModeActive) &&
                !_mobileActionBarRect.IsEmpty && !_mobileActionBarDockedInTooltip;
            _exitFooterHovered = !footerCoveredByMobileBar && !IsSeason6 && exitRect.Contains(mousePos);
            _sortFooterHovered = !footerCoveredByMobileBar && sortRect.Contains(mousePos);
            _leftFooterHovered = !footerCoveredByMobileBar && leftRect.Contains(mousePos);
            _rightFooterHovered = !footerCoveredByMobileBar && rightRect.Contains(mousePos);
        }

        private bool HandleChromeClick()
        {
            if (_hoveredBagTabIndex >= 0)
            {
                if (_hoveredBagTabIndex == 3)
                {
                    if (_mobilePage != 1)
                    {
                        _mobilePage = 1;
                        _hoveredItem = null;
                        _hoveredSlot = new Point(-1, -1);
                        _hoveredEquipSlot = -1;
                        ClearMobilePreview();
                        SyncPanelScaleIfNeeded(forceDock: true);
                    }
                }
                else
                {
                    SwitchBagSection(_hoveredBagTabIndex, Math.Max(0, _hoveredBagSubPage));
                }
                Scene?.SetMouseInputConsumed();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return true;
            }

            if (_closeHovered || _exitFooterHovered)
            {
                Scene?.SetMouseInputConsumed();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                Hide();
                return true;
            }

            if (_sortFooterHovered)
            {
                Scene?.SetMouseInputConsumed();
                StartAutoSortInventory();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return true;
            }

            if (_leftFooterHovered)
            {
                Scene?.SetMouseInputConsumed();
                if (_networkManager?.TargetVersion != TargetProtocolVersion.Season6)
                    RequestDialog.ShowInfo("个人商店仅在 Season 6 协议下可用。");
                else if (Scene is Client.Main.Scenes.GameScene gameScene)
                    gameScene.OwnPlayerShop?.Toggle();
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return true;
            }

            if (_rightFooterHovered)
            {
                Scene?.SetMouseInputConsumed();
                ToggleRepairMode();
                return true;
            }

            return false;
        }

        private void StartAutoSortInventory()
        {
            if (_isSortingInventory || _networkManager == null || !_networkManager.IsConnected || _pickedItemRenderer.Item != null)
                return;

            var state = _networkManager.GetCharacterState();
            if (state == null || state.IsPlayerShopOpen || state.IsPlayerShopMovePending || state.IsPlayerShopPricePending || state.IsAnyInventoryMoveInFlight)
                return;

            // If tapped while viewing the mobile Equipment tab, switch back to the active bag page first.
            if (IsMobilePagedLayout && _mobilePage == 1)
            {
                _mobilePage = 0;
                SyncPanelScaleIfNeeded(forceDock: true);
            }

            if (_items.Count <= 1)
                return;

            int section = Math.Clamp(_bagSection, 0, 2);
            _isSortingInventory = true;
            ClearMobilePreview();
            SoundController.Instance.PlayBuffer("Sound/iMove.wav");

            _ = Task.Run(async () =>
            {
                try
                {
                    await _networkManager.SendPublicChatMessageAsync($"/sort {section}").ConfigureAwait(false);
                    await Task.Delay(350).ConfigureAwait(false);
                }
                catch
                {
                    // Ignore transient network errors
                }
                finally
                {
                    MuGame.ScheduleOnMainThread(() => _isSortingInventory = false);
                }
            });
        }

        private void HandleInventoryInteraction(Point mousePos, bool leftJustPressed, bool leftJustReleased)
        {
            if (_isSortingInventory) return;
            var shopState = _networkManager?.GetCharacterState();
            if (shopState?.IsPlayerShopMovePending == true || shopState?.IsPlayerShopPricePending == true) return;
            Point gridSlot = GetSlotAtScreenPosition(mousePos);
            _hoveredSlot = gridSlot;

            if (gridSlot.X != -1)
            {
                _hoveredItem = _itemGrid[gridSlot.X, gridSlot.Y];

                if (leftJustPressed)
                {
                    // Check if there's an item from VaultControl being dragged
                    var vaultDraggedItem = VaultControl.Instance?.GetDraggedItem();
                    if (vaultDraggedItem != null && _pickedItemRenderer.Item == null)
                    {
                        // VaultControl will handle the drop via its own AttemptDrop logic
                        // We just need to consume the mouse input to prevent picking up items underneath
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    // Check if there's an item from TradeControl being dragged
                    var tradeDraggedItem = Client.Main.Controls.UI.Game.Trade.TradeControl.Instance?.GetDraggedItem();
                    if (tradeDraggedItem != null && _pickedItemRenderer.Item == null)
                    {
                        // TradeControl will handle the drop via its own AttemptDrop logic
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    // Check if there's an item from ChaosMixControl being dragged
                    var chaosDraggedItem = ChaosMixControl.Instance?.GetDraggedItem();
                    if (chaosDraggedItem != null && _pickedItemRenderer.Item == null)
                    {
                        // ChaosMixControl will handle the drop via its own AttemptDrop logic
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    if (_pickedItemRenderer.Item != null)
                    {
                        if (CanPlaceItem(_pickedItemRenderer.Item, gridSlot))
                        {
                            InventoryItem itemToPlace = _pickedItemRenderer.Item;
                            bool sameBagOrigin = _pickedItemOriginalGrid.X >= 0 &&
                                                 (_pickedFromBagSection < 0 || _pickedFromBagSection == _bagSection) &&
                                                 gridSlot == _pickedItemOriginalGrid;
                            if (sameBagOrigin)
                            {
                                bool quickDeposit = VaultControl.Instance?.Visible == true &&
                                                    _pickedItemOriginalGrid == _lastBagItemClickGrid &&
                                                    (DateTime.Now - _lastBagItemClickTime).TotalMilliseconds <= 450;
                                itemToPlace.GridPosition = gridSlot;
                                AddItem(itemToPlace);
                                ReleasePickedItem();
                                if (quickDeposit)
                                {
                                    _lastBagItemClickTime = DateTime.MinValue;
                                    TryQuickMoveItemToVault(itemToPlace);
                                }
                                return;
                            }

                            byte fromSlot = 0;
                            if (_pickedItemOriginalGrid.X >= 0)
                            {
                                fromSlot = GetPickedBagServerSlot();
                            }
                            else if (_pickedFromEquipSlot >= 0)
                            {
                                fromSlot = (byte)_pickedFromEquipSlot;
                            }

                            byte toSlot = BagGridToServerSlot(gridSlot);

                            itemToPlace.GridPosition = gridSlot;
                            AddItem(itemToPlace);

                            if (_networkManager != null)
                            {
                                var svc = _networkManager.GetCharacterService();
                                var version = _networkManager.TargetVersion;
                                var raw = itemToPlace.RawData ?? Array.Empty<byte>();
                                var state = _networkManager.GetCharacterState();
                                state.StashPendingInventoryMove(fromSlot, toSlot);
                                _ = Task.Run(async () =>
                                {
                                    await svc.SendItemMoveRequestAsync(fromSlot, toSlot, version, raw);
                                    await Task.Delay(1200);
                                    if (_networkManager != null && state.IsInventoryMovePending(fromSlot, toSlot))
                                    {
                                        MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
                                    }
                                });
                            }

                            ReleasePickedItem();
                        }
                        else if (TryUsePickedJewelOnInventory(gridSlot))
                        {
                            return;
                        }
                    }
                    else if (_hoveredItem != null)
                    {
                        // Check if NPC shop is in repair mode
                        var npcShop = NpcShopControl.Instance;
                        if (npcShop != null && npcShop.Visible && npcShop.IsRepairMode)
                        {
                            byte itemSlot = BagGridToServerSlot(_hoveredItem.GridPosition);
                            TryRepairSingleItem(_hoveredItem, itemSlot, npcRepair: true);
                            return;
                        }

                        // Check if in self repair mode
                        else if (_isRepairMode)
                        {
                            byte itemSlot = BagGridToServerSlot(_hoveredItem.GridPosition);
                            TryRepairSingleItem(_hoveredItem, itemSlot, npcRepair: false);
                            return;
                        }

                        if (VaultControl.QuickTransferEnabled)
                        {
                            if (ChaosMixControl.Instance?.Visible == true &&
                                !ChaosMixControl.Instance.IsModeSelectOpen &&
                                TryQuickMoveItemToChaosMachine(_hoveredItem))
                            {
                                Scene?.SetMouseInputConsumed();
                                return;
                            }

                            if (VaultControl.Instance?.Visible == true && TryQuickMoveItemToVault(_hoveredItem))
                            {
                                Scene?.SetMouseInputConsumed();
                                return;
                            }

                            if (Client.Main.Controls.UI.Game.Trade.TradeControl.Instance?.Visible == true && TryQuickMoveItemToTrade(_hoveredItem))
                            {
                                Scene?.SetMouseInputConsumed();
                                return;
                            }
                        }

                        if (IsMobileTouch)
                        {
                            NpcShopControl.Instance?.ClearMobileSelection();
                            var nowTap = DateTime.Now;
                            if (VaultControl.Instance?.Visible == true &&
                                _mobilePreviewItem == _hoveredItem &&
                                _hoveredItem.GridPosition == _lastBagItemClickGrid &&
                                (nowTap - _lastBagItemClickTime).TotalMilliseconds <= 450)
                            {
                                _lastBagItemClickTime = DateTime.MinValue;
                                TryQuickMoveItemToVault(_hoveredItem);
                                return;
                            }

                            _lastBagItemClickTime = nowTap;
                            _lastBagItemClickGrid = _hoveredItem.GridPosition;
                            _mobilePreviewItem = _hoveredItem;
                            _mobilePreviewEquipSlot = -1;
                            _mobilePressItem = _hoveredItem;
                            _mobilePressEquipSlot = -1;
                            _mobilePressStartPos = mousePos;
                            _mobilePressElapsedSec = 0;
                            _mobileLongPressTriggered = false;
                            return;
                        }

                        // Normal mode - pick up item
                        _lastBagItemClickTime = DateTime.Now;
                        _lastBagItemClickGrid = _hoveredItem.GridPosition;
                        _pickedItemRenderer.PickUpItem(_hoveredItem);
                        _pickedItemOriginalGrid = _hoveredItem.GridPosition;
                        _pickedFromBagSection = _bagSection;
                        _pickedAtMousePos = mousePos;
                        _itemDragMoved = false;
                        RemoveItemFromGrid(_hoveredItem);
                        _items.Remove(_hoveredItem);
                        _hoveredItem = null;
                        _pickedFromEquipSlot = -1;
                    }
                    else if (IsMobileTouch)
                    {
                        ClearMobilePreview();
                    }
                }

                bool rightJustPressed = MuGame.Instance.UiMouseState.RightButton == ButtonState.Pressed &&
                                        MuGame.Instance.PrevUiMouseState.RightButton == ButtonState.Released;

                if (rightJustPressed && _hoveredItem != null && _pickedItemRenderer.Item == null)
                {
                    // Right-click adds the item to the personal shop while its editor is open.
                    if (OwnPlayerShop is { } ownShop)
                    {
                        byte shopSourceSlot = BagGridToServerSlot(_hoveredItem.GridPosition);
                        ownShop.QuickAdd(_hoveredItem, shopSourceSlot);
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    // Right-click moves item directly into Chaos Machine when Chaos Goblin is open (+10~+15).
                    if (ChaosMixControl.Instance?.Visible == true && TryQuickMoveItemToChaosMachine(_hoveredItem))
                    {
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    // Right-click deposits item directly into Vault when Vault is open.
                    if (VaultControl.Instance?.Visible == true && TryQuickMoveItemToVault(_hoveredItem))
                    {
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    // Right-click adds item directly into Trade when Trade is open.
                    if (Client.Main.Controls.UI.Game.Trade.TradeControl.Instance?.Visible == true && TryQuickMoveItemToTrade(_hoveredItem))
                    {
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    // Right-click sells item directly to NPC Shop when Shop is open (not in repair mode).
                    if (NpcShopControl.IsOpen && NpcShopControl.Instance?.IsRepairMode != true)
                    {
                        StartMobileSell(_hoveredItem);
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    if (TryUseEventTicket(_hoveredItem))
                    {
                        Scene?.SetMouseInputConsumed();
                        return;
                    }

                    if (_hoveredItem.Definition?.IsConsumable() == true)
                    {
                        if (_hoveredItem.Definition.IsUpgradeJewel())
                        {
                            return;
                        }

                        if (!TryValidateSkillLearningItem(_hoveredItem, out string learnedMsg))
                        {
                            ShowInventoryNotice(learnedMsg);
                            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                            Scene?.SetMouseInputConsumed();
                            return;
                        }

                        string itemName = _hoveredItem.Definition?.Name?.ToLowerInvariant() ?? string.Empty;
                        if (itemName.Contains("apple"))
                        {
                            SoundController.Instance.PlayBuffer("Sound/pEatApple.wav");
                        }
                        else
                        {
                            SoundController.Instance.PlayBuffer("Sound/pDrink.wav");
                        }

                        bool isSkillBook = _hoveredItem.Definition.IsSkillLearningConsumable();
                        int learnSkillId = isSkillBook ? _hoveredItem.Definition.GetLearnableSkillId(_hoveredItem.Details.Level) : 0;
                        string skillDisplayName = isSkillBook
                            ? Localization.Loc.SkillName(learnSkillId, _hoveredItem.Definition.Name)
                            : (_hoveredItem.Definition.Name ?? "物品");
                        string unmetRequirementNotice = isSkillBook ? BuildUnmetSkillRequirementNotice(_hoveredItem, skillDisplayName) : null;

                        byte itemSlot = BagGridToServerSlot(_hoveredItem.GridPosition);

                        if (_networkManager != null)
                        {
                            var svc = _networkManager.GetCharacterService();
                            _ = Task.Run(async () =>
                            {
                                await svc.SendConsumeItemRequestAsync(itemSlot);
                                await Task.Delay(380);

                                var state = _networkManager.GetCharacterState();
                                MuGame.ScheduleOnMainThread(() =>
                                {
                                    state.RaiseInventoryChanged();
                                    if (!isSkillBook)
                                        return;

                                    bool learnedNow = (learnSkillId > 0 && state.HasSkill((ushort)learnSkillId)) || !state.HasInventoryItem(itemSlot);
                                    if (learnedNow)
                                    {
                                        ShowInventoryNotice($"已成功学习技能：{skillDisplayName}");
                                    }
                                    else
                                    {
                                        ShowInventoryNotice(unmetRequirementNotice ?? $"无法学习【{skillDisplayName}】：职业、等级或属性不满足要求。");
                                    }
                                });
                            });
                        }
                    }
                }
            }
            else if (_hoveredEquipSlot >= 0)
            {
                if (leftJustPressed)
                {
                    if (_pickedItemRenderer.Item != null)
                    {
                        if (TryPlacePickedItemIntoEquipSlot((byte)_hoveredEquipSlot))
                        {
                            return;
                        }
                    }
                    else
                    {
                        if (_equippedItems.TryGetValue((byte)_hoveredEquipSlot, out var eqItem))
                        {
                            // Check if NPC shop is in repair mode
                            var npcShop = NpcShopControl.Instance;
                            if (npcShop != null && npcShop.Visible && npcShop.IsRepairMode)
                            {
                                TryRepairSingleItem(eqItem, (byte)_hoveredEquipSlot, npcRepair: true);
                                return;
                            }

                            // Check if in self repair mode
                            else if (_isRepairMode)
                            {
                                TryRepairSingleItem(eqItem, (byte)_hoveredEquipSlot, npcRepair: false);
                                return;
                            }

                            if (IsMobileTouch)
                            {
                                NpcShopControl.Instance?.ClearMobileSelection();
                                _mobilePreviewItem = eqItem;
                                _mobilePreviewEquipSlot = _hoveredEquipSlot;
                                _mobilePressItem = eqItem;
                                _mobilePressEquipSlot = _hoveredEquipSlot;
                                _mobilePressStartPos = mousePos;
                                _mobilePressElapsedSec = 0;
                                _mobileLongPressTriggered = false;
                                _hoveredItem = eqItem;
                                return;
                            }

                            // Normal mode - pick up equipped item
                            _pickedItemRenderer.PickUpItem(eqItem);
                            _equippedItems.Remove((byte)_hoveredEquipSlot);
                            _pickedFromEquipSlot = _hoveredEquipSlot;
                            _pickedItemOriginalGrid = new Point(-1, -1);
                            _pickedFromBagSection = -1;
                            _pickedAtMousePos = mousePos;
                            _itemDragMoved = false;
                            _hoveredItem = eqItem;
                        }
                    }
                }
            }
        }

        private void UpdateMobileTouchGestures(GameTime gameTime, Point mousePos, bool leftPressed, bool leftJustReleased)
        {
            if (_mobilePressItem == null)
                return;

            if (_pickedItemRenderer.Item != null)
            {
                _mobilePressItem = null;
                _mobileLongPressTriggered = false;
                return;
            }

            if (leftPressed && !_mobileLongPressTriggered)
            {
                _mobilePressElapsedSec += gameTime.ElapsedGameTime.TotalSeconds;
                float moved = Vector2.Distance(mousePos.ToVector2(), _mobilePressStartPos.ToVector2());
                if (_mobilePressElapsedSec >= MobileLongPressSeconds || moved > 14f)
                {
                    var item = _mobilePressItem;
                    int eqSlot = _mobilePressEquipSlot;
                    _mobileLongPressTriggered = true;
                    _mobilePressItem = null;
                    _mobilePreviewItem = null;
                    _mobilePreviewEquipSlot = -1;

                    if (eqSlot >= 0)
                    {
                        if (_equippedItems.TryGetValue((byte)eqSlot, out var curEq) && curEq == item)
                        {
                            _pickedItemRenderer.PickUpItem(item);
                            _equippedItems.Remove((byte)eqSlot);
                            _pickedFromEquipSlot = eqSlot;
                            _pickedItemOriginalGrid = new Point(-1, -1);
                            _pickedFromBagSection = -1;
                            _pickedAtMousePos = mousePos;
                            _itemDragMoved = true;
                            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                        }
                    }
                    else if (_items.Contains(item))
                    {
                        _pickedItemRenderer.PickUpItem(item);
                        _pickedItemOriginalGrid = item.GridPosition;
                        _pickedFromBagSection = _bagSection;
                        _pickedAtMousePos = mousePos;
                        _itemDragMoved = true;
                        RemoveItemFromGrid(item);
                        _items.Remove(item);
                        _hoveredItem = null;
                        _pickedFromEquipSlot = -1;
                        SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    }
                }
            }
            else if (leftJustReleased)
            {
                var tappedItem = _mobilePressItem;
                int eqSlot = _mobilePressEquipSlot;
                _mobilePressItem = null;
                _mobilePressEquipSlot = -1;

                if (!_mobileLongPressTriggered && tappedItem != null)
                {
                    double nowSec = gameTime.TotalGameTime.TotalSeconds;
                    bool sameTarget = (eqSlot >= 0 && _mobileLastTapEquipSlot == eqSlot) ||
                                      (eqSlot < 0 && _mobileLastTapEquipSlot < 0 && _mobileLastTapItem == tappedItem);
                    bool isDoubleTap = sameTarget && (nowSec - _mobileLastTapTimeSec) <= MobileDoubleTapSeconds;
                    _mobileLastTapItem = isDoubleTap ? null : tappedItem;
                    _mobileLastTapEquipSlot = isDoubleTap ? -1 : eqSlot;
                    _mobileLastTapTimeSec = nowSec;

                    if (isDoubleTap)
                    {
                        if (eqSlot >= 0)
                        {
                            TryUnequipToBag((byte)eqSlot);
                        }
                        else if (_items.Contains(tappedItem))
                        {
                            var npcShop = NpcShopControl.Instance;
                            if (npcShop != null && npcShop.Visible && !npcShop.IsRepairMode)
                            {
                                StartMobileSell(tappedItem);
                            }
                            else if (IsDropRewardBox(tappedItem))
                            {
                                TryMobileDropRewardBox(tappedItem);
                            }
                            else if (!TryMobileUseOrLearnItem(tappedItem))
                            {
                                TryMobileEquipOrSwapItem(tappedItem);
                            }
                        }
                    }
                }
                _mobileLongPressTriggered = false;
            }
        }

        private void ShowInventoryNotice(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            if (Scene is Client.Main.Scenes.GameScene gameScene)
            {
                // Use GoldenCenter so NotificationManager displays an on-screen banner above InventoryControl
                // (BlueNormal is chat-only in GameSceneNotificationController and invisible while looking at inventory).
                gameScene.ShowNotificationMessage(
                    MUnique.OpenMU.Network.Packets.ServerToClient.ServerMessage.MessageType.GoldenCenter,
                    message);
                gameScene.ChatLog?.AddMessage("System", message, MessageType.System);
            }
            else
            {
                RequestDialog.ShowInfo(message);
            }
        }

        private bool IsSkillBookAlreadyLearned(InventoryItem item, out string skillName)
        {
            skillName = null;
            if (item?.Definition?.IsSkillLearningConsumable() != true)
                return false;

            int skillId = item.Definition.GetLearnableSkillId(item.Details.Level);
            if (skillId <= 0)
                return false;

            var state = _networkManager?.GetCharacterState();
            if (state == null || !state.HasSkill((ushort)skillId))
                return false;

            skillName = Localization.Loc.SkillName(skillId, item.Definition.Name);
            return true;
        }

        private bool TryValidateSkillLearningItem(InventoryItem item, out string blockMessage)
        {
            blockMessage = null;
            if (IsSkillBookAlreadyLearned(item, out string skillName))
            {
                blockMessage = $"已学习过该技能：{skillName}";
                return false;
            }
            return true;
        }

        private static bool IsOpenMuBowItem(ItemDefinition def) =>
            def != null && def.Group == 4 &&
            ((def.Id >= 0 && def.Id <= 6) || def.Id == 17 || (def.Id >= 20 && def.Id <= 24));

        private static int ResolveServerEquipSlot(ItemDefinition def)
        {
            if (def == null)
                return -1;
            // OpenMU maps Bows (Group 4, 0..6/17/20..24) to RightHand (1) and Arrows (4,15) to LeftHand (0),
            // whereas item.bmd reports Bow=0 and Arrows=1. Crossbows (0) and Bolts (1) already match.
            if (IsOpenMuBowItem(def))
                return 1;
            if (def.Group == 4 && def.Id == 15)
                return 0;
            return def.EquipSlot;
        }

        private static bool IsValidEquipSlotForItem(ItemDefinition def, byte equipSlot)
        {
            if (def == null || !def.IsEquippable())
                return false;
            int resolvedSlot = ResolveServerEquipSlot(def);
            if (resolvedSlot == equipSlot)
                return true;
            if (resolvedSlot == 10 && equipSlot == 11)
                return true;
            // Allow equipping one-handed weapons in off-hand slot 1 (dual-wield classes validated by server).
            if (resolvedSlot == 0 && equipSlot == 1 && !def.TwoHanded && def.Group >= 0 && def.Group <= 5)
                return true;
            return false;
        }

        private static bool IsItemEquippable(InventoryItem item)
        {
            var def = item?.Definition;
            if (def == null || !def.IsEquippable())
                return false;
            // (13, 20) Level 0 is Wizard's Ring, Level 3 is War Banner Ring (both equippable);
            // Level 1/2 are Ring of Warrior (drop-to-open reward boxes).
            if (def.Group == 13 && def.Id == 20 && (item.Details.Level == 1 || item.Details.Level == 2))
                return false;
            return true;
        }

        private static bool IsDropRewardBox(InventoryItem item)
        {
            var def = item?.Definition;
            if (def == null)
                return false;
            if (def.Group == 12 && def.Id >= 32 && def.Id <= 34)
                return true;
            if (def.Group == 13 && def.Id == 20)
                return item.Details.Level == 1 || item.Details.Level == 2;
            if (def.Group == 14)
            {
                return def.Id == 11
                    || def.Id == 28
                    || (def.Id >= 32 && def.Id <= 34)
                    || def.Id == 45
                    || def.Id == 51
                    || def.Id == 52
                    || def.Id == 63
                    || def.Id == 84
                    || def.Id == 99
                    || (def.Id >= 123 && def.Id <= 125);
            }
            return false;
        }

        private bool TryResolveTargetEquipSlot(InventoryItem item, out byte targetSlot)
        {
            targetSlot = 0;
            var def = item?.Definition;
            if (!IsItemEquippable(item))
                return false;

            int resolvedSlot = ResolveServerEquipSlot(def);
            if (resolvedSlot == 10)
            {
                // Rings: prefer an empty ring slot (10 or 11), otherwise swap slot 10.
                if (!_equippedItems.ContainsKey(10))
                    targetSlot = 10;
                else if (!_equippedItems.ContainsKey(11))
                    targetSlot = 11;
                else
                    targetSlot = 10;
                return true;
            }

            if (resolvedSlot == 0 && !def.TwoHanded && def.Group >= 0 && def.Group <= 5)
            {
                var cls = _networkManager?.GetCharacterState()?.Class;
                bool canDualWield = cls is CharacterClassNumber.DarkKnight
                    or CharacterClassNumber.BladeKnight
                    or CharacterClassNumber.BladeMaster
                    or CharacterClassNumber.MagicGladiator
                    or CharacterClassNumber.DuelMaster
                    or CharacterClassNumber.RageFighter
                    or CharacterClassNumber.FistMaster;
                if (canDualWield &&
                    _equippedItems.TryGetValue(0, out var mainHand) &&
                    mainHand?.Definition?.TwoHanded != true &&
                    !_equippedItems.ContainsKey(1) &&
                    IsEquipSlotEnabledForCurrentClass(1))
                {
                    targetSlot = 1;
                    return true;
                }
            }

            targetSlot = (byte)resolvedSlot;
            if (!IsEquipSlotEnabledForCurrentClass(targetSlot))
                return false;
            return true;
        }

        private List<byte> CollectConflictingEquipSlots(ItemDefinition def, byte targetSlot)
        {
            var conflicts = new List<byte>(2);
            if (_equippedItems.ContainsKey(targetSlot))
                conflicts.Add(targetSlot);

            if (def != null)
            {
                if (targetSlot == 0 && def.TwoHanded && _equippedItems.ContainsKey(1) && !conflicts.Contains(1))
                    conflicts.Add(1);
                if (targetSlot == 1 && _equippedItems.TryGetValue(0, out var mainHand) &&
                    mainHand?.Definition?.TwoHanded == true && !conflicts.Contains(0))
                    conflicts.Add(0);
            }
            return conflicts;
        }

        private bool TryMobileEquipOrSwapItem(InventoryItem item)
        {
            if (_isSwappingEquip || _isSortingInventory || _networkManager == null || item == null || !_items.Contains(item))
                return false;
            var state = _networkManager.GetCharacterState();
            if (state == null || state.IsPlayerShopOpen || state.IsAnyInventoryMoveInFlight)
                return false;
            if (!TryResolveTargetEquipSlot(item, out byte targetSlot))
                return false;

            byte fromBagSlot = BagGridToServerSlot(item.GridPosition);
            Point bagOrigin = item.GridPosition;
            ClearMobilePreview();

            var conflicts = CollectConflictingEquipSlots(item.Definition, targetSlot);
            if (conflicts.Count == 0)
            {
                // Direct 1-step equip into empty slot — locked & ACK-awaited to prevent rapid double-tap ghost clones.
                _isSwappingEquip = true;
                RemoveItemFromGrid(item);
                _items.Remove(item);
                _equippedItems[targetSlot] = item;
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

                var svc = _networkManager.GetCharacterService();
                var version = _networkManager.TargetVersion;
                var raw = item.RawData ?? Array.Empty<byte>();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var ackTask = state.BeginPendingInventoryMove(fromBagSlot, targetSlot);
                        await svc.SendItemMoveRequestAsync(fromBagSlot, targetSlot, version, raw).ConfigureAwait(false);
                        // Wait for server 0x24 ACK without clearing the FIFO queue on timeout so late replies
                        // still remove fromBagSlot cleanly and never create a phantom duplicate.
                        await Task.WhenAny(ackTask, Task.Delay(2500)).ConfigureAwait(false);
                    }
                    finally
                    {
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            _isSwappingEquip = false;
                            _networkManager?.GetCharacterState()?.RaiseInventoryChanged();
                        });
                    }
                });
                return true;
            }

            return StartEquipmentSwap(item, fromBagSlot, bagOrigin, targetSlot, conflicts, restoreOnFailure: false);
        }

        private bool TryUnequipToBag(byte equipSlot)
        {
            if (_isSwappingEquip || _isSortingInventory || _networkManager == null)
                return false;
            if (!_equippedItems.TryGetValue(equipSlot, out var eqItem) || eqItem?.Definition == null)
                return false;

            var state = _networkManager.GetCharacterState();
            if (state == null || state.IsPlayerShopOpen || state.IsAnyInventoryMoveInFlight)
                return false;

            int itemW = Math.Max(1, eqItem.Definition.Width);
            int itemH = Math.Max(1, eqItem.Definition.Height);
            var candidates = CollectFreeBagSlotCandidatesAcrossSections(itemW, itemH, maxCandidates: 6);
            if (candidates.Count == 0)
            {
                ShowInventoryNotice("背包空间不足，无法卸下该装备。");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return false;
            }

            ClearMobilePreview();
            _isSwappingEquip = true;

            var firstDest = candidates[0];
            _equippedItems.Remove(equipSlot);
            if (firstDest.Section == _bagSection)
            {
                eqItem.GridPosition = firstDest.Grid;
                AddItem(eqItem);
            }
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

            var svc = _networkManager.GetCharacterService();
            var version = _networkManager.TargetVersion;
            var fallbackRaw = eqItem.RawData ?? Array.Empty<byte>();

            _ = Task.Run(async () =>
            {
                bool succeeded = false;
                bool timedOut = false;
                try
                {
                    foreach (var dest in candidates)
                    {
                        if (_networkManager == null || !_networkManager.IsConnected)
                            break;

                        var items = state.GetInventoryItems();
                        if (!items.TryGetValue(equipSlot, out var raw) || raw == null || raw.Length == 0)
                        {
                            // Already unequipped on server
                            succeeded = true;
                            break;
                        }

                        byte toBagSlot = dest.ServerSlot;
                        var ackTask = state.BeginPendingInventoryMove(equipSlot, toBagSlot);
                        await svc.SendItemMoveRequestAsync(equipSlot, toBagSlot, version, raw ?? fallbackRaw).ConfigureAwait(false);
                        var completed = await Task.WhenAny(ackTask, Task.Delay(2500)).ConfigureAwait(false);
                        if (completed != ackTask)
                        {
                            // Do NOT clear the FIFO pending entry or send a second move on timeout:
                            // the server may have already executed this move and the ACK is just delayed.
                            timedOut = true;
                            break;
                        }

                        if (ackTask.Result)
                        {
                            succeeded = true;
                            break;
                        }
                        // Explicit server rejection (ItemMoveRequestFailed): try next distinct free slot.
                    }
                }
                finally
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        _isSwappingEquip = false;
                        _networkManager?.GetCharacterState()?.RaiseInventoryChanged();
                        if (!succeeded && !timedOut)
                        {
                            ShowInventoryNotice("无法卸下该装备，请先整理背包空出足够位置后重试。");
                        }
                    });
                }
            });
            return true;
        }

        private List<(int Section, Point Grid, byte ServerSlot)> CollectFreeBagSlotCandidatesAcrossSections(int width, int height, int maxCandidates)
        {
            var result = new List<(int Section, Point Grid, byte ServerSlot)>(maxCandidates);
            int unlockedExt = GetUnlockedBagExtensionCount();
            var sectionOrder = new List<int>(3) { _bagSection };
            for (int s = 0; s <= unlockedExt; s++)
            {
                if (!sectionOrder.Contains(s))
                    sectionOrder.Add(s);
            }

            foreach (int section in sectionOrder)
            {
                if (result.Count >= maxCandidates)
                    break;
                int sectionRows = GetRowsForSection(section);
                if (height > sectionRows || width > Columns)
                    continue;
                int offset = GetSlotOffsetForSection(section);
                var baseOcc = BuildOccupancyGridCopyForSection(section, null, 0xFF, 0, 0);
                var distinctOcc = (bool[,])baseOcc.Clone();
                while (result.Count < maxCandidates && TryReserveFreeGrid(distinctOcc, sectionRows, width, height, out Point pt))
                {
                    result.Add((section, pt, (byte)(offset + (pt.Y * Columns) + pt.X)));
                }

                if (result.Count < maxCandidates)
                {
                    for (int y = 0; y <= sectionRows - height && result.Count < maxCandidates; y++)
                    {
                        for (int x = 0; x <= Columns - width && result.Count < maxCandidates; x++)
                        {
                            byte slot = (byte)(offset + (y * Columns) + x);
                            if (result.Any(r => r.ServerSlot == slot))
                                continue;

                            bool free = true;
                            for (int dy = 0; dy < height && free; dy++)
                                for (int dx = 0; dx < width && free; dx++)
                                    if (baseOcc[x + dx, y + dy])
                                        free = false;

                            if (free)
                                result.Add((section, new Point(x, y), slot));
                        }
                    }
                }
            }

            return result;
        }

        private bool[,] BuildOccupancyGridCopyForSection(int section, InventoryItem ignoreClientItem, byte serverOccupiedSlot, int serverOccupiedW, int serverOccupiedH)
        {
            int sectionRows = GetRowsForSection(section);
            int sectionOffset = GetSlotOffsetForSection(section);
            int sectionEnd = sectionOffset + (Columns * sectionRows);
            var occ = new bool[Columns, sectionRows];

            if (section == _bagSection)
            {
                for (int y = 0; y < sectionRows; y++)
                {
                    for (int x = 0; x < Columns; x++)
                    {
                        var cell = _itemGrid[x, y];
                        if (cell != null && !ReferenceEquals(cell, ignoreClientItem))
                            occ[x, y] = true;
                    }
                }
            }

            // Also fold in authoritative CharacterState inventory items so client occupancy never drifts
            // from the server's storage grid.
            var stateItems = _networkManager?.GetCharacterState()?.GetInventoryItems();
            if (stateItems != null)
            {
                byte ignoreSlot = ignoreClientItem != null && section == _bagSection && ignoreClientItem.GridPosition.X >= 0 && ignoreClientItem.GridPosition.Y >= 0
                    ? (byte)(sectionOffset + (ignoreClientItem.GridPosition.Y * Columns) + ignoreClientItem.GridPosition.X)
                    : (byte)0xFF;

                foreach (var kv in stateItems)
                {
                    if (kv.Key < sectionOffset || kv.Key >= sectionEnd || kv.Key == ignoreSlot)
                        continue;

                    int adj = kv.Key - sectionOffset;
                    int ox = adj % Columns;
                    int oy = adj / Columns;
                    if (ox < 0 || ox >= Columns || oy < 0 || oy >= sectionRows)
                        continue;

                    var def = ItemDatabase.GetItemDefinition(kv.Value);
                    int w = Math.Max(1, def?.Width ?? 1);
                    int h = Math.Max(1, def?.Height ?? 1);
                    for (int dy = 0; dy < h; dy++)
                    {
                        for (int dx = 0; dx < w; dx++)
                        {
                            int cx = ox + dx;
                            int cy = oy + dy;
                            if (cx >= 0 && cx < Columns && cy >= 0 && cy < sectionRows)
                                occ[cx, cy] = true;
                        }
                    }
                }
            }

            if (serverOccupiedSlot != 0xFF && serverOccupiedSlot >= sectionOffset && serverOccupiedSlot < sectionEnd && serverOccupiedW > 0 && serverOccupiedH > 0)
            {
                int rel = serverOccupiedSlot - sectionOffset;
                int sx = rel % Columns;
                int sy = rel / Columns;
                for (int dy = 0; dy < serverOccupiedH; dy++)
                {
                    for (int dx = 0; dx < serverOccupiedW; dx++)
                    {
                        int cx = sx + dx;
                        int cy = sy + dy;
                        if (cx >= 0 && cx < Columns && cy >= 0 && cy < sectionRows)
                            occ[cx, cy] = true;
                    }
                }
            }
            return occ;
        }

        private static bool TryReserveFreeGrid(bool[,] occ, int maxRows, int width, int height, out Point dest)
        {
            for (int y = 0; y <= maxRows - height; y++)
            {
                for (int x = 0; x <= Columns - width; x++)
                {
                    bool free = true;
                    for (int dy = 0; dy < height && free; dy++)
                        for (int dx = 0; dx < width && free; dx++)
                            if (occ[x + dx, y + dy])
                                free = false;

                    if (free)
                    {
                        for (int dy = 0; dy < height; dy++)
                            for (int dx = 0; dx < width; dx++)
                                occ[x + dx, y + dy] = true;
                        dest = new Point(x, y);
                        return true;
                    }
                }
            }
            dest = new Point(-1, -1);
            return false;
        }

        private bool TryReserveFreeBagSlotAcrossSections(
            Dictionary<int, bool[,]> sectionOccCache,
            byte serverOccupiedSlot,
            int serverOccupiedW,
            int serverOccupiedH,
            int width,
            int height,
            out byte destBagSlot)
        {
            int unlockedExt = GetUnlockedBagExtensionCount();
            var order = new List<int>(3) { _bagSection };
            for (int s = 0; s <= unlockedExt; s++)
            {
                if (!order.Contains(s))
                    order.Add(s);
            }

            foreach (int section in order)
            {
                int sectionRows = GetRowsForSection(section);
                if (height > sectionRows || width > Columns)
                    continue;
                if (!sectionOccCache.TryGetValue(section, out var occ))
                {
                    occ = BuildOccupancyGridCopyForSection(section, null, serverOccupiedSlot, serverOccupiedW, serverOccupiedH);
                    sectionOccCache[section] = occ;
                }
                if (TryReserveFreeGrid(occ, sectionRows, width, height, out Point destGrid))
                {
                    destBagSlot = (byte)(GetSlotOffsetForSection(section) + (destGrid.Y * Columns) + destGrid.X);
                    return true;
                }
            }

            destBagSlot = 0;
            return false;
        }

        private bool StartEquipmentSwap(
            InventoryItem newItem,
            byte fromBagSlot,
            Point bagOrigin,
            byte targetEquipSlot,
            List<byte> slotsToUnequip,
            bool restoreOnFailure)
        {
            if (_isSwappingEquip || _isSortingInventory || _networkManager == null)
            {
                if (restoreOnFailure)
                    RestorePickedItemToOriginalLocation();
                return false;
            }

            var state = _networkManager.GetCharacterState();
            if (state == null || state.IsPlayerShopOpen)
            {
                if (restoreOnFailure)
                    RestorePickedItemToOriginalLocation();
                return false;
            }

            int newW = Math.Max(1, newItem.Definition?.Width ?? 1);
            int newH = Math.Max(1, newItem.Definition?.Height ?? 1);
            // Keep newItem's server footprint marked occupied while planning where old gear lands in step 1.
            var occCache = new Dictionary<int, bool[,]>(3);
            var unequipPlan = new List<(byte EquipSlot, byte DestBagSlot)>(slotsToUnequip.Count);

            foreach (byte eqSlot in slotsToUnequip)
            {
                if (!_equippedItems.TryGetValue(eqSlot, out var oldItem) || oldItem?.Definition == null)
                    continue;
                int oldW = Math.Max(1, oldItem.Definition.Width);
                int oldH = Math.Max(1, oldItem.Definition.Height);
                if (!TryReserveFreeBagSlotAcrossSections(occCache, fromBagSlot, newW, newH, oldW, oldH, out byte destBagSlot))
                {
                    if (restoreOnFailure)
                        RestorePickedItemToOriginalLocation();
                    ShowInventoryNotice("背包空位不足，无法直接替换装备，请先留出空位。");
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    return false;
                }
                unequipPlan.Add((eqSlot, destBagSlot));
            }

            if (restoreOnFailure)
                ReleasePickedItem();

            _isSwappingEquip = true;
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

            var svc = _networkManager.GetCharacterService();
            var version = _networkManager.TargetVersion;

            _ = Task.Run(async () =>
            {
                var unequippedOk = new List<(byte EquipSlot, byte DestBagSlot)>(unequipPlan.Count);
                bool equipFailed = false;
                try
                {
                    // Step 1: Move old equipped item(s) to free bag slot(s) and wait strictly for server 0x24 ACK.
                    foreach (var step in unequipPlan)
                    {
                        if (_networkManager == null || !_networkManager.IsConnected)
                            return;
                        var items = state.GetInventoryItems();
                        if (!items.TryGetValue(step.EquipSlot, out var oldRaw) || oldRaw == null || oldRaw.Length == 0)
                            return;

                        var ackTask = state.BeginPendingInventoryMove(step.EquipSlot, step.DestBagSlot);
                        await svc.SendItemMoveRequestAsync(step.EquipSlot, step.DestBagSlot, version, oldRaw).ConfigureAwait(false);
                        var completed = await Task.WhenAny(ackTask, Task.Delay(2500)).ConfigureAwait(false);
                        if (completed != ackTask || !ackTask.Result)
                        {
                            // Never clear the FIFO pending move on timeout so a delayed server ACK still removes
                            // the source slot cleanly instead of leaving a client-side ghost duplicate.
                            return;
                        }
                        unequippedOk.Add(step);
                    }

                    // Step 2: Equip new item from bag into the now-empty equipment slot.
                    bool step2TimedOut = false;
                    if (_networkManager != null && _networkManager.IsConnected)
                    {
                        var items = state.GetInventoryItems();
                        if (items.TryGetValue(fromBagSlot, out var newRaw) && newRaw != null && newRaw.Length > 0)
                        {
                            var ackTask = state.BeginPendingInventoryMove(fromBagSlot, targetEquipSlot);
                            await svc.SendItemMoveRequestAsync(fromBagSlot, targetEquipSlot, version, newRaw).ConfigureAwait(false);
                            var completed = await Task.WhenAny(ackTask, Task.Delay(2500)).ConfigureAwait(false);
                            if (completed != ackTask)
                            {
                                // Do NOT clear FIFO or rollback on timeout — the server may have already equipped it.
                                step2TimedOut = true;
                            }
                            else if (!ackTask.Result)
                            {
                                equipFailed = true;
                            }
                        }
                        else
                        {
                            equipFailed = true;
                        }
                    }

                    // Auto-rollback ONLY on explicit server rejection (stat/class/level mismatch), never on timeout.
                    if (equipFailed && !step2TimedOut && _networkManager != null && _networkManager.IsConnected)
                    {
                        for (int i = unequippedOk.Count - 1; i >= 0; i--)
                        {
                            var step = unequippedOk[i];
                            var items = state.GetInventoryItems();
                            if (!items.TryGetValue(step.DestBagSlot, out var rollbackRaw) || rollbackRaw == null || rollbackRaw.Length == 0)
                                continue;
                            var rbAck = state.BeginPendingInventoryMove(step.DestBagSlot, step.EquipSlot);
                            await svc.SendItemMoveRequestAsync(step.DestBagSlot, step.EquipSlot, version, rollbackRaw).ConfigureAwait(false);
                            await Task.WhenAny(rbAck, Task.Delay(2500)).ConfigureAwait(false);
                        }
                    }
                }
                catch
                {
                    // Leave any already-sent moves in the FIFO queue so late server replies remain matched.
                }
                finally
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        _isSwappingEquip = false;
                        _networkManager?.GetCharacterState()?.RaiseInventoryChanged();
                        if (equipFailed)
                            ShowInventoryNotice("无法穿戴该装备：职业、等级或属性不满足要求。");
                    });
                }
            });

            return true;
        }

        private static bool IsChaosCastleEntryTicket(InventoryItem item) =>
            item?.Definition is { Group: 13, Id: 29 or 121 };

        private static bool CanMobileConsumeItem(InventoryItem item)
        {
            if (item?.Definition == null)
                return false;
            if (item.Definition.IsUpgradeJewel())
                return false;
            if (item.Definition.IsConsumable())
                return true;
            // Event entry / opening-state tickets & Offline Hang Scroll (14/210):
            // 13:29 Armor of Guardsman (Chaos Castle), 13:121 Chaos Castle Free Ticket,
            // 13:46/47/61 DS/BC/IT Free Tickets, 13:18/51 & 14:19 event tickets.
            int g = item.Definition.Group;
            int id = item.Definition.Id;
            return (g == 13 && (id == 18 || id == 29 || id == 46 || id == 47 || id == 51 || id == 61 || id == 121))
                || (g == 14 && (id == 19 || id == 210));
        }

        private bool TryValidateDropRewardBoxRequirement(InventoryItem item)
        {
            var state = _networkManager?.GetCharacterState();
            if (item?.Definition?.Group == 13 && item.Definition?.Id == 20)
            {
                int reqLevel = item.Details.Level == 1 ? 40 : (item.Details.Level == 2 ? 80 : 0);
                if (reqLevel > 0 && state != null && state.Level < reqLevel)
                {
                    ShowInventoryNotice($"需要角色达到 {reqLevel} 级才能扔出开启勇者指环。");
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    return false;
                }
            }
            return true;
        }

        private bool TryMobileDropRewardBox(InventoryItem item)
        {
            if (item == null || !_items.Contains(item) || !IsDropRewardBox(item) || _networkManager == null || !_networkManager.IsConnected)
                return false;

            if (!TryValidateDropRewardBoxRequirement(item))
                return true;

            return SendDropItemAtPlayerTile(item, "当前位置无法扔出或未满足开启条件。");
        }

        private static bool IsPassiveInventoryCharm(InventoryItem item) =>
            item?.Definition is { Group: 13, Id: 104 or 105 or 128 or 129 or 130 or 132 or 134 };

        private static bool IsValuableProtectedItem(InventoryItem item) =>
            item?.Definition != null &&
            (item.Details.IsExcellent ||
             item.Details.IsAncient ||
             item.Details.Level >= 7 ||
             item.Definition.IsJewel() ||
             IsPassiveInventoryCharm(item) ||
             BmdPreviewRenderer.IsWingOrCape(item.Definition));

        private static bool RequiresDropConfirmation(InventoryItem item) =>
            !IsDropRewardBox(item) && IsValuableProtectedItem(item);

        private static bool RequiresSellConfirmation(InventoryItem item) =>
            IsValuableProtectedItem(item);

        private bool HasOpenModalDialog()
        {
            if (Scene?.Controls == null)
                return false;
            var controls = Scene.Controls.GetSnapshot();
            for (int i = 0; i < controls.Count; i++)
            {
                if (controls[i] is { Visible: true } c && (c is RequestDialog || c is MessageWindow))
                    return true;
            }
            return false;
        }

        private bool TryMobileDropBagItem(InventoryItem item)
        {
            if (item == null || !_items.Contains(item) || _networkManager == null || !_networkManager.IsConnected)
                return false;

            if (IsDropRewardBox(item))
                return TryMobileDropRewardBox(item);

            if (RequiresDropConfirmation(item))
            {
                string displayName = BuildItemDisplayName(item);
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                RequestDialog.Show(
                    $"确定将【{displayName}】丢弃到地面？\n\n警告：该物品属于贵重物品！",
                    onAccept: () =>
                    {
                        if (_items.Contains(item))
                            SendDropItemAtPlayerTile(item, "当前位置无法丢弃该物品。");
                    },
                    acceptText: "确认丢弃",
                    rejectText: "取消");
                return true;
            }

            return SendDropItemAtPlayerTile(item, "当前位置无法丢弃该物品。");
        }

        private bool SendDropItemAtPlayerTile(InventoryItem item, string failNotice)
        {
            if (Scene?.World is not Controls.WalkableWorldControl world || world.Walker == null)
            {
                ShowInventoryNotice("当前场景无法扔出物品。");
                return true;
            }

            byte tileX = (byte)Math.Clamp((int)world.Walker.Location.X, 0, Constants.TERRAIN_SIZE - 1);
            byte tileY = (byte)Math.Clamp((int)world.Walker.Location.Y, 0, Constants.TERRAIN_SIZE - 1);
            return SendDropBagItemAtTile(item, tileX, tileY, failNotice);
        }

        private bool SendDropBagItemAtTile(InventoryItem item, byte tileX, byte tileY, string failNotice)
        {
            if (item == null || !_items.Contains(item) || _networkManager == null || !_networkManager.IsConnected)
                return false;

            var state = _networkManager.GetCharacterState();
            byte slotIndex = BagGridToServerSlot(item.GridPosition);

            ClearMobilePreview();
            RemoveItemFromGrid(item);
            _items.Remove(item);
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

            var svc = _networkManager.GetCharacterService();
            _ = Task.Run(async () =>
            {
                await svc.SendDropItemRequestAsync(tileX, tileY, slotIndex).ConfigureAwait(false);
                await Task.Delay(800).ConfigureAwait(false);
                if (state != null && state.HasInventoryItem(slotIndex))
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        state.RaiseInventoryChanged();
                        ShowInventoryNotice(failNotice);
                    });
                }
            });
            return true;
        }

        private void SendDropEquipItemAtTile(byte equipSlot, InventoryItem item, byte tileX, byte tileY, string failNotice)
        {
            if (item == null || _networkManager == null || !_networkManager.IsConnected)
                return;
            if (!_equippedItems.TryGetValue(equipSlot, out var current) || !ReferenceEquals(current, item))
                return;

            var state = _networkManager.GetCharacterState();
            ClearMobilePreview();
            _equippedItems.Remove(equipSlot);
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

            var svc = _networkManager.GetCharacterService();
            _ = Task.Run(async () =>
            {
                await svc.SendDropItemRequestAsync(tileX, tileY, equipSlot).ConfigureAwait(false);
                await Task.Delay(800).ConfigureAwait(false);
                if (state != null && state.HasInventoryItem(equipSlot))
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        state.RaiseInventoryChanged();
                        ShowInventoryNotice(failNotice);
                    });
                }
            });
        }

        private bool TryMobileUseOrLearnItem(InventoryItem item)
        {
            if (item == null || !_items.Contains(item))
                return false;

            if (TryUseEventTicket(item))
            {
                ClearMobilePreview();
                return true;
            }

            if (item.Definition?.IsConsumable() == true && !item.Definition.IsUpgradeJewel())
            {
                if (!TryValidateSkillLearningItem(item, out string learnedMsg))
                {
                    ShowInventoryNotice(learnedMsg);
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    ClearMobilePreview();
                    return true;
                }

                bool isSkillBook = item.Definition.IsSkillLearningConsumable();
                int learnSkillId = isSkillBook ? item.Definition.GetLearnableSkillId(item.Details.Level) : 0;
                string skillDisplayName = isSkillBook
                    ? Localization.Loc.SkillName(learnSkillId, item.Definition.Name)
                    : (item.Definition.Name ?? "物品");
                string unmetRequirementNotice = isSkillBook ? BuildUnmetSkillRequirementNotice(item, skillDisplayName) : null;

                string itemName = item.Definition?.Name?.ToLowerInvariant() ?? string.Empty;
                SoundController.Instance.PlayBuffer(itemName.Contains("apple") ? "Sound/pEatApple.wav" : "Sound/pDrink.wav");
                byte itemSlot = BagGridToServerSlot(item.GridPosition);
                ClearMobilePreview();
                if (_networkManager != null)
                {
                    var svc = _networkManager.GetCharacterService();
                    _ = Task.Run(async () =>
                    {
                        await svc.SendConsumeItemRequestAsync(itemSlot);
                        await Task.Delay(380);
                        var state = _networkManager.GetCharacterState();
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            state.RaiseInventoryChanged();
                            if (!isSkillBook)
                                return;

                            bool learnedNow = (learnSkillId > 0 && state.HasSkill((ushort)learnSkillId)) || !state.HasInventoryItem(itemSlot);
                            if (learnedNow)
                            {
                                ShowInventoryNotice($"已成功学习技能：{skillDisplayName}");
                            }
                            else
                            {
                                ShowInventoryNotice(unmetRequirementNotice ?? $"无法学习【{skillDisplayName}】：职业、等级或属性不满足要求。");
                            }
                        });
                    });
                }
                return true;
            }

            return false;
        }

        private string BuildUnmetSkillRequirementNotice(InventoryItem item, string skillDisplayName)
        {
            try
            {
                var lines = ItemUiHelper.BuildTooltipLines(item, new Core.Utilities.ItemTooltip.ItemTooltipContext
                {
                    Type = Core.Utilities.ItemTooltip.ItemTooltipType.Inventory,
                    NpcShopOpen = false,
                    IsEquipped = false,
                });
                var redParts = new List<string>();
                foreach (var (text, color) in lines)
                {
                    if (string.IsNullOrWhiteSpace(text))
                        continue;
                    if (color.R >= 210 && color.G <= 115 && color.B <= 115)
                        redParts.Add(text.Trim());
                }
                if (redParts.Count > 0)
                    return $"无法学习【{skillDisplayName}】：{string.Join("，", redParts)}";
            }
            catch
            {
                // Ignore tooltip formatting edge cases and use generic message.
            }
            return $"无法学习【{skillDisplayName}】：职业、等级或属性不满足要求。";
        }

        private void StartMobileSell(InventoryItem item)
        {
            if (item == null || !_items.Contains(item))
                return;

            Point origGrid = item.GridPosition;
            byte slotIndex = BagGridToServerSlot(origGrid);
            ClearMobilePreview();
            ShowSellConfirmation(item, slotIndex, origGrid, -1);
        }

        private void ComputeMobileActionBarRects(out bool showUse, out string useLabel, out bool showSecondary, out string secondaryLabel)
        {
            showUse = false;
            useLabel = "使用";
            showSecondary = false;
            secondaryLabel = "出售";
            _mobileActionBarRect = Rectangle.Empty;
            _mobileUseBtnRect = Rectangle.Empty;
            _mobileSellBtnRect = Rectangle.Empty;
            _mobileCloseBtnRect = Rectangle.Empty;

            if (!IsMobileTouch && !IsAnyRepairModeActive)
                return;

            // Dedicated Repair Mode bar (works on both Mobile and PC when self-repair or NPC repair mode is active)
            if (IsAnyRepairModeActive && _pickedItemRenderer.Item == null)
            {
                const int rBarH = 44;
                const int rPad = 5;
                const int rGap = 6;
                const int rInsetX = 6;
                int rBarW = Math.Max(200, DisplayRectangle.Width - rInsetX * 2);
                int rBarX = Math.Clamp(DisplayRectangle.X + rInsetX, 8, Math.Max(8, UiScaler.VirtualSize.X - rBarW - 8));
                int rBarY = Math.Clamp(DisplayRectangle.Bottom - rBarH - 4, 8, Math.Max(8, UiScaler.VirtualSize.Y - rBarH - 8));

                _mobileActionBarRect = new Rectangle(rBarX, rBarY, rBarW, rBarH);
                int exitW = 84;
                int repairAllW = Math.Max(100, rBarW - rPad * 2 - rGap - exitW);
                int rBtnY = rBarY + 4;
                int rBtnH = rBarH - 8;

                bool npcDiscount = IsNpcRepairModeActive;
                int damagedCount = CountDamagedRepairableItems(npcDiscount);
                showUse = true;
                useLabel = damagedCount > 0 ? $"一键全修({damagedCount})" : "全部已满";
                showSecondary = false;
                _mobileUseBtnRect = new Rectangle(rBarX + rPad, rBtnY, repairAllW, rBtnH);
                _mobileCloseBtnRect = new Rectangle(rBarX + rBarW - rPad - exitW, rBtnY, exitW, rBtnH);
                return;
            }

            if (!IsMobileTouch)
                return;

            if (_mobileJewelTapMode && _pickedItemRenderer.Item != null)
            {
                const int tBarH = 38;
                const int tPad = 6;
                const int tInsetX = 8;
                int tBarW = Math.Max(200, DisplayRectangle.Width - tInsetX * 2);
                int tBarX = Math.Clamp(DisplayRectangle.X + tInsetX, 8, Math.Max(8, UiScaler.VirtualSize.X - tBarW - 8));
                int tBarY = Math.Clamp(DisplayRectangle.Bottom - tBarH - 6, 8, Math.Max(8, UiScaler.VirtualSize.Y - tBarH - 8));
                _mobileActionBarRect = new Rectangle(tBarX, tBarY, tBarW, tBarH);
                int cancelW = 64;
                _mobileCloseBtnRect = new Rectangle(tBarX + tBarW - tPad - cancelW, tBarY + 5, cancelW, tBarH - 10);
                return;
            }

            if (_pickedItemRenderer.Item != null || _mobilePreviewItem == null)
                return;

            if (_mobilePreviewEquipSlot >= 0)
            {
                if (!_equippedItems.TryGetValue((byte)_mobilePreviewEquipSlot, out var eq) || eq != _mobilePreviewItem)
                    return;
                showUse = true;
                useLabel = "卸下";
                bool canQuickRepair = CanPlayerRepairNow() &&
                    IsItemDamagedAndRepairable(eq, (byte)_mobilePreviewEquipSlot, IsNpcRepairShopOpen, out _);
                showSecondary = canQuickRepair;
                secondaryLabel = "修理";
            }
            else
            {
                if (!_items.Contains(_mobilePreviewItem))
                    return;

                if (ChaosMixControl.Instance?.Visible == true)
                {
                    showUse = true;
                    useLabel = "放入合成";
                }
                else if (VaultControl.Instance?.Visible == true)
                {
                    showUse = true;
                    useLabel = "存入";
                }
                else if (Client.Main.Controls.UI.Game.Trade.TradeControl.Instance?.Visible == true)
                {
                    showUse = true;
                    useLabel = "放入交易";
                }
                else if ((Scene as Scenes.GameScene)?.OwnPlayerShop?.Visible == true)
                {
                    showUse = true;
                    useLabel = "上架";
                }
                else if (_mobilePreviewItem.Definition?.IsJewel() == true)
                {
                    showUse = true;
                    useLabel = "强化";
                }
                else if (CanMobileConsumeItem(_mobilePreviewItem))
                {
                    showUse = true;
                    if (_mobilePreviewItem.Definition?.IsSkillLearningConsumable() == true)
                        useLabel = IsSkillBookAlreadyLearned(_mobilePreviewItem, out _) ? "已学习" : "学习技能";
                    else if (IsChaosCastleEntryTicket(_mobilePreviewItem))
                        useLabel = "进入";
                }
                else if (IsDropRewardBox(_mobilePreviewItem))
                {
                    showUse = true;
                    useLabel = "扔出";
                }
                else if (TryResolveTargetEquipSlot(_mobilePreviewItem, out byte eqTarget))
                {
                    showUse = true;
                    bool hasConflict = CollectConflictingEquipSlots(_mobilePreviewItem.Definition, eqTarget).Count > 0;
                    useLabel = hasConflict ? "替换" : "穿戴";
                }
                else if (GetUnlockedBagExtensionCount() > 0)
                {
                    showUse = true;
                    useLabel = "移动";
                }

                if (NpcShopControl.IsOpen && NpcShopControl.Instance?.IsRepairMode != true)
                {
                    showSecondary = true;
                    secondaryLabel = "出售";
                }
                else if (ChaosMixControl.Instance?.Visible != true &&
                         Client.Main.Controls.UI.Game.Trade.TradeControl.Instance?.Visible != true &&
                         (Scene as Scenes.GameScene)?.OwnPlayerShop?.Visible != true &&
                         !IsDropRewardBox(_mobilePreviewItem))
                {
                    showSecondary = true;
                    secondaryLabel = "丢弃";
                }
            }

            if (!showUse && !showSecondary)
                return;

            // On mobile Ornate/S6 mode, dock item action buttons seamlessly INSIDE the bottom of the
            // item's detail tooltip card so they match S6 bronze-gold aesthetics and never cover the
            // inventory footer ([Exit]/[Repair]/[Shop]/[Sort]). Falls back to bottom strip if card not yet placed.
            const int barH = 44;
            const int pad = 7;
            const int gap = 6;

            int barX, barY, barW;
            if (!IsSeason6 && !_mobileTooltipCardRect.IsEmpty)
            {
                _mobileActionBarDockedInTooltip = true;
                barW = _mobileTooltipCardRect.Width;
                barX = _mobileTooltipCardRect.X;
                barY = _mobileTooltipCardRect.Bottom - barH - 2;
            }
            else
            {
                _mobileActionBarDockedInTooltip = false;
                const int insetX = 6;
                barW = Math.Max(200, DisplayRectangle.Width - insetX * 2);
                barX = Math.Clamp(DisplayRectangle.X + insetX, 8, Math.Max(8, UiScaler.VirtualSize.X - barW - 8));
                barY = Math.Clamp(DisplayRectangle.Bottom - barH - 4, 8, Math.Max(8, UiScaler.VirtualSize.Y - barH - 8));
            }

            _mobileActionBarRect = new Rectangle(barX, barY, barW, barH);

            int btnCount = (showUse ? 1 : 0) + (showSecondary ? 1 : 0) + 1; // + Close
            int innerW = barW - pad * 2 - gap * (btnCount - 1);
            int closeW = Math.Clamp(barW / 4, 52, 64);
            int mainCount = btnCount - 1;
            int mainW = Math.Max(60, (innerW - closeW) / Math.Max(1, mainCount));
            int btnY = barY + 5;
            int btnH = barH - 10;
            int curX = barX + pad;

            if (showUse)
            {
                _mobileUseBtnRect = new Rectangle(curX, btnY, mainW, btnH);
                curX += mainW + gap;
            }
            if (showSecondary)
            {
                _mobileSellBtnRect = new Rectangle(curX, btnY, mainW, btnH);
                curX += mainW + gap;
            }
            _mobileCloseBtnRect = new Rectangle(barX + barW - pad - closeW, btnY, closeW, btnH);
        }

        private bool HandleMobileActionBarClick(Point screenPos)
        {
            ComputeMobileActionBarRects(out bool showUse, out string useLabel, out bool showSecondary, out string secondaryLabel);
            if (_mobileActionBarRect.IsEmpty || !_mobileActionBarRect.Contains(screenPos))
                return false;

            // Use full-height zero-dead-zone hit rectangles across _mobileActionBarRect so tapping near
            // the top/bottom/side edges of "学习技能" / "穿戴" / "关闭" never falls into a silent border gap.
            Rectangle closeHit = new(_mobileCloseBtnRect.X - 3, _mobileActionBarRect.Y, _mobileActionBarRect.Right - (_mobileCloseBtnRect.X - 3), _mobileActionBarRect.Height);

            if (IsAnyRepairModeActive && _pickedItemRenderer.Item == null)
            {
                if (closeHit.Contains(screenPos))
                {
                    ExitAllRepairModes();
                }
                else
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    PromptRepairAllDamagedItems(npcDiscount: IsNpcRepairModeActive);
                }
                return true;
            }

            if (_mobileJewelTapMode && _pickedItemRenderer.Item != null)
            {
                if (closeHit.Contains(screenPos))
                {
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    RestorePickedItemToOriginalLocation();
                }
                return true;
            }

            Rectangle useHit = showUse
                ? new Rectangle(_mobileActionBarRect.X, _mobileActionBarRect.Y, (_mobileUseBtnRect.Right + 3) - _mobileActionBarRect.X, _mobileActionBarRect.Height)
                : Rectangle.Empty;
            Rectangle secondaryHit = showSecondary
                ? new Rectangle(_mobileSellBtnRect.X - 3, _mobileActionBarRect.Y, _mobileSellBtnRect.Width + 6, _mobileActionBarRect.Height)
                : Rectangle.Empty;

            var target = _mobilePreviewItem;
            int previewEquipSlot = _mobilePreviewEquipSlot;
            if (showUse && useHit.Contains(screenPos))
            {
                if (previewEquipSlot >= 0)
                {
                    TryUnequipToBag((byte)previewEquipSlot);
                }
                else if (useLabel == "放入合成")
                {
                    if (TryQuickMoveItemToChaosMachine(target))
                        ClearMobilePreview();
                }
                else if (useLabel == "存入")
                {
                    if (TryQuickMoveItemToVault(target))
                        ClearMobilePreview();
                }
                else if (useLabel == "放入交易")
                {
                    if (TryQuickMoveItemToTrade(target))
                        ClearMobilePreview();
                }
                else if (useLabel == "上架" && target != null && _items.Contains(target))
                {
                    var shopEditor = (Scene as Scenes.GameScene)?.OwnPlayerShop;
                    if (shopEditor != null)
                    {
                        byte fromSlot = BagGridToServerSlot(target.GridPosition);
                        shopEditor.QuickAdd(target, fromSlot);
                        ClearMobilePreview();
                    }
                }
                else if ((useLabel == "强化" || useLabel == "移动") && target != null && _items.Contains(target))
                {
                    BeginMobileJewelMoveMode(target);
                }
                else if (useLabel == "扔出")
                {
                    TryMobileDropRewardBox(target);
                }
                else if (!TryMobileUseOrLearnItem(target))
                {
                    TryMobileEquipOrSwapItem(target);
                }
                return true;
            }
            if (showSecondary && secondaryHit.Contains(screenPos))
            {
                if (secondaryLabel == "修理" && target != null)
                {
                    byte repairSlot = previewEquipSlot >= 0
                        ? (byte)previewEquipSlot
                        : BagGridToServerSlot(target.GridPosition);
                    TryRepairSingleItem(target, repairSlot, npcRepair: IsNpcRepairShopOpen);
                }
                else if (secondaryLabel == "出售")
                    StartMobileSell(target);
                else
                    TryMobileDropBagItem(target);
                return true;
            }
            if (closeHit.Contains(screenPos))
            {
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                ClearMobilePreview();
                return true;
            }
            return true;
        }

        private void DrawMobileActionBar(SpriteBatch spriteBatch)
        {
            if (!IsMobileTouch && !IsAnyRepairModeActive)
                return;

            // When item actions are docked inside the unified S6 tooltip card, DrawTooltip renders them
            // at the topmost layer together with the card — do not draw a duplicate bar over the footer.
            if (!IsAnyRepairModeActive && !_mobileJewelTapMode && !IsSeason6 && !_mobileTooltipCardRect.IsEmpty)
                return;

            ComputeMobileActionBarRects(out bool showUse, out string useLabel, out bool showSecondary, out string secondaryLabel);
            if (_mobileActionBarRect.IsEmpty)
                return;

            DrawStyledActionBarContent(spriteBatch, showUse, useLabel, showSecondary, secondaryLabel, drawOuterBox: true);
        }

        private void DrawStyledActionBarContent(
            SpriteBatch spriteBatch,
            bool showUse,
            string useLabel,
            bool showSecondary,
            string secondaryLabel,
            bool drawOuterBox)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            var font = _font ?? GraphicsManager.Instance?.Font;
            if (pixel == null || font == null)
                return;

            Point mouse = MuGame.Instance.UiMouseState.Position;
            bool leftDown = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;

            if (drawOuterBox)
            {
                S6ClassicFrame.DrawTableBox(spriteBatch, _mobileActionBarRect, Alpha, 0.94f);
                UiDrawHelper.DrawBorder(spriteBatch, _mobileActionBarRect,
                    (IsAnyRepairModeActive ? OrnateStyle.Danger : OrnateStyle.Gold) * (0.85f * Alpha), 1);
            }
            else
            {
                // Subtle bronze divider separating item stats from the docked S6 action pills
                int divY = _mobileActionBarRect.Y;
                spriteBatch.Draw(pixel, new Rectangle(_mobileActionBarRect.X + 8, divY, Math.Max(1, _mobileActionBarRect.Width - 16), 1),
                    new Color(148, 114, 58) * (0.65f * Alpha));
            }

            if (IsAnyRepairModeActive && _pickedItemRenderer.Item == null)
            {
                bool hasDamaged = useLabel != "全部已满";
                S6ClassicFrame.DrawThreeFramePillButton(
                    spriteBatch, _mobileUseBtnRect, useLabel,
                    hovered: _mobileUseBtnRect.Contains(mouse),
                    pressed: leftDown && _mobileUseBtnRect.Contains(mouse),
                    selected: hasDamaged,
                    disabled: !hasDamaged,
                    fontSize: 13f, alpha: Alpha, useSmall: true);
                S6ClassicFrame.DrawThreeFramePillButton(
                    spriteBatch, _mobileCloseBtnRect, "退出修理",
                    hovered: _mobileCloseBtnRect.Contains(mouse),
                    pressed: leftDown && _mobileCloseBtnRect.Contains(mouse),
                    selected: false, disabled: false,
                    fontSize: 12.5f, alpha: Alpha, useSmall: true);
                return;
            }

            if (_mobileJewelTapMode && _pickedItemRenderer.Item != null)
            {
                string jewelName = _pickedItemRenderer.Item.Definition?.Name ?? "宝石";
                bool canUpgrade = IsUpgradeJewel(_pickedItemRenderer.Item);
                string prompt = canUpgrade
                    ? $"移动({jewelName})：点空格移动，或点装备强化"
                    : $"移动({jewelName})：点击目标空格放置";
                const float promptScale = 0.36f;
                Vector2 psz = font.MeasureString(prompt) * promptScale;
                float textX = _mobileActionBarRect.X + 10;
                float textY = _mobileActionBarRect.Y + (_mobileActionBarRect.Height - psz.Y) * 0.5f;
                spriteBatch.DrawString(font, prompt, new Vector2(textX + 1, textY + 1), Color.Black * 0.9f, 0f, Vector2.Zero, promptScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(font, prompt, new Vector2(textX, textY), new Color(255, 224, 110), 0f, Vector2.Zero, promptScale, SpriteEffects.None, 0f);

                S6ClassicFrame.DrawThreeFramePillButton(
                    spriteBatch, _mobileCloseBtnRect, "取消",
                    hovered: _mobileCloseBtnRect.Contains(mouse),
                    pressed: leftDown && _mobileCloseBtnRect.Contains(mouse),
                    selected: false, disabled: false,
                    fontSize: 12.5f, alpha: Alpha, useSmall: true);
                return;
            }

            if (showUse)
            {
                bool disabled = useLabel == "已学习";
                S6ClassicFrame.DrawThreeFramePillButton(
                    spriteBatch, _mobileUseBtnRect, useLabel,
                    hovered: _mobileUseBtnRect.Contains(mouse),
                    pressed: leftDown && _mobileUseBtnRect.Contains(mouse),
                    selected: !disabled && useLabel != "卸下",
                    disabled: disabled,
                    fontSize: 13f, alpha: Alpha, useSmall: true);
            }
            if (showSecondary)
            {
                bool isAccent = secondaryLabel is "修理" or "出售";
                S6ClassicFrame.DrawThreeFramePillButton(
                    spriteBatch, _mobileSellBtnRect, secondaryLabel,
                    hovered: _mobileSellBtnRect.Contains(mouse),
                    pressed: leftDown && _mobileSellBtnRect.Contains(mouse),
                    selected: isAccent,
                    disabled: false,
                    fontSize: 13f, alpha: Alpha, useSmall: true);
            }
            S6ClassicFrame.DrawThreeFramePillButton(
                spriteBatch, _mobileCloseBtnRect, "关闭",
                hovered: _mobileCloseBtnRect.Contains(mouse),
                pressed: leftDown && _mobileCloseBtnRect.Contains(mouse),
                selected: false, disabled: false,
                fontSize: 12.5f, alpha: Alpha, useSmall: true);
        }

        private bool TryPlacePickedItemIntoGridSlot(Point gridSlot)
        {
            if (_pickedItemRenderer.Item == null || !CanPlaceItem(_pickedItemRenderer.Item, gridSlot))
                return false;

            InventoryItem itemToPlace = _pickedItemRenderer.Item;
            bool sameBagOrigin = _pickedItemOriginalGrid.X >= 0 &&
                                 (_pickedFromBagSection < 0 || _pickedFromBagSection == _bagSection) &&
                                 gridSlot == _pickedItemOriginalGrid;
            if (sameBagOrigin)
            {
                itemToPlace.GridPosition = gridSlot;
                AddItem(itemToPlace);
                ReleasePickedItem();
                return true;
            }

            byte fromSlot = 0;
            if (_pickedItemOriginalGrid.X >= 0)
            {
                fromSlot = GetPickedBagServerSlot();
            }
            else if (_pickedFromEquipSlot >= 0)
            {
                fromSlot = (byte)_pickedFromEquipSlot;
            }

            byte toSlot = BagGridToServerSlot(gridSlot);
            itemToPlace.GridPosition = gridSlot;
            AddItem(itemToPlace);

            if (_networkManager != null)
            {
                var svc = _networkManager.GetCharacterService();
                var version = _networkManager.TargetVersion;
                var raw = itemToPlace.RawData ?? Array.Empty<byte>();
                var state = _networkManager.GetCharacterState();
                state.StashPendingInventoryMove(fromSlot, toSlot);
                _ = Task.Run(async () =>
                {
                    await svc.SendItemMoveRequestAsync(fromSlot, toSlot, version, raw);
                    await Task.Delay(1200);
                    if (_networkManager != null && state.IsInventoryMovePending(fromSlot, toSlot))
                    {
                        MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
                    }
                });
            }

            ReleasePickedItem();
            return true;
        }

        private void HandleDropOutsideInventory()
        {
            var item = _pickedItemRenderer.Item;
            if (item == null)
            {
                return;
            }

            byte slotIndex = _pickedFromEquipSlot >= 0
                ? (byte)_pickedFromEquipSlot
                : GetPickedBagServerSlot();

            if (Scene is Client.Main.Scenes.GameScene gameScene && gameScene.OwnPlayerShop is { } ownShop &&
                ownShop.AcceptsDrop(MuGame.Instance.UiMouseState.Position))
            {
                var position = MuGame.Instance.UiMouseState.Position;
                RestorePickedItemToOriginalLocation();
                ownShop.StageItem(item, slotIndex, position);
                return;
            }

            var shop = NpcShopControl.Instance;
            if (shop != null && shop.Visible && shop.DisplayRectangle.Contains(MuGame.Instance.UiMouseState.Position))
            {
                if (shop.IsRepairMode)
                {
                    RestorePickedItemToOriginalLocation();
                    ShowInventoryNotice("当前处于修理模式，请先关闭修理模式后再出售物品。");
                    return;
                }

                var itemToSell = _pickedItem_renderer_item();
                var originalGrid = _pickedItemOriginalGrid;
                int fromEquipSlot = _pickedFromEquipSlot;

                ReleasePickedItem();

                ShowSellConfirmation(itemToSell, slotIndex, originalGrid, fromEquipSlot);
            }
            else if (VaultControl.Instance is { } vault &&
                     vault.Visible &&
                     vault.DisplayRectangle.Contains(MuGame.Instance.UiMouseState.Position) &&
                     _network_manager_exists())
            {
                var drop = vault.GetSlotAtScreenPosition(MuGame.Instance.UiMouseState.Position);
                if (drop.X >= 0 && vault.CanPlaceAt(drop, item))
                {
                    byte toSlot = vault.GetServerSlotForVisualSlotPublic(drop);
                    var svc = _networkManager.GetCharacterService();
                    var raw = item.RawData ?? Array.Empty<byte>();
                    var state = _networkManager.GetCharacterState();
                    state.StashPendingInventoryMove(slotIndex, slotIndex);

                    _ = Task.Run(async () =>
                    {
                        await svc.SendStorageItemMoveAsync(ItemStorageKind.Inventory, slotIndex, ItemStorageKind.Vault, toSlot, _networkManager.TargetVersion, raw);
                        await Task.Delay(1200);
                        if (_networkManager != null && state.IsInventoryMovePending(slotIndex, slotIndex))
                        {
                            MuGame.ScheduleOnMainThread(() =>
                            {
                                state.RaiseInventoryChanged();
                                state.RaiseVaultItemsChanged();
                            });
                        }
                    });

                    ReleasePickedItem();
                }
                else
                {
                    AddItem(item);
                    _networkManager?.GetCharacterState()?.RaiseInventoryChanged();
                    ReleasePickedItem();
                }
            }
            else if (Client.Main.Controls.UI.Game.ChaosMixControl.Instance is { } chaos &&
                     chaos.Visible &&
                     chaos.DisplayRectangle.Contains(MuGame.Instance.UiMouseState.Position) &&
                     _network_manager_exists())
            {
                var drop = chaos.GetSlotAtScreenPosition(MuGame.Instance.UiMouseState.Position);
                if (drop.X >= 0 && chaos.CanPlaceAt(drop, item))
                {
                    byte toSlot = (byte)(drop.Y * Client.Main.Controls.UI.Game.ChaosMixControl.Columns + drop.X);
                    var svc = _networkManager.GetCharacterService();
                    var raw = item.RawData ?? Array.Empty<byte>();
                    var state = _networkManager.GetCharacterState();
                    state.StashPendingInventoryMove(slotIndex, slotIndex);

                    _ = Task.Run(async () =>
                    {
                        await svc.SendStorageItemMoveAsync(ItemStorageKind.Inventory, slotIndex, ItemStorageKind.ChaosMachine, toSlot, _networkManager.TargetVersion, raw);
                        await Task.Delay(1200);
                        if (_networkManager != null && state.IsInventoryMovePending(slotIndex, slotIndex))
                        {
                            MuGame.ScheduleOnMainThread(() =>
                            {
                                state.RaiseInventoryChanged();
                                state.RaiseChaosMachineItemsChanged();
                            });
                        }
                    });

                    ReleasePickedItem();
                }
                else
                {
                    AddItem(item);
                    _networkManager?.GetCharacterState()?.RaiseInventoryChanged();
                    ReleasePickedItem();
                }
            }
            else if (Client.Main.Controls.UI.Game.Trade.TradeControl.Instance is { } trade &&
                     trade.Visible &&
                     trade.DisplayRectangle.Contains(MuGame.Instance.UiMouseState.Position) &&
                     _network_manager_exists())
            {
                var drop = trade.GetSlotAtScreenPosition(MuGame.Instance.UiMouseState.Position);
                if (drop.X >= 0 && trade.CanPlaceAt(drop, item))
                {
                    trade.AcceptItemFromInventory(item, drop, slotIndex);
                    ReleasePickedItem();
                }
                else
                {
                    AddItem(item);
                    _networkManager?.GetCharacterState()?.RaiseInventoryChanged();
                    ReleasePickedItem();
                }
            }
            else if (Scene?.World is Controls.WalkableWorldControl world &&
                     _network_manager_exists() &&
                     (Scene.MouseHoverControl == null || ReferenceEquals(Scene.MouseHoverControl, Scene.World)))
            {
                if (IsDropRewardBox(item) && !TryValidateDropRewardBoxRequirement(item))
                {
                    RestorePickedItemToOriginalLocation();
                    return;
                }

                byte tileX = world.MouseTileX;
                byte tileY = world.MouseTileY;
                if (((tileX == 0 && tileY == 0) || !world.IsWalkable(new Vector2(tileX, tileY))) && world.Walker != null)
                {
                    tileX = (byte)Math.Clamp((int)world.Walker.Location.X, 0, Constants.TERRAIN_SIZE - 1);
                    tileY = (byte)Math.Clamp((int)world.Walker.Location.Y, 0, Constants.TERRAIN_SIZE - 1);
                }

                if (RequiresDropConfirmation(item))
                {
                    int fromEquipSlot = _pickedFromEquipSlot;
                    byte targetX = tileX;
                    byte targetY = tileY;
                    string displayName = BuildItemDisplayName(item);
                    RestorePickedItemToOriginalLocation();
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    RequestDialog.Show(
                        $"确定将【{displayName}】丢弃到地面？\n\n警告：该物品属于贵重物品！",
                        onAccept: () =>
                        {
                            if (fromEquipSlot >= 0)
                                SendDropEquipItemAtTile((byte)fromEquipSlot, item, targetX, targetY, "当前位置无法丢弃该物品。");
                            else
                                SendDropBagItemAtTile(item, targetX, targetY, "当前位置无法丢弃该物品。");
                        },
                        acceptText: "确认丢弃",
                        rejectText: "取消");
                    return;
                }

                _ = Task.Run(async () =>
                {
                    var svc = _networkManager.GetCharacterService();
                    await svc.SendDropItemRequestAsync(tileX, tileY, slotIndex);
                    await Task.Delay(1200);
                    var state = _networkManager.GetCharacterState();
                    if (state.HasInventoryItem(slotIndex))
                    {
                        MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
                    }
                });

                ReleasePickedItem();
            }
            else
            {
                RestorePickedItemToOriginalLocation();
            }
        }

        private InventoryItem _pickedItem_renderer_item() => _pickedItemRenderer.Item;

        private bool _network_manager_exists() => _networkManager != null;

        private void BeginMobileJewelMoveMode(InventoryItem item)
        {
            if (item == null || !_items.Contains(item))
                return;

            _pickedItemRenderer.PickUpItem(item);
            _pickedItemOriginalGrid = item.GridPosition;
            _pickedFromBagSection = _bagSection;
            _pickedFromEquipSlot = -1;
            _pickedAtMousePos = ToLayout(MuGame.Instance.UiMouseState.Position);
            _itemDragMoved = false;
            _mobileJewelTapMode = true;
            RemoveItemFromGrid(item);
            _items.Remove(item);
            ClearMobilePreview();
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
        }

        private bool TryQuickMoveItemToChaosMachine(InventoryItem item)
        {
            var chaos = ChaosMixControl.Instance;
            if (item == null || chaos == null || !chaos.Visible || _networkManager == null || !_items.Contains(item))
                return false;

            Point freeSlot = new(-1, -1);
            for (int y = 0; y <= ChaosMixControl.Rows - item.Definition.Height && freeSlot.X < 0; y++)
            {
                for (int x = 0; x <= ChaosMixControl.Columns - item.Definition.Width; x++)
                {
                    var candidate = new Point(x, y);
                    if (chaos.CanPlaceAt(candidate, item))
                    {
                        freeSlot = candidate;
                        break;
                    }
                }
            }

            if (freeSlot.X < 0)
            {
                ShowInventoryNotice("玛雅合成槽空间不足，无法放入。");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return false;
            }

            byte fromSlot = BagGridToServerSlot(item.GridPosition);
            byte toSlot = (byte)(freeSlot.Y * ChaosMixControl.Columns + freeSlot.X);
            var svc = _networkManager.GetCharacterService();
            var raw = item.RawData ?? Array.Empty<byte>();
            var state = _networkManager.GetCharacterState();

            RemoveItemFromGrid(item);
            _items.Remove(item);
            state.StashPendingInventoryMove(fromSlot, fromSlot);
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

            _ = Task.Run(async () =>
            {
                await svc.SendStorageItemMoveAsync(ItemStorageKind.Inventory, fromSlot, ItemStorageKind.ChaosMachine, toSlot, _networkManager.TargetVersion, raw);
                await Task.Delay(1200);
                if (_networkManager != null && state.IsInventoryMovePending(fromSlot, fromSlot))
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        state.RaiseInventoryChanged();
                        state.RaiseChaosMachineItemsChanged();
                    });
                }
            });
            return true;
        }

        private static string GetCraftingJewelNotice(ItemDefinition jDef)
        {
            if (jDef == null || !jDef.IsCraftingJewel())
                return null;
            if (jDef.Group == 12 && jDef.Id == 15)
                return "玛雅之石用于仙踪林玛雅哥布林合成（+10~+15、翅膀、玛雅武器），无法直接拖动强化装备。";
            if (jDef.Group == 14 && jDef.Id == 22)
                return "创造宝石用于仙踪林玛雅哥布林合成果实，无法直接拖动强化装备。";
            if (jDef.Group == 14 && jDef.Id == 31)
                return "守护宝石用于 380 级装备合成或攻城战强化，无法直接拖动强化装备。";
            return null;
        }

        private static bool CanJewelTargetItem(InventoryItem jewel, InventoryItem target, bool targetIsEquipped, int equipSlot, out string rejectReason)
        {
            rejectReason = null;
            var jDef = jewel?.Definition;
            var tDef = target?.Definition;
            if (jDef == null || tDef == null || !jDef.IsUpgradeJewel())
                return false;

            bool isBless = jDef.Group == 14 && jDef.Id == 13;
            bool isSoul = jDef.Group == 14 && jDef.Id == 14;
            bool isLife = jDef.Group == 14 && jDef.Id == 16;
            bool isLuckJewel = jDef.Group == 14 && jDef.Id == 53;
            bool isFenrir = tDef.Group == 13 && tDef.Id == 37;
            int itemEquipSlot = targetIsEquipped && equipSlot >= 0 ? equipSlot : tDef.EquipSlot;

            if (tDef.IsJewel() || tDef.IsConsumable() || itemEquipSlot < 0)
            {
                rejectReason = "该物品无法使用宝石强化。";
                return false;
            }

            if (isLuckJewel)
            {
                if (itemEquipSlot > 7)
                {
                    rejectReason = "幸运宝石仅可用于武器、盾牌、防具或翅膀。";
                    return false;
                }

                if (target.Details.HasLuck)
                {
                    rejectReason = "该装备已拥有幸运属性，无需重复使用幸运宝石。";
                    return false;
                }

                return true;
            }

            // OpenMU ItemExtensions.CanLevelBeUpgraded: Bless/Soul only upgrade wearable slots 0..7
            // (Weapons, Shields, Helm, Armor, Pants, Gloves, Boots, Wings), plus Bless repairs Horn of Fenrir (13/37).
            if (isBless || isSoul)
            {
                if (itemEquipSlot == 9 || itemEquipSlot == 10 || itemEquipSlot == 11)
                {
                    rejectReason = "戒指/项链无法使用祝福或灵魂宝石强化等级，可使用生命宝石提升追加属性。";
                    return false;
                }

                if (itemEquipSlot == 8 && !(isBless && isFenrir))
                {
                    rejectReason = "宠物无法使用该宝石强化。";
                    return false;
                }

                if (isBless && !isFenrir && target.Details.Level >= 6)
                {
                    rejectReason = "祝福宝石最高强化至 +6；+6 ~ +9 请用灵魂宝石，+10 ~ +15 请找仙踪林玛雅哥布林合成。";
                    return false;
                }

                if (isSoul && target.Details.Level >= 9)
                {
                    rejectReason = "灵魂宝石最高强化至 +9；+10 ~ +15 请找仙踪林玛雅哥布林合成。";
                    return false;
                }

                return true;
            }

            if (isLife)
            {
                if (itemEquipSlot == 8)
                {
                    rejectReason = "宠物无法使用生命宝石强化追加属性。";
                    return false;
                }

                if (target.Details.OptionLevel >= 7)
                {
                    rejectReason = "该装备的追加属性已达上限，无法继续使用生命宝石。";
                    return false;
                }

                return true;
            }

            // Harmony (14/42) & Lower/Higher Refining Stones (14/43, 14/44) only target slots 0..6.
            if (itemEquipSlot > 6)
            {
                rejectReason = "该宝石仅可用于武器、盾牌或防具。";
                return false;
            }

            return true;
        }

        private bool TryUsePickedJewelOnInventory(Point gridSlot)
        {
            var picked = _pickedItemRenderer.Item;
            if (picked == null || !IsWithinGrid(gridSlot))
            {
                return false;
            }

            var targetItem = _itemGrid[gridSlot.X, gridSlot.Y];
            if (targetItem == null)
            {
                return false;
            }

            if (_mobileJewelTapMode && targetItem.Definition?.IsJewel() == true)
            {
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                RestorePickedItemToOriginalLocation();
                if (IsMobileTouch && _items.Contains(targetItem))
                {
                    _mobilePreviewItem = targetItem;
                    _mobilePreviewEquipSlot = -1;
                    _hoveredItem = targetItem;
                }
                return true;
            }

            if (picked.Definition?.IsCraftingJewel() == true)
            {
                ShowInventoryNotice(GetCraftingJewelNotice(picked.Definition));
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            if (!IsUpgradeJewel(picked))
            {
                return false;
            }

            if (!CanJewelTargetItem(picked, targetItem, targetIsEquipped: false, equipSlot: -1, out string rejectReason))
            {
                if (!string.IsNullOrEmpty(rejectReason))
                    ShowInventoryNotice(rejectReason);
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            byte targetSlot = BagGridToServerSlot(targetItem.GridPosition);
            return TryConsumePickedUpgradeJewel(targetSlot);
        }

        private bool TryUsePickedJewelOnEquipment(byte equipSlot)
        {
            var picked = _pickedItemRenderer.Item;
            if (picked == null)
            {
                return false;
            }

            if (!_equippedItems.TryGetValue(equipSlot, out var targetItem) || targetItem == null)
            {
                return false;
            }

            if (picked.Definition?.IsCraftingJewel() == true)
            {
                ShowInventoryNotice(GetCraftingJewelNotice(picked.Definition));
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            if (!IsUpgradeJewel(picked))
            {
                return false;
            }

            if (!CanJewelTargetItem(picked, targetItem, targetIsEquipped: true, equipSlot: equipSlot, out string rejectReason))
            {
                if (!string.IsNullOrEmpty(rejectReason))
                    ShowInventoryNotice(rejectReason);
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            byte? jewelSlot = GetPickedItemSlotIndex();
            if (jewelSlot == null || _networkManager == null)
            {
                RestorePickedItemToOriginalLocation();
                return true;
            }

            var state = _networkManager.GetCharacterState();
            if (_isSwappingEquip || _isSortingInventory || state == null || state.IsPlayerShopOpen || state.IsAnyInventoryMoveInFlight)
            {
                RestorePickedItemToOriginalLocation();
                return true;
            }

            // OpenMU ItemModifyConsumeHandlerPlugIn forbids ConsumeItemRequest targeting worn slots 0..11 directly.
            // Automatically perform a safe ACK-locked 3-step sequence:
            //   1) Unequip targetItem -> temporary free bag slot (while keeping the jewel's server slot occupied)
            //   2) Send ConsumeItemRequest(jewelSlot -> tempBagSlot) and wait for server 0xF3/0x14 or 0x26/0xFD
            //   3) Re-equip updated item from tempBagSlot -> equipSlot
            int itemW = Math.Max(1, targetItem.Definition?.Width ?? 1);
            int itemH = Math.Max(1, targetItem.Definition?.Height ?? 1);
            byte srcJewelSlot = jewelSlot.Value;
            var occCache = new Dictionary<int, bool[,]>(3);
            if (!TryReserveFreeBagSlotAcrossSections(occCache, srcJewelSlot, 1, 1, itemW, itemH, out byte tempBagSlot))
            {
                ShowInventoryNotice("背包空位不足，无法自动卸下强化该装备，请先留出空位。");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            var svc = _networkManager.GetCharacterService();
            var version = _networkManager.TargetVersion;
            var fallbackRaw = targetItem.RawData ?? Array.Empty<byte>();

            ReleasePickedItem();
            _isSwappingEquip = true;

            _ = Task.Run(async () =>
            {
                bool reequipFailedByRequirements = false;
                bool unequipFailed = false;
                try
                {
                    if (_networkManager == null || !_networkManager.IsConnected)
                        return;

                    var itemsBefore = state.GetInventoryItems();
                    if (!itemsBefore.TryGetValue(equipSlot, out var equipRaw) || equipRaw == null || equipRaw.Length == 0)
                        equipRaw = fallbackRaw;

                    // Step 1: Unequip to temporary free bag slot
                    var unequipAck = state.BeginPendingInventoryMove(equipSlot, tempBagSlot);
                    await svc.SendItemMoveRequestAsync(equipSlot, tempBagSlot, version, equipRaw).ConfigureAwait(false);
                    var unequipDone = await Task.WhenAny(unequipAck, Task.Delay(2500)).ConfigureAwait(false);
                    if (unequipDone != unequipAck || !unequipAck.Result)
                    {
                        unequipFailed = true;
                        return;
                    }

                    // Step 2: Apply jewel to the item in tempBagSlot
                    System.Threading.Interlocked.Exchange(
                        ref Networking.PacketHandling.Handlers.InventoryHandler.LastJewelUpgradeSentUtcTicks,
                        DateTime.UtcNow.Ticks);
                    var upgradeWait = Networking.PacketHandling.Handlers.InventoryHandler.BeginPendingJewelUpgradeWait(tempBagSlot);
                    await svc.SendConsumeItemRequestAsync(srcJewelSlot, tempBagSlot).ConfigureAwait(false);
                    await Task.WhenAny(upgradeWait, Task.Delay(2500)).ConfigureAwait(false);
                    // Allow server's immediately following 0x28 ItemRemoved packet to finish before re-equipping.
                    await Task.Delay(80).ConfigureAwait(false);

                    // Step 3: Re-equip the (possibly upgraded) item back into equipSlot
                    if (_networkManager != null && _networkManager.IsConnected)
                    {
                        var itemsAfter = state.GetInventoryItems();
                        if (itemsAfter.TryGetValue(tempBagSlot, out var upgradedRaw) && upgradedRaw != null && upgradedRaw.Length > 0)
                        {
                            var reequipAck = state.BeginPendingInventoryMove(tempBagSlot, equipSlot);
                            await svc.SendItemMoveRequestAsync(tempBagSlot, equipSlot, version, upgradedRaw).ConfigureAwait(false);
                            var reequipDone = await Task.WhenAny(reequipAck, Task.Delay(2500)).ConfigureAwait(false);
                            if (reequipDone == reequipAck && !reequipAck.Result)
                            {
                                reequipFailedByRequirements = true;
                            }
                        }
                    }
                }
                catch
                {
                    // Inventory refresh in finally will resync authoritative state.
                }
                finally
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        _isSwappingEquip = false;
                        _networkManager?.GetCharacterState()?.RaiseInventoryChanged();
                        if (unequipFailed)
                            ShowInventoryNotice("自动卸下装备失败，请先手动卸下到背包后再强化。");
                        else if (reequipFailedByRequirements)
                            ShowInventoryNotice("强化完成！因等级提升导致属性需求提高，装备已暂存在背包中。");
                    });
                }
            });

            return true;
        }

        private bool TryConsumePickedUpgradeJewel(byte targetSlot)
        {
            if (!IsUpgradeJewel(_pickedItemRenderer.Item))
            {
                return false;
            }

            byte? jewelSlot = GetPickedItemSlotIndex();
            if (jewelSlot == null)
            {
                _logger?.LogWarning("Cannot apply jewel: source slot is unknown.");
                return false;
            }

            if (_networkManager == null)
            {
                _logger?.LogWarning("Cannot apply jewel: not connected to the server.");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            QueueConsumeItemRequest(jewelSlot.Value, targetSlot);
            ReleasePickedItem();
            return true;
        }

        private bool TryPlacePickedItemIntoEquipSlot(byte equipSlot)
        {
            var itemToPlace = _pickedItemRenderer.Item;
            if (itemToPlace == null)
            {
                return false;
            }

            if (TryUsePickedJewelOnEquipment(equipSlot))
            {
                return true;
            }

            // Never attempt to equip a jewel or non-equippable drop box (e.g., Ring of Warrior) into an equipment slot.
            if (itemToPlace.Definition?.IsJewel() == true || !IsItemEquippable(itemToPlace))
            {
                if (IsDropRewardBox(itemToPlace))
                    ShowInventoryNotice("该物品需扔到地面开启，不能穿戴。");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            byte fromSlot = 0;
            if (_pickedItemOriginalGrid.X >= 0)
            {
                fromSlot = GetPickedBagServerSlot();
            }
            else if (_pickedFromEquipSlot >= 0)
            {
                fromSlot = (byte)_pickedFromEquipSlot;
            }

            byte toSlot = equipSlot;
            if (!IsEquipSlotEnabledForCurrentClass(toSlot))
            {
                RestorePickedItemToOriginalLocation();
                return true;
            }

            // If moving to the same slot, just put it back without sending request
            if (fromSlot == toSlot)
            {
                _equippedItems[toSlot] = itemToPlace;
                ReleasePickedItem();
                return true;
            }

            // Support automatic 2-step equipment swap when dragging a bag item onto an occupied
            // equipment slot (or when a two-handed weapon / off-hand conflict exists).
            if (_pickedItemOriginalGrid.X >= 0)
            {
                var conflicts = CollectConflictingEquipSlots(itemToPlace.Definition, toSlot);
                if (conflicts.Count > 0)
                {
                    if (!IsValidEquipSlotForItem(itemToPlace.Definition, toSlot))
                    {
                        RestorePickedItemToOriginalLocation();
                        return true;
                    }
                    return StartEquipmentSwap(itemToPlace, fromSlot, _pickedItemOriginalGrid, toSlot, conflicts, restoreOnFailure: true);
                }
            }

            _equippedItems[toSlot] = itemToPlace;

            if (_networkManager != null)
            {
                var svc = _networkManager.GetCharacterService();
                var version = _networkManager.TargetVersion;
                var raw = itemToPlace.RawData ?? Array.Empty<byte>();
                var state = _networkManager.GetCharacterState();
                state.StashPendingInventoryMove(fromSlot, toSlot);
                _ = Task.Run(async () =>
                {
                    await svc.SendItemMoveRequestAsync(fromSlot, toSlot, version, raw);
                    await Task.Delay(1200);
                    if (_networkManager != null && state.IsInventoryMovePending(fromSlot, toSlot))
                    {
                        MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
                    }
                });
            }

            ReleasePickedItem();
            return true;
        }

        private void QueueConsumeItemRequest(byte itemSlot, byte targetSlot)
        {
            if (_networkManager == null)
            {
                return;
            }

            System.Threading.Interlocked.Exchange(
                ref Networking.PacketHandling.Handlers.InventoryHandler.LastJewelUpgradeSentUtcTicks,
                DateTime.UtcNow.Ticks);

            var svc = _networkManager.GetCharacterService();
            _ = Task.Run(async () =>
            {
                await svc.SendConsumeItemRequestAsync(itemSlot, targetSlot);
                await Task.Delay(300);

                var state = _networkManager?.GetCharacterState();
                if (state != null)
                {
                    MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
                }
            });
        }

        private byte? GetPickedItemSlotIndex()
        {
            if (_pickedItemOriginalGrid.X >= 0)
            {
                return GetPickedBagServerSlot();
            }

            if (_pickedFromEquipSlot >= 0)
            {
                return (byte)_pickedFromEquipSlot;
            }

            return null;
        }

        private void RestorePickedItemToOriginalLocation()
        {
            var item = _pickedItemRenderer.Item;
            if (item == null)
            {
                return;
            }

            if (_pickedItemOriginalGrid.X >= 0)
            {
                if (_pickedFromBagSection < 0 || _pickedFromBagSection == _bagSection)
                {
                    item.GridPosition = _pickedItemOriginalGrid;
                    AddItem(item);
                }
                else
                {
                    ReleasePickedItem();
                    RefreshInventoryContent();
                    return;
                }
            }
            else if (_pickedFromEquipSlot >= 0)
            {
                _equippedItems[(byte)_pickedFromEquipSlot] = item;
            }

            ReleasePickedItem();
        }

        private static bool IsUpgradeJewel(InventoryItem item)
        {
            return item?.Definition?.IsUpgradeJewel() == true;
        }

        private bool IsWithinGrid(Point slot)
        {
            return slot.X >= 0 && slot.X < Columns && slot.Y >= 0 && slot.Y < ActiveBagRows;
        }

        private void PlaceItemOnGrid(InventoryItem item)
        {
            if (item?.Definition == null)
            {
                return;
            }

            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    int gridX = item.GridPosition.X + x;
                    int gridY = item.GridPosition.Y + y;

                    if (gridX < Columns && gridY < Rows)
                    {
                        _itemGrid[gridX, gridY] = item;
                    }
                }
            }
        }

        private void RemoveItemFromGrid(InventoryItem item)
        {
            if (item?.Definition == null)
            {
                return;
            }

            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    int gridX = item.GridPosition.X + x;
                    int gridY = item.GridPosition.Y + y;

                    if (gridX < Columns && gridY < Rows)
                    {
                        _itemGrid[gridX, gridY] = null;
                    }
                }
            }
        }

        private bool CanPlaceItem(InventoryItem itemToPlace, Point targetSlot)
        {
            if (itemToPlace == null || itemToPlace.Definition == null)
            {
                return false;
            }

            int activeRows = ActiveBagRows;
            if (targetSlot.X < 0 || targetSlot.Y < 0 ||
                targetSlot.X + itemToPlace.Definition.Width > Columns ||
                targetSlot.Y + itemToPlace.Definition.Height > activeRows)
            {
                return false;
            }

            for (int y = 0; y < itemToPlace.Definition.Height; y++)
            {
                for (int x = 0; x < itemToPlace.Definition.Width; x++)
                {
                    int checkX = targetSlot.X + x;
                    int checkY = targetSlot.Y + y;

                    if (checkX >= Columns || checkY >= activeRows)
                    {
                        return false;
                    }

                    if (_itemGrid[checkX, checkY] != null)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public bool TryFindFirstFreeSlotPublic(InventoryItem item, out Point slot)
        {
            return TryFindFirstFreeSlot(item, out slot);
        }

        private bool TryQuickMoveItemToTrade(InventoryItem item)
        {
            var trade = Client.Main.Controls.UI.Game.Trade.TradeControl.Instance;
            if (item == null || trade == null || !trade.Visible || _networkManager == null || !_items.Contains(item))
                return false;

            if (!trade.TryFindFreeSlot(item, out Point freeSlot))
            {
                ShowInventoryNotice("交易栏空间不足，无法放入。");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return false;
            }

            byte fromSlot = BagGridToServerSlot(item.GridPosition);
            RemoveItemFromGrid(item);
            _items.Remove(item);
            ClearMobilePreview();
            trade.AcceptItemFromInventory(item, freeSlot, fromSlot);
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            return true;
        }

        private bool TryQuickMoveItemToVault(InventoryItem item)
        {
            var vault = VaultControl.Instance;
            if (item == null || vault == null || !vault.Visible || _networkManager == null || !_items.Contains(item))
                return false;

            if (!vault.TryFindFreeServerSlot(item, out byte toSlot))
            {
                ShowInventoryNotice("仓库空间不足，无法存入。");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return false;
            }

            byte fromSlot = BagGridToServerSlot(item.GridPosition);
            var svc = _networkManager.GetCharacterService();
            var raw = item.RawData ?? Array.Empty<byte>();
            var state = _networkManager.GetCharacterState();

            RemoveItemFromGrid(item);
            _items.Remove(item);
            ClearMobilePreview();
            state.StashPendingInventoryMove(fromSlot, fromSlot);
            state.StashPendingVaultMove(toSlot, toSlot);

            _ = Task.Run(async () =>
            {
                await svc.SendStorageItemMoveAsync(ItemStorageKind.Inventory, fromSlot, ItemStorageKind.Vault, toSlot, _networkManager.TargetVersion, raw);
                await Task.Delay(1200);
                if (_networkManager != null && (state.IsInventoryMovePending(fromSlot, fromSlot) || state.IsVaultMovePending(toSlot, toSlot)))
                {
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        state.RaiseInventoryChanged();
                        state.RaiseVaultItemsChanged();
                    });
                }
            });

            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            return true;
        }

        private bool TryFindFirstFreeSlot(InventoryItem item, out Point slot)
        {
            slot = new Point(-1, -1);
            if (item?.Definition == null)
            {
                return false;
            }

            int activeRows = ActiveBagRows;
            for (int y = 0; y <= activeRows - item.Definition.Height; y++)
            {
                for (int x = 0; x <= Columns - item.Definition.Width; x++)
                {
                    var candidate = new Point(x, y);
                    if (CanPlaceItem(item, candidate))
                    {
                        slot = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        private static string BuildItemDisplayName(InventoryItem item)
        {
            if (item == null)
            {
                return "item";
            }

            string name = item.Definition?.Name ?? ItemDatabase.GetItemName(item.RawData) ?? "item";
            if (item.Details.Level > 0)
            {
                name += $" +{item.Details.Level}";
            }

            if (item.Definition?.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
            {
                name += $" x{item.Durability}";
            }

            return name;
        }

        private void ShowSellConfirmation(InventoryItem item, byte slotIndex, Point originalGrid, int fromEquipSlot)
        {
            if (item == null)
            {
                return;
            }

            if (_networkManager == null)
            {
                MessageWindow.Show("未连接到服务器，无法出售物品。");
                RestoreItemAfterCancelledSell(item, originalGrid, fromEquipSlot);
                return;
            }

            var definition = item.Definition;
            if (definition == null)
            {
                MessageWindow.Show("无法识别所选物品。");
                RestoreItemAfterCancelledSell(item, originalGrid, fromEquipSlot);
                return;
            }

            string displayName = BuildItemDisplayName(item);

            if (!definition.CanSellToNpc)
            {
                MessageWindow.Show($"物品“{displayName}”无法出售给 NPC 商店。");
                RestoreItemAfterCancelledSell(item, originalGrid, fromEquipSlot);
                return;
            }

            if (!RequiresSellConfirmation(item))
            {
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                ExecuteSellToNpc(slotIndex);
                return;
            }

            var builder = new StringBuilder();
            builder.AppendLine($"确定出售 {displayName} 吗？");
            builder.AppendLine();
            builder.AppendLine("警告：该物品属于贵重物品！");

            RequestDialog.Show(
                builder.ToString(),
                onAccept: () => ExecuteSellToNpc(slotIndex),
                onReject: () => RestoreItemAfterCancelledSell(item, originalGrid, fromEquipSlot),
                acceptText: "出售",
                rejectText: "取消");
        }

        private void ExecuteSellToNpc(byte slotIndex)
        {
            if (_networkManager == null)
            {
                MessageWindow.Show("未连接到服务器，无法出售物品。");
                return;
            }

            var svc = _networkManager.GetCharacterService();
            if (svc == null)
            {
                MessageWindow.Show("连接 NPC 商店服务失败。");
                return;
            }

            var state = _networkManager.GetCharacterState();
            state.StashPendingSellSlot(slotIndex);

            int sectionOffset = ActiveBagSlotOffset;
            int sectionRows = ActiveBagRows;
            if (slotIndex >= sectionOffset && slotIndex < sectionOffset + (Columns * sectionRows))
            {
                int rel = slotIndex - sectionOffset;
                int gx = rel % Columns;
                int gy = rel / Columns;
                if (gx >= 0 && gx < Columns && gy >= 0 && gy < sectionRows && _itemGrid[gx, gy] is { } bagItem)
                {
                    RemoveItemFromGrid(bagItem);
                    _items.Remove(bagItem);
                }
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await svc.SendSellItemToNpcRequestAsync(slotIndex);
                    await Task.Delay(1200);

                    var refreshedState = _networkManager?.GetCharacterState();
                    if (refreshedState != null && refreshedState.HasInventoryItem(slotIndex))
                    {
                        MuGame.ScheduleOnMainThread(refreshedState.RaiseInventoryChanged);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Error while sending item sale request from slot {Slot}.", slotIndex);
                    var refreshedState = _networkManager?.GetCharacterState();
                    if (refreshedState != null)
                    {
                        MuGame.ScheduleOnMainThread(refreshedState.RaiseInventoryChanged);
                    }

                    MuGame.ScheduleOnMainThread(() => MessageWindow.Show("出售物品失败，请重试。"));
                }
            });
        }

        private void RestoreItemAfterCancelledSell(InventoryItem item, Point originalGrid, int fromEquipSlot)
        {
            if (item == null || _items.Contains(item))
            {
                return;
            }

            if (fromEquipSlot >= 0)
            {
                _equippedItems[(byte)fromEquipSlot] = item;
                _networkManager?.GetCharacterState()?.RaiseEquipmentChanged();
                return;
            }

            Point targetSlot = originalGrid;
            if (targetSlot.X < 0 || targetSlot.Y < 0 || !CanPlaceItem(item, targetSlot))
            {
                if (!TryFindFirstFreeSlot(item, out targetSlot))
                {
                    _logger?.LogWarning("No free space to restore item '{Name}' in inventory.", item.Definition?.Name ?? "Unknown");
                    MessageWindow.Show("背包空间不足，无法退回物品。");
                    return;
                }
            }

            item.GridPosition = targetSlot;
            if (!AddItem(item))
            {
                _logger?.LogWarning("Failed to restore item '{Name}' to inventory.", item.Definition?.Name ?? "Unknown");
                MessageWindow.Show("退回物品到背包失败。");
            }
        }

        private void DrawInventoryItems(SpriteBatch spriteBatch)
        {
            if (IsMobilePagedLayout && _mobilePage != 0)
                return;

            if (GraphicsManager.Instance.Pixel == null || GraphicsManager.Instance.Font == null)
                return;

            _jewelEntries.Clear();

            Point gridTopLeft = Translate(_gridRect).Location;
            var font = GraphicsManager.Instance.Font;
            var pixel = GraphicsManager.Instance.Pixel;

            // Cache items count and iterate without creating a copy
            var activeCharmSlots = PassiveCharmHelper.Analyze(_networkManager?.GetCharacterState()).ActiveSlots;
            int itemCount = _items.Count;
            for (int i = 0; i < itemCount; i++)
            {
                var item = _items[i];
                if (item == _pickedItem_renderer_item())
                    continue;

                // Skip items that are in pending move (being transferred to vault/trade)
                var state = _networkManager?.GetCharacterState();
                byte itemSlotIndex = BagGridToServerSlot(item.GridPosition);
                if (state?.PendingMoveFromSlot == itemSlotIndex)
                    continue;

                if (!TryGetVisibleBagItemRect(item, gridTopLeft, out Rectangle itemRect))
                    continue;

                if (!IsSeason6)
                {
                    OrnateItemUi.ItemBacking(spriteBatch, itemRect, OrnateRarity(item), Alpha);
                }
                else
                {
                    // Item glow effect
                    Color glowColor = ItemUiHelper.GetItemGlowColor(item, GlowPalette);
                    if (glowColor.A > 0)
                    {
                        ItemUiHelper.DrawItemGlow(spriteBatch, pixel, itemRect, glowColor);
                    }
                }

                // Item texture
                Texture2D itemTexture = ResolveItemTexture(item, itemRect.Width, itemRect.Height);

                if (itemTexture != null)
                {
                    spriteBatch.Draw(itemTexture, itemRect, Color.White);

                    if (JewelShineOverlay.ShouldShine(item))
                    {
                        _jewelEntries.Add((item, itemRect));
                    }
                }
                else
                {
                    // Placeholder
                    ItemGridRenderHelper.DrawItemPlaceholder(spriteBatch, pixel, font, itemRect, item, Theme.BgLighter, Theme.TextGray * 0.8f);
                }

                // Stack count
                if (item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                {
                    ItemGridRenderHelper.DrawItemStackCount(spriteBatch, font, itemRect, item.Durability, Theme.TextGold, 1f);
                }

                // Level indicator with S6 +1..+15 tier colors
                if (item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(spriteBatch, pixel, font, itemRect, item.Details.Level,
                                       ItemGridRenderHelper.GetUpgradeLevelColor,
                                       ItemGridRenderHelper.GetUpgradeLevelBadgeBg(item.Details.Level));
                }

                // Active passive charm indicator: crisp emerald rim + tiny "效" corner badge so players see it is live
                if (activeCharmSlots.Contains(itemSlotIndex))
                {
                    UiDrawHelper.DrawBorder(spriteBatch, itemRect, new Color(82, 238, 136) * (0.92f * Alpha), 1);
                    var badgeRect = new Rectangle(itemRect.Right - 14, itemRect.Y + 1, 13, 13);
                    spriteBatch.Draw(pixel, badgeRect, new Color(10, 44, 22, 230) * Alpha);
                    UiDrawHelper.DrawBorder(spriteBatch, badgeRect, new Color(104, 246, 152) * Alpha, 1);
                    OrnateDraw.TextCentered(spriteBatch, Localization.Loc.IsChinese ? "效" : "ON",
                        badgeRect, 8.5f, new Color(172, 255, 198), Alpha, bold: true);
                }

                // Highlight damaged repairable items in repair mode so players spot what to tap immediately
                if (IsAnyRepairModeActive && IsItemDamagedAndRepairable(item, itemSlotIndex, IsNpcRepairModeActive, out int bagMaxDur))
                {
                    DrawDamagedRepairOverlay(spriteBatch, pixel, font, itemRect, item.Durability, bagMaxDur);
                }

                if (_jewelEntries.Count > 0)
                {
                    JewelShineOverlay.DrawBatch(spriteBatch, _jewelEntries, _currentGameTime, Alpha, UiScaler.SpriteTransform);
                }
            }
        }

        private void DrawEquippedItems(SpriteBatch spriteBatch)
        {
            if (IsMobilePagedLayout && _mobilePage != 1)
                return;

            var pixel = GraphicsManager.Instance?.Pixel;
            var font = _font ?? GraphicsManager.Instance?.Font;

            foreach (var kv in _equippedItems)
            {
                if (!_equipSlots.TryGetValue(kv.Key, out var slot))
                {
                    continue;
                }

                var item = kv.Value;
                Rectangle itemRect = Translate(slot.Rect);

                // Keep equipped item previews neatly inside the metallic slot bezel so tall weapons
                // never touch or poke across the bottom/top border frame.
                int insetX = Math.Max(3, (int)MathF.Round(itemRect.Width * 0.08f));
                int insetY = Math.Max(3, (int)MathF.Round(itemRect.Height * 0.07f));
                Rectangle previewRect = new(
                    itemRect.X + insetX,
                    itemRect.Y + insetY,
                    Math.Max(1, itemRect.Width - insetX * 2),
                    Math.Max(1, itemRect.Height - insetY * 2));

                Texture2D itemTexture = ResolveItemTexture(item, previewRect.Width, previewRect.Height);

                if (itemTexture != null)
                {
                    spriteBatch.Draw(itemTexture, previewRect, Color.White);
                }
                else if (pixel != null && S6ClassicFrame.GetEquipSlotTexture(kv.Key) == null)
                {
                    spriteBatch.Draw(pixel, itemRect, new Color(40, 40, 40) * 0.8f);
                }

                if (pixel != null && font != null && item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(spriteBatch, pixel, font, itemRect, item.Details.Level,
                        ItemGridRenderHelper.GetUpgradeLevelColor,
                        ItemGridRenderHelper.GetUpgradeLevelBadgeBg(item.Details.Level));
                }

                if (pixel != null && IsItemDamagedAndRepairable(item, kv.Key, IsNpcRepairModeActive, out int eqMaxDur))
                {
                    if (IsAnyRepairModeActive)
                    {
                        DrawDamagedRepairOverlay(spriteBatch, pixel, font, itemRect, item.Durability, eqMaxDur);
                    }
                    else if (item.Durability <= eqMaxDur * 0.3f)
                    {
                        Color warnBorder = item.Durability <= eqMaxDur * 0.15f ? OrnateStyle.Danger : new Color(255, 160, 56);
                        UiDrawHelper.DrawBorder(spriteBatch, itemRect, warnBorder * (0.85f * Alpha), 2);
                    }
                }
            }
        }

        private void DrawDamagedRepairOverlay(SpriteBatch spriteBatch, Texture2D pixel, SpriteFont font, Rectangle itemRect, int durability, int maxDurability)
        {
            double t = _currentGameTime?.TotalGameTime.TotalSeconds ?? 0.0;
            float pulse = 0.70f + 0.30f * (float)Math.Sin(t * 6.0);
            bool critical = durability <= maxDurability * 0.25f;
            Color accent = critical ? new Color(255, 86, 72) : new Color(255, 186, 66);

            spriteBatch.Draw(pixel, itemRect, accent * (0.18f * pulse * Alpha));
            UiDrawHelper.DrawBorder(spriteBatch, itemRect, accent * (0.95f * pulse * Alpha), 2);

            if (font == null)
                return;

            string tag = "修";
            const float scale = 0.32f;
            Vector2 sz = font.MeasureString(tag) * scale;
            int bw = (int)MathF.Ceiling(sz.X) + 6;
            int bh = (int)MathF.Ceiling(sz.Y) + 2;
            var badge = new Rectangle(itemRect.Right - bw - 1, itemRect.Bottom - bh - 1, bw, bh);
            spriteBatch.Draw(pixel, badge, new Color(148, 38, 22, 230) * Alpha);
            UiDrawHelper.DrawBorder(spriteBatch, badge, accent * Alpha, 1);
            spriteBatch.DrawString(font, tag, new Vector2(badge.X + 3, badge.Y + 1), new Color(255, 244, 200) * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private Texture2D ResolveItemTexture(InventoryItem item, int width, int height)
        {
            if (item == null)
            {
                return null;
            }

            string texturePath = item.Definition?.TexturePath;
            if (string.IsNullOrEmpty(texturePath))
            {
                return null;
            }

            bool isBmd = texturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase);

            if (!isBmd)
            {
                if (_itemTextureCache.TryGetValue(texturePath, out var cachedTexture) && cachedTexture != null)
                {
                    return cachedTexture;
                }

                var texture = TextureLoader.Instance.GetTexture2D(texturePath);
                if (texture != null)
                {
                    _itemTextureCache[texturePath] = texture;
                }
                return texture;
            }

            bool isHovered = item == _hoveredItem;

            // Material animation for non-hovered items (if enabled)
            if (!isHovered && Constants.ENABLE_ITEM_MATERIAL_ANIMATION)
            {
                try
                {
                    var animatedMaterial = BmdPreviewRenderer.GetMaterialAnimatedPreview(item, width, height, _currentGameTime);
                    if (animatedMaterial != null)
                    {
                        return animatedMaterial;
                    }
                }
                catch
                {
                    // ignore and fall back below
                }
            }

            if (isHovered)
            {
                try
                {
                    return BmdPreviewRenderer.GetSmoothAnimatedPreview(item, width, height, _currentGameTime);
                }
                catch
                {
                    return null;
                }
            }

            try
            {
                // The renderer owns the targets and invalidates them on device loss
                // and cache eviction. A second cache can retain a freed/reused target.
                return BmdPreviewRenderer.GetPreview(item, width, height);
            }
            catch
            {
                return null;
            }
        }

        private void DrawGridOverlays(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel == null)
            {
                return;
            }

            bool showBagPage = !IsMobilePagedLayout || _mobilePage == 0;
            bool showEquipPage = !IsMobilePagedLayout || _mobilePage == 1;
            Rectangle gridRect = Translate(_gridRect);
            var dragged = _pickedItem_renderer_item() ?? VaultControl.Instance?.GetDraggedItem() ?? ChaosMixControl.Instance?.GetDraggedItem();

            // When holding an upgrade jewel (PC drag or Mobile tap-enhance), softly highlight all
            // valid upgradeable items on the currently visible page (Bag on page 0, Equipped on page 1).
            if (dragged != null && IsUpgradeJewel(dragged))
            {
                if (showBagPage)
                {
                    foreach (var candidate in _items)
                    {
                        if (candidate == null || !CanJewelTargetItem(dragged, candidate, targetIsEquipped: false, equipSlot: -1, out _))
                            continue;

                        if (!TryGetVisibleBagItemRect(candidate, gridRect.Location, out Rectangle itemRect))
                            continue;
                        spriteBatch.Draw(pixel, itemRect, new Color(255, 215, 70) * 0.24f);
                    }
                }

                if (showEquipPage)
                {
                    foreach (var kv in _equippedItems)
                    {
                        if (kv.Value == null || !_equipSlots.TryGetValue(kv.Key, out var eqLayout))
                            continue;
                        if (!CanJewelTargetItem(dragged, kv.Value, targetIsEquipped: true, equipSlot: kv.Key, out _))
                            continue;

                        Rectangle eqRect = Translate(eqLayout.Rect);
                        bool hoveredEq = _hoveredEquipSlot == kv.Key;
                        spriteBatch.Draw(pixel, eqRect, hoveredEq ? new Color(110, 245, 130) * 0.42f : new Color(255, 215, 70) * 0.24f);
                    }
                }
            }

            if (!showBagPage)
                return;

            bool isOverGrid = IsMouseOverGrid();
            if (!isOverGrid)
            {
                return;
            }

            if (dragged != null)
            {
                if (_hoveredSlot.X >= 0 && _hoveredSlot.Y >= 0)
                {
                    var targetOnSlot = _itemGrid[_hoveredSlot.X, _hoveredSlot.Y];
                    if (targetOnSlot != null && IsUpgradeJewel(dragged) &&
                        CanJewelTargetItem(dragged, targetOnSlot, targetIsEquipped: false, equipSlot: -1, out _))
                    {
                        if (TryGetVisibleBagItemRect(targetOnSlot, gridRect.Location, out Rectangle targetRect))
                            spriteBatch.Draw(pixel, targetRect, new Color(110, 245, 130) * 0.45f);
                    }
                    else
                    {
                        bool canPlace = CanPlaceItem(dragged, _hoveredSlot);
                        Color overlay = canPlace ? Color.GreenYellow * 0.5f : Color.Red * 0.6f;

                        int visTop = Math.Max(0, _hoveredSlot.Y - BagVisibleRowStart);
                        int visBot = Math.Min(BagVisibleRowCount, _hoveredSlot.Y + dragged.Definition.Height - BagVisibleRowStart);
                        if (visBot > visTop)
                        {
                            Rectangle dropRect = new(
                                gridRect.X + _hoveredSlot.X * GridCellWidth,
                                gridRect.Y + visTop * GridCellHeight,
                                dragged.Definition.Width * GridCellWidth,
                                (visBot - visTop) * GridCellHeight);

                            spriteBatch.Draw(pixel, dropRect, overlay);
                        }
                    }
                }
            }
            else
            {
                if (IsMobileLargeBagView)
                {
                    if (_hoveredItem != null && TryGetVisibleBagItemRect(_hoveredItem, gridRect.Location, out Rectangle hovItemRect))
                    {
                        spriteBatch.Draw(pixel, hovItemRect, Theme.SlotHover * (0.45f * Alpha));
                        UiDrawHelper.DrawBorder(spriteBatch, hovItemRect, Theme.Secondary * Alpha, 1);
                    }
                    else if (_hoveredSlot.X >= 0 && _hoveredSlot.Y >= BagVisibleRowStart && _hoveredSlot.Y < BagVisibleRowStart + BagVisibleRowCount)
                    {
                        int visRow = _hoveredSlot.Y - BagVisibleRowStart;
                        Rectangle hovCell = new(
                            gridRect.X + _hoveredSlot.X * GridCellWidth,
                            gridRect.Y + visRow * GridCellHeight,
                            GridCellWidth,
                            GridCellHeight);
                        spriteBatch.Draw(pixel, hovCell, Theme.SlotHover * (0.45f * Alpha));
                    }
                }
                else
                {
                    // Match vault/NPC shop hover overlays: highlight hovered slot and occupied slots only
                    ItemGridRenderHelper.DrawGridOverlays(
                        spriteBatch,
                        pixel,
                        LayoutRectangle,
                        _gridRect,
                        _hoveredItem,
                        _hoveredSlot,
                        GridCellWidth,
                        GridCellHeight,
                        Theme.SlotHover,
                        Theme.Secondary,
                        Alpha);
                }
            }
        }

        private void DrawEquipHighlights(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            if (pixel == null || _hoveredEquipSlot < 0)
            {
                return;
            }

            if (!_equipSlots.TryGetValue((byte)_hoveredEquipSlot, out var layout))
            {
                return;
            }

            Rectangle rect = Translate(layout.Rect);
            Color overlay = layout.AccentRed ? Theme.Danger * 0.45f : Theme.Secondary * 0.45f;
            spriteBatch.Draw(pixel, rect, overlay);

            // Border highlight
            Color light = layout.AccentRed ? Theme.Danger : Theme.Accent;
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1), light * 0.8f);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), Theme.BorderOuter);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, 1, rect.Height), light * 0.6f);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height), Theme.BorderOuter);
        }

        private void DrawTexts(SpriteBatch spriteBatch)
        {
            if (_font == null)
            {
                return;
            }

            Vector2 basePosition = LayoutRectangle.Location.ToVector2();
            foreach (var entry in _texts)
            {
                if (entry == null || !entry.Visible || string.IsNullOrEmpty(entry.Text))
                {
                    continue;
                }

                float textScale = entry.FontScale * Scale;
                Vector2 pos = basePosition + entry.BasePosition * Scale;
                Vector2 size = _font.MeasureString(entry.Text) * textScale;

                switch (entry.Alignment)
                {
                    case TextAlignment.Center:
                        pos.X -= size.X * 0.5f;
                        break;
                    case TextAlignment.Right:
                        pos.X -= size.X;
                        break;
                }

                spriteBatch.DrawString(_font, entry.Text, pos, entry.Color * Alpha, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
            }
        }

        private void DrawChrome(SpriteBatch spriteBatch)
        {
            if (GraphicsManager.Instance?.Pixel == null)
            {
                return;
            }

            if (IsSeason6)
            {
                DrawSeason6Chrome(spriteBatch);
                return;
            }

            DrawOrnateChrome(spriteBatch);
        }

        private void DrawSeason6Chrome(SpriteBatch spriteBatch)
        {
            var closeRect = Translate(_closeButtonRect);
            if (IsUsableTexture(_s6Close))
            {
                spriteBatch.Draw(_s6Close, closeRect, Color.White);
            }
            else
            {
                DrawCloseButton(spriteBatch);
            }

            DrawSeason6Button(spriteBatch, _footerSortButtonRect, "整", _sortFooterHovered, _s6ButtonGold);
            DrawSeason6Button(spriteBatch, _footerLeftButtonRect, "$", _leftFooterHovered, _s6ButtonDark);
            DrawShopButtonState(spriteBatch);
            string buttonText = (_networkManager?.GetCharacterState()?.Level >= _repairEnableLevel) ? "R" : "+";
            DrawSeason6Button(spriteBatch, _footerRightButtonRect, buttonText, _rightFooterHovered, _s6ButtonGold);
        }

        /// <summary>The personal shop editor when it is open and accepts new items, otherwise null.</summary>
        private OwnPlayerShopControl OwnPlayerShop =>
            Scene is Client.Main.Scenes.GameScene { OwnPlayerShop: { Visible: true } ownShop } &&
            _networkManager?.GetCharacterState()?.IsPlayerShopOpen != true
                ? ownShop
                : null;

        /// <summary>Marks the personal shop button while the shop is open and labels both footer buttons on hover.</summary>
        private void DrawShopButtonState(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var shopRect = Translate(_footerLeftButtonRect);
            if (_networkManager?.GetCharacterState()?.IsPlayerShopOpen == true)
            {
                UiDrawHelper.DrawBorder(spriteBatch, shopRect, Theme.Success * Alpha, 2);
                spriteBatch.Draw(pixel, new Rectangle(shopRect.Right - 7, shopRect.Y + 2, 5, 5), Theme.Success * Alpha);
            }

            if (_font == null || (!_leftFooterHovered && !_rightFooterHovered)) return;

            string label;
            Rectangle anchor;
            if (_leftFooterHovered)
            {
                bool open = _networkManager?.GetCharacterState()?.IsPlayerShopOpen == true;
                label = open ? "Personal Shop (open)" : "Personal Shop";
                anchor = shopRect;
            }
            else
            {
                label = _isRepairMode ? "Repair mode: ON (L)" : "Repair mode (L)";
                anchor = Translate(_footerRightButtonRect);
            }

            const float scale = 0.36f;
            Vector2 size = _font.MeasureString(label) * scale;
            var box = new Rectangle((int)(anchor.Center.X - size.X / 2f) - 6, anchor.Y - (int)size.Y - 10, (int)size.X + 12, (int)size.Y + 6);
            spriteBatch.Draw(pixel, box, Color.Black * 0.85f * Alpha);
            UiDrawHelper.DrawBorder(spriteBatch, box, Theme.BorderInner * Alpha);
            spriteBatch.DrawString(_font, label, new Vector2(box.X + 6, box.Y + 3), Theme.TextWhite * Alpha,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawSeason6Button(SpriteBatch spriteBatch, Rectangle localRect, string text,
                                       bool hovered, Texture2D texture)
        {
            var rect = Translate(localRect);
            if (IsUsableTexture(texture))
                spriteBatch.Draw(texture, FitTexture(texture, rect), Color.White);
            else
                DrawFooterButton(spriteBatch, localRect, text, hovered);

            if (_font == null)
                return;

            float scale = 0.42f;
            Vector2 size = _font.MeasureString(text) * scale;
            Vector2 pos = new(rect.X + (rect.Width - size.X) / 2f, rect.Y + (rect.Height - size.Y) / 2f);
            spriteBatch.DrawString(_font, text, pos + Vector2.One, Color.Black * 0.55f,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, text, pos, Theme.TextWhite,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawCloseButton(SpriteBatch spriteBatch)
        {
            var rect = Translate(_closeButtonRect);
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            bool hovered = _closeHovered;

            // Hover glow
            if (hovered)
            {
                var glowRect = new Rectangle(rect.X - 3, rect.Y - 3, rect.Width + 6, rect.Height + 6);
                spriteBatch.Draw(pixel, glowRect, Theme.Danger * 0.3f);
            }

            // Button background - circular feel with rounded corners simulated
            Color bgColor = hovered ? new Color(180, 60, 50) : new Color(140, 50, 45);
            spriteBatch.Draw(pixel, rect, bgColor);

            // Highlight
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 2),
                            hovered ? new Color(255, 120, 100) : new Color(200, 90, 80));

            // Border
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1), new Color(100, 30, 25));
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), new Color(60, 20, 15));

            // X icon
            if (_font != null)
            {
                string text = "X";
                float scale = 0.5f;
                Vector2 size = _font.MeasureString(text) * scale;
                Vector2 pos = new(rect.X + (rect.Width - size.X) / 2, rect.Y + (rect.Height - size.Y) / 2);

                spriteBatch.DrawString(_font, text, pos + Vector2.One, Color.Black * 0.5f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, text, pos, Color.White,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private void DrawFooterButton(SpriteBatch spriteBatch, Rectangle rectLocal, string text, bool hovered)
        {
            var rect = Translate(rectLocal);
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            // Hover glow
            if (hovered)
            {
                var glowRect = new Rectangle(rect.X - 2, rect.Y - 2, rect.Width + 4, rect.Height + 4);
                spriteBatch.Draw(pixel, glowRect, Theme.Accent * 0.3f);
            }

            // Button background
            Color bgTop = hovered ? Theme.BgLighter : Theme.BgLight;
            Color bgBottom = hovered ? Theme.BgMid : Theme.BgDark;
            UiDrawHelper.DrawVerticalGradient(spriteBatch, rect, bgTop, bgBottom);

            // Border
            Color borderTop = hovered ? Theme.Accent : Theme.BorderInner;
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1), borderTop);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), Theme.BorderOuter);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, 1, rect.Height), borderTop * 0.7f);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height), Theme.BorderOuter);

            // Inner highlight
            if (hovered)
            {
                spriteBatch.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, 1), Theme.AccentBright * 0.3f);
            }

            // Text
            if (_font != null)
            {
                float scale = 0.55f;
                Vector2 size = _font.MeasureString(text) * scale;
                Vector2 pos = new(rect.X + (rect.Width - size.X) / 2, rect.Y + (rect.Height - size.Y) / 2);

                spriteBatch.DrawString(_font, text, pos + new Vector2(1, 1), Color.Black * 0.6f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, text, pos, hovered ? Theme.AccentBright : Theme.Accent,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        /// <summary>
        /// Event entry items used from the inventory (NewUIMyInventory.cpp): Armor of Guardsman (13,29) and the
        /// Chaos Castle free ticket (13,121) ask for the Chaos Castle opening state (0x91) and enter after the
        /// confirmation; the Devil Square / Blood Castle / Illusion Temple free tickets (13,46 / 13,47 / 13,61) show the
        /// opening state of their event.
        /// </summary>
        private bool TryUseEventTicket(InventoryItem item)
        {
            if (item?.Definition == null || item.Definition.Group != 13) return false;
            byte type = item.Definition.Id switch
            {
                29 or 121 => 4,
                46 => 1,
                47 => 2,
                61 => 5,
                _ => 0,
            };
            if (type == 0) return false;

            var state = _networkManager?.GetCharacterState();
            var service = _networkManager?.GetCharacterService();
            if (state == null || service == null) return true;

            if (type == 4 && !IsHeroInSafeZone(state))
            {
                RequestDialog.ShowInfo("该物品只能在安全区内使用。");
                return true;
            }

            byte slot = BagGridToServerSlot(item.GridPosition);
            // OpenMU falls back to the definition with GameLevel == level when the character is out of range; levels start at 1.
            byte level = (byte)Math.Clamp(item.Details.Level, 1, 255);
            state.PendingEventTicket = (type, level, slot);
            _ = service.SendMiniGameOpeningStateRequestAsync(type, level);
            return true;
        }

        private static bool IsHeroInSafeZone(Core.Client.CharacterState state)
        {
            if (MuGame.Instance?.ActiveScene?.World is not WorldControl world || world.Terrain == null) return true;
            byte tileX = state.PositionX;
            byte tileY = state.PositionY;
            if (world is WalkableWorldControl walkable && walkable.Walker != null)
            {
                tileX = (byte)Math.Clamp((int)walkable.Walker.Location.X, 0, Constants.TERRAIN_SIZE - 1);
                tileY = (byte)Math.Clamp((int)walkable.Walker.Location.Y, 0, Constants.TERRAIN_SIZE - 1);
            }
            return world.Terrain.RequestTerrainFlag(tileX, tileY).HasFlag(Client.Data.ATT.TWFlags.SafeZone);
        }

        /// <summary>
        /// Dark Raven (13,5) and Dark Horse (13,4): level, experience and health from PetInfoResponse (0xA9),
        /// requested on hover like giPetManager::RequestPetInfo in the original client.
        /// </summary>
        /// <summary>
        /// giPetManager::RequestPetInfo (GIPetManager.cpp:258): asks the server for the Dark Horse / Dark Raven info (0xA9)
        /// and returns the received PET_INFO for the tooltip (RenderPetItemInfo), or null while it is not known yet.
        /// </summary>
        private Core.Utilities.ItemTooltip.SourcePetInfo GetPetInfo(InventoryItem item)
        {
            if (item?.Definition == null || item.Definition.Group != 13 || item.Definition.Id is not (4 or 5)) return null;
            byte slot = _hoveredEquipSlot >= 0
                ? (byte)_hoveredEquipSlot
                : BagGridToServerSlot(item.GridPosition);
            var state = _networkManager?.GetCharacterState();
            if (state == null) return null;

            if (state.ShouldRequestPetInfo(0, slot))
                _ = _networkManager.GetCharacterService()?.SendPetInfoRequestAsync(item.Definition.Id == 5 ? (byte)0 : (byte)1, 0, slot);

            if (!state.TryGetPetInfo(0, slot, out var info)) return null;
            return new Core.Utilities.ItemTooltip.SourcePetInfo
            {
                m_dwPetType = item.Definition.Id == 5 ? Core.Utilities.ItemTooltip.SourcePetInfo.PET_TYPE_DARK_SPIRIT : Core.Utilities.ItemTooltip.SourcePetInfo.PET_TYPE_DARK_HORSE,
                m_wLevel = info.Level,
                m_dwExp1 = info.Experience,
                m_wLife = info.Health,
            };
        }

        private void AppendPetInfo(List<(string text, Color color)> lines, InventoryItem item)
        {
            if (item?.Definition == null || item.Definition.Group != 13 || item.Definition.Id is not (4 or 5)) return;
            byte slot = _hoveredEquipSlot >= 0
                ? (byte)_hoveredEquipSlot
                : BagGridToServerSlot(item.GridPosition);
            var state = _networkManager?.GetCharacterState();
            if (state == null) return;

            if (state.ShouldRequestPetInfo(0, slot))
                _ = _networkManager.GetCharacterService()?.SendPetInfoRequestAsync(item.Definition.Id == 5 ? (byte)0 : (byte)1, 0, slot);

            if (state.TryGetPetInfo(0, slot, out var info))
            {
                lines.Add(($"Pet Level: {info.Level}", new Color(255, 210, 120)));
                lines.Add(($"Pet Experience: {info.Experience:N0}", new Color(200, 200, 200)));
                lines.Add(($"Pet Life: {info.Health}%", info.Health < 30 ? new Color(255, 100, 100) : new Color(140, 230, 140)));
            }
        }

        private void DrawTooltip(SpriteBatch spriteBatch)
        {
            if (_pickedItem_renderer_item() != null || _hoveredItem == null || _font == null)
                return;

            var tooltipContext = new Core.Utilities.ItemTooltip.ItemTooltipContext
            {
                Type = Core.Utilities.ItemTooltip.ItemTooltipType.Inventory,
                NpcShopOpen = NpcShopControl.IsOpen,
                IsEquipped = _hoveredEquipSlot >= 0,
                InventorySlot = _hoveredEquipSlot >= 0 ? null : BagGridToServerSlot(_hoveredItem.GridPosition),
                PetInfo = GetPetInfo(_hoveredItem),
            };
            // Self repair (inventory repair button): TOOLTIP_TYPE_REPAIR -> RenderRepairInfo; otherwise RenderItemInfo.
            var lines = _isRepairMode && !NpcShopControl.IsOpen
                ? ItemUiHelper.BuildRepairTooltipLines(_hoveredItem, npcRepairShop: false, tooltipContext)
                : ItemUiHelper.BuildTooltipLines(_hoveredItem, tooltipContext);
            if (lines.Count == 0)
                return;
            if (_isRepairMode || NpcShopControl.IsOpen)
            {
                // Prices and repair costs are part of the original tooltip rows.
            }
            else if (_hoveredEquipSlot < 0 && OwnPlayerShop != null)
            {
                lines.Add(("Right-click or drag: add to personal shop", Theme.TextGold));
            }
            if (_hoveredEquipSlot < 0 && IsSkillBookAlreadyLearned(_hoveredItem, out _))
            {
                lines.Add(("[已学习该技能]", new Color(110, 235, 145)));
            }
            if (IsMobileTouch && !_isRepairMode)
            {
                bool isSkillBook = _hoveredEquipSlot < 0 && _hoveredItem.Definition?.IsSkillLearningConsumable() == true;
                bool isLearned = isSkillBook && IsSkillBookAlreadyLearned(_hoveredItem, out _);
                bool isJewelUpgrade = _hoveredEquipSlot < 0 && _hoveredItem.Definition?.IsUpgradeJewel() == true;
                bool isCraftingJewel = _hoveredEquipSlot < 0 && _hoveredItem.Definition?.IsCraftingJewel() == true;
                bool canUse = _hoveredEquipSlot < 0 && CanMobileConsumeItem(_hoveredItem);
                bool isChaosCastleTicket = _hoveredEquipSlot < 0 && IsChaosCastleEntryTicket(_hoveredItem);
                bool isDropBox = _hoveredEquipSlot < 0 && IsDropRewardBox(_hoveredItem);
                bool isPassiveCharm = _hoveredEquipSlot < 0 && IsPassiveInventoryCharm(_hoveredItem);
                byte eqTarget = 0;
                bool canEquip = _hoveredEquipSlot < 0 && !canUse && !isDropBox && !isJewelUpgrade && !isCraftingJewel && TryResolveTargetEquipSlot(_hoveredItem, out eqTarget);
                bool willSwap = canEquip && CollectConflictingEquipSlots(_hoveredItem.Definition, eqTarget).Count > 0;
                string mobileHint = _hoveredEquipSlot >= 0
                    ? (CanPlayerRepairNow() && IsItemDamagedAndRepairable(_hoveredItem, (byte)_hoveredEquipSlot, IsNpcRepairShopOpen, out _)
                        ? "点下方「修理」直接修满，或点「卸下」"
                        : "点下方「卸下」或双击卸下")
                    : (ChaosMixControl.Instance?.Visible == true)
                        ? "点下方「放入合成」或长按拖入合成槽"
                        : isJewelUpgrade
                            ? "点下方「移动」拿起后点空格移动，或点装备强化"
                            : isCraftingJewel
                                ? "点下方「移动」拿起后点空格移动，或长按拖动"
                                : isLearned
                                    ? "该技能已学习（无需重复学习）"
                                    : isSkillBook
                                        ? "点下方「学习技能」或双击学习"
                                        : (NpcShopControl.IsOpen && _hoveredEquipSlot < 0)
                                            ? "点下方「出售」或长按拖动"
                                            : canUse
                                                ? (isChaosCastleTicket ? "点下方「进入」或双击进入赤色要塞" : "点下方「使用」或双击使用")
                                                : isDropBox
                                                    ? "点下方「扔出」或双击扔到地面开启"
                                                    : canEquip
                                                    ? (willSwap ? "点下方「替换」或双击替换" : "点下方「穿戴」或双击穿戴")
                                                    : isPassiveCharm
                                                        ? GetPassiveCharmMobileHint(_hoveredItem, _hoveredEquipSlot < 0 ? BagGridToServerSlot(_hoveredItem.GridPosition) : null)
                                                        : "长按拿起拖动";
                Color hintColor = isPassiveCharm && _hoveredEquipSlot < 0 &&
                                  PassiveCharmHelper.GetStatus(_networkManager?.GetCharacterState(),
                                      _hoveredItem.Definition.Group, _hoveredItem.Definition.Id, _hoveredItem.Durability,
                                      true, BagGridToServerSlot(_hoveredItem.GridPosition)) == PassiveCharmStatus.Active
                    ? new Color(118, 244, 148)
                    : Theme.TextGold;
                lines.Add((mobileHint, hintColor));
            }
            const float scale = 0.37f;
            const int lineSpacing = 3;
            const int paddingX = 10;
            const int paddingY = 9;

            // Calculate tooltip size
            int maxWidth = 0;
            int totalHeight = 0;

            foreach (var (text, _) in lines)
            {
                Vector2 sz = _font.MeasureString(text) * scale;
                maxWidth = Math.Max(maxWidth, (int)MathF.Ceiling(sz.X));
                totalHeight += (int)MathF.Ceiling(sz.Y) + lineSpacing;
            }

            // Add separator after the first line
            totalHeight += 6;

            int tooltipWidth = maxWidth + paddingX * 2;
            int tooltipHeight = totalHeight + paddingY * 2;

            Point mousePosition = MuGame.Instance.UiMouseState.Position;

            // Hovered item position
            Rectangle hoveredItemRect;
            if (_hoveredEquipSlot >= 0 && _equipSlots.TryGetValue((byte)_hoveredEquipSlot, out var layout))
            {
                hoveredItemRect = Translate(layout.Rect);
            }
            else
            {
                Point gridTopLeft = Translate(_gridRect).Location;
                if (!TryGetVisibleBagItemRect(_hoveredItem, gridTopLeft, out hoveredItemRect))
                {
                    hoveredItemRect = new Rectangle(
                        gridTopLeft.X + _hoveredItem.GridPosition.X * GridCellWidth,
                        gridTopLeft.Y,
                        _hoveredItem.Definition.Width * GridCellWidth,
                        GridCellHeight);
                }
            }

            // The tooltip is drawn at full size outside the scaled window.
            hoveredItemRect = ToScreen(hoveredItemRect);

            // On mobile, dock tooltips outside the entire inventory frame (to its left, or right if near
            // the left edge) so tall tooltips never cover inventory slots or the bottom Sell/Use action bar.
            Rectangle windowRect = DisplayRectangle;
            if (!IsSeason6)
            {
                Color rarity = _hoveredItem.Details.IsExcellent ? Theme.GlowExcellent :
                               _hoveredItem.Details.IsAncient ? Theme.GlowAncient :
                               _hoveredItem.Details.Level >= 7 ? OrnateStyle.Gold :
                               OrnateStyle.TextLight;
                if (IsMobileTouch)
                {
                    bool dockButtons = !IsAnyRepairModeActive && !_mobileJewelTapMode &&
                                       _mobilePreviewItem != null && _hoveredItem == _mobilePreviewItem;
                    int avoidLeft = windowRect.X;
                    int avoidRight = windowRect.Right;
                    if (Client.Main.Controls.UI.Game.Trade.TradeControl.Instance is { Visible: true } tradeWin)
                    {
                        avoidLeft = Math.Min(avoidLeft, tradeWin.DisplayRectangle.X);
                        avoidRight = Math.Max(avoidRight, tradeWin.DisplayRectangle.Right);
                    }
                    Rectangle mobileAvoid = new(avoidLeft, hoveredItemRect.Y, Math.Max(1, avoidRight - avoidLeft), hoveredItemRect.Height);
                    Rectangle cardRect = OrnateItemUi.Tooltip(
                        spriteBatch, lines, rarity, mobileAvoid, near: null,
                        extraBottomHeight: dockButtons ? 48 : 0,
                        minWidth: dockButtons ? 248 : 0);
                    if (dockButtons && !cardRect.IsEmpty)
                    {
                        _mobileTooltipCardRect = cardRect;
                        ComputeMobileActionBarRects(out bool showUse, out string useLabel, out bool showSecondary, out string secondaryLabel);
                        if (!_mobileActionBarRect.IsEmpty)
                        {
                            DrawStyledActionBarContent(spriteBatch, showUse, useLabel, showSecondary, secondaryLabel, drawOuterBox: false);
                        }
                    }
                }
                else
                {
                    OrnateItemUi.Tooltip(spriteBatch, lines, rarity, hoveredItemRect, mousePosition);
                }
                return;
            }

            // Tooltip positioning
            Rectangle screenBounds = new(0, 0, UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            Rectangle tooltipRect;
            if (IsMobileTouch)
            {
                tooltipRect = new Rectangle(windowRect.X - tooltipWidth - 10, hoveredItemRect.Y, tooltipWidth, tooltipHeight);
                if (tooltipRect.X < 10)
                {
                    tooltipRect.X = windowRect.Right + 10;
                }
            }
            else
            {
                tooltipRect = new Rectangle(mousePosition.X + 16, mousePosition.Y + 16, tooltipWidth, tooltipHeight);

                // Avoid overlapping the item
                if (tooltipRect.Intersects(hoveredItemRect))
                {
                    // Try left side
                    tooltipRect.X = hoveredItemRect.X - tooltipWidth - 8;
                    tooltipRect.Y = hoveredItemRect.Y;

                    if (tooltipRect.X < 10 || tooltipRect.Intersects(hoveredItemRect))
                    {
                        // Try above
                        tooltipRect.X = hoveredItemRect.X;
                        tooltipRect.Y = hoveredItemRect.Y - tooltipHeight - 8;

                        if (tooltipRect.Y < 10)
                        {
                            // Under the item
                            tooltipRect.X = hoveredItemRect.X;
                            tooltipRect.Y = hoveredItemRect.Bottom + 8;
                        }
                    }
                }
            }

            // Clamp to screen bounds
            tooltipRect.X = Math.Clamp(tooltipRect.X, 10, Math.Max(10, screenBounds.Right - tooltipRect.Width - 10));
            tooltipRect.Y = Math.Clamp(tooltipRect.Y, 10, Math.Max(10, screenBounds.Bottom - tooltipRect.Height - 10));

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            // ═══════════════════════════════════════════════════════════
            // TOOLTIP BACKGROUND
            // ═══════════════════════════════════════════════════════════

            // Drop shadow
            var shadowRect = new Rectangle(tooltipRect.X + 4, tooltipRect.Y + 4, tooltipRect.Width, tooltipRect.Height);
            spriteBatch.Draw(pixel, shadowRect, Color.Black * 0.5f);

            // Main background
            UiDrawHelper.DrawVerticalGradient(spriteBatch, tooltipRect, new Color(20, 24, 32, 252), new Color(12, 14, 18, 254));

            // Border color based on item rarity
            bool isExcellent = _hoveredItem.Details.IsExcellent;
            bool isAncient = _hoveredItem.Details.IsAncient;
            bool isHighLevel = _hoveredItem.Details.Level >= 7;

            Color borderColor = isExcellent ? Theme.GlowExcellent :
                                isAncient ? Theme.GlowAncient :
                                isHighLevel ? Theme.Accent :
                                Theme.TextWhite;

            // Uniform border all around
            const int borderThickness = 2;
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Y, tooltipRect.Width, borderThickness), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Bottom - borderThickness, tooltipRect.Width, borderThickness), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X, tooltipRect.Y, borderThickness, tooltipRect.Height), borderColor);
            spriteBatch.Draw(pixel, new Rectangle(tooltipRect.Right - borderThickness, tooltipRect.Y, borderThickness, tooltipRect.Height), borderColor);

            // ═══════════════════════════════════════════════════════════
            // TOOLTIP TEXT
            // ═══════════════════════════════════════════════════════════

            int textY = tooltipRect.Y + paddingY;
            bool isFirstLine = true;

            for (int row = 0; row < lines.Count; row++)
            {
                var (text, color) = lines[row];
                Vector2 textSize = _font.MeasureString(text) * scale;
                int textX = tooltipRect.X + (tooltipRect.Width - (int)textSize.X) / 2;

                // Shadow
                spriteBatch.DrawString(_font, text, new Vector2(textX + 1, textY + 1), Color.Black * 0.7f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                // Text
                Color lineColor = color;
                ItemUiHelper.DrawTooltipRow(spriteBatch, _font, lines, row, text, new Vector2(textX, textY), lineColor, scale,
                    new Rectangle(tooltipRect.X + 4, textY, tooltipRect.Width - 8, (int)MathF.Ceiling(textSize.Y)));

                textY += (int)textSize.Y + lineSpacing;

                // Separator after item name
                if (isFirstLine)
                {
                    textY += 2;
                    spriteBatch.Draw(pixel, new Rectangle(tooltipRect.X + 8, textY, tooltipRect.Width - 16, 1), borderColor * 0.3f);
                    textY += 4;
                    isFirstLine = false;
                }
            }
        }

        private Rectangle Translate(Rectangle rect)
        {
            return new Rectangle(LayoutRectangle.X + rect.X, LayoutRectangle.Y + rect.Y, rect.Width, rect.Height);
        }

        private void ReleasePickedItem()
        {
            _pickedItemRenderer.ReleaseItem();
            ResetPickedState();
        }

        private void ResetPickedState()
        {
            _pickedItemOriginalGrid = new Point(-1, -1);
            _pickedFromBagSection = -1;
            _pickedFromEquipSlot = -1;
            _itemDragMoved = false;
            _mobileJewelTapMode = false;
        }

        private string GetPassiveCharmMobileHint(InventoryItem item, byte? bagSlot)
        {
            var status = PassiveCharmHelper.GetStatus(
                _networkManager?.GetCharacterState(),
                item.Definition.Group,
                item.Definition.Id,
                item.Durability,
                bagSlot.HasValue,
                bagSlot);

            return status switch
            {
                PassiveCharmStatus.Active => "● 当前已生效（打开角色属性 C 可直接看到绿色加成）",
                PassiveCharmStatus.DuplicateInBag => "○ 同款光环已生效，此件不重复叠加",
                PassiveCharmStatus.Expired => "○ 耐久为 0，当前未生效",
                _ => "○ 放入背包即可自动生效"
            };
        }

        private int GetUnlockedBagExtensionCount()
        {
            var state = _networkManager?.GetCharacterState();
            if (state == null)
                return 0;

            int unlocked = Math.Clamp((int)state.InventoryExpansionState, 0, 2);
            foreach (var key in state.GetInventoryItems().Keys)
            {
                if (key >= InventoryExt2SlotOffset && key < InventoryExt2SlotOffset + (Columns * InventoryExtRows))
                    unlocked = Math.Max(unlocked, 2);
                else if (key >= InventoryExt1SlotOffset && key < InventoryExt2SlotOffset)
                    unlocked = Math.Max(unlocked, 1);
            }
            return unlocked;
        }

        internal int ActiveBagSlotOffset => GetSlotOffsetForSection(_bagSection);

        private int ActiveBagRows => GetRowsForSection(_bagSection);

        internal byte BagGridToServerSlot(Point grid) => (byte)(ActiveBagSlotOffset + (grid.Y * Columns) + grid.X);

        private static int GetSlotOffsetForSection(int section) => section switch
        {
            1 => InventoryExt1SlotOffset,
            2 => InventoryExt2SlotOffset,
            _ => InventorySlotOffsetConstant
        };

        private static int GetRowsForSection(int section) => section == 0 ? Rows : InventoryExtRows;

        private byte GetPickedBagServerSlot()
        {
            int section = _pickedFromBagSection >= 0 ? _pickedFromBagSection : _bagSection;
            return (byte)(GetSlotOffsetForSection(section) + (_pickedItemOriginalGrid.Y * Columns) + _pickedItemOriginalGrid.X);
        }

        private void SwitchBagSection(int targetSection, int targetSubPage = 0)
        {
            int unlocked = GetUnlockedBagExtensionCount();
            int clamped = Math.Clamp(targetSection, 0, unlocked);
            int clampedSubPage = (IsMobileLargeGrid && clamped == 0) ? Math.Clamp(targetSubPage, 0, 1) : 0;
            bool sectionChanged = _bagSection != clamped;
            bool subPageChanged = _bagSubPage != clampedSubPage;
            bool pageChanged = IsMobilePagedLayout && _mobilePage != 0;
            _bagSection = clamped;
            _bagSubPage = clampedSubPage;
            if (IsMobilePagedLayout)
            {
                _mobilePage = 0;
            }

            if (sectionChanged || subPageChanged || pageChanged)
            {
                _hoveredItem = null;
                _hoveredSlot = new Point(-1, -1);
                _hoveredEquipSlot = -1;
                ClearMobilePreview();
            }

            if (pageChanged)
            {
                SyncPanelScaleIfNeeded(forceDock: true);
            }

            if (sectionChanged)
            {
                RefreshInventoryContent();
            }
        }

        private readonly record struct BagHeaderTab(Rectangle Rect, string Label, int Section, bool IsEquip, int SubPage = 0);

        private List<BagHeaderTab> GetBagHeaderTabs(int unlockedExt, bool zh)
        {
            var tabs = new List<BagHeaderTab>(5);
            if (IsMobilePagedLayout)
            {
                int tabY = IsMobileEnlargedBagView ? 56 : 54;
                int tabH = IsMobileEnlargedBagView ? 40 : 36;
                int totalX = 18;
                int totalW = WINDOW_WIDTH - totalX * 2;
                if (IsMobileLargeGrid)
                {
                    if (unlockedExt <= 0)
                    {
                        const int gap = 4;
                        int tabW = (totalW - gap * 2) / 3;
                        int curX = totalX;
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "背包1" : "Bag1", 0, false, 0));
                        curX += tabW + gap;
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "背包2" : "Bag2", 0, false, 1));
                        curX += tabW + gap;
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, totalX + totalW - curX, tabH), zh ? "装备栏" : "Equip", 0, true, 0));
                    }
                    else
                    {
                        int count = unlockedExt + 3; // Main1 + Main2 + Ext1 (+ Ext2) + Equip
                        const int gap = 3;
                        int tabW = (totalW - gap * (count - 1)) / count;
                        int curX = totalX;
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "主1" : "M1", 0, false, 0));
                        curX += tabW + gap;
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "主2" : "M2", 0, false, 1));
                        curX += tabW + gap;
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "扩1" : "E1", 1, false, 0));
                        curX += tabW + gap;
                        if (unlockedExt >= 2)
                        {
                            tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "扩2" : "E2", 2, false, 0));
                            curX += tabW + gap;
                        }
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, totalX + totalW - curX, tabH), zh ? "装备" : "Eq", 0, true, 0));
                    }
                }
                else if (unlockedExt <= 0)
                {
                    const int gap = 6;
                    int tabW = (totalW - gap) / 2;
                    tabs.Add(new BagHeaderTab(new Rectangle(totalX, tabY, tabW, tabH), zh ? "背包格" : "Bag", 0, false));
                    tabs.Add(new BagHeaderTab(new Rectangle(totalX + tabW + gap, tabY, totalW - tabW - gap, tabH), zh ? "装备栏" : "Equip", 0, true));
                }
                else
                {
                    int count = unlockedExt + 2; // Main + Ext1 (+ Ext2) + Equip
                    const int gap = 4;
                    int tabW = (totalW - gap * (count - 1)) / count;
                    int curX = totalX;
                    tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "主包" : "Main", 0, false));
                    curX += tabW + gap;
                    tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? (unlockedExt == 1 ? "扩展1" : "扩1") : "Ext1", 1, false));
                    curX += tabW + gap;
                    if (unlockedExt >= 2)
                    {
                        tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "扩2" : "Ext2", 2, false));
                        curX += tabW + gap;
                    }
                    tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, totalX + totalW - curX, tabH), zh ? "装备" : "Equip", 0, true));
                }
            }
            else if (unlockedExt > 0)
            {
                // Desktop S6 panel: compact tabs tucked cleanly along the lower-left header bar above the equipment paperdoll
                const int tabY = 30;
                const int tabH = 22;
                const int gap = 3;
                int tabW = unlockedExt >= 2 ? 34 : 44;
                int curX = 16;
                tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "主包" : "Main", 0, false));
                curX += tabW + gap;
                tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "扩1" : "Ext1", 1, false));
                if (unlockedExt >= 2)
                {
                    curX += tabW + gap;
                    tabs.Add(new BagHeaderTab(new Rectangle(curX, tabY, tabW, tabH), zh ? "扩2" : "Ext2", 2, false));
                }
            }
            return tabs;
        }

        private bool TryHitBagSectionTab(Point layoutPos, out int targetSection, out int targetSubPage)
        {
            targetSection = -1;
            targetSubPage = 0;
            int unlockedExt = GetUnlockedBagExtensionCount();
            if (!IsMobilePagedLayout && unlockedExt <= 0)
                return false;

            var hitPoint = PointerForHitTest(layoutPos);
            var tabs = GetBagHeaderTabs(unlockedExt, Localization.Loc.IsChinese);
            for (int i = 0; i < tabs.Count; i++)
            {
                if (!tabs[i].IsEquip && Translate(tabs[i].Rect).Contains(hitPoint))
                {
                    targetSection = tabs[i].Section;
                    targetSubPage = tabs[i].SubPage;
                    return true;
                }
            }
            return false;
        }

        private bool TryQuickDropPickedItemToBagSection(int targetSection)
        {
            var item = _pickedItemRenderer.Item;
            if (item?.Definition == null || _networkManager == null)
                return false;

            int unlocked = GetUnlockedBagExtensionCount();
            if (targetSection < 0 || targetSection > unlocked)
                return false;

            if (_pickedItemOriginalGrid.X >= 0 && (_pickedFromBagSection < 0 ? _bagSection : _pickedFromBagSection) == targetSection)
            {
                RestorePickedItemToOriginalLocation();
                return true;
            }

            byte fromSlot;
            if (_pickedItemOriginalGrid.X >= 0)
                fromSlot = GetPickedBagServerSlot();
            else if (_pickedFromEquipSlot >= 0)
                fromSlot = (byte)_pickedFromEquipSlot;
            else
                return false;

            int sectionRows = GetRowsForSection(targetSection);
            int w = Math.Max(1, item.Definition.Width);
            int h = Math.Max(1, item.Definition.Height);
            if (w > Columns || h > sectionRows)
            {
                ShowInventoryNotice("目标背包空间不足。");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            var occ = BuildOccupancyGridCopyForSection(targetSection, null, 0xFF, 0, 0);
            if (!TryReserveFreeGrid(occ, sectionRows, w, h, out Point destGrid))
            {
                ShowInventoryNotice(targetSection == 0 ? "主背包空间不足。" : $"扩展背包 {targetSection} 空间不足。");
                RestorePickedItemToOriginalLocation();
                return true;
            }

            byte toSlot = (byte)(GetSlotOffsetForSection(targetSection) + (destGrid.Y * Columns) + destGrid.X);
            var svc = _networkManager.GetCharacterService();
            var version = _networkManager.TargetVersion;
            var raw = item.RawData ?? Array.Empty<byte>();
            var state = _networkManager.GetCharacterState();

            if (targetSection == _bagSection)
            {
                item.GridPosition = destGrid;
                AddItem(item);
            }

            state.StashPendingInventoryMove(fromSlot, toSlot);
            _ = Task.Run(async () =>
            {
                await svc.SendItemMoveRequestAsync(fromSlot, toSlot, version, raw);
                await Task.Delay(1200);
                if (_networkManager != null && state.IsInventoryMovePending(fromSlot, toSlot))
                {
                    MuGame.ScheduleOnMainThread(() => state.RaiseInventoryChanged());
                }
            });

            ReleasePickedItem();
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            return true;
        }

        private bool IsMouseOverGrid()
        {
            Point mousePos = ToLayout(MuGame.Instance.UiMouseState.Position);
            Rectangle gridScreenRect = Translate(_gridRect);

            return gridScreenRect.Contains(PointerForHitTest(mousePos));
        }

        private bool IsMouseOverDragArea()
        {
            Point mousePos = ToLayout(MuGame.Instance.UiMouseState.Position);
            return Translate(_headerRect).Contains(PointerForHitTest(mousePos));
        }

        private bool TryGetVisibleBagItemRect(InventoryItem item, Point gridTopLeft, out Rectangle rect)
        {
            if (item?.Definition == null)
            {
                rect = Rectangle.Empty;
                return false;
            }

            int rowStart = BagVisibleRowStart;
            int visRows = BagVisibleRowCount;
            int visTop = Math.Max(0, item.GridPosition.Y - rowStart);
            int visBot = Math.Min(visRows, item.GridPosition.Y + item.Definition.Height - rowStart);
            if (visBot <= visTop)
            {
                rect = Rectangle.Empty;
                return false;
            }

            rect = new Rectangle(
                gridTopLeft.X + item.GridPosition.X * GridCellWidth,
                gridTopLeft.Y + visTop * GridCellHeight,
                item.Definition.Width * GridCellWidth,
                (visBot - visTop) * GridCellHeight);
            return true;
        }

        private Point GetSlotAtScreenPosition(Point screenPos)
        {
            if (IsMobilePagedLayout && _mobilePage != 0)
                return new Point(-1, -1);

            Point slot = ItemGridRenderHelper.GetSlotAtScreenPosition(LayoutRectangle, _gridRect, Columns, BagVisibleRowCount, GridCellWidth, GridCellHeight, screenPos);
            if (slot.X >= 0 && slot.Y >= 0)
            {
                slot.Y += BagVisibleRowStart;
                if (slot.Y >= ActiveBagRows)
                    return new Point(-1, -1);
            }
            return slot;
        }

        private int GetEquipSlotAtScreenPosition(Point screenPos)
        {
            if (IsMobilePagedLayout && _mobilePage != 1)
                return -1;

            foreach (var layout in _equipSlots.Values)
            {
                var slotRect = Translate(layout.Rect);
                if (slotRect.Contains(screenPos))
                {
                    return layout.Slot;
                }
            }
            return -1;
        }
    }
}

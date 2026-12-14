using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Client.Main;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Hud;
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
using MUnique.OpenMU.Network.Packets.ClientToServer;

namespace Client.Main.Controls.UI.Game
{
    public class VaultControl : UIControl, IKeyboardCapture
    {
        // ═══════════════════════════════════════════════════════════════
        // WINDOW DIMENSIONS
        // ═══════════════════════════════════════════════════════════════
        public const int Columns = 8;
        public const int Rows = 15;
        private static bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;
        private static bool IsMobilePaged => IsMobileTouch && !IsSeason6;
        private static bool IsMobileEnlargedPaged => IsMobilePaged && Constants.MOBILE_PANEL_SCALE > 1.12f;
        private static bool IsMobileLargePaged => IsMobilePaged && Constants.MOBILE_PANEL_SCALE > 1.45f;
        private static bool IsPaged => IsSeason6 || IsMobilePaged;
        private static int VisibleRows => IsSeason6 ? VaultLayout.GridRows : (IsMobileLargePaged ? 4 : (IsMobilePaged ? 8 : Rows));
        private static int Season6PageCount => (Rows + VisibleRows - 1) / VisibleRows;
        private const int BASE_VAULT_SQUARE_SIZE = 32;
        private const int MobileAdaptiveSidePad = 18;
        private int _mobileAdaptiveCellSize = 56;
        private int _mobileAdaptiveWindowWidth = 484;
        private int _mobileAdaptiveWindowHeight = 708;
        private int VAULT_SQUARE_WIDTH => IsMobileEnlargedPaged ? _mobileAdaptiveCellSize : BASE_VAULT_SQUARE_SIZE;
        private int VAULT_SQUARE_HEIGHT => IsMobileEnlargedPaged ? _mobileAdaptiveCellSize : BASE_VAULT_SQUARE_SIZE;

        private static int HEADER_HEIGHT => IsSeason6 ? VaultLayout.DragBarH : (IsMobilePaged ? 52 : 58);
        private const int SECTION_HEADER_HEIGHT = 22;
        private const int GRID_PADDING = 10;
        private static int MobilePageBarHeight => IsMobileEnlargedPaged ? 40 : 36;
        private const int MobilePagedWindowHeight = 468; // Matches InventoryControl.MobilePagedWindowHeight exactly
        private const int FOOTER_HEIGHT = 50;
        private const int WINDOW_MARGIN = 12;

        private void ComputeMobileAdaptiveMetrics(out int cellSize, out int winW, out int winH)
        {
            float userFactor = MathHelper.Clamp(Constants.MOBILE_PANEL_SCALE, 0.80f, 3.00f);
            int vw = UiScaler.VirtualSize.X > 0 ? UiScaler.VirtualSize.X : Constants.BASE_UI_WIDTH;
            int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;

            winH = Math.Max(468, vh - 12);
            int visibleRows = IsMobileLargePaged ? 4 : 8;
            const int chromeH = 204;
            int maxCellH = Math.Max(32, (winH - chromeH) / visibleRows);

            int maxWinW = Math.Max(320, (vw - 20) / 2);
            int maxCellW = Math.Max(32, (maxWinW - MobileAdaptiveSidePad * 2) / Columns);
            int maxFit = Math.Max(32, Math.Min(maxCellH, maxCellW));

            if (!IsMobileLargePaged)
            {
                // 120%-140% (8x8): fill 100% of available vertical height (~63px cells), zero empty stone bands.
                cellSize = maxFit;
            }
            else
            {
                float t = Math.Clamp((userFactor - 1.50f) / 0.80f, 0f, 1f);
                int minLarge = Math.Min(maxFit, Math.Max(68, (int)MathF.Round(maxFit * 0.78f)));
                int desiredCell = (int)MathF.Round(MathHelper.Lerp(minLarge, maxFit, t));
                cellSize = Math.Clamp(desiredCell, 32, maxFit);
            }
            winW = Columns * cellSize + MobileAdaptiveSidePad * 2;
        }

        // Modern: drawn at this fraction of its layout (matching InventoryControl's exact top/bottom borders).
        // On mobile, 80%-110% keeps classic 8x8 (304x468); 120%-300% renders at crisp 1:1 full-height native scale.
        private static float ModernWindowScale
        {
            get
            {
                if (!IsMobilePaged)
                    return (S6ClassicFrame.PanelHeight * 0.96f) / DesktopOrnateWindowHeight;

                float userFactor = MathHelper.Clamp(Constants.MOBILE_PANEL_SCALE, 0.80f, 3.00f);
                int vh = UiScaler.VirtualSize.Y > 0 ? UiScaler.VirtualSize.Y : Constants.BASE_UI_HEIGHT;

                if (userFactor <= 1.12f)
                {
                    float desired = 1.38f * userFactor;
                    float maxFit = MathF.Max(1.0f, (vh - 12f) / MobilePagedWindowHeight);
                    return MathF.Min(desired, maxFit);
                }

                return 1.0f;
            }
        }

        private bool _appliedMobileEnlargedPaged;
        private bool _appliedMobileLargePaged;
        private int _appliedAdaptiveCellSize;
        private int _appliedAdaptiveWinH;

        internal void OnMobilePanelScaleChanged()
        {
            if (IsSeason6 || !IsMobilePaged)
                return;

            SyncPanelScaleIfNeeded(redock: Visible, forceRebuild: true);
        }

        private void SyncPanelScaleIfNeeded(bool redock = false, bool forceRebuild = false)
        {
            if (IsSeason6)
                return;

            bool enlargedPaged = IsMobileEnlargedPaged;
            bool largePaged = IsMobileLargePaged;
            if (enlargedPaged)
            {
                ComputeMobileAdaptiveMetrics(out int cell, out int w, out int h);
                _mobileAdaptiveCellSize = cell;
                _mobileAdaptiveWindowWidth = w;
                _mobileAdaptiveWindowHeight = h;
            }

            bool layoutChanged = forceRebuild ||
                                 enlargedPaged != _appliedMobileEnlargedPaged ||
                                 largePaged != _appliedMobileLargePaged ||
                                 (enlargedPaged && (_mobileAdaptiveCellSize != _appliedAdaptiveCellSize || _mobileAdaptiveWindowHeight != _appliedAdaptiveWinH)) ||
                                 ViewSize.X != WINDOW_WIDTH ||
                                 ViewSize.Y != WINDOW_HEIGHT;
            if (layoutChanged)
            {
                _appliedMobileEnlargedPaged = enlargedPaged;
                _appliedMobileLargePaged = largePaged;
                _appliedAdaptiveCellSize = _mobileAdaptiveCellSize;
                _appliedAdaptiveWinH = _mobileAdaptiveWindowHeight;
                _season6Page = Math.Clamp(_season6Page, 0, Math.Max(0, Season6PageCount - 1));
                _bmdPreviewCache.Clear();
                BuildLayoutMetrics();
                RebuildVisibleVaultGrid();
                ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
                ViewSize = ControlSize;
                InvalidateStaticSurface();
            }

            float target = ModernWindowScale;
            if (MathF.Abs(Scale - target) > 0.001f || layoutChanged)
            {
                Scale = target;
                InvalidateStaticSurface();
                if (redock && Visible)
                    DockNextToInventory();
            }
        }

        // Modern (ornate) footer: Zen field, vault usage fee row, and 5 action buttons.
        private const int ORNATE_ZEN_HEIGHT = 28;
        private const int ORNATE_FEE_HEIGHT = 26;
        private const int ORNATE_BUTTON_HEIGHT = 36;
        private const int ORNATE_FOOTER_GAP = 14;
        private const int DesktopOrnateWindowHeight = 58 + GRID_PADDING + (Rows * BASE_VAULT_SQUARE_SIZE) + ORNATE_FOOTER_GAP + ORNATE_ZEN_HEIGHT + 6 + ORNATE_FEE_HEIGHT + 10 + ORNATE_BUTTON_HEIGHT + 18;

        private int GRID_WIDTH => Columns * VAULT_SQUARE_WIDTH;
        private int GRID_HEIGHT => VisibleRows * VAULT_SQUARE_HEIGHT;
        private int WINDOW_WIDTH => IsSeason6
            ? VaultLayout.PanelW
            : (IsMobileEnlargedPaged ? _mobileAdaptiveWindowWidth : S6ClassicFrame.PanelWidth);
        private int WINDOW_HEIGHT => IsSeason6
            ? VaultLayout.PanelH
            : (IsMobileEnlargedPaged ? _mobileAdaptiveWindowHeight : (IsMobilePaged ? MobilePagedWindowHeight : DesktopOrnateWindowHeight));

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
            public static Color TextDark => ModernHudTheme.TextDark;
            public static Color Success => ModernHudTheme.Success;
            public static Color Danger => ModernHudTheme.Danger;
        }

        private static readonly ItemGlowPalette GlowPalette = new(
            Theme.GlowNormal,
            Theme.GlowMagic,
            Theme.GlowExcellent,
            Theme.GlowAncient,
            Theme.GlowLegendary);

        private static VaultControl _instance;

        private readonly List<InventoryItem> _items = new();
        private readonly List<(InventoryItem Item, Rectangle Rect)> _jewelEntries = new();
        private InventoryItem[,] _itemGrid = new InventoryItem[Columns, Rows];
        private readonly Dictionary<InventoryItem, byte> _serverSlots = new();
        private int _season6Page;
        private bool _isExpandedSection;
        private bool _pagePreviousHovered;
        private bool _pageNextHovered;

        private readonly Dictionary<string, Texture2D> _itemTextureCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(InventoryItem item, int width, int height, bool animated), Texture2D> _bmdPreviewCache = new();

        private Rectangle _headerRect;
        private Rectangle _gridRect;
        private Rectangle _gridFrameRect;
        private Rectangle _footerRect;
        private Rectangle _zenFieldRect;
        private Rectangle _feeFieldRect;
        private Rectangle _depositButtonRect;
        private Rectangle _withdrawButtonRect;
        public static bool QuickTransferEnabled { get; set; } = IsMobileTouch;

        private Rectangle _lockButtonRect;
        private Rectangle _expandButtonRect;
        private Rectangle _quickTransferButtonRect;
        private bool _quickTransferHovered;
        private Rectangle _closeButtonRect;
        private Rectangle _pagePreviousRect;
        private Rectangle _pageNextRect;

        private RenderTarget2D _staticSurface;
        private bool _staticSurfaceDirty = true;

        private Texture2D _s6Panel;
        private Texture2D _s6Rect;
        private Texture2D _s6DarkCard;
        private Texture2D _s6GridRow;
        private Texture2D _s6Field;
        private Texture2D _s6ButtonDark;
        private Texture2D _s6ButtonGold;
        private Texture2D _s6Close;
        private Task _season6AssetsTask;

        private SpriteFont _font;

        private CharacterState _characterState;
        private readonly NetworkManager _networkManager;
        private readonly ILogger<VaultControl> _logger;

        private InventoryItem _hoveredItem;
        private Point _hoveredSlot = new(-1, -1);
        private Point _pendingDropSlot = new(-1, -1);

        private InventoryItem _draggedItem;
        private Point _draggedOriginalSlot = new(-1, -1);
        private Point _dragStartScreenPos;
        private bool _dragMoved;
        private DateTime _lastVaultItemClickTime = DateTime.MinValue;
        private Point _lastVaultItemClickSlot = new(-1, -1);

        private GameTime _currentGameTime;
        private bool _wasVisible;
        private bool _closeRequestSent;
        private bool _closeHovered;
        private bool _pendingShow;
        private bool _warmupComplete;

        // Zen transfer
        private const uint MaxZen = 2_000_000_000;
        private const int ZenInputMaxDigits = 10;
        private const double CursorBlinkIntervalMs = 500;
        private bool _zenFieldHovered;
        private bool _depositHovered;
        private bool _withdrawHovered;
        private bool _lockHovered;
        private bool _expandHovered;
        private bool _isZenInputActive;
        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        private TextFieldControl _mobileZenField;
        private bool _mobileZenPromptActive;

        /// <summary>The amount field reads digits itself while it is active.</summary>
        public bool IsCapturingKeyboard => Visible && (_isZenInputActive || _mobileZenPromptActive);
        private string _zenInputText = string.Empty;
        private double _zenInputBlinkTimer;
        private bool _zenInputShowCursor;
        private VaultMoveMoneyRequest.VaultMoneyMoveDirection _zenMoveDirection = VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault;
        private long _vaultZen;

        // Window drag support
        private bool _isDragging;
        private Point _dragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;

        private VaultControl(NetworkManager networkManager = null, ILoggerFactory loggerFactory = null)
        {
            _networkManager = networkManager ?? MuGame.Network;
            var factory = loggerFactory ?? MuGame.AppLoggerFactory;
            _logger = factory?.CreateLogger<VaultControl>();

            BuildLayoutMetrics();

            Scale = IsSeason6 ? 1f : ModernWindowScale;
            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            AutoViewSize = false;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.VerticalCenter | ControlAlign.Left;

            EnsureCharacterState();
        }

        public override bool NonDisposable => true;
        public static VaultControl Instance => _instance ??= new VaultControl();

        internal void DockNextToInventory()
        {
            SyncPanelScaleIfNeeded();
            InventoryControl.DockLeftOfInventory(this, gap: 4, alignToInventoryY: !IsSeason6);
        }

        /// <summary>
        /// Forces immediate position calculation based on Align property.
        /// Call this before showing the control to prevent position flickering.
        /// </summary>
        private void ForceAlignNow()
        {
            if (Parent == null || Align == ControlAlign.None)
                return;

            DockNextToInventory();
        }

        private void BuildLayoutMetrics()
        {
            if (IsSeason6)
            {
                _headerRect = new Rectangle(0, 0, VaultLayout.PanelW, VaultLayout.DragBarH);
                _gridFrameRect = new Rectangle(VaultLayout.CardX, VaultLayout.CardY,
                    VaultLayout.CardW, VaultLayout.CardH);
                _gridRect = new Rectangle(VaultLayout.GridX, VaultLayout.GridY,
                    VaultLayout.GridCols * VAULT_SQUARE_WIDTH,
                    VaultLayout.GridRows * VAULT_SQUARE_HEIGHT);
                _footerRect = new Rectangle(0, VaultLayout.ButtonRowY - 82,
                    VaultLayout.PanelW, VaultLayout.PanelH - (VaultLayout.ButtonRowY - 82));
                _zenFieldRect = new Rectangle(VaultLayout.ZenFieldX,
                    VaultLayout.ZenRowY - VaultLayout.ZenFieldH / 2,
                    VaultLayout.ZenFieldW, VaultLayout.ZenFieldH);
                _feeFieldRect = new Rectangle(VaultLayout.FeeFieldX,
                    VaultLayout.FeeRowY - VaultLayout.FeeFieldH / 2,
                    VaultLayout.FeeFieldW, VaultLayout.FeeFieldH);
                _depositButtonRect = new Rectangle(VaultLayout.ButtonRowX, VaultLayout.ButtonRowY,
                    VaultLayout.ButtonW, VaultLayout.ButtonH);
                _withdrawButtonRect = new Rectangle(
                    VaultLayout.ButtonRowX + VaultLayout.ButtonW + VaultLayout.ButtonGap,
                    VaultLayout.ButtonRowY, VaultLayout.ButtonW, VaultLayout.ButtonH);
                _lockButtonRect = new Rectangle(
                    VaultLayout.ButtonRowX + (VaultLayout.ButtonW + VaultLayout.ButtonGap) * 2,
                    VaultLayout.ButtonRowY, VaultLayout.ButtonW, VaultLayout.ButtonH);
                _expandButtonRect = new Rectangle(
                    VaultLayout.ButtonRowX + (VaultLayout.ButtonW + VaultLayout.ButtonGap) * 3,
                    VaultLayout.ButtonRowY, VaultLayout.ButtonW, VaultLayout.ButtonH);
                _closeButtonRect = new Rectangle(VaultLayout.CloseX, VaultLayout.CloseY,
                    VaultLayout.CloseW, VaultLayout.CloseH);
                _pagePreviousRect = new Rectangle(VaultLayout.PagePreviousX, VaultLayout.PageY,
                    VaultLayout.PageButtonW, VaultLayout.PageButtonH);
                _pageNextRect = new Rectangle(VaultLayout.PageNextX, VaultLayout.PageY,
                    VaultLayout.PageButtonW, VaultLayout.PageButtonH);
                return;
            }

            if (IsMobilePaged)
            {
                if (IsMobileEnlargedPaged)
                {
                    // Crisp 1:1 native full-height Vault matching InventoryControl edge-to-edge (zero empty stone bands):
                    _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
                    const int sidePad = MobileAdaptiveSidePad;
                    const int pageY = 52;
                    int pageBtnW = Math.Clamp((WINDOW_WIDTH - sidePad * 2) / 3 - 6, 108, 152);
                    _pagePreviousRect = new Rectangle(sidePad, pageY, pageBtnW, MobilePageBarHeight);
                    _pageNextRect = new Rectangle(WINDOW_WIDTH - sidePad - pageBtnW, pageY, pageBtnW, MobilePageBarHeight);

                    const int btnH = 42;
                    int btnY = WINDOW_HEIGHT - 10 - btnH;
                    const int feeH = 22;
                    int feeY = btnY - 4 - feeH;
                    const int zenH = 32;
                    int zenY = feeY - 4 - zenH;

                    int eGridX = (WINDOW_WIDTH - GRID_WIDTH) / 2;
                    int wellTop = pageY + MobilePageBarHeight + 6;
                    int wellBot = zenY - 6;
                    int slack = Math.Max(0, (wellBot - wellTop) - GRID_HEIGHT);
                    int eGridY = wellTop + slack / 2;
                    _gridRect = new Rectangle(eGridX, eGridY, GRID_WIDTH, GRID_HEIGHT);
                    _gridFrameRect = new Rectangle(_gridRect.X - 4, _gridRect.Y - 4, _gridRect.Width + 8, _gridRect.Height + 8);

                    int innerW = WINDOW_WIDTH - sidePad * 2;
                    _zenFieldRect = new Rectangle(sidePad, zenY, innerW, zenH);
                    _feeFieldRect = new Rectangle(sidePad, feeY, innerW, feeH);

                    const int gap = 6;
                    int qtW = Math.Clamp((int)(innerW * 0.26f), 84, 156);
                    int otherW = (innerW - qtW - gap * 4) / 4;
                    int curX = sidePad;
                    _depositButtonRect = new Rectangle(curX, btnY, otherW, btnH); curX += otherW + gap;
                    _withdrawButtonRect = new Rectangle(curX, btnY, otherW, btnH); curX += otherW + gap;
                    _lockButtonRect = new Rectangle(curX, btnY, otherW, btnH); curX += otherW + gap;
                    _quickTransferButtonRect = new Rectangle(curX, btnY, qtW, btnH); curX += qtW + gap;
                    _expandButtonRect = new Rectangle(curX, btnY, sidePad + innerW - curX, btnH);
                    _footerRect = new Rectangle(sidePad, zenY, innerW, (btnY + btnH) - zenY);
                    _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT));
                    return;
                }

                // Mobile paged Vault matches InventoryControl (304x468 @ 1.38x) edge-to-edge:
                // Header (0..52), Page Bar (54..90), 8x8 Grid (98..354), Zen (362..388), Fee (391..411), Actions (415..451).
                _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
                const int pageY8 = 54;
                const int pageBtnW8 = 98;
                _pagePreviousRect = new Rectangle(18, pageY8, pageBtnW8, MobilePageBarHeight);
                _pageNextRect = new Rectangle(WINDOW_WIDTH - 18 - pageBtnW8, pageY8, pageBtnW8, MobilePageBarHeight);

                int mGridX = (WINDOW_WIDTH - GRID_WIDTH) / 2; // 24 (matches InventoryControl)
                const int mGridY = 98;                        // 98..354 (matches InventoryControl)
                _gridRect = new Rectangle(mGridX, mGridY, GRID_WIDTH, GRID_HEIGHT);
                _gridFrameRect = new Rectangle(_gridRect.X - 4, _gridRect.Y - 4, _gridRect.Width + 8, _gridRect.Height + 8);

                _zenFieldRect = new Rectangle(16, 362, WINDOW_WIDTH - 32, 26);
                _feeFieldRect = new Rectangle(16, 391, WINDOW_WIDTH - 32, 20);
                const int mBtnY = 415;
                const int mBtnH = 36;
                _depositButtonRect = new Rectangle(18, mBtnY, 44, mBtnH);
                _withdrawButtonRect = new Rectangle(70, mBtnY, 44, mBtnH);
                _lockButtonRect = new Rectangle(122, mBtnY, 44, mBtnH);
                _quickTransferButtonRect = new Rectangle(174, mBtnY, 60, mBtnH);
                _expandButtonRect = new Rectangle(242, mBtnY, 44, mBtnH);
                _footerRect = new Rectangle(16, 362, WINDOW_WIDTH - 32, (mBtnY + mBtnH) - 362);
                _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT));
                return;
            }

            // Desktop Modern: title plaque, full 15-row slot grid in an ornate well, Zen field, fee row, and 5 action buttons.
            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);
            int gridX = (WINDOW_WIDTH - GRID_WIDTH) / 2;
            int gridY = HEADER_HEIGHT + GRID_PADDING;
            _gridRect = new Rectangle(gridX, gridY, GRID_WIDTH, GRID_HEIGHT);
            _gridFrameRect = new Rectangle(_gridRect.X - 8, _gridRect.Y - 8, _gridRect.Width + 16, _gridRect.Height + 16);

            int footerY = _gridRect.Bottom + ORNATE_FOOTER_GAP;
            _footerRect = new Rectangle(16, footerY, WINDOW_WIDTH - 32, ORNATE_ZEN_HEIGHT + 6 + ORNATE_FEE_HEIGHT + 10 + ORNATE_BUTTON_HEIGHT);
            _zenFieldRect = new Rectangle(16, footerY, WINDOW_WIDTH - 32, ORNATE_ZEN_HEIGHT);
            _feeFieldRect = new Rectangle(16, _zenFieldRect.Bottom + 6, WINDOW_WIDTH - 32, ORNATE_FEE_HEIGHT);
            int buttonY = _feeFieldRect.Bottom + 10;
            _depositButtonRect = new Rectangle(18, buttonY, 44, ORNATE_BUTTON_HEIGHT);
            _withdrawButtonRect = new Rectangle(70, buttonY, 44, ORNATE_BUTTON_HEIGHT);
            _lockButtonRect = new Rectangle(122, buttonY, 44, ORNATE_BUTTON_HEIGHT);
            _quickTransferButtonRect = new Rectangle(174, buttonY, 60, ORNATE_BUTTON_HEIGHT);
            _expandButtonRect = new Rectangle(242, buttonY, 44, ORNATE_BUTTON_HEIGHT);
            _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT));
            _pagePreviousRect = Rectangle.Empty;
            _pageNextRect = Rectangle.Empty;
        }

        public override async Task Load()
        {
            await base.Load();
            _font = GraphicsManager.Instance.Font;
            await S6ClassicFrame.EnsureLoadedAsync();
            if (IsSeason6)
                await EnsureSeason6AssetsAsync();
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
            _s6DarkCard = await Load("Interface/Inventory/inv_darkcard.OZP");
            _s6GridRow = await Load("Interface/Inventory/inv_grid_row.OZP");
            _s6Field = await Load("Interface/Inventory/inv_field.OZP");
            _s6ButtonDark = await Load("Interface/Inventory/inv_btn_dark.OZP");
            _s6ButtonGold = await Load("Interface/Inventory/inv_btn_gold.OZP");
            _s6Close = await Load("Interface/Imprint/imprint_close.OZP", "Interface/newui_exit_00.tga");
            InvalidateStaticSurface();
        }

        public override void Update(GameTime gameTime)
        {
            SyncPanelScaleIfNeeded(redock: true);
            base.Update(gameTime);
            EnsureCharacterState();
            _currentGameTime = gameTime;

            // Handle deferred show - wait one frame after warmup to avoid black screen
            if (_pendingShow && !Visible)
            {
                if (_warmupComplete)
                {
                    // Warmup done in previous frame, re-dock to live Inventory edges and show
                    DockNextToInventory();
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
                    if (IsSeason6)
                        EnsureStaticSurface();
                    else
                        _ = OrnateAssets.PreloadAsync(OrnateItemUi.PreloadPaths);
                    _warmupComplete = true;
                }
            }

            if (Visible)
            {
                if (!_wasVisible)
                {
                    _closeRequestSent = false;
                }

                if (_isZenInputActive &&
                    MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                    MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
                {
                    CancelZenInput();
                    Scene?.ConsumeKeyboardEscape();
                    return;
                }

                if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                    MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
                {
                    CloseWindow();
                    return;
                }

                Point mousePos = MuGame.Instance.UiMouseState.Position;
                if (_draggedItem == null && InventoryControl.Instance?.IsPointOverMobileTooltipCard(mousePos) == true)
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
                    CloseWindow();
                    Scene?.SetMouseInputConsumed();
                    return;
                }

                if (_mobileZenPromptActive && _mobileZenField != null && !_mobileZenField.IsFocused)
                {
                    _mobileZenPromptActive = false;
                    string raw = _mobileZenField.Value ?? string.Empty;
                    var digits = new System.Text.StringBuilder(ZenInputMaxDigits);
                    for (int i = 0; i < raw.Length && digits.Length < ZenInputMaxDigits; i++)
                    {
                        if (char.IsDigit(raw[i]))
                            digits.Append(raw[i]);
                    }

                    if (digits.Length > 0)
                    {
                        _zenInputText = digits.ToString();
                        CommitZenMove();
                    }
                    else
                    {
                        CancelZenInput();
                    }
                }

                HandleZenInputKeyboard();

                // Window dragging is intentionally disabled so Vault stays neatly locked beside Inventory.
                _isDragging = false;
                if (HandleZenControlsMouseInput(mousePos, leftJustPressed))
                {
                    Scene?.SetMouseInputConsumed();
                }
                else
                {
                    UpdateHoverState();
                    HandleMouseInput();
                }

                PrecacheAnimatedPreviews();
            }
            else if (_wasVisible)
            {
                HandleVisibilityLost();
            }

            _wasVisible = Visible;
        }

        private bool IsMouseOverDragArea(Point mousePos)
        {
            mousePos = ToLayout(mousePos);
            Rectangle headerScreen = Translate(_headerRect);
            Rectangle closeScreen = Translate(_closeButtonRect);
            return headerScreen.Contains(mousePos) && !closeScreen.Contains(mousePos);
        }

        private void UpdateChromeHover(Point mousePos)
        {
            mousePos = ToLayout(mousePos);
            var closeRect = Translate(_closeButtonRect);
            _closeHovered = closeRect.Contains(mousePos);

            var zenRect = Translate(_zenFieldRect);
            _zenFieldHovered = zenRect.Contains(mousePos);

            var depRect = Translate(_depositButtonRect);
            _depositHovered = depRect.Contains(mousePos);

            var wdrRect = Translate(_withdrawButtonRect);
            _withdrawHovered = wdrRect.Contains(mousePos);

            _lockHovered = !_lockButtonRect.IsEmpty && Translate(_lockButtonRect).Contains(mousePos);
            _expandHovered = !_expandButtonRect.IsEmpty && Translate(_expandButtonRect).Contains(mousePos);
            _quickTransferHovered = !_quickTransferButtonRect.IsEmpty && Translate(_quickTransferButtonRect).Contains(mousePos);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible) return;

            // Modern draws the ornate frame live (its ornaments reach past the window edge); Classic caches it.
            if (IsSeason6)
                EnsureStaticSurface();

            var gm = GraphicsManager.Instance;
            var spriteBatch = gm?.Sprite;
            if (spriteBatch == null) return;

            using var localScale = UiScaler.PushLocalScale(DisplayRectangle.Location.ToVector2(), Scale);
            SpriteBatchScope? scope = new SpriteBatchScope(spriteBatch, SpriteSortMode.Deferred, BlendState.AlphaBlend,
                SamplerState.LinearClamp, transform: UiScaler.SpriteTransform);

            try
            {
                if (!IsSeason6)
                {
                    DrawOrnateFrame(spriteBatch);
                }
                else if (_staticSurface != null && !_staticSurface.IsDisposed)
                {
                    spriteBatch.Draw(_staticSurface, DisplayRectangle, Color.White * Alpha);
                    DrawSeason6LiveTitle(spriteBatch);
                }

                DrawGridOverlays(spriteBatch);
                DrawVaultItems(spriteBatch);
                DrawSeason6PageButtons(spriteBatch);
                DrawCloseButton(spriteBatch);
                DrawZenButtons(spriteBatch);
                DrawZenText(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        public override void DrawAfter(GameTime gameTime)
        {
            if (!Visible || (_hoveredItem == null && !HasHoveredActionButton())) return;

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
                if (_hoveredItem != null)
                    DrawTooltip(spriteBatch);
                else
                    DrawActionButtonTooltip(spriteBatch);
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
                if (_onVaultItemsChanged != null)
                {
                    _characterState.VaultItemsChanged -= _onVaultItemsChanged;
                    _onVaultItemsChanged = null;
                }
                _characterState = null;
            }

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = null;
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            InvalidateStaticSurface();
        }

        public void CloseWindow(bool alsoCloseInventory = true)
        {
            if (!Visible) return;
            Visible = false;
            _isExpandedSection = false;
            _season6Page = 0;
            HandleVisibilityLost();
            _wasVisible = false;

            if (alsoCloseInventory && InventoryControl.Instance?.Visible == true)
            {
                InventoryControl.Instance.Hide();
            }
        }

        public InventoryItem GetDraggedItem() => _draggedItem;

        public void DrawPickedPreview(SpriteBatch spriteBatch, GameTime gameTime)
        {
            if (_draggedItem == null || spriteBatch == null) return;

            int w = _draggedItem.Definition.Width * VAULT_SQUARE_WIDTH;
            int h = _draggedItem.Definition.Height * VAULT_SQUARE_HEIGHT;

            var mouse = MuGame.Instance.UiMouseState.Position;
            var destRect = new Rectangle(mouse.X - w / 2, mouse.Y - h / 2, w, h);

            // Use cached previews only to avoid render-target switches while a sprite batch is active.
            Texture2D texture = ResolveItemTexture(_draggedItem, w, h, animated: false, allowGenerate: false)
                                ?? ResolveItemTexture(
                                    _draggedItem,
                                    _draggedItem.Definition.Width * InventoryControl.INVENTORY_SQUARE_WIDTH,
                                    _draggedItem.Definition.Height * InventoryControl.INVENTORY_SQUARE_HEIGHT,
                                    animated: false,
                                    allowGenerate: false);

            if (texture != null)
            {
                spriteBatch.Draw(texture, destRect, Color.White * 0.9f);
            }
            else if (GraphicsManager.Instance?.Pixel != null)
            {
                spriteBatch.Draw(GraphicsManager.Instance.Pixel, destRect, Theme.Accent * 0.8f);
            }
        }

        public Point GetSlotAtScreenPosition(Point screenPos)
        {
            return ItemGridRenderHelper.GetSlotAtScreenPosition(LayoutRectangle, _gridRect, Columns, VisibleRows, VAULT_SQUARE_WIDTH, VAULT_SQUARE_HEIGHT, ToLayout(screenPos));
        }

        public byte GetServerSlotForVisualSlotPublic(Point visualSlot)
        {
            return (byte)GetServerSlotForVisualSlot(visualSlot);
        }

        private bool HasExpandedVault =>
            (_characterState?.IsVaultExtended ?? false) ||
            _items.Any(i => _serverSlots.TryGetValue(i, out byte s) && s >= 120);

        private int TotalLogicalPages => (HasExpandedVault ? 2 : 1) * Season6PageCount;

        private int CurrentLogicalPage => (_isExpandedSection && HasExpandedVault ? Season6PageCount : 0) + _season6Page;

        public bool TryFindFreeServerSlot(InventoryItem item, out byte serverSlot)
        {
            serverSlot = 0;
            if (item?.Definition == null)
                return false;

            int w = Math.Max(1, item.Definition.Width);
            int h = Math.Max(1, item.Definition.Height);
            if (w > Columns || h > VisibleRows)
                return false;

            bool[,] occupied = new bool[Columns, Rows * 2];
            foreach (var existing in _items)
            {
                if (existing?.Definition == null || !_serverSlots.TryGetValue(existing, out byte slot))
                    continue;

                int sx = slot % Columns;
                int sy = slot / Columns;
                for (int dy = 0; dy < existing.Definition.Height; dy++)
                {
                    for (int dx = 0; dx < existing.Definition.Width; dx++)
                    {
                        int gx = sx + dx;
                        int gy = sy + dy;
                        if (gx >= 0 && gx < Columns && gy >= 0 && gy < Rows * 2)
                            occupied[gx, gy] = true;
                    }
                }
            }

            bool CanFitAtServerRow(int startX, int startY)
            {
                for (int dy = 0; dy < h; dy++)
                {
                    for (int dx = 0; dx < w; dx++)
                    {
                        if (occupied[startX + dx, startY + dy])
                            return false;
                    }
                }
                return true;
            }

            int[] sectionStarts = HasExpandedVault
                ? (_isExpandedSection ? new[] { Rows, 0 } : new[] { 0, Rows })
                : new[] { 0 };

            foreach (int sectionRowStart in sectionStarts)
            {
                if (IsPaged)
                {
                    for (int pOffset = 0; pOffset < Season6PageCount; pOffset++)
                    {
                        int page = (_season6Page + pOffset) % Season6PageCount;
                        int pageStart = sectionRowStart + page * VisibleRows;
                        int pageEnd = Math.Min(sectionRowStart + Rows, pageStart + VisibleRows);
                        for (int y = pageStart; y <= pageEnd - h; y++)
                        {
                            for (int x = 0; x <= Columns - w; x++)
                            {
                                if (CanFitAtServerRow(x, y))
                                {
                                    serverSlot = (byte)(y * Columns + x);
                                    return true;
                                }
                            }
                        }
                    }
                }
                else
                {
                    for (int y = sectionRowStart; y <= sectionRowStart + Rows - h; y++)
                    {
                        for (int x = 0; x <= Columns - w; x++)
                        {
                            if (CanFitAtServerRow(x, y))
                            {
                                serverSlot = (byte)(y * Columns + x);
                                return true;
                            }
                        }
                    }
                }
            }

            return false;
        }

        public bool CanPlaceAt(Point gridSlot, InventoryItem item)
        {
            if (item?.Definition == null) return false;

            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    int gx = gridSlot.X + x;
                    int gy = gridSlot.Y + y;

                    if (gx < 0 || gx >= Columns || gy < 0 || gy >= Rows ||
                        (IsPaged && gy >= VisibleRows))
                        return false;

                    var occupant = _itemGrid[gx, gy];
                    if (occupant != null && occupant != item)
                        return false;
                }
            }

            return true;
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

            UiDrawHelper.DrawCornerAccents(spriteBatch, rect, Theme.Secondary * 0.5f);
        }

        private void DrawPanel(SpriteBatch spriteBatch, Rectangle rect, Color bgColor, bool withBorder = true)
        {
            UiDrawHelper.DrawPanel(spriteBatch, rect, bgColor,
                withBorder ? Theme.BorderInner * 0.8f : (Color?)null,
                withBorder ? Theme.BorderOuter : (Color?)null,
                withBorder ? Theme.BorderInner * 0.6f : null);
        }

        private void DrawSectionHeader(SpriteBatch spriteBatch, string title, int x, int y, int width)
        {
            if (_font == null) return;

            float scale = 0.32f;
            Vector2 size = _font.MeasureString(title) * scale;
            float textX = x + (width - size.X) / 2;

            spriteBatch.DrawString(_font, title, new Vector2(textX + 1, y + 1), Color.Black * 0.6f,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, title, new Vector2(textX, y), Theme.TextGold,
                                   0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawFilledCircle(SpriteBatch spriteBatch, int centerX, int centerY, int radius, Color color)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || radius <= 0) return;

            for (int y = -radius; y <= radius; y++)
            {
                int halfWidth = (int)MathF.Sqrt(radius * radius - y * y);
                if (halfWidth > 0)
                {
                    spriteBatch.Draw(pixel, new Rectangle(centerX - halfWidth, centerY + y, halfWidth * 2, 1), color);
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // STATIC SURFACE RENDERING
        // ═══════════════════════════════════════════════════════════════

        private void EnsureStaticSurface()
        {
            if (!_staticSurfaceDirty && _staticSurface != null && !_staticSurface.IsDisposed)
                return;

            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null) return;

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = Client.Main.Graphics.UiRenderTargetPool.Rent(gd, WINDOW_WIDTH, WINDOW_HEIGHT);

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
            _season6Page = 0;
            RebuildVisibleVaultGrid();
            ControlSize = new Point(WINDOW_WIDTH, WINDOW_HEIGHT);
            ViewSize = ControlSize;
            Scale = IsSeason6 ? 1f : ModernWindowScale;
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
                _s6Field = null;
                _s6ButtonDark = null;
                _s6ButtonGold = null;
                _s6Close = null;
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

            var fullRect = new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT);
            DrawWindowBackground(spriteBatch, fullRect);
            DrawModernHeader(spriteBatch);
            DrawModernGridSection(spriteBatch);
            DrawModernFooter(spriteBatch);
        }

        private void DrawSeason6StaticElements(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            var fullRect = new Rectangle(0, 0, WINDOW_WIDTH, WINDOW_HEIGHT);
            if (IsUsableTexture(_s6Panel))
                spriteBatch.Draw(_s6Panel, fullRect, Color.White);
            else
                DrawWindowBackground(spriteBatch, fullRect);

            if (IsUsableTexture(_s6DarkCard))
                spriteBatch.Draw(_s6DarkCard, new Rectangle(VaultLayout.DarkCardX, VaultLayout.DarkCardY,
                    VaultLayout.DarkCardW, VaultLayout.DarkCardH), Color.White);
            if (IsUsableTexture(_s6Rect))
                DrawNineSlice(spriteBatch, _s6Rect, _gridFrameRect);
            else if (!IsUsableTexture(_s6DarkCard))
                DrawPanel(spriteBatch, _gridFrameRect, Theme.BgMid);

            if (IsUsableTexture(_s6GridRow))
            {
                for (int row = 0; row < VisibleRows; row++)
                {
                    var rowRect = new Rectangle(_gridRect.X, _gridRect.Y + row * VAULT_SQUARE_HEIGHT,
                        _gridRect.Width, VAULT_SQUARE_HEIGHT);
                    spriteBatch.Draw(_s6GridRow, rowRect, Color.White);
                }
            }
            else
            {
                spriteBatch.Draw(pixel, _gridRect, Theme.SlotBg);
                for (int x = 1; x < Columns; x++)
                    spriteBatch.Draw(pixel, new Rectangle(_gridRect.X + x * VAULT_SQUARE_WIDTH, _gridRect.Y, 1, _gridRect.Height), Theme.SlotBorder);
                for (int y = 1; y < VisibleRows; y++)
                    spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Y + y * VAULT_SQUARE_HEIGHT, _gridRect.Width, 1), Theme.SlotBorder);
            }

            if (IsUsableTexture(_s6Field))
            {
                spriteBatch.Draw(_s6Field, _zenFieldRect, Color.White);
                spriteBatch.Draw(_s6Field, _feeFieldRect, Color.White);
            }
            else
            {
                DrawPanel(spriteBatch, _zenFieldRect, Theme.SlotBg);
                DrawPanel(spriteBatch, _feeFieldRect, Theme.SlotBg);
            }
        }

        private void DrawSeason6PageButtons(SpriteBatch spriteBatch)
        {
            if (!IsPaged || _font == null)
                return;

            int totalPages = TotalLogicalPages;
            if (totalPages <= 1)
                return;

            int currentPage = CurrentLogicalPage;
            bool prevEnabled = currentPage > 0;
            bool nextEnabled = currentPage < totalPages - 1;
            Rectangle prevTranslated = Translate(_pagePreviousRect);
            Rectangle nextTranslated = Translate(_pageNextRect);

            if (IsMobilePaged)
            {
                bool zh = Localization.Loc.IsChinese;
                float pageBtnFont = 14.5f;
                S6ClassicFrame.DrawThreeFramePillButton(
                    spriteBatch, prevTranslated, zh ? "< 上一页" : "< Prev",
                    hovered: _pagePreviousHovered && prevEnabled, pressed: false, selected: false,
                    disabled: !prevEnabled, fontSize: pageBtnFont, alpha: Alpha, useSmall: true);

                S6ClassicFrame.DrawThreeFramePillButton(
                    spriteBatch, nextTranslated, zh ? "下一页 >" : "Next >",
                    hovered: _pageNextHovered && nextEnabled, pressed: false, selected: false,
                    disabled: !nextEnabled, fontSize: pageBtnFont, alpha: Alpha, useSmall: true);

                // Recessed S6 bronze-framed page counter badge with generous spacing between the two pills
                int badgeX = prevTranslated.Right + 6;
                int badgeW = Math.Max(40, nextTranslated.X - prevTranslated.Right - 12);
                Rectangle badgeRect = new(badgeX, prevTranslated.Y + 2, badgeW, prevTranslated.Height - 4);
                var pixel = GraphicsManager.Instance?.Pixel;
                if (pixel != null)
                {
                    spriteBatch.Draw(pixel, badgeRect, new Color(12, 14, 20) * (0.92f * Alpha));
                    Color badgeBorder = _isExpandedSection
                        ? new Color(110, 198, 232) * (0.92f * Alpha)
                        : new Color(156, 134, 92) * (0.88f * Alpha);
                    UiDrawHelper.DrawBorder(spriteBatch, badgeRect, badgeBorder, 1);
                }

                string pageText = $"{currentPage + 1} / {totalPages}";
                Color pageColor = _isExpandedSection ? new Color(148, 234, 255) : new Color(252, 224, 132);
                float pageNumSize = OrnateDraw.FitSize(pageText, 16f, badgeRect.Width - 6, 13f);
                OrnateDraw.TextCentered(spriteBatch, pageText, badgeRect, pageNumSize, pageColor, Alpha, bold: true);
                return;
            }

            DrawPageButton(spriteBatch, _pagePreviousRect, "<", prevEnabled, _pagePreviousHovered);
            DrawPageButton(spriteBatch, _pageNextRect, ">", nextEnabled, _pageNextHovered);

            Rectangle labelRect = new(prevTranslated.Right, prevTranslated.Y,
                Math.Max(1, nextTranslated.X - prevTranslated.Right), prevTranslated.Height);
            string label = $"{currentPage + 1}/{totalPages}";
            float scale = 0.23f;
            Vector2 size = _font.MeasureString(label) * scale;
            Vector2 position = new(labelRect.X + (labelRect.Width - size.X) / 2f,
                labelRect.Y + (labelRect.Height - size.Y) / 2f);
            spriteBatch.DrawString(_font, label, position + Vector2.One, Color.Black * 0.6f,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, label, position, Theme.TextWhite,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawPageButton(SpriteBatch spriteBatch, Rectangle localRect, string label,
            bool enabled, bool hovered)
        {
            Rectangle rect = Translate(localRect);
            Color background = !enabled ? Theme.BgDarkest * 0.45f : hovered ? Theme.SlotHover : Theme.SlotBg;
            spriteBatch.Draw(GraphicsManager.Instance.Pixel, rect, background);
            UiDrawHelper.DrawBorder(spriteBatch, rect, enabled ? Theme.BorderInner : Theme.BorderOuter, 1);

            float scale = IsMobilePaged ? 0.34f : 0.28f;
            Vector2 size = _font.MeasureString(label) * scale;
            Vector2 position = new(rect.X + (rect.Width - size.X) / 2f,
                rect.Y + (rect.Height - size.Y) / 2f);
            spriteBatch.DrawString(_font, label, position, enabled ? Theme.TextWhite : Theme.TextDark,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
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

        private void DrawSeason6Button(SpriteBatch spriteBatch, Rectangle localRect, string label, Texture2D texture)
        {
            // This method is called while the static surface is bound. Coordinates must stay
            // local to the render target; screen translation is only valid in live Draw().
            var rect = localRect;
            if (IsUsableTexture(texture))
                spriteBatch.Draw(texture, rect, Color.White);
            else
            {
                spriteBatch.Draw(GraphicsManager.Instance.Pixel, rect, Theme.SlotBg);
                UiDrawHelper.DrawBorder(spriteBatch, rect, Theme.BorderInner, 1);
            }
            if (_font == null) return;
            float scale = 0.25f;
            Vector2 size = _font.MeasureString(label) * scale;
            Vector2 pos = new(rect.X + (rect.Width - size.X) / 2f, rect.Y + (rect.Height - size.Y) / 2f);
            spriteBatch.DrawString(_font, label, pos + Vector2.One, Color.Black * 0.55f,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, label, pos, Theme.TextWhite,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawModernHeader(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var headerBg = new Rectangle(8, 6, WINDOW_WIDTH - 16, HEADER_HEIGHT - 8);
            DrawPanel(spriteBatch, headerBg, Theme.BgMid);

            spriteBatch.Draw(pixel, new Rectangle(20, 8, WINDOW_WIDTH - 40, 2), Theme.Secondary * 0.8f);
            spriteBatch.Draw(pixel, new Rectangle(30, 10, WINDOW_WIDTH - 60, 1), Theme.Secondary * 0.3f);

            if (_font != null)
            {
                string title = Localization.Loc.IsChinese ? "仓库" : "VAULT";
                float scale = 0.50f;
                Vector2 size = _font.MeasureString(title) * scale;
                Vector2 pos = new((WINDOW_WIDTH - size.X) / 2, (HEADER_HEIGHT - size.Y) / 2 + 2);

                spriteBatch.Draw(pixel, new Rectangle((int)pos.X - 20, (int)pos.Y - 4, (int)size.X + 40, (int)size.Y + 8),
                                new Color(90, 140, 200, 30));

                spriteBatch.DrawString(_font, title, pos + new Vector2(2, 2), Color.Black * 0.5f,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, title, pos, Theme.TextWhite,
                                       0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            int sepY = HEADER_HEIGHT - 2;
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(20, sepY, (WINDOW_WIDTH - 40) / 2, 1),
                                  Color.Transparent, Theme.BorderInner);
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(WINDOW_WIDTH / 2, sepY, (WINDOW_WIDTH - 40) / 2, 1),
                                  Theme.BorderInner, Color.Transparent);
        }

        private void DrawModernGridSection(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            DrawSectionHeader(spriteBatch, "STORED ITEMS", _gridFrameRect.X, _gridFrameRect.Y + 4, _gridFrameRect.Width);
            DrawPanel(spriteBatch, _gridFrameRect, Theme.BgMid);

            spriteBatch.Draw(pixel, _gridRect, Theme.SlotBg);

            spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Y, _gridRect.Width, 2), Color.Black * 0.4f);
            spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Y, 2, _gridRect.Height), Color.Black * 0.3f);

            Color gridLine = new(40, 48, 60, 100);
            Color gridLineMajor = new(55, 65, 80, 120);

            for (int x = 1; x < Columns; x++)
            {
                int lineX = _gridRect.X + x * VAULT_SQUARE_WIDTH;
                bool isMajor = x == Columns / 2;
                spriteBatch.Draw(pixel, new Rectangle(lineX, _gridRect.Y, 1, _gridRect.Height), isMajor ? gridLineMajor : gridLine);
            }

            for (int y = 1; y < VisibleRows; y++)
            {
                int lineY = _gridRect.Y + y * VAULT_SQUARE_HEIGHT;
                bool isMajor = y == VisibleRows / 2;
                spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, lineY, _gridRect.Width, 1), isMajor ? gridLineMajor : gridLine);
            }

            spriteBatch.Draw(pixel, new Rectangle(_gridRect.X, _gridRect.Bottom - 1, _gridRect.Width, 1), Theme.BorderHighlight * 0.2f);
            spriteBatch.Draw(pixel, new Rectangle(_gridRect.Right - 1, _gridRect.Y, 1, _gridRect.Height), Theme.BorderHighlight * 0.15f);
        }

        private void DrawModernFooter(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            int sepY = _footerRect.Y - 4;
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(30, sepY, (WINDOW_WIDTH - 60) / 2, 1),
                                  Color.Transparent, Theme.Secondary * 0.4f);
            UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(WINDOW_WIDTH / 2, sepY, (WINDOW_WIDTH - 60) / 2, 1),
                                  Theme.Secondary * 0.4f, Color.Transparent);

            DrawPanel(spriteBatch, _footerRect, Theme.BgMid);

            // Zen coin icon
            int coinX = _footerRect.X + 18;
            int coinY = _footerRect.Y + _footerRect.Height / 2;

            DrawFilledCircle(spriteBatch, coinX, coinY, 10, Theme.AccentDim);
            DrawFilledCircle(spriteBatch, coinX, coinY, 7, Theme.Accent);
            DrawFilledCircle(spriteBatch, coinX - 2, coinY - 2, 3, Theme.AccentBright * 0.6f);

            // Zen field background
            DrawPanel(spriteBatch, _zenFieldRect, Theme.SlotBg);
            var innerField = new Rectangle(_zenFieldRect.X + 2, _zenFieldRect.Y + 2,
                                           _zenFieldRect.Width - 4, _zenFieldRect.Height - 4);
            spriteBatch.Draw(pixel, innerField, Theme.BgDarkest * 0.7f);
        }

        // ═══════════════════════════════════════════════════════════════
        // DYNAMIC DRAWING
        // ═══════════════════════════════════════════════════════════════

        /// <summary>Window, title, slot grid using authentic S6 newui_* textures (matching InventoryControl).</summary>
        private void DrawOrnateFrame(SpriteBatch spriteBatch)
        {
            float alpha = Alpha;
            var pixel = GraphicsManager.Instance?.Pixel;
            Rectangle frame = LayoutRectangle;
            Rectangle grid = Translate(_gridRect);
            Rectangle gridFrame = Translate(_gridFrameRect);

            S6ClassicFrame.DrawWindowFrame(spriteBatch, frame, GetVaultTitleText(), alpha);

            if (pixel != null)
            {
                spriteBatch.Draw(pixel, gridFrame, new Color(8, 10, 14) * (0.78f * alpha));
                UiDrawHelper.DrawBorder(spriteBatch, gridFrame, new Color(138, 134, 126) * (0.85f * alpha), 1);
            }

            for (int r = 0; r < VisibleRows; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    var cell = new Rectangle(
                        grid.X + c * VAULT_SQUARE_WIDTH,
                        grid.Y + r * VAULT_SQUARE_HEIGHT,
                        VAULT_SQUARE_WIDTH,
                        VAULT_SQUARE_HEIGHT);
                    S6ClassicFrame.DrawItemBoxCell(spriteBatch, cell, alpha);
                }
            }
        }

        private string GetVaultTitleText()
        {
            bool zh = Localization.Loc.IsChinese;
            byte lockState = _characterState?.VaultProtectionState ?? 0;
            bool expanded = HasExpandedVault;
            string vaultName = _isExpandedSection
                ? (zh ? "扩展仓库" : "Expanded Vault")
                : (expanded ? (zh ? "主仓库" : "Main Vault") : (zh ? "仓库" : "Vault"));
            if (lockState == 1)
                return $"{vaultName} ({(zh ? "已锁定" : "Locked")})";
            string capacityTag = expanded ? (zh ? "240格" : "240") : (zh ? "120格" : "120");
            return $"{vaultName} ({capacityTag})";
        }

        private void DrawSeason6LiveTitle(SpriteBatch spriteBatch)
        {
            if (_font == null) return;
            string title = GetVaultTitleText();
            float scale = 13f / 25f;
            Vector2 size = _font.MeasureString(title) * scale;
            Vector2 pos = new(LayoutRectangle.X + (WINDOW_WIDTH - size.X) / 2f,
                              LayoutRectangle.Y + 65f - size.Y / 2f);
            spriteBatch.DrawString(_font, title, pos + Vector2.One, Color.Black * 0.6f,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, title, pos, Theme.TextWhite * Alpha,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        /// <summary>Rim colour of an item's backing plate by rarity (as in the inventory); null for plain items.</summary>
        private static Color? OrnateRarity(InventoryItem item) =>
            item.Details.IsExcellent ? new Color(110, 230, 110) :
            item.Details.IsAncient ? new Color(90, 190, 255) :
            item.Details.Level >= 7 ? OrnateStyle.Gold :
            null;

        private void DrawCloseButton(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var rect = Translate(_closeButtonRect);
            if (!IsSeason6)
            {
                S6ClassicFrame.DrawBuiltInCloseHover(spriteBatch, LayoutRectangle, _closeHovered, Alpha);
                return;
            }
            if (IsUsableTexture(_s6Close))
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

            for (int i = -halfSize; i <= halfSize; i++)
            {
                spriteBatch.Draw(pixel, new Rectangle(cx + i - thickness / 2, cy + i - thickness / 2, thickness, thickness), btnColor);
                spriteBatch.Draw(pixel, new Rectangle(cx + i - thickness / 2, cy - i - thickness / 2, thickness, thickness), btnColor);
            }
        }

        private void DrawZenText(SpriteBatch spriteBatch)
        {
            if (_font == null) return;

            var zenRect = Translate(_zenFieldRect);
            var pixel = GraphicsManager.Instance.Pixel;

            if (!IsSeason6)
            {
                if (!_isZenInputActive)
                {
                    S6ClassicFrame.DrawMoneyBar(spriteBatch, zenRect, _vaultZen, Alpha);
                }
                else
                {
                    // Typing an amount: focused field with the direction as caption.
                    OrnateWidgets.InputFrame(spriteBatch, zenRect, true, false, Alpha);
                    int coin = zenRect.Height - 6;
                    OrnateItemUi.Glyph(spriteBatch, "zen", new Rectangle(zenRect.X + 4, zenRect.Center.Y - coin / 2, coin, coin), Color.White, Alpha);
                    var area = new Rectangle(zenRect.X + coin + 10, zenRect.Y, zenRect.Width - coin - 20, zenRect.Height);
                    bool deposit = _zenMoveDirection == VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault;
                    OrnateDraw.TextLeft(spriteBatch, deposit ? (Localization.Loc.IsChinese ? "存入" : "Deposit") : (Localization.Loc.IsChinese ? "取出" : "Withdraw"), area, 14.5f, OrnateStyle.TextMuted, Alpha, bold: true);
                    string amount = (_zenInputText.Length == 0 ? "0" : _zenInputText) + (_zenInputShowCursor ? "|" : " ");
                    OrnateDraw.TextRight(spriteBatch, amount, area, 16.5f, OrnateStyle.Gold, Alpha, bold: true);
                }

                // Usage fee row: dark metallic inset label "仓库使用费" on left + fee value on right
                var feeRect = Translate(_feeFieldRect);
                int labelW = Math.Min(108, feeRect.Width / 2);
                var s6Rim = new Color(128, 124, 118) * (0.85f * Alpha);
                var feeLabelBox = new Rectangle(feeRect.X, feeRect.Y, labelW, feeRect.Height);
                if (pixel != null) spriteBatch.Draw(pixel, feeLabelBox, new Color(12, 14, 18) * (0.88f * Alpha));
                UiDrawHelper.DrawBorder(spriteBatch, feeLabelBox, s6Rim);
                string feeCaption = Localization.Loc.IsChinese ? "仓库使用费" : "Fee";
                Rectangle feeLabelTextRect = new(feeLabelBox.X + 6, feeLabelBox.Y, feeLabelBox.Width - 12, feeLabelBox.Height);
                float feeCaptionSz = OrnateDraw.FitSize(feeCaption, 14f, feeLabelTextRect.Width, 11.5f);
                OrnateDraw.TextLeft(spriteBatch, feeCaption, feeLabelTextRect, feeCaptionSz, new Color(238, 92, 82), Alpha, bold: true);
                var feeBox = new Rectangle(feeRect.X + labelW + 4, feeRect.Y, feeRect.Width - labelW - 4, feeRect.Height);
                if (pixel != null) spriteBatch.Draw(pixel, feeBox, new Color(12, 14, 18) * (0.88f * Alpha));
                UiDrawHelper.DrawBorder(spriteBatch, feeBox, s6Rim);
                long fee = CalculateVaultUsageFee();
                string feeValStr = fee.ToString("N0");
                Rectangle feeValRect = new(feeBox.X + 6, feeBox.Y, feeBox.Width - 12, feeBox.Height);
                float feeValSz = OrnateDraw.FitSize(feeValStr, 15.5f, feeValRect.Width, 12.5f);
                OrnateDraw.TextRight(spriteBatch, feeValStr, feeValRect, feeValSz, Color.White, Alpha, bold: true);
                return;
            }

            int s6CoinSize = zenRect.Height - 2;
            OrnateItemUi.Glyph(spriteBatch, "zen", new Rectangle(zenRect.X - s6CoinSize - 8, zenRect.Center.Y - s6CoinSize / 2, s6CoinSize, s6CoinSize), Color.White, Alpha);

            if (_isZenInputActive && pixel != null)
            {
                var borderColor = Theme.AccentBright * 0.9f;
                spriteBatch.Draw(pixel, new Rectangle(zenRect.X, zenRect.Y, zenRect.Width, 2), borderColor);
                spriteBatch.Draw(pixel, new Rectangle(zenRect.X, zenRect.Bottom - 2, zenRect.Width, 2), borderColor);
                spriteBatch.Draw(pixel, new Rectangle(zenRect.X, zenRect.Y, 2, zenRect.Height), borderColor);
                spriteBatch.Draw(pixel, new Rectangle(zenRect.Right - 2, zenRect.Y, 2, zenRect.Height), borderColor);
            }

            string zenText = _isZenInputActive
                ? $"{(_zenMoveDirection == VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault ? (Localization.Loc.IsChinese ? "存入" : "IN") : (Localization.Loc.IsChinese ? "取出" : "OUT"))}: {(_zenInputText.Length == 0 ? "0" : _zenInputText)}{(_zenInputShowCursor ? "|" : string.Empty)}"
                : _vaultZen.ToString("N0");
            float scale = 0.35f;
            Vector2 size = _font.MeasureString(zenText) * scale;
            Vector2 pos = new(zenRect.Right - size.X - 8, zenRect.Y + (zenRect.Height - size.Y) / 2f);

            spriteBatch.DrawString(_font, zenText, pos, (_isZenInputActive ? Theme.TextGold : Color.White) * Alpha,
                                  0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

            var s6FeeRect = Translate(_feeFieldRect);
            string feeLabel = Localization.Loc.IsChinese ? "仓库使用费" : "Usage Fee";
            float feeLabelScale = 0.31f;
            Vector2 feeLabelSize = _font.MeasureString(feeLabel) * feeLabelScale;
            Vector2 feeLabelPos = new(s6FeeRect.X - feeLabelSize.X - 10, s6FeeRect.Y + (s6FeeRect.Height - feeLabelSize.Y) / 2f);
            spriteBatch.DrawString(_font, feeLabel, feeLabelPos, new Color(225, 76, 68) * Alpha, 0f, Vector2.Zero, feeLabelScale, SpriteEffects.None, 0f);

            string feeText = CalculateVaultUsageFee().ToString("N0");
            Vector2 feeSize = _font.MeasureString(feeText) * scale;
            Vector2 feePos = new(s6FeeRect.Right - feeSize.X - 8, s6FeeRect.Y + (s6FeeRect.Height - feeSize.Y) / 2f);
            spriteBatch.DrawString(_font, feeText, feePos, Color.White * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawZenButtons(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _font == null) return;

            bool depositOn = _isZenInputActive && _zenMoveDirection == VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault;
            bool withdrawOn = _isZenInputActive && _zenMoveDirection == VaultMoveMoneyRequest.VaultMoneyMoveDirection.VaultToInventory;
            bool lockedOrPin = (_characterState?.VaultProtectionState ?? 0) is 1 or 12;
            DrawVaultSquareButton(spriteBatch, Translate(_depositButtonRect), VaultSquareIcon.Deposit, _depositHovered, depositOn);
            DrawVaultSquareButton(spriteBatch, Translate(_withdrawButtonRect), VaultSquareIcon.Withdraw, _withdrawHovered, withdrawOn);
            DrawVaultSquareButton(spriteBatch, Translate(_lockButtonRect), VaultSquareIcon.Lock, _lockHovered, lockedOrPin);
            DrawQuickTransferToggleButton(spriteBatch, Translate(_quickTransferButtonRect), _quickTransferHovered, QuickTransferEnabled);
            DrawVaultSquareButton(spriteBatch, Translate(_expandButtonRect), VaultSquareIcon.Expand, _expandHovered, _isExpandedSection);
        }

        private void DrawSeason6ActionButton(SpriteBatch spriteBatch, Rectangle localRect, string label, bool hovered, bool active)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _font == null) return;

            var rect = Translate(localRect);
            Color bg = active ? new Color(72, 54, 28, 220) : Theme.BgDarkest * 0.8f;
            if (hovered) bg = Color.Lerp(bg, Theme.BgLight, 0.28f);
            Color border = active ? Theme.Accent : hovered ? Theme.AccentBright : Theme.BorderInner;

            spriteBatch.Draw(pixel, rect, bg);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 2), border);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 2, rect.Width, 2), border);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, 2, rect.Height), border);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - 2, rect.Y, 2, rect.Height), border);

            float scale = IsMobilePaged ? 0.34f : 0.28f;
            Vector2 size = _font.MeasureString(label) * scale;
            Vector2 pos = new(rect.X + (rect.Width - size.X) / 2f, rect.Y + (rect.Height - size.Y) / 2f);
            Color textColor = active || hovered ? Theme.TextGold : Theme.TextWhite;
            spriteBatch.DrawString(_font, label, pos + Vector2.One, Color.Black * 0.65f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, label, pos, textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawZenButton(SpriteBatch spriteBatch, Rectangle localRect, string label, bool hovered, VaultMoveMoneyRequest.VaultMoneyMoveDirection direction)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _font == null) return;

            var rect = Translate(localRect);
            bool selected = _isZenInputActive && _zenMoveDirection == direction;

            Color bg = Theme.BgDarkest * 0.7f;
            if (hovered) bg = Color.Lerp(bg, Theme.BgLight, 0.25f);
            if (selected) bg = Color.Lerp(bg, Theme.Secondary, 0.45f);

            Color border = selected ? Theme.Accent : Theme.BorderInner;

            spriteBatch.Draw(pixel, rect, bg);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 2), border);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 2, rect.Width, 2), border);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, 2, rect.Height), border);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - 2, rect.Y, 2, rect.Height), border);

            float scale = 0.30f;
            Vector2 size = _font.MeasureString(label) * scale;
            Vector2 pos = new(rect.X + (rect.Width - size.X) / 2, rect.Y + (rect.Height - size.Y) / 2);
            Color textColor = selected ? Theme.TextWhite : Theme.TextGray;

            spriteBatch.DrawString(_font, label, pos + Vector2.One, Color.Black * 0.6f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, label, pos, textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawGridOverlays(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            Point gridOrigin = new(LayoutRectangle.X + _gridRect.X, LayoutRectangle.Y + _gridRect.Y);
            var activeDragged = _draggedItem ?? InventoryControl.Instance?.GetDraggedItem();

            // Drag preview highlight
            if (activeDragged != null && _pendingDropSlot.X >= 0)
            {
                // Match inventory: highlight the entire footprint (green=valid, red=invalid)
                for (int y = 0; y < VisibleRows; y++)
                {
                    for (int x = 0; x < Columns; x++)
                    {
                        var highlight = GetSlotHighlightColor(new Point(x, y), activeDragged);
                        if (!highlight.HasValue)
                            continue;

                        var rect = new Rectangle(
                            gridOrigin.X + x * VAULT_SQUARE_WIDTH,
                            gridOrigin.Y + y * VAULT_SQUARE_HEIGHT,
                            VAULT_SQUARE_WIDTH, VAULT_SQUARE_HEIGHT);
                        spriteBatch.Draw(pixel, rect, highlight.Value);
                    }
                }
            }

            // Hovered slot highlight (when not dragging item)
            if (activeDragged == null)
            {
                ItemGridRenderHelper.DrawGridOverlays(spriteBatch, pixel, LayoutRectangle, _gridRect, _hoveredItem, _hoveredSlot,
                                 VAULT_SQUARE_WIDTH, VAULT_SQUARE_HEIGHT, Theme.SlotHover, Theme.Secondary, Alpha);
            }
        }

        private void DrawVaultItems(SpriteBatch spriteBatch)
        {
            var font = _font ?? GraphicsManager.Instance.Font;
            Point gridOrigin = new(LayoutRectangle.X + _gridRect.X, LayoutRectangle.Y + _gridRect.Y);
            var pixel = GraphicsManager.Instance.Pixel;
            _jewelEntries.Clear();

            foreach (var item in _items)
            {
                if (item == _draggedItem) continue;
                if (!IsItemOnCurrentPage(item)) continue;
                int visTop = Math.Max(0, item.GridPosition.Y);
                int visBot = Math.Min(VisibleRows, item.GridPosition.Y + item.Definition.Height);
                if (visBot <= visTop) continue;

                var rect = new Rectangle(
                    gridOrigin.X + item.GridPosition.X * VAULT_SQUARE_WIDTH,
                    gridOrigin.Y + visTop * VAULT_SQUARE_HEIGHT,
                    item.Definition.Width * VAULT_SQUARE_WIDTH,
                    (visBot - visTop) * VAULT_SQUARE_HEIGHT);

                bool isHovered = item == _hoveredItem;
                Texture2D texture = ResolveItemTexture(item, rect.Width, rect.Height, isHovered, allowGenerate: true);

                if (!IsSeason6)
                {
                    // Modern: the inventory's backing plate (rarity rim), gold outline while hovered.
                    OrnateItemUi.ItemBacking(spriteBatch, rect, OrnateRarity(item), Alpha);
                    if (isHovered)
                        OrnateItemUi.CellHighlight(spriteBatch, rect, OrnateStyle.Gold, Alpha);
                }

                // Glow similar to inventory
                Color glowColor = IsSeason6 ? ItemUiHelper.GetItemGlowColor(item, GlowPalette) : Color.Transparent;
                if (IsSeason6 && (glowColor.A > 0 || isHovered))
                {
                    Color finalGlow = isHovered ? Color.Lerp(glowColor, Theme.Accent, 0.4f) : glowColor;
                    finalGlow.A = (byte)Math.Min(255, finalGlow.A + (isHovered ? 40 : 0));
                    ItemUiHelper.DrawItemGlow(spriteBatch, pixel, rect, finalGlow);
                }

                // Cell background
                if (IsSeason6 && pixel != null)
                {
                    var bgRect = new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
                    spriteBatch.Draw(pixel, bgRect, isHovered ? Theme.SlotHover : Theme.SlotBg);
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

                if (font != null && item.Details.Level > 0)
                {
                    ItemGridRenderHelper.DrawItemLevelBadge(spriteBatch, pixel, font, rect, item.Details.Level,
                                       lvl => lvl >= 9 ? Theme.Danger :
                                              lvl >= 7 ? Theme.Accent :
                                              lvl >= 4 ? Theme.AccentDim :
                                              Theme.TextGray,
                                       new Color(0, 0, 0, 180));
                }
            }

            if (_jewelEntries.Count > 0)
            {
                JewelShineOverlay.DrawBatch(spriteBatch, _jewelEntries, _currentGameTime, Alpha, UiScaler.SpriteTransform);
            }
        }

        private void DrawTooltip(SpriteBatch spriteBatch)
        {
            if (_hoveredItem == null || _font == null) return;

            var lines = ItemUiHelper.BuildTooltipLines(_hoveredItem);
            if (!IsSeason6)
            {
                var hovered = ToScreen(new Rectangle(
                    LayoutRectangle.X + _gridRect.X + _hoveredItem.GridPosition.X * VAULT_SQUARE_WIDTH,
                    LayoutRectangle.Y + _gridRect.Y + _hoveredItem.GridPosition.Y * VAULT_SQUARE_HEIGHT,
                    _hoveredItem.Definition.Width * VAULT_SQUARE_WIDTH,
                    _hoveredItem.Definition.Height * VAULT_SQUARE_HEIGHT));
                OrnateItemUi.Tooltip(spriteBatch, lines, OrnateRarity(_hoveredItem) ?? OrnateStyle.TextLight, hovered,
                    MuGame.Instance.UiMouseState.Position);
                return;
            }

            const float scale = 0.37f;
            const int lineSpacing = 3;
            const int paddingX = 10;
            const int paddingY = 9;

            int maxWidth = 0;
            int totalHeight = 0;
            foreach (var (text, _) in lines)
            {
                Vector2 sz = _font.MeasureString(text) * scale;
                maxWidth = Math.Max(maxWidth, (int)MathF.Ceiling(sz.X));
                totalHeight += (int)MathF.Ceiling(sz.Y) + lineSpacing;
            }
            totalHeight += 6; // separator after first line

            int tooltipWidth = maxWidth + paddingX * 2;
            int tooltipHeight = totalHeight + paddingY * 2;

            Point mouse = MuGame.Instance.UiMouseState.Position;
            var itemRect = new Rectangle(
                DisplayRectangle.X + _gridRect.X + _hoveredItem.GridPosition.X * VAULT_SQUARE_WIDTH,
                DisplayRectangle.Y + _gridRect.Y + _hoveredItem.GridPosition.Y * VAULT_SQUARE_HEIGHT,
                _hoveredItem.Definition.Width * VAULT_SQUARE_WIDTH,
                _hoveredItem.Definition.Height * VAULT_SQUARE_HEIGHT);

            Rectangle tooltipRect = new(mouse.X + 16, mouse.Y + 16, tooltipWidth, tooltipHeight);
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

            bool leftPressed = mouse.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftPressed &&
                                   prev.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftPressed &&
                                    prev.LeftButton == ButtonState.Pressed;
            bool rightJustPressed = mouse.RightButton == ButtonState.Pressed &&
                                    prev.RightButton == ButtonState.Released;

            Point mousePos = mouse.Position;

            if (_draggedItem != null && leftPressed && !_dragMoved)
            {
                if (Math.Abs(mousePos.X - _dragStartScreenPos.X) >= 10 ||
                    Math.Abs(mousePos.Y - _dragStartScreenPos.Y) >= 10)
                {
                    _dragMoved = true;
                }
            }

            if (rightJustPressed && _draggedItem == null && _hoveredItem != null)
            {
                if (TryQuickWithdrawToInventory(_hoveredItem))
                {
                    Scene?.SetMouseInputConsumed();
                    return;
                }
            }

            if (leftJustReleased && _draggedItem != null && _dragMoved)
            {
                AttemptDrop(mousePos, fromRelease: true);
                Scene?.SetMouseInputConsumed();
                return;
            }

            if (!leftJustPressed) return;

            if (IsPaged && _draggedItem == null)
            {
                if (Translate(_pagePreviousRect).Contains(ToLayout(mousePos)))
                {
                    SetLogicalPage(CurrentLogicalPage - 1);
                    Scene?.SetMouseInputConsumed();
                    return;
                }

                if (Translate(_pageNextRect).Contains(ToLayout(mousePos)))
                {
                    SetLogicalPage(CurrentLogicalPage + 1);
                    Scene?.SetMouseInputConsumed();
                    return;
                }
            }

            if (_draggedItem == null)
            {
                if (_hoveredItem != null)
                {
                    if (QuickTransferEnabled && TryQuickWithdrawToInventory(_hoveredItem))
                    {
                        Scene?.SetMouseInputConsumed();
                        return;
                    }
                    BeginDrag(_hoveredItem);
                    Scene?.SetMouseInputConsumed();
                }
                return;
            }

            AttemptDrop(mousePos, fromRelease: false);
            Scene?.SetMouseInputConsumed();
        }

        private void UpdateHoverState()
        {
            var mouse = MuGame.Instance.UiMouseState.Position;
            _pagePreviousHovered = IsPaged && Translate(_pagePreviousRect).Contains(ToLayout(mouse));
            _pageNextHovered = IsPaged && Translate(_pageNextRect).Contains(ToLayout(mouse));
            var externalDragged = InventoryControl.Instance?.GetDraggedItem();

            if (_draggedItem != null)
            {
                var dropSlot = GetSlotAtScreenPosition(mouse);
                _pendingDropSlot = dropSlot.X >= 0 ? dropSlot : new Point(-1, -1);
                _hoveredItem = null;
                _hoveredSlot = dropSlot;
                return;
            }
            else if (externalDragged != null)
            {
                var dropSlot = GetSlotAtScreenPosition(mouse);
                _pendingDropSlot = dropSlot.X >= 0 ? dropSlot : new Point(-1, -1);
                _hoveredItem = null;
                _hoveredSlot = dropSlot;
                return;
            }

            _hoveredSlot = GetSlotAtScreenPosition(mouse);
            _hoveredItem = GetItemAt(mouse);
        }

        private void PrecacheAnimatedPreviews()
        {
            if (_currentGameTime == null)
                return;

            CacheAnimatedPreview(_hoveredItem);
            CacheAnimatedPreview(_draggedItem);
        }

        private void CacheAnimatedPreview(InventoryItem item)
        {
            if (item == null)
                return;

            int w = item.Definition.Width * VAULT_SQUARE_WIDTH;
            int h = item.Definition.Height * VAULT_SQUARE_HEIGHT;
            var key = (item, w, h, true);
            if (_bmdPreviewCache.TryGetValue(key, out var existing) && existing != null)
            {
                return;
            }

            try
            {
                var animated = BmdPreviewRenderer.GetAnimatedPreview(item, w, h, _currentGameTime);
                if (animated != null)
                {
                    _bmdPreviewCache[key] = animated;
                }
            }
            catch
            {
                // ignore and leave cache empty; will fall back to static
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // DRAG & DROP
        // ═══════════════════════════════════════════════════════════════

        private void BeginDrag(InventoryItem item)
        {
            _draggedItem = item;
            _draggedOriginalSlot = item.GridPosition;
            _dragStartScreenPos = MuGame.Instance.UiMouseState.Position;
            _dragMoved = false;
            _lastVaultItemClickTime = DateTime.Now;
            _lastVaultItemClickSlot = item.GridPosition;
            RemoveItemFromGrid(item);
            _hoveredItem = null;
            _pendingDropSlot = new Point(-1, -1);

            // Pre-cache drag preview while we're outside the draw pass to avoid render-target thrashing.
            int w = item.Definition.Width * VAULT_SQUARE_WIDTH;
            int h = item.Definition.Height * VAULT_SQUARE_HEIGHT;
            _ = ResolveItemTexture(item, w, h, animated: false);
        }

        private void AttemptDrop(Point mousePos, bool fromRelease = false)
        {
            if (_draggedItem == null) return;

            var dropSlot = GetSlotAtScreenPosition(mousePos);
            var inventory = InventoryControl.Instance;
            bool dropped = false;

            bool inOriginalFootprint = _draggedOriginalSlot.X >= 0 &&
                                       dropSlot.X >= _draggedOriginalSlot.X &&
                                       dropSlot.X < _draggedOriginalSlot.X + _draggedItem.Definition.Width &&
                                       dropSlot.Y >= _draggedOriginalSlot.Y &&
                                       dropSlot.Y < _draggedOriginalSlot.Y + _draggedItem.Definition.Height;

            if (!fromRelease &&
                inOriginalFootprint &&
                _draggedOriginalSlot == _lastVaultItemClickSlot &&
                (DateTime.Now - _lastVaultItemClickTime).TotalMilliseconds <= 600)
            {
                var clickedItem = _draggedItem;
                ReturnDraggedItem();
                _draggedItem = null;
                _draggedOriginalSlot = new Point(-1, -1);
                _dragMoved = false;
                _pendingDropSlot = new Point(-1, -1);
                _lastVaultItemClickTime = DateTime.MinValue;
                TryQuickWithdrawToInventory(clickedItem);
                return;
            }

            if (dropSlot.X >= 0 && CanPlaceAt(dropSlot, _draggedItem))
            {
                PlaceDraggedItem(dropSlot);
                int w = _draggedItem.Definition.Width * VAULT_SQUARE_WIDTH;
                int h = _draggedItem.Definition.Height * VAULT_SQUARE_HEIGHT;
                _ = ResolveItemTexture(_draggedItem, w, h, animated: Constants.ENABLE_ITEM_MATERIAL_ANIMATION);
                if (dropSlot != _draggedOriginalSlot)
                {
                    SendVaultMove(_draggedOriginalSlot, dropSlot);
                }
                dropped = true;
            }
            else if (inventory != null && inventory.Visible && inventory.DisplayRectangle.Contains(mousePos))
            {
                if (inventory.TryResolveDropSlotAtScreenPosition(mousePos, _draggedItem, out Point invSlot))
                {
                    MoveItemToInventory(invSlot, inventory);
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    dropped = true;
                }
            }

            if (!dropped)
            {
                ReturnDraggedItem();
            }

            _draggedItem = null;
            _draggedOriginalSlot = new Point(-1, -1);
            _dragMoved = false;
            _pendingDropSlot = new Point(-1, -1);
        }

        private void ReturnDraggedItem()
        {
            if (_draggedItem != null && _draggedOriginalSlot.X >= 0)
            {
                PlaceItemOnGrid(_draggedItem, _draggedOriginalSlot);
            }
        }

        private void PlaceDraggedItem(Point newSlot)
        {
            if (_draggedItem == null) return;
            PlaceItemOnGrid(_draggedItem, newSlot);
        }

        public bool TryQuickWithdrawToInventory(InventoryItem item)
        {
            if (item == null || !_items.Contains(item))
                return false;

            var inventory = InventoryControl.Instance;
            if (inventory == null)
                return false;

            if (!inventory.TryFindFirstFreeSlotPublic(item, out Point targetSlot))
            {
                MessageWindow.Show("背包空间不足，无法取出。");
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return false;
            }

            Point originalSlot = item.GridPosition;
            RemoveItemFromGrid(item);
            SendVaultWithdrawToInventory(item, originalSlot, targetSlot, inventory);
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            return true;
        }

        private void MoveItemToInventory(Point targetSlot, InventoryControl inventory)
        {
            if (_draggedItem == null) return;
            SendVaultWithdrawToInventory(_draggedItem, _draggedOriginalSlot, targetSlot, inventory);
        }

        private void SendVaultWithdrawToInventory(InventoryItem item, Point originalSlot, Point targetSlot, InventoryControl inventory)
        {
            byte fromSlot = (byte)GetServerSlot(item, originalSlot);
            byte toSlot = inventory != null
                ? inventory.BagGridToServerSlot(targetSlot)
                : (byte)(InventoryControl.InventorySlotOffsetConstant + (targetSlot.Y * InventoryControl.Columns) + targetSlot.X);

            var svc = _networkManager?.GetCharacterService();
            var state = _networkManager?.GetCharacterState();
            var version = _networkManager?.TargetVersion ?? TargetProtocolVersion.Season6;

            if (svc != null && state != null)
            {
                state.StashPendingVaultMove(fromSlot, 0xFF);

                var raw = item.RawData ?? Array.Empty<byte>();

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await svc.SendStorageItemMoveAsync(ItemStorageKind.Vault, fromSlot, ItemStorageKind.Inventory, toSlot, version, raw);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogError(ex, "Failed to move item from vault to inventory.");
                    }

                    await Task.Delay(1200);

                    if (_networkManager != null && state.IsVaultMovePending(fromSlot, 0xFF))
                    {
                        MuGame.ScheduleOnMainThread(state.RaiseVaultItemsChanged);
                    }

                    if (_networkManager != null && state.IsInventoryMovePending(toSlot, toSlot))
                    {
                        MuGame.ScheduleOnMainThread(state.RaiseInventoryChanged);
                    }
                });
            }

            _items.Remove(item);
            _serverSlots.Remove(item);
            _hoveredItem = null;
            inventory?.BringToFront();
        }

        private void SendVaultMove(Point fromSlot, Point toSlot)
        {
            byte from = (byte)GetServerSlot(_draggedItem, fromSlot);
            byte to = (byte)GetServerSlotForVisualSlot(toSlot);

            if (_draggedItem != null)
                _serverSlots[_draggedItem] = to;

            if (_networkManager == null) return;

            var svc = _networkManager.GetCharacterService();
            var state = _networkManager.GetCharacterState();

            if (svc == null || state == null) return;

            state.StashPendingVaultMove(from, to);

            var raw = _draggedItem?.RawData ?? Array.Empty<byte>();
            var version = _networkManager.TargetVersion;

            _ = Task.Run(async () =>
            {
                try
                {
                    await svc.SendStorageItemMoveAsync(ItemStorageKind.Vault, from, ItemStorageKind.Vault, to, version, raw);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Failed to move item inside vault.");
                }

                await Task.Delay(1200);
                if (_networkManager != null && state.IsVaultMovePending(from, to))
                {
                    MuGame.ScheduleOnMainThread(state.RaiseVaultItemsChanged);
                }
            });
        }

        // ═══════════════════════════════════════════════════════════════
        // HELPERS
        // ═══════════════════════════════════════════════════════════════

        private Rectangle Translate(Rectangle rect)
            => new(LayoutRectangle.X + rect.X, LayoutRectangle.Y + rect.Y, rect.Width, rect.Height);

        /// <summary>The window in layout units (it is drawn at <see cref="GameControl.Scale"/>).</summary>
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

        /// <summary>A rectangle in layout units on screen.</summary>
        private Rectangle ToScreen(Rectangle layout)
        {
            Point origin = DisplayRectangle.Location;
            return new Rectangle(
                origin.X + (int)MathF.Round((layout.X - origin.X) * Scale),
                origin.Y + (int)MathF.Round((layout.Y - origin.Y) * Scale),
                (int)MathF.Round(layout.Width * Scale),
                (int)MathF.Round(layout.Height * Scale));
        }

        private InventoryItem GetItemAt(Point mousePos)
        {
            mousePos = ToLayout(mousePos);
            if (!LayoutRectangle.Contains(mousePos)) return null;

            Point gridOrigin = new(LayoutRectangle.X + _gridRect.X, LayoutRectangle.Y + _gridRect.Y);

            foreach (var item in _items)
            {
                if (item == _draggedItem) continue;
                if (!IsItemOnCurrentPage(item)) continue;
                int visTop = Math.Max(0, item.GridPosition.Y);
                int visBot = Math.Min(VisibleRows, item.GridPosition.Y + item.Definition.Height);
                if (visBot <= visTop) continue;

                var rect = new Rectangle(
                    gridOrigin.X + item.GridPosition.X * VAULT_SQUARE_WIDTH,
                    gridOrigin.Y + visTop * VAULT_SQUARE_HEIGHT,
                    item.Definition.Width * VAULT_SQUARE_WIDTH,
                    (visBot - visTop) * VAULT_SQUARE_HEIGHT);

                if (rect.Contains(mousePos)) return item;
            }

            return null;
        }

        private Action _onVaultItemsChanged;

        private void HandleVisibilityLost()
        {
            CancelZenInput();
            SendCloseNpcRequest();
            _vaultZen = 0;
            _items.Clear();
            _serverSlots.Clear();
            ClearGrid();
            _itemTextureCache.Clear();
            _bmdPreviewCache.Clear();
            _draggedItem = null;
            _hoveredItem = null;
            _pendingDropSlot = new Point(-1, -1);
            _isDragging = false;
            _pendingShow = false;
            _warmupComplete = false;
            _season6Page = 0;
            _characterState?.ClearVaultItems();
        }

        public void SetVaultZen(uint amount)
        {
            _vaultZen = amount;
        }

        private void SendCloseNpcRequest()
        {
            if (_closeRequestSent) return;
            _closeRequestSent = true;
            var svc = _networkManager?.GetCharacterService();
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
                _onVaultItemsChanged = () => MuGame.ScheduleOnMainThread(RefreshVaultContent);
                _characterState.VaultItemsChanged += _onVaultItemsChanged;
            }
        }

        private void RefreshVaultContent()
        {
            if (_characterState == null) return;

            bool wasVisible = Visible;

            _items.Clear();
            _serverSlots.Clear();
            ClearGrid();

            var vaultItems = _characterState.GetVaultItems();
            foreach (var kv in vaultItems)
            {
                byte slot = kv.Key;
                byte[] data = kv.Value;

                int gridX = slot % Columns;
                int gridY = GetVisualRow(slot);

                var def = ItemDatabase.GetItemDefinition(data)
                    ?? new ItemDefinition(0, ItemDatabase.GetItemName(data) ?? "Unknown Item", 1, 1, "Interface/newui_item_box.tga");

                var item = new InventoryItem(def, new Point(gridX, gridY), data, ItemDatabase.GetItemDurability(data));

                _items.Add(item);
                _serverSlots[item] = slot;
            }

            RebuildVisibleVaultGrid();

            foreach (var item in _items)
            {
                if (!string.IsNullOrEmpty(item.Definition.TexturePath) &&
                    !item.Definition.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
                {
                    _ = TextureLoader.Instance.Prepare(item.Definition.TexturePath);
                }
            }

            // Only auto-show from an item refresh when actual vault items are present.
            // Never auto-reopen on stale _vaultZen when ClearVaultItems() fires during CloseWindow().
            if (_items.Count > 0)
            {
                // Dock tightly to the left of InventoryControl before showing, then freeze position
                if (!wasVisible)
                    DockNextToInventory();
                else
                    Align = ControlAlign.None;
                // Use deferred show - warmup happens in Update(), window shows one frame later
                // to avoid black screen flicker from render target switches during Draw().
                // Only trigger pending show if not already visible (to avoid re-triggering sound on refresh)
                if (!wasVisible)
                {
                    _pendingShow = true;
                    _warmupComplete = false;
                }
                _closeRequestSent = false;
                _isDragging = false;
            }
        }

        private bool HandleZenControlsMouseInput(Point mousePos, bool leftJustPressed)
        {
            if (_draggedItem != null)
            {
                return false;
            }

            if (_isZenInputActive)
            {
                if (!leftJustPressed)
                {
                    return false;
                }

                if (_depositHovered)
                {
                    BeginZenInput(VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault);
                    return true;
                }

                if (_withdrawHovered)
                {
                    BeginZenInput(VaultMoveMoneyRequest.VaultMoneyMoveDirection.VaultToInventory);
                    return true;
                }

                if (_zenFieldHovered)
                {
                    return true;
                }

                CancelZenInput();
                return true;
            }

            if (!leftJustPressed)
            {
                return false;
            }

            if (_depositHovered)
            {
                BeginZenInput(VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault);
                return true;
            }

            if (_withdrawHovered)
            {
                BeginZenInput(VaultMoveMoneyRequest.VaultMoneyMoveDirection.VaultToInventory);
                return true;
            }

            if (_zenFieldHovered)
            {
                BeginZenInput(_zenMoveDirection);
                return true;
            }

            if (_quickTransferHovered)
            {
                QuickTransferEnabled = !QuickTransferEnabled;
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return true;
            }

            if (_lockHovered)
            {
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                var service = MuGame.Network?.GetCharacterService();
                if (service != null)
                {
                    byte state = _characterState?.VaultProtectionState ?? 0;
                    var mode = state == 1
                        ? VaultPinDialog.PinMode.Unlock
                        : state == 12
                            ? VaultPinDialog.PinMode.RemovePin
                            : VaultPinDialog.PinMode.SetPin;
                    VaultPinDialog.Show(mode, service);
                }
                return true;
            }

            if (_expandHovered)
            {
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                if (!HasExpandedVault)
                {
                    RequestDialog.ShowInfo(Localization.Loc.IsChinese
                        ? "尚未解锁扩展仓库！\n请在 X 商店购买并使用【扩展仓库证明】解锁额外 120 格仓库。"
                        : "Expanded Vault is locked.\nUse a Vault Expansion Certificate from the X-Shop to unlock +120 slots.");
                }
                else
                {
                    _isExpandedSection = !_isExpandedSection;
                    _season6Page = 0;
                    RebuildVisibleVaultGrid();
                }
                return true;
            }

            return false;
        }

        private enum VaultSquareIcon { Deposit, Withdraw, Lock, Expand }

        private long CalculateVaultUsageFee()
        {
            int level = Math.Max(1, (int)(_characterState?.Level ?? 1));
            return level * 4L + _items.Count * 20L;
        }

        private void DrawRaised3DButtonChrome(SpriteBatch sb, Rectangle rect, bool hovered, bool active)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            // 1. Cast drop shadow below and right for strong 3D elevation off the stone footer
            sb.Draw(pixel, new Rectangle(rect.X + 2, rect.Bottom, rect.Width - 1, 3), Color.Black * (0.62f * Alpha));
            sb.Draw(pixel, new Rectangle(rect.Right, rect.Y + 2, 2, rect.Height - 1), Color.Black * (0.48f * Alpha));

            // 2. Outer metallic casing border
            Color outerFrame = active
                ? new Color(168, 124, 48)
                : hovered ? new Color(142, 146, 160) : new Color(68, 72, 82);
            sb.Draw(pixel, rect, outerFrame * Alpha);

            // 3. Raised inner face with high-contrast vertical gradient
            Rectangle face = new(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            Color top = active
                ? new Color(138, 104, 44)
                : hovered ? new Color(92, 98, 114) : new Color(72, 76, 88);
            Color bot = active
                ? new Color(56, 40, 14)
                : hovered ? new Color(42, 46, 56) : new Color(28, 30, 38);
            UiDrawHelper.DrawVerticalGradient(sb, face, top * Alpha, bot * Alpha, 10);

            // 4. Upper specular sheen strip for convex 3D cap illusion
            int glossH = Math.Max(4, (int)(face.Height * 0.42f));
            Rectangle glossRect = new(face.X + 2, face.Y + 2, Math.Max(1, face.Width - 4), glossH);
            Color glossTop = (active ? new Color(255, 236, 168) : Color.White) * ((hovered ? 0.24f : 0.17f) * Alpha);
            Color glossBot = Color.Transparent;
            UiDrawHelper.DrawVerticalGradient(sb, glossRect, glossTop, glossBot, 6);

            // 5. Crisp 2px top/left light bevel + 2px bottom/right dark bevel
            Color hiBevel = (active ? new Color(255, 226, 134) : hovered ? new Color(216, 222, 238) : new Color(172, 178, 194)) * (0.92f * Alpha);
            Color loBevel = (active ? new Color(28, 18, 6) : new Color(10, 12, 16)) * (0.92f * Alpha);
            sb.Draw(pixel, new Rectangle(face.X, face.Y, face.Width, 2), hiBevel);
            sb.Draw(pixel, new Rectangle(face.X, face.Y, 2, face.Height), hiBevel * 0.80f);
            sb.Draw(pixel, new Rectangle(face.X, face.Bottom - 2, face.Width, 2), loBevel);
            sb.Draw(pixel, new Rectangle(face.Right - 2, face.Y, 2, face.Height), loBevel * 0.85f);

            // 6. Subtle corner highlights (rivet gleam)
            Color gleam = (active ? new Color(255, 244, 196) : new Color(230, 236, 248)) * (0.55f * Alpha);
            sb.Draw(pixel, new Rectangle(face.X + 2, face.Y + 2, 2, 2), gleam);
            sb.Draw(pixel, new Rectangle(face.Right - 4, face.Y + 2, 2, 2), gleam * 0.7f);
        }

        private void DrawVaultSquareButton(SpriteBatch sb, Rectangle rect, VaultSquareIcon icon, bool hovered, bool selected)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            DrawRaised3DButtonChrome(sb, rect, hovered, selected);

            int cx = rect.Center.X;
            int cy = rect.Center.Y;

            switch (icon)
            {
                case VaultSquareIcon.Deposit:
                case VaultSquareIcon.Withdraw:
                {
                    int coinSize = Math.Min(24, Math.Max(18, rect.Height - 14));
                    int totalW = coinSize + 13;
                    int startX = cx - totalW / 2;
                    var coinRect = new Rectangle(startX, cy - coinSize / 2, coinSize, coinSize);
                    OrnateItemUi.Glyph(sb, "zen", coinRect, Color.White, Alpha);
                    // Crisp red up/down arrow badge with drop shadow drawn underneath (symmetric 12px tall)
                    Color arrowShadow = Color.Black * (0.65f * Alpha);
                    Color arrow = new Color(246, 72, 62) * Alpha;
                    int ax = coinRect.Right + 6;
                    bool up = icon == VaultSquareIcon.Deposit;
                    int headTop = up ? (cy - 6) : (cy + 1);
                    int stemTop = up ? (cy - 1) : (cy - 6);
                    // Shadow pass first so shadow never muddies the foreground red arrow
                    sb.Draw(pixel, new Rectangle(ax, stemTop + 1, 3, 7), arrowShadow);
                    for (int row = 0; row < 5; row++)
                    {
                        int half = up ? row : (4 - row);
                        sb.Draw(pixel, new Rectangle(ax - half + 1, headTop + row + 1, half * 2 + 1, 1), arrowShadow);
                    }
                    // Foreground arrow pass
                    sb.Draw(pixel, new Rectangle(ax - 1, stemTop, 3, 7), arrow);
                    for (int row = 0; row < 5; row++)
                    {
                        int half = up ? row : (4 - row);
                        sb.Draw(pixel, new Rectangle(ax - half, headTop + row, half * 2 + 1, 1), arrow);
                    }
                    break;
                }
                case VaultSquareIcon.Lock:
                {
                    Color gold = new Color(234, 192, 98) * Alpha;
                    Color dark = new Color(24, 20, 16) * Alpha;
                    // Shackle
                    UiDrawHelper.DrawBorder(sb, new Rectangle(cx - 5, cy - 11, 10, 9), gold, 2);
                    // Lock body
                    var body = new Rectangle(cx - 8, cy - 2, 16, 12);
                    sb.Draw(pixel, body, gold);
                    UiDrawHelper.DrawBorder(sb, body, new Color(110, 80, 30) * Alpha);
                    sb.Draw(pixel, new Rectangle(cx - 1, cy + 2, 2, 5), dark);
                    break;
                }
                case VaultSquareIcon.Expand:
                {
                    bool zh = Localization.Loc.IsChinese;
                    if (_font != null)
                    {
                        string label = !HasExpandedVault
                            ? (zh ? "+扩仓" : "+Ext")
                            : (_isExpandedSection ? (zh ? "主仓" : "Main") : (zh ? "扩仓" : "Ext"));
                        Color textCol = !HasExpandedVault
                            ? new Color(204, 208, 218)
                            : (_isExpandedSection ? new Color(156, 238, 255) : new Color(255, 228, 138));
                        float labelSize = OrnateDraw.FitSize(label, 15.5f, rect.Width - 6, 12f);
                        OrnateDraw.TextCentered(sb, label, rect, labelSize, textCol, Alpha, bold: true);
                    }
                    else
                    {
                        Color gold = new Color(220, 182, 96) * Alpha;
                        sb.Draw(pixel, new Rectangle(cx - 8, cy - 2, 16, 4), gold);
                        sb.Draw(pixel, new Rectangle(cx - 2, cy - 8, 4, 16), gold);
                    }
                    break;
                }
            }
        }

        private void DrawQuickTransferToggleButton(SpriteBatch sb, Rectangle rect, bool hovered, bool active)
        {
            if (rect.IsEmpty) return;
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            DrawRaised3DButtonChrome(sb, rect, hovered, active);

            if (_font == null) return;
            bool zh = Localization.Loc.IsChinese;
            string label = active ? (zh ? "快取:开" : "1-Tap") : (zh ? "快取:关" : "Drag");
            Color textColor = active ? new Color(255, 232, 136) : (hovered ? Color.White : new Color(224, 226, 232));
            float labelSize = OrnateDraw.FitSize(label, 15f, rect.Width - 8, 12f);
            OrnateDraw.TextCentered(sb, label, rect, labelSize, textColor, Alpha, bold: true);
        }

        private bool HasHoveredActionButton()
            => _depositHovered || _withdrawHovered || _lockHovered || _expandHovered || _quickTransferHovered;

        private void DrawActionButtonTooltip(SpriteBatch spriteBatch)
        {
            if (_font == null) return;
            bool zh = Localization.Loc.IsChinese;
            byte lockState = _characterState?.VaultProtectionState ?? 0;
            string text = _depositHovered
                ? (zh ? "存入金币" : "Deposit Zen")
                : _withdrawHovered
                    ? (zh ? "取出金币" : "Withdraw Zen")
                    : _lockHovered
                        ? (lockState == 1 ? (zh ? "解锁仓库" : "Unlock Vault") : (zh ? "设置/锁定仓库密码" : "Lock Vault"))
                        : _quickTransferHovered
                            ? (QuickTransferEnabled ? (zh ? "单点快取：开（点一下直接存入/取出）" : "Quick Transfer: ON") : (zh ? "单点快取：关（点击切换单点存取）" : "Quick Transfer: OFF"))
                            : _expandHovered
                                ? (_isExpandedSection ? (zh ? "切换回主仓库" : "Switch to Main Vault") : (zh ? "切换扩展仓库 (+)" : "Switch to Expanded Vault (+)"))
                                : null;
            if (string.IsNullOrEmpty(text)) return;

            var anchor = _depositHovered ? Translate(_depositButtonRect)
                : _withdrawHovered ? Translate(_withdrawButtonRect)
                : _lockHovered ? Translate(_lockButtonRect)
                : _quickTransferHovered ? Translate(_quickTransferButtonRect)
                : Translate(_expandButtonRect);
            var lines = new List<(string text, Color color)> { (text, OrnateStyle.Gold) };
            OrnateItemUi.Tooltip(spriteBatch, lines, OrnateStyle.Gold, ToScreen(anchor), MuGame.Instance.UiMouseState.Position);
        }

        private void BeginZenInput(VaultMoveMoneyRequest.VaultMoneyMoveDirection direction)
        {
            _zenMoveDirection = direction;
            if (!_isZenInputActive)
            {
                _zenInputText = string.Empty;
                _zenInputBlinkTimer = 0;
                _zenInputShowCursor = true;
            }

            _isZenInputActive = true;

            if (IsMobileTouch)
            {
                _mobileZenField ??= TextFieldControl.Create();
                _mobileZenField.NumericOnly = true;
                _mobileZenField.ShowQuickZenButtons = true;
                uint invZen = _characterState?.InventoryZen ?? 0;
                long vaultZen = Math.Max(0, _vaultZen);
                _mobileZenField.Label = direction == VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault
                    ? "存入金币到仓库"
                    : "从仓库取出金币";
                _mobileZenField.Placeholder = direction == VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault
                    ? $"输入金额（背包共有 {invZen:N0}）"
                    : $"输入金额（仓库共有 {vaultZen:N0}）";
                _mobileZenField.Value = string.Empty;
                _mobileZenPromptActive = true;
                _mobileZenField.OnFocus();
            }
        }

        private void CancelZenInput()
        {
            _isZenInputActive = false;
            _mobileZenPromptActive = false;
            _zenInputText = string.Empty;
            _zenInputBlinkTimer = 0;
            _zenInputShowCursor = false;
        }

        private void HandleZenInputKeyboard()
        {
            if (!_isZenInputActive || !Visible)
            {
                return;
            }

            if (_currentGameTime != null)
            {
                _zenInputBlinkTimer += _currentGameTime.ElapsedGameTime.TotalMilliseconds;
                if (_zenInputBlinkTimer >= CursorBlinkIntervalMs)
                {
                    _zenInputShowCursor = !_zenInputShowCursor;
                    _zenInputBlinkTimer = 0;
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
                        if (_zenInputText.Length > 0)
                        {
                            _zenInputText = _zenInputText[..^1];
                        }
                    }
                    else if (key == Keys.Enter)
                    {
                        Scene?.ConsumeKeyboardEnter();
                        CommitZenMove();
                        return;
                    }
                    else if (key == Keys.Escape)
                    {
                        Scene?.ConsumeKeyboardEscape();
                        CancelZenInput();
                        return;
                    }
                    else if (TryGetDigitKey(key, out char digit))
                    {
                        if (_zenInputText.Length < ZenInputMaxDigits)
                        {
                            _zenInputText += digit;
                        }
                    }
                }
            }
        }

        private int GetVisualRow(byte serverSlot)
        {
            int sectionRow = (serverSlot % 120) / Columns;
            return IsPaged ? sectionRow - _season6Page * VisibleRows : sectionRow;
        }

        private int GetServerSlotForVisualSlot(Point visualSlot)
        {
            int sectionOffset = _isExpandedSection ? 120 : 0;
            int sectionRow = IsPaged ? _season6Page * VisibleRows + visualSlot.Y : visualSlot.Y;
            return sectionOffset + sectionRow * Columns + visualSlot.X;
        }

        private int GetServerSlot(InventoryItem item, Point visualSlot)
        {
            return item != null && _serverSlots.TryGetValue(item, out byte serverSlot)
                ? serverSlot
                : GetServerSlotForVisualSlot(visualSlot);
        }

        private bool IsItemOnCurrentPage(InventoryItem item)
        {
            if (item == null || !_serverSlots.TryGetValue(item, out byte serverSlot))
                return true;

            bool itemInExpanded = serverSlot >= 120;
            if (itemInExpanded != _isExpandedSection)
                return false;

            if (!IsPaged)
                return true;

            int sectionRow = (serverSlot % 120) / Columns;
            int itemHeight = Math.Max(1, item.Definition?.Height ?? 1);
            int pageStart = _season6Page * VisibleRows;
            int pageEnd = pageStart + VisibleRows;
            return sectionRow < pageEnd && (sectionRow + itemHeight) > pageStart;
        }

        private void RebuildVisibleVaultGrid()
        {
            ClearGrid();
            foreach (var item in _items)
            {
                if (!_serverSlots.TryGetValue(item, out byte serverSlot))
                    continue;

                item.GridPosition = new Point(serverSlot % Columns, GetVisualRow(serverSlot));
                if (IsItemOnCurrentPage(item))
                    PlaceItemOnGrid(item, item.GridPosition);
            }
        }

        private void SetLogicalPage(int logicalPage)
        {
            if (!IsPaged)
                return;

            int nextLogical = Math.Clamp(logicalPage, 0, TotalLogicalPages - 1);
            bool nextExpanded = HasExpandedVault && nextLogical >= Season6PageCount;
            int nextSubPage = nextExpanded ? (nextLogical - Season6PageCount) : nextLogical;

            if (_isExpandedSection == nextExpanded && _season6Page == nextSubPage)
                return;

            _isExpandedSection = nextExpanded;
            _season6Page = nextSubPage;
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            _hoveredItem = null;
            _hoveredSlot = new Point(-1, -1);
            _pendingDropSlot = new Point(-1, -1);
            RebuildVisibleVaultGrid();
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

        private void CommitZenMove()
        {
            if (_networkManager == null || _characterState == null)
            {
                CancelZenInput();
                return;
            }

            uint amount = 0;
            if (!string.IsNullOrWhiteSpace(_zenInputText))
            {
                _ = uint.TryParse(_zenInputText, out amount);
            }

            if (amount == 0)
            {
                CancelZenInput();
                return;
            }

            uint inventoryZen = _characterState.InventoryZen;
            uint vaultZen = _vaultZen <= 0 ? 0 : (uint)Math.Min(_vaultZen, uint.MaxValue);

            if (_zenMoveDirection == VaultMoveMoneyRequest.VaultMoneyMoveDirection.InventoryToVault)
            {
                if (amount > inventoryZen)
                {
                    CancelZenInput();
                    RequestDialog.ShowInfo("背包金币不足。");
                    return;
                }
            }
            else
            {
                if (amount > vaultZen)
                {
                    CancelZenInput();
                    RequestDialog.ShowInfo("仓库金币不足。");
                    return;
                }

                if (inventoryZen >= MaxZen || (ulong)inventoryZen + amount > MaxZen)
                {
                    CancelZenInput();
                    RequestDialog.ShowInfo("背包金币已达上限。");
                    return;
                }
            }

            var svc = _networkManager.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendVaultMoveMoneyAsync(_zenMoveDirection, amount);
            }

            CancelZenInput();
        }

        private void WarmupTexturesSync()
        {
            if (GraphicsManager.Instance?.Sprite == null)
                return;

            foreach (var item in _items)
            {
                int w = item.Definition.Width * VAULT_SQUARE_WIDTH;
                int h = item.Definition.Height * VAULT_SQUARE_HEIGHT;
                _ = ResolveItemTexture(item, w, h, animated: false);
            }
        }

        private void PlaceItemOnGrid(InventoryItem item, Point slot)
        {
            item.GridPosition = slot;
            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    int gx = slot.X + x;
                    int gy = slot.Y + y;
                    if (gx >= 0 && gx < Columns && gy >= 0 && gy < Rows)
                    {
                        _itemGrid[gx, gy] = item;
                    }
                }
            }
        }

        private void RemoveItemFromGrid(InventoryItem item)
        {
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Columns; x++)
                {
                    if (_itemGrid[x, y] == item)
                    {
                        _itemGrid[x, y] = null;
                    }
                }
            }
        }

        private void ClearGrid() => Array.Clear(_itemGrid, 0, _itemGrid.Length);

        private Color? GetSlotHighlightColor(Point slot, InventoryItem draggedItem)
        {
            if (draggedItem == null || _hoveredSlot.X == -1 || _hoveredSlot.Y == -1)
            {
                return null;
            }

            if (!IsSlotInDropArea(slot, _hoveredSlot, draggedItem))
            {
                return null;
            }

            return CanPlaceAt(_hoveredSlot, draggedItem)
                ? Color.GreenYellow * 0.5f
                : Color.Red * 0.6f;
        }

        private static bool IsSlotInDropArea(Point slot, Point dropPosition, InventoryItem item)
        {
            return slot.X >= dropPosition.X &&
                   slot.X < dropPosition.X + item.Definition.Width &&
                   slot.Y >= dropPosition.Y &&
                   slot.Y < dropPosition.Y + item.Definition.Height;
        }

        private Texture2D ResolveItemTexture(InventoryItem item, int width, int height, bool animated, bool allowGenerate = true)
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
            if (!allowGenerate)
            {
                var rendererCached = BmdPreviewRenderer.TryGetCachedPreview(item, width, height);
                if (rendererCached != null)
                    return rendererCached;
                return null;
            }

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
                        return animatedTexture;
                    }
                }
                catch { return null; }
            }

            var cacheKey = (item, width, height, false);
            if (_bmdPreviewCache.TryGetValue(cacheKey, out var cachedPreview) && cachedPreview != null)
                return cachedPreview;

            // Use cached static preview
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

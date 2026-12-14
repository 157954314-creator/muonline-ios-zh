using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Client.Main;
using Client.Main.Content;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Helpers;
using Client.Main.Networking;
using Client.Main.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using MUnique.OpenMU.Network.Packets;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Network.Packets.ServerToClient;

namespace Client.Main.Controls.UI.Game
{
    public class ChaosMixControl : UIControl
    {
        // ═══════════════════════════════════════════════════════════════
        // WINDOW DIMENSIONS
        // ═══════════════════════════════════════════════════════════════
        public const int Columns = 8;
        public const int Rows = 6;
        private const int SLOT_WIDTH = 38;
        private const int SLOT_HEIGHT = 38;

        private const int HEADER_HEIGHT = 64;
        private const int STATUS_PANEL_HEIGHT = 86;
        private const int GRID_PADDING = 10;
        private const int INFO_PANEL_HEIGHT = 152;
        private const int BUTTON_AREA_HEIGHT = 50;
        private const int WINDOW_MARGIN = 14;
        private const int SECTION_SPACING = 8;

        private static readonly int GRID_WIDTH = Columns * SLOT_WIDTH;
        private static readonly int GRID_HEIGHT = Rows * SLOT_HEIGHT;
        private static readonly int WINDOW_WIDTH = GRID_WIDTH + GRID_PADDING * 2 + WINDOW_MARGIN * 2;

        // ═══════════════════════════════════════════════════════════════
        // MODERN DARK THEME (muonline-ui-design skill)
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

        private static ChaosMixControl _instance;

        private readonly NetworkManager _networkManager;
        private readonly ILogger<ChaosMixControl> _logger;
        private CharacterState _characterState;

        private readonly List<InventoryItem> _items = new();
        private InventoryItem[,] _itemGrid = new InventoryItem[Columns, Rows];

        private readonly Dictionary<string, Texture2D> _itemTextureCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(InventoryItem item, int width, int height, bool animated), Texture2D> _bmdPreviewCache = new();

        private RenderTarget2D _staticSurface;
        private bool _staticSurfaceDirty = true;

        private SpriteFont _font;

        private Rectangle _headerRect;
        private Rectangle _statusRect;
        private Rectangle _gridFrameRect;
        private Rectangle _gridRect;
        private Rectangle _infoRect;
        private Rectangle _mixButtonRect;
        private Rectangle _closeButtonRect;
        private Rectangle _switchModeButtonRect;
        private Rectangle _quickTransferButtonRect;

        private bool _closeHovered;
        private bool _mixHovered;
        private bool _switchModeHovered;
        private bool _quickTransferHovered;

        private MixInventoryType _selectedMode = MixInventoryType.GoblinNormal;
        private bool _showModeSelectOverlay;
        private Rectangle _modeModalRect;
        private Rectangle _modeNormalBtnRect;
        private Rectangle _modeChaosBtnRect;
        private Rectangle _mode380BtnRect;
        private Rectangle _modeCloseBtnRect;
        private int _modeHoveredIndex = -1; // 0=normal, 1=chaos, 2=380, 3=close

        private readonly record struct ColoredInfoLine(string Text, Color Color, bool Centered = false);
        private readonly List<ColoredInfoLine> _styledInfoLines = new();

        private bool _isDraggingWindow;
        private bool _userDraggedWindow;
        private Point _windowDragOffset;
        private DateTime _lastClickTime = DateTime.MinValue;
        private Rectangle _lastSyncedInvBounds;

        private InventoryItem _hoveredItem;
        private Point _hoveredSlot = new(-1, -1);
        private Point _pendingDropSlot = new(-1, -1);

        private InventoryItem _draggedItem;
        private Point _draggedOriginalSlot = new(-1, -1);
        private Point _dragStartScreenPos;
        private bool _dragMoved;

        private ChaosMixEvaluation _evaluation;
        private readonly List<string> _infoLines = new();
        private string _warningLine = "合成失败可能导致物品消失。";

        private static readonly Dictionary<int, string> s_mixTypeNames = new();

        private bool _closeRequestSent;
        private bool _mixInProgress;
        private DateTime _mixStartedUtc = DateTime.MinValue;

        private GameTime _currentGameTime;

        private ChaosMixControl(NetworkManager networkManager = null, ILoggerFactory loggerFactory = null)
        {
            _networkManager = networkManager ?? MuGame.Network;
            var factory = loggerFactory ?? MuGame.AppLoggerFactory;
            _logger = factory?.CreateLogger<ChaosMixControl>();

            BuildLayoutMetrics();

            AutoViewSize = false;
            ControlSize = new Point(WINDOW_WIDTH, _mixButtonRect.Bottom + WINDOW_MARGIN);
            ViewSize = ControlSize;
            BuildLayoutMetrics();
            Scale = 1f;
            Interactive = true;
            Visible = false;
            Align = ControlAlign.VerticalCenter | ControlAlign.Left;

            EnsureCharacterState();
        }


        public override bool NonDisposable => true;
        public static ChaosMixControl Instance => _instance ??= new ChaosMixControl();

        public static bool IsOpen => _instance?.Visible == true;
        public bool IsModeSelectOpen => _showModeSelectOverlay;
        public InventoryItem GetDraggedItem() => _draggedItem;

        private DateTime _lastChaosItemClickTime = DateTime.MinValue;
        private Point _lastChaosItemClickSlot = new(-1, -1);

        public override async Task Load()
        {
            await base.Load();
            _font = GraphicsManager.Instance.Font;
            await S6ClassicFrame.EnsureLoadedAsync();
            InvalidateStaticSurface();
        }

        public void Show()
        {
            _userDraggedWindow = false;
            _lastSyncedInvBounds = Rectangle.Empty;
            DockNextToInventory();

            Visible = true;
            BringToFront();
            Scene.FocusControl = this;

            _closeRequestSent = false;
            _mixInProgress = false;
            _selectedMode = MixInventoryType.GoblinNormal;
            _showModeSelectOverlay = true;
            _modeHoveredIndex = -1;
            EnsureCharacterState();
            RefreshChaosMachineContent();

            InvalidateStaticSurface();
        }

        public bool CloseWindow(bool alsoCloseInventory = true)
        {
            if (!CanCloseWindow(out string blockReason))
            {
                if (!string.IsNullOrWhiteSpace(blockReason))
                {
                    RequestDialog.ShowInfo(blockReason);
                }
                return false;
            }

            Hide();
            SendCraftingDialogCloseRequest();

            if (alsoCloseInventory && InventoryControl.Instance?.Visible == true)
            {
                InventoryControl.Instance.Hide();
            }

            return true;
        }

        public void Hide()
        {
            if (_draggedItem != null && _draggedOriginalSlot.X >= 0)
            {
                PlaceItemOnGrid(_draggedItem, _draggedOriginalSlot);
                _draggedItem = null;
                _draggedOriginalSlot = new Point(-1, -1);
            }

            Visible = false;
            if (Scene?.FocusControl == this)
            {
                Scene.FocusControl = null;
            }
        }

        public override void Update(GameTime gameTime)
        {
            _currentGameTime = gameTime;

            if (!Visible)
            {
                return;
            }

            base.Update(gameTime);

            SyncDockedAlignmentWithInventory();

            if (MuGame.Instance.Keyboard.IsKeyDown(Keys.Escape) &&
                MuGame.Instance.PrevKeyboard.IsKeyUp(Keys.Escape))
            {
                CloseWindow();
                return;
            }

            if (_mixInProgress && _mixStartedUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _mixStartedUtc).TotalSeconds > 10.0)
            {
                _mixInProgress = false;
                _mixStartedUtc = DateTime.MinValue;
                _warningLine = "合成请求超时，请重试。";
            }

            Point screenMousePos = MuGame.Instance.UiMouseState.Position;
            if (_draggedItem == null && InventoryControl.Instance?.IsPointOverMobileTooltipCard(screenMousePos) == true)
            {
                return;
            }
            Point mousePos = ToLayout(screenMousePos);
            UpdateHoverStates(mousePos);

            bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftPressed &&
                                   MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftPressed &&
                                    MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;
            bool rightJustPressed = MuGame.Instance.UiMouseState.RightButton == ButtonState.Pressed &&
                                    MuGame.Instance.PrevUiMouseState.RightButton == ButtonState.Released;

            if (_draggedItem != null && leftPressed && !_dragMoved)
            {
                if (Math.Abs(screenMousePos.X - _dragStartScreenPos.X) >= 10 ||
                    Math.Abs(screenMousePos.Y - _dragStartScreenPos.Y) >= 10)
                {
                    _dragMoved = true;
                }
            }

            if (_showModeSelectOverlay)
            {
                HandleWindowDrag(screenMousePos);
                if (leftJustPressed)
                {
                    if (_closeHovered)
                    {
                        CloseWindow();
                        return;
                    }
                    HandleModeOverlayClick();
                }
                if (IsMouseOver)
                {
                    Scene?.SetMouseInputConsumed();
                }
                return;
            }

            HandleWindowDrag(screenMousePos);

            if (leftJustPressed && HandleChromeClick())
            {
                return;
            }

            HandleMouseInput(mousePos, leftJustPressed, leftJustReleased, rightJustPressed);
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
            {
                return;
            }

            var sb = GraphicsManager.Instance.Sprite;
            using (UiScaler.PushLocalScale(DisplayRectangle.Location.ToVector2(), Scale))
            using (var scope = new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, GraphicsManager.GetQualityLinearSamplerState(), transform: UiScaler.SpriteTransform))
            {
                DrawOrnateFrame(sb);
                DrawDynamicContent(sb);
            }
        }

        public void DrawPickedPreview(SpriteBatch spriteBatch, GameTime gameTime)
        {
            if (!Visible || _draggedItem == null || spriteBatch == null)
            {
                return;
            }

            int w = _draggedItem.Definition.Width * SLOT_WIDTH;
            int h = _draggedItem.Definition.Height * SLOT_HEIGHT;

            Texture2D texture = ResolveItemTexture(_draggedItem, w, h, animated: false, allowGenerate: false)
                                ?? ResolveItemTexture(_draggedItem, w, h, animated: false, allowGenerate: true);

            Point mouse = MuGame.Instance.UiMouseState.Position;
            var rect = new Rectangle(mouse.X - w / 2, mouse.Y - h / 2, w, h);

            if (texture != null)
            {
                spriteBatch.Draw(texture, rect, Color.White * 0.9f);
            }
        }

        public override void Dispose()
        {
            base.Dispose();
            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = null;
        }

        // ═══════════════════════════════════════════════════════════════
        // Layout
        // ═══════════════════════════════════════════════════════════════

        private void BuildLayoutMetrics()
        {
            _headerRect = new Rectangle(0, 0, WINDOW_WIDTH, HEADER_HEIGHT);

            int frameX = WINDOW_MARGIN;
            int frameW = WINDOW_WIDTH - WINDOW_MARGIN * 2;

            _statusRect = new Rectangle(frameX, HEADER_HEIGHT + 2, frameW, STATUS_PANEL_HEIGHT);

            int frameY = _statusRect.Bottom + SECTION_SPACING;
            int frameH = GRID_PADDING * 2 + GRID_HEIGHT;
            _gridFrameRect = new Rectangle(frameX, frameY, frameW, frameH);

            _gridRect = new Rectangle(
                frameX + GRID_PADDING,
                frameY + GRID_PADDING,
                GRID_WIDTH,
                GRID_HEIGHT);

            _infoRect = new Rectangle(frameX, _gridFrameRect.Bottom + SECTION_SPACING, frameW, INFO_PANEL_HEIGHT);
            _mixButtonRect = new Rectangle((WINDOW_WIDTH - 188) / 2, _infoRect.Bottom + SECTION_SPACING + 2, 188, 40);
            _closeButtonRect = S6ClassicFrame.GetBuiltInCloseRect(new Rectangle(0, 0, WINDOW_WIDTH, Math.Max(300, ControlSize.Y)));
            _switchModeButtonRect = new Rectangle(frameX + frameW - 62, HEADER_HEIGHT + 8, 56, 26);
            _quickTransferButtonRect = new Rectangle(frameX + frameW - 136, HEADER_HEIGHT + 8, 70, 26);

            // Authentic S6 Chaos Goblin mode selection layout ("选择合成方式") directly inside the stone frame
            int modalW = frameW;
            int modalH = Math.Max(520, ControlSize.Y - HEADER_HEIGHT - 18);
            int modalX = frameX;
            int modalY = HEADER_HEIGHT + 2;
            _modeModalRect = new Rectangle(modalX, modalY, modalW, modalH);

            int btnW = Math.Min(236, modalW - 56);
            int btnH = 40;
            int btnX = modalX + (modalW - btnW) / 2;
            _modeNormalBtnRect = new Rectangle(btnX, modalY + 114, btnW, btnH);
            _modeChaosBtnRect = new Rectangle(btnX, modalY + 252, btnW, btnH);
            _mode380BtnRect = new Rectangle(btnX, modalY + 372, btnW, btnH);
            _modeCloseBtnRect = new Rectangle(modalX + (modalW - 116) / 2, modalY + 458, 116, 38);
        }

        private void DockNextToInventory()
        {
            Point screen = Parent?.DisplaySize ?? UiScaler.VirtualSize;
            int rightMargin = Math.Max(10, UiScaler.SafeInsetRight + 6);
            const int bottomHudReserve = 56;
            const int gap = 4;

            var inv = InventoryControl.Instance;
            if (inv != null && inv.Parent != null)
            {
                int invW = inv.ViewSize.X > 0 ? (int)MathF.Round(inv.ViewSize.X * inv.Scale) : inv.DisplaySize.X;
                int invH = inv.ViewSize.Y > 0 ? (int)MathF.Round(inv.ViewSize.Y * inv.Scale) : inv.DisplaySize.Y;

                int invX = inv.Visible
                    ? inv.X
                    : Math.Max(8, screen.X - invW - rightMargin);
                int invY = inv.Visible
                    ? inv.Y
                    : Math.Clamp((Math.Max(invH, screen.Y - bottomHudReserve) - invH) / 2, 10, Math.Max(10, screen.Y - invH - bottomHudReserve));

                // Match InventoryControl's exact visual height and Y so top & bottom ornate borders align pixel-for-pixel.
                if (invH > 0 && ControlSize.Y > 0)
                {
                    Scale = Math.Clamp((float)invH / ControlSize.Y, 0.72f, 1.35f);
                }

                int winW = (int)MathF.Round(ControlSize.X * Scale);
                X = Math.Clamp(invX - winW - gap, 4, Math.Max(4, screen.X - winW - 4));
                Y = invY;
                Align = ControlAlign.None;
                _lastSyncedInvBounds = new Rectangle(invX, invY, invW, invH);
                return;
            }

            InventoryControl.DockLeftOfInventory(this, gap);
        }

        private void SyncDockedAlignmentWithInventory()
        {
            if (_userDraggedWindow || _isDraggingWindow)
                return;

            var inv = InventoryControl.Instance;
            if (inv == null || !inv.Visible || inv.Parent == null)
                return;

            int invW = inv.ViewSize.X > 0 ? (int)MathF.Round(inv.ViewSize.X * inv.Scale) : inv.DisplaySize.X;
            int invH = inv.ViewSize.Y > 0 ? (int)MathF.Round(inv.ViewSize.Y * inv.Scale) : inv.DisplaySize.Y;
            Rectangle curInvBounds = new(inv.X, inv.Y, invW, invH);
            if (curInvBounds != _lastSyncedInvBounds)
            {
                DockNextToInventory();
            }
        }

        private void ForceAlignNow()
        {
            if (Parent == null || Align == ControlAlign.None)
                return;

            DockNextToInventory();
        }

        // ═══════════════════════════════════════════════════════════════
        // Static surface rendering
        // ═══════════════════════════════════════════════════════════════

        private void EnsureStaticSurface()
        {
            if (!_staticSurfaceDirty && _staticSurface != null && !_staticSurface.IsDisposed)
            {
                return;
            }

            var gd = GraphicsManager.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            Client.Main.Graphics.UiRenderTargetPool.Return(_staticSurface);
            _staticSurface = Client.Main.Graphics.UiRenderTargetPool.Rent(gd, ControlSize.X, ControlSize.Y);

            var prevTargets = gd.GetRenderTargets();
            gd.SetRenderTarget(_staticSurface);
            gd.Clear(Color.Transparent);

            var sb = GraphicsManager.Instance.Sprite;
            using (new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp))
            {
                DrawStaticElements(sb);
            }

            gd.SetRenderTargets(prevTargets);
            _staticSurfaceDirty = false;
        }

        private void InvalidateStaticSurface() => _staticSurfaceDirty = true;

        private void DrawStaticElements(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
            {
                return;
            }

            DrawWindowBackground(sb, new Rectangle(0, 0, ControlSize.X, ControlSize.Y));
            DrawHeader(sb);
            DrawPanel(sb, _statusRect, Theme.BgMid);
            DrawGridSection(sb);
            DrawInfoPanel(sb);
        }

        private void DrawWindowBackground(SpriteBatch sb, Rectangle rect)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            sb.Draw(pixel, rect, Theme.BorderOuter);

            var inner = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);
            UiDrawHelper.DrawVerticalGradient(sb, inner, Theme.BgDark, Theme.BgDarkest);

            sb.Draw(pixel, new Rectangle(inner.X, inner.Y, inner.Width, 1), Theme.BorderInner * 0.5f);
            UiDrawHelper.DrawCornerAccents(sb, rect, Theme.Accent * 0.35f);
        }

        private void DrawPanel(SpriteBatch sb, Rectangle rect, Color bg, bool withGlow = false)
        {
            UiDrawHelper.DrawPanel(sb, rect, bg,
                Theme.BorderInner,
                Theme.BorderOuter,
                Theme.BorderHighlight * 0.3f,
                withGlow,
                withGlow ? Theme.Accent * 0.15f : null);
        }

        private void DrawSectionHeader(SpriteBatch sb, string title, int x, int y, int width)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _font == null) return;

            float scale = 0.32f;
            Vector2 size = _font.MeasureString(title) * scale;
            int textX = x + (width - (int)size.X) / 2;

            var left = new Rectangle(x + 8, y + 10, textX - x - 12, 1);
            var right = new Rectangle(textX + (int)size.X + 4, y + 10, (x + width - 8) - (textX + (int)size.X + 4), 1);

            if (left.Width > 0) UiDrawHelper.DrawHorizontalGradient(sb, left, Theme.Accent * 0.1f, Theme.Accent * 0.6f);
            if (right.Width > 0) UiDrawHelper.DrawHorizontalGradient(sb, right, Theme.Accent * 0.6f, Theme.Accent * 0.1f);

            sb.DrawString(_font, title, new Vector2(textX + 1, y + 2 + 1), Color.Black * 0.65f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(_font, title, new Vector2(textX, y + 2), Theme.TextGold, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawHeader(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var headerBg = new Rectangle(8, 6, ControlSize.X - 16, HEADER_HEIGHT - 10);
            DrawPanel(sb, headerBg, Theme.BgMid);

            sb.Draw(pixel, new Rectangle(20, 10, ControlSize.X - 40, 2), Theme.Accent * 0.85f);
            sb.Draw(pixel, new Rectangle(30, 12, ControlSize.X - 60, 1), Theme.Accent * 0.25f);

            if (_font != null)
            {
                string title = _selectedMode switch
                {
                    MixInventoryType.GoblinChaosItem => Localization.Loc.IsChinese ? "玛雅物品合成" : "CHAOS WEAPON MIX",
                    MixInventoryType.GoblinAdd380 => Localization.Loc.IsChinese ? "物品属性增加合成" : "380 ITEM OPTION MIX",
                    _ => Localization.Loc.IsChinese ? "一般合成" : "GENERAL MIX"
                };
                float scale = 0.46f;
                Vector2 size = _font.MeasureString(title) * scale;
                Vector2 pos = new((ControlSize.X - size.X) / 2, 13);

                sb.Draw(pixel, new Rectangle((int)pos.X - 16, (int)pos.Y - 2, (int)size.X + 32, (int)size.Y + 4), Theme.AccentGlow * 0.24f);

                sb.DrawString(_font, title, pos + new Vector2(2, 2), Color.Black * 0.55f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                sb.DrawString(_font, title, pos, Theme.TextWhite, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

                string taxText = Localization.Loc.IsChinese ? "税率: 0% (时时变动)" : "Tax Rate: 0%";
                float taxScale = 0.28f;
                Vector2 taxSize = _font.MeasureString(taxText) * taxScale;
                Vector2 taxPos = new((ControlSize.X - taxSize.X) / 2, 36);
                sb.DrawString(_font, taxText, taxPos + Vector2.One, Color.Black * 0.55f, 0f, Vector2.Zero, taxScale, SpriteEffects.None, 0f);
                sb.DrawString(_font, taxText, taxPos, Theme.TextGold, 0f, Vector2.Zero, taxScale, SpriteEffects.None, 0f);
            }

            int sepY = HEADER_HEIGHT - 2;
            UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(20, sepY, (ControlSize.X - 40) / 2, 1), Color.Transparent, Theme.BorderInner);
            UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(ControlSize.X / 2, sepY, (ControlSize.X - 40) / 2, 1), Theme.BorderInner, Color.Transparent);
        }

        private void DrawInfoPanel(SpriteBatch sb)
        {
            DrawPanel(sb, _infoRect, Theme.BgMid);
        }

        private void DrawGridSection(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            DrawPanel(sb, _gridFrameRect, Theme.BgMid);

            sb.Draw(pixel, _gridRect, Theme.SlotBg);

            Color gridLine = new(40, 48, 60, 100);
            Color gridLineMajor = new(55, 65, 80, 120);

            for (int x = 1; x < Columns; x++)
            {
                int lineX = _gridRect.X + x * SLOT_WIDTH;
                bool major = x == Columns / 2;
                sb.Draw(pixel, new Rectangle(lineX, _gridRect.Y, 1, _gridRect.Height), major ? gridLineMajor : gridLine);
            }

            for (int y = 1; y < Rows; y++)
            {
                int lineY = _gridRect.Y + y * SLOT_HEIGHT;
                bool major = y == Rows / 2;
                sb.Draw(pixel, new Rectangle(_gridRect.X, lineY, _gridRect.Width, 1), major ? gridLineMajor : gridLine);
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // Dynamic rendering
        // ═══════════════════════════════════════════════════════════════

        private string GetModeTitle()
        {
            if (_showModeSelectOverlay)
                return Localization.Loc.IsChinese ? "选择合成方式" : "SELECT MIX MODE";

            return _selectedMode switch
            {
                MixInventoryType.GoblinChaosItem => Localization.Loc.IsChinese ? "玛雅物品合成" : "CHAOS WEAPON MIX",
                MixInventoryType.GoblinAdd380 => Localization.Loc.IsChinese ? "物品属性增加合成" : "380 ITEM OPTION MIX",
                _ => Localization.Loc.IsChinese ? "一般合成" : "GENERAL MIX"
            };
        }

        private void DrawOrnateFrame(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance?.Pixel;
            Rectangle frame = LayoutRectangle;
            Rectangle grid = Translate(_gridRect);
            Rectangle gridFrame = Translate(_gridFrameRect);

            if (_showModeSelectOverlay)
            {
                // Authentic S6 "选择合成方式" window: orange-gold title directly in the ornate top bar,
                // clean full-height stone texture interior with no nested dark box.
                S6ClassicFrame.DrawWindowFrame(
                    sb, frame, GetModeTitle(), Alpha,
                    subtitle: null,
                    titleColor: new Color(255, 168, 62),
                    titleFontSize: 16f);
                return;
            }

            string taxText = Localization.Loc.IsChinese ? "税率: 0% (时时变动)" : "Tax Rate: 0%";
            S6ClassicFrame.DrawWindowFrame(
                sb, frame, GetModeTitle(), Alpha,
                subtitle: taxText,
                titleColor: new Color(255, 186, 86),
                titleFontSize: 15.5f);

            S6ClassicFrame.DrawTableBox(sb, Translate(_statusRect), Alpha, 0.55f);

            if (pixel != null)
            {
                sb.Draw(pixel, gridFrame, new Color(8, 10, 14) * (0.78f * Alpha));
                UiDrawHelper.DrawBorder(sb, gridFrame, new Color(138, 134, 126) * (0.85f * Alpha), 1);
            }

            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    var cell = new Rectangle(
                        grid.X + c * SLOT_WIDTH,
                        grid.Y + r * SLOT_HEIGHT,
                        SLOT_WIDTH,
                        SLOT_HEIGHT);
                    S6ClassicFrame.DrawItemBoxCell(sb, cell, Alpha);
                }
            }

            S6ClassicFrame.DrawTableBox(sb, Translate(_infoRect), Alpha, 0.55f);
        }

        private void DrawDynamicContent(SpriteBatch sb)
        {
            if (_showModeSelectOverlay)
            {
                DrawModeSelectionOverlay(sb);
                DrawCloseButton(sb);
                return;
            }

            DrawStatusText(sb);
            DrawInfoText(sb);
            DrawMixButton(sb);
            DrawQuickTransferButton(sb);
            DrawSwitchModeButton(sb);
            DrawCloseButton(sb);
            DrawGridOverlays(sb);
            DrawChaosItems(sb);
        }

        private void DrawCloseButton(SpriteBatch sb)
        {
            S6ClassicFrame.DrawBuiltInCloseHover(sb, LayoutRectangle, _closeHovered, Alpha);
        }

        private void DrawSwitchModeButton(SpriteBatch sb)
        {
            var rect = Translate(_switchModeButtonRect);
            string label = Localization.Loc.IsChinese ? "模式" : "Mode";
            S6ClassicFrame.DrawThreeFramePillButton(
                sb, rect, label, _switchModeHovered, pressed: false,
                fontSize: 12f, alpha: Alpha, useSmall: true);
        }

        private void DrawQuickTransferButton(SpriteBatch sb)
        {
            var rect = Translate(_quickTransferButtonRect);
            bool active = VaultControl.QuickTransferEnabled;
            string label = Localization.Loc.IsChinese
                ? (active ? "快取:开" : "快取:关")
                : (active ? "1-Tap" : "Drag");
            S6ClassicFrame.DrawThreeFramePillButton(
                sb, rect, label, _quickTransferHovered, pressed: false,
                selected: active, fontSize: 11.5f, alpha: Alpha, useSmall: true);
        }

        private void DrawStatusText(SpriteBatch sb)
        {
            Rectangle status = Translate(_statusRect);
            int x = status.X + 10;
            int y = status.Y + 8;
            int step = 24;

            bool hasRecipe = _evaluation?.CurrentRecipe != null;
            string statusLine = hasRecipe
                ? $"配方：{FormatMixType(_evaluation.CurrentRecipe.MixId)}"
                : "合成材料不足";
            Color statusColor = hasRecipe ? Theme.Success : Theme.Danger;

            int rate = _evaluation?.SuccessRate ?? 0;
            uint zen = _evaluation?.RequiredZen ?? 0;
            string rateLine = $"合成时成功率: {rate}%";
            string zenLine = $"必要的金: {FormatZen(zen)}({FormatZen(zen)})";

            int maxRow1W = Math.Max(80, Translate(_quickTransferButtonRect).X - x - 6);
            float row1Size = OrnateDraw.FitSize(statusLine, 13f, maxRow1W, 10.5f);
            OrnateDraw.Text(sb, statusLine, new Vector2(x, y), row1Size, statusColor, Alpha, bold: true);

            y += step;
            OrnateDraw.Text(sb, rateLine, new Vector2(x, y), 13f, Theme.TextWhite, Alpha);

            y += step;
            float zenSize = OrnateDraw.FitSize(zenLine, 13f, status.Width - 20, 10.5f);
            OrnateDraw.Text(sb, zenLine, new Vector2(x, y), zenSize, Theme.TextWhite, Alpha);
        }

        private void DrawInfoText(SpriteBatch sb)
        {
            Rectangle info = Translate(_infoRect);
            int x = info.X + 10;
            int y = info.Y + 8;
            int maxW = info.Width - 20;
            int lineHeight = 20;

            foreach (var line in _styledInfoLines)
            {
                if (string.IsNullOrEmpty(line.Text))
                {
                    y += lineHeight / 2;
                    continue;
                }

                float sz = OrnateDraw.FitSize(line.Text, 12.5f, maxW, 10f);
                if (line.Centered)
                {
                    OrnateDraw.TextCentered(sb, line.Text, new Rectangle(x, y, maxW, lineHeight), sz, line.Color, Alpha);
                }
                else
                {
                    OrnateDraw.Text(sb, line.Text, new Vector2(x, y), sz, line.Color, Alpha);
                }

                y += lineHeight;
                if (y > info.Bottom - 30) break;
            }

            string warn = _warningLine ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(warn))
            {
                float warnSz = OrnateDraw.FitSize(warn, 12.5f, maxW, 10f);
                OrnateDraw.TextCentered(sb, warn, new Rectangle(x, info.Bottom - 26, maxW, 22), warnSz, Theme.Danger, Alpha, bold: true);
            }
        }

        private void DrawModeSelectionOverlay(SpriteBatch sb)
        {
            var modal = Translate(_modeModalRect);
            bool mouseDown = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            int textW = modal.Width - 16;

            void DrawCenteredLine(string text, int yPos, Color color)
            {
                float sz = OrnateDraw.FitSize(text, 13.5f, textW, 11f);
                OrnateDraw.TextCentered(sb, text, new Rectangle(modal.X + 8, yPos, textW, 24), sz, color, Alpha);
            }

            Color descCol = new Color(244, 242, 236);

            // Section 1: 一般合成
            DrawCenteredLine("翅膀，果实，恶魔广场入场券", modal.Y + 20, descCol);
            DrawCenteredLine("彩云兽，+10 ~ +15装备，透明披风", modal.Y + 46, descCol);
            DrawCenteredLine("炎狼兽之角，血的卷纸，神鹰之羽", modal.Y + 72, descCol);
            S6ClassicFrame.DrawBigPillButton(
                sb, Translate(_modeNormalBtnRect), "一般合成",
                hovered: _modeHoveredIndex == 0, pressed: _modeHoveredIndex == 0 && mouseDown,
                fontSize: 14.5f, alpha: Alpha);

            // Section 2: 玛雅物品合成
            DrawCenteredLine("玛雅龙斧，玛雅雷杖", modal.Y + 186, descCol);
            DrawCenteredLine("玛雅神弓", modal.Y + 212, descCol);
            S6ClassicFrame.DrawBigPillButton(
                sb, Translate(_modeChaosBtnRect), "玛雅物品合成",
                hovered: _modeHoveredIndex == 1, pressed: _modeHoveredIndex == 1 && mouseDown,
                fontSize: 14.5f, alpha: Alpha);

            // Section 3: 380 物品属性增加合成
            DrawCenteredLine("380 物品属性增加", modal.Y + 334, descCol);
            S6ClassicFrame.DrawBigPillButton(
                sb, Translate(_mode380BtnRect), "物品属性增加合成",
                hovered: _modeHoveredIndex == 2, pressed: _modeHoveredIndex == 2 && mouseDown,
                fontSize: 14.5f, alpha: Alpha);

            // Bottom close button (authentic S6 small stone pill)
            S6ClassicFrame.DrawThreeFramePillButton(
                sb, Translate(_modeCloseBtnRect), "关闭",
                hovered: _modeHoveredIndex == 3, pressed: _modeHoveredIndex == 3 && mouseDown,
                fontSize: 14.5f, alpha: Alpha, useSmall: true);
        }

        private void DrawMixButton(SpriteBatch sb)
        {
            var rect = Translate(_mixButtonRect);
            string text = _mixInProgress ? "合成中..." : "开始合成";
            bool mouseDown = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            S6ClassicFrame.DrawBigPillButton(
                sb, rect, text,
                hovered: _mixHovered, pressed: _mixHovered && mouseDown,
                disabled: _mixInProgress, fontSize: 15f, alpha: Alpha);
        }

        private void DrawGridOverlays(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null) return;

            var activeDragged = _draggedItem ?? InventoryControl.Instance?.GetDraggedItem();

            if (activeDragged != null && _pendingDropSlot.X >= 0)
            {
                for (int y = 0; y < Rows; y++)
                {
                    for (int x = 0; x < Columns; x++)
                    {
                        var highlight = GetSlotHighlightColor(new Point(x, y), activeDragged);
                        if (!highlight.HasValue)
                        {
                            continue;
                        }

                        var rect = new Rectangle(
                            DisplayRectangle.X + _gridRect.X + x * SLOT_WIDTH,
                            DisplayRectangle.Y + _gridRect.Y + y * SLOT_HEIGHT,
                            SLOT_WIDTH, SLOT_HEIGHT);
                        sb.Draw(pixel, rect, highlight.Value);
                    }
                }
            }

            if (activeDragged == null)
            {
                ItemGridRenderHelper.DrawGridOverlays(sb, pixel, DisplayRectangle, _gridRect, _hoveredItem, _hoveredSlot,
                    SLOT_WIDTH, SLOT_HEIGHT, Theme.SlotHover, Theme.Secondary, Alpha);
            }
        }

        private void DrawChaosItems(SpriteBatch sb)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            var font = _font ?? GraphicsManager.Instance.Font;
            if (pixel == null) return;

            Point gridOrigin = new(DisplayRectangle.X + _gridRect.X, DisplayRectangle.Y + _gridRect.Y);

            foreach (var item in _items)
            {
                if (item == null || item == _draggedItem) continue;

                var rect = new Rectangle(
                    gridOrigin.X + item.GridPosition.X * SLOT_WIDTH,
                    gridOrigin.Y + item.GridPosition.Y * SLOT_HEIGHT,
                    item.Definition.Width * SLOT_WIDTH,
                    item.Definition.Height * SLOT_HEIGHT);

                bool isHovered = item == _hoveredItem;
                Texture2D texture = ResolveItemTexture(item, rect.Width, rect.Height, animated: isHovered, allowGenerate: true);

                Color glowColor = ItemUiHelper.GetItemGlowColor(item, GlowPalette);
                if (glowColor.A > 0 || isHovered)
                {
                    Color finalGlow = isHovered ? Color.Lerp(glowColor, Theme.Accent, 0.4f) : glowColor;
                    finalGlow.A = (byte)Math.Min(255, finalGlow.A + (isHovered ? 40 : 0));
                    ItemUiHelper.DrawItemGlow(sb, pixel, rect, finalGlow);
                }

                sb.Draw(pixel, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), isHovered ? Theme.SlotHover : Theme.SlotBg);

                if (texture != null)
                {
                    sb.Draw(texture, rect, Color.White * Alpha);
                }
                else
                {
                    ItemGridRenderHelper.DrawItemPlaceholder(sb, pixel, font, rect, item, Theme.BgLight, Theme.TextGray * 0.8f);
                }

                if (font != null && item.Definition.BaseDurability == 0 && item.Definition.MagicDurability == 0 && item.Durability > 1)
                {
                    ItemGridRenderHelper.DrawItemStackCount(sb, font, rect, item.Durability, Theme.TextGold, Alpha);
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // Interaction
        // ═══════════════════════════════════════════════════════════════

        private void UpdateHoverStates(Point mousePos)
        {
            if (_showModeSelectOverlay)
            {
                _closeHovered = Translate(_closeButtonRect).Contains(mousePos);
                _mixHovered = false;
                _switchModeHovered = false;
                _quickTransferHovered = false;
                _modeHoveredIndex = Translate(_modeNormalBtnRect).Contains(mousePos) ? 0
                    : Translate(_modeChaosBtnRect).Contains(mousePos) ? 1
                    : Translate(_mode380BtnRect).Contains(mousePos) ? 2
                    : Translate(_modeCloseBtnRect).Contains(mousePos) ? 3
                    : -1;
                return;
            }

            _modeHoveredIndex = -1;
            _closeHovered = Translate(_closeButtonRect).Contains(mousePos);
            _mixHovered = Translate(_mixButtonRect).Contains(mousePos);
            _switchModeHovered = Translate(_switchModeButtonRect).Contains(mousePos);
            _quickTransferHovered = Translate(_quickTransferButtonRect).Contains(mousePos);

            UpdateHoverStateForGrid(mousePos);
        }

        private void UpdateHoverStateForGrid(Point mousePos)
        {
            var externalDragged = InventoryControl.Instance?.GetDraggedItem();

            if (_draggedItem != null || externalDragged != null)
            {
                var dropSlot = GetSlotAtLayoutPosition(mousePos);
                _pendingDropSlot = dropSlot.X >= 0 ? dropSlot : new Point(-1, -1);
                _hoveredItem = null;
                _hoveredSlot = dropSlot;
                return;
            }

            _hoveredSlot = GetSlotAtLayoutPosition(mousePos);
            _hoveredItem = GetItemAtLayout(mousePos);
            _pendingDropSlot = new Point(-1, -1);
        }

        private bool HandleChromeClick()
        {
            if (_closeHovered)
            {
                CloseWindow();
                return true;
            }

            if (_quickTransferHovered)
            {
                VaultControl.QuickTransferEnabled = !VaultControl.QuickTransferEnabled;
                SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                return true;
            }

            if (_switchModeHovered)
            {
                if (_items.Count > 0)
                {
                    RequestDialog.ShowInfo("请先取出合成槽内的物品再切换合成方式。");
                }
                else
                {
                    _showModeSelectOverlay = true;
                    _modeHoveredIndex = -1;
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                }
                return true;
            }

            if (_mixHovered)
            {
                TryMix();
                return true;
            }

            return false;
        }

        private void HandleModeOverlayClick()
        {
            switch (_modeHoveredIndex)
            {
                case 0:
                    SelectMixMode(MixInventoryType.GoblinNormal);
                    break;
                case 1:
                    SelectMixMode(MixInventoryType.GoblinChaosItem);
                    break;
                case 2:
                    SelectMixMode(MixInventoryType.GoblinAdd380);
                    break;
                case 3:
                    SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
                    CloseWindow();
                    break;
            }
        }

        private void SelectMixMode(MixInventoryType mode)
        {
            _selectedMode = mode;
            _showModeSelectOverlay = false;
            _modeHoveredIndex = -1;
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            UpdateRecipeInfo();
            InvalidateStaticSurface();
        }

        private void HandleWindowDrag(Point mousePos)
        {
            bool leftPressed = MuGame.Instance.UiMouseState.LeftButton == ButtonState.Pressed;
            bool leftJustPressed = leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Released;
            bool leftJustReleased = !leftPressed && MuGame.Instance.PrevUiMouseState.LeftButton == ButtonState.Pressed;

            if (leftJustPressed && IsMouseOverDragArea(mousePos) && !_isDraggingWindow)
            {
                DateTime now = DateTime.Now;
                if ((now - _lastClickTime).TotalMilliseconds < 500)
                {
                    _userDraggedWindow = false;
                    DockNextToInventory();
                    _lastClickTime = DateTime.MinValue;
                }
                else
                {
                    // Window dragging disabled so Chaos Machine stays locked beside Inventory.
                    _isDraggingWindow = false;
                }
            }
            else if (leftJustReleased && _isDraggingWindow)
            {
                _isDraggingWindow = false;
            }
            else if (_isDraggingWindow && leftPressed)
            {
                X = mousePos.X - _windowDragOffset.X;
                Y = mousePos.Y - _windowDragOffset.Y;
            }
        }

        private Rectangle LayoutRectangle => new(DisplayRectangle.Location, ViewSize);

        private Point ToLayout(Point screen)
        {
            Point origin = DisplayRectangle.Location;
            float scale = MathF.Max(Scale, 0.01f);
            return new Point(
                origin.X + (int)MathF.Floor((screen.X - origin.X) / scale),
                origin.Y + (int)MathF.Floor((screen.Y - origin.Y) / scale));
        }

        private bool IsMouseOverDragArea(Point mousePos)
        {
            var header = Translate(new Rectangle(0, 0, ControlSize.X, HEADER_HEIGHT));
            return header.Contains(ToLayout(mousePos));
        }

        private void HandleMouseInput(Point mousePos, bool leftJustPressed, bool leftJustReleased, bool rightJustPressed)
        {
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

            if (!leftJustPressed)
            {
                return;
            }

            if (_draggedItem == null)
            {
                if (_hoveredItem != null)
                {
                    if (VaultControl.QuickTransferEnabled && TryQuickWithdrawToInventory(_hoveredItem))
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

        private void TryMix()
        {
            if (_mixInProgress)
            {
                return;
            }

            if (_evaluation?.CurrentRecipe == null)
            {
                RequestDialog.ShowInfo("合成材料不正确。");
                return;
            }

            int mixId = _evaluation.CurrentRecipe.MixId;
            int chance = _evaluation.SuccessRate;
            uint cost = _evaluation.RequiredZen;

            string message = $"确定进行玛雅合成吗？\n成功率: {chance}%\n费用: {FormatZen(cost)} 金币\n\n合成失败可能导致物品消失。";

            RequestDialog.Show(
                message,
                onAccept: () => SendMixRequest(mixId),
                onReject: null,
                acceptText: "合成",
                rejectText: "取消");
        }

        private void SendMixRequest(int mixId)
        {
            var svc = _networkManager?.GetCharacterService();
            if (svc == null)
            {
                return;
            }

            _mixInProgress = true;
            _mixStartedUtc = DateTime.UtcNow;
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");

            _ = Task.Run(async () =>
            {
                try
                {
                    await svc.SendChaosMachineMixRequestAsync(mixId, socketSlot: 0);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Failed to send chaos machine mix request.");
                    MuGame.ScheduleOnMainThread(() =>
                    {
                        _mixInProgress = false;
                        _mixStartedUtc = DateTime.MinValue;
                        _warningLine = "发送合成请求失败，请重试。";
                    });
                }
            });
        }

        public void NotifyCraftingResult(ItemCraftingResult.CraftingResult result)
        {
            _mixInProgress = false;
            _mixStartedUtc = DateTime.MinValue;
            string message = result switch
            {
                ItemCraftingResult.CraftingResult.Success => "合成成功！",
                ItemCraftingResult.CraftingResult.Failed => "合成失败。",
                ItemCraftingResult.CraftingResult.NotEnoughMoney => "金币不足。",
                ItemCraftingResult.CraftingResult.TooManyItems => "合成槽物品过多。",
                ItemCraftingResult.CraftingResult.CharacterLevelTooLow => "角色等级不足。",
                ItemCraftingResult.CraftingResult.LackingMixItems => "缺少必需的合成材料。",
                ItemCraftingResult.CraftingResult.IncorrectMixItems => "合成材料组合不正确。",
                ItemCraftingResult.CraftingResult.InvalidItemLevel => "物品强化等级不符合要求。",
                ItemCraftingResult.CraftingResult.CharacterClassTooLow => "角色职业阶位不足。",
                _ => $"合成结果：{result}"
            };

            _warningLine = message;
        }

        // ═══════════════════════════════════════════════════════════════
        // Items & grid helpers
        // ═══════════════════════════════════════════════════════════════

        private void EnsureCharacterState()
        {
            if (_characterState != null)
            {
                return;
            }

            _characterState = _networkManager?.GetCharacterState() ?? MuGame.Network?.GetCharacterState();
            if (_characterState != null)
            {
                _characterState.ChaosMachineItemsChanged += () => MuGame.ScheduleOnMainThread(RefreshChaosMachineContent);
            }
        }

        private void RefreshChaosMachineContent()
        {
            if (_characterState == null)
            {
                return;
            }

            _items.Clear();
            ClearGrid();

            var entries = _characterState.GetChaosMachineItems();
            foreach (var kv in entries)
            {
                byte slot = kv.Key;
                byte[] data = kv.Value;

                int gridX = slot % Columns;
                int gridY = slot / Columns;
                if (gridX < 0 || gridX >= Columns || gridY < 0 || gridY >= Rows)
                {
                    continue;
                }

                var def = ItemDatabase.GetItemDefinition(data)
                          ?? new ItemDefinition(0, ItemDatabase.GetItemName(data) ?? "Unknown Item", 1, 1, "Interface/newui_item_box.tga");

                var item = new InventoryItem(def, new Point(gridX, gridY), data, ItemDatabase.GetItemDurability(data));

                _items.Add(item);
                PlaceItemOnGrid(item, item.GridPosition);
            }

            UpdateRecipeInfo();
            InvalidateStaticSurface();
        }

        private Rectangle Translate(Rectangle rect)
            => new(DisplayRectangle.X + rect.X, DisplayRectangle.Y + rect.Y, rect.Width, rect.Height);

        private void UpdateRecipeInfo()
        {
            _evaluation = MixRecipeDatabase.EvaluateChaosMachine(_items, _selectedMode);
            _infoLines.Clear();
            _styledInfoLines.Clear();

            var recipe = _evaluation?.CurrentRecipe;
            var similar = _evaluation?.MostSimilarRecipe;

            if (_selectedMode == MixInventoryType.GoblinChaosItem)
            {
                bool hasEquip = HasItemMatching(i => i.Definition.Group <= 11 && i.Details.Level >= 4 && i.Details.OptionLevel >= 1);
                bool hasChaos = HasJewel(12, 15);
                bool hasSoul = HasJewel(14, 14);
                bool hasBless = HasJewel(14, 13);

                _styledInfoLines.Add(new ColoredInfoLine("合成: 玛雅物品合成", Theme.TextWhite));
                _styledInfoLines.Add(new ColoredInfoLine("可装备的物品 +4以上 +4选项以上", hasEquip ? Theme.Success : Theme.Danger));
                _styledInfoLines.Add(new ColoredInfoLine("1个 以上", hasEquip ? Theme.Success : Theme.Danger));
                _styledInfoLines.Add(new ColoredInfoLine("玛雅之石 1个 以上", hasChaos ? Theme.Success : Theme.Danger));
                _styledInfoLines.Add(new ColoredInfoLine("灵魂宝石 (增加概率)", hasSoul ? Theme.Success : Theme.TextWhite));
                _styledInfoLines.Add(new ColoredInfoLine("祝福宝石 (增加概率)", hasBless ? Theme.Success : Theme.TextWhite));
                _styledInfoLines.Add(new ColoredInfoLine(string.Empty, Theme.TextWhite));
                _styledInfoLines.Add(new ColoredInfoLine("万一你失败了", Theme.Danger));
                _styledInfoLines.Add(new ColoredInfoLine("等级会降低", Theme.Danger));
                _styledInfoLines.Add(new ColoredInfoLine("请三思而后行", Theme.Danger));
                _warningLine = string.Empty;
                return;
            }

            if (_selectedMode == MixInventoryType.GoblinAdd380)
            {
                bool has380 = HasItemMatching(i => i.Definition.Group <= 11 && i.Definition.RequiredLevel >= 380 && i.Details.Level >= 4 && i.Details.OptionLevel >= 1);
                bool hasGuardian = HasJewel(14, 31);
                bool hasHarmony = HasJewel(14, 42);

                _styledInfoLines.Add(new ColoredInfoLine("合成: 380 物品属性增加", Theme.TextWhite));
                _styledInfoLines.Add(new ColoredInfoLine("380级物品 +4以上 +4选项以上 1个", has380 ? Theme.Success : Theme.Danger));
                _styledInfoLines.Add(new ColoredInfoLine("守护宝石 1个", hasGuardian ? Theme.Success : Theme.Danger));
                _styledInfoLines.Add(new ColoredInfoLine("再生宝石 1个", hasHarmony ? Theme.Success : Theme.Danger));
                _warningLine = string.Empty;
                return;
            }

            // 一般合成 (GoblinNormal)
            if (_items.Count == 0)
            {
                _styledInfoLines.Add(new ColoredInfoLine("请把合成材料放上去。", Theme.Danger));
                _warningLine = string.Empty;
                return;
            }

            var showRecipe = recipe ?? similar;
            if (showRecipe != null)
            {
                string prefix = recipe != null ? "合成" : "近似配方";
                _styledInfoLines.Add(new ColoredInfoLine($"{prefix}: {FormatMixType(showRecipe.MixId)}", recipe != null ? Theme.TextGold : Theme.TextWhite));

                int count = Math.Clamp(showRecipe.NumSources, 0, showRecipe.Sources.Length);
                for (int i = 0; i < count; i++)
                {
                    var src = showRecipe.Sources[i];
                    if (src.CountMin <= 0 && src.CountMax <= 0)
                    {
                        continue;
                    }

                    _styledInfoLines.Add(new ColoredInfoLine($"- {FormatSource(src)}", Theme.TextGray));
                }
            }
            else
            {
                _styledInfoLines.Add(new ColoredInfoLine("请把合成材料放上去。", Theme.Danger));
            }

            _warningLine = "合成失败可能导致物品消失。";
        }

        private bool HasJewel(byte group, short number)
            => _items.Any(i => i.Definition.Group == group && i.Definition.Id == number);

        private bool HasItemMatching(Func<InventoryItem, bool> predicate)
            => _items.Any(predicate);

        private static string FormatZen(uint value)
            // Original MU uses commas for grouping (see `ConvertGold` in SourceMain).
            => value.ToString("#,0", CultureInfo.InvariantCulture);

        private static string FormatMixType(int mixId)
        {
            if (Localization.Loc.IsChinese)
            {
                string zh = mixId switch
                {
                    1 => "玛雅物品合成",
                    2 => "恶魔广场入场券",
                    3 => "+10 装备强化",
                    4 => "+11 装备强化",
                    5 => "彩云兽合成",
                    6 => "能力果实合成",
                    7 => "二代翅膀合成",
                    8 => "生命之石合成",
                    11 => "透明披风合成",
                    22 => "+12 装备强化",
                    23 => "+13 装备强化",
                    24 => "圣导师披风合成",
                    25 => "药水合成",
                    26 => "黑王马/黑王鹰合成",
                    27 => "炎狼兽合成",
                    38 => "神鹰之羽合成",
                    39 => "三代翅膀合成",
                    49 => "+14 装备强化",
                    50 => "+15 装备强化",
                    _ => null
                };
                if (zh != null)
                {
                    return zh;
                }
            }

            if (s_mixTypeNames.TryGetValue(mixId, out var cached))
            {
                return cached;
            }

            string name = System.Enum.GetName(typeof(ChaosMachineMixRequest.ChaosMachineMixType), mixId);
            if (string.IsNullOrWhiteSpace(name))
            {
                cached = $"Unknown (#{mixId})";
            }
            else
            {
                cached = ToSpacedTitle(name);
            }

            s_mixTypeNames[mixId] = cached;
            return cached;
        }

        private static string ToSpacedTitle(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];

                if (c == '_' || c == '-')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != ' ')
                    {
                        sb.Append(' ');
                    }
                    continue;
                }

                if (sb.Length > 0)
                {
                    char prev = value[i - 1];
                    bool prevIsSpace = sb[sb.Length - 1] == ' ';
                    bool boundary =
                        (char.IsUpper(c) && (char.IsLower(prev) || char.IsDigit(prev))) ||
                        (char.IsDigit(c) && char.IsLetter(prev)) ||
                        (char.IsLetter(c) && char.IsDigit(prev));

                    if (boundary && !prevIsSpace)
                    {
                        sb.Append(' ');
                    }
                }

                sb.Append(c);
            }

            return sb.ToString();
        }

        private static string FormatSource(MixRecipeItem src)
        {
            static short ItemType(byte group, short id) => (short)((group * 512) + id);

            static bool IsWildcard(int min, int max) => min == 0 && max == 255;

            static string FormatRange(string minName, string maxName)
            {
                if (string.IsNullOrWhiteSpace(minName) && string.IsNullOrWhiteSpace(maxName))
                {
                    return "Item";
                }

                if (string.IsNullOrWhiteSpace(maxName))
                {
                    return $"{minName}..";
                }

                if (string.IsNullOrWhiteSpace(minName))
                {
                    return $"..{maxName}";
                }

                return $"{minName}..{maxName}";
            }

            static string GetNameFromType(short type)
            {
                if (type < 0)
                {
                    return null;
                }

                int group = type / 512;
                int id = type % 512;
                return ItemDatabase.GetItemName((byte)group, (short)id) ?? $"Type {group}:{id}";
            }

            string baseName;

            if (src.SpecialItem.HasFlag(MixSpecialItem.Add380Item))
            {
                baseName = "380级装备";
            }
            else if (src.TypeMin == 0 && (src.TypeMax == ItemType(11, 511) || src.TypeMax == ItemType(13, 511)))
            {
                baseName = "任意装备";
            }
            else if (src.TypeMin == 0 && src.TypeMax == ItemType(5, 511))
            {
                baseName = "武器";
            }
            else if (src.TypeMin == ItemType(6, 0) && src.TypeMax == ItemType(11, 511))
            {
                baseName = "防具";
            }
            else if (src.TypeMin == ItemType(12, 0) && src.TypeMax == ItemType(12, 2))
            {
                baseName = "一代翅膀";
            }
            else if (src.TypeMin == ItemType(12, 3) && src.TypeMax == ItemType(12, 6))
            {
                baseName = "二代翅膀";
            }
            else if (src.TypeMin == ItemType(12, 60) && src.TypeMax == ItemType(12, 65))
            {
                baseName = "荧光宝石";
            }
            else if (src.TypeMin == ItemType(12, 70) && src.TypeMax == ItemType(12, 74))
            {
                baseName = "光之石";
            }
            else if ((src.TypeMin == ItemType(12, 100) && src.TypeMax == ItemType(12, 128)) ||
                     (src.TypeMin == ItemType(12, 101) && src.TypeMax == ItemType(12, 129)))
            {
                baseName = "荧光光之石";
            }
            else if (src.TypeMin == src.TypeMax)
            {
                baseName = GetNameFromType(src.TypeMin) ?? $"物品 {src.TypeMin}";
            }
            else
            {
                baseName = FormatRange(GetNameFromType(src.TypeMin), GetNameFromType(src.TypeMax));
            }

            if (src.SpecialItem.HasFlag(MixSpecialItem.SocketItem))
            {
                baseName = $"镶嵌 {baseName}";
            }

            if (src.SpecialItem.HasFlag(MixSpecialItem.Harmony))
            {
                baseName = $"再生 {baseName}";
            }

            if (src.SpecialItem.HasFlag(MixSpecialItem.SetItem))
            {
                baseName = $"套装 {baseName}";
            }

            if (src.SpecialItem.HasFlag(MixSpecialItem.Excellent))
            {
                baseName = $"卓越 {baseName}";
            }

            if (!IsWildcard(src.DurabilityMin, src.DurabilityMax) && src.DurabilityMin == src.DurabilityMax)
            {
                baseName = $"{baseName}({src.DurabilityMin})";
            }

            if (!IsWildcard(src.LevelMin, src.LevelMax))
            {
                if (src.LevelMin == src.LevelMax)
                {
                    baseName = $"{baseName} +{src.LevelMin}";
                }
                else if (src.LevelMin == 0)
                {
                    baseName = $"{baseName} +{src.LevelMax}及以下";
                }
                else if (src.LevelMax == 255)
                {
                    baseName = $"{baseName} +{src.LevelMin}及以上";
                }
                else
                {
                    baseName = $"{baseName} +{src.LevelMin}~{src.LevelMax}";
                }
            }

            if (!IsWildcard(src.OptionMin, src.OptionMax))
            {
                if (src.OptionMin == src.OptionMax)
                {
                    baseName = $"{baseName} 追+{src.OptionMin}";
                }
                else if (src.OptionMin == 0)
                {
                    baseName = $"{baseName} 追+{src.OptionMax}及以下";
                }
                else if (src.OptionMax == 255)
                {
                    baseName = $"{baseName} 追+{src.OptionMin}及以上";
                }
                else
                {
                    baseName = $"{baseName} 追+{src.OptionMin}~{src.OptionMax}";
                }
            }

            string countPart = src.CountMin == 0 && src.CountMax == 255
                ? "(可选)"
                : src.CountMin == src.CountMax
                    ? $"x{src.CountMin}"
                    : src.CountMin == 0
                        ? $"x≤{src.CountMax}"
                        : src.CountMax == 255
                            ? $"x{src.CountMin}+"
                            : $"x{src.CountMin}-{src.CountMax}";

            return $"{baseName} {countPart}";
        }

        private void ClearGrid()
        {
            _itemGrid = new InventoryItem[Columns, Rows];
        }

        private void PlaceItemOnGrid(InventoryItem item, Point pos)
        {
            item.GridPosition = pos;

            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    int gx = pos.X + x;
                    int gy = pos.Y + y;
                    if (gx < 0 || gx >= Columns || gy < 0 || gy >= Rows)
                    {
                        continue;
                    }

                    _itemGrid[gx, gy] = item;
                }
            }
        }

        private void RemoveItemFromGrid(InventoryItem item)
        {
            if (item == null) return;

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

        private InventoryItem GetItemAtLayout(Point layoutPos)
        {
            var slot = GetSlotAtLayoutPosition(layoutPos);
            if (slot.X < 0) return null;
            return _itemGrid[slot.X, slot.Y];
        }

        private Point GetSlotAtLayoutPosition(Point layoutPos)
            => ItemGridRenderHelper.GetSlotAtScreenPosition(LayoutRectangle, _gridRect, Columns, Rows, SLOT_WIDTH, SLOT_HEIGHT, layoutPos);

        public Point GetSlotAtScreenPosition(Point screenPos)
            => GetSlotAtLayoutPosition(ToLayout(screenPos));

        public bool CanPlaceAt(Point gridSlot, InventoryItem item) => CanPlaceItem(item, gridSlot);

        private bool CanPlaceItem(InventoryItem item, Point slot)
        {
            if (item == null) return false;
            if (slot.X < 0 || slot.Y < 0) return false;
            if (slot.X + item.Definition.Width > Columns) return false;
            if (slot.Y + item.Definition.Height > Rows) return false;

            for (int y = 0; y < item.Definition.Height; y++)
            {
                for (int x = 0; x < item.Definition.Width; x++)
                {
                    var existing = _itemGrid[slot.X + x, slot.Y + y];
                    if (existing != null && existing != item)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private Color? GetSlotHighlightColor(Point slot, InventoryItem dragged)
        {
            if (dragged == null) return null;

            bool inside = slot.X >= _pendingDropSlot.X &&
                          slot.X < _pendingDropSlot.X + dragged.Definition.Width &&
                          slot.Y >= _pendingDropSlot.Y &&
                          slot.Y < _pendingDropSlot.Y + dragged.Definition.Height;

            if (!inside) return null;

            bool valid = CanPlaceAt(_pendingDropSlot, dragged);
            return valid ? Theme.Success * 0.25f : Theme.Danger * 0.25f;
        }

        private void BeginDrag(InventoryItem item)
        {
            _draggedItem = item;
            _draggedOriginalSlot = item.GridPosition;
            _dragStartScreenPos = MuGame.Instance.UiMouseState.Position;
            _dragMoved = false;
            _lastChaosItemClickTime = DateTime.Now;
            _lastChaosItemClickSlot = item.GridPosition;
            RemoveItemFromGrid(item);
            _hoveredItem = null;
            _pendingDropSlot = new Point(-1, -1);

            int w = item.Definition.Width * SLOT_WIDTH;
            int h = item.Definition.Height * SLOT_HEIGHT;
            _ = ResolveItemTexture(item, w, h, animated: false, allowGenerate: false);
        }

        private void AttemptDrop(Point mousePos, bool fromRelease = false)
        {
            if (_draggedItem == null) return;

            var dropSlot = GetSlotAtLayoutPosition(mousePos);
            var inventory = InventoryControl.Instance;
            if (_mixInProgress && _mixStartedUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _mixStartedUtc).TotalSeconds > 10.0)
            {
                _mixInProgress = false;
                _mixStartedUtc = DateTime.MinValue;
                _warningLine = "合成请求超时，请重试。";
            }

            Point screenMousePos = MuGame.Instance.UiMouseState.Position;
            bool dropped = false;

            bool inOriginalFootprint = _draggedOriginalSlot.X >= 0 &&
                                       dropSlot.X >= _draggedOriginalSlot.X &&
                                       dropSlot.X < _draggedOriginalSlot.X + _draggedItem.Definition.Width &&
                                       dropSlot.Y >= _draggedOriginalSlot.Y &&
                                       dropSlot.Y < _draggedOriginalSlot.Y + _draggedItem.Definition.Height;

            if (!fromRelease &&
                inOriginalFootprint &&
                _draggedOriginalSlot == _lastChaosItemClickSlot &&
                (DateTime.Now - _lastChaosItemClickTime).TotalMilliseconds <= 600)
            {
                _lastChaosItemClickTime = DateTime.MinValue;
                var itemToWithdraw = _draggedItem;
                PlaceItemOnGrid(itemToWithdraw, _draggedOriginalSlot);
                _draggedItem = null;
                _draggedOriginalSlot = new Point(-1, -1);
                _dragMoved = false;
                _pendingDropSlot = new Point(-1, -1);
                TryQuickWithdrawToInventory(itemToWithdraw);
                return;
            }

            if (dropSlot.X >= 0 && CanPlaceAt(dropSlot, _draggedItem))
            {
                PlaceItemOnGrid(_draggedItem, dropSlot);
                if (dropSlot != _draggedOriginalSlot)
                {
                    SendChaosMachineMove(_draggedOriginalSlot, dropSlot);
                }
                dropped = true;
            }
            else if (inventory != null && inventory.Visible && inventory.DisplayRectangle.Contains(screenMousePos))
            {
                if (inventory.TryResolveDropSlotAtScreenPosition(screenMousePos, _draggedItem, out Point invSlot))
                {
                    MoveItemToInventory(invSlot, inventory);
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    dropped = true;
                }
            }

            if (!dropped)
            {
                PlaceItemOnGrid(_draggedItem, _draggedOriginalSlot);
            }

            _draggedItem = null;
            _draggedOriginalSlot = new Point(-1, -1);
            _dragMoved = false;
            _pendingDropSlot = new Point(-1, -1);
        }

        private void SendChaosMachineMove(Point fromSlot, Point toSlot)
        {
            if (_networkManager == null) return;

            byte from = (byte)(fromSlot.Y * Columns + fromSlot.X);
            byte to = (byte)(toSlot.Y * Columns + toSlot.X);

            var svc = _networkManager.GetCharacterService();
            var state = _networkManager.GetCharacterState();
            if (svc == null || state == null) return;

            state.StashPendingChaosMachineMove(from, to);
            _logger?.LogInformation("ChaosMachine move requested: {From} -> {To}", from, to);

            var raw = _draggedItem?.RawData ?? Array.Empty<byte>();
            var version = _networkManager.TargetVersion;

            _ = Task.Run(async () =>
            {
                try
                {
                    await svc.SendStorageItemMoveAsync(ItemStorageKind.ChaosMachine, from, ItemStorageKind.ChaosMachine, to, version, raw);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Failed to move item inside chaos machine.");
                }

                await Task.Delay(1200);
                if (_networkManager != null && state.IsChaosMachineMovePending(from, to))
                {
                    MuGame.ScheduleOnMainThread(state.RaiseChaosMachineItemsChanged);
                }
            });
        }

        private bool TryQuickWithdrawToInventory(InventoryItem item)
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

            Point origSlot = item.GridPosition;
            RemoveItemFromGrid(item);
            _draggedItem = item;
            _draggedOriginalSlot = origSlot;
            MoveItemToInventory(targetSlot, inventory);
            _draggedItem = null;
            _draggedOriginalSlot = new Point(-1, -1);
            _hoveredItem = null;
            SoundController.Instance.PlayBuffer("Sound/iButtonClick.wav");
            return true;
        }

        private void MoveItemToInventory(Point targetSlot, InventoryControl inventory)
        {
            if (_draggedItem == null) return;

            byte fromSlot = (byte)(_draggedOriginalSlot.Y * Columns + _draggedOriginalSlot.X);
            byte toSlot = inventory != null
                ? inventory.BagGridToServerSlot(targetSlot)
                : (byte)(InventoryControl.InventorySlotOffsetConstant + (targetSlot.Y * InventoryControl.Columns) + targetSlot.X);

            var svc = _networkManager?.GetCharacterService();
            var state = _networkManager?.GetCharacterState();
            var version = _networkManager?.TargetVersion ?? TargetProtocolVersion.Season6;
            var raw = _draggedItem.RawData ?? Array.Empty<byte>();

            if (svc != null && state != null)
            {
                state.StashPendingChaosMachineMove(fromSlot, 0xFF);

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await svc.SendStorageItemMoveAsync(ItemStorageKind.ChaosMachine, fromSlot, ItemStorageKind.Inventory, toSlot, version, raw);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogError(ex, "Failed to move item from chaos machine to inventory.");
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            state.ClearPendingChaosMachineMoves();
                            state.RaiseChaosMachineItemsChanged();
                            state.RaiseInventoryChanged();
                        });
                        return;
                    }

                    await Task.Delay(1200);
                    if (_networkManager != null && state.IsChaosMachineMovePending(fromSlot, 0xFF))
                    {
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            state.ClearPendingChaosMachineMoves();
                            state.RaiseChaosMachineItemsChanged();
                            state.RaiseInventoryChanged();
                        });
                    }
                });
            }

            _items.Remove(_draggedItem);
            inventory?.BringToFront();
        }

        // ═══════════════════════════════════════════════════════════════
        // Textures
        // ═══════════════════════════════════════════════════════════════

        private Texture2D ResolveItemTexture(InventoryItem item, int width, int height, bool animated, bool allowGenerate = true)
        {
            if (item?.Definition == null) return null;

            string texturePath = item.Definition.TexturePath;
            if (string.IsNullOrEmpty(texturePath)) return null;

            bool isBmd = texturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase);

            if (!isBmd)
            {
                if (_itemTextureCache.TryGetValue(texturePath, out var cached) && cached != null)
                {
                    return cached;
                }

                var tex = TextureLoader.Instance.GetTexture2D(texturePath);
                if (tex != null)
                {
                    _itemTextureCache[texturePath] = tex;
                }
                return tex;
            }

            if (!allowGenerate)
            {
                var cachedPreview = BmdPreviewRenderer.TryGetCachedPreview(item, width, height);
                return cachedPreview;
            }

            bool isHovered = animated;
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
                catch
                {
                    // ignore
                }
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
                catch
                {
                    return null;
                }
            }

            var key = (item, width, height, false);
            if (_bmdPreviewCache.TryGetValue(key, out var cachedStatic) && cachedStatic != null)
            {
                return cachedStatic;
            }

            try
            {
                var preview = BmdPreviewRenderer.GetPreview(item, width, height);
                if (preview != null)
                {
                    _bmdPreviewCache[key] = preview;
                }
                return preview;
            }
            catch
            {
                return null;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // Networking close
        // ═══════════════════════════════════════════════════════════════

        private void SendCraftingDialogCloseRequest()
        {
            if (_closeRequestSent)
            {
                return;
            }

            _closeRequestSent = true;
            var svc = _networkManager?.GetCharacterService();
            if (svc != null)
            {
                _ = svc.SendCraftingDialogCloseRequestAsync();
            }
        }

        public override void DrawAfter(GameTime gameTime)
        {
            base.DrawAfter(gameTime);
            if (!Visible || _showModeSelectOverlay || _hoveredItem == null || _draggedItem != null)
                return;

            var sb = GraphicsManager.Instance?.Sprite;
            if (sb == null) return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, transform: UiScaler.SpriteTransform);
            }

            try
            {
                var lines = ItemUiHelper.BuildTooltipLines(_hoveredItem);
                var avoid = new Rectangle(
                    DisplayRectangle.X + (int)MathF.Round((_gridRect.X + _hoveredItem.GridPosition.X * SLOT_WIDTH) * Scale),
                    DisplayRectangle.Y + (int)MathF.Round((_gridRect.Y + _hoveredItem.GridPosition.Y * SLOT_HEIGHT) * Scale),
                    (int)MathF.Round(_hoveredItem.Definition.Width * SLOT_WIDTH * Scale),
                    (int)MathF.Round(_hoveredItem.Definition.Height * SLOT_HEIGHT * Scale));
                OrnateItemUi.Tooltip(sb, lines, OrnateStyle.TextLight, avoid, MuGame.Instance.UiMouseState.Position);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private bool CanCloseWindow(out string blockReason)
        {
            if (_mixInProgress)
            {
                blockReason = "正在合成中，请等待结果。";
                return false;
            }

            if (_draggedItem != null)
            {
                blockReason = "请先放回手持的物品再关闭窗口。";
                return false;
            }

            var externalDragged = InventoryControl.Instance?.GetDraggedItem();
            if (externalDragged != null)
            {
                blockReason = "请先完成物品移动再关闭窗口。";
                return false;
            }

            if (_items.Count > 0)
            {
                blockReason = "请先取出合成槽内的所有物品再关闭。";
                return false;
            }

            blockReason = null;
            return true;
        }

    }
}

#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Controllers;
using Client.Main.Controls.UI;
using Client.Main.Core.Utilities;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Localization;
using Client.Main.Models;
using Client.Main.Scenes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// Companion UI overlay for per-map AFK grinding spots and auto-walk progress:
    /// 1) When MiniMapControl is visible and the current map has grinding spots, renders a sleek
    ///    touch-friendly "挂机点寻路" panel docked immediately to the left of the minimap.
    /// 2) While AutoWalkController is active, renders a compact top-center progress pill with
    ///    live remaining distance and a 1-tap [取消] button.
    /// </summary>
    public sealed class GrindingSpotOverlayControl : UIControl
    {
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private const int MobilePanelWidth = 304;
        private const int DesktopPanelWidth = 294;
        private const int PanelHeaderHeight = 36;
        private const int PanelFooterHeight = 34;
        private const int RowHeightMobile = 44;
        private const int RowHeightDesktop = 40;
        private const int MaxVisibleRows = 6;
        private const int PanelGapFromMiniMap = 8;

        private static readonly Color PanelBg = new(14, 17, 24, 224);
        private static readonly Color HeaderBg = new(24, 29, 40, 236);
        private static readonly Color BorderGold = new(186, 152, 86, 220);
        private static readonly Color BorderSubtle = new(78, 86, 102, 160);
        private static readonly Color RowHoverBg = new(44, 52, 68, 210);
        private static readonly Color RowActiveBg = new(52, 46, 26, 228);
        private static readonly Color RowStripeBg = new(20, 24, 34, 170);
        private static readonly Color AccentGold = new(255, 212, 114);
        private static readonly Color AccentGreen = new(102, 228, 146);
        private static readonly Color TextPrimary = new(242, 244, 248);
        private static readonly Color TextSecondary = new(176, 188, 204);
        private static readonly Color GoBtnBg = new(42, 74, 54, 235);
        private static readonly Color GoBtnBorder = new(104, 206, 138, 230);
        private static readonly Color CancelBtnBg = new(104, 36, 36, 235);
        private static readonly Color CancelBtnBorder = new(226, 98, 98, 235);

        private readonly GameScene _scene;
        private readonly MiniMapControl _miniMap;
        private readonly AutoWalkController _autoWalk;

        private SpriteFont? _font;
        private IReadOnlyList<GrindingSpot> _spots = Array.Empty<GrindingSpot>();
        private ushort _cachedMapId = ushort.MaxValue;

        private bool _panelVisible;
        private Rectangle _panelRect;
        private Rectangle _listViewportRect;
        private Rectangle _autoHelperToggleRect;
        private readonly List<(Rectangle RowRect, Rectangle ActionBtnRect, int SpotIndex)> _rowHits = new();

        private bool _bannerVisible;
        private Rectangle _bannerRect;
        private Rectangle _bannerCancelRect;

        private int _scrollOffset;
        private int _maxScrollOffset;
        private bool _draggingList;
        private Point _dragStartPoint;
        private int _dragStartScroll;
        private bool _dragMoved;
        private bool _pressedInOverlay;
        private int _hoveredRowIndex = -1;
        private bool _hoveredToggle;
        private bool _hoveredBannerCancel;

        /// <summary>
        /// Screen-space bounds of the companion spot list while open (empty when hidden).
        /// </summary>
        public Rectangle ActivePanelBounds => _panelVisible ? _panelRect : Rectangle.Empty;

        public GrindingSpotOverlayControl(GameScene scene, MiniMapControl miniMap, AutoWalkController autoWalk)
        {
            _scene = scene ?? throw new ArgumentNullException(nameof(scene));
            _miniMap = miniMap ?? throw new ArgumentNullException(nameof(miniMap));
            _autoWalk = autoWalk ?? throw new ArgumentNullException(nameof(autoWalk));

            AutoViewSize = false;
            Interactive = true;
            Visible = true;
            X = 0;
            Y = 0;
            ViewSize = Point.Zero;
            ControlSize = Point.Zero;
        }

        public override bool ContainsScreenPoint(Point point)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return false;

            if (_panelVisible && _panelRect.Contains(point))
                return true;

            if (_bannerVisible && _bannerRect.Contains(point))
                return true;

            return false;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            _font ??= GraphicsManager.Instance?.Font;
            RefreshSpotsForCurrentWorld();
            UpdateLayout();
            HandleInput();
        }

        private void RefreshSpotsForCurrentWorld()
        {
            var world = _scene.World;
            if (world == null)
            {
                _spots = Array.Empty<GrindingSpot>();
                _cachedMapId = ushort.MaxValue;
                _scrollOffset = 0;
                return;
            }

            if (world.MapId != _cachedMapId)
            {
                _cachedMapId = world.MapId;
                _spots = GrindingSpotCatalog.GetSpotsForMap(world.MapId);
                _scrollOffset = 0;
            }
        }

        private void UpdateLayout()
        {
            _rowHits.Clear();
            _panelVisible = _miniMap.Visible && _spots.Count > 0;
            _bannerVisible = _autoWalk.IsActive;

            Point virtualSize = UiScaler.VirtualSize;

            // 1. Companion "挂机点寻路" panel docked immediately to the left of MiniMapControl
            if (_panelVisible)
            {
                int rowHeight = IsMobile ? RowHeightMobile : RowHeightDesktop;
                int panelWidth = IsMobile ? MobilePanelWidth : DesktopPanelWidth;
                int visibleRows = Math.Min(_spots.Count, MaxVisibleRows);
                int listHeight = visibleRows * rowHeight;
                int totalHeight = PanelHeaderHeight + listHeight + PanelFooterHeight;

                Rectangle mmRect = _miniMap.DisplayRectangle;
                int panelX = Math.Max(UiScaler.SafeInsetLeft + 8, mmRect.Left - panelWidth - PanelGapFromMiniMap);
                int panelY = Math.Clamp(mmRect.Top, 8, Math.Max(8, virtualSize.Y - totalHeight - 8));

                _panelRect = new Rectangle(panelX, panelY, panelWidth, totalHeight);
                _listViewportRect = new Rectangle(
                    panelX + 4,
                    panelY + PanelHeaderHeight,
                    panelWidth - 8,
                    listHeight);

                int contentHeight = _spots.Count * rowHeight;
                _maxScrollOffset = Math.Max(0, contentHeight - listHeight);
                _scrollOffset = Math.Clamp(_scrollOffset, 0, _maxScrollOffset);

                _autoHelperToggleRect = new Rectangle(
                    panelX + 8,
                    panelY + PanelHeaderHeight + listHeight + 4,
                    panelWidth - 16,
                    PanelFooterHeight - 8);

                for (int i = 0; i < _spots.Count; i++)
                {
                    int rowY = _listViewportRect.Y + i * rowHeight - _scrollOffset;
                    if (rowY + rowHeight <= _listViewportRect.Y || rowY >= _listViewportRect.Bottom)
                        continue;

                    var rowRect = new Rectangle(_listViewportRect.X, rowY, _listViewportRect.Width, rowHeight - 2);
                    int btnW = IsMobile ? 54 : 50;
                    int btnH = IsMobile ? 28 : 24;
                    var actionBtnRect = new Rectangle(
                        rowRect.Right - btnW - 6,
                        rowRect.Y + (rowRect.Height - btnH) / 2,
                        btnW,
                        btnH);

                    _rowHits.Add((rowRect, actionBtnRect, i));
                }
            }
            else
            {
                _panelRect = Rectangle.Empty;
                _listViewportRect = Rectangle.Empty;
                _autoHelperToggleRect = Rectangle.Empty;
                _draggingList = false;
            }

            // 2. Top-center floating auto-walk progress banner
            if (_bannerVisible)
            {
                int bannerW = IsMobile ? 376 : 388;
                int bannerH = IsMobile ? 38 : 34;
                int bannerX = Math.Max(UiScaler.SafeInsetLeft + 8, (virtualSize.X - bannerW) / 2);
                int bannerY = IsMobile ? 84 : 68;

                // If the companion panel is open and happens to touch the banner horizontally, shift banner left slightly.
                if (_panelVisible && bannerX + bannerW + 8 > _panelRect.Left)
                {
                    bannerX = Math.Max(UiScaler.SafeInsetLeft + 8, _panelRect.Left - bannerW - 10);
                }

                _bannerRect = new Rectangle(bannerX, bannerY, bannerW, bannerH);
                int cancelW = IsMobile ? 58 : 54;
                int cancelH = bannerH - 10;
                _bannerCancelRect = new Rectangle(
                    _bannerRect.Right - cancelW - 6,
                    _bannerRect.Y + 5,
                    cancelW,
                    cancelH);
            }
            else
            {
                _bannerRect = Rectangle.Empty;
                _bannerCancelRect = Rectangle.Empty;
            }
        }

        private void HandleInput()
        {
            _hoveredRowIndex = -1;
            _hoveredToggle = false;
            _hoveredBannerCancel = false;

            if (!_panelVisible && !_bannerVisible)
            {
                _pressedInOverlay = false;
                _draggingList = false;
                return;
            }

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;
            bool justPressed = down && !prevDown;
            bool justReleased = !down && prevDown;

            bool isTopmost = Scene == null || ReferenceEquals(Scene.MouseControl, this) || ReferenceEquals(Scene.MouseHoverControl, this);

            if (_panelVisible && isTopmost && _panelRect.Contains(pos))
            {
                int wheelDelta = mouse.ScrollWheelValue - prev.ScrollWheelValue;
                if (wheelDelta != 0 && _maxScrollOffset > 0)
                {
                    _scrollOffset = Math.Clamp(_scrollOffset - Math.Sign(wheelDelta) * 28, 0, _maxScrollOffset);
                    Scene?.SetMouseInputConsumed();
                }

                if (_autoHelperToggleRect.Contains(pos))
                {
                    _hoveredToggle = true;
                }
                else if (_listViewportRect.Contains(pos))
                {
                    for (int i = 0; i < _rowHits.Count; i++)
                    {
                        if (_rowHits[i].RowRect.Contains(pos))
                        {
                            _hoveredRowIndex = _rowHits[i].SpotIndex;
                            break;
                        }
                    }
                }
            }

            if (_bannerVisible && isTopmost && _bannerCancelRect.Contains(pos))
            {
                _hoveredBannerCancel = true;
            }

            if (justPressed && isTopmost && ContainsScreenPoint(pos))
            {
                _pressedInOverlay = true;
                _dragMoved = false;
                _dragStartPoint = pos;
                _dragStartScroll = _scrollOffset;
                _draggingList = _panelVisible && _maxScrollOffset > 0 && _listViewportRect.Contains(pos);
                Scene?.SetMouseInputConsumed();
                return;
            }

            if (_pressedInOverlay)
            {
                Scene?.SetMouseInputConsumed();

                if (down && _draggingList)
                {
                    int dy = pos.Y - _dragStartPoint.Y;
                    if (Math.Abs(dy) > 8)
                        _dragMoved = true;

                    if (_dragMoved)
                        _scrollOffset = Math.Clamp(_dragStartScroll - dy, 0, _maxScrollOffset);
                }

                if (justReleased)
                {
                    bool wasDrag = _dragMoved;
                    _pressedInOverlay = false;
                    _draggingList = false;
                    _dragMoved = false;

                    if (!wasDrag)
                    {
                        HandleTap(pos);
                    }
                }
            }
        }

        private void HandleTap(Point pos)
        {
            if (_bannerVisible && _bannerCancelRect.Contains(pos))
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _autoWalk.Cancel("已手动取消自动寻路。", toast: false);
                return;
            }

            if (!_panelVisible || !_panelRect.Contains(pos))
                return;

            if (_autoHelperToggleRect.Contains(pos))
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                _autoWalk.AutoStartHelperOnArrival = !_autoWalk.AutoStartHelperOnArrival;
                return;
            }

            if (!_listViewportRect.Contains(pos))
                return;

            for (int i = 0; i < _rowHits.Count; i++)
            {
                var hit = _rowHits[i];
                if (!hit.RowRect.Contains(pos))
                    continue;

                var spot = _spots[hit.SpotIndex];
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

                bool isSameActiveSpot = _autoWalk.IsActive &&
                                        _autoWalk.ActiveSpot.HasValue &&
                                        _autoWalk.ActiveSpot.Value.X == spot.X &&
                                        _autoWalk.ActiveSpot.Value.Y == spot.Y &&
                                        string.Equals(_autoWalk.ActiveSpot.Value.Name, spot.Name, StringComparison.Ordinal);

                if (isSameActiveSpot)
                {
                    _autoWalk.Cancel("已取消自动寻路。", toast: false);
                }
                else
                {
                    _autoWalk.StartToSpot(spot);
                    if (IsMobile)
                    {
                        _miniMap.Hide();
                    }
                }
                return;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            if (!_panelVisible && !_bannerVisible)
                return;

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            _font ??= GraphicsManager.Instance?.Font;
            if (sb == null || pixel == null || _font == null)
                return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                if (_panelVisible)
                    DrawCompanionPanel(sb, pixel, _font, gameTime);

                if (_bannerVisible)
                    DrawFloatingBanner(sb, pixel, _font, gameTime);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawCompanionPanel(SpriteBatch sb, Texture2D pixel, SpriteFont font, GameTime gameTime)
        {
            // Outer background + gold frame
            sb.Draw(pixel, _panelRect, PanelBg);
            DrawBorder(sb, pixel, _panelRect, BorderGold, 1);

            // Header bar
            var headerRect = new Rectangle(_panelRect.X + 1, _panelRect.Y + 1, _panelRect.Width - 2, PanelHeaderHeight - 1);
            sb.Draw(pixel, headerRect, HeaderBg);
            sb.Draw(pixel, new Rectangle(headerRect.X, headerRect.Bottom - 1, headerRect.Width, 1), BorderGold * 0.55f);

            string mapTitle = _scene.World?.Name ?? string.Empty;
            string zhMap = Loc.IsChinese && !string.IsNullOrWhiteSpace(mapTitle) ? Loc.MapName(mapTitle) : mapTitle;
            string headerText = string.IsNullOrWhiteSpace(zhMap)
                ? $"挂机点寻路 ({_spots.Count})"
                : $"挂机点 · {zhMap}";
            DrawText(sb, font, headerText, new Vector2(headerRect.X + 10, headerRect.Y + 8), AccentGold, 0.36f);

            // Subtle scroll indicator if scrollable
            if (_maxScrollOffset > 0)
            {
                string hint = "可滑动";
                Vector2 hintSize = font.MeasureString(hint) * 0.28f;
                DrawText(sb, font, hint, new Vector2(headerRect.Right - hintSize.X - 8, headerRect.Y + 11), TextSecondary * 0.85f, 0.28f);
            }

            // Rows (clipped cleanly to _listViewportRect bounds by skipping out-of-range rows)
            Vector2 heroTile = _scene.Hero?.Location ?? Vector2.Zero;
            float pulse = 0.55f + 0.45f * MathF.Sin((float)gameTime.TotalGameTime.TotalSeconds * 5f);

            for (int i = 0; i < _rowHits.Count; i++)
            {
                var hit = _rowHits[i];
                var spot = _spots[hit.SpotIndex];
                Rectangle rowRect = hit.RowRect;

                // Keep partially scrolled rows inside list bounds
                if (rowRect.Top < _listViewportRect.Top - 2 || rowRect.Bottom > _listViewportRect.Bottom + 2)
                    continue;

                bool isActive = _autoWalk.IsActive &&
                                _autoWalk.ActiveSpot.HasValue &&
                                _autoWalk.ActiveSpot.Value.X == spot.X &&
                                _autoWalk.ActiveSpot.Value.Y == spot.Y &&
                                string.Equals(_autoWalk.ActiveSpot.Value.Name, spot.Name, StringComparison.Ordinal);

                Color rowBg = isActive
                    ? RowActiveBg
                    : (_hoveredRowIndex == hit.SpotIndex
                        ? RowHoverBg
                        : (hit.SpotIndex % 2 == 1 ? RowStripeBg : Color.Transparent));

                if (rowBg.A > 0)
                    sb.Draw(pixel, rowRect, rowBg);

                if (isActive)
                    DrawBorder(sb, pixel, rowRect, AccentGold * (0.65f + 0.35f * pulse), 1);
                else
                    sb.Draw(pixel, new Rectangle(rowRect.X + 4, rowRect.Bottom - 1, rowRect.Width - 8, 1), BorderSubtle * 0.35f);

                // Golden diamond bullet
                int dotX = rowRect.X + 11;
                int dotY = rowRect.Y + 14;
                Color dotColor = isActive ? AccentGreen : AccentGold;
                DrawMiniDiamond(sb, pixel, new Point(dotX, dotY), 4, dotColor);

                // Line 1: Spot Name + Level badge
                float textMaxW = Math.Max(60f, hit.ActionBtnRect.Left - (rowRect.X + 20) - 6f);
                string lvlText = spot.MinLevel == spot.MaxLevel
                    ? $"Lv.{spot.MinLevel}"
                    : $"Lv.{spot.MinLevel}-{spot.MaxLevel}";
                string line1 = TruncateToWidth(font, $"{spot.Name} {lvlText}", 0.31f, textMaxW);
                DrawText(sb, font, line1, new Vector2(rowRect.X + 20, rowRect.Y + 4), isActive ? AccentGold : TextPrimary, 0.31f);

                // Line 2: Monsters + Coordinates + Distance
                int dist = (int)MathF.Round(Vector2.Distance(heroTile, new Vector2(spot.X, spot.Y)));
                string line2 = TruncateToWidth(font, $"{spot.Monsters} ({spot.X},{spot.Y})·{dist}格", 0.25f, textMaxW);
                DrawText(sb, font, line2, new Vector2(rowRect.X + 20, rowRect.Y + 23), TextSecondary, 0.25f);

                // Action button ([前往] / [取消])
                Rectangle btnRect = hit.ActionBtnRect;
                sb.Draw(pixel, btnRect, isActive ? CancelBtnBg : GoBtnBg);
                DrawBorder(sb, pixel, btnRect, isActive ? CancelBtnBorder : GoBtnBorder, 1);

                string btnLabel = isActive ? "取消" : "前往";
                const float btnScale = 0.31f;
                Vector2 btnTextSize = font.MeasureString(btnLabel) * btnScale;
                DrawText(
                    sb,
                    font,
                    btnLabel,
                    new Vector2(btnRect.X + (btnRect.Width - btnTextSize.X) * 0.5f, btnRect.Y + (btnRect.Height - btnTextSize.Y) * 0.5f),
                    TextPrimary,
                    btnScale);
            }

            // Footer: [✓] 到达自动开启挂机 toggle
            int footerY = _panelRect.Bottom - PanelFooterHeight;
            sb.Draw(pixel, new Rectangle(_panelRect.X + 1, footerY, _panelRect.Width - 2, PanelFooterHeight - 1), HeaderBg * 0.92f);
            sb.Draw(pixel, new Rectangle(_panelRect.X + 1, footerY, _panelRect.Width - 2, 1), BorderGold * 0.45f);

            if (_hoveredToggle)
                sb.Draw(pixel, _autoHelperToggleRect, RowHoverBg * 0.65f);

            int boxSize = 15;
            var checkBox = new Rectangle(_autoHelperToggleRect.X + 4, _autoHelperToggleRect.Y + (_autoHelperToggleRect.Height - boxSize) / 2, boxSize, boxSize);
            sb.Draw(pixel, checkBox, new Color(18, 22, 30, 240));
            DrawBorder(sb, pixel, checkBox, _autoWalk.AutoStartHelperOnArrival ? AccentGreen : BorderSubtle, 1);

            if (_autoWalk.AutoStartHelperOnArrival)
            {
                sb.Draw(pixel, new Rectangle(checkBox.X + 3, checkBox.Y + 3, boxSize - 6, boxSize - 6), AccentGreen);
            }

            DrawText(
                sb,
                font,
                "到达挂机点后自动开启挂机",
                new Vector2(checkBox.Right + 8, _autoHelperToggleRect.Y + 5),
                _autoWalk.AutoStartHelperOnArrival ? TextPrimary : TextSecondary,
                0.30f);
        }

        private void DrawFloatingBanner(SpriteBatch sb, Texture2D pixel, SpriteFont font, GameTime gameTime)
        {
            float pulse = 0.55f + 0.45f * MathF.Sin((float)gameTime.TotalGameTime.TotalSeconds * 5f);

            sb.Draw(pixel, _bannerRect, new Color(14, 18, 26, 224));
            DrawBorder(sb, pixel, _bannerRect, AccentGold * (0.65f + 0.35f * pulse), 1);

            // Pulsing gold diamond icon
            DrawMiniDiamond(sb, pixel, new Point(_bannerRect.X + 15, _bannerRect.Center.Y), 5, AccentGold * (0.75f + 0.25f * pulse));

            string statusText = _autoWalk.IsComputingPath
                ? $"正在规划前往「{_autoWalk.TargetLabel}」路线..."
                : $"寻路中：{_autoWalk.TargetLabel} ({(int)_autoWalk.TargetTile.X},{(int)_autoWalk.TargetTile.Y}) · 约 {_autoWalk.RemainingTiles} 格";

            const float textScale = 0.31f;
            float bannerTextMaxW = Math.Max(80f, _bannerCancelRect.Left - (_bannerRect.X + 26) - 8f);
            statusText = TruncateToWidth(font, statusText, textScale, bannerTextMaxW);
            Vector2 textSize = font.MeasureString(statusText) * textScale;
            DrawText(
                sb,
                font,
                statusText,
                new Vector2(_bannerRect.X + 26, _bannerRect.Y + (_bannerRect.Height - textSize.Y) * 0.5f),
                TextPrimary,
                textScale);

            // [取消] button
            sb.Draw(pixel, _bannerCancelRect, _hoveredBannerCancel ? new Color(138, 44, 44, 245) : CancelBtnBg);
            DrawBorder(sb, pixel, _bannerCancelRect, CancelBtnBorder, 1);

            const string cancelText = "取消";
            const float cancelScale = 0.31f;
            Vector2 cancelSize = font.MeasureString(cancelText) * cancelScale;
            DrawText(
                sb,
                font,
                cancelText,
                new Vector2(
                    _bannerCancelRect.X + (_bannerCancelRect.Width - cancelSize.X) * 0.5f,
                    _bannerCancelRect.Y + (_bannerCancelRect.Height - cancelSize.Y) * 0.5f),
                TextPrimary,
                cancelScale);
        }

        private static string TruncateToWidth(SpriteFont font, string text, float scale, float maxWidth)
        {
            if (string.IsNullOrEmpty(text) || font.MeasureString(text).X * scale <= maxWidth)
                return text;

            int len = text.Length;
            while (len > 1 && font.MeasureString(string.Concat(text.AsSpan(0, len), "…")).X * scale > maxWidth)
            {
                len--;
            }

            return len > 1 ? string.Concat(text.AsSpan(0, len), "…") : text;
        }

        private static void DrawText(SpriteBatch sb, SpriteFont font, string text, Vector2 pos, Color color, float scale)
        {
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.75f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawBorder(SpriteBatch sb, Texture2D pixel, Rectangle rect, Color color, int thickness)
        {
            sb.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, thickness), color);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Bottom - thickness, rect.Width, thickness), color);
            sb.Draw(pixel, new Rectangle(rect.X, rect.Y, thickness, rect.Height), color);
            sb.Draw(pixel, new Rectangle(rect.Right - thickness, rect.Y, thickness, rect.Height), color);
        }

        private static void DrawMiniDiamond(SpriteBatch sb, Texture2D pixel, Point center, int radius, Color color)
        {
            for (int y = -radius; y <= radius; y++)
            {
                int half = radius - Math.Abs(y);
                sb.Draw(pixel, new Rectangle(center.X - half, center.Y + y, half * 2 + 1, 1), color);
            }
        }
    }
}

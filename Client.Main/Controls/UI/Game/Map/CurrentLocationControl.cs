#nullable enable
using System;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controllers;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Map
{
    /// <summary>
    /// Compact single-line location bar showing map name and coordinates.
    /// </summary>
    public sealed class CurrentLocationControl : UIControl
    {
        private readonly CharacterState _characterState;

        private Point _lastVirtualSize = Point.Zero;
        private SpriteFont? _font;
        private string _mapName = string.Empty;
        private string? _lastSizedMapName;
        private Rectangle _warpBadgeRect;

        private float _mapScale = 0.55f;
        private float _coordsScale = 0.48f;

        private const int BaseX = 12;
        private const int BaseY = 10;
        private const int BaseWidth = 280;
        private const int BaseHeight = 28;
        private const int PadX = 10;
        private const int PadY = 5;

        private bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        public CurrentLocationControl(CharacterState characterState)
        {
            _characterState = characterState;

            AutoViewSize = false;
            Interactive = true;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            RefreshLayout();
            RefreshData();
        }

        /// <summary>Optional horizontal offset reserved by controls docked to the right (e.g. MU Helper icons).</summary>
        public int ExtraRightOffset { get; set; }

        public Point GetBuffAnchor(int gap)
        {
            var rect = DisplayRectangle;
            return new Point(rect.Right + ExtraRightOffset + gap, rect.Y);
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            _lastVirtualSize = Point.Zero;
            RefreshLayout();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            _lastVirtualSize = Point.Zero;
            RefreshLayout();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            RefreshLayout();
            RefreshData();

            if (Interactive && Visible && Status == GameControlStatus.Ready)
            {
                var mouse = MuGame.Instance.UiMouseState;
                var prev = MuGame.Instance.PrevUiMouseState;
                bool hitTarget = IsMobile
                    ? DisplayRectangle.Contains(mouse.Position)
                    : (_warpBadgeRect.Width > 0 && _warpBadgeRect.Contains(mouse.Position));
                if (IsMouseOver && hitTarget &&
                    mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed &&
                    prev.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Released)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    (Scene as Client.Main.Scenes.GameScene)?.MoveCommandWindow?.ToggleVisibility();
                    Scene?.SetMouseInputConsumed();
                }
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible)
            {
                return;
            }

            var spriteBatch = GraphicsManager.Instance.Sprite;
            if (spriteBatch == null)
            {
                return;
            }

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                _font ??= GraphicsManager.Instance.SmallFont ?? GraphicsManager.Instance.Font;
                if (_font == null)
                {
                    return;
                }

                DrawBar(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void RefreshLayout()
        {
            Point virtualSize = UiScaler.VirtualSize;
            _font ??= GraphicsManager.Instance?.SmallFont ?? GraphicsManager.Instance?.Font;
            bool sizeChanged = virtualSize != _lastVirtualSize;
            bool mapChanged = !string.Equals(_mapName, _lastSizedMapName, StringComparison.Ordinal);

            if (!sizeChanged && !mapChanged && (_font == null || _lastSizedMapName != null))
            {
                return;
            }

            _lastVirtualSize = virtualSize;

            float scaleX = virtualSize.X / (IsSeason6 ? 1280f : 1024f);
            float scaleY = virtualSize.Y / (IsSeason6 ? 720f : 768f);
            float scale = IsSeason6
                ? Math.Clamp(MathF.Min(scaleX, scaleY), 0.90f, 1.20f)
                : Math.Clamp(MathF.Min(scaleX, scaleY), 0.82f, 1.35f);

            X = ScaleValue(IsSeason6 ? 16 : BaseX, scale) + UiScaler.SafeInsetLeft + (IsMobile ? 6 : 0);
            Y = ScaleValue(IsSeason6 ? 26 : (IsMobile ? 28 : 16), scale);

            _mapScale = Math.Clamp((IsSeason6 ? 0.90f : 0.86f) * scale, 0.74f, 1.05f);
            _coordsScale = Math.Clamp((IsSeason6 ? 0.80f : 0.76f) * scale, 0.66f, 0.95f);

            int height = IsMobile ? 46 : ScaleValue(IsSeason6 ? 32 : BaseHeight, scale);
            int width = ComputeCompactWidth(scale);

            ControlSize = new Point(width, height);
            ViewSize = ControlSize;
            if (_font != null)
            {
                _lastSizedMapName = _mapName;
            }
        }

        private int ComputeCompactWidth(float scale)
        {
            if (_font == null)
            {
                int fallbackW = IsMobile ? 268 : (IsSeason6 ? 240 : 220);
                return ScaleValue(fallbackW, scale);
            }

            const int padX = 10;
            const int mapCoordsGap = 14;
            int mapW = string.IsNullOrEmpty(_mapName)
                ? 56
                : Math.Min(136, (int)MathF.Ceiling(_font.MeasureString(_mapName).X * _mapScale));
            int coordsW = (int)MathF.Ceiling(_font.MeasureString("X:255  Y:255").X * _coordsScale);

            if (IsMobile)
            {
                string badgeText = Localization.Loc.IsChinese ? "传送" : "Warp";
                float badgeScale = Math.Max(_coordsScale, 0.85f);
                int badgeW = Math.Max(74, (int)MathF.Ceiling(_font.MeasureString(badgeText).X * badgeScale) + 16);
                int desiredW = padX + mapW + mapCoordsGap + coordsW + 8 + badgeW + 5;
                return Math.Clamp(desiredW, 224, 336);
            }
            else
            {
                int desiredW = padX + mapW + mapCoordsGap + coordsW + padX;
                return Math.Clamp(desiredW, 176, 290);
            }
        }

        private void RefreshData()
        {
            string nextMap = MapDatabase.GetMapName(_characterState.MapId);
            if (!string.Equals(nextMap, _mapName, StringComparison.Ordinal))
            {
                _mapName = nextMap;
                _lastSizedMapName = null;
                RefreshLayout();
            }
        }

        private void DrawBar(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
            {
                return;
            }

            Rectangle rect = DisplayRectangle;

            spriteBatch.Draw(pixel, rect, ModernHudTheme.BorderOuter);

            var inner = new Rectangle(rect.X + 1, rect.Y + 1,
                Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            UiDrawHelper.DrawVerticalGradient(spriteBatch, inner,
                ModernHudTheme.BgDark, ModernHudTheme.BgDarkest);

            spriteBatch.Draw(pixel,
                new Rectangle(inner.X + 1, inner.Y, Math.Max(1, inner.Width - 2), 1),
                ModernHudTheme.Accent * 0.6f * Alpha);

            spriteBatch.Draw(pixel,
                new Rectangle(inner.X, inner.Y + 1, inner.Width, 1),
                ModernHudTheme.BorderInner * 0.3f * Alpha);

            float wScale = Math.Max(0.82f, ViewSize.X / (float)BaseWidth);
            int padX = IsMobile ? PadX : ScaleValue(PadX, wScale);

            // Draw prominent golden "传送" pill badge on the right side of the location bar on mobile,
            // matching the exact button size (74x36) of the adjacent MuHelper Setup/Start buttons.
            int rightContentEdge = rect.Right - padX;
            if (IsMobile)
            {
                string badgeText = Localization.Loc.IsChinese ? "传送" : "Warp";
                float badgeScale = Math.Max(_coordsScale, 0.85f);
                Vector2 badgeTextSize = _font!.MeasureString(badgeText) * badgeScale;
                int badgeW = Math.Max(74, (int)MathF.Ceiling(badgeTextSize.X) + 16);
                int badgeH = Math.Min(36, Math.Max(24, rect.Height - 10));
                _warpBadgeRect = new Rectangle(
                    rect.Right - badgeW - 5,
                    rect.Y + (rect.Height - badgeH) / 2,
                    badgeW,
                    badgeH);

                UiDrawHelper.DrawVerticalGradient(spriteBatch, _warpBadgeRect,
                    new Color(204, 142, 34, 240) * Alpha,
                    new Color(128, 76, 14, 240) * Alpha);
                UiDrawHelper.DrawBorder(spriteBatch, _warpBadgeRect, new Color(255, 220, 108) * Alpha, 1);

                float bx = _warpBadgeRect.X + (_warpBadgeRect.Width - badgeTextSize.X) * 0.5f;
                float by = _warpBadgeRect.Y + (_warpBadgeRect.Height - badgeTextSize.Y) * 0.5f;
                spriteBatch.DrawString(_font, badgeText, new Vector2(bx + 1f, by + 1f),
                    new Color(24, 12, 4, 220) * Alpha, 0f, Vector2.Zero, badgeScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, badgeText, new Vector2(bx, by),
                    Color.White * Alpha, 0f, Vector2.Zero, badgeScale, SpriteEffects.None, 0f);

                rightContentEdge = _warpBadgeRect.X - 8;
            }
            else
            {
                _warpBadgeRect = Rectangle.Empty;
            }

            string coords = $"X:{_characterState.PositionX}  Y:{_characterState.PositionY}";
            Vector2 coordsSize = _font!.MeasureString(coords) * _coordsScale;
            float coordsX = rightContentEdge - coordsSize.X;
            float coordsY = rect.Y + (rect.Height - coordsSize.Y) / 2f;

            spriteBatch.DrawString(_font, coords, new Vector2(coordsX + 1, coordsY + 1),
                Color.Black * 0.6f * Alpha, 0f, Vector2.Zero, _coordsScale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, coords, new Vector2(coordsX, coordsY),
                ModernHudTheme.TextGray * Alpha, 0f, Vector2.Zero, _coordsScale, SpriteEffects.None, 0f);

            int separatorGap = ScaleValue(6, wScale);
            int mapMaxWidth = Math.Max(1, (int)(coordsX - rect.X - padX - separatorGap));
            string clippedMap = ClipTextWithEllipsis(_font, _mapName, _mapScale, mapMaxWidth);

            if (!string.IsNullOrEmpty(clippedMap))
            {
                Vector2 mapSize = _font.MeasureString(clippedMap) * _mapScale;
                float mapX = rect.X + padX;
                float mapY = rect.Y + (rect.Height - mapSize.Y) / 2f;

                spriteBatch.DrawString(_font, clippedMap, new Vector2(mapX + 1, mapY + 1),
                    Color.Black * 0.6f * Alpha, 0f, Vector2.Zero, _mapScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, clippedMap, new Vector2(mapX, mapY),
                    ModernHudTheme.TextGold * Alpha, 0f, Vector2.Zero, _mapScale, SpriteEffects.None, 0f);
            }

            UiDrawHelper.DrawCornerAccents(spriteBatch, rect,
                ModernHudTheme.Accent * 0.3f * Alpha, size: 6, thickness: 1);
        }

        private static int ScaleValue(int value, float scale)
        {
            return Math.Max(1, (int)MathF.Round(value * scale));
        }

        private static string ClipTextWithEllipsis(SpriteFont font, string text, float scale, int maxWidth)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            if (font.MeasureString(text).X * scale <= maxWidth)
            {
                return text;
            }

            const string ellipsis = "...";
            if (font.MeasureString(ellipsis).X * scale > maxWidth)
            {
                return string.Empty;
            }

            int left = 0;
            int right = text.Length;
            while (left < right)
            {
                int mid = (left + right + 1) / 2;
                string probe = text[..mid] + ellipsis;
                if (font.MeasureString(probe).X * scale <= maxWidth)
                {
                    left = mid;
                }
                else
                {
                    right = mid - 1;
                }
            }

            return left > 0 ? text[..left] + ellipsis : ellipsis;
        }
    }
}

#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Ornate;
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
        private bool _warpHovered;
        private bool _warpPressed;

        private float _mapScale = 0.55f;
        private float _coordsScale = 0.48f;

        private const int BaseX = 12;
        private const int BaseY = 10;
        private const int BaseWidth = 280;
        private const int BaseHeight = 28;
        private const int PadX = 10;
        private const int PadY = 5;
        private const int MobilePadX = 10;
        private const int MobileBarHeight = 66;
        private const int MobileWarpMedallionSize = 56;

        private static readonly string[] OrnatePreload = { "Emblems/hud_warp" };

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

        /// <summary>
        /// Bottom Y (in virtual UI coordinates) of the top-left mobile icon bar so PartyPanel and ChatLog
        /// always stack cleanly underneath without overlapping medallion labels.
        /// </summary>
        public static int MobileTopBarBottomY { get; private set; }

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

        public override async Task Load()
        {
            await base.Load();
            await S6ClassicFrame.EnsureLoadedAsync();
            await OrnateAssets.PreloadAsync(OrnatePreload);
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
                _warpHovered = IsMouseOver && hitTarget;
                _warpPressed = _warpHovered && mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
                if (_warpHovered &&
                    mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed &&
                    prev.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Released)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    (Scene as Client.Main.Scenes.GameScene)?.MoveCommandWindow?.ToggleVisibility();
                    Scene?.SetMouseInputConsumed();
                }
            }
            else
            {
                _warpHovered = false;
                _warpPressed = false;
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

            X = ScaleValue(IsSeason6 ? 16 : BaseX, scale) + UiScaler.SafeInsetLeft + (IsMobile ? 4 : 0);
            Y = ScaleValue(IsSeason6 ? 26 : (IsMobile ? 16 : 16), scale);

            _mapScale = Math.Clamp((IsSeason6 ? 0.90f : 0.86f) * scale, 0.74f, 1.05f);
            _coordsScale = Math.Clamp((IsSeason6 ? 0.80f : 0.76f) * scale, 0.66f, 0.95f);

            int height = IsMobile ? MobileBarHeight : ScaleValue(IsSeason6 ? 32 : BaseHeight, scale);
            int width = ComputeCompactWidth(scale);

            ControlSize = new Point(width, height);
            ViewSize = ControlSize;
            if (IsMobile)
            {
                MobileTopBarBottomY = Y + height;
            }
            if (_font != null)
            {
                _lastSizedMapName = _mapName;
            }
        }

        private int ComputeCompactWidth(float scale)
        {
            if (IsMobile)
            {
                // On mobile, float the circular "传送" medallion cleanly without an enclosing box.
                return MobileWarpMedallionSize + 4;
            }

            if (_font == null)
            {
                int fallbackW = IsSeason6 ? 240 : 220;
                return ScaleValue(fallbackW, scale);
            }

            const int padX = 10;
            const int mapCoordsGap = 14;
            int mapW = string.IsNullOrEmpty(_mapName)
                ? 56
                : Math.Min(136, (int)MathF.Ceiling(_font.MeasureString(_mapName).X * _mapScale));
            int coordsW = (int)MathF.Ceiling(_font.MeasureString("X:255  Y:255").X * _coordsScale);

            int desiredW = padX + mapW + mapCoordsGap + coordsW + padX;
            return Math.Clamp(desiredW, 176, 290);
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

            if (!IsMobile)
            {
                // Desktop keeps the translucent dark-obsidian bar with delicate antique-gold hairlines.
                spriteBatch.Draw(pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width, rect.Height),
                    Color.Black * (0.34f * Alpha));
                UiDrawHelper.DrawVerticalGradient(spriteBatch, rect,
                    new Color(16, 13, 10, 186) * Alpha,
                    new Color(7, 6, 5, 212) * Alpha, 8);
                spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1),
                    new Color(188, 150, 84) * (0.62f * Alpha));
                spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1),
                    new Color(122, 94, 52) * (0.52f * Alpha));
                spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y + 1, 1, Math.Max(1, rect.Height - 2)),
                    new Color(142, 110, 62) * (0.52f * Alpha));
                spriteBatch.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y + 1, 1, Math.Max(1, rect.Height - 2)),
                    new Color(142, 110, 62) * (0.52f * Alpha));
            }

            float wScale = Math.Max(0.82f, ViewSize.X / (float)BaseWidth);
            int padX = IsMobile ? MobilePadX : ScaleValue(PadX, wScale);

            // Ornate circular bronze-gold "传送" medallion + clean borderless micro-caption
            int rightContentEdge = rect.Right - padX;
            if (IsMobile)
            {
                int medSize = Math.Min(MobileWarpMedallionSize, Math.Max(28, rect.Height - 8));
                _warpBadgeRect = new Rectangle(
                    rect.X + (rect.Width - medSize) / 2,
                    rect.Y + (rect.Height - medSize) / 2,
                    medSize,
                    medSize);

                Rectangle drawRect = _warpPressed
                    ? new Rectangle(_warpBadgeRect.X, _warpBadgeRect.Y + 1, _warpBadgeRect.Width, _warpBadgeRect.Height)
                    : _warpBadgeRect;

                if (_warpHovered)
                {
                    Rectangle glow = drawRect;
                    glow.Inflate(4, 4);
                    UiDrawHelper.DrawVerticalGradient(spriteBatch, glow,
                        new Color(255, 202, 102) * (0.26f * Alpha),
                        new Color(255, 152, 54) * (0.06f * Alpha), 6);
                }

                Texture2D? warpEmblem = OrnateAssets.Emblem("hud_warp");
                if (warpEmblem != null)
                {
                    Color tint = _warpPressed ? new Color(210, 196, 174) : (_warpHovered ? Color.White : new Color(242, 234, 218));
                    spriteBatch.Draw(warpEmblem, drawRect, tint * Alpha);
                }
                else
                {
                    UiDrawHelper.DrawVerticalGradient(spriteBatch, drawRect,
                        new Color(72, 56, 30, 240) * Alpha,
                        new Color(32, 24, 14, 244) * Alpha);
                    UiDrawHelper.DrawBorder(spriteBatch, drawRect, new Color(216, 176, 94) * Alpha, 1);
                }

                // Soft borderless dark-shadow caption along lower rim of medallion
                string badgeText = Localization.Loc.IsChinese ? "传送" : "Warp";
                var captionRect = new Rectangle(drawRect.Center.X - 25, drawRect.Bottom - 16, 50, 17);
                int halfCap = captionRect.Width / 2;
                Color capMid = new Color(6, 5, 4, 185) * Alpha;
                Color capEdge = new Color(6, 5, 4, 0);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(captionRect.X, captionRect.Y + 1, halfCap, captionRect.Height - 1), capEdge, capMid, 8);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch, new Rectangle(captionRect.X + halfCap, captionRect.Y + 1, halfCap, captionRect.Height - 1), capMid, capEdge, 8);
                OrnateDraw.TextCentered(spriteBatch, badgeText, new Rectangle(captionRect.X, captionRect.Y - 1, captionRect.Width, captionRect.Height + 1),
                    12.5f, new Color(255, 234, 174), Alpha, bold: true);

                return;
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
                Color.Black * 0.82f * Alpha, 0f, Vector2.Zero, _coordsScale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, coords, new Vector2(coordsX, coordsY),
                new Color(220, 212, 196) * Alpha, 0f, Vector2.Zero, _coordsScale, SpriteEffects.None, 0f);

            int separatorGap = ScaleValue(6, wScale);
            int mapMaxWidth = Math.Max(1, (int)(coordsX - rect.X - padX - separatorGap));
            string clippedMap = ClipTextWithEllipsis(_font, _mapName, _mapScale, mapMaxWidth);

            if (!string.IsNullOrEmpty(clippedMap))
            {
                Vector2 mapSize = _font.MeasureString(clippedMap) * _mapScale;
                float mapX = rect.X + padX;
                float mapY = rect.Y + (rect.Height - mapSize.Y) / 2f;

                spriteBatch.DrawString(_font, clippedMap, new Vector2(mapX + 1, mapY + 1),
                    Color.Black * 0.85f * Alpha, 0f, Vector2.Zero, _mapScale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, clippedMap, new Vector2(mapX, mapY),
                    new Color(250, 218, 134) * Alpha, 0f, Vector2.Zero, _mapScale, SpriteEffects.None, 0f);
            }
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

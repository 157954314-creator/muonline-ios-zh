#nullable enable
using System;
using Client.Main.Controllers;
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI.Game
{
    /// <summary>
    /// Compact ornate top-center floating status pill displayed while AutoWalkController is active,
    /// showing target spot, coordinates, live remaining tiles, and a 1-tap [取消] button.
    /// </summary>
    public sealed class GrindingSpotOverlayControl : UIControl
    {
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private readonly AutoWalkController _autoWalk;

        private bool _bannerVisible;
        private Rectangle _bannerRect;
        private Rectangle _bannerCancelRect;
        private bool _hoveredCancel;
        private bool _pressedInBanner;

        public GrindingSpotOverlayControl(AutoWalkController autoWalk)
        {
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
            return Visible && Status == GameControlStatus.Ready && _bannerVisible && _bannerRect.Contains(point);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            _bannerVisible = _autoWalk.IsActive;
            if (!_bannerVisible)
            {
                _bannerRect = Rectangle.Empty;
                _bannerCancelRect = Rectangle.Empty;
                _hoveredCancel = false;
                _pressedInBanner = false;
                return;
            }

            Point vs = UiScaler.VirtualSize;
            int bannerW = IsMobile ? 396 : 412;
            int bannerH = IsMobile ? 40 : 36;
            int bannerX = Math.Max(UiScaler.SafeInsetLeft + 8, (vs.X - bannerW) / 2);
            int bannerY = IsMobile ? 84 : 68;

            _bannerRect = new Rectangle(bannerX, bannerY, bannerW, bannerH);
            int cancelW = IsMobile ? 64 : 58;
            int cancelH = bannerH - 10;
            _bannerCancelRect = new Rectangle(
                _bannerRect.Right - cancelW - 6,
                _bannerRect.Y + 5,
                cancelW,
                cancelH);

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;
            bool isTopmost = Scene == null || ReferenceEquals(Scene.MouseControl, this) || ReferenceEquals(Scene.MouseHoverControl, this);

            _hoveredCancel = isTopmost && _bannerCancelRect.Contains(pos);

            if (isTopmost && down && !prevDown && _bannerRect.Contains(pos))
            {
                _pressedInBanner = true;
                Scene?.SetMouseInputConsumed();
            }
            else if (_pressedInBanner)
            {
                Scene?.SetMouseInputConsumed();
                if (!down)
                {
                    _pressedInBanner = false;
                    if (_bannerCancelRect.Contains(pos))
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        _autoWalk.Cancel("已手动取消自动寻路。", toast: false);
                    }
                }
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || Status != GameControlStatus.Ready || !_bannerVisible)
                return;

            var sb = GraphicsManager.Instance?.Sprite;
            var pixel = GraphicsManager.Instance?.Pixel;
            if (sb == null || pixel == null)
                return;

            SpriteBatchScope? scope = null;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                scope = new SpriteBatchScope(
                    sb,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    GraphicsManager.GetQualityLinearSamplerState(),
                    transform: UiScaler.SpriteTransform);
            }

            try
            {
                float alpha = Alpha;
                float pulse = 0.55f + 0.45f * MathF.Sin((float)gameTime.TotalGameTime.TotalSeconds * 5f);

                // Ornate obsidian-and-gold pill
                sb.Draw(pixel, new Rectangle(_bannerRect.X + 2, _bannerRect.Y + 3, _bannerRect.Width, _bannerRect.Height), Color.Black * (0.45f * alpha));
                UiDrawHelper.DrawVerticalGradient(sb, _bannerRect, new Color(24, 21, 18, 236) * alpha, new Color(10, 9, 8, 244) * alpha, 8);
                UiDrawHelper.DrawBorder(sb, _bannerRect, OrnateStyle.Gold * ((0.65f + 0.35f * pulse) * alpha), 1);

                // Pulsing emerald/gold compass diamond
                DrawDiamond(sb, pixel, new Point(_bannerRect.X + 16, _bannerRect.Center.Y), 5, new Color(110, 236, 152) * ((0.75f + 0.25f * pulse) * alpha));

                string statusText = _autoWalk.IsComputingPath
                    ? $"正在规划前往「{_autoWalk.TargetLabel}」路线..."
                    : $"前往：{_autoWalk.TargetLabel} ({(int)_autoWalk.TargetTile.X},{(int)_autoWalk.TargetTile.Y}) · 约 {_autoWalk.RemainingTiles} 格";

                var textRect = new Rectangle(_bannerRect.X + 28, _bannerRect.Y, Math.Max(80, _bannerCancelRect.Left - (_bannerRect.X + 28) - 8), _bannerRect.Height);
                float fontSize = OrnateDraw.FitSize(statusText, 13.5f, textRect.Width, 10.5f);
                OrnateDraw.TextLeft(sb, statusText, textRect, fontSize, OrnateStyle.TextLight, alpha, bold: true);

                // Crimson [取消] button
                Color btnTop = _hoveredCancel ? new Color(162, 50, 50, 245) : new Color(118, 36, 36, 236);
                Color btnBot = new Color(66, 18, 18, 245);
                UiDrawHelper.DrawVerticalGradient(sb, _bannerCancelRect, btnTop * alpha, btnBot * alpha, 6);
                UiDrawHelper.DrawBorder(sb, _bannerCancelRect, new Color(236, 114, 114) * (0.95f * alpha), 1);
                OrnateDraw.TextCentered(sb, "取消", _bannerCancelRect, 13f, Color.White, alpha, bold: true);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private static void DrawDiamond(SpriteBatch sb, Texture2D pixel, Point center, int radius, Color color)
        {
            for (int y = -radius; y <= radius; y++)
            {
                int half = radius - Math.Abs(y);
                sb.Draw(pixel, new Rectangle(center.X - half, center.Y + y, half * 2 + 1, 1), color);
            }
        }
    }
}

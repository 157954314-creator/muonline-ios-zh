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

        private const float IconRadius = 24f;
        private static readonly string[] AnimatedDots = { "寻路中.", "寻路中..", "寻路中..." };
        private static readonly string[] ComputingDots = { "规划中.", "规划中..", "规划中..." };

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
            int bannerW = IsMobile ? 268 : 260;
            int bannerH = IsMobile ? 64 : 58;
            int minX = UiScaler.SafeInsetLeft + 8;
            int maxX = Math.Max(minX, vs.X - UiScaler.SafeInsetRight - bannerW - 8);
            int bannerX = Math.Clamp((vs.X - bannerW) / 2, minX, maxX);
            // Centered in the mid-upper screen area (well below top-left HUD icons, cleanly above hero center)
            int bannerY = Math.Clamp((int)(vs.Y * 0.27f) - bannerH / 2, 104, Math.Max(104, vs.Y / 2 - bannerH - 46));

            _bannerRect = new Rectangle(bannerX, bannerY, bannerW, bannerH);
            int cancelW = IsMobile ? 56 : 52;
            int cancelH = IsMobile ? 32 : 28;
            _bannerCancelRect = new Rectangle(
                _bannerRect.Right - cancelW - 10,
                _bannerRect.Y + (bannerH - cancelH) / 2,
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
                float t = (float)gameTime.TotalGameTime.TotalSeconds;
                float pulse = 0.5f + 0.5f * MathF.Sin(t * 4.5f);
                float bobY = MathF.Sin(t * 4.2f) * 2.2f;

                // Soft shadow & dark ornate translucent badge
                sb.Draw(pixel, new Rectangle(_bannerRect.X + 3, _bannerRect.Y + 4, _bannerRect.Width, _bannerRect.Height), Color.Black * (0.48f * alpha));
                UiDrawHelper.DrawVerticalGradient(sb, _bannerRect, new Color(26, 22, 18, 228) * alpha, new Color(11, 10, 9, 238) * alpha, 10);
                UiDrawHelper.DrawBorder(sb, _bannerRect, OrnateStyle.Gold * ((0.55f + 0.40f * pulse) * alpha), 1);

                // Subtle top gold highlight line
                sb.Draw(pixel, new Rectangle(_bannerRect.X + 10, _bannerRect.Y + 1, _bannerRect.Width - 20, 1), new Color(255, 226, 148) * ((0.35f + 0.35f * pulse) * alpha));

                // Left animated compass/sigil icon
                var iconCenter = new Vector2(_bannerRect.X + 34f, _bannerRect.Center.Y);
                DrawAnimatedPathingIcon(sb, pixel, iconCenter, t, pulse, bobY, alpha);

                // Center animated "寻路中..." title + compact destination & remaining distance
                int textLeft = _bannerRect.X + 66;
                int textWidth = Math.Max(76, _bannerCancelRect.Left - textLeft - 8);
                int dotIdx = (int)(t / 0.45f) % 3;
                string titleText = _autoWalk.IsComputingPath ? ComputingDots[dotIdx] : AnimatedDots[dotIdx];

                var titleRect = new Rectangle(textLeft, _bannerRect.Y + 7, textWidth, _bannerRect.Height / 2 - 4);
                OrnateDraw.TextLeft(sb, titleText, titleRect, IsMobile ? 16.5f : 15.5f, new Color(255, 226, 138), alpha, bold: true);

                // Flowing emerald chevrons next to "寻路中..."
                int chevronX = textLeft + (IsMobile ? 74 : 68);
                int chevronY = titleRect.Center.Y;
                if (chevronX + 28 < _bannerCancelRect.Left - 4)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float phase = ((t * 3.0f) - i * 0.35f) % 1.2f;
                        if (phase < 0f) phase += 1.2f;
                        float glow = phase < 0.6f ? (phase / 0.6f) : Math.Max(0f, 1f - (phase - 0.6f) / 0.6f);
                        Color chevronColor = Color.Lerp(new Color(110, 210, 145), new Color(255, 236, 160), glow) * ((0.28f + 0.72f * glow) * alpha);
                        DrawChevron(sb, pixel, chevronX + i * 8, chevronY, chevronColor);
                    }
                }

                string subText = _autoWalk.IsComputingPath
                    ? _autoWalk.TargetLabel
                    : $"{_autoWalk.TargetLabel} · {_autoWalk.RemainingTiles}格";
                var subRect = new Rectangle(textLeft, _bannerRect.Y + _bannerRect.Height / 2 - 1, textWidth, _bannerRect.Height / 2 - 5);
                float subFontSize = OrnateDraw.FitSize(subText, IsMobile ? 12.2f : 11.5f, subRect.Width, 9.5f);
                OrnateDraw.TextLeft(sb, subText, subRect, subFontSize, new Color(206, 218, 206), alpha * 0.92f, bold: false);

                // Compact crimson [取消] button
                Color btnTop = _hoveredCancel ? new Color(168, 52, 52, 245) : new Color(122, 38, 38, 232);
                Color btnBot = new Color(68, 18, 18, 242);
                UiDrawHelper.DrawVerticalGradient(sb, _bannerCancelRect, btnTop * alpha, btnBot * alpha, 6);
                UiDrawHelper.DrawBorder(sb, _bannerCancelRect, new Color(236, 118, 118) * (0.92f * alpha), 1);
                OrnateDraw.TextCentered(sb, "取消", _bannerCancelRect, IsMobile ? 13f : 12f, Color.White, alpha, bold: true);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private static void DrawAnimatedPathingIcon(SpriteBatch sb, Texture2D pixel, Vector2 center, float t, float pulse, float bobY, float alpha)
        {
            // Expanding radar ripple ring (every 1.4s)
            float rippleT = (t % 1.4f) / 1.4f;
            float rippleRadius = 14f + rippleT * 13f;
            float rippleAlpha = (1f - rippleT) * 0.55f * alpha;
            DrawCircleOutline(sb, pixel, center, rippleRadius, new Color(110, 236, 152) * rippleAlpha);

            // Rotating ornate golden sigil halo
            Texture2D? sigil = OrnateAssets.LoadingSigil;
            if (sigil != null)
            {
                float scale = (IconRadius * 2.15f) / Math.Max(sigil.Width, sigil.Height);
                sb.Draw(
                    sigil,
                    center,
                    null,
                    new Color(255, 224, 136) * ((0.68f + 0.32f * pulse) * alpha),
                    t * 1.35f,
                    new Vector2(sigil.Width * 0.5f, sigil.Height * 0.5f),
                    scale,
                    SpriteEffects.None,
                    0f);
            }
            else
            {
                DrawCircleOutline(sb, pixel, center, 19f, OrnateStyle.Gold * ((0.55f + 0.35f * pulse) * alpha));
            }

            // Center bobbing map/compass emblem inside gold orb ring
            var emblemCenter = new Vector2(center.X, center.Y + bobY);
            Texture2D? mapEmblem = OrnateAssets.Emblem("hud_map");
            if (mapEmblem != null)
            {
                float emblemScale = 28f / Math.Max(mapEmblem.Width, mapEmblem.Height);
                sb.Draw(
                    mapEmblem,
                    emblemCenter,
                    null,
                    Color.White * (0.96f * alpha),
                    MathF.Sin(t * 2.4f) * 0.12f,
                    new Vector2(mapEmblem.Width * 0.5f, mapEmblem.Height * 0.5f),
                    emblemScale,
                    SpriteEffects.None,
                    0f);
            }
            else
            {
                DrawDiamond(sb, pixel, new Point((int)emblemCenter.X, (int)emblemCenter.Y), 7, new Color(110, 236, 152) * ((0.80f + 0.20f * pulse) * alpha));
            }

            Texture2D? orbRing = OrnateAssets.Get("Hud/orb_ring");
            if (orbRing != null)
            {
                float ringScale = 34f / Math.Max(orbRing.Width, orbRing.Height);
                sb.Draw(
                    orbRing,
                    emblemCenter,
                    null,
                    new Color(255, 230, 165) * ((0.82f + 0.18f * pulse) * alpha),
                    0f,
                    new Vector2(orbRing.Width * 0.5f, orbRing.Height * 0.5f),
                    ringScale,
                    SpriteEffects.None,
                    0f);
            }
        }

        private static void DrawCircleOutline(SpriteBatch sb, Texture2D pixel, Vector2 center, float radius, Color color)
        {
            const int segments = 24;
            for (int i = 0; i < segments; i++)
            {
                float a = (MathF.Tau * i) / segments;
                int px = (int)MathF.Round(center.X + MathF.Cos(a) * radius);
                int py = (int)MathF.Round(center.Y + MathF.Sin(a) * radius);
                sb.Draw(pixel, new Rectangle(px, py, 2, 2), color);
            }
        }

        private static void DrawChevron(SpriteBatch sb, Texture2D pixel, int x, int centerY, Color color)
        {
            sb.Draw(pixel, new Rectangle(x, centerY - 4, 2, 2), color);
            sb.Draw(pixel, new Rectangle(x + 2, centerY - 2, 2, 2), color);
            sb.Draw(pixel, new Rectangle(x + 4, centerY, 2, 2), color);
            sb.Draw(pixel, new Rectangle(x + 2, centerY + 2, 2, 2), color);
            sb.Draw(pixel, new Rectangle(x, centerY + 4, 2, 2), color);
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

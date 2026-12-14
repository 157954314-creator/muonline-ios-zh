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
    /// Borderless floating animated "寻路中" indicator (Plan 2: Winged Marching Boots + Flowing Calligraphy)
    /// displayed in the mid-upper screen while AutoWalkController is active, with live distance and a round × cancel button.
    /// </summary>
    public sealed class GrindingSpotOverlayControl : UIControl
    {
        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private readonly AutoWalkController _autoWalk;

        private const string AtlasPath = "Hud/Dark/pathing_calligraphy";
        private const string BootsPath = "Glyphs/boots";
        private const string WingsPath = "Glyphs/wings";
        private const string GemGreenPath = "Glyphs/gem_green";

        private const int AtlasCell = 128;
        private static readonly Rectangle CellXun = new(0, 0, AtlasCell, AtlasCell);
        private static readonly Rectangle CellLu = new(AtlasCell, 0, AtlasCell, AtlasCell);
        private static readonly Rectangle CellZhong = new(AtlasCell * 2, 0, AtlasCell, AtlasCell);
        private static readonly Rectangle CellGui = new(AtlasCell * 3, 0, AtlasCell, AtlasCell);
        private static readonly Rectangle CellHua = new(AtlasCell * 4, 0, AtlasCell, AtlasCell);

        private static readonly Rectangle CellGlowOrb = new(0, AtlasCell, AtlasCell, AtlasCell);
        private static readonly Rectangle CellSparkle = new(AtlasCell, AtlasCell, AtlasCell, AtlasCell);
        private static readonly Rectangle CellRippleRing = new(AtlasCell * 2, AtlasCell, AtlasCell, AtlasCell);
        private static readonly Rectangle CellRibbonDot = new(AtlasCell * 3, AtlasCell, AtlasCell, AtlasCell);

        private bool _bannerVisible;
        private Vector2 _anchorCenter;
        private Rectangle _cancelDrawRect;
        private Rectangle _cancelHitRect;
        private bool _hoveredCancel;
        private bool _pressedCancel;
        private string _cachedSubText = string.Empty;
        private float _cachedSubFontSize = 13f;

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
            // Borderless floating indicator: only intercept touch/clicks on the sleek × cancel medallion.
            return Visible && Status == GameControlStatus.Ready && _bannerVisible && _cancelHitRect.Contains(point);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible || Status != GameControlStatus.Ready)
                return;

            _bannerVisible = _autoWalk.IsActive;
            if (!_bannerVisible)
            {
                _cancelDrawRect = Rectangle.Empty;
                _cancelHitRect = Rectangle.Empty;
                _hoveredCancel = false;
                _pressedCancel = false;
                return;
            }

            // Warm up all textures lazily on first active frame
            _ = OrnateAssets.Get(AtlasPath);
            _ = OrnateAssets.Get(BootsPath);
            _ = OrnateAssets.Get(WingsPath);
            _ = OrnateAssets.Get(GemGreenPath);
            _ = OrnateAssets.Close;

            Point vs = UiScaler.VirtualSize;
            float centerX = vs.X * 0.5f;
            float minY = 104f;
            float maxY = Math.Max(minY, vs.Y * 0.5f - 96f);
            float centerY = Math.Clamp(vs.Y * 0.25f, minY, maxY);
            _anchorCenter = new Vector2(centerX, centerY);

            _cachedSubText = _autoWalk.IsComputingPath
                ? _autoWalk.TargetLabel
                : $"{_autoWalk.TargetLabel} · {_autoWalk.RemainingTiles}格";
            float maxSubWidth = IsMobile ? 250f : 240f;
            _cachedSubFontSize = OrnateDraw.FitSize(_cachedSubText, IsMobile ? 13.5f : 12.8f, maxSubWidth, 10f);
            Vector2 subMeasured = OrnateDraw.Measure(_cachedSubText, _cachedSubFontSize);

            int closeSize = IsMobile ? 24 : 21;
            float subY = _anchorCenter.Y + (IsMobile ? 35f : 32f);
            float subCenterX = _anchorCenter.X - (closeSize * 0.5f + 4f);
            float closeCenterX = subCenterX + subMeasured.X * 0.5f + closeSize * 0.5f + 9f;

            _cancelDrawRect = new Rectangle(
                (int)MathF.Round(closeCenterX - closeSize * 0.5f),
                (int)MathF.Round(subY - closeSize * 0.5f),
                closeSize,
                closeSize);

            int hitPad = IsMobile ? 10 : 6;
            _cancelHitRect = new Rectangle(
                _cancelDrawRect.X - hitPad,
                _cancelDrawRect.Y - hitPad,
                _cancelDrawRect.Width + hitPad * 2,
                _cancelDrawRect.Height + hitPad * 2);

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;
            bool down = mouse.LeftButton == ButtonState.Pressed;
            bool prevDown = prev.LeftButton == ButtonState.Pressed;
            bool isTopmost = Scene == null || ReferenceEquals(Scene.MouseControl, this) || ReferenceEquals(Scene.MouseHoverControl, this);

            _hoveredCancel = isTopmost && _cancelHitRect.Contains(pos);

            if (isTopmost && down && !prevDown && _cancelHitRect.Contains(pos))
            {
                _pressedCancel = true;
                Scene?.SetMouseInputConsumed();
            }
            else if (_pressedCancel)
            {
                Scene?.SetMouseInputConsumed();
                if (!down)
                {
                    _pressedCancel = false;
                    if (_cancelHitRect.Contains(pos))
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
            if (sb == null)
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
                // Seamless 1.54s walking rhythm (~2 steps per cycle, matching preview GIF)
                float phase = (t / 1.54f) % 1f;
                float ang = phase * MathF.Tau;
                float uiScale = IsMobile ? 1.06f : 1.0f;

                Texture2D? atlas = OrnateAssets.Get(AtlasPath);
                Texture2D? boots = OrnateAssets.Get(BootsPath);
                Texture2D? wings = OrnateAssets.Get(WingsPath);
                Texture2D? gemGreen = OrnateAssets.Get(GemGreenPath);
                Texture2D? closeTex = OrnateAssets.Close;

                Vector2 center = _anchorCenter;

                // 1. Soft borderless dark ambient shadow feather behind floating emblem+text (NO box, NO border)
                if (atlas != null)
                {
                    DrawAtlasCentered(
                        sb, atlas, CellGlowOrb,
                        new Vector2(center.X, center.Y + 6f * uiScale),
                        scaleX: 2.85f * uiScale, scaleY: 1.08f * uiScale,
                        rotation: 0f,
                        color: new Color(8, 6, 4) * (0.56f * alpha));
                }

                // Anchor positions relative to center (scaled faithfully from Plan 2 composition)
                var iconPos = new Vector2(center.X - 96f * uiScale, center.Y - 4f * uiScale);
                float auraPulse = 0.72f + 0.28f * MathF.Sin(ang * 2f);

                // 2. Warm golden aura behind the marching winged boots
                if (atlas != null)
                {
                    DrawAtlasCentered(
                        sb, atlas, CellGlowOrb,
                        iconPos,
                        scaleX: 0.92f * uiScale, scaleY: 0.72f * uiScale,
                        rotation: 0f,
                        color: new Color(255, 206, 84) * (0.34f * auraPulse * alpha));
                }

                // 3. Flapping golden wings behind the boots (left & right wing split)
                float flap = MathF.Sin(ang * 2f);
                if (wings != null)
                {
                    int halfW = wings.Width / 2;
                    var leftWingSrc = new Rectangle(0, 0, halfW + 2, wings.Height);
                    var rightWingSrc = new Rectangle(Math.Max(0, halfW - 2), 0, wings.Width - Math.Max(0, halfW - 2), wings.Height);
                    float wScale = (40f * uiScale) / Math.Max(1, wings.Height);
                    float wingRot = (10f + flap * 15f) * (MathF.PI / 180f);
                    float wingScaleY = wScale * (0.94f + 0.08f * flap);

                    DrawTexPartCentered(
                        sb, wings, leftWingSrc,
                        new Vector2(iconPos.X - 15f * uiScale, iconPos.Y - 7f * uiScale + flap * 1.8f * uiScale),
                        wScale, wingScaleY, -wingRot,
                        new Color(255, 242, 214) * (0.96f * alpha));

                    DrawTexPartCentered(
                        sb, wings, rightWingSrc,
                        new Vector2(iconPos.X + 15f * uiScale, iconPos.Y - 7f * uiScale + flap * 1.8f * uiScale),
                        wScale, wingScaleY, wingRot,
                        new Color(255, 242, 214) * (0.96f * alpha));
                }

                // 4. Marching boots: left & right boots alternate stepping up & tilting with soft landing ripples
                float stepL = MathF.Max(0f, MathF.Sin(ang * 2f));
                float stepR = MathF.Max(0f, MathF.Sin(ang * 2f + MathF.PI));
                float bootOffsetX = 9.2f * uiScale;

                if (atlas != null)
                {
                    DrawFootstepRipple(sb, atlas, new Vector2(iconPos.X - bootOffsetX, iconPos.Y + 18f * uiScale), stepL, uiScale, alpha);
                    DrawFootstepRipple(sb, atlas, new Vector2(iconPos.X + bootOffsetX, iconPos.Y + 18f * uiScale), stepR, uiScale, alpha);
                }

                if (boots != null)
                {
                    int halfB = boots.Width / 2;
                    var leftBootSrc = new Rectangle(0, 0, halfB, boots.Height);
                    var rightBootSrc = new Rectangle(halfB, 0, boots.Width - halfB, boots.Height);
                    float bScale = (36f * uiScale) / Math.Max(1, boots.Height);

                    float leftRot = -(stepL * 18f - 4f) * (MathF.PI / 180f);
                    float rightRot = (stepR * 18f - 4f) * (MathF.PI / 180f);

                    DrawTexPartCentered(
                        sb, boots, leftBootSrc,
                        new Vector2(iconPos.X - bootOffsetX, iconPos.Y + (1.5f - stepL * 8.2f) * uiScale),
                        bScale, bScale, leftRot,
                        Color.White * alpha);

                    DrawTexPartCentered(
                        sb, boots, rightBootSrc,
                        new Vector2(iconPos.X + bootOffsetX, iconPos.Y + (1.5f - stepR * 8.2f) * uiScale),
                        bScale, bScale, rightRot,
                        Color.White * alpha);
                }

                // 5. Flowing golden wind-trail ribbon sweeping smoothly from boots underneath "寻 路 中"
                if (atlas != null)
                {
                    const int ribbonSteps = 26;
                    for (int k = 0; k < ribbonSteps; k++)
                    {
                        float u = k / (float)(ribbonSteps - 1);
                        float fade = MathF.Sin(u * MathF.PI);
                        float rx = iconPos.X + (12f + u * 194f) * uiScale;
                        float ry = center.Y + (11f + MathF.Sin(u * MathF.Tau * 1.4f - ang * 2f) * 5.6f - u * 4.2f) * uiScale;
                        float rScale = (0.045f + 0.075f * fade) * uiScale;
                        DrawAtlasCentered(
                            sb, atlas, CellRibbonDot,
                            new Vector2(rx, ry),
                            rScale, rScale * 0.72f, 0f,
                            new Color(255, 222, 122) * (0.48f * fade * alpha));
                    }
                }

                // 6. Flowing ZhiMangXing gold calligraphy "寻 路 中" (or "规 划 中" while computing path)
                if (atlas != null)
                {
                    Rectangle g0 = _autoWalk.IsComputingPath ? CellGui : CellXun;
                    Rectangle g1 = _autoWalk.IsComputingPath ? CellHua : CellLu;
                    Rectangle g2 = CellZhong;
                    ReadOnlySpan<Rectangle> glyphs = stackalloc Rectangle[] { g0, g1, g2 };
                    ReadOnlySpan<float> gxOffsets = stackalloc float[] { -36f, 10f, 54f };
                    ReadOnlySpan<float> gyOffsets = stackalloc float[] { -6f, -10f, -4f };
                    ReadOnlySpan<float> baseRotsDeg = stackalloc float[] { 6.0f, -3.0f, -5.0f };
                    ReadOnlySpan<float> baseScales = stackalloc float[] { 0.45f, 0.42f, 0.40f };

                    float shimmerCursor = phase * 2.2f - 0.3f;
                    for (int ci = 0; ci < 3; ci++)
                    {
                        float wt = ang * 2f - ci * 1.15f;
                        float s = MathF.Sin(wt);
                        float hop = MathF.Pow(MathF.Max(0f, s), 1.25f);
                        float rotRad = (baseRotsDeg[ci] - s * 7.0f) * (MathF.PI / 180f);
                        float scX = baseScales[ci] * (1.0f - 0.04f * hop) * uiScale;
                        float scY = baseScales[ci] * (1.0f + 0.06f * hop) * uiScale;

                        float distGleam = MathF.Abs((shimmerCursor - ci * 0.42f) - 0.5f);
                        float gleam = distGleam < 0.35f ? (1f - distGleam / 0.35f) : 0f;
                        Color tint = Color.Lerp(Color.White, new Color(255, 252, 232), gleam * 0.65f) * alpha;

                        var pos = new Vector2(
                            center.X + gxOffsets[ci] * uiScale,
                            center.Y + (gyOffsets[ci] - hop * 8.2f) * uiScale);

                        // Subtle warm additive-like glow pulse behind each hopping character
                        if (gleam > 0.05f)
                        {
                            DrawAtlasCentered(
                                sb, atlas, CellGlowOrb, pos,
                                0.44f * uiScale, 0.44f * uiScale, 0f,
                                new Color(255, 234, 150) * (0.28f * gleam * alpha));
                        }

                        DrawAtlasCentered(sb, atlas, glyphs[ci], pos, scX, scY, rotRad, tint);
                    }
                }
                else
                {
                    // Graceful fallback on very first frame before embedded atlas finishes loading
                    string fallback = _autoWalk.IsComputingPath ? "规划中..." : "寻路中...";
                    DrawOutlinedCenteredText(sb, fallback, new Vector2(center.X + 8f * uiScale, center.Y - 6f * uiScale), 20f * uiScale, new Color(255, 228, 138), alpha, bold: true);
                }

                // 7. Three luminous bouncing emerald jewel trail dots after "中"
                if (gemGreen != null)
                {
                    float baseGemX = center.X + 90f * uiScale;
                    float baseGemY = center.Y + 2f * uiScale;
                    float gemBaseScale = (16f * uiScale) / Math.Max(1, Math.Max(gemGreen.Width, gemGreen.Height));

                    for (int di = 0; di < 3; di++)
                    {
                        float dt = ang * 2f - (3.0f + di * 0.6f);
                        float dhop = MathF.Pow(MathF.Max(0f, MathF.Sin(dt)), 1.4f);
                        var gpos = new Vector2(baseGemX + di * 13.5f * uiScale, baseGemY - dhop * 7.5f * uiScale);

                        if (atlas != null)
                        {
                            DrawAtlasCentered(
                                sb, atlas, CellGlowOrb, gpos,
                                (0.20f + 0.08f * dhop) * uiScale,
                                (0.20f + 0.08f * dhop) * uiScale,
                                0f,
                                new Color(110, 255, 175) * ((0.28f + 0.48f * dhop) * alpha));
                        }

                        float gsc = gemBaseScale * (0.85f + 0.36f * dhop);
                        DrawTexPartCentered(
                            sb, gemGreen, new Rectangle(0, 0, gemGreen.Width, gemGreen.Height),
                            gpos, gsc, gsc, 0f,
                            Color.White * ((0.70f + 0.30f * dhop) * alpha));
                    }
                }

                // 8. Drifting 4-point star sparkles along the trail
                if (atlas != null)
                {
                    for (int si = 0; si < 5; si++)
                    {
                        float sp = (phase + si * 0.2f) % 1f;
                        float sa = MathF.Sin(sp * MathF.PI);
                        float sx = iconPos.X + (14f + sp * 176f) * uiScale;
                        float sy = center.Y + (8f + MathF.Sin(sp * MathF.Tau * 2f + si) * 8.5f - sp * 8.5f) * uiScale;
                        float sScale = (0.075f + 0.085f * sa) * uiScale;
                        Color sCol = (si % 2 == 0)
                            ? new Color(255, 240, 158) * (0.88f * sa * alpha)
                            : new Color(132, 252, 186) * (0.84f * sa * alpha);
                        DrawAtlasCentered(sb, atlas, CellSparkle, new Vector2(sx, sy), sScale, sScale, sp * 1.4f, sCol);
                    }
                }

                // 9. Borderless floating subtitle + sleek round ornate close medallion × (NO red rectangle!)
                int closeSize = _cancelDrawRect.Width;
                float subCenterX = center.X - (closeSize * 0.5f + 4f);
                float subY = _cancelDrawRect.Center.Y;
                DrawOutlinedCenteredText(
                    sb,
                    _cachedSubText,
                    new Vector2(subCenterX, subY),
                    _cachedSubFontSize,
                    new Color(234, 242, 228),
                    alpha * 0.96f,
                    bold: false);

                if (closeTex != null)
                {
                    float btnScaleMul = _pressedCancel ? 0.90f : (_hoveredCancel ? 1.12f : 1.0f);
                    float cScale = (closeSize * btnScaleMul) / Math.Max(1, Math.Max(closeTex.Width, closeTex.Height));
                    Color cTint = _hoveredCancel ? Color.White : new Color(242, 232, 224);
                    DrawTexPartCentered(
                        sb, closeTex, new Rectangle(0, 0, closeTex.Width, closeTex.Height),
                        new Vector2(_cancelDrawRect.Center.X, _cancelDrawRect.Center.Y),
                        cScale, cScale, 0f,
                        cTint * (0.95f * alpha));
                }
                else
                {
                    DrawOutlinedCenteredText(
                        sb, "×",
                        new Vector2(_cancelDrawRect.Center.X, _cancelDrawRect.Center.Y),
                        15f, _hoveredCancel ? new Color(255, 130, 130) : new Color(255, 210, 160), alpha, bold: true);
                }
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private static void DrawFootstepRipple(SpriteBatch sb, Texture2D atlas, Vector2 footPos, float stepVal, float uiScale, float alpha)
        {
            if (stepVal >= 0.40f)
                return;

            float rip = 1f - (stepVal / 0.40f);
            float rScaleX = (0.18f + (1f - rip) * 0.18f) * uiScale;
            float rScaleY = (0.14f + (1f - rip) * 0.10f) * uiScale;
            DrawAtlasCentered(
                sb, atlas, CellRippleRing,
                footPos,
                rScaleX, rScaleY, 0f,
                new Color(255, 226, 130) * (0.58f * rip * alpha));
        }

        private static void DrawAtlasCentered(
            SpriteBatch sb, Texture2D atlas, Rectangle src, Vector2 center,
            float scaleX, float scaleY, float rotation, Color color)
        {
            sb.Draw(
                atlas,
                center,
                src,
                color,
                rotation,
                new Vector2(src.Width * 0.5f, src.Height * 0.5f),
                new Vector2(scaleX, scaleY),
                SpriteEffects.None,
                0f);
        }

        private static void DrawTexPartCentered(
            SpriteBatch sb, Texture2D tex, Rectangle src, Vector2 center,
            float scaleX, float scaleY, float rotation, Color color)
        {
            sb.Draw(
                tex,
                center,
                src,
                color,
                rotation,
                new Vector2(src.Width * 0.5f, src.Height * 0.5f),
                new Vector2(scaleX, scaleY),
                SpriteEffects.None,
                0f);
        }

        private static void DrawOutlinedCenteredText(
            SpriteBatch sb, string text, Vector2 center, float size, Color color, float alpha, bool bold)
        {
            if (string.IsNullOrEmpty(text))
                return;

            SpriteFont font = GraphicsManager.GetUiFont(size, out float scale);
            if (font == null)
                return;

            Vector2 measured = font.MeasureString(text) * scale;
            Vector2 pos = UiScaler.SnapToPixel(new Vector2(center.X - measured.X * 0.5f, center.Y - measured.Y * 0.5f));
            float p = UiScaler.InverseScale;
            Color stroke = new Color(10, 8, 6) * (0.90f * alpha);

            sb.DrawString(font, text, pos + new Vector2(p, p * 2f), Color.Black * (0.78f * alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos + new Vector2(-p, 0f), stroke, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos + new Vector2(p, 0f), stroke, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos + new Vector2(0f, -p), stroke, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos + new Vector2(0f, p), stroke, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);

            sb.DrawString(font, text, pos, color * alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            if (bold)
                sb.DrawString(font, text, pos + new Vector2(p, 0f), color * (0.85f * alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}

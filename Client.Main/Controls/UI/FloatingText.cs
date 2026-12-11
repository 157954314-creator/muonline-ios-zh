// GameScene.cs
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;

namespace Client.Main.Controls.UI
{
    /// <summary>
    /// Represents a single on-screen floating text notification.
    /// </summary>
    public class FloatingText : UIControl
    {
        // ──────────────────────────── Fields ────────────────────────────
        public string Text { get; }
        public Color TextColor { get; }

        private readonly SpriteFont _font;
        private readonly Vector2 _rawSize;
        private Vector2 _center;
        private float _alpha = 1f;

        /// <summary>
        /// Timestamp when this instance was created (seconds since game start).
        /// </summary>
        public float CreationTime { get; }

        // ────────────────────────── Tuning Constants ──────────────────────────
        private const float FONT_SIZE = 11.5f;
        private const float FADE_IN_SECONDS = 0.25f;
        private const float HOLD_SECONDS = 4.5f;
        private const float FADE_OUT_SECONDS = 0.75f;
        private const float TOTAL_LIFETIME_SECONDS = FADE_IN_SECONDS + HOLD_SECONDS + FADE_OUT_SECONDS;
        private const int BACKGROUND_PADDING_X = 14;
        private const int BACKGROUND_PADDING_Y = 3;
        private const int FADE_EDGE_WIDTH = 34;

        private static readonly Color GoldenNoticeColor = new(255, 222, 134);
        private static readonly Color GuildNoticeColor = new(132, 246, 212);
        private static readonly Color NoticeBgCenter = new(10, 12, 18, 136);
        private static readonly Color NoticeGoldRim = new(218, 182, 108, 62);
        private static readonly Color NoticeCyanRim = new(108, 224, 192, 62);

        private readonly float _fontScale;
        private float _slideOffsetY;

        // ─────────────────────────── Constructors ───────────────────────────
        public FloatingText(string text, Color color, Vector2 spawnCenter, float creationTime)
        {
            Text = text ?? string.Empty;
            TextColor = color;
            _font = GraphicsManager.GetUiFont(FONT_SIZE, out _fontScale)
                           ?? GraphicsManager.Instance.Font
                           ?? throw new InvalidOperationException("SpriteFont is missing.");
            CreationTime = creationTime;

            _rawSize = _font.MeasureString(Text);
            ControlSize = new Point(
                (int)MathF.Ceiling(_rawSize.X * _fontScale) + BACKGROUND_PADDING_X * 2 + 12,
                (int)MathF.Ceiling(_rawSize.Y * _fontScale) + BACKGROUND_PADDING_Y * 2);
            ViewSize = ControlSize;

            _center = spawnCenter;
            _alpha = 0f;
            _slideOffsetY = -4f;
            UpdatePosition();

            Interactive = false;
            Visible = true;
        }

        // ────────────────────────── Public API ───────────────────────────
        /// <summary>
        /// Updates the horizontal center for layout in NotificationManager.
        /// </summary>
        internal void SetCenterX(float newCenterX)
        {
            _center.X = newCenterX;
            UpdatePosition();
        }

        /// <summary>
        /// Updates the vertical center for layout in NotificationManager.
        /// </summary>
        internal void SetCenterY(float newCenterY)
        {
            _center.Y = newCenterY;
            UpdatePosition();
        }

        /// <summary>
        /// Moves the text up or down by the given delta.
        /// </summary>
        public void MoveUp(float deltaY)
        {
            _center.Y += deltaY;
            UpdatePosition();
        }

        private void UpdatePosition()
        {
            X = (int)(_center.X - ControlSize.X * 0.5f);
            Y = (int)(_center.Y - ControlSize.Y * 0.5f);
        }

        public float ScaledHeight => ControlSize.Y;

        // ─────────────────────────── Overrides ───────────────────────────
        public override void Update(GameTime gameTime)
        {
            if (!Visible) return;

            float elapsed = MathF.Max(0f, (float)gameTime.TotalGameTime.TotalSeconds - CreationTime);
            if (elapsed >= TOTAL_LIFETIME_SECONDS)
            {
                _alpha = 0f;
                Visible = false;
                return;
            }

            if (elapsed < FADE_IN_SECONDS)
            {
                float t = elapsed / FADE_IN_SECONDS;
                float ease = t * (2f - t);
                _alpha = ease;
                _slideOffsetY = -4f * (1f - ease);
            }
            else if (elapsed <= FADE_IN_SECONDS + HOLD_SECONDS)
            {
                _slideOffsetY = 0f;
                _alpha = IsGoldenNotice
                    ? 0.90f + 0.10f * MathF.Sin((elapsed - FADE_IN_SECONDS) * 4.2f)
                    : 1f;
            }
            else
            {
                float t = (elapsed - FADE_IN_SECONDS - HOLD_SECONDS) / FADE_OUT_SECONDS;
                _alpha = MathHelper.Clamp(1f - t, 0f, 1f);
                _slideOffsetY = -3f * t;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible || _alpha <= 0.01f || string.IsNullOrEmpty(Text)) return;

            var spriteBatch = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;

            Vector2 scaledSize = _rawSize * _fontScale;
            const int pipGap = 10;
            float totalContentW = scaledSize.X + pipGap;
            Vector2 center = new(_center.X, _center.Y + _slideOffsetY);
            Vector2 contentOrigin = new(center.X - totalContentW * 0.5f, center.Y - scaledSize.Y * 0.5f);
            float opticalY = Localization.Loc.IsChinese ? -scaledSize.Y * 0.08f : 0f;
            Vector2 drawPos = UiScaler.SnapToPixel(new Vector2(contentOrigin.X + pipGap, contentOrigin.Y + opticalY));

            if (pixel != null)
            {
                int coreX = (int)MathF.Floor(contentOrigin.X) - BACKGROUND_PADDING_X;
                int coreY = (int)MathF.Floor(contentOrigin.Y) - BACKGROUND_PADDING_Y;
                int coreW = (int)MathF.Ceiling(totalContentW) + BACKGROUND_PADDING_X * 2;
                int coreH = (int)MathF.Ceiling(scaledSize.Y) + BACKGROUND_PADDING_Y * 2;

                // Slim translucent obsidian whisper ribbon with wide tapered fade-out wings
                Color bgCenter = NoticeBgCenter * _alpha;
                var coreRect = new Rectangle(coreX, coreY, coreW, coreH);
                spriteBatch.Draw(pixel, coreRect, bgCenter);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(coreX - FADE_EDGE_WIDTH, coreY, FADE_EDGE_WIDTH, coreH),
                    Color.Transparent, bgCenter, 8);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(coreX + coreW, coreY, FADE_EDGE_WIDTH, coreH),
                    bgCenter, Color.Transparent, 8);

                // Ultra-delicate 1px tapered antique-gold top/bottom shimmer hairlines
                Color rim = (IsGoldenNotice ? NoticeGoldRim : NoticeCyanRim) * _alpha;
                spriteBatch.Draw(pixel, new Rectangle(coreX, coreY, coreW, 1), rim);
                spriteBatch.Draw(pixel, new Rectangle(coreX, coreY + coreH - 1, coreW, 1), rim);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(coreX - FADE_EDGE_WIDTH, coreY, FADE_EDGE_WIDTH, 1), Color.Transparent, rim, 6);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(coreX + coreW, coreY, FADE_EDGE_WIDTH, 1), rim, Color.Transparent, 6);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(coreX - FADE_EDGE_WIDTH, coreY + coreH - 1, FADE_EDGE_WIDTH, 1), Color.Transparent, rim, 6);
                UiDrawHelper.DrawHorizontalGradient(spriteBatch,
                    new Rectangle(coreX + coreW, coreY + coreH - 1, FADE_EDGE_WIDTH, 1), rim, Color.Transparent, 6);

                // Tiny antique-gold diamond accent pip before the notice text
                int pipX = (int)MathF.Round(contentOrigin.X + 2f);
                int pipY = (int)MathF.Round(center.Y);
                Color pipCol = (IsGoldenNotice ? GoldenNoticeColor : GuildNoticeColor) * (0.9f * _alpha);
                spriteBatch.Draw(pixel, new Rectangle(pipX, pipY - 2, 1, 5), pipCol);
                spriteBatch.Draw(pixel, new Rectangle(pipX - 2, pipY, 5, 1), pipCol);
                spriteBatch.Draw(pixel, new Rectangle(pipX - 1, pipY - 1, 3, 3), pipCol);
            }

            float px = UiScaler.InverseScale;
            Color shadowColor = Color.Black * (0.88f * _alpha);
            Color textColor = (IsGoldenNotice ? GoldenNoticeColor : GuildNoticeColor) * _alpha;

            // Crisp 1px shadow for sharp readability on bright maps (e.g. Devias snow)
            spriteBatch.DrawString(_font, Text, drawPos + new Vector2(px, px), shadowColor, 0f, Vector2.Zero, _fontScale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, Text, drawPos, textColor, 0f, Vector2.Zero, _fontScale, SpriteEffects.None, 0f);
        }

        private bool IsGoldenNotice =>
            TextColor.R == Color.Goldenrod.R &&
            TextColor.G == Color.Goldenrod.G &&
            TextColor.B == Color.Goldenrod.B;
    }
}

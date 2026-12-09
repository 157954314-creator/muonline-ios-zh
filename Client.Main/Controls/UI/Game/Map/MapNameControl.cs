using System;
using System.Text;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Ornate;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Map
{
    /// <summary>
    /// S6-inspired translucent map title shown briefly upon entering/warping to a map:
    /// soft tapered mist backdrop, expanding antique-gold hairlines, spaced calligraphic title,
    /// and smooth fade-in / hold / fade-out choreography.
    /// </summary>
    public class MapNameControl : GameControl
    {
        private const float FadeInSeconds = 0.45f;
        private const float HoldSeconds = 1.90f;
        private const float FadeOutSeconds = 0.85f;
        private const float TotalSeconds = FadeInSeconds + HoldSeconds + FadeOutSeconds;

        private const int BaseTopY = 122;
        private const int BandHeight = 52;
        private const float TitleFontSize = 24f;

        private static readonly Color TitleGold = new(248, 224, 152);
        private static readonly Color HairlineGold = new(226, 186, 102);
        private static readonly Color DiamondBright = new(255, 236, 178);

        private float _displayTimer = TotalSeconds;
        private float _revealProgress;
        private string _text = string.Empty;
        private string _displayText = string.Empty;

        public MapNameControl()
        {
            AutoViewSize = false;
            ViewSize = new Point(UiScaler.VirtualSize.X, UiScaler.VirtualSize.Y);
            Interactive = false;
            Visible = false;
            Alpha = 0f;
        }

        public string LabelText
        {
            get => _text;
            set
            {
                _text = Localization.Loc.MapName(value ?? string.Empty);
                _displayText = FormatDisplayTitle(_text);
            }
        }

        public void ShowMapName(string mapName)
        {
            _displayTimer = 0f;
            _revealProgress = 0f;
            Alpha = 0f;
            Visible = true;
            LabelText = mapName;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible)
                return;

            _displayTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;
            if (_displayTimer >= TotalSeconds)
            {
                Alpha = 0f;
                Visible = false;
                return;
            }

            if (_displayTimer < FadeInSeconds)
            {
                float t = MathHelper.Clamp(_displayTimer / FadeInSeconds, 0f, 1f);
                Alpha = MathHelper.SmoothStep(0f, 1f, t);
                _revealProgress = MathHelper.SmoothStep(0f, 1f, t);
            }
            else if (_displayTimer < FadeInSeconds + HoldSeconds)
            {
                Alpha = 1f;
                _revealProgress = 1f;
            }
            else
            {
                float t = MathHelper.Clamp((_displayTimer - FadeInSeconds - HoldSeconds) / FadeOutSeconds, 0f, 1f);
                Alpha = MathHelper.SmoothStep(1f, 0f, t);
                _revealProgress = 1f;
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible || Alpha <= 0.01f || _displayText.Length == 0)
                return;

            var sb = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
                return;

            using (new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
                       transform: UiScaler.SpriteTransform))
            {
                int centerX = UiScaler.VirtualSize.X / 2;
                int yOffset = (int)MathF.Round((1f - _revealProgress) * 6f);
                int topY = BaseTopY + yOffset;

                float textWidth = OrnateDraw.Measure(_displayText, TitleFontSize).X;
                int bandWidth = (int)Math.Clamp(textWidth + 180f, 280f, 520f);
                int lineFullWidth = (int)Math.Clamp(textWidth + 140f, 220f, 440f);
                int lineWidth = Math.Max(40, (int)(lineFullWidth * (0.35f + 0.65f * _revealProgress)));

                // Soft feathered dark mist strip (tapers smoothly to transparent at left/right edges)
                int halfBand = bandWidth / 2;
                Color mistCenter = new Color(6, 9, 16, 148) * Alpha;
                Color mistEdge = new Color(6, 9, 16, 0);
                UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(centerX - halfBand, topY, halfBand, BandHeight), mistEdge, mistCenter, maxSteps: 28);
                UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(centerX, topY, halfBand, BandHeight), mistCenter, mistEdge, maxSteps: 28);

                // Tapered antique-gold hairlines above & below title
                int halfLine = lineWidth / 2;
                Color lineCenter = HairlineGold * (0.85f * Alpha);
                Color lineEdge = new Color(HairlineGold.R, HairlineGold.G, HairlineGold.B, (byte)0);

                UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(centerX - halfLine, topY, halfLine, 1), lineEdge, lineCenter, maxSteps: 24);
                UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(centerX, topY, halfLine, 1), lineCenter, lineEdge, maxSteps: 24);

                int bottomY = topY + BandHeight - 1;
                UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(centerX - halfLine, bottomY, halfLine, 1), lineEdge, lineCenter, maxSteps: 24);
                UiDrawHelper.DrawHorizontalGradient(sb, new Rectangle(centerX, bottomY, halfLine, 1), lineCenter, lineEdge, maxSteps: 24);

                // Delicate center golden diamond ornament on top and bottom hairlines
                DrawCenterDiamond(sb, pixel, centerX, topY, DiamondBright * (0.9f * Alpha));
                DrawCenterDiamond(sb, pixel, centerX, bottomY, DiamondBright * (0.9f * Alpha));

                // Subtle soft glow + crisp golden map title
                var textArea = new Rectangle(centerX - halfBand, topY + 2, bandWidth, BandHeight - 4);
                OrnateDraw.TextCentered(sb, _displayText, textArea, TitleFontSize, TitleGold, Alpha, bold: true);
            }
        }

        private static void DrawCenterDiamond(SpriteBatch sb, Texture2D pixel, int cx, int cy, Color color)
        {
            sb.Draw(pixel, new Rectangle(cx - 2, cy, 5, 1), color);
            sb.Draw(pixel, new Rectangle(cx - 1, cy - 1, 3, 3), color);
            sb.Draw(pixel, new Rectangle(cx, cy - 2, 1, 5), color);
        }

        private static string FormatDisplayTitle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            string trimmed = raw.Trim();
            // Add subtle calligraphic letter-spacing for short CJK map names (2-5 chars) like S6 map titles.
            if (trimmed.Length >= 2 && trimmed.Length <= 5 && IsAllCjk(trimmed))
            {
                var sb = new StringBuilder(trimmed.Length * 2);
                for (int i = 0; i < trimmed.Length; i++)
                {
                    if (i > 0) sb.Append(' ');
                    sb.Append(trimmed[i]);
                }
                return sb.ToString();
            }

            return trimmed;
        }

        private static bool IsAllCjk(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 0x4E00 || c > 0x9FFF)
                    return false;
            }
            return true;
        }
    }
}

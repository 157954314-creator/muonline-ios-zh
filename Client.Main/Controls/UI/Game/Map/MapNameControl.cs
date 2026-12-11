using System;
using System.Text;
using System.Threading.Tasks;
using Client.Main.Content;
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
    /// Authentic MU Season 6 map title banner shown briefly upon entering/warping to a map.
    /// Uses the original localized calligraphy & emblem OZT artwork in Local/Chs/ImgsMapName/*.OZT
    /// (with exact non-POT source cropping) and gracefully falls back to a clean golden title for maps
    /// that do not have an OZT banner.
    /// </summary>
    public class MapNameControl : GameControl
    {
        private const float FadeInSeconds = 0.42f;
        private const float HoldSeconds = 2.10f;
        private const float FadeOutSeconds = 0.88f;
        private const float TotalSeconds = FadeInSeconds + HoldSeconds + FadeOutSeconds;
        private const float MaxArtWaitSeconds = 3.0f;

        private const int BaseTopY = 122;
        private const int BandHeight = 52;
        private const float TitleFontSize = 24f;

        private static readonly Color TitleGold = new(248, 224, 152);
        private static readonly Color HairlineGold = new(226, 186, 102);
        private static readonly Color DiamondBright = new(255, 236, 178);

        private float _displayTimer = TotalSeconds;
        private float _artWaitTimer;
        private float _revealProgress;
        private string _text = string.Empty;
        private string _displayText = string.Empty;

        private string _artPath;
        private Rectangle _artSrcRect;
        private Texture2D _artTexture;
        private bool _artLoadPending;
        private int _loadGeneration;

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

        public static void PreloadMapArt(ushort mapId)
        {
            if (!Localization.Loc.IsChinese || TextureLoader.Instance == null)
                return;

            if (TryGetS6MapArt(mapId, out string path, out _))
            {
                var cached = TextureLoader.Instance.GetTexture2D(path);
                if (cached == null || cached.IsDisposed)
                {
                    _ = TextureLoader.Instance.PrepareAndGetTexture(path);
                }
            }
        }

        public void ShowMapName(string mapName) => ShowMapName(ushort.MaxValue, mapName);

        public void ShowMapName(ushort mapId, string mapName)
        {
            _displayTimer = 0f;
            _artWaitTimer = 0f;
            _revealProgress = 0f;
            Alpha = 0f;
            Visible = true;
            LabelText = mapName;

            int gen = ++_loadGeneration;
            _artTexture = null;
            _artLoadPending = false;

            if (Localization.Loc.IsChinese && TryGetS6MapArt(mapId, out string path, out Rectangle srcRect))
            {
                _artPath = path;
                _artSrcRect = srcRect;

                var cached = TextureLoader.Instance?.GetTexture2D(path);
                if (cached != null && !cached.IsDisposed)
                {
                    _artTexture = cached;
                }
                else if (TextureLoader.Instance != null)
                {
                    _artLoadPending = true;
                    _ = LoadMapArtAsync(path, gen);
                }
            }
            else
            {
                _artPath = null;
                _artSrcRect = Rectangle.Empty;
            }
        }

        private async Task LoadMapArtAsync(string path, int generation)
        {
            try
            {
                var tex = await TextureLoader.Instance.PrepareAndGetTexture(path);
                if (generation == _loadGeneration)
                {
                    _artTexture = tex != null && !tex.IsDisposed ? tex : null;
                    _artLoadPending = false;
                }
            }
            catch
            {
                if (generation == _loadGeneration)
                {
                    _artTexture = null;
                    _artLoadPending = false;
                }
            }
        }

        private static bool TryGetS6MapArt(ushort mapId, out string path, out Rectangle srcRect)
        {
            // Exact filenames verified inside Data.zip (Local/Chs/ImgsMapName/*.OZT).
            // All classic banners are 166x90 (padded by OZTReader into 256x128 POT); Santa Village is 162x74.
            string file = mapId switch
            {
                0 => "Local/Chs/ImgsMapName/lorencia.OZT",
                1 => "Local/Chs/ImgsMapName/dungeun.OZT",
                2 => "Local/Chs/ImgsMapName/devias.OZT",
                3 => "Local/Chs/ImgsMapName/noria.OZT",
                4 => "Local/Chs/ImgsMapName/losttower.OZT",
                6 => "Local/Chs/ImgsMapName/stadium.OZT",
                7 => "Local/Chs/ImgsMapName/atlans.OZT",
                8 => "Local/Chs/ImgsMapName/tarcan.OZT",
                9 or 32 => "Local/Chs/ImgsMapName/devilsquare.OZT",
                10 => "Local/Chs/ImgsMapName/Icarus.OZT",
                (>= 11 and <= 17) or 52 => "Local/Chs/ImgsMapName/bloodcastle.OZT",
                (>= 18 and <= 23) or 53 => "Local/Chs/ImgsMapName/chaoscastle.OZT",
                >= 24 and <= 29 => "Local/Chs/ImgsMapName/Kalima.OZT",
                30 => "Local/Chs/ImgsMapName/loren.OZT",
                31 => "Local/Chs/ImgsMapName/ordeal.OZT",
                33 => "Local/Chs/ImgsMapName/aida.OZT",
                34 => "Local/Chs/ImgsMapName/crywolffortress.OZT",
                36 => "Local/Chs/ImgsMapName/lostkalima.OZT",
                37 or 38 or 39 => "Local/Chs/ImgsMapName/kantru.OZT",
                41 => "Local/Chs/ImgsMapName/BalgasBarrack.OZT",
                42 => "Local/Chs/ImgsMapName/BalgasRefuge.OZT",
                >= 45 and <= 49 => "Local/Chs/ImgsMapName/IllusionTemple.OZT",
                50 or 51 => "Local/Chs/ImgsMapName/Elbeland.OZT",
                56 => "Local/Chs/ImgsMapName/SwampOfCalmness.OZT",
                57 => "Local/Chs/ImgsMapName/mapname_raklion.OZT",
                58 => "Local/Chs/ImgsMapName/mapname_raklionboss.OZT",
                62 => "Local/Chs/ImgsMapName/santatown.OZT",
                63 => "Local/Chs/ImgsMapName/pkfield.OZT",
                64 => "Local/Chs/ImgsMapName/duelarena.OZT",
                >= 65 and <= 68 => "Local/Chs/ImgsMapName/Doppelganger.OZT",
                >= 69 and <= 72 => "Local/Chs/ImgsMapName/EmpireGuardian.OZT",
                79 => "Local/Chs/ImgsMapName/MapName_MarketRolen.OZT",
                80 or 81 => "Local/Chs/ImgsMapName/mapname_karutan.ozt",
                91 or 92 => "Interface/MapName_Akeron.OZT",
                _ => null
            };

            if (file == null)
            {
                path = null;
                srcRect = Rectangle.Empty;
                return false;
            }

            path = file;
            srcRect = mapId == 62 ? new Rectangle(0, 0, 162, 74) : new Rectangle(0, 0, 166, 90);
            return true;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (!Visible)
                return;

            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (_artTexture == null && !string.IsNullOrEmpty(_artPath))
            {
                var ready = TextureLoader.Instance?.GetTexture2D(_artPath);
                if (ready != null && !ready.IsDisposed)
                {
                    _artTexture = ready;
                    _artLoadPending = false;
                }
            }

            // Hold timer while async OZT artwork finishes decoding/uploading during heavy map-change texture bursts
            // so maps with authentic S6 calligraphy banners never flash the old fallback text banner.
            if (_artLoadPending && _artWaitTimer < MaxArtWaitSeconds)
            {
                _artWaitTimer += dt;
                return;
            }

            _displayTimer += dt;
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
            if (Status != GameControlStatus.Ready || !Visible || Alpha <= 0.01f)
                return;

            var sb = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
                return;

            // Render authentic S6 localized calligraphy & emblem OZT banner directly over the 3D scene.
            // OZTReader outputs straight (non-premultiplied) RGBA where transparent margins may be (255,255,255,0),
            // so BlendState.NonPremultiplied + straight-alpha Color is mandatory to prevent white blocks.
            if (_artTexture != null && !_artTexture.IsDisposed && _artSrcRect.Width > 0 && _artSrcRect.Height > 0)
            {
                using (new SpriteBatchScope(sb, SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp,
                           transform: UiScaler.SpriteTransform))
                {
                    float artScale = Math.Clamp(UiScaler.VirtualSize.Y / 510f, 1.25f, 1.70f);
                    int drawW = (int)MathF.Round(_artSrcRect.Width * artScale);
                    int drawH = (int)MathF.Round(_artSrcRect.Height * artScale);
                    int drawX = (UiScaler.VirtualSize.X - drawW) / 2;
                    int drawY = (int)MathF.Round(UiScaler.VirtualSize.Y * 0.25f);

                    var clampedSrc = new Rectangle(
                        0,
                        0,
                        Math.Min(_artSrcRect.Width, _artTexture.Width),
                        Math.Min(_artSrcRect.Height, _artTexture.Height));

                    sb.Draw(_artTexture, new Rectangle(drawX, drawY, drawW, drawH), clampedSrc, new Color(1f, 1f, 1f, Alpha));
                }
                return;
            }

            if (_displayText.Length == 0)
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

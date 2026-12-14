using Client.Main.Controllers;
using Client.Main.Controls.UI.Common;
using Client.Main.Core.Client;
using Client.Main.Graphics;
using Client.Main.Objects;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;

namespace Client.Main.Helpers
{
    public static class OverheadNameplateRenderer
    {
        private readonly struct QueuedNameplate
        {
            public QueuedNameplate(SpriteFont font, Vector3 screen, string name, float? healthFraction, float renderScale,
                bool hoverLabel = false, bool monsterCompactBar = false, bool monsterTopBanner = false)
            {
                Font = font;
                Screen = screen;
                Name = name;
                HealthFraction = healthFraction;
                RenderScale = renderScale;
                HoverLabel = hoverLabel;
                MonsterCompactBar = monsterCompactBar;
                MonsterTopBanner = monsterTopBanner;
            }

            public SpriteFont Font { get; }
            public Vector3 Screen { get; }
            public string Name { get; }
            public float? HealthFraction { get; }
            public float RenderScale { get; }
            public bool HoverLabel { get; }
            public bool MonsterCompactBar { get; }
            public bool MonsterTopBanner { get; }
        }

        private readonly struct DroppedItemLabelEntry
        {
            public DroppedItemLabelEntry(Vector3 screen, string text, Color textColor, Color borderColor, bool highlight, float renderScale, DroppedItemObject owner)
            {
                Screen = screen;
                Text = text;
                TextColor = textColor;
                BorderColor = borderColor;
                Highlight = highlight;
                RenderScale = renderScale;
                Owner = owner;
            }

            public Vector3 Screen { get; }
            public string Text { get; }
            public Color TextColor { get; }
            public Color BorderColor { get; }
            public bool Highlight { get; }
            public float RenderScale { get; }
            public DroppedItemObject Owner { get; }
        }

        private readonly struct PlayerPlateEntry
        {
            public PlayerPlateEntry(
                Vector3 screen,
                string playerName,
                string guildLine,
                GuildInfo guild,
                Color background,
                Color border,
                Color guildText,
                Color nameText,
                bool isHovered,
                bool isOfflineLeveling = false)
            {
                Screen = screen;
                PlayerName = playerName;
                GuildLine = guildLine;
                Guild = guild;
                Background = background;
                Border = border;
                GuildText = guildText;
                NameText = nameText;
                IsHovered = isHovered;
                IsOfflineLeveling = isOfflineLeveling;
            }

            public Vector3 Screen { get; }
            public string PlayerName { get; }
            public string GuildLine { get; }
            public GuildInfo Guild { get; }
            public Color Background { get; }
            public Color Border { get; }
            public Color GuildText { get; }
            public Color NameText { get; }
            public bool IsHovered { get; }
            public bool IsOfflineLeveling { get; }
        }

        /// <summary>S6-style F8 toggle: when true, even untouched full-HP monsters show compact 8-segment overhead HP bars.</summary>
        public static bool ShowMonsterOverheadBars { get; set; } = false;

        /// <summary>Top-left HUD toggle: when true, automatically renders all nearby players' names and guild badges overhead.</summary>
        public static bool ShowPlayerOverheadNames { get; set; } = false;

        private static (string Name, float? HealthFraction, float RenderScale, int Priority) s_topBannerEntry;

        // 13 px: an ArialUi size, so the glyphs are drawn 1:1 (scaled glyphs go soft and uneven).
        private const float BaseNameScale = 13f / Constants.BASE_FONT_SIZE;
        private const float BaseHoverNameScale = 13f / Constants.BASE_FONT_SIZE;
        private const float BaseBarWidth = 70f;
        private const float BaseBarHeight = 6f;
        private const float BaseBarOffsetY = 2f;
        private const float BaseBarPadding = 1f;
        private const float BaseNamePaddingX = 4f;
        private const float BaseNamePaddingY = 2f;
        private const float BaseNameBarGap = 2f;
        private const int BarSegments = 8;
        private const int MaxRetainedQueueCapacity = 512;
        private static readonly List<QueuedNameplate> s_queue = new(256);
        private static readonly List<DroppedItemLabelEntry> s_droppedItems = new(64);
        private static readonly List<PlayerPlateEntry> s_playerPlates = new(32);
        private static readonly List<(GuildInfo Guild, Rectangle Rect)> s_pendingGuildMarks = new(32);
        private static readonly List<Rectangle> s_placedItemRects = new(64);
        private static List<(Rectangle Rect, DroppedItemObject Item)> s_lastFrameDroppedItemHits = new(64);
        private static List<(Rectangle Rect, DroppedItemObject Item)> s_currentFrameDroppedItemHits = new(64);
        public static int LastFrameQueuedNameplates { get; private set; }

        private static class Theme
        {
            public static readonly Color BgDarkest = new(8, 10, 14, 252);
            public static readonly Color BgDark = new(16, 20, 26, 250);
            public static readonly Color BgMid = new(24, 30, 38, 248);
            public static readonly Color BgLight = new(35, 42, 52, 245);
            public static readonly Color BgLighter = new(48, 56, 68, 240);

            public static readonly Color Accent = new(212, 175, 85);
            public static readonly Color AccentBright = new(255, 215, 120);
            public static readonly Color AccentDim = new(140, 115, 55);
            public static readonly Color AccentGlow = new(255, 200, 80, 40);

            public static readonly Color Secondary = new(90, 140, 200);
            public static readonly Color SecondaryBright = new(130, 180, 240);
            public static readonly Color SecondaryDim = new(50, 80, 120);

            public static readonly Color BorderOuter = new(5, 6, 8, 255);
            public static readonly Color BorderInner = new(60, 70, 85, 200);
            public static readonly Color BorderHighlight = new(100, 110, 130, 120);

            public static readonly Color SlotBg = new(12, 15, 20, 240);
            public static readonly Color SlotBorder = new(45, 52, 65, 180);
            public static readonly Color SlotHover = new(70, 85, 110, 150);
            public static readonly Color SlotSelected = new(212, 175, 85, 100);

            public static readonly Color TextWhite = new(240, 240, 245);
            public static readonly Color TextGold = new(255, 220, 130);
            public static readonly Color TextGray = new(160, 165, 175);
            public static readonly Color TextDark = new(100, 105, 115);

            public static readonly Color Success = new(80, 200, 120);
            public static readonly Color Warning = new(240, 180, 60);
            public static readonly Color Danger = new(220, 80, 80);
        }

        public static bool TryProject(BoundingBox bounds, float zOffset, out Vector3 screen)
        {
            Vector3 anchor = new(
                (bounds.Min.X + bounds.Max.X) * 0.5f,
                (bounds.Min.Y + bounds.Max.Y) * 0.5f,
                bounds.Max.Z + zOffset);

            screen = MuGame.Instance.GraphicsDevice.Viewport.Project(
                anchor,
                Camera.Instance.Projection,
                Camera.Instance.View,
                Matrix.Identity);

            return screen.Z >= 0f && screen.Z <= 1f;
        }

        public static void BeginFrame()
        {
            s_queue.Clear();
            s_droppedItems.Clear();
            s_playerPlates.Clear();
            s_pendingGuildMarks.Clear();
            s_placedItemRects.Clear();
            s_currentFrameDroppedItemHits.Clear();
            s_topBannerEntry = default;
        }

        public static DroppedItemObject HitTestDroppedItemLabel(Point screenPos)
        {
            for (int i = s_lastFrameDroppedItemHits.Count - 1; i >= 0; i--)
            {
                var (rect, item) = s_lastFrameDroppedItemHits[i];
                if (rect.Contains(screenPos) &&
                    item != null &&
                    item.Status == Models.GameControlStatus.Ready &&
                    item.Visible &&
                    item.World != null)
                {
                    return item;
                }
            }
            return null;
        }

        public static void EnqueueDroppedItemLabel(
            Vector3 screen,
            string text,
            Color textColor,
            Color borderColor,
            bool highlight,
            float renderScale,
            DroppedItemObject owner = null)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            s_droppedItems.Add(new DroppedItemLabelEntry(screen, text, textColor, borderColor, highlight, renderScale, owner));
        }

        public static void EnqueueNameplate(SpriteFont font, Vector3 screen, string name, float? healthFraction, float renderScale)
        {
            if (font == null || string.IsNullOrWhiteSpace(name))
                return;

            s_queue.Add(new QueuedNameplate(font, screen, name, healthFraction, renderScale));
        }

        /// <summary>
        /// Queues the hover name of an NPC/player. Like the nameplates it is drawn with the interface, at the window's
        /// resolution, so render scale neither blurs nor resizes the text.
        /// </summary>
        public static void EnqueueHoverLabel(Vector3 screen, string name, float renderScale)
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            s_queue.Add(new QueuedNameplate(null, screen, name, null, renderScale, hoverLabel: true));
        }

        /// <summary>
        /// Queues a crisp native-resolution player overhead plate (player name + optional "[Guild] Role" & 8x8 guild mark).
        /// </summary>
        public static void EnqueuePlayerOverheadPlate(
            Vector3 screen,
            string playerName,
            string guildLine,
            GuildInfo guild,
            Color background,
            Color border,
            Color guildText,
            Color nameText,
            bool isHovered,
            bool isOfflineLeveling = false)
        {
            if (string.IsNullOrWhiteSpace(playerName))
                return;

            s_playerPlates.Add(new PlayerPlateEntry(
                screen,
                playerName,
                guildLine ?? string.Empty,
                guild,
                background,
                border,
                guildText,
                nameText,
                isHovered,
                isOfflineLeveling));
        }

        /// <summary>S6-style compact 8-segment red HP bar drawn over a monster, with an optional S6 crimson name strip when hovered or targeted.</summary>
        public static void EnqueueMonsterOverheadBar(Vector3 screen, float healthFraction, float renderScale, string name = null, bool isHovered = false)
        {
            s_queue.Add(new QueuedNameplate(null, screen, name ?? string.Empty, Math.Clamp(healthFraction, 0f, 1f), renderScale,
                hoverLabel: isHovered, monsterCompactBar: true));
        }

        /// <summary>S6-style top-center crimson monster name banner + 20-segment red HP bar on hover or active combat target.</summary>
        public static void EnqueueMonsterTopBanner(string name, float? healthFraction, float renderScale, int priority = 1)
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            if (priority >= s_topBannerEntry.Priority)
            {
                s_topBannerEntry = (name, healthFraction, renderScale, priority);
            }
        }

        /// <param name="targetScale">Size of the target drawn into relative to the scene target the positions were
        /// projected in (1 / render scale when drawn on the window).</param>
        public static void FlushQueuedNameplates(SpriteBatch spriteBatch, float targetScale = 1f)
        {
            if (spriteBatch == null ||
                (s_queue.Count == 0 && s_droppedItems.Count == 0 && s_playerPlates.Count == 0 && string.IsNullOrEmpty(s_topBannerEntry.Name)))
                return;

            SpriteBatchScope scope = default;
            bool hasScope = false;
            if (!SpriteBatchScope.BatchIsBegun)
            {
                // Use LinearClamp so scaled CJK glyphs (NotoSC 22px/14px) stay smooth instead of jagged point-sampling.
                scope = new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    DepthStencilState.None);
                hasScope = true;
            }

            try
            {
                if (s_droppedItems.Count > 0)
                {
                    // Sort lower screen Y first (quantized to 4px with RawId tie-breaker so labels
                    // never jitter or swap order as the camera moves).
                    s_droppedItems.Sort(static (a, b) =>
                    {
                        int yCmp = ((int)(b.Screen.Y * 0.25f)).CompareTo((int)(a.Screen.Y * 0.25f));
                        if (yCmp != 0)
                            return yCmp;
                        uint idA = a.Owner?.RawId ?? 0;
                        uint idB = b.Owner?.RawId ?? 0;
                        return idA.CompareTo(idB);
                    });
                    s_placedItemRects.Clear();
                    s_currentFrameDroppedItemHits.Clear();
                    for (int i = 0; i < s_droppedItems.Count; i++)
                    {
                        var itemEntry = s_droppedItems[i];
                        var itemScreen = itemEntry.Screen;
                        itemScreen.X *= targetScale;
                        itemScreen.Y *= targetScale;
                        DrawDroppedItemLabel(spriteBatch, itemScreen, in itemEntry);
                    }
                }

                bool hasMonsterOverheadNames = false;
                for (int i = 0; i < s_queue.Count; i++)
                {
                    var entry = s_queue[i];
                    var screen = entry.Screen;
                    screen.X *= targetScale;
                    screen.Y *= targetScale;
                    if (entry.MonsterCompactBar)
                    {
                        DrawS6MonsterOverheadBar(spriteBatch, screen, entry.HealthFraction ?? 1f, entry.RenderScale * targetScale);
                        if (!string.IsNullOrEmpty(entry.Name))
                            hasMonsterOverheadNames = true;
                        continue;
                    }
                    if (entry.HoverLabel)
                    {
                        DrawHoverLabel(spriteBatch, screen, entry.Name, entry.RenderScale * targetScale);
                        continue;
                    }
                    if (entry.MonsterTopBanner)
                    {
                        DrawS6MonsterTopBanner(spriteBatch, entry.Name, entry.HealthFraction, entry.RenderScale * targetScale);
                        continue;
                    }

                    DrawNameplate(
                        spriteBatch,
                        entry.Font,
                        screen,
                        entry.Name,
                        entry.HealthFraction,
                        entry.RenderScale * targetScale);
                }

                // Draw monster overhead names on top of all HP bars (targeted first, hovered topmost).
                if (hasMonsterOverheadNames)
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        bool drawHoveredPass = pass == 1;
                        for (int i = 0; i < s_queue.Count; i++)
                        {
                            var entry = s_queue[i];
                            if (!entry.MonsterCompactBar || string.IsNullOrEmpty(entry.Name) || entry.HoverLabel != drawHoveredPass)
                                continue;

                            var screen = entry.Screen;
                            screen.X *= targetScale;
                            screen.Y *= targetScale;
                            DrawS6MonsterOverheadName(spriteBatch, screen, entry.Name, drawHoveredPass);
                        }
                    }
                }

                if (s_playerPlates.Count > 0)
                {
                    s_pendingGuildMarks.Clear();
                    // Draw non-hovered plates first, hovered plate on top.
                    for (int pass = 0; pass < 2; pass++)
                    {
                        bool drawHovered = pass == 1;
                        for (int i = 0; i < s_playerPlates.Count; i++)
                        {
                            var entry = s_playerPlates[i];
                            if (entry.IsHovered != drawHovered)
                                continue;

                            var screen = entry.Screen;
                            screen.X *= targetScale;
                            screen.Y *= targetScale;
                            DrawPlayerOverheadPlate(spriteBatch, screen, in entry, deferGuildMark: hasScope);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(s_topBannerEntry.Name))
                {
                    DrawS6MonsterTopBanner(
                        spriteBatch,
                        s_topBannerEntry.Name,
                        s_topBannerEntry.HealthFraction,
                        s_topBannerEntry.RenderScale * targetScale);
                }
            }
            finally
            {
                if (hasScope)
                    scope.Dispose();

                if (hasScope && s_pendingGuildMarks.Count > 0)
                {
                    using (new SpriteBatchScope(
                        spriteBatch,
                        SpriteSortMode.Deferred,
                        BlendState.NonPremultiplied,
                        SamplerState.PointClamp,
                        DepthStencilState.None))
                    {
                        for (int i = 0; i < s_pendingGuildMarks.Count; i++)
                        {
                            var (guild, markRect) = s_pendingGuildMarks[i];
                            GuildMarkTextureCache.Draw(spriteBatch, GuildMarkTextureCache.Get(guild), markRect);
                        }
                    }
                }

                LastFrameQueuedNameplates = s_queue.Count + s_droppedItems.Count + s_playerPlates.Count + (string.IsNullOrEmpty(s_topBannerEntry.Name) ? 0 : 1);
                (s_lastFrameDroppedItemHits, s_currentFrameDroppedItemHits) = (s_currentFrameDroppedItemHits, s_lastFrameDroppedItemHits);
                s_currentFrameDroppedItemHits.Clear();
                s_queue.Clear();
                s_droppedItems.Clear();
                s_playerPlates.Clear();
                s_pendingGuildMarks.Clear();
                s_placedItemRects.Clear();
                s_topBannerEntry = default;
                if (s_queue.Capacity > MaxRetainedQueueCapacity)
                    s_queue.Capacity = MaxRetainedQueueCapacity;
                if (s_droppedItems.Capacity > 256)
                    s_droppedItems.Capacity = 256;
                if (s_playerPlates.Capacity > 128)
                    s_playerPlates.Capacity = 128;
            }
        }

        private static void DrawPlayerOverheadPlate(SpriteBatch sb, Vector3 screen, in PlayerPlateEntry entry, bool deferGuildMark)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || pixel.IsDisposed)
                return;

            var viewport = sb.GraphicsDevice.Viewport;
            float uiScale = Math.Clamp(UiScaler.Scale, 0.85f, 3.0f);
            float mobileBoost = (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) ? 1.06f : 1.0f;
            var font = GetCrispFont(12f * uiScale * mobileBoost, out float fontScale);
            if (font == null)
                return;

            bool hasGuild = !string.IsNullOrEmpty(entry.GuildLine);
            Vector2 nameSize = font.MeasureString(entry.PlayerName) * fontScale;
            Vector2 guildSize = hasGuild ? font.MeasureString(entry.GuildLine) * fontScale : Vector2.Zero;

            int padX = Math.Max(10, (int)MathF.Round(13f * uiScale));
            int padY = Math.Max(2, (int)MathF.Round(2.5f * uiScale));
            int lineGap = hasGuild ? Math.Max(1, (int)MathF.Round(1.5f * uiScale)) : 0;
            int lineHeight = (int)MathF.Ceiling(MathF.Max(nameSize.Y, guildSize.Y));
            int markSize = (hasGuild && entry.Guild != null) ? Math.Max(10, lineHeight - 2) : 0;
            int markGap = markSize > 0 ? Math.Max(3, (int)MathF.Round(4f * uiScale)) : 0;

            float guildRowW = hasGuild ? (markSize + markGap + guildSize.X) : 0f;
            int contentW = (int)MathF.Ceiling(MathF.Max(nameSize.X, guildRowW));
            int boxW = contentW + padX * 2;
            int boxH = (hasGuild ? lineHeight * 2 + lineGap : lineHeight) + padY * 2;

            int boxX = (int)MathF.Round(screen.X - boxW * 0.5f);
            int boxY = (int)MathF.Round(screen.Y - boxH - MathF.Round(2f * uiScale));
            var box = new Rectangle(boxX, boxY, boxW, boxH);

            if (box.Right < 0 || box.Left > viewport.Width || box.Bottom < 0 || box.Top > viewport.Height)
                return;

            // Plan B: Classic borderless horizontally feathered dark-smoke backdrop (no rigid box/green rim).
            float maxAlpha = entry.IsHovered ? 0.58f : 0.48f;
            int fadeW = Math.Clamp((int)MathF.Round(16f * uiScale), 8, Math.Max(8, box.Width / 4));
            const int fadeSteps = 8;
            Color mistColor = new(6, 9, 14);
            int centerX = box.X + fadeW;
            int centerW = Math.Max(0, box.Width - fadeW * 2);
            if (centerW > 0)
            {
                sb.Draw(pixel, new Rectangle(centerX, box.Y, centerW, box.Height), mistColor * maxAlpha);
            }

            for (int step = 0; step < fadeSteps; step++)
            {
                int lx0 = box.X + (fadeW * step) / fadeSteps;
                int lx1 = box.X + (fadeW * (step + 1)) / fadeSteps;
                int sw = lx1 - lx0;
                if (sw <= 0)
                    continue;

                float t = (step + 0.5f) / fadeSteps;
                float a = maxAlpha * (t * t);
                Color sliceColor = mistColor * a;
                sb.Draw(pixel, new Rectangle(lx0, box.Y, sw, box.Height), sliceColor);

                int rx0 = box.Right - (lx1 - box.X);
                sb.Draw(pixel, new Rectangle(rx0, box.Y, sw, box.Height), sliceColor);
            }

            float opticalY = Localization.Loc.IsChinese ? -lineHeight * 0.08f : 0f;
            int nameRowY = hasGuild ? (box.Y + padY + lineHeight + lineGap) : (box.Y + padY);
            Color stroke = Color.Black * 0.84f;
            Color shadow = Color.Black * 0.78f;

            if (hasGuild)
            {
                int guildStartX = (int)MathF.Round(box.X + (box.Width - guildRowW) * 0.5f);
                int guildRowY = box.Y + padY;
                if (markSize > 0 && entry.Guild != null)
                {
                    var markRect = new Rectangle(guildStartX, guildRowY + (lineHeight - markSize) / 2, markSize, markSize);
                    if (deferGuildMark)
                        s_pendingGuildMarks.Add((entry.Guild, markRect));
                    else
                        GuildMarkTextureCache.Draw(sb, GuildMarkTextureCache.Get(entry.Guild), markRect);
                    guildStartX = markRect.Right + markGap;
                }

                Vector2 guildPos = new(guildStartX, MathF.Round(guildRowY + opticalY));
                sb.DrawString(font, entry.GuildLine, guildPos + new Vector2(1f, 2f), shadow, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
                sb.DrawString(font, entry.GuildLine, guildPos + new Vector2(-1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
                sb.DrawString(font, entry.GuildLine, guildPos + new Vector2(1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
                sb.DrawString(font, entry.GuildLine, guildPos + new Vector2(0f, -1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
                sb.DrawString(font, entry.GuildLine, guildPos + new Vector2(0f, 1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
                sb.DrawString(font, entry.GuildLine, guildPos, entry.GuildText, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            }

            Vector2 namePos = new(
                MathF.Round(box.X + (box.Width - nameSize.X) * 0.5f),
                MathF.Round(nameRowY + opticalY));
            sb.DrawString(font, entry.PlayerName, namePos + new Vector2(1f, 2f), shadow, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.PlayerName, namePos + new Vector2(-1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.PlayerName, namePos + new Vector2(1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.PlayerName, namePos + new Vector2(0f, -1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.PlayerName, namePos + new Vector2(0f, 1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.PlayerName, namePos, entry.NameText, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);

            if (entry.IsOfflineLeveling)
            {
                DrawOfflineLevelingBadge(sb, pixel, box, uiScale);
            }
        }

        private static void DrawOfflineLevelingBadge(SpriteBatch sb, Texture2D pixel, Rectangle nameBox, float uiScale)
        {
            var badgeFont = GetCrispFont(10.5f * uiScale, out float badgeScale);
            if (badgeFont == null)
                return;

            string label = Localization.Loc.IsChinese ? "离线挂机" : "OFFLINE";
            Vector2 textSize = badgeFont.MeasureString(label) * badgeScale;
            int iconSize = Math.Max(9, (int)MathF.Round(10f * uiScale));
            int iconGap = Math.Max(3, (int)MathF.Round(4f * uiScale));
            int padX = Math.Max(6, (int)MathF.Round(7f * uiScale));
            int padY = Math.Max(2, (int)MathF.Round(2f * uiScale));

            int badgeW = padX * 2 + iconSize + iconGap + (int)MathF.Ceiling(textSize.X);
            int badgeH = Math.Max(iconSize, (int)MathF.Ceiling(textSize.Y)) + padY * 2;
            int badgeX = nameBox.X + (nameBox.Width - badgeW) / 2;
            int badgeY = nameBox.Y - badgeH - Math.Max(3, (int)MathF.Round(4f * uiScale));
            var badge = new Rectangle(badgeX, badgeY, badgeW, badgeH);

            double t = MuGame.Instance?.GameTime?.TotalGameTime.TotalSeconds ?? 0.0;
            float pulse = 0.84f + 0.16f * MathF.Sin((float)(t * 2.6));

            // Deep midnight-indigo capsule + crisp icy-cyan border + subtle top sheen
            sb.Draw(pixel, new Rectangle(badge.X + 1, badge.Y + 1, badge.Width, badge.Height), Color.Black * 0.45f);
            sb.Draw(pixel, badge, new Color(10, 22, 36, 214));
            Color rim = new Color(96, 224, 248) * (0.78f * pulse);
            DrawBorder(sb, pixel, badge, rim, 0f);
            sb.Draw(pixel, new Rectangle(badge.X + 2, badge.Y + 1, Math.Max(1, badge.Width - 4), 1), new Color(180, 246, 255) * (0.35f * pulse));

            // Stylized glowing crescent moon emblem (pixel-crisp at any DPI)
            int cx = badge.X + padX + iconSize / 2;
            int cy = badge.Y + badge.Height / 2;
            float r = iconSize * 0.44f;
            float cutDx = r * 0.48f;
            float cutDy = -r * 0.18f;
            float cutR = r * 0.84f;
            Color moonCol = new Color(128, 242, 255) * pulse;
            int minDx = (int)MathF.Floor(-r);
            int maxDx = (int)MathF.Ceiling(r);
            for (int dy = minDx; dy <= maxDx; dy++)
            {
                for (int dx = minDx; dx <= maxDx; dx++)
                {
                    float d2 = dx * dx + dy * dy;
                    if (d2 > r * r)
                        continue;
                    float cdx = dx - cutDx;
                    float cdy = dy - cutDy;
                    if (cdx * cdx + cdy * cdy < cutR * cutR)
                        continue;
                    sb.Draw(pixel, new Rectangle(cx + dx, cy + dy, 1, 1), moonCol);
                }
            }

            // Tiny twinkling star dot beside the crescent
            int starSize = Math.Max(1, (int)MathF.Round(uiScale));
            sb.Draw(pixel, new Rectangle(cx + (int)MathF.Round(r * 0.45f), cy - (int)MathF.Round(r * 0.55f), starSize, starSize), new Color(255, 240, 175) * pulse);

            float opticalY = Localization.Loc.IsChinese ? -textSize.Y * 0.08f : 0f;
            Vector2 textPos = new(
                MathF.Round(badge.X + padX + iconSize + iconGap),
                MathF.Round(badge.Y + (badge.Height - textSize.Y) * 0.5f + opticalY));
            sb.DrawString(badgeFont, label, textPos + new Vector2(1f, 1f), Color.Black * 0.85f, 0f, Vector2.Zero, badgeScale, SpriteEffects.None, 0f);
            sb.DrawString(badgeFont, label, textPos, new Color(214, 248, 255) * pulse, 0f, Vector2.Zero, badgeScale, SpriteEffects.None, 0f);
        }

        private static void DrawDroppedItemLabel(SpriteBatch sb, Vector3 screen, in DroppedItemLabelEntry entry)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || pixel.IsDisposed)
                return;

            var viewport = sb.GraphicsDevice.Viewport;
            float uiScale = Math.Clamp(UiScaler.Scale, 0.85f, 3.0f);
            float mobileBoost = (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) ? 1.05f : 1.0f;
            var font = GetCrispFont(11.5f * uiScale * mobileBoost, out float fontScale);
            if (font == null)
                return;

            Vector2 size = font.MeasureString(entry.Text) * fontScale;
            int padX = Math.Max(4, (int)MathF.Round(5f * uiScale));
            int padY = Math.Max(2, (int)MathF.Round(2f * uiScale));

            int bgW = (int)MathF.Ceiling(size.X) + padX * 2;
            int bgH = (int)MathF.Ceiling(size.Y) + padY * 2;
            int bgX = (int)MathF.Round(screen.X - bgW * 0.5f);
            int bgY = (int)MathF.Round(screen.Y - bgH);

            if (bgX + bgW < 0 || bgX > viewport.Width || bgY + bgH < -120 || bgY > viewport.Height + 60)
                return;

            var bgRect = new Rectangle(bgX, bgY, bgW, bgH);
            int stackGap = Math.Max(2, (int)MathF.Round(2f * uiScale));
            bgRect = FindNonOverlappingLabelRect(bgRect, viewport, stackGap);

            if (bgRect.Bottom < 0)
                return;

            s_placedItemRects.Add(bgRect);
            if (entry.Owner != null)
                s_currentFrameDroppedItemHits.Add((bgRect, entry.Owner));

            // Borderless dark translucent backing for clean ground item labels
            sb.Draw(pixel, bgRect, new Color(8, 11, 18) * 0.78f);

            float opticalY = Localization.Loc.IsChinese ? -size.Y * 0.08f : 0f;
            Vector2 textPos = new(
                MathF.Round(bgRect.X + padX),
                MathF.Round(bgRect.Y + padY + opticalY));

            // Crisp 4-direction 1px stroke + bottom-right shadow so CJK strokes never wash out over snow or coins
            Color stroke = Color.Black * 0.86f;
            sb.DrawString(font, entry.Text, textPos + new Vector2(-1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.Text, textPos + new Vector2(1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.Text, textPos + new Vector2(0f, -1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.Text, textPos + new Vector2(0f, 1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.Text, textPos + new Vector2(1f, 1f), Color.Black * 0.92f, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, entry.Text, textPos, entry.TextColor, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
        }

        private static Rectangle FindNonOverlappingLabelRect(Rectangle anchor, Viewport viewport, int gap)
        {
            static bool HasOverlap(Rectangle candidate)
            {
                for (int j = 0; j < s_placedItemRects.Count; j++)
                {
                    if (candidate.Intersects(s_placedItemRects[j]))
                        return true;
                }
                return false;
            }

            int maxX = Math.Max(4, viewport.Width - anchor.Width - 4);
            int maxY = Math.Max(4, viewport.Height - anchor.Height - 4);
            int baseX = Math.Clamp(anchor.X, 4, maxX);
            int baseY = Math.Clamp(anchor.Y, 4, maxY);

            var direct = new Rectangle(baseX, baseY, anchor.Width, anchor.Height);
            if (!HasOverlap(direct))
                return direct;

            // Stack strictly upward above the item's own X position (never shift left/right,
            // which would misalign labels with other nearby ground items).
            var candidate = direct;
            for (int pass = 0; pass < 16; pass++)
            {
                bool moved = false;
                for (int j = 0; j < s_placedItemRects.Count; j++)
                {
                    var placed = s_placedItemRects[j];
                    if (candidate.Intersects(placed))
                    {
                        candidate.Y = placed.Top - candidate.Height - gap;
                        moved = true;
                    }
                }
                if (!moved)
                    break;
            }
            return candidate;
        }

        public static void DrawNameplate(SpriteBatch spriteBatch, SpriteFont font, Vector3 screen, string name, float? healthFraction, float renderScale)
        {
            if (spriteBatch == null || font == null || string.IsNullOrEmpty(name))
                return;

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
                return;

            float scale = MathF.Max(renderScale, 0.1f);
            // Small text: a font rasterised near its size on screen instead of the base font shrunk to ~40%.
            font = GetCrispFont(Constants.BASE_FONT_SIZE * BaseNameScale * scale, out float nameScale);
            Vector2 nameSize = font.MeasureString(name) * nameScale;

            float padX = MathF.Max(1f, BaseNamePaddingX * scale);
            float padY = MathF.Max(1f, BaseNamePaddingY * scale);
            bool hasBar = healthFraction.HasValue;
            float barWidth = MathF.Max(BaseBarWidth * scale, nameSize.X + padX * 2f);
            float barHeight = hasBar ? MathF.Max(1f, BaseBarHeight * scale) : 0f;
            float barOffset = MathF.Max(1f, BaseBarOffsetY * scale);
            float barPadding = MathF.Max(1f, BaseBarPadding * scale);
            float nameGap = MathF.Max(1f, BaseNameBarGap * scale);

            float barBottomY = screen.Y - barOffset;
            float barTopY = barBottomY - barHeight;

            float nameBgHeight = nameSize.Y + padY * 2f;
            float nameBgWidth = nameSize.X + padX * 2f;

            int barX = (int)MathF.Round(screen.X - barWidth * 0.5f);
            int barY = (int)MathF.Round(barTopY);
            int barW = Math.Max(1, (int)MathF.Round(barWidth));
            int barH = Math.Max(1, (int)MathF.Round(barHeight));

            int nameX = (int)MathF.Round(screen.X - nameBgWidth * 0.5f);
            float nameBaseY = hasBar ? (barTopY - nameGap) : (screen.Y - barOffset);
            int nameY = (int)MathF.Round(nameBaseY - nameBgHeight);
            int nameW = Math.Max(1, (int)MathF.Round(nameBgWidth));
            int nameH = Math.Max(1, (int)MathF.Round(nameBgHeight));

            Rectangle nameRect = new(nameX, nameY, nameW, nameH);
            Rectangle barRect = new(barX, barY, barW, barH);

            var viewport = spriteBatch.GraphicsDevice.Viewport;
            int minX = Math.Min(nameRect.Left, barRect.Left);
            int maxX = Math.Max(nameRect.Right, barRect.Right);
            int minY = Math.Min(nameRect.Top, barRect.Top);
            int maxY = Math.Max(nameRect.Bottom, barRect.Bottom);
            if (maxX < 0 || minX > viewport.Width || maxY < 0 || minY > viewport.Height)
                return;

            int pad = Math.Max(0, (int)MathF.Round(barPadding));
            int innerWidth = Math.Max(0, barRect.Width - pad * 2);
            int innerHeight = Math.Max(1, barRect.Height - pad * 2);
            float hpFill = Math.Clamp(healthFraction ?? 0f, 0f, 1f);
            int fillWidth = Math.Max(0, (int)MathF.Round(innerWidth * hpFill));

            Rectangle fillRect = new(
                barRect.X + pad,
                barRect.Y + pad,
                fillWidth,
                innerHeight);

            float depth = MathHelper.Clamp(screen.Z, 0f, 1f);
            float opticalY = Localization.Loc.IsChinese ? -nameSize.Y * 0.09f : 0f;
            Vector2 textPos = new(MathF.Round(nameRect.X + padX), MathF.Round(nameRect.Y + padY + opticalY));

            spriteBatch.Draw(pixel, nameRect, null, Theme.BgDarkest * 0.85f, 0f, Vector2.Zero, SpriteEffects.None, depth);
            DrawBorder(spriteBatch, pixel, nameRect, Theme.BorderOuter * 0.9f, depth);

            spriteBatch.DrawString(font, name, textPos + new Vector2(1f, 1f), Color.Black * 0.7f, 0f, Vector2.Zero, nameScale, SpriteEffects.None, depth);
            spriteBatch.DrawString(font, name, textPos, Theme.TextWhite, 0f, Vector2.Zero, nameScale, SpriteEffects.None, depth);

            if (hasBar)
            {
                spriteBatch.Draw(pixel, barRect, null, Color.Black * 0.7f, 0f, Vector2.Zero, SpriteEffects.None, depth);
                if (fillRect.Width > 0)
                    spriteBatch.Draw(pixel, fillRect, null, Theme.Danger, 0f, Vector2.Zero, SpriteEffects.None, depth);

                if (innerWidth > 0 && BarSegments > 1)
                {
                    float segmentWidth = innerWidth / (float)BarSegments;
                    for (int i = 1; i < BarSegments; i++)
                    {
                        int x = barRect.X + pad + (int)MathF.Round(segmentWidth * i);
                        spriteBatch.Draw(pixel,
                            new Rectangle(x, barRect.Y + pad, 1, innerHeight),
                            null,
                            Color.Black * 0.35f,
                            0f,
                            Vector2.Zero,
                            SpriteEffects.None,
                            depth);
                    }
                }

                DrawBorder(spriteBatch, pixel, barRect, Color.Black * 0.8f, depth);
                spriteBatch.Draw(pixel,
                    new Rectangle(barRect.X + 1, barRect.Y + 1, Math.Max(0, barRect.Width - 2), 1),
                    null,
                    new Color(100, 110, 130) * (72f / 255f),
                    0f,
                    Vector2.Zero,
                    SpriteEffects.None,
                    depth);
            }
        }

        /// <summary>Screen font for <paramref name="pixels"/>; a scale within a few percent of 1 is snapped to 1.</summary>
        private static SpriteFont GetCrispFont(float pixels, out float scale)
        {
            SpriteFont font = GraphicsManager.GetScreenFont(pixels, out scale);
            if (MathF.Abs(scale - 1f) < 0.06f)
                scale = 1f;
            return font;
        }

        private static void DrawHoverLabel(SpriteBatch spriteBatch, Vector3 screen, string name, float renderScale)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || pixel.IsDisposed)
                return;

            float scale = MathF.Max(renderScale, 0.1f);
            var font = GetCrispFont(Constants.BASE_FONT_SIZE * BaseHoverNameScale * scale, out float fontScale);
            Vector2 size = font.MeasureString(name) * fontScale;
            Vector2 textPos = new(MathF.Round(screen.X - size.X * 0.5f), MathF.Round(screen.Y - size.Y));

            int padX = Math.Max(1, (int)MathF.Round(4f * scale));
            int padY = Math.Max(1, (int)MathF.Round(2f * scale));
            var bgRect = new Rectangle(
                (int)textPos.X - padX,
                (int)textPos.Y - padY,
                (int)MathF.Ceiling(size.X) + padX * 2,
                (int)MathF.Ceiling(size.Y) + padY * 2);

            var viewport = spriteBatch.GraphicsDevice.Viewport;
            if (bgRect.Right < 0 || bgRect.Left > viewport.Width || bgRect.Bottom < 0 || bgRect.Top > viewport.Height)
                return;

            // Premultiplied colours (AlphaBlend).
            spriteBatch.Draw(pixel, bgRect, new Color(30, 50, 70) * (150f / 255f));
            float opticalY = Localization.Loc.IsChinese ? -size.Y * 0.09f : 0f;
            Vector2 drawPos = new(textPos.X, MathF.Round(textPos.Y + opticalY));
            spriteBatch.DrawString(font, name, drawPos + Vector2.One, Color.Black * 0.7f, 0f, Vector2.Zero, fontScale,
                SpriteEffects.None, 0f);
            spriteBatch.DrawString(font, name, drawPos, new Color(176, 224, 230, 255), 0f, Vector2.Zero, fontScale,
                SpriteEffects.None, 0f);
        }

        // Authentic MU Season 6 (NewUINameWindow.cpp) monster HP bar & name strip palette:
        // - Name text: RGB(255, 230, 200), Name background strip: RGB(100, 0, 0)
        // - HP bar shadow: ARGB(0x80, 0, 0, 0), Backing: 0xFF330000, Inner track: 0xFF320A00, Segment fill: 0xFFFA0A00
        private static readonly Color S6ClassicNameBg = new(100, 0, 0, 232);
        private static readonly Color S6ClassicNameText = new(255, 230, 200, 255);
        private static readonly Color S6ClassicBarBacking = new(51, 0, 0, 255);
        private static readonly Color S6ClassicBarTrack = new(50, 10, 0, 255);
        private static readonly Color S6ClassicBarSegment = new(250, 10, 0, 255);

        private static void DrawS6ClassicHealthBar(SpriteBatch sb, Texture2D pixel, int centerX, int topY, float? health, int steps, float widthScale, float s6Scale)
        {
            // Mirrors NewUINameWindow.cpp::DrawHealthBar(centerX, topY, health, steps, scale)
            // scaled from 640x480 reference coordinates to the active viewport height.
            int borderH = Math.Max(1, (int)MathF.Round(1.8f * s6Scale));
            int borderW = Math.Max(1, (int)MathF.Round(2.0f * widthScale * s6Scale));
            int sepW = Math.Max(1, (int)MathF.Round(1.0f * MathF.Max(widthScale, 0.65f) * s6Scale));
            float segmentSpan = 96f * widthScale * s6Scale;
            float widthPerStep = segmentSpan / Math.Max(1, steps);
            int segFillW = Math.Max(1, (int)MathF.Round(widthPerStep) - sepW);
            int stepStride = segFillW + sepW;
            int stepsWidth = Math.Max(4, steps * stepStride - sepW);
            int totalWidth = stepsWidth + borderW * 2;
            int innerH = Math.Max(2, (int)MathF.Round(2.2f * s6Scale));
            int totalHeight = innerH + borderH * 2;
            int shadowOffset = Math.Max(1, (int)MathF.Round(1.0f * s6Scale));

            int x = centerX - totalWidth / 2;
            int y = topY;

            // 1. Drop shadow (0x80000000)
            sb.Draw(pixel, new Rectangle(x + shadowOffset, y + shadowOffset, totalWidth, totalHeight), Color.Black * 0.5f);

            // 2. Dark maroon outer backing (0xFF330000)
            sb.Draw(pixel, new Rectangle(x, y, totalWidth, totalHeight), S6ClassicBarBacking);

            // 3. Inner crimson track (0xFF320A00)
            int trackH = Math.Max(1, innerH - Math.Max(0, innerH / 3));
            sb.Draw(pixel, new Rectangle(x + borderW, y + borderH, stepsWidth, trackH), S6ClassicBarTrack);

            // 4. Discrete red health segments (0xFFFA0A00). Null/negative health means unknown (not hit yet) -> full bar.
            float clamped = !health.HasValue || health.Value < 0f ? 1f : Math.Clamp(health.Value, 0f, 1f);
            int stepHp = clamped <= 0f
                ? 0
                : Math.Clamp((int)MathF.Ceiling(clamped * steps - 0.001f), 1, steps);

            int segY = y + borderH;
            int segStartX = x + borderW;
            for (int k = 0; k < stepHp; k++)
            {
                sb.Draw(pixel, new Rectangle(segStartX + k * stepStride, segY, segFillW, innerH), S6ClassicBarSegment);
            }
        }

        private static void DrawS6MonsterOverheadBar(SpriteBatch sb, Vector3 screen, float health, float renderScale)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || pixel.IsDisposed)
                return;

            var viewport = sb.GraphicsDevice.Viewport;
            float s6Scale = Math.Clamp(viewport.Height / 480f, 1.0f, 3.5f);
            int cx = (int)MathF.Round(screen.X);
            int topY = (int)MathF.Round(screen.Y - 4f * s6Scale);
            if (cx < -100 || cx > viewport.Width + 100 || topY < -40 || topY > viewport.Height + 40)
                return;

            // Exact S6 RenderMonsterHealthBars: 8 segments at 3/7 width scale
            DrawS6ClassicHealthBar(sb, pixel, cx, topY, health, steps: 8, widthScale: 3f / 7f, s6Scale: s6Scale);
        }

        private static void DrawS6MonsterOverheadName(SpriteBatch sb, Vector3 screen, string name, bool isHovered)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || pixel.IsDisposed || string.IsNullOrEmpty(name))
                return;

            var viewport = sb.GraphicsDevice.Viewport;
            float s6Scale = Math.Clamp(viewport.Height / 480f, 1.0f, 3.5f);
            int cx = (int)MathF.Round(screen.X);
            int barTopY = (int)MathF.Round(screen.Y - 4f * s6Scale);
            if (cx < -140 || cx > viewport.Width + 140 || barTopY < -40 || barTopY > viewport.Height + 60)
                return;

            float uiScale = Math.Clamp(UiScaler.Scale, 0.85f, 3.0f);
            float mobileBoost = (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) ? 1.05f : 1.0f;
            var font = GetCrispFont(12f * uiScale * mobileBoost, out float fontScale);
            if (font == null)
                return;

            Vector2 size = font.MeasureString(name) * fontScale;
            int padX = Math.Max(5, (int)MathF.Round(6f * uiScale));
            int padY = Math.Max(2, (int)MathF.Round(2f * uiScale));
            int gap = Math.Max(2, (int)MathF.Round(3f * uiScale));

            int bgW = (int)MathF.Ceiling(size.X) + padX * 2;
            int bgH = (int)MathF.Ceiling(size.Y) + padY * 2;
            int bgX = Math.Clamp(cx - bgW / 2, 4, Math.Max(4, viewport.Width - bgW - 4));
            int bgY = Math.Clamp(barTopY - gap - bgH, 4, Math.Max(4, viewport.Height - bgH - 4));
            var bgRect = new Rectangle(bgX, bgY, bgW, bgH);

            // Subtle drop shadow + classic S6 dark crimson backing + thin maroon-gold rim
            sb.Draw(pixel, new Rectangle(bgRect.X + 1, bgRect.Y + 1, bgRect.Width, bgRect.Height), Color.Black * 0.45f);
            Color bgColor = isHovered ? new Color(108, 16, 16) * 0.88f : new Color(76, 12, 12) * 0.84f;
            Color borderColor = isHovered ? new Color(196, 118, 86) * 0.85f : new Color(138, 62, 52) * 0.75f;
            sb.Draw(pixel, bgRect, bgColor);
            DrawBorder(sb, pixel, bgRect, borderColor, 0f);

            float opticalY = Localization.Loc.IsChinese ? -size.Y * 0.08f : 0f;
            Vector2 textPos = new(
                MathF.Round(bgRect.X + padX),
                MathF.Round(bgRect.Y + padY + opticalY));

            Color stroke = Color.Black * 0.86f;
            sb.DrawString(font, name, textPos + new Vector2(-1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, name, textPos + new Vector2(1f, 0f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, name, textPos + new Vector2(0f, -1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, name, textPos + new Vector2(0f, 1f), stroke, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, name, textPos + new Vector2(1f, 1f), Color.Black * 0.92f, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, name, textPos, S6ClassicNameText, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
        }

        private static void DrawS6MonsterTopBanner(SpriteBatch sb, string name, float? health, float renderScale)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || pixel.IsDisposed)
                return;

            // S6 HealthBar::ShouldRenderSelected(healthStatus): hide bar if monster HP reached 0
            if (health.HasValue && health.Value <= 0f)
                return;

            var viewport = sb.GraphicsDevice.Viewport;
            float s6Scale = Math.Clamp(viewport.Height / 480f, 1.0f, 3.5f);
            var font = GetCrispFont(12.5f * s6Scale, out float fontScale);
            if (font == null)
                return;

            Vector2 size = font.MeasureString(name) * fontScale;
            int cx = viewport.Width / 2;
            int topY = Math.Max(4, (int)MathF.Round(4f * s6Scale));
            int padX = Math.Max(6, (int)MathF.Round(6f * s6Scale));
            int padY = Math.Max(2, (int)MathF.Round(2f * s6Scale));

            int bgW = (int)MathF.Ceiling(size.X) + padX * 2;
            int bgH = (int)MathF.Ceiling(size.Y) + padY * 2;
            var nameBgRect = new Rectangle(cx - bgW / 2, topY, bgW, bgH);

            // Classic S6 crimson name box: SetBgColor(100, 0, 0, 255) + SetTextColor(255, 230, 200, 255)
            sb.Draw(pixel, new Rectangle(nameBgRect.X + 1, nameBgRect.Y + 1, nameBgRect.Width, nameBgRect.Height), Color.Black * 0.45f);
            sb.Draw(pixel, nameBgRect, S6ClassicNameBg);

            float opticalY = Localization.Loc.IsChinese ? -size.Y * 0.08f : 0f;
            Vector2 textPos = new(MathF.Round(cx - size.X * 0.5f), MathF.Round(nameBgRect.Y + padY + opticalY));
            sb.DrawString(font, name, textPos + Vector2.One, Color.Black * 0.8f, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);
            sb.DrawString(font, name, textPos, S6ClassicNameText, 0f, Vector2.Zero, fontScale, SpriteEffects.None, 0f);

            // Classic S6 20-segment full-width bar directly below the monster name (DrawHealthBar(320, 15, c->HealthStatus, 20, 1.f))
            int barTopY = nameBgRect.Bottom + Math.Max(2, (int)MathF.Round(2.5f * s6Scale));
            DrawS6ClassicHealthBar(sb, pixel, cx, barTopY, health, steps: 20, widthScale: 1.0f, s6Scale: s6Scale);
        }

        private static void DrawBorder(SpriteBatch spriteBatch, Texture2D pixel, Rectangle rect, Color color, float depth)
        {
            if (rect.Width <= 0 || rect.Height <= 0)
                return;

            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, rect.Width, 1), null, color, 0f, Vector2.Zero, SpriteEffects.None, depth);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1), null, color, 0f, Vector2.Zero, SpriteEffects.None, depth);
            spriteBatch.Draw(pixel, new Rectangle(rect.X, rect.Y, 1, rect.Height), null, color, 0f, Vector2.Zero, SpriteEffects.None, depth);
            spriteBatch.Draw(pixel, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height), null, color, 0f, Vector2.Zero, SpriteEffects.None, depth);
        }
    }
}

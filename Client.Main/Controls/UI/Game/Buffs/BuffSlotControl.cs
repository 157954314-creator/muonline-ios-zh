#nullable enable
using System;
using System.Threading.Tasks;
using Client.Main.Content;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Controllers;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Buffs
{
    /// <summary>
    /// Single visual buff slot with framed background, centered icon, time bar, and tooltip.
    /// </summary>
    public sealed class BuffSlotControl : UIControl
    {
        private ActiveBuffState? _buff;
        private Texture2D? _iconTexture;
        private Rectangle _iconSource;
        private Texture2D? _charmPreviewTexture;
        private ItemDefinition? _charmDefinition;
        private bool _showTooltip;
        private DateTime _pinnedTooltipUntilUtc = DateTime.MinValue;
        private string? _pendingTexturePath;

        private const int CharmPreviewCacheSize = 64;

        public static readonly int DefaultSlotWidth = BuffIconAtlas.IconWidth + 4;
        public static readonly int DefaultSlotHeight = BuffIconAtlas.IconHeight + 6;

        private static bool IsItemIconBuff(ActiveBuffState? buff)
            => buff != null && (buff.IsPassiveCharm || buff.IsEquippedPet);

        public ActiveBuffState? Buff
        {
            get => _buff;
            set
            {
                bool sameItemSlot =
                    IsItemIconBuff(_buff) && IsItemIconBuff(value) &&
                    _buff!.IsEquippedPet == value!.IsEquippedPet &&
                    _buff.CharmItemGroup == value.CharmItemGroup &&
                    _buff.CharmItemId == value.CharmItemId;

                _buff = value;
                if (!sameItemSlot)
                {
                    _showTooltip = false;
                    RefreshIconTexture();
                }
            }
        }

        public BuffSlotControl()
        {
            AutoViewSize = false;
            Interactive = true;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            ControlSize = new Point(DefaultSlotWidth, DefaultSlotHeight);
            ViewSize = ControlSize;
        }

        public void SetSlotSize(int width, int height)
        {
            width = Math.Max(BuffIconAtlas.IconWidth + 2, width);
            height = Math.Max(BuffIconAtlas.IconHeight + 6, height);

            if (ControlSize.X == width && ControlSize.Y == height)
            {
                return;
            }

            ControlSize = new Point(width, height);
            ViewSize = ControlSize;
        }

        public override async Task Load()
        {
            foreach (string texturePath in BuffIconAtlas.TexturePaths)
            {
                await TextureLoader.Instance.Prepare(texturePath);
            }

            await base.Load();
            RefreshIconTexture();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (_buff == null)
            {
                _showTooltip = false;
                _pinnedTooltipUntilUtc = DateTime.MinValue;
                return;
            }

            if (IsItemIconBuff(_buff))
            {
                EnsureCharmPreviewCached();
            }

            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                var mouse = MuGame.Instance.UiMouseState;
                var prev = MuGame.Instance.PrevUiMouseState;
                bool justPressed = mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed &&
                                   prev.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Released;
                if (justPressed)
                {
                    if (DisplayRectangle.Contains(mouse.Position))
                    {
                        _pinnedTooltipUntilUtc = _pinnedTooltipUntilUtc > DateTime.UtcNow
                            ? DateTime.MinValue
                            : DateTime.UtcNow.AddSeconds(4.0);
                        Scene?.SetMouseInputConsumed();
                    }
                    else
                    {
                        _pinnedTooltipUntilUtc = DateTime.MinValue;
                    }
                }

                _showTooltip = IsMouseOver || DateTime.UtcNow < _pinnedTooltipUntilUtc;
            }
            else
            {
                _showTooltip = IsMouseOver;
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

            DrawSlotFrame(spriteBatch);

            if (_buff == null)
            {
                return;
            }

            if (IsItemIconBuff(_buff))
            {
                DrawCharmIcon(spriteBatch);
                if (_buff.IsEquippedPet)
                {
                    DrawPetLifeBar(spriteBatch);
                }
                else
                {
                    DrawCharmBadge(spriteBatch);
                }
                return;
            }

            if (_iconTexture == null || _iconTexture.IsDisposed)
            {
                RefreshIconTexture();
            }

            if (_iconTexture == null || _iconTexture.IsDisposed)
            {
                return;
            }

            DrawIcon(spriteBatch);
            DrawTimeBar(spriteBatch);
        }

        public override void DrawAfter(GameTime gameTime)
        {
            base.DrawAfter(gameTime);

            if (!Visible || !_showTooltip || _buff == null)
                return;

            var spriteBatch = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            var font = GraphicsManager.Instance.SmallFont ?? GraphicsManager.Instance.Font;
            if (spriteBatch == null || pixel == null || font == null)
                return;

            string name = string.IsNullOrEmpty(_buff.Name)
                ? BuffManager.GetBuffName((BuffEffectId)_buff.EffectId)
                : _buff.Name;
            string timeText = FormatBuffTime(_buff);
            string tooltip = string.IsNullOrWhiteSpace(_buff.ValueText)
                ? $"{name}\n{timeText}"
                : $"{name}\n{_buff.ValueText}\n{timeText}";

            float scale = GraphicsManager.Instance.SmallFont != null ? 0.85f : 0.52f;
            Vector2 textSize = font.MeasureString(tooltip) * scale;
            int padding = 6;
            int tooltipWidth = (int)textSize.X + padding * 2;
            int tooltipHeight = (int)textSize.Y + padding * 2 + 2;

            Point mouse = MuGame.Instance.UiMouseState.Position;
            int x = Math.Clamp(mouse.X + 12, 2, Math.Max(2, UiScaler.VirtualSize.X - tooltipWidth - 2));
            int y = Math.Clamp(mouse.Y + 12, 2, Math.Max(2, UiScaler.VirtualSize.Y - tooltipHeight - 2));

            var tooltipRect = new Rectangle(x, y, tooltipWidth, tooltipHeight);
            if (SpriteBatchScope.BatchIsBegun)
            {
                DrawTooltip(spriteBatch, pixel, font, tooltipRect, tooltip, padding, scale);
            }
            else
            {
                using (new SpriteBatchScope(
                    spriteBatch,
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    transform: UiScaler.SpriteTransform))
                {
                    DrawTooltip(spriteBatch, pixel, font, tooltipRect, tooltip, padding, scale);
                }
            }
        }

        private static void DrawTooltip(
            SpriteBatch spriteBatch,
            Texture2D pixel,
            SpriteFont font,
            Rectangle tooltipRect,
            string tooltip,
            int padding,
            float scale)
        {
            spriteBatch.Draw(pixel, tooltipRect, ModernHudTheme.BorderOuter);
            var inner = new Rectangle(tooltipRect.X + 1, tooltipRect.Y + 1,
                Math.Max(1, tooltipRect.Width - 2), Math.Max(1, tooltipRect.Height - 2));
            UiDrawHelper.DrawVerticalGradient(spriteBatch, inner,
                new Color(20, 24, 32, 248), new Color(11, 13, 18, 255));

            spriteBatch.DrawString(font, tooltip,
                new Vector2(inner.X + padding, inner.Y + padding),
                ModernHudTheme.TextWhite, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawSlotFrame(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
            {
                return;
            }

            Rectangle rect = DisplayRectangle;

            if (IsItemIconBuff(_buff))
            {
                // Ornate dark-gold double frame for equipped pets and backpack passive charms (visually distinct from skill buffs).
                spriteBatch.Draw(pixel, rect, new Color(214, 172, 78) * Alpha);

                Rectangle inner = new(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
                UiDrawHelper.DrawVerticalGradient(
                    spriteBatch,
                    inner,
                    new Color(34, 27, 18, 244) * Alpha,
                    new Color(14, 12, 16, 250) * Alpha);

                // Subtle inner warm-gold bevel highlight + corner dots
                if (inner.Width > 2 && inner.Height > 2)
                {
                    Color innerGold = new Color(245, 212, 124, 95) * Alpha;
                    spriteBatch.Draw(pixel, new Rectangle(inner.X, inner.Y, inner.Width, 1), innerGold);
                    spriteBatch.Draw(pixel, new Rectangle(inner.X, inner.Bottom - 1, inner.Width, 1), innerGold);
                    spriteBatch.Draw(pixel, new Rectangle(inner.X, inner.Y, 1, inner.Height), innerGold);
                    spriteBatch.Draw(pixel, new Rectangle(inner.Right - 1, inner.Y, 1, inner.Height), innerGold);
                }
                return;
            }

            spriteBatch.Draw(pixel, rect, ModernHudTheme.BorderOuter * Alpha);

            Rectangle defaultInner = new(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            spriteBatch.Draw(pixel, defaultInner, ModernHudTheme.SlotBg * Alpha);
        }

        private void DrawIcon(SpriteBatch spriteBatch)
        {
            Rectangle rect = DisplayRectangle;

            int innerWidth = Math.Max(1, rect.Width - 2);
            int innerHeight = Math.Max(1, rect.Height - 6); // leave space for time bar

            float fitScale = MathF.Min(
                innerWidth / (float)BuffIconAtlas.IconWidth,
                innerHeight / (float)BuffIconAtlas.IconHeight);

            int drawWidth = Math.Max(1, (int)MathF.Round(BuffIconAtlas.IconWidth * fitScale));
            int drawHeight = Math.Max(1, (int)MathF.Round(BuffIconAtlas.IconHeight * fitScale));

            var iconRect = new Rectangle(
                rect.X + (rect.Width - drawWidth) / 2,
                rect.Y + 1 + (innerHeight - drawHeight) / 2,
                drawWidth,
                drawHeight);

            spriteBatch.Draw(_iconTexture!, iconRect, _iconSource, Color.White * Alpha);
        }

        private void EnsureCharmPreviewCached()
        {
            if (!IsItemIconBuff(_buff))
            {
                return;
            }

            if (_charmDefinition == null && _buff!.CharmItemGroup > 0 && _buff.CharmItemId >= 0)
            {
                _charmDefinition = ItemDatabase.GetItemDefinition(_buff.CharmItemGroup, _buff.CharmItemId);
            }

            if (_charmDefinition == null)
            {
                return;
            }

            if (_charmPreviewTexture != null && !_charmPreviewTexture.IsDisposed)
            {
                return;
            }

            string? texPath = _charmDefinition.TexturePath;
            if (!string.IsNullOrWhiteSpace(texPath) && texPath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
            {
                _charmPreviewTexture =
                    BmdPreviewRenderer.TryGetCachedPreview(_charmDefinition, CharmPreviewCacheSize, CharmPreviewCacheSize)
                    ?? BmdPreviewRenderer.GetPreview(_charmDefinition, CharmPreviewCacheSize, CharmPreviewCacheSize);
            }
            else if (!string.IsNullOrWhiteSpace(texPath))
            {
                _charmPreviewTexture = TextureLoader.Instance.GetTexture2D(texPath);
                if (_charmPreviewTexture == null && !string.Equals(_pendingTexturePath, texPath, StringComparison.OrdinalIgnoreCase))
                {
                    _pendingTexturePath = texPath;
                    string pathToLoad = texPath;
                    _ = Task.Run(async () =>
                    {
                        try { await TextureLoader.Instance.PrepareAndGetTexture(pathToLoad).ConfigureAwait(false); }
                        catch { }
                        finally
                        {
                            if (string.Equals(_pendingTexturePath, pathToLoad, StringComparison.OrdinalIgnoreCase))
                                _pendingTexturePath = null;
                        }
                    });
                }
            }
        }

        private void DrawCharmIcon(SpriteBatch spriteBatch)
        {
            var tex = _charmPreviewTexture;
            if ((tex == null || tex.IsDisposed) && _charmDefinition != null)
            {
                string? texPath = _charmDefinition.TexturePath;
                if (!string.IsNullOrWhiteSpace(texPath) && texPath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
                {
                    tex = BmdPreviewRenderer.TryGetCachedPreview(_charmDefinition, CharmPreviewCacheSize, CharmPreviewCacheSize);
                    _charmPreviewTexture = tex;
                }
            }

            if (tex == null || tex.IsDisposed)
            {
                return;
            }

            Rectangle rect = DisplayRectangle;
            int pad = 2;
            int availW = Math.Max(4, rect.Width - pad * 2);
            int availH = Math.Max(4, rect.Height - pad * 2 - 4); // bias slightly upward to leave breathing room for corner badge

            float fit = MathF.Min(availW / (float)tex.Width, availH / (float)tex.Height);
            int drawW = Math.Max(4, (int)MathF.Round(tex.Width * fit));
            int drawH = Math.Max(4, (int)MathF.Round(tex.Height * fit));

            var iconRect = new Rectangle(
                rect.X + (rect.Width - drawW) / 2,
                rect.Y + pad + (availH - drawH) / 2,
                drawW,
                drawH);

            spriteBatch.Draw(tex, iconRect, Color.White * Alpha);
        }

        private void DrawCharmBadge(SpriteBatch spriteBatch)
        {
            if (_buff == null || string.IsNullOrEmpty(_buff.CharmBadge))
            {
                return;
            }

            var pixel = GraphicsManager.Instance.Pixel;
            var font = GraphicsManager.Instance.SmallFont ?? GraphicsManager.Instance.Font;
            if (pixel == null || font == null)
            {
                return;
            }

            Rectangle rect = DisplayRectangle;
            string badge = _buff.CharmBadge;
            float baseScale = GraphicsManager.Instance.SmallFont != null ? 0.56f : 0.34f;
            Vector2 measured = font.MeasureString(badge) * baseScale;

            int maxBadgeW = Math.Max(10, rect.Width - 4);
            if (measured.X > maxBadgeW - 4 && measured.X > 0.01f)
            {
                float shrink = (maxBadgeW - 4) / measured.X;
                baseScale *= shrink;
                measured = font.MeasureString(badge) * baseScale;
            }

            int pillW = Math.Clamp((int)MathF.Ceiling(measured.X) + 4, 12, rect.Width - 2);
            int pillH = Math.Clamp((int)MathF.Ceiling(measured.Y) + 1, 9, Math.Max(10, rect.Height / 2));

            var pillRect = new Rectangle(
                rect.Right - pillW - 1,
                rect.Bottom - pillH - 1,
                pillW,
                pillH);

            spriteBatch.Draw(pixel, pillRect, new Color(12, 10, 8, 222) * Alpha);
            spriteBatch.Draw(pixel, new Rectangle(pillRect.X, pillRect.Y, pillRect.Width, 1), new Color(218, 178, 86, 175) * Alpha);

            var textPos = new Vector2(
                pillRect.X + (pillRect.Width - measured.X) * 0.5f,
                pillRect.Y + (pillRect.Height - measured.Y) * 0.5f);

            spriteBatch.DrawString(font, badge, textPos, new Color(255, 226, 138) * Alpha, 0f, Vector2.Zero, baseScale, SpriteEffects.None, 0f);
        }

        /// <summary>
        /// Draws a thin colored bar at the bottom of the slot showing buff age.
        /// Full = just applied, shrinking = aging.
        /// </summary>
        private static string FormatBuffTime(ActiveBuffState buff)
        {
            bool zh = Localization.Loc.IsChinese;
            if (buff.IsEquippedPet)
            {
                int max = Math.Max(1, buff.PetLifeMax);
                int cur = Math.Clamp(buff.PetLifeCurrent, 0, max);
                int pct = (int)MathF.Round((cur * 100f) / max);
                return zh
                    ? $"宠物生命：{cur} / {max}（{pct}%）"
                    : $"Pet HP: {cur} / {max} ({pct}%)";
            }

            if (buff.IsPassiveCharm)
            {
                return zh ? "背包内自动生效（移出即失效）" : "Active in inventory (remove to disable)";
            }

            var remaining = buff.GetRemainingTime(DateTime.UtcNow);
            if (remaining.HasValue)
            {
                var value = remaining.Value;
                string approx = buff.DurationFromServer ? string.Empty : "~";
                int totalSeconds = (int)Math.Ceiling(value.TotalSeconds);
                if (totalSeconds <= 0)
                    return zh ? "即将结束" : "Ending soon";

                int hours = totalSeconds / 3600;
                int minutes = (totalSeconds % 3600) / 60;
                int seconds = totalSeconds % 60;
                if (hours >= 1)
                    return zh
                        ? $"剩余 {approx}{hours}小时{minutes:00}分"
                        : $"{approx}{hours}h {minutes:00}m remaining";
                if (minutes < 1)
                    return zh
                        ? $"剩余 {approx}{seconds}秒"
                        : $"{approx}{seconds}s remaining";
                return zh
                    ? $"剩余 {approx}{minutes}分{seconds:00}秒"
                    : $"{approx}{minutes}m {seconds:00}s remaining";
            }

            var elapsed = DateTime.UtcNow - buff.ActivatedAt;
            if (elapsed.TotalHours >= 1)
                return zh
                    ? $"已持续 {(int)elapsed.TotalHours}小时{elapsed.Minutes:00}分"
                    : $"{(int)elapsed.TotalHours}h {elapsed.Minutes:00}m active";
            if (elapsed.TotalSeconds < 60)
                return zh
                    ? $"已持续 {(int)elapsed.TotalSeconds}秒"
                    : $"{(int)elapsed.TotalSeconds}s active";
            return zh
                ? $"已持续 {(int)elapsed.TotalMinutes}分"
                : $"{(int)elapsed.TotalMinutes}m active";
        }

        private void DrawPetLifeBar(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _buff == null)
            {
                return;
            }

            Rectangle rect = DisplayRectangle;
            int barHeight = 4;
            var barRect = new Rectangle(rect.X + 2, rect.Bottom - barHeight - 2,
                Math.Max(1, rect.Width - 4), barHeight);

            float ratio = MathHelper.Clamp(_buff.PetLifeCurrent / (float)Math.Max(1, _buff.PetLifeMax), 0f, 1f);
            Color fillColor = ratio <= 0.2f
                ? new Color(226, 62, 54)
                : ratio <= 0.5f
                    ? new Color(238, 186, 68)
                    : new Color(82, 224, 128);

            spriteBatch.Draw(pixel, barRect, new Color(10, 8, 8, 225) * Alpha);
            int maxInner = Math.Max(1, barRect.Width - 2);
            int fillW = _buff.PetLifeCurrent <= 0 ? 0 : Math.Clamp((int)MathF.Round(maxInner * ratio), 1, maxInner);
            if (fillW > 0)
            {
                spriteBatch.Draw(pixel, new Rectangle(barRect.X + 1, barRect.Y + 1, fillW, Math.Max(1, barRect.Height - 2)), fillColor * Alpha);
            }
        }

        private void DrawTimeBar(SpriteBatch spriteBatch)
        {
            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null || _buff == null) return;

            Rectangle rect = DisplayRectangle;
            int barHeight = 3;
            var barRect = new Rectangle(rect.X + 2, rect.Bottom - barHeight - 2,
                Math.Max(1, rect.Width - 4), barHeight);

            // Color based on buff type
            Color barColor = _buff.IsPassiveCharm
                ? new Color(82, 236, 138)
                : _buff.EffectId switch
                {
                    1 => new Color(255, 60, 40),   // Greater Damage - red
                    2 => new Color(40, 200, 60),   // Greater Defense - green
                    3 => new Color(180, 95, 255),  // Elf Soldier - violet
                    4 => new Color(40, 80, 255),   // Soul Barrier - blue
                    8 => new Color(255, 200, 40),  // Swell Life - gold
                    5 => new Color(255, 150, 40),  // Critical Damage - orange
                    81 => new Color(200, 60, 255), // Berserker - purple
                    _ => new Color(160, 160, 160)  // default gray
                };

            spriteBatch.Draw(pixel, barRect, ModernHudTheme.BorderOuter * Alpha);
            float ratio = 1f;
            var remaining = _buff.GetRemainingTime(DateTime.UtcNow);
            if (remaining.HasValue && _buff.Duration.HasValue && _buff.Duration.Value.TotalSeconds > 0)
                ratio = MathHelper.Clamp((float)(remaining.Value.TotalSeconds / _buff.Duration.Value.TotalSeconds), 0f, 1f);

            int innerWidth = Math.Max(1, (int)MathF.Round((barRect.Width - 2) * ratio));
            var innerBar = new Rectangle(barRect.X + 1, barRect.Y + 1,
                innerWidth, Math.Max(1, barRect.Height - 2));
            spriteBatch.Draw(pixel, innerBar, barColor * Alpha);
        }

        private void RefreshIconTexture()
        {
            _iconTexture = null;
            _charmPreviewTexture = null;
            _charmDefinition = null;

            if (_buff == null)
            {
                _pendingTexturePath = null;
                return;
            }

            if (IsItemIconBuff(_buff))
            {
                _pendingTexturePath = null;
                if (_buff!.CharmItemGroup > 0 && _buff.CharmItemId >= 0)
                {
                    _charmDefinition = ItemDatabase.GetItemDefinition(_buff.CharmItemGroup, _buff.CharmItemId);
                    if (_charmDefinition != null &&
                        !string.IsNullOrWhiteSpace(_charmDefinition.TexturePath) &&
                        _charmDefinition.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
                    {
                        _charmPreviewTexture = BmdPreviewRenderer.TryGetCachedPreview(_charmDefinition, CharmPreviewCacheSize, CharmPreviewCacheSize);
                    }
                }
                return;
            }

            if (!BuffIconAtlas.TryResolve(_buff.EffectId, out var frame))
            {
                _pendingTexturePath = null;
                return;
            }

            _iconSource = frame.SourceRectangle;
            _iconTexture = TextureLoader.Instance.GetTexture2D(frame.TexturePath);

            // Self-heal if TextureLoader evicted the buff atlas before the first buff arrived
            if (_iconTexture == null && !string.Equals(_pendingTexturePath, frame.TexturePath, StringComparison.OrdinalIgnoreCase))
            {
                _pendingTexturePath = frame.TexturePath;
                string pathToLoad = frame.TexturePath;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await TextureLoader.Instance.PrepareAndGetTexture(pathToLoad).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Retry on next draw if transient
                    }
                    finally
                    {
                        if (string.Equals(_pendingTexturePath, pathToLoad, StringComparison.OrdinalIgnoreCase))
                        {
                            _pendingTexturePath = null;
                        }
                    }
                });
            }
        }
    }
}

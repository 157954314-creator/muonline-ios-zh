#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Content;
using Client.Main.Controls.UI.Common;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Controls.UI.Game.Inventory;
using Client.Main.Controls.UI.Game.Trade;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controls.UI.Game.Hud
{
    /// <summary>
    /// Renders equipment durability warnings in a compact, click-through overlay.
    /// </summary>
    public sealed class EquipmentDurabilityHud : UIControl
    {
        private const int EquipmentSlotCount = 12;
        private const byte HelperSlot = 8;
        private const int BaseTopOffset = 54;
        private const int MobileFallbackTopOffset = 80;
        private const int BaseIconSize = 40;
        private const int BaseIconGap = 4;
        private const int IconPreviewCacheSize = 96;
        private const int SelfRepairEnableLevel = 50;

        private readonly CharacterState _characterState;
        private readonly List<DurabilityWarningEntry> _entries = new();
        private readonly Dictionary<string, Texture2D> _iconTextureCache = new(StringComparer.OrdinalIgnoreCase);

        private Point _lastVirtualSize = Point.Zero;
        private SpriteFont? _font;
        private bool _isDirty = true;

        private int _iconSize = BaseIconSize;
        private int _iconGap = BaseIconGap;
        private int _startY;
        private int _lastTopBarBottom = -1;
        private float _uiScale = 1f;
        private double _timeSeconds;

        private DurabilityWarningEntry? _hoveredEntry;
        private Rectangle _panelBounds = Rectangle.Empty;
        private Rectangle _repairChipRect = Rectangle.Empty;
        private bool _repairChipHovered;
        private bool _wasPointerPressedInside;

        /// <summary>
        /// Optional provider returning the bottom Y coordinate (in virtual UI pixels) of the top HUD bar
        /// (location bar / MU Helper bar) so durability warnings always sit cleanly underneath without overlap.
        /// </summary>
        public Func<int>? TopBarBottomProvider { get; set; }

        private static bool IsMobileTouch => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private enum WarningSeverity
        {
            Warning,
            Serious,
            Critical
        }

        private sealed class DurabilityWarningEntry
        {
            public byte Slot { get; init; }
            public ItemDefinition Definition { get; init; } = null!;
            public int Durability { get; init; }
            public int MaxDurability { get; init; }
            public WarningSeverity Severity { get; init; }
            public Rectangle Rect { get; set; }
        }

        public EquipmentDurabilityHud(CharacterState characterState)
        {
            _characterState = characterState;

            AutoViewSize = false;
            Interactive = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            _characterState.InventoryChanged += OnInventoryStateChanged;
            _characterState.EquipmentChanged += OnInventoryStateChanged;

            RefreshLayout();
        }

        public override void Dispose()
        {
            _characterState.InventoryChanged -= OnInventoryStateChanged;
            _characterState.EquipmentChanged -= OnInventoryStateChanged;
            base.Dispose();
        }

        protected override void OnScreenSizeChanged()
        {
            base.OnScreenSizeChanged();
            _lastVirtualSize = Point.Zero;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (Status != GameControlStatus.Ready || !Visible)
            {
                Interactive = false;
                return;
            }

            _timeSeconds = gameTime.TotalGameTime.TotalSeconds;

            RefreshLayout();

            if (_isDirty)
            {
                if (!IsBlockedByModalOverlay())
                {
                    RebuildWarnings();
                }
            }
            else
            {
                LayoutWarningRects();
            }

            EnsureWarningIconsCached();
            UpdateInteraction();
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible || _entries.Count == 0 || IsBlockedByModalOverlay())
            {
                return;
            }

            var spriteBatch = GraphicsManager.Instance.Sprite;
            var pixel = GraphicsManager.Instance.Pixel;
            if (spriteBatch == null || pixel == null)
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
                _font ??= GraphicsManager.Instance.Font;

                DrawPanelBackground(spriteBatch, pixel);

                for (int i = 0; i < _entries.Count; i++)
                {
                    DrawWarningIcon(spriteBatch, pixel, _entries[i]);
                }

                DrawRepairChip(spriteBatch, pixel);
                DrawTooltip(spriteBatch, pixel);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void OnInventoryStateChanged()
        {
            MuGame.ScheduleOnMainThread(() => _isDirty = true);
        }

        private void RefreshLayout()
        {
            Point virtualSize = UiScaler.VirtualSize;
            int topBarBottom = TopBarBottomProvider?.Invoke() ?? 0;
            if (virtualSize == _lastVirtualSize && topBarBottom == _lastTopBarBottom)
            {
                return;
            }

            _lastVirtualSize = virtualSize;
            _lastTopBarBottom = topBarBottom;

            float scaleX = virtualSize.X / 1024f;
            float scaleY = virtualSize.Y / 768f;
            _uiScale = Math.Clamp(MathF.Min(scaleX, scaleY), 0.82f, 1.28f);

            _iconSize = ScaleValue(IsMobileTouch ? 42 : BaseIconSize, _uiScale);
            _iconGap = Math.Max(2, ScaleValue(BaseIconGap, _uiScale));

            int fallbackTop = ScaleValue(IsMobileTouch ? MobileFallbackTopOffset : BaseTopOffset, _uiScale);
            int belowBar = topBarBottom > 0 ? topBarBottom + ScaleValue(8, _uiScale) : fallbackTop;
            _startY = Math.Max(fallbackTop, belowBar);
        }

        private void RebuildWarnings()
        {
            _entries.Clear();

            if (IsTradeVisible())
            {
                return;
            }

            _isDirty = false;

            var items = _characterState.GetInventoryItems();
            for (byte slot = 0; slot < EquipmentSlotCount; slot++)
            {
                if (slot == HelperSlot || !items.TryGetValue(slot, out byte[]? itemData) || itemData == null || itemData.Length == 0)
                {
                    continue;
                }

                if (TryCreateEntry(slot, itemData, out var entry))
                {
                    _entries.Add(entry);
                }
            }

            LayoutWarningRects();
        }

        private bool TryCreateEntry(byte slot, byte[] itemData, out DurabilityWarningEntry entry)
        {
            entry = null!;

            var definition = ItemDatabase.GetItemDefinition(itemData);
            if (definition == null)
            {
                return false;
            }

            var details = ItemDatabase.ParseItemDetails(itemData);
            if (IsArrowOrBolt(definition) || IsIgnoredWizardRing(definition, details.Level))
            {
                return false;
            }

            bool isStaff = definition.Group == 5;
            int maxDurability = ItemUiHelper.CalculateMaxDurability(definition, details, isStaff);
            if (maxDurability <= 0)
            {
                return false;
            }

            int durability = ItemDatabase.GetItemDurability(itemData);
            if (durability > maxDurability * 0.5f)
            {
                return false;
            }

            entry = new DurabilityWarningEntry
            {
                Slot = slot,
                Definition = definition,
                Durability = durability,
                MaxDurability = maxDurability,
                Severity = ResolveSeverity(durability, maxDurability)
            };

            return true;
        }

        private void LayoutWarningRects()
        {
            if (_entries.Count == 0 || IsBlockedByModalOverlay())
            {
                _panelBounds = Rectangle.Empty;
                _repairChipRect = Rectangle.Empty;
                Interactive = false;
                X = 0;
                Y = 0;
                ControlSize = new Point(1, 1);
                ViewSize = ControlSize;
                return;
            }

            int chipWidth = ScaleValue(IsMobileTouch ? 64 : 52, _uiScale);
            int iconsWidth = (_entries.Count * _iconSize) + Math.Max(0, _entries.Count - 1) * _iconGap;
            int totalWidth = iconsWidth + _iconGap + chipWidth;
            int left = Math.Max(ScaleValue(8, _uiScale), (UiScaler.VirtualSize.X - totalWidth) / 2);

            for (int i = 0; i < _entries.Count; i++)
            {
                int x = left + i * (_iconSize + _iconGap);
                int y = _startY;
                _entries[i].Rect = new Rectangle(x, y, _iconSize, _iconSize);
            }

            _repairChipRect = new Rectangle(left + iconsWidth + _iconGap, _startY, chipWidth, _iconSize);

            int pad = Math.Max(4, ScaleValue(4, _uiScale));
            _panelBounds = new Rectangle(
                left - pad,
                _startY - pad,
                totalWidth + pad * 2,
                _iconSize + pad * 2);

            // Tight hit bounds around ONLY the warning bar so the rest of the screen remains click-through.
            X = _panelBounds.X;
            Y = _panelBounds.Y;
            ControlSize = new Point(_panelBounds.Width, _panelBounds.Height);
            ViewSize = ControlSize;
            Interactive = true;
        }

        private void EnsureWarningIconsCached()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                var def = _entries[i].Definition;
                if (string.IsNullOrWhiteSpace(def.TexturePath) ||
                    !def.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (BmdPreviewRenderer.TryGetCachedPreview(def, IconPreviewCacheSize, IconPreviewCacheSize) == null)
                {
                    BmdPreviewRenderer.GetPreview(def, IconPreviewCacheSize, IconPreviewCacheSize);
                }
            }
        }

        private void UpdateInteraction()
        {
            _hoveredEntry = null;
            _repairChipHovered = false;

            if (_entries.Count == 0 || _panelBounds.IsEmpty || IsBlockedByModalOverlay())
            {
                _wasPointerPressedInside = false;
                return;
            }

            var mouse = MuGame.Instance.UiMouseState;
            var prev = MuGame.Instance.PrevUiMouseState;
            Point pos = mouse.Position;

            bool insidePanel = _panelBounds.Contains(pos);
            if (insidePanel)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Rect.Contains(pos))
                    {
                        _hoveredEntry = _entries[i];
                        break;
                    }
                }
                _repairChipHovered = _repairChipRect.Contains(pos);
            }

            bool down = mouse.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
            bool prevDown = prev.LeftButton == Microsoft.Xna.Framework.Input.ButtonState.Pressed;
            bool isTopmost = Scene == null || ReferenceEquals(Scene.MouseControl, this);

            if (insidePanel && isTopmost && down && !prevDown)
            {
                _wasPointerPressedInside = true;
                Scene?.SetMouseInputConsumed();
            }
            else if (_wasPointerPressedInside)
            {
                Scene?.SetMouseInputConsumed();
                if (!down)
                {
                    _wasPointerPressedInside = false;
                    if (insidePanel)
                    {
                        HandleQuickRepairTap();
                    }
                }
            }
        }

        private void HandleQuickRepairTap()
        {
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");

            bool npcRepairOpen = NpcShopControl.IsOpen && NpcShopControl.Instance?.IsRepairShop == true;
            if (npcRepairOpen || _characterState.Level >= SelfRepairEnableLevel)
            {
                // Repair ONLY the exact low-durability equipped slots currently shown on this HUD bar
                // so the count in the confirmation/warning dialog matches what the player sees.
                var warnedSlots = new byte[_entries.Count];
                for (int i = 0; i < _entries.Count; i++)
                {
                    warnedSlots[i] = _entries[i].Slot;
                }
                InventoryControl.Instance?.PromptRepairAllDamagedItems(npcDiscount: npcRepairOpen, onlyEquippedSlots: warnedSlots);
                return;
            }

            string msg = Localization.Loc.IsChinese
                ? $"当前有 {_entries.Count} 件装备耐久偏低！{SelfRepairEnableLevel} 级前请找铁匠/武器店 NPC 修理（{SelfRepairEnableLevel} 级后点此可随身一键修理）。"
                : $"{_entries.Count} equipped item(s) have low durability. Visit a repair NPC before level {SelfRepairEnableLevel}.";

            if (Scene is Scenes.GameScene gameScene)
            {
                gameScene.ShowNotificationMessage(
                    MUnique.OpenMU.Network.Packets.ServerToClient.ServerMessage.MessageType.GoldenCenter,
                    msg);
                gameScene.ChatLog?.AddMessage("系统", msg, MessageType.System);
            }
            else
            {
                RequestDialog.ShowInfo(msg);
            }
        }

        private void DrawPanelBackground(SpriteBatch spriteBatch, Texture2D pixel)
        {
            if (_panelBounds.IsEmpty)
            {
                return;
            }

            spriteBatch.Draw(pixel, _panelBounds, ModernHudTheme.BorderOuter * Alpha);

            var inner = new Rectangle(
                _panelBounds.X + 1,
                _panelBounds.Y + 1,
                Math.Max(1, _panelBounds.Width - 2),
                Math.Max(1, _panelBounds.Height - 2));
            UiDrawHelper.DrawVerticalGradient(spriteBatch, inner,
                new Color(24, 20, 18, 232) * Alpha,
                new Color(12, 10, 10, 240) * Alpha);

            Color topLine = HasCriticalEntry() ? ModernHudTheme.Danger : ModernHudTheme.Accent;
            spriteBatch.Draw(pixel,
                new Rectangle(inner.X + 1, inner.Y, Math.Max(1, inner.Width - 2), 1),
                topLine * 0.72f * Alpha);
        }

        private void DrawRepairChip(SpriteBatch spriteBatch, Texture2D pixel)
        {
            if (_repairChipRect.IsEmpty)
            {
                return;
            }

            bool npcRepairOpen = NpcShopControl.IsOpen && NpcShopControl.Instance?.IsRepairShop == true;
            bool canOneTap = npcRepairOpen || _characterState.Level >= SelfRepairEnableLevel;
            bool hovered = _repairChipHovered || _wasPointerPressedInside;

            Color borderColor = !canOneTap
                ? new Color(150, 128, 92)
                : hovered
                    ? new Color(255, 224, 120)
                    : HasCriticalEntry() ? ModernHudTheme.Danger : new Color(230, 168, 56);
            Color topColor = !canOneTap
                ? new Color(56, 48, 38, 235)
                : hovered
                    ? new Color(168, 96, 26, 245)
                    : HasCriticalEntry() ? new Color(138, 42, 34, 240) : new Color(128, 76, 22, 240);
            Color botColor = !canOneTap
                ? new Color(32, 28, 24, 240)
                : hovered
                    ? new Color(110, 58, 12, 250)
                    : HasCriticalEntry() ? new Color(82, 20, 18, 245) : new Color(76, 44, 12, 245);

            spriteBatch.Draw(pixel, _repairChipRect, borderColor * Alpha);
            var inner = new Rectangle(
                _repairChipRect.X + 1,
                _repairChipRect.Y + 1,
                Math.Max(1, _repairChipRect.Width - 2),
                Math.Max(1, _repairChipRect.Height - 2));
            UiDrawHelper.DrawVerticalGradient(spriteBatch, inner, topColor * Alpha, botColor * Alpha);

            if (_font == null)
            {
                return;
            }

            string label = Localization.Loc.IsChinese
                ? (canOneTap ? "一键修" : "需修理")
                : "Repair";
            float scale = Math.Clamp(0.36f * _uiScale, 0.32f, 0.44f);
            Vector2 sz = _font.MeasureString(label) * scale;
            Vector2 pos = new(
                _repairChipRect.X + (_repairChipRect.Width - sz.X) * 0.5f,
                _repairChipRect.Y + (_repairChipRect.Height - sz.Y) * 0.5f);
            Color textColor = canOneTap ? new Color(255, 244, 204) : new Color(220, 200, 165);
            spriteBatch.DrawString(_font, label, pos + Vector2.One, Color.Black * 0.85f * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(_font, label, pos, textColor * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private bool HasCriticalEntry()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Severity == WarningSeverity.Critical)
                    return true;
            }
            return false;
        }

        private void DrawWarningIcon(SpriteBatch spriteBatch, Texture2D pixel, DurabilityWarningEntry entry)
        {
            Rectangle rect = entry.Rect;
            if (rect == Rectangle.Empty)
            {
                return;
            }

            Color severityColor = GetSeverityColor(entry.Severity);
            float pulse = entry.Severity == WarningSeverity.Critical
                ? 0.72f + (0.28f * (float)Math.Sin(_timeSeconds * 8.0))
                : 1f;

            spriteBatch.Draw(pixel, rect, severityColor * 0.78f * Alpha);

            var inner = new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
            UiDrawHelper.DrawVerticalGradient(spriteBatch, inner,
                ModernHudTheme.SlotBg * Alpha,
                ModernHudTheme.BgDarkest * Alpha);

            int pad = Math.Max(2, ScaleValue(3, _uiScale));
            var iconRect = new Rectangle(inner.X + pad, inner.Y + pad, Math.Max(1, inner.Width - (pad * 2)), Math.Max(1, inner.Height - (pad * 2)));
            Texture2D? iconTexture = ResolveItemIcon(entry.Definition);
            if (iconTexture != null)
            {
                spriteBatch.Draw(iconTexture, iconRect, Color.White * Alpha);
            }
            else
            {
                spriteBatch.Draw(pixel, iconRect, ModernHudTheme.SecondaryDim * 0.35f * Alpha);
            }

            Color overlayColor = severityColor * (entry.Severity == WarningSeverity.Warning ? 0.24f : 0.34f) * pulse * Alpha;
            spriteBatch.Draw(pixel, iconRect, overlayColor);

            spriteBatch.Draw(pixel,
                new Rectangle(inner.X, inner.Bottom - 2, inner.Width, 1),
                severityColor * 0.85f * Alpha);

            if (_font != null)
            {
                string durabilityText = entry.Durability.ToString();
                float scale = Math.Clamp(0.34f * _uiScale, 0.30f, 0.44f);
                Vector2 textSize = _font.MeasureString(durabilityText) * scale;

                int badgeWidth = (int)MathF.Ceiling(textSize.X) + 4;
                int badgeHeight = (int)MathF.Ceiling(textSize.Y) + 1;
                var badge = new Rectangle(inner.Right - badgeWidth - 1, inner.Bottom - badgeHeight - 1, badgeWidth, badgeHeight);
                spriteBatch.Draw(pixel, badge, Color.Black * 0.66f * Alpha);

                Vector2 textPos = new(badge.X + 2, badge.Y);
                spriteBatch.DrawString(_font, durabilityText, textPos + Vector2.One, Color.Black * 0.8f * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, durabilityText, textPos, ModernHudTheme.TextWhite * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private void DrawTooltip(SpriteBatch spriteBatch, Texture2D pixel)
        {
            if (_hoveredEntry == null || _font == null)
            {
                return;
            }

            string name = _hoveredEntry.Definition.Name ?? $"物品 {_hoveredEntry.Definition.Group}/{_hoveredEntry.Definition.Id}";
            string durabilityLine = $"耐久度: {_hoveredEntry.Durability}/{_hoveredEntry.MaxDurability}";
            string stateLine = _hoveredEntry.Severity switch
            {
                WarningSeverity.Warning => "状态: 磨损",
                WarningSeverity.Serious => "状态: 破损",
                _ => "状态: 即将损毁"
            };

            string hintLine = _characterState.Level >= SelfRepairEnableLevel || (NpcShopControl.IsOpen && NpcShopControl.Instance?.IsRepairShop == true)
                ? "点击一键修理受损装备"
                : $"50级前请前往铁匠/武器店修理";

            string[] lines = { name, durabilityLine, stateLine, hintLine };
            float scale = Math.Clamp(0.46f * _uiScale, 0.42f, 0.56f);
            int pad = Math.Max(5, ScaleValue(7, _uiScale));
            int lineHeight = (int)MathF.Ceiling(_font.LineSpacing * scale);

            int maxTextWidth = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                int width = (int)MathF.Ceiling(_font.MeasureString(lines[i]).X * scale);
                if (width > maxTextWidth)
                {
                    maxTextWidth = width;
                }
            }

            int tooltipWidth = maxTextWidth + (pad * 2);
            int tooltipHeight = (lineHeight * lines.Length) + (pad * 2);
            Point virtualSize = UiScaler.VirtualSize;

            int x = Math.Clamp(_hoveredEntry.Rect.Center.X - tooltipWidth / 2, 4, Math.Max(4, virtualSize.X - tooltipWidth - 4));
            int y = Math.Clamp(_panelBounds.Bottom + ScaleValue(6, _uiScale), 4, Math.Max(4, virtualSize.Y - tooltipHeight - 4));
            var tooltipRect = new Rectangle(x, y, tooltipWidth, tooltipHeight);

            spriteBatch.Draw(pixel, tooltipRect, ModernHudTheme.BorderOuter * Alpha);

            var inner = new Rectangle(
                tooltipRect.X + 1,
                tooltipRect.Y + 1,
                Math.Max(1, tooltipRect.Width - 2),
                Math.Max(1, tooltipRect.Height - 2));

            UiDrawHelper.DrawVerticalGradient(spriteBatch, inner,
                new Color(20, 24, 32, 252) * Alpha,
                new Color(11, 13, 18, 255) * Alpha);

            spriteBatch.Draw(pixel,
                new Rectangle(inner.X + 2, inner.Y, Math.Max(1, inner.Width - 4), 1),
                GetSeverityColor(_hoveredEntry.Severity) * 0.75f * Alpha);

            Color[] lineColors =
            {
                ModernHudTheme.TextGold,
                ModernHudTheme.TextWhite,
                GetSeverityColor(_hoveredEntry.Severity),
                new Color(255, 224, 130)
            };

            for (int i = 0; i < lines.Length; i++)
            {
                Vector2 textPos = new(inner.X + pad, inner.Y + pad + (i * lineHeight));
                spriteBatch.DrawString(_font, lines[i], textPos + Vector2.One, Color.Black * 0.75f * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                spriteBatch.DrawString(_font, lines[i], textPos, lineColors[i] * Alpha, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private Texture2D? ResolveItemIcon(ItemDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(definition.TexturePath))
            {
                return null;
            }

            if (definition.TexturePath.EndsWith(".bmd", StringComparison.OrdinalIgnoreCase))
            {
                return BmdPreviewRenderer.TryGetCachedPreview(definition, IconPreviewCacheSize, IconPreviewCacheSize);
            }

            if (_iconTextureCache.TryGetValue(definition.TexturePath, out var cached) && cached != null && !cached.IsDisposed)
            {
                return cached;
            }

            var texture = TextureLoader.Instance.GetTexture2D(definition.TexturePath);
            if (texture != null && !texture.IsDisposed)
            {
                _iconTextureCache[definition.TexturePath] = texture;
                return texture;
            }

            _ = TextureLoader.Instance.Prepare(definition.TexturePath);
            return null;
        }

        private static WarningSeverity ResolveSeverity(int durability, int maxDurability)
        {
            if (durability <= 0 || durability <= maxDurability * 0.2f)
            {
                return WarningSeverity.Critical;
            }

            if (durability <= maxDurability * 0.3f)
            {
                return WarningSeverity.Serious;
            }

            return WarningSeverity.Warning;
        }

        private static Color GetSeverityColor(WarningSeverity severity)
        {
            return severity switch
            {
                WarningSeverity.Warning => ModernHudTheme.Warning,
                WarningSeverity.Serious => new Color(255, 150, 60),
                _ => ModernHudTheme.Danger
            };
        }

        private static bool IsArrowOrBolt(ItemDefinition definition)
        {
            return definition.Group == 4 && (definition.Id == 7 || definition.Id == 15);
        }

        private static bool IsIgnoredWizardRing(ItemDefinition definition, int level)
        {
            return definition.Group == 13 && definition.Id == 20 && (level == 1 || level == 2);
        }

        private static int ScaleValue(int value, float scale)
        {
            return Math.Max(1, (int)MathF.Round(value * scale));
        }

        private bool IsBlockedByModalOverlay()
        {
            return TradeControl.Instance?.Visible == true;
        }

        private static bool IsTradeVisible()
        {
            return TradeControl.Instance?.Visible == true;
        }
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Main.Controls.UI.Game.Map;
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
    /// Transparent container that lays out buff icon slots in a grid.
    /// </summary>
    public sealed class ActiveBuffsPanel : UIControl
    {
        private readonly CharacterState _characterState;
        private readonly CurrentLocationControl _locationControl;
        private readonly List<BuffSlotControl> _buffSlots = new();

        private const int MaxVisibleBuffs = 32;
        private const int BuffsPerRow = 10;

        private static bool IsMobile => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

        private int _slotWidth = BuffSlotControl.DefaultSlotWidth;
        private int _slotHeight = BuffSlotControl.DefaultSlotHeight;
        private int _spacing = 3;
        private int _visibleBuffCount;
        private Rectangle _charmDividerLocalRect = Rectangle.Empty;

        private Point _lastVirtualSize = Point.Zero;

        private bool IsSeason6 => UiThemeManager.CurrentId == UiThemeId.Season6;

        public ActiveBuffsPanel(CharacterState characterState, CurrentLocationControl locationControl)
        {
            _characterState = characterState;
            _locationControl = locationControl;

            AutoViewSize = false;
            Interactive = false;
            BackgroundColor = Color.Transparent;
            BorderColor = Color.Transparent;
            BorderThickness = 0;

            for (int i = 0; i < MaxVisibleBuffs; i++)
            {
                var slot = new BuffSlotControl
                {
                    Visible = false,
                    X = 0,
                    Y = 0
                };

                _buffSlots.Add(slot);
                Controls.Add(slot);
            }

            _characterState.ActiveBuffsChanged += OnActiveBuffsChanged;
            _characterState.InventoryChanged += OnActiveBuffsChanged;

            RefreshViewportScale(force: true);
            UpdateBuffDisplay();
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            RefreshViewportScale();
            UpdateAnchorPosition();
        }

        protected override void OnThemeChanged(UiThemeChangedEventArgs e)
        {
            base.OnThemeChanged(e);
            _lastVirtualSize = Point.Zero;
            RefreshViewportScale(force: true);
        }

        public override void Draw(GameTime gameTime)
        {
            if (Status != GameControlStatus.Ready || !Visible || _visibleBuffCount <= 0)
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
                var controls = Controls.GetSnapshotArray();
                for (int i = 0; i < controls.Length; i++)
                {
                    controls[i].Draw(gameTime);
                }

                DrawCharmDivider(spriteBatch);
            }
            finally
            {
                scope?.Dispose();
            }
        }

        private void DrawCharmDivider(SpriteBatch spriteBatch)
        {
            if (_charmDividerLocalRect.IsEmpty)
            {
                return;
            }

            var pixel = GraphicsManager.Instance.Pixel;
            if (pixel == null)
            {
                return;
            }

            Rectangle panelRect = DisplayRectangle;
            int x = panelRect.X + _charmDividerLocalRect.X;
            int y = panelRect.Y + _charmDividerLocalRect.Y;
            int h = _charmDividerLocalRect.Height;

            // Subtle dark shadow + crisp warm-gold vertical divider separating active skill buffs from backpack charms.
            spriteBatch.Draw(pixel, new Rectangle(x - 1, y, 3, h), new Color(10, 12, 16, 175) * Alpha);
            spriteBatch.Draw(pixel, new Rectangle(x, y + 1, 1, Math.Max(1, h - 2)), new Color(218, 178, 86, 225) * Alpha);
            // Small top/bottom gold diamond accents
            spriteBatch.Draw(pixel, new Rectangle(x - 1, y + h / 2 - 1, 3, 3), new Color(245, 214, 126, 240) * Alpha);
        }

        public override void Dispose()
        {
            _characterState.ActiveBuffsChanged -= OnActiveBuffsChanged;
            _characterState.InventoryChanged -= OnActiveBuffsChanged;
            base.Dispose();
        }

        private void OnActiveBuffsChanged()
        {
            MuGame.ScheduleOnMainThread(UpdateBuffDisplay);
        }

        private void RefreshViewportScale(bool force = false)
        {
            Point virtualSize = UiScaler.VirtualSize;
            if (!force && virtualSize == _lastVirtualSize)
            {
                return;
            }

            _lastVirtualSize = virtualSize;

            float scaleX = virtualSize.X / (IsSeason6 ? 1280f : 1024f);
            float scaleY = virtualSize.Y / (IsSeason6 ? 720f : 768f);
            float scale = IsSeason6
                ? Math.Clamp(MathF.Min(scaleX, scaleY), 0.90f, 1.20f)
                : Math.Clamp(MathF.Min(scaleX, scaleY), 0.82f, 1.25f);

            if (IsMobile)
            {
                // Crisp touch-friendly buff, pet & passive-charm icons aligned with the enlarged top HUD bar.
                _slotWidth = ScaleValue(43, scale);
                _slotHeight = ScaleValue(55, scale);
                _spacing = ScaleValue(6, scale);
            }
            else
            {
                _slotWidth = ScaleValue(BuffIconAtlas.IconWidth + (IsSeason6 ? 8 : 4), scale);
                _slotHeight = ScaleValue(BuffIconAtlas.IconHeight + (IsSeason6 ? 8 : 4), scale);
                _spacing = ScaleValue(IsSeason6 ? 4 : 3, scale);
            }

            for (int i = 0; i < _buffSlots.Count; i++)
            {
                _buffSlots[i].SetSlotSize(_slotWidth, _slotHeight);
            }

            UpdateBuffDisplay();
            UpdateAnchorPosition();
        }

        private void UpdateBuffDisplay()
        {
            var sortedBuffs = _characterState.GetActiveBuffs()
                .Where(b => BuffIconAtlas.ShouldRender(b.EffectId))
                .ToList();

            var activeBuffs = OrderLikeReferenceClient(sortedBuffs).ToList();
            int skillBuffCount = activeBuffs.Count;

            // On mobile, show equipped pets/companions as gold-framed 3D item icons in the buff bar
            // (same visual language as X-Shop passive charms) instead of a separate top-left pet card.
            if (IsMobile)
            {
                AppendEquippedPetBuffs(activeBuffs);
            }

            // Append active passive inventory charms (SD/AG Auras, Figurines, Oak Charms, Worn Horseshoe)
            // using their actual 3D item icons + gold frames so players never confuse them with class skills.
            var charmSummary = PassiveCharmHelper.Analyze(_characterState);
            if (charmSummary.HasAny)
            {
                bool zh = Localization.Loc.IsChinese;
                for (int i = 0; i < charmSummary.ActiveCharms.Count; i++)
                {
                    var charm = charmSummary.ActiveCharms[i];
                    activeBuffs.Add(new ActiveBuffState
                    {
                        EffectId = charm.IconEffectId,
                        IsPassiveCharm = true,
                        CharmItemGroup = 13,
                        CharmItemId = charm.ItemId,
                        CharmBadge = charm.BadgeText,
                        ActivatedAt = DateTime.UtcNow,
                        Name = zh ? $"{charm.Name}（背包生效中）" : $"{charm.Name} (Active)",
                        ValueText = charm.DetailText
                    });
                }
            }

            if (activeBuffs.Count > MaxVisibleBuffs)
                activeBuffs.RemoveRange(MaxVisibleBuffs, activeBuffs.Count - MaxVisibleBuffs);

            _visibleBuffCount = activeBuffs.Count;
            _charmDividerLocalRect = Rectangle.Empty;

            bool hasBothGroups = skillBuffCount > 0 && _visibleBuffCount > skillBuffCount;
            int dividerRow = hasBothGroups ? skillBuffCount / BuffsPerRow : -1;
            int dividerCol = hasBothGroups ? skillBuffCount % BuffsPerRow : 0;
            int dividerExtraGap = (hasBothGroups && dividerCol > 0) ? Math.Max(7, _spacing + 5) : 0;

            int maxRight = 0;
            int maxBottom = 0;

            for (int i = 0; i < _buffSlots.Count; i++)
            {
                if (i >= _visibleBuffCount)
                {
                    _buffSlots[i].Buff = null;
                    _buffSlots[i].Visible = false;
                    continue;
                }

                int row = i / BuffsPerRow;
                int col = i % BuffsPerRow;

                int x = col * (_slotWidth + _spacing);
                if (dividerExtraGap > 0 && i >= skillBuffCount && row == dividerRow)
                {
                    x += dividerExtraGap;
                }

                int y = row * (_slotHeight + _spacing);

                _buffSlots[i].X = x;
                _buffSlots[i].Y = y;
                _buffSlots[i].Buff = activeBuffs[i];
                _buffSlots[i].Visible = true;

                if (x + _slotWidth > maxRight) maxRight = x + _slotWidth;
                if (y + _slotHeight > maxBottom) maxBottom = y + _slotHeight;
            }

            if (dividerExtraGap > 0)
            {
                int prevRight = (dividerCol - 1) * (_slotWidth + _spacing) + _slotWidth;
                int nextLeft = dividerCol * (_slotWidth + _spacing) + dividerExtraGap;
                int divX = prevRight + (nextLeft - prevRight) / 2;
                int divY = dividerRow * (_slotHeight + _spacing) + 3;
                _charmDividerLocalRect = new Rectangle(divX, divY, 2, Math.Max(8, _slotHeight - 6));
            }

            if (_visibleBuffCount <= 0)
            {
                ControlSize = new Point(1, 1);
                ViewSize = ControlSize;
                return;
            }

            ControlSize = new Point(Math.Max(1, maxRight), Math.Max(1, maxBottom));
            ViewSize = ControlSize;

            UpdateAnchorPosition();
        }

        private void UpdateAnchorPosition()
        {
            if (_locationControl == null)
            {
                return;
            }

            Point virtualSize = UiScaler.VirtualSize;
            Point anchor;
            if (IsMobile)
            {
                // Top-right zone immediately to the left of the MiniMap button,
                // and when the corner MiniMap is open, smoothly shifts left of the radar to avoid overlapping it.
                int mapBtnSize = Client.Main.Controls.UI.Game.Hud.MiniMapToggleButtonControl.MobileBtnSize;
                int mapTopY = Client.Main.Controls.UI.Game.Hud.MiniMapToggleButtonControl.MobileTopY;
                int rightAnchor = virtualSize.X - UiScaler.SafeInsetRight - mapBtnSize - 14 - 10;
                Rectangle openMiniMap = MiniMapControl.ActiveMobileBounds;
                if (!openMiniMap.IsEmpty)
                {
                    rightAnchor = Math.Min(rightAnchor, openMiniMap.Left - 8);
                }
                int alignedX = rightAnchor - ViewSize.X;
                int alignedY = mapTopY + Math.Max(0, (mapBtnSize - _slotHeight) / 2);
                anchor = new Point(alignedX, alignedY);
            }
            else
            {
                anchor = _locationControl.GetBuffAnchor(_spacing + 2);
            }

            int rightLimit = Math.Max(0, virtualSize.X - ViewSize.X - 8);
            int bottomLimit = Math.Max(0, virtualSize.Y - ViewSize.Y - 8);

            X = Math.Clamp(anchor.X, 0, rightLimit);
            Y = Math.Clamp(anchor.Y, 0, bottomLimit);
        }

        private static int ScaleValue(int value, float scale)
        {
            return Math.Max(1, (int)MathF.Round(value * scale));
        }

        private static IEnumerable<ActiveBuffState> OrderLikeReferenceClient(IReadOnlyList<ActiveBuffState> buffs)
        {
            var ordered = new LinkedList<ActiveBuffState>();

            foreach (var buff in buffs)
            {
                if (BuffIconAtlas.IsDebuff(buff.EffectId))
                {
                    ordered.AddLast(buff);
                }
                else
                {
                    ordered.AddFirst(buff);
                }
            }

            return ordered;
        }

        private static readonly HashSet<int> EquippedPetItemIds = new()
        {
            0,   // Guardian Angel (守护天使)
            1,   // Imp (小恶魔)
            2,   // Horn of Uniria (独角兽)
            3,   // Horn of Dinorant (彩云兽)
            4,   // Dark Horse (黑王马)
            37,  // Horn of Fenrir (炎狼兽)
            64,  // Demon (强化恶魔)
            65,  // Spirit of Guardian (强化天使)
            67,  // Pet Rudolf (鲁道夫)
            80,  // Pet Panda (熊猫)
            106, // Pet Unicorn (独角兽)
            123  // Pet Skeleton (骷髅宠物)
        };

        private void AppendEquippedPetBuffs(List<ActiveBuffState> target)
        {
            var items = _characterState.GetInventoryItems();
            bool zh = Localization.Loc.IsChinese;

            if (items.TryGetValue(8, out var helperData) && helperData != null && helperData.Length > 0)
            {
                var def = ItemDatabase.GetItemDefinition(helperData);
                if (def != null && def.Group == 13 && EquippedPetItemIds.Contains(def.Id))
                {
                    int life = ItemDatabase.GetItemDurability(helperData);
                    string petName = GetPetDisplayName(def.Id, def.Name, zh);
                    target.Add(new ActiveBuffState
                    {
                        EffectId = 0,
                        IsEquippedPet = true,
                        CharmItemGroup = 13,
                        CharmItemId = (short)def.Id,
                        PetLifeCurrent = life,
                        PetLifeMax = 255,
                        ActivatedAt = DateTime.UtcNow,
                        Name = zh ? $"{petName}（装备中）" : $"{petName} (Equipped)",
                        ValueText = GetPetEffectSummary(def.Id, zh)
                    });
                }
            }

            // Dark Raven (slot 1 weapon-left, fallback slot 0)
            Span<byte> ravenSlots = stackalloc byte[] { 1, 0 };
            for (int i = 0; i < ravenSlots.Length; i++)
            {
                if (!items.TryGetValue(ravenSlots[i], out var ravenData) || ravenData == null || ravenData.Length == 0)
                    continue;

                var def = ItemDatabase.GetItemDefinition(ravenData);
                if (def != null && def.Group == 13 && def.Id == 5)
                {
                    int life = ItemDatabase.GetItemDurability(ravenData);
                    string petName = GetPetDisplayName(def.Id, def.Name, zh);
                    target.Add(new ActiveBuffState
                    {
                        EffectId = 0,
                        IsEquippedPet = true,
                        CharmItemGroup = 13,
                        CharmItemId = 5,
                        PetLifeCurrent = life,
                        PetLifeMax = 255,
                        ActivatedAt = DateTime.UtcNow,
                        Name = zh ? $"{petName}（装备中）" : $"{petName} (Equipped)",
                        ValueText = GetPetEffectSummary(5, zh)
                    });
                    break;
                }
            }
        }

        private static string GetPetDisplayName(int itemId, string? defaultName, bool zh)
        {
            return itemId switch
            {
                0 => zh ? "守护天使" : "Guardian Angel",
                1 => zh ? "小恶魔" : "Imp",
                2 => zh ? "独角兽" : "Uniria",
                3 => zh ? "彩云兽" : "Dinorant",
                4 => zh ? "黑王马" : "Dark Horse",
                5 => zh ? "天鹰" : "Dark Raven",
                37 => zh ? "炎狼兽" : "Fenrir",
                64 => zh ? "强化恶魔" : "Demon",
                65 => zh ? "强化天使" : "Spirit of Guardian",
                67 => zh ? "鲁道夫" : "Rudolph",
                80 => zh ? "熊猫" : "Panda",
                106 => zh ? "独角兽" : "Unicorn",
                123 => zh ? "骷髅宠物" : "Skeleton",
                _ => string.IsNullOrWhiteSpace(defaultName) ? (zh ? "宠物" : "Pet") : defaultName
            };
        }

        private static string GetPetEffectSummary(int itemId, bool zh)
        {
            return itemId switch
            {
                0 => zh ? "伤害吸收 20% · 最大生命 +50" : "Damage Absorb 20% · Max HP +50",
                1 => zh ? "攻击力 / 魔法攻击力 +30%" : "Attack / Wizardry Damage +30%",
                2 => zh ? "移动速度提升" : "Increased Movement Speed",
                3 => zh ? "伤害 +15% · 伤害吸收 10%" : "Damage +15% · Absorb 10%",
                4 => zh ? "圣导师坐骑 · 防御与减伤提升" : "Dark Lord Mount · Defense & Absorb",
                5 => zh ? "圣导师战宠 · 自动协同攻击" : "Dark Lord Pet · Auto Attack",
                37 => zh ? "高级坐骑 · 移动速度与战斗加成" : "Fenrir Mount · Speed & Combat Bonus",
                64 => zh ? "攻击力 +40% · 攻击速度 +10" : "Damage +40% · Attack Speed +10",
                65 => zh ? "伤害吸收 30% · 最大生命 +50" : "Damage Absorb 30% · Max HP +50",
                67 => zh ? "经验获取 +50% · 自动拾取金币" : "EXP +50% · Auto Zen Pickup",
                80 => zh ? "经验 +50% · 防御 +50 · 自动拾取金币" : "EXP +50% · Def +50 · Auto Zen Pickup",
                106 => zh ? "金币掉落 +50% · 防御 +50 · 自动拾取金币" : "Zen +50% · Def +50 · Auto Zen Pickup",
                123 => zh ? "经验 +30% · 攻速 +10 · 自动拾取金币" : "EXP +30% · AtkSpd +10 · Auto Zen Pickup",
                _ => string.Empty
            };
        }
    }
}
